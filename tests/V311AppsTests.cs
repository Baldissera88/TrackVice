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
                if (url.EndsWith("/mobileAppIntentAndStates/" + Id, StringComparison.Ordinal)) return V310FakeGraph.Json("app-intent-state.json");
                throw V310FakeGraph.Status(404, "Not found: " + url);
            };
            g.OnPost = delegate (string url, string body)
            {
                if (url.EndsWith("/getConfigurationPoliciesReportForDevice", StringComparison.Ordinal)) return V310FakeGraph.Json("report-config.json");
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
            T.Eq(2, g.Batches, "calls: one batch carries compliance, profiles and the apps (3.1.4: the profiles report goes after it, in a batch of its own)");
            T.Eq(2, g.Posts.FindAll(delegate (string u) { return u.EndsWith("$batch", StringComparison.Ordinal); }).Count, "calls: the batch of the phone and the report's own for a phone with nothing wrong");
            T.Check(Count(g.Gets, "/mobileAppIntentAndStates") == 1 && Count(g.Gets, "/users/00000000-0000-0000-0000-0000000000b1/mobileAppIntentAndStates/" + Id) == 1, "calls: the apps of this phone are asked for, once");
            T.Eq(4, d.Apps.Count, "primary: four apps of this phone");
            T.Check(d.Problems.Count == 0, "primary: no problem line");
            MobileApp o = d.Apps[0];
            T.Check(o.Name == "Contoso Outlook" && o.State == MobileState.Failed && o.Intent == MobileIntent.Required, "primary: failed required app");
            T.Check(d.Apps[1].State == MobileState.Pending, "primary: pendingInstall is pending");
        }

        static void PrimaryFilters()
        {
            bool ok, found;
            List<MobileApp> l = MobileReports.ParseAppIntentStates(V310FakeGraph.Json("app-intent-states.json"), Id, out ok, out found);
            T.Check(ok && found && l.Count == 4 && !l.Exists(delegate (MobileApp a) { return a.Name == "Contoso Other Phone App"; }), "apps: of a list only the entry of this phone is taken");
            l = MobileReports.ParseAppIntentStates(V310FakeGraph.Json("app-intent-states.json"), "00000000-0000-0000-0000-000000000a99", out ok, out found);
            T.Check(ok && !found && l.Count == 0, "apps: a list with only other phones has nothing about this one");
            l = MobileReports.ParseAppIntentStates(SetupJson.Obj("value", new List<object>()), Id, out ok, out found);
            T.Check(ok && !found, "apps: an empty list is not a phone without apps");
            l = MobileReports.ParseAppIntentStates(V310FakeGraph.Json("app-intent-state.json"), Id, out ok, out found);
            T.Check(ok && found && l.Count == 4, "apps: the entity of the phone");
            l = MobileReports.ParseAppIntentStates(SetupJson.Obj("something", 1L), Id, out ok, out found);
            T.Check(!ok && !found && l.Count == 0, "apps: another shape is not understood");
            l = MobileReports.ParseAppIntentStates(SetupJson.Obj("value", SetupJson.List(SetupJson.Obj("mobileAppList", SetupJson.List(SetupJson.Obj("displayName", "Adatum App"))))), Id, out ok, out found);
            T.Check(ok && !found, "apps: an entry that names no phone is not taken as this one");
        }

        static void Fallbacks()
        {
            // The entity is refused: the list of the user is read once.
            V310FakeGraph g = Graph();
            Func<string, Dictionary<string, object>> inner = g.OnGet;
            g.OnGet = delegate (string url)
            {
                if (url.Contains("/mobileAppIntentAndStates/")) throw V310FakeGraph.Status(404, "gone");
                return inner(url);
            };
            MobileDetail d = Source(g).ReadDetail(Phone(true));
            T.Check(d.Apps.Count == 4 && d.Problems.Count == 0, "fallback: the list answers when the entity is not there");
            T.Eq(2, Count(g.Gets, "/mobileAppIntentAndStates"), "fallback: one more read");
            T.Check(d.Diag.Exists(delegate (MobileDiagLine l) { return l.Part == "Apps" && l.Status == 404; }) && d.Diag.Exists(delegate (MobileDiagLine l) { return l.Part == "Apps (list of the user)" && l.Ok; }), "fallback: both reads are in the diagnostics");
            foreach (string u in g.Posts) T.Check(u.EndsWith("$batch", StringComparison.Ordinal) || u.EndsWith("/getConfigurationPoliciesReportForDevice", StringComparison.Ordinal), "fallback: no app report is asked for: " + u);

            // Both refused: one line, about the first.
            g.OnGet = delegate (string url)
            {
                if (url.Contains("/mobileAppIntentAndStates/")) throw V310FakeGraph.Status(404, "gone");
                if (url.Contains("/mobileAppIntentAndStates")) throw V310FakeGraph.Status(400, "bad");
                return inner(url);
            };
            d = Source(g).ReadDetail(Phone(true));
            T.Check(d.Apps.Count == 0 && d.Problems.Count == 1 && d.Problems[0].StartsWith("App status not read", StringComparison.Ordinal), "fallback: one problem line for the apps");
            T.Check(d.Problems[0].Contains("HTTP 404") && d.Problems[0].Contains("under the lists"), "fallback: the line is about the first read and points to the diagnostics");
        }

        static void Waiting()
        {
            // Graph asks to wait for the app list: nothing more is sent for the apps.
            V310FakeGraph g = Graph();
            Func<string, Dictionary<string, object>> inner = g.OnGet;
            DateTime until = Now.AddSeconds(40);
            g.OnGet = delegate (string url)
            {
                if (url.Contains("/mobileAppIntentAndStates")) throw V310FakeGraph.Wait(until, 40);
                return inner(url);
            };
            MobileDetail d = Source(g).ReadDetail(Phone(true));
            T.Eq(1, Count(g.Gets, "/mobileAppIntentAndStates"), "wait: the list is not asked for while Graph asks to wait");
            T.Check(d.WaitUntilUtc.HasValue && d.WaitUntilUtc.Value > Now, "wait: the time is kept on the detail");
            T.Check(d.Problems.Exists(delegate (string p) { return p.StartsWith("App status not read", StringComparison.Ordinal) && p.Contains("asked to wait"); }), "wait: the apps line says Graph asked to wait");
            T.Check(d.Compliance.Count > 0, "wait: the parts that were read are kept");
            // 3.1.4: Graph judges each call of a batch by itself, so only the endpoint it asked to wait for waits. (Before, one
            // wait stopped every other read of the phone, and of the sign-in.)
            T.Check(Count(g.Gets, "/settingStates") > 0, "wait: the settings of the policies that were read are still asked for");
            T.Check(d.Parts.Apps.State == MobilePartState.Waiting && d.Parts.Compliance.State == MobilePartState.Read, "wait: only the apps wait");
            T.Check(MobileLoader.SaysWait(d), "wait: the loader sees it");

            // The whole batch answered 429: one wait, no fallback.
            V310FakeGraph all = new V310FakeGraph();
            all.OnGet = delegate (string url) { throw V310FakeGraph.Wait(until, 40); };
            all.OnPost = delegate (string url, string body) { throw V310FakeGraph.Wait(until, 40); };
            d = Source(all).ReadDetail(Phone(true));
            T.Eq(1, Count(all.Gets, "/mobileAppIntentAndStates"), "wait: a phone whose whole batch waits sends no fallback");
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
            T.Eq(3, g.Batches, "settings: they go in one batch of their own, after the phone's and the report's");
            T.Eq(3, d.Diag.FindAll(delegate (MobileDiagLine l) { return l.Part == "Settings"; }).Count, "settings: each read is in the diagnostics");
        }

        static void NamesOnce()
        {
            V310FakeGraph g = Graph();
            Func<string, Dictionary<string, object>> inner = g.OnGet;
            g.OnGet = delegate (string url)
            {
                if (url.Contains("/deviceAppManagement/mobileApps")) return (Dictionary<string, object>)ImeJson.Parse("{\"value\":[{\"id\":\"n1\",\"displayName\":\"Contoso Mail\"}]}");
                if (url.Contains("/mobileAppIntentAndStates/"))
                    return (Dictionary<string, object>)ImeJson.Parse("{\"id\":\"" + url.Substring(url.LastIndexOf('/') + 1) + "\",\"mobileAppList\":[{\"applicationId\":\"n1\",\"installState\":\"installed\",\"mobileAppIntent\":\"requiredInstall\"}]}");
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
            T.Eq(MobileIntent.Removal, MobileReports.AppIntent("requiredUninstall"), "intent: requiredUninstall is a removal");
            T.Eq(MobileIntent.Available, MobileReports.AppIntent("exclude"), "intent: exclude is not required");
        }
    }
}
