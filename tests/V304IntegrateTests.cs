namespace TrackVice.Tests
{
    using System;
    using System.IO;

    // 3.0.4 integration: what the three packages needed from each other.
    public static class V304IntegrateTests
    {
        public static void Run()
        {
            Wiring();
        }

        static string Read(string file)
        {
            string dir = AppDomain.CurrentDomain.BaseDirectory;
            for (int i = 0; i < 6; i++)
            {
                string p = Path.Combine(dir, file);
                if (File.Exists(p)) return File.ReadAllText(p);
                dir = Path.GetFullPath(Path.Combine(dir, ".."));
            }
            return "";
        }

        static void Wiring()
        {
            string page = Read("src/Ui.V3Watch.cs"), parts = Read("src/Ui.V3WatchParts.cs");
            T.Check(page.Contains("ItemFacts.AsText(view.Details.Facts)"), "integrate: Copy details copies the facts");
            T.Check(page.Contains("Details.Folded ? view :"), "integrate: the folded rail is the full height");
            T.Check(!parts.Contains("class V3PhaseCards"), "integrate: the old phase cards are gone");
            T.Check(parts.Contains("Fit.Text(row.Name, Fonts.Ui, room)"), "integrate: compact rows cut their text by hand");
            T.Check(parts.Contains("bool showRows = on && rows.Width + gap + both <= room;") && parts.Contains("bool showButtons = on && both <= room;"), "integrate: the row size is dropped before Expand all and Collapse all");
            T.Check(page.Contains("view.List.OpenGroup(lastGroup.Key, false)") && page.Contains("!autoOpening"), "integrate: all folded: the last group opens and that is not remembered");
            T.Check(Read("src/Ui.Track.cs").Contains("Fit.Text(ExpectedApps.TitleOf(i), nameFont"), "integrate: classic rows cut their text by hand");
            T.Check(page.Contains("WatchGroups.IsOpen(g, view.List.Chosen)"), "integrate: the default selection sits in an open group");
        }
    }
}
