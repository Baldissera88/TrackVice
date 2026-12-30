namespace TrackVice.Tests
{
    using System;
    using System.IO;

    // 3.1.6: a wall with more devices than tiles shows them a page at a time, and keeps the display on in full screen.
    public static class V316StabWallTests
    {
        public static void Run()
        {
            T.Eq(1, WallPages.Count(9, 12), "pages: what fits is one page");
            T.Eq(3, WallPages.Count(41, 16), "pages: 41 devices on 16 tiles are 3 pages");
            T.Eq(1, WallPages.Count(0, 16) + WallPages.Count(5, 0) - 1, "pages: nothing to show is one page");
            int page = 0, from, count;
            WallPages.Slice(41, 16, ref page, out from, out count);
            T.Check(from == 0 && count == 16, "pages: the first page");
            page = 2;
            WallPages.Slice(41, 16, ref page, out from, out count);
            T.Check(from == 32 && count == 9, "pages: the last page has the rest");
            page = 3;
            WallPages.Slice(41, 16, ref page, out from, out count);
            T.Check(page == 0 && from == 0 && count == 16, "pages: after the last comes the first");
            page = 2;
            WallPages.Slice(20, 16, ref page, out from, out count);
            T.Check(page == 0, "pages: fewer devices than before: back to a page that exists");
            page = 0;
            WallPages.Slice(9, 16, ref page, out from, out count);
            T.Check(from == 0 && count == 9, "pages: one page shows every device");
            int seen = 0;
            for (int p = 0; p < WallPages.Count(41, 16); p++) { page = p; WallPages.Slice(41, 16, ref page, out from, out count); seen += count; }
            T.Eq(41, seen, "pages: every device is on one of the pages");
            T.Eq("Page 2 of 3 \u00b7 41 devices. The page changes every 15 seconds.", WallPages.Text(1, 3, 41), "pages: the line under the tiles");

            string ui = File.ReadAllText(Path.Combine("src", "Ui.Wall.cs"));
            T.Check(ui.Contains("if (pages > 1 && hot < 0 && ++pageSeconds >= WallPages.Seconds)") && ui.Contains("page = (page + 1) % pages;"), "wall: the page changes every 15 seconds, not while the pointer rests on a tile");
            T.Check(!ui.Contains("not fit. Use the filters or the search to see them."), "wall: no devices that are never shown");
            T.Check(ui.Contains("SetThreadExecutionState(on ? Continuous | DisplayRequired : Continuous)") && ui.Contains("KeepDisplayOn(on);") && ui.Contains("FormClosed += delegate { KeepDisplayOn(false);"), "wall: the display stays on while the wall is full screen, and no longer");
        }
    }
}
