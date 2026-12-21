namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;

    // 3.1.1: the calls of one phone. One batch, the documented app list first, fallbacks only after a failure, at most three
    // settings reads, nothing sent while Graph asks to wait.
    public static class V311AppsTests
    {
        static readonly DateTime Now = new DateTime(2026, 12, 21, 10, 0, 0, DateTimeKind.Utc);
        const string Id = "00000000-0000-0000-0000-000000000a01";

        public static void Run()
        {
            PrimaryOnly();
            PrimaryFilters();
            Fallbacks();
            Waiting();
            SettingsLimit();
            NamesOnce();
            Intent();
        }

        static V310FakeGraph Graph()
        {
            V310FakeGraph g = new V310FakeGraph();
            g.OnGet = delegate (string url)
            {
                if (url.EndsWith("/deviceCompliancePolicyStates", StringComparison.Ordinal)) return V310FakeGraph.Json("compliance-states.json");
                if (url.EndsWith("/deviceConfigurationStates", StringComparison.Ordinal)) return V310FakeGraph.Json("config-states.json");
                if (url.Contains("/deviceCompliancePolicyStates/") && url.EndsWith("/settingStates", StringComparison.Ordinal)) return V310FakeGraph.Json("compliance-settings.json");
                if (url.Contains("/deviceConfigurationStates/") && url.EndsWith("/settingStates", StringComparison.Ordinal)) return V310FakeGraph.Json("config-settings.json");
                if (url.EndsWith("/mobileAppIntentAndStates", StringComparison.Ordinal)) return V310FakeGraph.Json("app-intent-states.json");
                throw V310FakeGraph.Status(404, "Not found: " + url);
            };
            g.OnPost = delegate (string url, string body)
            {
                if (url.EndsWith("/getConfigurationPoliciesReportForDevice", StringComparison.Ordinal)) return V310FakeGraph.Json("report-config.json");
                if (url.EndsWith("/retrieveDeviceAppInstallationStatusReport", StringComparison.Ordinal)) return V310FakeGraph.Json("report-apps.json");
                throw V310FakeGraph.Status(404, "Not found");
            };
            return g;
        }

        static GraphMobileSource Source(V310FakeGraph g)
        {
            GraphMobileSource s = new GraphMobileSource(g);
            s.Clock = delegate { return Now; };
            return s;
        }

        static MobileDevice Phone(bool user)
        {
            MobileDevice d = new MobileDevice();
            d.Id = Id;
            d.Name = "CON-IPH-0142";
            d.UserId = user ? "00000000-0000-0000-0000-0000000000b1" : "";
            return d;
        }

        static int Count(List<string> l, string part)
        {
            int n = 0;
            foreach (string u in l) if (u.Contains(part)) n++;
            return n;
        }

        static void PrimaryOnly()
        {
            V310FakeGraph g = Graph();
            // Nothing is wrong with the policies, so no settings are asked for: one batch is the whole read.
            Func<string, Dictionary<string, object>> inner = g.OnGet;
            g.OnGet = delegate (string url)
            {
                if (url.EndsWith("/deviceCompliancePolicyStates", StringComparison.Ordinal)) return SetupJson.Obj("value", new List<object>());
                if (url.EndsWith("/deviceConfigurationStates", StringComparison.Ordinal)) return SetupJson.Obj("value", new List<object>());
                return inner(url);
            };
            MobileDetail d = Source(g).ReadDetail(Phone(true));
            T.Eq(1, g.Batches, "calls: one batch carries compliance, profiles, the profiles report and the apps");
            T.Eq(1, g.Posts.FindAll(delegate (string u) { return u.EndsWith("$batch", StringComparison.Ordinal); }).Count, "calls: one HTTP request for a phone with nothing wrong");
            T.Eq(0, Count(g.Posts, "retrieveDeviceAppInstallationStatusReport"), "calls: the report is not asked for when the documented list answered");
            T.Check(Count(g.Gets, "/users/00000000-0000-0000-0000-0000000000b1/mobileAppIntentAndStates") == 1, "calls: the app list of the user is the primary");
            T.Eq(4, d.Apps.Count, "primary: four apps of this phone");
            T.Check(d.Problems.Count == 0, "primary: no problem line");
            MobileApp o = d.Apps[0];
            T.Check(o.Name == "Contoso Outlook" && o.State == MobileState.Failed && o.Intent == MobileIntent.Required, "primary: failed required app");
            T.Check(d.Apps[1].State == MobileState.Pending, "primary: pendingInstall is pending");
        }

        static void PrimaryFilters()
        {
            V310FakeGraph g = Graph();
            MobileDetail d = Source(g).ReadDetail(Phone(true));
            foreach (MobileApp a in d.Apps) T.Check(a.Name != "Contoso Other Phone App", "primary: an app of the user's other phone is not shown");
            MobileDevice other = Phone(true);
            other.Id = "00000000-0000-0000-0000-000000000a99";
            d = Source(g).ReadDetail(other);
            T.Check(d.Apps.Count == 0 && d.Problems.Count == 0, "primary: no entry for this phone is no apps and no problem");
            bool ok;
            List<MobileApp> one = MobileReports.ParseAppIntentStates(V310FakeGraph.Json("fallback-apps.json"), Id, out ok);
            T.Check(ok && one.Count == 3, "primary: one entity with the phone's id is taken as it is");
            one = MobileReports.ParseAppIntentStates(SetupJson.Obj("something", 1L), Id, out ok);
            T.Check(!ok && one.Count == 0, "primary: another shape is not understood");
            one = MobileReports.ParseAppIntentStates(SetupJson.Obj("value", SetupJson.List(SetupJson.Obj("mobileAppList", SetupJson.List(SetupJson.Obj("displayName", "Adatum App", "installState", "installed"))))), Id, out ok);
            T.Check(ok && one.Count == 1, "primary: entries without managedDeviceIdentifier are taken when none names a device");
        }

        static void Fallbacks()
        {
            // The list is refused: the report is tried once, and when it answers nothing else is.
            V310FakeGraph g = Graph();
            Func<string, Dictionary<string, object>> inner = g.OnGet;
            g.OnGet = delegate (string url)
            {
                if (url.EndsWith("/mobileAppIntentAndStates", StringComparison.Ordinal)) throw V310FakeGraph.Status(400, "Bad request");
                return inner(url);
            };
            MobileDetail d = Source(g).ReadDetail(Phone(true));
            T.Eq(4, d.Apps.Count, "fallback: the report answers when the list is refused");
            T.Eq(1, Count(g.Posts, "retrieveDeviceAppInstallationStatusReport"), "fallback: the report was asked for once");
            T.Eq(0, Count(g.Posts, "getDeviceInstallStatusReport"), "fallback: the second report is not asked for after the first answered");
            T.Check(d.Diag.Exists(delegate (MobileDiagLine l) { return l.Part == "Apps" && l.Status == 400; }) && d.Diag.Exists(delegate (MobileDiagLine l) { return l.Part == "Apps (report)" && l.Ok; }), "fallback: both reads are in the diagnostics");

            // Both reports refused: the second report, then the single read; the first reason is the one said.
            g = Graph();
            inner = g.OnGet;
            g.OnGet = delegate (string url)
            {
                if (url.EndsWith("/mobileAppIntentAndStates", StringComparison.Ordinal)) throw V310FakeGraph.Status(404, "gone");
                if (url.Contains("/mobileAppIntentAndStates/")) throw V310FakeGraph.Status(404, "gone");
                return inner(url);
            };
            Func<string, string, Dictionary<string, object>> post = g.OnPost;
            g.OnPost = delegate (string url, string body)
            {
                if (url.Contains("/reports/get") && url.EndsWith("/getDeviceInstallStatusReport", StringComparison.Ordinal)) throw V310FakeGraph.Status(400, "ApplicationId is required");
                if (url.EndsWith("/retrieveDeviceAppInstallationStatusReport", StringComparison.Ordinal)) throw V310FakeGraph.Status(400, "ApplicationId is required");
                return post(url, body);
            };
            d = Source(g).ReadDetail(Phone(true));
            T.Eq(0, d.Apps.Count, "fallback: nothing answered, no apps");
            T.Eq(1, Count(g.Posts, "getDeviceInstallStatusReport"), "fallback: the second report is tried");
            T.Eq(1, Count(g.Gets, "/mobileAppIntentAndStates/"), "fallback: the single read is the last");
            int lines = 0;
            foreach (string p in d.Problems) if (p.StartsWith("App status not read", StringComparison.Ordinal)) lines++;
            T.Eq(1, lines, "fallback: one problem line for the apps");
            T.Check(d.Problems[0].Contains("HTTP 404") && d.Problems[0].Contains("under the lists"), "fallback: the line is about the primary and points to the diagnostics");

            // No user: the list cannot be asked for.
            g = Graph();
            d = Source(g).ReadDetail(Phone(false));
            T.Eq(0, Count(g.Gets, "/mobileAppIntentAndStates"), "fallback: no user, no list of the user");
            T.Eq(4, d.Apps.Count, "fallback: no user, the report answers");
        }

        static void Waiting()
        {
            // Graph asks to wait for the app list: nothing more is sent for the apps.
            V310FakeGraph g = Graph();
            Func<string, Dictionary<string, object>> inner = g.OnGet;
            DateTime until = Now.AddSeconds(40);
            g.OnGet = delegate (string url)
            {
                if (url.EndsWith("/mobileAppIntentAndStates", StringComparison.Ordinal)) throw V310FakeGraph.Wait(until, 40);
                return inner(url);
            };
            MobileDetail d = Source(g).ReadDetail(Phone(true));
            T.Eq(0, Count(g.Posts, "retrieveDeviceAppInstallationStatusReport"), "wait: no report is asked for while Graph asks to wait");
            T.Check(d.WaitUntilUtc.HasValue && d.WaitUntilUtc.Value > Now, "wait: the time is kept on the detail");
            T.Check(d.Problems.Exists(delegate (string p) { return p.StartsWith("App status not read", StringComparison.Ordinal) && p.Contains("asked to wait"); }), "wait: the apps line says Graph asked to wait");
            T.Check(d.Compliance.Count > 0, "wait: the parts that were read are kept");
            T.Eq(0, Count(g.Gets, "/settingStates"), "wait: the settings are not asked for either");
            T.Check(MobileLoader.SaysWait(d), "wait: the loader sees it");

            // The whole batch answered 429: one wait, no fallback.
            V310FakeGraph all = new V310FakeGraph();
            all.OnGet = delegate (string url) { throw V310FakeGraph.Wait(until, 40); };
            all.OnPost = delegate (string url, string body) { throw V310FakeGraph.Wait(until, 40); };
            d = Source(all).ReadDetail(Phone(true));
            T.Eq(0, Count(all.Posts, "/reports/retrieve"), "wait: a phone whose whole batch waits sends no fallback");
            T.Check(d.Diag.Count > 0 && d.Diag.TrueForAll(delegate (MobileDiagLine l) { return l.Status == 429; }), "wait: every diagnostics line says 429");
        }

        static void SettingsLimit()
        {
            T.Eq(3, new GraphMobileSource(new V310FakeGraph()).MaxSettingReads, "settings: at most 3 policies by default");
            V310FakeGraph g = Graph();
            Func<string, Dictionary<string, object>> inner = g.OnGet;
            g.OnGet = delegate (string url)
            {
                if (url.EndsWith("/deviceCompliancePolicyStates", StringComparison.Ordinal))
                {
                    List<object> l = new List<object>();
                    for (int i = 0; i < 12; i++) l.Add(SetupJson.Obj("id", "p" + i, "displayName", "P" + i, "state", "nonCompliant"));
                    return SetupJson.Obj("value", l);
                }
                return inner(url);
            };
            MobileDetail d = Source(g).ReadDetail(Phone(true));
            T.Eq(3, Count(g.Gets, "/settingStates"), "settings: 12 bad policies, 3 settings reads");
            T.Eq(2, g.Batches, "settings: they go in one batch of their own");
            T.Eq(3, d.Diag.FindAll(delegate (MobileDiagLine l) { return l.Part == "Settings"; }).Count, "settings: each read is in the diagnostics");
        }

        static void NamesOnce()
        {
            V310FakeGraph g = Graph();
            Func<string, Dictionary<string, object>> inner = g.OnGet;
            g.OnGet = delegate (string url)
            {
                if (url.Contains("/deviceAppManagement/mobileApps")) return (Dictionary<string, object>)ImeJson.Parse("{\"value\":[{\"id\":\"n1\",\"displayName\":\"Contoso Mail\"}]}");
                if (url.EndsWith("/mobileAppIntentAndStates", StringComparison.Ordinal))
                    return (Dictionary<string, object>)ImeJson.Parse("{\"value\":[{\"managedDeviceIdentifier\":\"" + Id + "\",\"mobileAppList\":[{\"applicationId\":\"n1\",\"installState\":\"installed\",\"mobileAppIntent\":\"requiredInstall\"}]}]}");
                return inner(url);
            };
            GraphMobileSource s = Source(g);
            MobileDetail a = s.ReadDetail(Phone(true));
            MobileDevice p2 = Phone(true);
            p2.Id = Id.Replace("a01", "a02");
            s.ReadDetail(p2);
            T.Eq("Contoso Mail", a.Apps[0].Name, "names: an app without a name gets it from the app list");
            T.Eq(1, Count(g.Gets, "/deviceAppManagement/mobileApps"), "names: read once for two phones");
            T.Check(a.Diag.Exists(delegate (MobileDiagLine l) { return l.Part == "App names" && l.Ok; }), "names: the read is in the diagnostics of the phone that caused it");
        }

        static void Intent()
        {
            T.Eq(MobileIntent.Required, MobileReports.AppIntent("requiredInstall"), "intent: requiredInstall");
            T.Eq(MobileIntent.Required, MobileReports.AppIntent("requiredAndAvailableInstall"), "intent: required and available is required");
            T.Eq(MobileIntent.Available, MobileReports.AppIntent("availableInstall"), "intent: availableInstall");
            T.Eq(MobileIntent.Available, MobileReports.AppIntent("notAvailable"), "intent: notAvailable is not required");
            T.Eq(MobileIntent.Available, MobileReports.AppIntent("exclude"), "intent: exclude is not required");
        }
    }
}
