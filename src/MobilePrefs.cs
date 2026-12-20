namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Text;

    // What the Mobile page remembers: layout choices only. The row size, which groups are open and whether the top is folded.
    // Never a device id, a name or anything else about a phone: nothing about phones is written to disk.
    public sealed class MobilePrefs
    {
        public const string RowsKey = "MobileRows", GroupsKey = "MobileGroups", TopKey = "MobileTopFolded";

        // The group keys that may be saved. Anything else in the saved text is ignored, so a device name cannot get in or out.
        public static readonly string[] GroupKeys = { "attention", "waiting", "quiet", "healthy" };

        // Set by Program.Main.
        public static MobilePrefs Current;

        // True for pictures: reads work, writes stay in memory and never reach the store.
        public bool ReadOnly;

        readonly ISettingStore store;
        readonly Func<bool> watchRows;
        readonly Dictionary<string, string> over = new Dictionary<string, string>();

        // watchRows: the row size of Watch (true: compact), used until the Mobile page has its own choice.
        public MobilePrefs(ISettingStore store, Func<bool> watchRows)
        {
            this.store = store;
            this.watchRows = watchRows;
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

        // Compact rows. Without a choice of its own the page follows the Watch row size.
        public bool Compact
        {
            get
            {
                string v = Read(RowsKey);
                if (string.Equals(v, "compact", StringComparison.OrdinalIgnoreCase)) return true;
                if (string.Equals(v, "comfortable", StringComparison.OrdinalIgnoreCase)) return false;
                return watchRows != null && watchRows();
            }
            set { Write(RowsKey, value ? "compact" : "comfortable"); }
        }

        public bool TopFolded
        {
            get { return Read(TopKey) == "1"; }
            set { Write(TopKey, value ? "1" : "0"); }
        }

        // The groups the user opened or folded: group key to open. Groups without a choice are not in it.
        public Dictionary<string, bool> Groups
        {
            get { return Decode(Read(GroupsKey)); }
        }

        public void SetGroups(IDictionary<string, bool> open)
        {
            string text = Encode(open);
            Write(GroupsKey, text.Length == 0 ? null : text);
        }

        // "attention=1,waiting=0": only the known group keys, in their fixed order.
        public static string Encode(IDictionary<string, bool> open)
        {
            if (open == null) return "";
            List<string> parts = new List<string>();
            foreach (string k in GroupKeys)
            {
                bool v;
                if (open.TryGetValue(k, out v)) parts.Add(k + "=" + (v ? "1" : "0"));
            }
            return string.Join(",", parts.ToArray());
        }

        public static Dictionary<string, bool> Decode(string s)
        {
            Dictionary<string, bool> r = new Dictionary<string, bool>();
            if (string.IsNullOrEmpty(s) || s.Length > 200) return r;
            foreach (string part in s.Split(','))
            {
                int eq = part.LastIndexOf('=');
                if (eq <= 0) continue;
                string key = part.Substring(0, eq).Trim().ToLowerInvariant();
                string v = part.Substring(eq + 1).Trim();
                if (Array.IndexOf(GroupKeys, key) < 0 || (v != "0" && v != "1")) continue;
                r[key] = v == "1";
            }
            return r;
        }
    }
}
