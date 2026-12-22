namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Text;

    // What the Watch page remembers: the row size, the folded top and details, and which groups are open per device.
    public sealed class WatchPrefs
    {
        public const string RowsKey = "WatchRows", TopKey = "WatchTopFolded", DetailsKey = "WatchDetailsFolded", GroupsKey = "WatchGroups", SkippedKey = "WatchShowSkipped";
        public const int MaxDevices = 20, MaxKeys = 40, MaxChars = 8000;

        // Set by Program.Main.
        public static WatchPrefs Current;

        // True for pictures: reads work, writes stay in memory and never reach the store.
        public bool ReadOnly;

        readonly ISettingStore store;
        readonly Dictionary<string, string> over = new Dictionary<string, string>();

        public WatchPrefs(ISettingStore store)
        {
            this.store = store;
        }

        string Read(string name)
        {
            string v;
            if (over.TryGetValue(name, out v)) return v;
            return store != null ? store.Get(name) : null;
        }

        void Write(string name, string value)
        {
            if (ReadOnly || store == null)
            {
                if (value == null) over.Remove(name); else over[name] = value;
                return;
            }
            store.Set(name, value);
        }

        public bool Compact
        {
            get { return string.Equals(Read(RowsKey), "compact", StringComparison.OrdinalIgnoreCase); }
            set { Write(RowsKey, value ? "compact" : "comfortable"); }
        }

        public bool TopFolded
        {
            get { return Read(TopKey) == "1"; }
            set { Write(TopKey, value ? "1" : "0"); }
        }

        // The skipped steps of a task sequence are rows of the list. Off unless the user asked: they are hidden behind one line.
        public bool ShowSkipped
        {
            get { return Read(SkippedKey) == "1"; }
            set { Write(SkippedKey, value ? "1" : "0"); }
        }

        public bool DetailsFolded
        {
            get { return Read(DetailsKey) == "1"; }
            set { Write(DetailsKey, value ? "1" : "0"); }
        }

        static string Name(string computer)
        {
            return Clean(computer).ToUpperInvariant();
        }

        // Tab, line breaks, '=' and ',' would break the format.
        static string Clean(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            StringBuilder b = new StringBuilder();
            foreach (char c in s) if (c != '\t' && c != '\r' && c != '\n' && c != '=' && c != ',') b.Append(c);
            return b.ToString().Trim();
        }

        // The name the folds of a device are kept under: "" for a device without a name, which has none.
        public static string FoldsKey(string computer)
        {
            return Name(computer);
        }

        // The groups this device's user opened or folded: group key to open.
        public Dictionary<string, bool> Folds(string computer)
        {
            string n = Name(computer);
            Dictionary<string, bool> r = new Dictionary<string, bool>();
            if (n.Length == 0) return r;
            foreach (KeyValuePair<string, Dictionary<string, bool>> d in Decode(Read(GroupsKey)))
                if (d.Key == n) { foreach (KeyValuePair<string, bool> k in d.Value) r[k.Key] = k.Value; break; }
            return r;
        }

        public void SetFolds(string computer, IDictionary<string, bool> open)
        {
            string n = Name(computer);
            if (n.Length == 0) return;
            List<KeyValuePair<string, Dictionary<string, bool>>> all = Decode(Read(GroupsKey));
            all.RemoveAll(delegate (KeyValuePair<string, Dictionary<string, bool>> d) { return d.Key == n; });
            Dictionary<string, bool> mine = new Dictionary<string, bool>();
            if (open != null) foreach (KeyValuePair<string, bool> k in open) mine[k.Key] = k.Value;
            if (mine.Count > 0) all.Insert(0, new KeyValuePair<string, Dictionary<string, bool>>(n, mine));
            string text = Encode(all);
            Write(GroupsKey, text.Length == 0 ? null : text);
        }

        // "COMPUTER\tkey=1,key=0" per line, newest device first. Over the caps the oldest go first.
        public static string Encode(List<KeyValuePair<string, Dictionary<string, bool>>> d)
        {
            List<string> lines = new List<string>();
            HashSet<string> seen = new HashSet<string>();
            if (d != null)
            {
                foreach (KeyValuePair<string, Dictionary<string, bool>> e in d)
                {
                    if (lines.Count >= MaxDevices) break;
                    string n = Name(e.Key);
                    if (n.Length == 0 || e.Value == null || !seen.Add(n)) continue;
                    List<string> keys = new List<string>();
                    foreach (KeyValuePair<string, bool> k in e.Value)
                    {
                        string c = Clean(k.Key);
                        if (c.Length > 0) keys.Add(c + "=" + (k.Value ? "1" : "0"));
                    }
                    if (keys.Count > MaxKeys) keys.RemoveRange(0, keys.Count - MaxKeys);
                    if (keys.Count == 0) continue;
                    lines.Add(n + "\t" + string.Join(",", keys.ToArray()));
                }
            }
            while (lines.Count > 0 && string.Join("\n", lines.ToArray()).Length > MaxChars) lines.RemoveAt(lines.Count - 1);
            return string.Join("\n", lines.ToArray());
        }

        public static List<KeyValuePair<string, Dictionary<string, bool>>> Decode(string s)
        {
            List<KeyValuePair<string, Dictionary<string, bool>>> r = new List<KeyValuePair<string, Dictionary<string, bool>>>();
            if (string.IsNullOrEmpty(s)) return r;
            foreach (string raw in s.Split('\n'))
            {
                string line = raw.TrimEnd('\r');
                int tab = line.IndexOf('\t');
                if (tab <= 0) continue;
                string n = Name(line.Substring(0, tab));
                if (n.Length == 0) continue;
                Dictionary<string, bool> m = new Dictionary<string, bool>();
                foreach (string part in line.Substring(tab + 1).Split(','))
                {
                    int eq = part.LastIndexOf('=');
                    if (eq <= 0) continue;
                    string key = Clean(part.Substring(0, eq));
                    string v = part.Substring(eq + 1).Trim();
                    if (key.Length == 0 || (v != "0" && v != "1")) continue;
                    m[key] = v == "1";
                }
                if (m.Count > 0) r.Add(new KeyValuePair<string, Dictionary<string, bool>>(n, m));
            }
            return r;
        }
    }

    // The heights of the Watch rows, comfortable or compact, at 96 dpi. Callers wrap in Dpi.S.
    public static class RowSizes
    {
        public static int NewRow(bool c) { return c ? 32 : 60; }
        public static int NewHead(bool c) { return c ? 32 : 40; }
        // A quiet line inside a group: the name of a nested group, the hidden skipped steps.
        public static int NewLine(bool c) { return c ? 24 : 30; }
        public static int ClassicItem(bool c) { return c ? 32 : 56; }
        public static int ClassicPhase(bool c) { return c ? 36 : 48; }
        public static int ClassicGroup(bool c) { return c ? 28 : 36; }
    }

    // The tools on the right of the Items tab row.
    public static class WatchTools
    {
        // What fits in room: [row size (2 switch, 1 small button, 0 none), Expand all and Collapse all (1 or 0)].
        // The row size stays longest: the switch, then the small button; a header click still folds one group.
        // room < 0: nothing.
        public static int[] Plan(int room, int segW, int toggleW, int expandW, int collapseW, int gap)
        {
            if (room < 0) return new int[] { 0, 0 };
            int both = expandW + gap + collapseW;
            if (segW + gap + both <= room) return new int[] { 2, 1 };
            if (toggleW + gap + both <= room) return new int[] { 1, 1 };
            if (toggleW <= room) return new int[] { 1, 0 };
            if (both <= room) return new int[] { 0, 1 };
            return new int[] { 0, 0 };
        }
    }
}
