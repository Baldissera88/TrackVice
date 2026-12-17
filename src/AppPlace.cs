namespace TrackVice
{
    using System;
    using System.Collections.Generic;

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

        readonly Dictionary<string, Phase> real = new Dictionary<string, Phase>(StringComparer.OrdinalIgnoreCase);

        internal void AddReal(Phase p) { if (p != null && p.Key != null) real[p.Key] = p; }

        // The session's own phase of that key, or null.
        public Phase Real(string viewKey)
        {
            Phase p;
            return viewKey != null && real.TryGetValue(viewKey, out p) ? p : null;
        }

        // The real phase's duration when it has items (ESP time, without after-setup apps), else the view phase's.
        public TimeSpan? Duration(Phase view, DateTime nowUtc)
        {
            if (view == null) return null;
            Phase r = Real(view.Key);
            return r != null && r.Items.Count > 0 ? r.Duration(nowUtc) : view.Duration(nowUtc);
        }
    }

    public static class AppPlace
    {
        public const string OtherAppsName = "Other apps", AppsStepName = "Apps (ESP)", AfterSetupTag = "after setup";
        public const string AvailableKey = "watch:available", NotSeenKey = "watch:notseen";
        public const string AvailableName = "Available", NotSeenName = "Not on the device";

        // 3.0.5 Step 0 stub: the real phases, copied into view phases, each item in its own phase.
        public static AppLayout Of(Session s, DateTime nowUtc)
        {
            AppLayout l = new AppLayout();
            if (s == null) return l;
            foreach (Phase p in s.OrderedPhases)
            {
                l.AddReal(p);
                Phase v = new Phase();
                v.Key = p.Key;
                v.Name = p.Name;
                v.Order = p.Order;
                foreach (Item i in p.Items) { v.Items.Add(i); l.PhaseOf[i] = p.Key; }
                l.Phases.Add(v);
            }
            return l;
        }

        public static string TargetOf(Session s, Item i) { return AppGroups.Target(i); }

        // The AssignedSources word for the details panel; null when not known (stub).
        public static string SourceOf(Session s, Item i) { return null; }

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
