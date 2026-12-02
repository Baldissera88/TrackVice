namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Text;

    // The names of apps and scripts in the Intune Management Extension logs, followed the way LogTail follows a log:
    // a file that did not change is not read again, and a log that grew is read from the end of its last whole record.
    // Gives what ImeLogParser.NamesFromFolder gives (IDs without braces, in lower case; later files and later lines win),
    // without reading the last 20 MB of every log again each time.
    public sealed class ImeNames
    {
        static readonly string[] Prefixes = { "IntuneManagementExtension", "AppWorkload", "AppActionProcessor" };
        // As ImeLog.ReadNames: the end of a log, at most this much, on the first read and when a log grew by more.
        public const long MaxRead = ImeLog.DefaultMaxBytes;
        // Names kept per log, as ImeLog keeps per read.
        public const int MaxNames = 100000;
        // A record that never ends (no "]LOG]!>") is read as it is once this much is waiting, so the wait stays bounded.
        public const long MaxPending = 4L * 1024 * 1024;
        static readonly byte[] RecordEnd = Encoding.ASCII.GetBytes("]LOG]!>");

        sealed class FileState
        {
            public long Offset, Length;
            public DateTime Write;
            // The first bytes of the file: a log that was rolled over and started again under its name begins otherwise.
            public byte[] Head;
            public bool Whole;
            public readonly Dictionary<string, string> Names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }

        readonly string folder;
        readonly Dictionary<string, FileState> files = new Dictionary<string, FileState>(StringComparer.OrdinalIgnoreCase);
        // How many bytes the reads took from disk, for tests and the bench.
        public long BytesRead;

        public ImeNames(string folder)
        {
            this.folder = folder;
        }

        public Dictionary<string, string> Read()
        {
            Dictionary<string, string> all = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) return all;
                List<FileInfo> list = new List<FileInfo>();
                foreach (string pre in Prefixes)
                    foreach (FileInfo f in new DirectoryInfo(folder).GetFiles(pre + "*.log")) list.Add(f);
                list.Sort(delegate (FileInfo a, FileInfo b) { return a.LastWriteTimeUtc.CompareTo(b.LastWriteTimeUtc); });
                HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (FileInfo f in list)
                {
                    if (!seen.Add(f.FullName)) continue;
                    FileState st = Follow(f);
                    if (st == null) continue;
                    foreach (KeyValuePair<string, string> kv in st.Names) all[kv.Key.Trim('{', '}').ToLowerInvariant()] = kv.Value;
                }
                List<string> gone = new List<string>();
                foreach (string k in files.Keys) if (!seen.Contains(k)) gone.Add(k);
                foreach (string k in gone) files.Remove(k);
            }
            catch (Exception) { }
            return all;
        }

        FileState Follow(FileInfo f)
        {
            FileState st;
            if (files.TryGetValue(f.FullName, out st))
            {
                if (st.Length == f.Length && st.Write == f.LastWriteTimeUtc) return st;
                // Shorter, or another file under the name: a log that was rolled over starts again.
                byte[] head = Head(f.FullName);
                if (f.Length < st.Offset || !SameStart(st.Head, head)) st = null;
                else st.Head = head;
            }
            if (st == null)
            {
                st = new FileState();
                st.Head = Head(f.FullName);
                files[f.FullName] = st;
            }
            try { ReadNew(f, st); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            st.Length = f.Length;
            st.Write = f.LastWriteTimeUtc;
            return st;
        }

        public const int HeadBytes = 256;

        static byte[] Head(string path)
        {
            try
            {
                using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    byte[] b = new byte[HeadBytes];
                    int n = 0, r;
                    while (n < b.Length && (r = fs.Read(b, n, b.Length - n)) > 0) n += r;
                    if (n < b.Length) Array.Resize(ref b, n);
                    return b;
                }
            }
            catch (Exception) { return null; }
        }

        // The same file: the shorter start is the start of the longer one.
        public static bool SameStart(byte[] a, byte[] b)
        {
            if (a == null || b == null) return false;
            int n = Math.Min(a.Length, b.Length);
            for (int i = 0; i < n; i++) if (a[i] != b[i]) return false;
            return true;
        }

        void ReadNew(FileInfo f, FileState st)
        {
            if (st.Whole)
            {
                // Not UTF-8: read again as a whole, as ImeLog does.
                st.Names.Clear();
                Add(st, ImeLog.ReadNames(f.FullName, MaxRead));
                return;
            }
            using (FileStream fs = new FileStream(f.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                long len = fs.Length;
                if (len < st.Offset) { st.Offset = 0; st.Names.Clear(); }
                bool first = st.Offset == 0;
                if (first)
                {
                    byte[] head = new byte[3];
                    int hn = fs.Read(head, 0, 3);
                    if (hn >= 2 && (head[0] == 0xFF && head[1] == 0xFE || head[0] == 0xFE && head[1] == 0xFF))
                    {
                        st.Whole = true;
                        Add(st, ImeLog.ReadNames(f.FullName, MaxRead));
                        return;
                    }
                    if (hn >= 3 && head[0] == 0xEF && head[1] == 0xBB && head[2] == 0xBF) st.Offset = 3;
                }
                long start = st.Offset;
                bool cut = false;
                if (len - start > MaxRead)
                {
                    // Only the end, as on the first read: the start of the first line is dropped.
                    start = len - MaxRead;
                    cut = true;
                }
                if (start >= len) return;
                byte[] buf = new byte[len - start];
                fs.Seek(start, SeekOrigin.Begin);
                int got = 0;
                while (got < buf.Length)
                {
                    int r = fs.Read(buf, got, buf.Length - got);
                    if (r <= 0) break;
                    got += r;
                }
                BytesRead += got;
                int from = 0;
                if (cut)
                {
                    int nl = Array.IndexOf(buf, (byte)'\n', 0, got);
                    from = nl < 0 ? got : nl + 1;
                }
                // Up to the end of the last whole record; the rest is read with what comes after it.
                int end = WholeRecords(buf, from, got);
                if (end <= from && got - from < MaxPending)
                {
                    st.Offset = start + from;
                    return;
                }
                if (end <= from) end = got;
                Add(st, ImeLog.ParseNames(new UTF8Encoding(false, false).GetString(buf, from, end - from)));
                st.Offset = start + end;
            }
        }

        // The index just after the newline that follows the last "]LOG]!>" in buf[from, to), or from when there is none.
        public static int WholeRecords(byte[] buf, int from, int to)
        {
            for (int i = to - RecordEnd.Length; i >= from; i--)
            {
                if (buf[i] != RecordEnd[0]) continue;
                bool match = true;
                for (int k = 1; k < RecordEnd.Length && match; k++) match = buf[i + k] == RecordEnd[k];
                if (!match) continue;
                int nl = Array.IndexOf(buf, (byte)'\n', i + RecordEnd.Length, to - i - RecordEnd.Length);
                if (nl >= 0) return nl + 1;
                // The last record is still being written: end at the record before it.
                to = i;
            }
            return from;
        }

        static void Add(FileState st, Dictionary<string, string> found)
        {
            foreach (KeyValuePair<string, string> kv in found)
                if (st.Names.Count < MaxNames || st.Names.ContainsKey(kv.Key)) st.Names[kv.Key] = kv.Value;
        }
    }
}
