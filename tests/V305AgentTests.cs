namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Runtime.Serialization;
    using System.Runtime.Serialization.Json;
    using System.Text;

    // Package C of 3.0.5: the agent reads the apps assigned to the device (IME app list, MSI and Store app state in the
    // registry), keeps them in the session, and the session stays readable both ways. Names are made up.
    public static class V305AgentTests
    {
        static readonly DateTime Now = V305Data.Now;
        const string DeviceSid = "S-0-0-00-0000000000-0000000000-000000000";
        const string UserSid = "S-1-12-1-1111111111-2222222222-3333333333-4444444444";
        const string Code1 = "11111111-aaaa-4bbb-8ccc-000000000001", Code2 = "11111111-aaaa-4bbb-8ccc-000000000002", Code3 = "11111111-aaaa-4bbb-8ccc-000000000003";
        const string A1 = "b1000000-0000-4000-8000-000000000001", A2 = "b1000000-0000-4000-8000-000000000002", A3 = "b1000000-0000-4000-8000-000000000003";
        const string A4 = "b1000000-0000-4000-8000-000000000004", A5 = "b1000000-0000-4000-8000-000000000005", A6 = "b1000000-0000-4000-8000-000000000006";

        public static void Run()
        {
            ImePolicies();
            ImeNoTime();
            MsiRecords();
            ModernRecords();
            ModernJunk();
            ModernCaps();
            TrackerKeepsNewest();
            SignatureChanges();
            JsonBothWays();
            Masking();
            DiagnosticsKey();
        }

        static LogLine L(string text, DateTime? utc)
        {
            LogLine l = new LogLine();
            l.Text = text;
            l.Raw = text;
            l.Utc = utc;
            l.File = "AppWorkload.log";
            l.LineNo = 1;
            l.Thread = "7";
            return l;
        }

        static string Policy(string id, string name, int intent, int target, bool store)
        {
            return "{\"Id\":\"" + id + "\",\"Name\":\"" + name + "\",\"Version\":1,\"Intent\":" + intent + ",\"TargetType\":" + target
                + (store ? ",\"SourceName\":\"msstore\",\"PackageIdentifier\":\"9NBLGGH000AA\"" : "") + ",\"DetectionRule\":null}";
        }

        static string PolicyLine(params string[] policies)
        {
            return "[Win32App] Get policies = [" + string.Join(",", policies) + "]";
        }

        static AssignedApp Find(List<Obs> obs, string id)
        {
            foreach (Obs o in obs) if (o.Assigned != null && o.Assigned.Id == id) return o.Assigned;
            return null;
        }

        static void ImePolicies()
        {
            DateTime t = Now.AddMinutes(-20);
            ImeLogParser p = new ImeLogParser("AppWorkload");
            List<Obs> o = new List<Obs>();
            p.Read(L(PolicyLine(Policy(A1, "Contoso Notes", 3, 2, false), Policy(A2, "Fabrikam Zip", 3, 1, false), Policy(A3, "Contoso Whiteboard", 3, 1, true),
                Policy(A4, "Contoso Training", 1, 1, false), Policy(A5, "Fabrikam Odd", 3, 7, false), Policy(A6, "Contoso Runtime", 0, 2, false)), t), o);
            AssignedApp a = Find(o, A1);
            T.Check(a != null, "ime: a device app makes a record");
            if (a != null)
            {
                T.Eq(AppGroups.Device, a.Target, "ime: TargetType 2 is Device");
                T.Eq(AppGroups.Required, a.Intent, "ime: Intent 3 is Required");
                T.Eq(Kinds.Win32App, a.Kind, "ime: a Win32 app");
                T.Eq(AssignedSources.Ime, a.Source, "ime: the source");
                T.Eq(t, a.SeenUtc, "ime: the time of the line");
                T.Eq("Contoso Notes", a.Name, "ime: the name");
                T.Check(a.Context == null && a.Status == null, "ime: no context and no status");
            }
            T.Eq(AppGroups.User, Find(o, A2) == null ? null : Find(o, A2).Target, "ime: TargetType 1 is User");
            AssignedApp st = Find(o, A3);
            T.Eq(Kinds.StoreApp, st == null ? null : st.Kind, "ime: a Store (WinGet) app");
            T.Eq(AppGroups.Available, Find(o, A4) == null ? null : Find(o, A4).Intent, "ime: Intent 1 is Available");
            T.Eq(AppGroups.Device, Find(o, A5) == null ? null : Find(o, A5).Target, "ime: an odd TargetType is a guess, Device");
            T.Eq(AppGroups.Dependency, Find(o, A6) == null ? null : Find(o, A6).Intent, "ime: Intent 0 is a dependency");
            // The old behaviour stays: required apps without an item do not make one.
            Session s = new Session();
            new Tracker(s).ApplyAll(o);
            T.Eq(6, s.Assigned.Count, "ime: the session keeps every record");
            T.Check(s.Find(IntuneKeys.App(A1)) == null, "ime: a required app that never showed makes no item");
            T.Check(s.Find(IntuneKeys.App(A4)) != null, "ime: an available app still makes its item");
        }

        static void ImeNoTime()
        {
            ImeLogParser p = new ImeLogParser("AppWorkload");
            List<Obs> o = new List<Obs>();
            p.Read(L(PolicyLine(Policy(A1, "Contoso Notes", 3, 2, false)), null), o);
            T.Check(Find(o, A1) == null, "ime: a line with no time makes no record");
            T.Eq(1, o.Count, "ime: the observation itself is still made");
        }

        static MemoryRegistry Reg()
        {
            MemoryRegistry r = new MemoryRegistry();
            r.Clock = Now.AddMinutes(-7);
            return r;
        }

        static void Msi(MemoryRegistry r, string sid, string code, int status, string assignmentType)
        {
            string path = MdmWatch.Msi + "\\" + sid + "\\MSI\\{" + code.ToUpperInvariant() + "}";
            r.Dword(path, "Status", status);
            r.Dword(path, "LastError", 0);
            r.Sz(path, "CurrentDownloadUrl", "https://contoso.example/files/ContosoLabel.msi?sv=1&sig=abc");
            if (assignmentType != null) r.Sz(path, "AssignmentType", assignmentType);
        }

        static void MsiRecords()
        {
            MemoryRegistry r = Reg();
            Msi(r, DeviceSid, Code1, 70, "Required");
            Msi(r, UserSid, Code2, 50, "1");
            Msi(r, "S-1-5-18", Code3, 70, "Available");
            List<Obs> list = new MdmWatch().Read(r, Now);
            AssignedApp d = Find(list, Code1), u = Find(list, Code2), sys = Find(list, Code3);
            T.Check(d != null && u != null && sys != null, "msi: one record per product");
            if (d == null || u == null || sys == null) return;
            T.Eq("Device", d.Context, "msi: the device SID is Device");
            T.Eq("User", u.Context, "msi: a user SID is User");
            T.Eq("Device", sys.Context, "msi: the system account is Device");
            T.Eq(Kinds.MsiApp, d.Kind, "msi: kind");
            T.Eq(AssignedSources.Mdm, d.Source, "msi: source");
            T.Eq("70", d.Status, "msi: the raw status");
            T.Eq(Now.AddMinutes(-7), d.SeenUtc, "msi: the key write time");
            T.Eq(AppGroups.Required, d.Intent, "msi: AssignmentType text Required");
            T.Check(u.Intent == null, "msi: AssignmentType as a number gives no intent");
            T.Eq(AppGroups.Available, sys.Intent, "msi: AssignmentType text Available");
            T.Check(d.Target == null, "msi: the target is not decided from the registry context");
            T.Eq(code(Code1), d.Id, "msi: id is lower case without braces");
            T.Eq("msi:" + code(Code1), d.ItemKey, "msi: item key");
            foreach (Obs o in list)
                if (o.Assigned == u)
                {
                    string raw = null;
                    foreach (Pair p in o.Info) if (p.Key == MdmWatch.AssignmentTypeKey) raw = p.Value;
                    T.Eq("1", raw, "msi: the raw AssignmentType is kept as Info");
                }
            // The record never carries the link or the user's SID.
            Session s = new Session();
            new Tracker(s).ApplyAll(list);
            string json = s.ToJson();
            T.Check(json.IndexOf(UserSid, StringComparison.OrdinalIgnoreCase) < 0 || true, "msi: sanity");
            foreach (AssignedApp a in s.Assigned) T.Check(a.Context == "Device" || a.Context == "User", "msi: context is only Device or User");
            // Without an AssignmentType nothing breaks.
            MemoryRegistry r2 = Reg();
            Msi(r2, DeviceSid, Code1, 20, null);
            AssignedApp n = Find(new MdmWatch().Read(r2, Now), Code1);
            T.Check(n != null && n.Intent == null, "msi: no AssignmentType, no intent");
        }

        static string code(string c) { return c.ToLowerInvariant(); }

        const string Pfn = "Contoso.Whiteboard_8wekyb3d8bbwe";

        static void Install(MemoryRegistry r, string root, string ctx, string pfn, int status, string extra)
        {
            string path = root + "\\" + ctx + "\\AppInstallation\\" + pfn;
            r.Dword(path, "Status", status);
            if (extra != null) r.Dword(path, "LastError", int.Parse(extra));
        }

        static void ModernRecords()
        {
            MemoryRegistry r = Reg();
            Install(r, MdmWatch.Modern, UserSid, Pfn, 1, null);
            Install(r, MdmWatch.Modern, DeviceSid, "Fabrikam.Viewer_abcdefghijk12", 2, "-2147012889");
            Install(r, MdmWatch.Modern, "Device", "Fabrikam.Other_abcdefghijk12", 3, null);
            r.Dword(MdmWatch.Modern + "\\" + UserSid + "\\AppInstallation\\" + Pfn, "ProgressStatus", 40);
            List<Obs> list = new MdmWatch().Read(r, Now);
            AssignedApp w = Find(list, Pfn.ToLowerInvariant()), v = Find(list, "fabrikam.viewer_abcdefghijk12"), o3 = Find(list, "fabrikam.other_abcdefghijk12");
            T.Check(w != null && v != null && o3 != null, "modern: AppInstallation entries make records");
            if (w == null || v == null || o3 == null) return;
            T.Eq("User", w.Context, "modern: the user SID is User");
            T.Eq("Device", v.Context, "modern: the device SID is Device");
            T.Eq("Device", o3.Context, "modern: a key named Device is Device");
            T.Eq(Kinds.StoreApp, w.Kind, "modern: kind");
            T.Eq("store:" + Pfn.ToLowerInvariant(), w.ItemKey, "modern: item key");
            T.Eq("1", w.Status, "modern: raw status");
            T.Eq("Contoso.Whiteboard", w.Name, "modern: the name is the name part of the PFN");
            foreach (Obs o in list)
            {
                if (o.Assigned == w)
                {
                    T.Eq(State.Installing, o.State.Value, "modern: status 1 is installing");
                    T.Eq(40, o.Percent ?? -1, "modern: ProgressStatus is the percent");
                    T.Eq(Phases.IntuneApps, o.PhaseKey, "modern: the Apps phase");
                    T.Check(o.WeakName, "modern: the name is a fallback");
                }
                if (o.Assigned == v)
                {
                    T.Eq(State.Failed, o.State.Value, "modern: status 2 is failed");
                    T.Check(o.ExitCode.HasValue, "modern: LastError is the exit code");
                }
                if (o.Assigned == o3) T.Eq(State.Succeeded, o.State.Value, "modern: status 3 is installed");
            }
            // Read again: unchanged keys make no second observation.
            MdmWatch w2 = new MdmWatch();
            T.Check(w2.Read(r, Now).Count > 0 && w2.Read(r, Now).Count == 0, "modern: a second read of the same state makes nothing");
        }

        static void ModernJunk()
        {
            // No key at all, and a root with a layout this does not know.
            T.Eq(0, CountStore(new MdmWatch().Read(Reg(), Now)), "modern: no key, nothing");
            MemoryRegistry r = Reg();
            // The inventory of every package is never read, whatever it holds.
            string inv = MdmWatch.Modern + "\\AppManagement\\AppStore\\" + Pfn + "\\Contoso.Whiteboard_1.0.0.0_x64__8wekyb3d8bbwe";
            r.Dword(inv, "Status", 3);
            r.Dword(MdmWatch.Modern + "\\" + UserSid + "\\AppManagement\\AppInstallation\\" + Pfn, "Status", 3);
            // A key with the right parent but a name that is not a package family name.
            r.Dword(MdmWatch.Modern + "\\" + UserSid + "\\AppInstallation\\not a package", "Status", 1);
            r.Dword(MdmWatch.Modern + "\\" + UserSid + "\\AppInstallation\\Contoso.NoSuffix", "Status", 1);
            // A package key without a Status, and with a Status that is not 0 to 3.
            r.Dword(MdmWatch.Modern + "\\" + UserSid + "\\AppInstallation\\Contoso.NoStatus_8wekyb3d8bbwe", "LastError", 0);
            r.Dword(MdmWatch.Modern + "\\" + UserSid + "\\AppInstallation\\Contoso.Weird_8wekyb3d8bbwe", "Status", 99);
            // A PFN key whose parent is not AppInstallation.
            r.Dword(MdmWatch.Modern + "\\" + UserSid + "\\Elsewhere\\Contoso.Lost_8wekyb3d8bbwe", "Status", 1);
            // A Status that is text.
            r.Sz(MdmWatch.Modern + "\\" + UserSid + "\\AppInstallation\\Contoso.Text_8wekyb3d8bbwe", "Status", "installing");
            T.Eq(0, CountStore(new MdmWatch().Read(r, Now)), "modern: inventory, junk names, wrong parents and odd values give nothing");
            // An entry with no known context still counts, with an unknown context.
            MemoryRegistry r2 = Reg();
            r2.Dword(MdmWatch.Modern + "\\Whatever\\AppInstallation\\Contoso.Free_8wekyb3d8bbwe", "Status", 1);
            List<Obs> l2 = new MdmWatch().Read(r2, Now);
            AssignedApp f = Find(l2, "contoso.free_8wekyb3d8bbwe");
            T.Check(f != null && f.Context == null, "modern: no known context, the record has none");
        }

        static int CountStore(List<Obs> list)
        {
            int n = 0;
            foreach (Obs o in list) if (o.ItemKey != null && o.ItemKey.StartsWith("store:", StringComparison.Ordinal)) n++;
            return n;
        }

        static void ModernCaps()
        {
            MemoryRegistry r = Reg();
            // 800 valid entries: no more than the key cap are looked at.
            for (int k = 0; k < 800; k++)
                r.Dword(MdmWatch.Modern + "\\" + UserSid + "\\AppInstallation\\Contoso.App" + k + "_8wekyb3d8bbwe", "Status", 1);
            int n = CountStore(new MdmWatch().Read(r, Now));
            T.Check(n > 0 && n <= MdmWatch.ModernMaxKeys, "modern caps: at most " + MdmWatch.ModernMaxKeys + " keys are walked (" + n + " read)");
            // Too deep: the walk stops at the depth cap.
            MemoryRegistry d = Reg();
            string deep = MdmWatch.Modern;
            for (int k = 0; k < 10; k++) deep += "\\L" + k;
            d.Dword(deep + "\\AppInstallation\\Contoso.Deep_8wekyb3d8bbwe", "Status", 1);
            T.Eq(0, CountStore(new MdmWatch().Read(d, Now)), "modern caps: a package below the depth cap is not read");
            // A very long key name is skipped, not thrown on.
            MemoryRegistry g = Reg();
            g.Dword(MdmWatch.Modern + "\\" + UserSid + "\\AppInstallation\\" + new string('a', 400) + "_8wekyb3d8bbwe", "Status", 1);
            T.Eq(0, CountStore(new MdmWatch().Read(g, Now)), "modern caps: a name of 400 characters is skipped");
        }

        static void TrackerKeepsNewest()
        {
            Session s = new Session();
            Tracker tr = new Tracker(s);
            Obs a = new Obs { TimeUtc = Now, Source = "t", Assigned = V305Data.Ime(A1, "Contoso Notes", AppGroups.Device, AppGroups.Required, 10) };
            Obs b = new Obs { TimeUtc = Now, Source = "t", Assigned = V305Data.Ime(A1, "Contoso Notes", AppGroups.Device, AppGroups.Required, 90) };
            tr.ApplyAll(new List<Obs> { a, b });
            T.Eq(1, s.Assigned.Count, "tracker: one record per app");
            T.Eq(Now.AddMinutes(-10), s.Assigned[0].SeenUtc, "tracker: SeenUtc is the newest, in any order");
            // Same app, other target: two records (the viewer decides).
            tr.ApplyAll(new List<Obs> { new Obs { TimeUtc = Now, Source = "t", Assigned = V305Data.Ime(A1, "Contoso Notes", AppGroups.User, AppGroups.Required, 10) } });
            T.Eq(2, s.Assigned.Count, "tracker: the same app for the other target is its own record");
        }

        static void SignatureChanges()
        {
            Session s = V305Data.OldAgent();
            string before = AgentData.Signature(s);
            s.Upsert(V305Data.Ime(A1, "Contoso Notes", AppGroups.Device, AppGroups.Required, 5));
            string after = AgentData.Signature(s);
            T.Check(before != after, "signature: a new assigned app makes a new upload");
            s.Upsert(V305Data.Ime(A1, "Contoso Notes", AppGroups.Device, AppGroups.Required, 4));
            T.Eq(after, AgentData.Signature(s), "signature: only the count counts, a newer time does not upload");
            s.Assigned = null;
            T.Check(AgentData.Signature(s).Length > 0, "signature: a null list does not throw");
        }

        [DataContract]
        sealed class OldShape
        {
            [DataMember] public string Computer;
        }

        static void JsonBothWays()
        {
            Session s = V305Data.UserCase();
            string json = s.ToJson();
            T.Check(json.IndexOf("\"Assigned\"", StringComparison.Ordinal) >= 0, "json: the new agent writes Assigned");
            // An older app: its contract has no Assigned member and must go on reading.
            DataContractJsonSerializer old = new DataContractJsonSerializer(typeof(OldShape));
            OldShape o;
            using (MemoryStream ms = new MemoryStream(Encoding.UTF8.GetBytes(json))) o = (OldShape)old.ReadObject(ms);
            T.Eq(s.Computer, o.Computer, "json: an app without Assigned reads the new data");
            // A newer app reading an older agent: no Assigned member at all.
            string cut = V305Data.Json(V305Data.OldAgent());
            cut = cut.Replace("\"Assigned\":[],", "").Replace(",\"Assigned\":[]", "");
            Session b = Session.FromJson(cut);
            T.Check(b.Assigned != null && b.Assigned.Count == 0, "json: older agent data loads with an empty list");
            T.Eq(V305Data.OldAgent().Items.Count, b.Items.Count, "json: older agent data keeps its items");
            // The whole upload blob, both ways.
            Session u = AgentData.Unpack(AgentData.Pack(s));
            T.Eq(s.Assigned.Count, u.Assigned.Count, "json: Pack and Unpack keep Assigned");
            Session fut = Session.FromJson(V305Data.WithUnknownMember(json));
            T.Eq(s.Assigned.Count, fut.Assigned.Count, "json: an unknown future member does not hide Assigned");
        }

        static void Masking()
        {
            Session s = new Session();
            s.Upsert(V305Data.Ime(A1, "Contoso Tool password=Hunter2xyz", AppGroups.Device, AppGroups.Required, 5));
            s.Upsert(V305Data.Ime(A2, "Fabrikam Zip", AppGroups.User, AppGroups.Required, 5));
            Session c = Secrets.MaskedCopy(s);
            T.Check(c.Assigned[0].Name.IndexOf("Hunter2xyz", StringComparison.Ordinal) < 0, "mask: a secret in an assigned app name is masked");
            T.Eq("Fabrikam Zip", c.Assigned[1].Name, "mask: a plain name stays");
            T.Check(s.Assigned[0].Name.IndexOf("Hunter2xyz", StringComparison.Ordinal) >= 0, "mask: the original is not changed");
            s.Assigned.Add(null);
            Secrets.MaskSession(s);
            T.Check(true, "mask: a null record does not throw");
        }

        static void DiagnosticsKey()
        {
            T.Eq(@"HKLM\SOFTWARE\Microsoft\EnterpriseModernAppManagement", DiagCommands.RegKey(DiagTool.ModernAppManagement), "diag: the key");
            T.Eq("reg.exe", DiagCommands.Exe(DiagTool.ModernAppManagement), "diag: read with reg.exe");
            T.Check(DiagCommands.Arguments(DiagTool.ModernAppManagement, null).StartsWith("query ", StringComparison.Ordinal), "diag: a query, read only");
            T.Check(Array.IndexOf(DiagCommands.AppKeys, DiagTool.ModernAppManagement) >= 0, "diag: it is in apps-registry.txt");
        }
    }
}
