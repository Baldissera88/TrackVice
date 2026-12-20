namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;

    // The view model of the Mobile page: rows, lines, groups, strip, search, states, details, Copy details, the loader.
    public static class V310ViewTests
    {
        static readonly DateTime Now = V310ViewData.Now;

        public static void Run()
        {
            Groups();
            Lines();
            Chips();
            Search();
            Folds();
            States();
            Throttle();
            Details();
            CopyDetails();
            Cache();
            Loader();
            LoaderStops();
            Consent();
            Wizard();
        }

        static MobileViewModel Model()
        {
            MobileViewModel m = new MobileViewModel(new SimpleMobileVerdicts());
            m.Local = delegate (DateTime d) { return d; };
            m.Customer = "Contoso";
            m.SetList(V310ViewData.List(), Now);
            return m;
        }

        static List<MobileEntry> Heads(MobileViewModel m)
        {
            return m.Entries().FindAll(delegate (MobileEntry e) { return e.IsHeader; });
        }

        static void Groups()
        {
            MobileViewModel m = Model();
            List<MobileEntry> h = Heads(m);
            T.Eq(4, h.Count, "groups: four headers");
            T.Eq("Needs attention", h[0].Title, "groups: attention first");
            T.Eq(2, h[0].Count, "groups: two need attention");
            T.Eq("Waiting", h[1].Title, "groups: waiting second");
            T.Eq(2, h[1].Count, "groups: two waiting (grace period, new)");
            T.Eq("Not checked in", h[2].Title, "groups: quiet third");
            T.Eq("last check-in 9 to 21 days ago", h[2].Line, "groups: quiet header says how long");
            T.Eq("Healthy", h[3].Title, "groups: healthy last");
            T.Check(h[0].Open && h[1].Open && !h[2].Open && !h[3].Open, "groups: attention and waiting open, the others folded by default");
            // Folded groups show no rows: 2 + 2 rows and 4 headers.
            T.Eq(8, m.Entries().Count, "groups: rows of folded groups are left out");
        }

        static void Lines()
        {
            MobileViewModel m = Model();
            MobileRow r = m.RowOf("1");
            T.Eq("iPhone 15 \u00b7 iOS 18.2", r.Facts, "lines: model and OS");
            T.Eq("Anna Hansen", r.User, "lines: user name");
            T.Eq("(no user)", m.RowOf("3").User, "lines: userless phone");
            T.Eq("2 h ago", r.Age, "lines: age of the check-in");
            T.Eq("ADE", r.Mode, "lines: enrolment word");
            string c = r.CompactLine(200);
            T.Check(c.StartsWith("CON-IPH-0142 \u00b7 iPhone 15", StringComparison.Ordinal) && c.Contains("Not compliant."), "lines: compact line holds name, facts and reason");
            string cut = r.CompactLine(30);
            T.Check(cut.Length <= 30 && cut.EndsWith("\u2026", StringComparison.Ordinal), "lines: a long compact line is cut with an ellipsis");
            T.Eq("Not\u2026", r.ReasonLine(4), "lines: the reason line is cut too");
            T.Eq("iPhone 15\u2026", r.FactsLine(10), "lines: the facts line is cut too");
        }

        static void Chips()
        {
            MobileViewModel m = Model();
            List<MobileChip> c = m.Chips();
            T.Eq(4, c.Count, "chips: four");
            T.Eq(2, c[0].Count, "chips: attention count");
            T.Eq(3, c[3].Count, "chips: healthy count");
            T.Eq("Android 4 \u00b7 iOS 4 \u00b7 iPadOS 1", m.PlatformLine().Replace("Android 4 \u00b7 iOS 4", "Android 4 \u00b7 iOS 4"), "chips: platform line");
            m.ClickChip("quiet");
            T.Eq(2, m.Visible().Count, "chips: a chip filters to its group");
            T.Check(m.Chips()[2].On && !m.Chips()[0].On, "chips: the chip is marked on");
            // A filtered group shows its rows only when it is open; Quiet is folded by default.
            m.ClickChip("quiet");
            T.Eq(9, m.Visible().Count, "chips: a second click shows everything again");
        }

        static void Search()
        {
            MobileViewModel m = Model();
            m.Search = "anna";
            T.Eq(1, m.Visible().Count, "search: user name");
            m.Search = "hansen@contoso";
            T.Eq(1, m.Visible().Count, "search: user principal name");
            m.Search = "DEMO6";
            T.Eq(1, m.Visible().Count, "search: serial, any case");
            m.Search = "pixel";
            T.Eq(2, m.Visible().Count, "search: model");
            m.Search = "CON-IPD";
            T.Eq(1, m.Visible().Count, "search: device name");
            m.Search = "zzz";
            T.Eq(0, m.Visible().Count, "search: nothing found");
            m.Search = "pixel";
            T.Eq(2, m.Chips()[0].Count + m.Chips()[2].Count, "search: chip counts follow the search");
            // A search opens the folded group it found something in.
            m.Search = "Sofie";
            List<MobileEntry> e = m.Entries();
            T.Eq(2, e.Count, "search: a folded group opens for a hit (header and row)");
        }

        static void Folds()
        {
            MobileViewModel m = Model();
            m.Toggle(MobileGroup.Quiet);
            T.Check(m.IsOpen(MobileGroup.Quiet), "folds: a click opens a folded group");
            T.Eq(10, m.Entries().Count, "folds: the rows of the opened group show");
            m.CollapseAll();
            T.Eq(4, m.Entries().Count, "folds: collapse all leaves four headers");
            m.ExpandAll();
            T.Eq(13, m.Entries().Count, "folds: expand all shows every row");
            Dictionary<string, bool> saved = m.Folds();
            T.Eq("attention=1,waiting=1,quiet=1,healthy=1", MobilePrefs.Encode(saved), "folds: what is remembered holds only group keys");
            MobileViewModel n = Model();
            n.LoadFolds(MobilePrefs.Decode("attention=0,healthy=1"));
            T.Check(!n.IsOpen(MobileGroup.Attention) && n.IsOpen(MobileGroup.Healthy) && n.IsOpen(MobileGroup.Waiting), "folds: remembered choice wins, the default fills the rest");
        }

        static void States()
        {
            MobileViewModel m = new MobileViewModel(null);
            m.Customer = "Contoso";
            m.SignedIn = false;
            MobileStateCard c = m.Card();
            T.Check(c.Kind == MobilePageKind.NotSignedIn && c.Buttons.Count == 1 && c.Buttons[0] == MobileButtons.SignIn, "states: not signed in asks to sign in");
            m.SignedIn = true;
            m.Loading = true;
            c = m.Card();
            T.Check(c.Kind == MobilePageKind.Loading && c.Skeleton && c.Buttons[0] == MobileButtons.Cancel, "states: loading shows skeleton rows and Cancel");
            MobileList l = new MobileList();
            l.NeedsScope = true;
            m.SetList(l, Now);
            c = m.Card();
            T.Check(c.Kind == MobilePageKind.ConsentMissing && c.Buttons.Count == 2 && c.Buttons[1] == MobileButtons.CopyAdmin, "states: consent missing has Sign in again and Copy message to admin");
            T.Check(c.Text.Contains("DeviceManagementApps.Read.All") && c.Text.Contains("DeviceManagementConfiguration.Read.All"), "states: the consent card names the permissions");
            l = new MobileList();
            l.NoRole = true;
            m.SetList(l, Now);
            c = m.Card();
            T.Check(c.Kind == MobilePageKind.NoRole && c.Text.Contains("Read Only Operator") && c.Buttons[0] == MobileButtons.CopyRequest, "states: no role names a role and offers Copy request");
            m.SetList(new MobileList(), Now);
            c = m.Card();
            T.Check(c.Kind == MobilePageKind.Empty && c.Text == "No Android or iOS/iPadOS devices are enrolled in Intune for Contoso.", "states: empty says which customer");
            l = new MobileList();
            l.Problems.Add("Intune did not answer: HTTP 500.");
            m.SetList(l, Now);
            c = m.Card();
            T.Check(c.Kind == MobilePageKind.Error && c.Text.Contains("HTTP 500") && c.Buttons.Contains(MobileButtons.ReadAgain) && c.Buttons.Contains(MobileButtons.CopyDetails), "states: a problem with no phones is the error card");
            m.Clear();
            m.ErrorText = "The sign-in was refused.";
            T.Check(m.Kind == MobilePageKind.Error && m.Card().Text == "The sign-in was refused.", "states: a failed read is the error card");
            m.SetList(V310ViewData.List(), Now);
            T.Check(m.Kind == MobilePageKind.Ready && m.Card() == null, "states: with phones there is no card");
            m.ConsentMissing = true;
            T.Check(m.Kind == MobilePageKind.ConsentMissing && m.Card().Text.Contains("DeviceManagementApps.Read.All and DeviceManagementConfiguration.Read.All"), "states: a sign-in known to lack the permissions asks before it reads, and names two of them");
            T.Check(!m.Card().Text.Contains("ManagedDevices"), "states: the consent card does not name the permission the sign-in already has");
            m.ConsentMissing = false;
            m.SignedIn = false;
            T.Check(m.Kind == MobilePageKind.NotSignedIn, "states: not signed in comes before everything");
        }

        static void Throttle()
        {
            MobileViewModel m = Model();
            T.Eq("", m.ThrottleLine(), "throttle: no line when Graph did not ask");
            MobileList l = V310ViewData.List();
            l.Throttled = true;
            l.WaitUntilUtc = new DateTime(2026, 12, 20, 14, 5, 0, DateTimeKind.Utc);
            m.SetList(l, Now);
            T.Eq("Microsoft Graph asked to wait. Reads again at 14:05.", m.ThrottleLine(), "throttle: the strip line with the time");
            T.Check(m.Kind == MobilePageKind.Ready && m.Total == 9, "throttle: the phones already read stay shown");
            T.Eq("Read 14:00", m.ReadLine(), "throttle: the read time");
        }

        static void Details()
        {
            MobileViewModel m = Model();
            MobileDetailView v = m.Detail("1");
            T.Check(v.Loading && v.Sections.Count == 0, "detail: before the read only the facts show");
            T.Eq("iPhone 15 \u00b7 iOS 18.2 \u00b7 Company owned", v.Sub, "detail: sub line");
            T.Eq("Anna Hansen (anna.hansen@contoso.com)", v.Facts[0].Value, "detail: user with the UPN");
            MobileDetail d = new MobileDetail();
            d.Device = m.RowOf("1").Device;
            d.ReadUtc = Now;
            d.Apps.Add(V310ViewData.App("Teams", MobileState.Installed, null));
            d.Apps.Add(V310ViewData.App("Outlook", MobileState.Failed, 0x87D11388u));
            d.Apps.Add(V310ViewData.App("Authenticator", MobileState.Pending, null));
            d.Profiles.Add(V310ViewData.Policy("Wi-Fi", MobilePolicyKind.Profile, MobilePolicyState.Ok, null));
            d.Profiles.Add(V310ViewData.Policy("iOS restrictions", MobilePolicyKind.Profile, MobilePolicyState.Error, "Block App Store"));
            d.Compliance.Add(V310ViewData.Policy("Baseline", MobilePolicyKind.Compliance, MobilePolicyState.Ok, null));
            d.Problems.Add("App status not read: the sign-in needs DeviceManagementApps.Read.All.");
            m.SetDetail("1", d);
            v = m.Detail("1");
            T.Check(!v.Loading && v.Sections.Count == 3, "detail: three sections once read");
            MobileSection apps = v.Sections[0];
            T.Eq("Outlook", apps.Items[0].Name, "detail: the failed app is first");
            T.Eq("Authenticator", apps.Items[1].Name, "detail: pending next");
            T.Eq("Teams", apps.Items[2].Name, "detail: installed last");
            T.Eq("0x87D11388", apps.Items[0].Code, "detail: the raw code is shown");
            T.Check(apps.Items[0].Note.Contains("Intune code 0x87D11388") && apps.Items[0].Note.Contains("see Intune"), "detail: an unverified code is the raw code with see Intune");
            T.Eq("1 failed, 1 pending, 1 installed", apps.Summary, "detail: apps summary");
            T.Check(apps.Open && !v.Sections[2].Open, "detail: sections with a problem are open, a quiet one is folded");
            T.Eq("iOS restrictions", v.Sections[1].Items[0].Name, "detail: the failed profile is first");
            T.Eq("Setting: Block App Store (needs a supervised device).", v.Sections[1].Items[0].Note, "detail: the profile names the setting to blame");
            T.Eq(1, v.Problems.Count, "detail: a part that was not read is one line");
            // The detail changes the group: the failed app puts the phone under Needs attention with its reason.
            T.Eq("Outlook failed: Intune code 0x87D11388, see Intune.", m.RowOf("1").Reason, "detail: the reason names the failed app");
        }

        static void CopyDetails()
        {
            MobileViewModel m = Model();
            MobileDetail d = new MobileDetail();
            d.Device = m.RowOf("2").Device;
            d.ReadUtc = Now;
            d.Apps.Add(V310ViewData.App("Teams", MobileState.Installed, null));
            m.SetDetail("2", d);
            string t = m.CopyDetails("2");
            T.Check(t.StartsWith("CON-AND-0031", StringComparison.Ordinal) && t.Contains("Pixel 8 \u00b7 Android 15"), "copy: starts with the name and the model");
            T.Check(t.Contains("User: Jonas Berg (jonas.berg@contoso.com)") && t.Contains("Serial: F2LXDEMO2"), "copy: user and serial");
            T.Check(t.Contains("Teams: Installed") && t.Contains("Read 2026-12-20 14:00 UTC"), "copy: apps and the read time");
            T.Check(t.IndexOf("token", StringComparison.OrdinalIgnoreCase) < 0 && t.IndexOf("password", StringComparison.OrdinalIgnoreCase) < 0 && t.IndexOf("Bearer", StringComparison.OrdinalIgnoreCase) < 0, "copy: no secrets");
            T.Eq("", m.CopyDetails("nope"), "copy: unknown phone gives nothing");
            T.Check(m.CopyDetails("5").Contains("were not read yet"), "copy: says when the details were not read");
        }

        static void Cache()
        {
            MobileViewModel m = Model();
            T.Check(m.ListIsFresh(Now.AddMinutes(4)) && !m.ListIsFresh(Now.AddMinutes(6)), "cache: the list is fresh for five minutes");
            MobileDetail d = new MobileDetail();
            d.Device = m.RowOf("1").Device;
            d.ReadUtc = Now;
            m.SetDetail("1", d);
            T.Check(m.DetailIsFresh("1", Now.AddMinutes(9)) && !m.DetailIsFresh("1", Now.AddMinutes(11)), "cache: a phone is fresh for ten minutes");
            T.Check(!m.MayReadAgain("1", Now.AddSeconds(20)) && m.MayReadAgain("1", Now.AddSeconds(31)), "cache: the same phone is not read sooner than 30 seconds");
            m.Clear();
            T.Check(m.List == null && m.DetailOf("1") == null && m.Total == 0, "cache: clear forgets the list and the details");
            // A new list drops the details of phones that are gone.
            m = Model();
            m.SetDetail("1", d);
            MobileList l = V310ViewData.List();
            l.Devices.RemoveAt(0);
            m.SetList(l, Now);
            T.Check(m.DetailOf("1") == null, "cache: a phone that left the list loses its details");
        }

        static void Loader()
        {
            V310ViewData.Source src = new V310ViewData.Source();
            MobileLoader l = new MobileLoader(src, new SimpleMobileVerdicts());
            l.Now = delegate { return Now; };
            int lists = 0, details = 0;
            bool done = false;
            l.ListRead = delegate (MobileList x) { lists++; };
            l.DetailRead = delegate (string id, MobileDetail d) { details++; };
            l.Done = delegate { done = true; };
            l.Run();
            T.Check(lists == 1 && done, "loader: reads the list once and ends");
            // Waiting (3, 4) first, then attention (1, 2).
            T.Eq("3,4,1,2", string.Join(",", src.Read.ToArray()), "loader: Waiting first, then Needs attention, in list order");
            T.Eq(4, details, "loader: every read phone is handed over");
            // At most 25.
            MobileList big = new MobileList();
            for (int i = 0; i < 60; i++) big.Devices.Add(V310ViewData.Phone("b" + i, "CON-B-" + i, MobilePlatform.Android, "Pixel 8", "Anna Hansen", "noncompliant", 2, 90));
            T.Eq(25, MobileLoader.PrefetchOrder(big, new SimpleMobileVerdicts(), Now, MobileLoader.PrefetchMax).Count, "loader: at most 25 phones are read ahead");
        }

        static void LoaderStops()
        {
            V310ViewData.Source src = new V310ViewData.Source();
            int n = 0;
            src.Detail = delegate (MobileDevice d)
            {
                MobileDetail x = new MobileDetail();
                x.Device = d;
                x.ReadUtc = Now;
                n++;
                if (n == 2) x.Problems.Add("Microsoft Graph asked to wait. Reads again at 14:05.");
                return x;
            };
            MobileLoader l = new MobileLoader(src, new SimpleMobileVerdicts());
            l.Now = delegate { return Now; };
            int got = 0;
            l.DetailRead = delegate (string id, MobileDetail d) { got++; };
            l.Run();
            T.Check(l.StoppedByThrottle && src.Read.Count == 2 && got == 2, "loader: stops on the first wait and keeps what it read");
            // The gate says wait before the first phone.
            src = new V310ViewData.Source();
            l = new MobileLoader(src, new SimpleMobileVerdicts());
            l.Now = delegate { return Now; };
            l.ThrottledUntilUtc = delegate { return Now.AddMinutes(2); };
            l.Run();
            T.Check(l.StoppedByThrottle && src.Read.Count == 0, "loader: a wait of the gate stops the read ahead before it starts");
            // A list that is throttled reads nothing ahead.
            src = new V310ViewData.Source();
            src.Answer.Throttled = true;
            l = new MobileLoader(src, new SimpleMobileVerdicts());
            l.Run();
            T.Check(src.Read.Count == 0 && l.StoppedByThrottle, "loader: a throttled list reads no details");
            // Cancel stops it.
            src = new V310ViewData.Source();
            l = new MobileLoader(src, new SimpleMobileVerdicts());
            l.Now = delegate { return Now; };
            l.DetailRead = delegate (string id, MobileDetail d) { l.Cancel(); };
            l.Run();
            T.Eq(1, src.Read.Count, "loader: Cancel ends the read ahead");
            // A source that throws gives one failure, not an exception.
            src = new V310ViewData.Source();
            src.Throws = true;
            l = new MobileLoader(src, new SimpleMobileVerdicts());
            string failed = null;
            l.Failed = delegate (string t) { failed = t; };
            l.Run();
            T.Check(failed == "boom", "loader: an unexpected failure is reported once");
        }

        static void Consent()
        {
            string have = GraphClient.Scope;
            List<string> missing = MobileConsent.Missing(have);
            T.Eq(2, missing.Count, "consent: two permissions are missing on the usual sign-in");
            T.Eq(0, MobileConsent.Missing(MobileConsent.ScopesWith(have)).Count, "consent: none are missing once added");
            string msg = MobileConsent.AdminText("contoso.onmicrosoft.com", "00000000-0000-0000-0000-000000000000", have);
            T.Check(msg.Contains("phones and tablets") && msg.Contains("DeviceManagementApps.Read.All") && msg.Contains("DeviceManagementConfiguration.Read.All"), "consent: the admin message names phones and the permissions");
            string req = MobileConsent.RoleRequest("anna@contoso.com", "Contoso");
            T.Check(req.Contains("Read Only Operator") && req.Contains("anna@contoso.com"), "consent: the role request names the role");
        }

        static void Wizard()
        {
            T.Eq(GraphClient.Scope, MobileWizard.ReadScopes(GraphClient.Scope, false), "wizard: off asks for the usual scope only");
            string on = MobileWizard.ReadScopes(GraphClient.Scope, true);
            T.Check(on.Contains(GraphClient.MobileAppsScope) && on.Contains(GraphClient.MobileConfigScope) && on.StartsWith(GraphClient.Scope, StringComparison.Ordinal), "wizard: on adds the mobile scopes after the usual one");
            MobileWizard.Lines = null;
            T.Eq(0, MobileWizard.LinesFor(true, "t", null).Count, "wizard: no hook, no lines");
            MobileWizard.Lines = delegate (string t, Func<int> p) { throw new InvalidOperationException("x"); };
            T.Eq(0, MobileWizard.LinesFor(true, "t", null).Count, "wizard: a failing hook adds nothing");
            MobileWizard.Lines = delegate (string t, Func<int> p) { return new List<PreflightLine>(); };
            T.Eq(0, MobileWizard.LinesFor(false, "t", null).Count, "wizard: off never calls the hook");
            MobileWizard.Lines = null;
            T.Eq("Phones and tablets: on", MobileWizard.Summary(true), "wizard: the Done line when on");
            T.Eq("Phones and tablets: off", MobileWizard.Summary(false), "wizard: the Done line when off");
        }
    }
}
