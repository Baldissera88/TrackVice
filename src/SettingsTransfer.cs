namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Runtime.Serialization;
    using System.Runtime.Serialization.Json;
    using System.Text;

    [DataContract]
    public sealed class SettingsDocument
    {
        [DataMember(Order = 0)] public string Kind;
        [DataMember(Order = 1)] public int Version;
        [DataMember(Order = 2)] public string App;
        [DataMember(Order = 3)] public List<SettingRecord> Settings;
    }

    [DataContract]
    public sealed class SettingRecord
    {
        [DataMember(Order = 0)] public string Name;
        // Null: the default. It is written, so an import puts the default back.
        [DataMember(Order = 1, EmitDefaultValue = true)] public string Value;
    }

    // One value an import changes.
    public sealed class SettingChange
    {
        public SettingDef Def;
        public string Key, From, To;
        // LogVicePath: TrackVice starts this program when you open a log.
        public bool StartsProgram;
    }

    public sealed class SettingsImport
    {
        // Why the file cannot be read, or null.
        public string Error;
        public readonly List<SettingChange> Changes = new List<SettingChange>();
        // Names in the file that are not imported, with why.
        public readonly List<string> Skipped = new List<string>();
        // Values in the file that are the same here.
        public int Same;
    }

    // Settings > Data and privacy > Settings file: the settings that have a default, saved to a file and read back.
    // Customers, sign-ins, keys, Hosted storage and the usage data choice are never in it: they have their own
    // export, or belong to this PC and this Windows user.
    public static class SettingsTransfer
    {
        public const string DocKind = "TrackVice settings";
        public const int DocVersion = 1;
        public const int MaxDocument = 256 * 1024, MaxValue = 4096;
        public const string FileFilter = "TrackVice settings|*.json";

        // The values in a settings file: every value of every setting that has a default, in the order of Settings.
        public static List<string> Keys()
        {
            List<string> l = new List<string>();
            foreach (SettingDef d in SettingsCatalog.All)
            {
                if (!d.Resettable) continue;
                foreach (string k in d.Keys) if (!l.Contains(k)) l.Add(k);
            }
            return l;
        }

        static SettingDef DefOf(string key)
        {
            foreach (SettingDef d in SettingsCatalog.All)
                if (d.Resettable && Array.IndexOf(d.Keys, key) >= 0) return d;
            return null;
        }

        static string Fallback(string key)
        {
            SettingDef d = DefOf(key);
            return d == null ? null : d.Defaults[Array.IndexOf(d.Keys, key)];
        }

        static bool KnownStyle(string v)
        {
            return v != null && Array.IndexOf(NamingPattern.Styles, v.Trim().ToLowerInvariant()) >= 0;
        }

        public static string Export(ISettingStore s, string appVersion)
        {
            SettingsDocument doc = new SettingsDocument();
            doc.Kind = DocKind;
            doc.Version = DocVersion;
            doc.App = appVersion;
            doc.Settings = new List<SettingRecord>();
            foreach (string k in Keys())
            {
                SettingRecord r = new SettingRecord();
                r.Name = k;
                r.Value = s == null ? null : s.Get(k);
                // With no style saved, this PC's own default is the style; the file names it so another PC uses the same.
                if (k == NamingPattern.StyleKey && r.Value == null && s != null && KnownStyle(s.Get(NamingPattern.DefaultKey)))
                    r.Value = s.Get(NamingPattern.DefaultKey).Trim().ToLowerInvariant();
                doc.Settings.Add(r);
            }
            using (MemoryStream ms = new MemoryStream())
            {
                using (System.Xml.XmlDictionaryWriter w = JsonReaderWriterFactory.CreateJsonWriter(ms, Encoding.UTF8, false, true, "  "))
                {
                    new DataContractJsonSerializer(typeof(SettingsDocument)).WriteObject(w, doc);
                    w.Flush();
                }
                return Encoding.UTF8.GetString(ms.ToArray());
            }
        }

        // The value as it is kept, or null with why it is not taken. A null value is the default and always taken.
        public static string Check(string key, string value, out string why)
        {
            why = null;
            if (value == null) return null;
            if (value.Length > MaxValue) { why = "the value is too long"; return null; }
            foreach (char c in value)
            {
                if (char.IsControl(c) && !(c == '\n' && key == NamingPattern.TemplatesKey)) { why = "the value has a control character"; return null; }
            }
            string t = value.Trim();
            string fallback = Fallback(key);
            int n;
            bool num = int.TryParse(t, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out n);
            switch (key)
            {
                case "Theme":
                    foreach (string p in Palettes.Choices) if (string.Equals(p, t, StringComparison.OrdinalIgnoreCase)) return p;
                    why = "not a theme";
                    return null;
                case "Hours":
                    if (num && n >= 0 && n <= 24 * 30) return t;
                    why = "not a number of hours from 0 to 720";
                    return null;
                case "PollMs":
                    if (num && n >= 1000 && n <= 10000) return t;
                    why = "not a time from 1000 to 10000 ms";
                    return null;
                case "StuckMinutes":
                    if (num && n >= 5 && n <= 60) return t;
                    why = "not a number of minutes from 5 to 60";
                    return null;
                case RefreshModes.PrefName:
                    RefreshMode? m = RefreshModes.Parse(t);
                    if (m.HasValue) return m.Value.ToString();
                    why = "not Automatic, Fast or Battery";
                    return null;
                case SignInMethod.SettingName:
                    string sm = SignInMethod.Normalize(t);
                    if (sm != null) return sm;
                    why = "not Browser or DeviceCode";
                    return null;
                case LayoutChoice.PrefKey:
                    if (string.Equals(t, LayoutChoice.Classic, StringComparison.OrdinalIgnoreCase)) return LayoutChoice.Classic;
                    if (string.Equals(t, LayoutChoice.New, StringComparison.OrdinalIgnoreCase)) return LayoutChoice.New;
                    why = "not classic or new";
                    return null;
                case "TimeRange":
                    foreach (TimeRange r in TimeRange.All) if (string.Equals(r.Id, t, StringComparison.OrdinalIgnoreCase)) return r.Id;
                    why = "not a time range";
                    return null;
                case "LogVicePath":
                    if (t.Length == 0) return "";
                    bool rooted = t.Length > 3 && char.IsLetter(t[0]) && t[1] == ':' && t[2] == '\\';
                    if (rooted && t.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && t.Length <= 260 && t.IndexOfAny(Path.GetInvalidPathChars()) < 0 && t.IndexOf('"') < 0) return t;
                    why = "not the full path of an .exe on a drive";
                    return null;
                case NamingPattern.StyleKey:
                    if (t.Length == 0 || KnownStyle(t)) return t.ToLowerInvariant();
                    why = "not caf, classic or custom";
                    return null;
                case NamingPattern.PrefixKey:
                case NamingPattern.SuffixKey:
                    if (value.Length <= 40) return value;
                    why = "longer than 40 characters";
                    return null;
                case NamingPattern.TemplatesKey:
                    return value;
            }
            if (fallback == "1" || fallback == "0")
            {
                if (t == "1" || string.Equals(t, "true", StringComparison.OrdinalIgnoreCase)) return "1";
                if (t == "0" || string.Equals(t, "false", StringComparison.OrdinalIgnoreCase)) return "0";
                why = "not on (1) or off (0)";
                return null;
            }
            return value;
        }

        // Reads a settings file and says what it would change here. Nothing is written.
        public static SettingsImport Plan(string json, ISettingStore s)
        {
            SettingsImport r = new SettingsImport();
            if (json == null || json.Length > MaxDocument) { r.Error = "The file is empty or too big for a settings file."; return r; }
            SettingsDocument doc;
            try
            {
                using (MemoryStream ms = new MemoryStream(Encoding.UTF8.GetBytes(json)))
                    doc = (SettingsDocument)new DataContractJsonSerializer(typeof(SettingsDocument)).ReadObject(ms);
            }
            catch (Exception) { doc = null; }
            if (doc == null || doc.Kind != DocKind) { r.Error = "This is not a TrackVice settings file."; return r; }
            if (doc.Settings == null) return r;
            List<string> keys = Keys();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (SettingRecord rec in doc.Settings)
            {
                if (rec == null || rec.Name == null) continue;
                if (!seen.Add(rec.Name)) { r.Error = "The file has " + rec.Name + " more than once."; r.Changes.Clear(); return r; }
            }
            foreach (SettingRecord rec in doc.Settings)
            {
                if (rec == null || rec.Name == null) continue;
                string key = null;
                foreach (string k in keys) if (string.Equals(k, rec.Name, StringComparison.OrdinalIgnoreCase)) key = k;
                string shown = rec.Name.Length > 60 ? rec.Name.Substring(0, 60) + "…" : rec.Name;
                if (key == null) { r.Skipped.Add(shown + ": not a setting a settings file can change"); continue; }
                string why;
                string to = Check(key, rec.Value, out why);
                if (why != null) { r.Skipped.Add(key + ": " + why); continue; }
                // The PC's own naming default is kept as no value, so Reset and the changed mark work as before.
                if (key == NamingPattern.StyleKey && to != null && s != null && string.Equals(to, (s.Get(NamingPattern.DefaultKey) ?? "").Trim(), StringComparison.OrdinalIgnoreCase)) to = null;
                if (key == NamingPattern.StyleKey && to == "") to = null;
                string from = s == null ? null : s.Get(key);
                if (string.Equals(from, to, StringComparison.Ordinal)) { r.Same++; continue; }
                SettingChange c = new SettingChange();
                c.Def = DefOf(key);
                c.Key = key;
                c.From = from;
                c.To = to;
                c.StartsProgram = key == "LogVicePath" && !string.IsNullOrEmpty(to);
                r.Changes.Add(c);
            }
            return r;
        }

        // Writes the changes of a plan. Returns how many values were written or removed.
        public static int Apply(SettingsImport plan, ISettingStore s)
        {
            if (plan == null || plan.Error != null || s == null) return 0;
            int n = 0;
            foreach (SettingChange c in plan.Changes)
            {
                s.Set(c.Key, c.To);
                n++;
            }
            return n;
        }

        // The settings an import changed, each once.
        public static List<SettingDef> Touched(SettingsImport plan)
        {
            List<SettingDef> l = new List<SettingDef>();
            if (plan == null) return l;
            foreach (SettingChange c in plan.Changes) if (c.Def != null && !l.Contains(c.Def)) l.Add(c.Def);
            return l;
        }

        // One line per change, for the question before an import.
        public static string Describe(SettingsImport plan)
        {
            if (plan == null) return "";
            if (plan.Error != null) return plan.Error;
            StringBuilder b = new StringBuilder();
            if (plan.Changes.Count == 0) b.Append("Every setting in the file is the same here.");
            foreach (SettingChange c in plan.Changes)
            {
                string fallback = Fallback(c.Key);
                b.Append(c.Def != null ? c.Def.Title : c.Key);
                if (c.Def != null && c.Def.Keys.Length > 1) b.Append(" (").Append(c.Key).Append(')');
                b.Append(": ").Append(SettingValues.Text(c.Key, c.From, fallback)).Append(" → ").Append(SettingValues.Text(c.Key, c.To, fallback));
                if (c.StartsProgram) b.Append(". TrackVice starts this program when you open a log");
                b.Append("\r\n");
            }
            if (plan.Skipped.Count > 0)
            {
                b.Append("\r\nNot imported:\r\n");
                foreach (string k in plan.Skipped) b.Append(k).Append("\r\n");
            }
            return b.ToString().TrimEnd();
        }
    }
}
