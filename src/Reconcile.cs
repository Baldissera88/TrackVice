namespace TrackVice
{
    using System;
    using System.Collections.Generic;

    // Compares what the sources said about an item and gives it one verdict. Step 0: the shape only, nothing changes yet.
    public static class Reconciler
    {
        public static void Apply(Session s, DateTime nowUtc, List<Finding> list)
        {
            if (s == null) return;
            foreach (Item i in s.Items)
            {
                Verdict v = For(s, i, nowUtc);
                if (v != null) Set(i, v);
            }
        }

        // The rule set of the item's kind, or null when no rule matches.
        public static Verdict For(Session s, Item i, DateTime nowUtc)
        {
            if (i == null) return null;
            switch (i.Kind)
            {
                case Kinds.Script: return ScriptVerdict.Of(s, i, nowUtc);
                case Kinds.Office: return OfficeVerdict.Of(s, i, nowUtc);
                case Kinds.Win32App:
                case Kinds.StoreApp:
                case Kinds.MsiApp: return AppVerdict.Of(s, i, nowUtc);
            }
            return null;
        }

        // Applies a verdict to an item. A no-op until the core package fills it in.
        public static void Set(Item i, Verdict v)
        {
        }
    }
}
