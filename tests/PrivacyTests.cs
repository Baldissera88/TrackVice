namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Text;

    // Data kept on the PC is minimised (history without device names, recent devices with an age, downloads.log with a
    // year), a device can be forgotten, and the Security check of the PC says the right thing for each fact.
    public static class PrivacyTests
    {
        static readonly DateTime Now = new DateTime(2026, 12, 2, 10, 0, 0, DateTimeKind.Utc);

        public static void Run()
        {
            History();
            HistoryTime();
            Recent();
            DownloadLog();
            Forget();
            Acls();
            Dpapi();
            Lines();
            SignInValues();
            Inventory();
            AssignedApps();
            AgentCheckTests.Run();
            HardeningTests.Run();
        }

        // 3.0.5: the list of assigned apps is in the session only. The masked copy has no secret in a name, the list the
        // device sends for the list view (the summary) holds none of it, and no SID or link is saved with a record.
        static void AssignedApps()
        {
            Session s = new Session();
            s.Computer = "CONTOSO-LT0417";
            s.Upsert(new AssignedApp { Id = "b1000000-0000-4000-8000-000000000001", Name = "Contoso Tool token=AbCdEf123456789", Kind = Kinds.Win32App, Target = AppGroups.User, Intent = AppGroups.Required, Source = AssignedSources.Ime, SeenUtc = Now });
            s.Upsert(new AssignedApp { Id = "contoso.whiteboard_8wekyb3d8bbwe", Name = "Contoso Whiteboard", Kind = Kinds.StoreApp, Source = AssignedSources.Mdm, Context = "User", Status = "3", SeenUtc = Now });
            Session c = Secrets.MaskedCopy(s);
            T.Check(c.Assigned[0].Name.IndexOf("AbCdEf123456789", StringComparison.Ordinal) < 0, "privacy: a secret in an assigned app name is masked");
            T.Check(c.ToJson().IndexOf("AbCdEf123456789", StringComparison.Ordinal) < 0, "privacy: and is nowhere in the masked session");
            Dictionary<string, string> m = AgentData.Summary(s, Now, false);
            foreach (KeyValuePair<string, string> kv in m)
            {
                T.Check(kv.Key.IndexOf("assign", StringComparison.OrdinalIgnoreCase) < 0, "privacy: the summary has no assigned key (" + kv.Key + ")");
                T.Check((kv.Value ?? "").IndexOf("Whiteboard", StringComparison.Ordinal) < 0 && (kv.Value ?? "").IndexOf("Contoso Tool", StringComparison.Ordinal) < 0, "privacy: the summary has no assigned app name (" + kv.Key + ")");
            }
            string json = s.ToJson();
            T.Check(json.IndexOf("S-1-", StringComparison.Ordinal) < 0 && json.IndexOf("http", StringComparison.OrdinalIgnoreCase) < 0, "privacy: no SID and no link in the saved records");
        }

        static HistoryRun Run(string id)
        {
            HistoryRun r = new HistoryRun();
            r.Id = id;
            r.Customer = "Contoso";
            r.Kind = "Autopilot";
            r.Profile = "Standard";
            r.EndUtc = Now.AddDays(-1);
            r.Total = 1800;
            return r;
        }

        static void History()
        {
            string raw = "CONTOSO-LT0417|638685120000000000";
            string h = DeploymentHistory.HiddenId(raw);
            T.Check(h.StartsWith(DeploymentHistory.IdPrefix, StringComparison.Ordinal) && h.Length == 3 + 32, "history: the id is a hash");
            T.Eq(h, DeploymentHistory.HiddenId(h), "history: a hash stays as it is");
            T.Eq(h, DeploymentHistory.HiddenId(raw.ToLowerInvariant()), "history: case does not matter");
            T.Check(DeploymentHistory.HiddenId("OTHER|638685120000000000") != h, "history: another device is another hash");

            DeploymentHistory d = new DeploymentHistory();
            T.Check(d.Add(Run(raw)), "history: a run is added");
            string json = d.ToJson();
            T.Check(json.IndexOf("CONTOSO-LT0417", StringComparison.OrdinalIgnoreCase) < 0, "history: no device name in history.json");
            T.Check(!d.Add(Run(raw)), "history: the same run is counted once");

            // A file from 2.2.1 and before has the names in it: read, hashed, and written again.
            string old = json.Replace(h, raw);
            T.Check(old.IndexOf("CONTOSO-LT0417", StringComparison.Ordinal) >= 0, "history: the old file has the name");
            DeploymentHistory back = DeploymentHistory.TryFromJson(old);
            T.Check(back != null && back.Count == 1, "history: the old file is read");
            T.Check(back.Dirty, "history: an old file is written again");
            T.Check(back.ToJson().IndexOf("CONTOSO-LT0417", StringComparison.OrdinalIgnoreCase) < 0, "history: and loses the name");
            T.Check(!back.Add(Run(raw)), "history: a run learnt again after the upgrade is still counted once");
            T.Check(!DeploymentHistory.TryFromJson(json).Dirty, "history: a new file is not written again for nothing");
        }

        // A full history (500 profiles x 20 runs) from before the ids were hashed is read in well under the budget.
        static void HistoryTime()
        {
            DeploymentHistory big = new DeploymentHistory();
            for (int k = 0; k < DeploymentHistory.MaxKeys; k++)
                for (int i = 0; i < DeploymentHistory.MaxPerKey; i++)
                {
                    HistoryRun r = Run("h1:" + k + "-" + i);
                    r.Profile = "Profile " + k;
                    r.EndUtc = Now.AddMinutes(-(k * 100 + i));
                    big.Add(r);
                }
            string old = big.ToJson();
            for (int k = 0; k < 50; k++) old = old.Replace("h1:" + k + "-", "DEVICE-" + k + "|");
            System.Diagnostics.Stopwatch w = System.Diagnostics.Stopwatch.StartNew();
            DeploymentHistory back = DeploymentHistory.TryFromJson(old);
            w.Stop();
            System.Diagnostics.Stopwatch w2 = System.Diagnostics.Stopwatch.StartNew();
            DeploymentHistory.TryFromJson(big.ToJson());
            w2.Stop();
            Console.WriteLine("  history.json of " + back.Count + " runs: read and hashed in " + w.ElapsedMilliseconds + " ms; already hashed, read in " + w2.ElapsedMilliseconds + " ms");
            T.Check(back.Count == DeploymentHistory.MaxKeys * DeploymentHistory.MaxPerKey && back.Dirty, "history: a full old file is read");
            T.Check(w.ElapsedMilliseconds < 20000, "history: reading a full file stays within 20 s");
        }

        static RecentDevice R(string device, string id, DateTime seen, bool pinned)
        {
            RecentDevice d = new RecentDevice();
            d.Source = RecentSources.Agent;
            d.Customer = "Contoso";
            d.Device = device;
            d.Id = id;
            d.User = "anna@contoso.com";
            d.LastSeenUtc = seen;
            d.Pinned = pinned;
            return d;
        }

        static void Recent()
        {
            T.Check(RecentStore.Stale(R("A", "a", Now.AddDays(-91), false), Now), "recent: 91 days is stale");
            T.Check(!RecentStore.Stale(R("A", "a", Now.AddDays(-89), false), Now), "recent: 89 days is not");
            T.Check(!RecentStore.Stale(R("A", "a", Now.AddDays(-400), true), Now), "recent: a pinned device stays");

            string dir = Path.Combine(Path.GetTempPath(), "tv-privacy-" + Guid.NewGuid().ToString("N"));
            string path = Path.Combine(dir, "recent.txt");
            try
            {
                Directory.CreateDirectory(dir);
                StringBuilder b = new StringBuilder("#TrackVice recent devices 1\r\n");
                b.Append(RecentStore.Format(R("OLD-PC", "sessions/old.json.gz", Now.AddDays(-200), false))).Append("\r\n");
                b.Append(RecentStore.Format(R("PINNED-PC", "sessions/pin.json.gz", Now.AddDays(-200), true))).Append("\r\n");
                b.Append(RecentStore.Format(R("NEW-PC", "sessions/new.json.gz", Now.AddDays(-2), false))).Append("\r\n");
                b.Append(RecentStore.Format(R("NEW-PC", "sessions/new2.json.gz", Now.AddDays(-1), false))).Append("\r\n");
                File.WriteAllText(path, b.ToString(), Encoding.UTF8);
                RecentStore s = new RecentStore(path);
                s.Clock = delegate { return Now; };
                List<RecentDevice> all = s.All;
                T.Eq(3, all.Count, "recent: the old unpinned device is dropped when the file is read");
                T.Check(File.ReadAllText(path).IndexOf("OLD-PC", StringComparison.Ordinal) < 0, "recent: and the file is written without it");
                T.Eq(2, s.Forget("new-pc"), "recent: Forget removes every entry of the name");
                T.Eq(1, s.All.Count, "recent: the pinned one is left");
                T.Eq(0, s.Forget("NEW-PC"), "recent: forgetting twice does nothing");
                T.Eq(0, s.Forget(" "), "recent: an empty name forgets nothing");
                T.Check(File.ReadAllText(path).IndexOf("NEW-PC", StringComparison.Ordinal) < 0, "recent: the forgotten device left the file");

                RecentStore mem = new RecentStore(null);
                mem.Clock = delegate { return Now; };
                mem.Touch(R("DEMO-PC", "sessions/demo.json.gz", Now.AddDays(-300), false));
                T.Eq(1, mem.All.Count, "recent: a list kept in memory only (demo) has no age limit");
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch (Exception) { }
            }
        }

        static void DownloadLog()
        {
            DateTime local = new DateTime(2026, 12, 2, 10, 0, 0, DateTimeKind.Local);
            List<string> lines = new List<string>();
            lines.Add("2025-11-01 09:00:00\tCONTOSO\\anna\tContoso\tScript\ta.ps1");
            lines.Add("2026-06-01 09:00:00\tCONTOSO\\anna\tContoso\tScript\tb.ps1");
            lines.Add("not a time\tx");
            lines.Add("");
            List<string> keep = LocalData.KeepLines(lines, local);
            T.Eq(2, keep.Count, "downloads.log: a line older than a year goes, an empty one too");
            T.Check(keep[0].EndsWith("b.ps1", StringComparison.Ordinal) && keep[1] == "not a time\tx", "downloads.log: a line without a time is kept");
            List<string> many = new List<string>();
            for (int i = 0; i < LocalData.DownloadLogLines + 10; i++) many.Add("2026-12-01 09:00:00\tu\tc\ti\tf" + i);
            keep = LocalData.KeepLines(many, local);
            T.Eq(LocalData.DownloadLogLines, keep.Count, "downloads.log: at most so many lines");
            T.Check(keep[keep.Count - 1].EndsWith("f" + (LocalData.DownloadLogLines + 9), StringComparison.Ordinal), "downloads.log: the newest are kept");

            string dir = Path.Combine(Path.GetTempPath(), "tv-dl-" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(dir);
                string p = Path.Combine(dir, LocalData.DownloadLog);
                File.WriteAllText(p, string.Join("\r\n", lines.ToArray()) + "\r\n", new UTF8Encoding(false));
                T.Check(LocalData.TrimDownloadLog(p, local), "downloads.log: trimmed");
                T.Check(File.ReadAllText(p).IndexOf("a.ps1", StringComparison.Ordinal) < 0, "downloads.log: the old line left the file");
                T.Check(!LocalData.TrimDownloadLog(p, local), "downloads.log: nothing more to trim");
                T.Check(!LocalData.TrimDownloadLog(Path.Combine(dir, "none.log"), local), "downloads.log: no file is fine");
                T.Eq(0, LocalData.Tidy(Path.Combine(dir, "missing"), Now), "tidy: a missing folder is fine");
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch (Exception) { }
            }
        }

        static void Forget()
        {
            string root = Path.Combine(Path.GetTempPath(), "tv-forget-" + Guid.NewGuid().ToString("N"));
            string logs = Path.Combine(root, "Logs");
            try
            {
                Directory.CreateDirectory(Path.Combine(logs, "CONTOSO-LT0417-6d9a1f0e"));
                File.WriteAllText(Path.Combine(logs, "CONTOSO-LT0417-6d9a1f0e", "IntuneManagementExtension.log"), "x");
                Directory.CreateDirectory(Path.Combine(logs, "CONTOSO-LT0418-aaaa"));
                RecentStore recent = new RecentStore(null);
                recent.Touch(R("CONTOSO-LT0417", "sessions/a.json.gz", Now, false));
                recent.Touch(R("CONTOSO-LT0418", "sessions/b.json.gz", Now, false));
                DeviceNotes notes = new DeviceNotes(null);
                notes.Set("CONTOSO-LT0417", "Replaced the disk");

                ForgetPlan p = LocalData.Plan("contoso-lt0417", recent, notes, logs);
                T.Check(p.Any && p.Recent == 1 && p.Note && p.LogFolders.Count == 1, "forget: the plan finds the entry, the note and the logs");
                T.Check(p.Text().IndexOf("1 copy of its logs", StringComparison.Ordinal) >= 0, "forget: the plan says what it found");
                T.Eq(0, LocalData.Forget(p, recent, notes, logs).Count, "forget: everything removed");
                T.Check(!Directory.Exists(Path.Combine(logs, "CONTOSO-LT0417-6d9a1f0e")), "forget: the log copy is gone");
                T.Check(Directory.Exists(Path.Combine(logs, "CONTOSO-LT0418-aaaa")), "forget: another device's copy stays");
                T.Eq(1, recent.All.Count, "forget: the other device stays in the list");
                T.Eq("", notes.Get("CONTOSO-LT0417"), "forget: the note is gone");
                T.Check(!LocalData.Plan("CONTOSO-LT0417", recent, notes, logs).Any, "forget: nothing is left to find");
                T.Check(LocalData.Plan("UNKNOWN", recent, notes, logs).Text().StartsWith("Nothing about UNKNOWN", StringComparison.Ordinal), "forget: an unknown device");
                T.Check(!LocalData.Plan("", recent, notes, logs).Any, "forget: an empty name finds nothing");

                // A plan that names a folder outside the logs folder (changed by hand) does not delete it.
                string outside = Path.Combine(root, "Keep");
                Directory.CreateDirectory(outside);
                ForgetPlan bad = new ForgetPlan();
                bad.Device = "X";
                bad.LogFolders.Add(outside);
                bad.LogFolders.Add(Path.Combine(logs, "..", "Keep"));
                T.Eq(2, LocalData.Forget(bad, null, null, logs).Count, "forget: folders outside the logs folder are refused");
                T.Check(Directory.Exists(outside), "forget: and stay");
                T.Eq("CONTOSO-LT0417-", DeviceLogs.FolderPrefix("CONTOSO-LT0417"), "forget: the prefix of the log copies");
                T.Check(DeviceLogs.FolderPrefix("") == null, "forget: no prefix for no name");
            }
            finally
            {
                try { Directory.Delete(root, true); } catch (Exception) { }
            }
        }

        static void Acls()
        {
            const string me = "S-1-5-21-1-2-3-1001";
            List<AceFact> ok = new List<AceFact>();
            ok.Add(AceFact.Make(me, "CONTOSO\\anna", true, true, true));
            ok.Add(AceFact.Make(AclFacts.SystemSid, "SYSTEM", true, true, true));
            ok.Add(AceFact.Make(AclFacts.AdminsSid, "Administrators", true, true, true));
            ok.Add(AceFact.Make(AclFacts.TrustedInstallerSid, "TrustedInstaller", true, true, true));
            ok.Add(AceFact.Make(AclFacts.CreatorOwnerSid, "CREATOR OWNER", true, true, true));
            T.Eq(0, AclFacts.OthersWhoWrite(ok, me).Count, "acl: the expected accounts are fine");
            T.Eq(0, AclFacts.OthersWhoRead(ok, me).Count, "acl: and may read");
            List<AceFact> users = new List<AceFact>(ok);
            users.Add(AceFact.Make("S-1-5-32-545", "BUILTIN\\Users", true, true, false));
            T.Eq(0, AclFacts.OthersWhoWrite(users, me).Count, "acl: Users reading is not writing");
            T.Eq(1, AclFacts.OthersWhoRead(users, me).Count, "acl: but is reading");
            users.Add(AceFact.Make("S-1-5-11", "NT AUTHORITY\\Authenticated Users", true, false, true));
            users.Add(AceFact.Make("S-1-1-0", "Everyone", false, true, true));
            List<string> w = AclFacts.OthersWhoWrite(users, me);
            T.Check(w.Count == 1 && w[0] == "NT AUTHORITY\\Authenticated Users", "acl: Authenticated Users writing is found; a deny rule is not");
            T.Check(AclFacts.OthersWhoWrite(users, null).Contains("CONTOSO\\anna"), "acl: with no user given, the user is one of the others (agent folders)");
            T.Check(AclFacts.Any(0x2, AclFacts.FileWriteMask) && AclFacts.Any(0x10000000, AclFacts.FileWriteMask) && !AclFacts.Any(0x1 | 0x20000 | 0x20, AclFacts.FileWriteMask), "acl: write rights of files");
            T.Check(AclFacts.Any(0x1, AclFacts.FileReadMask) && AclFacts.Any(unchecked((int)0x80000000), AclFacts.FileReadMask), "acl: read rights of files");
            T.Check(AclFacts.Any(0x2, AclFacts.KeyWriteMask) && !AclFacts.Any(0x1 | 0x8 | 0x20000, AclFacts.KeyWriteMask), "acl: write rights of keys");
            T.Eq("a, b, c and 2 more", AclFacts.Names(new List<string>(new string[] { "a", "b", "c", "d", "e" })), "acl: names are cut");
            T.Eq(0, AclFacts.OthersWhoWrite(null, me).Count, "acl: no list, no names");
        }

        static void Dpapi()
        {
            byte[] blob = { 1, 0, 0, 0, 0xD0, 0x8C, 0x9D, 0xDF, 0x01, 0x15, 0xD1, 0x11, 0x8C, 0x7A, 0x00, 0xC0, 0x4F, 0xC2, 0x97, 0xEB };
            T.Check(PcSecurity.IsDpapi(blob), "dpapi: the header of a DPAPI blob");
            T.Check(blob.Length == PcSecurity.HeadBytes, "dpapi: the header is what is read");
            byte[] csp = (byte[])blob.Clone();
            csp[0] = 7;
            csp[1] = 2;
            T.Check(!PcSecurity.IsDpapi(csp), "dpapi: a key blob in the clear is not");
            T.Check(!PcSecurity.IsDpapi(new byte[3]), "dpapi: a short file is not");
            T.Check(!PcSecurity.IsDpapi(null), "dpapi: no file is not");
            T.Check(new Guid("df9d8cd0-1501-11d1-8c7a-00c04fc297eb").ToByteArray()[0] == 0xD0, "dpapi: the provider GUID in the order Windows writes it");
        }

        static PcFacts Good()
        {
            PcFacts f = new PcFacts();
            f.Me = "S-1-5-21-1-2-3-1001";
            f.ExePath = @"C:\Program Files\TrackVice\TrackVice.exe";
            f.ExeFolder = new List<AceFact>();
            f.ExeFolder.Add(AceFact.Make(AclFacts.AdminsSid, "Administrators", true, true, true));
            f.ExeFolder.Add(AceFact.Make("S-1-5-32-545", "Users", true, true, false));
            f.ExeFile = new List<AceFact>();
            f.DataFolder = @"C:\Users\anna\AppData\Local\TrackVice";
            f.DataThere = true;
            f.DataAces = new List<AceFact>();
            f.DataAces.Add(AceFact.Make(f.Me, "anna", true, true, true));
            f.KeyPath = f.DataFolder + @"\agent-update-key.bin";
            f.KeyHead = new byte[] { 1, 0, 0, 0, 0xD0, 0x8C, 0x9D, 0xDF, 0x01, 0x15, 0xD1, 0x11, 0x8C, 0x7A, 0x00, 0xC0, 0x4F, 0xC2, 0x97, 0xEB };
            f.StorageSetUp = true;
            return f;
        }

        static CheckLine Line(List<CheckLine> l, string id)
        {
            foreach (CheckLine x in l) if (x.Id == id) return x;
            return null;
        }

        static void Lines()
        {
            List<CheckLine> l = PcSecurity.Check(Good());
            T.Eq(8, l.Count, "pc: eight lines");
            T.Eq(CheckLevel.Good, SetupCheck.Overall(l), "pc: a good PC is good");
            T.Eq("This PC is set up safely for TrackVice.", PcSecurity.Headline(l), "pc: headline when good");
            T.Check(Line(l, PcSecurity.Exe).Detail.StartsWith(@"C:\Program Files\TrackVice", StringComparison.Ordinal), "pc: the exe line names the folder");

            PcFacts f = Good();
            f.ExeFile.Add(AceFact.Make("S-1-5-11", "Authenticated Users", true, true, true));
            CheckLine e = PcSecurity.ExeLine(f);
            T.Check(e.Level == CheckLevel.Bad && e.Detail.StartsWith("Authenticated Users", StringComparison.Ordinal), "pc: an exe others can change is to fix");
            f.ExeFolder = null;
            T.Eq(CheckLevel.Unknown, PcSecurity.ExeLine(f).Level, "pc: permissions not read");

            f = Good();
            f.DataAces.Add(AceFact.Make("S-1-1-0", "Everyone", true, true, false));
            CheckLine d = PcSecurity.DataLine(f);
            T.Check(d.Level == CheckLevel.Bad && d.ActionId == PcSecurity.DoLockData, "pc: a folder others can read is to fix, with Lock");
            f.DataThere = false;
            T.Eq(CheckLevel.Good, PcSecurity.DataLine(f).Level, "pc: no folder yet");
            f.DataThere = true;
            f.DataAces = null;
            T.Eq(CheckLevel.Unknown, PcSecurity.DataLine(f).Level, "pc: folder permissions not read");

            f = Good();
            f.KeyHead = null;
            T.Eq(CheckLevel.Unknown, PcSecurity.KeyLine(f).Level, "pc: no key is not a problem");
            f.KeyHead = new byte[] { 7, 2, 0, 0, 0, 0xA4 };
            T.Eq(CheckLevel.Bad, PcSecurity.KeyLine(f).Level, "pc: a key in the clear is to fix");
            f.KeyHead = new byte[0];
            T.Eq(CheckLevel.Unknown, PcSecurity.KeyLine(f).Level, "pc: a key file that cannot be read is neither called encrypted nor clear");

            f = Good();
            f.StorageKeyKept = true;
            CheckLine k = PcSecurity.StorageKeyLine(f);
            T.Check(k.Level == CheckLevel.Warn && k.ActionId == PcSecurity.DoStorage, "pc: a kept account key is to check");
            f.StorageSetUp = false;
            T.Eq(CheckLevel.Unknown, PcSecurity.StorageKeyLine(f).Level, "pc: no storage");

            f = Good();
            f.SignedIn = new List<string>(new string[] { "Contoso", "Fabrikam" });
            CheckLine s = PcSecurity.SignInLine(f);
            T.Check(s.ActionId == PcSecurity.DoSignOutAll && s.Title.EndsWith("2 customers", StringComparison.Ordinal), "pc: sign-ins with Sign out everywhere");
            T.Eq("", PcSecurity.SignInLine(Good()).ActionId, "pc: nothing to sign out");

            f = Good();
            f.Elevated = true;
            T.Eq(CheckLevel.Warn, PcSecurity.ElevatedLine(f).Level, "pc: running as administrator is to check");
            f.UpdatePolicy = true;
            T.Eq(CheckLevel.Good, PcSecurity.PolicyLine(f).Level, "pc: the update policy is shown");
            f.ReleaseKey = true;
            T.Eq(CheckLevel.Good, PcSecurity.ReleaseLine(f).Level, "pc: release key");
            T.Eq(CheckLevel.Unknown, PcSecurity.ReleaseLine(Good()).Level, "pc: no release key is information");

            f.DataAces.Add(AceFact.Make("S-1-1-0", "Everyone", true, true, false));
            l = PcSecurity.Check(f);
            T.Eq("1 thing needs fixing, and 1 to check.", PcSecurity.Headline(l), "pc: headline with a fix and a check");
            string text = PcSecurity.Text(l);
            T.Check(text.IndexOf("Fix   Other accounts can open", StringComparison.Ordinal) >= 0 && text.StartsWith("TrackVice ", StringComparison.Ordinal), "pc: the text for Copy");
            T.Eq("Info", PcSecurity.LevelText(CheckLevel.Unknown), "pc: an unknown line is information");
        }

        static void SignInValues()
        {
            List<string> names = new List<string>(new string[]
            {
                "Theme", "GraphToken|Contoso", "GraphScopes|Contoso", "GraphAccount|Contoso", "GraphClient|Contoso", "GraphTenantOf|Contoso",
                "GraphToken|Fabrikam", "GraphAccount|Fabrikam", "GraphClientId", "GraphTenant", "GraphToken|", "AgentStore"
            });
            List<string> c = SavedSignIns.Customers(names);
            T.Check(c.Count == 2 && c[0] == "Contoso" && c[1] == "Fabrikam", "sign-ins: the customers with a kept token");
            List<string> v = SavedSignIns.Values(names);
            T.Eq(8, v.Count, "sign-ins: every value of a kept sign-in");
            T.Check(!v.Contains("GraphClientId") && !v.Contains("GraphTenant") && !v.Contains("Theme"), "sign-ins: settings are not sign-ins");
            T.Eq(0, SavedSignIns.Customers(null).Count, "sign-ins: no names");
        }

        static void Inventory()
        {
            string root = Path.Combine(Path.GetTempPath(), "tv-inv-" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(Path.Combine(root, "Logs", "PC-1"));
                File.WriteAllText(Path.Combine(root, "Logs", "PC-1", "a.log"), "12345");
                File.WriteAllText(Path.Combine(root, "history.json"), "{}");
                List<LocalDataItem> l = LocalData.Inventory(root);
                LocalDataItem logs = null, hist = null, notes = null;
                foreach (LocalDataItem i in l) { if (i.Name == "Logs") logs = i; if (i.Name == "history.json") hist = i; if (i.Name == "notes.txt") notes = i; }
                T.Check(logs != null && logs.There && logs.Files == 1 && logs.Bytes == 5, "inventory: a folder with its files");
                T.Check(hist != null && hist.There && hist.Bytes == 2, "inventory: a file");
                T.Check(notes != null && !notes.There, "inventory: a file that is not there");
                T.Eq("1.5 MB", LocalData.Size(1572864), "inventory: sizes");
            }
            finally
            {
                try { Directory.Delete(root, true); } catch (Exception) { }
            }
        }
    }
}
