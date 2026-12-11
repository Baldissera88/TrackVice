namespace TrackVice.Tests
{
    using System.Collections.Generic;
    using System.IO;
    using System.Text.RegularExpressions;

    // Local paths on screen: real outside the demos, made-up Windows paths in the demos and screenshots.
    public static class ShownPathTests
    {
        public static void Run()
        {
            List<KeyValuePair<string, string>> linux = new List<KeyValuePair<string, string>>();
            linux.Add(new KeyValuePair<string, string>("/tmp/tv281/TrackVice.exe", ShownPath.Exe));
            linux.Add(new KeyValuePair<string, string>("/root/.local/share", ShownPath.User + @"\AppData\Local"));
            linux.Add(new KeyValuePair<string, string>("/tmp/tv281", ShownPath.ExeFolder));
            linux.Add(new KeyValuePair<string, string>("/tmp", ShownPath.User + @"\AppData\Local\Temp"));
            linux.Add(new KeyValuePair<string, string>("/root", ShownPath.User));

            T.Eq(@"C:\Program Files\TrackVice\TrackVice.exe", ShownPath.Map("/tmp/tv281/TrackVice.exe", linux), "the exe");
            T.Eq(@"C:\Program Files\TrackVice", ShownPath.Map("/tmp/tv281", linux), "its folder");
            T.Eq(@"C:\Users\ada\AppData\Local\TrackVice\downloads.log", ShownPath.Map("/root/.local/share/TrackVice/downloads.log", linux), "a file in local app data, backslashes");
            T.Eq(@"C:\Users\ada\AppData\Local\Temp\TrackVice-x", ShownPath.Map("/tmp/TrackVice-x", linux), "temp");
            T.Eq(@"C:\Users\ada\Documents\file.txt", ShownPath.Map("/srv/other/file.txt", linux), "a Linux path under no known folder keeps its name only");
            T.Eq(@"\\fs01\trackvice$\Contoso", ShownPath.Map(@"\\fs01\trackvice$\Contoso", linux), "a UNC path is kept");
            T.Eq("https://contoso.blob.core.windows.net/x", ShownPath.Map("https://contoso.blob.core.windows.net/x", linux), "a link is kept");
            T.Eq("/tmpfiles/a", ShownPath.MapText("/tmpfiles/a", new List<KeyValuePair<string, string>>(new KeyValuePair<string, string>[] { linux[3] })), "a folder name only matches whole");
            T.Eq("", ShownPath.Map("", linux), "empty");
            T.Eq(null, ShownPath.Map(null, linux), "null");

            T.Eq(@"text is not logged. Kept in C:\Users\ada\AppData\Local\TrackVice\downloads.log.",
                ShownPath.MapText("text is not logged. Kept in /root/.local/share/TrackVice/downloads.log.", linux), "the full stop after a path stays");
            T.Eq(@"C:\Program Files\TrackVice\TrackVice.exe · version 2.8.1", ShownPath.MapText("/tmp/tv281/TrackVice.exe · version 2.8.1", linux), "exe row of Publish");
            T.Eq(@"Upload ""C:\Users\ada\x.json"" (C:\Users\ada\AppData\Local\Temp\a), then",
                ShownPath.MapText(@"Upload ""/root/x.json"" (/tmp/a), then", linux), "quotes and brackets around paths");
            T.Eq("contosoagents/trackvice-agent and agent/latest.json", ShownPath.MapText("contosoagents/trackvice-agent and agent/latest.json", linux), "storage names are not paths");

            List<KeyValuePair<string, string>> win = new List<KeyValuePair<string, string>>();
            win.Add(new KeyValuePair<string, string>(@"C:\Users\Jens.Realname\AppData\Local", ShownPath.User + @"\AppData\Local"));
            win.Add(new KeyValuePair<string, string>(@"C:\Users\Jens.Realname", ShownPath.User));
            T.Eq(@"Saved C:\Users\ada\AppData\Local\TrackVice\Logs.", ShownPath.MapText(@"Saved c:\users\jens.realname\AppData\Local\TrackVice\Logs.", win), "a real Windows user name is hidden too, any case");

            // Outside the demos nothing changes.
            bool was = ShownPath.Pretend;
            string self = ShownPath.Self;
            try
            {
                ShownPath.Pretend = false;
                ShownPath.Self = "/tmp/tv281/TrackVice.exe";
                T.Eq("/tmp/tv281/TrackVice.exe", ShownPath.Of("/tmp/tv281/TrackVice.exe"), "real path outside the demos");
                T.Eq("Kept in /tmp/a.", ShownPath.InText("Kept in /tmp/a."), "real text outside the demos");
                ShownPath.Pretend = true;
                T.Eq(ShownPath.Exe, ShownPath.Of("/tmp/tv281/TrackVice.exe"), "the running exe in the demos");
                string local = System.Environment.GetFolderPath(System.Environment.SpecialFolder.LocalApplicationData);
                if (local.Length > 2) T.Eq(ShownPath.User + @"\AppData\Local\TrackVice\notes.txt", ShownPath.Of(Path.Combine(Path.Combine(local, "TrackVice"), "notes.txt")), "local app data of this system");
                string shown = ShownPath.InText("In " + Path.Combine(Path.GetTempPath(), "TrackVice-1") + " and " + ShownPath.Self);
                T.Check(shown.IndexOf('/') < 0, "no Linux path left: " + shown);
            }
            finally { ShownPath.Pretend = was; ShownPath.Self = self; }

            // Every place that puts text on screen goes through ShownPath, and Program.cs turns it on for --demo and --shot.
            T.Check(Regex.IsMatch(Src("src/Ui.Pages.cs"), @"set \{ desc = ShownPath\.InText\(value\); \}"), "SettingRow.Desc");
            T.Check(Src("src/Ui.MainForm.cs").Contains("statusLeft.Text = ShownPath.InText(text);"), "the status bar");
            T.Check(Src("src/Ui.Customers.cs").Contains("Text = ShownPath.InText(text) ?? \"\";"), "the footer note of dialogs");
            T.Check(Src("src/Ui.Pages.cs").Contains("ShownPath.Of(Program.Location)"), "Copy details in About");
            string prog = Src("src/Program.cs");
            T.Check(prog.Contains("ShownPath.Pretend = o.Demo != null || o.Shot != null;") && prog.Contains("ShownPath.Self = Location;"), "on for --demo and --shot");
        }

        static string Src(string path)
        {
            return File.ReadAllText(path.Replace('/', Path.DirectorySeparatorChar));
        }
    }
}
