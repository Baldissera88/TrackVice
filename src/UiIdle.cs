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

namespace TrackVice
{
    using System;
    using System.IO;

    // Whether a path may be looked at on the window's thread. A share (\\server\...), a long-path share form or a
    // mapped network drive can wait for the network for many seconds, so the window only checks local paths at once.
    public static class PathReach
    {
        public static bool MaybeRemote(string path)
        {
            string p = (path ?? "").Trim();
            if (p.Length == 0) return false;
            if (p.StartsWith(@"\\", StringComparison.Ordinal) || p.StartsWith("//", StringComparison.Ordinal)) return true;
            if (p.Length < 2 || p[1] != ':' || !char.IsLetter(p[0])) return true;
            try { return new DriveInfo(p.Substring(0, 1)).DriveType == DriveType.Network; }
            catch (Exception) { return true; }
        }

        // For a button that opens a file: a local file is checked, a remote one is assumed there (opening it says so).
        public static bool ShowOpen(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            if (MaybeRemote(path)) return true;
            try { return File.Exists(path); }
            catch (Exception) { return false; }
        }
    }
}
