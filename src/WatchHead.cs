namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Text;

    // The words of Watch in the new layout: the line over the page, the head card, the phase cards and the rows of the
    // items list. No controls: the new Watch controls only draw what is made here from the same session.
    // What the new Watch controls read from the window each second: the session and how it is watched. Made by the window
    // (MainForm) from the engine and the hero card; nothing here reads a device.
    public sealed class V3WatchState
    {
        public Session S;
        public string Mode, ModeText, Customer, Computer;
        public bool Watching, CanWatch, NewsStopped;
        public bool IntuneKnown, DiagShown, LiveShown;
        public DateTime? LastUpdateUtc;
        public DateTime NowUtc;
        public State Overall;
        // The share done, 0 to 1, as the hero card has it.
        public double Progress;
        public string Elapsed;
        public HeroText Words;
        public string[] Facts;
    }

    public static class WatchHead
    {
        // 0 quiet, 1 good, 2 running, 3 bad, 4 warning. The colours of the chips and the dots.
        public const int Quiet = 0, Good = 1, Running = 2, Bad = 3, Warn = 4;

        // "Watching \u00b7 updated 4 s ago", "Paused \u00b7 updated 2 min ago", "Not watching", "Saved session", "Demo data".
        // A PC that is watched says "Watching this PC".
        public static string Status(string mode, bool watching, DateTime? lastUpdateUtc, DateTime nowUtc)
        {
            if (mode == Modes.File) return "Saved session";
            if (mode == Modes.Folder) return "Log folder";
            if (mode == Modes.Demo && !watching) return "Demo data";
            string updated = lastUpdateUtc.HasValue && lastUpdateUtc.Value > DateTime.MinValue ? "updated " + Ago(lastUpdateUtc.Value, nowUtc) : null;
            if (watching)
            {
                string lead = mode == Modes.Live ? "Watching this PC" : "Watching";
                return updated != null ? lead + " \u00b7 " + updated : lead + " \u00b7 reading\u2026";
            }
            if (updated != null) return "Paused \u00b7 " + updated;
            return "Not watching";
        }

        // "4 s ago": seconds count here, the line shows that the reading is alive.
        public static string Ago(DateTime utc, DateTime nowUtc)
        {
            TimeSpan d = nowUtc - utc;
            if (d.TotalSeconds < 2) return "just now";
            return Txt.Ago(utc, nowUtc.AddSeconds(0)) == "just now" ? ((int)d.TotalSeconds).ToString(CultureInfo.InvariantCulture) + " s ago" : Txt.Ago(utc, nowUtc);
        }

        // The state the dot of the line shows: good while watching, quiet otherwise.
        public static int StatusLevel(string mode, bool watching)
        {
            return watching && mode != Modes.File && mode != Modes.Folder ? Good : Quiet;
        }

        // The button beside the line: "Pause" while watching, else "Watch". Nothing to watch in a saved session.
        public static string ButtonText(string mode, bool watching)
        {
            return watching ? "Pause" : "Watch";
        }

        public static bool CanWatch(string mode)
        {
            return mode != Modes.File && mode != Modes.Folder && mode != Modes.Demo;
        }

        // "Contoso / CONTOSO-LT0433": the customer, or where the device comes from, then the device.
        public static string Crumb(string customer, string mode, string computer)
        {
            string where = !string.IsNullOrEmpty(customer) ? customer : !string.IsNullOrEmpty(mode) ? mode : "This PC";
            return where + " / " + (computer ?? "");
        }

        // The facts of the device as chips: "Autopilot \u00b7 Contoso laptops" is two facts in the header and one chip here.
        public static string[] Facts(string mode, bool withMode, string kind, string profile, string user, string os, DateTime? firstUtc)
        {
            List<string> l = new List<string>();
            if (withMode && !string.IsNullOrEmpty(mode)) l.Add(mode);
            if (!string.IsNullOrEmpty(kind)) l.Add(!string.IsNullOrEmpty(profile) ? kind + " \u00b7 " + profile : kind);
            else if (!string.IsNullOrEmpty(profile)) l.Add(profile);
            if (!string.IsNullOrEmpty(user)) l.Add(user);
            if (!string.IsNullOrEmpty(os)) l.Add(os);
            if (firstUtc.HasValue) l.Add("started " + Txt.Local(firstUtc.Value));
            return l.ToArray();
        }

        // What changes the lists and the cards: the items with their states and progress, the findings, how it is
        // watched. Equal signatures mean nothing needs to be built again.
        public static string Signature(V3WatchState w)
        {
            if (w == null || w.S == null) return "none";
            Session s = w.S;
            System.Text.StringBuilder b = new System.Text.StringBuilder();
            b.Append(w.Mode).Append('|').Append(w.Watching).Append('|').Append(w.Overall).Append('|').Append((int)Math.Round(w.Progress * 100)).Append('|').Append(w.Elapsed);
            b.Append('|').Append(s.Computer).Append('|').Append(s.Items.Count).Append('|').Append(s.Findings.Count).Append('|').Append(s.Events.Count);
            if (w.Words != null) b.Append('|').Append(w.Words.Lead).Append('|').Append(w.Words.StateWords);
            foreach (Item i in s.Items) b.Append(';').Append(i.Key).Append(':').Append((int)i.State).Append(':').Append(i.Percent).Append(':').Append(i.ExitCode).Append(':').Append(i.Verdict != null ? i.Verdict.Code : "");
            return b.ToString();
        }

        // ---------- the head card ----------

        public static string Kicker(State overall, string elapsed)
        {
            string word = overall == State.Failed ? "FAILED" : overall == State.Succeeded ? "DONE" : overall == State.Installing ? "IN PROGRESS" : overall == State.Pending ? "WAITING" : "NO NEWS";
            return string.IsNullOrEmpty(elapsed) ? word : word + " \u00b7 " + elapsed.ToUpperInvariant();
        }

        // The state of the whole deployment, as Bind works it out.
        public static State Overall(Session s, bool newsStopped)
        {
            if (newsStopped) return State.Unknown;
            // The same layout as the strip and the groups: an expected app that has not shown, a required app not seen on a
            // finished deployment and an app only offered in Company Portal are not items of the deployment.
            AppLayout layout = AppPlace.Of(s, DateTime.UtcNow);
            int total = 0, complete = 0;
            foreach (Phase p in layout.Phases)
                foreach (Item i in p.Items)
                {
                    total++;
                    if (TsOutcome.Settled(s, i)) complete++;
                }
            if (s.CountActive > 0) return State.Installing;
            // The result of the task sequence decides about its steps: one it went past does not make the run a failure.
            if (TsOutcome.HasFailure(s)) return State.Failed;
            // Between two steps of a task sequence nothing runs and every step seen is done: it waits, it has not ended.
            if (TsOutcome.Between(s)) return State.Pending;
            if (total > 0 && complete == total) return State.Succeeded;
            if (total > 0) return State.Pending;
            // Nothing was set up on the device, and an event says why.
            if (FindingsEnroll.Blocks(s) != null) return State.Failed;
            return State.Unknown;
        }

        // The state of the compact strip of the classic window: a failure first, then the rule of the head card (an expected app
        // that has not shown does not hold it open), and Waiting while nothing is known yet.
        public static State StripState(Session s)
        {
            if (TsOutcome.HasFailure(s)) return State.Failed;
            State o = Overall(s, false);
            return o == State.Unknown ? State.Pending : o;
        }

        // The title of the card: the first failed item, the item running now, or what the whole is.
        public static string Title(Session s, State overall)
        {
            if (overall == State.Failed)
            {
                Item f = FirstFailed(s);
                if (f == null && s.Items.Count == 0 && FindingsEnroll.Blocks(s) != null) return FindingsEnroll.Blocks(s).Title;
                if (f != null && f.Key == SccmFeed.RunKey) return "The task sequence failed";
                if (f != null) return ExpectedApps.TitleOf(f) + " failed";
                return TsOutcome.Failed(s) ? "The task sequence failed" : "The deployment failed";
            }
            if (overall == State.Installing)
            {
                return WatchSummary.HeadTitle(s, overall);
            }
            if (overall == State.Succeeded) return "Deployment finished" + (TsOutcome.Passed(s) > 0 ? ", " + TsOutcome.PassedText(s) : "");
            if (overall == State.Pending)
            {
                if (TsOutcome.Between(s))
                {
                    Item last = TsOutcome.LastStep(s);
                    return TsOutcome.BetweenText + (last != null ? " \u00b7 last: " + last.DisplayName : "");
                }
                // Only Intune's report is missing, or a restart: say what it waits for (the words of Overview).
                foreach (Item i in s.Items)
                {
                    Verdict v = VerdictOf(i);
                    if (v == null) continue;
                    if (v.Code == VerdictCodes.InstalledWaiting || v.Code == VerdictCodes.CspRetrying) return "Waiting for Intune: " + i.DisplayName;
                    if (v.Code == VerdictCodes.WaitsForRestart) return "Waiting for a restart: " + i.DisplayName;
                }
                return "Waiting for the next item";
            }
            return "No news yet";
        }

        public static Item FirstFailed(Session s)
        {
            Item best = null, passed = null;
            foreach (Item i in s.Items)
            {
                if (i.State != State.Failed) continue;
                // A step the task sequence went past is not what stopped it.
                if (TsOutcome.WentOn(s, i)) { if (passed == null || i.LastUtc < passed.LastUtc) passed = i; continue; }
                if (best == null || i.LastUtc < best.LastUtc) best = i;
            }
            if (best == null && TsOutcome.Failed(s)) return null;
            return best ?? passed;
        }

        // "Platform script, exit code 8. 56 of 68 items done; 11 were still waiting when it stopped."
        public static string Line(Session s, State overall)
        {
            AppLayout layout = AppPlace.Of(s, DateTime.UtcNow);
            ItemCounts n = ItemCounts.Of(s, layout);
            int total = n.Total, done = n.Done, waiting = n.Waiting, failedItems = n.Failed;
            TsView ts = TsWatch.Of(s, DateTime.UtcNow);
            bool onlyTs = ts.Is && ts.Steps.Count > 0;
            foreach (Item i in s.Items)
            {
                // Not items of the deployment: placeholders, apps only offered in Company Portal, a duplicate of the registry.
                if (i.Expected || layout.Available.Contains(i) || layout.Duplicates.ContainsKey(i)) continue;
                // Nor is the item that stands for the whole task sequence.
                if (i == layout.HiddenRun) continue;
                if (!ts.Has(i)) onlyTs = false;
            }
            if (total == 0)
            {
                Finding why = FindingsEnroll.Blocks(s);
                return why != null ? why.Message + (why.Hint != null ? " What to do is on the Findings tab." : "") : "Nothing has been seen on this device yet.";
            }
            List<string> parts = new List<string>();
            if (overall == State.Failed)
            {
                Item f = FirstFailed(s);
                if (f != null)
                {
                    string what = f.Kind ?? "Item";
                    parts.Add(f.ExitCode.HasValue && f.ExitCode.Value != 0 ? what + ", " + Errors.Describe(f.ExitCode.Value) + "." : what + " failed.");
                }
            }
            if (onlyTs)
            {
                // A session that is only a task sequence counts its steps, without the skipped ones, as the headline does.
                parts.Add(TsWatch.Counts(ts, overall == State.Failed));
                return string.Join(" ", parts.ToArray());
            }
            string count = done + " of " + total + " items done";
            if (failedItems > 0 && overall != State.Failed) count += "; " + failedItems + " failed";
            if (waiting > 0 && overall == State.Failed) count += "; " + waiting + " " + (waiting == 1 ? "was" : "were") + " still waiting when it stopped";
            else if (waiting > 0) count += "; " + waiting + " waiting";
            // Apps the device has not shown are told, not counted as items.
            int notSeen = layout.NotSeen.Count;
            if (notSeen > 0 && overall != State.Installing && overall != State.Pending)
                count += "; " + notSeen + " required " + (notSeen == 1 ? "app" : "apps") + " not seen on the device";
            int yet = layout.Waiting.Count;
            if (yet > 0 && overall != State.Installing && overall != State.Pending)
                count += "; " + yet + " expected " + (yet == 1 ? "app" : "apps") + " not on the device yet";
            parts.Add(count + ".");
            return string.Join(" ", parts.ToArray());
        }

        // The same with the session: a deployment that is done with a step the task sequence went past is not plain green.
        public static int OverallLevel(Session s, State overall, bool noNumber)
        {
            int l = OverallLevel(overall, noNumber);
            return l == Good && TsOutcome.Passed(s) > 0 ? Warn : l;
        }

        public static int OverallLevel(State overall, bool noNumber)
        {
            if (noNumber) return Quiet;
            return overall == State.Failed ? Bad : overall == State.Succeeded ? Good : overall == State.Installing ? Running : Quiet;
        }

        // ---------- phase cards ----------

        public sealed class PhaseCard
        {
            public string Key, Name, Sub;
            public int Level;
            public double Percent;
            public State State;
        }

        // "14 of 15 \u00b7 21 min", "2 of 3 \u00b7 1 failed", "1 of 1", "10 of 10 \u00b7 9 min \u00b7 1 not seen".
        public static List<PhaseCard> Phases(Session s, DateTime nowUtc)
        {
            return Phases(s, nowUtc, AppPlace.Of(s, nowUtc));
        }

        // The same on a layout: the cards are the layout's phases, in its order.
        public static List<PhaseCard> Phases(Session s, DateTime nowUtc, AppLayout layout)
        {
            List<PhaseCard> l = new List<PhaseCard>();
            if (layout == null) return l;
            foreach (Phase p in layout.Phases)
            {
                PhaseCard c = new PhaseCard();
                c.Key = p.Key;
                c.Name = p.Name;
                c.State = p.State;
                int total = p.Items.Count;
                int failed = p.FailedCount;
                string sub = p.Done + " of " + total;
                if (failed > 0) sub += " \u00b7 " + failed + " failed";
                else
                {
                    TimeSpan? d = layout.Duration(p, nowUtc);
                    if (d.HasValue && d.Value.TotalSeconds >= 1 && p.State != State.Pending && p.State != State.Unknown) sub += " \u00b7 " + Txt.DurationShort(d);
                }
                int notSeen = layout.NotSeenIn(p.Key);
                if (notSeen > 0) sub += " \u00b7 " + notSeen + " not seen";
                c.Sub = sub;
                c.Percent = Math.Round(p.Progress * 100);
                c.Level = failed > 0 ? (p.State == State.Failed ? Bad : Warn) : p.State == State.Succeeded || p.State == State.WaitingReboot ? Good : p.State == State.Installing ? Running : Quiet;
                l.Add(c);
            }
            return l;
        }

        // ---------- items ----------

        public sealed class ItemRow
        {
            public string Key, Icon, Name, Sub, Chip, Time;
            // A small tag after the name, for example "after setup".
            public string Tag;
            public int Level;
            public bool Failed;
            // The step of a task sequence that runs now, or probably does.
            public bool Now;
            // A row that waits its turn or was skipped: its name is drawn softer.
            public bool Quiet;
            // How deep in nested task sequence groups: the row is drawn that far in.
            public int Indent;
        }

        // The width the first part of "Contoso / CONTOSO-LT0417" gets in a crumb of the given width: all of it while both
        // parts fit (a short device name left "This PC" cut to "This P" at half the width). When they do not fit, at most
        // half, and at most what the device name leaves, but never under least. device -1: there is no second part.
        public static int CrumbRoot(int root, int device, int width, int separator, int least)
        {
            if (device < 0) return Math.Min(root, Math.Max(least, width));
            if (root + separator + device <= width) return root;
            int w = Math.Min(root, Math.Max(least, (width - separator) / 2));
            return Math.Min(w, Math.Max(least, width - device - separator));
        }

        public static string Icon(string kind)
        {
            switch (kind)
            {
                case Kinds.Script: return "PS";
                case Kinds.Win32App: case Kinds.MsiApp: case Kinds.StoreApp: case Kinds.Application: return "APP";
                case Kinds.Policy: return "POL";
                case Kinds.Certificate: return "CRT";
                case Kinds.Profile: return "PRF";
                case Kinds.Step: return "STEP";
                case Kinds.Package: return "PKG";
                case Kinds.Update: return "UPD";
                case Kinds.Content: return "DL";
                case Kinds.Enrollment: return "ENR";
                case Kinds.Agent: return "AGT";
                case Kinds.Office: return "O365";
                case Kinds.Esp: return "ESP";
                case Kinds.Restart: return "RST";
            }
            if (string.IsNullOrEmpty(kind)) return "?";
            string k = kind.Replace(" ", "").ToUpperInvariant();
            return k.Length > 3 ? k.Substring(0, 3) : k;
        }

        public static int ChipLevel(State st)
        {
            switch (st)
            {
                case State.Succeeded: return Good;
                case State.Failed: return Bad;
                case State.WaitingReboot: return Warn;
                case State.Downloading: case State.Installing: case State.Detecting: return Running;
                default: return Quiet;
            }
        }

        // The verdict of an item when it still describes the item: the state it asked for is the state the item has.
        public static Verdict VerdictOf(Item i)
        {
            Verdict v = i != null ? i.Verdict : null;
            return v != null && v.State == i.State ? v : null;
        }

        public static int ChipLevel(Item i)
        {
            if (ExpectedApps.NotSeen(i) || AppGroups.Idle(i)) return Quiet;
            Verdict v = VerdictOf(i);
            if (v == null && i.WentOn && i.State == State.Failed) return Warn;
            return v != null ? v.Level : ChipLevel(i.State);
        }

        // The state word of an attempt in the attempt list. The newest attempt of an item with a verdict says what the sources
        // said about it: a run reported as failed that did not fail, an install that is only waited for.
        public static string AttemptState(Item i, Attempt a)
        {
            string word = States.Label(a.State);
            Verdict v = VerdictOf(i);
            if (v == null || a != i.Current) return word;
            if (a.State == State.Failed && (v.Code == VerdictCodes.DoneWithNote || v.Code == VerdictCodes.ReportedFailedNoError)) return "Reported failed";
            if (v.State == State.Pending && States.IsActive(a.State)) return "Waiting";
            if (v.State == State.Succeeded && a.State != State.Succeeded && a.State != State.Failed) return "Done";
            return word;
        }

        // "Done", "Failed \u00b7 8", "Waiting", "Installing 42 %", "Installed \u00b7 Intune waiting". The chip of a verdict wins.
        public static string Chip(Item i)
        {
            Verdict v = VerdictOf(i);
            if (v != null && !string.IsNullOrEmpty(v.Chip)) return v.Chip;
            if (ExpectedApps.NotSeen(i)) return ExpectedApps.NotSeenText;
            string notYet = ExpectedApps.ChipOf(i);
            if (notYet != null) return notYet;
            if (AppGroups.Idle(i)) return "Available";
            if (i.State == State.Failed && i.WentOn) return TsOutcome.Chip;
            if (i.State == State.Failed && i.ExitCode.HasValue && i.ExitCode.Value != 0) return "Failed \u00b7 " + Errors.Short(i.ExitCode);
            if (States.IsActive(i.State) && ItemClock.ShowPercent(i)) return States.Label(i.State) + " " + i.Percent.Value.ToString(CultureInfo.InvariantCulture) + " %";
            return States.Label(i.State);
        }

        // "Script \u00b7 finished: success", "Script \u00b7 finished: success \u00b7 note", "Win32 app \u00b7 required \u00b7 usually 4 min".
        public static string Sub(Item i, DateTime nowUtc)
        {
            List<string> l = new List<string>();
            // An app that Intune gave another name than the device shows its own name here, after the Intune name in the title.
            if (ExpectedApps.Renamed(i)) l.Add(i.DisplayName);
            string kind = ExpectedApps.KindText(i);
            if (!string.IsNullOrEmpty(kind)) l.Add(kind);
            if (ExpectedApps.NotSeen(i)) l.Add("required, not seen");
            else if (i.Expected) l.Add("not on the device yet");
            Verdict v = VerdictOf(i);
            if (v != null && !string.IsNullOrEmpty(v.Sub))
            {
                l.Add(v.Sub);
                return string.Join(" \u00b7 ", l.ToArray());
            }
            switch (i.State)
            {
                case State.Succeeded: l.Add("finished: success"); break;
                case State.Failed: l.Add(i.WentOn ? "finished: failed, the task sequence went on" : "finished: failed"); break;
                case State.WaitingReboot: l.Add("needs a restart"); break;
                case State.Downloading: l.Add("downloading"); break;
                case State.Installing: l.Add("installing"); break;
                case State.Detecting: l.Add("detecting"); break;
                case State.Skipped: l.Add("skipped"); break;
                case State.NotApplicable: l.Add("not applicable"); break;
            }
            return string.Join(" \u00b7 ", l.ToArray());
        }

        public static string Time(Item i, DateTime nowUtc)
        {
            return ItemClock.TimeText(i, nowUtc) ?? "\u2013";
        }

        public static ItemRow Row(Item i, DateTime nowUtc)
        {
            return Row(i, nowUtc, null);
        }

        // The same with the layout: an app that installed after its phase ended gets the tag "after setup".
        public static ItemRow Row(Item i, DateTime nowUtc, AppLayout layout)
        {
            ItemRow r = new ItemRow();
            if (layout != null && layout.AfterSetup.Contains(i)) r.Tag = AppPlace.AfterSetupTag;
            r.Key = i.Key;
            r.Icon = Icon(i.Kind);
            r.Name = ExpectedApps.TitleOf(i);
            r.Sub = Sub(i, nowUtc);
            r.Chip = Chip(i);
            r.Level = ChipLevel(i);
            r.Time = Time(i, nowUtc);
            r.Failed = i.State == State.Failed && !i.WentOn;
            return r;
        }

        // "2 of 3 done \u00b7 1 failed", the right side of a phase's heading line.
        public static string PhaseLine(Phase p)
        {
            string t = p.Done + " of " + p.Items.Count + " done";
            int f = p.FailedCount;
            return f > 0 ? t + " \u00b7 " + f + " failed" : t;
        }

        // ---------- what happened, what to do ----------

        public sealed class Explain
        {
            public string Where, Title, What, Todo;
            public bool Bad;
        }

        // The side card of an item: the top line ("Platform script \u00b7 id"), the name, what happened and what to do. The
        // words come from the findings of the item; without one a failed item gets its exit code, and a running one how long.
        public static Explain Of(Session s, Item i, DateTime nowUtc)
        {
            Explain e = new Explain();
            List<string> where = new List<string>();
            string kindText = ExpectedApps.KindText(i);
            if (!string.IsNullOrEmpty(kindText)) where.Add(kindText);
            if (!string.IsNullOrEmpty(i.Key) && i.Key.Length > 8 && IsGuid(i.Key)) where.Add(i.Key);
            e.Where = string.Join(" \u00b7 ", where.ToArray());
            e.Title = ExpectedApps.TitleOf(i);
            e.Bad = i.State == State.Failed && !i.WentOn;
            Finding f = null;
            foreach (Finding x in s.Findings)
            {
                if (x.ItemKey != i.Key) continue;
                if (f == null || x.Severity > f.Severity) f = x;
            }
            Verdict v = VerdictOf(i);
            if (v != null && v.State != State.Failed && !string.IsNullOrEmpty(v.What))
            {
                // What the sources said and why they differ; a failure keeps the words of its finding.
                e.What = v.What + (string.IsNullOrEmpty(v.Why) ? "" : " " + v.Why);
                e.Todo = v.Todo;
            }
            else if (f != null)
            {
                e.What = f.Message;
                e.Todo = f.Hint;
            }
            if (ExpectedApps.NotSeen(i))
            {
                e.What = NotSeenWords(s, i);
                e.Todo = "Look at the app's assignment and its install status for this device in Intune (Open in Intune), and sync the device.";
                return e;
            }
            string waiting = i.State == State.Pending || i.State == State.Unknown ? WaitingSentence(i, nowUtc) : null;
            if (!string.IsNullOrEmpty(e.What) && waiting != null && v != null) e.What += " " + waiting;
            if (string.IsNullOrEmpty(e.What))
            {
                if (i.State == State.Failed)
                    e.What = i.ExitCode.HasValue && i.ExitCode.Value != 0 ? "It failed with " + Errors.Describe(i.ExitCode.Value) + "." : "It failed.";
                else if (States.IsActive(i.State))
                {
                    // "Installing for 2 min." Never "100 %" for an item that is not done, and never "for 0 s".
                    string run = ItemClock.Running(i, nowUtc);
                    e.What = States.Label(i.State) + (ItemClock.ShowPercent(i) ? ", " + i.Percent.Value.ToString(CultureInfo.InvariantCulture) + " %," : "") + (run != null ? " for " + run : "") + ".";
                    if (i.Kind == Kinds.Office && v == null && !HasOfficeEvidence(i) && ItemClock.RunningTime(i, nowUtc) > TimeSpan.FromMinutes(30))
                        e.What += " " + OldAgentWords;
                }
                else if (i.State == State.Succeeded)
                {
                    string took = ItemClock.Running(i, nowUtc);
                    e.What = "It finished" + (took != null ? " in " + took : "") + ".";
                }
                else if (i.Expected) e.What = "Intune lists it for this device or its user. The device has not shown it yet, and Intune's report can be hours behind.";
                else e.What = States.Label(i.State) + "." + (waiting != null ? " " + waiting : "");
            }
            if (string.IsNullOrEmpty(e.Todo) && i.State == State.Failed)
            {
                string hint = i.ExitCode.HasValue ? Errors.HintOrOwn(i.ExitCode.Value) : null;
                e.Todo = hint ?? (i.LogFile != null ? "Open the log of this item and read the lines around the error." : null);
            }
            // A hint that begins with the cause: the cause belongs to what happened, as in the classic layout.
            if (i.State == State.Failed && !string.IsNullOrEmpty(e.Todo))
            {
                string why, todo;
                DetailText.SplitHint(e.Todo, out why, out todo);
                if (!string.IsNullOrEmpty(why) && !string.IsNullOrEmpty(todo))
                {
                    if ((e.What ?? "").IndexOf(why.TrimEnd('.'), StringComparison.OrdinalIgnoreCase) < 0) e.What = (string.IsNullOrEmpty(e.What) ? "" : e.What + " ") + "Likely why: " + why;
                    e.Todo = todo;
                }
            }
            return e;
        }

        // Why a required app may not be on a finished device.
        public static string NotSeenWords(Session s, Item i)
        {
            StringBuilder b = new StringBuilder(NotSeenLead(s, i)).Append(" Likely reasons:");
            foreach (string r in NotSeenReasons(s, i)) b.Append("\n\u2022 ").Append(r);
            return b.ToString();
        }

        // "Required for this device in the app list the device got at 13:02, but the device has not shown it."
        public static string NotSeenLead(Session s, Item i)
        {
            AssignedApp a = DeviceApps.FindIme(s, i);
            string who = RequiredFor(s, i, a);
            if (a != null && a.SeenUtc.Year > 2000)
                return "Required for " + who + " in the app list the device got at " + Txt.LocalTime(a.SeenUtc).Substring(0, 5) + ", but the device has not shown it.";
            return "Intune lists it as required for " + who + ", but the device has not shown it.";
        }

        public static string[] NotSeenReasons(Session s, Item i)
        {
            AssignedApp a = DeviceApps.FindIme(s, i);
            return new string[]
            {
                "It is only available in Company Portal for this user.",
                "A requirement rule is not met (it would then show as Not applicable).",
                "It installs later: the agent checks for apps every hour.",
                "It is not assigned anymore" + (a != null && a.SeenUtc.Year > 2000 ? " (the list is from " + Txt.LocalTime(a.SeenUtc).Substring(0, 5) + ")." : ".")
            };
        }

        // "this device", the user's name, or "this device (or its user)" when the target is not known.
        static string RequiredFor(Session s, Item i, AssignedApp a)
        {
            string t = a != null && (a.Target == AppGroups.Device || a.Target == AppGroups.User) ? a.Target : AppPlace.TargetOf(s, i);
            if (t == AppGroups.Device) return "this device";
            if (t == AppGroups.User)
            {
                string u = Who.Short(s);
                return string.IsNullOrEmpty(u) ? "the user of this device" : u;
            }
            return "this device (or its user)";
        }

        public const string OldAgentWords = "Agents before 3.0.1 do not send the Office CSP retries; update the agent to see why it waits.";

        static bool HasOfficeEvidence(Item i)
        {
            return i.Get(InfoKeys.OfficeCspTries) != null || i.Get(InfoKeys.C2RVersion) != null;
        }

        // "Waiting for 11 h 02 min, since 22:05." for an item that waits.
        static string WaitingSentence(Item i, DateTime nowUtc)
        {
            if (i.Verdict == null && !i.StartUtc.HasValue) return null;
            TimeSpan? w = ItemClock.WaitingFor(i, i.Verdict, nowUtc);
            DateTime? since = ItemClock.WaitingSince(i, i.Verdict);
            if (!w.HasValue || !since.HasValue) return null;
            return "Waiting for " + Txt.DurationShort(w) + ", since " + Txt.LocalTime(since.Value).Substring(0, 5) + ".";
        }

        static bool IsGuid(string s)
        {
            Guid g;
            return Guid.TryParse(s, out g);
        }
    }
}
