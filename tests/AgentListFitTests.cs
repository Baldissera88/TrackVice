namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.Text.RegularExpressions;

    // The device lists fit their window: at 1400 px the list of devices with the agent does not scroll sideways, and
    // when a list does scroll sideways its scroll bar takes the theme.
    public static class AgentListFitTests
    {
        public static void Run()
        {
            Fits();
            SameColumnsAsBefore();
            WindowUsesTheDefinitions();
            GridScrollBarsThemed();
        }

        static void Fits()
        {
            T.Check(RemoteColumns.NarrowestWindow(RemoteColumns.Agents) <= 1400, "the agent list fits a 1400 px window without scrolling sideways: " + RemoteColumns.NarrowestWindow(RemoteColumns.Agents));
            T.Check(RemoteColumns.NarrowestWindow(RemoteColumns.Intune) <= 1400, "the Intune list fits 1400 px");
            T.Check(RemoteColumns.NarrowestWindow(RemoteColumns.Sccm) <= 1400, "the SCCM list fits 1400 px");
            // The window grows to 1180 + 280 at most; that fits too.
            T.Check(RemoteColumns.NarrowestWindow(RemoteColumns.Agents) <= 1180 + 280, "the agent list fits the width its window opens with");
            foreach (string kind in new string[] { RemoteColumns.Agents, RemoteColumns.Intune, RemoteColumns.Sccm })
                foreach (RemoteColumns.Def d in RemoteColumns.For(kind))
                {
                    T.Check(d.Width >= 92, kind + " " + d.Header + " is wide enough for its header");
                    T.Check(!d.Fill || ColumnFit.FillFloor(d.Width) >= 92, kind + " " + d.Header + " does not shrink under its header");
                }
            T.Check(RemoteColumns.Find(RemoteColumns.Agents, "Profile or task sequence").Fill, "the profile of the agent list takes the width that is left");
            T.Check(RemoteColumns.Find(RemoteColumns.Agents, "Deployment").Fill, "the deployment of the agent list takes the width that is left");
            T.Check(!RemoteColumns.Find(RemoteColumns.Agents, "Started").Fill && !RemoteColumns.Find(RemoteColumns.Agents, "Last upload").Fill, "times keep their width");
            T.Check(RemoteColumns.Find(RemoteColumns.Agents, "Nothing") == null, "an unknown column is not found");
        }

        // The same columns, in the same order, as before 2.9.1.
        static void SameColumnsAsBefore()
        {
            T.Eq("Device|State|Deployment|Profile or task sequence|Agent|User|Note|Started|Duration|Last upload", Headers(RemoteColumns.Agents), "agent list columns");
            T.Eq("Device|State|User|Profile|Note|Started|Duration|Last report", Headers(RemoteColumns.Intune), "Intune list columns");
            T.Eq("Device|State|Task sequence|Deployment|Note|Started|Duration|Last status", Headers(RemoteColumns.Sccm), "SCCM list columns");
        }

        static string Headers(string kind)
        {
            List<string> l = new List<string>();
            foreach (RemoteColumns.Def d in RemoteColumns.For(kind)) l.Add(d.Header);
            return string.Join("|", l.ToArray());
        }

        static void WindowUsesTheDefinitions()
        {
            string remote = LayoutTests.Src("src/Ui.Remote.cs"), support = LayoutTests.Src("src/Ui.Support.cs");
            T.Check(!Regex.IsMatch(remote + support, @"table\.Col\(""[^""]+"", \d+"), "the device lists take their column widths from RemoteColumns");
            T.Check(support.Contains("RemoteColumns.Find(kind, header)"), "the window looks the column up");
            T.Eq(RemoteColumns.Intune + RemoteColumns.Sccm + RemoteColumns.Agents, "intune" + "sccm" + "agents", "the kinds are the window's");
            T.Check(remote.Contains("public const string Intune = \"intune\", Sccm = \"sccm\", Agents = \"agents\";"), "the window's kinds are the same words");
        }

        static void GridScrollBarsThemed()
        {
            string pages = LayoutTests.Src("src/Ui.Pages.cs");
            Match m = Regex.Match(pages, @"public static bool NativeScroller\(Control c\)[\s\S]*?\n        \}");
            T.Check(m.Success && m.Value.Contains("c is ScrollBar"), "a grid's own scroll bars follow the theme");
            Match s = Regex.Match(pages, @"public static void ScrollTheme\(Control c, Theme t\)[\s\S]*?\n        \}");
            T.Check(s.Success && s.Value.Contains("k is ScrollBar") && s.Value.Contains("DarkMode_Explorer"), "ScrollTheme also tells a grid's scroll bars");
        }
    }
}
