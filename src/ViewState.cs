namespace TrackVice
{
    using System;
    using System.Collections.Generic;

    // One time range for every page of the new layout. A rolling window [from, now), in UTC. "Today" starts at local midnight.
    public sealed class TimeRange
    {
        public readonly string Id;
        public readonly int Hours;
        public readonly string Label;
        public readonly string Short;
        // Today: the window starts at midnight of the local day, not Hours ago.
        public readonly bool FromMidnight;

        public static readonly TimeRange Today = new TimeRange("today", 24, "Today", "Today", true);
        public static readonly TimeRange Day = new TimeRange("24h", 24, "Last 24 hours", "24 h", false);
        public static readonly TimeRange ThreeDays = new TimeRange("3d", 72, "Last 3 days", "3 d", false);
        public static readonly TimeRange Week = new TimeRange("7d", 168, "Last 7 days", "7 d", false);
        public static readonly TimeRange Month = new TimeRange("30d", 720, "Last 30 days", "30 d", false);
        public static readonly TimeRange Quarter = new TimeRange("90d", 2160, "Last 90 days", "90 d", false);
        public static readonly TimeRange Year = new TimeRange("12mo", 8760, "Last 12 months", "12 mo", false);
        public static readonly TimeRange[] All = { Today, Day, ThreeDays, Week, Month, Quarter, Year };

        TimeRange(string id, int hours, string label, string shortText, bool fromMidnight)
        {
            Id = id;
            Hours = hours;
            Label = label;
            Short = shortText;
            FromMidnight = fromMidnight;
        }

        public static TimeRange Default { get { return Week; } }

        public static TimeRange Parse(string id)
        {
            if (id != null)
            {
                string s = id.Trim();
                foreach (TimeRange r in All) if (string.Equals(r.Id, s, StringComparison.OrdinalIgnoreCase)) return r;
            }
            return Default;
        }

        public DateTime FromUtc(DateTime nowUtc)
        {
            return FromUtc(nowUtc, TimeZoneInfo.Local);
        }

        public DateTime FromUtc(DateTime nowUtc, TimeZoneInfo tz)
        {
            if (FromMidnight && tz != null)
            {
                try
                {
                    DateTime local = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc), tz);
                    DateTime midnight = DateTime.SpecifyKind(local.Date, DateTimeKind.Unspecified);
                    return TimeZoneInfo.ConvertTimeToUtc(midnight, tz);
                }
                catch (Exception) { }
            }
            return nowUtc.AddHours(-Hours);
        }

        // The start of the equal span before this one, for deltas.
        public DateTime PreviousFromUtc(DateTime nowUtc)
        {
            return PreviousFromUtc(nowUtc, TimeZoneInfo.Local);
        }

        public DateTime PreviousFromUtc(DateTime nowUtc, TimeZoneInfo tz)
        {
            if (FromMidnight)
            {
                DateTime from = FromUtc(nowUtc, tz);
                return from - (nowUtc - from);
            }
            return nowUtc.AddHours(-2 * Hours);
        }

        public bool InSnapshot { get { return Hours <= OverviewLoader.Window.TotalHours; } }

        // The index in choices of the smallest choice that covers hours; 0 in choices means "everything" and covers all.
        // No choice covers it: the largest.
        public static int Cover(int hours, int[] choicesHours)
        {
            if (choicesHours == null || choicesHours.Length == 0) return 0;
            int best = -1, bestHours = int.MaxValue, largest = 0, largestHours = -1;
            for (int i = 0; i < choicesHours.Length; i++)
            {
                int c = choicesHours[i];
                if (c == 0) continue;
                if (c > largestHours) { largestHours = c; largest = i; }
                if (c >= hours && c < bestHours) { best = i; bestHours = c; }
            }
            if (best >= 0) return best;
            for (int i = 0; i < choicesHours.Length; i++) if (choicesHours[i] == 0) return i;
            return largest;
        }
    }

    public sealed class ViewState
    {
        public TimeRange Range = TimeRange.Default;
        // null = all customers. A view filter only; it never changes the customer in use.
        public string Customer;
        public bool NewLayout, Folded;
        public event EventHandler RangeChanged, CustomerChanged;

        public void SetRange(TimeRange r)
        {
            if (r == null) r = TimeRange.Default;
            if (r == Range) return;
            Range = r;
            EventHandler h = RangeChanged;
            if (h != null) h(this, EventArgs.Empty);
        }

        public void SetCustomer(string name)
        {
            if (string.IsNullOrEmpty(name)) name = null;
            if (string.Equals(name, Customer, StringComparison.Ordinal)) return;
            Customer = name;
            EventHandler h = CustomerChanged;
            if (h != null) h(this, EventArgs.Empty);
        }

        public OverviewFilter Filter(string side)
        {
            OverviewFilter f = new OverviewFilter();
            f.Customer = Customer;
            f.Side = side ?? DeviceSides.Both;
            return f;
        }
    }

    public static class LayoutChoice
    {
        public const string Classic = "classic", New = "new";
        public const string PrefKey = "Layout";
        public const string PolicyValue = "Layout";

        // "classic" / "new" / null (missing, empty or not known).
        public static string FromPolicy(IRegSource reg)
        {
            if (reg == null) return null;
            try { return Norm(Policy(reg)); }
            catch (Exception) { return null; }
        }

        static string Policy(IRegSource reg)
        {
            RegValue v = reg.Get(SettingsPolicy.Key, PolicyValue);
            return v == null ? null : v.Data;
        }

        static string Norm(string s)
        {
            if (s == null) return null;
            s = s.Trim();
            if (string.Equals(s, Classic, StringComparison.OrdinalIgnoreCase)) return Classic;
            if (string.Equals(s, New, StringComparison.OrdinalIgnoreCase)) return New;
            return null;
        }

        // Screenshots (--shot with --layout) win; then the policy; then the saved choice, or --layout for this run; else classic.
        public static string Resolve(string policy, string pref, string cli, bool shot)
        {
            string c = Norm(cli);
            if (shot && c != null) return c;
            string p = Norm(policy);
            if (p != null) return p;
            if (c != null) return c;
            string s = Norm(pref);
            return s ?? Classic;
        }

        public static bool CanSwitch(string policy)
        {
            return Norm(policy) == null;
        }
    }

    public static class ShellPages
    {
        public const string Overview = "overview", Watch = "watch", Devices = "devices", Customers = "customers",
            Reports = "reports", Settings = "settings";
        public static readonly string[] All = { Overview, Watch, Devices, Customers, Reports, Settings };

        public static bool Is(string id)
        {
            if (id == null) return false;
            return Array.IndexOf(All, id) >= 0;
        }

        // The place classic shows for a page: overview -> "overview", watch -> "device", the others -> "overview".
        public static string ClassicPlaceOf(string id)
        {
            if (id == Watch) return NavEntry.Device;
            return NavEntry.Overview;
        }

        // The page the new layout marks for a classic nav kind: "overview" -> Overview, "device" -> Watch, "list" -> Devices.
        public static string NewPageOf(string navKind)
        {
            if (navKind == NavEntry.Device) return Watch;
            if (navKind == NavEntry.List) return Devices;
            return Overview;
        }
    }
}
