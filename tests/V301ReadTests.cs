namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;

    // 3.0.1, package B: what the device readers put in Info. Made-up data.
    public static class V301ReadTests
    {
        static readonly DateTime Now = new DateTime(2026, 12, 16, 9, 30, 0, DateTimeKind.Utc);
        const string Zero = "00000000-0000-0000-0000-000000000000";

        static Session Build(List<Obs> list)
        {
            Session s = new Session();
            new Tracker(s).ApplyAll(list);
            return s;
        }

        static LogLine L(string text, int n)
        {
            LogLine l = new LogLine();
            l.Text = text;
            l.Raw = text;
            l.Utc = new DateTime(2026, 12, 15, 22, 0, 0, DateTimeKind.Utc).AddSeconds(n);
            l.File = "ime.log";
            l.LineNo = n;
            l.Thread = "7";
            return l;
        }

        public static void Run()
        {
            ReadOfficeTries();
            ReadOfficeStatus0();
            ReadOfficeKnownError();
            ReadOfficeTriesQuiet();
            ReadOfficeOldRegistry();
            ReadMsiUninstall();
            ReadScriptsPerContext();
            LogFailDetails();
            LogRunAsSystem();
            ProductCodes();
            Win32Uninstall();
        }

        static void ReadOfficeTries()
        {
            MdmWatch w = new MdmWatch();
            Session s = Build(w.Read(V301Data.Office(), Now));
            Item o = s.Find("office:" + V301Data.PolicyId);
            T.Check(o != null, "ReadOfficeTries: the Office item is there");
            if (o == null) return;
            T.Eq(State.Installing, o.State, "ReadOfficeTries: status 997 is still installing");
            T.Eq("997", o.Get(InfoKeys.OfficeCspStatus), "ReadOfficeTries: status");
            T.Eq("12", o.Get(InfoKeys.OfficeCspTries), "ReadOfficeTries: tries");
            T.Eq("2026-12-16T08:22:54Z", o.Get(InfoKeys.OfficeCspLastTry), "ReadOfficeTries: last try");
            T.Eq("16", o.Get(InfoKeys.OfficeCspRetryMinutes), "ReadOfficeTries: retry minutes");
            T.Eq("O365ProPlusRetail", o.Get(InfoKeys.WantedProducts), "ReadOfficeTries: wanted products");
            T.Eq("TRUE", o.Get(InfoKeys.MigrateArchitecture), "ReadOfficeTries: migrate architecture");
            T.Eq("16.0.20625.20232", o.Get(InfoKeys.C2RVersion), "ReadOfficeTries: version");
            T.Eq("O365ProPlusRetail", o.Get(InfoKeys.C2RProducts), "ReadOfficeTries: products");
            T.Eq("Production::MEC", o.Get(InfoKeys.C2RAudience), "ReadOfficeTries: audience");
            T.Eq("7ffbc6bf-bc32-4f92-8982-f9dd17fd3114", o.Get(InfoKeys.C2RChannelId), "ReadOfficeTries: channel id");
            T.Eq("7ffbc6bf-bc32-4f92-8982-f9dd17fd3114", o.Get(InfoKeys.C2RUpdateChannel), "ReadOfficeTries: only the GUID of the update channel");
            T.Eq("x64", o.Get(InfoKeys.C2RPlatform), "ReadOfficeTries: platform");
            bool personal = false;
            foreach (Pair p in o.Info) if ((p.Value ?? "").IndexOf("contoso.com", StringComparison.OrdinalIgnoreCase) >= 0 || (p.Value ?? "").IndexOf("officecdn", StringComparison.OrdinalIgnoreCase) >= 0 || (p.Value ?? "").IndexOf("@", StringComparison.Ordinal) >= 0) personal = true;
            T.Check(!personal, "ReadOfficeTries: no e-mail address or address in Info");
            T.Eq(0, w.Read(V301Data.Office(), Now).Count, "ReadOfficeTries: a second read of the same registry adds nothing");
        }

        static void ReadOfficeStatus0()
        {
            MemoryRegistry r = V301Data.Office();
            r.Dword(MdmWatch.Office + "\\" + V301Data.PolicyId, "Status", 0);
            Session s = Build(new MdmWatch().Read(r, Now));
            Item o = s.Find("office:" + V301Data.PolicyId);
            T.Check(o != null && o.State == State.Succeeded, "ReadOfficeStatus0: Status 0 without FinalStatus is installed");
        }

        static void ReadOfficeKnownError()
        {
            MemoryRegistry r = V301Data.Office();
            r.Dword(MdmWatch.Office + "\\" + V301Data.PolicyId, "Status", 17002);
            Item o = Build(new MdmWatch().Read(r, Now)).Find("office:" + V301Data.PolicyId);
            T.Check(o != null && o.State == State.Failed && o.ExitCode == 17002, "ReadOfficeKnownError: a known setup error is a failure");
            r.Dword(MdmWatch.Office + "\\" + V301Data.PolicyId, "Status", 60);
            r.Dword(MdmWatch.Office + "\\" + V301Data.PolicyId, "FinalStatus", 60);
            o = Build(new MdmWatch().Read(r, Now)).Find("office:" + V301Data.PolicyId);
            T.Check(o != null && o.State == State.Failed, "ReadOfficeKnownError: FinalStatus 60 is still a failure");
        }

        static void ReadOfficeTriesQuiet()
        {
            MemoryRegistry r = V301Data.Office();
            MdmWatch w = new MdmWatch();
            Session s = new Session();
            Tracker t = new Tracker(s);
            t.ApplyAll(w.Read(r, Now));
            Item o = s.Find("office:" + V301Data.PolicyId);
            int events = o.Events.Count;
            string cfg = r.Get(MdmWatch.Office + "\\" + V301Data.PolicyId, "").Data.Replace(">12<", ">13<").Replace("8:22:54 AM", "8:38:54 AM");
            r.Sz(MdmWatch.Office + "\\" + V301Data.PolicyId, "", cfg);
            List<Obs> next = w.Read(r, Now);
            T.Eq(1, next.Count, "ReadOfficeTriesQuiet: a new try gives one observation");
            T.Check(next.Count == 1 && next[0].Quiet, "ReadOfficeTriesQuiet: it is quiet");
            t.ApplyAll(next);
            T.Eq("13", o.Get(InfoKeys.OfficeCspTries), "ReadOfficeTriesQuiet: Info has the new count");
            T.Eq("2026-12-16T08:38:54Z", o.Get(InfoKeys.OfficeCspLastTry), "ReadOfficeTriesQuiet: Info has the new time");
            T.Eq(events, o.Events.Count, "ReadOfficeTriesQuiet: the timeline gets no new row");
            // Click-to-Run changes the same way.
            r.Sz(MdmWatch.ClickToRun, "VersionToReport", "16.0.20700.20001");
            next = w.Read(r, Now);
            t.ApplyAll(next);
            T.Eq("16.0.20700.20001", o.Get(InfoKeys.C2RVersion), "ReadOfficeTriesQuiet: a new Office build is read");
            T.Eq(events, o.Events.Count, "ReadOfficeTriesQuiet: still no new row");
        }

        static void ReadOfficeOldRegistry()
        {
            MemoryRegistry r = new MemoryRegistry();
            r.Sz(MdmWatch.Office + "\\" + V301Data.PolicyId, "", "<Configuration><Add Channel=\"Deferred\" OfficeClientEdition=\"64\"><Product ID=\"O365ProPlusRetail\" /></Add></Configuration>");
            r.Dword(MdmWatch.Office + "\\" + V301Data.PolicyId, "Status", 997);
            r.Sz(MdmWatch.OfficeUpdatePolicy, "updatebranch", "MonthlyEnterprise");
            Item o = Build(new MdmWatch().Read(r, Now)).Find("office:" + V301Data.PolicyId);
            T.Check(o != null && o.Get(InfoKeys.C2RVersion) == null, "ReadOfficeOldRegistry: no Click-to-Run key, no version");
            T.Eq("MonthlyEnterprise", o != null ? o.Get(InfoKeys.OfficeUpdatePolicyChannel) : null, "ReadOfficeOldRegistry: the update policy is read");
            T.Eq("Deferred", o != null ? o.Get("Update channel") : null, "ReadOfficeOldRegistry: the wanted channel stays as before");
        }

        static void ReadMsiUninstall()
        {
            const string code = "9c8b7a65-4321-4fed-8cba-0123456789ab";
            MemoryRegistry r = new MemoryRegistry();
            string msi = MdmWatch.Msi + @"\S-0-0-00-0000000000-0000000000-000000000-000\MSI\{" + code + "}";
            r.Dword(msi, "Status", 55);
            r.Dword(msi, "LastError", 0);
            r.Sz(MdmWatch.Uninstall + "\\{" + code + "}", "DisplayName", "Contoso Reader");
            r.Sz(MdmWatch.Uninstall + "\\{" + code + "}", "DisplayVersion", "4.2.1");
            Item it = Build(new MdmWatch().Read(r, Now)).Find("msi:" + code);
            T.Eq("yes", it != null ? it.Get(InfoKeys.InstalledProduct) : null, "ReadMsiUninstall: in the Uninstall key");
            T.Eq("4.2.1", it != null ? it.Get(InfoKeys.InstalledVersion) : null, "ReadMsiUninstall: its version");
            T.Eq("55", it != null ? it.Get(AppVerdict.MsiStatusKey) : null, "ReadMsiUninstall: the status");

            // The 32-bit view counts too; a product that is not there is "no".
            MemoryRegistry r2 = new MemoryRegistry();
            string msi2 = MdmWatch.Msi + @"\S-0-0-00-0000000000-0000000000-000000000-000\MSI\{" + code + "}";
            r2.Dword(msi2, "Status", 55);
            r2.Dword(msi2, "LastError", 1603);
            Item none = Build(new MdmWatch().Read(r2, Now)).Find("msi:" + code);
            T.Eq("no", none != null ? none.Get(InfoKeys.InstalledProduct) : null, "ReadMsiUninstall: not in the key is no");
            r2.Sz(MdmWatch.Uninstall32 + "\\{" + code + "}", "DisplayVersion", "1.0");
            Item wow = Build(new MdmWatch().Read(r2, Now)).Find("msi:" + code);
            T.Eq("yes", wow != null ? wow.Get(InfoKeys.InstalledProduct) : null, "ReadMsiUninstall: the 32-bit key counts");

            // A change of the key is read again.
            MdmWatch w = new MdmWatch();
            MemoryRegistry r3 = new MemoryRegistry();
            r3.Dword(msi2, "Status", 55);
            w.Read(r3, Now);
            r3.Sz(MdmWatch.Uninstall + "\\{" + code + "}", "DisplayVersion", "2.0");
            T.Eq(1, w.Read(r3, Now).Count, "ReadMsiUninstall: the product appearing in the key is read again");
        }

        static void ReadScriptsPerContext()
        {
            const string id = "4e8a1c3d-5b7f-4a9e-8c2d-1f3b5d7e9a01", user = "11111111-2222-4333-8444-555555555555";
            MemoryRegistry r = new MemoryRegistry();
            r.Sz(MdmWatch.Scripts + "\\" + Zero + "\\" + id, "Result", "Success");
            r.Sz(MdmWatch.Scripts + "\\" + Zero + "\\" + id, "LastUpdatedTimeUtc", "12/15/2026 22:00:03");
            r.Sz(MdmWatch.Scripts + "\\" + user + "\\" + id, "Result", "Failed");
            r.Dword(MdmWatch.Scripts + "\\" + user + "\\" + id, "ErrorCode", 0);
            r.Sz(MdmWatch.Scripts + "\\" + user + "\\" + id, "LastUpdatedTimeUtc", "12/15/2026 22:05:19");
            Item it = Build(new MdmWatch().Read(r, Now)).Find(MdmWatch.ScriptKey(id));
            T.Check(it != null, "ReadScriptsPerContext: the script item is there");
            if (it == null) return;
            T.Eq("Success, ErrorCode 0, 2026-12-15T22:00:03Z", it.Get(InfoKeys.ScriptResultAsDevice), "ReadScriptsPerContext: the device result");
            T.Eq("Failed, ErrorCode 0, 2026-12-15T22:05:19Z", it.Get(InfoKeys.ScriptResultAsUser), "ReadScriptsPerContext: the user result");
            bool guid = false;
            foreach (Pair p in it.Info) if ((p.Value ?? "").Contains(user)) guid = true;
            T.Check(!guid, "ReadScriptsPerContext: no user ID in any value");
            string res;
            long code;
            DateTime? t;
            T.Check(MdmWatch.ParseScriptResult(it.Get(InfoKeys.ScriptResultAsUser), out res, out code, out t) && res == "Failed" && code == 0 && t.HasValue && t.Value.Minute == 5, "ReadScriptsPerContext: the text reads back");
            T.Check(!MdmWatch.ParseScriptResult("nonsense", out res, out code, out t), "ReadScriptsPerContext: a text of another form is refused");
            T.Eq(State.Failed, it.State, "ReadScriptsPerContext: the newest result is the state, as before");

            // Two users: the newer one is kept.
            string user2 = "99999999-2222-4333-8444-555555555555";
            r.Sz(MdmWatch.Scripts + "\\" + user2 + "\\" + id, "Result", "Success");
            r.Sz(MdmWatch.Scripts + "\\" + user2 + "\\" + id, "LastUpdatedTimeUtc", "12/15/2026 23:10:00");
            Item two = Build(new MdmWatch().Read(r, Now)).Find(MdmWatch.ScriptKey(id));
            T.Eq("Success, ErrorCode 0, 2026-12-15T23:10:00Z", two != null ? two.Get(InfoKeys.ScriptResultAsUser) : null, "ReadScriptsPerContext: the newest user wins");
        }

        const string PolicyA = "aaaaaaaa-1111-4111-8111-aaaaaaaaaaaa", PolicyB = "bbbbbbbb-2222-4222-8222-bbbbbbbbbbbb", UserId = "11111111-2222-4333-8444-555555555555";

        static List<Obs> Feed(params string[] lines)
        {
            ImeLogParser p = new ImeLogParser("IntuneManagementExtension");
            List<Obs> o = new List<Obs>();
            int n = 0;
            foreach (string s in lines) p.Read(L(s, ++n), o);
            return o;
        }

        static void LogFailDetails()
        {
            string fail = "[PowerShell] Fail, the details are {\"Version\":1,\"SigningCode\":649,\"EncryptionCode\":650,\"SigningMsg\":\"(Success)\",\"EncryptionMsg\":\"(Success)\",\"ErrorCode\":0}";
            Session s = Build(Feed("[PowerShell] Processing policy with id = " + PolicyA + " for user " + UserId,
                "[PowerShell] User Id = " + UserId + ", Policy id = " + PolicyA + ", policy result = Failed", fail));
            Item it = s.Find(MdmWatch.ScriptKey(PolicyA));
            T.Eq("ErrorCode 0, signing ok", it != null ? it.Get(InfoKeys.ImeFailDetails) : null, "LogFailDetails: ErrorCode 0 and signing ok");
            bool ev = false;
            if (it != null) foreach (TEvent e in it.Events) if (e.Text != null && e.Text.Contains("run reported failed (ErrorCode 0)")) ev = true;
            T.Check(ev, "LogFailDetails: an event says the run was reported failed");

            // Cut JSON, no closing brace.
            Session cut = Build(Feed("[PowerShell] Processing policy with id = " + PolicyA + " for user " + UserId,
                "[PowerShell] User Id = " + UserId + ", Policy id = " + PolicyA + ", policy result = Failed", fail.Substring(0, fail.Length - 1)));
            Item c = cut.Find(MdmWatch.ScriptKey(PolicyA));
            T.Eq("ErrorCode 0, signing ok", c != null ? c.Get(InfoKeys.ImeFailDetails) : null, "LogFailDetails: cut JSON is still read");

            // A failed signature check.
            string bad = "[PowerShell] Fail, the details are {\"SigningCode\":1,\"SigningMsg\":\"(Failure) the certificate is not trusted\",\"EncryptionMsg\":\"(Success)\",\"ErrorCode\":-2146762487}";
            Session sig = Build(Feed("[PowerShell] User Id = " + UserId + ", Policy id = " + PolicyA + ", policy result = Failed", bad));
            Item sg = sig.Find(MdmWatch.ScriptKey(PolicyA));
            string d = sg != null ? sg.Get(InfoKeys.ImeFailDetails) : null;
            T.Check(d != null && d.Contains("ErrorCode -2146762487") && d.Contains("signing failed"), "LogFailDetails: a signing failure is said");

            // Nothing personal in a message.
            string msg = "[PowerShell] Fail, the details are {\"ErrorCode\":5,\"ErrorMsg\":\"Access denied to C:\\\\Users\\\\kim\\\\file.txt by kim@contoso.com\"}";
            Session pm = Build(Feed("[PowerShell] User Id = " + UserId + ", Policy id = " + PolicyA + ", policy result = Failed", msg));
            Item pi = pm.Find(MdmWatch.ScriptKey(PolicyA));
            string pd = pi != null ? pi.Get(InfoKeys.ImeFailDetails) : null;
            T.Check(pd != null && !pd.Contains("kim") && !pd.Contains("contoso"), "LogFailDetails: no user name or e-mail address in the details");

            // A fail line with no result before it belongs to nobody.
            Session none = Build(Feed(fail));
            T.Eq(0, none.Items.Count, "LogFailDetails: a fail line without a policy makes no item");
        }

        static void LogRunAsSystem()
        {
            Session s = Build(Feed(
                "[PowerShell] Processing policy with id = " + PolicyA + " for user " + UserId,
                "[PowerShell] User Id = " + UserId + ", Policy id = " + PolicyA + ", policy result = Failed",
                "[PowerShell] Processing policy with id = " + PolicyB + " for user " + Zero,
                "[PowerShell] The policy needs be run as System"));
            Item b = s.Find(MdmWatch.ScriptKey(PolicyB)), a = s.Find(MdmWatch.ScriptKey(PolicyA));
            T.Eq("yes", b != null ? b.Get(InfoKeys.ImeRunAsSystem) : null, "LogRunAsSystem: the policy being processed gets the note");
            T.Check(a != null && a.Get(InfoKeys.ImeRunAsSystem) == null, "LogRunAsSystem: the earlier failed policy does not");
        }

        static string PoliciesLine(string id, string name, string rule)
        {
            return "[Win32App] Get policies = [{\"Id\":\"" + id + "\",\"Name\":\"" + name + "\",\"Version\":1,\"Intent\":3,\"TargetType\":2,\"DetectionRule\":" + rule + "}]";
        }

        static void ProductCodes()
        {
            AppProductCodes.Clear();
            const string app = "c0ffee00-1111-4222-8333-444455556666", code = "{7B2E1A90-AAAA-4BBB-8CCC-0123456789AB}";
            string rule = "\"[{\\\"DetectionType\\\":3,\\\"DetectionText\\\":\\\"{\\\\\\\"ProductCode\\\\\\\":\\\\\\\"" + code + "\\\\\\\",\\\\\\\"ProductVersion\\\\\\\":\\\\\\\"4.2.1\\\\\\\"}\\\"}]\"";
            Dictionary<string, string> found = AppProductCodes.Find(PoliciesLine(app, "Contoso Reader", rule));
            string c;
            T.Check(found.TryGetValue(app, out c) && c == code.ToLowerInvariant(), "ProductCodes: the code of the detection rule is found");
            T.Eq(0, AppProductCodes.Find(PoliciesLine(app, "Contoso Reader", "null")).Count, "ProductCodes: a rule without a product code gives none");
            Session s = Build(Feed(PoliciesLine(app, "Contoso Reader", rule),
                "[Win32App][ReportingManager] Execution state for app with id: " + app + " has been updated. Report delta: {\"EnforcementState\":\"InProgress -> InProgress\"}"));
            Item it = s.Find(IntuneKeys.App(app));
            T.Eq(code.ToLowerInvariant(), it != null ? it.Get(AppVerdict.ProductCodeKey) : null, "ProductCodes: the app item carries its product code");
            AppProductCodes.Clear();
        }

        static void Win32Uninstall()
        {
            AppProductCodes.Clear();
            const string app = "c0ffee00-1111-4222-8333-444455556666", code = "{7b2e1a90-aaaa-4bbb-8ccc-0123456789ab}";
            AppProductCodes.Remember(app, code);
            MemoryRegistry r = new MemoryRegistry();
            r.Sz(MdmWatch.Uninstall + "\\" + code, "DisplayVersion", "4.2.1");
            // The app item exists from the log; the Uninstall check adds to it and makes no item and no event of its own.
            Session s = new Session();
            Tracker t = new Tracker(s);
            Obs first = new Obs();
            first.TimeUtc = Now.AddHours(-1);
            first.Source = "AppWorkload";
            first.ItemKey = IntuneKeys.App(app);
            first.ItemKind = Kinds.Win32App;
            first.Text = "Install started";
            first.State = State.Installing;
            t.ApplyAll(new List<Obs>(new Obs[] { first }));
            Item it = s.Find(IntuneKeys.App(app));
            int events = it.Events.Count;
            MdmWatch w = new MdmWatch();
            List<Obs> read = w.Read(r, Now);
            T.Eq(1, read.Count, "Win32Uninstall: one observation for the app");
            t.ApplyAll(read);
            T.Eq("yes", it.Get(InfoKeys.InstalledProduct), "Win32Uninstall: the product is in the Uninstall key");
            T.Eq("4.2.1", it.Get(InfoKeys.InstalledVersion), "Win32Uninstall: its version");
            T.Eq(events, it.Events.Count, "Win32Uninstall: no event");
            T.Eq(0, w.Read(r, Now).Count, "Win32Uninstall: unchanged adds nothing");
            Session other = new Session();
            new Tracker(other).ApplyAll(new MdmWatch().Read(r, Now));
            T.Eq(0, other.Items.Count, "Win32Uninstall: an app that is not in the session is not made");
            AppProductCodes.Clear();
        }
    }
}
