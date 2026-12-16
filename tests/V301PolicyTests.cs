namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Text;

    // 3.0.1 package E: customer storage links. New links are never made without a confirmed question; links can be
    // signed again from the policies that are there; a renewal done elsewhere is found; Check my setup does not say
    // Good from a saved end date.
    public static class V301PolicyTests
    {
        const string Account = "northwindtrackvice";
        static readonly string Key = Convert.ToBase64String(Seq(1, 32));
        static readonly DateTime Now = new DateTime(2026, 12, 10, 9, 0, 0, DateTimeKind.Utc);
        static readonly byte[] Exe = Encoding.ASCII.GetBytes("MZ TrackVice test");

        static byte[] Seq(int from, int n)
        {
            byte[] b = new byte[n];
            for (int i = 0; i < n; i++) b[i] = (byte)(from + i);
            return b;
        }

        sealed class Plain : ICustomerProtector
        {
            public string Protect(string plain) { return plain; }
            public string Unprotect(string stored) { return stored; }
        }

        // The ACLs of a storage account, kept between calls, and the demo answers for everything else. Several PCs share one.
        sealed class AclStore
        {
            public readonly Dictionary<string, List<AccessPolicy>> Acls = new Dictionary<string, List<AccessPolicy>>();
            public int Puts;
            public bool Listed;
        }

        sealed class AclWeb : IWeb
        {
            readonly AclStore store;
            readonly IWeb inner;
            public readonly List<WebCall> Calls = new List<WebCall>();
            public AclWeb(AclStore s, IWeb inner) { store = s; this.inner = inner; }

            public int AclPuts()
            {
                int n = 0;
                foreach (WebCall c in Calls) if (c.Method == "PUT" && c.Url.Contains("comp=acl")) n++;
                return n;
            }

            public WebReply Send(WebCall c)
            {
                Calls.Add(c);
                if (c.Url.Contains("comp=acl") && c.Url.Contains(".blob.core.windows.net/"))
                {
                    Uri u = new Uri(c.Url);
                    string k = u.Host + u.AbsolutePath;
                    if (c.Method == "GET")
                    {
                        List<AccessPolicy> l;
                        if (!store.Acls.TryGetValue(k, out l)) l = new List<AccessPolicy>();
                        return new WebReply(200, ContainerAcl.Xml(l));
                    }
                    store.Acls[k] = ContainerAcl.Parse(c.Text);
                    store.Puts++;
                    return new WebReply(200, "");
                }
                if (store.Listed && c.Method == "GET" && c.Url.Contains("/providers/Microsoft.Storage/storageAccounts?"))
                    return new WebReply(200, "{\"value\":[{\"id\":\"/subscriptions/" + DemoSetupWeb.Sub + "/resourceGroups/rg-trackvice/providers/Microsoft.Storage/storageAccounts/" + Account + "\",\"name\":\"" + Account + "\",\"location\":\"westeurope\",\"properties\":{\"primaryEndpoints\":{\"blob\":\"https://" + Account + ".blob.core.windows.net/\"}}}]}");
                return inner.Send(c);
            }
        }

        sealed class Pc
        {
            public MemorySecrets Secrets = new MemorySecrets();
            public MemoryKeyStore Keys = new MemoryKeyStore();
            public CustomerBook Book = new CustomerBook(new MemoryCustomerStorage(), new Plain());
            public AclWeb Web;
            public SetupWizardRun Run;

            public Pc(AclStore store)
            {
                Web = new AclWeb(store, new DemoWizardWeb());
                Run = new SetupWizardRun(new SetupWizardState(), Web, Secrets, Keys, Book);
                Run.Now = delegate { return Now; };
                Run.SaveBook = delegate { };
                Run.Choose("azure");
            }

            public Arm Arm()
            {
                Arm a = new Arm(Web, delegate { return DemoWizardWeb.Token("user_impersonation"); });
                a.Pause = delegate { };
                return a;
            }

            public void Storage()
            {
                Arm a = Arm();
                Run.RunCustomerStorage(a, SetupStorage.PlanForCustomer(a, a.Subscriptions(), null, Book.All, "northwind"), Exe, "3.0.1");
            }
        }

        static OwnStorage Own()
        {
            AzureAccount a = new AzureAccount();
            a.Name = Account;
            a.BlobEndpoint = "https://" + Account + ".blob.core.windows.net/";
            return AgentAccess.Account(a, Key);
        }

        static AccessPolicy Pol(string id, DateTime at, int days, string perm)
        {
            AccessPolicy p = new AccessPolicy();
            p.Id = id; p.Start = SasLinks.Time(at.AddMinutes(-15)); p.Expiry = SasLinks.Time(at.AddDays(days)); p.Permission = perm;
            return p;
        }

        static List<AccessPolicy> Pair(string a, string b, int gen, DateTime at, int days)
        {
            List<AccessPolicy> l = new List<AccessPolicy>();
            l.Add(Pol(CustomerAccess.Name(a, gen), at, days, a == "upload" ? "cw" : a == "agent-read" ? "r" : "cw"));
            l.Add(Pol(CustomerAccess.Name(b, gen), at, days, b == "viewer" ? "rl" : "cw"));
            return l;
        }

        public static void Run()
        {
            SignRoundTrip();
            FindWritesNothing();
            GraceMode();
            RotationFound();
            RotationWordsAndFailure();
            FalseOk();
            Labels();
            WizardSecondPc();
            WizardConfirmedNewLinks();
            WizardMakeNewLinksLater();
            TwoPcCase();
            GetNewLinksSecondPc();
        }

        static void SignRoundTrip()
        {
            OwnStorage o = Own();
            // Made by Grant: generation 1, then 2.
            string up, view, rd, pub;
            List<AccessPolicy> s1 = CustomerAccess.Replace(new List<AccessPolicy>(), Now, 730, out up, out view);
            List<AccessPolicy> a1 = AgentAccess.Replace(new List<AccessPolicy>(), Now, 730, out rd, out pub);
            List<AccessPolicy> s2 = CustomerAccess.Replace(s1, Now.AddDays(1), 730, out up, out view);
            List<AccessPolicy> a2 = AgentAccess.Replace(a1, Now.AddDays(1), 730, out rd, out pub);
            T.Eq("upload-2", up, "sign: the pair made last is generation 2");
            ExistingLinks e = ExistingLinks.Sign(o, s2, a2, Now.AddDays(2));
            T.Eq(PolicySas.Container(o.BlobEndpoint, o.Account, Arm.Sessions, "upload-2", Key), e.Links.Upload, "sign: the upload link is the one Grant signs for upload-2");
            T.Eq(PolicySas.Container(o.BlobEndpoint, o.Account, Arm.Sessions, "viewer-2", Key), e.Links.Viewer, "sign: and the viewer link");
            T.Eq(PolicySas.Container(o.BlobEndpoint, o.Account, Arm.AgentFiles, "agent-read-2", Key), e.Links.UpdateRead, "sign: and the agent read link");
            T.Eq(PolicySas.Container(o.BlobEndpoint, o.Account, Arm.AgentFiles, "agent-publish-2", Key), e.Links.Publish, "sign: and the publish link");
            T.Check(e.Links.Download.Contains("si=agent-read-2") && e.Links.Revocable, "sign: the download link uses the read policy");
            T.Eq(Now.AddDays(1), e.MadeUtc, "sign: made when the policy started plus the 15 minutes it starts early");
            T.Eq(Now.AddDays(1).AddDays(730), e.Links.ExpiresUtc, "sign: ends with the policies");
            // Grant gives the same links as signing them again.
            AclStore store = new AclStore();
            AclWeb w = new AclWeb(store, new DemoWizardWeb());
            CustomerLinks g = CustomerAccess.Grant(w, o, Arm.Sessions, false, Now, 730);
            ExistingLinks again = ExistingLinks.Find(w, o, false, Now);
            T.Eq(g.Upload, again.Links.Upload, "sign: round trip, upload");
            T.Eq(g.Viewer, again.Links.Viewer, "sign: round trip, viewer");
            // A policy that ended is not signed again.
            List<AccessPolicy> old = Pair("upload", "viewer", 1, Now.AddDays(-800), 730);
            Exception ex = Catch(delegate { ExistingLinks.Sign(o, old, null, Now); });
            T.Check(ex is SetupException && ex.Message.Contains("ended on"), "sign: an ended policy is refused");
            // Policies of others are not taken.
            List<AccessPolicy> foreign = new List<AccessPolicy>();
            foreign.Add(Pol("backup-reader", Now, 10, "r"));
            T.Check(Catch(delegate { ExistingLinks.Sign(o, foreign, null, Now); }) is SetupException, "sign: a policy of someone else is not used");
        }

        static void FindWritesNothing()
        {
            OwnStorage o = Own();
            AclStore store = new AclStore();
            AclWeb w = new AclWeb(store, new DemoWizardWeb());
            T.Check(ExistingLinks.Find(w, o, true, Now) == null, "find: an account with no policy has nothing to sign");
            CustomerAccess.Grant(w, o, Arm.Sessions, false, Now, 730);
            AgentAccess.Grant(w, o, Arm.AgentFiles, Now, 730);
            int puts = store.Puts;
            ExistingLinks e = ExistingLinks.Find(w, o, true, Now);
            T.Check(e != null && e.Links.UpdateRead.Contains("si=agent-read"), "find: the links are found");
            T.Eq(puts, store.Puts, "find: nothing is written");
            // A half set stops instead of being replaced.
            AclStore half = new AclStore();
            AclWeb h = new AclWeb(half, new DemoWizardWeb());
            half.Acls[Account + ".blob.core.windows.net/" + Arm.Sessions] = new List<AccessPolicy>(new AccessPolicy[] { Pol("upload", Now, 100, "cw") });
            T.Check(Catch(delegate { ExistingLinks.Find(h, o, false, Now); }) is SetupException, "find: an upload policy without a viewer policy is refused");
            T.Eq(0, half.Puts, "find: and nothing is written");
        }

        static void GraceMode()
        {
            string up, view;
            List<AccessPolicy> have = Pair("upload", "viewer", 3, Now, 730);
            List<AccessPolicy> stop = CustomerAccess.Replace(have, Now, 730, out up, out view);
            T.Eq(2, stop.Count, "grace: the default stops the old pair");
            List<AccessPolicy> keep = CustomerAccess.Replace(have, Now, 730, 30, out up, out view);
            T.Eq(4, keep.Count, "grace: kept on request");
            AccessPolicy old = null;
            foreach (AccessPolicy p in keep) if (p.Id == "upload-3") old = p;
            T.Check(old != null && ExistingLinks.Time(old.Expiry).Value <= Now.AddDays(30).AddSeconds(1), "grace: the old pair ends in 30 days");
            T.Eq("upload-4", up, "grace: the new pair is the next generation");
            // Two generations back do not stay.
            List<AccessPolicy> third = CustomerAccess.Replace(keep, Now, 730, 30, out up, out view);
            T.Eq(4, third.Count, "grace: only the last pair stays");
            // Too many policies of others for the extra pair.
            List<AccessPolicy> crowded = new List<AccessPolicy>(have);
            crowded.Add(Pol("a", Now, 1, "r")); crowded.Add(Pol("b", Now, 1, "r"));
            AclStore store = new AclStore();
            store.Acls[Account + ".blob.core.windows.net/" + Arm.Sessions] = crowded;
            AclWeb w = new AclWeb(store, new DemoWizardWeb());
            Exception ex = Catch(delegate { CustomerAccess.Grant(w, Own(), Arm.Sessions, false, Now, 730, 30); });
            T.Check(ex is SetupException && ex.Message.Contains("needs 4"), "grace: a full container says what is needed");
            T.Eq(0, store.Puts, "grace: and is not changed");
        }

        static void RotationFound()
        {
            string link = "https://" + Account + ".blob.core.windows.net/trackvice?si=upload-2&spr=https&sv=2022-11-02&sr=c&sig=x";
            DateTime made = new DateTime(2026, 12, 16, 8, 30, 0, DateTimeKind.Utc);
            List<AccessPolicy> have = Pair("upload", "viewer", 4, made, 730);
            RotationLook r = LinkRotation.Look(have, link);
            T.Check(r.Renewed, "rotation: the policy is gone and a newer one is there");
            T.Eq(made, r.MadeUtc, "rotation: made at the start plus 15 minutes");
            T.Eq("The links were renewed on another PC at " + made.ToLocalTime().ToString("HH:mm", CultureInfo.InvariantCulture) + ". This PC and devices with the old customer code use the old ones.", r.Line, "rotation: the line");
            T.Check(!LinkRotation.Look(Pair("upload", "viewer", 2, made, 730), link).Renewed, "rotation: the policy is there");
            T.Check(!LinkRotation.Look(new List<AccessPolicy>(), link).Renewed, "rotation: no policy of TrackVice: removed, not renewed");
            T.Check(!LinkRotation.Look(have, "https://x.blob.core.windows.net/trackvice?sp=cw&se=2030-01-01T00%3A00%3A00Z&sig=x").Renewed, "rotation: a link without a policy");
            T.Check(!LinkRotation.Look(Pair("upload", "viewer", 1, made, 730), link).Renewed, "rotation: an older generation is not a renewal");
            string agent = "https://" + Account + ".blob.core.windows.net/trackvice-agent?si=agent-read-5&sig=x";
            List<AccessPolicy> ag = Pair("agent-read", "agent-publish", 6, made, 730);
            T.Check(LinkRotation.Look(ag, agent).Renewed, "rotation: the agent read link too");
            // From the account, signed in: the line of Check my setup says Get the new links.
            AclStore store = new AclStore();
            store.Acls[Account + ".blob.core.windows.net/" + Arm.Sessions] = have;
            RotationLook c = LinkRotation.Check(new AclWeb(store, new DemoWizardWeb()), Own(), Arm.Sessions, link, Now);
            T.Check(c != null && c.Renewed, "rotation: read from the account");
            CheckLine line = SetupCheck.RotationLine(c);
            T.Check(line != null && line.Level == CheckLevel.Bad && line.ActionId == SetupCheck.DoGetLinks && line.Action == "Get the new links", "rotation: a line to fix with Get the new links");
            T.Eq(null, SetupCheck.RotationLine(r.Renewed ? new RotationLook() : null), "rotation: no line when nothing was renewed");
            // The upload line shows it instead of asking for New links.
            CheckLine links = SetupCheck.LinksLine(link, have, true, Now, made.AddDays(730));
            T.Check(links.Id == SetupCheck.Rotation && links.ActionId == SetupCheck.DoGetLinks, "rotation: Check my setup offers Get the new links, not New links");
        }

        static void RotationWordsAndFailure()
        {
            MemorySecrets s = new MemorySecrets();
            DateTime made = new DateTime(2026, 12, 16, 7, 17, 0, DateTimeKind.Utc);
            LinkRotation.Seen.Save(s, "Northwind", made);
            string line = LinkRotation.ForFailure("HTTP 403 AuthenticationFailed: Server failed to authenticate the request", s, "Northwind");
            T.Check(line != null && line.Contains("renewed on another PC at " + made.ToLocalTime().ToString("HH:mm", CultureInfo.InvariantCulture)), "failure: a refused read says the links were renewed: " + line);
            T.Check(LinkRotation.ForFailure("The remote name could not be resolved", s, "Northwind") == null, "failure: another error is not a renewal");
            T.Check(LinkRotation.ForFailure("HTTP 403", s, "Fabrikam").Contains("renewed on another PC."), "failure: with no time known the line has none");
            T.Check(LinkRotation.Refused(403, "") && LinkRotation.Refused(0, "AuthenticationFailed") && !LinkRotation.Refused(404, ""), "failure: which answers mean a refused link");
            T.Check(RotationWords.Warning.Contains("every device with the current customer code stop at once") && RotationWords.Warning.Contains("Key Vault"), "words: the warning says what stops");
            T.Check(RotationWords.Ask("Northwind", Account).EndsWith(RotationWords.Warning), "words: the question ends with the warning");
            CheckLine storage = SetupCheck.StorageLine(Customer("https://" + Account + ".blob.core.windows.net/trackvice?si=viewer-2&sig=x"), null, new Exception("HTTP 403 AuthenticationFailed"));
            T.Check(storage.ActionId == SetupCheck.DoGetLinks && storage.Title == "Customer storage " + Account + " cannot be read", "failure: the storage line offers Get the new links");
        }

        static Customer Customer(string location)
        {
            Customer c = new Customer();
            c.Name = "Northwind Traders";
            c.AgentLocation = location;
            return c;
        }

        static void FalseOk()
        {
            string link = "https://" + Account + ".blob.core.windows.net/trackvice?si=upload-2&spr=https&sv=2022-11-02&sr=c&sig=x";
            DateTime saved = Now.AddDays(700);
            CheckLine l = SetupCheck.LinksLine(link, null, true, Now, saved);
            T.Check(l.Level == CheckLevel.Unknown, "false ok: a saved end date alone is not Good");
            T.Check(l.Detail.Contains("Sign in to the customer's Azure to check."), "false ok: it says to sign in to the customer's Azure: " + l.Detail);
            T.Eq(SetupCheck.DoCustomerCode, l.ActionId, "false ok: the customer code window has that sign-in");
            T.Check(l.Detail.Contains(saved.ToString("d MMMM yyyy", CultureInfo.InvariantCulture)), "false ok: the saved date is named as saved");
            // With the policies read: Good from them, Bad when gone.
            List<AccessPolicy> there = Pair("upload", "viewer", 2, Now, 730);
            T.Eq(CheckLevel.Good, SetupCheck.LinksLine(link, there, true, Now, saved).Level, "false ok: read and there is Good");
            T.Eq(CheckLevel.Bad, SetupCheck.LinksLine(link, new List<AccessPolicy>(), true, Now, saved).Level, "false ok: read and gone is Bad");
            // Hosted storage keeps its wording.
            CheckLine h = SetupCheck.LinksLine("https://contosotrackvice.blob.core.windows.net/tv-contoso?si=upload&sig=x", null, false, Now);
            T.Check(h.Level == CheckLevel.Unknown && h.ActionId == SetupCheck.DoSignIn && h.Detail.Contains("Sign in to Azure to check."), "false ok: Hosted storage asks for the Azure sign-in");
        }

        static void Labels()
        {
            T.Eq("Customer storage " + Account, SetupCheck.PlaceName("https://" + Account + ".blob.core.windows.net/trackvice?si=viewer&sig=x"), "label: customer storage names the account");
            T.Eq("Hosted storage", SetupCheck.PlaceName("https://contosotrackvice.blob.core.windows.net/tv-contoso?si=viewer&sig=x"), "label: a tv- container is Hosted storage");
            T.Eq("The file share", SetupCheck.PlaceName("\\\\fileserver\\trackvice"), "label: a share");
            T.Eq("Your own web server", SetupCheck.PlaceName("https://receiver.northwind.example/northwind-tv?tvr=1&sig=" + new string('U', 43)), "label: a web server");
            CheckLine l = SetupCheck.StorageLine(Customer("https://" + Account + ".blob.core.windows.net/trackvice?si=viewer&sig=x"), new List<StoreEntry>(), null);
            T.Eq("Customer storage " + Account + " can be read", l.Title, "label: the storage line");
        }

        static string CodeOf(Pc pc)
        {
            return pc.Run.Code;
        }

        // The Storage step on a PC that does not keep the customer's code, for an account another PC set up: no policy is written.
        static void WizardSecondPc()
        {
            AclStore store = new AclStore();
            Pc first = new Pc(store);
            first.Storage();
            first.Run.RunCustomer("Northwind Traders", DemoWizardWeb.TenantId, null, false);
            string firstCode = CodeOf(first);
            int puts = store.Puts;
            T.Check(puts > 0, "second pc: the first PC made the policies");
            List<AccessPolicy> before = new List<AccessPolicy>(store.Acls[Account + ".blob.core.windows.net/" + Arm.Sessions]);

            store.Listed = true;
            Pc second = new Pc(store);
            second.Storage();
            T.Eq(0, second.Web.AclPuts(), "second pc: the Storage step writes no policy");
            T.Eq(puts, store.Puts, "second pc: and the account has no new one");
            T.Eq(before.Count, store.Acls[Account + ".blob.core.windows.net/" + Arm.Sessions].Count, "second pc: nothing was removed or added");
            T.Check(second.Run.State.Made.Exists(delegate (SetupMade m) { return m.Title == "Links for the customer code" && m.Detail.Contains("in use already") && m.Detail.Contains("nothing in Azure is changed"); }), "second pc: it says the account is in use and its links are used");
            second.Run.RunCustomer("Northwind Traders", DemoWizardWeb.TenantId, null, false);
            CustomerCode a = CustomerCode.Parse(firstCode), b = CustomerCode.Parse(second.Run.Code);
            T.Eq(a.Upload, b.Upload, "second pc: its customer code uploads with the same link, so devices keep working");
            T.Eq(a.Agent, b.Agent, "second pc: and reads updates with the same link");
            T.Check(second.Run.State.Made.Exists(delegate (SetupMade m) { return m.Title == "Customer code" && m.Detail.Contains("Kept on this PC"); }), "second pc: the customer is kept");
        }

        static void WizardConfirmedNewLinks()
        {
            AclStore store = new AclStore();
            Pc first = new Pc(store);
            first.Storage();
            string key = Account + ".blob.core.windows.net/" + Arm.Sessions;
            T.Check(store.Acls[key].Exists(delegate (AccessPolicy p) { return p.Id == "upload"; }), "confirmed: generation 1 is there");
            store.Listed = true;
            Pc second = new Pc(store);
            second.Run.ReplaceLinks = true;
            second.Storage();
            T.Check(second.Web.AclPuts() > 0, "confirmed: new links are made when the owner confirmed them");
            T.Check(store.Acls[key].Exists(delegate (AccessPolicy p) { return p.Id == "upload-2"; }) && !store.Acls[key].Exists(delegate (AccessPolicy p) { return p.Id == "upload"; }), "confirmed: they replace the old ones");
            second.Run.StartOver();
            T.Check(!second.Run.ReplaceLinks, "confirmed: starting over forgets the confirmation");
        }

        // The wizard used the links in the account; Make new links (behind the warning) runs the Storage step again and replaces them.
        static void WizardMakeNewLinksLater()
        {
            AclStore store = new AclStore();
            Pc first = new Pc(store);
            first.Storage();
            string key = Account + ".blob.core.windows.net/" + Arm.Sessions;
            store.Listed = true;
            Pc second = new Pc(store);
            T.Check(!second.Run.LinksInUse, "make new links: nothing to offer before the Storage step");
            second.Storage();
            T.Eq(0, second.Web.AclPuts(), "make new links: the Storage step wrote nothing");
            T.Check(second.Run.LinksInUse, "make new links: offered for links that were in use");
            T.Check(second.Run.MakeNewLinksInstead(), "make new links: confirmed");
            T.Check(!second.Run.State.StorageDone && second.Run.ReplaceLinks, "make new links: the Storage step runs again");
            second.Storage();
            T.Check(second.Web.AclPuts() > 0, "make new links: now the policies are replaced");
            T.Check(store.Acls[key].Exists(delegate (AccessPolicy p) { return p.Id == "upload-2"; }), "make new links: a new generation");
            T.Check(!second.Run.LinksInUse, "make new links: not offered again");
            T.Check(second.Run.State.Made.Exists(delegate (SetupMade m) { return m.Title == "Links for the customer code" && m.Detail.StartsWith("Signed with access policies", StringComparison.Ordinal); }), "make new links: the note says new links were signed");
            T.Check(!second.Run.MakeNewLinksInstead(), "make new links: nothing to do twice");
            // After the customer is saved it is not offered: Customer code > New links does it then.
            Pc third = new Pc(store);
            third.Storage();
            third.Run.RunCustomer("Northwind Traders", DemoWizardWeb.TenantId, null, false);
            T.Check(!third.Run.LinksInUse, "make new links: not offered once the customer code is saved");
        }

        // The case of the owner, end to end with made-up names: the main PC set the customer up; a second PC without its code
        // runs Set up a customer; later New links is pressed on the second PC; the main PC finds out and gets the new links.
        static void TwoPcCase()
        {
            AclStore store = new AclStore();
            string key = Account + ".blob.core.windows.net/" + Arm.Sessions, agentKey = Account + ".blob.core.windows.net/" + Arm.AgentFiles;
            Pc main = new Pc(store);
            main.Storage();
            main.Run.RunCustomer("Northwind Traders", DemoWizardWeb.TenantId, null, false);
            string mainCode = main.Run.Code;
            List<AccessPolicy> before = new List<AccessPolicy>(store.Acls[key]), agentBefore = new List<AccessPolicy>(store.Acls[agentKey]);
            int puts = store.Puts;

            // 1. The second PC (Check my setup sent it to Set up a customer): no policy is touched, and it gets the same code.
            store.Listed = true;
            Pc vm = new Pc(store);
            vm.Storage();
            vm.Run.RunCustomer("Northwind Traders", DemoWizardWeb.TenantId, null, false);
            T.Eq(puts, store.Puts, "two pcs: the second PC's setup writes no policy");
            T.Eq(before.Count, store.Acls[key].Count, "two pcs: trackvice keeps its policies");
            T.Eq(agentBefore.Count, store.Acls[agentKey].Count, "two pcs: trackvice-agent keeps its policies");
            T.Eq(CustomerCode.Parse(mainCode).Upload, CustomerCode.Parse(vm.Run.Code).Upload, "two pcs: both PCs hold the same upload link");
            T.Check(!LinkRotation.Look(store.Acls[key], CustomerCode.Parse(mainCode).Upload).Renewed, "two pcs: the main PC's links are not renewed");
            T.Eq(CheckLevel.Good, SetupCheck.LinksLine(CustomerCode.Parse(mainCode).Upload, store.Acls[key], true, Now.AddHours(1), null).Level, "two pcs: Check my setup on the main PC is Good, from the policies");

            // 2. New links on the second PC, asked and confirmed there.
            CustomerStorageRenewal r = CustomerStorageRenewal.Make(vm.Arm(), vm.Web, null, vm.Run.Code, Now.AddHours(2));
            T.Check(store.Puts > puts, "two pcs: a confirmed New links writes the policies");
            string oldUpload = CustomerCode.Parse(mainCode).Upload;

            // 3. On the main PC: reads are refused; Check my setup is not Good from the saved end date; the renewal is found.
            CheckLine stale = SetupCheck.LinksLine(oldUpload, store.Acls[key], true, Now.AddHours(3), new DateTime(2028, 12, 10, 0, 0, 0, DateTimeKind.Utc));
            T.Check(stale.Level != CheckLevel.Good, "two pcs: no false OK for links whose policy is gone");
            RotationLook look = LinkRotation.Look(store.Acls[key], oldUpload);
            T.Check(look.Renewed, "two pcs: the main PC sees the links were renewed elsewhere");
            LinkRotation.Seen.Save(main.Secrets, "Northwind Traders", look.MadeUtc);
            string line = LinkRotation.ForFailure("This request is not authorized to perform this operation. AuthenticationFailed", main.Secrets, "Northwind Traders");
            T.Check(line != null && line.Contains(look.MadeUtc.ToLocalTime().ToString("HH:mm", CultureInfo.InvariantCulture)), "two pcs: Overview and Watch name the time of the renewal: " + line);

            // 4. Get the new links on the main PC: the same links as the second PC, nothing written.
            int putsNow = store.Puts;
            CustomerStorageRenewal got = CustomerStorageRenewal.GetExisting(main.Arm(), main.Web, null, mainCode, Now.AddHours(4));
            T.Eq(putsNow, store.Puts, "two pcs: Get the new links writes nothing");
            T.Eq(r.Code.Upload, got.Code.Upload, "two pcs: the main PC uploads with the renewed link");
            T.Eq(r.Code.Agent, got.Code.Agent, "two pcs: and reads updates with it");
            got.Keep(main.Secrets, main.Book, "Northwind Traders");
            T.Check(!LinkRotation.Look(store.Acls[key], CustomerCode.Parse(CustomerCodes.Load(main.Secrets, "Northwind Traders")).Upload).Renewed, "two pcs: the main PC is current again");
            T.Eq(null, LinkRotation.ForFailure("Disk full", main.Secrets, "Northwind Traders"), "two pcs: other errors are not a renewal");
        }

        static void GetNewLinksSecondPc()
        {
            AclStore store = new AclStore();
            Pc first = new Pc(store);
            first.Storage();
            first.Run.RunCustomer("Northwind Traders", DemoWizardWeb.TenantId, null, false);
            string oldCode = first.Run.Code;
            store.Listed = true;
            // Another PC renews the links.
            Pc other = new Pc(store);
            Arm oa = other.Arm();
            CustomerStorageRenewal r = CustomerStorageRenewal.Make(oa, other.Web, null, oldCode, Now.AddHours(3));
            T.Check(r.Links.UploadPolicy == "upload-2", "get: the other PC renewed");
            string key = Account + ".blob.core.windows.net/" + Arm.Sessions;
            int puts = store.Puts;
            // This PC finds out and takes the links.
            RotationLook look = LinkRotation.Look(store.Acls[key], CustomerCode.Parse(oldCode).Upload);
            T.Check(look.Renewed && look.MadeUtc == Now.AddHours(3), "get: this PC sees the renewal at " + look.MadeUtc);
            Arm mine = first.Arm();
            CustomerStorageRenewal got = CustomerStorageRenewal.GetExisting(mine, first.Web, null, oldCode, Now.AddHours(4));
            T.Eq(puts, store.Puts, "get: nothing is written to the account");
            T.Eq(r.Code.Upload, got.Code.Upload, "get: the code holds the upload link of the renewal");
            T.Eq(r.Code.Agent, got.Code.Agent, "get: and its agent read link");
            T.Eq(r.Publish, got.Publish, "get: and the publish link");
            T.Eq(r.Links.Viewer, got.Links.Viewer, "get: and the viewer link");
            // Every holder on this PC is updated.
            LinkRotation.Seen.Save(first.Secrets, "Northwind Traders", look.MadeUtc);
            got.Keep(first.Secrets, first.Book, "Northwind Traders");
            T.Eq(got.Code.ToString(), CustomerCodes.Load(first.Secrets, "Northwind Traders"), "holders: the customer code");
            T.Eq(got.Links.Viewer, first.Book.Find("Northwind Traders").AgentLocation, "holders: the viewer link of the customer");
            T.Eq(got.Publish, first.Secrets.Load(UpdateLocations.PublishSecret("Northwind Traders")), "holders: the publish link");
            DateTime? end = SetupCheck.LinkEnds.Load(first.Secrets, "Northwind Traders");
            T.Check(end.HasValue && end.Value == got.Links.ExpiresUtc.ToUniversalTime().AddTicks(-(got.Links.ExpiresUtc.Ticks % TimeSpan.TicksPerSecond)), "holders: the end of the links");
            T.Eq(null, LinkRotation.Seen.Load(first.Secrets, "Northwind Traders"), "holders: the renewal note is cleared");
            // And Check my setup is happy with the new code.
            CheckLine ok = SetupCheck.LinksLine(got.Code.Upload, store.Acls[key], true, Now.AddHours(4), end);
            T.Eq(CheckLevel.Good, ok.Level, "holders: Check my setup reads Good from the policies");
            // A renewal that this PC makes stops the old code and keeps the new ones.
            CustomerStorageRenewal again = CustomerStorageRenewal.Make(mine, first.Web, null, got.Code.ToString(), Now.AddHours(5), null, null, null, 30);
            T.Eq("upload-3", again.Links.UploadPolicy, "grace: a third renewal");
            T.Check(store.Acls[key].Exists(delegate (AccessPolicy p) { return p.Id == "upload-2"; }) && !store.Acls[key].Exists(delegate (AccessPolicy p) { return p.Id == "upload"; }), "grace: the links before keep working when asked, older ones go");
            T.Eq(30, again.GraceDays, "grace: the days are kept");
        }

        static Exception Catch(Action a)
        {
            try { a(); return null; }
            catch (Exception ex) { return ex; }
        }
    }
}
