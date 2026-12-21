namespace TrackVice
{
    using System;
    using System.Globalization;

    // Which row stays selected when a list is read again: the one with the same key, wherever it is now. When it is gone
    // none is, so Open, Pin or Remove never act on another device than the one that was chosen; it is selected again when
    // it comes back, until another row is chosen.
    public sealed class KeptRow
    {
        string gone;

        // The row that was selected is not in the list any more, and no other one was chosen since.
        public bool Gone
        {
            get { return gone != null; }
        }

        // selected: the key of the row selected before the list was read, or null. Returns the row to select, or -1.
        public int Find(string selected, int count, Func<int, string> keyOf)
        {
            string want = selected ?? gone;
            gone = null;
            if (want == null) return -1;
            for (int i = 0; i < count; i++)
                if (string.Equals(keyOf(i), want, StringComparison.Ordinal)) return i;
            gone = want;
            return -1;
        }

        // A row was chosen, or the list is another one: the row that is gone does not matter any more.
        public void Forget()
        {
            gone = null;
        }

        public static string FindingKey(Finding f)
        {
            return f == null ? "" : (f.Kind ?? "") + "\n" + (f.ItemKey ?? "") + "\n" + (f.Title ?? "");
        }
    }

    // The order of two cells: numbers by their value, before all texts. Comparing a number with a text as texts gave
    // 9 < 10 < 1A < 9, an order that sorting cannot work with.
    public static class CellOrder
    {
        public static int Compare(string a, string b)
        {
            double x, y;
            bool nx = double.TryParse(a, NumberStyles.Float, CultureInfo.InvariantCulture, out x);
            bool ny = double.TryParse(b, NumberStyles.Float, CultureInfo.InvariantCulture, out y);
            if (nx && ny) return x.CompareTo(y);
            if (nx != ny) return nx ? -1 : 1;
            return string.Compare(a, b, StringComparison.OrdinalIgnoreCase);
        }
    }
}
