namespace TrackVice
{
    using System.Collections.Generic;

    // When the window's moving parts may cost time: spinners and running bars only while something runs and the window
    // can be seen. A minimised window, or one that is hidden, asks for nothing until it shows again.
    public static class UiIdle
    {
        public static bool Animate(bool anyActive, bool shown, bool minimized)
        {
            return anyActive && shown && !minimized;
        }

        // The once-a-second redraw of running clocks and the estimate: only while watching something that runs, and seen.
        public static bool DrawClocks(bool watching, int active, bool shown, bool minimized)
        {
            return watching && active > 0 && shown && !minimized;
        }

        public static bool AnyActive(IEnumerable<Phase> phases)
        {
            if (phases == null) return false;
            foreach (Phase p in phases)
            {
                if (p == null) continue;
                foreach (Item i in p.Items) if (i != null && States.IsActive(i.State)) return true;
            }
            return false;
        }
    }
}
