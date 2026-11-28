namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Text;

    // One app or platform script in a status a device wrote for Intune.
    public sealed class StatusItem
    {
        // Device: an app the device part of the ESP waits for. User: one the account part waits for. Other: an app the
        // Intune Management Extension knows that the ESP does not wait for. Script: a platform script.
        public const char Device = 'd', User = 'u', Other = 'o', Script = 's';

        public Guid Id;
        public char Scope;
        public State State;
        public long? Code;

        public string IdText
        {
            get { return Id.ToString("D").ToLowerInvariant(); }
        }
    }

    // How many items of one kind the device counted in each state. The lists can be cut short; the counts are not.
    public struct StatusCounts
    {
        public int Done, Running, Waiting, Failed;

        public int Total
        {
            get { return Done + Running + Waiting + Failed; }
        }

        public void Add(State s)
        {
            if (s == State.Succeeded) Done++;
            else if (s == State.Installing) Running++;
            else if (s == State.Failed) Failed++;
            else Waiting++;
        }
    }

    // The status of one device: what the script "TrackVice status" wrote as its output, taken apart.
    public sealed class DeviceStatus
    {
        // When the script ran, by the device's clock, in UTC.
        public DateTime TimeUtc;
        // The version of the script that wrote it.
        public int Script = 1;
        // The three parts of the Enrollment Status Page, in order: device preparation, device setup, account setup.
        // Each is N (not started), R (running), S (succeeded), F (failed) or X (not known).
        public string Parts = "XXX";
        // The device part of the ESP says provisioning is complete.
        public bool Completed;
        public StatusCounts DeviceApps, UserApps, OtherApps, Scripts;
        public readonly List<StatusItem> Items = new List<StatusItem>();
        // Items the script counted but left out of the lists to stay inside the size Intune keeps.
        public int Omitted;
        // The script stopped early: too many keys or too long a run. The lists and counts may be short.
        public bool Short;

        public List<StatusItem> Of(char scope)
        {
            List<StatusItem> l = new List<StatusItem>();
            foreach (StatusItem i in Items) if (i.Scope == scope) l.Add(i);
            return l;
        }

        public StatusCounts Counts(char scope)
        {
            return scope == StatusItem.Device ? DeviceApps : scope == StatusItem.User ? UserApps : scope == StatusItem.Other ? OtherApps : Scripts;
        }

        // Apps the ESP waits for, both parts.
        public StatusCounts EspApps
        {
            get
            {
                StatusCounts c = DeviceApps;
                c.Done += UserApps.Done;
                c.Running += UserApps.Running;
                c.Waiting += UserApps.Waiting;
                c.Failed += UserApps.Failed;
                return c;
            }
        }

        public int FailedTotal
        {
            get { return DeviceApps.Failed + UserApps.Failed + OtherApps.Failed + Scripts.Failed; }
        }
    }

    // The compact text a device writes and the viewer reads back through Intune. One line, at most 2048 characters,
    // which is what Intune keeps of a detection script's output:
    //
    //   TV1 t=202611282140 v=1 c=SRN h=0 dn=3.1.2.1 d=<item>,<item> un=0.0.0.0 on=9.0.0.1 o=<item> sn=4.1 s=<item> x=0
    //
    // t   when the script ran, UTC, yyyyMMddHHmm           v   version of the script
    // c   device preparation, device setup, account setup: N not started, R running, S succeeded, F failed, X not known
    // h   1 when the ESP says provisioning is complete
    // dn, un, on, sn   counts done.running.waiting.failed of device ESP apps, account ESP apps, other apps, platform scripts
    // d, u, o, s       the items: 22 characters of the ID (its 16 bytes in base64url), a state letter S R P F, and for a
    //                  failed item its error code in hexadecimal. Failed items come first, then running, waiting, done.
    // k   1 when the script stopped early (too many keys, or too long a run): lists and counts may be short
    // x   items counted but left out of the lists
    //
    // It holds no names, no user and no serial number: Intune already knows which device the output came from.
    // Everything read back is checked: a text that is not exactly this is not a status.
    public static class StatusFormat
    {
        public const string Magic = "TV1";
        // What Intune keeps of the output of a detection script.
        public const int MaxChars = 2048;
        // The script stops adding items here, which leaves room for the fields after the lists.
        public const int Budget = 1960;
        public const int MaxItems = 400;
        public const int MaxCount = 9999;

        static readonly char[] Scopes = { StatusItem.Device, StatusItem.User, StatusItem.Other, StatusItem.Script };

        public static string Id22(Guid id)
        {
            return Convert.ToBase64String(id.ToByteArray()).Substring(0, 22).Replace('+', '-').Replace('/', '_');
        }

        public static bool TryId(string s, out Guid id)
        {
            id = Guid.Empty;
            if (s == null || s.Length != 22) return false;
            foreach (char c in s) if (!(c >= 'A' && c <= 'Z' || c >= 'a' && c <= 'z' || c >= '0' && c <= '9' || c == '-' || c == '_')) return false;
            try
            {
                byte[] b = Convert.FromBase64String(s.Replace('-', '+').Replace('_', '/') + "==");
                if (b.Length != 16) return false;
                id = new Guid(b);
                // The last character carries four bits that are not part of the ID. Only the spelling the script writes is taken.
                return Id22(id) == s;
            }
            catch (FormatException) { return false; }
        }

        public static char Letter(State s)
        {
            return s == State.Succeeded ? 'S' : s == State.Installing ? 'R' : s == State.Failed ? 'F' : 'P';
        }

        static bool TryState(char c, out State s)
        {
            switch (c)
            {
                case 'S': s = State.Succeeded; return true;
                case 'R': s = State.Installing; return true;
                case 'P': s = State.Pending; return true;
                case 'F': s = State.Failed; return true;
                default: s = State.Unknown; return false;
            }
        }

        static int Rank(State s)
        {
            return s == State.Failed ? 0 : s == State.Installing ? 1 : s == State.Succeeded ? 3 : 2;
        }

        static string Item(StatusItem i)
        {
            string s = Id22(i.Id) + Letter(i.State);
            if (i.State == State.Failed && i.Code.HasValue && i.Code.Value != 0) s += unchecked((uint)i.Code.Value).ToString("X", CultureInfo.InvariantCulture);
            return s;
        }

        static string Counts(StatusCounts c)
        {
            return Num(c.Done) + "." + Num(c.Running) + "." + Num(c.Waiting) + "." + Num(c.Failed);
        }

        static string Num(int n)
        {
            return Math.Max(0, Math.Min(MaxCount, n)).ToString(CultureInfo.InvariantCulture);
        }

        // The text for a status, as the script writes it. Used for the demo and the tests, and it is the reference the
        // script is written after: the same order, the same budget.
        public static string Encode(DeviceStatus st)
        {
            StringBuilder b = new StringBuilder(Magic);
            b.Append(" t=").Append(st.TimeUtc.ToString("yyyyMMddHHmm", CultureInfo.InvariantCulture));
            b.Append(" v=").Append(Num(st.Script));
            b.Append(" c=").Append(st.Parts);
            b.Append(" h=").Append(st.Completed ? "1" : "0");
            int omitted = Math.Max(0, st.Omitted);
            // Every count first, so no list can push a count out.
            string[] counts = new string[Scopes.Length];
            for (int k = 0; k < Scopes.Length; k++) counts[k] = " " + Scopes[k] + "n=" + Counts(st.Counts(Scopes[k]));
            int reserved = 0;
            foreach (string c in counts) reserved += c.Length;
            reserved += " k=1".Length + " x=".Length + 5;
            StringBuilder lists = new StringBuilder();
            for (int k = 0; k < Scopes.Length; k++)
            {
                lists.Append(counts[k]);
                reserved -= counts[k].Length;
                List<StatusItem> items = st.Of(Scopes[k]);
                // A stable order: by state, then as given.
                List<StatusItem> ordered = new List<StatusItem>();
                for (int rank = 0; rank < 4; rank++) foreach (StatusItem i in items) if (Rank(i.State) == rank) ordered.Add(i);
                bool first = true;
                foreach (StatusItem i in ordered)
                {
                    string text = Item(i);
                    int need = (first ? 3 : 1) + text.Length;
                    if (b.Length + lists.Length + need + reserved > Budget) { omitted++; continue; }
                    lists.Append(first ? " " + Scopes[k] + "=" : ",").Append(text);
                    first = false;
                }
            }
            b.Append(lists);
            if (st.Short) b.Append(" k=1");
            b.Append(" x=").Append(Num(omitted));
            return b.ToString();
        }

        // The status in a text read back from Intune, or null when the text is not one. Problem then says why in a few words.
        public static DeviceStatus Decode(string text, out string problem)
        {
            problem = null;
            if (text == null) { problem = "no output"; return null; }
            // PowerShell ends the output with a line break.
            string s = text.Trim(' ', '\r', '\n', '\t');
            if (s.Length == 0) { problem = "no output"; return null; }
            if (s.Length > MaxChars) { problem = "longer than " + MaxChars + " characters"; return null; }
            if (!s.StartsWith(Magic + " ", StringComparison.Ordinal)) { problem = "not written by the TrackVice status script"; return null; }
            foreach (char c in s)
                if (!(c >= 'A' && c <= 'Z' || c >= 'a' && c <= 'z' || c >= '0' && c <= '9' || c == '=' || c == '.' || c == ',' || c == '-' || c == '_' || c == ' '))
                { problem = "a character that is not part of a status"; return null; }
            Dictionary<string, string> f = new Dictionary<string, string>(StringComparer.Ordinal);
            string[] tokens = s.Split(' ');
            for (int n = 1; n < tokens.Length; n++)
            {
                string tok = tokens[n];
                int eq = tok.IndexOf('=');
                if (eq < 1 || eq > 2 || tok.IndexOf('=', eq + 1) >= 0) { problem = "a field that is not name=value"; return null; }
                string key = tok.Substring(0, eq);
                foreach (char c in key) if (c < 'a' || c > 'z') { problem = "a field that is not name=value"; return null; }
                if (f.ContainsKey(key)) { problem = "the field " + key + " twice"; return null; }
                f[key] = tok.Substring(eq + 1);
            }
            DeviceStatus st = new DeviceStatus();
            string v;
            DateTime t;
            if (!f.TryGetValue("t", out v) || v.Length != 12
                || !DateTime.TryParseExact(v, "yyyyMMddHHmm", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out t)
                || t.Year < 2020 || t.Year > 2100)
            { problem = "no time"; return null; }
            st.TimeUtc = DateTime.SpecifyKind(t, DateTimeKind.Utc);
            int ver;
            if (!f.TryGetValue("v", out v) || !Int(v, out ver) || ver < 1) { problem = "no version"; return null; }
            st.Script = ver;
            if (f.TryGetValue("c", out v))
            {
                if (v.Length != 3) { problem = "the ESP parts"; return null; }
                foreach (char c in v) if ("NRSFX".IndexOf(c) < 0) { problem = "the ESP parts"; return null; }
                st.Parts = v;
            }
            if (f.TryGetValue("h", out v))
            {
                if (v != "0" && v != "1") { problem = "the field h"; return null; }
                st.Completed = v == "1";
            }
            if (f.TryGetValue("k", out v))
            {
                if (v != "0" && v != "1") { problem = "the field k"; return null; }
                st.Short = v == "1";
            }
            if (f.TryGetValue("x", out v))
            {
                if (!Int(v, out st.Omitted)) { problem = "the field x"; return null; }
            }
            HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (char scope in Scopes)
            {
                StatusCounts counted = new StatusCounts();
                if (f.TryGetValue(scope.ToString(), out v))
                {
                    foreach (string e in v.Split(','))
                    {
                        if (st.Items.Count >= MaxItems) { problem = "too many items"; return null; }
                        StatusItem i = ParseItem(e, scope);
                        if (i == null) { problem = "an item that is not an ID and a state"; return null; }
                        // The same item twice in a list: the first, which is the more serious state, is kept.
                        if (!seen.Add(scope + i.IdText)) continue;
                        st.Items.Add(i);
                        counted.Add(i.State);
                    }
                }
                StatusCounts c = counted;
                if (f.TryGetValue(scope + "n", out v) && !ParseCounts(v, out c)) { problem = "the counts " + scope + "n"; return null; }
                // The counts say how many there are. A list that names more than its count is believed over the count.
                c.Done = Math.Max(c.Done, counted.Done);
                c.Running = Math.Max(c.Running, counted.Running);
                c.Waiting = Math.Max(c.Waiting, counted.Waiting);
                c.Failed = Math.Max(c.Failed, counted.Failed);
                if (scope == StatusItem.Device) st.DeviceApps = c;
                else if (scope == StatusItem.User) st.UserApps = c;
                else if (scope == StatusItem.Other) st.OtherApps = c;
                else st.Scripts = c;
            }
            return st;
        }

        public static DeviceStatus Decode(string text)
        {
            string problem;
            return Decode(text, out problem);
        }

        static bool Int(string s, out int n)
        {
            n = 0;
            if (string.IsNullOrEmpty(s) || s.Length > 4) return false;
            foreach (char c in s) if (c < '0' || c > '9') return false;
            n = int.Parse(s, CultureInfo.InvariantCulture);
            return true;
        }

        static bool ParseCounts(string s, out StatusCounts c)
        {
            c = new StatusCounts();
            string[] p = (s ?? "").Split('.');
            return p.Length == 4 && Int(p[0], out c.Done) && Int(p[1], out c.Running) && Int(p[2], out c.Waiting) && Int(p[3], out c.Failed);
        }

        static StatusItem ParseItem(string e, char scope)
        {
            if (e == null || e.Length < 23 || e.Length > 31) return null;
            StatusItem i = new StatusItem();
            i.Scope = scope;
            if (!TryId(e.Substring(0, 22), out i.Id)) return null;
            if (!TryState(e[22], out i.State)) return null;
            if (e.Length > 23)
            {
                if (i.State != State.Failed) return null;
                string hex = e.Substring(23);
                foreach (char c in hex) if (!(c >= '0' && c <= '9' || c >= 'A' && c <= 'F')) return null;
                uint code = uint.Parse(hex, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture);
                // A small number is an exit code; a large one is an HRESULT, kept as the negative number Windows shows.
                i.Code = code < 0x10000 ? (long)code : unchecked((int)code);
            }
            return i;
        }
    }
}
