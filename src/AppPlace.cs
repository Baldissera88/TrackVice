namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Text;

    // The view of a session's apps by target: which phase each item is shown in. Nothing in the session is moved.
    public sealed class AppLayout
    {
        // New Phase objects, ordered like OrderedPhases, only counted items, empty dropped.
        public readonly List<Phase> Phases = new List<Phase>();
        // Every placed item -> view phase key.
        public readonly Dictionary<Item, string> PhaseOf = new Dictionary<Item, string>();
        public readonly HashSet<Item> AfterSetup = new HashSet<Item>();
        // Expected, not on the device yet, the deployment still runs, not counted.
        public readonly List<Item> Waiting = new List<Item>();
        // Finished: required, not on the device.
        public readonly List<Item> NotSeen = new List<Item>();
        // Offered in Company Portal, not counted.
        public readonly List<Item> Available = new List<Item>();
        // View phase key -> count.
        public readonly Dictionary<string, int> NotSeenBy = new Dictionary<string, int>();
        // A store: item the registry made that another item of the same app (with an Intune ID) already shows -> that other item.
        public readonly Dictionary<Item, Item> Duplicates = new Dictionary<Item, Item>();
        // The target (AppGroups.Device or User) of every app item that has one.
        public readonly Dictionary<Item, string> Target = new Dictionary<Item, string>();

        // The item that stands for the whole task sequence, when it is not shown as a row (see TsWatch.HidesRun).
        public Item HiddenRun;

        readonly Dictionary<string, Phase> real = new Dictionary<string, Phase>(StringComparer.OrdinalIgnoreCase);

        internal void AddReal(Phase p) { if (p != null && p.Key != null) real[p.Key] = p; }

        // The session's own phase of that key, or null.
        public Phase Real(string viewKey)
        {
            Phase p;
            return viewKey != null && real.TryGetValue(viewKey, out p) ? p : null;
        }

        // The view phase of that key, or null.
        public Phase View(string viewKey)
        {
            foreach (Phase p in Phases) if (string.Equals(p.Key, viewKey, StringComparison.OrdinalIgnoreCase)) return p;
            return null;
        }

        // The view phase an item is placed in, or null (Available, not seen, waiting and hidden items have none).
        public Phase ViewOf(Item i)
        {
            string k;
            return i != null && PhaseOf.TryGetValue(i, out k) ? View(k) : null;
        }

        // The real phase's duration when it has items (ESP time, without after-setup apps), else the view phase's.
        public TimeSpan? Duration(Phase view, DateTime nowUtc)
        {
            if (view == null) return null;
            Phase r = Real(view.Key);
            return r != null && r.Items.Count > 0 ? r.Duration(nowUtc) : view.Duration(nowUtc);
        }

        public int NotSeenIn(string viewKey)
        {
            int n;
            return viewKey != null && NotSeenBy.TryGetValue(viewKey, out n) ? n : 0;
        }
    }

    public static class AppPlace
    {
        public const string OtherAppsName = "Other apps", AppsStepName = "Apps (ESP)", AfterSetupTag = "after setup";
        public const string AvailableKey = "watch:available", NotSeenKey = "watch:notseen";
        public const string AvailableName = "Available", NotSeenName = "Not on the device";

        static bool Movable(string phaseKey)
        {
            return phaseKey == Phases.DeviceSetup || phaseKey == Phases.AccountSetup || phaseKey == Phases.IntuneApps;
        }

        // Which phase each item is shown in, by target, and which items are not counted (waiting, not seen, available).
        public static AppLayout Of(Session s, DateTime nowUtc)
        {
            AppLayout l = new AppLayout();
            if (s == null) return l;
            List<Phase> reals = new List<Phase>(s.OrderedPhases);
            foreach (Phase p in reals) l.AddReal(p);
            bool holds = ExpectedApps.HoldsOpen(s);
            bool hasEsp = HasEsp(s);
            bool dev = l.Real(Phases.DeviceSetup) != null, acct = l.Real(Phases.AccountSetup) != null;
            foreach (KeyValuePair<Item, Item> d in Duplicates(s)) l.Duplicates[d.Key] = d.Value;
            Dictionary<string, Phase> view = new Dictionary<string, Phase>(StringComparer.OrdinalIgnoreCase);
            HashSet<string> mixed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            bool hideRun = TsWatch.HidesRun(s);
            List<KeyValuePair<Item, Item>> underStep = new List<KeyValuePair<Item, Item>>();
            foreach (Phase p in reals)
            {
                foreach (Item i in p.Items)
                {
                    if (l.Duplicates.ContainsKey(i)) continue;
                    if (hideRun && i.Key == SccmFeed.RunKey) { l.HiddenRun = i; continue; }
                    // An application a step of a task sequence installed from its list stands with its step.
                    Item byStep = TsWatch.StepOfApp(s, i);
                    string home = byStep != null ? byStep.PhaseKey : p.Key;
                    if (byStep != null) underStep.Add(new KeyValuePair<Item, Item>(i, byStep));
                    if (!AppGroups.IsApp(i))
                    {
                        Put(l, view, mixed, home, i, hasEsp);
                        continue;
                    }
                    if (!i.Expected && AppGroups.Idle(i)) { l.Available.Add(i); continue; }
                    string target = TargetOf(s, i);
                    if (target != null) l.Target[i] = target;
                    string key = Movable(p.Key) ? ViewKey(target, dev, acct) : home;
                    if (ExpectedApps.NotSeen(i))
                    {
                        l.NotSeen.Add(i);
                        int n;
                        l.NotSeenBy.TryGetValue(key, out n);
                        l.NotSeenBy[key] = n + 1;
                        continue;
                    }
                    if (i.Expected && !holds) { l.Waiting.Add(i); continue; }
                    Put(l, view, mixed, key, i, hasEsp);
                    if (!i.Expected && key != p.Key && (key == Phases.DeviceSetup || key == Phases.AccountSetup) && i.PhaseKey != key)
                    {
                        Phase rp = l.Real(key);
                        DateTime? end = rp != null ? rp.EndUtc : null;
                        if (end.HasValue && (i.StartUtc ?? i.FirstUtc) > end.Value) l.AfterSetup.Add(i);
                    }
                }
            }
            foreach (Phase v in view.Values)
            {
                if (mixed.Contains(v.Key)) v.Items.Sort(Session.ItemOrder);
                l.Phases.Add(v);
            }
            // Each application right under the step that installed it, in the order they came.
            Dictionary<Item, int> under = new Dictionary<Item, int>();
            foreach (KeyValuePair<Item, Item> m in underStep)
            {
                Phase v;
                if (!view.TryGetValue(m.Value.PhaseKey, out v) || !v.Items.Contains(m.Key) || !v.Items.Contains(m.Value)) continue;
                v.Items.Remove(m.Key);
                int n;
                under.TryGetValue(m.Value, out n);
                v.Items.Insert(v.Items.IndexOf(m.Value) + 1 + n, m.Key);
                under[m.Value] = n + 1;
            }
            l.Phases.Sort(delegate (Phase a, Phase b)
            {
                int c = a.Order.CompareTo(b.Order);
                if (c != 0) return c;
                DateTime x = a.StartUtc ?? DateTime.MaxValue, y = b.StartUtc ?? DateTime.MaxValue;
                return x.CompareTo(y);
            });
            return l;
        }

        static string ViewKey(string target, bool dev, bool acct)
        {
            if (target == AppGroups.Device && dev) return Phases.DeviceSetup;
            if (target == AppGroups.User && acct) return Phases.AccountSetup;
            return Phases.IntuneApps;
        }

        static void Put(AppLayout l, Dictionary<string, Phase> view, HashSet<string> mixed, string key, Item i, bool hasEsp)
        {
            Phase v;
            if (!view.TryGetValue(key, out v))
            {
                Phase r = l.Real(key);
                v = new Phase();
                v.Key = key;
                v.Name = key == Phases.IntuneApps && hasEsp ? OtherAppsName : (r != null ? r.Name : Phases.Name(key));
                v.Order = r != null ? r.Order : Phases.Order(key);
                view[key] = v;
            }
            else if (v.Items.Count > 0 && v.Items[0].PhaseKey != i.PhaseKey) mixed.Add(key);
            v.Items.Add(i);
            l.PhaseOf[i] = key;
        }

        // The hidden registry duplicates of a session (see Duplicates).
        public static Dictionary<Item, Item> DuplicatesOf(Session s)
        {
            return s == null ? new Dictionary<Item, Item>() : Duplicates(s);
        }

        // The items the lists show: every item but a hidden registry duplicate.
        public static int VisibleItems(Session s)
        {
            return s == null ? 0 : s.Items.Count - DuplicatesOf(s).Count - (TsWatch.HidesRun(s) ? 1 : 0);
        }

        // The items in progress that the lists show: not the item that stands for the whole task sequence when it is no row.
        public static int VisibleActive(Session s)
        {
            if (s == null) return 0;
            int n = s.CountActive;
            Item run = TsWatch.HidesRun(s) ? s.Find(SccmFeed.RunKey) : null;
            return run != null && States.IsActive(run.State) ? Math.Max(0, n - 1) : n;
        }

        // The IME agent / Store duplicates: a store: item of the registry next to an item with an Intune ID for the same app.
        static Dictionary<Item, Item> Duplicates(Session s)
        {
            Dictionary<Item, Item> d = new Dictionary<Item, Item>();
            List<Item> stores = new List<Item>(), others = new List<Item>();
            foreach (Item i in s.Items)
            {
                if (i.Expected || i.Kind != Kinds.StoreApp) continue;
                if (i.Key != null && i.Key.StartsWith("store:", StringComparison.OrdinalIgnoreCase)) stores.Add(i);
                else if (HasIntuneId(i)) others.Add(i);
            }
            if (stores.Count == 0 || others.Count == 0) return d;
            foreach (Item t in stores)
            {
                string n = Normal(t.Name, t.Key.Substring(6));
                if (n.Length == 0) continue;
                foreach (Item o in others)
                {
                    if (n == Normal(o.Name, null) || n == Normal(o.Get(ExpectedApps.IntuneNameKey), null)) { d[t] = o; break; }
                }
            }
            return d;
        }

        static bool HasIntuneId(Item i)
        {
            Guid g;
            return Guid.TryParse(i.Get("ID") ?? "", out g) || (i.Key != null && i.Key.StartsWith("intune:", StringComparison.OrdinalIgnoreCase));
        }

        // Lower case, letters and digits only, the PFN's publisher part and a leading "microsoft" dropped.
        static string Normal(string name, string fallback)
        {
            string t = string.IsNullOrEmpty(name) ? fallback : name;
            if (string.IsNullOrEmpty(t)) return "";
            int us = t.IndexOf('_');
            if (us > 0 && t.IndexOf(' ') < 0) t = t.Substring(0, us);
            StringBuilder b = new StringBuilder();
            foreach (char c in t) if (char.IsLetterOrDigit(c)) b.Append(char.ToLowerInvariant(c));
            string r = b.ToString();
            if (r.StartsWith("microsoft", StringComparison.Ordinal) && r.Length > 9) r = r.Substring(9);
            return r;
        }

        // The target of an app item: its record in the device's app list, the ESP phase that tracked an MSI or Store app,
        // the target the readers noted, the MDM context, the expected app. Null when none says.
        public static string TargetOf(Session s, Item i)
        {
            if (i == null) return null;
            AssignedApp ime = DeviceApps.FindIme(s, i);
            if (ime != null && (ime.Target == AppGroups.Device || ime.Target == AppGroups.User)) return ime.Target;
            if (i.Kind == Kinds.MsiApp || i.Kind == Kinds.StoreApp)
            {
                if (i.PhaseKey == Phases.DeviceSetup) return AppGroups.Device;
                if (i.PhaseKey == Phases.AccountSetup) return AppGroups.User;
                string esp = i.Get("ESP phase");
                if (esp == Phases.Name(Phases.DeviceSetup)) return AppGroups.Device;
                if (esp == Phases.Name(Phases.AccountSetup)) return AppGroups.User;
            }
            string t = AppGroups.Target(i);
            if (t != null) return t;
            AssignedApp mdm = DeviceApps.Find(s, i);
            if (mdm != null && mdm.Source == AssignedSources.Mdm)
            {
                if (string.Equals(mdm.Context, "Device", StringComparison.OrdinalIgnoreCase)) return AppGroups.Device;
                if (string.Equals(mdm.Context, "User", StringComparison.OrdinalIgnoreCase)) return AppGroups.User;
            }
            return null;
        }

        // The AssignedSources word for the details panel; null when not known (an old agent).
        public static string SourceOf(Session s, Item i)
        {
            if (i == null) return null;
            AssignedApp a = DeviceApps.Find(s, i);
            if (a != null) return a.Source == AssignedSources.Mdm ? AssignedSources.Mdm : AssignedSources.Ime;
            if (i.Expected)
            {
                if (i.ExpectedSource == ExpectedSources.Device) return AssignedSources.Ime;
                if (i.ExpectedSource == ExpectedSources.Intune) return AssignedSources.Graph;
                if (i.ExpectedSource == ExpectedSources.History) return AssignedSources.Earlier;
            }
            return null;
        }

        // "this device's app list", for the facts of an item.
        public static string SourceText(string word)
        {
            switch (word)
            {
                case AssignedSources.Ime: return "this device's app list";
                case AssignedSources.Mdm: return "this device's registry";
                case AssignedSources.Graph: return "Intune (Graph)";
                case AssignedSources.Earlier: return "earlier deployments";
                default: return null;
            }
        }

        // True when esp:device or esp:account has items.
        public static bool HasEsp(Session s)
        {
            if (s == null) return false;
            foreach (Phase p in s.Phases)
                if ((p.Key == Phases.DeviceSetup || p.Key == Phases.AccountSetup) && p.Items.Count > 0) return true;
            return false;
        }
    }
}
