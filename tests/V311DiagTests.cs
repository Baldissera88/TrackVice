namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;

    // 3.1.1: the diagnostics of a phone: what each read did, in plain words and for the clipboard, with no id, name or token.
    public static class V311DiagTests
    {
        static readonly DateTime Now = new DateTime(2026, 12, 21, 10, 0, 0, DateTimeKind.Utc);
        const string Guid1 = "00000000-0000-0000-0000-000000000a01";

        public static void Run()
        {
            Paths();
            Texts();
            Plain();
            CopyText();
            PerPart();
            CodeFromClient();
            ViewAndModel();
        }

        static void Paths()
        {
            T.Eq("/users/{id}/mobileAppIntentAndStates", MobileDiag.SafePath("/users/" + Guid1 + "/mobileAppIntentAndStates"), "path: a guid becomes {id}");
            T.Eq("/users/{id}/mobileAppIntentAndStates", MobileDiag.SafePath("https://graph.microsoft.com/beta/users/anna.hansen%40contoso.com/mobileAppIntentAndStates?$top=5"), "path: host, version, query and a user name are gone");
            T.Eq("/deviceManagement/managedDevices/{id}/deviceCompliancePolicyStates/{id}/settingStates", MobileDiag.SafePath("/deviceManagement/managedDevices/" + Guid1 + "/deviceCompliancePolicyStates/" + Guid1 + "/settingStates"), "path: every id");
            T.Eq("/deviceManagement/managedDevices({id})", MobileDiag.SafePath("/deviceManagement/managedDevices('abc-123')"), "path: an id in brackets");
            T.Eq("/deviceManagement/reports/getConfigurationPoliciesReportForDevice", MobileDiag.SafePath("/deviceManagement/reports/getConfigurationPoliciesReportForDevice"), "path: names stay");
            T.Eq("/{id}/x", MobileDiag.SafePath("/CON-IPH-0142/x"), "path: a phone name is not a path name");
            T.Eq("", MobileDiag.SafePath(null), "path: null is empty");
        }

        static void Texts()
        {
            string t = MobileDiag.SafeText("User anna.hansen@contoso.com device " + Guid1 + " token eyJhbGciOiJSUzI1NiIsInR5cCI6IkpXVCJ9.abc.def failed");
            T.Check(!t.Contains("anna") && !t.Contains(Guid1) && !t.Contains("eyJ") && t.Contains("{user}") && t.Contains("{id}") && t.Contains("{token}"), "text: mail, id and token are replaced");
            T.Check(MobileDiag.SafeText(new string('x', 500)).Length <= 203, "text: cut to 200 characters");
            T.Eq("", MobileDiag.SafeText(null), "text: null is empty");
            T.Check(!MobileDiag.SafeText("a\r\nb").Contains("\n"), "text: one line");
        }

        static MobileDiagLine Line(int status, string code, string msg)
        {
            return MobileDiag.Make("Apps", "GET", "/users/" + Guid1 + "/mobileAppIntentAndStates", status, code, msg, null, "DeviceManagementConfiguration.Read.All or DeviceManagementManagedDevices.Read.All");
        }

        static void Plain()
        {
            string s = MobileDiag.Plain(Line(403, "Forbidden", "Access denied"));
            T.Check(s.Contains("HTTP 403") && s.Contains("DeviceManagementConfiguration.Read.All") && s.Contains("Intune role") && s.Contains("Forbidden: Access denied"), "plain: 403 says the permission and the role, with Graph's words");
            MobileDiagLine w = Line(429, "TooManyRequests", "Slow down");
            w.WaitUntilUtc = Now.AddSeconds(30);
            s = MobileDiag.Plain(w);
            T.Check(s.Contains("asked to wait") && s.Contains("Reads again at "), "plain: 429 says the wait and the time");
            s = MobileDiag.Plain(Line(400, "BadRequest", "Resource not found for the segment 'x'."));
            T.Check(s.Contains("refused this request") && s.Contains("HTTP 400") && s.Contains("/users/{id}/mobileAppIntentAndStates") && s.Contains("BadRequest"), "plain: 400 says the endpoint was refused, and names it");
            s = MobileDiag.Plain(Line(404, "NotFound", "nope"));
            T.Check(s.Contains("did not find") && s.Contains("HTTP 404"), "plain: 404 says not found");
            s = MobileDiag.Plain(Line(401, null, null));
            T.Check(s.Contains("did not accept the sign-in"), "plain: 401");
            s = MobileDiag.Plain(Line(500, null, null));
            T.Check(s.Contains("failed (HTTP 500)") && !s.Contains("Graph said"), "plain: another status, no words");
            s = MobileDiag.Plain(Line(0, null, null));
            T.Check(s.Contains("no answer"), "plain: no answer");
            s = MobileDiag.Plain(Line(200, null, null));
            T.Check(s.Contains("read, HTTP 200"), "plain: a read that worked");
            List<MobileDiagLine> two = new List<MobileDiagLine>();
            two.Add(Line(200, null, null));
            two.Add(Line(403, "Forbidden", "x"));
            T.Eq(1, MobileDiag.PlainFailed(two).Count, "plain: only the reads that failed are listed for the page");
        }

        static void CopyText()
        {
            List<MobileDiagLine> l = new List<MobileDiagLine>();
            l.Add(Line(403, "Forbidden", "Access denied for anna.hansen@contoso.com on " + Guid1));
            l.Add(MobileDiag.Make("Compliance", "GET", "/deviceManagement/managedDevices/" + Guid1 + "/deviceCompliancePolicyStates", 200, null, null, null, ""));
            string t = MobileDiag.Copy(l);
            T.Check(t.StartsWith("TrackVice Mobile diagnostics", StringComparison.Ordinal), "copy: a title line");
            T.Check(t.Contains("Apps | GET /users/{id}/mobileAppIntentAndStates | HTTP 403 | Forbidden | Access denied for {user} on {id}"), "copy: one line per read, ids replaced");
            T.Check(t.Contains("Compliance | GET /deviceManagement/managedDevices/{id}/deviceCompliancePolicyStates | HTTP 200"), "copy: a read that worked is there too");
            T.Check(!t.Contains(Guid1) && !t.Contains("anna") && !t.Contains("contoso.com"), "copy: no id, no user");
            T.Check(t.Contains("needs DeviceManagementConfiguration.Read.All"), "copy: a 403 names what it needs");
            T.Check(MobileDiag.Copy(null).Contains("Nothing was read yet"), "copy: nothing read");
        }

        static V310FakeGraph Graph(Func<string, Dictionary<string, object>> over)
        {
            V310FakeGraph g = new V310FakeGraph();
            g.OnGet = delegate (string url)
            {
                Dictionary<string, object> o = over(url);
                if (o != null) return o;
                if (url.EndsWith("/deviceCompliancePolicyStates", StringComparison.Ordinal)) return V310FakeGraph.Json("compliance-states.json");
                if (url.EndsWith("/deviceConfigurationStates", StringComparison.Ordinal)) return V310FakeGraph.Json("config-states.json");
                if (url.EndsWith("/mobileAppIntentAndStates", StringComparison.Ordinal)) return V310FakeGraph.Json("app-intent-states.json");
                if (url.EndsWith("/settingStates", StringComparison.Ordinal)) return V310FakeGraph.Json("compliance-settings.json");
                throw V310FakeGraph.Status(404, "Not found");
            };
            g.OnPost = delegate (string url, string body)
            {
                if (url.EndsWith("/getConfigurationPoliciesReportForDevice", StringComparison.Ordinal)) return V310FakeGraph.Json("report-config.json");
                throw V310FakeGraph.Status(404, "Not found");
            };
            return g;
        }

        static MobileDevice Phone()
        {
            MobileDevice d = new MobileDevice();
            d.Id = Guid1;
            d.Name = "CON-IPH-0142";
            d.UserId = "00000000-0000-0000-0000-0000000000b1";
            d.UserName = "Anna Hansen";
            d.Upn = "anna.hansen@contoso.com";
            return d;
        }

        static void PerPart()
        {
            GraphMobileSource s = new GraphMobileSource(Graph(delegate (string url) { return null; }));
            s.Clock = delegate { return Now; };
            MobileDetail d = s.ReadDetail(Phone());
            List<string> parts = new List<string>();
            foreach (MobileDiagLine l in d.Diag) parts.Add(l.Part);
            T.Check(parts.Contains("Compliance") && parts.Contains("Configuration profiles") && parts.Contains("Profiles report") && parts.Contains("Apps") && parts.Contains("Settings"), "parts: every part read is in the diagnostics: " + string.Join(",", parts.ToArray()));
            foreach (MobileDiagLine l in d.Diag)
                T.Check(!l.Path.Contains(Guid1) && !l.Path.Contains("?") && l.Path.StartsWith("/", StringComparison.Ordinal), "parts: the path has no id and no query: " + l.Path);
            string copy = MobileDiag.Copy(d.Diag);
            T.Check(!copy.Contains(Guid1) && !copy.Contains("Anna") && !copy.Contains("anna.hansen") && !copy.Contains("CON-IPH"), "parts: the clipboard text has no phone, user or id");

            // A 403 on the app list and a 400 on the profiles: the lines carry status, code and message.
            V310FakeGraph g2 = Graph(delegate (string url)
            {
                if (url.EndsWith("/mobileAppIntentAndStates", StringComparison.Ordinal)) throw V310FakeGraph.Status(403, "Forbidden for anna.hansen@contoso.com");
                if (url.EndsWith("/deviceConfigurationStates", StringComparison.Ordinal)) throw V310FakeGraph.Status(400, "Resource not found for the segment 'deviceConfigurationStates'.");
                return null;
            });
            g2.OnPost = delegate (string url, string body) { throw V310FakeGraph.Status(404, "Not found"); };
            s = new GraphMobileSource(g2);
            s.Clock = delegate { return Now; };
            d = s.ReadDetail(Phone());
            MobileDiagLine apps = d.Diag.Find(delegate (MobileDiagLine l) { return l.Part == "Apps"; });
            MobileDiagLine prof = d.Diag.Find(delegate (MobileDiagLine l) { return l.Part == "Configuration profiles"; });
            T.Check(apps != null && apps.Status == 403 && apps.Message.Contains("{user}") && !apps.Message.Contains("anna"), "parts: a 403 is recorded and its message cleaned");
            T.Check(prof != null && prof.Status == 400 && prof.Message.Contains("deviceConfigurationStates"), "parts: a 400 is recorded with Graph's words");
            T.Check(d.Problems.Exists(delegate (string p) { return p.StartsWith("Configuration profiles not read", StringComparison.Ordinal) && p.Contains("HTTP 400") && p.Contains("under the lists"); }), "parts: the 400 line points to the diagnostics");
        }

        static void CodeFromClient()
        {
            GraphClient gc = GraphClient.ForTest(delegate (string url, string token, out int status, out string retry) { status = 403; retry = null; return V310FakeGraph.Json("error-403.json"); });
            try { gc.Get("https://graph.microsoft.com/beta/deviceManagement/managedDevices"); T.Check(false, "client: a 403 throws"); }
            catch (GraphException ex) { T.Eq("Forbidden", ex.Code, "client: the Graph error code is kept on the exception"); }
            gc = GraphClient.ForTest(delegate (string url, string token, out int status, out string retry)
            {
                status = 400; retry = null;
                return (Dictionary<string, object>)ImeJson.Parse("{\"error\":{\"code\":\"BadRequest\",\"message\":\"Resource not found for the segment 'x'.\"}}");
            });
            try { gc.Get("https://graph.microsoft.com/beta/deviceManagement/managedDevices"); T.Check(false, "client: a 400 throws"); }
            catch (GraphException ex) { T.Check(ex.Code == "BadRequest" && ex.Status == 400, "client: a 400 keeps its code"); }
        }

        static void ViewAndModel()
        {
            MobileViewModel m = new MobileViewModel(new MobileVerdicts());
            m.NowUtc = Now;
            MobileList l = new MobileList();
            MobileDevice p = Phone();
            p.Platform = MobilePlatform.IOS;
            p.Compliance = "compliant";
            p.LastSyncUtc = Now.AddHours(-1);
            l.Devices.Add(p);
            m.SetList(l, Now);
            T.Eq("", m.CopyDiagnostics(Guid1), "view: nothing to copy before the phone was read");
            T.Check(m.Detail(Guid1).DiagText.Length == 0, "view: no diagnostics text before the read");
            GraphMobileSource s = new GraphMobileSource(Graph(delegate (string url)
            {
                if (url.EndsWith("/mobileAppIntentAndStates", StringComparison.Ordinal)) throw V310FakeGraph.Status(403, "Forbidden");
                return null;
            }));
            s.Clock = delegate { return Now; };
            m.SetDetail(Guid1, s.ReadDetail(p));
            MobileDetailView v = m.Detail(Guid1);
            T.Check(v.Diagnostics.Count >= 1 && v.Diagnostics[0].Contains("HTTP 403"), "view: the failed read is in plain words under the lists");
            T.Check(v.DiagText.StartsWith("TrackVice Mobile diagnostics", StringComparison.Ordinal) && v.DiagText.Contains("HTTP 200"), "view: the text to copy has every read");
            string c = m.CopyDiagnostics(Guid1);
            T.Check(c == v.DiagText && !c.Contains("CON-IPH") && !c.Contains("Anna"), "view: Copy diagnostics gives that text, no phone, no user");
            T.Eq(MobileViewModel.NotReadText, v.Sections[0].Empty, "view: the apps section still says not read");
        }
    }
}
