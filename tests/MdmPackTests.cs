namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.IO.Compression;
    using System.Security.Cryptography;
    using System.Text;

    // The MDM pack: when the agent sends it, what is in it, how it is turned off, and what the viewer does with it.
    public static class MdmPackTests
    {
        static readonly DateTime T0 = new DateTime(2026, 12, 6, 9, 0, 0, DateTimeKind.Utc);
        const string Sid = "5b2f0c9e81a14d6f9e3c7a1b2d4e6f80";

        sealed class MemStore : ISessionStore
        {
            public readonly Dictionary<string, byte[]> Files = new Dictionary<string, byte[]>();
            public int Puts;
            public bool Fail;
            public string Title { get { return "memory"; } }
            public void Put(string name, byte[] data, Dictionary<string, string> meta)
            {
                if (Fail) throw new StoreException("The network is down.");
                Puts++;
                Files[name] = data;
            }
            public List<StoreEntry> List(string prefix)
            {
                List<StoreEntry> l = new List<StoreEntry>();
                foreach (string n in Files.Keys)
                    if (n.StartsWith(prefix, StringComparison.Ordinal)) { StoreEntry e = new StoreEntry(); e.Name = n; e.Size = Files[n].Length; l.Add(e); }
                return l;
            }
            public byte[] Get(string name)
            {
                byte[] b;
                if (!Files.TryGetValue(name, out b)) throw new StoreMissingException("Not there.");
                return b;
            }
        }

        // Writes small files where wevtutil and PolicyVice would, and records what was asked.
        sealed class FakeTools : IMdmPackTools
        {
            public readonly List<string> Calls = new List<string>();
            public string SnapshotProblem;
            public bool SnapshotLater = true;
            public bool ExportFails;
            public int Stops;
            // Holds the collection until Stop, as a program that hangs.
            public System.Threading.ManualResetEvent Hang;
            public long AdminBytes = 3000;
            public void Export(string channel, string file, DateTime? sinceUtc)
            {
                lock (Calls) Calls.Add("wevtutil.exe " + MdmPack.ExportArguments(channel, file, sinceUtc));
                if (ExportFails) throw new IOException("wevtutil.exe ended with code 15007: The specified channel could not be found.");
                long n = channel == MdmPack.AdminChannel ? AdminBytes : 2000;
                using (FileStream f = File.Create(file))
                {
                    byte[] block = new byte[64 * 1024];
                    for (int k = 0; k < block.Length; k++) block[k] = (byte)(k * 31 + 7);
                    for (long left = n; left > 0; left -= block.Length) f.Write(block, 0, (int)Math.Min(left, block.Length));
                }
            }
            public string Snapshot(string file, out string tool, out bool later)
            {
                tool = "PolicyVice 2.2.0";
                later = false;
                lock (Calls) Calls.Add("PolicyVice.exe " + MdmPack.SnapshotArguments(file));
                if (Hang != null) Hang.WaitOne(30000);
                if (SnapshotProblem != null) { later = SnapshotLater; return SnapshotProblem; }
                File.WriteAllText(file, "{\"Tool\":\"PolicyVice\",\"Computer\":\"CONTOSO-LT0417\",\"Settings\":[]}");
                return null;
            }
            public void Stop()
            {
                Stops++;
                if (Hang != null) Hang.Set();
            }
        }

        static string TempDir()
        {
            string d = Path.Combine(Path.GetTempPath(), "trackvice-mdmpack-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(d);
            return d;
        }

        public static void Run()
        {
            Names();
            Counting();
            Trigger();
            Remembered();
            OffSwitch();
            NoSnapshot();
            Sizes();
            Info();
            Viewer();
            Download();
            Diagnostics();
            PolicyViceOnDevice();
            Scripts();
            Demo();
            Sessions();
            Central();
            CentralPublish();
            SnapshotAgain();
            FromDiagnostics();
            GiveUp();
            Versions();
        }

        static Session WithErrors(int n, DateTime first)
        {
            Session s = new Session();
            s.Computer = "CONTOSO-LT0417";
            s.AppVersion = "2.6.0";
            Item i = new Item();
            i.Key = "app:1";
            i.StartUtc = first.AddMinutes(-30);
            s.Items.Add(i);
            AddErrors(s, n, first);
            return s;
        }

        static void AddErrors(Session s, int n, DateTime first)
        {
            int had = 0;
            foreach (TEvent e in s.Events) if (e.Source == "MDM") had++;
            for (int k = 0; k < n; k++)
                s.Events.Add(new TEvent { TimeUtc = first.AddSeconds(had + k), Source = "MDM", Severity = 2, Text = "Event 404: MDM ConfigurationManager: Command failure status." });
            s.Findings.Clear();
            if (had + n > 0) s.Findings.Add(new Finding { Kind = FindingKinds.MdmErrors, Severity = 1, TimeUtc = first });
        }

        static Dictionary<string, byte[]> Unzip(byte[] zip)
        {
            Dictionary<string, byte[]> d = new Dictionary<string, byte[]>();
            using (ZipArchive a = new ZipArchive(new MemoryStream(zip), ZipArchiveMode.Read))
                foreach (ZipArchiveEntry e in a.Entries)
                    using (Stream s = e.Open())
                    using (MemoryStream m = new MemoryStream())
                    {
                        s.CopyTo(m);
                        d[e.FullName] = m.ToArray();
                    }
            return d;
        }

        static string Text(byte[] b)
        {
            return Encoding.UTF8.GetString(b);
        }

        static AgentMdmPack Pack(MemStore store, FakeTools tools, string state, string tmp, List<string> log)
        {
            AgentMdmPack p = new AgentMdmPack(store, Sid, tools == null ? null : new MdmPackMaker(tools, tmp), state, delegate (string x) { log.Add(x); });
            p.Background = false;
            return p;
        }

        static void Names()
        {
            T.Eq("logs/" + Sid + "-mdm.zip", MdmPack.BlobName(Sid), "MDM pack: the pack goes beside the session's logs");
            T.Eq("sessions/" + Sid + "-mdm.json.gz", MdmPack.Key(Sid), "MDM pack: the key the viewer downloads it by");
            T.Eq(MdmPack.BlobName(Sid), LogBundle.NameFor(MdmPack.Key(Sid)), "MDM pack: the key maps to the pack as a session maps to its logs");
            T.Eq("logs/a_b-mdm.zip", MdmPack.BlobName("a/b"), "MDM pack: a session id cannot add a folder");
            T.Eq(LogViceLink.MdmAdmin, MdmPack.AdminPath, "MDM pack: the index names the Admin log as LogVice names the channel");
            T.Eq(LogViceLink.MdmOperational, MdmPack.OperationalPath, "MDM pack: and the Operational log");
            string file = @"C:\Program Files\TrackVice Agent\diagnostics-tmp\x\mdm-admin.evtx";
            T.Eq("epl \"Microsoft-Windows-DeviceManagement-Enterprise-Diagnostics-Provider/Admin\" \"" + file + "\" \"/q:*[System[TimeCreated[@SystemTime>='2026-12-06T08:00:00.000Z']]]\" /ow:true",
                MdmPack.ExportArguments(MdmPack.AdminChannel, file, T0.AddHours(-1)), "MDM pack: wevtutil exports the channel since the time");
            T.Eq("epl \"" + MdmPack.OperationalChannel + "\" \"" + file + "\" /ow:true", MdmPack.ExportArguments(MdmPack.OperationalChannel, file, null), "MDM pack: without a time the whole channel");
            bool threw = false;
            try { MdmPack.ExportArguments("Security", file, null); } catch (ArgumentException) { threw = true; }
            T.Check(threw, "MDM pack: no other channel is ever exported");
            threw = false;
            try { MdmPack.ExportArguments(MdmPack.AdminChannel, "a\" & calc & \"", null); } catch (ArgumentException) { threw = true; }
            T.Check(threw, "MDM pack: a file name with a quote is never put on a command line");
            T.Eq("/snapshot \"C:\\x\\policyvice-snapshot.json\"", MdmPack.SnapshotArguments(@"C:\x\policyvice-snapshot.json"), "MDM pack: PolicyVice /snapshot <file>");
            T.Check(MdmPack.SnapshotSaved(0) && MdmPack.SnapshotSaved(2) && !MdmPack.SnapshotSaved(1), "MDM pack: PolicyVice exit codes 0 and 2 saved the snapshot, 1 did not");
        }

        static void Counting()
        {
            Session none = new Session();
            T.Eq(0, MdmPack.Errors(none), "MDM pack: no finding, no errors");
            none.Events.Add(new TEvent { TimeUtc = T0, Source = "MDM", Severity = 2, Text = "x" });
            T.Eq(0, MdmPack.Errors(none), "MDM pack: an MDM error without the finding does not count yet");
            Session s = WithErrors(3, T0);
            T.Eq(3, MdmPack.Errors(s), "MDM pack: the MDM errors of the finding are counted");
            s.Events.Add(new TEvent { TimeUtc = T0, Source = "MDM", Severity = 1, Text = "a warning" });
            T.Eq(3, MdmPack.Errors(s), "MDM pack: warnings are not errors");
            T.Eq(T0.AddMinutes(-30).AddHours(-1), MdmPack.Since(s), "MDM pack: events from an hour before the session started");
            Session late = new Session();
            AddErrors(late, 1, T0);
            T.Eq(T0.AddHours(-1), MdmPack.Since(late), "MDM pack: or an hour before the first MDM error");
            T.Eq(null, MdmPack.Since(new Session()), "MDM pack: no times at all, the whole channel");
        }

        static void Trigger()
        {
            string tmp = TempDir();
            try
            {
                MemStore store = new MemStore();
                FakeTools tools = new FakeTools();
                List<string> log = new List<string>();
                AgentMdmPack p = Pack(store, tools, null, tmp, log);
                Session s = WithErrors(0, T0);
                T.Check(!p.Cycle(s, T0), "MDM pack: no MDM errors, nothing is sent");
                T.Eq(0, tools.Calls.Count, "MDM pack: and nothing is started");

                AddErrors(s, 2, T0);
                T.Check(!p.Cycle(s, T0.AddSeconds(5)), "MDM pack: the first errors wait a minute for the rest of the burst");
                T.Check(!p.Cycle(s, T0.AddSeconds(50)), "MDM pack: still waiting");
                T.Check(p.Cycle(s, T0.AddSeconds(70)), "MDM pack: sent once the burst is over");
                T.Eq(1, store.Puts, "MDM pack: one upload");
                T.Check(store.Files.ContainsKey(MdmPack.BlobName(Sid)), "MDM pack: under its own name");
                T.Eq(3, tools.Calls.Count, "MDM pack: wevtutil twice and PolicyVice once, nothing else");
                foreach (string c in tools.Calls) T.Check(c.StartsWith("wevtutil.exe epl \"Microsoft-Windows-DeviceManagement-Enterprise-Diagnostics-Provider/") || c.StartsWith("PolicyVice.exe /snapshot "), "MDM pack: only the two programs: " + c);

                Dictionary<string, byte[]> zip = Unzip(store.Files[MdmPack.BlobName(Sid)]);
                List<string> names = new List<string>(zip.Keys);
                names.Sort(StringComparer.Ordinal);
                T.Eq("mdm-admin.evtx|mdm-operational.evtx|mdm-pack-notes.txt|policyvice-snapshot.json|trackvice-paths.txt", string.Join("|", names.ToArray()), "MDM pack: the files in the zip");
                string index = Text(zip[LogBundle.IndexName]);
                T.Check(index.Contains("mdm-admin.evtx\t" + LogViceLink.MdmAdmin + "\r\n") && index.Contains("mdm-operational.evtx\t" + LogViceLink.MdmOperational + "\r\n") && index.Contains("policyvice-snapshot.json\t" + MdmPack.SnapshotPath + "\r\n"), "MDM pack: the index names each file by what it is: " + index);
                string notes = Text(zip[MdmPack.NotesName]);
                T.Check(notes.Contains("MDM errors in the session: 2") && notes.Contains("PolicyVice 2.2.0 /snapshot") && notes.Contains(MdmPack.NotMasked), "MDM pack: the notes say what is in it and that nothing in it is masked: " + notes);
                T.Eq(3000, zip[MdmPack.AdminName].Length, "MDM pack: the event log as wevtutil wrote it");
                T.Check(!Directory.Exists(tmp) || Directory.GetDirectories(tmp).Length == 0, "MDM pack: the work folder is deleted");

                T.Check(!p.Cycle(s, T0.AddMinutes(5)), "MDM pack: the same errors do not send it again");
                AddErrors(s, 1, T0.AddMinutes(8));
                T.Check(!p.Cycle(s, T0.AddMinutes(10)), "MDM pack: new errors within 30 minutes wait");
                T.Check(!p.Cycle(s, T0.AddMinutes(30)), "MDM pack: still within 30 minutes of the first");
                T.Check(p.Cycle(s, T0.AddMinutes(31.5)), "MDM pack: new errors after 30 minutes send it again");
                T.Eq(2, store.Puts, "MDM pack: two uploads");
                T.Eq(3, p.Sent, "MDM pack: it remembers how many errors it sent");

                p.Stamp(s);
                List<MdmPackEntry> info = MdmPackInfo.Of(s);
                T.Eq(2, info.Count, "MDM pack: the session lists both packs");
                T.Check(info[1].From == MdmPackInfo.FromPack && info[1].Admin && info[1].Operational && info[1].Snapshot && info[1].Errors == 3, "MDM pack: with what each holds");
                // The session goes up masked and packed.
                Session up = AgentData.Unpack(AgentData.Pack(Secrets.MaskedCopy(s)));
                T.Eq(2, MdmPackInfo.Of(up).Count, "MDM pack: the list survives masking and packing");
                T.Check(AgentVersions.IsKey(MdmPackInfo.InfoKey), "MDM pack: the list is not shown as device information");

                // A failed upload is tried again after the gap, not at every cycle.
                AddErrors(s, 1, T0.AddMinutes(40));
                store.Fail = true;
                T.Check(!p.Cycle(s, T0.AddMinutes(69)), "MDM pack: new errors settle first");
                T.Check(!p.Cycle(s, T0.AddMinutes(70.5)), "MDM pack: a failed upload says so");
                T.Check(log.Exists(delegate (string l) { return l.StartsWith("MDM pack not uploaded: The network is down."); }), "MDM pack: and logs why");
                store.Fail = false;
                T.Check(!p.Cycle(s, T0.AddMinutes(75)), "MDM pack: not tried again at once");
                T.Check(p.Cycle(s, T0.AddMinutes(101)), "MDM pack: tried again after 30 minutes");

                // A clock set back does not hold it back for days.
                AddErrors(s, 1, T0.AddMinutes(110));
                T.Check(!p.Cycle(s, T0.AddMinutes(111)), "MDM pack: settles first");
                T.Check(p.Cycle(s, T0.AddDays(-2).AddMinutes(2)) || p.Cycle(s, T0.AddDays(-2).AddMinutes(4)), "MDM pack: a clock set back two days does not stop it");

                // At most MaxPacks in a session.
                MemStore many = new MemStore();
                AgentMdmPack q = Pack(many, new FakeTools(), null, tmp, log);
                Session m = WithErrors(1, T0);
                DateTime t = T0;
                for (int k = 0; k < MdmPack.MaxPacks + 3; k++)
                {
                    q.Cycle(m, t);
                    q.Cycle(m, t.AddMinutes(2));
                    AddErrors(m, 1, t.AddMinutes(3));
                    t = t.AddMinutes(31);
                }
                T.Eq(MdmPack.MaxPacks, many.Puts, "MDM pack: at most " + MdmPack.MaxPacks + " packs in a session");
            }
            finally
            {
                try { Directory.Delete(tmp, true); } catch (Exception) { }
            }
        }

        // The same errors, read again after a restart, do not send it again.
        static void Remembered()
        {
            string tmp = TempDir();
            string state = Path.Combine(tmp, AgentMdmPack.StateFile);
            try
            {
                MemStore store = new MemStore();
                List<string> log = new List<string>();
                AgentMdmPack p = Pack(store, new FakeTools(), state, tmp, log);
                Session s = WithErrors(4, T0);
                p.Cycle(s, T0);
                T.Check(p.Cycle(s, T0.AddMinutes(2)), "MDM pack: sent before the restart");
                AgentMdmPack again = Pack(store, new FakeTools(), state, tmp, log);
                T.Eq(4, again.Sent, "MDM pack: after a restart it knows what it sent");
                T.Eq(1, again.Entries.Count, "MDM pack: and the pack it sent, for the session");
                T.Check(!again.Cycle(s, T0.AddMinutes(3)) && !again.Cycle(s, T0.AddMinutes(50)), "MDM pack: the same errors read again after a restart send nothing");
                AddErrors(s, 1, T0.AddMinutes(10));
                again.Cycle(s, T0.AddMinutes(11));
                T.Check(!again.Cycle(s, T0.AddMinutes(13)), "MDM pack: the gap is remembered over a restart too");
                T.Check(again.Cycle(s, T0.AddMinutes(33)), "MDM pack: and it sends again after it");
                File.WriteAllText(state, "sent x\nnonsense\nentry |||\n");
                AgentMdmPack broken = Pack(store, new FakeTools(), state, tmp, log);
                T.Eq(0, broken.Sent, "MDM pack: a state file it cannot read starts from nothing");
            }
            finally
            {
                try { Directory.Delete(tmp, true); } catch (Exception) { }
            }
        }

        static void OffSwitch()
        {
            string tmp = TempDir();
            try
            {
                MemStore store = new MemStore();
                List<string> log = new List<string>();
                AgentMdmPack off = Pack(store, null, null, tmp, log);
                T.Check(off.IsOff, "MDM pack off: no collector");
                Session s = WithErrors(5, T0);
                for (int k = 0; k < 5; k++) off.Cycle(s, T0.AddMinutes(k * 40));
                T.Eq(0, store.Puts, "MDM pack off: nothing is uploaded");
                off.Stamp(s);
                T.Check(MdmPackInfo.IsOff(s), "MDM pack off: the session says it is off");
                T.Eq(0, MdmPackInfo.Of(s).Count, "MDM pack off: and lists no pack");
                AgentOptions o = new AgentOptions();
                T.Check(o.MdmPack, "MDM pack: on by default");
                T.Check(o.Flag("/no-mdm-pack") && !o.MdmPack, "MDM pack off: /no-mdm-pack on the command line turns it off");
                T.Check(new AgentOptions().Flag("--NO-MDM-PACK"), "MDM pack off: the switch is read as the others, without case");
                T.Check(!new AgentOptions().Flag("/no-mdm") && !new AgentOptions().Flag("/mdm-pack"), "MDM pack off: other words are not the switch");
                Dictionary<string, string> saved = o.Saved();
                T.Eq("0", saved["MdmPack"], "MDM pack off: /agent-install writes MdmPack = 0 under the agent's key");
                T.Eq(null, new AgentOptions().Saved()["MdmPack"], "MDM pack on: /agent-install deletes the value");
                AgentOptions back = new AgentOptions();
                back.ReadSaved(delegate (string name) { string v; return saved.TryGetValue(name, out v) ? v : null; });
                T.Check(!back.MdmPack && back.Mask && !back.RawLogs, "MDM pack off: the installed agent reads MdmPack = 0 back at its start, and nothing else changes");
                AgentOptions on = new AgentOptions();
                on.ReadSaved(delegate (string name) { return name == "MdmPack" ? "1" : null; });
                T.Check(on.MdmPack, "MDM pack: any other value under the key leaves it on");
                AgentOptions masks = new AgentOptions();
                masks.Flag("no-mask");
                masks.Flag("raw-logs");
                AgentOptions mback = new AgentOptions();
                Dictionary<string, string> ms = masks.Saved();
                mback.ReadSaved(delegate (string name) { string v; return ms.TryGetValue(name, out v) ? v : null; });
                T.Check(!mback.Mask && mback.RawLogs && mback.MdmPack, "agent options: /no-mask and /raw-logs go the same way as before");
            }
            finally
            {
                try { Directory.Delete(tmp, true); } catch (Exception) { }
            }
        }

        static void NoSnapshot()
        {
            string tmp = TempDir();
            try
            {
                MemStore store = new MemStore();
                FakeTools tools = new FakeTools();
                tools.SnapshotProblem = "PolicyVice could not be downloaded: GitHub could not be reached.";
                List<string> log = new List<string>();
                AgentMdmPack p = Pack(store, tools, null, tmp, log);
                Session s = WithErrors(2, T0);
                p.Cycle(s, T0);
                T.Check(p.Cycle(s, T0.AddMinutes(2)), "MDM pack: goes without the snapshot");
                Dictionary<string, byte[]> zip = Unzip(store.Files[MdmPack.BlobName(Sid)]);
                T.Check(zip.ContainsKey(MdmPack.AdminName) && !zip.ContainsKey(MdmPack.SnapshotName), "MDM pack: the event logs are in, the snapshot is not");
                T.Check(Text(zip[MdmPack.NotesName]).Contains("No PolicyVice snapshot: PolicyVice could not be downloaded: GitHub could not be reached."), "MDM pack: the notes say why");
                p.Stamp(s);
                MdmPackEntry e = MdmPackInfo.Newest(s, false);
                T.Check(e != null && e.Events && !e.Snapshot && e.Note.Contains("GitHub could not be reached"), "MDM pack: the session says why there is no snapshot");
                T.Eq(null, MdmPackInfo.Newest(s, true), "MDM pack: no pack with a snapshot");

                // Neither event log nor snapshot: nothing goes up.
                MemStore empty = new MemStore();
                FakeTools bad = new FakeTools();
                bad.ExportFails = true;
                bad.SnapshotProblem = "PolicyVice.exe /snapshot ended with code 1.";
                AgentMdmPack q = Pack(empty, bad, null, tmp, log);
                q.Cycle(s, T0);
                T.Check(!q.Cycle(s, T0.AddMinutes(2)), "MDM pack: nothing collected, nothing sent");
                T.Eq(0, empty.Puts, "MDM pack: no empty zip");
                T.Check(log.Exists(delegate (string l) { return l.StartsWith("MDM pack not uploaded: nothing could be collected.") && l.Contains("15007"); }), "MDM pack: the log says why");
            }
            finally
            {
                try { Directory.Delete(tmp, true); } catch (Exception) { }
            }
        }

        static byte[] Noise(int n, int seed)
        {
            byte[] b = new byte[n];
            new Random(seed).NextBytes(b);
            return b;
        }

        static void Sizes()
        {
            // An event log above its limit is left out with a note.
            string tmp = TempDir();
            try
            {
                FakeTools big = new FakeTools();
                big.AdminBytes = MdmPack.MaxEvtxBytes + 1;
                MdmPackParts parts = new MdmPackMaker(big, tmp).Collect(null);
                T.Check(!parts.Admin && parts.Operational && parts.Snapshot, "MDM pack: an event log above " + (MdmPack.MaxEvtxBytes / (1024 * 1024)) + " MB is left out");
                T.Check(parts.Notes.Exists(delegate (string n) { return n.StartsWith("mdm-admin.evtx was left out"); }), "MDM pack: with a note");
            }
            finally
            {
                try { Directory.Delete(tmp, true); } catch (Exception) { }
            }

            // The zip stays under its limit: the Operational log goes first, then the snapshot.
            MdmPackParts p = new MdmPackParts();
            p.Admin = p.Operational = p.Snapshot = true;
            p.Files.Add(new KeyValuePair<string, byte[]>(MdmPack.AdminName, Noise(7 * 1024 * 1024, 1)));
            p.Files.Add(new KeyValuePair<string, byte[]>(MdmPack.OperationalName, Noise(7 * 1024 * 1024, 2)));
            p.Files.Add(new KeyValuePair<string, byte[]>(MdmPack.SnapshotName, Noise(4 * 1024 * 1024, 3)));
            List<string> left;
            byte[] zip = MdmPack.Build(p, 3, T0, out left);
            T.Check(zip != null && zip.Length <= MdmPack.MaxBytes, "MDM pack: the zip is at most " + (MdmPack.MaxBytes / (1024 * 1024)) + " MB");
            Dictionary<string, byte[]> z = Unzip(zip);
            T.Check(z.ContainsKey(MdmPack.AdminName) && !z.ContainsKey(MdmPack.OperationalName) && z.ContainsKey(MdmPack.SnapshotName), "MDM pack: without the Operational log first");
            T.Check(left.Count == 1 && left[0].StartsWith(MdmPack.OperationalName) && Text(z[MdmPack.NotesName]).Contains(left[0]), "MDM pack: and says so in the notes");
            p.Files.RemoveAt(2);
            p.Files.Add(new KeyValuePair<string, byte[]>(MdmPack.SnapshotName, Noise(10 * 1024 * 1024, 4)));
            zip = MdmPack.Build(p, 3, T0, out left);
            z = Unzip(zip);
            T.Check(z.ContainsKey(MdmPack.AdminName) && z.ContainsKey(MdmPack.OperationalName) && !z.ContainsKey(MdmPack.SnapshotName), "MDM pack: then without the snapshot");
            T.Eq(null, MdmPack.Build(new MdmPackParts(), 1, T0, out left), "MDM pack: nothing to send, no zip");
            T.Check(MdmPack.MaxBytes < LogBundle.MaxBytes, "MDM pack: smaller than the largest log bundle the receivers take");
        }

        static void Info()
        {
            MdmPackEntry a = new MdmPackEntry();
            a.From = MdmPackInfo.FromPack;
            a.Utc = T0;
            a.Errors = 7;
            a.Admin = a.Snapshot = true;
            a.Note = "a|b\nc";
            List<MdmPackEntry> l = new List<MdmPackEntry>();
            l.Add(a);
            List<MdmPackEntry> back = MdmPackInfo.Decode(MdmPackInfo.Encode(l));
            T.Check(back.Count == 1 && back[0].From == "pack" && back[0].Utc == T0 && back[0].Errors == 7 && back[0].Admin && !back[0].Operational && back[0].Snapshot && back[0].Note == "a/b c", "MDM pack info: read back as written, with | and line breaks cleaned");
            StringBuilder b = new StringBuilder();
            for (int k = 0; k < 20; k++) b.Append("pack|2026-12-06T09:00:00Z|1|aos|x\n");
            T.Eq(MdmPackInfo.Keep, MdmPackInfo.Decode(b.ToString()).Count, "MDM pack info: only the newest are read");
            T.Eq(0, MdmPackInfo.Decode(new string('x', MdmPackInfo.MaxText + 1)).Count, "MDM pack info: far too much text is not read");
            T.Eq(0, MdmPackInfo.Decode("nonsense\n|||\n").Count, "MDM pack info: lines that are not one are skipped");
            T.Eq(MdmPackInfo.MaxNote, MdmPackInfo.Decode("pack|2026-12-06T09:00:00Z|1|a|" + new string('n', 5000))[0].Note.Length, "MDM pack info: a long note is cut");

            string blob = AgentData.BlobName(Sid);
            T.Eq(MdmPack.Key(Sid), MdmPackInfo.KeyFor(a, blob), "MDM pack info: a pack is downloaded by the name made here");
            MdmPackEntry d = new MdmPackEntry();
            d.From = "4f1c2b9a-7d3e-4b8a-9c6d-2e1f0a3b5c7d";
            T.Eq(DiagnosticsRequest.BundleKey(Sid, d.From), MdmPackInfo.KeyFor(d, blob), "MDM pack info: one in a diagnostics bundle by the request");
            foreach (string bad in new string[] { "../../x", "logs/other.zip", "4F1C2B9A-7D3E-4B8A-9C6D-2E1F0A3B5C7D", "" })
            {
                MdmPackEntry x = new MdmPackEntry();
                x.From = bad;
                T.Eq(null, MdmPackInfo.KeyFor(x, blob), "MDM pack info: nothing else is downloaded: " + bad);
            }
        }

        static MdmPackEntry Entry(bool events, bool snapshot, string note)
        {
            MdmPackEntry e = new MdmPackEntry();
            e.From = MdmPackInfo.FromPack;
            e.Utc = T0;
            e.Admin = e.Operational = events;
            e.Snapshot = snapshot;
            e.Note = note ?? "";
            return e;
        }

        static void Viewer()
        {
            Finding mdm = new Finding();
            mdm.Kind = FindingKinds.MdmErrors;
            mdm.TimeUtc = T0;
            MdmPackEntry both = Entry(true, true, null);
            MdmPackEntry events = Entry(true, false, "No PolicyVice snapshot: GitHub could not be reached.");

            // This PC: as before.
            T.Eq("MDM events in LogVice", FindingTools.LogLabel(mdm, true, false, null), "viewer: this PC opens its own MDM event log");
            T.Eq("MDM events in LogVice", FindingTools.LogLabel(mdm, true, false, both), "viewer: this PC, whatever a pack says");
            T.Eq("Policies in PolicyVice", FindingTools.PolicyLabel(true, null), "viewer: this PC has its own policies");
            T.Check(!FindingTools.OpensPack(mdm, true, false, both), "viewer: this PC never opens a pack");
            T.Eq(FindingTools.Hint(mdm, true), FindingTools.Hint(mdm, true, false, null, null, false, null), "viewer: this PC keeps its hint");

            // A device with the agent, nothing sent yet.
            T.Eq(FindingTools.CollectLabel, FindingTools.LogLabel(mdm, false, true, null), "viewer: no pack yet, Collect diagnostics");
            T.Eq("PolicyVice on this PC", FindingTools.PolicyLabel(false, null), "viewer: no snapshot yet, PolicyVice on this PC");
            string wait = FindingTools.Hint(mdm, false, true, null, null, false, "2.6.0");
            T.Check(wait.Contains("by itself when MDM errors appear") && wait.Contains("Collect diagnostics"), "viewer: the hint says the pack comes by itself: " + wait);
            string old = FindingTools.Hint(mdm, false, true, null, null, false, "2.5.0");
            T.Check(old.Contains("This agent is 2.5.0") && old.Contains("Agents from " + MdmPack.FirstVersion), "viewer: an older agent is told which version sends it: " + old);
            string off = FindingTools.Hint(mdm, false, true, null, null, true, "2.6.0");
            T.Check(off.Contains("turned off for this device"), "viewer: the hint says when it is turned off: " + off);

            // Both arrived.
            T.Eq("MDM events in LogVice", FindingTools.LogLabel(mdm, false, true, both), "viewer: the pack has the event log, the button opens it");
            T.Check(FindingTools.OpensPack(mdm, false, true, both), "viewer: and opens the pack");
            T.Eq("Policies in PolicyVice", FindingTools.PolicyLabel(false, both), "viewer: the pack has a snapshot, the button opens it");
            string h = FindingTools.Hint(mdm, false, true, both, both, false, "2.6.0");
            T.Check(h.Contains("MDM events in LogVice") && h.Contains("Policies in PolicyVice") && h.Contains(Txt.LocalTime(T0)), "viewer: the hint names both buttons and when it was sent: " + h);

            // Only the event log arrived.
            T.Eq("MDM events in LogVice", FindingTools.LogLabel(mdm, false, true, events), "viewer: the event log without a snapshot");
            T.Eq("PolicyVice on this PC", FindingTools.PolicyLabel(false, null), "viewer: no snapshot, PolicyVice on this PC");
            string half = FindingTools.Hint(mdm, false, true, events, null, false, "2.6.0");
            T.Check(half.Contains("no PolicyVice snapshot") && half.Contains("GitHub could not be reached"), "viewer: the hint says why there is no snapshot: " + half);

            // Only a snapshot arrived.
            MdmPackEntry snap = Entry(false, true, null);
            T.Eq(FindingTools.CollectLabel, FindingTools.LogLabel(mdm, false, true, null), "viewer: a snapshot without the event log still collects diagnostics");
            T.Check(FindingTools.Hint(mdm, false, true, null, snap, false, "2.6.0").Contains("MDMDiagnostics.cab"), "viewer: and says where the event log is then");

            // A saved session or Intune: nothing from the device to open.
            T.Eq(null, FindingTools.LogLabel(mdm, false, false, null), "viewer: a saved session has no event log to open");
            T.Check(!FindingTools.OpensPack(mdm, false, false, both), "viewer: and no pack");
            T.Check(FindingTools.Hint(mdm, false, false, null, null, false, null).Contains("start it there"), "viewer: the hint says to run PolicyVice on the device");

            // Other findings are not touched.
            Finding log = new Finding();
            log.Kind = FindingKinds.Failed;
            log.Hint = "Look at the installer.";
            log.Evidence = new Evidence(EvidenceKinds.LogLine, @"C:\Windows\CCM\Logs\AppEnforce.log", 412, "x");
            T.Eq("Open in LogVice", FindingTools.LogLabel(log, false, true, both), "viewer: a failed install still opens its log");
            T.Check(!FindingTools.OpensPack(log, false, true, both), "viewer: and never the pack");
            T.Eq("Look at the installer.", FindingTools.Hint(log, false, true, both, both, false, "2.6.0"), "viewer: other findings keep their own hint");

            // PolicyVice opens the downloaded snapshot.
            string path = @"C:\Users\anna\AppData\Local\TrackVice\Logs\CONTOSO-LT0417-" + Sid + "-mdm\\policyvice-snapshot.json";
            T.Eq("\"" + path + "\" --theme vice", LogViceLink.PolicyViceArguments("Vice", path), "viewer: PolicyVice gets the snapshot first, then the theme");
            T.Eq("\".\\-x.json\"", LogViceLink.Quote(LogViceLink.Target("-x.json")), "viewer: a path that looks like an option stays a path");
            // LogVice lands on the time of the first error.
            LogViceJump j = new LogViceJump();
            j.Time = new DateTime(2026, 12, 6, 10, 15, 30, 250);
            string a = LogViceLink.BuildArguments(new string[] { @"C:\x\mdm-admin.evtx", @"C:\x\mdm-operational.evtx" }, j, "2.1.0");
            T.Eq("\"C:\\x\\mdm-admin.evtx\" \"C:\\x\\mdm-operational.evtx\" --time \"2026-12-06 10:15:30.250\"", a, "viewer: both event logs open at the time of the first error");
        }

        // The pack goes up through a folder, is downloaded and unpacked, and each file is found by what it is.
        static void Download()
        {
            string folder = TempDir(), root = TempDir(), tmp = TempDir();
            try
            {
                FolderStore store = new FolderStore(folder);
                AgentMdmPack p = new AgentMdmPack(store, Sid, new MdmPackMaker(new FakeTools(), tmp), null, null);
                p.Background = false;
                Session s = WithErrors(2, T0);
                p.Cycle(s, T0);
                T.Check(p.Cycle(s, T0.AddMinutes(2)), "MDM pack download: uploaded to a folder");
                p.Stamp(s);
                MdmPackEntry e = MdmPackInfo.Newest(s, false);
                string key = MdmPackInfo.KeyFor(e, AgentData.BlobName(Sid));
                DeviceLogCopy c = DeviceLogs.Download(new AgentCatalog(store), key, "CONTOSO-LT0417", root, DateTime.UtcNow);
                T.Check(c != null, "MDM pack download: found beside the session");
                string admin = DeviceLogs.Map(c, MdmPack.AdminPath), op = DeviceLogs.Map(c, MdmPack.OperationalPath), snap = DeviceLogs.Map(c, MdmPack.SnapshotPath);
                T.Check(admin != null && admin.EndsWith("mdm-admin.evtx") && File.Exists(admin), "MDM pack download: the Admin log by its channel");
                T.Check(op != null && op.EndsWith("mdm-operational.evtx") && File.Exists(op), "MDM pack download: the Operational log by its channel");
                T.Check(snap != null && snap.EndsWith("policyvice-snapshot.json") && File.ReadAllText(snap).Contains("\"Tool\":\"PolicyVice\""), "MDM pack download: the snapshot");
                T.Check(LaunchGuard.IsUnder(snap, root) && LaunchGuard.LogTargets(new string[] { admin, op }, root, null).Length == 2, "MDM pack download: the files are in the folder LogVice may open");
                T.Check(Path.GetFileName(c.Folder).EndsWith("-mdm"), "MDM pack download: a folder of its own, not over the logs: " + c.Folder);
            }
            finally
            {
                foreach (string d in new string[] { folder, root, tmp }) try { Directory.Delete(d, true); } catch (Exception) { }
            }
        }

        sealed class DiagRunner : IDiagRunner
        {
            public bool Exists(DiagTool tool) { return false; }
            public int Run(DiagTool tool, string cabFolder, out string output) { output = "ok"; return 0; }
        }

        sealed class Requests : ISessionStore
        {
            public readonly Dictionary<string, byte[]> Files = new Dictionary<string, byte[]>();
            public string Title { get { return "requests"; } }
            public void Put(string name, byte[] data, Dictionary<string, string> meta) { Files[name] = data; }
            public List<StoreEntry> List(string prefix) { return new List<StoreEntry>(); }
            public byte[] Get(string name)
            {
                byte[] b;
                if (!Files.TryGetValue(name, out b)) throw new StoreMissingException("Not there.");
                return b;
            }
        }

        // Every Collect diagnostics bundle gets the same files at the top.
        static void Diagnostics()
        {
            string tmp = TempDir();
            using (RSACryptoServiceProvider key = UpdateKeys.Create())
            {
                try
                {
                    Requests requests = new Requests();
                    MemStore upload = new MemStore();
                    AgentDiagnostics d = new AgentDiagnostics(requests, upload, UpdateKeys.PublicKey(key), Sid, delegate (Session x) { return DeviceLogs.Build(x, new List<KeyValuePair<string, string>>()); }, true, new DiagRunner(), null, tmp, null);
                    d.Background = false;
                    FakeTools tools = new FakeTools();
                    d.Pack = new MdmPackMaker(tools, tmp);
                    List<MdmPackEntry> sent = new List<MdmPackEntry>();
                    d.PackSent = delegate (MdmPackEntry e) { sent.Add(e); };
                    Session s = WithErrors(3, T0);
                    DiagnosticsRequest r = DiagnosticsRequest.Publish(requests, key, Sid, T0);
                    for (int k = 0; k < 3; k++) d.Cycle(s, true, T0.AddSeconds(k));
                    byte[] zip;
                    T.Check(upload.Files.TryGetValue(DiagnosticsRequest.BundleName(Sid, r.RequestId), out zip), "diagnostics with the MDM pack: uploaded");
                    Dictionary<string, byte[]> z = Unzip(zip);
                    T.Check(z.ContainsKey(MdmPack.AdminName) && z.ContainsKey(MdmPack.OperationalName) && z.ContainsKey(MdmPack.SnapshotName), "diagnostics with the MDM pack: the event logs and the snapshot at the top of the bundle");
                    string index = Text(z[LogBundle.IndexName]);
                    T.Check(index.Contains("mdm-admin.evtx\t" + LogViceLink.MdmAdmin) && index.Contains("policyvice-snapshot.json\t" + MdmPack.SnapshotPath) && index.Contains(AgentDiagnostics.DsregName + "\tdiagnostics\\" + AgentDiagnostics.DsregName), "diagnostics with the MDM pack: the index names them as the pack does, and the rest as before");
                    string notes = Text(z[AgentDiagnostics.NotesName]);
                    T.Check(notes.Contains(MdmPack.NotMasked) && notes.Contains("exported with wevtutil.exe"), "diagnostics with the MDM pack: the notes say what they are and that they are not masked");
                    T.Check(sent.Count == 1 && sent[0].From == r.RequestId && sent[0].Snapshot && sent[0].Admin && sent[0].Errors == 3, "diagnostics with the MDM pack: the session is told which bundle has them");
                    T.Check(tools.Calls.Count == 3, "diagnostics with the MDM pack: wevtutil twice and PolicyVice once");

                    // The viewer: the bundle has a snapshot, so the window offers it.
                    AgentMdmPack p = new AgentMdmPack(upload, Sid, new MdmPackMaker(tools, tmp), null, null);
                    p.Record(sent[0]);
                    p.Stamp(s);
                    MdmPackEntry e2 = MdmPackInfo.ForRequest(s, r.RequestId);
                    T.Check(e2 != null && e2.Snapshot, "diagnostics with the MDM pack: the viewer finds the snapshot of the request");
                    T.Eq(DiagnosticsRequest.BundleKey(Sid, r.RequestId), MdmPackInfo.KeyFor(e2, AgentData.BlobName(Sid)), "diagnostics with the MDM pack: and downloads the bundle of that request");
                }
                finally
                {
                    try { Directory.Delete(tmp, true); } catch (Exception) { }
                }
            }
        }

        sealed class FakeWeb : IReleaseWeb
        {
            public readonly Dictionary<string, byte[]> Files = new Dictionary<string, byte[]>();
            public string Reply;
            public int Saves;
            public string Text(string url) { if (Reply == null) throw new System.Net.WebException("offline"); return Reply; }
            public void Save(string url, string path, Action<long, long> progress, Func<bool> cancelled)
            {
                Saves++;
                byte[] b;
                if (!Files.TryGetValue(url, out b)) throw new System.Net.WebException("not found");
                File.WriteAllBytes(path, b);
            }
        }

        const string Dl = "https://github.com/Baldissera88/PolicyVice/releases/download/v2.2.0/";

        static string Reply()
        {
            return "{\"tag_name\":\"v2.2.0\",\"html_url\":\"https://github.com/Baldissera88/PolicyVice/releases/tag/v2.2.0\",\"assets\":["
                + "{\"name\":\"PolicyVice.exe\",\"size\":5,\"browser_download_url\":\"" + Dl + "PolicyVice.exe\"},"
                + "{\"name\":\"SHA256SUMS.txt\",\"size\":90,\"browser_download_url\":\"" + Dl + "SHA256SUMS.txt\"}]}";
        }

        static string Sha(byte[] b)
        {
            using (SHA256 h = SHA256.Create()) return BitConverter.ToString(h.ComputeHash(b)).Replace("-", "").ToLowerInvariant();
        }

        // PolicyVice on the device: checked before it runs, not got when the organization says no.
        // 3.1.6: the download is off unless it was turned on. These checks are about a device where it is on.
        static string DownloadOn(out bool later) { later = false; return null; }

        static void PolicyViceOnDevice()
        {
            IReleaseWeb before = ToolGet.Web;
            string root = TempDir();
            try
            {
                byte[] exe = Encoding.ASCII.GetBytes("MZexe");
                FakeWeb web = new FakeWeb();
                web.Reply = Reply();
                web.Files[Dl + "PolicyVice.exe"] = exe;
                web.Files[Dl + "SHA256SUMS.txt"] = Encoding.ASCII.GetBytes(Sha(exe) + "  PolicyVice.exe\n");
                ToolGet.Web = web;
                List<string> ran = new List<string>();
                List<string> log = new List<string>();
                bool later;
                AgentPolicyVice pv = new AgentPolicyVice(root, delegate { return false; }, delegate (string x) { log.Add(x); });
                pv.NoDownload = DownloadOn;
                pv.Installed = delegate { return null; };
                pv.RunSnapshot = delegate (string program, string file, Action<System.Diagnostics.Process> started) { ran.Add(program); File.WriteAllText(file, "{}"); return 2; };
                string tool;
                string file1 = Path.Combine(root, "a.json");
                T.Eq(null, pv.Snapshot(file1, out tool, out later), "PolicyVice on the device: downloaded, checked and run");
                T.Check(ran.Count == 1 && ran[0].EndsWith("PolicyVice.exe") && ran[0].StartsWith(root), "PolicyVice on the device: the checked copy in the agent's own folder runs: " + (ran.Count > 0 ? ran[0] : ""));
                T.Eq("PolicyVice 2.2.0", tool, "PolicyVice on the device: the notes name the version");
                int saves = web.Saves;
                T.Eq(null, pv.Snapshot(Path.Combine(root, "b.json"), out tool, out later), "PolicyVice on the device: a second snapshot");
                T.Eq(saves, web.Saves, "PolicyVice on the device: downloaded once per agent run");
                // Changed after it was checked: not run, and not used again.
                File.WriteAllBytes(ran[0], Encoding.ASCII.GetBytes("MZevil"));
                string why = pv.Snapshot(Path.Combine(root, "c.json"), out tool, out later);
                T.Check(why != null && why.Contains("changed after it was checked"), "PolicyVice on the device: a copy changed after the check is not run: " + why);
                T.Check(!Directory.Exists(Path.GetDirectoryName(ran[0])), "PolicyVice on the device: and its folder is deleted");
                T.Eq(2, ran.Count, "PolicyVice on the device: so it did not run");

                // A wrong checksum: never run.
                FakeWeb wrong = new FakeWeb();
                wrong.Reply = Reply();
                wrong.Files[Dl + "PolicyVice.exe"] = Encoding.ASCII.GetBytes("MZother");
                wrong.Files[Dl + "SHA256SUMS.txt"] = Encoding.ASCII.GetBytes(Sha(exe) + "  PolicyVice.exe\n");
                ToolGet.Web = wrong;
                AgentPolicyVice bad = new AgentPolicyVice(root, delegate { return false; }, null);
                bad.NoDownload = DownloadOn;
                bad.Installed = delegate { return null; };
                int runs = 0;
                bad.RunSnapshot = delegate (string program, string file, Action<System.Diagnostics.Process> started) { runs++; return 0; };
                why = bad.Snapshot(Path.Combine(root, "d.json"), out tool, out later);
                T.Check(why != null && why.Contains("does not match its checksum") && runs == 0, "PolicyVice on the device: a download that does not match is never run: " + why);
                T.Eq(0, Directory.GetDirectories(root, "PolicyVice-*").Length, "PolicyVice on the device: nothing of a download that does not match is kept");
                string again = bad.Snapshot(Path.Combine(root, "e.json"), out tool, out later);
                T.Check(again == why && wrong.Saves == 2, "PolicyVice on the device: and not downloaded again within the hour");

                // The organization turned GitHub downloads off.
                AgentPolicyVice blocked = new AgentPolicyVice(root, delegate { return true; }, null);
                blocked.NoDownload = DownloadOn;
                blocked.Installed = delegate { return null; };
                why = blocked.Snapshot(Path.Combine(root, "f.json"), out tool, out later);
                T.Check(why != null && why.Contains(UpdateGate.PolicyValue) && !later, "PolicyVice on the device: not downloaded when DisableUpdateCheck is set, and not tried again: " + why);

                // A PolicyVice that ends with an error.
                ToolGet.Web = web;
                AgentPolicyVice fails = new AgentPolicyVice(Path.Combine(root, "x"), delegate { return false; }, null);
                fails.NoDownload = DownloadOn;
                fails.Installed = delegate { return null; };
                fails.RunSnapshot = delegate (string program, string file, Action<System.Diagnostics.Process> started) { return 1; };
                Directory.CreateDirectory(Path.Combine(root, "x"));
                T.Eq("PolicyVice.exe /snapshot ended with code 1.", fails.Snapshot(Path.Combine(root, "g.json"), out tool, out later), "PolicyVice on the device: exit code 1 is no snapshot");

                // ToolGet.GetExe on its own.
                string work = Path.Combine(root, "w");
                Directory.CreateDirectory(work);
                LogViceRelease rel = new LogViceRelease();
                ToolGet.PolicyVice.Parse(Reply(), rel);
                string hash;
                string got = ToolGet.PolicyVice.GetExe(rel, work, null, out hash);
                T.Check(File.Exists(got) && hash == Sha(exe), "ToolGet.GetExe: the exe and the hash it was checked against");
            }
            finally
            {
                ToolGet.Web = before;
                try { Directory.Delete(root, true); } catch (Exception) { }
            }
        }

        // The install scripts pass the off switch on.
        static void Scripts()
        {
            foreach (string s in new string[] { AgentScriptTemplate.Text, AgentScriptTemplate.Links, AgentScriptTemplate.Share })
            {
                T.Check(System.Text.RegularExpressions.Regex.IsMatch(s, @"^\$MdmPack +=\s*\$true +# \$false: the agent sends no MDM pack", System.Text.RegularExpressions.RegexOptions.Multiline), "install scripts: $MdmPack = $true is set at the top, with what $false does");
                T.Check(System.Text.RegularExpressions.Regex.IsMatch(s, @"if \(-not \$MdmPack\) \{\s*\$arguments \+= '/no-mdm-pack'\s*\}"), "install scripts: $MdmPack = $false adds /no-mdm-pack to the arguments");
                T.Check(s.IndexOf("if (-not $MdmPack)", StringComparison.Ordinal) < s.IndexOf("Start-Process -FilePath $exe -ArgumentList $arguments", StringComparison.Ordinal), "install scripts: before the agent is installed");
            }
        }

        // The demo has a device with the agent whose MDM pack has arrived, for the screenshot of the finding.
        static void Demo()
        {
            AgentCatalog c = new AgentCatalog(new DemoAgentStore());
            Session s = c.Load(AgentData.BlobName(MdmPackDemo.Computer.ToLowerInvariant()));
            Finder.Run(s, DateTime.UtcNow, true);
            T.Check(MdmPack.Errors(s) == 3, "demo: " + MdmPackDemo.Computer + " has 3 MDM errors");
            MdmPackEntry e = MdmPackInfo.Newest(s, true);
            T.Check(e != null && e.Events && e.Snapshot, "demo: and its MDM pack has arrived");
            Finding f = null;
            foreach (Finding x in s.Findings) if (x.Kind == FindingKinds.MdmErrors) f = x;
            T.Check(f != null && FindingTools.LogLabel(f, false, true, e) == "MDM events in LogVice" && FindingTools.PolicyLabel(false, e) == "Policies in PolicyVice", "demo: the finding has both buttons");
            Session other = c.Load(AgentData.BlobName("contoso-lt0417"));
            T.Eq(0, MdmPackInfo.Of(other).Count, "demo: the other devices have no MDM pack");
        }

        static string Head(string path)
        {
            string[] l = File.ReadAllLines(path);
            return l.Length > 0 ? l[0] : "";
        }

        // The state file belongs to one session: an agent installed again on the device starts afresh.
        static void Sessions()
        {
            string tmp = TempDir();
            string state = Path.Combine(tmp, AgentMdmPack.StateFile);
            try
            {
                MemStore store = new MemStore();
                List<string> log = new List<string>();
                AgentMdmPack p = Pack(store, new FakeTools(), state, tmp, log);
                Session s = WithErrors(4, T0);
                p.Cycle(s, T0);
                T.Check(p.Cycle(s, T0.AddMinutes(2)), "MDM pack sessions: sent in the first session");
                T.Eq("session " + Sid, Head(state), "MDM pack sessions: the state file starts with the session id");
                AgentMdmPack other = new AgentMdmPack(store, "0b9d7c6e5f4a43218765fedcba987654", new MdmPackMaker(new FakeTools(), tmp), state, null);
                other.Background = false;
                T.Eq(0, other.Sent, "MDM pack sessions: a new session does not take over what the old one sent");
                T.Eq(0, other.Entries.Count, "MDM pack sessions: nor its packs");
                other.Cycle(s, T0.AddMinutes(3));
                T.Check(other.Cycle(s, T0.AddMinutes(5)), "MDM pack sessions: the new session sends its own pack at once, not 30 minutes after the old one");
                T.Eq("session 0b9d7c6e5f4a43218765fedcba987654", Head(state), "MDM pack sessions: and the file is the new session's now");
                File.WriteAllText(state, "sent 9\r\npacks 12\r\n");
                T.Eq(0, Pack(store, new FakeTools(), state, tmp, log).Sent, "MDM pack sessions: a file without a session id is not read");
            }
            finally
            {
                try { Directory.Delete(tmp, true); } catch (Exception) { }
            }
        }

        static byte[] SignedSettings(RSACryptoServiceProvider key, bool mdm, DateTime t)
        {
            AgentSettings st = AgentSettings.Make(mdm, t);
            st.Sign(key);
            return st.ToJson();
        }

        // agent/settings.json, signed with the update key, turns the pack off for every agent of a place.
        static void Central()
        {
            using (RSACryptoServiceProvider key = UpdateKeys.Create())
            using (RSACryptoServiceProvider other = UpdateKeys.Create())
            {
                string pub = UpdateKeys.PublicKey(key);
                AgentSettings st;
                byte[] off = SignedSettings(key, false, T0);
                T.Eq(null, AgentSettings.Refuse(off, pub, DateTime.MinValue, out st), "central switch: a signed setting is followed");
                T.Check(st != null && !st.MdmPack && st.PublishedUtc == T0, "central switch: off, with its time");
                T.Check(Encoding.UTF8.GetString(off).Contains("\"mdmpack\":\"off\""), "central switch: the file says off in plain words");
                T.Check(AgentSettings.Refuse(SignedSettings(other, false, T0), pub, DateTime.MinValue, out st) != null && st == null, "central switch: another key is ignored");
                string forged = Encoding.UTF8.GetString(SignedSettings(key, false, T0)).Replace("\"off\"", "\"on\"");
                T.Check(AgentSettings.Refuse(Encoding.UTF8.GetBytes(forged), pub, DateTime.MinValue, out st) != null, "central switch: a changed value breaks the signature");
                T.Check(AgentSettings.Refuse(SignedSettings(key, true, T0), pub, T0.AddMinutes(1), out st) != null, "central switch: an older file put back is ignored");
                T.Check(AgentSettings.Refuse(Encoding.UTF8.GetBytes("{\"mdmpack\":\"off\"}"), pub, DateTime.MinValue, out st) != null, "central switch: an unsigned file is ignored");
                T.Check(AgentSettings.Refuse(new byte[AgentSettings.MaxJson + 1], pub, DateTime.MinValue, out st) != null, "central switch: a large file is not read");
                UpdateManifest m = new UpdateManifest();
                m.Version = "2.6.0"; m.Sha256 = new string('a', 64); m.Size = 5; m.Blob = UpdateManifest.BlobFor("2.6.0"); m.PublishedUtc = T0;
                m.Sign(key);
                T.Check(!Encoding.UTF8.GetString(m.Payload()).Equals(Encoding.UTF8.GetString(AgentSettings.Make(false, T0).Payload())) && Encoding.UTF8.GetString(AgentSettings.Make(false, T0).Payload()).StartsWith("TrackVice agent settings\n"), "central switch: its signed text has its own title, so no other signed file is one");

                string tmp = TempDir();
                try
                {
                    MemStore store = new MemStore();
                    List<string> log = new List<string>();
                    AgentMdmPack p = Pack(store, new FakeTools(), Path.Combine(tmp, AgentMdmPack.StateFile), tmp, log);
                    byte[] file = off;
                    int reads = 0;
                    p.UpdateKey = pub;
                    p.ReadSettings = delegate { reads++; return file; };
                    Session s = WithErrors(3, T0);
                    p.Cycle(s, T0);
                    T.Check(p.IsOff && p.CentrallyOff, "central switch: the agent follows off at its next check");
                    T.Check(log.Contains("The MDM pack is turned off in agent/settings.json."), "central switch: and says so in agent.log");
                    T.Check(!p.Cycle(s, T0.AddMinutes(2)) && store.Puts == 0, "central switch: no pack is sent");
                    p.Stamp(s);
                    T.Check(MdmPackInfo.IsOff(s), "central switch: the session says it is off, so the finding does too");
                    p.Cycle(s, T0.AddMinutes(5));
                    T.Eq(1, reads, "central switch: read at most every 10 minutes");
                    file = SignedSettings(key, true, T0.AddMinutes(20));
                    p.Cycle(s, T0.AddMinutes(11));
                    T.Eq(2, reads, "central switch: read again after 10 minutes");
                    T.Check(!p.IsOff, "central switch: turned on again by a newer file");
                    T.Check(p.Cycle(s, T0.AddMinutes(12)), "central switch: then the pack goes");
                    AgentMdmPack again = Pack(store, new FakeTools(), Path.Combine(tmp, AgentMdmPack.StateFile), tmp, log);
                    again.UpdateKey = pub;
                    again.ReadSettings = delegate { return off; };
                    again.Cycle(s, T0.AddMinutes(30));
                    T.Check(!again.IsOff, "central switch: after a restart an older off, put back, is still ignored");
                    file = null;
                    AgentMdmPack none = Pack(new MemStore(), new FakeTools(), null, tmp, log);
                    none.UpdateKey = pub;
                    none.ReadSettings = delegate { return null; };
                    none.Cycle(s, T0);
                    T.Check(!none.IsOff, "central switch: no file, the pack stays on");
                    AgentMdmPack broken = Pack(new MemStore(), new FakeTools(), null, tmp, log);
                    broken.UpdateKey = pub;
                    broken.ReadSettings = delegate { throw new StoreException("The network is down."); };
                    T.Check(!broken.Cycle(s, T0) && !broken.IsOff, "central switch: a read that fails changes nothing");
                }
                finally
                {
                    try { Directory.Delete(tmp, true); } catch (Exception) { }
                }
            }
        }

        static UpdateLocation FolderPlace(string folder)
        {
            UpdateLocation l = new UpdateLocation();
            l.Key = folder.ToLowerInvariant();
            l.Folder = folder;
            l.ReadLink = l.WriteLink = folder;
            l.Customers.Add("Contoso");
            return l;
        }

        // Publish agent update writes the setting; an agent that reads its updates there follows it.
        static void CentralPublish()
        {
            string folder = TempDir(), tmp = TempDir();
            using (RSACryptoServiceProvider key = UpdateKeys.Create())
            using (RSACryptoServiceProvider other = UpdateKeys.Create())
            {
                try
                {
                    Func<string, ISessionStore> open = UpdateLocations.OpenWith(null);
                    List<UpdateLocation> places = new List<UpdateLocation>();
                    places.Add(FolderPlace(folder));
                    List<PublishLine> lines = UpdateLocations.SaveSettings(places, false, key, T0, open);
                    T.Check(lines.Count == 1 && lines[0].Outcome == PublishOutcome.Published && lines[0].Text.Contains("off"), "central switch: saved to the place: " + lines[0].Text);
                    T.Check(File.Exists(Path.Combine(Path.Combine(folder, "agent"), "settings.json")), "central switch: as agent/settings.json");
                    AgentMdmPack p = AgentMdmPack.For(true, new MemStore(), Sid, tmp, UpdateKeys.PublicKey(key), folder, null);
                    p.Background = false;
                    p.Cycle(WithErrors(1, T0), T0);
                    T.Check(p.CentrallyOff, "central switch: the agent with that update link and key follows it");
                    AgentMdmPack local = AgentMdmPack.For(false, new MemStore(), Sid, tmp, UpdateKeys.PublicKey(key), folder, null);
                    T.Check(local.IsOff && local.Maker == null && local.ReadSettings == null, "central switch: off on the device stays off, and nothing is read");
                    AgentMdmPack nolink = AgentMdmPack.For(true, new MemStore(), Sid, Path.Combine(tmp, "fresh"), null, null, null);
                    T.Check(!nolink.IsOff && nolink.ReadSettings == null, "central switch: an agent without an update link has only its own switch");
                    UpdatePublisher.Publish(new FolderStore(folder), new byte[] { 1, 2, 3 }, "9.9.9", other, T0);
                    List<PublishLine> refused = UpdateLocations.SaveSettings(places, true, key, T0.AddMinutes(1), open);
                    T.Check(refused[0].Outcome == PublishOutcome.Skipped && refused[0].Text.Contains("another update signature"), "central switch: a place whose agents follow another key is skipped");
                }
                finally
                {
                    foreach (string d in new string[] { folder, tmp }) try { Directory.Delete(d, true); } catch (Exception) { }
                }
            }
        }

        // A pack without the snapshot for a reason that can pass is sent again, a few times, without new errors.
        static void SnapshotAgain()
        {
            string tmp = TempDir();
            try
            {
                MemStore store = new MemStore();
                FakeTools tools = new FakeTools();
                tools.SnapshotProblem = "PolicyVice could not be downloaded: " + ToolGet.RateLimit(403, "0", null, null);
                List<string> log = new List<string>();
                AgentMdmPack p = Pack(store, tools, null, tmp, log);
                Session s = WithErrors(2, T0);
                p.Cycle(s, T0);
                T.Check(p.Cycle(s, T0.AddMinutes(2)), "MDM pack again: the first pack, without the snapshot");
                T.Check(!p.Cycle(s, T0.AddMinutes(20)), "MDM pack again: not within 30 minutes");
                int tries = 0;
                for (int k = 1; k <= 6; k++) if (p.Cycle(s, T0.AddMinutes(2 + 31 * k))) tries++;
                T.Eq(AgentMdmPack.MaxSnapshotRetries, tries, "MDM pack again: tried " + AgentMdmPack.MaxSnapshotRetries + " more times every 30 minutes, then not");
                tools.SnapshotProblem = null;
                AgentMdmPack q = Pack(new MemStore(), tools, null, tmp, log);
                tools.SnapshotProblem = "x";
                q.Cycle(s, T0);
                q.Cycle(s, T0.AddMinutes(2));
                tools.SnapshotProblem = null;
                T.Check(q.Cycle(s, T0.AddMinutes(33)), "MDM pack again: the next try brings the snapshot");
                T.Check(!q.Cycle(s, T0.AddMinutes(70)), "MDM pack again: and then it stops");
                q.Stamp(s);
                T.Check(MdmPackInfo.Newest(s, true) != null, "MDM pack again: the session has the snapshot now");

                FakeTools blocked = new FakeTools();
                blocked.SnapshotProblem = "Your organization has turned off downloads from GitHub.";
                blocked.SnapshotLater = false;
                AgentMdmPack b = Pack(new MemStore(), blocked, null, tmp, log);
                b.Cycle(s, T0);
                b.Cycle(s, T0.AddMinutes(2));
                T.Check(!b.Cycle(s, T0.AddMinutes(40)) && !b.Cycle(s, T0.AddMinutes(80)), "MDM pack again: not for a reason that does not pass");

                T.Check(ToolGet.RateLimit(403, "0", null, "1796637600").StartsWith("GitHub's rate limit") && ToolGet.RateLimit(403, "0", null, "1796637600").Contains("UTC"), "GitHub: the rate limit is named, with when it ends");
                T.Check(ToolGet.RateLimit(429, null, "120", null).Contains("2 minutes"), "GitHub: 429 with Retry-After");
                T.Eq(null, ToolGet.RateLimit(403, "57", null, null), "GitHub: another 403 is not the rate limit");
                T.Eq(null, ToolGet.RateLimit(404, "0", null, null), "GitHub: 404 is not the rate limit");
            }
            finally
            {
                try { Directory.Delete(tmp, true); } catch (Exception) { }
            }
        }

        // A Collect diagnostics bundle with the files counts as sent: no pack with the same errors follows.
        static void FromDiagnostics()
        {
            string tmp = TempDir();
            try
            {
                MemStore store = new MemStore();
                AgentMdmPack p = Pack(store, new FakeTools(), null, tmp, new List<string>());
                Session s = WithErrors(3, T0);
                MdmPackEntry e = Entry(true, true, null);
                e.From = "4f1c2b9a-7d3e-4b8a-9c6d-2e1f0a3b5c7d";
                e.Errors = 3;
                p.Record(e);
                T.Check(!p.Cycle(s, T0) && !p.Cycle(s, T0.AddMinutes(5)), "MDM pack: after a diagnostics bundle with the same errors, no pack follows");
                T.Eq(3, p.Sent, "MDM pack: the bundle's errors count as sent");
                bool busy = true;
                p.Hold = delegate { return busy; };
                AddErrors(s, 1, T0.AddMinutes(6));
                p.Cycle(s, T0.AddMinutes(7));
                T.Check(!p.Cycle(s, T0.AddMinutes(9)), "MDM pack: waits while Collect diagnostics collects");
                busy = false;
                p.Cycle(s, T0.AddMinutes(10));
                T.Check(p.Cycle(s, T0.AddMinutes(12)), "MDM pack: and goes after it");

                // Turned off centrally: Collect diagnostics leaves the files out too.
                using (RSACryptoServiceProvider key = UpdateKeys.Create())
                {
                    Requests requests = new Requests();
                    MemStore upload = new MemStore();
                    AgentDiagnostics d = new AgentDiagnostics(requests, upload, UpdateKeys.PublicKey(key), Sid, delegate (Session x) { return DeviceLogs.Build(x, new List<KeyValuePair<string, string>>()); }, true, new DiagRunner(), null, tmp, null);
                    d.Background = false;
                    FakeTools tools = new FakeTools();
                    d.Pack = new MdmPackMaker(tools, tmp);
                    d.PackAllowed = delegate { return false; };
                    DiagnosticsRequest r = DiagnosticsRequest.Publish(requests, key, Sid, T0);
                    for (int k = 0; k < 3; k++) d.Cycle(s, true, T0.AddSeconds(k));
                    Dictionary<string, byte[]> z = Unzip(upload.Files[DiagnosticsRequest.BundleName(Sid, r.RequestId)]);
                    T.Check(!z.ContainsKey(MdmPack.AdminName) && !z.ContainsKey(MdmPack.SnapshotName) && tools.Calls.Count == 0, "diagnostics: turned off centrally, no event logs or snapshot, and nothing is started");
                }
            }
            finally
            {
                try { Directory.Delete(tmp, true); } catch (Exception) { }
            }
        }

        // A collection that takes too long is stopped, and the pack stays busy until it has really ended.
        static void GiveUp()
        {
            string tmp = TempDir();
            try
            {
                MemStore store = new MemStore();
                FakeTools tools = new FakeTools();
                tools.Hang = new System.Threading.ManualResetEvent(false);
                List<string> log = new List<string>();
                AgentMdmPack p = new AgentMdmPack(store, Sid, new MdmPackMaker(tools, tmp), null, delegate (string x) { lock (log) log.Add(x); });
                Session s = WithErrors(2, T0);
                p.Cycle(s, T0);
                p.Cycle(s, T0.AddMinutes(2));
                T.Check(p.Busy, "MDM pack give up: collecting");
                T.Check(!p.Cycle(s, T0.AddMinutes(5)) && p.Busy && tools.Stops == 0, "MDM pack give up: still within the limit");
                T.Check(!p.Cycle(s, T0.AddMinutes(13)), "MDM pack give up: over the limit");
                T.Eq(1, tools.Stops, "MDM pack give up: what runs is stopped");
                for (int k = 0; k < 100 && p.Busy; k++)
                {
                    System.Threading.Thread.Sleep(50);
                    p.Cycle(s, T0.AddMinutes(14));
                }
                T.Check(!p.Busy, "MDM pack give up: not busy once the collection has ended");
                T.Eq(0, store.Puts, "MDM pack give up: what was given up is not uploaded");
                T.Check(log.Exists(delegate (string l) { return l.Contains("took more than 10 minutes"); }), "MDM pack give up: agent.log says so");
                tools.Hang = null;
            }
            finally
            {
                try { Directory.Delete(tmp, true); } catch (Exception) { }
            }
        }

        // The PolicyVice the agent uses knows /snapshot as it needs it.
        static void Versions()
        {
            T.Check(!AgentPolicyVice.NewEnough("2.0.0") && !AgentPolicyVice.NewEnough("0.3.2") && !AgentPolicyVice.NewEnough(null) && !AgentPolicyVice.NewEnough("x"), "PolicyVice version: older than " + AgentPolicyVice.MinVersion + " is not used");
            T.Check(AgentPolicyVice.NewEnough(AgentPolicyVice.MinVersion) && AgentPolicyVice.NewEnough("2.3.0") && AgentPolicyVice.NewEnough("10.0.0"), "PolicyVice version: " + AgentPolicyVice.MinVersion + " and later are");
            IReleaseWeb before = ToolGet.Web;
            string root = TempDir();
            try
            {
                FakeWeb web = new FakeWeb();
                web.Reply = Reply().Replace("v2.2.0", "v2.0.0");
                ToolGet.Web = web;
                AgentPolicyVice pv = new AgentPolicyVice(root, delegate { return false; }, null);
                pv.NoDownload = DownloadOn;
                pv.Installed = delegate { return null; };
                int runs = 0;
                pv.RunSnapshot = delegate (string program, string file, Action<System.Diagnostics.Process> started) { runs++; return 0; };
                string tool;
                bool later;
                string why = pv.Snapshot(Path.Combine(root, "a.json"), out tool, out later);
                T.Check(why != null && why.Contains("older than") && runs == 0 && !later && web.Saves == 0, "PolicyVice version: a release older than " + AgentPolicyVice.MinVersion + " is not downloaded: " + why);
            }
            finally
            {
                ToolGet.Web = before;
                try { Directory.Delete(root, true); } catch (Exception) { }
            }
            T.Eq(MdmPack.ExportArguments(MdmPack.AdminChannel, "x.evtx", T0), MdmPack.ExportArguments(MdmPack.AdminChannel, "x.evtx", DateTime.SpecifyKind(T0, DateTimeKind.Unspecified)), "MDM pack: a time without a kind is taken as UTC");
        }
    }
}
