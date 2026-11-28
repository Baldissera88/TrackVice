namespace TrackVice.Tests
{
    using System;
    using System.IO;
    using System.Text;

    // Hostile input for the code of branch n1: a log file copied into a bundle with its secrets hidden.
    public static partial class FuzzTests
    {
        static void NewN1()
        {
            string log = "<![LOG[Installing with password=Secret123 and token: abc]LOG]!><time=\"08:00:00.000+000\" date=\"11-28-2026\" component=\"AppEnforce\" context=\"\" type=\"1\" thread=\"1\" file=\"\">\r\n"
                + "cmd /c net user admin " + Fuzz.Mark + "SECRETPASSWORD /add\r\n{\"password\": \"" + Fuzz.Mark + "SECRETX\"}\n-----BEGIN PRIVATE KEY-----\nMIIabc\n-----END PRIVATE KEY-----\nplain line\n";
            byte[][] seeds = { Encoding.UTF8.GetBytes(log), Encoding.Unicode.GetPreamble(), Encoding.ASCII.GetBytes("x") };
            byte[] wide = new byte[2 + Encoding.Unicode.GetByteCount(log)];
            wide[0] = 0xFF; wide[1] = 0xFE;
            Encoding.Unicode.GetBytes(log, 0, log.Length, wide, 2);
            seeds[1] = wide;
            Fuzz.Run("log mask", 1500, null, delegate (FuzzRng r, int i)
            {
                int pick = r.Int(seeds.Length);
                byte[] src = r.Chance(80) ? Fuzz.Mutate(r, seeds[pick]) : Encoding.UTF8.GetBytes(Fuzz.NastyText(r) ?? "");
                bool cut = r.Chance(20);
                bool bytes = pick != 1 && LogMask.Detect(src, Math.Min(src.Length, 512)) == LogMask.Text.Bytes;
                using (MemoryStream a = new MemoryStream(src))
                using (MemoryStream b = new MemoryStream())
                {
                    LogMask.CopyOpen(a, b, cut ? 64 : 0, System.Diagnostics.Stopwatch.StartNew());
                    byte[] got = b.ToArray();
                    if (got.Length > src.Length * 2 + 4096) return "a copy of " + got.Length + " bytes from " + src.Length;
                    // Line breaks stay where they were: a viewer still reads the copy line by line.
                    int lf = 0, lf2 = 0;
                    foreach (byte x in src) if (x == 10) lf++;
                    foreach (byte x in got) if (x == 10) lf2++;
                    if (!cut && bytes && lf2 != lf) return lf + " line breaks became " + lf2;
                    // The unmutated seed: no marked secret survives.
                    if (Same(src, seeds[0]))
                    {
                        string t = Encoding.UTF8.GetString(got);
                        if (t.IndexOf(Fuzz.Mark + "SECRET", StringComparison.Ordinal) >= 0) return "a secret in the copy: " + Fuzz.Show(t);
                    }
                }
                return null;
            });
        }
    }
}
