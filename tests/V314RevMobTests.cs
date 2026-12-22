namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;

    // 3.1.4: the Mobile reader where it meets Microsoft Graph's waits, a customer that is left, and the phones at the edges
    // of the 30-day rule.
    public static class V314RevMobTests
    {
        public static void Run()
        {
            ReportWaitHoldsOnlyTheReport();
            ReportFallsBackAloneOnce();
            CutWaitIsNotSleptFor();
            LeftCustomerSendsNothingMore();
            ClearedReaderTakesNothingUp();
            CheckInEdges();
            ChipsAreTheGroups();
            ExplainIsOneLine();
            NoneIsNotSaidOfWhatWasNotRead();
        }

        // A phone whose profiles are all Settings catalog profiles: while their report was being read, waited or had failed,
        // the section said "No configuration profiles are assigned."
        static void NoneIsNotSaidOfWhatWasNotRead()
        {
            MobileDevice d = V314MobData.Phone("a01", "CON-IPH-0142");
            foreach (MobilePartState st in new MobilePartState[] { MobilePartState.Reading, MobilePartState.Waiting, MobilePartState.Failed, MobilePartState.Read })
            {
                MobileViewModel m = V314MobData.Model(Now, d);
                MobileDetail det = new MobileDetail();
                det.Device = d;
                det.ReadUtc = Now;
                foreach (MobilePart p in new MobilePart[] { det.Parts.Profiles, det.Parts.Compliance, det.Parts.Apps }) { p.State = MobilePartState.Read; p.ReadUtc = Now; }
                det.Parts.Catalog.State = st;
                if (st == MobilePartState.Read) det.Parts.Catalog.ReadUtc = Now;
                if (st == MobilePartState.Waiting) det.Parts.Catalog.WaitUntilUtc = Now.AddMinutes(1);
                if (st == MobilePartState.Waiting || st == MobilePartState.Failed) det.Problems.Add("Settings catalog profiles not read: Intune did not answer.");
                m.SetDetail(d.Id, det);
                MobileSection s = V314MobData.Section(m.Detail(d.Id), "profiles");
                if (st == MobilePartState.Read)
                {
                    T.Eq("No configuration profiles are assigned.", s.Empty, "none: said when both reads of the profiles are there");
                    continue;
                }
                T.Check(s.Items.Count == 0 && !s.Empty.Contains("assigned") && s.Status.Length > 0, "none: not said while the report is " + st + ": '" + s.Empty + "' / " + s.Status);
                T.Check(!m.CopyDetails(d.Id).Contains("No configuration profiles are assigned"), "none: nor in Copy details while it is " + st);
                if (st == MobilePartState.Failed) T.Eq(MobileViewModel.NoneReadText, s.Empty, "none: a report that failed leaves \"None in what was read.\"");
                MobileRow row = m.RowOf(d.Id);
                T.Check(row.Verdict.Mark != MobileMark.Fine, "none: and the phone has no green mark meanwhile: " + row.Verdict.Mark);
            }
        }

        // The line under the chips took three lines of the page. It is one short line now; the whole account is its tooltip.
        static void ExplainIsOneLine()
        {
            MobileViewModel none = V314MobData.Model(Now);
            T.Check(none.ExplainShort() == "" && none.ExplainTip() == "", "explain: nothing for no phones");
            MobileViewModel m = V314MobData.Model(Now, Dev("compliant", 1, 100), Dev("noncompliant", 2, 100));
            string line = m.ExplainShort();
            T.Check(line == MobileViewModel.ExplainShortText && line.Length <= 130 && line.Length * 3 < m.ExplainLine().Length, "explain: one short line: " + line.Length + " of " + m.ExplainLine().Length + " characters");
            T.Check(line.Contains(MobileJudge.SilentDays.ToString()), "explain: it keeps the rule a group header cannot show, with its number");
            string tip = m.ExplainTip();
            T.Check(tip.Replace("\n", " ") == m.ExplainLine() && tip.Split('\n').Length >= 3, "explain: the tooltip is the whole account, a sentence a line");
            // Many phones not compliant from the list alone: the line is what to look at in Intune.
            List<MobileDevice> many = new List<MobileDevice>();
            for (int i = 0; i < 30; i++)
            {
                MobileDevice d = Dev("noncompliant", 1, 100);
                d.Id = "00000000-0000-0000-0000-0000000001" + i.ToString("00");
                many.Add(d);
            }
            m = V314MobData.Model(Now, many.ToArray());
            T.Check(m.ExplainShort().StartsWith("Many not compliant at once?", StringComparison.Ordinal) && m.ExplainTip().Contains("Mark devices with no compliance policy assigned as"), "explain: the hint takes the line when it applies, and the tooltip has it too");
        }

        static readonly DateTime Now = V314MobData.Start;

        // A sign-in as the page has it: a GraphClient with its gate, and a made-up Microsoft Graph behind it. The profiles
        // report is told to wait; everything else answers.
        sealed class Tenant
        {
            public readonly GraphClient Client;
            public readonly GraphMobileSource Source;
            public readonly MobileReader Reader;
            public DateTime Clock = Now;
            public int ReportWait = 60;
            public bool ReportWaits = true;
            // The calls that went out: "batch:compliance,profiles,apps", "batch:report", "alone:<url>".
            public readonly List<string> Sent = new List<string>();

            public Tenant()
            {
                Client = GraphClient.ForTest(Get, Post);
                Client.Scopes = GraphClient.Scope + " " + GraphClient.MobileAppsScope + " " + GraphClient.MobileConfigScope;
                Client.Gate.Clock = delegate { return Clock; };
                Client.Gate.MinGap = TimeSpan.Zero;
                Client.Gate.Sleep = delegate (TimeSpan t) { Clock = Clock.Add(t); };
                Source = new GraphMobileSource(Client);
                Source.Clock = delegate { return Clock; };
                Reader = new MobileReader(Source);
                Reader.Manual = true;
                Reader.Clock = delegate { return Clock; };
            }

            Dictionary<string, object> Get(string url, string token, out int status, out string retry)
            {
                status = 200;
                retry = null;
                Sent.Add("alone:" + url);
                return SetupJson.Obj("value", new List<object>());
            }

            Dictionary<string, object> Post(string url, string token, string body, out int status, out string retry)
            {
                status = 200;
                retry = null;
                if (!url.EndsWith("$batch", StringComparison.Ordinal))
                {
                    Sent.Add("alone:" + url);
                    if (ReportWaits) { status = 429; retry = ReportWait.ToString(); return SetupJson.Obj("error", SetupJson.Obj("code", "TooManyRequests", "message", "Slow down.")); }
                    return V314MobData.Table(1, "p9|Contoso catalog baseline|2");
                }
                Dictionary<string, object> req = (Dictionary<string, object>)ImeJson.Parse(body);
                List<object> answers = new List<object>();
                List<string> ids = new List<string>();
                foreach (object o in (List<object>)req["requests"])
                {
                    Dictionary<string, object> r = (Dictionary<string, object>)o;
                    string id = (string)r["id"], u = (string)r["url"];
                    ids.Add(id);
                    Dictionary<string, object> item = SetupJson.Obj("id", id);
                    if (id == "report" && ReportWaits)
                    {
                        item["status"] = 429L;
                        item["headers"] = SetupJson.Obj("Retry-After", ReportWait.ToString());
                        item["body"] = SetupJson.Obj("error", SetupJson.Obj("code", "TooManyRequests", "message", "Slow down."));
                    }
                    else
                    {
                        item["status"] = 200L;
                        item["body"] = id == "report" ? V314MobData.Table(1, "p9|Contoso catalog baseline|2")
                            : u.Contains(V314MobData.Apps) ? (Dictionary<string, object>)ImeJson.Parse("{\"managedDeviceIdentifier\":\"" + u.Substring(u.LastIndexOf('/') + 1) + "\",\"mobileAppList\":[{\"applicationId\":\"a1\",\"displayName\":\"Contoso Mail\",\"mobileAppIntent\":\"requiredInstall\",\"installState\":\"installed\"}]}")
                            : (Dictionary<string, object>)ImeJson.Parse("{\"value\":[{\"id\":\"c1\",\"displayName\":\"Contoso policy\",\"state\":\"compliant\"}]}");
                    }
                    answers.Add(item);
                }
                Sent.Add("batch:" + string.Join(",", ids.ToArray()));
                return SetupJson.Obj("responses", answers);
            }

            public MobileDetail Read(MobileDevice d)
            {
                MobileDetail last = null;
                Reader.Ask(d, false, delegate (MobileDetail x) { last = x; }, null);
                Reader.Drain();
                return last;
            }
        }

        // The builder left this open: a wait on the profiles report, sent plainly, made the whole sign-in wait, so the next
        // phone the person opened showed nothing until the report's wait was over.
        static void ReportWaitHoldsOnlyTheReport()
        {
            Tenant t = new Tenant();
            MobileDetail a = t.Read(V314MobData.Phone("a01", "CON-IPH-0142"));
            T.Eq("batch:compliance,profiles,apps|batch:report", string.Join("|", t.Sent.ToArray()), "report wait: the report goes out in a batch of its own");
            T.Check(a.Parts.Catalog.State == MobilePartState.Waiting && a.Parts.Catalog.WaitUntilUtc == Now.AddSeconds(60), "report wait: its part waits until the time Graph gave");
            T.Check(a.Parts.Compliance.State == MobilePartState.Read && a.Parts.Apps.State == MobilePartState.Read && a.Compliance.Count == 1, "report wait: the other parts of the phone are read");
            T.Check(!t.Client.Gate.BlockedUntilUtc.HasValue && !t.Client.Gate.Remaining().HasValue, "report wait: the sign-in is not told to wait");
            // The next phone, opened while the report waits: its three answers come at once, and its report is not sent.
            t.Sent.Clear();
            t.Clock = Now.AddSeconds(5);
            MobileDetail b = t.Read(V314MobData.Phone("a02", "CON-IPH-0383"));
            T.Eq("batch:compliance,profiles,apps", string.Join("|", t.Sent.ToArray()), "report wait: the next phone is read at once, without a report");
            T.Check(b.Parts.Compliance.State == MobilePartState.Read && b.Parts.Profiles.State == MobilePartState.Read && b.Parts.Apps.State == MobilePartState.Read && b.Apps.Count == 1, "report wait: and shows its apps, profiles and compliance");
            T.Check(b.Parts.Catalog.State == MobilePartState.Waiting && b.Parts.Catalog.WaitUntilUtc == Now.AddSeconds(60), "report wait: only its report waits, until the same time");
            T.Eq(Now.AddSeconds(60), t.Source.HeldUntil(MobileParts.CatalogKey).Value, "report wait: the endpoint of the report is held");
            T.Check(t.Source.HeldUntil(MobileParts.ComplianceKey) == null && t.Source.HeldUntil(MobileParts.AppsKey) == null, "report wait: no other endpoint is");
            // When the wait is over both phones read their report, once each.
            t.Sent.Clear();
            t.ReportWaits = false;
            t.Clock = Now.AddSeconds(61);
            t.Reader.Drain();
            T.Eq("batch:report|batch:report", string.Join("|", t.Sent.ToArray()), "report wait: after the wait each phone asks for its report once");
            T.Eq(0, t.Reader.Waiting, "report wait: and the reads end");
            T.Check(t.Reader.Kept(V314MobData.Phone("a02", "x").Id).Parts.Catalog.State == MobilePartState.Read, "report wait: the report is there");

            // The same wait on a report that is sent plainly does hold the sign-in: that is what the batch of one avoids.
            Tenant plain = new Tenant();
            GraphWaitException held = null;
            try { plain.Client.Post(GraphMobileSource.Beta + "/deviceManagement/reports/" + GraphMobileSource.ConfigReport, "{}", GraphPriority.Names); }
            catch (GraphWaitException w) { held = w; }
            T.Check(held != null && plain.Client.Gate.Remaining().HasValue, "report wait: (sent plainly, the same answer makes every reader of the sign-in wait)");
        }

        // A batch that does not carry the report: it is asked for alone, once, and from then on alone.
        static void ReportFallsBackAloneOnce()
        {
            V314MobData x = new V314MobData();
            int posts = 0;
            x.Graph.OnPost = delegate (string url, string body) { posts++; return posts == 1 ? SetupJson.Obj("odd", "x") : V314MobData.Table(1, "p9|Contoso catalog baseline|2"); };
            MobileDetail last = null;
            x.Reader.Ask(V314MobData.Phone("a01", "CON-IPH-0142"), false, delegate (MobileDetail d) { last = d; }, null);
            x.Reader.Drain();
            T.Check(posts == 2 && x.Graph.InnerPosts == 1 && last.Parts.Catalog.State == MobilePartState.Read && last.Problems.Count == 0, "fallback: an answer the batch gave in a shape that is not known is asked for alone, and read");
            int batches = x.Graph.Batches;
            x.Reader.Ask(V314MobData.Phone("a02", "CON-IPH-0383"), false, delegate (MobileDetail d) { last = d; }, null);
            x.Reader.Drain();
            T.Check(posts == 3 && x.Graph.InnerPosts == 1 && x.Graph.Batches == batches + 1, "fallback: the next phone asks for it alone at once, so no phone pays twice");
            T.Check(last.Parts.Catalog.State == MobilePartState.Read, "fallback: and reads it");
        }

        // The longest wait taken from Retry-After is five minutes. A wait of that length may have been cut, so reading by
        // itself at its end could be before the time Microsoft Graph asked for.
        static void CutWaitIsNotSleptFor()
        {
            Tenant t = new Tenant();
            t.ReportWait = 3600;
            MobileDetail a = t.Read(V314MobData.Phone("a01", "CON-IPH-0142"));
            T.Check(a.Parts.Catalog.State == MobilePartState.Waiting && a.Parts.Catalog.Retried, "cut wait: an hour is not slept for; the part waits for the person");
            T.Check(t.Reader.NextDueUtc == null && t.Reader.Waiting == 0, "cut wait: no phone sleeps");
            t.Sent.Clear();
            t.Clock = Now.AddMinutes(6);
            t.Reader.Drain();
            T.Eq(0, t.Sent.Count, "cut wait: nothing is sent by itself when the five minutes are over");
            // A wait well under five minutes is slept for, once.
            Tenant s = new Tenant();
            s.ReportWait = 120;
            s.Read(V314MobData.Phone("a01", "CON-IPH-0142"));
            T.Check(s.Reader.NextDueUtc == Now.AddSeconds(120) && s.Reader.Waiting == 1, "cut wait: two minutes are slept for");
        }

        sealed class Pages : IGraph
        {
            public int Gets, Posts;
            public Action AfterFirst;

            public Dictionary<string, object> Get(string url)
            {
                Gets++;
                List<object> v = new List<object>();
                v.Add(SetupJson.Obj("id", "00000000-0000-0000-0000-0000000000" + Gets.ToString("00"), "deviceName", "CON-AND-" + Gets, "operatingSystem", "Android"));
                Dictionary<string, object> r = SetupJson.Obj("value", v);
                r["@odata.nextLink"] = GraphMobileSource.DevicesUrl + "?page=" + (Gets + 1);
                if (Gets == 1 && AfterFirst != null) AfterFirst();
                return r;
            }

            public Dictionary<string, object> Post(string url, string body)
            {
                Posts++;
                return SetupJson.Obj("responses", new List<object>());
            }
        }

        // The customer is switched (or signed out) while the list of a large tenant is read page by page: the pages that are
        // left were still asked for, for the customer that was left.
        static void LeftCustomerSendsNothingMore()
        {
            Pages g = new Pages();
            GraphMobileSource src = new GraphMobileSource(g);
            src.MaxPages = 60;
            g.AfterFirst = delegate { src.Abandon(); };
            MobileList l = src.ReadList();
            T.Check(g.Gets == 1 && l.Partial, "left: the read of the list stops at the page it is on: " + g.Gets + " pages asked");
            MobileDetail d = new MobileDetail();
            d.Device = V314MobData.Phone("a01", "CON-IPH-0142");
            MobileSteps.Begin(d, true, Now);
            T.Check(!src.Step(d) && g.Posts == 0 && g.Gets == 1, "left: and no phone is read");
            Pages whole = new Pages();
            GraphMobileSource other = new GraphMobileSource(whole);
            other.MaxPages = 4;
            other.ReadList();
            T.Eq(4, whole.Gets, "left: (a customer that is not left is read to the end)");
            // Sign-out and customer switch tell the source of the sign-in.
            IGraph signIn = new Pages();
            MobileCache cache = MobileSeam.GraphSource(signIn) as MobileCache;
            GraphMobileSource inner = cache != null ? cache.Inner as GraphMobileSource : null;
            T.Check(inner != null && !inner.Abandoned, "left: a sign-in has its source");
            MobileSeam.Forget();
            T.Check(inner != null && inner.Abandoned, "left: Forget stops what that source is reading");
            IMobileSource next = MobileSeam.GraphSource(signIn);
            T.Check(!ReferenceEquals(next, cache) && !((GraphMobileSource)((MobileCache)next).Inner).Abandoned, "left: the next look gets a source of its own");
            MobileSeam.Forget();
        }

        // Everything is cleared while a request for a phone is on its way, and the same phone is asked for again before the
        // answer came: the old read was taken up again, so its answer was shown as the new one.
        static void ClearedReaderTakesNothingUp()
        {
            V314MobData x = new V314MobData();
            MobileDevice d = V314MobData.Phone("a01", "CON-IPH-0142");
            int oldShots = 0, newShots = 0;
            bool once = false;
            Func<string, Dictionary<string, object>> inner = x.Graph.OnGet;
            x.Graph.OnGet = delegate (string url)
            {
                if (!once)
                {
                    once = true;
                    // On its way: sign-out or a customer switch clears the reader, and the phone is opened again.
                    x.Reader.Clear();
                    x.Reader.Ask(d, false, delegate (MobileDetail det) { newShots++; }, null);
                }
                return inner(url);
            };
            x.Reader.Ask(d, false, delegate (MobileDetail det) { oldShots++; }, null);
            x.Reader.Step();
            T.Eq(1, oldShots, "cleared: the read that was cleared tells nothing of its answer");
            T.Eq(1, newShots, "cleared: and the new read is not given the answer of the old one");
            MobileDetail kept = x.Reader.Kept(d.Id);
            T.Check(kept != null && kept.Parts.Compliance.State == MobilePartState.Reading && kept.Compliance.Count == 0, "cleared: the new read starts from nothing");
            x.Reader.Drain();
            kept = x.Reader.Kept(d.Id);
            T.Check(newShots > 1 && kept.Parts.Compliance.State == MobilePartState.Read && kept.Compliance.Count == 1, "cleared: and reads the phone itself");
            // Leaving the page is different: the read goes on when the phone is opened again (nothing is asked twice).
            V314MobData y = new V314MobData();
            bool left = false;
            int again = 0;
            Func<string, Dictionary<string, object>> innerY = y.Graph.OnGet;
            y.Graph.OnGet = delegate (string url)
            {
                if (!left)
                {
                    left = true;
                    y.Reader.CancelAll();
                    y.Reader.Ask(d, false, delegate (MobileDetail det) { again++; }, null);
                }
                return innerY(url);
            };
            y.Reader.Ask(d, false, null, null);
            y.Reader.Drain();
            T.Eq(1, y.Count(V314MobData.Compliance), "cleared: (a page that was only left takes the read up again, and compliance is asked for once)");
        }

        static MobileDevice Dev(string compliance, double? lastDays, double? enrolledDays)
        {
            MobileDevice d = new MobileDevice();
            d.Id = "00000000-0000-0000-0000-0000000000c1";
            d.Name = "CON-AND-0001";
            d.Platform = MobilePlatform.Android;
            d.Compliance = compliance;
            d.LastSyncUtc = lastDays.HasValue ? (DateTime?)Now.AddDays(-lastDays.Value) : null;
            d.EnrolledUtc = enrolledDays.HasValue ? (DateTime?)Now.AddDays(-enrolledDays.Value) : null;
            return d;
        }

        static void CheckInEdges()
        {
            // No check-in time at all.
            MobileVerdict v = MobileJudge.Judge(Dev("noncompliant", null, 700), null, Now);
            T.Check(v.Group == MobileGroup.Quiet && v.SilentNotCompliant, "edges: enrolled long ago, never checked in, listed not compliant: Not checked in, counted as not compliant there");
            T.Eq("Not checked in. Intune has no check-in time for this device. Intune lists it as not compliant.", v.Reason, "edges: it says both");
            v = MobileJudge.Judge(Dev("compliant", null, 700), null, Now);
            T.Check(v.Group == MobileGroup.Quiet && !v.SilentNotCompliant && v.Reason == "Not checked in. Intune has no check-in time for this device.", "edges: the same phone when compliant, as before");
            T.Eq(MobileGroup.Quiet, MobileJudge.Judge(Dev("noncompliant", null, null), null, Now).Group, "edges: no check-in time and no enrolment time: Not checked in");
            T.Eq(MobileGroup.Attention, MobileJudge.Judge(Dev("noncompliant", null, 10), null, Now).Group, "edges: enrolled ten days ago, never checked in, not compliant: somebody can still fix it");
            T.Eq(MobileGroup.Attention, MobileJudge.Judge(Dev("noncompliant", null, 30), null, Now).Group, "edges: enrolled exactly 30 days ago: not over the threshold");
            T.Eq(MobileGroup.Quiet, MobileJudge.Judge(Dev("noncompliant", null, 31), null, Now).Group, "edges: 31 days: over it");
            // Enrolled yesterday, never checked in.
            v = MobileJudge.Judge(Dev("unknown", null, 20.0 / 24), null, Now);
            T.Check(v.Group == MobileGroup.Waiting && v.Cause == MobileCause.JustEnrolled && v.Reason.StartsWith("Enrolled 20 h ago", StringComparison.Ordinal), "edges: enrolled 20 hours ago and not checked in yet waits: " + v.Reason);
            v = MobileJudge.Judge(Dev("unknown", null, 2), null, Now);
            T.Check(v.Group == MobileGroup.Quiet && v.Reason.StartsWith("Not checked in.", StringComparison.Ordinal), "edges: after a day without a check-in it is Not checked in");
            // A check-in time in the future (the clock of this PC is behind, or Intune's is ahead) is a phone that checked in.
            v = MobileJudge.Judge(Dev("compliant", -0.5, 100), null, Now);
            T.Check(v.Group == MobileGroup.Healthy, "edges: a check-in time in the future is not silent: " + v.Group);
            v = MobileJudge.Judge(Dev("noncompliant", -400, 100), null, Now);
            T.Check(v.Group == MobileGroup.Attention && !v.SilentNotCompliant, "edges: nor is one far in the future taken for 30 days of silence");
            // The threshold itself.
            T.Eq(MobileGroup.Attention, MobileJudge.Judge(Dev("noncompliant", 30, 100), null, Now).Group, "edges: silent for exactly 30 days still needs attention");
            T.Eq(MobileGroup.Attention, MobileJudge.Judge(Dev("noncompliant", 30.9, 100), null, Now).Group, "edges: and for 30 days and 21 hours: whole days count");
            T.Eq(MobileGroup.Quiet, MobileJudge.Judge(Dev("noncompliant", 31, 100), null, Now).Group, "edges: 31 days is Not checked in");
            T.Eq(MobileGroup.Quiet, MobileJudge.Judge(Dev("compliant", 7, 100), null, Now).Group, "edges: a compliant phone silent for a week, as before");
            T.Eq(MobileGroup.Healthy, MobileJudge.Judge(Dev("compliant", 6.9, 100), null, Now).Group, "edges: and not a day sooner");
        }

        static void ChipsAreTheGroups()
        {
            // No phones.
            MobileViewModel none = V314MobData.Model(Now);
            int sum = 0;
            foreach (MobileChip c in none.Chips()) sum += c.Count;
            T.Check(sum == 0 && none.Total == 0 && none.SelectedRow() == null && none.ExplainLine() == "", "chips: a customer without phones has four chips at 0 and nothing to explain");
            T.Check(none.Entries().FindAll(delegate (MobileLine e) { return !e.IsHeader; }).Count == 0, "chips: and no rows");
            // 2,000 phones of every kind.
            List<MobileDevice> many = new List<MobileDevice>();
            string[] comp = { "compliant", "noncompliant", "ingraceperiod", "conflict", "unknown", "error" };
            for (int i = 0; i < 2000; i++)
            {
                MobileDevice d = Dev(comp[i % comp.Length], i % 7 == 0 ? (double?)null : (i % 50), i % 11 == 0 ? (double?)null : (i % 400) / 3.0);
                d.Id = "00000000-0000-0000-0000-00000000" + i.ToString("0000");
                d.Name = "CON-AND-" + i.ToString("0000");
                many.Add(d);
            }
            DateTime t0 = DateTime.UtcNow;
            MobileViewModel m = V314MobData.Model(Now, many.ToArray());
            m.NowUtc = Now;
            // As the page sets it.
            m.AutoSelect = false;
            m.ExpandAll();
            List<MobileLine> entries = m.Entries();
            double ms = (DateTime.UtcNow - t0).TotalMilliseconds;
            Dictionary<MobileGroup, int> rows = new Dictionary<MobileGroup, int>(), heads = new Dictionary<MobileGroup, int>();
            foreach (MobileLine e in entries)
            {
                if (e.IsHeader) { heads[e.Group] = e.Count; continue; }
                int n;
                rows.TryGetValue(e.Row.Group, out n);
                rows[e.Row.Group] = n + 1;
            }
            sum = 0;
            foreach (MobileChip c in m.Chips())
            {
                sum += c.Count;
                int inGroup, onHead;
                rows.TryGetValue(c.Group, out inGroup);
                heads.TryGetValue(c.Group, out onHead);
                T.Check(c.Count == inGroup && c.Count == onHead, "chips: " + c.Label + " counts its group: chip " + c.Count + ", header " + onHead + ", rows " + inGroup);
                T.Check(c.Count > 0, "chips: (the made-up phones fill " + c.Label + ")");
            }
            T.Check(sum == 2000 && m.Total == 2000, "chips: the four chips are all 2,000 phones: " + sum);
            T.Check(ms < 5000, "chips: 2,000 phones are sorted into groups in " + (int)ms + " ms");
            T.Check(m.SelectedRow() == null, "chips: and none is opened for the person");
        }
    }
}
