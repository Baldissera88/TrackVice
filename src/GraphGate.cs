namespace TrackVice
{
    using System;

    public enum GraphPriority
    {
        Watch = 0,
        Names = 1
    }

    // The shared throttle state of one GraphClient. Stub.
    public sealed class GraphGate
    {
        public DateTime? BlockedUntilUtc;
        public TimeSpan MinGap = TimeSpan.FromMilliseconds(250);
    }
}
