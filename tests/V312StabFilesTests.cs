namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Text;
    using System.Threading;

    // 3.1.2: notes, recent and hidden devices and the deployment history survive a failed read, a broken file and a second window.
    public static class V312StabFilesTests
    {
        static readonly DateTime Now = DateTime.UtcNow;
        static string dir;

        public static void Run()
        {
            dir = Path.Combine(Path.GetTempPath(), "tv-stab-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                Locked();
                LockedWhileChanged();
                TwoWindows();
                Broken();
                Swap();
                Export();
                Threads();
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch (Exception) { }
            }
        }

        static string P(string name) { return Path.Combine(dir, name); }

        static FileStream Hold(string path) { return new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None); }

        static RecentDevice Dev(string name)
        {
            RecentDevice d = new RecentDevice();
            d.Source = RecentSources.Agent; d.Customer = "Contoso"; d.Device = name; d.Id = "sessions/" + name; d.LastSeenUtc = Now;
            return d;
        }

        static HistoryRun Run1(string id, int hours)
        {
            HistoryRun r = new HistoryRun();
            r.Id = id; r.Customer = "Contoso"; r.Kind = "Autopilot"; r.Profile = "Standard"; r.EndUtc = Now.AddHours(-hours); r.Total = 3000;
            return r;
        }

        // The first read fails, then something is changed: nothing of the file is lost.
        static void Locked()
        {
            string p = P("notes.txt");
            DeviceNotes n = new DeviceNotes(p);
            for (int i = 0; i < 20; i++) n.Set("PC" + i, "note " + i);
            n = new DeviceNotes(p);
            using (Hold(p)) T.Eq("", n.Get("PC3"), "notes: a locked file gives nothing now");
            n.Set("NEW", "one");
            T.Eq(21, new DeviceNotes(p).Count, "notes: 20 notes and the new one are in the file");
            T.Eq("note 3", n.Get("PC3"), "notes: and the window has them");

            p = P("recent.txt");
            RecentStore r = new RecentStore(p);
            for (int i = 0; i < 10; i++) r.Pin(r.Touch(Dev("PC" + i)).Key, true);
            r = new RecentStore(p);
            using (Hold(p)) T.Eq(0, r.All.Count, "recent: a locked file gives nothing now");
            r.Touch(Dev("NEW"));
            List<RecentDevice> all = new RecentStore(p).All;
            T.Check(all.Count == 11 && all.FindAll(delegate (RecentDevice d) { return d.Pinned; }).Count == 10, "recent: 10 pinned devices and the new one are in the file");

            p = P("hidden-devices.json");
            HiddenDevices h = new HiddenDevices(p);
            h.Hide("Contoso", new string[] { "a", "b", "c" });
            h = new HiddenDevices(p);
            using (Hold(p)) T.Eq(0, h.Count(), "hidden: a locked file gives nothing now");
            h.Hide("Contoso", new string[] { "d" });
            T.Eq(4, new HiddenDevices(p).Count(), "hidden: 3 hidden devices and the new one are in the file");

            p = P("history.json");
            DeploymentHistory y = new DeploymentHistory();
            for (int i = 0; i < 5; i++) y.Add(Run1("run" + i, i));
            T.Check(y.Save(p), "history: saved");
            using (Hold(p)) y = DeploymentHistory.Load(p);
            T.Eq(0, y.Count, "history: a locked file gives nothing now");
            y.Add(Run1("new", 0));
            T.Check(y.Save(p) && !y.Dirty, "history: saved again");
            T.Eq(6, DeploymentHistory.Load(p).Count, "history: 5 runs and the new one are in the file");
            T.Eq(6, y.Count, "history: and the window has them");
        }

        // The file is locked while a change is made: nothing is written over it, and the change is saved later.
        static void LockedWhileChanged()
        {
            KeptFile<Dictionary<string, string>>.RetryMs = 0;
            string p = P("notes2.txt");
            DeviceNotes n = new DeviceNotes(p);
            n.Set("PC1", "one");
            n = new DeviceNotes(p);
            using (Hold(p))
            {
                n.Set("PC2", "two");
                T.Eq("two", n.Get("PC2"), "locked: the new note shows");
            }
            T.Eq("one", new DeviceNotes(p).Get("PC1"), "locked: the file is as it was");
            T.Eq("one", n.Get("PC1"), "locked: the next look reads the file");
            DeviceNotes again = new DeviceNotes(p);
            T.Check(again.Count == 2 && again.Get("PC2") == "two", "locked: and saves the note that waited");

            // Taking something out while it cannot be read is done once it can.
            n = new DeviceNotes(p);
            using (Hold(p)) n.Set("PC1", "");
            T.Eq("", n.Get("PC1"), "locked: a cleared note stays cleared");
            T.Eq(1, new DeviceNotes(p).Count, "locked: also in the file");
            KeptFile<Dictionary<string, string>>.RetryMs = 1000;

            p = P("history2.json");
            DeploymentHistory y = new DeploymentHistory();
            y.Add(Run1("a", 1));
            y.Save(p);
            y.Add(Run1("b", 1));
            using (Hold(p)) T.Check(!y.Save(p) && y.Dirty, "locked: a history that cannot be saved says so and stays changed");
            T.Check(y.Save(p) && DeploymentHistory.Load(p).Count == 2, "locked: and is saved the next time");
        }

        static void TwoWindows()
        {
            string p = P("notes3.txt");
            DeviceNotes a = new DeviceNotes(p), b = new DeviceNotes(p);
            a.Get("x"); b.Get("x");
            a.Set("PC-A", "from A");
            b.Set("PC-B", "from B");
            a.Set("PC-C", "from A again");
            DeviceNotes c = new DeviceNotes(p);
            T.Check(c.Count == 3 && c.Get("PC-A") == "from A" && c.Get("PC-B") == "from B", "two windows: the notes of both are kept");
            b.Set("PC-A", "");
            a.Set("PC-D", "x");
            T.Eq("", new DeviceNotes(p).Get("PC-A"), "two windows: a note cleared in one does not come back from the other");

            p = P("recent3.txt");
            RecentStore r1 = new RecentStore(p), r2 = new RecentStore(p);
            T.Eq(0, r1.All.Count + r2.All.Count, "two windows: no recent devices yet");
            r1.Pin(r1.Touch(Dev("A")).Key, true);
            r2.Touch(Dev("B"));
            r2.Touch(Dev("A"));
            RecentDevice kept = new RecentStore(p).Find(Dev("A").Key);
            T.Check(kept != null && kept.Pinned && new RecentStore(p).All.Count == 2, "two windows: both recent devices, and the pin of the other window");

            p = P("hidden3.json");
            HiddenDevices h1 = new HiddenDevices(p), h2 = new HiddenDevices(p);
            T.Eq(0, h1.Count() + h2.Count(), "two windows: nothing hidden yet");
            h1.Hide("Contoso", new string[] { "a" });
            h2.Hide("Fabrikam", new string[] { "b" });
            T.Eq(2, new HiddenDevices(p).Count(), "two windows: both hidden devices");

            p = P("history3.json");
            HistoryLoader l1 = HistoryLoader.ForPath(p), l2 = HistoryLoader.ForPath(p);
            l1.Read(null); l2.Read(null);
            l1.Loaded.Add(Run1("a", 1)); l1.Save(l1.Loaded, null); l1.WaitSaved(5000);
            l2.Loaded.Add(Run1("b", 2)); l2.Save(l2.Loaded, null); l2.WaitSaved(5000);
            T.Check(DeploymentHistory.Load(p).Count == 2 && l2.Loaded.Count == 2 && !l2.Loaded.Dirty, "two windows: the history has the runs of both");
        }

        static int Aside(string name) { return Directory.GetFiles(dir, name + ".broken-*").Length; }

        // Broken or far too large: kept under another name, and only once something is saved.
        static void Broken()
        {
            string p = P("notes4.txt");
            File.WriteAllBytes(p, new byte[4096]);
            DeviceNotes n = new DeviceNotes(p);
            T.Check(n.Count == 0 && Aside("notes4.txt") == 0 && new FileInfo(p).Length == 4096, "broken: reading does not touch the file");
            n.Set("PC1", "x");
            T.Check(Aside("notes4.txt") == 1 && new DeviceNotes(p).Count == 1, "broken: the old notes file is kept aside and a new one written");

            string s = P("aside.txt");
            File.WriteAllText(s, "a");
            string one = LocalFiles.SetAside(s, Now);
            File.WriteAllText(s, "b");
            string two = LocalFiles.SetAside(s, Now);
            T.Check(one != null && two != null && one != two && File.ReadAllText(one) == "a" && File.ReadAllText(two) == "b", "broken: two in one second are both kept");

            p = P("hidden4.json");
            File.WriteAllText(p, "{ not JSON");
            new HiddenDevices(p).Hide("Contoso", new string[] { "a" });
            T.Check(Aside("hidden4.json") == 1 && new HiddenDevices(p).Count() == 1, "broken: the same for hidden devices");

            p = P("recent4.txt");
            using (FileStream f = File.Create(p)) f.SetLength(9L * 1024 * 1024);
            RecentStore r = new RecentStore(p);
            T.Eq(0, r.All.Count, "too large: not read");
            r.Touch(Dev("A"));
            T.Check(Aside("recent4.txt") == 1 && new RecentStore(p).All.Count == 1, "too large: kept aside, not written over");

            p = P("history4.json");
            using (FileStream f = File.Create(p)) f.SetLength(DeploymentHistory.MaxFileBytes + 1);
            DeploymentHistory y = DeploymentHistory.Load(p);
            y.Add(Run1("a", 1));
            T.Check(y.Save(p) && Aside("history4.json") == 1 && DeploymentHistory.Load(p).Count == 1, "too large: the history is kept aside too");

            // What an older TrackVice wrote opens as before, and an empty file is an empty list.
            p = P("notes5.txt");
            File.WriteAllText(p, "#TrackVice device notes 1\r\nPC1\tone\r\n", Encoding.UTF8);
            T.Eq("one", new DeviceNotes(p).Get("PC1"), "the notes of an older version are read");
            File.WriteAllText(p, "");
            new DeviceNotes(p).Set("PC2", "two");
            T.Check(Aside("notes5.txt") == 0 && File.ReadAllText(p).StartsWith("#TrackVice device notes 1\r\nPC2\ttwo", StringComparison.Ordinal), "an empty file is no broken file, and the format is the old one");
        }

        // A file system without a replace in one step.
        static void Swap()
        {
            string p = P("swap.txt"), tmp = p + ".tmp";
            File.WriteAllText(p, "old");
            File.WriteAllText(tmp, "new");
            LocalFiles.Swap(tmp, p);
            T.Check(File.ReadAllText(p) == "new" && Directory.GetFiles(dir, "swap.txt*").Length == 1, "swap: the new file, and nothing beside it");
            bool threw = false;
            try { LocalFiles.Swap(P("no such file"), p); }
            catch (IOException) { threw = true; }
            T.Check(threw && File.ReadAllText(p) == "new", "swap: when the new file cannot take the name, the old one is back");
            T.Check(LocalFiles.Missing(P("none")) && LocalFiles.Missing(Path.Combine(P("none"), "x")) && !LocalFiles.Missing(p), "missing: only what is not there");
        }

        // S-16: a session or report saved over an old one.
        static void Export()
        {
            string p = P("report.html");
            File.WriteAllText(p, "the old report");
            bool threw = false;
            try { LocalFiles.Export(p, delegate (Stream s) { s.WriteByte(1); throw new IOException("disk full"); }); }
            catch (IOException) { threw = true; }
            T.Check(threw && File.ReadAllText(p) == "the old report", "export: a write that fails half way leaves the old file");
            T.Eq(1, Directory.GetFiles(dir, "report.html*").Length, "export: and no half file beside it");
            LocalFiles.Export(p, "new", new UTF8Encoding(true));
            T.Check(File.ReadAllText(p) == "new" && File.ReadAllBytes(p).Length == 6, "export: the new text with its byte order mark");

            p = P("a.tvsession");
            Session s1 = new Session();
            s1.Computer = "PC1";
            s1.Save(p);
            s1.Computer = "PC2";
            s1.Save(p);
            T.Check(Session.Load(p).Computer == "PC2" && Directory.GetFiles(dir, "a.tvsession*").Length == 1, "session: saved over the old one");
        }

        static void Threads()
        {
            string p = P("notes6.txt");
            DeviceNotes a = new DeviceNotes(p), b = new DeviceNotes(p);
            Thread[] l = new Thread[4];
            for (int i = 0; i < l.Length; i++)
            {
                int k = i;
                l[i] = new Thread(delegate () { for (int j = 0; j < 15; j++) (k % 2 == 0 ? a : b).Set("PC" + k + "-" + j, "x"); });
                l[i].Start();
            }
            foreach (Thread t in l) t.Join();
            a.Set("LAST-A", "x");
            b.Set("LAST-B", "x");
            T.Eq(62, new DeviceNotes(p).Count, "two windows that write at the same time: every note is kept");
        }
    }
}
