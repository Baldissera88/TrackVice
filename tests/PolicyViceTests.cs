namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Text;

    // PolicyVice is got the same way as LogVice, from its own repository. And which tool helps with which finding.
    public static class PolicyViceTests
    {
        const string Dl = "https://github.com/Baldissera88/PolicyVice/releases/download/v2.2.0/";

        sealed class FakeWeb : IReleaseWeb
        {
            public readonly Dictionary<string, byte[]> Files = new Dictionary<string, byte[]>();
            public string Reply;
            public string Text(string url) { return Reply; }
            public void Save(string url, string path, Action<long, long> progress, Func<bool> cancelled)
            {
                byte[] b;
                if (!Files.TryGetValue(url, out b)) throw new System.Net.WebException("not found");
                File.WriteAllBytes(path, b);
            }
        }

        static string Asset(string name, long size)
        {
            return "{\"name\":\"" + name + "\",\"size\":" + size + ",\"browser_download_url\":\"" + Dl + name + "\"}";
        }

        static string Reply(string repo)
        {
            return "{\"tag_name\":\"v2.2.0\",\"html_url\":\"https://github.com/" + repo + "/releases/tag/v2.2.0\",\"assets\":["
                + Asset("PolicyVice.exe", 1700000) + "," + Asset("PolicyVice.msi", 2100000) + "," + Asset("SHA256SUMS.txt", 180) + "]}";
        }

        static LogViceContext Ctx(bool admin)
        {
            LogViceContext c = new LogViceContext();
            c.Window = true;
            c.Admin = admin;
            return c;
        }

        public static void Run()
        {
            IReleaseWeb web = ToolGet.Web;
            Func<string, int> msi = ToolGet.RunMsi;
            ToolGet pv = ToolGet.PolicyVice;
            Func<string> installed = pv.InstalledExe;
            string root = Path.Combine(Path.GetTempPath(), "tv-policyvice-tests-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(root);
            try
            {
                Names();
                Get(root);
                Find(root);
                Arguments();
                Findings();
            }
            finally
            {
                ToolGet.Web = web;
                ToolGet.RunMsi = msi;
                pv.InstalledExe = installed;
                pv.KeepFolder = null;
                pv.SessionExe = null;
                try { Directory.Delete(root, true); } catch (Exception) { }
            }
        }

        static void Names()
        {
            ToolGet pv = ToolGet.PolicyVice;
            T.Eq("Baldissera88/PolicyVice", pv.Repo, "PolicyVice comes from its own repository");
            T.Eq("https://api.github.com/repos/Baldissera88/PolicyVice/releases/latest", pv.ApiUrl, "the address asked for its latest release");
            T.Eq("PolicyVice.msi", pv.MsiName, "its MSI");
            T.Eq("PolicyVice.exe", pv.ExeName, "its exe");
            T.Eq("PolicyVicePath", pv.PrefName, "where a chosen PolicyVice.exe is remembered");
            T.Eq(LogViceGet.Repo, ToolGet.LogVice.Repo, "LogVice keeps its repository");
            T.Eq(LogViceGet.PrefName, ToolGet.LogVice.PrefName, "and where its path is remembered");

            LogViceRelease r = new LogViceRelease();
            pv.Parse(Reply("Baldissera88/PolicyVice"), r);
            T.Check(r.Error == null && r.Version == "2.2.0", "a PolicyVice release reply parses");
            T.Eq(Dl + "PolicyVice.exe", r.Exe.Url, "the exe of PolicyVice's own release");
            T.Check(pv.Question(r).Contains("PolicyVice is not on this PC") && pv.Question(r).Contains("2.2.0"), "the question names PolicyVice and the version");
            T.Check(pv.WhatHappens(LogViceWay.Install, r, true).Contains("installs PolicyVice for everyone on this PC and opens it"), "what Download and open does, for PolicyVice");
            T.Check(!pv.WhatHappens(LogViceWay.Keep, r, true).Contains("LogVice"), "nothing about LogVice in the PolicyVice text");

            // A reply that names another repository's files is not taken: only PolicyVice's own releases count.
            LogViceRelease other = new LogViceRelease();
            pv.Parse(Reply("Baldissera88/PolicyVice").Replace("Baldissera88/PolicyVice/releases/download", "Someone/Else/releases/download"), other);
            T.Check(other.Error != null, "files of another repository are not taken: " + other.Error);

            string reason;
            LogViceContext pe = Ctx(true);
            pe.WinPE = true;
            T.Eq(LogViceWay.NeedsWindows, pv.Way(pe, out reason), "not in Windows PE");
            T.Check(reason.Contains("PolicyVice needs the full Windows") && !reason.Contains("logs"), "and the reason is about PolicyVice: " + reason);
            LogViceContext sys = Ctx(true);
            sys.System = true;
            T.Eq(LogViceWay.Blocked, pv.Way(sys, out reason), "not as SYSTEM");
            T.Eq(LogViceWay.Install, pv.Way(Ctx(true), out reason), "an administrator installs the MSI");
            T.Eq(LogViceWay.Keep, pv.Way(Ctx(false), out reason), "a user keeps the exe");
        }

        static FakeWeb Web(string root, bool goodHash)
        {
            FakeWeb w = new FakeWeb();
            w.Reply = Reply("Baldissera88/PolicyVice");
            byte[] exe = Encoding.ASCII.GetBytes("MZ PolicyVice exe");
            byte[] msi = Encoding.ASCII.GetBytes("MSI PolicyVice");
            string tmp = Path.Combine(root, "hash-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tmp);
            File.WriteAllBytes(Path.Combine(tmp, "PolicyVice.exe"), goodHash ? exe : Encoding.ASCII.GetBytes("something else"));
            File.WriteAllBytes(Path.Combine(tmp, "PolicyVice.msi"), msi);
            string sums = AppUpdate.Sums(new string[] { Path.Combine(tmp, "PolicyVice.exe"), Path.Combine(tmp, "PolicyVice.msi") });
            w.Files[Dl + "PolicyVice.exe"] = exe;
            w.Files[Dl + "PolicyVice.msi"] = msi;
            w.Files[Dl + "SHA256SUMS.txt"] = Encoding.ASCII.GetBytes(sums);
            ToolGet.Web = w;
            return w;
        }

        static void Get(string root)
        {
            ToolGet pv = ToolGet.PolicyVice;
            pv.KeepFolder = Path.Combine(root, "keep");
            string logKeep = ToolGet.LogVice.KeepFolder;
            int msiRuns = 0;
            ToolGet.RunMsi = delegate (string f) { msiRuns++; return 0; };

            Web(root, true);
            LogViceRelease r = pv.Latest();
            MemoryUpdatePrefs prefs = new MemoryUpdatePrefs();
            LogViceResult res = pv.Get(r, Ctx(false), Path.Combine(root, "w1"), prefs, null, null);
            string expect = Path.Combine(pv.KeepFolder, "PolicyVice.exe");
            T.Eq(LogViceWay.Keep, res.Way, "a user gets PolicyVice.exe in TrackVice's folder");
            T.Check(File.Exists(expect) && res.Exe == expect, "the checked exe is there");
            T.Eq(expect, prefs.Get("PolicyVicePath"), "and it is remembered under PolicyVice's own name");
            T.Check(prefs.Get(LogViceGet.PrefName) == null, "LogVice's remembered path is not touched");
            T.Eq(logKeep, ToolGet.LogVice.KeepFolder, "nor LogVice's folder");
            T.Eq(0, msiRuns, "nothing is installed for a user");

            pv.InstalledExe = delegate { return Path.Combine(root, "pf", "PolicyVice.exe"); };
            LogViceResult inst = pv.Get(r, Ctx(true), Path.Combine(root, "w2"), new MemoryUpdatePrefs(), null, null);
            T.Eq(LogViceWay.Install, inst.Way, "an administrator installs PolicyVice.msi");
            T.Eq(1, msiRuns, "the MSI ran once");
            T.Eq(Path.Combine(root, "pf", "PolicyVice.exe"), inst.Exe, "the exe is where the MSI puts it");

            ToolGet.RunMsi = delegate (string f) { return 1223; };
            string err = null;
            try { pv.Get(r, Ctx(true), Path.Combine(root, "w3"), null, null, null); } catch (LogViceException ex) { err = ex.Message; }
            T.Check(err != null && err.StartsWith("PolicyVice was not installed"), "no administrator rights: said for PolicyVice: " + err);

            Web(root, false);
            pv.KeepFolder = Path.Combine(root, "keep-bad");
            err = null;
            try { pv.Get(pv.Latest(), Ctx(false), Path.Combine(root, "w4"), null, null, null); } catch (LogViceException ex) { err = ex.Message; }
            T.Check(err != null && err.Contains("does not match its checksum") && err.Contains("download PolicyVice from"), "a wrong hash stops, with PolicyVice's release page: " + err);
            T.Check(!File.Exists(Path.Combine(pv.KeepFolder, "PolicyVice.exe")), "and nothing is kept");
        }

        static void Find(string root)
        {
            ToolGet pv = new ToolGet("PolicyVice");
            pv.KeepFolder = Path.Combine(root, "find-keep");
            pv.InstalledExe = delegate { return @"C:\Program Files\PolicyVice\PolicyVice.exe"; };
            HashSet<string> there = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Func<string, bool> exists = delegate (string p) { return there.Contains(p); };
            Func<string, string> dir = delegate (string name) { return name == "PolicyVice" ? @"D:\Tools\PolicyVice" : null; };
            Func<string, string> none = delegate (string name) { return null; };

            T.Eq(null, pv.Find(null, false, none, none, null, exists), "nowhere: not found");
            there.Add(@"C:\Program Files\PolicyVice\PolicyVice.exe");
            T.Eq(@"C:\Program Files\PolicyVice\PolicyVice.exe", pv.Find(null, false, none, none, null, exists), "found in Program Files");
            there.Add(Path.Combine(@"D:\Tools\PolicyVice", "PolicyVice.exe"));
            T.Eq(Path.Combine(@"D:\Tools\PolicyVice", "PolicyVice.exe"), pv.Find(null, false, dir, none, null, exists), "where its MSI registered it comes first");
            there.Add(@"E:\usb\PolicyVice.exe");
            T.Eq(@"E:\usb\PolicyVice.exe", pv.Find(@"E:\usb\PolicyVice.exe", false, dir, none, null, exists), "a user's chosen path comes before that");
            T.Check(pv.Find(@"E:\usb\PolicyVice.exe", true, dir, none, null, exists) != @"E:\usb\PolicyVice.exe", "as administrator a chosen path outside Program Files is not trusted");
            string kept = Path.Combine(pv.KeepFolder, "PolicyVice.exe");
            there.Clear();
            there.Add(kept);
            T.Eq(kept, pv.Find(null, false, none, none, null, exists), "the copy Download kept for this user is found");
            T.Eq(null, pv.Find(null, true, none, none, null, exists), "but not used as administrator: a user could have changed it");
            there.Clear();
            there.Add(Path.Combine(@"C:\Apps\TrackVice", "PolicyVice.exe"));
            T.Eq(Path.Combine(@"C:\Apps\TrackVice", "PolicyVice.exe"), pv.Find(null, false, none, none, @"C:\Apps\TrackVice", exists), "beside TrackVice.exe is found");
            there.Clear();
            there.Add(Path.Combine(@"C:\Apps\TrackVice", "LogVice.exe"));
            T.Eq(null, pv.Find(null, false, none, none, @"C:\Apps\TrackVice", exists), "LogVice.exe is not PolicyVice");
        }

        static void Arguments()
        {
            T.Eq("--theme dark", LogViceLink.PolicyViceArguments("Dark", null), "PolicyVice starts with the theme TrackVice has");
            T.Eq("", LogViceLink.PolicyViceArguments("no such theme", null), "an unknown theme is left out");
            T.Eq("", LogViceLink.PolicyViceArguments(null, null), "no theme, no arguments");
            string a = LogViceLink.PolicyViceArguments("vice", @"C:\Temp\my device.json");
            T.Check(a.StartsWith("\"") && a.Contains("my device.json") && a.EndsWith("--theme vice"), "a snapshot comes first, quoted: " + a);
            T.Check(!LogViceLink.PolicyViceArguments("dark\" /snapshot C:\\x", null).Contains("/snapshot"), "a theme name cannot add an option");
        }

        static void Findings()
        {
            int line;
            Finding mdm = new Finding();
            mdm.Kind = FindingKinds.MdmErrors;
            T.Eq(LogViceLink.MdmAdmin, FindingTools.LogTarget(mdm, out line), "MDM errors open the MDM Admin channel");
            T.Eq("MDM events in LogVice", FindingTools.LogLabel(mdm), "and the button says so");
            T.Check(FindingTools.Policy(mdm), "PolicyVice helps with MDM errors");
            T.Check(FindingTools.Hint(mdm, true).Contains("Policies in PolicyVice"), "on this PC the hint names both buttons");
            T.Check(FindingTools.Hint(mdm, false).Contains("start it on the device itself"), "for another device the hint says PolicyVice reads the PC it runs on");
            T.Eq("Policies in PolicyVice", FindingTools.PolicyLabel(true), "the button on this PC");
            T.Eq("PolicyVice on this PC", FindingTools.PolicyLabel(false), "the button when TrackVice shows another device");

            T.Eq("MDM events in LogVice", FindingTools.LogLabel(mdm, true, false), "on this PC the MDM event log opens as it is");
            T.Eq(FindingTools.CollectLabel, FindingTools.LogLabel(mdm, false, true), "a device with the agent: collect diagnostics, which bring its MDM event log");
            T.Eq(null, FindingTools.LogLabel(mdm, false, false), "a saved session or Intune: no event log to open, no button");
            T.Check(FindingTools.Hint(mdm, false).StartsWith("Collect diagnostics"), "and the hint for another device starts with what works there");

            Finding log = new Finding();
            log.Kind = FindingKinds.Failed;
            log.Hint = "Look at the installer.";
            log.Evidence = new Evidence(EvidenceKinds.LogLine, @"C:\Windows\CCM\Logs\AppEnforce.log", 412, "x");
            T.Eq(@"C:\Windows\CCM\Logs\AppEnforce.log", FindingTools.LogTarget(log, out line), "a finding with a log line opens that log");
            T.Eq(412, line, "at its line");
            T.Eq("Open in LogVice", FindingTools.LogLabel(log), "with the plain button");
            T.Eq("Open in LogVice", FindingTools.LogLabel(log, false, true), "a log file opens for a device with the agent too: its logs are uploaded");
            T.Check(!FindingTools.Policy(log), "PolicyVice is not offered for a failed install");
            T.Eq("Look at the installer.", FindingTools.Hint(log, true), "other findings keep their own hint");

            Finding evt = new Finding();
            evt.Kind = FindingKinds.Reboot;
            evt.Evidence = new Evidence(EvidenceKinds.EventRecord, "Microsoft-Windows-Shell-Core/Operational", 7, "x");
            T.Eq("evt:Microsoft-Windows-Shell-Core/Operational", FindingTools.LogTarget(evt, out line), "an event record opens its channel");
            T.Eq("Event log in LogVice", FindingTools.LogLabel(evt), "and the button says event log");

            Finding reg = new Finding();
            reg.Kind = FindingKinds.Failed;
            reg.Evidence = new Evidence(EvidenceKinds.Registry, @"HKLM\SOFTWARE\x", 0, "x");
            T.Eq(null, FindingTools.LogTarget(reg, out line), "a registry value has nothing to open in LogVice");
            T.Eq(null, FindingTools.LogLabel(reg), "so no button from the finding itself");
            T.Eq(null, FindingTools.LogTarget(null, out line), "no finding, nothing to open");
            T.Check(!FindingTools.Policy(null) && FindingTools.Hint(null, true) == null, "no finding, no PolicyVice and no hint");

            T.Eq("LogVice 2.1.0", ToolsMenu.Heading("LogVice", "2.1.0", true), "the menu heading has the version of the tool on this PC");
            T.Eq("PolicyVice", ToolsMenu.Heading("PolicyVice", null, true), "found without a version: the name alone");
            T.Check(ToolsMenu.Heading("PolicyVice", null, false).StartsWith("PolicyVice") && ToolsMenu.Heading("PolicyVice", null, false).Contains("not on this PC yet"), "not found: the heading says so");
            T.Eq("Policies on this PC", ToolsMenu.PolicyEntry(true), "PolicyVice is here: the entry opens it");
            T.Check(ToolsMenu.PolicyEntry(false).StartsWith("Get PolicyVice"), "PolicyVice is not here: the entry gets it first");
        }
    }
}
