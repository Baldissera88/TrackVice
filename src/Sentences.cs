namespace TrackVice
{
    using System.Collections.Generic;

    // Joins parts into text: one space between sentences, each ends with one end mark, no "..", no ". .".
    public static partial class Txt
    {
        // Empty parts are left out. A part without an end mark gets a full stop. A part that ends with "..." is kept.
        public static string Sentences(params string[] parts)
        {
            List<string> list = new List<string>();
            if (parts == null) return "";
            foreach (string p in parts)
            {
                if (string.IsNullOrEmpty(p)) continue;
                string t = p.Trim();
                if (t.Length == 0) continue;
                char c = t[t.Length - 1];
                if (c != '.' && c != '!' && c != '?' && c != ':') t += ".";
                else if (c == '.' && t.EndsWith("..", System.StringComparison.Ordinal) && !t.EndsWith("...", System.StringComparison.Ordinal))
                    t = t.TrimEnd('.') + ".";
                list.Add(t);
            }
            return string.Join(" ", list.ToArray());
        }

        // The text as one sentence: a first letter in capitals is not forced, only the end mark is made one.
        public static string One(string text)
        {
            return Sentences(text);
        }
    }
}
