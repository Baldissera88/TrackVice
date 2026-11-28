namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.IO;
    using System.IO.Compression;
    using System.Text;

    // Masking of the log files that go into a log bundle (LogMask, Report.Bundle).
    public static class LogMaskTests
    {
        const string Cm = "]LOG]!><time=\"10:00:00.000+000\" date=\"11-28-2026\" component=\"AppEnforce\" context=\"\" type=\"1\" thread=\"1\" file=\"x.cpp:1\">";

        public static void Run()
        {
            BytesKeepShape();
            LineEnds();
            Utf8Kept();
            Wide();
            LongLine();
            PemBlock();
            Budget();
            TailOfFile();
            BundleMasks();
            CorpusAsLog();
            Identity();
            Growing();
        }

        // A stream that never ends, as a log that is written faster than it is read.
        sealed class Endless : Stream
        {
            public long Served;
            public override bool CanRead { get { return true; } }
            public override bool CanSeek { get { return false; } }
            public override bool CanWrite { get { return false; } }
            public override long Length { get { throw new NotSupportedException(); } }
            public override long Position { get { return Served; } set { throw new NotSupportedException(); } }
            public override void Flush() { }
            public override long Seek(long o, SeekOrigin w) { throw new NotSupportedException(); }
            public override void SetLength(long v) { throw new NotSupportedException(); }
            public override void Write(byte[] b, int o, int c) { throw new NotSupportedException(); }
            public override int Read(byte[] b, int o, int c)
            {
                for (int i = 0; i < c; i++) b[o + i] = (byte)(i % 50 == 49 ? '\n' : 'a');
                Served += c;
                return c;
            }
        }

        static void Growing()
        {
            Endless e = new Endless();
            using (MemoryStream dst = new MemoryStream())
            {
                LogMask.Copy(e, dst, LogMask.Text.Bytes, null, LogMask.Budget, 1000000);
                T.Check(e.Served <= 1000000 && dst.Length <= 1000000, "log mask: a log that keeps growing is read only as far as it was long at the start");
            }
            // Letters outside ASCII that fold to ASCII (the Kelvin sign) are seen as the patterns see them.
            string k = "Line \u00C6 \u212Aey=Abc12345678";
            string m = Secrets.Mask(k);
            T.Eq(System.Text.RegularExpressions.Regex.IsMatch(k, "key=", System.Text.RegularExpressions.RegexOptions.IgnoreCase), m != k, "log mask: the quick look and the patterns agree on folded letters: " + m);
        }

        // The agent copies a log only when the open file is the one at its path: not through a junction or a hard link.
        static void Identity()
        {
            T.Check(FileIdentity.SamePath(@"\\?\C:\Windows\CCM\Logs\smsts.log", @"C:\Windows\CCM\Logs\smsts.log"), "identity: the same path");
            T.Check(FileIdentity.SamePath(@"\\?\c:\windows\ccm\logs\SMSTS.LOG", @"C:\Windows\CCM\Logs\smsts.log"), "identity: case does not matter");
            T.Check(FileIdentity.SamePath(@"\\?\UNC\fs01\logs\a.log", @"\\fs01\logs\a.log"), "identity: a share");
            T.Check(!FileIdentity.SamePath(@"\\?\C:\Windows\System32\config\SAM", @"C:\_SMSTaskSequence\Logs\Smstslog\smsts.log"), "identity: a junction on the way leads elsewhere");
            T.Check(!FileIdentity.SamePath(null, "C:\\x"), "identity: no final path");
            string dir = Path.Combine(Path.GetTempPath(), "tv-ident-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                string ime = Path.Combine(dir, "ime");
                Directory.CreateDirectory(ime);
                File.WriteAllText(Path.Combine(ime, "a.log"), "a");
                File.WriteAllText(Path.Combine(ime, "b.log"), "b");
                Session s = new Session();
                s.Computer = "CONTOSO-PC01";
                string[][] extra = new string[][] { new string[] { ime, "*.log" } };
                string zip = Path.Combine(dir, "b.zip");
                List<string> asked = new List<string>();
                FileIdentity.Test = delegate (FileStream fs, string path) { asked.Add(Path.GetFileName(path)); return Path.GetFileName(path) != "b.log"; };
                try
                {
                    T.Eq(1, Report.Bundle(s, zip, extra, true, true), "identity: a log that is not the file at its path is left out");
                    T.Check(Entry(zip, "a.log") == "a" && Entry(zip, "b.log") == null, "identity: only the plain log is in the zip");
                    T.Eq(2, Report.Bundle(s, zip, extra, true, false), "identity: the viewer's own bundle does not ask");
                    asked.Clear();
                    using (FileStream fs = new FileStream(Path.Combine(ime, "b.log"), FileMode.Open, FileAccess.Read))
                        T.Check(!LogTrust.Smsts(fs) && asked.Count == 1, "identity: smsts.log is read only when it is the file at its path");
                }
                finally { FileIdentity.Test = null; }
                T.Check(Report.Bundle(s, zip, extra, true, true) == 2, "identity: without a hook on Linux every plain file goes in");
            }
            finally { Directory.Delete(dir, true); }
        }

        static byte[] Copy(byte[] input, LogMask.Text kind)
        {
            using (MemoryStream src = new MemoryStream(input))
            using (MemoryStream dst = new MemoryStream())
            {
                LogMask.Copy(src, dst, kind, null);
                return dst.ToArray();
            }
        }

        static string Latin(byte[] b)
        {
            StringBuilder s = new StringBuilder(b.Length);
            foreach (byte x in b) s.Append((char)x);
            return s.ToString();
        }

        static void BytesKeepShape()
        {
            string log = "<![LOG[Executing Command line: \"msiexec /i app.msi /qn DBPASSWORD=Pa55w0rd#1\" with user context" + Cm + "\r\n"
                + "<![LOG[Successfully completed the action (Install) with the exit win32 code 0" + Cm + "\r\n"
                + "<![LOG[Set a global environment variable _SMSTSReserved2-000=N@aP4ssw0rd" + Cm + "\r\n";
            byte[] input = Encoding.UTF8.GetBytes(log);
            string outp = Latin(Copy(input, LogMask.Text.Bytes));
            string[] a = log.Split('\n'), b = outp.Split('\n');
            T.Eq(a.Length, b.Length, "log mask: same number of lines");
            T.Check(outp.IndexOf("Pa55w0rd#1", StringComparison.Ordinal) < 0 && outp.IndexOf("N@aP4ssw0rd", StringComparison.Ordinal) < 0, "log mask: secrets gone: " + outp);
            T.Eq(a[1], b[1], "log mask: a line without a secret is byte for byte the same");
            for (int i = 0; i < 3; i++)
                T.Check(b[i].StartsWith("<![LOG[", StringComparison.Ordinal) && b[i].EndsWith(Cm + "\r", StringComparison.Ordinal), "log mask: CMTrace line keeps its shape: " + b[i]);
            // Nothing to hide: the same bytes.
            byte[] clean = Encoding.UTF8.GetBytes("line one\r\nline two\n\nline four");
            T.Check(Same(clean, Copy(clean, LogMask.Text.Bytes)), "log mask: a log without secrets is unchanged");
            T.Eq(0, Copy(new byte[0], LogMask.Text.Bytes).Length, "log mask: an empty log stays empty");
        }

        static void LineEnds()
        {
            string log = "password=Abc12345\nnext\r\npassword=Abc12345";
            string outp = Latin(Copy(Encoding.ASCII.GetBytes(log), LogMask.Text.Bytes));
            T.Eq("password=***\nnext\r\npassword=***", outp, "log mask: LF, CRLF and a last line without a line break are kept");
        }

        static void Utf8Kept()
        {
            // UTF-8 goes through as bytes: letters outside ASCII come out as they went in, also next to a hidden value.
            string log = "Bruger Søren Ærø: password=Æblé123x\r\nNavn: Øster Højvang\r\n";
            byte[] input = Encoding.UTF8.GetBytes(log);
            byte[] outb = Copy(input, LogMask.Text.Bytes);
            string outp = Encoding.UTF8.GetString(outb);
            T.Eq("Bruger Søren Ærø: password=***\r\nNavn: Øster Højvang\r\n", outp, "log mask: UTF-8 text is kept and masked");
        }

        static void Wide()
        {
            string log = "Start\r\nnet user localadmin N3wP@ss! /add\r\nÆndret\r\n";
            byte[] le = Concat(new byte[] { 0xFF, 0xFE }, Encoding.Unicode.GetBytes(log));
            T.Eq(LogMask.Text.WideLittle, LogMask.Detect(le, le.Length), "log mask: UTF-16 LE with BOM is found");
            string o = Encoding.Unicode.GetString(Copy(le, LogMask.Text.WideLittle));
            T.Eq("﻿Start\r\nnet user localadmin *** /add\r\nÆndret\r\n", o, "log mask: UTF-16 LE masked, BOM and letters kept");
            byte[] noBom = Encoding.Unicode.GetBytes(log);
            T.Eq(LogMask.Text.WideLittle, LogMask.Detect(noBom, noBom.Length), "log mask: UTF-16 LE without BOM is found");
            byte[] be = Concat(new byte[] { 0xFE, 0xFF }, Encoding.BigEndianUnicode.GetBytes(log));
            T.Eq(LogMask.Text.WideBig, LogMask.Detect(be, be.Length), "log mask: UTF-16 BE is found");
            string ob = Encoding.BigEndianUnicode.GetString(Copy(be, LogMask.Text.WideBig));
            T.Check(ob.IndexOf("N3wP@ss!", StringComparison.Ordinal) < 0 && ob.EndsWith("Ændret\r\n", StringComparison.Ordinal), "log mask: UTF-16 BE masked: " + ob);
            byte[] ascii = Encoding.ASCII.GetBytes(log);
            T.Eq(LogMask.Text.Bytes, LogMask.Detect(ascii, ascii.Length), "log mask: plain text is bytes");
            // An odd last byte stays.
            byte[] odd = Concat(Encoding.Unicode.GetBytes("abc\r\n"), new byte[] { 0x41 });
            byte[] oo = Copy(odd, LogMask.Text.WideLittle);
            T.Check(Same(odd, oo), "log mask: an odd last byte of UTF-16 is kept");
        }

        static void LongLine()
        {
            StringBuilder b = new StringBuilder();
            b.Append("password=");
            b.Append('x', LogMask.MaxLineChars + 10);
            b.Append("\nafter password=Abc12345\n");
            string o = Latin(Copy(Encoding.ASCII.GetBytes(b.ToString()), LogMask.Text.Bytes));
            T.Eq(Secrets.Unchecked + "\nafter password=***\n", o, "log mask: a line over the limit is replaced and the next line is masked");
        }

        static void PemBlock()
        {
            string log = "Importing key\r\n-----BEGIN PRIVATE KEY-----\r\nMIIEvQIBADANBgkqhkiG9w0BAQEFAASC\r\nBKcwggSjAgEAAoIBAQC7\r\n\r\n-----END PRIVATE KEY-----\r\nDone\r\n";
            string o = Latin(Copy(Encoding.ASCII.GetBytes(log), LogMask.Text.Bytes));
            T.Check(o.IndexOf("MIIEvQIBADAN", StringComparison.Ordinal) < 0 && o.IndexOf("BKcwggSj", StringComparison.Ordinal) < 0, "log mask: the lines of a private key are hidden: " + o);
            T.Eq(log.Split('\n').Length, o.Split('\n').Length, "log mask: a private key keeps its number of lines");
            T.Check(o.StartsWith("Importing key\r\n-----BEGIN PRIVATE KEY-----\r\n", StringComparison.Ordinal) && o.EndsWith("-----END PRIVATE KEY-----\r\nDone\r\n", StringComparison.Ordinal), "log mask: around the key is kept: " + o);
            // A BEGIN without an END stops hiding after some hundred lines.
            StringBuilder s = new StringBuilder("-----BEGIN RSA PRIVATE KEY-----\n");
            for (int i = 0; i < 500; i++) s.Append("line").Append(i).Append('\n');
            string o2 = Latin(Copy(Encoding.ASCII.GetBytes(s.ToString()), LogMask.Text.Bytes));
            T.Check(o2.IndexOf("line10\n", StringComparison.Ordinal) < 0 && o2.IndexOf("line499\n", StringComparison.Ordinal) >= 0, "log mask: a key without an end is hidden for a bounded number of lines");
        }

        static void Budget()
        {
            Stopwatch clock = Stopwatch.StartNew();
            System.Threading.Thread.Sleep(5);
            using (MemoryStream src = new MemoryStream(Encoding.ASCII.GetBytes("first password=Abc12345\nsecond password=Abc12345\nthird\n")))
            using (MemoryStream dst = new MemoryStream())
            {
                LogMask.Copy(src, dst, LogMask.Text.Bytes, clock, TimeSpan.FromMilliseconds(1));
                string o = Latin(dst.ToArray());
                T.Eq("first password=***\n" + LogMask.LeftOut + "\r\n", o, "log mask: after the time is up the rest is left out with a note");
            }
        }

        static void TailOfFile()
        {
            string dir = Path.Combine(Path.GetTempPath(), "tv-logmask-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                string f = Path.Combine(dir, "a.log");
                File.WriteAllText(f, "old password=Abc12345\nnew password=Abc12345\n", new UTF8Encoding(false));
                using (MemoryStream dst = new MemoryStream())
                {
                    LogMask.CopyFile(f, dst, 22, null);
                    T.Eq("new password=***\n", Latin(dst.ToArray()), "log mask: only the last part of a large log");
                }
                // UTF-16 is cut between characters.
                string w = Path.Combine(dir, "w.log");
                File.WriteAllBytes(w, Concat(new byte[] { 0xFF, 0xFE }, Encoding.Unicode.GetBytes("aaaa\nkey=Abc12345678\n")));
                using (MemoryStream dst = new MemoryStream())
                {
                    LogMask.CopyFile(w, dst, 33, null);
                    byte[] o = dst.ToArray();
                    T.Check(o.Length % 2 == 0, "log mask: UTF-16 tail keeps whole characters");
                    T.Eq("key=***\n", Encoding.Unicode.GetString(o), "log mask: UTF-16 tail masked");
                }
            }
            finally { Directory.Delete(dir, true); }
        }

        static void BundleMasks()
        {
            string dir = Path.Combine(Path.GetTempPath(), "tv-logmask-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                string ime = Path.Combine(dir, "ime");
                Directory.CreateDirectory(ime);
                string text = "<![LOG[[Win32App] cmd line: setup.exe /s LICENSEKEY=AAAA1-BBBB2-CCCC3 PASSWORD=Pa55w0rd#1" + Cm + "\r\n<![LOG[Done" + Cm + "\r\n";
                File.WriteAllText(Path.Combine(ime, "IntuneManagementExtension.log"), text, new UTF8Encoding(false));
                Session s = new Session();
                s.Computer = "CONTOSO-PC01";
                string[][] extra = new string[][] { new string[] { ime, "*.log" } };
                string zip = Path.Combine(dir, "b.zip");
                T.Eq(1, Report.Bundle(s, zip, extra), "bundle with masked logs: the log is in");
                string inZip = Entry(zip, "IntuneManagementExtension.log");
                T.Check(inZip != null && inZip.IndexOf("Pa55w0rd#1", StringComparison.Ordinal) < 0 && inZip.IndexOf("BBBB2", StringComparison.Ordinal) < 0, "bundle: the log in the zip is masked by default: " + inZip);
                T.Check(inZip != null && inZip.EndsWith("<![LOG[Done" + Cm + "\r\n", StringComparison.Ordinal), "bundle: lines without secrets are kept");
                T.Eq(1, Report.Bundle(s, zip, extra, false), "bundle with raw logs: the log is in");
                T.Eq(text, Entry(zip, "IntuneManagementExtension.log"), "bundle with raw logs: the log is as it is");
                // What the agent uploads goes the same way.
                byte[] made = LogBundle.Make(s, true);
                T.Check(made == null || Latin(made).IndexOf("Pa55w0rd#1", StringComparison.Ordinal) < 0, "log bundle of the agent: masked");
            }
            finally { Directory.Delete(dir, true); }
        }

        // Every line of the corpus, as the lines of one log: each secret is gone, and the log keeps its lines.
        static void CorpusAsLog()
        {
            StringBuilder b = new StringBuilder();
            foreach (string[] c in MaskCorpusTests.Corpus) b.Append("<![LOG[").Append(c[0]).Append(Cm).Append("\r\n");
            foreach (string k in MaskCorpusTests.Keep) b.Append(k).Append("\r\n");
            byte[] input = Encoding.UTF8.GetBytes(b.ToString());
            string o = Latin(Copy(input, LogMask.Text.Bytes));
            string[] lines = o.Split('\n');
            T.Eq(MaskCorpusTests.Corpus.Length + MaskCorpusTests.Keep.Length + 1, lines.Length, "corpus as a log: same lines");
            for (int i = 0; i < MaskCorpusTests.Corpus.Length; i++)
                T.Check(lines[i].IndexOf(MaskCorpusTests.Corpus[i][1], StringComparison.Ordinal) < 0, "corpus as a log: secret gone in line " + i + ": " + lines[i]);
            for (int i = 0; i < MaskCorpusTests.Keep.Length; i++)
                T.Eq(MaskCorpusTests.Keep[i] + "\r", lines[MaskCorpusTests.Corpus.Length + i], "corpus as a log: kept line");
        }

        static string Entry(string zip, string name)
        {
            using (FileStream fs = File.OpenRead(zip))
            using (ZipArchive a = new ZipArchive(fs, ZipArchiveMode.Read))
                foreach (ZipArchiveEntry e in a.Entries)
                    if (e.Name == name)
                        using (Stream st = e.Open())
                        using (StreamReader r = new StreamReader(st, new UTF8Encoding(false))) return r.ReadToEnd();
            return null;
        }

        static byte[] Concat(byte[] a, byte[] b)
        {
            byte[] r = new byte[a.Length + b.Length];
            Buffer.BlockCopy(a, 0, r, 0, a.Length);
            Buffer.BlockCopy(b, 0, r, a.Length, b.Length);
            return r;
        }

        static bool Same(byte[] a, byte[] b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }
    }
}
