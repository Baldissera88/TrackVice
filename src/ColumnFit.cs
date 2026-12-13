namespace TrackVice
{
    using System;

    // How the columns of a list share its width: no column goes under its minimum (at least its header), the important
    // ones get their preferred width first, and in a narrow list the least important columns go before an important one
    // would be cut.
    public static class ColumnFit
    {
        // The narrowest a column that takes the width that is left (a name, a profile) gets in a table, at 100 %: its
        // own width when smaller, else 140. In a narrow window the table then scrolls sideways instead of cutting the
        // most important column to a few letters.
        public const int FillMin = 140;

        public static int FillFloor(int width)
        {
            return Math.Max(40, Math.Min(width, FillMin));
        }

        public sealed class Spec
        {
            // The smallest width that still shows the header and a useful part of the values, and the width it likes.
            public int Min, Pref;
            // 1 the most important: gets its preferred width first. Higher numbers come after.
            public int Priority = 2;
            // 0 never hides; else the lower numbers hide first.
            public int HideOrder;
            // The share of the width left over once every column has its preferred width.
            public int Grow;
            // Set by the user by dragging: the column keeps that width and never hides.
            public int Fixed;

            public Spec(int min, int pref, int priority, int hideOrder, int grow)
            {
                Min = min;
                Pref = Math.Max(min, pref);
                Priority = priority;
                HideOrder = hideOrder;
                Grow = grow;
            }

            internal int Floor { get { return Fixed > 0 ? Fixed : Min; } }
            internal int Want { get { return Fixed > 0 ? Fixed : Pref; } }
        }

        public sealed class Plan
        {
            // The width of each column; 0 for a hidden one.
            public int[] Widths;
            public bool[] Hidden;
        }

        // room: the width there is. The columns of priority 1 need their preferred width, the others their minimum;
        // while that does not fit, columns hide in their HideOrder. What is left goes to the columns by priority, each
        // up to its preferred width, and past that by Grow. When even that does not fit the columns keep their minimum
        // and the list scrolls sideways.
        public static Plan Fit(Spec[] cols, int room)
        {
            int n = cols.Length;
            Plan p = new Plan();
            p.Widths = new int[n];
            p.Hidden = new bool[n];
            while (Need(cols, p.Hidden) > room)
            {
                int pick = -1;
                for (int i = 0; i < n; i++)
                {
                    if (p.Hidden[i] || cols[i].HideOrder <= 0 || cols[i].Fixed > 0) continue;
                    if (pick < 0 || cols[i].HideOrder < cols[pick].HideOrder) pick = i;
                }
                if (pick < 0) break;
                p.Hidden[pick] = true;
            }
            int left = room;
            int maxPriority = 1;
            for (int i = 0; i < n; i++)
            {
                if (p.Hidden[i]) continue;
                p.Widths[i] = cols[i].Floor;
                left -= p.Widths[i];
                maxPriority = Math.Max(maxPriority, cols[i].Priority);
            }
            // Up to the preferred width, the most important first; columns of one priority share what there is.
            for (int pr = 1; pr <= maxPriority && left > 0; pr++)
            {
                int want = 0;
                for (int i = 0; i < n; i++) if (!p.Hidden[i] && cols[i].Priority == pr) want += cols[i].Want - p.Widths[i];
                if (want <= 0) continue;
                int give = Math.Min(left, want), given = 0;
                for (int i = 0; i < n; i++)
                {
                    if (p.Hidden[i] || cols[i].Priority != pr) continue;
                    int add = (int)((long)give * (cols[i].Want - p.Widths[i]) / want);
                    p.Widths[i] += add;
                    given += add;
                }
                // What rounding left over goes to the first column of the priority that is still short.
                for (int i = 0; i < n && given < give; i++)
                {
                    if (p.Hidden[i] || cols[i].Priority != pr || p.Widths[i] >= cols[i].Want) continue;
                    int add = Math.Min(give - given, cols[i].Want - p.Widths[i]);
                    p.Widths[i] += add;
                    given += add;
                }
                left -= given;
            }
            // Past the preferred width, by Grow; the last growing column takes what rounding leaves, so the list is full.
            if (left > 0)
            {
                int grow = 0, last = -1;
                for (int i = 0; i < n; i++) if (!p.Hidden[i] && cols[i].Fixed == 0 && cols[i].Grow > 0) { grow += cols[i].Grow; last = i; }
                if (grow > 0)
                {
                    int give = left;
                    for (int i = 0; i < n; i++)
                    {
                        if (p.Hidden[i] || cols[i].Fixed > 0 || cols[i].Grow <= 0) continue;
                        int add = i == last ? left : (int)((long)give * cols[i].Grow / grow);
                        p.Widths[i] += add;
                        left -= add;
                    }
                }
            }
            return p;
        }

        // The room the shown columns need: preferred width for priority 1, minimum for the others.
        static int Need(Spec[] cols, bool[] hidden)
        {
            int sum = 0;
            for (int i = 0; i < cols.Length; i++)
            {
                if (hidden[i]) continue;
                sum += cols[i].Fixed > 0 ? cols[i].Fixed : cols[i].Priority <= 1 ? cols[i].Pref : cols[i].Min;
            }
            return sum;
        }
    }
}
