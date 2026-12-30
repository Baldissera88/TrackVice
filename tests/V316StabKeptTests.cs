namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Text;

    // 3.1.6: a note or pin that could not be saved is said once, not dropped without a word at close.
    public static class V316StabKeptTests
    {
        public static void Run()
        {
            string dir = Path.Combine(Path.GetTempPath(), "tv316-stab-kept-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            Action<string> was = KeptFileProblems.Say;
            List<string> said = new List<string>();
            try
            {
                KeptFileProblems.Say = delegate (string t) { said.Add(t); };
                string path = Path.Combine(dir, "notes.json");
                // Something stands where the new file is written first: the write fails, as on a full disk.
                Directory.CreateDirectory(path + ".tmp");
                KeptFile<List<string>> f = new KeptFile<List<string>>(path, 0, new UTF8Encoding(false),
                    delegate { return new List<string>(); },
                    delegate (string t) { return new List<string>(t.Split('\n')); },
                    delegate (List<string> l) { return string.Join("\n", l.ToArray()); });
                T.Check(f.Change(delegate (List<string> l) { l.Add("first"); return true; }), "kept: the change is made");
                T.Check(f.State.Contains("first"), "kept: and is there while TrackVice is open");
                T.Eq(1, said.Count, "kept: the person is told that it could not be saved");
                T.Check(said.Count == 1 && said[0].StartsWith("notes.json could not be saved") && said[0].Contains("it is lost if TrackVice is closed before that"), "kept: with the file and what it means: " + (said.Count > 0 ? said[0] : ""));
                f.Change(delegate (List<string> l) { l.Add("second"); return true; });
                T.Eq(1, said.Count, "kept: once, not at every change");
                // The file can be written again: both changes are saved, and a later failure is said again.
                Directory.Delete(path + ".tmp");
                f.Change(delegate (List<string> l) { l.Add("third"); return true; });
                string text = File.ReadAllText(path);
                T.Check(text.Contains("first") && text.Contains("second") && text.Contains("third"), "kept: saved as soon as the file can be written, with what waited");
                Directory.CreateDirectory(path + ".tmp");
                f.Change(delegate (List<string> l) { l.Add("fourth"); return true; });
                T.Eq(2, said.Count, "kept: a new failure after a good write is said again");
                T.Check(KeptFileProblems.Text(path, new IOException("There is not enough space on the disk.", unchecked((int)0x80070070))).StartsWith("notes.json could not be saved: the disk is full."), "kept: a full disk is named as that");
                string ui = File.ReadAllText(Path.Combine("src", "Ui.MainForm.cs"));
                T.Check(ui.Contains("KeptFileProblems.Say = delegate (string t)") && ui.Contains("BeginInvoke((MethodInvoker)delegate { Status(t); });"), "kept: the window shows it in the status line, from any thread");
            }
            finally
            {
                KeptFileProblems.Say = was;
                try { Directory.Delete(dir, true); } catch (Exception) { }
            }
        }
    }
}
