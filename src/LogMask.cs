namespace TrackVice
{
    using System;
    using System.Diagnostics;
    using System.IO;
    using System.Text;

    // Hides passwords, keys and tokens in a log file while it is copied into a bundle. The log is read line by line and
    // each line goes through Secrets.Mask, so the memory used does not grow with the log. A line without a secret comes
    // out byte for byte as it went in, and a CMTrace line keeps its shape, so a log viewer still reads the copy.
    public static class LogMask
    {
        // A line above this is not checked: it is replaced. The longest lines of the Intune logs are some hundred KB.
        public const int MaxLineChars = 1024 * 1024;
        // How long the logs of one bundle may take. What is left after that is not copied.
        public static readonly TimeSpan Budget = TimeSpan.FromMinutes(4);
        public const string LeftOut = "*** TrackVice left out the rest of this log: checking it for passwords took too long.";
        const int Lf = 10;

        // How the bytes of a log become characters. Bytes: one character per byte, which keeps UTF-8 and ANSI text as it
        // is. Wide: UTF-16, two bytes per character.
        public enum Text { Bytes, WideLittle, WideBig }

        // How much of the start of a file Detect looks at.
        public const int HeadBytes = 4096;

        // Tells from the first bytes of a file. Without a byte order mark, UTF-16 shows as a zero in every second byte.
        public static Text Detect(byte[] head, int n)
        {
            if (head == null || n < 2) return Text.Bytes;
            if (head[0] == 0xFF && head[1] == 0xFE) return Text.WideLittle;
            if (head[0] == 0xFE && head[1] == 0xFF) return Text.WideBig;
            int even = 0, odd = 0, pairs = Math.Min(n, HeadBytes) / 2;
            for (int i = 0; i < pairs; i++)
            {
                if (head[2 * i] == 0) even++;
                if (head[2 * i + 1] == 0) odd++;
            }
            if (pairs < 4) return Text.Bytes;
            // Text in UTF-8 or ANSI has no zero bytes. UTF-16 has one in every character of ASCII (digits, times, names such
            // as password=), on one side only, also when most of the text is in other scripts. Zeros on both sides, as
            // a file filled with zeros after a crash has, are not UTF-16.
            if (odd >= 2 && odd * 100 >= pairs * 2 && even * 8 <= odd) return Text.WideLittle;
            if (even >= 2 && even * 100 >= pairs * 2 && odd * 8 <= even) return Text.WideBig;
            return Text.Bytes;
        }

        // Copies a log file into dst with its secrets hidden, at most its last maxBytes. Returns how many lines changed.
        // clock runs over all logs of a bundle; null for no time limit.
        public static int CopyFile(string path, Stream dst, long maxBytes, Stopwatch clock)
        {
            using (FileStream src = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                return CopyOpen(src, dst, maxBytes, clock);
        }

        // The same for a file that is open already, from its start.
        public static int CopyOpen(Stream src, Stream dst, long maxBytes, Stopwatch clock)
        {
            {
                src.Seek(0, SeekOrigin.Begin);
                byte[] head = new byte[HeadBytes];
                int n = 0, r;
                while (n < head.Length && (r = src.Read(head, n, head.Length - n)) > 0) n += r;
                Text kind = Detect(head, n);
                long from = 0;
                if (maxBytes > 0 && src.Length > maxBytes) from = src.Length - maxBytes;
                // UTF-16 is cut between two characters, never inside one.
                if (kind != Text.Bytes && from % 2 != 0) from++;
                src.Seek(from, SeekOrigin.Begin);
                // The part of a log starts in the middle of a line: what stands before the first line break is not known to
                // be the whole of anything, and is checked as a line of its own all the same.
                // A log that grows while it is read: only what was there when the copy started, so the copy has an end.
                return Copy(src, dst, kind, clock, Budget, Math.Max(0, src.Length - from));
            }
        }

        // Copies src to dst line by line. Returns how many lines changed.
        public static int Copy(Stream src, Stream dst, Text kind, Stopwatch clock)
        {
            return Copy(src, dst, kind, clock, Budget);
        }

        public static int Copy(Stream src, Stream dst, Text kind, Stopwatch clock, TimeSpan budget)
        {
            return Copy(src, dst, kind, clock, budget, long.MaxValue);
        }

        // maxRead: at most this many bytes are read from src.
        public static int Copy(Stream src, Stream dst, Text kind, Stopwatch clock, TimeSpan budget, long maxRead)
        {
            long left = maxRead;
            int unit = kind == Text.Bytes ? 1 : 2;
            byte[] buf = new byte[64 * 1024];
            StringBuilder line = new StringBuilder(512);
            int changed = 0, have = 0, read;
            // skipping: the line was too long and has been replaced; what follows up to the line break is dropped.
            bool skipping = false, inKey = false;
            int keyLines = 0, pendingName = 0;
            Out o = new Out(dst, kind);
            while (left > 0 && (read = src.Read(buf, have, (int)Math.Min(buf.Length - have, left))) > 0)
            {
                have += read;
                left -= read;
                int whole = have - have % unit;
                for (int i = 0; i < whole; i += unit)
                {
                    char c = unit == 1 ? (char)buf[i] : kind == Text.WideLittle ? (char)(buf[i] | (buf[i + 1] << 8)) : (char)((buf[i] << 8) | buf[i + 1]);
                    if (c == Lf)
                    {
                        if (skipping) skipping = false;
                        else if (Line(line, o, ref inKey, ref keyLines, ref pendingName)) changed++;
                        line.Length = 0;
                        o.Write('\n');
                        if (clock != null && clock.Elapsed > budget)
                        {
                            o.Write(LeftOut);
                            o.Write("\r\n");
                            o.Flush();
                            return changed + 1;
                        }
                        continue;
                    }
                    if (skipping) continue;
                    line.Append(c);
                    if (line.Length > MaxLineChars)
                    {
                        o.Write(Secrets.Unchecked);
                        line.Length = 0;
                        skipping = true;
                        changed++;
                    }
                }
                // A single byte of a two-byte character stays for the next read.
                if (whole < have) buf[0] = buf[whole];
                have -= whole;
            }
            if (!skipping && line.Length > 0 && Line(line, o, ref inKey, ref keyLines, ref pendingName)) changed++;
            // An odd last byte of a UTF-16 file is kept.
            if (have > 0) o.Raw(buf, 0, have);
            o.Flush();
            return changed;
        }

        // Writes one line (without its line feed) masked. True when it changed.
        // A line that ended with the name of a secret ("password":): the value on one of the next lines is hidden.
        // At most this many empty lines may come between.
        const int NameReach = 3;

        static bool Line(StringBuilder line, Out o, ref bool inKey, ref int keyLines, ref int pendingName)
        {
            // The carriage return of a CRLF stays outside what is checked, so the end of the line is the end of the text.
            int len = line.Length;
            bool cr = len > 0 && line[len - 1] == '\r';
            string s = line.ToString(0, cr ? len - 1 : len);
            string m;
            if (!inKey && pendingName > 0)
            {
                if (s.Trim().Length == 0)
                {
                    pendingName--;
                    o.Write(s);
                    if (cr) o.Write('\r');
                    return false;
                }
                pendingName = 0;
                m = Secrets.MaskLeadingValue(s);
                if (Secrets.EndsWithName(s)) pendingName = NameReach + 1;
                o.Write(m);
                if (cr) o.Write('\r');
                return m != s;
            }
            if (Secrets.EndsWithName(s)) pendingName = NameReach + 1;
            if (inKey)
            {
                // Inside a private key in PEM form: every line to its end is hidden. A key has some tens of lines.
                keyLines++;
                if (Secrets.PemEnds(s) || keyLines > 400)
                {
                    inKey = false;
                    m = Secrets.Mask(s);
                }
                else m = s.Trim().Length == 0 ? s : Secrets.Hidden;
            }
            else
            {
                m = Secrets.Mask(s);
                if (Secrets.PemBegins(s))
                {
                    inKey = true;
                    keyLines = 0;
                }
            }
            o.Write(m);
            if (cr) o.Write('\r');
            return !ReferenceEquals(m, s) && m != s;
        }

        // Writes characters back as the bytes they were read from.
        sealed class Out
        {
            readonly Stream dst;
            readonly Text kind;
            readonly byte[] buf = new byte[64 * 1024];
            int n;

            public Out(Stream dst, Text kind)
            {
                this.dst = dst;
                this.kind = kind;
            }

            public void Write(char c)
            {
                if (n + 2 > buf.Length) Flush();
                if (kind == Text.Bytes) buf[n++] = (byte)c;
                else if (kind == Text.WideLittle)
                {
                    buf[n++] = (byte)c;
                    buf[n++] = (byte)(c >> 8);
                }
                else
                {
                    buf[n++] = (byte)(c >> 8);
                    buf[n++] = (byte)c;
                }
            }

            public void Write(string s)
            {
                for (int i = 0; i < s.Length; i++) Write(s[i]);
            }

            public void Raw(byte[] b, int from, int count)
            {
                Flush();
                dst.Write(b, from, count);
            }

            public void Flush()
            {
                if (n > 0) dst.Write(buf, 0, n);
                n = 0;
            }
        }
    }
}
