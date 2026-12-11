namespace TrackVice
{
    using System;

    // Search as you type in the lists: does a text hold what was typed, case ignored. The same answer as
    // IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0, which is slow under Mono; for plain ASCII text it compares the
    // characters itself, and any other text goes to IndexOf.
    public static class TextFind
    {
        public static bool Has(string s, string q)
        {
            if (s == null || q == null) return false;
            if (q.Length == 0) return true;
            // Case ignored, a character still matches one character: a longer text is never found.
            if (q.Length > s.Length) return false;
            for (int k = 0; k < q.Length; k++) if (q[k] >= 0x80) return Slow(s, q);
            char f = Up(q[0]);
            int last = s.Length - q.Length;
            for (int i = 0; i <= last; i++)
            {
                char c = s[i];
                // Some characters outside ASCII may match ASCII ones case ignored: such a text is left to IndexOf.
                if (c >= 0x80) return Slow(s, q);
                if (Up(c) != f) continue;
                int j = 1;
                while (j < q.Length)
                {
                    char x = s[i + j];
                    if (x >= 0x80) return Slow(s, q);
                    if (Up(x) != Up(q[j])) break;
                    j++;
                }
                if (j == q.Length) return true;
            }
            return false;
        }

        static char Up(char c)
        {
            return c >= 'a' && c <= 'z' ? (char)(c - 32) : c;
        }

        public static bool Slow(string s, string q)
        {
            return s != null && q != null && s.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0;
        }
    }
}
