namespace TrackVice.Tests
{
    using System;
    using System.IO;

    // 3.1.2: a customers file with a password takes more work to guess, and older files still open.
    public static class V312SecAFileTests
    {
        static int Rounds(byte[] b) { return (b[5] << 24) | (b[6] << 16) | (b[7] << 8) | b[8]; }

        public static void Run()
        {
            const string json = "{\"Kind\":\"TrackVice customers\"}", pw = "correct horse 42";
            T.Eq(1300000, Rounds(CustomerFile.Seal(json, pw)), "file: a new file has 1,300,000 rounds");
            foreach (int rounds in new int[] { 200000, 1000 })
            {
                byte[] b = CustomerFile.Seal(json, pw, rounds);
                T.Check(Rounds(b) == rounds && CustomerFile.Open(b, pw) == json, "file: one with " + rounds + " rounds opens");
            }
            T.Eq(12, CustomerFile.MinPassword, "file: the shortest password of a new file is 12 from 3.1.6");
        }
    }
}
