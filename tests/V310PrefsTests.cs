namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;

    // What the Mobile page remembers: layout choices only.
    public static class V310PrefsTests
    {
        public static void Run()
        {
            Defaults();
            Rows();
            Groups();
            NoDevices();
            ReadOnly();
        }

        static void Defaults()
        {
            MobilePrefs p = new MobilePrefs(new MemorySettingStore(), null);
            T.Check(!p.Compact && !p.TopFolded && p.Groups.Count == 0, "prefs: comfortable, nothing folded, no group choice by default");
        }

        static void Rows()
        {
            bool watchCompact = true;
            MemorySettingStore m = new MemorySettingStore();
            MobilePrefs p = new MobilePrefs(m, delegate { return watchCompact; });
            T.Check(p.Compact, "prefs: rows follow Watch until the page has its own choice");
            p.Compact = false;
            T.Check(!p.Compact && m.Get(MobilePrefs.RowsKey) == "comfortable", "prefs: an own choice wins over Watch");
            p.Compact = true;
            watchCompact = false;
            T.Check(p.Compact && m.Get(MobilePrefs.RowsKey) == "compact", "prefs: compact is kept");
            p.TopFolded = true;
            T.Check(new MobilePrefs(m, null).TopFolded, "prefs: the folded top is read back");
        }

        static void Groups()
        {
            MemorySettingStore m = new MemorySettingStore();
            MobilePrefs p = new MobilePrefs(m, null);
            Dictionary<string, bool> d = new Dictionary<string, bool>();
            d["quiet"] = true;
            d["attention"] = false;
            p.SetGroups(d);
            T.Eq("attention=0,quiet=1", m.Get(MobilePrefs.GroupsKey), "prefs: groups are saved in a fixed order");
            Dictionary<string, bool> back = new MobilePrefs(m, null).Groups;
            T.Check(back.Count == 2 && !back["attention"] && back["quiet"], "prefs: groups read back");
            p.SetGroups(null);
            T.Check(m.Get(MobilePrefs.GroupsKey) == null, "prefs: no choice removes the setting");
        }

        static void NoDevices()
        {
            MemorySettingStore m = new MemorySettingStore();
            MobilePrefs p = new MobilePrefs(m, null);
            Dictionary<string, bool> d = new Dictionary<string, bool>();
            d["CON-IPH-0142"] = true;
            d["anna.hansen@contoso.com"] = true;
            d["healthy"] = true;
            p.SetGroups(d);
            T.Eq("healthy=1", m.Get(MobilePrefs.GroupsKey), "prefs: only the four group keys can be saved, never a device name");
            m.Set(MobilePrefs.GroupsKey, "CON-IPH-0142=1,waiting=1,quiet=x");
            Dictionary<string, bool> got = p.Groups;
            T.Check(got.Count == 1 && got["waiting"], "prefs: unknown keys and bad values in the store are ignored");
            p.Compact = true;
            p.TopFolded = true;
            bool leaked = false;
            foreach (string k in m.Values.Keys) if (k != MobilePrefs.RowsKey && k != MobilePrefs.GroupsKey && k != MobilePrefs.TopKey) leaked = true;
            T.Check(!leaked, "prefs: nothing but the three layout keys is written");
        }

        static void ReadOnly()
        {
            MemorySettingStore m = new MemorySettingStore();
            MobilePrefs p = new MobilePrefs(m, null);
            p.ReadOnly = true;
            p.Compact = true;
            p.TopFolded = true;
            T.Check(p.Compact && p.TopFolded && m.Values.Count == 0, "prefs: for pictures the choices stay in memory and never reach the store");
        }
    }
}
