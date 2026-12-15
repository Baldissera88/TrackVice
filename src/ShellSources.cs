namespace TrackVice
{
    using System.Collections.Generic;

    // The customers' sources for the window and its pages: the same objects for as long as their signature (customers,
    // places and SMS Providers) is the same, so a source connects once and not on every read.
    public sealed class SourceCache
    {
        readonly object gate = new object();
        List<IOverviewSource> kept;
        string keptSig;

        // fresh: the sources made now, used only when sig changed (or on the first call).
        public List<IOverviewSource> Get(List<IOverviewSource> fresh, string sig)
        {
            lock (gate)
            {
                if (kept == null || sig != keptSig)
                {
                    kept = fresh ?? new List<IOverviewSource>();
                    keptSig = sig;
                }
                return kept;
            }
        }
    }
}
