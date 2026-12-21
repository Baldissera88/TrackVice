namespace TrackVice
{
    using System;
    using System.Globalization;
    using System.IO;
    using System.Text;

    // The small files TrackVice keeps for this Windows user under %LOCALAPPDATA%\TrackVice: history.json, recent.txt,
    // notes.txt, the names and the references. They are written so that a crash, a full disk or a second TrackVice
    // never leaves half a file, and a file that cannot be read any more is kept aside instead of being overwritten.
    public static class LocalFiles
    {
        public const string BrokenSuffix = ".broken";

        // Writes the text to a new file next to path, makes sure it is on the disk, and then puts it in the place of path
        // in one step (File.Replace on Windows). A reader sees the old file or the new one, never part of one. Throws
        // when it could not be written; the old file is then as it was.
        public static void Write(string path, string text, Encoding encoding)
        {
            byte[] pre = encoding.GetPreamble(), body = encoding.GetBytes(text ?? "");
            Write(path, delegate (Stream s)
            {
                s.Write(pre, 0, pre.Length);
                s.Write(body, 0, body.Length);
            });
        }

        // The same for bytes.
        public static void Write(string path, byte[] bytes)
        {
            Write(path, delegate (Stream s) { s.Write(bytes, 0, bytes.Length); });
        }

        static void Write(string path, Action<Stream> fill)
        {
            Put(path, path + ".tmp", true, fill);
        }

        // A file the user chose, such as a session or a report: when the disk is full or the share goes away while it is
        // written, the file that was there before stays as it was and the half one goes.
        public static void Export(string path, Action<Stream> fill)
        {
            Put(path, path + ".trackvice.tmp", false, fill);
        }

        public static void Export(string path, string text, Encoding encoding)
        {
            byte[] pre = encoding.GetPreamble(), body = encoding.GetBytes(text ?? "");
            Export(path, delegate (Stream s)
            {
                s.Write(pre, 0, pre.Length);
                s.Write(body, 0, body.Length);
            });
        }

        public static void Export(string path, byte[] bytes)
        {
            Export(path, delegate (Stream s) { s.Write(bytes, 0, bytes.Length); });
        }

        // keep: a new file that could not get its name stays as tmp when there is no other one, and Read finds it.
        static void Put(string path, string tmp, bool keep, Action<Stream> fill)
        {
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            bool made = false, had = !Missing(path);
            try
            {
                using (FileStream fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None, 65536))
                {
                    made = true;
                    fill(fs);
                    fs.Flush(true);
                }
                if (!File.Exists(path)) File.Move(tmp, path);
                else
                {
                    try { File.Replace(tmp, path, null); }
                    catch (PlatformNotSupportedException) { Swap(tmp, path); }
                    // A file system without a replace in one step, such as some network shares.
                    catch (IOException) { Swap(tmp, path); }
                }
            }
            catch (Exception)
            {
                // The new text is only taken away while the old file is there: else it is the last copy.
                if (made && (File.Exists(path) || (!had && !keep))) { try { File.Delete(tmp); } catch (Exception) { } }
                throw;
            }
        }

        // The old file is moved aside first and only deleted once the new one is in its place. Deleting it first loses it
        // when another program still holds it open: Windows then keeps the name taken, and the new file cannot get it.
        internal static void Swap(string tmp, string path)
        {
            if (!File.Exists(path)) { File.Move(tmp, path); return; }
            string old = path + ".trackvice.old";
            File.Delete(old);
            File.Move(path, old);
            try { File.Move(tmp, path); }
            catch (Exception)
            {
                try { File.Move(old, path); } catch (Exception) { }
                throw;
            }
            try { File.Delete(old); } catch (Exception) { }
        }

        // True only when Windows says there is no such file. File.Exists also says false when it may not look.
        public static bool Missing(string path)
        {
            try { File.GetAttributes(path); return false; }
            catch (FileNotFoundException) { return true; }
            catch (DirectoryNotFoundException) { return true; }
        }

        // Read, which also says why there is no text: no file, one that could not be read now (tried a few times, for a
        // virus scan or a backup that holds it for a moment), or one larger than maxBytes (0: no limit). Never throws.
        public static KeptRead TryRead(string path, long maxBytes, Func<string, bool> valid, int tries, out string text)
        {
            text = null;
            for (int i = 0; ; i++)
            {
                try
                {
                    if (maxBytes > 0 && !Missing(path) && new FileInfo(path).Length > maxBytes) return KeptRead.Unusable;
                    text = Read(path, maxBytes > 0 ? maxBytes : long.MaxValue, valid);
                    if (text != null) return KeptRead.Read;
                    if (Missing(path)) return KeptRead.Missing;
                }
                catch (Exception) { }
                if (i + 1 >= tries) return KeptRead.Failed;
                System.Threading.Thread.Sleep(50);
            }
        }

        // The text of path, or null when there is none. When path is missing but a complete new file was left next to it
        // by a TrackVice that stopped between writing and renaming it (2.1.1 and earlier deleted first), that one is
        // taken, once valid says it is whole.
        public static string Read(string path, long maxBytes, Func<string, bool> valid)
        {
            if (!Missing(path)) return new FileInfo(path).Length > maxBytes ? null : File.ReadAllText(path, Encoding.UTF8);
            string tmp = path + ".tmp";
            if (!File.Exists(tmp) || new FileInfo(tmp).Length > maxBytes) return null;
            string text = File.ReadAllText(tmp, Encoding.UTF8);
            if (valid == null || !valid(text)) return null;
            try { File.Move(tmp, path); } catch (Exception) { }
            return text;
        }

        // Moves a file that could not be read to path.broken-<time>, so the next save starts a new one and the old one is
        // still there for a look by hand. Returns where it went, or null.
        public static string SetAside(string path, DateTime nowUtc)
        {
            try
            {
                if (!File.Exists(path)) return null;
                string to = path + BrokenSuffix + "-" + nowUtc.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture);
                // Two in one second.
                string first = to;
                for (int i = 2; File.Exists(to); i++)
                {
                    if (i > 9) return null;
                    to = first + "-" + i.ToString(CultureInfo.InvariantCulture);
                }
                File.Move(path, to);
                return to;
            }
            catch (Exception) { return null; }
        }
    }
}
