namespace TrackVice
{
    using System;

    // Which set of expected apps the open device is shown with. The device's own app list comes first, because it is what
    // the device was told; Graph is for a device that has no list yet; the earlier deployments are only a hint.
    public static class ExpectedChoice
    {
        public static ExpectedSet Pick(ExpectedSet device, ExpectedSet graph, ExpectedSet history, bool graphOn, bool historyOn)
        {
            if (device != null) return device;
            if (graphOn && graph != null) return graph;
            if (historyOn && history != null) return history;
            return null;
        }

        // True when the device's list is known and every app in it has a name: Graph is not asked then.
        public static bool GraphNeeded(Session s, ExpectedSet device)
        {
            if (!DeviceApps.Known(s)) return true;
            if (device == null) return false;
            foreach (ExpectedApp a in device.Apps) if (string.IsNullOrEmpty(a.Name)) return true;
            return false;
        }
    }
}
