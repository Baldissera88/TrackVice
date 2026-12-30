namespace TrackVice
{
    using System;
    using System.Threading;

    public enum GraphPriority
    {
        // Reads the user waits for: Intune status, readiness, Overview sources. Wait a short while when Graph is busy.
        Watch = 0,
        // Names and profiles, read in the background. Never wait inline; they are read again later.
        Names = 1
    }

    // Graph asked to wait, and this read was not sent (or was sent and answered 429/503). RetryAfter is set, so a caller
    // that only looks at GraphException.RetryAfter treats it as any other throttled read.
    public sealed class GraphWaitException : GraphException
    {
        public readonly DateTime RetryAfterUtc;

        public GraphWaitException(string message, int status, DateTime retryAfterUtc, TimeSpan wait) : base(message, status)
        {
            RetryAfterUtc = retryAfterUtc;
            RetryAfter = wait;
        }
    }

    // The shared throttle state of one GraphClient: every caller of that sign-in asks it before a read and tells it when
    // Graph says wait, so a burst of name reads does not cause HTTP 429 for the other reads.
    public sealed class GraphGate
    {
        public DateTime? BlockedUntilUtc;
        // The HTTP status of the answer that asked for the wait.
        public int BlockedStatus = 429;
        // The person may ask before the end of a wait, but not in quick succession.
        public static readonly TimeSpan LiftEvery = TimeSpan.FromSeconds(30);
        DateTime liftedUtc = DateTime.MinValue;
        // The least time between two reads of the Names kind.
        public TimeSpan MinGap = TimeSpan.FromMilliseconds(250);
        // For tests.
        public Func<DateTime> Clock = delegate { return DateTime.UtcNow; };
        public Action<TimeSpan> Sleep = delegate (TimeSpan t) { Thread.Sleep(t); };

        readonly object sync = new object();
        DateTime lastNamesUtc = DateTime.MinValue;

        // Graph asked everyone on this sign-in to wait this long. The latest end wins.
        public void Block(TimeSpan wait)
        {
            Block(wait, 429);
        }

        public void Block(TimeSpan wait, int status)
        {
            DateTime until = Clock().Add(wait);
            lock (sync)
                if (!BlockedUntilUtc.HasValue || until > BlockedUntilUtc.Value) { BlockedUntilUtc = until; BlockedStatus = status; }
        }

        // The person pressed Refresh during a wait: the next read is sent now. False when they did so a moment ago.
        public bool Lift()
        {
            lock (sync)
            {
                DateTime now = Clock();
                if (!BlockedUntilUtc.HasValue || BlockedUntilUtc.Value <= now) return true;
                if (now >= liftedUtc && now - liftedUtc < LiftEvery) return false;
                liftedUtc = now;
                BlockedUntilUtc = null;
                return true;
            }
        }

        // The wait still left, or null.
        public TimeSpan? Remaining()
        {
            lock (sync)
            {
                if (!BlockedUntilUtc.HasValue) return null;
                TimeSpan t = BlockedUntilUtc.Value - Clock();
                if (t <= TimeSpan.Zero) { BlockedUntilUtc = null; return null; }
                return t;
            }
        }

        // Called before a read. Waits (Watch: up to maxInline) or throws GraphWaitException without any read being sent.
        public void Enter(GraphPriority p, TimeSpan maxInline)
        {
            TimeSpan? left = Remaining();
            if (left.HasValue)
            {
                if (p == GraphPriority.Names || left.Value > maxInline)
                    throw new GraphWaitException(GraphClientErrors.WaitWords(BlockedStatus) + ". TrackVice reads again at " + Clock().Add(left.Value).ToLocalTime().ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture) + ".", BlockedStatus, Clock().Add(left.Value), left.Value);
                Sleep(left.Value);
            }
            if (p != GraphPriority.Names) return;
            TimeSpan gap = TimeSpan.Zero;
            lock (sync)
            {
                DateTime now = Clock();
                DateTime next = lastNamesUtc + MinGap;
                if (next > now) gap = next - now;
                lastNamesUtc = now + gap;
            }
            if (gap > TimeSpan.Zero) Sleep(gap);
        }
    }
}
