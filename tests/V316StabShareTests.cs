namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;

    // 3.1.6: a file share is cleaned up as storage is, and its listing does not open every .meta file each time.
    public static class V316StabShareTests
    {
        static readonly DateTime Now = new DateTime(2026, 12, 28, 10, 0, 0, DateTimeKind.Utc);

        public static void Run()
        {
            string dir = Path.Combine(Path.GetTempPath(), "tv316-stab-share-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                Listing(dir);
                Clean(dir);
                Lines();
                LargeLogs();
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

        static void Put(FolderStore f, int i, string computer)
        {
            Dictionary<string, string> meta = new Dictionary<string, string>();
            meta["computer"] = computer;
            meta["items"] = "12";
            f.Put(Name(i), new byte[] { 1, 2, 3, (byte)i }, meta);
        }

        static void Listing(string dir)
        {
            FolderStore f = new FolderStore(dir);
            for (int i = 0; i < 50; i++) Put(f, i, "CONTOSO-PC" + i.ToString("00"));
            int before = FolderStore.MetaReads;
            List<StoreEntry> l = f.List(AgentData.Prefix);
            T.Eq(50, l.Count, "listing: every upload is listed");
            T.Eq(50, FolderStore.MetaReads - before, "listing: the first list reads each .meta once");
            T.Check(l[7].Meta["computer"].StartsWith("CONTOSO-PC") && l[7].Meta["items"] == "12" && l[7].Size == 4, "listing: with its summary, size and time");
            before = FolderStore.MetaReads;
            l = new FolderStore(dir).List(AgentData.Prefix);
            T.Eq(0, FolderStore.MetaReads - before, "listing: the next list opens no .meta file");
            T.Check(l.Count == 50 && l[7].Meta["items"] == "12", "listing: and shows the same");

            // One device uploads again, and a heartbeat changes only the .meta of another.
            Put(f, 3, "CONTOSO-RENAMED");
            string meta = Path.Combine(dir, Name(9).Replace('/', Path.DirectorySeparatorChar)) + ".meta";
            File.WriteAllText(meta, "computer=CONTOSO-BEAT\nitems=13\n");
            File.SetLastWriteTimeUtc(meta, DateTime.UtcNow.AddSeconds(5));
            before = FolderStore.MetaReads;
            l = f.List(AgentData.Prefix);
            T.Eq(2, FolderStore.MetaReads - before, "listing: only the two that changed are read again");
            Dictionary<string, StoreEntry> by = new Dictionary<string, StoreEntry>();
            foreach (StoreEntry e in l) by[e.Name] = e;
            T.Check(by[Name(3)].Meta["computer"] == "CONTOSO-RENAMED" && by[Name(9)].Meta["computer"] == "CONTOSO-BEAT" && by[Name(9)].Meta["items"] == "13", "listing: and their new summaries are shown");
            // What a caller does to an entry does not change what is kept.
            by[Name(5)].Meta["computer"] = "changed by the caller";
            foreach (StoreEntry e in f.List(AgentData.Prefix)) if (e.Name == Name(5)) T.Check(e.Meta["computer"] == "CONTOSO-PC05", "listing: a kept summary is not the caller's to change");
        }

        static void Age(string dir, string name, int days)
        {
            string p = Path.Combine(dir, name.Replace('/', Path.DirectorySeparatorChar));
            foreach (string f in new string[] { p, p + ".meta" })
                if (File.Exists(f)) File.SetLastWriteTimeUtc(f, Now.AddDays(-days));
        }

        static void Clean(string dir)
        {
            FolderStore f = new FolderStore(dir);
            for (int i = 0; i < 50; i++) Age(dir, Name(i), i < 20 ? 45 : 3);
            // An old session whose .meta was written yesterday is not old: the device still sends heartbeats.
            File.SetLastWriteTimeUtc(Path.Combine(dir, Name(0).Replace('/', Path.DirectorySeparatorChar)) + ".meta", Now.AddDays(-1));
            // Logs, a history record, the agent's files and a file that is not TrackVice's.
            f.Put("logs/" + 1.ToString("x32") + ".zip", new byte[2048], new Dictionary<string, string>());
            Age(dir, "logs/" + 1.ToString("x32") + ".zip", 45);
            Directory.CreateDirectory(Path.Combine(dir, "history"));
            Directory.CreateDirectory(Path.Combine(dir, "agent"));
            string history = Path.Combine(dir, "history", "old.json"), exe = Path.Combine(dir, "agent", "TrackVice.exe"), other = Path.Combine(dir, "sessions", "notes.txt");
            foreach (string p in new string[] { history, exe, other })
            {
                File.WriteAllText(p, "x");
                File.SetLastWriteTimeUtc(p, Now.AddDays(-400));
            }

            ShareCleanResult r = ShareCleanUp.Run(dir, 30, Now);
            T.Eq(20, r.Deleted, "clean-up: 19 old sessions and one old zip of logs are deleted");
            T.Eq(0, r.Failed, "clean-up: nothing failed");
            List<StoreEntry> left = f.List(AgentData.Prefix);
            T.Eq(32, left.Count, "clean-up: the uploads of the last 30 days stay, and the one that still sends heartbeats, and the other file");
            T.Check(File.Exists(Path.Combine(dir, Name(0).Replace('/', Path.DirectorySeparatorChar))), "clean-up: an upload with a fresh heartbeat stays");
            T.Check(!File.Exists(Path.Combine(dir, Name(1).Replace('/', Path.DirectorySeparatorChar))) && !File.Exists(Path.Combine(dir, Name(1).Replace('/', Path.DirectorySeparatorChar)) + ".meta"), "clean-up: an old upload goes with its .meta");
            T.Check(File.Exists(history) && File.Exists(exe) && File.Exists(other), "clean-up: history records, the agent's files and files that are not TrackVice's are never touched");
            T.Check(f.List(LogBundle.Prefix).Count == 0, "clean-up: old logs are deleted too");
            T.Check(r.Text().StartsWith("Deleted 20 uploads older than 30 days (") && r.Text().EndsWith(") from the share."), "clean-up: the result says what was done: " + r.Text());
            T.Eq(0, ShareCleanUp.Run(dir, 30, Now).Deleted, "clean-up: a second run finds nothing");
            T.Eq(0, ShareCleanUp.Run(dir, 0, Now).Deleted + ShareCleanUp.Run("", 30, Now).Deleted + ShareCleanUp.Run(Path.Combine(dir, "missing"), 30, Now).Deleted, "clean-up: no days, no folder: nothing is deleted");
            T.Eq(0, ShareCleanUp.Run(dir, 30, Now.AddDays(-100)).Deleted, "clean-up: files from the future of a wrong clock are not old");
            T.Check(ShareCleanUp.Ours("a.json.gz") && ShareCleanUp.Ours("a.json.gz.meta") && ShareCleanUp.Ours("a.zip.tmp") && !ShareCleanUp.Ours("TrackVice.exe") && !ShareCleanUp.Ours("notes.txt"), "clean-up: only the kinds of file TrackVice writes there");

            // Only the administrator's PC runs it: the agent has no call to it.
            foreach (string file in new string[] { "Agent.cs", "AgentTs.cs", "AgentRuntime.cs", "Insights.cs" })
                T.Check(!File.ReadAllText(Path.Combine("src", file)).Contains("ShareCleanUp.Run("), "clean-up: " + file + " never deletes from the share");
            // Check my setup only counts (V316LastShareTests has the rest): the deletion is behind the button and its question.
            string ui = File.ReadAllText(Path.Combine("src", "Ui.SetupCheck.cs"));
            T.Check(ui.Contains("if (!demo && place == SetupCheck.PlaceShare)") && ui.Contains("ShareCleanUp.Count(customer.AgentLocation.Trim(), Retention.SessionDays(customer), DateTime.UtcNow)"), "clean-up: Check my setup counts for a share, with the customer's days kept, and never in a demo");
            T.Check(!ui.Contains("ShareCleanUp.Run("), "clean-up: Check my setup has no call that deletes without a question");
        }

        // R4-13: a large zip of logs does not go up in the middle of a deployment.
        sealed class CountStore : ISessionStore
        {
            public int Puts;
            public string Title { get { return "store"; } }
            public void Put(string name, byte[] data, Dictionary<string, string> meta) { Puts++; }
            public List<StoreEntry> List(string prefix) { return new List<StoreEntry>(); }
            public byte[] Get(string name) { return null; }
        }

        static void LargeLogs()
        {
            CountStore store = new CountStore();
            List<string> log = new List<string>();
            byte[] zip = new byte[LogUploads.HoldBytes + 1];
            LogUploads up = new LogUploads(store, "sessions/0123456789abcdef0123456789abcdef.json.gz", delegate (Session x) { return zip; }, delegate (string t) { log.Add(t); });
            Session s = new Session();
            Item failed = new Item();
            failed.Key = "intune:1";
            failed.State = State.Failed;
            Item running = new Item();
            running.Key = "intune:2";
            running.State = State.Installing;
            s.Items.Add(failed);
            s.Items.Add(running);
            T.Check(!up.Cycle(s, false, false, Now) && store.Puts == 0, "large logs: not sent at the first failure while the deployment runs");
            T.Check(log.Count == 1 && log[0].StartsWith("Logs of 5 MB are held until the deployment is quiet"), "large logs: the log says why: " + (log.Count > 0 ? log[0] : ""));
            up.Cycle(s, false, false, Now.AddMinutes(11));
            T.Check(store.Puts == 0 && log.Count == 1, "large logs: still held, and said once");
            running.State = State.Succeeded;
            T.Check(up.Cycle(s, true, false, Now.AddMinutes(22)) && store.Puts == 1, "large logs: sent once the device is quiet");

            // A small zip goes up at the first failure, as before; and the last upload sends a large one whatever runs.
            CountStore store2 = new CountStore();
            byte[] small = new byte[4096];
            LogUploads up2 = new LogUploads(store2, "sessions/0123456789abcdef0123456789abcdef.json.gz", delegate (Session x) { return small; }, null);
            running.State = State.Installing;
            T.Check(up2.Cycle(s, false, false, Now) && store2.Puts == 1, "small logs: sent at the first failure");
            CountStore store3 = new CountStore();
            LogUploads up3 = new LogUploads(store3, "sessions/0123456789abcdef0123456789abcdef.json.gz", delegate (Session x) { return zip; }, null);
            T.Check(up3.Cycle(s, false, true, Now) && store3.Puts == 1, "large logs: the last upload sends them");
            string engine = File.ReadAllText(Path.Combine("src", "Engine.cs"));
            T.Check(engine.Contains("every 60 seconds while something installs, and every 10 minutes when nothing") && UploadCadence.ActiveBeatSeconds == 60 && UploadCadence.IdleBeatSeconds == 600, "silent: the comment states the heartbeats the agent has");
        }

        static void Lines()
        {
            List<StoreEntry> sessions = new List<StoreEntry>();
            StoreEntry e = new StoreEntry();
            e.Name = Name(1);
            e.ModifiedUtc = Now.AddDays(-3);
            sessions.Add(e);
            ShareOldCount r = new ShareOldCount();
            r.Days = 30;
            CheckLine l = SetupCheck.RetentionLine(SetupCheck.PlaceShare, sessions, 30, Now, r);
            T.Check(l.Level == CheckLevel.Good && l.ActionId == "" && l.Detail.EndsWith(SetupCheck.ShareCleanNote), "line: nothing old, and the line says what happens on a share when something is");
            r.Uploads = 12;
            r.Bytes = 4 * 1024 * 1024;
            r.OldestUtc = Now.AddDays(-45);
            l = SetupCheck.RetentionLine(SetupCheck.PlaceShare, sessions, 30, Now, r);
            T.Check(l.Level == CheckLevel.Warn && l.Title == "Old uploads are kept" && l.Detail.StartsWith("12 uploads on the share are older than 30 days (4 MB)."), "line: says what was counted: " + l.Detail);
            T.Check(l.Action == "Delete old uploads\u2026" && l.ActionId == SetupCheck.DoDeleteOld && !l.Safe, "line: with the button, which Fix all never runs");
            r.Uploads = 0;
            r.Problem = "Access to the path is denied";
            l = SetupCheck.RetentionLine(SetupCheck.PlaceShare, sessions, 30, Now, r);
            T.Check(l.Level == CheckLevel.Unknown && l.Detail.Contains("could not be read") && l.Detail.Contains("Access to the path is denied"), "line: a share that could not be counted says so: " + l.Detail);
            // Without a clean-up (another kind of place, or a demo) the lines are the ones of before.
            e.ModifiedUtc = Now.AddDays(-90);
            l = SetupCheck.RetentionLine(SetupCheck.PlaceShare, sessions, 30, Now);
            T.Check(l.Level == CheckLevel.Warn && l.Detail.Contains("On the file server, delete files older than 30 days"), "line: unchanged without a count");
        }
    }
}
