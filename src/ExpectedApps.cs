namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;

    // Where the list of expected apps comes from.
    public static class ExpectedSources
    {
        public const string Intune = "Intune";
        public const string History = "History";
        // The apps the device lists as assigned (IME app list).
        public const string Device = "Device";
    }

    // One app the deployment is expected to bring.
    public sealed class ExpectedApp
    {
        // The Intune mobile app ID, the same ID the Intune Management Extension logs. Null when the source only knows names.
        public string Id;
        public string Name;
        // Null when the source does not say: the app is then shown as "App from Intune", not as a Win32 app.
        public string Kind;
        // Office product IDs from Intune (officeSuiteApp.productIds), comma separated. Null when not read.
        public string Products;
        // AppGroups.Device or AppGroups.User when known, else null.
        public string Target;
        // AppGroups.Required or AppGroups.Uninstall.
        public string Assignment = AppGroups.Required;
        // From history: in how many of how many earlier deployments the app was seen.
        public int Seen, Of;
        // AssignedSources word for apps that come from the device; null for the other sources.
        public string Source;
        // The newest time the device listed the app.
        public DateTime SeenUtc;
    }

    // The apps a deployment is expected to bring, from Intune or from earlier deployments.
    public sealed class ExpectedSet
    {
        public string Source;
        // The earlier deployments it was made from (history).
        public int Runs;
        public DateTime ReadUtc;
        public readonly List<ExpectedApp> Apps = new List<ExpectedApp>();

        // IDs and names, so a device that only knows an app by its ID shows the name.
        public Dictionary<string, string> Names()
        {
            Dictionary<string, string> d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (ExpectedApp a in Apps) if (!string.IsNullOrEmpty(a.Id) && !string.IsNullOrEmpty(a.Name)) d[a.Id] = a.Name;
            return d;
        }

        // "Intune" or "from 5 earlier deployments".
        public string SourceText
        {
            get
            {
                if (Source == ExpectedSources.Intune) return "Intune";
                if (Source == ExpectedSources.Device) return "this device";
                return "from " + Runs.ToString(CultureInfo.InvariantCulture) + (Runs == 1 ? " earlier deployment" : " earlier deployments");
            }
        }

        // "Expected: 9 apps (Intune)".
        public string Header
        {
            get { return "Expected: " + Apps.Count.ToString(CultureInfo.InvariantCulture) + (Apps.Count == 1 ? " app" : " apps") + " (" + SourceText + ")"; }
        }
    }

    // What Detach took out of a session, to put back.
    public sealed class ExpectedHold
    {
        public readonly List<Item> Items = new List<Item>();
        public readonly List<Finding> Findings = new List<Finding>();
        // The Intune names Detach took off real items.
        public readonly List<KeyValuePair<Item, string>> Titles = new List<KeyValuePair<Item, string>>();
    }

    // Adds the apps a deployment is expected to bring, but that the device has not shown yet, to the session as waiting items,
    // so that "2 of 2" does not grow to "8 of 9" while the user apps arrive one by one. It is a separate step on top of what
    // the readers found: it runs after Finder.Run, takes its own items out again before anything is read, saved or learned,
    // and never touches the Enrollment Status Page logic. The items exist only in the viewer.
    public static class ExpectedApps
    {
        public const string KeyPrefix = "expected:";
        public const string WhyKey = "Expected";
        // Set on a real item that an expected app matched under another name: the name Intune gives the app. Viewer only.
        public const string IntuneNameKey = "Intune name";
        // Set on a placeholder whose app type Intune did not say.
        public const string KindUnknownKey = "Kind unknown";
        public const string UnknownKindText = "App from Intune";
        public const string NotYetText = "Not on the device yet";
        // The state of a placeholder once the deployment is finished: not waiting, nothing more is coming.
        public const string NotSeenText = "Not seen";
        // Set on a placeholder that is required but was not seen once the deployment is finished.
        public const string NotSeenKey = "Not seen";
        // Placeholders sort after every item a reader made.
        public const int OrderBase = 1000000;
        // With nothing new for this long a deployment that watches is taken as done.
        public static readonly TimeSpan Quiet = TimeSpan.FromMinutes(15);
        // A device that waits for a user to sign in is given this long before the apps still missing are given up.
        public static readonly TimeSpan UserWait = TimeSpan.FromMinutes(60);

        // A history source needs this share of the earlier deployments, and at least MinRuns of them.
        public const double Threshold = 0.6;
        public const int MinRuns = 2, MaxRuns = 10;

        static readonly string[] AppKinds = { Kinds.Win32App, Kinds.MsiApp, Kinds.StoreApp, Kinds.Office };

        public static string Key(ExpectedApp a)
        {
            return KeyPrefix + (string.IsNullOrEmpty(a.Id) ? "name:" + (a.Name ?? "").Trim().ToLowerInvariant() : a.Id.Trim('{', '}').ToLowerInvariant());
        }

        // ---------- what earlier deployments say ----------

        // The apps seen in at least Threshold of the newest earlier deployments, but only with MinRuns of them.
        public static ExpectedSet FromHistory(List<HistoryRun> runs)
        {
            if (runs == null) return null;
            List<HistoryRun> l = new List<HistoryRun>(runs);
            l.Sort(delegate (HistoryRun a, HistoryRun b) { return b.EndUtc.CompareTo(a.EndUtc); });
            if (l.Count > MaxRuns) l.RemoveRange(MaxRuns, l.Count - MaxRuns);
            if (l.Count < MinRuns) return null;
            Dictionary<string, int> seen = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, ExpectedApp> first = new Dictionary<string, ExpectedApp>(StringComparer.OrdinalIgnoreCase);
            foreach (HistoryRun r in l)
            {
                HashSet<string> own = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                if (r.Items == null) continue;
                foreach (HistoryValue v in r.Items)
                {
                    if (v == null || string.IsNullOrEmpty(v.Key)) continue;
                    int bar = v.Key.IndexOf('|');
                    if (bar <= 0) continue;
                    string kind = v.Key.Substring(0, bar), name = v.Key.Substring(bar + 1).Trim();
                    if (name.Length == 0 || Array.IndexOf(AppKinds, kind) < 0) continue;
                    string k = name;
                    if (!own.Add(k)) continue;
                    int n;
                    seen.TryGetValue(k, out n);
                    seen[k] = n + 1;
                    if (!first.ContainsKey(k)) first[k] = new ExpectedApp { Name = name, Kind = kind };
                }
            }
            ExpectedSet set = new ExpectedSet();
            set.Source = ExpectedSources.History;
            set.Runs = l.Count;
            foreach (KeyValuePair<string, int> kv in seen)
            {
                if (kv.Value < Math.Ceiling(Threshold * l.Count - 1e-9)) continue;
                ExpectedApp a = first[kv.Key];
                a.Seen = kv.Value;
                a.Of = l.Count;
                set.Apps.Add(a);
            }
            set.Apps.Sort(delegate (ExpectedApp a, ExpectedApp b)
            {
                int c = b.Seen.CompareTo(a.Seen);
                return c != 0 ? c : string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
            });
            return set.Apps.Count == 0 ? null : set;
        }

        // ---------- matching ----------

        static string Bare(string id)
        {
            return string.IsNullOrEmpty(id) ? null : id.Trim('{', '}').ToLowerInvariant();
        }

        // The item a reader made for this expected app, or null.
        public static Item Seen(Session s, ExpectedApp a)
        {
            return ById(s, a) ?? Fallback(s, a, null);
        }

        // By ID: the IME logs the Intune app ID, and the Office CSP key is named by the Intune app ID too when it is the same app.
        static Item ById(Session s, ExpectedApp a)
        {
            string id = Bare(a.Id);
            if (id == null) return null;
            Item k = s.Find(IntuneKeys.App(id));
            if (k != null && !k.Expected) return k;
            k = s.Find("office:" + id);
            if (k != null && !k.Expected) return k;
            foreach (Item i in s.Items)
            {
                if (i.Expected) continue;
                if (string.Equals((i.Get("ID") ?? "").Trim('{', '}'), id, StringComparison.OrdinalIgnoreCase)) return i;
                if (i.Key != null && i.Key.StartsWith("office:", StringComparison.Ordinal) && string.Equals(i.Key.Substring(7).Trim('{', '}'), id, StringComparison.OrdinalIgnoreCase)) return i;
            }
            return null;
        }

        static List<string> ProductList(string products)
        {
            List<string> l = new List<string>();
            foreach (string p in (products ?? "").Split(','))
            {
                string t = p.Trim();
                if (t.Length > 0) l.Add(t);
            }
            return l;
        }

        // 1 when the products share one, 0 when they do not, -1 when one side has none.
        static int ProductsMatch(string wanted, string have)
        {
            List<string> a = ProductList(wanted), b = ProductList(have);
            if (a.Count == 0 || b.Count == 0) return -1;
            foreach (string x in a)
                foreach (string y in b)
                    if (string.Equals(x, y, StringComparison.OrdinalIgnoreCase)) return 1;
            return 0;
        }

        // The match when no ID fits: an Office app of Intune to the Office item of the device, then the exact name.
        // An Office item is never matched to an app that Intune says is not an Office app.
        static Item Fallback(Session s, ExpectedApp a, HashSet<Item> claimed)
        {
            bool kindKnown = !string.IsNullOrEmpty(a.Kind);
            List<Item> office = new List<Item>();
            foreach (Item i in s.Items) if (!i.Expected && i.Kind == Kinds.Office) office.Add(i);
            if (office.Count > 0 && (a.Kind == Kinds.Office || (!kindKnown && OverallProgress.LooksLikeOffice(a.Name))))
            {
                if (office.Count == 1)
                {
                    Item o = office[0];
                    bool free = claimed == null || !claimed.Contains(o);
                    // The kind is not said and the name is not Office-like only when it is not asked: here it is. Products that
                    // are both known and different are another app.
                    if (free && ProductsMatch(a.Products, o.Get(InfoKeys.WantedProducts)) != 0) return o;
                }
                else if (a.Kind == Kinds.Office)
                {
                    foreach (Item o in office)
                        if ((claimed == null || !claimed.Contains(o)) && ProductsMatch(a.Products, o.Get(InfoKeys.WantedProducts)) == 1) return o;
                }
            }
            string name = (a.Name ?? "").Trim();
            if (name.Length == 0) return null;
            foreach (Item i in s.Items)
            {
                if (i.Expected || !AppGroups.IsApp(i) || (claimed != null && claimed.Contains(i))) continue;
                if (i.Kind == Kinds.Office && kindKnown && a.Kind != Kinds.Office) continue;
                if (string.Equals((i.Name ?? "").Trim(), name, StringComparison.OrdinalIgnoreCase)) return i;
            }
            return null;
        }

        // The title of an item: the name Intune gives the app when an expected app matched it, else its own name.
        public static string TitleOf(Item i)
        {
            if (i == null) return "";
            // The ESP's own step "Apps" is told apart from the Apps phase and the apps themselves.
            if (AppGroups.IsAppsStep(i)) return AppPlace.AppsStepName;
            string n = i.Get(IntuneNameKey);
            return string.IsNullOrEmpty(n) ? i.DisplayName : n;
        }

        // True when TitleOf is not the item's own name: the own name then goes to the sub line.
        public static bool Renamed(Item i)
        {
            return i != null && !string.IsNullOrEmpty(i.Get(IntuneNameKey));
        }

        // The type of an item as the rows say it: a placeholder whose type Intune did not say is "App from Intune".
        public static string KindText(Item i)
        {
            if (i == null) return null;
            if (i.Expected && i.Get(KindUnknownKey) != null) return UnknownKindText;
            return i.Kind;
        }

        // What the state of a placeholder says: "Not on the device yet" while the deployment runs, "Not seen" once it is finished.
        public static string ChipOf(Item i)
        {
            if (NotSeen(i)) return NotSeenText;
            return i != null && i.Expected && i.State == State.Pending ? NotYetText : null;
        }

        static void RemoveTitle(Item i)
        {
            i.Info.RemoveAll(delegate (Pair p) { return string.Equals(p.Key, IntuneNameKey, StringComparison.OrdinalIgnoreCase); });
        }

        // ---------- the merge ----------

        public static bool Has(Session s)
        {
            if (s == null) return false;
            foreach (Item i in s.Items) if (i.Expected) return true;
            foreach (Finding f in s.Findings) if (f.Kind == FindingKinds.ExpectedMissing) return true;
            return false;
        }

        // Takes every placeholder and its findings out of the session.
        public static ExpectedHold Detach(Session s)
        {
            ExpectedHold h = new ExpectedHold();
            if (s == null) return h;
            foreach (Item i in s.Items) if (i.Expected) h.Items.Add(i);
            foreach (Item i in h.Items)
            {
                s.Items.Remove(i);
                s.Unindex(i.Key);
                Phase p = s.FindPhase(i.PhaseKey);
                if (p != null) p.Items.Remove(i);
            }
            foreach (Finding f in s.Findings) if (f.Kind == FindingKinds.ExpectedMissing) h.Findings.Add(f);
            s.Findings.RemoveAll(delegate (Finding f) { return f.Kind == FindingKinds.ExpectedMissing; });
            // The Intune names are viewer only too: nothing saved, uploaded or learned carries them.
            foreach (Item i in s.Items)
            {
                string t = i.Get(IntuneNameKey);
                if (t == null) continue;
                h.Titles.Add(new KeyValuePair<Item, string>(i, t));
                RemoveTitle(i);
            }
            return h;
        }

        // Puts what Detach took out back.
        public static void Attach(Session s, ExpectedHold h)
        {
            if (s == null || h == null) return;
            foreach (Item i in h.Items)
            {
                s.Items.Add(i);
                s.Index(i);
                Phase p = s.FindPhase(i.PhaseKey);
                if (p != null) { p.Items.Add(i); p.Items.Sort(Session.ItemOrder); }
            }
            foreach (Finding f in h.Findings) s.Findings.Add(f);
            foreach (KeyValuePair<Item, string> t in h.Titles) t.Key.Set(IntuneNameKey, t.Value);
        }

        public static void Strip(Session s)
        {
            Detach(s);
            if (s != null) s.ExpectedText = null;
        }

        // A short text that changes whenever what the viewer shows of the expected apps changes.
        public static string Signature(Session s)
        {
            if (s == null) return "";
            System.Text.StringBuilder b = new System.Text.StringBuilder();
            foreach (Item i in s.Items) if (i.Expected) b.Append(i.Key).Append(';');
            foreach (Finding f in s.Findings) if (f.Kind == FindingKinds.ExpectedMissing) b.Append(f.Title).Append(';');
            b.Append(s.ExpectedText);
            return b.ToString();
        }

        // The newest time any item the readers made was heard from.
        static DateTime LastHeard(Session s)
        {
            DateTime m = DateTime.MinValue;
            foreach (Item i in s.Items)
            {
                if (i.Expected) continue;
                DateTime t = i.EndUtc ?? i.LastUtc;
                if (i.LastUtc > t) t = i.LastUtc;
                if (t.Year > 2000 && t > m) m = t;
            }
            return m;
        }

        // A user app or the account setup has been seen: the user has signed in.
        public static bool UserStarted(Session s)
        {
            foreach (Item i in s.Items)
            {
                if (i.Expected) continue;
                if (i.PhaseKey == Phases.AccountSetup || (AppGroups.IsApp(i) && AppGroups.Target(i) == AppGroups.User && i.StartUtc.HasValue)) return true;
            }
            return false;
        }

        // The placeholders still count as open items of the deployment: the Enrollment Status Page is done with the device and
        // waits for the user to sign in, and the apps of the user are the ones that will come. In every other case an app that
        // has not shown never holds the head, the percentage or "all done" back. IsDone ends this wait after an hour.
        public static bool HoldsOpen(Session s)
        {
            if (s == null) return false;
            bool any = false;
            foreach (Item i in s.Items) if (i.Expected && !NotSeen(i)) { any = true; break; }
            return any && IsEsp(s) && !UserStarted(s);
        }

        static bool IsEsp(Session s)
        {
            foreach (Phase p in s.Phases)
            {
                if (p.Items.Count == 0) continue;
                if (p.Key.StartsWith("esp:", StringComparison.Ordinal) || p.Key.StartsWith("intune:esp", StringComparison.Ordinal)) return true;
            }
            return false;
        }

        // One rule for "the deployment is finished": every counted real item is complete or failed (an app only offered in
        // Company Portal is not counted), and an Autopilot device that waits for its user to sign in has had its user or has waited
        // UserWait. There is no quiet time to wait for: WatchHead.Overall says Succeeded or Failed by the same rule.
        public static bool Finished(Session s, DateTime nowUtc, bool watching)
        {
            if (s == null) return false;
            bool any = false;
            // A registry duplicate of a Store app is hidden in the view: like the head, only its activity counts.
            Dictionary<Item, Item> dups = AppPlace.DuplicatesOf(s);
            foreach (Item i in s.Items)
            {
                if (i.Expected || AppGroups.Idle(i)) continue;
                if (States.IsActive(i.State)) return false;
                if (dups.ContainsKey(i)) continue;
                any = true;
                if (!States.IsComplete(i.State) && i.State != State.Failed) return false;
            }
            if (!any) return false;
            if (!watching || !IsEsp(s) || UserStarted(s)) return true;
            DateTime last = LastHeard(s);
            return last.Year > 2000 && nowUtc - last >= UserWait;
        }

        // A required app the device has not shown after the deployment finished.
        public static bool NotSeen(Item i) { return i != null && i.Expected && i.Get(NotSeenKey) != null; }

        // The deployment has nothing more to bring: everything that was seen is complete or failed and, when the viewer watches,
        // nothing new has come for a while. An Autopilot device that waits for its user to sign in is not done until the user
        // phase has been seen, or an hour has passed.
        public static bool IsDone(Session s, DateTime nowUtc, bool watching)
        {
            bool any = false;
            foreach (Item i in s.Items)
            {
                if (i.Expected) continue;
                any = true;
                if (States.IsActive(i.State)) return false;
                if (!States.IsComplete(i.State) && i.State != State.Failed) return false;
            }
            if (!any) return false;
            if (!watching) return true;
            DateTime last = LastHeard(s);
            TimeSpan quiet = last.Year > 2000 ? nowUtc - last : TimeSpan.Zero;
            if (quiet < Quiet) return false;
            if (quiet >= UserWait) return true;
            return !IsEsp(s) || UserStarted(s);
        }

        static readonly System.Text.RegularExpressions.Regex RxSaysOffice = new System.Text.RegularExpressions.Regex(@"microsoft 365|\boffice\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.Compiled);

        static bool SaysOffice(string name)
        {
            return !string.IsNullOrEmpty(name) && RxSaysOffice.IsMatch(name);
        }

        // Adds the placeholders for the expected apps that no reader has shown, or, when the deployment is done, the finding for
        // the Intune ones that never came. Returns how many placeholders there are: the ones that wait for the device (not on the device yet), or, on a
        // finished deployment, the required apps not seen on it (NotSeen). Call it after Finder.Run.
        public static int Merge(Session s, ExpectedSet set, DateTime nowUtc, bool watching)
        {
            Strip(s);
            if (s == null || set == null || set.Apps.Count == 0) return 0;
            DateTime anchor = LastHeard(s);
            if (anchor == DateTime.MinValue) return 0;
            List<ExpectedApp> missing = new List<ExpectedApp>();
            // By ID first, so the fallbacks only take what no ID claimed; an item is matched by one app only.
            HashSet<Item> claimed = new HashSet<Item>();
            Dictionary<ExpectedApp, Item> found = new Dictionary<ExpectedApp, Item>();
            foreach (ExpectedApp a in set.Apps)
            {
                Item m = ById(s, a);
                if (m != null) { found[a] = m; claimed.Add(m); }
            }
            // With several Office-type apps and one Office item, the app whose name says Microsoft 365 or Office takes the item.
            List<ExpectedApp> order = new List<ExpectedApp>();
            foreach (ExpectedApp a in set.Apps) if (SaysOffice(a.Name)) order.Add(a);
            foreach (ExpectedApp a in set.Apps) if (!SaysOffice(a.Name)) order.Add(a);
            foreach (ExpectedApp a in order)
            {
                if (found.ContainsKey(a)) continue;
                Item m = Fallback(s, a, claimed);
                if (m != null) { found[a] = m; claimed.Add(m); }
            }
            foreach (ExpectedApp a in set.Apps)
            {
                Item m;
                if (!found.TryGetValue(a, out m)) { missing.Add(a); continue; }
                string title = (a.Name ?? "").Trim();
                if (title.Length > 0 && !string.Equals(title, (m.Name ?? "").Trim(), StringComparison.OrdinalIgnoreCase)) m.Set(IntuneNameKey, title);
            }
            if (set.Source == ExpectedSources.History)
            {
                // Earlier deployments are a hint only: no placeholder, no finding, nothing holds a phase open.
                s.ExpectedText = HistoryHint(missing);
                return 0;
            }
            s.ExpectedText = set.Header;
            bool finished = Finished(s, nowUtc, watching);
            int n = 0;
            foreach (ExpectedApp a in missing)
            {
                // When the deployment is finished only a required app that is not on the device is told, as "not seen".
                if (finished && a.Assignment != AppGroups.Required) continue;
                Item i = new Item();
                i.Key = Key(a);
                i.Name = string.IsNullOrEmpty(a.Name) && !string.IsNullOrEmpty(a.Id) ? "App " + a.Id.Trim('{', '}').Substring(0, Math.Min(8, a.Id.Trim('{', '}').Length)) : a.Name;
                // The type is only named when the source said it. The kind stays Win32 app inside, for icons and groups.
                i.Kind = string.IsNullOrEmpty(a.Kind) ? Kinds.Win32App : a.Kind;
                if (string.IsNullOrEmpty(a.Kind)) i.Set(KindUnknownKey, "1");
                i.Origin = Origins.Intune;
                i.PhaseKey = Phases.IntuneApps;
                i.State = State.Pending;
                i.StateUtc = anchor;
                i.FirstUtc = anchor;
                i.LastUtc = anchor;
                i.Order = OrderBase + n;
                i.Expected = true;
                i.ExpectedSource = set.Source;
                i.Set(WhyKey, Why(a, set, finished));
                if (finished) i.Set(NotSeenKey, "1");
                if (!string.IsNullOrEmpty(a.Id)) i.Set("ID", a.Id.Trim('{', '}').ToLowerInvariant());
                i.Set(AppGroups.AssignmentKey, a.Assignment);
                i.Set(AppGroups.TargetKey, a.Target);
                Phase p = s.FindPhase(Phases.IntuneApps);
                if (p == null)
                {
                    p = new Phase();
                    p.Key = Phases.IntuneApps;
                    p.Name = Phases.Name(Phases.IntuneApps);
                    p.Order = Phases.Order(Phases.IntuneApps);
                    s.Phases.Add(p);
                    s.Index(p);
                }
                s.Items.Add(i);
                s.Index(i);
                p.Items.Add(i);
                n++;
            }
            foreach (Phase p in s.Phases) if (p.Key == Phases.IntuneApps) p.Items.Sort(Session.ItemOrder);
            if (finished)
            {
                if (n > 0) s.ExpectedText += ", " + n.ToString(CultureInfo.InvariantCulture) + " not seen on the device";
                // The finding keeps its own rule: the deployment has been quiet for a while (IsDone).
                if (IsDone(s, nowUtc, watching) && s.Count(State.Failed) == 0)
                    foreach (Item i in s.Items)
                    {
                        if (!NotSeen(i)) continue;
                        Finding f = new Finding();
                        f.Kind = FindingKinds.ExpectedMissing;
                        // Calm, as its group "Not on the device": often only offered in Company Portal, or a requirement rule not met.
                        f.Severity = 0;
                        f.Title = "Not seen on the device: " + i.Name;
                        f.Message = set.Source == ExpectedSources.Device
                            ? "The app list of the device has it as required for this device or its user, but the device has not shown it. It may only be offered in Company Portal, a requirement rule may not be met, or it may install later."
                            : "Intune lists it as required for this device or its user, but the device has not shown it. Intune's report can be hours behind: look at the app's install status for this device in Intune.";
                        f.Hint = "If it stays missing, check the assignment filter and the requirement rules of the app in Intune, and sync the device.";
                        f.TimeUtc = anchor;
                        s.Findings.Add(f);
                    }
                return n;
            }
            if (n > 0) s.ExpectedText += ", " + n.ToString(CultureInfo.InvariantCulture) + " not on the device yet";
            return n;
        }

        // "Earlier deployments also had: Update OS, A, B and 2 more". Null when the device has them all.
        static string HistoryHint(List<ExpectedApp> missing)
        {
            if (missing.Count == 0) return null;
            List<string> names = new List<string>();
            foreach (ExpectedApp a in missing) if (!string.IsNullOrEmpty(a.Name) && names.Count < 3) names.Add(a.Name);
            if (names.Count == 0) return null;
            string t = "Earlier deployments also had: " + string.Join(", ", names.ToArray());
            if (missing.Count > names.Count) t += " and " + (missing.Count - names.Count).ToString(CultureInfo.InvariantCulture) + " more";
            return t;
        }

        public static string Why(ExpectedApp a, ExpectedSet set)
        {
            return Why(a, set, false);
        }

        public static string Why(ExpectedApp a, ExpectedSet set, bool notSeen)
        {
            if (set.Source == ExpectedSources.Device)
                return notSeen ? "Required in the app list of this device, not seen on the device" : "Assigned in the app list of this device, not on the device yet";
            if (set.Source == ExpectedSources.Intune)
            {
                if (notSeen) return "Required in Intune, not seen on the device";
                return a.Assignment == AppGroups.Uninstall ? "Assigned in Intune to be removed, not seen on the device yet" : "Assigned in Intune, not on the device yet";
            }
            return "Usually installed (in " + a.Seen.ToString(CultureInfo.InvariantCulture) + " of " + a.Of.ToString(CultureInfo.InvariantCulture) + " earlier deployments)";
        }
    }
}
