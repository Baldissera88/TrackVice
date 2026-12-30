namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.IO;
    using System.Text;

    // 3.1.6: a log that is too large to read whole is read from its end, and the session says so and from where.
    public static class V316StabLogTests
    {
        public static void Run()
        {
            string dir = Path.Combine(Path.GetTempPath(), "tv316-stab-log-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                string path = Path.Combine(dir, "smsts.log");
                StringBuilder b = new StringBuilder();
                DateTime t0 = new DateTime(2026, 12, 28, 6, 0, 0);
                for (int i = 0; i < 2000; i++)
                    b.Append("<![LOG[Step " + i.ToString("0000") + " of the task sequence, with some text to give the line a length]LOG]!><time=\"" + t0.AddSeconds(i).ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture)
                        + "+000\" date=\"12-28-2026\" component=\"TSManager\" context=\"\" type=\"1\" thread=\"1\" file=\"\">\r\n");
                File.WriteAllText(path, b.ToString());
                long size = new FileInfo(path).Length;

                string note;
                List<LogLine> all = LogTail.ReadWhole(path, null, null, size + 1, out note);
                T.Check(all.Count == 2000 && note == null, "whole log: a file within the limit is read whole, with no note");

                List<LogLine> end = LogTail.ReadWhole(path, null, null, 64 * 1024, out note);
                T.Check(end.Count > 100 && end.Count < 2000, "large log: part of it is read (" + end.Count + " lines)");
                T.Check(end[end.Count - 1].Text.StartsWith("Step 1999"), "large log: the newest lines, the end of the file");
                T.Check(!end[0].Text.StartsWith("Step 0000"), "large log: not its start");
                T.Check(note != null && note.StartsWith("smsts.log is ") && note.Contains("Only its last") && note.Contains("were read, from 2026-12-28 "), "large log: the note says it was cut, and from when the lines are: " + note);
                T.Check(note.Contains("the first steps, the start time and the counts may be missing"), "large log: and what that means for what is shown");
                T.Check(end[0].Utc.HasValue && note.Contains(end[0].Utc.Value.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) + " UTC"), "large log: the time is the one of the first line read");

                T.Eq("smsts.log is 200 MB. Only its last 64 MB were read: what the log says before that is not shown, so the first steps, the start time and the counts may be missing.",
                    LogTail.CutNote("smsts.log", 200L * 1024 * 1024, LogTail.MaxWhole, new List<LogLine>()), "large log: the text for a 200 MB log");
                T.Eq(64L * 1024 * 1024, LogTail.MaxWhole, "large log: the limit is 64 MB");

                // The note reaches the session: a folder of logs, and the rolled-over copies of a live read.
                string live = File.ReadAllText(Path.Combine("src", "Live.cs"));
                T.Check(live.Contains("foreach (LogLine l in LogTail.ReadAll(f.FullName, zone, null, out cut)) LogParser.Safe(p, l, b.Obs);") && live.Contains("if (cut != null) b.Notes.Add(cut);"), "large log: a folder of logs puts the note in the session");
                T.Check(live.Contains("LogTail.ReadAll(f.FullName, null, SmstsTrust, out cut)") && live.Contains("LogTail.ReadAll(f.FullName, null, null, out cut)"), "large log: so do the rolled-over copies");
                T.Check(!System.Text.RegularExpressions.Regex.IsMatch(live, @"LogTail\.ReadAll\([^;]*\)\) (Feed|LogParser)") || live.Split(new string[] { "out cut" }, StringSplitOptions.None).Length == 4, "large log: no read of a whole log drops its note");

                Batch batch = FolderReader.Read(dir, null);
                T.Check(batch.Notes.Count == 0 && batch.Sources.Count == 1, "folder: a normal log gives no note");
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch (Exception) { }
            }
        }
    }
}
