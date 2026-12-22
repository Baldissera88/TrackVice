namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.Text;

    // 3.1.2: what is asked about one phone and what is made of the answers. Made-up answers (Contoso) in the known shapes.
    public static class V312MobReadTests
    {
        static readonly DateTime Now = new DateTime(2026, 12, 21, 14, 0, 0, DateTimeKind.Utc);
        const string Id = "00000000-0000-0000-0000-000000000a01", User = "00000000-0000-0000-0000-0000000000b1";
        const string Report = "/getConfigurationPoliciesReportForDevice", Apps = "/mobileAppIntentAndStates";

        public static void Run()
        {
            ReportBody();
            ReportPaging();
            ReportFailed();
            ReportNumbers();
            ReportDuplicates();
            ReportPacked();
            ReportAlone();
            NoAppEntry();
            NoUser();
            ConnectionGone();
            EnrolmentProfile();
            EnrolmentTypes();
            SettingsOrder();
        }

        static Dictionary<string, object> Json(string s)
        {
            return (Dictionary<string, object>)ImeJson.Parse(s);
        }

        static Dictionary<string, object> None()
        {
            return SetupJson.Obj("value", new List<object>());
        }

        static Dictionary<string, object> AppList(string deviceId)
        {
            return Json("{\"managedDeviceIdentifier\":\"" + deviceId + "\",\"mobileAppList\":[{\"applicationId\":\"a1\",\"displayName\":\"Contoso Mail\",\"mobileAppIntent\":\"requiredInstall\",\"installState\":\"installed\"}]}");
        }

        // A phone with nothing wrong; report answers the profiles report.
        static V310FakeGraph Graph(Func<string, Dictionary<string, object>> report)
        {
            V310FakeGraph g = new V310FakeGraph();
            g.OnGet = delegate (string url)
            {
                if (url.Contains(Apps + "/")) return AppList(url.Substring(url.LastIndexOf('/') + 1));
                return None();
            };
            g.OnPost = delegate (string url, string body) { return report(body); };
            return g;
        }

        static GraphMobileSource Source(IGraph g)
        {
            GraphMobileSource s = new GraphMobileSource(g);
            s.Clock = delegate { return Now; };
            return s;
        }

        static MobileDevice Phone(string user)
        {
            MobileDevice d = new MobileDevice();
            d.Id = Id; d.Name = "CON-IPH-0142"; d.UserId = user; d.Platform = MobilePlatform.IOS; d.Compliance = "compliant";
            d.EnrolledUtc = Now.AddDays(-90); d.LastSyncUtc = Now.AddHours(-1);
            return d;
        }

        // A table with the rows "id|name|status".
        static Dictionary<string, object> Table(long total, params string[] rows)
        {
            List<object> v = new List<object>();
            foreach (string r in rows)
            {
                string[] p = r.Split('|');
                long n;
                v.Add(SetupJson.List(p[0], p[1], long.TryParse(p[2], out n) ? (object)n : p[2], "2026-12-21T09:00:00Z"));
            }
            Dictionary<string, object> d = SetupJson.Obj("Schema", SetupJson.List(SetupJson.Obj("Column", "PolicyId"), SetupJson.Obj("Column", "PolicyName"), SetupJson.Obj("Column", "PolicyStatus"), SetupJson.Obj("Column", "PspdpuLastModifiedTimeUtc")), "Values", v);
            if (total >= 0) d["TotalRowCount"] = total;
            return d;
        }

        static MobileVerdict Judge(MobileDetail d)
        {
            return MobileJudge.Judge(d.Device, d, Now);
        }

        static int Count(List<string> l, string part)
        {
            return l.FindAll(delegate (string u) { return u.Contains(part); }).Count;
        }

        static void ReportBody()
        {
            Dictionary<string, object> b = Json(MobileReports.ConfigReportBody(Id, 50, 100));
            T.Eq("((PolicyBaseTypeName eq 'Microsoft.Management.Services.Api.DeviceConfiguration') or (PolicyBaseTypeName eq 'DeviceManagementConfigurationPolicy') or (PolicyBaseTypeName eq 'DeviceConfigurationAdmxPolicy') or (PolicyBaseTypeName eq 'Microsoft.Management.Services.Api.DeviceManagementIntent')) and (IntuneDeviceId eq '" + Id + "')", (string)b["filter"], "report: the filter");
            T.Eq("[\"PolicyId\",\"PolicyName\",\"PolicyStatus\",\"PspdpuLastModifiedTimeUtc\"]", SetupJson.Write(b["select"]), "report: the columns");
            T.Check((long)b["top"] == 50 && (long)b["skip"] == 100 && b.Count == 4, "report: top and skip, and nothing else (no orderBy)");
            T.Check(MobileReports.ConfigReportBody("a'b", 1, 0).Contains("a''b"), "report: a quote is doubled");
        }

        static void ReportPaging()
        {
            List<string> skips = new List<string>();
            // 120 profiles, and an answer that does not say how many there are.
            foreach (long total in new long[] { 120, -1 })
            {
                skips.Clear();
                V310FakeGraph g = Graph(delegate (string body)
                {
                    int skip = (int)(long)Json(body)["skip"];
                    skips.Add(skip.ToString());
                    List<string> rows = new List<string>();
                    for (int i = skip; i < Math.Min(120, skip + 50); i++) rows.Add("p" + i + "|Contoso " + i + "|2");
                    return Table(total, rows.ToArray());
                });
                MobileDetail d = Source(g).ReadDetail(Phone(User));
                T.Check(d.Profiles.Count == 120 && d.Problems.Count == 0, "pages: every profile is read, total " + total);
                T.Eq("0,50,100", string.Join(",", skips.ToArray()), "pages: three pages, total " + total);
            }
            // The second page fails: the first is kept, and the phone is not called fine.
            V310FakeGraph f = Graph(delegate (string body)
            {
                if ((long)Json(body)["skip"] > 0) throw V310FakeGraph.Status(500, "Broken.");
                List<string> rows = new List<string>();
                for (int i = 0; i < 50; i++) rows.Add("p" + i + "|Contoso " + i + "|2");
                return Table(120, rows.ToArray());
            });
            MobileDetail part = Source(f).ReadDetail(Phone(User));
            T.Check(part.Profiles.Count == 50 && part.Problems.Count == 1 && Judge(part).Mark == MobileMark.Partial, "pages: a later page that fails keeps the first and says so");
            // An answer that never ends is cut.
            V310FakeGraph e = Graph(delegate (string body) { return Table(1000000, "p|Contoso|2"); });
            part = Source(e).ReadDetail(Phone(User));
            T.Check(Count(e.Posts, Report) == GraphMobileSource.ReportPages && part.Problems.Count == 1, "pages: at most " + GraphMobileSource.ReportPages);
        }

        static void ReportFailed()
        {
            foreach (int status in new int[] { 400, 403, 500 })
            {
                V310FakeGraph g = Graph(delegate (string body) { throw V310FakeGraph.Status(status, "No."); });
                MobileDetail d = Source(g).ReadDetail(Phone(User));
                T.Check(d.Problems.Count == 1 && d.Problems[0].StartsWith("Settings catalog profiles not read", StringComparison.Ordinal), "failed report " + status + ": one line although the profile states were read");
                MobileVerdict v = Judge(d);
                T.Check(v.Partial && v.Mark == MobileMark.Partial && v.Reason != "Everything is fine.", "failed report " + status + ": the phone is partly read");
                // 3.1.4: the report goes in a batch of its own. A refusal for want of a permission is final; any other failure
                // is tried alone once, as before 3.1.4.
                T.Eq(status == 403 ? 1 : 2, Count(g.Posts, Report), "failed report " + status + ": sent in its batch" + (status == 403 ? " only" : ", then once alone"));
                T.Eq(1, g.InnerPosts, "failed report " + status + ": once inside a batch of its own");
            }
            // Graph asked to wait: the report is not sent again.
            V310FakeGraph w = Graph(delegate (string body) { throw V310FakeGraph.Wait(Now.AddSeconds(30), 30); });
            MobileDetail x = Source(w).ReadDetail(Phone(User));
            T.Check(Count(w.Posts, Report) == 1 && x.WaitUntilUtc.HasValue && x.Problems.Count == 1, "failed report 429: nothing more is sent");
        }

        static void ReportNumbers()
        {
            string[] want = { "0 Pending", "1 NotApplicable", "2 Ok", "3 Ok", "4 Error", "5 Error", "6 Conflict", "7 NotApplicable", "8 Unknown", "-1 Unknown", "Succeeded Ok", "Error Error", "brandNew Unknown", " Unknown" };
            foreach (string w in want)
            {
                string[] p = w.Split(' ');
                long n;
                object raw = long.TryParse(p[0], out n) ? (object)n : p[0];
                T.Eq(p[1], MobileReports.PolicyState(raw, MobilePolicyKind.Profile).ToString(), "status '" + p[0] + "' as Intune writes it");
                T.Eq(p[1], MobileReports.PolicyState(p[0], MobilePolicyKind.Profile).ToString(), "status '" + p[0] + "' as text");
            }
            T.Eq(MobilePolicyState.Unknown, MobileReports.PolicyState(null, MobilePolicyKind.Profile), "no status is Unknown");
            T.Eq(MobilePolicyState.NotCompliant, MobileReports.PolicyState(4L, MobilePolicyKind.Compliance), "4 of a compliance policy is not compliant");
            MobileDetail d = Source(Graph(delegate (string body) { return Table(3, "p1|Contoso baseline|5", "p2|Contoso kiosk|6", "p3|Contoso Wi-Fi|2"); })).ReadDetail(Phone(User));
            MobileVerdict v = Judge(d);
            T.Check(v.Group == MobileGroup.Attention && v.Reason.StartsWith("Contoso baseline has an error.", StringComparison.Ordinal), "a profile with status 5 needs attention: " + v.Reason);
            d = Source(Graph(delegate (string body) { return Table(1, "p1|Contoso baseline|42"); })).ReadDetail(Phone(User));
            v = Judge(d);
            T.Check(v.Group == MobileGroup.Healthy && v.Mark == MobileMark.Partial, "a status that is not known is not called fine");
        }

        static void ReportDuplicates()
        {
            foreach (string rows in new string[] { "2,5", "5,2", "1,2,5,0" })
            {
                List<string> l = new List<string>();
                foreach (string n in rows.Split(',')) l.Add("p1|Contoso baseline|" + n);
                MobileDetail d = Source(Graph(delegate (string body) { return Table(-1, l.ToArray()); })).ReadDetail(Phone(User));
                T.Check(d.Profiles.Count == 1 && d.Profiles[0].State == MobilePolicyState.Error, "twice: the worst state of one profile counts, rows " + rows);
            }
            // The states say it is fine, the report has an error.
            V310FakeGraph g = Graph(delegate (string body) { return Table(-1, "P1|Contoso baseline|5"); });
            Func<string, Dictionary<string, object>> inner = g.OnGet;
            g.OnGet = delegate (string url)
            {
                if (url.EndsWith("/deviceConfigurationStates", StringComparison.Ordinal)) return Json("{\"value\":[{\"id\":\"p1\",\"displayName\":\"Contoso baseline\",\"state\":\"compliant\"}]}");
                return inner(url);
            };
            MobileDetail both = Source(g).ReadDetail(Phone(User));
            T.Check(both.Profiles.Count == 1 && both.Profiles[0].State == MobilePolicyState.Error, "twice: and across the two reads");
        }

        static string Pack(Dictionary<string, object> d)
        {
            return Convert.ToBase64String(Encoding.UTF8.GetBytes(SetupJson.Write(d)));
        }

        static void ReportPacked()
        {
            Dictionary<string, object> table = Table(1, "p1|Contoso baseline|5");
            // The body of the batch answer as base64, as JSON text, and as an object that holds the base64.
            foreach (object body in new object[] { Pack(table), SetupJson.Write(table), SetupJson.Obj("value", Pack(table)) })
            {
                List<BatchAnswer> l = GraphBatch.ParseAnswer(SetupJson.Obj("responses", SetupJson.List(SetupJson.Obj("id", "report", "status", 200L, "body", body))), Now);
                bool ok;
                int rows;
                long total;
                List<MobilePolicy> p = MobileReports.ParseConfigReport(l[0].Json, out ok, out rows, out total);
                T.Check(ok && rows == 1 && total == 1 && p[0].State == MobilePolicyState.Error, "packed: the table is found");
            }
            T.Check(GraphBatch.Unpack("not base64!") == null && GraphBatch.Unpack("aGVsbG8=") == null && GraphBatch.Unpack("") == null && GraphBatch.Unpack("{\"a\":") == null, "packed: anything else is nothing");
        }

        // 3.1.4: the report goes alone, after the batch (it was in the batch, and sent alone only when the batch gave no table).
        static void ReportAlone()
        {
            int n = 0;
            V310FakeGraph g = Graph(delegate (string body) { n++; return Table(1, "p1|Contoso baseline|2"); });
            MobileDetail d = Source(g).ReadDetail(Phone(User));
            T.Check(d.Profiles.Count == 1 && d.Problems.Count == 0 && g.Batches == 2 && n == 1 && g.InnerPosts == 1, "alone: the report is sent once, in a batch of its own, after the batch of the phone");
            T.Eq(1, Count(g.Gets, "/deviceConfigurationStates"), "alone: the other parts are asked for once");
            MobileDiagLine line = d.Diag.Find(delegate (MobileDiagLine x) { return x.Part == GraphMobileSource.ReportPart; });
            T.Check(line != null && line.Batch == 1 && MobileDiag.Copy(d.Diag).Contains("in a batch of 1"), "alone: the diagnostics say it went in a batch of one");
            // An answer without a table is asked for once more, alone, and said once.
            n = 0;
            g = Graph(delegate (string body) { n++; return SetupJson.Obj("odd", "x"); });
            d = Source(g).ReadDetail(Phone(User));
            T.Check(n == 2 && d.Problems.Count == 1 && MobileDiag.Copy(d.Diag).Contains("Answer not understood."), "alone: an answer that is not a table is asked for alone once and no more, and the diagnostics say what came");
            // A refusal shows under the lists and in Copy diagnostics.
            g = Graph(delegate (string body) { throw V310FakeGraph.Status(400, "Not this way."); });
            d = Source(g).ReadDetail(Phone(User));
            MobileViewModel m = new MobileViewModel(null);
            MobileList l = new MobileList();
            l.ReadUtc = Now;
            l.Devices.Add(d.Device);
            m.SetList(l, Now);
            m.SetDetail(Id, d);
            T.Check(d.Problems.Count == 1 && m.Detail(Id).Diagnostics.Count == 1, "alone: a report that was refused has one line under the lists");
            T.Check(m.CopyDiagnostics(Id).Contains("HTTP 400"), "alone: and Copy diagnostics has it");
        }

        static void NoAppEntry()
        {
            foreach (string list in new string[] { "{\"value\":[]}", "{\"value\":[{\"managedDeviceIdentifier\":\"other\",\"mobileAppList\":[{\"displayName\":\"Contoso Mail\",\"installState\":\"failed\"}]}]}" })
            {
                V310FakeGraph g = Graph(delegate (string body) { return Table(0); });
                g.OnGet = delegate (string url)
                {
                    if (url.Contains(Apps + "/")) throw V310FakeGraph.Status(404, "gone");
                    if (url.EndsWith(Apps, StringComparison.Ordinal)) return Json(list);
                    return None();
                };
                MobileDetail d = Source(g).ReadDetail(Phone(User));
                T.Check(d.Apps.Count == 0 && d.Problems.Count == 1 && d.Problems[0] == "App status not read: Intune has no app list for this phone yet.", "no entry: it is not 'no required apps'");
                T.Eq(MobileMark.Partial, Judge(d).Mark, "no entry: the phone is not fine");
            }
        }

        static void NoUser()
        {
            V310FakeGraph g = Graph(delegate (string body) { return Table(0); });
            MobileDetail d = Source(g).ReadDetail(Phone(""));
            T.Eq(1, Count(g.Gets, "/users/00000000-0000-0000-0000-000000000000/mobileAppIntentAndStates/" + Id), "no user: the apps are asked for with the empty user id");
            T.Check(d.Apps.Count == 1 && d.Problems.Count == 0 && Judge(d).Mark == MobileMark.Fine, "no user: everything read is fine");
            g.OnGet = delegate (string url) { if (url.Contains(Apps)) throw V310FakeGraph.Status(404, "gone"); return None(); };
            d = Source(g).ReadDetail(Phone(""));
            T.Check(d.Problems.Count == 1 && !g.Gets.Exists(delegate (string u) { return u.EndsWith(Apps, StringComparison.Ordinal); }), "no user: there is no list to fall back on");
        }

        sealed class Down : IGraph
        {
            public int Calls, After;
            public Dictionary<string, object> Get(string url) { return Post(url, null); }
            public Dictionary<string, object> Post(string url, string body)
            {
                Calls++;
                if (Calls > After) throw new GraphException("Could not reach graph.microsoft.com: the operation has timed out.");
                throw new GraphException("The batch is not allowed.", 400);
            }
        }

        static void ConnectionGone()
        {
            Down g = new Down();
            MobileDetail d = Source(g).ReadDetail(Phone(User));
            T.Eq(1, g.Calls, "gone: one request, then nothing more for this phone");
            T.Check(d.Problems.Count == 3 && d.Problems.TrueForAll(delegate (string p) { return p.Contains("Could not reach"); }), "gone: every part says so");
            // The batch was refused, and the connection goes while the parts are sent alone.
            g = new Down();
            g.After = 1;
            Source(g).ReadDetail(Phone(User));
            T.Eq(2, g.Calls, "gone: the first part that finds no connection is the last");
        }

        static void EnrolmentProfile()
        {
            V310FakeGraph g = Graph(delegate (string body) { return Table(0); });
            Func<string, Dictionary<string, object>> inner = g.OnGet;
            g.OnGet = delegate (string url) { return url.EndsWith("/" + Id + "?$select=id,enrollmentProfileName", StringComparison.Ordinal) ? SetupJson.Obj("enrollmentProfileName", "Contoso kiosk") : inner(url); };
            MobileDevice p = Phone(User);
            MobileDetail d = Source(g).ReadDetail(p);
            T.Check(d.EnrollmentProfile == "Contoso kiosk" && g.Batches == 2 && g.Posts.Count == 3 && g.InnerPosts == 1, "profile name: read in the batch of the phone (the second batch is the report's own)");
            p.Profile = "Contoso iPhone ADE";
            int before = g.Gets.Count;
            Source(g).ReadDetail(p);
            T.Eq(3, g.Gets.Count - before, "profile name: not asked for when the list had it");
            p.Profile = "";
            g.OnGet = delegate (string url) { if (url.Contains("enrollmentProfileName")) throw V310FakeGraph.Status(400, "No such property."); return inner(url); };
            d = Source(g).ReadDetail(p);
            T.Check(d.Problems.Count == 0 && Judge(d).Mark == MobileMark.Fine, "profile name: a phone without it is still fully read");
        }

        static void EnrolmentTypes()
        {
            T.Eq(MobileMode.AppleAde, MobileModes.Of(MobilePlatform.IOS, "appleACMEBulkWithUser", "mdm", MobileOwner.Company), "type: ADE with ACME");
            T.Eq(MobileMode.AppleAde, MobileModes.Of(MobilePlatform.IPadOS, "appleACMEBulkWithoutUser", "mdm", MobileOwner.Company), "type: ADE with ACME, no user");
            T.Eq(MobileMode.AppleUserEnrollment, MobileModes.Of(MobilePlatform.IOS, "appleAccountDrivenUserEnrollment", "mdm", MobileOwner.Personal), "type: account driven user enrolment");
            T.Eq(MobileMode.AndroidAosp, MobileModes.Of(MobilePlatform.Android, "androidAOSPUserlessDeviceEnrollment", "mdm", MobileOwner.Company), "type: AOSP");
            T.Check(MobilePageText.ModeShort(MobileMode.AndroidAosp).Length > 0 && MobilePageText.ModeLong(MobileMode.AndroidAosp).Length > 0, "type: AOSP has words");
        }

        static void SettingsOrder()
        {
            V310FakeGraph g = Graph(delegate (string body) { return Table(1, "r1|Contoso catalog|5"); });
            g.OnGet = delegate (string url)
            {
                if (url.EndsWith("/deviceCompliancePolicyStates", StringComparison.Ordinal))
                    return Json("{\"value\":[{\"id\":\"c1\",\"displayName\":\"C1\",\"state\":\"unknown\"},{\"id\":\"c2\",\"displayName\":\"C2\",\"state\":\"unknown\"},{\"id\":\"c3\",\"displayName\":\"C3\",\"state\":\"nonCompliant\"},{\"id\":\"c4\",\"displayName\":\"C4\",\"state\":\"nonCompliant\"}]}");
                if (url.EndsWith("/deviceConfigurationStates", StringComparison.Ordinal)) return Json("{\"value\":[{\"id\":\"p1\",\"displayName\":\"P1\",\"state\":\"unknown\"},{\"id\":\"p2\",\"displayName\":\"P2\",\"state\":\"error\"}]}");
                if (url.Contains(Apps)) return AppList(Id);
                return None();
            };
            Source(g).ReadDetail(Phone(User));
            List<string> asked = new List<string>();
            foreach (string u in g.Gets) if (u.EndsWith("/settingStates", StringComparison.Ordinal)) { string[] p = u.Split('/'); asked.Add(p[p.Length - 2]); }
            T.Eq("p2,c3,c4", string.Join(",", asked.ToArray()), "settings: a profile in error and policies not compliant come before pending ones, and none for a profile only the report has");
        }
    }
}
