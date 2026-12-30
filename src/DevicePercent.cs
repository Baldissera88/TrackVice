namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;

    // How far a deployment is: one figure for one device, the same on Overview, Devices, Watch, the Compact window and
    // the wall. It is the share of the expected time (OverallProgress), with the expected times of the device's customer,
    // read at the time of the device's last upload. Where the whole is not known there is no figure, and the places
    // that would show it say what is known instead.
    public static class DevicePercent
    {
        public const string NoTotal = "The total number of steps is not known, so there is no percent or time left.";
        public const string NoTotalShort = "total not known";

        // The history kept on this PC; before the window has read it, what this program has seen since it started.
        static readonly DeploymentHistory seen = new DeploymentHistory();
        public static DeploymentHistory History
        {
            get { return DeploymentHistory.Shared ?? seen; }
        }

        // The reference enrollment of a customer by name, set by the window. Null: no references.
        public static Func<string, Reference> ReferenceOf;

        // The last snapshot Overview made its numbers from: the wall reads only lists, and takes a device's figure from here.
        static OverviewSnapshot latest;
        public static OverviewSnapshot Latest
        {
            get { return latest; }
            set { latest = value; }
        }

        sealed class Times
        {
            public string Stamp;
            public ExpectedTimes Items;
        }

        // The expected times of one device: what items took on the devices of the same customer, the customer's reference
        // for what none of them has, and the earlier finished deployments of the same kind and profile. The item times
        // are made once per snapshot and customer.
        public static ExpectedTimes For(OverviewSnapshot snap, string customer, Session s, Reference r, DateTime nowUtc)
        {
            // No customer at all (this PC, a log folder): what items took on any device is the best there is.
            string name = customer ?? "", key = customer ?? "\u0001";
            string stamp = r != null ? r.MarkedUtc.Ticks.ToString(CultureInfo.InvariantCulture) : "";
            ExpectedTimes items = null;
            if (snap != null)
            {
                lock (snap.ItemTimes)
                {
                    object o;
                    Times t = snap.ItemTimes.TryGetValue(key, out o) ? o as Times : null;
                    if (t == null || t.Stamp != stamp)
                    {
                        List<Session> l = new List<Session>();
                        foreach (OverviewDevice d in snap.Devices)
                            if (d != null && d.S != null && (customer == null || string.Equals(d.Customer ?? "", name, StringComparison.OrdinalIgnoreCase))) l.Add(d.S);
                        t = new Times();
                        t.Stamp = stamp;
                        t.Items = ExpectedTimes.From(l, null, r, nowUtc);
                        snap.ItemTimes[key] = t;
                    }
                    items = t.Items;
                }
            }
            if (items == null) items = ExpectedTimes.From(null, null, r, nowUtc);
            DeploymentHistory h = History;
            HistoryStats hs = h == null || s == null ? null : h.Get(name, s.Kind, ProfileOf(s));
            return hs == null ? items : items.WithHistory(hs);
        }

        public static ExpectedTimes For(OverviewSnapshot snap, OverviewDevice o, DateTime nowUtc)
        {
            Reference r = null;
            Func<string, Reference> f = ReferenceOf;
            if (f != null && !string.IsNullOrEmpty(o.Customer)) try { r = f(o.Customer); } catch (Exception) { r = null; }
            return For(snap, o.Customer ?? "", o.S, r, nowUtc);
        }

        static string ProfileOf(Session s)
        {
            return s.GetInfo("Task sequence") ?? s.GetInfo("Autopilot profile");
        }

        // The time a session of a device is measured at: a device with the agent says how far it was when it uploaded, by its
        // own clock, and nothing after that is known. Other sources are read now.
        public static DateTime Clock(Session s, bool agent, DateTime nowUtc)
        {
            return agent && s != null && s.ClockUtc.Year > 2000 ? s.ClockUtc : nowUtc;
        }

        // False for a task sequence of which only the steps that already started are known (read from smsts.log, without the
        // task sequence of the site and without an earlier finished run of the same one): the share of the known steps
        // that is done says nothing about the whole, and was near 90 % from the first step on.
        public static bool Known(Session s, ExpectedTimes times)
        {
            if (s == null || TsOutcome.Succeeded(s)) return true;
            bool step = false, other = false;
            foreach (Item i in s.Items)
            {
                string k = i.PhaseKey ?? "";
                if (k.StartsWith("ts:", StringComparison.OrdinalIgnoreCase)) { if (i.Key != SccmFeed.RunKey) step = true; }
                else if (!i.Expected && !k.StartsWith("cm:", StringComparison.OrdinalIgnoreCase) && i.Kind != Kinds.Restart && i.Kind != Kinds.Policy && i.Kind != Kinds.Profile) other = true;
            }
            if (!step) return true;
            TsView v = TsWatch.Of(s, DateTime.UtcNow);
            if (v.HasPlan) return true;
            if (other && v.Current == null && !TsOutcome.Failed(s)) return true;
            HistoryStats h = times != null ? times.History : null;
            string name = s.GetInfo("Task sequence");
            return h != null && h.Count > 0 && h.Total > 0 && name != null && string.Equals(h.Profile, name, StringComparison.OrdinalIgnoreCase);
        }

        // The whole percent to show, or null when it is not known.
        public static int? Of(Session s, DateTime nowUtc, ExpectedTimes times)
        {
            if (s == null || s.Items.Count == 0 || !Known(s, times)) return null;
            return Whole(OverallProgress.Fraction(s, nowUtc, times));
        }

        public static int Whole(double fraction)
        {
            return (int)Math.Round(Math.Max(0, Math.Min(1, fraction)) * 100, MidpointRounding.AwayFromZero);
        }

        // The percent of a device in the lists of Overview, or null.
        public static int? Of(OverviewDevice o, DateTime nowUtc)
        {
            if (o == null || o.S == null || o.S.Items.Count == 0) return null;
            return Of(o.S, Clock(o.S, o.Kind == OverviewKinds.Agents, nowUtc), For(o.In, o, nowUtc));
        }

        // "Step 2": the step that runs, or the one that failed; "6 steps done" between two steps. "" when the session has none.
        public static string StepText(Session s, DateTime nowUtc)
        {
            TsView v = TsWatch.Of(s, nowUtc);
            if (!v.Is) return "";
            string t = TsWatch.StepOf(v);
            if (t.Length > 0) return t;
            // Between two steps no step runs: "6 steps done", not the number of a step.
            if (TsOutcome.Between(s, nowUtc)) return TsWatch.Short(v);
            Item f = WatchHead.FirstFailed(s);
            if (f != null && v.Has(f)) return "Step " + TsCompact.Ordinal(v, f).ToString(CultureInfo.InvariantCulture);
            int n = v.DoneSteps + v.FailedSteps;
            return n > 0 ? "Step " + n.ToString(CultureInfo.InvariantCulture) : "";
        }

        // The figure of a device on the wall, whose tile is made from the list of uploads only. The session Overview read is
        // used while it is as new as the tile; else the tile has its counts and no percent.
        public static int? OfTile(WallTile t, DateTime nowUtc)
        {
            if (t == null) return null;
            if (t.State == WallState.Finished) return 100;
            OverviewSnapshot snap = Latest;
            if (snap == null || t.Key == null) return null;
            foreach (OverviewDevice o in snap.Devices)
            {
                if (o == null || o.D == null || o.S == null || o.Kind != OverviewKinds.Agents) continue;
                if (o.D.Key != t.Key || !string.Equals(o.D.Device, t.Device, StringComparison.OrdinalIgnoreCase)) continue;
                if (t.LastUtc - o.D.LastUtc > TimeSpan.FromMinutes(2)) return null;
                if (o.In == null) o.In = snap;
                int? p = Of(o, nowUtc);
                // The session is as new as the tile and has no total (also from an agent before 3.1.6, whose upload does not
                // say so), or the expected times of this PC give one where the device knew none.
                if (o.S.Items.Count > 0) t.NoTotal = !p.HasValue;
                return p;
            }
            return null;
        }
    }
}
