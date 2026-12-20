namespace TrackVice
{
    using System;
    using System.Collections.Generic;

    // The made-up phones of --demo mobile. An empty stub for now: the data comes with the Mobile page.
    public sealed class MobileDemo
    {
        public const string Name = "mobile";

        public readonly List<MobileDevice> Devices = new List<MobileDevice>();

        public static bool Is(string demoName)
        {
            return demoName != null && demoName.Trim().Equals(Name, StringComparison.OrdinalIgnoreCase);
        }

        public static MobileDemo Get()
        {
            return new MobileDemo();
        }
    }
}
