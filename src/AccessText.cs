namespace TrackVice
{
    using System;

    // What a screen reader says for controls TrackVice paints itself, and how the arrow keys move in them.
    public static class AccessText
    {
        // The name of a button that shows only an icon, from its tooltip: the part before a colon or a bracket.
        // "Settings: history to read, ... (Ctrl+,)" gives "Settings"; "Back (Alt+Left, ...)" gives "Back".
        public static string FromTip(string tip)
        {
            if (string.IsNullOrEmpty(tip)) return "";
            string s = tip.Trim();
            int cut = s.Length;
            foreach (char c in new char[] { ':', '(', '\n' })
            {
                int i = s.IndexOf(c);
                if (i > 0 && i < cut) cut = i;
            }
            return s.Substring(0, cut).Trim().TrimEnd('.', ',', ';');
        }

        // True for a name that is only an icon of the Segoe icon fonts (the private use area), which a screen reader
        // cannot say.
        public static bool OnlyIcon(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            foreach (char c in name) if (!char.IsWhiteSpace(c) && (c < '' || c > '')) return false;
            return true;
        }

        // The name of an item in a group, for a screen reader: "Timeline (164), 2 of 5".
        public static string Item(string text, int index, int count)
        {
            return (text ?? "").Trim() + ", " + (index + 1) + " of " + count;
        }
    }

    public enum NavKey { Previous, Next, First, Last }

    public static class KeyNav
    {
        // The item a key moves to in a row of count items. wrap: Next on the last goes to the first, and back.
        public static int Step(int count, int current, NavKey key, bool wrap)
        {
            if (count <= 0) return -1;
            if (current < 0 || current >= count) current = 0;
            switch (key)
            {
                case NavKey.First: return 0;
                case NavKey.Last: return count - 1;
                case NavKey.Next: return current + 1 < count ? current + 1 : wrap ? 0 : current;
                default: return current > 0 ? current - 1 : wrap ? count - 1 : current;
            }
        }
    }
}
