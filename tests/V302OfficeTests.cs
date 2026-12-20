namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Text.RegularExpressions;

    // 3.0.2, package A: Microsoft 365 Apps seen by Intune and by the device are one item, named as Intune names it.
    // The pair is the one of the owner's device: the OfficeCSP install "Microsoft 365 Apps for enterprise" and the Intune app
    // "Microsoft 365 Apps for Windows 10" that Intune still reports as not installed.
    public static class V302OfficeTests
    {
        static readonly DateTime Now = new DateTime(2026, 12, 16, 9, 0, 0, DateTimeKind.Utc);
        const string Csp = "4f2a9c3e-6d5b-4c1a-9e7f-0a1b2c3d4e5f", Other = "b1c2d3e4-f5a6-4b7c-8d9e-0f1a2b3c4d5e", Other2 = "c2d3e4f5-a6b7-4c8d-9e0f-1a2b3c4d5e6f";
        const string User = "70cf8293-a4b5-4c01-9cd3-5e6f70819203", Dev = "5fad6071-8293-4eaf-8ab1-3c4d5e6f7081";
        const string Intune365 = "Microsoft 365 Apps for Windows 10", Own365 = "Microsoft 365 Apps for enterprise";

        sealed class FakeGraph : IGraph
        {
            public readonly Dictionary<string, string> Answers = new Dictionary<string, string>();
            public readonly Dictionary<string, int> Refused = new Dictionary<string, int>();
            public readonly List<string> Asked = new List<string>();

            public Dictionary<string, object> Post(string url, string body) { throw new GraphException("POST is not expected here."); }
            public Dictionary<string, object> Get(string url)
            {
                Asked.Add(url);
                foreach (KeyValuePair<string, int> r in Refused)
                    if (url.StartsWith(r.Key, StringComparison.Ordinal)) throw new GraphException("Refused.", r.Value);
                string best = null;
                foreach (string k in Answers.Keys) if (url.StartsWith(k, StringComparison.Ordinal) && (best == null || k.Length > best.Length)) best = k;
                if (best == null) throw new GraphException("Access denied.", 403);
                return (Dictionary<string, object>)ImeJson.Parse(Answers[best]);
            }
        }

        public static void Run()
        {
            ExactPair();
            TypeUnknown();
            SameId();
            TwoOffice();
            Win32NotOffice();
            DetachLeavesNothing();
            PlaceholderNeverHolds();
            OfficeTypeRead();
        }

        // The device: Device preparation / Device setup with `others` finished items and the OfficeCSP Office item.
        static Session Device(int others, params string[] officeKeys)
        {
            Session s = new Session();
            s.Computer = "PC1";
            foreach (string k in new string[] { Phases.DeviceSetup, Phases.IntuneApps })
            {
                Phase p = new Phase();
                p.Key = k;
                p.Name = Phases.Name(k);
                p.Order = Phases.Order(k);
                s.Phases.Add(p);
            }
            // The user has signed in (Account setup has items), as on the owner's device.
            for (int n = 0; n < others; n++) Add(s, "pol" + n, "Policy " + n, Kinds.Policy, n % 2 == 0 ? Phases.AccountSetup : Phases.DeviceSetup, null);
            int o = 0;
            foreach (string key in officeKeys)
            {
                Item i = Add(s, key, o == 0 ? Own365 : Own365 + " " + o, Kinds.Office, Phases.DeviceSetup, null);
                i.Set(InfoKeys.WantedProducts, o == 0 ? "O365ProPlusRetail" : "VisioProRetail");
                o++;
            }
            s.Rebuild();
            return s;
        }

        static Item Add(Session s, string key, string name, string kind, string phase, string id)
        {
            Item i = new Item();
            i.Key = key;
            i.Name = name;
            i.Kind = kind;
            i.PhaseKey = phase;
            i.State = State.Succeeded;
            i.StartUtc = Now.AddMinutes(-40);
            i.FirstUtc = Now.AddMinutes(-40);
            i.EndUtc = Now.AddMinutes(-2);
            i.LastUtc = Now.AddMinutes(-2);
            i.Order = s.Items.Count + 1;
            if (id != null) i.Set("ID", id);
            s.Items.Add(i);
            s.Index(i);
            Phase p = s.FindPhase(phase);
            if (p != null) p.Items.Add(i);
            return i;
        }

        static string App(string id, string name)
        {
            return "{\"applicationId\":\"" + id + "\",\"displayName\":\"" + name + "\",\"displayVersion\":\"16.0\",\"mobileAppIntent\":\"requiredInstall\",\"installState\":\"notInstalled\"}";
        }

        static ExpectedSet FromIntune(params string[] apps)
        {
            return ExpectedIntune.Parse((Dictionary<string, object>)ImeJson.Parse("{\"mobileAppList\":[" + string.Join(",", apps) + "]}"));
        }

        static FakeGraph Types(string officeJson)
        {
            FakeGraph g = new FakeGraph();
            g.Answers[ExpectedIntune.OfficeAppsUrl] = "{\"value\":[" + officeJson + "]}";
            g.Answers[IntuneLookup.AppsUrl] = "{\"value\":[{\"@odata.type\":\"#microsoft.graph.officeSuiteApp\",\"id\":\"" + Other + "\",\"displayName\":\"" + Intune365 + "\"},{\"@odata.type\":\"#microsoft.graph.win32LobApp\",\"id\":\"" + Other2 + "\",\"displayName\":\"Microsoft 365 Apps helper\"}]}";
            return g;
        }

        static string Office(string id, string products)
        {
            return "{\"@odata.type\":\"#microsoft.graph.officeSuiteApp\",\"id\":\"" + id + "\",\"displayName\":\"x\",\"productIds\":[" + products + "]}";
        }

        static int Offices(Session s)
        {
            int n = 0;
            foreach (Item i in s.Items) if (i.Kind == Kinds.Office && !i.Expected) n++;
            return n;
        }

        static void ExactPair()
        {
            Session s = Device(62, "office:" + Csp);
            ExpectedSet set = FromIntune(App(Other, Intune365));
            ExpectedIntune.ReadTypes(Types(Office(Other, "\"o365ProPlusRetail\"")), set);
            T.Eq(Kinds.Office, set.Apps[0].Kind, "ExactPair: Intune says it is an Office app");
            int n = ExpectedApps.Merge(s, set, Now, true);
            T.Eq(0, n, "ExactPair: no placeholder");
            T.Eq(63, s.Items.Count, "ExactPair: 63 items, none added");
            T.Eq(1, Offices(s), "ExactPair: one Office item");
            Item o = s.Find("office:" + Csp);
            T.Eq(Intune365, ExpectedApps.TitleOf(o), "ExactPair: titled as Intune names it");
            T.Eq(Own365, o.DisplayName, "ExactPair: the item keeps its own name");
            T.Eq(Phases.DeviceSetup, o.PhaseKey, "ExactPair: stays in Device setup");
            State overall = WatchHead.Overall(s, false);
            T.Eq(State.Succeeded, overall, "ExactPair: the head is done");
            T.Eq(100.0, OverallProgress.Percent(s, Now, null), "ExactPair: 100 %");
            string line = WatchHead.Line(s, overall);
            T.Check(!line.ToLowerInvariant().Contains("waiting") && line.Contains("63 of 63 items done"), "ExactPair: line: " + line);
            WatchHead.ItemRow row = WatchHead.Row(o, Now);
            T.Eq(Intune365, row.Name, "ExactPair: the row says the Intune name");
            T.Check(row.Sub.StartsWith(Own365 + " · Office", StringComparison.Ordinal), "ExactPair: the sub line has the product name: " + row.Sub);
            T.Eq("Done", row.Chip, "ExactPair: done");
            T.Eq(Intune365, WatchHead.Of(s, o, Now).Title, "ExactPair: the side card has the Intune name");
        }

        static void TypeUnknown()
        {
            Session s = Device(5, "office:" + Csp);
            // History source: no ID and no type. Intune without a type: the type read is refused.
            ExpectedSet set = FromIntune(App(Other, Intune365));
            FakeGraph g = new FakeGraph();
            g.Refused[ExpectedIntune.OfficeAppsUrl] = 403;
            g.Refused[IntuneLookup.AppsUrl] = 403;
            ExpectedIntune.ReadTypes(g, set);
            T.Check(set.Apps[0].Kind == null, "TypeUnknown: kind stays unknown");
            T.Eq(0, ExpectedApps.Merge(s, set, Now, true), "TypeUnknown: matched by the name rule and the one Office item");
            T.Eq(Intune365, ExpectedApps.TitleOf(s.Find("office:" + Csp)), "TypeUnknown: Intune name");
            ExpectedSet hist = new ExpectedSet();
            hist.Source = ExpectedSources.History;
            hist.Apps.Add(new ExpectedApp { Name = Intune365 });
            Session s2 = Device(5, "office:" + Csp);
            T.Eq(0, ExpectedApps.Merge(s2, hist, Now, true), "TypeUnknown: history source matched too");
            // A name that does not say Office is not matched.
            Session s3 = Device(5, "office:" + Csp);
            ExpectedSet other = FromIntune(App(Other, "Contoso Portal"));
            T.Eq(1, ExpectedApps.Merge(s3, other, Now, true), "TypeUnknown: another app is not the Office item");
        }

        static void SameId()
        {
            Session s = Device(5, "office:" + Other);
            ExpectedSet set = FromIntune(App(Other.ToUpperInvariant(), Intune365));
            T.Eq(0, ExpectedApps.Merge(s, set, Now, true), "SameId: matched by the ID");
            T.Eq(Intune365, ExpectedApps.TitleOf(s.Find("office:" + Other)), "SameId: Intune name");
            // The ID rule does not need a type.
            T.Check(set.Apps[0].Kind == null, "SameId: no type was needed");
        }

        static void TwoOffice()
        {
            Session s = Device(3, "office:" + Csp, "office:" + Other2);
            // Item 1 has O365ProPlusRetail, item 2 VisioProRetail.
            ExpectedSet set = FromIntune(App(Other, "Microsoft 365 Apps for Windows 10"), App(Other2.Replace("c2d3", "d3e4"), "Visio Online Plan 2 Apps"));
            set.Apps[0].Kind = Kinds.Office;
            set.Apps[0].Products = "visioProRetail";
            set.Apps[1].Kind = Kinds.Office;
            set.Apps[1].Products = "o365ProPlusRetail";
            T.Eq(0, ExpectedApps.Merge(s, set, Now, true), "TwoOffice: both matched");
            T.Eq("Visio Online Plan 2 Apps", ExpectedApps.TitleOf(s.Find("office:" + Csp)), "TwoOffice: the first item goes with its own product");
            T.Eq("Microsoft 365 Apps for Windows 10", ExpectedApps.TitleOf(s.Find("office:" + Other2)), "TwoOffice: the second item goes with its own product");
            // Three apps for two items: none is matched twice.
            Session s2 = Device(3, "office:" + Csp, "office:" + Other2);
            ExpectedSet three = FromIntune(App(Other, "A"), App("d3e4f5a6-b7c8-4d9e-8f0a-2b3c4d5e6f70", "B"), App("e4f5a6b7-c8d9-4e0f-9a1b-3c4d5e6f7081", "C"));
            foreach (ExpectedApp a in three.Apps) { a.Kind = Kinds.Office; a.Products = "o365ProPlusRetail"; }
            T.Eq(2, ExpectedApps.Merge(s2, three, Now, true), "TwoOffice: one item is matched once, the other two apps wait");
            int named = 0;
            foreach (Item i in s2.Items) if (ExpectedApps.Renamed(i)) named++;
            T.Eq(1, named, "TwoOffice: one item renamed");
        }

        static void Win32NotOffice()
        {
            Session s = Device(5, "office:" + Csp);
            ExpectedSet set = FromIntune(App(Other2, "Microsoft 365 Apps helper"));
            ExpectedIntune.ReadTypes(Types(""), set);
            T.Eq(Kinds.Win32App, set.Apps[0].Kind, "Win32NotOffice: Intune says win32LobApp");
            T.Eq(1, ExpectedApps.Merge(s, set, Now, true), "Win32NotOffice: the helper is not the Office item");
            T.Check(!ExpectedApps.Renamed(s.Find("office:" + Csp)), "Win32NotOffice: the Office item keeps its name");
            // An expected app with the exact name of the Office item, but not an Office app.
            Session s2 = Device(5, "office:" + Csp);
            ExpectedSet same = FromIntune(App(Other2, Own365));
            same.Apps[0].Kind = Kinds.Win32App;
            T.Eq(1, ExpectedApps.Merge(s2, same, Now, true), "Win32NotOffice: same name, but a Win32 app");
        }

        static string Json(Session s)
        {
            string p = Path.Combine(Path.GetTempPath(), "tv302-" + Guid.NewGuid().ToString("N") + ".json");
            try
            {
                s.Save(p);
                return Regex.Replace(File.ReadAllText(p), "\"SavedUtc\"\\s*:\\s*\"[^\"]*\"", "\"SavedUtc\":\"\"");
            }
            finally { try { File.Delete(p); } catch (Exception) { } }
        }

        static void DetachLeavesNothing()
        {
            Session plain = Device(5, "office:" + Csp);
            Session s = Device(5, "office:" + Csp);
            ExpectedSet set = FromIntune(App(Other, Intune365));
            set.Apps[0].Kind = Kinds.Office;
            ExpectedApps.Merge(s, set, Now, true);
            T.Check(ExpectedApps.Renamed(s.Find("office:" + Csp)), "Detach: merged, the item is renamed");
            ExpectedHold h = ExpectedApps.Detach(s);
            foreach (Item i in s.Items) T.Check(i.Get(ExpectedApps.IntuneNameKey) == null, "Detach: no Intune name on " + i.Key);
            ExpectedApps.Attach(s, h);
            T.Check(ExpectedApps.Renamed(s.Find("office:" + Csp)), "Detach: Attach puts the name back");
            T.Eq(Json(plain), Json(s), "Detach: the saved session is the one never merged");
            ExpectedApps.Strip(s);
            foreach (Item i in s.Items) T.Check(i.Get(ExpectedApps.IntuneNameKey) == null, "Strip: no Intune name on " + i.Key);
            T.Eq(Json(plain), Json(s), "Strip: byte equal");
            // A placeholder with an unknown type is not saved either.
            ExpectedApps.Merge(s, FromIntune(App(Other2, "Contoso Portal")), Now, true);
            T.Eq(Json(plain), Json(s), "Detach: a placeholder is not saved");
        }

        static void PlaceholderNeverHolds()
        {
            Session s = Device(62, "office:" + Csp);
            ExpectedSet set = FromIntune(App(Other2, "Contoso Portal"));
            // 3.0.5: every item is done, so the deployment is finished at once (no 15 quiet minutes): the placeholder is "Not seen".
            T.Eq(1, ExpectedApps.Merge(s, set, Now, true), "PlaceholderNeverHolds: one placeholder");
            State overall = WatchHead.Overall(s, false);
            T.Eq(State.Succeeded, overall, "PlaceholderNeverHolds: done");
            T.Eq(100.0, OverallProgress.Percent(s, Now, null), "PlaceholderNeverHolds: 100 %");
            T.Eq("63 of 63 items done; 1 required app not seen on the device.", WatchHead.Line(s, overall), "PlaceholderNeverHolds: line");
            Item ph = s.Find(ExpectedApps.Key(set.Apps[0]));
            T.Eq("App from Intune", WatchHead.Row(ph, Now).Sub.Split(new string[] { " · " }, StringSplitOptions.None)[0], "PlaceholderNeverHolds: the type is not named");
            T.Check(!WatchHead.Row(ph, Now).Sub.Contains("Win32"), "PlaceholderNeverHolds: not a Win32 app");
            T.Eq("Not seen", WatchHead.Row(ph, Now).Chip, "PlaceholderNeverHolds: finished: the chip says not seen (3.0.5)");
            // A failed item still fails the head.
            s.Find("pol1").State = State.Failed;
            T.Eq(State.Failed, WatchHead.Overall(s, false), "PlaceholderNeverHolds: a failure is still a failure");
            s.Find("pol1").State = State.Succeeded;
            // A running item keeps it running.
            s.Find("pol2").State = State.Installing;
            T.Eq(State.Installing, WatchHead.Overall(s, false), "PlaceholderNeverHolds: running stays running");
            s.Find("pol2").State = State.Succeeded;
            // After IsDone the finding is the note.
            DateTime later = Now.AddHours(2);
            // 3.0.5: the placeholder stays, as "Not seen", in its own group; it never holds anything.
            T.Eq(1, ExpectedApps.Merge(s, set, later, true), "PlaceholderNeverHolds: done, the placeholder stays as not seen");
            T.Check(ExpectedApps.NotSeen(ph = s.Find(ExpectedApps.Key(set.Apps[0]))), "PlaceholderNeverHolds: marked not seen");
            Finding f = null;
            foreach (Finding x in s.Findings) if (x.Kind == FindingKinds.ExpectedMissing) f = x;
            T.Check(f != null && f.Title.StartsWith("Not seen on the device:", StringComparison.Ordinal), "PlaceholderNeverHolds: finding title");
            T.Check(f != null && f.Message.Contains("Intune's report can be hours behind"), "PlaceholderNeverHolds: finding message");
        }

        static void OfficeTypeRead()
        {
            ExpectedSet set = FromIntune(App(Other, Intune365), App(Other2, "Contoso Portal"), App("d3e4f5a6-b7c8-4d9e-8f0a-2b3c4d5e6f70", "Some store app"));
            FakeGraph g = Types(Office(Other, "\"o365ProPlusRetail\",\"visioProRetail\""));
            g.Answers[IntuneLookup.AppsUrl] = "{\"value\":[{\"@odata.type\":\"#microsoft.graph.officeSuiteApp\",\"id\":\"" + Other + "\"},{\"@odata.type\":\"#microsoft.graph.win32LobApp\",\"id\":\"" + Other2 + "\"},{\"@odata.type\":\"#microsoft.graph.winGetApp\",\"id\":\"d3e4f5a6-b7c8-4d9e-8f0a-2b3c4d5e6f70\"}]}";
            ExpectedIntune.ReadTypes(g, set);
            T.Eq(Kinds.Office, set.Apps[0].Kind, "TypeRead: officeSuiteApp is Office");
            T.Eq("o365ProPlusRetail,visioProRetail", set.Apps[0].Products, "TypeRead: product IDs");
            T.Eq(Kinds.Win32App, set.Apps[1].Kind, "TypeRead: win32LobApp");
            T.Eq(Kinds.StoreApp, set.Apps[2].Kind, "TypeRead: winGetApp");
            T.Eq(Kinds.MsiApp, ExpectedIntune.KindOf("#microsoft.graph.windowsMobileMSI"), "TypeRead: MSI");
            T.Check(ExpectedIntune.KindOf("#microsoft.graph.webApp") == null && ExpectedIntune.KindOf(null) == null, "TypeRead: other types have no kind");
            // Refused: no error, kinds stay unknown.
            ExpectedSet refused = FromIntune(App(Other, Intune365));
            FakeGraph denied = new FakeGraph();
            ExpectedIntune.ReadTypes(denied, refused);
            T.Check(refused.Apps[0].Kind == null, "TypeRead: a 403 leaves the kind unknown");
            // Read of the whole set does not fail on it either.
            FakeGraph tenant = new FakeGraph();
            tenant.Answers[ExpectedIntune.DeviceUrl(Dev)] = "{\"id\":\"" + Dev + "\",\"deviceName\":\"PC1\",\"userId\":\"" + User + "\"}";
            tenant.Answers[ExpectedIntune.IntentsUrl(User, Dev)] = "{\"mobileAppList\":[" + App(Other, Intune365) + "]}";
            string note;
            ExpectedQuery q = new ExpectedQuery();
            q.IntuneDeviceId = Dev;
            ExpectedSet read = ExpectedIntune.Read(tenant, q, Now, out note);
            T.Check(read != null && read.Apps.Count == 1 && read.Apps[0].Kind == null, "TypeRead: Read works with the type read refused");
            tenant.Answers[ExpectedIntune.OfficeAppsUrl] = "{\"value\":[" + Office(Other, "\"o365ProPlusRetail\"") + "]}";
            read = ExpectedIntune.Read(tenant, q, Now, out note);
            T.Eq(Kinds.Office, read.Apps[0].Kind, "TypeRead: Read reads the type");
        }
    }
}
