namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;

    // Remove everything: the plan read from made-up Intune, Azure and site answers, the rules that keep what is not
    // TrackVice's, typing the name, a run that goes on after a failure, and running twice.
    public static class OffboardTests
    {
        public static void Run()
        {
            PlanFromAnswers();
            GroupRules();
            StorageRules();
            SharedTenant();
            Confirm();
            NothingWhenUnticked();
            ContinueOnError();
            Twice();
            Sccm();
            Local();
            NotSignedIn();
            Hosted();
            HostedAccount();
            Report();
            GroupAfterAccount();
            Tenants();
            Folder();
            SccmUnread();
            HostedLinksOff();
            SignInGates();
            SignInReadAgain();
            HostedWithoutKey();
            RetryAfterSignIn();
            ExpiredSignIn();
            VaultSignIn();
            SiteNotConfirmed();
            RenamedGroup();
            CafResourceGroup();
            TenantOnRetry();
            KeepUnticked();
            SavedNames();
        }

        // The names Set up a customer kept on the customer are used first, with the same rules.
        static void SavedNames()
        {
            // The storage account, without a customer code or a viewer link.
            World w = new World(true);
            w.Secrets.Save("CustomerCode." + OffboardDemo.Customer, null);
            w.X.Customer.AgentLocation = "";
            w.X.Customer.Names = new CustomerNames();
            T.Check(Item(w.Plan(), "storage-links") == null, "offboard names: without them the account is not known");
            w.X.Customer.Names.StorageAccount = DemoOffboardWeb.CustomerAccount;
            OffboardPlan p = w.Plan();
            T.Check(Item(p, "storage-links") != null && Item(p, "storage-links").Offered && Item(p, "storage-account").Offered, "offboard names: the recorded storage account is read");
            // The resource group with a custom name: deleted only when it holds only the account.
            w = new World(true);
            w.Web.CustomerGroup = "rg-fabrikam-storage";
            w.Web.GroupHasOthers = false;
            T.Check(Item(w.Plan(), "storage-group").Refused != null, "offboard names: a custom group that is not recorded is kept");
            w.X.Customer.Names = new CustomerNames();
            w.X.Customer.Names.ResourceGroup = "rg-fabrikam-storage";
            p = w.Plan();
            OffboardItem g = Item(p, "storage-group");
            T.Check(g.Offered, "offboard names: the recorded group is offered");
            Item(p, "storage-account").Checked = true;
            g.Checked = true;
            OffboardRunner.Run(p, null);
            T.Check(g.State == OffboardState.Done && w.Web.Deleted.Contains("rg/" + DemoOffboardWeb.SubCustomer), "offboard names: and deleted after the account");
            w = new World(true);
            w.Web.CustomerGroup = "rg-fabrikam-storage";
            w.X.Customer.Names = new CustomerNames();
            w.X.Customer.Names.ResourceGroup = "rg-fabrikam-storage";
            T.Check(Item(w.Plan(), "storage-group").Refused.Contains("kv-fabrikam-ops"), "offboard names: the recorded group with other resources is kept");
            T.Check(!OffboardStorage.Recorded("rg-other", "rg-fabrikam-storage") && !OffboardStorage.Recorded("rg-other", ""), "offboard names: only that group");
            // The script title and the group ID.
            w = new World(true);
            w.X.Way.ScriptId = "";
            w.Web.ScriptTitle = "Intune - TrackVice agent - Fabrikam";
            w.Web.GroupDisplay = "grp-fabrikam-autopilot";
            w.X.Customer.Names = new CustomerNames();
            T.Check(Item(w.Plan(), "intune-script-") == null, "offboard names: a script with another name is not found without the title");
            w.X.Customer.Names.ScriptTitle = "Intune - TrackVice agent - Fabrikam";
            w.X.Customer.Names.GroupId = DemoOffboardWeb.GroupId;
            p = w.Plan();
            OffboardItem s = Item(p, "intune-script-");
            T.Check(s != null && s.Offered && s.Checked && s.Title.Contains("Intune - TrackVice agent - Fabrikam"), "offboard names: the script is found by its recorded title");
            T.Check(Item(p, "intune-group").Offered && Item(p, "intune-group").Title.Contains("grp-fabrikam-autopilot"), "offboard names: the group by its recorded ID");
            w.Web.ForeignGroup = true;
            T.Check(Item(w.Plan(), "intune-group").Refused != null, "offboard names: a recorded group without TrackVice's marks is kept");
        }

        // Review 1. The group is found by the ID recorded for the customer, then its recorded name, then the groups the
        // script is assigned to (with TrackVice's marks), then the fixed name.
        static void RenamedGroup()
        {
            World w = new World(true);
            w.Web.GroupDisplay = "grp-trackvice-fabrikam-weu";
            w.X.Way.IntuneGroupId = DemoOffboardWeb.GroupId;
            OffboardItem g = Item(w.Plan(), "intune-group");
            T.Check(g.Offered && g.Title.Contains("grp-trackvice-fabrikam-weu"), "offboard group: found by the recorded ID after a rename: " + g.Title);
            w = new World(true);
            w.Web.GroupDisplay = "grp-trackvice-fabrikam-weu";
            w.X.Way.IntuneGroup = "grp-trackvice-fabrikam-weu";
            g = Item(w.Plan(), "intune-group");
            T.Check(g.Offered && g.Title.Contains("grp-trackvice-fabrikam-weu"), "offboard group: found by the recorded name");
            w = new World(true);
            w.Web.GroupDisplay = "Autopilot devices (renamed)";
            g = Item(w.Plan(), "intune-group");
            T.Check(g.Offered && g.Title.Contains("renamed"), "offboard group: found through the script's assignment, with TrackVice's marks");
            OffboardRunner.Run(w.Plan(), null);
            T.Check(w.Web.Deleted.Contains(DemoOffboardWeb.GroupId), "offboard group: the renamed group is deleted");
            w = new World(true);
            w.Web.GroupDisplay = "Autopilot devices (renamed)";
            w.Web.ForeignGroup = true;
            g = Item(w.Plan(), "intune-group");
            T.Check(g.Absent, "offboard group: an assigned group without TrackVice's marks is not taken for it");
            w = new World(true);
            w.Web.GroupDisplay = "grp-other";
            w.X.Way.IntuneGroupId = DemoOffboardWeb.GroupId;
            w.Web.ForeignGroup = true;
            g = Item(w.Plan(), "intune-group");
            T.Check(g.Refused != null, "offboard group: the recorded group is still refused without TrackVice's marks");
        }

        // Review 3. The CAF resource group rg-trackvice-<customer>-<region> may go, only when it holds only the account.
        static void CafResourceGroup()
        {
            T.Check(OffboardStorage.OurGroup("rg-trackvice") && OffboardStorage.OurGroup("rg-trackvice-fabrikam-weu") && OffboardStorage.OurGroup("RG-TRACKVICE-koege-neu"), "offboard rg: TrackVice's names");
            T.Check(!OffboardStorage.OurGroup("rg-trackvice-") && !OffboardStorage.OurGroup("rg-trackvicex") && !OffboardStorage.OurGroup("rg-fabrikam") && !OffboardStorage.OurGroup("rg-trackvice-a/b") && !OffboardStorage.OurGroup(null), "offboard rg: not others");
            World w = new World(true);
            w.Web.CustomerGroup = "rg-trackvice-fabrikam-weu";
            OffboardPlan p = w.Plan();
            OffboardItem g = Item(p, "storage-group");
            T.Check(g.Refused != null && g.Refused.Contains("kv-fabrikam-ops"), "offboard rg: the CAF group with a key vault is kept");
            w = new World(true);
            w.Web.CustomerGroup = "rg-trackvice-fabrikam-weu";
            w.Web.GroupHasOthers = false;
            p = w.Plan();
            g = Item(p, "storage-group");
            T.Check(g.Offered && g.Title.Contains("rg-trackvice-fabrikam-weu"), "offboard rg: the CAF group with only the account is offered");
            Item(p, "storage-account").Checked = true;
            g.Checked = true;
            OffboardRunner.Run(p, null);
            T.Check(g.State == OffboardState.Done && w.Web.Deleted.Contains("rg/" + DemoOffboardWeb.SubCustomer), "offboard rg: and deleted after the account" + (p.AnyFailed ? ": " + p.Report("t", DateTime.Now) : ""));
            w = new World(true);
            w.Web.CustomerGroup = "rg-fabrikam-storage";
            w.Web.GroupHasOthers = false;
            T.Check(Item(w.Plan(), "storage-group").Refused != null, "offboard rg: another group is never deleted");
        }

        // Review 5. Before each step the token's tenant is checked: a retry after signing in to another tenant is refused.
        static void TenantOnRetry()
        {
            World w = new World(true);
            string token = OffboardDemo.Token(w.Web.TenantId);
            w.X.Graph = delegate { return token; };
            w.X.GraphUsage = w.X.Graph;
            OffboardPlan p = w.Plan();
            w.Web.Fault = delegate (WebCall c) { return c.Method == "DELETE" && c.Url.Contains("/groups/") ? new WebReply(401, "{\"error\":{\"code\":\"InvalidAuthenticationToken\"}}") : null; };
            OffboardRunner.Run(p, null);
            OffboardItem g = Item(p, "intune-group");
            T.Check(g.State == OffboardState.Failed && g.SignInFailed, "offboard tenant: the expired sign-in fails the step");
            w.Web.Fault = null;
            token = OffboardDemo.Token("0f3b5e21-8c4d-4a7e-9b1f-2d6c8e0a4b57");
            OffboardRunner.Run(p, null);
            T.Check(g.State == OffboardState.Failed && g.SignInFailed && g.Result.Contains("0f3b5e21") && !w.Web.Deleted.Contains(DemoOffboardWeb.GroupId), "offboard tenant: a sign-in in another tenant is refused: " + g.Result);
            T.Eq(OffboardState.Held, Item(p, "forget").State, "offboard tenant: forgetting still waits");
            token = OffboardDemo.Token(w.Web.TenantId);
            OffboardRunner.Run(p, null);
            T.Check(g.State == OffboardState.Done && !p.AnyFailed, "offboard tenant: the customer's tenant again, Retry runs");
            OffboardTenant t = OffboardTenant.Of("Intune", delegate { return OffboardDemo.Token(w.Web.TenantId); }, true, "Fabrikam", "");
            T.Check(t.Refusal(false) == null && t.Refusal(true) != null && t.Refusal(true).Contains("no tenant is recorded"), "offboard tenant: a retry for a customer without a tenant is refused");
            OffboardTenant own = OffboardTenant.Of("Azure", delegate { return OffboardDemo.Token(w.Web.TenantId); }, false, "", "");
            T.Check(own.Refusal(true) == null, "offboard tenant: Hosted storage needs no customer tenant");
            string later = "e.e.e";
            OffboardTenant unknown = OffboardTenant.Of("Intune", delegate { return later; }, true, "Fabrikam", "fabrikam.onmicrosoft.com");
            later = OffboardDemo.Token(w.Web.TenantId);
            T.Check(unknown.Refusal(true) != null, "offboard tenant: a tenant that was not known at the read is not trusted later");
        }

        // A step waiting for a sign-in that was unticked stays unticked after the sign-in.
        static void KeepUnticked()
        {
            World w = new World(false);
            OffboardPlan p = w.Plan();
            Item(p, "intune-signin").Checked = false;
            OffboardDemo.SignIn(w.X, OffboardNeed.Intune);
            OffboardPlan q = w.Plan();
            OffboardSignIn.Keep(p, q);
            bool any = false;
            foreach (OffboardItem i in q.Items) if (i.Area == OffboardArea.Intune && i.Offered && i.Checked) any = true;
            T.Check(!any, "offboard keep: the Intune steps stay unticked after the sign-in");
            T.Check(Item(q, "forget").Checked, "offboard keep: other steps as they were");
            World v = new World(false);
            OffboardPlan a = v.Plan();
            OffboardDemo.SignIn(v.X, OffboardNeed.Intune);
            OffboardPlan b = v.Plan();
            OffboardSignIn.Keep(a, b);
            T.Check(Item(b, "intune-script-").Checked, "offboard keep: left ticked, they come ticked");
        }

        // 1. A ticked step whose sign-in is missing is shown, does not run, and holds Next until a sign-in or Continue
        // without these.
        static void SignInGates()
        {
            World w = new World(false);
            OffboardPlan p = w.Plan();
            OffboardItem st = Item(p, "storage-signin"), it = Item(p, "intune-signin");
            T.Check(st.Offered && st.Checked && st.NeedMissing && st.Need == OffboardNeed.Azure, "offboard sign-in: the storage step waits for Azure, ticked");
            T.Check(it.Offered && it.Checked && it.NeedMissing && it.Need == OffboardNeed.Intune, "offboard sign-in: the Intune step waits for Intune, ticked");
            T.Check(!st.Manual && !it.Manual, "offboard sign-in: not a step by hand any more");
            T.Check(it.NeedLine == "Needs sign-in to Intune (ada@fabrikam.com)", "offboard sign-in: whose sign-in, from the kept account: " + it.NeedLine);
            T.Check(st.NeedLine == "Needs sign-in to Azure (fabrikam.onmicrosoft.com)", "offboard sign-in: the tenant when no account is known: " + st.NeedLine);
            T.Check(!st.WillRun && !it.WillRun && !p.Chosen().Contains(st), "offboard sign-in: a step without its sign-in is not run");
            T.Eq(2, p.Blocked().Count, "offboard sign-in: two ticked steps wait");
            string why = OffboardConfirm.Missing(p);
            T.Check(why != null && why.Contains("Sign in to Azure (fabrikam.onmicrosoft.com) and Intune (ada@fabrikam.com)") && why.Contains("continue without"), "offboard sign-in: Next says which sign-ins: " + why);
            OffboardRunner.Run(p, null);
            T.Check(st.State == OffboardState.Skipped && it.State == OffboardState.Skipped, "offboard sign-in: the runner never runs them");
            T.Check(p.Report("t", DateTime.Now).Contains("Needs sign-in to Intune"), "offboard sign-in: the report says why they did not run");
            p = w.Plan();
            T.Eq(2, OffboardSignIn.WithoutBlocked(p), "offboard sign-in: Continue without these unticks both");
            T.Check(!Item(p, "storage-signin").Checked && !Item(p, "intune-signin").Checked && OffboardConfirm.Missing(p) == null && p.Chosen().Count > 0, "offboard sign-in: then Next goes on with the rest");
            T.Check(Item(p, "forget").WillRun, "offboard sign-in: forgetting needs no sign-in");
        }

        // 2. After a sign-in the plan reads again: the real steps replace the one that waited, and switches stay.
        static void SignInReadAgain()
        {
            World w = new World(false);
            OffboardPlan p = w.Plan();
            Item(p, "forget").Checked = false;
            OffboardDemo.SignIn(w.X, OffboardNeed.Intune);
            OffboardPlan q = w.Plan();
            OffboardSignIn.Keep(p, q);
            T.Check(Item(q, "intune-signin") == null && Item(q, "intune-script-") != null && Item(q, "intune-script-").Need == OffboardNeed.Intune && !Item(q, "intune-script-").NeedMissing, "offboard read again: the Intune steps after the sign-in");
            T.Check(!Item(q, "forget").Checked, "offboard read again: a switch set before stays");
            T.Eq(1, q.Blocked().Count, "offboard read again: only Azure still waits");
            OffboardDemo.SignIn(w.X, OffboardNeed.Azure);
            OffboardPlan r = w.Plan();
            OffboardSignIn.Keep(q, r);
            T.Check(r.Blocked().Count == 0 && Item(r, "storage-links").Offered && Item(r, "storage-links").Need == OffboardNeed.Azure, "offboard read again: nothing waits after both sign-ins");
            T.Check(OffboardConfirm.Missing(r) == null, "offboard read again: Next goes on");
        }

        static World HostedWorld(Func<OwnStorage> keyed)
        {
            World w = new World(true);
            OwnStorage own = Own();
            own.Key = "";
            w.X.Own = own;
            w.X.OwnKeyed = keyed;
            CustomerCode code = new CustomerCode();
            code.Name = OffboardDemo.Customer;
            code.Upload = "https://" + DemoOffboardWeb.HostedAccount + ".blob.core.windows.net/tv-contoso?si=upload&sv=2022-11-02&sr=c&sig=demo";
            CustomerCodes.Save(w.Secrets, OffboardDemo.Customer, code.ToString());
            w.X.Customer.AgentLocation = "https://" + DemoOffboardWeb.HostedAccount + ".blob.core.windows.net/tv-contoso?si=viewer&sv=2022-11-02&sr=c&sig=demo";
            return w;
        }

        // 5. Hosted storage without a kept key: the steps wait for Azure, and run with the key read through the sign-in.
        static void HostedWithoutKey()
        {
            OwnStorage keyedOwn = Own();
            bool signedIn = false;
            World w = HostedWorld(null);
            T.Check(!w.X.Own.KeyKept, "offboard hosted key: the key is not kept");
            w.X.OwnKeyed = delegate { if (!signedIn) throw new SetupException("Sign in to Azure first. The account key of Hosted storage is not kept on this PC.", 401, OffboardSignIn.Code); return keyedOwn; };
            OffboardPlan p = w.Plan();
            OffboardItem links = Item(p, "storage-links"), del = Item(p, "storage-container");
            T.Check(links != null && links.Checked && links.NeedMissing && links.Need == OffboardNeed.Azure, "offboard hosted key: stop the links waits for Azure");
            T.Check(del != null && del.NeedMissing && !del.Checked, "offboard hosted key: the container waits too");
            T.Check(OffboardConfirm.Missing(p) != null && OffboardConfirm.Missing(p).Contains("Azure"), "offboard hosted key: Next waits for Azure");
            signedIn = true;
            OffboardPlan q = w.Plan();
            OffboardSignIn.Keep(p, q);
            links = Item(q, "storage-links");
            del = Item(q, "storage-container");
            T.Check(!links.NeedMissing && links.WillRun && del.Detail.Contains("1840 blobs"), "offboard hosted key: after the sign-in the key is read, with the size");
            del.Checked = true;
            OffboardRunner.Run(q, null);
            T.Check(links.State == OffboardState.Done && del.State == OffboardState.Done && Item(q, "forget").State == OffboardState.Done, "offboard hosted key: the steps run with the key read for them" + (q.AnyFailed ? ": " + q.Report("t", DateTime.Now) : ""));
            T.Check(w.Web.Deleted.Contains(DemoOffboardWeb.HostedAccount + "/tv-contoso"), "offboard hosted key: the container is deleted");
            // Without a way to sign in at all, the steps still wait instead of failing.
            World none = HostedWorld(null);
            OffboardPlan n = none.Plan();
            T.Check(Item(n, "storage-links").NeedMissing && n.Blocked().Count >= 1, "offboard hosted key: no sign-in, the steps wait");
        }

        // 3. A step that failed for its sign-in offers Sign in; Retry after it runs the step and what waited for it.
        static void RetryAfterSignIn()
        {
            OwnStorage keyedOwn = Own();
            bool signedIn = true;
            World w = HostedWorld(null);
            w.X.OwnKeyed = delegate { if (!signedIn) throw new SetupException("Sign in to Azure first. The account key of Hosted storage is not kept on this PC.", 401, OffboardSignIn.Code); return keyedOwn; };
            OffboardPlan p = w.Plan();
            Item(p, "storage-container").Checked = true;
            T.Check(OffboardConfirm.Missing(p) == null, "offboard retry: signed in, Next goes on");
            // The sign-in is gone before the run, as when it expired.
            signedIn = false;
            OffboardRunner.Run(p, null);
            OffboardItem links = Item(p, "storage-links"), del = Item(p, "storage-container"), forget = Item(p, "forget");
            T.Check(links.State == OffboardState.Failed && links.SignInFailed && del.SignInFailed, "offboard retry: the steps fail for the sign-in");
            T.Eq(OffboardState.Held, forget.State, "offboard retry: forgetting waits");
            T.Eq(2, p.FailedForSignIn().Count, "offboard retry: both offer Sign in");
            T.Check(Item(p, "intune-group").State == OffboardState.Done && !Item(p, "intune-group").SignInFailed, "offboard retry: the others ran");
            signedIn = true;
            OffboardRunner.Run(p, null);
            T.Check(links.State == OffboardState.Done && del.State == OffboardState.Done && !links.SignInFailed, "offboard retry: Retry after the sign-in runs them");
            T.Check(forget.State == OffboardState.Done && !p.AnyFailed && p.FailedForSignIn().Count == 0, "offboard retry: and forgets last");
        }

        // 3. An expired sign-in (HTTP 401) is a failure Sign in fixes; another failure is not.
        static void ExpiredSignIn()
        {
            World w = new World(true);
            OffboardPlan p = w.Plan();
            w.Web.Fault = delegate (WebCall c) { return c.Method == "DELETE" && c.Url.Contains("/groups/") ? new WebReply(401, "{\"error\":{\"code\":\"InvalidAuthenticationToken\",\"message\":\"Lifetime validation failed, the token is expired.\"}}") : null; };
            OffboardRunner.Run(p, null);
            OffboardItem g = Item(p, "intune-group");
            T.Check(g.State == OffboardState.Failed && g.SignInFailed && g.Need == OffboardNeed.Intune, "offboard expired: a 401 offers Sign in to Intune");
            w.Web.Fault = null;
            OffboardRunner.Run(p, null);
            T.Check(g.State == OffboardState.Done && !p.AnyFailed, "offboard expired: Retry after it runs");
            T.Check(!OffboardSignIn.IsSignInError(new SetupException("Your account may not delete the group.", 403, "Forbidden")), "offboard expired: a refusal is not a sign-in");
            T.Check(OffboardSignIn.IsSignInError(new SetupException("The Azure sign-in has expired. Sign in again.")), "offboard expired: the Azure text is");
            w = new World(true);
            p = w.Plan();
            w.Web.Fault = delegate (WebCall c) { return c.Method == "DELETE" && c.Url.Contains("/groups/") ? new WebReply(500, "{}") : null; };
            OffboardRunner.Run(p, null);
            T.Check(Item(p, "intune-group").State == OffboardState.Failed && !Item(p, "intune-group").SignInFailed, "offboard expired: a server error offers no Sign in");
        }

        // 4. The Key Vault: its sign-in is offered on the step, not as a step by hand.
        static void VaultSignIn()
        {
            World w = new World(false);
            OffboardDemo.SignIn(w.X, OffboardNeed.Intune);
            OffboardDemo.SignIn(w.X, OffboardNeed.Azure);
            OffboardDemo.UseVault(w.X, w.Vault);
            w.Settings.Set("VaultAccount", "ada@contoso.com");
            OffboardPlan p = w.Plan();
            OffboardItem v = Item(p, "vault");
            T.Check(v != null && !v.Manual && v.Offered && v.NeedMissing && v.Need == OffboardNeed.Vault && !v.Checked, "offboard vault: waits for its sign-in, not ticked");
            T.Check(v.NeedLine == "Needs sign-in to the Key Vault (ada@contoso.com)", "offboard vault: whose: " + v.NeedLine);
            T.Check(OffboardConfirm.Missing(p) == null, "offboard vault: not ticked, it does not hold Next");
            v.Checked = true;
            T.Check(OffboardConfirm.Missing(p) != null && OffboardConfirm.Missing(p).Contains("the Key Vault"), "offboard vault: ticked, Next waits for its sign-in");
            OffboardDemo.SignIn(w.X, OffboardNeed.Vault);
            OffboardPlan q = w.Plan();
            OffboardSignIn.Keep(p, q);
            v = Item(q, "vault");
            T.Check(!v.NeedMissing && v.Checked && v.WillRun, "offboard vault: after the sign-in the delete is offered, still ticked");
            OffboardRunner.Run(q, null);
            T.Check(v.State == OffboardState.Done && w.Vault.Vault.Secrets.Count == 0, "offboard vault: and deleted");
        }

        // The Configuration Manager server not confirmed: a step that waits for Connect.
        static void SiteNotConfirmed()
        {
            World w = new World(true);
            w.X.Site = null;
            w.X.SiteProblem = "the server was not confirmed";
            w.X.SiteNotConfirmed = true;
            OffboardPlan p = w.Plan();
            OffboardItem s = Item(p, "sccm-signin");
            T.Check(s != null && s.Need == OffboardNeed.Sccm && s.Blocked && s.NeedLine.Contains("CM01.fabrikam.com"), "offboard site: waits for a connection to the server");
            T.Check(OffboardSignIn.Button(OffboardNeed.Sccm) == "Connect" && OffboardConfirm.Missing(p).Contains("Connect to Configuration Manager"), "offboard site: Connect, said under Next: " + OffboardConfirm.Missing(p));
        }

        // 1. The resource group never takes an account its rules keep.
        static void GroupAfterAccount()
        {
            World w = new World(true);
            w.Web.GroupHasOthers = false;
            OffboardPlan p = w.Plan();
            OffboardItem a = Item(p, "storage-account"), g = Item(p, "storage-group");
            T.Check(a.Offered && g.Offered && g.Requires == "storage-account", "offboard rg: offered, after the account");
            g.Checked = true;
            T.Check(OffboardConfirm.Missing(p) != null, "offboard rg: the group alone cannot be confirmed");
            OffboardRunner.Run(p, null);
            T.Eq(OffboardState.Skipped, g.State, "offboard rg: the group alone does not run");
            T.Check(!w.Web.Deleted.Contains(DemoOffboardWeb.CustomerAccount) && !w.Web.Deleted.Contains("rg/" + DemoOffboardWeb.SubCustomer), "offboard rg: nothing deleted");
            bool threw = false;
            try { OffboardStorage.DeleteGroup(w.X.Azure, DemoOffboardWeb.SubCustomer, "rg-trackvice", "/subscriptions/" + DemoOffboardWeb.SubCustomer + "/resourceGroups/rg-trackvice/providers/Microsoft.Storage/storageAccounts/" + DemoOffboardWeb.CustomerAccount); }
            catch (SetupException) { threw = true; }
            T.Check(threw && !w.Web.Deleted.Contains("rg/" + DemoOffboardWeb.SubCustomer), "offboard rg: deleting the group with the account in it is refused");
            GroupAfterForeign();
        }

        static void GroupAfterForeign()
        {
            World w = new World(true);
            w.Web.GroupHasOthers = false;
            OffboardPlan p = w.Plan();
            Item(p, "storage-account").Checked = true;
            Item(p, "storage-group").Checked = true;
            T.Check(OffboardConfirm.Missing(p) == null, "offboard rg: both ticked confirm");
            w.Web.CustomerHasForeign = true;
            OffboardRunner.Run(p, null);
            T.Eq(OffboardState.Failed, Item(p, "storage-account").State, "offboard rg: a foreign container added after the plan keeps the account");
            T.Eq(OffboardState.Held, Item(p, "storage-group").State, "offboard rg: and the group waits");
            T.Check(!w.Web.Deleted.Contains(DemoOffboardWeb.CustomerAccount) && !w.Web.Deleted.Contains("rg/" + DemoOffboardWeb.SubCustomer), "offboard rg: neither is deleted");
            w.Web.CustomerHasForeign = false;
            OffboardRunner.Run(p, null);
            T.Check(Item(p, "storage-account").State == OffboardState.Done && Item(p, "storage-group").State == OffboardState.Done && w.Web.Deleted.Contains("rg/" + DemoOffboardWeb.SubCustomer), "offboard rg: account first, then the empty group");
        }

        // 2. Tenant-wide Intune items only in the customer's known tenant.
        static void Tenants()
        {
            World w = new World(true);
            w.X.Customer.Tenant = "";
            OffboardPlan p = w.Plan();
            T.Check(Item(p, "intune-rem-").Refused != null && Item(p, "intune-group").Refused != null && Item(p, "intune-script-").Refused != null, "offboard tenant: no tenant recorded keeps the tenant-wide items");
            w = new World(true);
            w.Web.TenantDomain = "northwind.onmicrosoft.com";
            p = w.Plan();
            T.Check(Item(p, "intune-rem-").Refused != null && Item(p, "intune-rem-").Refused.Contains("fabrikam.onmicrosoft.com"), "offboard tenant: another tenant keeps them");
            w = new World(true);
            w.Web.CustomerName = true;
            w.X.Customer.Tenant = "";
            p = w.Plan();
            T.Check(Item(p, "intune-script-").Offered, "offboard tenant: the script named for the customer still goes");
            w = new World(true);
            w.X.Customer.Tenant = w.Web.TenantId;
            Customer other = new Customer();
            other.Name = "Fabrikam Labs";
            other.Tenant = w.Web.TenantId.ToUpperInvariant();
            w.Book.Add(other);
            p = w.Plan();
            T.Check(Item(p, "intune-group").Refused != null && Item(p, "intune-group").Refused.Contains("Fabrikam Labs"), "offboard tenant: another customer in the tenant keeps the group");
            w = new World(true);
            w.X.Customer.Tenant = w.Web.TenantId;
            p = w.Plan();
            T.Check(Item(p, "intune-group").Offered && Item(p, "intune-rem-").Offered, "offboard tenant: the tenant ID that matches");
        }

        // 4. The folder is deleted without following a link.
        static void Folder()
        {
            string tmp = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "tvoff-" + Guid.NewGuid().ToString("N"));
            string root = System.IO.Path.Combine(tmp, "TrackVice"), outside = System.IO.Path.Combine(tmp, "Outside");
            System.IO.Directory.CreateDirectory(System.IO.Path.Combine(root, "Logs"));
            System.IO.Directory.CreateDirectory(outside);
            System.IO.File.WriteAllText(System.IO.Path.Combine(root, "Logs", "a.log"), "x");
            System.IO.File.WriteAllText(System.IO.Path.Combine(outside, "keep.txt"), "keep");
            bool linked = Link(outside, System.IO.Path.Combine(root, "Logs", "elsewhere"));
            try
            {
                bool threw = false;
                try { OffboardFolder.Delete(outside, root); } catch (SetupException) { threw = true; }
                T.Check(threw && System.IO.File.Exists(System.IO.Path.Combine(outside, "keep.txt")), "offboard folder: only the TrackVice folder");
                string r = OffboardFolder.Delete(root, root);
                T.Check(!System.IO.File.Exists(System.IO.Path.Combine(root, "Logs", "a.log")), "offboard folder: its files go");
                T.Check(System.IO.File.Exists(System.IO.Path.Combine(outside, "keep.txt")), "offboard folder: a link is never followed");
                T.Check(linked, "offboard folder: the test made a link");
                if (linked) T.Check(r.Contains("not followed"), "offboard folder: says the link stayed: " + r);
                T.Check(OffboardFolder.Delete(root, root) != null, "offboard folder: twice is fine");
                if (linked)
                {
                    string lroot = System.IO.Path.Combine(tmp, "LinkRoot");
                    Link(outside, lroot);
                    threw = false;
                    try { OffboardFolder.Delete(lroot, lroot); } catch (SetupException) { threw = true; }
                    T.Check(threw && System.IO.File.Exists(System.IO.Path.Combine(outside, "keep.txt")), "offboard folder: a root that is a link is refused");
                }
            }
            finally
            {
                try { System.Diagnostics.Process.Start("rm", "-rf " + tmp).WaitForExit(); } catch (Exception) { }
            }
        }

        static bool Link(string target, string link)
        {
            try
            {
                if (Environment.OSVersion.Platform == PlatformID.Unix)
                {
                    System.Diagnostics.Process.Start("ln", "-s " + target + " " + link).WaitForExit();
                    return (new System.IO.DirectoryInfo(link).Attributes & System.IO.FileAttributes.ReparsePoint) != 0;
                }
            }
            catch (Exception) { }
            return false;
        }

        // 5. A task sequence that cannot be read keeps the package.
        static void SccmUnread()
        {
            MemorySmsSite s = OffboardDemo.Site();
            s.Xml.Remove("P0100245");
            List<OffboardItem> l = OffboardSccm.Plan(s, new MemoryPackageDelete(s), new MemoryCopies(), delegate { return DateTime.Now; });
            OffboardItem pkg = l.Find(delegate (OffboardItem i) { return i.Id.StartsWith("sccm-pkg-"); });
            T.Check(pkg.Refused != null && pkg.Refused.Contains("could not be read"), "offboard sccm: an unread task sequence keeps the package");
            bool threw = false;
            try { OffboardSccm.DeletePackage(s, new MemoryPackageDelete(s), s.Packages[0]); } catch (SetupException) { threw = true; }
            T.Check(threw && s.Packages.Count == 1, "offboard sccm: and the delete refuses too");
            s = OffboardDemo.Site();
            l = OffboardSccm.Plan(s, new MemoryPackageDelete(s), new MemoryCopies(), delegate { return DateTime.Now; });
            T.Check(l.Find(delegate (OffboardItem i) { return i.Id.StartsWith("sccm-pkg-"); }).Deletes, "offboard sccm: the package delete is in the summary");
        }

        // 6. Stopping every Hosted link is not ticked, and warns about the Key Vault.
        static void HostedLinksOff()
        {
            DemoOffboardWeb web = new DemoOffboardWeb();
            OwnStorage own = Own();
            Arm arm = new Arm(web, delegate { return "t"; });
            List<OffboardItem> l = OffboardStorage.PlanHostedAccount(arm, web, own, delegate { return own; }, delegate { return DateTime.UtcNow; }, true);
            OffboardItem links = l.Find(delegate (OffboardItem i) { return i.Id == "hosted-links"; });
            T.Check(!links.Checked && links.Detail.Contains("Key Vault") && links.Detail.Contains("customers you keep"), "offboard hosted: links not ticked, with the warning");
        }

        sealed class World
        {
            public DemoOffboardWeb Web = new DemoOffboardWeb();
            public CustomerBook Book = CustomerBook.Demo();
            public MemorySecrets Secrets = new MemorySecrets();
            public MemorySettingStore Settings = new MemorySettingStore();
            public MemorySmsSite Site = OffboardDemo.Site();
            // One update key for every world: making a new RSA key for each is slow.
            static readonly MemoryKeyStore SharedKeys = new MemoryKeyStore();
            public MemoryKeyStore Keys = SharedKeys;
            public DemoOffboardVault Vault = new DemoOffboardVault();
            public OffboardContext X;
            public readonly List<string> Extra = new List<string>();

            public World(bool signedIn)
            {
                X = OffboardDemo.Context(Web, Book, Secrets, Settings, Site, Keys);
                if (signedIn) OffboardDemo.SignedIn(X, Vault);
                X.ForgetExtra = delegate (string c) { Extra.Add(c); };
            }

            public OffboardPlan Plan()
            {
                return OffboardCustomer.Build(X);
            }
        }

        static OffboardItem Item(OffboardPlan p, string idStart)
        {
            foreach (OffboardItem i in p.Items) if (i.Id.StartsWith(idStart, StringComparison.Ordinal)) return i;
            return null;
        }

        static int Writes(DemoOffboardWeb w)
        {
            int n = 0;
            foreach (WebCall c in w.Calls) if (c.Method != "GET" && !(c.Method == "POST" && c.Url.Contains("/listKeys?"))) n++;
            return n;
        }

        static void PlanFromAnswers()
        {
            World w = new World(true);
            int before = Writes(w.Web);
            OffboardPlan p = w.Plan();
            T.Eq(before, Writes(w.Web), "offboard: reading the plan writes nothing");
            T.Eq(0, w.Site.Writes.FindAll(delegate (string s) { return s.StartsWith("delete") || s.StartsWith("restore"); }).Count, "offboard: reading the plan changes nothing on the site");
            OffboardItem links = Item(p, "storage-links");
            T.Check(links != null && links.Offered && links.Checked, "offboard: stop links offered and ticked");
            T.Check(links != null && links.Detail.Contains("upload-2") && links.Detail.Contains("agent-publish-2"), "offboard: the policies read live are named");
            T.Check(Item(p, "storage-live") != null && Item(p, "storage-live").Checked, "offboard: live view off offered");
            OffboardItem acct = Item(p, "storage-account");
            T.Check(acct != null && acct.Offered && !acct.Checked && acct.Deletes, "offboard: account offered, not ticked, a delete");
            T.Check(acct != null && acct.Detail.Contains("trackvice-live") && acct.Detail.Contains("2310 blobs"), "offboard: containers and sizes shown");
            OffboardItem rg = Item(p, "storage-group");
            T.Check(rg != null && rg.Refused != null && rg.Refused.Contains("kv-fabrikam-ops"), "offboard: resource group with a key vault is refused with why");
            T.Check(Item(p, "intune-assign-") != null && Item(p, "intune-script-") != null && Item(p, "intune-script-").Deletes, "offboard: script and its assignments");
            T.Check(Item(p, "intune-script-").Detail.Contains("ID this PC saved"), "offboard: the saved ID is recognised");
            T.Check(Item(p, "intune-assign-").Detail.Contains(AddCustomerRun.GroupName) && Item(p, "intune-assign-").Detail.Contains("Kiosk devices (excluded)"), "offboard: assignments named");
            T.Check(Item(p, "intune-rem-") != null && Item(p, "intune-rem-").Offered, "offboard: remediation that is TrackVice's");
            OffboardItem g = Item(p, "intune-group");
            T.Check(g != null && g.Offered && g.Detail.Contains("37 members"), "offboard: TrackVice's group only TrackVice uses is offered with its members");
            T.Check(Item(p, "sccm-ts-P0100231") != null && Item(p, "sccm-ts-P0100231").Offered, "offboard: the steps in the task sequence");
            T.Check(Item(p, "sccm-pkg-") != null && Item(p, "sccm-pkg-").Offered, "offboard: the package");
            OffboardItem v = Item(p, "vault");
            T.Check(v != null && v.Offered && !v.Checked, "offboard: the Key Vault secret is asked, not ticked");
            OffboardItem f = Item(p, "forget");
            T.Check(f != null && f.Checked && f.AfterAll, "offboard: forget last and only after the rest");
            List<OffboardItem> order = p.Ordered();
            T.Check(order[0].Area == OffboardArea.Storage && order[order.Count - 1].Id == "forget", "offboard: links stop first, this PC last");
        }

        static void GroupRules()
        {
            World w = new World(true);
            w.Web.ForeignGroup = true;
            OffboardItem g = Item(w.Plan(), "intune-group");
            T.Check(g.Refused != null && g.Refused.Contains("did not make"), "offboard: a group the customer made is never deleted");
            w = new World(true);
            w.Web.GroupUsedElsewhere = true;
            g = Item(w.Plan(), "intune-group");
            T.Check(g.Refused != null && g.Refused.Contains("Set wallpaper"), "offboard: a group something else uses is kept, with what");
            w = new World(true);
            w.X.GraphUsage = null;
            g = Item(w.Plan(), "intune-group");
            T.Check(g.Refused != null && g.Refused.Contains("37 members"), "offboard: without reading every policy a group with members is kept");
            w = new World(true);
            w.X.GraphUsage = null;
            w.Web.Members = 0;
            g = Item(w.Plan(), "intune-group");
            T.Check(g.Refused != null, "offboard: without reading every assignment list even an empty group stays");
            w = new World(true);
            w.Web.Members = 0;
            g = Item(w.Plan(), "intune-group");
            T.Check(g.Offered, "offboard: an empty group TrackVice made, nothing else assigned, may go");
            w = new World(true);
            OffboardPlan gp = w.Plan();
            w.Web.GroupUsedElsewhere = true;
            OffboardRunner.Run(gp, null);
            T.Eq(OffboardState.Failed, Item(gp, "intune-group").State, "offboard: the group is read again before it is deleted");
            T.Check(!w.Web.Deleted.Contains(DemoOffboardWeb.GroupId), "offboard: and kept when something else now uses it");
            OffboardIntune.Group x = new OffboardIntune.Group();
            x.Description = OffboardIntune.GroupMarkDescription;
            x.Nickname = OffboardIntune.GroupMarkNickname;
            x.Rule = AddCustomerRun.GroupRule;
            x.Members = 0;
            x.UsedBy = new List<string>();
            T.Check(OffboardIntune.GroupRefusal(x, null) == null, "offboard: group marks match");
            x.Rule = "(device.deviceOSType -eq \"Windows\")";
            T.Check(OffboardIntune.GroupRefusal(x, null) != null, "offboard: a changed rule is not TrackVice's");
        }

        static void StorageRules()
        {
            World w = new World(true);
            w.Web.CustomerHasForeign = true;
            OffboardPlan p = w.Plan();
            OffboardItem a = Item(p, "storage-account");
            T.Check(a.Refused != null && a.Refused.Contains("invoices"), "offboard: an account with a foreign container is refused, naming it");
            T.Check(Item(p, "storage-group").Refused != null, "offboard: so is its group");
            StorageFacts f = new StorageFacts();
            f.Group = "rg-monitoring";
            f.Tagged = true;
            f.Containers = new List<ContainerFact>();
            f.Shares = f.Queues = f.Tables = 0;
            f.GroupOthers = new List<string>();
            T.Check(OffboardStorage.AccountRefusal(f) == null, "offboard: an empty account may go");
            T.Check(OffboardStorage.GroupRefusal(f).Contains("rg-monitoring"), "offboard: a group TrackVice did not make is refused");
            f.Group = "rg-trackvice";
            T.Check(OffboardStorage.GroupRefusal(f) == null, "offboard: rg-trackvice with only the account may go");
            f.Shares = 2;
            T.Check(OffboardStorage.AccountRefusal(f).Contains("2 file shares"), "offboard: file shares keep the account");
            f.Shares = -1;
            T.Check(OffboardStorage.AccountRefusal(f).Contains("could not be read"), "offboard: unread shares keep the account");
            f.Shares = 0;
            f.Containers = null;
            T.Check(OffboardStorage.AccountRefusal(f) != null, "offboard: unlisted containers keep the account");
            f.Containers = new List<ContainerFact>();
            f.Tagged = false;
            T.Check(OffboardStorage.AccountRefusal(f).Contains("createdBy"), "offboard: an account without TrackVice's tag stays");
            T.Check(OffboardStorage.OursHosted("tv-contoso") && OffboardStorage.OursHosted(Arm.AgentFiles) && !OffboardStorage.OursHosted("backups"), "offboard: Hosted containers");
            T.Check(OffboardStorage.OursCustomer(Arm.Sessions) && !OffboardStorage.OursCustomer("tv-contoso"), "offboard: customer containers");
        }

        static void SharedTenant()
        {
            World w = new World(true);
            Customer other = new Customer();
            other.Name = "Fabrikam Test";
            other.Tenant = "fabrikam.onmicrosoft.com";
            w.Book.Add(other);
            OffboardPlan p = w.Plan();
            T.Check(Item(p, "intune-script-").Refused != null && Item(p, "intune-script-").Refused.Contains("Fabrikam Test"), "offboard: a tenant another customer uses keeps its script");
            T.Check(Item(p, "intune-assign-") == null, "offboard: and its assignments");
            T.Check(Item(p, "intune-group").Refused != null, "offboard: and its group");
            w = new World(true);
            w.Book.Add(other);
            w.Web.CustomerName = true;
            p = w.Plan();
            T.Check(Item(p, "intune-script-").Offered && Item(p, "intune-script-").Checked, "offboard: a script named for this customer goes, also in a shared tenant");
            T.Check(Item(p, "intune-group").Refused != null, "offboard: the shared group stays");
        }

        static void Confirm()
        {
            T.Check(OffboardConfirm.Matches("Fabrikam", "Fabrikam"), "offboard: the name confirms");
            T.Check(OffboardConfirm.Matches("  Fabrikam ", "Fabrikam"), "offboard: spaces at the ends do not count");
            T.Check(!OffboardConfirm.Matches("fabrikam", "Fabrikam"), "offboard: case counts");
            T.Check(!OffboardConfirm.Matches("Fabrika", "Fabrikam"), "offboard: part of the name does not");
            T.Check(!OffboardConfirm.Matches("", ""), "offboard: nothing does not");
            World w = new World(true);
            OffboardPlan p = w.Plan();
            Item(p, "storage-account").Checked = true;
            List<string> s = OffboardConfirm.Summary(p);
            T.Check(s.Exists(delegate (string x) { return x.Contains(DemoOffboardWeb.CustomerAccount); }) && s.Exists(delegate (string x) { return x.Contains("platform script"); }), "offboard: the summary lists Azure and Intune deletes");
            T.Check(!s.Exists(delegate (string x) { return x.Contains("Stop every link"); }), "offboard: and not the rest");
        }

        static void NothingWhenUnticked()
        {
            World w = new World(true);
            OffboardPlan p = w.Plan();
            foreach (OffboardItem i in p.Items) i.Checked = false;
            int before = Writes(w.Web);
            OffboardRunner.Run(p, null);
            T.Eq(before, Writes(w.Web), "offboard: nothing unticked is sent");
            T.Check(w.Book.Find(OffboardDemo.Customer) != null && CustomerCodes.Load(w.Secrets, OffboardDemo.Customer) != null, "offboard: nothing unticked is forgotten");
            T.Check(w.Site.Packages.Count == 1 && !w.Site.Writes.Exists(delegate (string s) { return s.StartsWith("restore") || s.StartsWith("delete"); }), "offboard: nothing unticked on the site");
            T.Check(p.Items.TrueForAll(delegate (OffboardItem i) { return i.State == OffboardState.Skipped || i.State == OffboardState.Waiting; }), "offboard: all kept");
        }

        static void ContinueOnError()
        {
            World w = new World(true);
            OffboardPlan p = w.Plan();
            w.Web.Fault = delegate (WebCall c) { return c.Method == "DELETE" && c.Url.Contains("/groups/") ? new WebReply(500, "{\"error\":{\"code\":\"InternalServerError\",\"message\":\"Try again later.\"}}") : null; };
            OffboardRunner.Run(p, null);
            T.Eq(OffboardState.Failed, Item(p, "intune-group").State, "offboard: the failing step fails");
            T.Eq(OffboardState.Done, Item(p, "sccm-pkg-").State, "offboard: the steps after it still run");
            T.Eq(OffboardState.Done, Item(p, "storage-links").State, "offboard: and before it");
            T.Eq(OffboardState.Held, Item(p, "forget").State, "offboard: forgetting waits");
            T.Check(w.Book.Find(OffboardDemo.Customer) != null, "offboard: so the customer is still there to retry");
            T.Check(p.AnyFailed, "offboard: failed shows");
            w.Web.Fault = null;
            OffboardRunner.Run(p, null);
            T.Eq(OffboardState.Done, Item(p, "intune-group").State, "offboard: retry runs the failed step");
            T.Eq(OffboardState.Done, Item(p, "forget").State, "offboard: and the one that waited");
            T.Check(!p.AnyFailed, "offboard: nothing failed after the retry");
            T.Check(w.Book.Find(OffboardDemo.Customer) == null, "offboard: forgotten after the retry");
        }

        static void Twice()
        {
            World w = new World(true);
            OffboardPlan p = w.Plan();
            foreach (OffboardItem i in p.Items) if (i.Offered) i.Checked = true;
            OffboardRunner.Run(p, null);
            T.Check(!p.AnyFailed, "offboard: everything ticked runs" + (p.AnyFailed ? ": " + p.Report("t", DateTime.Now) : ""));
            T.Check(w.Web.Deleted.Contains(DemoOffboardWeb.CustomerAccount) && w.Web.Deleted.Contains(DemoOffboardWeb.ScriptId) && w.Web.Deleted.Contains(DemoOffboardWeb.GroupId), "offboard: deleted in Azure and Intune");
            T.Check(!w.Web.Deleted.Contains("rg/" + DemoOffboardWeb.SubCustomer), "offboard: the refused group is never deleted");
            T.Check(w.Vault.Vault.Secrets.Count == 0, "offboard: the vault secret when ticked");
            // The same steps again: each finds its part gone and says so.
            foreach (OffboardItem i in p.Items) if (i.State == OffboardState.Done) i.State = OffboardState.Waiting;
            OffboardRunner.Run(p, null);
            T.Check(!p.AnyFailed, "offboard: running again fails nowhere" + (p.AnyFailed ? ": " + p.Report("t", DateTime.Now) : ""));
            T.Check(Item(p, "intune-script-").Result.Contains("already"), "offboard: a second delete of the script says already");
            T.Check(Item(p, "vault").Result.Contains("any more"), "offboard: a second delete of the secret says so");
            // Read again with the customer back: nothing of TrackVice is left to offer.
            World again = new World(true);
            again.Web = w.Web;
            again.X = OffboardDemo.Context(w.Web, again.Book, again.Secrets, again.Settings, w.Site, again.Keys);
            OffboardDemo.SignedIn(again.X, new DemoOffboardVault());
            OffboardPlan q = OffboardCustomer.Build(again.X);
            T.Check(Item(q, "intune-script").Absent && Item(q, "intune-group").Absent && Item(q, "storage-account").Absent, "offboard: read again, nothing is there");
        }

        static void Sccm()
        {
            MemorySmsSite s = OffboardDemo.Site();
            MemoryCopies copies = new MemoryCopies();
            TsAgentSetup ts = new TsAgentSetup(s, new MemoryFiles(), new MemoryCopies(), "2.8.1", delegate { return true; });
            ts.AddSteps("P0100231", "Windows 11 24H2 Standard", "P0100412", TsAgentTarget.ForShare("Adatum", "\\\\fs01\\TrackVice$\\Uploads", ""));
            string xml = s.SequenceXml("P0100231");
            T.Eq(2, OffboardSccm.OurSteps(xml).Count, "offboard: both steps found");
            List<string> removed;
            string without = OffboardSccm.WithoutOurSteps(xml, out removed);
            T.Eq(0, OffboardSccm.OurSteps(without).Count, "offboard: steps removed");
            T.Check(without.Contains("Partition Disk 0 - UEFI") && without.Contains("Apply Operating System"), "offboard: the rest stays");
            List<OffboardItem> l = OffboardSccm.Plan(s, new MemoryPackageDelete(s), copies, delegate { return DateTime.Now; });
            OffboardItem step = l.Find(delegate (OffboardItem i) { return i.Id == "sccm-ts-P0100231"; });
            OffboardItem pkg = l.Find(delegate (OffboardItem i) { return i.Id.StartsWith("sccm-pkg-"); });
            T.Check(step != null && pkg != null && pkg.Offered, "offboard: steps and package in the plan");
            step.Run();
            T.Check(copies.Saved.Count == 1 && copies.Tags.Contains(OffboardSccm.CopyTag), "offboard: a copy is kept first, for Undo");
            T.Check(step.Run().Contains("any more"), "offboard: removing the steps twice is fine");
            pkg.Run();
            T.Eq(0, s.Packages.Count, "offboard: the package is deleted");
            T.Check(pkg.Run().Contains("already"), "offboard: deleting it twice is fine");
            // A step made by hand that runs the package keeps it.
            MemorySmsSite h = OffboardDemo.Site();
            h.Xml["P0100245"] = h.Xml["P0100245"].Replace("</sequence>", "<step type=\"SMS_TaskSequence_RunCommandLineAction\" name=\"Start tracking\" description=\"\" runIn=\"WinPE\"><action>smsswd.exe /run:P0100412 TrackVice.exe /agent-start</action></step></sequence>");
            l = OffboardSccm.Plan(h, new MemoryPackageDelete(h), copies, delegate { return DateTime.Now; });
            pkg = l.Find(delegate (OffboardItem i) { return i.Id.StartsWith("sccm-pkg-"); });
            T.Check(pkg.Refused != null && pkg.Refused.Contains("Start tracking"), "offboard: a package a hand-made step uses is kept");
            T.Check(l.Exists(delegate (OffboardItem i) { return i.Manual && i.Title.Contains("Start tracking"); }), "offboard: the hand-made step is a step by hand");
            List<OffboardItem> m = OffboardSccm.Manual("CM01.contoso.com", "CTO", "The RPC server is unavailable.", "P0100412", "Windows 11");
            T.Check(m.TrueForAll(delegate (OffboardItem i) { return i.Manual; }) && m[0].Detail.Contains("RPC server"), "offboard: an unreachable site is steps by hand");
        }

        static void Local()
        {
            CustomerBook b = CustomerBook.Demo();
            MemorySecrets s = new MemorySecrets();
            MemorySettingStore set = new MemorySettingStore();
            foreach (string n in OffboardLocal.SecretNames("Contoso")) s.Save(n, "x");
            s.Save(OffboardLocal.SecretNames("Fabrikam")[0], "keep");
            set.Set(SavedSignIns.Token + "Contoso", "t");
            set.Set("GraphAccount|Contoso", "ada@contoso.com");
            set.Set("Theme", "vice");
            string r = OffboardLocal.Forget(b, s, set, "Contoso", null);
            T.Check(b.Find("Contoso") == null && b.Find("Fabrikam") != null, "offboard: only this customer leaves the book");
            T.Eq(1, s.Values.Count, "offboard: its secrets are forgotten, others kept");
            T.Check(set.Get("Theme") == "vice" && set.Get("GraphAccount|Contoso") == null, "offboard: its sign-in is forgotten, settings kept");
            T.Check(r.StartsWith("Forgot Contoso"), "offboard: says what it forgot");
            T.Check(OffboardLocal.Forget(b, s, set, "Contoso", null).Contains("not kept"), "offboard: forgetting twice is fine");
        }

        static void NotSignedIn()
        {
            World w = new World(false);
            OffboardPlan p = w.Plan();
            OffboardItem st = Item(p, "storage-signin");
            OffboardItem it = Item(p, "intune-signin");
            T.Check(st != null && st.NeedMissing && it != null && it.NeedMissing, "offboard: without sign-ins the plan says to sign in");
            T.Check(Item(p, "forget") != null, "offboard: forgetting on this PC needs no sign-in");
            w.X.Site = null;
            w.X.SiteProblem = "Access is denied.";
            p = w.Plan();
            T.Check(Item(p, "sccm-hand-steps") != null && Item(p, "sccm-hand-steps").Detail.Contains("Access is denied"), "offboard: a site that cannot be reached is steps by hand");
        }

        static OwnStorage Own()
        {
            AzureAccount a = new AzureAccount();
            a.Name = DemoOffboardWeb.HostedAccount;
            a.BlobEndpoint = "https://" + a.Name + ".blob.core.windows.net/";
            return OwnStorage.Make(a, Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes("made-up key")), "Contoso Production", DateTime.UtcNow);
        }

        static void Hosted()
        {
            DemoOffboardWeb web = new DemoOffboardWeb();
            OwnStorage own = Own();
            List<OffboardItem> l = OffboardStorage.PlanHosted(web, own, own, "tv-contoso", false, "Contoso", delegate { return own; }, delegate { return DateTime.UtcNow; });
            OffboardItem stop = l.Find(delegate (OffboardItem i) { return i.Id == "storage-links"; });
            OffboardItem del = l.Find(delegate (OffboardItem i) { return i.Id == "storage-container"; });
            T.Check(stop.Checked && !del.Checked && del.Detail.Contains("1840 blobs"), "offboard: Hosted links ticked, the container asked, with its size");
            T.Check(stop.Run().Contains("upload") && stop.Run().Contains("stopped already"), "offboard: Hosted links stop, twice is fine");
            del.Run();
            T.Check(web.Deleted.Contains(DemoOffboardWeb.HostedAccount + "/tv-contoso") && !web.Deleted.Contains(DemoOffboardWeb.HostedAccount), "offboard: only the customer's container goes");
            T.Check(del.Run().Contains("already"), "offboard: deleting the container twice is fine");
        }

        static void HostedAccount()
        {
            DemoOffboardWeb web = new DemoOffboardWeb();
            OwnStorage own = Own();
            Arm arm = new Arm(web, delegate { return "t"; });
            List<OffboardItem> l = OffboardStorage.PlanHostedAccount(arm, web, own, delegate { return own; }, delegate { return DateTime.UtcNow; }, false);
            OffboardItem a = l.Find(delegate (OffboardItem i) { return i.Id == "hosted-account"; });
            T.Check(a.Refused != null && a.Refused.Contains("backups"), "offboard: Hosted storage with other data is kept");
            T.Check(l.Exists(delegate (OffboardItem i) { return i.Id == "hosted-container-tv-contoso"; }) && !l.Exists(delegate (OffboardItem i) { return i.Id == "hosted-container-backups"; }), "offboard: only TrackVice's containers are offered");
            web = new DemoOffboardWeb();
            web.HostedHasForeign = false;
            arm = new Arm(web, delegate { return "t"; });
            l = OffboardStorage.PlanHostedAccount(arm, web, own, delegate { return own; }, delegate { return DateTime.UtcNow; }, false);
            a = l.Find(delegate (OffboardItem i) { return i.Id == "hosted-account"; });
            OffboardItem g = l.Find(delegate (OffboardItem i) { return i.Id == "hosted-group"; });
            T.Check(a.Offered && !a.Checked && g.Offered, "offboard: Hosted storage with only TrackVice's data may go");
            a.Run();
            T.Check(web.Deleted.Contains(DemoOffboardWeb.HostedAccount), "offboard: Hosted account deleted");
            T.Check(g.Run().Contains("Deleted the resource group"), "offboard: then its empty group");
        }

        static void Report()
        {
            World w = new World(true);
            OffboardPlan p = w.Plan();
            OffboardRunner.Run(p, null);
            string r = p.Report("2.8.1", new DateTime(2026, 12, 11, 14, 5, 0));
            T.Check(r.Contains("DONE") && r.Contains("KEPT") && r.Contains("BY HAND") || r.Contains("DONE") && r.Contains("KEPT"), "offboard: the report has each state");
            T.Check(r.Contains("remove Fabrikam") && !r.Contains("sig=demo"), "offboard: the report names the customer and masks links");
            T.Check(OffboardDevices.UninstallScript.Contains("/agent-remove") && OffboardDevices.UninstallScript.Contains("exit 0"), "offboard: the uninstall script");
        }
    }
}
