namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.IO.Compression;
    using System.Security.Cryptography;
    using System.Text;

    // 3.0.1 package C, collecting diagnostics: the apps registry file.
    public static class V301DiagTests
    {
        static readonly DateTime Now = new DateTime(2026, 12, 16, 10, 0, 0, DateTimeKind.Utc);
        const string Sid = "7a1e0c52000143c39a115d2b7e9f0a77";

        sealed class MemStore : ISessionStore
        {
            public readonly Dictionary<string, byte[]> Files = new Dictionary<string, byte[]>();
            public string Title { get { return "memory"; } }
            public void Put(string name, byte[] data, Dictionary<string, string> meta) { Files[name] = data; }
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

        sealed class Runner : IDiagRunner
        {
            public readonly HashSet<DiagTool> Missing = new HashSet<DiagTool>();
            public readonly List<string> Calls = new List<string>();
            public bool Exists(DiagTool tool) { return false; }
            public int Run(DiagTool tool, string cabFolder, out string output)
            {
                Calls.Add(DiagCommands.Arguments(tool, cabFolder));
                output = "";
                if (tool == DiagTool.Dsreg) return 0;
                if (Missing.Contains(tool)) return 1;
                string k = DiagCommands.RegKey(tool);
                if (k == null) return 1;
                output = "HKEY_LOCAL_MACHINE\\" + k.Substring(5) + "\n    Marker    REG_SZ    " + tool + "\n" +
                    "    O365ProPlusRetail.EmailAddress    REG_SZ    kim@contoso.com\n" +
                    "    Link    REG_SZ    https://contoso.blob.core.windows.net/x?sv=2022-11-02&sig=AbCdEf123456%2Fxyz&se=2027-01-01\n";
                return 0;
            }
        }

        static Dictionary<string, string> Collect(Runner runner)
        {
            RSACryptoServiceProvider key = UpdateKeys.Create();
            MemStore requests = new MemStore(), upload = new MemStore();
            string tmp = Path.Combine(Path.GetTempPath(), "trackvice-v301diag-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tmp);
            AgentDiagnostics d = new AgentDiagnostics(requests, upload, UpdateKeys.PublicKey(key), Sid,
                delegate (Session x) { return DeviceLogs.Build(x, new List<KeyValuePair<string, string>>()); }, true, runner, null, tmp, delegate (string x) { });
            d.Background = false;
            Session s = new Session();
            s.Computer = "CONTOSO-LT0417";
            s.AppVersion = "3.0.1";
            DiagnosticsRequest.Publish(requests, key, Sid, Now);
            for (int k = 0; k < 3; k++) { d.Cycle(s, true, Now.AddSeconds(k)); d.Stamp(s); }
            DiagnosticsEntry e = DiagnosticsStatus.Of(s)[0];
            Dictionary<string, string> zip = new Dictionary<string, string>();
            using (ZipArchive a = new ZipArchive(new MemoryStream(upload.Files[e.Blob]), ZipArchiveMode.Read))
                foreach (ZipArchiveEntry f in a.Entries)
                    using (StreamReader r = new StreamReader(f.Open(), Encoding.UTF8)) zip[f.FullName] = r.ReadToEnd();
            try { Directory.Delete(tmp, true); } catch (Exception) { }
            return zip;
        }

        public static void Run()
        {
            DiagAppsFile();
            DiagAppsMissing();
            DiagLongest();
        }

        static void DiagAppsFile()
        {
            Runner runner = new Runner();
            Dictionary<string, string> zip = Collect(runner);
            T.Check(zip.ContainsKey(AgentDiagnostics.AppsName), "v301 diag: apps-registry.txt is in the bundle");
            string apps = zip[AgentDiagnostics.AppsName];
            T.Check(apps.Contains("; HKLM\\SOFTWARE\\Microsoft\\OfficeCSP\r\n"), "v301 diag: OfficeCSP header");
            T.Check(apps.Contains("; HKLM\\SOFTWARE\\Microsoft\\Office\\ClickToRun\\Configuration\r\n"), "v301 diag: ClickToRun header");
            T.Check(apps.Contains("; HKLM\\SOFTWARE\\Microsoft\\EnterpriseDesktopAppManagement\r\n"), "v301 diag: EnterpriseDesktopAppManagement header");
            T.Check(apps.Contains("; HKLM\\SOFTWARE\\Policies\\Microsoft\\office\\16.0\\common\\officeupdate\r\n"), "v301 diag: office update policy header");
            T.Check(apps.Contains("Marker    REG_SZ    OfficeCsp") && apps.Contains("Marker    REG_SZ    ClickToRun") && apps.Contains("Marker    REG_SZ    DesktopAppManagement"), "v301 diag: the key contents are in");
            T.Check(!apps.Contains("AbCdEf123456"), "v301 diag: a signature in a link is masked");
            T.Check(!apps.Contains("kim@contoso.com"), "v301 diag: an e-mail address is masked");
            T.Check(zip[LogBundle.IndexName].Contains(AgentDiagnostics.AppsName + "\t"), "v301 diag: the index lists apps-registry.txt");
            string ime = zip[AgentDiagnostics.ImeName];
            T.Check(ime.Contains("; HKLM\\SOFTWARE\\Microsoft\\IntuneManagementExtension\\Win32Apps") && ime.Contains("; HKLM\\SOFTWARE\\Microsoft\\IntuneManagementExtension\\SideCarPolicies"), "v301 diag: ime-registry.txt keeps both IME keys");
            T.Check(!ime.Contains("OfficeCSP"), "v301 diag: ime-registry.txt has no apps keys");
            int regCalls = 0;
            foreach (string c in runner.Calls) if (c.StartsWith("query \"HKLM\\SOFTWARE\\", StringComparison.Ordinal) && c.EndsWith("\" /s", StringComparison.Ordinal)) regCalls++;
            T.Eq(7, regCalls, "v301 diag: seven registry queries (3.0.5 added EnterpriseModernAppManagement), all read only");
        }

        static void DiagAppsMissing()
        {
            Runner runner = new Runner();
            runner.Missing.Add(DiagTool.OfficeCsp);
            runner.Missing.Add(DiagTool.OfficeUpdatePolicy);
            Dictionary<string, string> zip = Collect(runner);
            string apps = zip[AgentDiagnostics.AppsName];
            T.Check(apps.Contains("; HKLM\\SOFTWARE\\Microsoft\\OfficeCSP\r\n; not found or not readable (code 1)"), "v301 diag: a missing key says so");
            T.Check(apps.Contains("Marker    REG_SZ    ClickToRun"), "v301 diag: the other keys are still read");
        }

        static void DiagLongest()
        {
            double ms = DiagCommands.TimeoutMs(DiagTool.Dsreg) + 6 * 60000 + DiagCommands.TimeoutMs(DiagTool.MdmDiagnostics);
            T.Check(DiagCommands.Longest.TotalMilliseconds >= ms, "v301 diag: Longest counts every registry tool");
        }
    }
}
