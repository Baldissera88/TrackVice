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

        // The layout to switch to after the saved choice changed (an import or a reset), or null when the window
        // already shows it. now: the layout shown; saved: the new saved value (null or not known is classic).
        public static string Picked(string now, string saved)
        {
            string want = Norm(saved) ?? Classic;
            return want == (Norm(now) ?? Classic) ? null : want;
        }

        public static bool CanSwitch(string policy)
        {
            return Norm(policy) == null;
        }
    }

    public static class ShellPages
    {
        public const string Overview = "overview", Watch = "watch", Devices = "devices", Customers = "customers",
            Reports = "reports", Settings = "settings", Mobile = "mobile";
        static readonly string[] Base = { Overview, Watch, Devices, Customers, Reports, Settings };
        static readonly string[] WithMobile = { Overview, Watch, Devices, Customers, Reports, Settings, Mobile };

        // The pages offered now: Mobile only while Features.Mobile is on.
        public static string[] All
        {
            get { return Features.Mobile ? WithMobile : Base; }
        }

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

        // The state of the Settings page: "page=<id>;setting=<id>". A part that is not given is left out.
        public static string SettingsState(string page, string setting)
        {
            List<string> l = new List<string>();
            if (!string.IsNullOrEmpty(page)) l.Add("page=" + page);
            if (!string.IsNullOrEmpty(setting)) l.Add("setting=" + setting);
            return l.Count == 0 ? null : string.Join(";", l.ToArray());
        }

        // The parts of a state string such as "tab=customers;chip=failed", by name. Bad input gives no parts.
        public static Dictionary<string, string> ParseState(string state)
        {
            Dictionary<string, string> d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrEmpty(state)) return d;
            foreach (string part in state.Split(';'))
            {
                int eq = part.IndexOf('=');
                if (eq <= 0) continue;
                d[part.Substring(0, eq).Trim()] = part.Substring(eq + 1).Trim();
            }
            return d;
        }

        // The page the new layout marks for a classic nav kind: "overview" -> Overview, "device" -> Watch, "list" -> Devices.
        public static string NewPageOf(string navKind)
        {
            if (navKind == NavEntry.Device) return Watch;
            if (navKind == NavEntry.List) return Devices;
            return Overview;
        }
    }

    // One RangeReport per range, customer, side and snapshot, shared by every page, so switching pages reads nothing again.
    public sealed class ReportCache
    {
        public const int Max = 8;
        readonly Dictionary<string, RangeReport> done = new Dictionary<string, RangeReport>();
        readonly List<string> order = new List<string>();
        readonly Dictionary<string, List<Action<RangeReport>>> waiting = new Dictionary<string, List<Action<RangeReport>>>();

        // todayLocal matters for Today only: the same key on the next day is another report.
        public static string Key(TimeRange r, OverviewFilter f, DateTime snapshotReadUtc, DateTime todayLocal)
        {
            TimeRange t = r ?? TimeRange.Default;
            string customer = f != null && f.Customer != null ? f.Customer.ToLowerInvariant() : "";
            string side = f != null && f.Side != null ? f.Side : "";
            return t.Id + "|" + customer + "|" + side + "|" + snapshotReadUtc.Ticks + (t.FromMidnight ? "|" + todayLocal.Date.Ticks : "");
        }

        public bool TryGet(string key, out RangeReport report)
        {
            return done.TryGetValue(key, out report);
        }

        // Asks for the report of key. True: nothing builds it yet, so the caller builds it and then calls Finish.
        // False: a build is under way and the callback runs when it ends.
        public bool Wait(string key, Action<RangeReport> callback)
        {
            List<Action<RangeReport>> l;
            if (waiting.TryGetValue(key, out l)) { if (callback != null) l.Add(callback); return false; }
            l = new List<Action<RangeReport>>();
            if (callback != null) l.Add(callback);
            waiting[key] = l;
            return true;
        }

        // Keeps the report (the newest Max) and gives back the callbacks that wait for it.
        public List<Action<RangeReport>> Finish(string key, RangeReport report)
        {
            List<Action<RangeReport>> l;
            if (!waiting.TryGetValue(key, out l)) l = new List<Action<RangeReport>>();
            waiting.Remove(key);
            if (report != null)
            {
                if (!done.ContainsKey(key)) order.Add(key);
                done[key] = report;
                while (order.Count > Max) { done.Remove(order[0]); order.RemoveAt(0); }
            }
            return l;
        }

        public int Count { get { return done.Count; } }

        public void Clear()
        {
            done.Clear();
            order.Clear();
        }
    }

    // The words of the top bar: "6 deploying" and "3 need attention".
    public static class ShellSummary
    {
        public static void Texts(int deploying, int attention, out string a, out string b)
        {
            a = deploying > 0 ? deploying + " deploying" : "None deploying";
            b = attention > 0 ? attention + (attention == 1 ? " needs attention" : " need attention") : "";
        }

        // The status line of a page in the new layout: "6 deploying, 3 need attention." Empty before the first read.
        public static string StatusLine(string a, string b)
        {
            if (string.IsNullOrEmpty(a)) return "";
            return string.IsNullOrEmpty(b) ? a + "." : a + ", " + b + ".";
        }
    }

    // When the sidebar folds to icons: below a window width of 1000 px (at 100 % scale), or when the saved choice says so.
    public static class ShellFold
    {
        public const int AutoBelow = 1000;

        public static bool ShouldFold(int clientWidth, bool saved, double scale)
        {
            return ShouldFold(clientWidth, saved, scale, false);
        }

        // openedNarrow: Ctrl+B opened the sidebar in a narrow window, for this session.
        public static bool ShouldFold(int clientWidth, bool saved, double scale, bool openedNarrow)
        {
            if (IsNarrow(clientWidth, scale)) return !openedNarrow;
            return saved;
        }

        public static bool IsNarrow(int clientWidth, double scale)
        {
            if (scale <= 0) scale = 1;
            return clientWidth < AutoBelow * scale;
        }
    }

    // The keys that move between the tabs of the Reports page: 1 next, -1 before, 0 not a tab key. Back and Forward
    // (Alt+Left, Alt+Right) are never tab keys.
    public static class ReportTabKeys
    {
        // System.Windows.Forms.Keys values, so this file needs no reference to Windows Forms.
        const int Control = 0x20000, Shift = 0x10000, Alt = 0x40000, Tab = 0x09, PageUp = 0x21, PageDown = 0x22;

        public static int Step(int k)
        {
            if ((k & Alt) != 0 || (k & Control) == 0) return 0;
            int code = k & 0xFFFF;
            bool shift = (k & Shift) != 0;
            if (code == Tab) return shift ? -1 : 1;
            if (shift) return 0;
            if (code == PageDown) return 1;
            if (code == PageUp) return -1;
            return 0;
        }
    }
}
