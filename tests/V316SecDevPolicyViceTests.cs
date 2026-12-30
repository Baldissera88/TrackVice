namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.IO.Compression;
    using System.Security.Cryptography;
    using System.Text;

    // 3.1.6: the agent asks GitHub for nothing unless the PolicyVice download was turned on, on the device or in
    // agent/settings.json, and it does not download before it knows what agent/settings.json says.
    public static class V316SecDevPolicyViceTests
    {
        const string Sid = "5f0c1a2b-3d4e-4f60-8a7b-9c0d1e2f3a4b";
        static readonly DateTime T0 = new DateTime(2026, 12, 29, 9, 0, 0, DateTimeKind.Utc);
        const string Dl = "https://github.com/Baldissera88/PolicyVice/releases/download/v2.2.0/";

        public static void Run()
        {
            Options();
            Settings();
            OffByDefault();
            Gate();
            WholePack();
            Scripts();
            Words();
        }

        sealed class Web : IReleaseWeb
        {
            public readonly Dictionary<string, byte[]> Files = new Dictionary<string, byte[]>();
            public string Reply;
            public int Asked, Saves;
            public string Text(string url) { Asked++; if (Reply == null) throw new System.Net.WebException("offline"); return Reply; }
            public void Save(string url, string path, Action<long, long> progress, Func<bool> cancelled)
            {
                Saves++;
                byte[] b;
                if (!Files.TryGetValue(url, out b)) throw new System.Net.WebException("not found");
                File.WriteAllBytes(path, b);
            }
        }

        static Web Release()
        {
            byte[] exe = Encoding.ASCII.GetBytes("MZexe");
            StringBuilder sha = new StringBuilder();
            using (SHA256 h = SHA256.Create()) foreach (byte x in h.ComputeHash(exe)) sha.Append(x.ToString("x2"));
            Web web = new Web();
            web.Reply = "{\"tag_name\":\"v2.2.0\",\"html_url\":\"https://github.com/Baldissera88/PolicyVice/releases/tag/v2.2.0\",\"assets\":["
                + "{\"name\":\"PolicyVice.exe\",\"size\":5,\"browser_download_url\":\"" + Dl + "PolicyVice.exe\"},"
                + "{\"name\":\"SHA256SUMS.txt\",\"size\":90,\"browser_download_url\":\"" + Dl + "SHA256SUMS.txt\"}]}";
            web.Files[Dl + "PolicyVice.exe"] = exe;
            web.Files[Dl + "SHA256SUMS.txt"] = Encoding.ASCII.GetBytes(sha + "  PolicyVice.exe\n");
            return web;
        }

        sealed class MemStore : ISessionStore
        {
            public readonly Dictionary<string, byte[]> Files = new Dictionary<string, byte[]>();
            public string Title { get { return "memory"; } }
            public void Put(string name, byte[] data, Dictionary<string, string> meta) { Files[name] = data; }
            public List<StoreEntry> List(string prefix) { return new List<StoreEntry>(); }
            public byte[] Get(string name) { byte[] b; if (!Files.TryGetValue(name, out b)) throw new StoreMissingException(name); return b; }
        }

        // The event logs as a device writes them, and the snapshot through the real AgentPolicyVice.
        sealed class Tools : IMdmPackTools
        {
            public AgentPolicyVice PolicyVice;
            public void Export(string channel, string file, DateTime? sinceUtc) { File.WriteAllBytes(file, new byte[2000]); }
            public string Snapshot(string file, out string tool, out bool later) { return PolicyVice.Snapshot(file, out tool, out later); }
            public void Stop() { }
        }

        static string TempDir()
        {
            string d = Path.Combine(Path.GetTempPath(), "tv316-secdev-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(d);
            return d;
        }

        static Session WithErrors(int n)
        {
            Session s = new Session();
            s.Computer = "CONTOSO-LT0417";
            s.AppVersion = "3.1.6";
            Item i = new Item();
            i.Key = "app:1";
            i.StartUtc = T0.AddMinutes(-30);
            s.Items.Add(i);
            for (int k = 0; k < n; k++)
                s.Events.Add(new TEvent { TimeUtc = T0.AddSeconds(k), Source = "MDM", Severity = 2, Text = "Event 404: MDM ConfigurationManager: Command failure status." });
            s.Findings.Add(new Finding { Kind = FindingKinds.MdmErrors, Severity = 1, TimeUtc = T0 });
            return s;
        }

        static void Options()
        {
            AgentOptions o = new AgentOptions();
            T.Check(!o.PolicyViceDownload, "options: the PolicyVice download is off unless it is asked for");
            T.Check(o.Saved()[AgentOptions.PolicyViceDownloadValue] == null, "options: and nothing is written under the agent's key");
            AgentOptions read = new AgentOptions();
            read.ReadSaved(delegate (string name) { return null; });
            T.Check(!read.PolicyViceDownload && read.MdmPack, "options: an agent installed by 3.1.5, with no such value, has the MDM pack on and the download off");
            T.Check(o.Flag("/policyvice-download") && o.PolicyViceDownload, "options: /policyvice-download turns it on");
            T.Eq("1", o.Saved()[AgentOptions.PolicyViceDownloadValue], "options: and it is kept under the agent's key");
            read.ReadSaved(delegate (string name) { return name == AgentOptions.PolicyViceDownloadValue ? "1" : null; });
            T.Check(read.PolicyViceDownload, "options: the installed agent reads it back");
            o.Flag("/no-mdm-pack");
            T.Check(o.Saved()[AgentOptions.PolicyViceDownloadValue] == null, "options: with the MDM pack off there is no download to keep");
            T.Check(File.ReadAllText(Path.Combine("src", "Program.cs")).Contains("case \"policyvice-download\": ao.Flag(a); break;"), "options: the command line knows the switch");
            T.Check(File.ReadAllText(Path.Combine("src", "Agent.cs")).Contains("AgentMdmPack.For(o.MdmPack, o.PolicyViceDownload, store, sid,"), "options: the agent hands it to the MDM pack");
        }

        static void Settings()
        {
            using (RSACryptoServiceProvider key = UpdateKeys.Create())
            {
                string pub = UpdateKeys.PublicKey(key);
                AgentSettings plain = AgentSettings.Make(true, T0);
                T.Eq("TrackVice agent settings\nmdmpack=on\npublished=2026-12-29T09:00:00Z\n", Encoding.UTF8.GetString(plain.Payload()), "settings: without the download the signed text is the one of 3.1.5, so older agents still follow the file");
                plain.Sign(key);
                T.Check(!Encoding.UTF8.GetString(plain.ToJson()).Contains("policyvice"), "settings: and the file has no policyvice value");
                AgentSettings on = AgentSettings.Make(true, true, T0);
                T.Eq("TrackVice agent settings\nmdmpack=on\npolicyvice=download\npublished=2026-12-29T09:00:00Z\n", Encoding.UTF8.GetString(on.Payload()), "settings: the download is part of the signed text");
                on.Sign(key);
                AgentSettings back;
                T.Eq(null, AgentSettings.Refuse(on.ToJson(), pub, DateTime.MinValue, out back), "settings: a signed file with the download on is followed");
                T.Check(back != null && back.PolicyViceDownload && back.MdmPack, "settings: and read as on");
                T.Eq(null, AgentSettings.Refuse(plain.ToJson(), pub, DateTime.MinValue, out back), "settings: a file of 3.1.5 is followed");
                T.Check(back != null && !back.PolicyViceDownload, "settings: and leaves the download off");
                // Someone who can write to the place adds the value to a signed file.
                string forged = Encoding.UTF8.GetString(plain.ToJson()).Replace("\"mdmpack\":\"on\"", "\"mdmpack\":\"on\",\"policyvice\":\"download\"");
                T.Check(forged.Contains("policyvice") && AgentSettings.Refuse(Encoding.UTF8.GetBytes(forged), pub, DateTime.MinValue, out back) != null && back == null, "settings: the download added to a signed file breaks its signature");
                AgentSettings off = AgentSettings.Make(false, true, T0);
                T.Check(!off.PolicyViceDownload && !Encoding.UTF8.GetString(off.Payload()).Contains("policyvice"), "settings: a file that turns the MDM pack off never turns the download on");
                string odd = Encoding.UTF8.GetString(on.ToJson()).Replace("\"policyvice\":\"download\"", "\"policyvice\":\"always\"");
                T.Check(AgentSettings.Refuse(Encoding.UTF8.GetBytes(odd), pub, DateTime.MinValue, out back) != null, "settings: another word than download is not followed");

                string folder = TempDir();
                try
                {
                    UpdateLocation l = new UpdateLocation();
                    l.Key = folder.ToLowerInvariant();
                    l.Folder = folder;
                    l.ReadLink = l.WriteLink = folder;
                    l.Customers.Add("Contoso");
                    List<UpdateLocation> places = new List<UpdateLocation>();
                    places.Add(l);
                    List<PublishLine> lines = UpdateLocations.SaveSettings(places, true, key, T0, UpdateLocations.OpenWith(null));
                    string file = Path.Combine(Path.Combine(folder, "agent"), "settings.json");
                    if (lines.Count == 1 && lines[0].Outcome == PublishOutcome.Published)
                    {
                        T.Check(!File.ReadAllText(file).Contains("policyvice") && lines[0].Text.Contains("without the PolicyVice download"), "settings: Update the agents saves the download as off unless it was turned on: " + lines[0].Text);
                        lines = UpdateLocations.SaveSettings(places, true, true, key, T0.AddMinutes(1), UpdateLocations.OpenWith(null));
                        T.Check(File.ReadAllText(file).Contains("\"policyvice\":\"download\"") && lines[0].Text.Contains("with the PolicyVice download"), "settings: and as on when it was: " + lines[0].Text);
                    }
                    else T.Check(false, "settings: the folder place could not be written: " + (lines.Count > 0 ? lines[0].Text : ""));
                }
                finally
                {
                    try { Directory.Delete(folder, true); } catch (Exception) { }
                }
            }
        }

        static void OffByDefault()
        {
            IReleaseWeb before = ToolGet.Web;
            string root = TempDir();
            try
            {
                Web web = Release();
                ToolGet.Web = web;
                List<string> log = new List<string>();
                int runs = 0;
                AgentPolicyVice pv = new AgentPolicyVice(root, delegate { return false; }, delegate (string x) { log.Add(x); });
                pv.Installed = delegate { return null; };
                pv.RunSnapshot = delegate (string program, string file, Action<System.Diagnostics.Process> started) { runs++; File.WriteAllText(file, "{}"); return 0; };
                string tool;
                bool later;
                string why = pv.Snapshot(Path.Combine(root, "a.json"), out tool, out later);
                T.Eq(AgentMdmPack.DownloadNotOn, why, "off by default: no snapshot, and the reason says how to turn the download on");
                T.Check(web.Asked == 0 && web.Saves == 0, "off by default: GitHub is not asked for anything (" + web.Asked + " questions, " + web.Saves + " downloads)");
                T.Check(runs == 0 && !later, "off by default: nothing runs, and it is not tried again");
                T.Check(Directory.GetDirectories(root).Length == 0, "off by default: no folder is made for a download");
                pv.Snapshot(Path.Combine(root, "b.json"), out tool, out later);
                T.Eq(1, log.Count, "off by default: agent.log says it once");

                // A PolicyVice the customer installed under Program Files is still used, without GitHub.
                string installed = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "PolicyVice" + Path.DirectorySeparatorChar + "PolicyVice.exe");
                if (ToolGet.UnderProgramFiles(installed))
                {
                    List<string> ran = new List<string>();
                    AgentPolicyVice have = new AgentPolicyVice(root, delegate { return false; }, null);
                    have.Installed = delegate { return installed; };
                    have.Exists = delegate (string f) { return f == installed; };
                    have.VersionOf = delegate (string f) { return "2.2.0"; };
                    have.RunSnapshot = delegate (string program, string file, Action<System.Diagnostics.Process> started) { ran.Add(program); File.WriteAllText(file, "{}"); return 0; };
                    T.Eq(null, have.Snapshot(Path.Combine(root, "c.json"), out tool, out later), "off by default: an installed PolicyVice is used");
                    T.Check(ran.Count == 1 && ran[0] == installed && tool == "PolicyVice 2.2.0 (installed)" && web.Asked == 0, "off by default: the installed one runs, and GitHub is not asked");
                    have.VersionOf = delegate (string f) { return "2.0.0"; };
                    why = have.Snapshot(Path.Combine(root, "d.json"), out tool, out later);
                    T.Check(why == AgentMdmPack.DownloadNotOn && ran.Count == 1 && web.Asked == 0, "off by default: an installed one that is too old is not run, and nothing is downloaded in its place");
                }

                // Turned on: as before 3.1.6.
                AgentPolicyVice on = new AgentPolicyVice(root, delegate { return false; }, null);
                on.Installed = delegate { return null; };
                on.RunSnapshot = pv.RunSnapshot;
                on.NoDownload = delegate (out bool l) { l = false; return null; };
                T.Eq(null, on.Snapshot(Path.Combine(root, "e.json"), out tool, out later), "turned on: PolicyVice is downloaded, checked and run");
                T.Check(web.Asked == 1 && web.Saves == 2 && runs == 1, "turned on: one question and two files from GitHub");
                // Turned off again while the agent runs: the checked copy of this run is still used, GitHub is not asked again.
                on.NoDownload = delegate (out bool l) { l = false; return AgentMdmPack.DownloadNotOn; };
                T.Eq(null, on.Snapshot(Path.Combine(root, "f.json"), out tool, out later), "turned off again: the copy already checked in this run is used");
                T.Check(web.Asked == 1 && web.Saves == 2, "turned off again: and GitHub is not asked again");
            }
            finally
            {
                ToolGet.Web = before;
                try { Directory.Delete(root, true); } catch (Exception) { }
            }
        }

        static AgentMdmPack Pack(string tmp, List<string> log)
        {
            Tools tools = new Tools();
            AgentMdmPack p = new AgentMdmPack(new MemStore(), Sid, new MdmPackMaker(tools, tmp), null, delegate (string x) { if (log != null) log.Add(x); });
            p.Background = false;
            return p;
        }

        static byte[] Signed(RSACryptoServiceProvider key, bool mdm, bool download, DateTime t)
        {
            AgentSettings st = AgentSettings.Make(mdm, download, t);
            st.Sign(key);
            return st.ToJson();
        }

        static void Gate()
        {
            string tmp = TempDir();
            try
            {
                using (RSACryptoServiceProvider key = UpdateKeys.Create())
                using (RSACryptoServiceProvider other = UpdateKeys.Create())
                {
                    string pub = UpdateKeys.PublicKey(key);
                    Session quiet = new Session();
                    bool later;

                    AgentMdmPack alone = Pack(tmp, null);
                    T.Eq(AgentMdmPack.DownloadNotOn, alone.NoDownload(out later), "gate: an agent without an update place and without the switch does not download");
                    T.Check(!later, "gate: and does not try again for it");
                    alone.LocalDownload = true;
                    T.Eq(null, alone.NoDownload(out later), "gate: with /policyvice-download it may");

                    // A new device with the switch, that reads its settings from a place: closed until they are read.
                    AgentMdmPack fresh = Pack(tmp, null);
                    fresh.LocalDownload = true;
                    fresh.UpdateKey = pub;
                    byte[] file = null;
                    bool fails = true;
                    fresh.ReadSettings = delegate { if (fails) throw new StoreException("The network is down."); return file; };
                    T.Eq(AgentMdmPack.DownloadNotYet, fresh.NoDownload(out later), "gate: before agent/settings.json was read, nothing is downloaded");
                    T.Check(later, "gate: and the snapshot is tried again later");
                    fresh.Cycle(quiet, T0);
                    T.Eq(AgentMdmPack.DownloadNotYet, fresh.NoDownload(out later), "gate: a read that failed is not a read");
                    fails = false;
                    file = Signed(other, true, true, T0);
                    fresh.Cycle(quiet, T0.AddMinutes(11));
                    T.Eq(AgentMdmPack.DownloadNotYet, fresh.NoDownload(out later), "gate: a file signed with another key is not a read either");
                    file = Encoding.UTF8.GetBytes("{\"mdmpack\":\"on\",\"policyvice\":\"download\",\"published\":\"2026-12-29T09:00:00Z\"}");
                    fresh.Cycle(quiet, T0.AddMinutes(22));
                    T.Eq(AgentMdmPack.DownloadNotYet, fresh.NoDownload(out later), "gate: nor is an unsigned one");
                    file = Signed(key, false, false, T0);
                    fresh.Cycle(quiet, T0.AddMinutes(33));
                    string off = fresh.NoDownload(out later);
                    T.Check(off != null && off.Contains("turned off in agent/settings.json") && fresh.CentrallyOff, "gate: the first file it reads says off: no download, also with the switch on the device: " + off);

                    AgentMdmPack none = Pack(tmp, null);
                    none.LocalDownload = true;
                    none.UpdateKey = pub;
                    none.ReadSettings = delegate { return null; };
                    none.Cycle(quiet, T0);
                    T.Eq(null, none.NoDownload(out later), "gate: a place with no settings file leaves it to the switch on the device");

                    List<string> log = new List<string>();
                    AgentMdmPack central = Pack(tmp, log);
                    central.UpdateKey = pub;
                    file = Signed(key, true, false, T0);
                    central.ReadSettings = delegate { return file; };
                    central.Cycle(quiet, T0);
                    T.Eq(AgentMdmPack.DownloadNotOn, central.NoDownload(out later), "gate: a settings file as 3.1.5 wrote it does not turn the download on");
                    file = Signed(key, true, true, T0.AddMinutes(5));
                    central.Cycle(quiet, T0.AddMinutes(11));
                    T.Eq(null, central.NoDownload(out later), "gate: the download turned on in Update the agents is followed");
                    T.Check(log.Contains("The PolicyVice download is turned on in agent/settings.json."), "gate: and agent.log says so");
                    file = Signed(key, true, false, T0.AddMinutes(1));
                    central.Cycle(quiet, T0.AddMinutes(22));
                    T.Eq(null, central.NoDownload(out later), "gate: an older file put back does not change it");
                    file = Signed(key, true, false, T0.AddMinutes(30));
                    central.Cycle(quiet, T0.AddMinutes(33));
                    T.Eq(AgentMdmPack.DownloadNotOn, central.NoDownload(out later), "gate: turned off again by a newer file");

                    // What is remembered over a restart of the agent, in the same session.
                    string state = Path.Combine(tmp, AgentMdmPack.StateFile);
                    AgentMdmPack first = new AgentMdmPack(new MemStore(), Sid, new MdmPackMaker(new Tools(), tmp), state, null);
                    first.UpdateKey = pub;
                    file = Signed(key, true, true, T0);
                    first.ReadSettings = delegate { return file; };
                    first.Cycle(quiet, T0);
                    AgentMdmPack second = new AgentMdmPack(new MemStore(), Sid, new MdmPackMaker(new Tools(), tmp), state, null);
                    second.UpdateKey = pub;
                    second.ReadSettings = delegate { throw new StoreException("The network is down."); };
                    T.Eq(null, second.NoDownload(out later), "gate: after a restart the setting it followed is still known");
                    File.WriteAllText(state, "session " + Sid + "\r\ncentral download\r\n");
                    AgentMdmPack forged = new AgentMdmPack(new MemStore(), Sid, new MdmPackMaker(new Tools(), tmp), state, null);
                    forged.UpdateKey = pub;
                    forged.ReadSettings = delegate { throw new StoreException("The network is down."); };
                    T.Check(forged.NoDownload(out later) != null, "gate: a state file without the time of a followed file turns nothing on");
                }
            }
            finally
            {
                try { Directory.Delete(tmp, true); } catch (Exception) { }
            }
        }

        // The agent of a device with MDM errors, as 3.1.6 installs it by default: the event logs go, GitHub is not asked.
        static void WholePack()
        {
            IReleaseWeb before = ToolGet.Web;
            string tmp = TempDir();
            try
            {
                Web web = Release();
                ToolGet.Web = web;
                MemStore store = new MemStore();
                Tools tools = new Tools();
                AgentMdmPack p = new AgentMdmPack(store, Sid, new MdmPackMaker(tools, tmp), null, null);
                p.Background = false;
                AgentPolicyVice pv = new AgentPolicyVice(tmp, delegate { return false; }, null);
                pv.Installed = delegate { return null; };
                pv.NoDownload = p.NoDownload;
                pv.RunSnapshot = delegate (string program, string file, Action<System.Diagnostics.Process> started) { File.WriteAllText(file, "{}"); return 0; };
                tools.PolicyVice = pv;
                Session s = WithErrors(3);
                p.Cycle(s, T0);
                bool sent = p.Cycle(s, T0.AddMinutes(2));
                T.Check(sent && store.Files.ContainsKey(MdmPack.BlobName(Sid)), "whole pack: the MDM pack still goes with the download off");
                T.Check(web.Asked == 0 && web.Saves == 0, "whole pack: and GitHub was not asked for anything");
                if (store.Files.ContainsKey(MdmPack.BlobName(Sid)))
                {
                    List<string> names = new List<string>();
                    string notes = "";
                    using (ZipArchive z = new ZipArchive(new MemoryStream(store.Files[MdmPack.BlobName(Sid)]), ZipArchiveMode.Read))
                        foreach (ZipArchiveEntry e in z.Entries)
                        {
                            names.Add(e.FullName);
                            if (e.FullName.EndsWith(".txt", StringComparison.OrdinalIgnoreCase)) using (StreamReader r = new StreamReader(e.Open())) notes += r.ReadToEnd();
                        }
                    T.Check(names.Contains(MdmPack.AdminName) && names.Contains(MdmPack.OperationalName) && !names.Contains(MdmPack.SnapshotName), "whole pack: it has the two event logs and no snapshot: " + string.Join(", ", names.ToArray()));
                    T.Check(notes.Contains("No PolicyVice snapshot: " + AgentMdmPack.DownloadNotOn), "whole pack: its notes say why there is no snapshot");
                }
                p.Stamp(s);
                MdmPackEntry entry = MdmPackInfo.Newest(s, false);
                T.Check(entry != null && !entry.Snapshot && entry.Note.Contains("download from GitHub is not turned on"), "whole pack: the viewer is told why: " + (entry == null ? "" : entry.Note));
                T.Check(!p.Cycle(s, T0.AddMinutes(40)) && web.Asked == 0, "whole pack: no pack is sent again for a snapshot that will not come");

                // The same device with the switch: the snapshot is in the pack.
                MemStore store2 = new MemStore();
                Tools tools2 = new Tools();
                AgentMdmPack p2 = new AgentMdmPack(store2, Sid, new MdmPackMaker(tools2, tmp), null, null);
                p2.Background = false;
                p2.LocalDownload = true;
                AgentPolicyVice pv2 = new AgentPolicyVice(tmp, delegate { return false; }, null);
                pv2.Installed = delegate { return null; };
                pv2.NoDownload = p2.NoDownload;
                pv2.RunSnapshot = pv.RunSnapshot;
                tools2.PolicyVice = pv2;
                Session s2 = WithErrors(3);
                p2.Cycle(s2, T0);
                p2.Cycle(s2, T0.AddMinutes(2));
                p2.Stamp(s2);
                MdmPackEntry with = MdmPackInfo.Newest(s2, true);
                T.Check(with != null && with.Snapshot && web.Asked == 1, "whole pack: with /policyvice-download the snapshot is there, from one question to GitHub");
            }
            finally
            {
                ToolGet.Web = before;
                try { Directory.Delete(tmp, true); } catch (Exception) { }
            }
        }

        static void Scripts()
        {
            string[] names = { "Install-TrackViceAgent.ps1", "Install-TrackViceAgent-Links.ps1", "Install-TrackViceAgent-Share.ps1" };
            string[] embedded = { AgentScriptTemplate.Text, AgentScriptTemplate.Links, AgentScriptTemplate.Share };
            for (int k = 0; k < names.Length; k++)
            {
                string s = File.ReadAllText(Path.Combine("agent", names[k])).Replace("\r\n", "\n");
                T.Check(System.Text.RegularExpressions.Regex.IsMatch(s, @"(?m)^\$PolicyViceDownload = \$false\s+#"), names[k] + ": $PolicyViceDownload is $false as the script comes");
                T.Check(System.Text.RegularExpressions.Regex.IsMatch(s, @"if \(\$MdmPack -and \$PolicyViceDownload\) \{\s*\$arguments \+= '/policyvice-download'\s*\}"), names[k] + ": only $PolicyViceDownload = $true adds /policyvice-download");
                T.Eq(1, Count(s, "/policyvice-download"), names[k] + ": and nothing else does");
                T.Check(s.IndexOf("github", StringComparison.OrdinalIgnoreCase) == s.IndexOf("GitHub release for the snapshot", StringComparison.Ordinal) && Count(s.ToLowerInvariant(), "github") == 2, names[k] + ": the script itself asks GitHub for nothing");
                T.Check(embedded[k].Replace("\r\n", "\n").TrimStart('\uFEFF') == s.TrimStart('\uFEFF'), names[k] + ": the copy inside TrackVice is the same");
            }
        }

        static void Words()
        {
            T.Check(MdmPackWords.PackDesc(true).Contains("a PolicyVice snapshot where there is one") && !MdmPackWords.PackDesc(true).Contains("logs and a PolicyVice snapshot"), "words: Send the MDM pack no longer promises a snapshot from every device");
            string off = MdmPackWords.DownloadDesc(true, false, false);
            T.Check(off.StartsWith("Off: the agents ask GitHub for nothing.", StringComparison.Ordinal) && off.Contains("installed on the device"), "words: off says what it means: " + off);
            string on = MdmPackWords.DownloadDesc(true, true, false);
            T.Check(on.Contains("github.com/Baldissera88/PolicyVice") && on.Contains("as SYSTEM") && on.Contains("no release key"), "words: on says where it comes from, how it runs, and that only the checksum is checked: " + on);
            T.Check(MdmPackWords.DownloadDesc(true, true, true).Contains("signature with the release key"), "words: with a release key it says the signature is checked");
            T.Check(MdmPackWords.DownloadDesc(false, true, false).Contains("ask GitHub for nothing"), "words: with the MDM pack off the download is not used");
            string ui = File.ReadAllText(Path.Combine("src", "Ui.Publish.cs"));
            T.Check(ui.Contains("tPv.On = Prefs.Get(MdmPackWords.DownloadPref, \"0\") == \"1\";"), "words: the setting in Update the agents starts off");
            T.Check(ui.Contains("pv = tMdm.On && tPv.On") && Count(ui, "UpdateLocations.SaveSettings(") == 2 && Count(ui, ", mdm, pv, key, DateTime.UtcNow,") == 2, "words: and both Update the agents and Save to the places write it");
            Finding mdm = new Finding { Kind = FindingKinds.MdmErrors, Severity = 1, TimeUtc = T0 };
            string hint = FindingTools.Hint(mdm, false, true, null, null, false, "3.1.6");
            T.Check(hint != null && hint.Contains("when PolicyVice is installed on the device or its download is turned on") && !hint.Contains("event log and a PolicyVice snapshot by itself"), "words: the hint under an MDM finding does not promise a snapshot: " + hint);
            T.Check(DiagnosticsSupport.WhatIsCollected().Contains("when PolicyVice is installed on the device or its download is turned on"), "words: Collect diagnostics says when a snapshot is part of it");
        }

        static int Count(string text, string part)
        {
            int n = 0, at = 0;
            while ((at = text.IndexOf(part, at, StringComparison.Ordinal)) >= 0) { n++; at += part.Length; }
            return n;
        }
    }
}
