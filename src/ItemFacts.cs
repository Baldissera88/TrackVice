namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Text;

    public sealed class ItemFact
    {
        public string Label, Value;
    }

    // The facts under the title of the detail panel. Stub for now: no facts.
    public static class ItemFacts
    {
        public static List<ItemFact> Of(Session s, Item i, DateTime nowUtc, string mode)
        {
            return new List<ItemFact>();
        }

        public static string AsText(List<ItemFact> f)
        {
            StringBuilder b = new StringBuilder();
            if (f != null) foreach (ItemFact x in f) b.Append(x.Label).Append(": ").Append(x.Value).Append("\r\n");
            return b.ToString();
        }
    }
}
