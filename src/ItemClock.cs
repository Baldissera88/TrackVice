namespace TrackVice
{
    using System;

    // Running and waiting times of an item, worked out at render time. Stub.
    public static class ItemClock
    {
        public static string Running(Item i, DateTime nowUtc)
        {
            return null;
        }

        public static string Waiting(Item i, Verdict v, DateTime nowUtc)
        {
            return null;
        }

        public static bool ShowPercent(Item i)
        {
            return true;
        }
    }
}
