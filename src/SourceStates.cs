namespace TrackVice
{
    using System;

    // The newest state one family of sources gave an item.
    public sealed class SourceState
    {
        public State State;
        public DateTime TimeUtc;
        public string Text;
    }

    // Source families of an item's events. Only events that carry a state count: an event with text alone says nothing about the state.
    public static class SourceStates
    {
        public const string Esp = "ESP";
        public const string ImeReg = "IME registry";
        public const string ImeLog = "IME log";
        public const string OfficeCsp = "Office CSP";
        public const string MdmCsp = "MDM";

        static readonly string[] ImeLogs = new string[] { "IntuneManagementExtension", "AppWorkload", "AgentExecutor", "AppActionProcessor" };

        // True when the event source belongs to the family.
        public static bool InFamily(string source, string family)
        {
            if (string.IsNullOrEmpty(source)) return false;
            if (family == ImeLog)
            {
                foreach (string s in ImeLogs) if (string.Equals(source, s, StringComparison.OrdinalIgnoreCase)) return true;
                return false;
            }
            return string.Equals(source, family, StringComparison.OrdinalIgnoreCase);
        }

        public static SourceState Latest(Item i, string family)
        {
            return Latest(i, new string[] { family });
        }

        // The newest state of any of the families.
        public static SourceState Latest(Item i, params string[] families)
        {
            if (i == null || families == null) return null;
            TEvent best = null;
            foreach (TEvent e in i.Events)
            {
                if (string.IsNullOrEmpty(e.StateName)) continue;
                bool inside = false;
                foreach (string f in families) if (InFamily(e.Source, f)) inside = true;
                if (!inside) continue;
                if (best == null || e.TimeUtc > best.TimeUtc || (e.TimeUtc == best.TimeUtc && e.Seq >= best.Seq)) best = e;
            }
            if (best == null) return null;
            SourceState s = new SourceState();
            s.State = best.State;
            s.TimeUtc = best.TimeUtc;
            s.Text = best.Text;
            return s;
        }

        // The newest state of the family when it is later than t, else null.
        public static SourceState After(Item i, string family, DateTime t)
        {
            SourceState s = Latest(i, family);
            return s != null && s.TimeUtc > t ? s : null;
        }

        // The time of the newest event of the family whose text starts with the given text, or null.
        public static DateTime? LastText(Item i, string family, string startsWith)
        {
            if (i == null) return null;
            DateTime? best = null;
            foreach (TEvent e in i.Events)
            {
                if (!InFamily(e.Source, family) || e.Text == null || !e.Text.StartsWith(startsWith, StringComparison.OrdinalIgnoreCase)) continue;
                if (!best.HasValue || e.TimeUtc > best.Value) best = e.TimeUtc;
            }
            return best;
        }

        // The time of the first event of the family, or null.
        public static DateTime? First(Item i, string family)
        {
            if (i == null) return null;
            DateTime? best = null;
            foreach (TEvent e in i.Events)
                if (InFamily(e.Source, family) && (!best.HasValue || e.TimeUtc < best.Value)) best = e.TimeUtc;
            return best;
        }
    }
}
