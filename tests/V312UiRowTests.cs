namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;

    // 3.1.2: where the rows of a painted list are (RowMap), with far more rows than a control of Windows can be high.
    public static class V312UiRowTests
    {
        public static void Run()
        {
            Long();
            Folded();
            Edges();
        }

        static void Long()
        {
            foreach (int scale in new int[] { 1, 2 })
            {
                RowMap m = new RowMap();
                int row = 62 * scale, head = 40 * scale, view = 700;
                m.Lay(10001, delegate (int k) { return k == 0 ? head : row; });
                T.Eq(head + 10000 * row, m.Total, "the height of 10,000 rows");
                int end = m.MaxScroll(view);
                T.Eq(m.Total - view, end, "the end of the list");
                T.Eq(10000, m.At(end + view - 1), "the last pixel is the last phone");
                T.Eq(-1, m.At(m.Total), "nothing under the last row");
                T.Eq(end, m.Reveal(10000, 0, view), "the End key shows the last row");
                T.Eq(end, m.Reveal(10000, end, view), "a row in sight moves nothing");
                bool same = true;
                for (int k = 0; k <= 10000; k++) if (m.At(m.Top(k)) != k || m.At(m.Top(k) + m.Height(k) - 1) != k) same = false;
                T.Check(same, "every row is hit at its first and last pixel");
                int first = m.FirstInSight(end);
                T.Check(m.Top(first) <= end && m.Top(first) + m.Height(first) > end, "painting starts at the first row in sight");
                T.Check(m.ShownCount - first <= view / row + 2, "only the rows in sight are painted");
                int to = m.Reveal(5000, 0, view);
                T.Eq(m.Top(5000) - (view - row) / 2, to, "a row out of sight goes to the middle");
            }
        }

        static void Folded()
        {
            // Head, two rows folded away, head, two rows, head, one row folded away.
            int[] h = { 40, 0, 0, 40, 60, 60, 40, 0 };
            RowMap m = new RowMap();
            m.Lay(h.Length, delegate (int k) { return h[k]; });
            T.Eq(240, m.Total, "folded rows take no room");
            T.Eq(5, m.ShownCount, "folded rows are not counted");
            T.Eq(3, m.At(40), "the head after a folded group is hit");
            T.Eq(6, m.At(239), "a folded row at the end is never hit");
            T.Eq(3, m.Next(0, 1), "down skips the folded rows");
            T.Eq(0, m.Next(3, -1), "up skips them");
            T.Eq(6, m.Next(h.Length, -1), "the last row in sight");
            T.Eq(-1, m.Next(6, 1), "nothing after it");
            T.Eq(-1, m.PlaceOf(1), "a folded row has no place");
            T.Eq(1, m.PlaceOf(3), "the place of the second head");
            T.Eq(17, m.Reveal(1, 17, 100), "a folded row is not scrolled to");
            T.Eq(4, m.Anchor(4, 50, 100), "the chosen row in sight is the anchor");
            T.Eq(3, m.Anchor(1, 50, 100), "else the first row in sight");
        }

        static void Edges()
        {
            RowMap m = new RowMap();
            m.Lay(0, delegate { return 10; });
            T.Eq(-1, m.At(0), "an empty list has no row");
            T.Eq(0, m.FirstInSight(0), "and nothing to paint");
            T.Eq(-1, m.Anchor(-1, 0, 100), "and no anchor");
            T.Eq(0, m.Clamp(500, 100), "and does not scroll");
            m.Lay(3, delegate { return 20; });
            T.Eq(0, m.Clamp(500, 100), "a list lower than the window does not scroll");
            T.Eq(-1, m.At(-1), "above the first row");
            T.Eq(20, m.Clamp(500, 40), "a scroll position past the end is taken back");
            T.Eq(0, m.Clamp(-5, 40), "and one before the start");
        }
    }
}
