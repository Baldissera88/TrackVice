namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Text;
    using System.Threading;

    // The view model of the Mobile page, for both layouts (the page of the new layout and the classic dialog). Nothing here
    // draws: it turns what IMobileSource read into rows, group headers with counts, the status strip, the states of the
    // page, the sections of one phone and the text of Copy details. Everything is kept in memory only.

    // The verdict, the age text and the note for a failed app: one small interface so the page can be tested with its own
    // rules, and the real one (MobileVerdicts) is what the page uses.
    public interface IMobileVerdicts
    {
        // The group and the one-line reason of a phone. detail is null until the phone was opened.
        MobileVerdict Of(MobileDevice device, MobileDetail detail, DateTime nowUtc);

        // "2 h ago", "9 days ago".
        string Age(DateTime? utc, DateTime nowUtc);

        // The sentence after the name of a failed app, or the raw code with "see Intune" when the code is not confirmed.
        string AppNote(MobileApp app, MobilePlatform platform);
    }

    // The real rules: MobileJudge for the group, MobileAge for the words, MobileErrors for the codes.
    public sealed class MobileVerdicts : IMobileVerdicts
    {
        // Added by MobileJudge to the reason of a phone that was judged on the list alone. The page says it once instead.
        public const string NotLookedAt = " Apps and profiles not looked at.";

        public MobileVerdict Of(MobileDevice d, MobileDetail detail, DateTime nowUtc)
        {
            return MobileJudge.Judge(d, detail, nowUtc);
        }

        public string Age(DateTime? utc, DateTime nowUtc)
        {
            return MobileAge.Text(utc, nowUtc);
        }

        public string AppNote(MobileApp app, MobilePlatform platform)
        {
            if (app == null) return "";
            return Txt.Clean(MobileErrors.ForApp(app, platform).Line, 200, false) ?? "";
        }
    }

    // ---------------------------------------------------------------------------------------------------------------

    // The words of the page that more than one place needs.
    public static class MobilePageText
    {
        // The phone glyph of the icon font (Segoe MDL2 Assets, CellPhone), for the sidebar and the palette.
        public const string Glyph = "\uE8EA";
        public const string PageTitle = "Mobile", MenuEntry = "Phones and tablets in Intune\u2026";
        public const string Intro = "Phones check in with Intune every few hours. What you see is the last thing Intune heard.";
        public const string SearchCue = "Search phones\u2026";
        public const string ToggleTitle = "Phones and tablets";
        public const string ToggleText = "Also read the status of Android and iOS/iPadOS devices. Asks for two more read permissions.";

        public static string GroupName(MobileGroup g)
        {
            switch (g)
            {
                case MobileGroup.Attention: return "Needs attention";
                case MobileGroup.Waiting: return "Waiting";
                case MobileGroup.Quiet: return "Not checked in";
                default: return "Healthy";
            }
        }

        public static string GroupKey(MobileGroup g)
        {
            switch (g)
            {
                case MobileGroup.Attention: return "attention";
                case MobileGroup.Waiting: return "waiting";
                case MobileGroup.Quiet: return "quiet";
                default: return "healthy";
            }
        }

        public static bool KeyGroup(string key, out MobileGroup g)
        {
            g = MobileGroup.Healthy;
            foreach (MobileGroup x in new MobileGroup[] { MobileGroup.Attention, MobileGroup.Waiting, MobileGroup.Quiet, MobileGroup.Healthy })
                if (GroupKey(x) == key) { g = x; return true; }
            return false;
        }

        public static string PlatformName(MobilePlatform p)
        {
            return p == MobilePlatform.IOS ? "iOS" : p == MobilePlatform.IPadOS ? "iPadOS" : "Android";
        }

        // The short word for the enrolment type, for a row.
        public static string ModeShort(MobileMode m)
        {
            switch (m)
            {
                case MobileMode.AeFullyManaged: return "Fully managed";
                case MobileMode.AeDedicated: return "Dedicated";
                case MobileMode.AeWorkProfileCorporate: return "Work profile";
                case MobileMode.AeWorkProfilePersonal: return "Personal work profile";
                case MobileMode.AndroidDeviceAdmin: return "Device admin";
                case MobileMode.AndroidAosp: return "AOSP";
                case MobileMode.AppleAde: return "ADE";
                case MobileMode.AppleDeviceEnrollment: return "Company Portal";
                case MobileMode.AppleUserEnrollment: return "User enrolment";
                default: return "";
            }
        }

        // The full words, for the details.
        public static string ModeLong(MobileMode m)
        {
            switch (m)
            {
                case MobileMode.AeFullyManaged: return "Android Enterprise, fully managed";
                case MobileMode.AeDedicated: return "Android Enterprise, dedicated device";
                case MobileMode.AeWorkProfileCorporate: return "Android Enterprise, work profile on a company device";
                case MobileMode.AeWorkProfilePersonal: return "Android Enterprise, work profile on a personal device";
                case MobileMode.AndroidDeviceAdmin: return "Android device administrator";
                case MobileMode.AndroidAosp: return "Android Open Source Project (AOSP)";
                case MobileMode.AppleAde: return "Automated Device Enrollment";
                case MobileMode.AppleDeviceEnrollment: return "Device enrolment with Company Portal";
                case MobileMode.AppleUserEnrollment: return "User enrolment";
                default: return "";
            }
        }

        public static string OwnerText(MobileOwner o)
        {
            return o == MobileOwner.Company ? "Company owned" : o == MobileOwner.Personal ? "Personal" : "";
        }

        public static string Count(int n, string one, string many)
        {
            return n.ToString("N0", CultureInfo.InvariantCulture) + " " + (n == 1 ? one : many);
        }
    }

    // One phone as a row of the list. The three lines cut with an ellipsis for the room the page has.
    public sealed class MobileRow
    {
        public MobileDevice Device;
        public MobileVerdict Verdict;
        public MobileGroup Group;
        public string Id, Name, Facts, User, Mode, Age, Reason, Cause;

        // "iPhone 15 · iOS 18.2".
        public string FactsLine(int max)
        {
            return Txt.Short(Facts, max);
        }

        // The one line of a compact row: name, facts, user, age and reason.
        public string CompactLine(int max)
        {
            StringBuilder b = new StringBuilder();
            b.Append(Name);
            if (Facts.Length > 0) b.Append(" \u00b7 ").Append(Facts);
            b.Append(" \u00b7 ").Append(User);
            b.Append(" \u00b7 ").Append(Age);
            if (Reason.Length > 0) b.Append(" \u00b7 ").Append(Reason);
            return Txt.Short(b.ToString(), max);
        }

        // The reason in a compact row, which has little room and shows the age in a column of its own: for a silent phone that
        // Intune lists as not compliant, the part the age does not say.
        public string CompactReason
        {
            get
            {
                if (Verdict == null || !Verdict.SilentNotCompliant) return Reason;
                int dot = Reason.IndexOf(". ", StringComparison.Ordinal);
                return dot > 0 && Reason.StartsWith("Not checked in for", StringComparison.Ordinal) ? Reason.Substring(dot + 2) : Reason;
            }
        }

        // The second line of a comfortable row.
        public string ReasonLine(int max)
        {
            return Txt.Short(Reason, max);
        }
    }

    // A line of the list: a group header or a row.
    public sealed class MobileLine
    {
        public bool IsHeader;
        public MobileGroup Group;
        public string GroupKey, Title, Line;
        public int Count;
        public bool Open;
        public MobileRow Row;
    }

    public sealed class MobileChip
    {
        public MobileGroup Group;
        public string Id, Label;
        public int Count;
        public bool On;
    }

    // What the page shows instead of the list.
    public enum MobilePageKind { Ready, NotSignedIn, ConsentMissing, NoRole, Loading, Empty, Error, Expired }

    public enum MobileCardKind { Problem, Waiting, Note }

    public sealed class MobileStateCard
    {
        public MobilePageKind Kind;
        public MobileCardKind Tone;
        public string Title, Text;
        // Button ids, in order: see MobileButtons.
        public readonly List<string> Buttons = new List<string>();
        // For the Loading card: skeleton rows instead of the list.
        public bool Skeleton;
    }

    public static class MobileButtons
    {
        public const string SignIn = "signin", SignInAgain = "signin-again", CopyAdmin = "copy-admin", CopyRequest = "copy-request",
            Cancel = "cancel", OpenIntune = "open-intune", ReadAgain = "read-again", CopyDetails = "copy-details";

        public static string Label(string id)
        {
            switch (id)
            {
                case SignIn: return "Sign in";
                case SignInAgain: return "Sign in again";
                case CopyAdmin: return AdminConsent.CopyLabel;
                case CopyRequest: return "Copy request";
                case Cancel: return "Cancel";
                case OpenIntune: return "Open in Intune";
                case ReadAgain: return "Read again";
                case CopyDetails: return "Copy details";
                default: return id;
            }
        }
    }

    // The permissions and the messages of the consent-missing and no-role cards.
    public static class MobileConsent
    {
        // The scopes of a sign-in with the mobile ones added, as one string (the space-separated form a sign-in uses).
        public static string ScopesWith(string current)
        {
            StringBuilder b = new StringBuilder((current ?? "").Trim());
            foreach (string need in AppPermissions.MobileScopes())
                if ((current ?? "").IndexOf(need, StringComparison.OrdinalIgnoreCase) < 0) b.Append(b.Length > 0 ? " " : "").Append(need);
            return b.ToString();
        }

        // The scopes to add to the sign-in on Sign in again: only the ones it does not have.
        public static List<string> Missing(string current)
        {
            List<string> l = new List<string>();
            foreach (string need in AppPermissions.MobileScopes())
                if ((current ?? "").IndexOf(need, StringComparison.OrdinalIgnoreCase) < 0) l.Add(need);
            return l;
        }

        // The message for the administrator (Copy message to admin): built from the scopes, with the mobile ones included.
        public static string AdminText(string tenant, string clientId, string currentScopes)
        {
            return AdminConsent.Message(tenant, clientId, ScopesWith(currentScopes));
        }

        // The two permissions the page needs besides the one for managed devices, as "A and B".
        public static string Names()
        {
            List<string> l = new List<string>();
            foreach (string s in AppPermissions.MobileScopes())
            {
                if (string.Equals(s, GraphClient.Scope, StringComparison.OrdinalIgnoreCase)) continue;
                int slash = s.LastIndexOf('/');
                l.Add(slash >= 0 ? s.Substring(slash + 1) : s);
            }
            return string.Join(" and ", l.ToArray());
        }

        // The short message to whoever gives the Intune role (Copy request).
        public static string RoleRequest(string account, string customer)
        {
            return "To follow the phones and tablets of " + (string.IsNullOrEmpty(customer) ? "this organization" : customer) + " in TrackVice I need, for "
                + (string.IsNullOrEmpty(account) ? "my account" : account) + ", an Intune role that can read devices, apps and configuration, such as Read Only Operator. TrackVice only reads.";
        }
    }

    // One item of a section of the details: an app, a profile or a compliance policy.
    public enum MobileItemTone { Bad, Wait, Ok, Quiet }

    public sealed class MobileItem
    {
        public string Name, Status, Code, Note;
        public MobileItemTone Tone;
    }

    public sealed class MobileSection
    {
        public string Key, Title, Summary, Empty;
        // Open by default when something in it needs a look.
        public bool Open;
        // How the read of this part stands when it is not simply read: "Reading\u2026", "Microsoft Graph asked to wait. Reads
        // again at 10:19.", "Read 14:02.". Shown under the title, over the items. "" when there is nothing to say.
        public string Status = "";
        // The status is a wait for Microsoft Graph (drawn as a warning); else it is quiet.
        public bool StatusWaits;
        // Asked for and nothing to show yet.
        public bool Reading;
        public readonly List<MobileItem> Items = new List<MobileItem>();
    }

    public sealed class MobileDetailView
    {
        public string Id, Title, Sub, Note;
        public readonly List<KeyValuePair<string, string>> Facts = new List<KeyValuePair<string, string>>();
        public readonly List<MobileSection> Sections = new List<MobileSection>();
        public readonly List<string> Problems = new List<string>();
        // What each read did, in plain words, for the parts that did not come back fine; shown under the lists.
        public readonly List<string> Diagnostics = new List<string>();
        // The same for every read, ready for the clipboard (Copy diagnostics). Empty before the phone was read.
        public string DiagText = "";
        // The apps, profiles and compliance are not read yet.
        public bool Loading;
    }

    public sealed class MobileViewModel
    {
        public const int ListFreshMinutes = 5, DetailFreshMinutes = 10, SameDeviceSeconds = 30;

        public const string ChipAll = "";

        readonly IMobileVerdicts verdicts;
        readonly Dictionary<string, MobileDetail> details = new Dictionary<string, MobileDetail>();
        readonly Dictionary<string, bool> open = new Dictionary<string, bool>();
        MobileList list;
        List<MobileRow> rows = new List<MobileRow>();

        public bool Compact;
        public string Customer = "";
        // False until the sign-in of the customer exists. The page then asks to sign in.
        public bool SignedIn = true;
        // True while the list is read the first time (or again with nothing to show).
        public bool Loading;
        // A cleaned sentence when the whole read failed.
        public string ErrorText = "";
        // True when the sign-in is known to lack the mobile permissions: the page asks for them before it reads.
        public bool ConsentMissing;
        // Why the sign-in has ended, or "" while it is good. The phones already read stay; only a new sign-in reads again.
        public string ExpiredText = "";
        // The sign-in's scopes, to tell a missing permission from other trouble on the apps and profiles.
        public string Account = "";
        // For tests: the local time of a UTC time.
        public Func<DateTime, DateTime> Local = delegate (DateTime utc) { return utc.ToLocalTime(); };
        // The chip that filters (a group key) or "" for none.
        public string Chip = ChipAll;
        public string Search = "";
        public string Selected;
        public DateTime NowUtc = DateTime.UtcNow;

        public MobileViewModel(IMobileVerdicts verdicts)
        {
            this.verdicts = verdicts ?? new MobileVerdicts();
        }

        public MobileList List { get { return list; } }
        public IMobileVerdicts Verdicts { get { return verdicts; } }

        // ---------- data ----------

        // The list as read. Keeps what the details already have for phones that are still there.
        public void SetList(MobileList l, DateTime nowUtc)
        {
            NowUtc = nowUtc;
            list = l;
            Loading = false;
            ErrorText = "";
            if (l != null)
            {
                List<string> gone = new List<string>();
                HashSet<string> ids = new HashSet<string>();
                foreach (MobileDevice d in l.Devices) if (d != null && !string.IsNullOrEmpty(d.Id)) ids.Add(d.Id);
                foreach (string k in details.Keys) if (!ids.Contains(k)) gone.Add(k);
                foreach (string k in gone) details.Remove(k);
            }
            Rebuild();
        }

        public void SetDetail(string id, MobileDetail d)
        {
            if (string.IsNullOrEmpty(id)) return;
            if (d == null) details.Remove(id); else details[id] = d;
            Rebuild();
        }

        public MobileDetail DetailOf(string id)
        {
            MobileDetail d;
            return id != null && details.TryGetValue(id, out d) ? d : null;
        }

        // A phone that was read is judged on its apps and profiles for this long; after that on the list alone. It is a little
        // more than DetailFreshMinutes, so the open phone, which is read again then, does not leave its group and come back.
        public static readonly TimeSpan DetailCounts = TimeSpan.FromMinutes(DetailFreshMinutes) + TimeSpan.FromSeconds(45);

        static bool IsOld(MobileDetail d, DateTime nowUtc)
        {
            return d != null && d.ReadUtc != DateTime.MinValue && nowUtc - d.ReadUtc > DetailCounts;
        }

        // Time went on: phones whose details became too old are judged again. True when that changed something.
        public bool AgeDetails(DateTime nowUtc)
        {
            foreach (MobileRow r in rows)
                if (!r.Verdict.Stale && IsOld(DetailOf(r.Id), nowUtc)) { NowUtc = nowUtc; Rebuild(); return true; }
            return false;
        }

        // Everything goes: sign-out and customer switch.
        public void Clear()
        {
            list = null;
            details.Clear();
            tried.Clear();
            rows = new List<MobileRow>();
            Selected = null;
            Loading = false;
            ErrorText = "";
        }

        public void Rebuild()
        {
            rows = new List<MobileRow>();
            if (list == null) return;
            foreach (MobileDevice d in list.Devices)
            {
                if (d == null || string.IsNullOrEmpty(d.Id)) continue;
                MobileDetail det = DetailOf(d.Id);
                bool old = IsOld(det, NowUtc);
                // While the first read of a phone runs it is judged on the list, so it does not change its group part by part.
                bool running = det != null && det.Parts.FirstReadRunning;
                MobileVerdict v = verdicts.Of(d, old || running ? null : det, NowUtc);
                if (v == null) { v = new MobileVerdict(); v.Group = MobileGroup.Healthy; }
                v.Stale = old;
                MobileRow r = new MobileRow();
                r.Device = d;
                r.Verdict = v;
                r.Group = v.Group;
                r.Id = d.Id;
                r.Name = Clean(d.Name, "(no name)");
                string model = Clean(d.Model, Clean(d.Maker, ""));
                string os = MobilePageText.PlatformName(d.Platform) + (string.IsNullOrEmpty(d.OsVersion) ? "" : " " + Clean(d.OsVersion, ""));
                r.Facts = model.Length > 0 ? model + " \u00b7 " + os : os;
                r.User = UserOf(d);
                r.Mode = MobilePageText.ModeShort(d.Mode);
                r.Age = verdicts.Age(d.LastSyncUtc, NowUtc);
                r.Reason = Clean(v.Reason, "");
                r.Cause = v.Cause ?? "";
                // A phone judged on the list alone says so in the reason; the page says it once (NoDetailLine).
                if (!v.HasDetail && r.Reason.EndsWith(MobileVerdicts.NotLookedAt.Trim(), StringComparison.Ordinal))
                    r.Reason = r.Reason.Substring(0, r.Reason.Length - MobileVerdicts.NotLookedAt.Trim().Length).TrimEnd();
                if (old) r.Reason += " Apps and profiles last read " + TimeText(det.ReadUtc) + ".";
                r.Reason = ListReason(r.Reason);
                rows.Add(r);
            }
            rows.Sort(delegate (MobileRow a, MobileRow b)
            {
                int c = ((int)a.Group).CompareTo((int)b.Group);
                if (c != 0) return c;
                // Needs attention and Not checked in: the phone seen last comes first, because it is the one somebody can fix.
                // Waiting: the phone that waited longest. Ties, and Healthy, by name.
                DateTime ta = MobileGroups.Seen(a.Device), tb = MobileGroups.Seen(b.Device);
                c = a.Group == MobileGroup.Healthy ? 0 : a.Group == MobileGroup.Waiting ? ta.CompareTo(tb) : tb.CompareTo(ta);
                if (c != 0) return c;
                return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
            });
        }

        // The reason on a row is the first two sentences (the item and what is wrong with it) and the count of more problems.
        // The advice that follows is in the details of the phone.
        static string ListReason(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            string tail = "";
            System.Text.RegularExpressions.Match m = System.Text.RegularExpressions.Regex.Match(s, @" (\d+ more problems?\.)$");
            if (m.Success) { tail = " " + m.Groups[1].Value; s = s.Substring(0, m.Index); }
            string[] parts = s.Split(new string[] { ". " }, StringSplitOptions.None);
            if (parts.Length <= 2) return s + tail;
            return parts[0] + ". " + (parts[1].EndsWith(".", StringComparison.Ordinal) ? parts[1] : parts[1] + ".") + tail;
        }

        static string Clean(string s, string fallback)
        {
            string c = Txt.Clean(s, Session.MaxName, false);
            if (c != null) c = c.Trim();
            return string.IsNullOrEmpty(c) ? fallback : c;
        }

        static string UserOf(MobileDevice d)
        {
            string n = Clean(d.UserName, "");
            if (n.Length > 0) return n;
            string u = Clean(d.Upn, "");
            return u.Length > 0 ? u : "(no user)";
        }

        // ---------- the list ----------

        public List<MobileRow> AllRows { get { return rows; } }

        public int Total { get { return rows.Count; } }

        static bool Has(string hay, string needle)
        {
            return hay != null && hay.IndexOf(needle, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        // Name, user (name and UPN), serial and model (and maker).
        public static bool Matches(MobileRow r, string text)
        {
            string t = (text ?? "").Trim();
            if (t.Length == 0) return true;
            MobileDevice d = r.Device;
            return Has(d.Name, t) || Has(d.UserName, t) || Has(d.Upn, t) || Has(d.Serial, t) || Has(d.Model, t) || Has(d.Maker, t);
        }

        List<MobileRow> Searched()
        {
            List<MobileRow> l = new List<MobileRow>();
            foreach (MobileRow r in rows) if (Matches(r, Search)) l.Add(r);
            return l;
        }

        // The rows the page shows: the search, then the chip. Fold state is not applied (see Entries).
        public List<MobileRow> Visible()
        {
            List<MobileRow> l = new List<MobileRow>();
            foreach (MobileRow r in Searched())
                if (Chip.Length == 0 || MobilePageText.GroupKey(r.Group) == Chip) l.Add(r);
            return l;
        }

        // The chips of the strip, in the order of the groups. Counts follow the search, so they match what is found.
        public List<MobileChip> Chips()
        {
            int[] n = new int[4];
            foreach (MobileRow r in Searched()) n[(int)r.Group]++;
            List<MobileChip> l = new List<MobileChip>();
            foreach (MobileGroup g in new MobileGroup[] { MobileGroup.Attention, MobileGroup.Waiting, MobileGroup.Quiet, MobileGroup.Healthy })
            {
                MobileChip c = new MobileChip();
                c.Group = g;
                c.Id = MobilePageText.GroupKey(g);
                c.Label = MobilePageText.GroupName(g);
                c.Count = n[(int)g];
                c.On = Chip == c.Id;
                l.Add(c);
            }
            return l;
        }

        // A click on a chip filters to its group; a click on the chip that is on shows every group again.
        public void ClickChip(string id)
        {
            Chip = Chip == id ? ChipAll : (id ?? ChipAll);
        }

        public const string NoDetailText = "Apps and profiles are read when you open a phone";

        // The one quiet line of the page when some phone was judged on compliance, check-in and enrolment age only.
        public string NoDetailLine()
        {
            foreach (MobileRow r in rows) if (!r.Verdict.HasDetail) return NoDetailText;
            return "";
        }

        // "Android 88 · iOS 40 · iPadOS 14", over every phone of the customer.
        public string PlatformLine()
        {
            int a = 0, i = 0, p = 0;
            foreach (MobileRow r in rows)
            {
                if (r.Device.Platform == MobilePlatform.Android) a++;
                else if (r.Device.Platform == MobilePlatform.IPadOS) p++;
                else i++;
            }
            List<string> parts = new List<string>();
            if (a > 0) parts.Add("Android " + a);
            if (i > 0) parts.Add("iOS " + i);
            if (p > 0) parts.Add("iPadOS " + p);
            return string.Join(" \u00b7 ", parts.ToArray());
        }

        // ---------- groups and folds ----------

        public static bool OpenByDefault(MobileGroup g)
        {
            return g == MobileGroup.Attention || g == MobileGroup.Waiting;
        }

        // The group is shown open: the user's choice, else the default. A search opens every group it found something in.
        public bool IsOpen(MobileGroup g)
        {
            if ((Search ?? "").Trim().Length > 0) return true;
            bool v;
            if (open.TryGetValue(MobilePageText.GroupKey(g), out v)) return v;
            return OpenByDefault(g);
        }

        public void Toggle(MobileGroup g)
        {
            open[MobilePageText.GroupKey(g)] = !IsOpen(g);
        }

        public void SetOpen(MobileGroup g, bool value)
        {
            open[MobilePageText.GroupKey(g)] = value;
        }

        public void ExpandAll()
        {
            foreach (MobileGroup g in new MobileGroup[] { MobileGroup.Attention, MobileGroup.Waiting, MobileGroup.Quiet, MobileGroup.Healthy }) open[MobilePageText.GroupKey(g)] = true;
        }

        public void CollapseAll()
        {
            foreach (MobileGroup g in new MobileGroup[] { MobileGroup.Attention, MobileGroup.Waiting, MobileGroup.Quiet, MobileGroup.Healthy }) open[MobilePageText.GroupKey(g)] = false;
        }

        // The remembered choices (MobilePrefs.Groups), and the choices to remember.
        public void LoadFolds(IDictionary<string, bool> saved)
        {
            open.Clear();
            if (saved != null) foreach (KeyValuePair<string, bool> k in saved) open[k.Key] = k.Value;
        }

        public Dictionary<string, bool> Folds()
        {
            return new Dictionary<string, bool>(open);
        }

        // The header and the rows of each group that has rows. A folded group is its header only.
        public List<MobileLine> Entries()
        {
            List<MobileLine> l = new List<MobileLine>();
            List<MobileRow> vis = Visible();
            foreach (MobileGroup g in new MobileGroup[] { MobileGroup.Attention, MobileGroup.Waiting, MobileGroup.Quiet, MobileGroup.Healthy })
            {
                List<MobileRow> mine = vis.FindAll(delegate (MobileRow r) { return r.Group == g; });
                if (mine.Count == 0) continue;
                MobileLine h = new MobileLine();
                h.IsHeader = true;
                h.Group = g;
                h.GroupKey = MobilePageText.GroupKey(g);
                h.Title = MobilePageText.GroupName(g);
                h.Count = mine.Count;
                h.Open = IsOpen(g);
                h.Line = HeaderLine(g, mine);
                l.Add(h);
                if (!h.Open) continue;
                foreach (MobileRow r in mine)
                {
                    MobileLine e = new MobileLine();
                    e.Group = g;
                    e.GroupKey = h.GroupKey;
                    e.Row = r;
                    l.Add(e);
                }
            }
            return l;
        }

        // What a group says next to its count: the causes, how long the phones were quiet, or how many were only partly read.
        string HeaderLine(MobileGroup g, List<MobileRow> mine)
        {
            if (g == MobileGroup.Attention || g == MobileGroup.Waiting) return CauseLine(mine);
            if (g == MobileGroup.Healthy)
                return MobileGroups.HealthyLine(mine.ConvertAll(delegate (MobileRow r) { return r.Verdict; }));
            if (g != MobileGroup.Quiet) return "";
            int min = int.MaxValue, max = -1, never = 0, notCompliant = 0;
            foreach (MobileRow r in mine)
            {
                if (r.Verdict.SilentNotCompliant) notCompliant++;
                if (!r.Device.LastSyncUtc.HasValue) { never++; continue; }
                int days = Math.Max(0, (int)(NowUtc - r.Device.LastSyncUtc.Value).TotalDays);
                if (days < min) min = days;
                if (days > max) max = days;
            }
            if (max < 0) return "never checked in";
            string span = min == max ? "last check-in " + min + (min == 1 ? " day ago" : " days ago") : "last check-in " + min + " to " + max + " days ago";
            return (never > 0 ? span + ", " + never + " never" : span) + MobileGroups.SilentTail(notCompliant);
        }

        // "214 not compliant, 12 with a failed app": what the phones of a group were put there for, most first. Empty when no
        // phone says why.
        public static string CauseLine(List<MobileRow> mine)
        {
            List<string> order = new List<string>();
            Dictionary<string, int> n = new Dictionary<string, int>();
            foreach (MobileRow r in mine)
            {
                string c = r.Cause ?? "";
                if (c.Length == 0) continue;
                if (!n.ContainsKey(c)) { n[c] = 0; order.Add(c); }
                n[c]++;
            }
            // Most first; the order of first sight breaks a tie.
            List<string> sorted = new List<string>();
            foreach (string c in order)
            {
                int at = sorted.Count;
                while (at > 0 && n[sorted[at - 1]] < n[c]) at--;
                sorted.Insert(at, c);
            }
            List<string> parts = new List<string>();
            foreach (string c in sorted) parts.Add(n[c].ToString("N0", CultureInfo.InvariantCulture) + " " + c);
            return string.Join(", ", parts.ToArray());
        }

        public const string ExplainText = "Needs attention counts phones that Intune lists as not compliant (or in conflict or error) and phones with a failed required app or a profile in error, the phone seen last first. Waiting counts a grace period, pending work and new enrolments. Not checked in counts phones silent for a week, and every phone silent for more than 30 days, also one Intune lists as not compliant: a phone that is switched off cannot become compliant.";
        public const string NoPolicyHint = " Many not compliant at once? Check in Intune: Compliance, Compliance policy settings, \"Mark devices with no compliance policy assigned as\".";

        public const string ExplainShortText = "Each group says why its phones are there. Not checked in: silent for a week, or for more than 30 days whatever Intune lists.";

        // The one short line under the chips. The headers of the groups say why each phone is where it is, so the line only
        // adds the rule a header cannot show; the whole account (ExplainLine) is its tooltip and in Help. When most of Needs
        // attention is "not compliant" from the list alone, the line is where that often comes from: it is what to do.
        public string ExplainShort()
        {
            string all = ExplainLine();
            if (all.Length == 0) return "";
            return all.EndsWith(NoPolicyHint, StringComparison.Ordinal) ? NoPolicyHint.Trim() : ExplainShortText;
        }

        // ExplainLine as a tooltip: a sentence a line, so it is not one line as wide as the screen.
        public string ExplainTip()
        {
            return ExplainLine().Replace(". ", ".\n").Replace("? ", "?\n");
        }

        // What the numbers count, in full. When most of Needs attention is "not compliant" from the list alone, it also says
        // where that often comes from.
        public string ExplainLine()
        {
            if (rows.Count == 0) return "";
            int attention = 0, fromList = 0;
            foreach (MobileRow r in rows)
            {
                if (r.Group != MobileGroup.Attention) continue;
                attention++;
                if (MobileCause.FromList(r.Cause)) fromList++;
            }
            string t = ExplainText;
            if (attention >= 10 && fromList * 2 > attention) t += NoPolicyHint;
            return t;
        }

        // False: no phone is chosen for the person. The details then stay empty until they open one, and nothing is read for a
        // phone they did not ask for (the page sets it). True: the first row shown is chosen when none is.
        public bool AutoSelect = true;

        // The phone the details show: the choice if it is still among the found phones, else the first row shown.
        public MobileRow SelectedRow()
        {
            List<MobileRow> vis = Visible();
            foreach (MobileRow r in vis) if (r.Id == Selected) return r;
            // The choice is kept: it shows again when the search or the chip that hides it is taken away.
            if (!AutoSelect) return null;
            foreach (MobileLine e in Entries()) if (!e.IsHeader) { Selected = e.Row.Id; return e.Row; }
            if (vis.Count > 0) { Selected = vis[0].Id; return vis[0]; }
            Selected = null;
            return null;
        }

        public MobileRow RowOf(string id)
        {
            foreach (MobileRow r in rows) if (r.Id == id) return r;
            return null;
        }

        // The first phone whose name, user or serial has the text, for --pick.
        public MobileRow Find(string text)
        {
            if (string.IsNullOrEmpty(text)) return null;
            foreach (MobileRow r in rows) if (Has(r.Name, text) || Has(r.Device.Serial, text) || Has(r.User, text)) return r;
            return null;
        }

        // ---------- the strip and the states ----------

        // "Read 14:02", or "" before the first read.
        public string ReadLine()
        {
            if (list == null || list.ReadUtc == DateTime.MinValue) return "";
            return "Read " + Local(list.ReadUtc).ToString("HH:mm", CultureInfo.InvariantCulture);
        }

        // The same, and how old the list is once it is older than it should get ("Read 14:02, 12 min ago"): the page reads the
        // list again every five minutes, so an older one means a read did not come through.
        public string ReadLine(DateTime nowUtc)
        {
            string t = ReadLine();
            if (t.Length == 0) return t;
            TimeSpan age = nowUtc - list.ReadUtc;
            if (age < TimeSpan.FromMinutes(ListFreshMinutes + 1)) return t;
            return t + ", " + verdicts.Age(list.ReadUtc, nowUtc);
        }

        // The line over the list while Graph asked to wait. The phones already read stay on the page.
        public string ThrottleLine()
        {
            if (list == null || !list.Throttled) return "";
            string at = list.WaitUntilUtc > DateTime.MinValue ? " Reads again at " + Local(list.WaitUntilUtc).ToString("HH:mm", CultureInfo.InvariantCulture) + "." : "";
            return GraphClientErrors.WaitWords(list.WaitStatus) + "." + at + " Refresh tries now." + (string.IsNullOrEmpty(SharedLimit) ? "" : " " + SharedLimit);
        }

        // Set by the page: the note on the request limit the default sign-in app shares (GraphClient.SharedLimitText), or "".
        public string SharedLimit = "";

        // A line for a list that holds only a part of the phones, and for a problem of the list that did not stop it.
        public string PartialLine()
        {
            if (list == null) return "";
            List<string> l = new List<string>();
            if (list.Partial && !list.Throttled) l.Add("Only a part of the phones was read.");
            foreach (string p in list.Problems) if (!string.IsNullOrEmpty(p)) l.Add(Txt.Clean(p, 300, false));
            return string.Join(" ", l.ToArray());
        }

        // The state of the page: Ready, or the card that takes the place of the list (see PLAN, section 4).
        public MobilePageKind Kind
        {
            get
            {
                if (!SignedIn) return MobilePageKind.NotSignedIn;
                if (ConsentMissing) return MobilePageKind.ConsentMissing;
                if (ExpiredText.Length > 0 && (list == null || list.Devices.Count == 0)) return MobilePageKind.Expired;
                if (list == null) return Loading ? MobilePageKind.Loading : ErrorText.Length > 0 ? MobilePageKind.Error : MobilePageKind.Loading;
                if (list.NeedsScope) return MobilePageKind.ConsentMissing;
                if (list.NoRole) return MobilePageKind.NoRole;
                if (list.Devices.Count == 0)
                {
                    if (list.Throttled) return MobilePageKind.Loading;
                    if (list.Problems.Count > 0) return MobilePageKind.Error;
                    return MobilePageKind.Empty;
                }
                return MobilePageKind.Ready;
            }
        }

        public MobileStateCard Card()
        {
            MobilePageKind k = Kind;
            if (k == MobilePageKind.Ready) return null;
            MobileStateCard c = new MobileStateCard();
            c.Kind = k;
            string who = string.IsNullOrEmpty(Customer) ? "this customer" : Customer;
            switch (k)
            {
                case MobilePageKind.NotSignedIn:
                    c.Tone = MobileCardKind.Note;
                    c.Title = "Not signed in";
                    c.Text = "Sign in to the customer's Intune to see its phones and tablets.";
                    c.Buttons.Add(MobileButtons.SignIn);
                    break;
                case MobilePageKind.ConsentMissing:
                    c.Tone = MobileCardKind.Waiting;
                    c.Title = "Two more permissions are needed";
                    c.Text = "To see app and profile status, the sign-in needs two more read permissions: " + MobileConsent.Names() + ". Sign in again to ask for them. If the tenant needs an administrator to approve, copy the message and send it. TrackVice only reads.";
                    c.Buttons.Add(MobileButtons.SignInAgain);
                    c.Buttons.Add(MobileButtons.CopyAdmin);
                    break;
                case MobilePageKind.Expired:
                    c.Tone = MobileCardKind.Waiting;
                    c.Title = "The sign-in has expired";
                    c.Text = Txt.Clean(ExpiredText, 300, false);
                    c.Buttons.Add(MobileButtons.SignInAgain);
                    break;
                case MobilePageKind.NoRole:
                    c.Tone = MobileCardKind.Problem;
                    c.Title = "Intune does not show devices to this account";
                    c.Text = "Intune refused to show devices to your account. Ask for an Intune role such as Read Only Operator. " + GraphClientErrors.Pim;
                    c.Buttons.Add(MobileButtons.CopyRequest);
                    c.Buttons.Add(MobileButtons.ReadAgain);
                    break;
                case MobilePageKind.Loading:
                    c.Tone = MobileCardKind.Waiting;
                    c.Title = "Reading phones from Intune\u2026";
                    c.Text = list != null && list.Throttled ? ThrottleLine() : "This can take a minute for a customer with many phones.";
                    c.Skeleton = true;
                    c.Buttons.Add(MobileButtons.Cancel);
                    break;
                case MobilePageKind.Empty:
                    c.Tone = MobileCardKind.Note;
                    c.Title = "No phones or tablets";
                    c.Text = "No Android or iOS/iPadOS devices are enrolled in Intune for " + who + ".";
                    c.Buttons.Add(MobileButtons.OpenIntune);
                    break;
                default:
                    c.Tone = MobileCardKind.Problem;
                    c.Title = "The phones could not be read";
                    c.Text = ErrorText.Length > 0 ? ErrorText : (list != null && list.Problems.Count > 0 ? Txt.Clean(list.Problems[0], 300, false) : "Intune did not answer.");
                    c.Buttons.Add(MobileButtons.ReadAgain);
                    c.Buttons.Add(MobileButtons.CopyDetails);
                    break;
            }
            return c;
        }

        // The text of Copy details for a card of the Error state: what failed, no secrets.
        public string ErrorDetails()
        {
            StringBuilder b = new StringBuilder();
            b.Append("TrackVice, phones and tablets").Append("\r\n");
            b.Append("Customer: ").Append(string.IsNullOrEmpty(Customer) ? "(none)" : Customer).Append("\r\n");
            if (ErrorText.Length > 0) b.Append("Problem: ").Append(ErrorText).Append("\r\n");
            if (list != null) foreach (string p in list.Problems) if (!string.IsNullOrEmpty(p)) b.Append("Problem: ").Append(Txt.Clean(p, 300, false)).Append("\r\n");
            if (list != null && !string.IsNullOrEmpty(list.Raw)) b.Append("Raw answer: ").Append(MobileDiag.SafeLong(list.Raw, 1000)).Append("\r\n");
            return b.ToString().TrimEnd('\r', '\n');
        }

        // ---------- cache rules ----------

        public bool ListIsFresh(DateTime nowUtc)
        {
            // The tenant has no Intune: the answer stays the same until the person asks again.
            if (list != null && list.NotForTenant) return true;
            // Graph asked to wait, or the last read failed: the list is not read again before the time that was set then.
            if (list != null && list.WaitUntilUtc > DateTime.MinValue) return nowUtc < list.WaitUntilUtc;
            return list != null && list.ReadUtc != DateTime.MinValue && nowUtc - list.ReadUtc < TimeSpan.FromMinutes(ListFreshMinutes);
        }

        public bool DetailIsFresh(string id, DateTime nowUtc)
        {
            MobileDetail d = DetailOf(id);
            if (d == null) return false;
            // A read that was begun and not ended (the person opened another phone meanwhile) goes on when the phone is opened.
            if (MobileSteps.Unfinished(d)) return false;
            // A part waits for Microsoft Graph and may still be read by itself: the reader sleeps for it and reads it once.
            if (MobileSteps.AutoWait(d).HasValue) return false;
            // A detail without parts (read in one go) that Graph asked to wait for is due when the wait is over.
            if (!Staged(d) && d.WaitUntilUtc.HasValue) return nowUtc < d.WaitUntilUtc.Value;
            return nowUtc - d.ReadUtc < TimeSpan.FromMinutes(DetailFreshMinutes);
        }

        // Refresh this phone: never sooner than 30 s after the last read or attempt of the same phone, and never before the time
        // Graph asked to wait until. A read that is not ended may always go on: the reader sends nothing twice and nothing
        // before Graph's time.
        public bool MayReadAgain(string id, DateTime nowUtc)
        {
            MobileDetail d = DetailOf(id);
            if (d != null && (MobileSteps.Unfinished(d) || MobileSteps.AutoWait(d).HasValue)) return true;
            if (d != null && d.WaitUntilUtc.HasValue && nowUtc < d.WaitUntilUtc.Value) return false;
            DateTime at;
            if (id != null && tried.TryGetValue(id, out at) && nowUtc - at < TimeSpan.FromSeconds(SameDeviceSeconds)) return false;
            return d == null || nowUtc - d.ReadUtc >= TimeSpan.FromSeconds(SameDeviceSeconds);
        }

        // True when a part of the phone waits for Microsoft Graph and the person may ask before the end of the wait: with the
        // button only, and not within 30 seconds of the last try.
        public bool MayTryNow(string id, DateTime nowUtc)
        {
            MobileDetail d = DetailOf(id);
            if (d == null || MobileSteps.Unfinished(d) || !d.WaitUntilUtc.HasValue || nowUtc >= d.WaitUntilUtc.Value) return false;
            DateTime at;
            return id == null || !tried.TryGetValue(id, out at) || nowUtc - at >= TimeSpan.FromSeconds(SameDeviceSeconds);
        }

        // Why MayReadAgain says no.
        public string NotYetText(string id, DateTime nowUtc)
        {
            MobileDetail d = DetailOf(id);
            if (d != null && d.WaitUntilUtc.HasValue && nowUtc < d.WaitUntilUtc.Value) return WaitNote(d.WaitUntilUtc.Value);
            return "This phone was read a moment ago.";
        }

        // When a read of a phone last began or ended, whatever came of it.
        readonly Dictionary<string, DateTime> tried = new Dictionary<string, DateTime>();

        public void Tried(string id, DateTime nowUtc)
        {
            if (!string.IsNullOrEmpty(id)) tried[id] = nowUtc;
        }

        // The read of the phone was dropped before anything was sent (the person opened another): it may be asked for at once.
        public void Untried(string id)
        {
            if (id != null) tried.Remove(id);
        }

        // The page draws often, and every time asks whether the open phone must be read: yes when it was not read or is old
        // (or when the person asks), and it may be read.
        public bool ShouldRead(string id, DateTime nowUtc, bool asked)
        {
            return (asked || !DetailIsFresh(id, nowUtc)) && MayReadAgain(id, nowUtc);
        }

        // True for a detail that was read in steps: its parts say how each of them stands.
        public static bool Staged(MobileDetail d)
        {
            if (d == null) return false;
            foreach (MobilePart p in d.Parts.All) if (p.State != MobilePartState.Read || p.ReadUtc != DateTime.MinValue) return true;
            return false;
        }

        // ---------- the details of one phone ----------

        public MobileDetailView Detail(string id)
        {
            MobileRow row = RowOf(id);
            if (row == null) return null;
            MobileDevice d = row.Device;
            MobileDetail det = DetailOf(id);
            MobileDetailView v = new MobileDetailView();
            v.Id = id;
            v.Title = row.Name;
            List<string> sub = new List<string>();
            string model = Clean(d.Model, Clean(d.Maker, ""));
            if (model.Length > 0) sub.Add(model);
            sub.Add(MobilePageText.PlatformName(d.Platform) + (string.IsNullOrEmpty(d.OsVersion) ? "" : " " + Clean(d.OsVersion, "")));
            string owner = MobilePageText.OwnerText(d.Owner);
            if (owner.Length > 0) sub.Add(owner);
            if (d.Supervised == true) sub.Add("Supervised");
            v.Sub = string.Join(" \u00b7 ", sub.ToArray());
            string upn = Clean(d.Upn, "");
            string name = Clean(d.UserName, "");
            string user = name.Length > 0 && upn.Length > 0 ? name + " (" + upn + ")" : name.Length > 0 ? name : upn.Length > 0 ? upn : "No user";
            Fact(v, "User", user);
            Fact(v, "Enrolled", EnrolledText(d, det));
            Fact(v, "Check-in", CheckInText(d));
            string comp = Clean(d.Compliance, "");
            if (comp.Length > 0) Fact(v, "Compliance", ComplianceText(comp));
            string serial = Clean(d.Serial, "");
            Fact(v, "Serial", serial.Length > 0 ? serial : "Not reported for this enrolment type");
            if (det == null)
            {
                // Not asked for yet: the three parts are there and say so, never an empty panel.
                v.Loading = true;
                det = new MobileDetail();
                det.Device = d;
                MobileSteps.Begin(det, true, DateTime.MinValue);
            }
            bool staged = Staged(det);
            if (det.ReadUtc != DateTime.MinValue && !det.Parts.FirstReadRunning) Fact(v, "Details", ReadText(det));
            v.Sections.Add(AppsSection(det, d.Platform));
            v.Sections.Add(PolicySection("profiles", "Configuration profiles", det.Profiles, "No configuration profiles are assigned."));
            v.Sections.Add(PolicySection("compliance", "Compliance policies", det.Compliance, "No compliance policies are assigned."));
            foreach (MobileSection s in v.Sections)
            {
                if (staged) Mark(s, det);
                // A part that could not be read is not "none assigned": its section says it was not read (the reason is below).
                else if (s.Items.Count == 0 && NotRead(det, s.Key)) { s.Empty = NotReadText; s.Open = true; }
            }
            foreach (string p in det.Problems)
                if (!string.IsNullOrEmpty(p) && !(staged && SaidInSection(det, p))) v.Problems.Add(Txt.Clean(p, 300, false));
            foreach (string p in MobileDiag.PlainFailed(Shown(det.Diag, staged))) v.Diagnostics.Add(Txt.Clean(p, 600, false));
            v.DiagText = det.Diag.Count > 0 ? MobileDiag.Copy(det.Diag) : "";
            if (!staged && det.WaitUntilUtc.HasValue && det.WaitUntilUtc.Value > NowUtc) v.Note = WaitNote(det.WaitUntilUtc.Value);
            return v;
        }

        public const string ReadingText = "Reading\u2026", ReadingAgainText = "Reading again\u2026";
        public const string NoneReadText = "None in what was read.";

        // How long a section has to say that Microsoft Graph asked to wait: with the time it reads again by itself, or, once
        // that one read was used, with what the person can do.
        public string PartWaitText(MobilePart p)
        {
            string at = p.WaitUntilUtc.HasValue ? Local(p.WaitUntilUtc.Value).ToString("HH:mm", CultureInfo.InvariantCulture) : "";
            string words = GraphClientErrors.WaitWords(p.WaitStatus);
            if (!p.Retried) return words + "." + (at.Length > 0 ? " Reads again at " + at + "." : "");
            return words + (at.Length > 0 && p.WaitStatus != 504 ? " until " + at : "") + ". Refresh this reads it now.";
        }

        // What a section says about the read of its part: it is being read, it waits for Microsoft Graph, it was not read, or
        // it shows an older read than the rest.
        void Mark(MobileSection s, MobileDetail det)
        {
            MobileParts ps = det.Parts;
            MobilePart a = s.Key == "apps" ? ps.Apps : s.Key == "compliance" ? ps.Compliance : ps.Profiles;
            MobilePart b = s.Key == "profiles" ? ps.Catalog : null;
            bool has = a.Has || (b != null && b.Has);
            if (!has)
            {
                s.Items.Clear();
                s.Open = true;
                bool reading = a.State == MobilePartState.Reading || (b != null && b.State == MobilePartState.Reading);
                MobilePart w = b != null && b.State == MobilePartState.Waiting ? b : a.State == MobilePartState.Waiting ? a : null;
                if (reading) { s.Reading = true; s.Summary = "reading"; s.Empty = ""; s.Status = ReadingText; }
                else if (w != null) { s.Summary = "waiting"; s.Empty = ""; s.Status = PartWaitText(w); s.StatusWaits = true; }
                else { s.Summary = "not read"; s.Empty = NotReadText; }
                return;
            }
            // Profiles come from two reads. The report holds every kind of profile, so once it is read there is nothing more to
            // say; until then the section shows what the other read gave and says how the report stands.
            MobilePart p = a;
            string lead = "";
            if (b != null)
            {
                if (b.State == MobilePartState.Read || !a.Has) p = b;
                else { p = b; lead = "Settings catalog profiles: "; }
            }
            string shown = lead.Length == 0 && p.ReadUtc != DateTime.MinValue ? "Shown as read " + TimeText(p.ReadUtc) + ". " : "";
            switch (p.State)
            {
                case MobilePartState.Reading:
                    s.Status = lead.Length > 0 ? lead + (p.Has ? "reading again\u2026" : "reading\u2026") : p.Has ? ReadingAgainText : ReadingText;
                    // More is on its way: the head says so too, because a folded section does not show its status.
                    if (!p.Has) s.Summary = More(s.Summary, "more being read");
                    break;
                case MobilePartState.Waiting:
                    s.Status = lead + shown + PartWaitText(p);
                    s.StatusWaits = true;
                    s.Open = true;
                    s.Summary = More(s.Summary, p.Has ? "waiting to be read again" : "more waiting");
                    break;
                case MobilePartState.Failed:
                    s.Status = lead.Length > 0 ? "Settings catalog profiles were not read. The reason is under the lists." : shown + "It could not be read again. The reason is under the lists.";
                    s.Open = true;
                    s.Summary = More(s.Summary, p.Has ? "not read again" : "partly read");
                    break;
                default:
                    // Read at another time than the rest (after a wait): the section says when.
                    if (p.ReadUtc != DateTime.MinValue && det.ReadUtc != DateTime.MinValue && Math.Abs((p.ReadUtc - det.ReadUtc).TotalSeconds) >= 60) s.Status = "Read " + TimeText(p.ReadUtc) + ".";
                    break;
            }
            // Nothing to list, and a read of the section is not there: that is not "none assigned". The status says how the
            // read stands; when it failed, the section says that nothing is in what was read.
            if (s.Items.Count == 0 && p.State != MobilePartState.Read) s.Empty = p.State == MobilePartState.Failed ? NoneReadText : "";
        }

        static string More(string summary, string what)
        {
            return string.IsNullOrEmpty(summary) ? what : summary + ", " + what;
        }

        // True for a line of Problems whose part still waits or is being read: its section says so, and the line under the
        // lists would say it twice.
        static bool SaidInSection(MobileDetail det, string problem)
        {
            MobileParts ps = det.Parts;
            foreach (string[] k in NotReadStarts)
            {
                if (!problem.StartsWith(k[1], StringComparison.Ordinal)) continue;
                MobilePart p = k[0] == "apps" ? ps.Apps : k[0] == "compliance" ? ps.Compliance : ps.Catalog;
                return p.State == MobilePartState.Waiting || p.State == MobilePartState.Reading;
            }
            return false;
        }

        // "Apps and profiles read 14:02".
        string ReadText(MobileDetail det)
        {
            bool apps = !NotRead(det, "apps"), profiles = !NotRead(det, "profiles");
            return "Apps and profiles " + (apps && profiles ? "read " : apps || profiles ? "partly read " : "not read, asked for ") + TimeText(det.ReadUtc);
        }

        // "14:02", with the day in front when it is not today.
        string TimeText(DateTime utc)
        {
            DateTime local = Local(utc);
            return local.ToString(local.Date == Local(NowUtc).Date ? "HH:mm" : "d MMM HH:mm", CultureInfo.InvariantCulture);
        }

        // The reads whose failure the person needs to see. Not the name of the enrolment profile, and not a read that came when
        // it was asked for again (alone, or after a wait). For a phone read in steps, not a wait either: the section of the
        // part says it. Copy diagnostics has them all.
        static List<MobileDiagLine> Shown(List<MobileDiagLine> all, bool staged)
        {
            List<MobileDiagLine> l = new List<MobileDiagLine>();
            for (int i = 0; i < all.Count; i++)
            {
                string part = all[i].Part;
                if (part == GraphMobileSource.ProfilePart) continue;
                if (staged && all[i].Waited) continue;
                if ((staged || part == GraphMobileSource.ReportPart) && all.FindIndex(i + 1, delegate (MobileDiagLine x) { return x.Part == part && x.Ok; }) >= 0) continue;
                l.Add(all[i]);
            }
            return l;
        }

        public string WaitNote(DateTime untilUtc)
        {
            return "Microsoft Graph asked to wait. Reading again at " + Local(untilUtc).ToString("HH:mm", CultureInfo.InvariantCulture) + ".";
        }

        // The diagnostics of a phone for the clipboard: endpoints without ids, statuses, Graph's codes and words. No phone,
        // no user, no token. Empty when the phone was not read.
        public string CopyDiagnostics(string id)
        {
            MobileDetail det = DetailOf(id);
            if (det == null) return "";
            string t = MobileDiag.Copy(det.Diag);
            // How many devices the list read for its phones: a filter that Intune ignores would read every PC too.
            if (list != null && list.Requests > 0)
                t += "\r\nThe list | " + list.Requests.ToString(CultureInfo.InvariantCulture) + (list.Requests == 1 ? " request | " : " requests | ")
                    + list.DevicesRead.ToString(CultureInfo.InvariantCulture) + " devices read | " + list.Devices.Count.ToString(CultureInfo.InvariantCulture) + " phones and tablets shown";
            return t;
        }

        public const string NotReadText = "Not read. The reason is under the lists.";

        // The first words of the line MobileDetail.Problems has for a part that could not be read (GraphMobileSource), per section.
        static readonly string[][] NotReadStarts =
        {
            new string[] { "apps", "App status not read" },
            new string[] { "profiles", "Configuration profiles not read" },
            new string[] { "profiles", "Settings catalog profiles not read" },
            new string[] { "compliance", "Compliance not read" },
        };

        // True when the part of the section could not be read, or the phone could not be read at all.
        static bool NotRead(MobileDetail det, string key)
        {
            if (Staged(det))
            {
                MobileParts ps = det.Parts;
                return key == "apps" ? !ps.Apps.Has : key == "compliance" ? !ps.Compliance.Has : !ps.Profiles.Has && !ps.Catalog.Has;
            }
            foreach (string p in det.Problems)
            {
                if (string.IsNullOrEmpty(p)) continue;
                if (p.StartsWith("The phone could not be read", StringComparison.Ordinal) || p.StartsWith("No phone was chosen", StringComparison.Ordinal)) return true;
                foreach (string[] k in NotReadStarts)
                    if (k[0] == key && p.StartsWith(k[1], StringComparison.Ordinal)) return true;
            }
            return false;
        }

        static void Fact(MobileDetailView v, string label, string value)
        {
            v.Facts.Add(new KeyValuePair<string, string>(label, value));
        }

        string EnrolledText(MobileDevice d, MobileDetail det)
        {
            if (!d.EnrolledUtc.HasValue) return "Not reported";
            List<string> p = new List<string>();
            p.Add(Local(d.EnrolledUtc.Value).ToString("d MMM HH:mm", CultureInfo.InvariantCulture));
            string mode = MobilePageText.ModeLong(d.Mode);
            if (mode.Length > 0) p.Add(mode);
            string prof = Clean(d.Profile, det != null ? Clean(det.EnrollmentProfile, "") : "");
            if (prof.Length > 0) p.Add("profile \"" + prof + "\"");
            return string.Join(", ", p.ToArray());
        }

        string CheckInText(MobileDevice d)
        {
            if (!d.LastSyncUtc.HasValue) return "Never";
            DateTime local = Local(d.LastSyncUtc.Value), today = Local(NowUtc);
            string when = local.Date == today.Date ? local.ToString("HH:mm", CultureInfo.InvariantCulture) + " today" : local.ToString("d MMM HH:mm", CultureInfo.InvariantCulture);
            return when + ", " + verdicts.Age(d.LastSyncUtc, NowUtc);
        }

        static string ComplianceText(string raw)
        {
            switch (raw.ToLowerInvariant())
            {
                case "compliant": return "Compliant";
                case "noncompliant": return "Not compliant";
                case "ingraceperiod": return "In the grace period";
                case "conflict": return "Conflict";
                case "error": return "Error";
                case "unknown": return "Unknown";
                case "configmanager": return "Managed by Configuration Manager";
                default: return raw;
            }
        }

        MobileSection AppsSection(MobileDetail det, MobilePlatform platform)
        {
            MobileSection s = new MobileSection();
            s.Key = "apps";
            s.Title = "Apps (required)";
            s.Empty = "No required apps are assigned.";
            List<KeyValuePair<int, MobileItem>> items = new List<KeyValuePair<int, MobileItem>>();
            int failed = 0, pending = 0, ok = 0, available = 0, other = 0, unknown = 0, removed = 0;
            foreach (MobileApp a in det.Apps)
            {
                MobileAppStand stand = MobileAppStands.Of(a);
                if (stand == MobileAppStand.NotCounted) { available++; continue; }
                bool remove = a.Intent == MobileIntent.Removal;
                MobileItem it = new MobileItem();
                it.Name = Clean(a.Name, "(app)");
                it.Code = a.Code.HasValue ? "0x" + a.Code.Value.ToString("X8", CultureInfo.InvariantCulture) : "";
                int rank;
                switch (stand)
                {
                    case MobileAppStand.Failed: it.Tone = MobileItemTone.Bad; it.Status = remove ? "Removal failed" : "Failed"; it.Note = verdicts.AppNote(a, platform); rank = 0; failed++; break;
                    case MobileAppStand.Pending: it.Tone = MobileItemTone.Wait; it.Status = remove ? "Removal pending" : "Pending"; it.Note = ""; rank = 1; pending++; break;
                    case MobileAppStand.Installed: it.Tone = MobileItemTone.Ok; it.Status = "Installed"; it.Note = ""; rank = 3; ok++; break;
                    case MobileAppStand.Removed: it.Tone = MobileItemTone.Ok; it.Status = "Removed"; it.Note = ""; rank = 3; removed++; break;
                    case MobileAppStand.NotInstalled: it.Tone = MobileItemTone.Wait; it.Status = "Not installed"; it.Note = ""; rank = 2; other++; break;
                    case MobileAppStand.NotApplicable: it.Tone = MobileItemTone.Quiet; it.Status = "Not applicable"; it.Note = ""; rank = 4; break;
                    default: it.Tone = MobileItemTone.Wait; it.Status = "Unknown"; it.Note = ""; rank = 2; unknown++; break;
                }
                items.Add(new KeyValuePair<int, MobileItem>(rank, it));
            }
            SortStable(items);
            foreach (KeyValuePair<int, MobileItem> k in items) s.Items.Add(k.Value);
            List<string> sum = new List<string>();
            if (failed > 0) sum.Add(failed + " failed");
            if (pending > 0) sum.Add(pending + " pending");
            if (other > 0) sum.Add(other + " not installed");
            if (unknown > 0) sum.Add(unknown + " unknown");
            if (ok > 0) sum.Add(ok + " installed");
            if (removed > 0) sum.Add(removed + " removed");
            if (sum.Count == 0 && items.Count > 0) sum.Add(items.Count + " in all");
            if (available > 0) sum.Add(available + " available");
            s.Summary = string.Join(", ", sum.ToArray());
            s.Open = failed + pending + other + unknown > 0;
            return s;
        }

        MobileSection PolicySection(string key, string title, List<MobilePolicy> policies, string empty)
        {
            MobileSection s = new MobileSection();
            s.Key = key;
            s.Title = title;
            s.Empty = empty;
            List<KeyValuePair<int, MobileItem>> items = new List<KeyValuePair<int, MobileItem>>();
            int bad = 0, notCompliant = 0, wait = 0, ok = 0, unknown = 0;
            foreach (MobilePolicy p in policies)
            {
                MobileItem it = new MobileItem();
                it.Name = Clean(p.Name, "(policy)");
                it.Code = "";
                it.Note = "";
                int rank;
                switch (p.State)
                {
                    case MobilePolicyState.Error: it.Tone = MobileItemTone.Bad; it.Status = "Error"; rank = 0; bad++; break;
                    case MobilePolicyState.Conflict: it.Tone = MobileItemTone.Bad; it.Status = "Conflict"; rank = 0; bad++; break;
                    case MobilePolicyState.NotCompliant: it.Tone = MobileItemTone.Bad; it.Status = "Not compliant"; rank = 0; bad++; notCompliant++; break;
                    case MobilePolicyState.Pending: it.Tone = MobileItemTone.Wait; it.Status = "Pending"; rank = 1; wait++; break;
                    case MobilePolicyState.Ok: it.Tone = MobileItemTone.Ok; it.Status = key == "compliance" ? "Compliant" : "OK"; rank = 2; ok++; break;
                    case MobilePolicyState.Unknown: it.Tone = MobileItemTone.Quiet; it.Status = "Unknown"; rank = 1; unknown++; break;
                    default: it.Tone = MobileItemTone.Quiet; it.Status = "Not applicable"; rank = 3; break;
                }
                if (it.Tone == MobileItemTone.Bad)
                {
                    // The setting to blame comes first, with its code.
                    foreach (MobileSetting st in p.Settings)
                    {
                        if (st.State != MobilePolicyState.Error && st.State != MobilePolicyState.Conflict && st.State != MobilePolicyState.NotCompliant) continue;
                        string name = Clean(st.Name, "");
                        string text = Clean(st.Text, "");
                        string code = Clean(st.Code, "");
                        it.Note = "Setting: " + (name.Length > 0 ? name : "not named") + (text.Length > 0 ? " (" + text + ")" : "") + ".";
                        if (code.Length > 0) it.Code = code;
                        break;
                    }
                }
                items.Add(new KeyValuePair<int, MobileItem>(rank, it));
            }
            SortStable(items);
            foreach (KeyValuePair<int, MobileItem> k in items) s.Items.Add(k.Value);
            List<string> sum = new List<string>();
            if (notCompliant > 0) sum.Add(notCompliant + " not compliant");
            if (bad > notCompliant) sum.Add((bad - notCompliant) + " with a problem");
            if (wait > 0) sum.Add(wait + " pending");
            if (unknown > 0) sum.Add(unknown + " unknown");
            if (ok > 0) sum.Add(ok + " ok");
            if (sum.Count == 0 && items.Count > 0) sum.Add(items.Count + " in all");
            s.Summary = string.Join(", ", sum.ToArray());
            s.Open = bad + wait + unknown > 0;
            return s;
        }

        // Failed first: by rank, and in the order read inside a rank.
        static void SortStable(List<KeyValuePair<int, MobileItem>> l)
        {
            List<KeyValuePair<int, MobileItem>> r = new List<KeyValuePair<int, MobileItem>>();
            foreach (KeyValuePair<int, MobileItem> k in l)
            {
                int at = r.Count;
                while (at > 0 && r[at - 1].Key > k.Key) at--;
                r.Insert(at, k);
            }
            l.Clear();
            l.AddRange(r);
        }

        // ---------- Copy details ----------

        // The facts of one phone as plain "Label: value" lines. No token, no password, nothing the sign-in holds.
        public string CopyDetails(string id)
        {
            MobileDetailView v = Detail(id);
            if (v == null) return "";
            MobileRow row = RowOf(id);
            StringBuilder b = new StringBuilder();
            b.Append(v.Title).Append("\r\n");
            b.Append(v.Sub).Append("\r\n");
            b.Append("Group: ").Append(MobilePageText.GroupName(row.Group));
            if (row.Reason.Length > 0) b.Append(". ").Append(row.Reason);
            b.Append("\r\n");
            foreach (KeyValuePair<string, string> f in v.Facts) b.Append(f.Key).Append(": ").Append(f.Value).Append("\r\n");
            MobileDetail det = DetailOf(id);
            foreach (MobileSection s in v.Sections)
            {
                b.Append("\r\n").Append(s.Title);
                if (s.Summary.Length > 0) b.Append(": ").Append(s.Summary);
                b.Append("\r\n");
                if (s.Status.Length > 0) b.Append("  ").Append(s.Status).Append("\r\n");
                if (s.Items.Count == 0 && s.Empty.Length > 0) b.Append("  ").Append(s.Empty).Append("\r\n");
                foreach (MobileItem it in s.Items)
                {
                    b.Append("  ").Append(it.Name).Append(": ").Append(it.Status);
                    if (it.Code.Length > 0) b.Append(" ").Append(it.Code);
                    b.Append("\r\n");
                    if (it.Note.Length > 0) b.Append("    ").Append(it.Note).Append("\r\n");
                }
            }
            if (v.Problems.Count > 0)
            {
                b.Append("\r\nNot read:\r\n");
                foreach (string p in v.Problems) b.Append("  ").Append(p).Append("\r\n");
            }
            if (det != null && det.ReadUtc != DateTime.MinValue) b.Append("\r\nRead ").Append(det.ReadUtc.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)).Append(" UTC");
            else b.Append("\r\nApps and profiles were not read yet.");
            return b.ToString().TrimEnd('\r', '\n');
        }
    }

    // Reads the list of phones, away from the window. Nothing is read ahead: the apps, profiles and compliance of a phone
    // are read when the person opens it (MobileReader). A throttle or a failure never removes what was read before.
    public sealed class MobileLoader
    {
        readonly IMobileSource source;
        volatile bool cancelled;

        // Called on the reading thread; the page hands them to the window thread.
        public Action<MobileList> ListRead;
        public Action<string> Failed;
        public Action Done;

        // True when the person asked to read again: a source that keeps what it read (MobileCache) then reads anew.
        public bool Refresh;
        // Held while the list is read. Give it the lock of the reader of single phones (MobileReader.Stream), and one sign-in
        // sends one request at a time.
        public object Stream = new object();

        public MobileLoader(IMobileSource source)
        {
            this.source = source;
        }

        public void Cancel()
        {
            cancelled = true;
        }

        public bool Cancelled { get { return cancelled; } }

        // A detail that says Graph asked to wait.
        public static bool SaysWait(MobileDetail d)
        {
            if (d == null) return false;
            if (d.WaitUntilUtc.HasValue) return true;
            foreach (string p in d.Problems)
            {
                if (p == null) continue;
                if (p.IndexOf("asked to wait", StringComparison.OrdinalIgnoreCase) >= 0 || p.IndexOf("throttl", StringComparison.OrdinalIgnoreCase) >= 0 || p.IndexOf("too many requests", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            }
            return false;
        }

        // The read of the list, on the calling thread. Callbacks are called here.
        public void Run()
        {
            MobileList list;
            try
            {
                lock (Stream ?? this)
                {
                    MobileCache c = source as MobileCache;
                    list = c != null ? c.ReadList(Refresh) : source.ReadList();
                }
            }
            catch (Exception ex)
            {
                if (Failed != null) Failed(Txt.Clean(ex.Message, 300, false) ?? "The phones could not be read.");
                if (Done != null) Done();
                return;
            }
            if (cancelled) { if (Done != null) Done(); return; }
            if (ListRead != null) ListRead(list ?? new MobileList());
            if (Done != null) Done();
        }
    }

    // Which answers of the reads that run away from the window still count. A new read of the list makes the answers of an
    // older list read stale, but not the read of one phone that is still running: its answers count until Cancel (the page is
    // left, the customer changes, the person signs out). Without that, a refresh during the read of a phone dropped its answer
    // and the phone stayed "Reading" for good.
    public sealed class MobileTickets
    {
        int list, phone;

        public int NewList()
        {
            return ++list;
        }

        public int Detail()
        {
            return phone;
        }

        public void Cancel()
        {
            list++;
            phone++;
        }

        public bool ListCurrent(int ticket)
        {
            return ticket == list;
        }

        public bool DetailCurrent(int ticket)
        {
            return ticket == phone;
        }
    }

    // Where the page gets its phones, its verdicts and its demo. The window sets nothing here; tests may replace a part.
    public static class MobileSeam
    {
        static readonly object sync = new object();
        static IGraph cachedFor;
        static MobileCache cache;
        static MobileDemo demo;
        static DemoMobileSource demoSource;
        static MobileReader reader;

        // The reader over Microsoft Graph for a sign-in, kept in memory for that sign-in so the list (5 minutes) and one phone
        // (10 minutes) are not read again at every look. A new sign-in gets a new one.
        public static Func<IGraph, IMobileSource> GraphSource = delegate (IGraph g)
        {
            lock (sync)
            {
                if (cache == null || !object.ReferenceEquals(cachedFor, g))
                {
                    cache = new MobileCache(new GraphMobileSource(g));
                    cachedFor = g;
                }
                return cache;
            }
        };

        // The made-up phones of --demo mobile.
        public static Func<IMobileSource> DemoSource = delegate
        {
            lock (sync)
            {
                if (demo == null) demo = MobileDemo.Get();
                if (demoSource == null)
                {
                    demoSource = demo.Source();
                    demoSource.Clock = delegate { return DateTime.UtcNow; };
                }
                return demoSource;
            }
        };

        // The reader of single phones for a source: one for a sign-in, so both layouts and every look share one stream of
        // requests and what was read. A new source (a new sign-in) gets a new one, and the old one stops.
        public static MobileReader Reader(IMobileSource source)
        {
            if (source == null) return null;
            lock (sync)
            {
                if (reader == null || !object.ReferenceEquals(reader.Source, source))
                {
                    if (reader != null) reader.Clear();
                    reader = new MobileReader(source);
                }
                return reader;
            }
        }

        public static Func<IMobileVerdicts> Verdicts = delegate { return new MobileVerdicts(); };

        // Sign-out and customer switch: what was read about phones goes.
        public static void Forget()
        {
            lock (sync)
            {
                // A read of the list that is on its way stops at its next page.
                GraphMobileSource left = cache != null ? cache.Inner as GraphMobileSource : null;
                if (left != null) left.Abandon();
                if (cache != null) cache.Clear();
                cache = null;
                cachedFor = null;
                if (reader != null) reader.Clear();
                reader = null;
            }
        }
    }

    // The wizard's switch for phones and tablets (the Intune sign-in step) and the lines it adds. Off by default.
    public static class MobileWizard
    {
        // The scopes of the read sign-in: the usual one, and the mobile ones only when the switch is on.
        public static string ReadScopes(string baseScope, bool on)
        {
            return on ? MobileConsent.ScopesWith(baseScope) : baseScope;
        }

        // The "What your account can do" lines of the Intune read sign-in; with the switch on they include the lines for phones
        // and tablets (consent for apps and configuration, and the role).
        public static List<PreflightLine> Lines(bool on, string token, Func<int> probe)
        {
            return SetupPreflight.IntuneRead(token, probe, on);
        }

        // The line of the Done step.
        public static string Summary(bool on)
        {
            return "Phones and tablets: " + (on ? "on" : "off");
        }
    }
}
