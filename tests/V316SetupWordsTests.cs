namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;

    // 3.1.6: the pages of Set up a customer say what is true and name only what is on the screen.
    public static class V316SetupWordsTests
    {
        static PreflightLine L(string id, PreflightState s)
        {
            PreflightLine p = new PreflightLine();
            p.Id = id;
            p.State = s;
            return p;
        }

        static List<PreflightLine> Lines(params PreflightLine[] l)
        {
            return new List<PreflightLine>(l);
        }

        public static void Run()
        {
            Missing();
            Denied();
            Errors();
            Plan();
            Next();
            Own();
            Fitting();
            Window();
        }

        static void Missing()
        {
            string t = SetupPreflight.MissingText(SetupDestinations.Azure, Lines(L("role", PreflightState.Missing)));
            T.Check(t.Contains("You can go on with Next, but Add to Intune will not work until it is there."), "missing: Next is open, and what fails later is said: " + t);
            T.Check(SetupPreflight.MissingText(SetupDestinations.Intune, Lines(L("role", PreflightState.Missing))).Contains("the list of devices will not work"), "missing: for Intune only it is the list");
            T.Check(SetupPreflight.MissingText(SetupDestinations.Azure, Lines(L("storage", PreflightState.Missing), L("role", PreflightState.Ok))).Contains("but Set up storage will not"), "missing: the storage role");
            T.Check(!SetupPreflight.MissingText(SetupDestinations.Azure, Lines(L("role", PreflightState.Ok))).Contains("You can go on"), "missing: nothing missing, nothing said");
        }

        static void Denied()
        {
            List<PreflightLine> l = Lines(L("storage", PreflightState.Ok), L("provider", PreflightState.Ok));
            T.Check(SetupPreflight.MarkDenied(l, new SetupException("Your account may not create the storage account x. It needs a role.", 403, "AuthorizationFailed")), "denied: the refusal is taken");
            T.Check(l[0].State == PreflightState.Missing && SetupPreflight.AnyMissing(l), "denied: the line no longer says Ready");
            T.Check(SetupPreflight.Request("a@b.c", l).Contains("Contributor"), "denied: and the request asks for the role");
            l = Lines(L("storage", PreflightState.Ok));
            T.Check(!SetupPreflight.MarkDenied(l, new SetupException("An Azure Policy of the subscription does not allow this.", 403, "RequestDisallowedByPolicy")) && l[0].State == PreflightState.Ok, "denied: a policy is no missing role");
            T.Check(!SetupPreflight.MarkDenied(l, new SetupException("busy", 503, "")) && !SetupPreflight.MarkDenied(l, new IOException("x")) && !SetupPreflight.MarkDenied(null, null), "denied: nor is any other failure");
        }

        static void Errors()
        {
            string p1 = SetupErrors.Graph(400, "Request_BadRequest", "Tenant does not have premium license", "make the device group", SetupErrors.GraphUse.Groups);
            T.Check(p1.Contains("step 3"), "group: Add customer has a step 3 with these choices");
            SetupProblem w = SetupErrorMap.Explain(new SetupException(p1, 400, ""), "add the agent to Intune");
            T.Check(!w.Text.Contains("step 3") && w.Text.Contains("A group you pick"), "group: Set up a customer names its own choice: " + w.Text);
            string denied = SetupErrors.Graph(403, "Forbidden", "no", "make the device group", SetupErrors.GraphUse.Groups);
            w = SetupErrorMap.Explain(new SetupException(denied, 403, ""), "add the agent to Intune");
            T.Check(!w.Text.Contains("step 3") && w.Text.Contains("A group you pick"), "group: also when the account may not make one: " + w.Text);
            string cards = File.ReadAllText("src/Ui.SetupWizard.cs");
            T.Check(cards.Contains("SetupWizard.TargetGroup, \"A group you pick\""), "group: the choice has that name");

            SetupProblem late = SetupErrorMap.ExplainSignIn(BrowserErrors.TimedOut(3, GraphClient.DefaultClientId), "sign in to Intune");
            T.Check(late.Do.Contains("press Retry, then Sign in with a code instead") && !late.Text.Contains("You can sign in with a code instead."), "timeout: how to get to the button that is not there yet: " + late.Do);

            T.Eq(SignInText.AzureApp, SetupErrors.AppName(Arm.ClientId), "app: one name for the Azure app");
            T.Eq(SignInText.GraphApp, SetupErrors.AppName(GraphClient.DefaultClientId), "app: and for the Graph app");
            T.Check(TenantGate.Question("Northwind Traders", DemoWizardWeb.TenantId, "", "").StartsWith("Is this the tenant of Northwind Traders?", StringComparison.Ordinal), "question: no Traders's");
        }

        static void Plan()
        {
            string plan = "Add the step A.\nAdd the step B.\n" + TsAgentPlan.CodeInCommandLine;
            T.Eq("Add the step A.\nAdd the step B.", SetupWays.PlanShown(plan, false), "plan: no package yet, so nothing is said about a code in the command line");
            T.Eq(plan, SetupWays.PlanShown(plan, true), "plan: a package without the file still gets the warning");
            T.Eq("", SetupWays.PlanShown(null, false), "plan: none");
        }

        static void Next()
        {
            SetupWizardState s = new SetupWizardState();
            s.Destination = SetupDestinations.Azure;
            s.Place = SetupWizard.PlaceCustomer;
            T.Check(SetupWords.Next(s, SetupWizard.SignIn, false).Contains("you sign in to Azure, for the storage"), "next: the second sign-in is said before it comes");
            s.StorageDone = true;
            T.Check(!SetupWords.Next(s, SetupWizard.SignIn, false).Contains("sign in to Azure"), "next: not when the storage is there");
            T.Check(!SetupWays.InternetWarning.Contains("web server") && SetupWays.InternetWarningServer.Contains("your own web server"), "words: your own web server only where it is offered");
            T.Check(!SetupWaiting.Turns.Contains("turns on"), "done: Open the device list is never greyed out");
        }

        static void Own()
        {
            T.Eq("Your organization's Intune, in your organization's tenant.", SetupWords.For("The customer's Intune, in the customer's tenant.", true), "own: the words for your own organization");
            T.Eq("The customer's Intune", SetupWords.For("The customer's Intune", false), "own: a customer stays a customer");
            T.Check(SetupAsk.Label(true) == "Copy request" && SetupAsk.Label(false) == SetupAsk.ButtonLabel, "own: the request goes to a colleague");
            WizardGate g = new WizardGate();
            g.Step = SetupWizard.SignIn;
            g.NeedsIntune = g.OwnOrg = true;
            T.Eq("Sign in to your organization's Intune above.", SetupWizard.Blocked(g), "own: the reason beside the button too");
        }

        static void Fitting()
        {
            int[] w = { 100, 100, 100, 100 };
            T.Eq(4, FirstRun.Fitting(w, 400, 60), "fit: all fit, no More");
            T.Eq(3, FirstRun.Fitting(w, 399, 60), "fit: one too many goes under More");
            T.Eq(1, FirstRun.Fitting(w, 170, 60), "fit: More has its own room");
            T.Eq(0, FirstRun.Fitting(w, 40, 60), "fit: no room at all");
        }

        static void Window()
        {
            string ui = File.ReadAllText("src/Ui.SetupWizard.cs"), ways = File.ReadAllText("src/Ui.SetupWays.cs");
            T.Check(!ui.Contains("waitList.Enabled = false"), "done: the button the text points at works");
            T.Check(ways.Contains("IntuneSignInRows(l,") && ui.Contains("SignInStrip(false, null, admin, bGraph, bTenant)") && !ways.Contains("\"Copy code and open\""), "devices: the sign-in has the message to the admin, another tenant, and the right words while it waits");
            T.Check(ways.Contains("if (id == SetupWizard.TargetGroup && state.Target == id && IntuneReady) GroupRows(l);"), "devices: the search is under its choice");
            T.Check(!ui.Contains("from before 2.8.1"), "words: no version nobody here had");
            T.Check(ui.Contains("Open(StatusDestination.GuideLink)"), "status: a button to the guide, not a file path");
            int plain = ui.IndexOf("if (sel == \"where-plain\")", StringComparison.Ordinal), any = ui.IndexOf("sel.StartsWith(\"where-\"", StringComparison.Ordinal);
            T.Check(plain > 0 && plain < any, "demo: where-plain is not taken for a destination");
            T.Check(File.ReadAllText("src/Ui.SetupNames.cs").Contains("namesOpen.Add(\"storage\");\n            Rebuild();"), "demo: the Names card is open in its pictures");
        }
    }
}
