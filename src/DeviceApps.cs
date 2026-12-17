namespace TrackVice
{
    using System;
    using System.Collections.Generic;

    // The apps the device itself lists as assigned (3.0.5). Step 0 holds the stubs the packages build on.
    public static class DeviceApps
    {
        public const double StaleHours = 2;

        // At least one current IME record.
        public static bool Known(Session s) { return false; }

        // The current records (stub: a copy of s.Assigned).
        public static List<AssignedApp> Current(Session s)
        {
            return s == null || s.Assigned == null ? new List<AssignedApp>() : new List<AssignedApp>(s.Assigned);
        }

        // The expected set from the device's own list (stub: null).
        public static ExpectedSet Set(Session s) { return null; }

        // Fills empty names in the device set by Id from the Graph set.
        public static void FillNames(ExpectedSet device, ExpectedSet graph) { }

        // The record of an item, or null (stub).
        public static AssignedApp Find(Session s, Item i) { return null; }
    }
}
