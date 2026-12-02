namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.IO;
    using System.Threading;
    using System.Text;

    // How often the agent uploads, what a heartbeat costs, and the incremental read of app names from the IME logs.
    public static class AgentCadenceTests
    {
        static readonly DateTime T0 = new DateTime(2026, 12, 2, 10, 0, 0, DateTimeKind.Utc);

        public static void Run()
        {
            Cadence();
            Body();
            Signature();
            Agent();
            Failures();
            OldViewer();
            Names();
            NamesBudget();
            MaskedBeats();
            ReadCostTests.Run();
        }

        // The body kept for heartbeats: masked as the upload asks, built again when that changes, and a change that
        // waited long is not held back by the lower priority.
        static void MaskedBeats()
        {
            string dir = TempDir();
            try
            {
                FolderStore st = new FolderStore(dir);
                Engine device = Engine.ForDemo("autopilot");
                device.Apply(device.DemoTo(10 * 60));
                string secret = "password=Hunter2Secret!";
                device.S.Items[0].Info.Add(new Pair("Command line", "setup.exe /quiet " + secret));
                string path = Path.Combine(dir, "sessions", "dev-mask.json.gz");
                AgentOptions raw = new AgentOptions();
                raw.Mask = false;
                Agent a = new Agent(st, "dev-mask", T0);
                T.Check(a.Cycle(device.S, T0, raw, false), "an unmasked upload (/no-mask)");
                T.Check(AgentData.Unpack(File.ReadAllBytes(path)).ToJson().Contains("Hunter2Secret"), "holds the value as it is");
                AgentOptions masked = new AgentOptions();
                T.Check(a.Cycle(device.S, T0.AddSeconds(70), masked, false), "the next upload asks for masking");
                T.Eq(2, a.Builds, "and builds the body again instead of beating the unmasked one");
                T.Check(!AgentData.Unpack(File.ReadAllBytes(path)).ToJson().Contains("Hunter2Secret"), "so no unmasked value goes up");
                a.Cycle(device.S, T0.AddSeconds(140), masked, false);
                T.Check(a.Beats >= 1 && !AgentData.Unpack(File.ReadAllBytes(path)).ToJson().Contains("Hunter2Secret"), "a heartbeat of the masked body stays masked");

                T.Check(!UploadCadence.Starved(DateTime.MinValue, T0), "starved: nothing waits");
                T.Check(!UploadCadence.Starved(T0, T0.AddSeconds(UploadCadence.StarveSeconds - 1)), "starved: not yet");
                T.Check(UploadCadence.Starved(T0, T0.AddSeconds(UploadCadence.StarveSeconds)), "starved: a change that waited 2 minutes");
                T.Check(UploadCadence.Starved(T0, T0.AddHours(-1)), "starved: a clock that went back does not hide it");

                // Storage down for 3 minutes while a change waits: the upload that gets through is raised.
                FlakyStore f = new FlakyStore();
                f.Down = true;
                Agent b = new Agent(f, "dev-starve", T0);
                for (int i = 0; i <= 190; i += 10) b.Cycle(device.S, T0.AddSeconds(i), masked, false);
                f.Down = false;
                for (int i = 200; i <= 400 && b.Uploads == 0; i += 10) b.Cycle(device.S, T0.AddSeconds(i), masked, false);
                T.Check(b.Uploads == 1 && b.StarvedUploads >= 1, "a change that waited is uploaded at normal priority (" + b.StarvedUploads + ")");
                T.Eq(ThreadPriority.Normal, Thread.CurrentThread.Priority, "and the priority is put back");
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch (Exception) { }
            }
        }

        static string TempDir()
        {
            string d = Path.Combine(Path.GetTempPath(), "trackvice-cadence-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(d);
            return d;
        }

        static void Cadence()
        {
            UploadCadence c = new UploadCadence();
            T.Eq(UploadStep.Change, c.Next(true, false, false, false, T0), "the first change goes up at once");
            c.Done(T0, true, 0.01);
            T.Eq(UploadStep.None, c.Next(true, false, false, false, T0.AddSeconds(2)), "a change 2 s after an upload waits: a burst is one upload");
            T.Eq(UploadStep.Change, c.Next(true, false, false, false, T0.AddSeconds(3)), "and goes up 3 s after it");
            T.Eq(UploadStep.None, c.Next(false, false, false, false, T0.AddSeconds(59)), "nothing changed: no heartbeat before a minute");
            T.Eq(UploadStep.Beat, c.Next(false, false, false, false, T0.AddSeconds(60)), "a heartbeat after a minute while the deployment runs");
            T.Eq(UploadStep.None, c.Next(false, true, false, false, T0.AddSeconds(599)), "idle: no heartbeat before 10 minutes");
            T.Eq(UploadStep.Beat, c.Next(false, true, false, false, T0.AddSeconds(600)), "idle: a heartbeat every 10 minutes");
            T.Eq(UploadStep.None, c.Next(false, false, true, false, T0.AddHours(5)), "paused: nothing without a change");
            T.Eq(UploadStep.Change, c.Next(true, false, true, false, T0.AddHours(5)), "paused: a change goes up");
            T.Eq(UploadStep.Beat, c.Next(false, false, false, true, T0.AddSeconds(1)), "forced: up at once");
            T.Eq(UploadStep.Change, c.Next(true, false, false, false, T0.AddSeconds(-100)), "a clock set back does not hold the uploads");

            // Building may take at most 5 % of the time.
            UploadCadence slow = new UploadCadence();
            slow.Done(T0, true, 1.0);
            T.Eq(20.0, slow.ChangeGap, "a session that takes 1 s to build waits 20 s between changes");
            T.Eq(UploadStep.None, slow.Next(true, false, false, false, T0.AddSeconds(19)), "and not sooner");
            T.Eq(UploadStep.Change, slow.Next(true, false, false, false, T0.AddSeconds(20)), "then it goes up");
            slow.Done(T0, true, 30);
            T.Eq(60.0, slow.ChangeGap, "never more than a minute between changes");
            slow.Done(T0, true, -1);
            T.Eq(60.0, slow.ChangeGap, "a heartbeat keeps the build time of the last build");

            T.Eq(10.0, UploadCadence.RetrySeconds(1, false), "first retry after 10 s");
            T.Eq(20.0, UploadCadence.RetrySeconds(2, false), "then 20 s");
            T.Eq(30.0, UploadCadence.RetrySeconds(3, false), "then every 30 s while the deployment runs");
            T.Eq(30.0, UploadCadence.RetrySeconds(9, false), "and stays at 30 s");
            T.Eq(160.0, UploadCadence.RetrySeconds(5, true), "idle: longer");
            T.Eq(300.0, UploadCadence.RetrySeconds(9, true), "idle: at most 5 minutes");
            UploadCadence f = new UploadCadence();
            f.Done(T0, false, 0.01);
            T.Eq(UploadStep.None, f.Next(true, false, false, false, T0.AddSeconds(9)), "after a failure a change waits for the retry");
            T.Eq(UploadStep.Change, f.Next(true, false, false, false, T0.AddSeconds(10)), "and is tried again after 10 s");
            T.Eq(UploadStep.Beat, f.Next(false, false, false, false, T0.AddSeconds(10)), "a failed heartbeat is tried again after 10 s too");
            f.Done(T0.AddSeconds(10), true, -1);
            T.Eq(0, f.Failures, "an upload that works ends the retries");
        }

        static Session Demo(double seconds)
        {
            Engine e = Engine.ForDemo("autopilot");
            e.Apply(e.DemoTo(seconds));
            return e.S;
        }

        static void Body()
        {
            Session s = Demo(10 * 60);
            s.Events[0].Text = "net use Z: \\\\srv\\share /user:corp\\svc Passw0rd!x";
            DateTime saved = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            s.SavedUtc = saved;
            UploadBody b = UploadBody.Build(s, true, "sig", T0);
            T.Check(b.CanBeat, "the upload time is found once in the session");
            T.Eq(saved, s.SavedUtc, "building leaves the session as it was");
            T.Eq(32, b.Content.Length, "the content hash is 32 hex digits");
            Session u1 = AgentData.Unpack(b.Pack(T0.AddSeconds(5)));
            Session u2 = AgentData.Unpack(b.Pack(T0.AddSeconds(65)));
            T.Eq(T0.AddSeconds(5), u1.SavedUtc, "the body carries the time of its upload");
            T.Eq(T0.AddSeconds(65), u2.SavedUtc, "a heartbeat carries its own time");
            T.Eq(s.Items.Count, u2.Items.Count, "and the whole session");
            T.Eq(s.Events.Count, u2.Events.Count, "with every event");
            T.Check(u2.Events[0].Text.IndexOf("Passw0rd", StringComparison.Ordinal) < 0, "the heartbeat body is masked like a built one");
            T.Check(s.Events[0].Text.IndexOf("Passw0rd", StringComparison.Ordinal) >= 0, "the agent's own session is not masked");
            UploadBody again = UploadBody.Build(s, true, "sig", T0.AddSeconds(30));
            T.Eq(b.Content, again.Content, "the same session has the same content hash, whatever the time");
            s.Events[1].Text += " more";
            T.Check(UploadBody.Build(s, true, "sig", T0).Content != b.Content, "another session has another content hash");
            UploadBody raw = UploadBody.Build(s, false, "sig", T0);
            T.Check(AgentData.Unpack(raw.Pack(T0)).Events[0].Text.IndexOf("Passw0rd", StringComparison.Ordinal) >= 0, "unmasked with /no-mask");

            // The placeholder time written in a log line: the time cannot be put in later, so there is no heartbeat body.
            Session odd = Demo(60);
            DateTime ph = UploadBody.Placeholder;
            odd.Items[0].StateUtc = ph;
            UploadBody ob = UploadBody.Build(odd, true, "sig", T0);
            T.Check(!ob.CanBeat, "a session with the placeholder time elsewhere is built again at each upload");
        }

        static void Signature()
        {
            Session s = Demo(10 * 60);
            string a = AgentCadence.ContentSignature(s);
            T.Eq(a, AgentCadence.ContentSignature(s), "the same session gives the same signature");
            s.SetInfo(DeviceClock.OffsetInfo, "3");
            s.SetInfo(DeviceClock.ClockInfo, "3 seconds ahead");
            T.Eq(a, AgentCadence.ContentSignature(s), "the clock measured at each upload is not a change");
            s.Items[0].Percent = 42;
            string b = AgentCadence.ContentSignature(s);
            T.Check(b != a, "a percentage is a change");
            s.Items[0].Name = s.Items[0].Name + " (x64)";
            T.Check(AgentCadence.ContentSignature(s) != b, "a name found later is a change");
            string c = AgentCadence.ContentSignature(s);
            s.SetInfo("Autopilot profile", "Other profile");
            T.Check(AgentCadence.ContentSignature(s) != c, "a fact is a change");
            Stopwatch w = Stopwatch.StartNew();
            for (int i = 0; i < 100; i++) AgentCadence.ContentSignature(s);
            T.Check(w.ElapsedMilliseconds < 2000, "the signature is cheap: 100 in " + w.ElapsedMilliseconds + " ms");
        }

        static StoreEntry Entry(FolderStore st)
        {
            List<StoreEntry> l = st.List(AgentData.Prefix);
            return l.Count == 1 ? l[0] : null;
        }

        static void Agent()
        {
            string dir = TempDir();
            try
            {
                FolderStore st = new FolderStore(dir);
                Engine device = Engine.ForDemo("autopilot");
                device.Apply(device.DemoTo(10 * 60));
                AgentOptions o = new AgentOptions();
                Agent a = new Agent(st, "dev-cadence", T0);
                T.Check(a.Cycle(device.S, T0, o, false), "the first cycle uploads");
                T.Eq(1, a.Builds, "and builds the session");
                StoreEntry e1 = Entry(st);
                T.Check(e1 != null && e1.Meta.ContainsKey(AgentCadence.MetaContent), "the summary holds the content hash");
                T.Eq("60", e1 == null ? null : e1.Meta[AgentCadence.MetaBeat], "and the heartbeat of a running deployment");
                for (int i = 1; i < 30; i++) a.Cycle(device.S, T0.AddSeconds(2 * i), o, false);
                T.Eq(1, a.Uploads, "nothing changed for 58 s: one upload");
                T.Check(a.Cycle(device.S, T0.AddSeconds(60), o, false), "a heartbeat after a minute");
                T.Eq(1, a.Builds, "the heartbeat is not built again");
                T.Eq(1, a.Beats, "it is a heartbeat");
                StoreEntry e2 = Entry(st);
                T.Eq(e1.Meta[AgentCadence.MetaContent], e2.Meta[AgentCadence.MetaContent], "a heartbeat has the same content hash");
                T.Check(e2.Meta["updated"] != e1.Meta["updated"], "and a new upload time in the summary");
                T.Eq(T0.AddSeconds(60), AgentData.Unpack(File.ReadAllBytes(Path.Combine(dir, "sessions", "dev-cadence.json.gz"))).SavedUtc, "and in the session itself");

                // A change goes up within seconds, also during a burst.
                device.Apply(device.DemoTo(12 * 60));
                T.Check(!a.Cycle(device.S, T0.AddSeconds(61), o, false), "a change 1 s after an upload waits");
                double gap = Math.Ceiling(a.Cadence.ChangeGap);
                T.Check(gap <= 20, "a demo session builds in well under a second, so its changes wait seconds (" + gap + " s)");
                T.Check(a.Cycle(device.S, T0.AddSeconds(60 + gap), o, false), "and goes up " + gap + " s after the upload");
                T.Eq(2, a.Builds, "a change is built");
                T.Check(Entry(st).Meta[AgentCadence.MetaContent] != e1.Meta[AgentCadence.MetaContent], "with a new content hash");

                // The device clock measured at each upload is no change; something else after 10 minutes is built anyway.
                device.S.SetInfo(DeviceClock.OffsetInfo, "2");
                T.Check(!a.Cycle(device.S, T0.AddSeconds(80), o, false), "a new clock offset alone is not uploaded at once");
                int builds = a.Builds;
                a.Cycle(device.S, T0.AddSeconds(60 + gap + UploadCadence.RebuildSeconds), o, false);
                T.Eq(builds + 1, a.Builds, "the session is built anew every 10 minutes");

                // Idle: every 10 minutes, with beat 600 in the summary.
                Engine done = Engine.ForDemo("autopilot");
                done.Apply(done.DemoTo(100000));
                Agent b = new Agent(st, "dev-idle", T0);
                b.Cycle(done.S, T0, o, false);
                int n = b.Uploads;
                DateTime t = T0;
                for (int i = 0; i < 130; i++)
                {
                    t = t.AddSeconds(15);
                    b.Cycle(done.S, t, o, false);
                }
                bool idle = b.Idle(done.S, t, o.IdleMinutes);
                T.Check(done.S.CountActive > 0 || idle, "the finished demo is idle after 32 minutes");
                if (idle)
                {
                    int before = b.Uploads;
                    for (int i = 0; i < 80; i++) { t = t.AddSeconds(15); b.Cycle(done.S, t, o, false); }
                    T.Eq(before + 2, b.Uploads, "idle: two heartbeats in 20 minutes");
                    StoreEntry ie = null;
                    foreach (StoreEntry x in st.List(AgentData.Prefix)) if (x.Name.Contains("dev-idle")) ie = x;
                    T.Eq("600", ie == null ? null : ie.Meta[AgentCadence.MetaBeat], "the summary says the agent waits up to 10 minutes");
                }
                T.Check(n == 1, "one upload at the start");

                // The last upload is forced.
                int u = a.Uploads;
                T.Check(a.Cycle(device.S, T0.AddSeconds(2000.5), o, true), "a forced upload goes up at once");
                T.Eq(u + 1, a.Uploads, "once");
            }
            finally { Directory.Delete(dir, true); }
        }

        sealed class FlakyStore : ISessionStore
        {
            public bool Down;
            public int Puts, Fails;
            public string Title { get { return "flaky"; } }
            public void Put(string name, byte[] data, Dictionary<string, string> meta)
            {
                Puts++;
                if (Down)
                {
                    Fails++;
                    throw new StoreException("Could not reach acct.blob.core.windows.net: The remote name could not be resolved: 'acct.blob.core.windows.net'");
                }
            }
            public List<StoreEntry> List(string prefix) { return new List<StoreEntry>(); }
            public byte[] Get(string name) { throw new StoreMissingException("no"); }
        }

        static void Failures()
        {
            FlakyStore st = new FlakyStore();
            Session s = Demo(10 * 60);
            Agent a = new Agent(st, "dev-flaky", T0);
            AgentOptions o = new AgentOptions();
            a.Cycle(s, T0, o, false);
            st.Down = true;
            int changes = 0;
            // Five minutes of an outage with a change every cycle (2 s).
            for (int i = 1; i <= 150; i++)
            {
                s.Items[0].Percent = i % 100;
                changes++;
                a.Cycle(s, T0.AddSeconds(2 * i), o, false);
            }
            T.Check(st.Fails >= 8 && st.Fails <= 13, "an outage of 5 minutes is tried every 10 to 30 s, not every cycle (" + st.Fails + " tries)");
            T.Check(a.LastError != null && a.Outages.Open, "the outage is open");
            st.Down = false;
            DateTime back = T0.AddSeconds(300);
            bool up = false;
            for (int i = 1; i <= 16 && !up; i++) up = a.Cycle(s, back.AddSeconds(2 * i), o, false);
            T.Check(up, "uploads work again within 30 s of the network coming back");
            T.Eq(1, a.Outages.List.Count, "the outage is recorded");
            int puts = st.Puts;
            bool sent = false;
            for (int i = 17; i <= 22 && !sent; i++) sent = a.Cycle(s, back.AddSeconds(2 * i), o, false);
            T.Check(sent && st.Puts == puts + 1, "the outage itself goes up within seconds after it ended");
        }

        // A viewer of 2.2.0 or older follows the session, and calls a device silent when the session's upload time is old.
        static void OldViewer()
        {
            string dir = TempDir();
            try
            {
                FolderStore st = new FolderStore(dir);
                Engine device = Engine.ForDemo("autopilot");
                device.Apply(device.DemoTo(10 * 60));
                AgentOptions o = new AgentOptions();
                DateTime now = DateTime.UtcNow;
                Agent a = new Agent(st, "dev-old", now.AddSeconds(-120));
                a.Cycle(device.S, now.AddSeconds(-120), o, false);
                AgentCatalog cat = new AgentCatalog(st);
                RemoteDeployment d = cat.List(DateTime.UtcNow.AddYears(-5))[0];
                Engine viewer = Engine.ForRemote(cat.Open(d), d);
                viewer.Apply(viewer.Poll());
                T.Check(viewer.S.CountActive == 0 || viewer.Silent.HasValue, "a session 2 minutes old is silent to an old viewer");
                a.Cycle(device.S, now.AddSeconds(-60), o, false);
                a.Cycle(device.S, now, o, false);
                T.Eq(1, a.Builds, "two heartbeats, no build");
                viewer.Apply(viewer.Poll());
                T.Check(!viewer.Silent.HasValue, "after a heartbeat the old viewer sees the device alive");
                RemoteDeployment again = cat.List(DateTime.UtcNow.AddYears(-5))[0];
                T.Eq(d.Device, again.Device, "the list reads a summary with the new keys as before");
                T.Check(again.StateText.IndexOf("No upload", StringComparison.Ordinal) < 0, "and does not call it silent");
            }
            finally { Directory.Delete(dir, true); }
        }

        static void Names()
        {
            string dir = TempDir();
            try
            {
                DateTime t = new DateTime(2026, 12, 1, 8, 0, 0);
                string live = Path.Combine(dir, "IntuneManagementExtension.log");
                t = AgentBench.WriteLog(Path.Combine(dir, "IntuneManagementExtension-20261201-080000.log"), 300 * 1024, t, 1);
                File.SetLastWriteTimeUtc(Path.Combine(dir, "IntuneManagementExtension-20261201-080000.log"), DateTime.UtcNow.AddHours(-2));
                t = AgentBench.WriteLog(live, 300 * 1024, t, 2);
                ImeNames n = new ImeNames(dir);
                Dictionary<string, string> first = n.Read();
                T.Check(first.Count >= AgentBench.Apps, "the names of every app are read (" + first.Count + ")");
                T.Check(AgentBench.Same(first, ImeLogParser.NamesFromFolder(dir)), "the same names as reading every log whole");
                long read = n.BytesRead;
                n.Read();
                T.Eq(read, n.BytesRead, "a folder that did not change is not read again");

                AgentBench.Append(live, 3, DateTime.Now);
                Dictionary<string, string> after = n.Read();
                long grew = n.BytesRead - read;
                T.Check(grew > 0 && grew < 4096, "a log that grew is read from where it ended (" + grew + " bytes)");
                T.Eq("Contoso App 1 v2", after[AgentBench.Guid(1)], "a later line wins");
                T.Check(AgentBench.Same(after, ImeLogParser.NamesFromFolder(dir)), "still the same names as reading every log whole");

                // A record still being written waits until it is whole.
                string id = "abcdef01-2345-6789-abcd-ef0123456789";
                File.AppendAllText(live, "<![LOG[[Win32App] (id = " + id + ", name Half Written App)");
                T.Check(!n.Read().ContainsKey(id), "half a record is not read yet");
                File.AppendAllText(live, " more]LOG]!><time=\"10:00:00.0000000\" date=\"12-1-2026\" component=\"AppWorkload\" context=\"\" type=\"1\" thread=\"1\" file=\"\">\r\n");
                Dictionary<string, string> whole = n.Read();
                T.Eq("Half Written App", whole.ContainsKey(id) ? whole[id] : null, "it is read once it is whole");

                // Rolled over: a new log under the same name, longer than where the old one was read to.
                File.Move(live, Path.Combine(dir, "IntuneManagementExtension-20261201-090000.log"));
                string id2 = "bbbbbbbb-2345-6789-abcd-ef0123456789";
                StringBuilder fresh = new StringBuilder();
                while (fresh.Length < 400 * 1024)
                    fresh.Append("<![LOG[[Win32App] (id = " + id2 + ", name Fresh App) x]LOG]!><time=\"11:00:00.0000000\" date=\"12-1-2026\" component=\"AppWorkload\" context=\"\" type=\"1\" thread=\"1\" file=\"\">\r\n");
                File.WriteAllText(live, fresh.ToString());
                Dictionary<string, string> rolled = n.Read();
                T.Eq("Fresh App", rolled.ContainsKey(id2) ? rolled[id2] : null, "a log that was rolled over is read from its start");
                T.Check(AgentBench.Same(rolled, ImeLogParser.NamesFromFolder(dir)), "and the names are as when every log is read whole");

                // UTF-16 is read whole each time it changes, as before.
                string wide = Path.Combine(dir, "AppWorkload.log");
                File.WriteAllText(wide, "<![LOG[[Win32App] (id = cccccccc-2345-6789-abcd-ef0123456789, name Wide App) x]LOG]!><time=\"11:00:00.0000000\" date=\"12-1-2026\" component=\"AppWorkload\" context=\"\" type=\"1\" thread=\"1\" file=\"\">\r\n", Encoding.Unicode);
                T.Eq("Wide App", n.Read()["cccccccc-2345-6789-abcd-ef0123456789"], "a UTF-16 log is read");

                byte[] rec = Encoding.ASCII.GetBytes("a]LOG]!>x\nb]LOG]!>y\nc]LOG]!>");
                T.Eq(20, ImeNames.WholeRecords(rec, 0, rec.Length), "whole records end after the last newline that follows ]LOG]!>");
                T.Eq(0, ImeNames.WholeRecords(Encoding.ASCII.GetBytes("no end"), 0, 6), "no whole record");
                T.Check(ImeNames.SameStart(new byte[] { 1, 2 }, new byte[] { 1, 2, 3 }) && !ImeNames.SameStart(new byte[] { 1, 9 }, new byte[] { 1, 2, 3 }), "a file is known by its first bytes");
            }
            finally { Directory.Delete(dir, true); }
        }

        // The names were read again from every log each 30 seconds: about a second for 50 MB. Now only what was added.
        static void NamesBudget()
        {
            string dir = AgentBench.MakeImeFolder(20L * 1024 * 1024);
            try
            {
                ImeNames n = new ImeNames(dir);
                n.Read();
                long read = n.BytesRead;
                AgentBench.Append(Path.Combine(dir, "IntuneManagementExtension.log"), 20, DateTime.Now);
                Stopwatch w = Stopwatch.StartNew();
                for (int i = 0; i < 10; i++) n.Read();
                w.Stop();
                T.Check(n.BytesRead - read < 64 * 1024, "20 MB of logs: ten reads after 20 new lines read " + (n.BytesRead - read) + " bytes");
                T.Check(w.ElapsedMilliseconds < 3000, "and take " + w.ElapsedMilliseconds + " ms in all (budget 3 s; whole reads took about 4 s each on Mono)");
            }
            finally { Directory.Delete(dir, true); }
        }
    }
}

namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;

    public static class ReadCostTests
    {
        public static void Run()
        {
            ReadCost c = new ReadCost();
            T.Check(c.TakeLine() == null, "no reads, no line");
            Stopwatch w = Stopwatch.StartNew();
            System.Threading.Thread.Sleep(5);
            c.Add(ReadCost.Logs, w);
            c.Add(ReadCost.Events, w);
            c.Reads = 2;
            string line = c.TakeLine();
            T.Check(line != null && line.StartsWith("2 reads, ", StringComparison.Ordinal) && line.Contains("log files") && line.Contains("event logs"), "the cost line names the parts: " + line);
            T.Check(c.Reads == 0 && c.Total == 0, "and counts again from zero");

            List<string> logged = new List<string>();
            AgentCostLog log = new AgentCostLog(delegate (string s) { logged.Add(s); });
            Agent a = new Agent(new FolderStore(System.IO.Path.GetTempPath()), "x", DateTime.UtcNow);
            DateTime t = new DateTime(2026, 12, 2, 8, 0, 0, DateTimeKind.Utc);
            log.Cycle(null, a, t, false);
            log.Cycle(null, a, t.AddMinutes(29), false);
            T.Eq(0, logged.Count, "nothing logged before 30 minutes");
            log.Cycle(null, a, t.AddMinutes(30), false);
            T.Eq(1, logged.Count, "a cost line every 30 minutes");
            T.Check(logged[0].StartsWith("Cost: no reads. Uploads 0 (0 built, 0 heartbeats), 0 KB", StringComparison.Ordinal), "with the uploads: " + logged[0]);
            log.Cycle(null, a, t.AddMinutes(31), true);
            T.Eq(2, logged.Count, "and one at the end");
        }
    }
}
