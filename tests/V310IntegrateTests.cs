namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;

    // 3.1.0 integration: the real verdicts, demo, cache, wizard lines and consent text in place of the page's own seams.
    public static class V310IntegrateTests
    {
        static readonly DateTime Now = V310ViewData.Now;

        public static void Run()
        {
            Verdicts();
            NoDetail();
            Demo();
            Throttle();
            Consent();
            Seams();
        }

        static void Verdicts()
        {
            MobileVerdicts v = new MobileVerdicts();
            MobileDevice d = V310ViewData.Phone("1", "CON-IPH-0001", MobilePlatform.IOS, "iPhone 15", "Anna Hansen", "compliant", 2, 90);
            MobileVerdict a = v.Of(d, null, Now);
            T.Check(a.Group == MobileGroup.Healthy && !a.HasDetail, "verdicts: a phone from the list alone is judged without detail");
            MobileDetail det = new MobileDetail();
            det.Device = d;
            MobileVerdict b = v.Of(d, det, Now);
            T.Check(b.HasDetail, "verdicts: an opened phone is judged with detail");
            d = V310ViewData.Phone("2", "CON-IPH-0002", MobilePlatform.IOS, "iPhone 15", "Jonas Berg", "compliant", 24 * 12, 90);
            T.Check(v.Of(d, null, Now).Group == MobileGroup.Quiet, "verdicts: twelve quiet days is Not checked in");
            d = V310ViewData.Phone("3", "CON-IPH-0003", MobilePlatform.IOS, "iPhone 15", "Maja Nielsen", "noncompliant", 2, 90);
            T.Check(v.Of(d, null, Now).Group == MobileGroup.Attention, "verdicts: compliance alone puts a phone in Needs attention");
            T.Eq("1 day ago", v.Age(Now.AddHours(-30), Now), "verdicts: the age text is the shared one");
            MobileApp app = new MobileApp();
            app.Name = "Outlook";
            app.Code = 0x87D13B64u;
            T.Check(v.AppNote(app, MobilePlatform.IOS).Contains("0x87D13B64") && v.AppNote(app, MobilePlatform.IOS).Contains("see Intune"), "verdicts: a code that is not confirmed is the raw code with see Intune");
            app.Code = 0x87D11388u;
            T.Check(v.AppNote(app, MobilePlatform.IOS).Contains("busy"), "verdicts: a confirmed code is explained");
        }

        static void NoDetail()
        {
            MobileViewModel m = new MobileViewModel(new MobileVerdicts());
            m.SetList(V310ViewData.List(), Now);
            T.Eq("Apps and profiles are read when you open a phone", m.NoDetailLine(), "nodetail: the quiet line when phones were judged on the list");
            foreach (MobileRow r in m.AllRows)
                T.Check(r.Reason.IndexOf("not looked at", StringComparison.OrdinalIgnoreCase) < 0, "nodetail: the row does not repeat it: " + r.Reason);
            foreach (MobileRow r in new List<MobileRow>(m.AllRows))
            {
                MobileDetail d = new MobileDetail();
                d.Device = r.Device;
                d.ReadUtc = Now;
                m.SetDetail(r.Id, d);
            }
            T.Eq("", m.NoDetailLine(), "nodetail: no line when every phone was opened");
        }

        static void Demo()
        {
            IMobileSource s = MobileSeam.DemoSource();
            MobileList l = s.ReadList();
            T.Eq(142, l.Devices.Count, "demo seam: 142 phones");
            Dictionary<string, MobileDetail> det = new Dictionary<string, MobileDetail>();
            foreach (MobileDevice d in l.Devices) det[d.Id] = s.ReadDetail(d);
            MobileCounts c = MobileGroups.Count(MobileGroups.Build(l.Devices, det, l.ReadUtc), l.Devices);
            T.Check(c.Attention == 6 && c.Waiting == 3 && c.Quiet == 2 && c.Healthy == 131, "demo seam: 6, 3, 2, 131 with every phone opened");
            MobileViewModel m = new MobileViewModel(MobileSeam.Verdicts());
            m.NowUtc = l.ReadUtc;
            m.SetList(l, l.ReadUtc);
            T.Eq(142, m.Total, "demo seam: the page holds 142 rows");
            T.Check(m.Find("CON-IPH-0142") != null, "demo seam: the example phone is found");
        }

        sealed class Sink : IMobileSource
        {
            public readonly IMobileSource Detail;
            public int Reads;
            public Sink(IMobileSource detail) { Detail = detail; }
            public MobileList ReadList() { return V310ViewData.List(); }
            public MobileDetail ReadDetail(MobileDevice d) { Reads++; return Detail.ReadDetail(d); }
        }

        static void Throttle()
        {
            V310FakeGraph g = new V310FakeGraph();
            DateTime until = Now.AddSeconds(45);
            g.OnGet = delegate (string url) { throw V310FakeGraph.Wait(until, 45); };
            g.OnPost = delegate (string url, string body) { throw V310FakeGraph.Wait(until, 45); };
            GraphMobileSource src = new GraphMobileSource(g);
            src.Clock = delegate { return Now; };
            MobileDevice d = V310ViewData.Phone("1", "CON-IPH-0142", MobilePlatform.IOS, "iPhone 15", "Anna Hansen", "noncompliant", 2, 30);
            MobileDetail det = src.ReadDetail(d);
            bool said = false;
            foreach (string p in det.Problems) if (p.IndexOf("Microsoft Graph asked to wait", StringComparison.Ordinal) >= 0) said = true;
            T.Check(said, "throttle: a throttled detail read says Microsoft Graph asked to wait");
            T.Check(MobileLoader.SaysWait(det), "throttle: the loader recognises that line");
            Sink sink = new Sink(src);
            MobileLoader l = new MobileLoader(sink, new MobileVerdicts());
            l.Now = delegate { return Now; };
            l.Sleep = delegate { };
            int got = 0;
            l.DetailRead = delegate (string id, MobileDetail x) { got++; };
            l.Run();
            T.Check(l.StoppedByThrottle && sink.Reads == 1 && got == 1, "throttle: the loader stops after the first throttled phone and keeps it");
        }

        static void Consent()
        {
            GraphClient g = new GraphClient(null, null);
            T.Check(!g.CanReadMobile, "consent: the usual sign-in cannot read apps and profiles");
            g.Scopes = MobileConsent.ScopesWith(g.Scopes);
            T.Check(g.CanReadMobile, "consent: a sign-in with the mobile scopes can");
            List<string> miss = MobileConsent.Missing(GraphClient.Scope);
            T.Check(miss.Count == 2 && miss.Contains(GraphClient.MobileAppsScope) && miss.Contains(GraphClient.MobileConfigScope), "consent: Sign in again adds the apps and configuration scopes");
            string msg = MobileConsent.AdminText("contoso.onmicrosoft.com", GraphClient.DefaultClientId, GraphClient.Scope);
            T.Check(msg.Contains("DeviceManagementManagedDevices.Read.All") && msg.Contains("DeviceManagementApps.Read.All") && msg.Contains("DeviceManagementConfiguration.Read.All"), "consent: the admin message names the three permissions");
            T.Check(msg.Contains("phones and tablets"), "consent: the admin message names phones and tablets");
            T.Check(msg.Contains(AdminConsent.Link("contoso.onmicrosoft.com", GraphClient.DefaultClientId, MobileConsent.ScopesWith(GraphClient.Scope))), "consent: the link asks for the three scopes");
            MobileViewModel m = new MobileViewModel(new MobileVerdicts());
            m.ConsentMissing = true;
            MobileStateCard c = m.Card();
            T.Check(c != null && c.Kind == MobilePageKind.ConsentMissing && c.Buttons.Count == 2 && c.Buttons[0] == MobileButtons.SignInAgain && c.Buttons[1] == MobileButtons.CopyAdmin, "consent: the card offers Sign in again and Copy message to admin");
            T.Eq("Copy message to admin", MobileButtons.Label(MobileButtons.CopyAdmin), "consent: the admin button label");
        }

        static void Seams()
        {
            V310FakeGraph g = new V310FakeGraph();
            IMobileSource a = MobileSeam.GraphSource(g);
            T.Check(a is MobileCache, "seam: the Graph source is wrapped in the cache");
            T.Check(object.ReferenceEquals(a, MobileSeam.GraphSource(g)), "seam: the same sign-in keeps the same cache");
            MobileSeam.Forget();
            T.Check(!object.ReferenceEquals(a, MobileSeam.GraphSource(g)), "seam: after Forget the next read starts empty");
            MobileSeam.Forget();
            List<PreflightLine> on = MobileWizard.Lines(true, "t", null);
            T.Check(on.Exists(delegate (PreflightLine x) { return x.Id == "mobile"; }), "seam: the wizard lines come from the preflight");
        }
    }
}
