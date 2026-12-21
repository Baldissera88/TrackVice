namespace TrackVice
{
    using System;
    using System.Collections.Generic;

    // Where the rows of a painted list are: their tops in the list, which of them are in sight for a scroll position, the
    // row under the mouse, and how far to scroll to show a row. A row of height 0 is folded away. No window is needed here.
    public sealed class RowMap
    {
        readonly List<int> tops = new List<int>();
        readonly List<int> heights = new List<int>();
        // The rows that are not folded away, in order.
        readonly List<int> shown = new List<int>();
        int total;

        public int Count { get { return tops.Count; } }
        public int Total { get { return total; } }
        public int ShownCount { get { return shown.Count; } }

        public int Top(int k) { return tops[k]; }
        public int Height(int k) { return heights[k]; }
        public int Shown(int i) { return shown[i]; }

        // The place of a row among the ones not folded away, or -1.
        public int PlaceOf(int k)
        {
            int i = shown.BinarySearch(k);
            return i < 0 ? -1 : i;
        }

        public void Lay(int count, Func<int, int> heightOf)
        {
            tops.Clear();
            heights.Clear();
            shown.Clear();
            int y = 0;
            for (int k = 0; k < count; k++)
            {
                int h = Math.Max(0, heightOf(k));
                tops.Add(y);
                heights.Add(h);
                if (h > 0) shown.Add(k);
                y += h;
            }
            total = y;
        }

        // The row at a height in the list (not in the window), or -1 beside the rows.
        public int At(int y)
        {
            if (y < 0 || y >= total) return -1;
            int lo = 0, hi = shown.Count - 1;
            while (lo < hi)
            {
                int mid = (lo + hi + 1) / 2;
                if (tops[shown[mid]] <= y) lo = mid; else hi = mid - 1;
            }
            return shown[lo];
        }

        // The place (see Shown) of the first row that shows at a scroll position; ShownCount when there is none.
        public int FirstInSight(int scroll)
        {
            int k = At(Math.Max(0, scroll));
            return k < 0 ? shown.Count : PlaceOf(k);
        }

        // The highest scroll position for a window of this height.
        public int MaxScroll(int view)
        {
            return Math.Max(0, total - Math.Max(0, view));
        }

        public int Clamp(int scroll, int view)
        {
            return Math.Max(0, Math.Min(scroll, MaxScroll(view)));
        }

        // The scroll position that shows a row. A row that is whole in sight, or folded away, moves nothing; any other goes to
        // the middle of the window.
        public int Reveal(int k, int scroll, int view)
        {
            if (k < 0 || k >= tops.Count || heights[k] == 0) return scroll;
            int top = tops[k], h = heights[k];
            if (top >= scroll && top + h <= scroll + view) return scroll;
            return Clamp(top - (view - h) / 2, view);
        }

        // The row that keeps its place on the screen when the row size changes: the chosen one when it is in sight, else the
        // first one in sight. -1 without rows.
        public int Anchor(int chosen, int scroll, int view)
        {
            if (chosen >= 0 && chosen < tops.Count && heights[chosen] > 0 && tops[chosen] >= scroll && tops[chosen] < scroll + view) return chosen;
            return At(Math.Max(0, scroll));
        }

        // The next row in a direction that is not folded away, or -1.
        public int Next(int from, int dir)
        {
            int k = from + dir;
            while (k >= 0 && k < tops.Count && heights[k] == 0) k += dir;
            return k < 0 || k >= tops.Count ? -1 : k;
        }
    }
}
