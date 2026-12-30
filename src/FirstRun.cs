namespace TrackVice
{
    using System.Collections.Generic;

    // One thing to do after the first device has arrived, as a button on the What next bar.
    public sealed class WhatNextItem
    {
        public string Id = "", Title = "", Why = "";

        public WhatNextItem(string id, string title, string why)
        {
            Id = id;
            Title = title;
            Why = why;
        }
    }

    // The first start on a PC with nothing set up leads to Set up a customer. After the first device has arrived, a
    // small bar says what else there is. Pure: the window passes what it knows.
    public static class FirstRun
    {
        public const string WhatNextPref = "WhatNextHidden";
        // Set when this PC sees its first device. A PC that had seen devices before this version (an update from 2.1.1 or
        // earlier) is set up already: the bar is not offered there.
        public const string WhatNextArmedPref = "WhatNextArmed";
        public const string Publish = "publish", Share = "share", Diagnostics = "diagnostics", Report = "report";

        public const string Promise = "Set up a customer once, and you can watch every new Windows device of that customer install, step by step, from this PC. It takes about 10 minutes.";

        // The two quick looks beside it, which need no setup: nothing is installed, and no customer is made.
        public const string LookTitle = "Sign in and see your Autopilot devices", LookText = "About 3 minutes with an account that can read devices in Intune. The first time in a tenant, an administrator may have to approve the sign-in once. Nothing is installed, and TrackVice only reads.";
        public const string DemoTitle = "Look around (demo)", DemoText = "Play a made-up Autopilot deployment. Nothing on this PC or in Intune is used.";
        public const string WhatItReads = "Following devices only reads. Set up a customer says what it makes before it makes it.";

        // True when the start page should be the one with Set up a customer as its only main button: the welcome would
        // show, and this PC has no customer and no storage yet.
        public static bool Show(bool welcomeShows, int customers, bool storageReady)
        {
            return welcomeShows && customers == 0 && !storageReady;
        }

        // True when the What next bar shows: a device has sent its progress, it was the first on this PC since this
        // version (armed), the bar was not hidden, and nothing else takes the top of the window.
        public static bool ShowWhatNext(bool uploadSeen, bool armed, bool hidden, bool otherBar)
        {
            return uploadSeen && armed && !hidden && !otherBar;
        }

        // Whether seeing a device now arms the bar: only the first device ever seen on this PC does.
        public static bool Arms(bool uploadSeenBefore)
        {
            return !uploadSeenBefore;
        }

        // How many of the buttons fit beside the text, from the left; the rest go under More, which has its own width. widths
        // and room in pixels, each with the gap after it.
        public static int Fitting(IList<int> widths, int room, int moreWidth)
        {
            int all = 0;
            foreach (int w in widths) all += w;
            if (all <= room) return widths.Count;
            int used = moreWidth, n = 0;
            foreach (int w in widths)
            {
                if (used + w > room) break;
                used += w;
                n++;
            }
            return n;
        }

        // The things to offer. Publish only with storage to publish to; sharing only before the setup is in a vault.
        public static List<WhatNextItem> Items(bool storageReady, bool vaultUsed)
        {
            List<WhatNextItem> l = new List<WhatNextItem>();
            if (storageReady) l.Add(new WhatNextItem(Publish, "Update the agents", "When you update TrackVice on this PC, run Update the agents, and the agents update themselves within hours."));
            if (!vaultUsed) l.Add(new WhatNextItem(Share, "Share with a colleague", "Save the customers to your own Key Vault, and a colleague or another PC gets them after a sign-in."));
            l.Add(new WhatNextItem(Diagnostics, "Collect diagnostics", "Open a device in the device list, then Collect diagnostics: its logs, without remote access."));
            l.Add(new WhatNextItem(Report, "Customer report", "A printable report of the devices of a period, for the customer."));
            return l;
        }
    }
}
