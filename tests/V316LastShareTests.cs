namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;

    // 3.1.6: Check my setup reads only. On a file share it counts the uploads older than the days kept and offers
    // Delete old uploads; nothing is deleted before the administrator has confirmed.
    public static class V316LastShareTests
    {
        static readonly DateTime Now = new DateTime(2026, 12, 28, 10, 0, 0, DateTimeKind.Utc);

        public static void Run()
        {
            string dir = Path.Combine(Path.GetTempPath(), "tv316-last-share-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                Fill(dir);
                CountOnly(dir);
                Cancel(dir);
                Confirm(dir);
                Texts();
                Wiring();
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch (Exception) { }
            }
        }

        static string Name(int i)
        {
            return "sessions/" + i.ToString("x32") + ".json.gz";
        }

        static string PathOf(string dir, string name)
        {
            return Path.Combine(dir, name.Replace('/', Path.DirectorySeparatorChar));
        }

        static void Age(string dir, string name, int days)
        {
            string p = PathOf(dir, name);
            foreach (string f in new string[] { p, p + ".meta" })
                if (File.Exists(f)) File.SetLastWriteTimeUtc(f, Now.AddDays(-days));
        }

        // 12 sessions of 45 to 56 days and one zip of logs of 80 days, 8 sessions of 3 days, and files that are not uploads.
        static void Fill(string dir)
        {
            FolderStore f = new FolderStore(dir);
            for (int i = 0; i < 20; i++)
            {
                Dictionary<string, string> meta = new Dictionary<string, string>();
                meta["computer"] = "CONTOSO-PC" + i.ToString("00");
                f.Put(Name(i), new byte[1024], meta);
                Age(dir, Name(i), i < 12 ? 45 + i : 3);
            }
            f.Put("logs/" + 1.ToString("x32") + ".zip", new byte[4096], new Dictionary<string, string>());
            Age(dir, "logs/" + 1.ToString("x32") + ".zip", 80);
            Directory.CreateDirectory(Path.Combine(dir, "history"));
            Directory.CreateDirectory(Path.Combine(dir, "agent"));
            foreach (string p in new string[] { Path.Combine(dir, "history", "old.json"), Path.Combine(dir, "agent", "TrackVice.exe"), Path.Combine(dir, "sessions", "notes.txt"), Path.Combine(dir, "logs", "archive.zip") })
            {
                File.WriteAllText(p, "x");
                File.SetLastWriteTimeUtc(p, Now.AddDays(-400));
            }
        }

        // Every file with its size and time of writing.
        static string Snapshot(string dir)
        {
            List<string> l = new List<string>();
            foreach (string p in Directory.GetFiles(dir, "*", SearchOption.AllDirectories))
            {
                FileInfo f = new FileInfo(p);
                l.Add(p.Substring(dir.Length) + "|" + f.Length + "|" + f.LastWriteTimeUtc.Ticks);
            }
            l.Sort(StringComparer.Ordinal);
            return string.Join("\n", l.ToArray());
        }

        // What Check my setup does on a share with old files: it counts, makes its line, and leaves every file.
        static void CountOnly(string dir)
        {
            string before = Snapshot(dir);
            ShareOldCount c = ShareCleanUp.Count(dir, 30, Now);
            T.Eq(13, c.Uploads, "count: 12 old sessions and one old zip of logs");
            T.Check(c.Bytes >= 12 * 1024 + 4096, "count: with the size of their files: " + c.Bytes);
            T.Eq(80, c.OldestDays(Now), "count: the oldest is the zip of 80 days");
            T.Check(c.Text().StartsWith("13 uploads on the share are older than 30 days (") && c.Text().EndsWith(")."), "count: the sentence of the line: " + c.Text());
            List<StoreEntry> sessions = new FolderStore(dir).List(AgentData.Prefix);
            CheckLine l = SetupCheck.RetentionLine(SetupCheck.PlaceShare, sessions, 30, Now, c);
            T.Check(l.Level == CheckLevel.Warn && l.Detail.StartsWith(c.Text()) && l.Action == "Delete old uploads\u2026" && l.ActionId == SetupCheck.DoDeleteOld, "count: the line of Check my setup says it and offers the button");
            T.Eq(before, Snapshot(dir), "count: checking reads only; every file is as it was");
            // Counting twice, with other days, or a place that is not there: still nothing changes.
            T.Eq(0, ShareCleanUp.Count(dir, 90, Now).Uploads, "count: nothing is older than 90 days");
            T.Eq(0, ShareCleanUp.Count(dir, 0, Now).Uploads + ShareCleanUp.Count("", 30, Now).Uploads + ShareCleanUp.Count(Path.Combine(dir, "missing"), 30, Now).Uploads, "count: no days, no folder: nothing is counted");
            T.Eq(before, Snapshot(dir), "count: and still every file is as it was");
            ShareOldCount one = ShareCleanUp.Count(dir, 60, Now);
            T.Check(one.Uploads == 1 && one.Text().StartsWith("1 upload on the share is older than 60 days ("), "count: one upload reads as one: " + one.Text());
        }

        static void Cancel(string dir)
        {
            string before = Snapshot(dir);
            int asked = 0, progress = 0;
            ShareCleanResult r = ShareCleanUp.DeleteAfterConfirm(dir, 30, Now, delegate (ShareOldCount c) { asked++; return false; }, delegate (int done, int all) { progress++; });
            T.Check(r == null && asked == 1 && progress == 0, "cancel: asked once, and no deletion follows");
            T.Eq(before, Snapshot(dir), "cancel: nothing is deleted on Cancel");
            T.Check(ShareCleanUp.DeleteAfterConfirm(dir, 30, Now, null, null) == null, "cancel: without an answer nothing is deleted");
            asked = 0;
            T.Check(ShareCleanUp.DeleteAfterConfirm(dir, 90, Now, delegate (ShareOldCount c) { asked++; return true; }, null) == null && asked == 0, "cancel: nothing old, nothing asked");
            T.Eq(before, Snapshot(dir), "cancel: and still every file is there");
        }

        static void Confirm(string dir)
        {
            // An upload that gets a heartbeat while the question is open is not deleted.
            string beat = PathOf(dir, Name(0)) + ".meta";
            int said = 0, last = 0, total = 0;
            ShareOldCount seen = null;
            ShareCleanResult r = ShareCleanUp.DeleteAfterConfirm(dir, 30, Now, delegate (ShareOldCount c)
            {
                seen = c;
                File.SetLastWriteTimeUtc(beat, Now.AddMinutes(-1));
                return true;
            }, delegate (int done, int all) { said++; last = done; total = all; });
            T.Check(seen != null && seen.Uploads == 13, "confirm: the question gets what was counted");
            T.Check(r != null && r.Deleted == 12 && r.Failed == 0, "confirm: the old uploads are deleted after the answer yes, but not the one written again: " + (r == null ? "null" : r.Deleted.ToString()));
            T.Check(said >= 1 && last == 12 && total == 12, "confirm: progress is said, to the end: " + last + " of " + total);
            T.Check(r.Text().StartsWith("Deleted 12 uploads older than 30 days (") && r.Text().EndsWith(") from the share."), "confirm: the result line: " + r.Text());
            T.Check(File.Exists(PathOf(dir, Name(0))) && File.Exists(beat), "confirm: the upload with a new heartbeat stays");
            T.Check(!File.Exists(PathOf(dir, Name(1))) && !File.Exists(PathOf(dir, Name(1)) + ".meta") && !File.Exists(PathOf(dir, "logs/" + 1.ToString("x32") + ".zip")), "confirm: an old upload goes with its .meta file, and the old zip of logs");
            for (int i = 12; i < 20; i++) T.Check(File.Exists(PathOf(dir, Name(i))), "confirm: an upload of 3 days stays: " + i);
            T.Check(File.Exists(Path.Combine(dir, "history", "old.json")) && File.Exists(Path.Combine(dir, "agent", "TrackVice.exe")) && File.Exists(Path.Combine(dir, "sessions", "notes.txt")) && File.Exists(Path.Combine(dir, "logs", "archive.zip")), "confirm: history, the agent's files, and files without a .meta file stay");
            T.Eq(0, ShareCleanUp.Count(dir, 30, Now).Uploads, "confirm: nothing old is left to count");

            // A file that cannot be deleted is counted and said.
            ShareCleanResult f = new ShareCleanResult();
            f.Days = 30;
            f.Deleted = 3;
            f.Bytes = 3L * 1024 * 1024 * 1024 / 2;
            f.Failed = 2;
            f.Problem = "Access to the path is denied";
            T.Eq("Deleted 3 uploads older than 30 days (1.5 GB) from the share. 2 old uploads could not be deleted: Access to the path is denied.", f.Text(), "confirm: failures are counted and said");
        }

        static void Texts()
        {
            ShareOldCount c = new ShareOldCount();
            c.Days = 30;
            c.Uploads = 312;
            c.Bytes = (long)(1.4 * 1024 * 1024 * 1024);
            c.OldestUtc = Now.AddDays(-211);
            T.Eq("312 uploads on the share are older than 30 days (1.4 GB).", c.Text(), "text: the line");
            string q = ShareCleanUp.Question("Contoso", @"\\fs01.contoso.example\TrackVice$", c, Now);
            T.Check(q.Contains("Contoso") && q.Contains(@"\\fs01.contoso.example\TrackVice$") && q.Contains("312 uploads") && q.Contains("older than 30 days") && q.Contains("211 days ago") && q.Contains("This cannot be undone."), "text: the question names the customer, the share, how many, how old the oldest is, and that it cannot be undone: " + q);
            // A file-share customer has no setting for the days in this release: 30, unless the customer has days kept.
            Customer plain = new Customer();
            plain.Name = "Contoso";
            plain.AgentLocation = @"\\fs01.contoso.example\TrackVice$";
            T.Eq(30, Retention.SessionDays(plain), "days: 30 for a customer without days kept");
            plain.KeepDays = 90;
            T.Eq(90, Retention.SessionDays(plain), "days: the customer's days kept when it has them");
        }

        static void Wiring()
        {
            string ui = File.ReadAllText(Path.Combine("src", "Ui.SetupCheck.cs"));
            T.Check(ui.Contains("Checking reads only; nothing is changed."), "wiring: the window says checking reads only");
            int run = ui.IndexOf("void RunChecks()", StringComparison.Ordinal);
            int del = ui.IndexOf("void DeleteOldUploads()", StringComparison.Ordinal);
            T.Check(run > 0 && del > 0, "wiring: the check and the action are there");
            // The only calls that delete from a share are in DeleteOldUploads, after the question.
            T.Check(!ui.Contains("ShareCleanUp.Run(") && !ui.Contains("ShareCleanUp.DeleteAfterConfirm("), "wiring: no call that deletes without the window's question");
            int call = ui.IndexOf("ShareCleanUp.Delete(", StringComparison.Ordinal);
            T.Check(call > del && ui.IndexOf("ShareCleanUp.Delete(", call + 1, StringComparison.Ordinal) < 0, "wiring: one call that deletes, in Delete old uploads");
            int ask = ui.IndexOf("ShareCleanUp.Question(name, share, old, DateTime.UtcNow), ShareCleanUp.Button, MessageBoxButtons.OKCancel, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.OK", StringComparison.Ordinal);
            T.Check(ask > del && ask < call, "wiring: the question comes first, and its default button is Cancel");
            string body = ui.Substring(del, call - del);
            T.Check(body.Contains("if (busy || demo ") && body.Contains("Work(\"Deleting "), "wiring: never in a demo, and away from the window");
            T.Check(ui.Contains("case SetupCheck.DoDeleteOld:"), "wiring: the line's button opens it");
            foreach (string file in Directory.GetFiles("src", "*.cs"))
            {
                string name = Path.GetFileName(file);
                if (name == "ShareStoreCleanUp.cs" || name == "Ui.SetupCheck.cs") continue;
                string text = File.ReadAllText(file);
                T.Check(!text.Contains("ShareCleanUp.Run(") && !text.Contains("ShareCleanUp.Delete"), "wiring: " + name + " never deletes from a share");
            }
        }
    }
}
