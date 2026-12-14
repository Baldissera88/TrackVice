namespace TrackVice
{
    using System;
    using System.Collections.Generic;

    // The columns of the device lists (Autopilot in Intune, devices with the TrackVice agent, task sequences in SCCM):
    // header, width at 100 % and whether the column takes a share of the width that is left. The longer texts (state,
    // deployment, profile) fill, so the list fits its window without scrolling sideways at the usual sizes.
    public static class RemoteColumns
    {
        public const string Intune = "intune", Sccm = "sccm", Agents = "agents";

        public sealed class Def
        {
            public readonly string Header;
            public readonly int Width;
            public readonly bool Fill;

            public Def(string header, int width, bool fill)
            {
                Header = header;
                Width = width;
                Fill = fill;
            }
        }

        // What the window takes of its width besides the table at 100 %: the card's padding (24 on each side), the
        // border, the window frame and a vertical scroll bar.
        public const int Chrome = 24 * 2 + 2 + 16 + 17;

        public static List<Def> For(string kind)
        {
            List<Def> l = new List<Def>();
            l.Add(new Def("Device", 150, false));
            l.Add(new Def("State", 200, true));
            if (kind == Intune)
            {
                l.Add(new Def("User", 210, false));
                l.Add(new Def("Profile", 190, true));
            }
            else if (kind == Agents)
            {
                l.Add(new Def("Deployment", 150, true));
                l.Add(new Def("Profile or task sequence", 190, true));
                l.Add(new Def("Agent", 120, false));
            }
            else
            {
                l.Add(new Def("Task sequence", 220, true));
                l.Add(new Def("Deployment", 100, false));
            }
            if (kind == Agents) l.Add(new Def("User", 160, true));
            l.Add(new Def("Note", 120, false));
            l.Add(new Def("Started", 128, false));
            l.Add(new Def("Duration", 92, false));
            l.Add(new Def(LastHeader(kind), 100, false));
            return l;
        }

        public static string LastHeader(string kind)
        {
            return kind == Intune ? "Last report" : kind == Agents ? "Last upload" : "Last status";
        }

        public static Def Find(string kind, string header)
        {
            foreach (Def d in For(kind)) if (d.Header == header) return d;
            return null;
        }

        // The narrowest the table gets before it scrolls sideways, at 100 %: fixed columns at their width, filling ones
        // at their floor.
        public static int Narrowest(string kind)
        {
            int n = 0;
            foreach (Def d in For(kind)) n += d.Fill ? ColumnFit.FillFloor(d.Width) : d.Width;
            return n;
        }

        // The narrowest window, at 100 %, in which the list does not scroll sideways.
        public static int NarrowestWindow(string kind)
        {
            return Narrowest(kind) + Chrome;
        }
    }
}
