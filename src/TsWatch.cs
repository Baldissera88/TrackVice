namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;

    // A row of a task sequence group in the Watch list: a step, the quiet name of a nested group, or the line that says
    // how many skipped steps are hidden.
    public sealed class TsRow
    {
        public const int Step = 0, SubHead = 1, Hidden = 2;
        public int Kind;
        public Item Item;
        public string Text;
        // How deep the row sits in nested groups: 0 is a step of the group itself.
        public int Indent;
    }

    // One group of the task sequence as the list shows it: a top-level group with the steps of its nested groups, in the
    // order the task sequence runs them.
    public sealed class TsGroup
    {
        public string Key, BaseKey, Name;
        // A later part of a group that came before: steps of another group ran in between.
        public bool Continued;
        // Steps, and the applications a step installed from a variable list, in order.
        public readonly List<Item> Items = new List<Item>();
        public readonly List<Item> Steps = new List<Item>();
        public int Done, Skipped, Failed, Left;
        // Of Skipped: the steps the run went past without a word. They are rows, never hidden.
        public int Unreported;
        // The group runs and how many steps it has is not known.
        public bool NoTotal;
        // Of Failed: the steps the task sequence went past.
        public int WentOn;
        public bool HasCurrent;
        public TimeSpan? Took;
    }

    // A session's task sequence in its own order, with the step that runs now.
    public sealed class TsView
    {
        // The session has task sequence steps.
        public bool Is;
        // The steps come from status messages: only a step that ended is known.
        public bool FromMessages;
        // The task sequence itself was read, so the steps that have not run are known too.
        public bool HasPlan;
        // It runs, and only the steps that have started are known: a group that runs has no total to count to.
        public bool NoTotal { get { return !HasPlan && !Ended; } }
        public bool Ended;
        public readonly List<TsGroup> Groups = new List<TsGroup>();
        public readonly List<Item> Steps = new List<Item>();
        // The step that runs now. Known: the source saw it start. Otherwise it is the step after the last one that ended.
        public Item Current;
        public bool Known;
        public Item Last, Run;
        public DateTime? LastReportUtc;
        // Counted without skipped steps: the number of the current step, how many there are, how many are done.
        public int Number, Total, DoneSteps, SkippedSteps, FailedSteps;
        // Of SkippedSteps: the steps the run went past without a status message of their own or of their group.
        public int UnreportedSteps;
        public readonly Dictionary<Item, TimeSpan> Took = new Dictionary<Item, TimeSpan>();
        public readonly Dictionary<Item, string> SubPath = new Dictionary<Item, string>();
        public readonly Dictionary<Item, int> Depth = new Dictionary<Item, int>();
        public readonly Dictionary<Item, TsGroup> GroupOf = new Dictionary<Item, TsGroup>();
        // How many applications a step has installed from its variable list so far.
        public readonly Dictionary<Item, int> Apps = new Dictionary<Item, int>();

        public bool Has(Item i)
        {
            return i != null && GroupOf.ContainsKey(i);
        }
    }

    public static class TsWatch
    {
        public const string PathKey = "Group path", PathSep = " \u203a ";
        public const string NowChip = "Now", ProbablyChip = "Probably now";
        public const string MessagesSource = "SCCM status messages";

        // ---------- which items ----------

        static bool IsTsPhase(string key)
        {
            return key != null && key.StartsWith("ts:", StringComparison.OrdinalIgnoreCase);
        }

        // A step of the task sequence, or an application one of its steps installed. Not the item that stands for the whole run.
        public static bool IsTsItem(Item i)
        {
            if (i == null || i.Expected || i.Key == SccmFeed.RunKey) return false;
            return IsTsPhase(i.PhaseKey) && (i.Kind == Kinds.Step || i.Kind == Kinds.Application);
        }

        static bool IsStep(Item i)
        {
            return i.Kind == Kinds.Step;
        }

        // The item that stands for the whole run is not a row: the head says what it says. It shows only when it is all that failed.
        public static bool HidesRun(Session s)
        {
            if (s == null) return false;
            Item run = s.Find(SccmFeed.RunKey);
            if (run == null) return false;
            if (run.State != State.Failed) return true;
            foreach (Item i in s.Items) if (i.State == State.Failed && IsTsItem(i)) return true;
            return false;
        }

        static long? Number(Item i, string key)
        {
            long n;
            string v = i.Get(key);
            return v != null && long.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out n) ? (long?)n : null;
        }

        static bool Ended(Item i)
        {
            return States.IsFinal(i.State) || i.State == State.WaitingReboot;
        }

        // True when the step has said something itself; a step known only from the task sequence has not.
        public static bool HasReported(Item i)
        {
            return i != null && Reported(i);
        }

        // When a step ended, and how long it took (see Times); null when not known.
        public static DateTime? EndedAt(TsView v, Item i)
        {
            if (v == null || !v.Has(i) || !Ended(i) || i.State == State.Skipped || !Reported(i)) return null;
            return EndOf(i);
        }

        public static TimeSpan? TookOf(TsView v, Item i)
        {
            TimeSpan t;
            return v != null && i != null && v.Took.TryGetValue(i, out t) ? (TimeSpan?)t : null;
        }

        static DateTime EndOf(Item i)
        {
            if (i.EndUtc.HasValue) return i.EndUtc.Value;
            return i.StateUtc > DateTime.MinValue ? i.StateUtc : i.LastUtc;
        }

        sealed class Placed
        {
            public Item Item;
            public long A, C;
            public int B;
        }

        static int Order(Placed x, Placed y)
        {
            int c = x.A.CompareTo(y.A);
            if (c != 0) return c;
            c = x.B.CompareTo(y.B);
            if (c != 0) return c;
            c = x.C.CompareTo(y.C);
            return c != 0 ? c : x.Item.Order.CompareTo(y.Item.Order);
        }

        // The step an application from a variable list belongs to: the step of that name, in the same group first.
        static Placed StepOfApp(Item app, List<Placed> placed)
        {
            string by = app.Get("Installed by step");
            if (string.IsNullOrEmpty(by)) return null;
            Placed any = null;
            foreach (Placed p in placed)
            {
                string n = p.Item.Name ?? "";
                bool same = string.Equals(n, by, StringComparison.OrdinalIgnoreCase) || n.StartsWith(by + " (variable list ", StringComparison.OrdinalIgnoreCase);
                if (!same) continue;
                if (string.Equals(p.Item.PhaseKey, app.PhaseKey, StringComparison.OrdinalIgnoreCase)) return p;
                if (any == null) any = p;
            }
            return any;
        }

        // The step that installed an application from its list, when the application itself came without that step's group:
        // the classic layout shows it in the phase of the step, right under it, as the new layout does. Null when the
        // application is no such item, its step is not known, or it is in that phase already.
        public static Item StepOfApp(Session s, Item app)
        {
            if (s == null || app == null || app.Kind != Kinds.Application || !IsTsItem(app)) return null;
            string by = app.Get("Installed by step");
            if (string.IsNullOrEmpty(by)) return null;
            Item any = null;
            foreach (Item i in s.Items)
            {
                if (!IsTsItem(i) || !IsStep(i)) continue;
                string n = i.Name ?? "";
                bool same = string.Equals(n, by, StringComparison.OrdinalIgnoreCase) || n.StartsWith(by + " (variable list ", StringComparison.OrdinalIgnoreCase);
                if (!same) continue;
                if (string.Equals(i.PhaseKey, app.PhaseKey, StringComparison.OrdinalIgnoreCase)) return null;
                if (any == null) any = i;
            }
            return any;
        }

        // The step that ended last before the item did: where an item without a place of its own goes.
        static Placed Before(Item i, List<Placed> placed)
        {
            Placed best = null;
            DateTime at = EndOf(i);
            foreach (Placed p in placed)
            {
                if (!Ended(p.Item) || (p.Item.State == State.Skipped && !Reported(p.Item))) continue;
                DateTime e = EndOf(p.Item);
                if (e > at) continue;
                if (best == null || e > EndOf(best.Item) || (e == EndOf(best.Item) && p.A > best.A)) best = p;
            }
            return best;
        }

        // ---------- the view ----------

        public static TsView Of(Session s, DateTime nowUtc)
        {
            TsView v = new TsView();
            if (s == null) return v;
            v.Run = s.Find(SccmFeed.RunKey);
            List<Item> items = new List<Item>();
            foreach (Item i in s.Items) if (IsTsItem(i)) items.Add(i);
            bool anyStep = false;
            foreach (Item i in items) if (IsStep(i)) { anyStep = true; break; }
            v.Is = anyStep || v.Run != null;
            if (!v.Is) return v;
            v.FromMessages = s.GetInfo("Source") == MessagesSource || s.Mode == Modes.Sccm || v.Run != null;
            string result = s.GetInfo("Task sequence result");
            v.Ended = result != null || (v.Run != null && States.IsFinal(v.Run.State));

            // The order: the place in the task sequence when it was read, else the step number of the status messages, else
            // the order the steps came in.
            string key = null;
            foreach (Item i in items) if (IsStep(i) && Number(i, "Place in the task sequence").HasValue) { key = "Place in the task sequence"; break; }
            v.HasPlan = key != null;
            if (key == null) foreach (Item i in items) if (IsStep(i) && Number(i, "Step").HasValue) { key = "Step"; break; }
            List<Placed> placed = new List<Placed>();
            List<Item> loose = new List<Item>();
            foreach (Item i in items)
            {
                long? n = !IsStep(i) ? null : key != null ? Number(i, key) : (long?)i.Order;
                if (!n.HasValue) { loose.Add(i); continue; }
                Placed p = new Placed();
                p.Item = i;
                p.A = n.Value;
                placed.Add(p);
            }
            List<Placed> all = new List<Placed>(placed);
            Dictionary<Item, Item> appStep = new Dictionary<Item, Item>();
            foreach (Item i in loose)
            {
                Placed at = !IsStep(i) ? StepOfApp(i, placed) : null;
                if (at != null)
                {
                    appStep[i] = at.Item;
                    int n;
                    v.Apps.TryGetValue(at.Item, out n);
                    v.Apps[at.Item] = n + 1;
                }
                if (at == null) at = Before(i, placed);
                Placed p = new Placed();
                p.Item = i;
                p.A = at != null ? at.A : long.MinValue;
                p.B = 1;
                p.C = EndOf(i).Ticks;
                all.Add(p);
            }
            all.Sort(Order);

            // The groups: a top-level group holds the steps of its nested groups. Steps of another group in between split it.
            TsGroup cur = null;
            Dictionary<string, int> parts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (Placed p in all)
            {
                Item i = p.Item;
                Item like = appStep.ContainsKey(i) ? appStep[i] : i;
                string name, sub;
                int depth;
                string baseKey = Place(s, like, out name, out sub, out depth);
                if (cur == null || !string.Equals(cur.BaseKey, baseKey, StringComparison.OrdinalIgnoreCase))
                {
                    int n;
                    parts.TryGetValue(baseKey, out n);
                    parts[baseKey] = ++n;
                    cur = new TsGroup();
                    cur.BaseKey = baseKey;
                    cur.Key = n == 1 ? baseKey : baseKey + "#" + n.ToString(CultureInfo.InvariantCulture);
                    cur.Continued = n > 1;
                    cur.Name = name;
                    v.Groups.Add(cur);
                }
                cur.Items.Add(i);
                v.GroupOf[i] = cur;
                v.SubPath[i] = sub;
                v.Depth[i] = depth + (like != i ? 1 : 0);
                if (!IsStep(i)) continue;
                cur.Steps.Add(i);
                v.Steps.Add(i);
            }

            // What ended, and what runs now.
            Item active = null;
            int lastAt = -1;
            for (int k = 0; k < v.Steps.Count; k++)
            {
                Item i = v.Steps[k];
                if (States.IsActive(i.State) && (active == null || (i.StartUtc ?? i.LastUtc) >= (active.StartUtc ?? active.LastUtc))) active = i;
                if (!Ended(i) || IsOff(i)) continue;
                // A step the run went past without a message has no time of its own.
                if (i.State == State.Skipped && !Reported(i)) continue;
                DateTime e = EndOf(i);
                if (!v.LastReportUtc.HasValue || e > v.LastReportUtc.Value) v.LastReportUtc = e;
                // The furthest step that ended, in the order of the task sequence.
                v.Last = i;
                lastAt = k;
            }
            if (!v.LastReportUtc.HasValue && v.Run != null) v.LastReportUtc = v.Run.StartUtc ?? v.Run.FirstUtc;
            if (!v.Ended)
            {
                // A step that has not ended and has installed applications from its list is running: they are its evidence.
                if (active == null)
                    for (int k = v.Steps.Count - 1; k > lastAt && active == null; k--)
                        if (!Ended(v.Steps[k]) && v.Apps.ContainsKey(v.Steps[k])) active = v.Steps[k];
                if (active != null) { v.Current = active; v.Known = true; }
                else if (v.HasPlan)
                {
                    for (int k = lastAt + 1; k < v.Steps.Count; k++)
                    {
                        Item i = v.Steps[k];
                        if (i.State == State.Pending || i.State == State.Unknown) { v.Current = i; break; }
                    }
                }
            }
            foreach (Item i in v.Steps)
            {
                TsGroup g = v.GroupOf[i];
                if (i.State == State.Failed) { v.FailedSteps++; g.Failed++; if (i.WentOn) g.WentOn++; }
                else if (i.State == State.Skipped || i.State == State.NotApplicable)
                {
                    v.SkippedSteps++;
                    g.Skipped++;
                    if (Unreported(i)) { v.UnreportedSteps++; g.Unreported++; }
                }
                else if (Ended(i)) { v.DoneSteps++; g.Done++; }
                else g.Left++;
                if (i == v.Current) { g.HasCurrent = true; g.NoTotal = v.NoTotal; }
            }
            v.Total = v.Steps.Count - v.SkippedSteps;
            v.Number = v.Current != null ? Math.Min(v.Total, v.DoneSteps + v.FailedSteps + 1) : v.DoneSteps + v.FailedSteps;
            Times(v);
            return v;
        }

        // A step switched off in the task sequence.
        public static bool IsOff(Item i)
        {
            return i != null && i.State == State.Skipped && i.Get(TsPlan.DisabledKey) != null;
        }

        // Set on a step whose group reported that it was skipped as a whole (TsPlan): the step is known not to have run.
        public const string GroupSkipKey = "Skipped with its group";
        public const string UnreportedChip = "Not reported";

        // A step that is known not to have run: switched off in the task sequence, reported as skipped, or in a group that
        // reported that it was skipped.
        public static bool KnownSkipped(Item i)
        {
            return i != null && i.State == State.Skipped && (i.Get(TsPlan.DisabledKey) != null || i.Get(GroupSkipKey) != null || Reported(i));
        }

        // A step the run went past without a status message. Nothing says that it was skipped: the message may be lost or
        // late, so the step stays in the list and says so.
        public static bool Unreported(Item i)
        {
            return i != null && i.State == State.Skipped && !KnownSkipped(i);
        }

        // The step said itself that it ended or was skipped: it has an event of its own, not only the task sequence's word.
        static bool Reported(Item i)
        {
            foreach (TEvent e in i.Events) if (e.Source != "Task sequence") return true;
            return i.Events.Count == 0 && i.StartUtc.HasValue;
        }

        // The group an item is shown in, the nested groups it sits in under that group, and how deep.
        static string Place(Session s, Item i, out string name, out string sub, out int depth)
        {
            sub = "";
            depth = 0;
            string path = i.Get(PathKey);
            string phaseKey = i.PhaseKey ?? Phases.TaskSequence;
            if (!string.IsNullOrEmpty(path) && phaseKey.StartsWith("ts:group:", StringComparison.OrdinalIgnoreCase))
            {
                string[] parts = path.Split(new string[] { PathSep }, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length > 1)
                {
                    name = parts[0];
                    sub = string.Join(PathSep, parts, 1, parts.Length - 1);
                    depth = parts.Length - 1;
                    return "ts:group:" + name.ToLowerInvariant();
                }
            }
            Phase p = s.FindPhase(phaseKey);
            name = p != null && !string.IsNullOrEmpty(p.Name) ? p.Name : Phases.Name(phaseKey);
            return phaseKey;
        }

        // How long each ended step took. A step that says when it started has its own time. A step known from status
        // messages only says when it ended, so its time is from the end of the step before it.
        static void Times(TsView v)
        {
            List<Item> ended = new List<Item>();
            foreach (Item i in v.Steps)
            {
                if (!Ended(i) || i.State == State.Skipped || i.State == State.NotApplicable) continue;
                ended.Add(i);
            }
            if (!v.FromMessages)
            {
                foreach (Item i in ended)
                {
                    TimeSpan? d = ItemClock.RunningTime(i, EndOf(i));
                    if (d.HasValue) v.Took[i] = d.Value;
                }
            }
            else
            {
                // In the order they ended; steps that ended at the same time keep the order of the task sequence.
                List<KeyValuePair<int, Item>> byEnd = new List<KeyValuePair<int, Item>>();
                for (int k = 0; k < ended.Count; k++) byEnd.Add(new KeyValuePair<int, Item>(k, ended[k]));
                byEnd.Sort(delegate (KeyValuePair<int, Item> a, KeyValuePair<int, Item> b)
                {
                    int c = EndOf(a.Value).CompareTo(EndOf(b.Value));
                    return c != 0 ? c : a.Key.CompareTo(b.Key);
                });
                DateTime? prev = v.Run != null ? (DateTime?)(v.Run.StartUtc ?? v.Run.FirstUtc) : null;
                foreach (KeyValuePair<int, Item> k in byEnd)
                {
                    DateTime e = EndOf(k.Value);
                    if (prev.HasValue && e >= prev.Value) v.Took[k.Value] = e - prev.Value;
                    prev = e;
                }
            }
            // An application from a variable list: from the end of the one before it, or of the step before its step.
            if (v.FromMessages)
            {
                Dictionary<Item, DateTime> at = new Dictionary<Item, DateTime>();
                foreach (TsGroup g in v.Groups)
                {
                    foreach (Item i in g.Items)
                    {
                        if (IsStep(i) || !Ended(i)) continue;
                        DateTime e = EndOf(i);
                        DateTime? from = null;
                        foreach (Item o in g.Items)
                        {
                            if (o == i || !Ended(o) || o.State == State.Skipped) continue;
                            DateTime oe = EndOf(o);
                            if (oe <= e && (!from.HasValue || oe > from.Value) && (IsStep(o) ? oe < e || !v.Apps.ContainsKey(o) : oe < e)) from = oe;
                        }
                        if (!from.HasValue && v.LastReportUtc.HasValue && v.LastReportUtc.Value <= e) from = v.LastReportUtc;
                        if (from.HasValue) at[i] = from.Value;
                    }
                }
                foreach (KeyValuePair<Item, DateTime> k in at) v.Took[k.Key] = EndOf(k.Key) - k.Value;
            }
            foreach (TsGroup g in v.Groups)
            {
                TimeSpan sum = TimeSpan.Zero;
                bool any = false;
                foreach (Item i in g.Steps)
                {
                    TimeSpan t;
                    if (!v.Took.TryGetValue(i, out t)) continue;
                    sum += t;
                    any = true;
                }
                if (any) g.Took = sum;
            }
        }

        // ---------- words ----------

        static string Plural(int n, string one)
        {
            return n.ToString(CultureInfo.InvariantCulture) + " " + one + (n == 1 ? "" : "s");
        }

        // "Step 19 of 43", "Step 19" when the number of steps is not known, "" when no step runs.
        public static string StepOf(TsView v)
        {
            if (v == null || v.Current == null) return "";
            string t = "Step " + v.Number.ToString(CultureInfo.InvariantCulture);
            return v.HasPlan && v.Total >= v.Number ? t + " of " + v.Total.ToString(CultureInfo.InvariantCulture) : t;
        }

        const int NameMax = 60;

        static string Cut(string t)
        {
            if (t == null) return "";
            return t.Length <= NameMax ? t : t.Substring(0, NameMax - 1).TrimEnd() + "\u2026";
        }

        // The headline while the task sequence runs: "Step 19 of 43 · Dynamically Apply Drivers", with "probably" when the
        // step is only worked out. failMax failed steps are named after it.
        public static string Title(TsView v, int failMax)
        {
            string t;
            if (v.Current != null)
                t = StepOf(v) + " \u00b7 " + (v.Known ? "" : "probably ") + Cut(v.Current.DisplayName);
            else if (v.Last != null)
                t = Plural(v.DoneSteps + v.FailedSteps, "step") + " done \u00b7 last: " + Cut(v.Last.DisplayName) + (v.Last.State == State.Skipped ? " (skipped)" : "");
            else t = "The task sequence has started";
            if (v.FailedSteps > 0 && failMax > 0)
            {
                List<string> names = new List<string>();
                foreach (Item i in v.Steps)
                {
                    if (i.State != State.Failed) continue;
                    if (names.Count < failMax) names.Add(Cut(i.DisplayName));
                }
                t += " \u00b7 " + v.FailedSteps.ToString(CultureInfo.InvariantCulture) + " failed: " + string.Join(", ", names.ToArray());
                if (v.FailedSteps > names.Count) t += " and " + (v.FailedSteps - names.Count).ToString(CultureInfo.InvariantCulture) + " more";
            }
            return t;
        }

        // The short form for the folded top: "Step 19 of 43", or the group when no step is known.
        public static string Short(TsView v)
        {
            if (v.Current != null) return StepOf(v);
            if (v.Last != null) return Plural(v.DoneSteps + v.FailedSteps, "step") + " done";
            return "Task sequence";
        }

        // "20 of 36 steps done, 9 skipped." The counts of the head card for a session that is only a task sequence.
        public static string Counts(TsView v, bool stopped)
        {
            int ran = v.DoneSteps;
            string t = v.HasPlan ? ran + " of " + v.Total + " steps done" : Plural(ran, "step") + " done";
            t += SkippedTail(v.SkippedSteps, v.UnreportedSteps);
            if (v.FailedSteps > 0 && !stopped) t += "; " + v.FailedSteps + " failed";
            int left = v.Total - v.DoneSteps - v.FailedSteps;
            if (stopped && v.HasPlan && left > 0) t += "; " + left + " had not run when it stopped";
            return t + ".";
        }

        // The same counts for the status bar, which has one short line: "9 of 12 steps done, 1 failed, 2 skipped, 2 not run."
        public static string CountsShort(TsView v, bool stopped)
        {
            string t = v.HasPlan ? v.DoneSteps + " of " + v.Total + " steps done" : Plural(v.DoneSteps, "step") + " done";
            if (v.FailedSteps > 0) t += ", " + v.FailedSteps + " failed";
            t += SkippedTail(v.SkippedSteps, v.UnreportedSteps);
            int left = v.Total - v.DoneSteps - v.FailedSteps;
            if (stopped && v.HasPlan && left > 0) t += ", " + left + " not run";
            return t + ".";
        }

        // ", 6 skipped, 1 not reported": the steps that did not run, and those the run went past without a word.
        public static string SkippedTail(int skipped, int unreported)
        {
            string t = "";
            if (skipped - unreported > 0) t += ", " + (skipped - unreported) + " skipped";
            if (unreported > 0) t += ", " + unreported + " not reported";
            return t;
        }

        // The right side of a group's header.
        public static string GroupLine(TsGroup g)
        {
            return GroupLine(g, false);
        }

        // ended: the task sequence is over, so what is left did not run.
        public static string GroupLine(TsGroup g, bool ended)
        {
            int n = g.Steps.Count - g.Skipped;
            string skipped = SkippedTail(g.Skipped, g.Unreported);
            string t;
            if (g.NoTotal) t = g.Done + " done" + (g.Failed > 0 ? " \u00b7 " + g.Failed + " failed" : "") + skipped;
            else if (g.Failed > 0) t = g.Done + " of " + n + " done \u00b7 " + g.Failed + " failed" + skipped;
            else if (g.Left == 0)
            {
                if (g.Done == 0) t = g.Skipped > 0 ? skipped.Substring(2) : Plural(g.Items.Count, "item");
                else
                {
                    t = g.Done + " done" + skipped;
                    string d = g.Took.HasValue ? Txt.DurationShort(g.Took) : "";
                    if (d.Length > 0) t += " \u00b7 " + d;
                }
            }
            else if (g.Done == 0 && !g.HasCurrent) t = g.Left + (ended ? " not run" : " to go") + skipped;
            else t = g.Done + " of " + n + " done" + skipped;
            return g.Continued ? "continued \u00b7 " + t : t;
        }

        // ---------- rows ----------

        // Only a step that is known skipped is hidden. A step the run merely went past stays a row.
        static bool HiddenWhenSkipped(Item i)
        {
            return KnownSkipped(i);
        }

        // The rows of a group. Skipped steps are left out unless showSkipped, and one line says how many. The name of a nested
        // group comes before its first step that shows.
        public static List<TsRow> Rows(TsView v, TsGroup g, bool showSkipped, out int hidden)
        {
            List<TsRow> rows = new List<TsRow>();
            hidden = 0;
            string shown = "";
            foreach (Item i in g.Items)
            {
                if (!showSkipped && HiddenWhenSkipped(i)) { if (IsStep(i)) hidden++; continue; }
                string sub;
                v.SubPath.TryGetValue(i, out sub);
                sub = sub ?? "";
                int depth;
                v.Depth.TryGetValue(i, out depth);
                if (sub.Length > 0 && !IsPrefix(sub, shown))
                {
                    // Only the part of the path that the lines above have not said.
                    string[] parts = sub.Split(new string[] { PathSep }, StringSplitOptions.None);
                    string[] old = shown.Length == 0 ? new string[0] : shown.Split(new string[] { PathSep }, StringSplitOptions.None);
                    int same = 0;
                    while (same < parts.Length - 1 && same < old.Length && string.Equals(parts[same], old[same], StringComparison.OrdinalIgnoreCase)) same++;
                    TsRow h = new TsRow();
                    h.Kind = TsRow.SubHead;
                    h.Text = string.Join(PathSep, parts, same, parts.Length - same);
                    h.Indent = same;
                    rows.Add(h);
                }
                shown = sub;
                TsRow r = new TsRow();
                r.Item = i;
                r.Indent = depth;
                rows.Add(r);
            }
            if (hidden > 0)
            {
                TsRow h = new TsRow();
                h.Kind = TsRow.Hidden;
                h.Text = HiddenText(hidden);
                rows.Add(h);
            }
            return rows;
        }

        // "a › b" is at or above "a › b › c" and "a › b".
        static bool IsPrefix(string path, string of)
        {
            if (path.Length > of.Length) return false;
            if (!of.StartsWith(path, StringComparison.OrdinalIgnoreCase)) return false;
            return of.Length == path.Length || of.Substring(path.Length).StartsWith(PathSep, StringComparison.Ordinal);
        }

        public const string ShowSkipped = "Show skipped", HideSkipped = "Hide skipped";

        public static string HiddenText(int n)
        {
            return n + (n == 1 ? " skipped step hidden" : " skipped steps hidden");
        }

        public const string ShownText = "Skipped steps are shown";

        // The row of a step: the chip says Now or Probably now for the current step, the right column how long a finished
        // step took, and the line under the name when it ended.
        public static WatchHead.ItemRow Row(TsView v, Item i, DateTime nowUtc, AppLayout layout)
        {
            WatchHead.ItemRow r = WatchHead.Row(i, nowUtc, layout);
            int depth;
            if (v.Depth.TryGetValue(i, out depth)) r.Indent = depth;
            // The tile already says STEP: the line under the name is for what is worth knowing.
            string kind = IsStep(i) ? "" : ExpectedApps.KindText(i);
            if (i == v.Current)
            {
                r.Now = true;
                r.Level = WatchHead.Running;
                if (v.Known)
                {
                    r.Chip = NowChip + (ItemClock.ShowPercent(i) ? " \u00b7 " + i.Percent.Value.ToString(CultureInfo.InvariantCulture) + " %" : "");
                    int apps;
                    bool byApps = !States.IsActive(i.State);
                    v.Apps.TryGetValue(i, out apps);
                    r.Sub = Join(kind, byApps || apps > 0 ? "installing its applications, " + apps + " done" : States.Label(i.State).ToLowerInvariant());
                    // A step that has not said when it started runs since the step before it ended.
                    string since = v.LastReportUtc.HasValue && nowUtc > v.LastReportUtc.Value ? Txt.DurationShort(nowUtc - v.LastReportUtc.Value) : "";
                    r.Time = v.FromMessages ? since : ItemClock.Running(i, nowUtc) ?? since;
                }
                else
                {
                    r.Chip = ProbablyChip;
                    r.Sub = Join(kind, "next after the last step that reported");
                    r.Time = v.LastReportUtc.HasValue && nowUtc > v.LastReportUtc.Value ? Txt.DurationShort(nowUtc - v.LastReportUtc.Value) : "";
                }
                return r;
            }
            if (i.State == State.Skipped)
            {
                bool off = IsOff(i);
                bool unreported = Unreported(i);
                if (off) r.Chip = "Disabled";
                else if (unreported) { r.Chip = UnreportedChip; r.Level = WatchHead.Quiet; }
                r.Sub = Join(kind, off ? "switched off in the task sequence" : unreported ? "the run went past it without a status message" : i.Get(GroupSkipKey) != null ? "its group was skipped" : "its condition was not met");
                r.Time = "";
                r.Quiet = true;
                return r;
            }
            if (i.State == State.Pending || i.State == State.Unknown)
            {
                r.Sub = kind;
                r.Time = "";
                r.Quiet = !v.Ended;
                return r;
            }
            if (Ended(i))
            {
                TimeSpan took;
                if (v.Took.TryGetValue(i, out took)) r.Time = Txt.DurationShort(took);
                string when = "ended " + Txt.LocalTime(EndOf(i)).Substring(0, 5);
                r.Sub = i.State == State.Failed ? Join(kind, "failed " + Txt.LocalTime(EndOf(i)).Substring(0, 5) + (i.WentOn ? ", the task sequence went on" + (i.ExitCode.HasValue && i.ExitCode.Value != 0 ? " \u00b7 " + Errors.Short(i.ExitCode) : "") : "")) : Join(kind, i.State == State.WaitingReboot ? "needs a restart" : when);
                return r;
            }
            r.Sub = Join(kind, States.Label(i.State).ToLowerInvariant());
            return r;
        }

        // The classic list and its details: the words of the state pill for the step that runs now, or null for any other
        // item. "Now" for a step that is seen running (read from smsts.log on the device, or known by the applications it
        // installed), with its percentage when it has one, as its row in the new layout says; "Probably now" for a step that
        // is only worked out.
        public static string NowText(TsView v, Item i)
        {
            if (v == null || i == null || i != v.Current) return null;
            if (!v.Known) return ProbablyChip;
            return NowChip + (ItemClock.ShowPercent(i) ? " \u00b7 " + i.Percent.Value.ToString(CultureInfo.InvariantCulture) + " %" : "");
        }

        // The classic list: the time of an item, with seconds. A step known from status messages has the time from the end of
        // the step before it; the step that probably runs has the time since the last step reported.
        public static string ListTime(TsView v, Item i, DateTime nowUtc)
        {
            string own = ItemClock.ListTime(i, nowUtc);
            if (v == null || i == null || !v.Has(i)) return own;
            if (i == v.Current && (!v.Known || v.FromMessages)) return v.LastReportUtc.HasValue && nowUtc > v.LastReportUtc.Value ? Txt.Duration(nowUtc - v.LastReportUtc.Value) : "";
            if (i.State == State.Pending || i.State == State.Unknown || i.State == State.Skipped) return IsStep(i) ? "" : own;
            TimeSpan t;
            if (v.FromMessages && v.Took.TryGetValue(i, out t)) return Txt.Duration(t);
            return own;
        }

        // The chosen row moves to the step that runs now only while it still stands on the row that was chosen for the person
        // (followed), and that row is in the window. Never after the person picked a row (picked), when a row was asked for
        // (asked), while the keys stand on a header or a line (keysOnRow false), or after they scrolled the row out of sight:
        // then the choice and the list stay where they put them, and following goes on when that row is in sight again.
        public static bool Follows(bool picked, bool asked, string selected, string followed, string current, bool keysOnRow, bool selectedInSight)
        {
            if (picked || asked || !keysOnRow || !selectedInSight) return false;
            if (current == null || selected == null || followed == null) return false;
            return selected == followed && current != selected;
        }

        // Whether the list scrolls to a row that a refresh chose. In a task sequence the choice moves by itself from step to
        // step and from group to group, so the list scrolls only when the row it leaves was in the window (or there was none,
        // or the row was asked for): a list the person scrolled away from the running step stays where they put it.
        public static bool MayScroll(bool taskSequence, bool asked, bool hadRow, bool leftRowInSight)
        {
            return !taskSequence || asked || !hadRow || leftRowInSight;
        }

        static string Join(string a, string b)
        {
            return string.IsNullOrEmpty(a) ? b : string.IsNullOrEmpty(b) ? a : a + " \u00b7 " + b;
        }

        // What the details say of the step that probably runs now: why "probably". Null when the usual words are right.
        public static string Explain(TsView v, Item i, DateTime nowUtc, string usual)
        {
            if (v == null || i == null || !v.Has(i)) return null;
            // The words of a finding or a verdict stay.
            // "Skipped." is all the usual words know of a step the run went past: nothing says that it was skipped.
            bool onlyState = Unreported(i) && usual == States.Label(State.Skipped) + ".";
            if (!onlyState && !string.IsNullOrEmpty(usual) && !usual.StartsWith("It finished", StringComparison.Ordinal) && !usual.StartsWith("Waiting", StringComparison.Ordinal)) return null;
            if (i == v.Current && !v.Known)
            {
                string ago = v.LastReportUtc.HasValue && nowUtc > v.LastReportUtc.Value ? Txt.DurationShort(nowUtc - v.LastReportUtc.Value) + " ago" : null;
                string last = v.Last != null ? "The last step that reported, " + v.Last.DisplayName + ", ended " + (ago ?? "just now") + "." : "No step has reported yet.";
                return "Probably running now. A status message comes only when a step has ended. " + last + " This is the next step in the task sequence, unless its condition skips it.";
            }
            if (i == v.Current && v.Known && !States.IsActive(i.State))
            {
                int apps;
                v.Apps.TryGetValue(i, out apps);
                return "Running now: it has installed " + apps + (apps == 1 ? " application" : " applications") + " from its list so far. A status message comes for each application that ended, not for the one that is being installed.";
            }
            if (Unreported(i)) return UnreportedText;
            return null;
        }

        public const string UnreportedText = "No status message came for this step, and a later step has reported. It was skipped, or its message is late or lost: nothing says which.";
        public const string NotYetText = "Not reported yet. A status message comes when the step has ended.";

        // What the classic details say of a step that has said nothing itself, instead of a time it was last heard of: why it
        // is probably the one that runs, that the run went past it, that it is switched off, or that its turn has not come.
        // Null for a step that reported and for anything that is not a step of the task sequence.
        public static string Unheard(TsView v, Item i, DateTime nowUtc)
        {
            if (v == null || i == null || !v.Has(i) || !IsStep(i) || Reported(i)) return null;
            string why = Explain(v, i, nowUtc, null);
            if (why != null) return why;
            if (IsOff(i)) return "Switched off in the task sequence: it does not run.";
            if (i.Get(GroupSkipKey) != null) return "Its group was skipped, so it did not run.";
            if (i.State == State.Pending || i.State == State.Unknown) return v.Ended ? "The task sequence ended before this step." : NotYetText;
            return null;
        }
    }
}
