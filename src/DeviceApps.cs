namespace TrackVice
{
    using System;
    using System.Collections.Generic;

    // The apps the device itself lists as assigned (3.0.5): the Intune Management Extension app list is the main source of what
    // is expected; the MDM registry records tell the context (device or user) of MSI and Store apps.
    public static class DeviceApps
    {
        public const double StaleHours = 2;

        static string Bare(string id)
        {
            return string.IsNullOrEmpty(id) ? null : id.Trim('{', '}').ToLowerInvariant();
        }

        static bool IsIme(AssignedApp a)
        {
            return a != null && a.Source == AssignedSources.Ime && !string.IsNullOrEmpty(a.Id);
        }

        // At least one current IME record.
        public static bool Known(Session s)
        {
            foreach (AssignedApp a in Current(s)) if (IsIme(a)) return true;
            return false;
        }

        // The records that still count: every MDM record, and the IME records not older than StaleHours before the newest IME
        // record of the same target. The IME lists every hour, so an app taken away stops being listed and drops out by itself.
        public static List<AssignedApp> Current(Session s)
        {
            List<AssignedApp> l = new List<AssignedApp>();
            if (s == null || s.Assigned == null) return l;
            Dictionary<string, DateTime> newest = new Dictionary<string, DateTime>(StringComparer.Ordinal);
            foreach (AssignedApp a in s.Assigned)
            {
                if (!IsIme(a)) continue;
                string t = a.Target ?? "";
                DateTime m;
                if (!newest.TryGetValue(t, out m) || a.SeenUtc > m) newest[t] = a.SeenUtc;
            }
            foreach (AssignedApp a in s.Assigned)
            {
                if (a == null || string.IsNullOrEmpty(a.Id)) continue;
                if (a.Source != AssignedSources.Ime) { if (a.Source == AssignedSources.Mdm) l.Add(a); continue; }
                if (a.SeenUtc >= newest[a.Target ?? ""].AddHours(-StaleHours)) l.Add(a);
            }
            return l;
        }

        // The expected set from the device's own list: the current Required IME records, one per ID (the device target wins).
        // Null when the device has no app list yet. A known list without required apps gives a set with no apps.
        public static ExpectedSet Set(Session s)
        {
            if (!Known(s)) return null;
            ExpectedSet set = new ExpectedSet();
            set.Source = ExpectedSources.Device;
            Dictionary<string, ExpectedApp> byId = new Dictionary<string, ExpectedApp>(StringComparer.OrdinalIgnoreCase);
            DateTime newest = DateTime.MinValue;
            foreach (AssignedApp a in Current(s))
            {
                if (!IsIme(a)) continue;
                if (a.SeenUtc > newest) newest = a.SeenUtc;
                if (a.Intent != AppGroups.Required) continue;
                string id = Bare(a.Id);
                ExpectedApp e;
                if (byId.TryGetValue(id, out e))
                {
                    if (a.Target == AppGroups.Device) e.Target = AppGroups.Device;
                    if (string.IsNullOrEmpty(e.Name)) e.Name = a.Name;
                    if (a.SeenUtc > e.SeenUtc) e.SeenUtc = a.SeenUtc;
                    continue;
                }
                e = new ExpectedApp();
                e.Id = id;
                e.Name = a.Name;
                e.Kind = string.IsNullOrEmpty(a.Kind) ? Kinds.Win32App : a.Kind;
                e.Target = a.Target;
                e.Assignment = AppGroups.Required;
                e.Source = a.Source;
                e.SeenUtc = a.SeenUtc;
                byId[id] = e;
                set.Apps.Add(e);
            }
            set.ReadUtc = newest;
            set.Apps.Sort(delegate (ExpectedApp x, ExpectedApp y)
            {
                int c = string.Compare(x.Name ?? "", y.Name ?? "", StringComparison.OrdinalIgnoreCase);
                return c != 0 ? c : string.CompareOrdinal(x.Id, y.Id);
            });
            return set;
        }

        // Fills empty names in the device set by ID from the Graph set.
        public static void FillNames(ExpectedSet device, ExpectedSet graph)
        {
            if (device == null || graph == null) return;
            Dictionary<string, string> names = graph.Names();
            if (names.Count == 0) return;
            foreach (ExpectedApp a in device.Apps)
            {
                string n;
                if (string.IsNullOrEmpty(a.Name) && !string.IsNullOrEmpty(a.Id) && names.TryGetValue(a.Id, out n)) a.Name = n;
            }
        }

        // The current IME record of an item (the device target wins when both targets list it), or null. A placeholder is found by its ID.
        public static AssignedApp FindIme(Session s, Item i)
        {
            if (s == null || i == null) return null;
            string key = i.Key, id = i.Expected ? Bare(i.Get("ID")) : null;
            AssignedApp best = null;
            foreach (AssignedApp a in Current(s))
            {
                if (!IsIme(a)) continue;
                if (!(a.ItemKey == key || (id != null && Bare(a.Id) == id))) continue;
                if (best == null || (a.Target == AppGroups.Device && best.Target != AppGroups.Device)) best = a;
            }
            return best;
        }

        // The record of an item: the IME record, else the MDM record (MSI product code or package family name), or null.
        public static AssignedApp Find(Session s, Item i)
        {
            AssignedApp a = FindIme(s, i);
            if (a != null || s == null || i == null) return a;
            foreach (AssignedApp m in Current(s))
                if (m.Source == AssignedSources.Mdm && m.ItemKey == i.Key) return m;
            return null;
        }
    }
}
