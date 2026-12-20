namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;

    // 3.1.0 Mobile, package A: the lines of "What your account can do" for phones and tablets.
    public static class V310PreflightTests
    {
        const string All = "DeviceManagementManagedDevices.Read.All DeviceManagementApps.Read.All DeviceManagementConfiguration.Read.All";

        public static void Run()
        {
            Unchanged();
            Lines();
            Asks();
            Roles();
            Requests();
        }

        static PreflightLine Find(List<PreflightLine> l, string id)
        {
            foreach (PreflightLine x in l) if (x.Id == id) return x;
            return null;
        }

        static void Unchanged()
        {
            List<PreflightLine> l = SetupPreflight.IntuneRead(DemoWizardWeb.Token("DeviceManagementManagedDevices.Read.All"), delegate { return 200; });
            T.Check(l.Count == 2 && Find(l, "mobile") == null, "preflight: the old call has no phone line");
            l = SetupPreflight.IntuneRead(DemoWizardWeb.Token("DeviceManagementManagedDevices.Read.All"), delegate { return 200; }, false);
            T.Check(l.Count == 2 && !SetupPreflight.AnyMissing(l), "preflight: mobile off, two lines");
            T.Check(Find(l, "role").Ask == "", "preflight: nothing to ask when the role is there");
        }

        static void Lines()
        {
            List<PreflightLine> l = SetupPreflight.IntuneRead(DemoWizardWeb.Token(All), delegate { return 200; }, true);
            T.Eq(3, l.Count, "preflight: three lines with mobile on");
            T.Eq("consent", l[0].Id, "preflight: consent first");
            T.Eq("mobile", l[1].Id, "preflight: phone consent second");
            T.Eq(PreflightState.Ok, l[1].State, "preflight: all three permissions is Ready");
            T.Check(l[1].Title.Contains("phones and tablets"), "preflight: the title says phones and tablets");
            T.Check(!SetupPreflight.AnyMissing(l), "preflight: nothing missing");

            l = SetupPreflight.IntuneRead(DemoWizardWeb.Token("DeviceManagementManagedDevices.Read.All"), delegate { return 200; }, true);
            T.Eq(PreflightState.Missing, Find(l, "mobile").State, "preflight: apps and configuration missing");
            T.Check(SetupPreflight.AnyMissing(l), "preflight: missing is counted");
            T.Eq(PreflightState.Ok, Find(l, "consent").State, "preflight: the devices line stays Ready");

            l = SetupPreflight.IntuneRead(null, null, true);
            T.Eq(PreflightState.Unknown, Find(l, "mobile").State, "preflight: a token without scopes is checked later");
            T.Check(!SetupPreflight.AnyMissing(l), "preflight: unknown blocks nothing");
            l = SetupPreflight.IntuneRead(DemoWizardWeb.Token("User.Read"), null, true);
            T.Eq(PreflightState.Missing, Find(l, "mobile").State, "preflight: another scope is missing");
            l = SetupPreflight.IntuneRead("not a token", delegate { throw new InvalidOperationException(); }, true);
            T.Check(Find(l, "mobile").State == PreflightState.Unknown && Find(l, "role").State == PreflightState.Unknown, "preflight: a token and a probe that fail block nothing");
        }

        static void Asks()
        {
            List<PreflightLine> l = SetupPreflight.IntuneRead(DemoWizardWeb.Token("DeviceManagementManagedDevices.Read.All"), delegate { return 200; }, true);
            T.Eq("admin consent for DeviceManagementApps.Read.All and DeviceManagementConfiguration.Read.All for the app Microsoft Graph Command Line Tools", Find(l, "mobile").Ask, "ask: both permissions");
            T.Check(Find(l, "mobile").Who.Length > 0, "ask: who can give it");
            l = SetupPreflight.IntuneRead(DemoWizardWeb.Token("DeviceManagementManagedDevices.Read.All DeviceManagementApps.Read.All"), delegate { return 200; }, true);
            T.Check(Find(l, "mobile").Ask.Contains("DeviceManagementConfiguration.Read.All") && !Find(l, "mobile").Ask.Contains("DeviceManagementApps.Read.All"), "ask: only what is missing");
            l = SetupPreflight.IntuneRead(DemoWizardWeb.Token("DeviceManagementApps.Read.All DeviceManagementConfiguration.Read.All"), delegate { return 200; }, true);
            T.Eq(PreflightState.Missing, Find(l, "consent").State, "ask: devices missing is the first line's");
            T.Eq(PreflightState.Ok, Find(l, "mobile").State, "ask: and the phone line does not ask for it again");
        }

        static void Roles()
        {
            List<PreflightLine> l = SetupPreflight.IntuneRead(DemoWizardWeb.Token(All), delegate { return 403; }, true);
            T.Eq(PreflightState.Missing, Find(l, "role").State, "role: 403 is missing");
            T.Check(Find(l, "role").Ask.Contains("devices, apps and configuration") && Find(l, "role").Ask.Contains("Read Only Operator"), "role: the ask names devices, apps and configuration");
            l = SetupPreflight.IntuneRead(DemoWizardWeb.Token(All), delegate { return 200; }, true);
            T.Eq(PreflightState.Ok, Find(l, "role").State, "role: 200 is Ready");
            l = SetupPreflight.IntuneRead(DemoWizardWeb.Token(All), delegate { return 500; }, true);
            T.Eq(PreflightState.Unknown, Find(l, "role").State, "role: another status is checked later");
            l = SetupPreflight.IntuneRead(DemoWizardWeb.Token(All), delegate { return 403; }, false);
            T.Check(!Find(l, "role").Ask.Contains("apps and configuration"), "role: without mobile the old ask");
        }

        static void Requests()
        {
            List<PreflightLine> l = SetupPreflight.IntuneRead(DemoWizardWeb.Token("DeviceManagementManagedDevices.Read.All"), delegate { return 200; }, true);
            string r = SetupPreflight.Request("anna@contoso.com", l);
            T.Check(r.Contains("DeviceManagementApps.Read.All"), "request: names the permissions");
            T.Check(r.EndsWith("Autopilot and task sequences, and the status of phones and tablets.", StringComparison.Ordinal), "request: the last sentence adds phones and tablets");
            l = SetupPreflight.IntuneRead(DemoWizardWeb.Token(All), delegate { return 403; }, true);
            r = SetupPreflight.Request("anna@contoso.com", l);
            T.Check(r.EndsWith("Autopilot and task sequences.", StringComparison.Ordinal) && !r.Contains("phones and tablets, and"), "request: no phones when only the role is missing");
            l = SetupPreflight.IntuneRead(DemoWizardWeb.Token("User.Read"), delegate { return 200; });
            T.Check(SetupPreflight.Request("", l).EndsWith("Autopilot and task sequences.", StringComparison.Ordinal), "request: the old call keeps the old sentence");
            T.Eq("", SetupPreflight.Request("x", SetupPreflight.IntuneRead(DemoWizardWeb.Token(All), delegate { return 200; }, true)), "request: nothing to ask is empty");
            T.Eq("", SetupPreflight.Request("x", null), "request: no lines");
        }
    }
}
