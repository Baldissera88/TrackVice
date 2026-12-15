namespace TrackVice
{
    using System;

    // The state string the Settings page of the new layout keeps in the navigation entry: "page=<id>;setting=<id>".
    public static class SettingsPageState
    {
        public static string Make(string page, string setting)
        {
            SettingPage p = page != null ? SettingsCatalog.Page(page) : null;
            SettingDef d = setting != null ? SettingsCatalog.Find(setting) : null;
            if (p == null && d != null) p = SettingsCatalog.Page(d.Page);
            if (p == null) return null;
            return "page=" + p.Id + (d != null && d.Page == p.Id ? ";setting=" + d.Id : "");
        }

        // Anything that is not understood gives General, and no setting.
        public static void Parse(string state, out string page, out string setting)
        {
            page = SettingsCatalog.General;
            setting = null;
            if (string.IsNullOrEmpty(state)) return;
            string p = null, s = null;
            foreach (string part in state.Split(';'))
            {
                int eq = part.IndexOf('=');
                if (eq <= 0) continue;
                string key = part.Substring(0, eq).Trim().ToLowerInvariant();
                string val = part.Substring(eq + 1).Trim().ToLowerInvariant();
                if (key == "page") p = val;
                else if (key == "setting") s = val;
            }
            SettingDef d = s != null ? SettingsCatalog.Find(s) : null;
            SettingPage sp = p != null ? SettingsCatalog.Page(p) : null;
            if (d != null)
            {
                page = d.Page;
                setting = d.Id;
            }
            else if (sp != null) page = sp.Id;
        }

        // What a --select value or a link means: a subject id, or a setting id.
        public static string FromSelect(string select)
        {
            if (string.IsNullOrEmpty(select)) return null;
            string s = select.Trim().ToLowerInvariant();
            if (SettingsCatalog.Page(s) != null) return Make(s, null);
            if (SettingsCatalog.Find(s) != null) return Make(null, s);
            return null;
        }
    }
}
