namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.IO;
    using System.Text;
    using System.Text.RegularExpressions;

    public sealed class LogLine
    {
        public string Text;
        public string Raw;
        public DateTime? Utc;
        public string Component;
        // 0 information, 1 warning, 2 error.
        public int Severity;
        public string Thread;
        public string File;
        public int LineNo;
        // The time was local time without a zone, as the Intune Management Extension writes it.
        public bool LocalTime;
        // The record was cut off before its end, so it has no time or component of its own.
        public bool Cut;
    }

    // Reads the CMTrace format that ConfigMgr and the Intune Management Extension write, the older simple
    // ConfigMgr format ("text $$<component><time><thread>"), and plain lines.
    public static class CmLog
    {
        // How long one regular expression may work on one line. Log text is not trusted: a crafted line must not hold up the agent.
        public static readonly TimeSpan MatchTimeout = TimeSpan.FromSeconds(1);
        static readonly Regex RxAttrs = new Regex("time=\"(?<time>[^\"]*)\"\\s+date=\"(?<date>[^\"]*)\"\\s+component=\"(?<comp>[^\"]*)\"(?:\\s+context=\"[^\"]*\")?(?:\\s+type=\"(?<type>[^\"]*)\")?(?:\\s+thread=\"(?<thread>[^\"]*)\")?", RegexOptions.Compiled, MatchTimeout);
        // The end of a simple ConfigMgr line, from its "$$<": "$$<component><date time><thread=n>".
        static readonly Regex RxSimpleTail = new Regex(@"\G\$\$<(?<comp>[^>]*)><(?<date>\d{1,2}-\d{1,2}-\d{4}) (?<time>[^>]+)><thread=(?<thread>[^>]*)>\s*$", RegexOptions.Compiled, MatchTimeout);
        const string Open = "<![LOG[";
        const string Close = "]LOG]!>";
        // The attributes of a CMTrace record are a few hundred characters; more is not a record TrackVice reads attributes from.
        const int MaxAttrs = 4096;

        // Parses complete records from text. Returns how many characters were used: a record still being written at the end stays for the next read.
        // lineNo is the line number of the first character of text, and is moved past what was used.
        public static List<LogLine> Parse(string text, string file, ref int lineNo, bool final, TimeZoneInfo zone, out int used)
        {
            DateTime? last = null;
            return Parse(text, file, ref lineNo, final, zone, out used, ref last);
        }

        // last is the time of the record before text, from an earlier read of the same file, and is moved on. It settles
        // the local times that happen twice when the clocks go back.
        public static List<LogLine> Parse(string text, string file, ref int lineNo, bool final, TimeZoneInfo zone, out int used, ref DateTime? last)
        {
            List<LogLine> list = new List<LogLine>();
            int pos = 0;
            used = 0;
            int n = text.Length;
            while (pos < n)
            {
                int start = pos;
                // Skip blank line ends between records. The line count moves only once the record after them is used.
                int skipped = 0;
                // NUL characters are where a write was lost, as when the power went during a restart: they hold no record.
                while (start < n && (text[start] == '\r' || text[start] == '\n' || text[start] == '\0'))
                {
                    if (text[start] == '\n') skipped++;
                    start++;
                }
                if (start >= n)
                {
                    lineNo += skipped;
                    used = n;
                    break;
                }
                LogLine l;
                int next;
                if (string.CompareOrdinal(text, start, Open, 0, Open.Length) == 0)
                {
                    int close = text.IndexOf(Close, start + Open.Length, StringComparison.Ordinal);
                    // A record cut off, by a lost write or a copy taken while the log was written, is followed by the
                    // start of the next record before its own end. It ends there, so it does not swallow the next one.
                    int cut = CutAt(text, start + Open.Length, close);
                    if (cut >= 0) close = -1;
                    else if (close < 0) { if (final) close = -1; else break; }
                    int end = close < 0 ? -1 : text.IndexOf('>', close + Close.Length);
                    if (end < 0 && !final && cut < 0) break;
                    int lineEnd = cut >= 0 ? cut : end < 0 ? NextLineEnd(text, start) : end + 1;
                    string raw = text.Substring(start, lineEnd - start);
                    l = new LogLine();
                    if (close >= 0)
                    {
                        l.Text = text.Substring(start + Open.Length, close - start - Open.Length).TrimEnd();
                        Match m = Attrs(raw, close - start);
                        if (m != null && m.Success)
                        {
                            l.Component = m.Groups["comp"].Value;
                            l.Thread = m.Groups["thread"].Value;
                            int type;
                            if (int.TryParse(m.Groups["type"].Value, out type)) l.Severity = type >= 3 ? 2 : type == 2 ? 1 : 0;
                            l.Utc = Time(m.Groups["date"].Value, m.Groups["time"].Value, zone, last);
                            l.LocalTime = l.Utc.HasValue && !HasBias(m.Groups["time"].Value);
                        }
                    }
                    else
                    {
                        l.Text = raw.Substring(Open.Length).TrimEnd('\r', '\n', '\0', ' ');
                        l.Cut = true;
                    }
                    l.Raw = raw;
                    next = lineEnd;
                }
                else
                {
                    int lineEnd = NextLineEnd(text, start);
                    if (lineEnd >= n && !final && text[n - 1] != '\n') break;
                    string raw = text.Substring(start, lineEnd - start).TrimEnd('\r', '\n');
                    l = new LogLine();
                    l.Raw = raw;
                    int tail;
                    Match m = Simple(raw, out tail);
                    if (m != null)
                    {
                        l.Text = raw.Substring(0, tail).TrimEnd();
                        l.Component = m.Groups["comp"].Value;
                        l.Thread = m.Groups["thread"].Value;
                        l.Utc = Time(m.Groups["date"].Value, m.Groups["time"].Value, zone, last);
                        l.LocalTime = l.Utc.HasValue && !HasBias(m.Groups["time"].Value);
                    }
                    else l.Text = raw;
                    next = lineEnd;
                }
                lineNo += skipped;
                l.File = file;
                l.LineNo = lineNo + 1;
                for (int k = start; k < next && k < n; k++) if (text[k] == '\n') lineNo++;
                if (l.Severity == 0) l.Severity = Guess(l.Text);
                if (l.Utc.HasValue) last = l.Utc;
                list.Add(l);
                pos = next;
                used = pos;
            }
            return list;
        }

        // Where the record that starts before from was cut off: the start of another record at the start of a line, or
        // after NUL characters, before close (or anywhere when close is -1). -1 when the record is whole.
        static int CutAt(string text, int from, int close)
        {
            int limit = close < 0 ? text.Length : close;
            int at = from;
            while (at < limit)
            {
                int i = text.IndexOf(Open, at, limit - at, StringComparison.Ordinal);
                if (i < 0) return -1;
                char c = text[i - 1];
                if (c == '\n' || c == '\r' || c == '\0') return i;
                at = i + Open.Length;
            }
            return -1;
        }

        static int NextLineEnd(string text, int start)
        {
            int i = text.IndexOf('\n', start);
            return i < 0 ? text.Length : i + 1;
        }

        // The attributes after "]LOG]!>", from at most MaxAttrs characters. Null when they cannot be read in time.
        static Match Attrs(string raw, int from)
        {
            // A record cut short (no closing '>' and a line end before its "]LOG]!>") can leave nothing after from.
            if (raw == null || from < 0 || from > raw.Length) return null;
            try { return RxAttrs.Match(raw, from, Math.Min(raw.Length - from, MaxAttrs)); }
            catch (RegexMatchTimeoutException) { return null; }
        }

        // A simple ConfigMgr line: "text $$<component><date time><thread=n>". The end holds no '>' but the three that close
        // its parts, so its "$$<" lies between the fourth and the third '>' from the end. Found that way, a long line costs
        // one pass, where a pattern that tries every "$$<" can take minutes. tail is where the "$$<" starts.
        static Match Simple(string raw, out int tail)
        {
            tail = -1;
            int third = -1, fourth = -1, seen = 0;
            for (int i = raw.Length - 1; i >= 0; i--)
            {
                if (raw[i] != '>') continue;
                seen++;
                if (seen == 3) third = i;
                else if (seen == 4) { fourth = i; break; }
            }
            if (third < 0) return null;
            int from = fourth + 1;
            int at = raw.IndexOf("$$<", from, third - from, StringComparison.Ordinal);
            if (at < 0) return null;
            Match m;
            try { m = RxSimpleTail.Match(raw, at); }
            catch (RegexMatchTimeoutException) { return null; }
            if (!m.Success) return null;
            tail = at;
            return m;
        }

        static int Guess(string text)
        {
            return 0;
        }

        static readonly string[] Dates = { "MM-dd-yyyy", "M-d-yyyy", "MM-d-yyyy", "M-dd-yyyy" };

        // CMTrace time is local time with the bias in minutes, UTC = local + bias: "10:02:03.123-060".
        // The IME writes local time with seven decimals and no bias.
        public static bool HasBias(string time)
        {
            string t = (time ?? "").Trim();
            int sign = Math.Max(t.LastIndexOf('+'), t.LastIndexOf('-'));
            int bias;
            return sign > 0 && int.TryParse(t.Substring(sign), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out bias);
        }

        public static DateTime? Time(string date, string time, TimeZoneInfo zone)
        {
            return Time(date, time, zone, null);
        }

        // after: the time of the record before, when known, for a local time that happens twice when the clocks go back.
        public static DateTime? Time(string date, string time, TimeZoneInfo zone, DateTime? after)
        {
            if (string.IsNullOrEmpty(date) || string.IsNullOrEmpty(time)) return null;
            int bias = 0;
            bool hasBias = false;
            string t = time.Trim();
            int sign = Math.Max(t.LastIndexOf('+'), t.LastIndexOf('-'));
            if (sign > 0)
            {
                hasBias = int.TryParse(t.Substring(sign), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out bias);
                t = t.Substring(0, sign);
            }
            DateTime d;
            if (!DateTime.TryParseExact(date.Trim(), Dates, CultureInfo.InvariantCulture, DateTimeStyles.None, out d)) return null;
            string[] hms = t.Split(':');
            if (hms.Length < 3) return null;
            int h, mi;
            double sec;
            if (!int.TryParse(hms[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out h)) return null;
            if (!int.TryParse(hms[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out mi)) return null;
            if (!double.TryParse(hms[2], NumberStyles.Float, CultureInfo.InvariantCulture, out sec)) return null;
            // Out of range parts are not a time: added to the date they would throw and stop the reading of the whole log.
            if (h < 0 || h > 24 || mi < 0 || mi > 59 || !(sec >= 0 && sec < 61) || (hasBias && (bias < -24 * 60 || bias > 24 * 60))) return null;
            DateTime local;
            try
            {
                local = new DateTime(d.Year, d.Month, d.Day, 0, 0, 0, DateTimeKind.Unspecified).AddHours(h).AddMinutes(mi).AddTicks((long)Math.Round(sec * TimeSpan.TicksPerSecond));
                if (hasBias) return DateTime.SpecifyKind(local.AddMinutes(bias), DateTimeKind.Utc);
            }
            catch (ArgumentOutOfRangeException) { return null; }
            return LocalToUtc(local, zone ?? TimeZoneInfo.Local, after);
        }

        // Records after one another more than this much back in time are not taken as written in the order of the log.
        static readonly TimeSpan Backwards = TimeSpan.FromMinutes(30);

        // Local time without a zone, as UTC. A time in the hour the clocks skip when they go forward cannot come from a
        // clock in this zone, so it gets the offset from before the change, as a clock not yet moved would have. A time in
        // the hour that happens twice when they go back is the first time round while the log goes on forward, and the
        // second time round once it would go back in time.
        public static DateTime? LocalToUtc(DateTime local, TimeZoneInfo zone, DateTime? after)
        {
            try
            {
                if (zone.IsInvalidTime(local))
                {
                    TimeSpan before = zone.GetUtcOffset(DateTime.SpecifyKind(local.AddHours(-3), DateTimeKind.Unspecified));
                    return DateTime.SpecifyKind(local - before, DateTimeKind.Utc);
                }
                if (after.HasValue && zone.IsAmbiguousTime(local))
                {
                    TimeSpan[] offsets = zone.GetAmbiguousTimeOffsets(local);
                    if (offsets.Length >= 2)
                    {
                        TimeSpan hi = offsets[0] > offsets[1] ? offsets[0] : offsets[1];
                        TimeSpan lo = offsets[0] > offsets[1] ? offsets[1] : offsets[0];
                        DateTime first = DateTime.SpecifyKind(local - hi, DateTimeKind.Utc);
                        DateTime second = DateTime.SpecifyKind(local - lo, DateTimeKind.Utc);
                        return first >= after.Value - Backwards ? first : second;
                    }
                }
                return TimeZoneInfo.ConvertTimeToUtc(local, zone);
            }
            catch (ArgumentException) { return DateTime.SpecifyKind(local, DateTimeKind.Utc); }
        }

        // Where a copy of a log comes in its history: a copy with the rollover date in its name by that date, then the
        // copy ending in .lo_, then the log itself. Logs copied off a device, as from a zip of collected logs, often all
        // have the same write time, so the write time only decides between copies the name does not tell apart.
        public static int RollOrder(System.IO.FileInfo a, System.IO.FileInfo b)
        {
            int c = RollRank(a.Name).CompareTo(RollRank(b.Name));
            if (c == 0) c = string.CompareOrdinal(RollStamp(a.Name), RollStamp(b.Name));
            if (c == 0) c = a.LastWriteTimeUtc.CompareTo(b.LastWriteTimeUtc);
            if (c == 0) c = string.CompareOrdinal(a.Name, b.Name);
            return c;
        }

        static int RollRank(string name)
        {
            if (RollStamp(name).Length > 0) return 0;
            return name.EndsWith(".lo_", StringComparison.OrdinalIgnoreCase) ? 1 : 2;
        }

        static string RollStamp(string name)
        {
            Match m = Regex.Match(name ?? "", @"-(?<d>\d{8})(?:-(?<t>\d{6}))?\.[^.]+$");
            return m.Success ? m.Groups["d"].Value + (m.Groups["t"].Success ? m.Groups["t"].Value : "000000") : "";
        }

        // Puts the copies of each log in RollOrder and leaves every other file where it is.
        public static void SortRolled(List<System.IO.FileInfo> files)
        {
            Dictionary<string, List<int>> at = new Dictionary<string, List<int>>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < files.Count; i++)
            {
                string bn = System.IO.Path.Combine(files[i].DirectoryName ?? "", BaseName(files[i].Name));
                List<int> l;
                if (!at.TryGetValue(bn, out l)) at[bn] = l = new List<int>();
                l.Add(i);
            }
            foreach (List<int> l in at.Values)
            {
                if (l.Count < 2) continue;
                List<System.IO.FileInfo> mine = new List<System.IO.FileInfo>();
                foreach (int i in l) mine.Add(files[i]);
                mine.Sort(RollOrder);
                for (int k = 0; k < l.Count; k++) files[l[k]] = mine[k];
            }
        }

        // The name a log file goes by, without the rollover date: AppEnforce-20261111-101010.log and AppEnforce.lo_ are AppEnforce.
        public static string BaseName(string path)
        {
            string n = path ?? "";
            int slash = Math.Max(n.LastIndexOf('\\'), n.LastIndexOf('/'));
            if (slash >= 0) n = n.Substring(slash + 1);
            int dot = n.LastIndexOf('.');
            if (dot > 0) n = n.Substring(0, dot);
            Match m = Regex.Match(n, @"^(?<b>.+?)-\d{8}-\d{6}$");
            if (m.Success) n = m.Groups["b"].Value;
            m = Regex.Match(n, @"^(?<b>.+?)-\d{8}$");
            if (m.Success) n = m.Groups["b"].Value;
            return n;
        }
    }

    // Follows one log file: remembers how far it has read and returns only new records. A file that got shorter
    // was rolled over, so it is read again from the start.
    public sealed class LogTail
    {
        public readonly string Path;
        long offset;
        int lineNo;
        string pending = "";
        Encoding encoding;
        DateTime lastWrite;
        // The first bytes of the file, to see that it was rolled over: the log renamed to a copy and a new one started
        // under its name, which can be longer than the old one by the next read.
        byte[] head;
        // The time of the last record read, for the local times that happen twice when the clocks go back.
        DateTime? lastUtc;
        const int HeadBytes = 128;
        public long MaxRead = 16L * 1024 * 1024;
        public TimeZoneInfo Zone;
        public string Note;
        // When set, the open file is read only when this accepts it, such as LogTrust.AdminOwned for a log in a folder
        // that a standard user can write. Checked on the open handle, so the file cannot be swapped between check and read.
        public Func<FileStream, bool> Trusted;

        public LogTail(string path)
        {
            Path = path;
        }

        public bool Exists
        {
            get
            {
                try { return File.Exists(Path); }
                catch (Exception) { return false; }
            }
        }

        public List<LogLine> Read()
        {
            List<LogLine> result = new List<LogLine>();
            FileInfo fi;
            try
            {
                fi = new FileInfo(Path);
                if (!fi.Exists) return result;
            }
            catch (Exception) { return result; }
            long len = fi.Length;
            if (len < offset || (len == offset && fi.LastWriteTimeUtc > lastWrite && offset > 0 && len < 16)) Restart(result);
            bool touched = fi.LastWriteTimeUtc != lastWrite;
            lastWrite = fi.LastWriteTimeUtc;
            // Nothing new and not written since the last read: the file is not opened.
            if (len == offset && (!touched || head == null)) return result;
            byte[] buf;
            try
            {
                using (FileStream fs = new FileStream(Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    if (Trusted != null && !Trusted(fs))
                    {
                        Note = Path + " was not read: it is not owned by SYSTEM or the administrators, so anyone could have written it.";
                        return result;
                    }
                    len = fs.Length;
                    if (!SameHead(fs, len))
                    {
                        Restart(result);
                        SameHead(fs, len);
                    }
                    if (len == offset) return result;
                    if (offset == 0 && len > MaxRead)
                    {
                        // A very large file: read its end only.
                        offset = len - MaxRead;
                        Note = System.IO.Path.GetFileName(Path) + " is larger than " + (MaxRead / 1024 / 1024) + " MB, so only its end was read.";
                        lineNo = -1;
                    }
                    long want = Math.Min(len - offset, MaxRead);
                    fs.Seek(offset, SeekOrigin.Begin);
                    buf = new byte[want];
                    int got = 0;
                    while (got < want)
                    {
                        int r = fs.Read(buf, got, (int)(want - got));
                        if (r <= 0) break;
                        got += r;
                    }
                    if (got < want) Array.Resize(ref buf, got);
                }
            }
            catch (IOException) { return result; }
            catch (UnauthorizedAccessException)
            {
                Note = "Access denied to " + Path + ". Run TrackVice as administrator.";
                return result;
            }
            int skip = 0;
            if (encoding == null) encoding = Detect(buf, out skip);
            // Keep whole characters: for UTF-16 an even number of bytes, for UTF-8 up to the last complete sequence.
            int usable = buf.Length;
            if (encoding is UnicodeEncoding) usable -= (usable - skip) % 2;
            else usable = Utf8Whole(buf, skip, usable);
            string text = pending + encoding.GetString(buf, skip, usable - skip);
            offset += usable;
            if (lineNo < 0)
            {
                // Started in the middle of a big file: drop the partial first line.
                int nl = text.IndexOf('\n');
                text = nl >= 0 ? text.Substring(nl + 1) : "";
                lineNo = 0;
            }
            int used;
            int ln = lineNo;
            result.AddRange(CmLog.Parse(text, Path, ref ln, false, Zone, out used, ref lastUtc));
            lineNo = ln;
            pending = text.Substring(used);
            if (pending.Length > 4 * 1024 * 1024) pending = "";
            return result;
        }

        // Keeps the first bytes of the file, or compares them with those kept. False when they differ: the file at the
        // path is another one now.
        bool SameHead(FileStream fs, long len)
        {
            int want = (int)Math.Min(HeadBytes, len);
            byte[] now = new byte[want];
            fs.Seek(0, SeekOrigin.Begin);
            int got = 0;
            while (got < want)
            {
                int r = fs.Read(now, got, want - got);
                if (r <= 0) break;
                got += r;
            }
            if (got < want) Array.Resize(ref now, got);
            if (head == null || offset == 0)
            {
                head = now;
                return true;
            }
            int n = Math.Min(head.Length, now.Length);
            if (now.Length < head.Length && len >= head.Length) return false;
            for (int i = 0; i < n; i++) if (head[i] != now[i]) return false;
            if (now.Length > head.Length) head = now;
            return true;
        }

        // The file was rolled over. What was written to the old file after the last read is read from the copy it was
        // renamed to, when that copy is in the same folder, and the new file is then read from its start.
        void Restart(List<LogLine> result)
        {
            if (offset > 0 && head != null && encoding != null)
            {
                string copy = RolledCopy();
                string text = pending;
                if (copy != null)
                {
                    try
                    {
                        using (FileStream fs = new FileStream(copy, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                        {
                            if (Trusted == null || Trusted(fs))
                            {
                                long want = Math.Min(fs.Length - offset, MaxRead);
                                if (want > 0)
                                {
                                    byte[] buf = new byte[want];
                                    fs.Seek(offset, SeekOrigin.Begin);
                                    int got = 0;
                                    while (got < want)
                                    {
                                        int r = fs.Read(buf, got, (int)(want - got));
                                        if (r <= 0) break;
                                        got += r;
                                    }
                                    text += encoding.GetString(buf, 0, got);
                                }
                            }
                        }
                    }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                }
                if (text.Length > 0)
                {
                    int used, ln = lineNo;
                    result.AddRange(CmLog.Parse(text, copy ?? Path, ref ln, true, Zone, out used, ref lastUtc));
                }
            }
            offset = 0;
            lineNo = 0;
            pending = "";
            encoding = null;
            head = null;
        }

        // The copy in the same folder, with the same base name, that starts as the file did and is at least as long as
        // what was read of it. The newest such copy.
        string RolledCopy()
        {
            try
            {
                string dir = System.IO.Path.GetDirectoryName(Path);
                string bn = CmLog.BaseName(Path);
                if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return null;
                FileInfo best = null;
                foreach (FileInfo f in new DirectoryInfo(dir).GetFiles(bn + "*"))
                {
                    if (string.Equals(f.FullName, System.IO.Path.GetFullPath(Path), StringComparison.OrdinalIgnoreCase)) continue;
                    if (!string.Equals(CmLog.BaseName(f.FullName), bn, StringComparison.OrdinalIgnoreCase)) continue;
                    if (f.Length < offset || f.Length < head.Length) continue;
                    if (best != null && f.LastWriteTimeUtc <= best.LastWriteTimeUtc) continue;
                    if (StartsWith(f.FullName, head)) best = f;
                }
                return best == null ? null : best.FullName;
            }
            catch (Exception) { return null; }
        }

        static bool StartsWith(string path, byte[] start)
        {
            try
            {
                using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    byte[] b = new byte[start.Length];
                    int got = 0;
                    while (got < b.Length)
                    {
                        int r = fs.Read(b, got, b.Length - got);
                        if (r <= 0) break;
                        got += r;
                    }
                    if (got < b.Length) return false;
                    for (int i = 0; i < b.Length; i++) if (b[i] != start[i]) return false;
                    return true;
                }
            }
            catch (Exception) { return false; }
        }

        static int Utf8Whole(byte[] b, int start, int end)
        {
            int i = end - 1, back = 0;
            while (i >= start && back < 4 && (b[i] & 0xC0) == 0x80) { i--; back++; }
            if (i < start) return end;
            byte lead = b[i];
            int need = lead >= 0xF0 ? 4 : lead >= 0xE0 ? 3 : lead >= 0xC0 ? 2 : 1;
            return end - i >= need ? end : i;
        }

        static Encoding Detect(byte[] b, out int skip)
        {
            skip = 0;
            if (b.Length >= 2 && b[0] == 0xFF && b[1] == 0xFE) { skip = 2; return new UnicodeEncoding(false, false); }
            if (b.Length >= 3 && b[0] == 0xEF && b[1] == 0xBB && b[2] == 0xBF) { skip = 3; return new UTF8Encoding(false); }
            // UTF-16 without a BOM: every second byte zero in the first characters.
            if (b.Length >= 8 && b[1] == 0 && b[3] == 0 && b[5] == 0 && b[0] != 0) return new UnicodeEncoding(false, false);
            return new UTF8Encoding(false);
        }

        // Reads a whole file once, for a folder of logs.
        public static List<LogLine> ReadAll(string path, TimeZoneInfo zone)
        {
            return ReadAll(path, zone, null);
        }

        public static List<LogLine> ReadAll(string path, TimeZoneInfo zone, Func<FileStream, bool> trusted)
        {
            string note;
            return ReadAll(path, zone, trusted, out note);
        }

        // A file over this size is read from its end: the newest lines.
        public const long MaxWhole = 64L * 1024 * 1024;

        // note: null, or what a person must know about the read: the file was not trusted, or it is larger than
        // MaxWhole, so only its end was read. The note then says where the lines that were read start.
        public static List<LogLine> ReadAll(string path, TimeZoneInfo zone, Func<FileStream, bool> trusted, out string note)
        {
            List<LogLine> all = ReadWhole(path, zone, trusted, MaxWhole, out note);
            return all;
        }

        public static List<LogLine> ReadWhole(string path, TimeZoneInfo zone, Func<FileStream, bool> trusted, long maxRead, out string note)
        {
            LogTail t = new LogTail(path);
            t.Zone = zone;
            t.Trusted = trusted;
            t.MaxRead = maxRead;
            long size = 0;
            try { size = new FileInfo(path).Length; } catch (Exception) { }
            List<LogLine> l = t.Read();
            if (t.pending.Length > 0)
            {
                int used, ln = t.lineNo;
                l.AddRange(CmLog.Parse(t.pending, path, ref ln, true, zone, out used, ref t.lastUtc));
            }
            note = t.Note;
            if (note != null && size > maxRead) note = CutNote(System.IO.Path.GetFileName(path), size, maxRead, l);
            return l;
        }

        // "smsts.log is 200 MB. Only its last 64 MB were read, from 2026-12-28 09:14 UTC on: what the log says before
        // that is not shown, so the first steps, the start time and the counts may be missing."
        public static string CutNote(string name, long size, long read, List<LogLine> lines)
        {
            DateTime? first = null;
            if (lines != null)
                foreach (LogLine x in lines)
                    if (x != null && x.Utc.HasValue) { first = x.Utc; break; }
            return name + " is " + Mb(size) + " MB. Only its last " + Mb(read) + " MB were read"
                + (first.HasValue ? ", from " + first.Value.ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture) + " UTC on" : "")
                + ": what the log says before that is not shown, so the first steps, the start time and the counts may be missing.";
        }

        static string Mb(long bytes)
        {
            long mb = bytes / (1024 * 1024);
            return (mb < 1 ? 1 : mb).ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
    }

    // Who may have written a log. A standard user can create C:\_SMSTaskSequence and C:\Windows\Temp\SMSTSLog, so an
    // smsts.log there is believed only when SYSTEM, the administrators or TrustedInstaller own it, as the task sequence's own does.
    public static class LogTrust
    {
        const string TrustedInstaller = "S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464";

        public static bool IsAdminSid(string sid)
        {
            return sid == "S-1-5-18" || sid == "S-1-5-32-544" || sid == TrustedInstaller;
        }

        // The task sequence's own smsts.log: owned by SYSTEM or the administrators, and the file at the path itself, not one a
        // junction or hard link of a user leads to.
        public static bool Smsts(FileStream fs)
        {
            return AdminOwned(fs) && FileIdentity.IsPlain(fs, fs.Name);
        }

        public static bool AdminOwned(FileStream fs)
        {
            // Other systems have no Windows owners; there is no SYSTEM agent to protect there.
            if (Environment.OSVersion.Platform != PlatformID.Win32NT) return true;
            try
            {
                System.Security.AccessControl.FileSecurity sec = fs.GetAccessControl();
                System.Security.Principal.SecurityIdentifier owner = sec.GetOwner(typeof(System.Security.Principal.SecurityIdentifier)) as System.Security.Principal.SecurityIdentifier;
                if (owner != null) return IsAdminSid(owner.Value);
            }
            catch (Exception) { }
            // A file system without owners: only Windows PE, where nobody else is signed in, is trusted then.
            return InWinPe();
        }

        static bool InWinPe()
        {
            try
            {
                using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\MiniNT")) return k != null;
            }
            catch (Exception) { return false; }
        }
    }
}
