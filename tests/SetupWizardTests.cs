namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Text;

    // The guided Set up a customer: its steps per destination, what it remembers and how it resumes, that each step can
    // run twice, how failures are explained, and the check of what the account may do.
    public static partial class SetupWizardTests
    {
        static readonly DateTime Now = new DateTime(2026, 11, 28, 22, 0, 0, DateTimeKind.Utc);

        sealed class Plain : ICustomerProtector
        {
            public string Protect(string plain) { return plain; }
            public string Unprotect(string stored) { return stored; }
        }

        // The demo answers, with Intune that remembers what was added, so a second run finds the group and the script.
        sealed class Web : IWeb
        {
            public readonly DemoWizardWeb Inner = new DemoWizardWeb();
            public readonly List<WebCall> Calls = new List<WebCall>();
            public string ScriptId = "", GroupId = "", Assigned = "";
            public int Status;
            public string Only = "";

            public WebReply Send(WebCall c)
            {
                Calls.Add(c);
                string u = c.Url;
                if (Status > 0 && (Only.Length == 0 || u.Contains(Only))) return new WebReply(Status, "{\"error\":{\"code\":\"X\",\"message\":\"Made-up failure.\"}}");
                if (u.StartsWith(IntuneScripts.ScriptsUrl + "?$select"))
                    return new WebReply(200, ScriptId.Length == 0 ? "{\"value\":[]}" : "{\"value\":[{\"id\":\"" + ScriptId + "\",\"displayName\":\"" + AddCustomerRun.ScriptName + "\"}]}");
                if (u == IntuneScripts.ScriptsUrl && c.Method == "POST") { ScriptId = DemoAddCustomerWeb.ScriptId; return new WebReply(201, "{\"id\":\"" + ScriptId + "\"}"); }
                if (u.EndsWith("/assignments"))
                    return new WebReply(200, Assigned.Length == 0 ? "{\"value\":[]}" : "{\"value\":[{\"target\":{\"@odata.type\":\"#microsoft.graph.groupAssignmentTarget\",\"groupId\":\"" + Assigned + "\"}}]}");
                if (u.EndsWith("/assign") && c.Method == "POST") { Assigned = GroupId; return new WebReply(204, ""); }
                if (u.StartsWith(IntuneSetup.GroupsUrl + "?$filter="))
                    return new WebReply(200, GroupId.Length == 0 ? "{\"value\":[]}" : "{\"value\":[{\"id\":\"" + GroupId + "\",\"displayName\":\"" + AddCustomerRun.GroupName + "\",\"membershipRule\":\"" + AddCustomerRun.GroupRule.Replace("\"", "\\\"") + "\"}]}");
                if (u == IntuneSetup.GroupsUrl && c.Method == "POST") { GroupId = DemoAddCustomerWeb.GroupId; return new WebReply(201, "{\"id\":\"" + GroupId + "\"}"); }
                return Inner.Send(c);
            }

            public int Count(string method, string part)
            {
                int n = 0;
                foreach (WebCall c in Calls) if (c.Method == method && c.Url.Contains(part)) n++;
                return n;
            }
        }

        sealed class ListStore : ISessionStore
        {
            public readonly List<StoreEntry> Entries = new List<StoreEntry>();
            public string Title { get { return "test"; } }
            public void Put(string name, byte[] data, Dictionary<string, string> meta) { }
            public List<StoreEntry> List(string prefix) { return new List<StoreEntry>(Entries); }
            public byte[] Get(string name) { return null; }

            public void Add(string name, DateTime t)
            {
                StoreEntry e = new StoreEntry();
                e.Name = name;
                e.ModifiedUtc = t;
                Entries.Add(e);
            }
        }

        sealed class Kit
        {
            public Web Web = new Web();
            public MemorySecrets Secrets = new MemorySecrets();
            public MemoryKeyStore Keys = new MemoryKeyStore();
            public CustomerBook Book = new CustomerBook(new MemoryCustomerStorage(), new Plain());
            public SetupWizardRun Run;
            public int Saves;

            public Kit(string destination)
            {
                Run = new SetupWizardRun(new SetupWizardState(), Web, Secrets, Keys, Book);
                // The Hosted storage flows here are those of a PC where it is offered; HostedLater tests the default.
                Run.HostedOffered = true;
                Run.Now = delegate { return Now; };
                Run.SaveBook = delegate { Saves++; };
                if (destination != null) Run.Choose(destination);
            }

            public Arm Arm()
            {
                Arm a = new Arm(Web, delegate { return DemoWizardWeb.Token("user_impersonation"); });
                a.Pause = delegate { };
                return a;
            }

            public string Token()
            {
                return DemoWizardWeb.Token("DeviceManagementScripts.ReadWrite.All Group.ReadWrite.All", SetupPreflight.IntuneAdmin);
            }

            public IntuneSetup Intune()
            {
                return new IntuneSetup(Web, delegate { return DemoWizardWeb.Token("DeviceManagementScripts.ReadWrite.All Group.ReadWrite.All", SetupPreflight.IntuneAdmin); });
            }

            public StoragePlan Plan()
            {
                Arm a = Arm();
                return SetupStorage.Plan(a, a.Subscriptions(), OwnStorage.Load(Secrets), Book.All, DemoWizardWeb.Account);
            }
        }

        public static void Run()
        {
            Destinations();
            Steps();
            StateText();
            Resume();
            SignInsNeeded();
            Buttons();
            Patterns();
            AzurePreflight();
            IntunePreflight();
            Request();
            Errors();
            OrganizationNames();
            StoragePlanFound();
            AzureFlow();
            AzureFlowTwice();
            AgentPlaces();
            CustomerUpdateAsks();
            ChooseAnother();
            TaskSequence();
            ShareFlow();
            IntuneOnly();
            FirstDevice();
            StartOver();
            TestSteps();
            DemoFailures();
            OwnDevicesWork();
            StatusThroughIntune();
            ShareIsPinned();
            TenantIsConfirmed();
            NamesCards();
            ScriptIsSavedOnlyOnRequest();
            PrimaryButtonSaysWhy();
            ShareTakesAnyNameAndTenantId();
            Ways();
            CustomerStorage();
        }

        // Whenever the main button of a step is disabled, the footer says why in one sentence; when nothing blocks, it is
        // enabled. A question blocks only on its own step and for the name it is about.
        static void PrimaryButtonSaysWhy()
        {
            string[] steps = { SetupWizard.Where, SetupWizard.SignIn, SetupWizard.Storage, SetupWizard.Customer, SetupWizard.Devices, SetupWizard.Done };
            // Every combination of what a step depends on: blocked always comes with one sentence, never an empty one.
            int checkedCases = 0;
            foreach (string step in steps)
                for (int bits = 0; bits < 1 << 10; bits++)
                {
                    WizardGate g = new WizardGate();
                    g.Step = step;
                    g.Busy = (bits & 1) != 0;
                    g.Question = (bits & 2) != 0;
                    g.Name = (bits & 4) != 0 ? "N\u00f8rdvindTrackVice" : (bits & 8) != 0 ? "   " : "";
                    g.Tenant = (bits & 16) != 0 ? "187a735c-5a24-4194-932b-d8363c7c5c41" : (bits & 32) != 0 ? "not a tenant!" : "";
                    g.IsShare = (bits & 64) != 0;
                    g.Share = (bits & 128) != 0 ? @"\\fs01.contoso.com\TrackVice" : "";
                    g.StorageGone = (bits & 256) != 0;
                    g.StorageReady = (bits & 512) != 0;
                    string why = SetupWizard.Blocked(g);
                    if (why == null) continue;
                    checkedCases++;
                    string w = why.Trim();
                    if (w.Length == 0 || !(w.EndsWith(".") || w.EndsWith("\u2026")) || w.IndexOf(". ", StringComparison.Ordinal) >= 0 || w.Length > 90)
                    { T.Check(false, "a blocked button has one short sentence: '" + why + "'"); goto done; }
                }
            done:
            T.Check(checkedCases > 100, "many blocked cases were checked: " + checkedCases);

            WizardGate c = new WizardGate();
            c.Step = SetupWizard.Customer;
            c.Name = "N\u00f8rdvindTrackVice";
            c.Tenant = "187a735c-5a24-4194-932b-d8363c7c5c41";
            c.IsShare = true;
            T.Eq(null, SetupWizard.Blocked(c), "the reported Customer step (share, non-ASCII name, tenant ID) can be left");
            c.Tenant = "187A735C-5A24-4194-932B-D8363C7C5C41";
            T.Eq(null, SetupWizard.Blocked(c), "a tenant ID in capitals is fine");
            c.Tenant = " 187a735c-5a24-4194-932b-d8363c7c5c41 ";
            T.Eq(null, SetupWizard.Blocked(c), "a tenant ID with spaces around it is fine");
            Kit az = new Kit("azure");
            T.Eq(null, az.Run.NameProblem("N\u00f8rdvindTrackVice"), "the name Nørdvind has no problem for Azure either (its container name is made of ASCII)");
            c.Tenant = "contoso.onmicrosoft.com";
            T.Eq(null, SetupWizard.Blocked(c), "a domain in the tenant box is fine");
            c.Tenant = "";
            T.Eq(null, SetupWizard.Blocked(c), "an empty tenant box is fine");
            c.Tenant = "https://evil/";
            T.Check(SetupWizard.Blocked(c) != null && SetupWizard.Blocked(c).Contains("domain or a tenant ID"), "a tenant that is neither says so");
            c.Tenant = "";
            c.Question = true;
            T.Eq(SetupWizard.AnswerAbove, SetupWizard.Blocked(c), "a question: answer it");
            c.Question = false;
            c.Name = "  ";
            T.Eq("Type a name.", SetupWizard.Blocked(c), "no name: type one");
            c.Busy = true;
            T.Eq(SetupWizard.Working, SetupWizard.Blocked(c), "while a step runs: checking");

            WizardGate d = new WizardGate();
            d.Step = SetupWizard.Devices;
            d.NeedsIntune = true;
            T.Check(SetupWizard.Blocked(d).Contains("Intune"), "devices without the Intune sign-in say so");
            d.NeedsIntune = false;
            d.NeedsGroup = true;
            T.Check(SetupWizard.Blocked(d).Contains("group"), "devices without a group say so");
            WizardGate si = new WizardGate();
            si.Step = SetupWizard.SignIn;
            si.NeedsAzure = true;
            T.Check(SetupWizard.Blocked(si).Contains("Azure"), "sign-in step names what is missing");
            WizardGate st = new WizardGate();
            st.Step = SetupWizard.Storage;
            st.IsShare = true;
            T.Check(SetupWizard.Blocked(st).Contains("share"), "share step without a path says so");
            WizardGate w0 = new WizardGate();
            w0.Step = SetupWizard.Where;
            w0.Question = true;
            T.Eq(null, SetupWizard.Blocked(w0), "a question left over does not block Where");

            // A question stands only on its own step and for its own name.
            T.Check(SetupWizard.QuestionStands(SetupWizard.Customer, SetupWizard.Customer, "Contoso", " contoso "), "the question stands for its name");
            T.Check(!SetupWizard.QuestionStands(SetupWizard.Customer, SetupWizard.Customer, "Contoso", "N\u00f8rdvindTrackVice"), "another name drops it");
            T.Check(!SetupWizard.QuestionStands(SetupWizard.Customer, SetupWizard.Devices, "Contoso", "Contoso"), "a question of Devices does not block Customer");
            T.Check(!SetupWizard.QuestionStands(SetupWizard.Storage, SetupWizard.Storage, "Contoso", "Contoso"), "no question is asked on Storage");
            T.Check(!SetupWizard.QuestionStands(SetupWizard.Customer, SetupWizard.Customer, "", ""), "no question, nothing stands");
        }

        // The share destination keeps the customer name on this PC only (the script holds the share path and the
        // hash, not the name), so a name such as Nørdvind is fine; the tenant box takes a domain or a tenant ID.
        static void ShareTakesAnyNameAndTenantId()
        {
            string dir = Path.Combine(Path.GetTempPath(), "tv-sharename-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                Kit k = new Kit("share");
                k.Run.RunningExe = delegate { return Exe; };
                k.Run.RunShare(dir, Exe, "2.2.0");
                T.Eq(null, k.Run.NameProblem("N\u00f8rdvindTrackVice"), "a non-ASCII name has no problem for a share");
                // An Intune sign-in made earlier in this TrackVice (the main window) is not the share customer's tenant.
                k.Run.SignedTenantId = "6b1d3a5e-2f48-4c97-a0be-5d7e9f1c3a24";
                T.Check(!k.Run.UsesSignedTenant && !k.Run.NeedsTenantConfirm("N\u00f8rdvindTrackVice"), "a share asks no tenant question for an Intune sign-in");
                k.Run.RunCustomer("N\u00f8rdvindTrackVice", "187a735c-5a24-4194-932b-d8363c7c5c41", null, false);
                Customer c = k.Book.Find("N\u00f8rdvindTrackVice");
                T.Check(c != null && c.Tenant == "187a735c-5a24-4194-932b-d8363c7c5c41", "the customer is added with the tenant ID");
                bool ascii = true;
                foreach (char ch in k.Run.Script) if (ch > 126 || (ch < 32 && ch != '\r' && ch != '\n' && ch != '\t')) ascii = false;
                T.Check(ascii && !k.Run.Script.Contains("dvind"), "the share script stays printable ASCII and does not carry the name");
                T.Check(Throws(delegate { k.Run.RunCustomer("Fabrikam", "not a tenant!", null, false); }) && k.Book.Find("Fabrikam") == null, "a tenant that is neither a domain nor an ID is refused");
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch (Exception) { }
            }
        }

        static string Hash(byte[] b)
        {
            return AgentUpdate.Sha256Hex(b).ToUpperInvariant();
        }

        static void ShareIsPinned()
        {
            string dir = Path.Combine(Path.GetTempPath(), "tv-pin-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                Kit k = new Kit("share");
                k.Run.RunningExe = delegate { return Exe; };
                k.Run.RunShare(dir, Exe, "2.2.0");
                T.Eq(Hash(Exe), k.Run.State.ShareSha256, "the hash of the bytes put on the share is kept");
                k.Run.RunCustomer("Northwind Traders", "", null, false);
                T.Check(k.Run.Script.Contains(Hash(Exe)), "the script pins this TrackVice.exe");
                string exe = Path.Combine(Path.Combine(k.Run.State.Share, ShareStorage.AgentFolder), ShareStorage.ExeName);

                // Someone changes TrackVice.exe on the share between the steps.
                File.WriteAllBytes(exe, System.Text.Encoding.ASCII.GetBytes("MZ not TrackVice"));
                SetupWizardRun again = new SetupWizardRun(SetupWizardState.Parse(k.Run.State.Text()), k.Web, k.Secrets, k.Keys, k.Book);
                again.RunningExe = delegate { return Exe; };
                T.Eq("", again.LoadScript(), "opened again: no script for a changed TrackVice.exe");
                T.Check(again.ScriptProblem.Contains("not the one this PC put there") && again.ScriptProblem.Contains("Use this share again"), "and it says why and what to do: " + again.ScriptProblem);
                SetupProblem p = SetupErrorMap.Explain(Catch(delegate { again.RunDevices(SetupWizard.TargetTaskSequence, null, null, null, null); }), "use the share");
                T.Check(p != null && !again.State.DevicesDone, "the devices step refuses a changed TrackVice.exe");
                SetupProblem q = SetupErrorMap.Explain(Catch(delegate { k.Run.RunCustomer("Fabrikam Share", "", null, false); }), "add the customer");
                T.Check(q != null && q.Why.Contains("not the one this PC put there") && k.Book.Find("Fabrikam Share") == null, "a new customer step refuses it too, before saving anything");
                T.Check(Throws(delegate { k.Run.SaveScriptTo(Path.Combine(dir, "x.ps1")) ; }) || k.Run.Script.Contains(Hash(Exe)), "nothing pins the changed file");

                // Put back by Use this share: it works again.
                k.Run.RunShare(dir, Exe, "2.2.0");
                SetupWizardRun fixedRun = new SetupWizardRun(SetupWizardState.Parse(k.Run.State.Text()), k.Web, k.Secrets, k.Keys, k.Book);
                fixedRun.RunningExe = delegate { return Exe; };
                T.Check(fixedRun.LoadScript().Contains(Hash(Exe)), "after Use this share the script is made again, pinned");

                // A newer TrackVice on this PC than the one on the share.
                byte[] newer = System.Text.Encoding.ASCII.GetBytes("MZ TrackVice newer");
                SetupWizardRun updated = new SetupWizardRun(SetupWizardState.Parse(k.Run.State.Text()), k.Web, k.Secrets, k.Keys, k.Book);
                updated.RunningExe = delegate { return newer; };
                T.Eq("", updated.LoadScript(), "another TrackVice on this PC: no script");
                T.Check(updated.ScriptProblem.Contains("another version"), "and it says to put this one on the share");

                // The share check really runs: a share that went away is refused.
                SetupWizardState gone = SetupWizardState.Parse(k.Run.State.Text());
                gone.Share = "not a share path";
                SetupWizardRun goneRun = new SetupWizardRun(gone, k.Web, k.Secrets, k.Keys, k.Book);
                goneRun.RunningExe = delegate { return Exe; };
                T.Check(Throws(delegate { goneRun.VerifyShare(); }), "the share is checked, not assumed");
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch (Exception) { }
            }
        }

        static void TenantIsConfirmed()
        {
            // A new customer, signed in to Intune: the tenant must be confirmed before it is saved or written to.
            Kit k = new Kit("azure");
            k.Run.RunStorage(k.Arm(), k.Plan(), Exe, "2.2.0");
            k.Run.SignedTenantId = DemoWizardWeb.TenantId;
            T.Check(k.Run.NeedsTenantConfirm("Northwind Traders"), "a new customer needs the tenant confirmed");
            SetupProblem p = SetupErrorMap.Explain(Catch(delegate { k.Run.RunCustomer("Northwind Traders", DemoWizardWeb.TenantId, null, false); }), "add Northwind Traders");
            T.Check(p != null && p.What == "Confirm the tenant first." && !k.Run.State.CustomerDone && k.Book.Find("Northwind Traders") == null, "nothing is saved before");
            k.Run.ConfirmTenant(DemoWizardWeb.TenantId);
            T.Check(!k.Run.NeedsTenantConfirm("Northwind Traders"), "confirmed");
            k.Run.RunCustomer("Northwind Traders", DemoWizardWeb.TenantId, null, false);
            T.Eq(DemoWizardWeb.TenantId, k.Book.Find("Northwind Traders").Tenant, "the confirmed tenant ID is saved");
            T.Check(Throws(delegate { k.Run.ConfirmTenant("contoso.onmicrosoft.com"); }), "only a tenant ID can be confirmed");

            // A customer without a tenant, and a sign-in that was never confirmed: Intune is not written to.
            Kit b = new Kit("azure");
            b.Run.RunStorage(b.Arm(), b.Plan(), Exe, "2.2.0");
            b.Run.RunCustomer("Woodgrove", "", null, false);
            int posts = b.Web.Calls.FindAll(delegate (WebCall c) { return c.Method == "POST" && c.Url.StartsWith("https://graph.microsoft.com/", StringComparison.Ordinal); }).Count;
            SetupProblem q = SetupErrorMap.Explain(Catch(delegate { b.Run.RunDevices(SetupWizard.TargetAutopilot, null, b.Intune(), null, null); }), "add the agent");
            T.Check(q != null && q.What == "Confirm the tenant first.", "the devices step asks first");
            T.Eq(posts, b.Web.Calls.FindAll(delegate (WebCall c) { return c.Method == "POST" && c.Url.StartsWith("https://graph.microsoft.com/", StringComparison.Ordinal); }).Count, "and writes nothing to Intune");
            b.Run.ConfirmTenant(DemoWizardWeb.TenantId);
            b.Run.RunDevices(SetupWizard.TargetAutopilot, null, b.Intune(), null, null);
            T.Check(b.Run.State.DevicesDone && b.Run.State.ScriptTenant == DemoWizardWeb.TenantId, "after confirming it runs, and the script is paired with its tenant");

            // The script ID of another tenant is not taken as this wizard's own.
            b.Run.State.ScriptTenant = "0c7e1f3a-2b5d-4e8f-9a1c-3d5e7f9b1c2e";
            bool asked = false;
            b.Run.RunDevices(SetupWizard.TargetAutopilot, null, b.Intune(), delegate { asked = true; return false; }, null);
            T.Check(asked, "a script made in another tenant is replaced only after a question");

            // The name of the tenant, for the question.
            T.Eq("Northwind Traders (northwind.onmicrosoft.com)", SetupWizard.TenantName(new DemoWizardWeb(), "t"), "the tenant's name and domain");
            T.Eq(null, SetupWizard.TenantName(new Answer(new Web(), "/organization", 403, "{}"), "t"), "no name when it may not be read");
        }

        static void ScriptIsSavedOnlyOnRequest()
        {
            string dir = Path.Combine(Path.GetTempPath(), "tv-scripts-" + Guid.NewGuid().ToString("N"));
            try
            {
                Kit k = new Kit("azure");
                k.Run.ScriptFolder = dir;
                k.Run.RunStorage(k.Arm(), k.Plan(), Exe, "2.2.0");
                k.Run.RunCustomer("Northwind Traders", "", null, false);
                T.Check(!Directory.Exists(dir) || Directory.GetFiles(dir).Length == 0, "the customer step saves no file with the code");
                T.Eq("", k.Run.State.ScriptPath, "and keeps no path");
                Directory.CreateDirectory(dir);
                string path = k.Run.SaveScriptTo(Path.Combine(dir, "Install-TrackViceAgent-Northwind.ps1"));
                T.Check(File.ReadAllText(path).Contains(k.Run.Code), "Save the script writes it, with the code, where asked");
                T.Eq(path, k.Run.State.ScriptPath, "and remembers where");
            }
            finally
            {
                try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch (Exception) { }
            }
        }

        static void StatusThroughIntune()
        {
            ISetupDestination d = SetupDestinations.Find(SetupDestinations.Status);
            T.Check(d != null && !d.HasAgent && d is ISetupDevicesWork, "Status through Intune is a built-in destination without an agent");
            T.Eq(SetupDestinations.Intune, SetupDestinations.All[2].Id, "it sits next to Intune only");
            T.Eq(SetupDestinations.Status, SetupDestinations.All[3].Id, "as the fourth choice");
            T.Check(d.Needs.Contains("Remediations") && d.Needs.Contains("E3"), "it names the licence");
            T.Check(d.Gives.Contains("hour") && d.Gives.Contains("No storage") && d.Gives.Contains("nothing secret"), "it says what you get, honestly");
            T.Eq("where signin customer devices done", string.Join(" ", SetupWizard.Steps(d.Id).ToArray()), "its steps");
            T.Eq(d.Title, DeviceDestinations.Find(DeviceDestinations.IntuneStatus).Name, "its name comes from the destinations list");
            SetupDestinations.Remove(d.Id);
            T.Check(SetupDestinations.Find(d.Id) != null, "it cannot be removed");

            Kit k = new Kit(d.Id);
            T.Check(((ISetupDevicesWork)d).Plan(k.Run.State).Contains(StatusScript.Name), "the plan names the remediation");
            k.Run.RunCustomer("Northwind Traders", "northwind.onmicrosoft.com", null, false);
            T.Eq(0, k.Web.Calls.Count, "the customer step sends nothing");
            k.Run.RunDevices(SetupWizard.TargetAutopilot, null, k.Intune(), k.Token, delegate { return false; }, null);
            T.Check(k.Run.State.DevicesDone, "devices done");
            T.Check(k.Run.State.Made.Exists(delegate (SetupMade m) { return m.Title == "Remediation " + StatusScript.Name && !m.WasThere && m.Link.StartsWith("https://intune.microsoft.com/"); }), "the remediation is added, with a link");
            T.Check(k.Run.State.Made.Exists(delegate (SetupMade m) { return m.Title.StartsWith("Device group "); }), "and the group");
            T.Eq(1, k.Web.Calls.FindAll(delegate (WebCall c) { return c.Method == "POST" && c.Url == StatusSetup.Url; }).Count, "one remediation is made");
            T.Eq(0, k.Web.Calls.FindAll(delegate (WebCall c) { return c.Method == "POST" && c.Url == IntuneScripts.ScriptsUrl; }).Count, "no agent script");
            bool asked = false;
            k.Run.RunDevices(SetupWizard.TargetAutopilot, null, k.Intune(), k.Token, delegate { asked = true; return false; }, null);
            T.Eq(1, k.Web.Calls.FindAll(delegate (WebCall c) { return c.Method == "POST" && c.Url == StatusSetup.Url; }).Count, "again: the remediation is found, not made twice");
            T.Check(asked, "its script is replaced only after a question");
            T.Check(k.Run.State.Made.Exists(delegate (SetupMade m) { return m.Title == "Remediation " + StatusScript.Name && m.WasThere; }), "and the checklist says it was there");
            List<string> test = SetupWizard.TestSteps(k.Run.State);
            T.Check(test[0].StartsWith("Test on one device first"), "the last page says to test on one device first");
            T.Check(SetupWizard.Finished(k.Run.State), "finished once the remediation is there");
        }

        // A fourth destination as a colleague would add it: no agent, its own work in the Devices step.
        sealed class StatusDestination : ISetupDestination, ISetupDevicesWork
        {
            public int Runs;
            public string Id { get { return "test-status"; } }
            public string Title { get { return "Status through Intune"; } }
            public string Needs { get { return "Intune."; } }
            public string Gives { get { return "A status line."; } }
            public bool Recommended { get { return false; } }
            public bool HasAgent { get { return false; } }
            public string[] Steps { get { return new string[] { SetupWizard.Where, SetupWizard.SignIn, SetupWizard.Customer, SetupWizard.Devices, SetupWizard.Done }; } }
            public string Plan(SetupWizardState s) { return "A remediation."; }
            public string Next { get { return "Updates once an hour."; } }
            public List<string> TestSteps(SetupWizardState s) { return new List<string>(new string[] { "One device." }); }
            public void Run(SetupWizardState s, IntuneSetup api, IWeb web, Func<string> token, TenantGroup chosen, Func<bool> replace)
            {
                Runs++;
                s.Note(SetupWizard.Devices, "Remediation", "Made.", "", Runs > 1);
            }
        }

        static void OwnDevicesWork()
        {
            StatusDestination d = new StatusDestination();
            SetupDestinations.Register(d);
            try
            {
                T.Eq("intune", string.Join(" ", SetupWizard.SignIns(d.Id, false, false).ToArray()), "a new destination with Sign in signs in to Intune");
                Kit k = new Kit(d.Id);
                T.Check(k.Run.Work == d && !k.Run.HasAgent, "its work is found");
                T.Eq(SetupWizard.TargetAutopilot, k.Run.State.Target, "Autopilot devices by default");
                k.Run.RunCustomer("Northwind Traders", "northwind.onmicrosoft.com", null, false);
                T.Check(k.Run.State.CustomerDone && k.Run.Code == null && k.Web.Calls.Count == 0, "no agent: the customer only, no code, nothing sent");
                T.Eq(CustomerSituation.Reuse, k.Run.Situation("Northwind Traders"), "again: reused");
                T.Eq("signin", SetupWizard.Resume(k.Run.State, Facts(false, false, true, false, false)), "Devices needs the Intune sign-in");
                T.Check(Throws(delegate { k.Run.RunDevices(SetupWizard.TargetAutopilot, null, k.Intune(), null, null); }), "its work needs the token");
                k.Run.RunDevices(SetupWizard.TargetAutopilot, null, k.Intune(), k.Token, null, null);
                k.Run.RunDevices(SetupWizard.TargetAutopilot, null, k.Intune(), k.Token, null, null);
                T.Eq("One device.", SetupWizard.TestSteps(k.Run.State)[0], "its own test steps");
                T.Eq(2, d.Runs, "the destination does its own work, each time it is asked");
                T.Check(k.Run.State.DevicesDone && k.Run.State.Made.FindAll(delegate (SetupMade m) { return m.Title == "Remediation"; }).Count == 1, "its line is in the checklist once");
                T.Eq(0, k.Web.Calls.FindAll(delegate (WebCall c) { return c.Method == "POST"; }).Count, "the agent script is not added");
                T.Check(Throws(delegate { k.Run.RunDevices(SetupWizard.TargetGroup, null, k.Intune(), k.Token, null, null); }), "a group must be picked");
                T.Eq("done", SetupWizard.Resume(k.Run.State, Facts(false, false, true, false, false)), "resumes at Done");
            }
            finally { SetupDestinations.Remove(d.Id); }
        }

        static void Destinations()
        {
            List<ISetupDestination> all = SetupDestinations.All;
            T.Eq(4, all.Count, "four destinations are built in");
            T.Eq(SetupDestinations.Azure, all[0].Id, "Azure comes first");
            T.Check(all[0].Recommended && !all[1].Recommended && !all[2].Recommended, "only Azure is recommended");
            T.Check(!SetupDestinations.Find("intune").HasAgent, "Intune only installs nothing");
            T.Check(SetupDestinations.Find("AZURE") != null, "an ID is found without regard to case");
            foreach (ISetupDestination d in all)
            {
                T.Check(d.Needs.Length > 0 && d.Needs.Length < 120 && d.Gives.Length > 0 && d.Gives.Length < 130, "one short sentence each: " + d.Id);
                T.Check(!d.Needs.Contains("SAS") && !d.Gives.Contains("container"), "no Azure internals on the first page: " + d.Id);
            }

            // A fourth one, as a colleague would add it, and the ones the wizard refuses.
            SetupDestination extra = new SetupDestination("test-extra", "Somewhere else", "Something.", "Something.", false, true, SetupWizard.Where, SetupWizard.Customer, SetupWizard.Devices, SetupWizard.Done);
            SetupDestinations.Register(extra);
            T.Eq(5, SetupDestinations.All.Count, "a destination can be added");
            T.Eq("customer", SetupWizard.Next("test-extra", SetupWizard.Where), "its own steps are used");
            SetupDestinations.Register(new SetupDestination("TEST-EXTRA", "Again", "", "", false, true, SetupWizard.Where, SetupWizard.Done));
            T.Eq(5, SetupDestinations.All.Count, "adding one with the same ID replaces it");
            T.Eq("Again", SetupDestinations.Find("test-extra").Title, "the new one is used");
            T.Check(Throws(delegate { SetupDestinations.Register(new SetupDestination("x", "x", "", "", false, true, SetupWizard.Customer, SetupWizard.Done)); }), "steps must start with Where");
            T.Check(Throws(delegate { SetupDestinations.Register(new SetupDestination("x", "x", "", "", false, true, SetupWizard.Where, "billing", SetupWizard.Done)); }), "an unknown step is refused");
            T.Check(Throws(delegate { SetupDestinations.Register(new SetupDestination("", "x", "", "", false, true, SetupWizard.Where, SetupWizard.Done)); }), "a destination needs an ID");
            T.Check(Throws(delegate { SetupDestinations.Register(null); }), "null is refused");
            SetupDestinations.Remove("test-extra");
            SetupDestinations.Remove(SetupDestinations.Azure);
            T.Eq(4, SetupDestinations.All.Count, "the added one goes, the built-in ones stay");

            // The list handed out is a copy.
            SetupDestinations.All.Clear();
            T.Eq(4, SetupDestinations.All.Count, "the list is a copy");
            string[] st = SetupDestinations.Find("azure").Steps;
            st[1] = "x";
            T.Eq(SetupWizard.SignIn, SetupDestinations.Find("azure").Steps[1], "the steps are a copy");
        }

        static void Steps()
        {
            T.Eq("where signin storage customer devices done", string.Join(" ", SetupWizard.Steps("azure").ToArray()), "Azure has every step");
            T.Eq("where storage customer devices done", string.Join(" ", SetupWizard.Steps("share").ToArray()), "a share needs no sign-in to Azure");
            T.Eq("where signin customer done", string.Join(" ", SetupWizard.Steps("intune").ToArray()), "Intune only has no storage and no devices step");
            T.Eq("where signin storage customer devices done", string.Join(" ", SetupWizard.Steps("").ToArray()), "before a choice the rail shows the recommended way");
            T.Eq("signin", SetupWizard.Next("azure", "where"), "Next after Where");
            T.Eq("done", SetupWizard.Next("azure", "done"), "Done stays Done");
            T.Eq("where", SetupWizard.Next("azure", "nonsense"), "an unknown step starts over");
            T.Eq("customer", SetupWizard.Next("intune", "signin"), "Intune only skips storage");
            T.Eq(null, SetupWizard.Back("azure", "where"), "no Back on the first page");
            T.Eq("devices", SetupWizard.Back("azure", "done"), "Back from Done");
            T.Eq("where", SetupWizard.Back("share", "storage"), "Back from the share");
            T.Eq("File share", SetupWizard.Title("storage", "share"), "the share step has its own name");
            T.Eq("Storage", SetupWizard.Title("storage", "azure"), "the storage step");
            T.Eq(null, SetupWizard.Title("billing", "azure"), "no title for an unknown step");
        }

        static void StateText()
        {
            SetupWizardState s = new SetupWizardState();
            s.Destination = "azure";
            s.Step = "customer";
            s.Customer = "Northwind Traders";
            s.StorageDone = true;
            s.StartedUtc = Now;
            s.Note("storage", "Storage account northwindtrackvice", "In Northwind Production.", "https://portal.azure.com/#resource/x", false);
            s.Note("storage", "Update key", "Made on this PC.", "javascript:alert(1)", false);
            string text = s.Text();
            T.Check(!text.Contains("tv1:") && !text.Contains("sig="), "the state holds no secret");
            SetupWizardState r = SetupWizardState.Parse(text);
            T.Eq("customer", r.Step, "the step comes back");
            T.Eq("Northwind Traders", r.Customer, "the customer comes back");
            T.Check(r.StorageDone && !r.CustomerDone, "what is done comes back");
            T.Eq(Now, r.StartedUtc, "the start time comes back");
            T.Eq(2, r.Made.Count, "the checklist comes back");
            T.Eq("", r.Made[1].Link, "a link that is not a web page is dropped when written");
            T.Check(r.HasStarted, "a chosen destination counts as started");

            // A link that is not a web page, in text from elsewhere, is dropped when read.
            string bad = text.Replace("https:\\/\\/portal.azure.com\\/#resource\\/x", "file:\\/\\/\\/C:\\/Windows\\/System32\\/calc.exe");
            T.Check(bad != text, "the test changed the link");
            T.Eq("", SetupWizardState.Parse(bad).Made[0].Link, "a link that is not a web page is dropped when read");

            T.Check(!SetupWizardState.Parse("").HasStarted, "empty text is a new state");
            T.Check(!SetupWizardState.Parse("{not json").HasStarted, "damaged text is a new state");
            T.Check(!SetupWizardState.Parse("{\"Destination\":\"billing\",\"Step\":\"done\"}").HasStarted, "a destination that is gone starts over");
            T.Check(!SetupWizardState.Parse(new string('x', 300 * 1024)).HasStarted, "very long text is not read");
            SetupWizardState n = SetupWizardState.Parse("{\"Destination\":\"share\",\"Made\":[null]}");
            T.Eq("share", n.Destination, "a short state is read");
            T.Eq(0, n.Made.Count, "a null line is dropped");
            T.Eq("", n.Customer, "missing text is empty, not null");

            // Running a step again replaces its line, and Forget clears the step.
            s.Note("storage", "Update key", "Again.", "", true);
            int keys = 0;
            foreach (SetupMade m in s.Made) if (m.Title == "Update key") keys++;
            T.Eq(1, keys, "a line of the same title is replaced");
            s.Forget("storage");
            T.Eq(0, s.Made.Count, "Forget clears a step");
        }

        static SetupWizardState State(string dest, bool storage, bool customer, bool devices)
        {
            SetupWizardState s = new SetupWizardState();
            s.Destination = dest;
            s.StorageDone = storage;
            s.CustomerDone = customer;
            s.DevicesDone = devices;
            s.Target = SetupWizard.TargetAutopilot;
            return s;
        }

        static SetupWizard.Facts Facts(bool storage, bool key, bool customer, bool azure, bool intune)
        {
            SetupWizard.Facts f = new SetupWizard.Facts();
            f.StorageSaved = storage;
            f.KeyKept = key;
            f.CustomerSaved = customer;
            f.AzureSignedIn = azure;
            f.IntuneSignedIn = intune;
            return f;
        }

        static void Resume()
        {
            T.Eq("where", SetupWizard.Resume(new SetupWizardState(), Facts(false, false, false, false, false)), "nothing chosen opens Where");

            // Azure, opened again on a new run: no sign-ins are kept between runs.
            SetupWizardState s = State("azure", false, false, false);
            T.Eq("signin", SetupWizard.Resume(s, Facts(false, false, false, false, false)), "storage not set up and not signed in: Sign in");
            T.Eq("storage", SetupWizard.Resume(s, Facts(false, false, false, true, false)), "signed in to Azure: Storage");

            s = State("azure", false, false, false);
            T.Eq("customer", SetupWizard.Resume(s, Facts(true, true, false, false, false)), "storage saved with its key: straight to Customer");
            T.Check(s.StorageDone, "storage that is saved counts as done");

            s = State("azure", true, false, false);
            T.Eq("signin", SetupWizard.Resume(s, Facts(false, false, false, false, false)), "storage that went away is set up again");
            T.Check(!s.StorageDone, "and no longer counts as done");

            s = State("azure", true, false, false);
            T.Eq("signin", SetupWizard.Resume(s, Facts(true, false, false, false, false)), "the key is not kept: Customer needs Azure");

            s = State("azure", true, true, false);
            T.Eq("signin", SetupWizard.Resume(s, Facts(true, true, true, false, false)), "Devices needs Intune");
            T.Eq("devices", SetupWizard.Resume(s, Facts(true, true, true, false, true)), "signed in to Intune: Devices");
            s.Target = SetupWizard.TargetTaskSequence;
            T.Eq("devices", SetupWizard.Resume(s, Facts(true, true, true, false, false)), "a task sequence needs no Intune");

            s = State("azure", true, true, true);
            T.Eq("customer", SetupWizard.Resume(s, Facts(true, true, false, false, false)), "a customer that was removed is added again");
            T.Check(!s.CustomerDone && !s.DevicesDone, "and Devices follows it");

            s = State("azure", true, true, true);
            T.Eq("done", SetupWizard.Resume(s, Facts(true, true, true, false, false)), "everything done opens Done");
            T.Eq("done", s.Step, "the state says where it is");

            s = State("share", true, false, false);
            T.Eq("storage", SetupWizard.Resume(s, Facts(false, false, false, false, false)), "a share that is not there is asked again");
            s = State("share", true, false, false);
            s.Share = @"\\fs01\trackvice$";
            SetupWizard.Facts f = Facts(false, false, false, false, false);
            f.ShareThere = true;
            T.Eq("customer", SetupWizard.Resume(s, f), "a share that is there goes on");

            s = State("intune", false, false, false);
            T.Eq("signin", SetupWizard.Resume(s, Facts(false, false, false, false, false)), "Intune only signs in first");
            s.Tenant = "northwind.onmicrosoft.com";
            T.Eq("customer", SetupWizard.Resume(s, Facts(false, false, false, false, false)), "with a tenant the customer can be added without it");
            s = State("intune", false, true, false);
            T.Eq("done", SetupWizard.Resume(s, Facts(false, false, true, false, false)), "Intune only is done with the customer");
        }

        static void SignInsNeeded()
        {
            SetupWizardState f = State("azure", true, true, true);
            T.Check(!SetupWizard.Finished(f), "waiting for the first device is not finished");
            f.FirstDeviceSeen = true;
            T.Check(SetupWizard.Finished(f), "the first device finishes it");
            T.Check(SetupWizard.Finished(State("intune", false, true, false)), "Intune only is finished with the customer");
            T.Check(!SetupWizard.Finished(State("intune", false, false, false)), "but not before");
            T.Check(!SetupWizard.Finished(new SetupWizardState()), "nothing chosen is not finished");
            T.Eq("azure intune", string.Join(" ", SetupWizard.SignIns("azure", false, false).ToArray()), "a new setup signs in to both");
            T.Eq("intune", string.Join(" ", SetupWizard.SignIns("azure", true, true).ToArray()), "storage with its key needs no Azure sign-in");
            T.Eq("azure intune", string.Join(" ", SetupWizard.SignIns("azure", true, false).ToArray()), "storage without its key needs Azure");
            T.Eq("intune", string.Join(" ", SetupWizard.SignIns("intune", false, false).ToArray()), "Intune only signs in to Intune");
            T.Eq(0, SetupWizard.SignIns("share", false, false).Count, "a share needs no sign-in");
            Customer c = new Customer();
            c.Name = "Contoso";
            c.Tenant = "contoso.onmicrosoft.com";
            Web w = new Web();
            Func<string, string> resolve = delegate (string d) { return SetupWizard.TenantIdOf(w, d); };
            string contosoTid = SetupWizard.TenantIdOf(w, "contoso.onmicrosoft.com");
            T.Check(GraphClient.IsGuid(contosoTid) && contosoTid != DemoWizardWeb.TenantId, "a domain is turned into its tenant ID");
            T.Check(SetupWizard.TenantClash(c, DemoWizardWeb.TenantId, resolve).Contains("Sign in again"), "another tenant than the customer's is refused");
            T.Eq(null, SetupWizard.TenantClash(c, contosoTid, resolve), "the same tenant fits, kept as a domain");
            c.Tenant = contosoTid.ToUpperInvariant();
            T.Eq(null, SetupWizard.TenantClash(c, contosoTid, null), "the same tenant fits, kept as an ID");
            T.Check(SetupWizard.TenantClash(c, DemoWizardWeb.TenantId, null) != null, "two IDs are compared without a lookup");
            c.Tenant = "contoso.onmicrosoft.com";
            string unresolved = SetupWizard.TenantClash(c, DemoWizardWeb.TenantId, delegate (string d) { return null; });
            T.Check(unresolved != null && unresolved.Contains("could not check") && unresolved.Contains(DemoWizardWeb.TenantId), "a domain that cannot be looked up blocks, naming the signed-in tenant");
            T.Check(SetupWizard.TenantClash(c, DemoWizardWeb.TenantId, delegate (string d) { throw new InvalidOperationException(); }) != null, "a lookup that fails blocks");
            T.Check(SetupWizard.TenantClash(c, DemoWizardWeb.TenantId, delegate (string d) { return "not an id"; }) != null, "a lookup that returns rubbish blocks");
            T.Check(SetupWizard.TenantClash(c, "northwind.onmicrosoft.com", resolve) != null, "a sign-in without a tenant ID blocks");
            T.Eq(null, SetupWizard.TenantClash(c, "", resolve), "no sign-in at all: nothing is written to a tenant, nothing to compare");
            Web sov = new Web();
            Answer other = new Answer(sov, "openid-configuration", 200, "{\"issuer\":\"https://login.microsoftonline.us/0c7e1f3a-2b5d-4e8f-9a1c-3d5e7f9b1c2e/v2.0\"}");
            T.Eq(null, SetupWizard.TenantIdOf(other, "contoso.onmicrosoft.com"), "another cloud's issuer is not taken");
            T.Check(SetupWizard.TenantClash(c, DemoWizardWeb.TenantId, delegate (string d) { return SetupWizard.TenantIdOf(other, d); }) != null, "and then blocks");
            T.Eq(null, SetupWizard.TenantClash(null, DemoWizardWeb.TenantId, resolve), "a new customer fits any tenant");
            c.Tenant = "";
            T.Eq(null, SetupWizard.TenantClash(c, DemoWizardWeb.TenantId, resolve), "a customer without a tenant gets the one of the sign-in");
            int before = w.Calls.Count;
            foreach (string bad in new string[] { "", "x", "a/b.com", "evil.com/../x", "a b.com", "ünï.com" })
                T.Eq(null, SetupWizard.TenantIdOf(w, bad), "not a domain, not asked: " + bad);
            T.Eq(before, w.Calls.Count, "nothing is sent for something that is not a domain");
            T.Check(w.Calls[0].Url.StartsWith("https://login.microsoftonline.com/contoso.onmicrosoft.com/"), "the lookup goes to the sign-in service");
            T.Check(!w.Calls[0].Headers.ContainsKey("Authorization"), "without a token");

            Kit kc = new Kit("azure");
            kc.Run.RunStorage(kc.Arm(), kc.Plan(), Exe, "2.2.0");
            Customer kept = new Customer();
            kept.Name = "Contoso";
            kept.Tenant = "contoso.onmicrosoft.com";
            kc.Book.Add(kept);
            kc.Run.SignedTenantId = DemoWizardWeb.TenantId;
            SetupProblem wrong = SetupErrorMap.Explain(Catch(delegate { kc.Run.RunCustomer("Contoso", DemoWizardWeb.TenantId, null, true); }), "add Contoso");
            T.Check(wrong != null && wrong.SignInAgain && wrong.Do.StartsWith("Sign in again"), "the customer step refuses the wrong tenant, with Sign in again: " + (wrong == null ? "" : wrong.Text));
            T.Check(!kc.Run.State.CustomerDone && kc.Book.Find("Contoso").Tenant == "contoso.onmicrosoft.com", "and changes nothing");
            T.Check(SetupWizard.UsesIntune("") && SetupWizard.UsesIntune("group") && !SetupWizard.UsesIntune("ts") && !SetupWizard.UsesIntune("none"), "which targets use Intune");
        }

        static void Buttons()
        {
            SetupWizardState s = State("azure", false, false, false);
            T.Eq("Set up storage", SetupWizard.NextButton(s, "storage", false), "the button says what it does");
            T.Eq("Next", SetupWizard.NextButton(s, "storage", true), "nothing to do: Next");
            T.Eq("Save the customer", SetupWizard.NextButton(s, "customer", false), "customer");
            T.Eq("Add to Intune", SetupWizard.NextButton(s, "devices", false), "devices");
            s.Target = "ts";
            T.Eq("Next", SetupWizard.NextButton(s, "devices", false), "a task sequence changes nothing");
            s.CustomerDone = true;
            T.Eq("Next", SetupWizard.NextButton(s, "customer", false), "done: Next");
            T.Eq("Use this share", SetupWizard.NextButton(State("share", false, false, false), "storage", false), "share");
            T.Eq("Close", SetupWizard.NextButton(s, "done", false), "Done closes");
        }

        static void Patterns()
        {
            T.Check(SetupPreflight.Matches("*", "Microsoft.Storage/storageAccounts/write"), "* matches all");
            T.Check(SetupPreflight.Matches("Microsoft.Storage/*", "microsoft.storage/storageAccounts/write"), "case is ignored");
            T.Check(SetupPreflight.Matches("Microsoft.Storage/storageAccounts/*/action", "Microsoft.Storage/storageAccounts/listKeys/action"), "a star in the middle");
            T.Check(!SetupPreflight.Matches("*/read", "Microsoft.Storage/storageAccounts/write"), "read does not allow write");
            T.Check(!SetupPreflight.Matches("Microsoft.Storage/storageAccounts/read", "Microsoft.Storage/storageAccounts/write"), "no star: exact");
            T.Check(SetupPreflight.Matches("a**b", "ab") && !SetupPreflight.Matches("", "a") && SetupPreflight.Matches("", ""), "edge cases");
        }

        static List<Dictionary<string, object>> Perms(string json)
        {
            List<Dictionary<string, object>> l = new List<Dictionary<string, object>>();
            foreach (object o in (List<object>)ImeJson.Get(ImeJson.Parse(json) as Dictionary<string, object>, "value")) l.Add((Dictionary<string, object>)o);
            return l;
        }

        static void AzurePreflight()
        {
            List<Dictionary<string, object>> contributor = Perms("{\"value\":[{\"actions\":[\"*\"],\"notActions\":[\"Microsoft.Authorization/*/Delete\",\"Microsoft.Authorization/*/Write\"]}]}");
            T.Check(SetupPreflight.Allowed(contributor, SetupPreflight.StorageWrite), "Contributor may create storage");
            T.Check(!SetupPreflight.Allowed(contributor, "Microsoft.Authorization/roleAssignments/write"), "but not give roles");
            List<Dictionary<string, object>> two = Perms("{\"value\":[{\"actions\":[\"*/read\"],\"notActions\":[]},{\"actions\":[\"Microsoft.Storage/*\"],\"notActions\":[\"Microsoft.Storage/storageAccounts/listKeys/action\"]}]}");
            T.Check(SetupPreflight.Allowed(two, SetupPreflight.StorageWrite), "one of the sets allows it");
            T.Check(!SetupPreflight.Allowed(two, SetupPreflight.StorageKeys), "notActions takes it away");

            Kit k = new Kit("azure");
            Arm a = k.Arm();
            List<AzureSubscription> subs = a.Subscriptions();
            List<PreflightLine> l = SetupPreflight.Azure(a, subs, subs[0]);
            T.Eq(2, l.Count, "subscription and storage are checked");
            T.Check(l[0].State == PreflightState.Ok && l[1].State == PreflightState.Ok, "Contributor: ready");
            T.Check(!SetupPreflight.AnyMissing(l), "nothing missing");
            T.Eq(1, k.Web.Count("GET", "/providers/Microsoft.Authorization/permissions"), "one request");
            T.Eq(0, k.Web.Count("PUT", "") + k.Web.Count("POST", "/subscriptions/"), "nothing is changed");

            k.Web.Inner.Fail = "roles";
            l = SetupPreflight.Azure(a, subs, subs[0]);
            T.Eq(PreflightState.Missing, l[1].State, "a reader may not create storage");
            T.Check(l[1].Ask.Contains("Contributor") && l[1].Ask.Contains(subs[0].Name), "the exact role on the exact subscription");
            T.Check(l[1].Who.Length > 0, "and who can give it");

            l = SetupPreflight.Azure(a, new List<AzureSubscription>(), null);
            T.Eq(1, l.Count, "no subscription: one line");
            T.Eq(PreflightState.Missing, l[0].State, "no subscription is missing");
            T.Check(l[0].Ask.Contains("Contributor"), "with the role to ask for");

            k.Web.Status = 500;
            k.Web.Only = "/permissions";
            l = SetupPreflight.Azure(a, subs, subs[0]);
            T.Eq(PreflightState.Unknown, l[1].State, "no answer is unknown and does not block");
            k.Web.Status = 0;

            // May create accounts but not resource groups: go on with a group that exists.
            Web w = new Web();
            Arm b = new Arm(new Answer(w, "/permissions", 200, "{\"value\":[{\"actions\":[\"Microsoft.Storage/*\",\"*/read\"],\"notActions\":[]}]}"), delegate { return "t"; });
            l = SetupPreflight.Azure(b, subs, subs[0]);
            T.Eq(PreflightState.Unknown, l[1].State, "no resource groups: checked later");
            T.Check(l[1].Detail.Contains("Change"), "and says what to do");
        }

        sealed class Answer : IWeb
        {
            readonly IWeb inner;
            readonly string part, body;
            readonly int status;
            public Answer(IWeb inner, string part, int status, string body) { this.inner = inner; this.part = part; this.status = status; this.body = body; }
            public WebReply Send(WebCall c) { return c.Url.Contains(part) ? new WebReply(status, body) : inner.Send(c); }
        }

        static void IntunePreflight()
        {
            string admin = DemoWizardWeb.Token("DeviceManagementScripts.ReadWrite.All Group.ReadWrite.All", SetupPreflight.IntuneAdmin);
            List<PreflightLine> l = SetupPreflight.Intune(admin, delegate { return 200; }, true);
            T.Eq(3, l.Count, "consent, role and group");
            T.Check(!SetupPreflight.AnyMissing(l) && l[0].State == PreflightState.Ok && l[1].State == PreflightState.Ok && l[2].State == PreflightState.Ok, "an Intune Administrator is ready");
            T.Eq(2, SetupPreflight.Intune(admin, null, false).Count, "no group to make: no group line");

            l = SetupPreflight.Intune(DemoWizardWeb.Token("User.Read"), delegate { return 200; }, false);
            T.Eq(PreflightState.Missing, l[0].State, "no consent for scripts is missing");
            T.Check(l[0].Ask.Contains("DeviceManagementScripts.ReadWrite.All"), "the exact permission");

            l = SetupPreflight.Intune(DemoWizardWeb.Token("DeviceManagementScripts.ReadWrite.All"), delegate { return 403; }, false);
            T.Eq(PreflightState.Missing, l[1].State, "a refused read is missing");
            T.Check(l[1].Ask.Contains("Intune Administrator"), "the exact role");

            l = SetupPreflight.Intune(DemoWizardWeb.Token("DeviceManagementScripts.ReadWrite.All"), delegate { return 200; }, true);
            T.Eq(PreflightState.Unknown, l[1].State, "can read, role not known: checked later");
            T.Eq(PreflightState.Unknown, l[2].State, "groups: checked later, not missing");

            l = SetupPreflight.IntuneRead(DemoWizardWeb.Token("DeviceManagementManagedDevices.Read.All"), delegate { return 200; });
            T.Check(l.Count == 2 && !SetupPreflight.AnyMissing(l) && l[1].State == PreflightState.Ok, "Intune only: reading is ready");
            l = SetupPreflight.IntuneRead(DemoWizardWeb.Token("User.Read"), delegate { return 403; });
            T.Check(l[0].State == PreflightState.Missing && l[0].Ask.Contains(SetupPreflight.ReadScope), "Intune only: no consent to read");
            T.Check(l[1].State == PreflightState.Missing && l[1].Ask.Contains("Read Only Operator"), "Intune only: the role to ask for");
            T.Eq(PreflightState.Unknown, SetupPreflight.IntuneRead(null, null)[1].State, "Intune only: not checked blocks nothing");

            l = SetupPreflight.Intune("not a token", delegate { throw new InvalidOperationException(); }, false);
            T.Check(!SetupPreflight.AnyMissing(l), "a token that cannot be read blocks nothing");
            T.Check(SetupPreflight.Claims(null) == null && SetupPreflight.Claims("a.b") == null, "no claims from rubbish");
            T.Eq("Checked later", SetupPreflight.StateText(PreflightState.Unknown), "state text");
        }

        static void Request()
        {
            List<PreflightLine> l = SetupPreflight.Intune(DemoWizardWeb.Token("User.Read"), delegate { return 403; }, false);
            string r = SetupPreflight.Request("admin@northwind.onmicrosoft.com", l);
            T.Check(r.Contains("admin@northwind.onmicrosoft.com"), "the request names the account");
            T.Check(r.Contains("Admin consent") && r.Contains("Intune Administrator"), "and each missing thing");
            T.Check(r.Contains("can give it") || r.Contains("Administrator"), "and who gives it");
            T.Eq("", SetupPreflight.Request("x", SetupPreflight.Intune(DemoWizardWeb.Token("DeviceManagementScripts.ReadWrite.All", SetupPreflight.GlobalAdmin), null, false)), "nothing missing: no request");
            T.Eq("", SetupPreflight.Request("x", null), "no lines: no request");
        }

        static void Errors()
        {
            T.Eq(null, SetupErrorMap.Explain(null, "x"), "no error");
            T.Eq(null, SetupErrorMap.Explain(new OperationCanceledException(), "x"), "cancel is no error");

            SetupProblem p = SetupErrorMap.Explain(new SetupException("Could not reach management.azure.com. The name could not be resolved."), "set up the storage");
            T.Eq("Could not set up the storage.", p.What, "what happened");
            T.Check(p.Do.Contains("internet") && p.Do.Contains("Retry"), "network: check the connection and retry");

            p = SetupErrorMap.Explain(new SetupException("Microsoft Graph could not read the groups.", 503, "x"), "add the script");
            T.Check(p.Why.Contains("busy") && p.Do.StartsWith("Wait a minute"), "busy: wait, then retry");
            T.Check(p.Do.Contains(SetupErrorMap.RetrySafe), "and says a retry makes nothing twice");

            p = SetupErrorMap.Explain(new SetupException("The Intune sign-in has expired. Sign in again.", 401, ""), "add the script");
            T.Check(p.SignInAgain && p.Do.StartsWith("Sign in again"), "expired: sign in again");

            p = SetupErrorMap.Explain(new SetupException("Your account may not create storage accounts. Ask for Contributor on the subscription.", 403, "AuthorizationFailed"), "set up the storage");
            T.Eq("Your account may not create storage accounts.", p.Why, "refused: the first sentence is why");
            T.Check(p.Do.StartsWith("Ask for Contributor") && p.Do.EndsWith("Then press Retry."), "and the rest is what to do");
            T.Check(!p.SignInAgain, "a refusal is not a sign-in");

            p = SetupErrorMap.Explain(new SetupException("Access denied", 403, ""), "x");
            T.Check(p.Do.StartsWith("Ask for the role"), "refused without advice: ask for the role");

            p = SetupErrorMap.Explain(new SetupException("The storage account name northwindtrackvice is already taken.", 409, ""), "x");
            T.Check(p.Do.Contains("Change"), "a name that is taken: Change");

            p = SetupErrorMap.Explain(new IOException("The network path was not found"), "check the share");
            T.Eq("The network path was not found.", p.Why, "a sentence gets its full stop");
            T.Check(p.Do.Contains("path"), "share: check the path");

            p = SetupErrorMap.Explain(new SetupException("Enter a name. Use letters and digits."), "add the customer");
            T.Eq("Enter a name.", p.Why, "a known message: why");
            T.Eq("Use letters and digits.", p.Do, "and its advice");

            p = SetupErrorMap.Explain(new SetupException("Pick something"), "x");
            T.Check(p.Do.Contains("Retry"), "no advice: correct and retry");

            p = SetupErrorMap.Explain(new InvalidOperationException(""), "x");
            T.Check(p.Why.Length > 0 && p.Do.Contains("Report a problem"), "an unknown failure still says something");
            foreach (SetupProblem q in new SetupProblem[] { p })
                T.Check(q.Text.Contains(q.What) && q.Text.Contains(q.Do), "the text has every part");
        }

        static void OrganizationNames()
        {
            T.Eq("northwind", SetupWizard.OrganizationOf("admin@northwind.onmicrosoft.com"), "organization from the account");
            T.Eq("contoso", SetupWizard.OrganizationOf("a.b@Contoso-IT.com".Replace("-IT", "")), "lowercase");
            T.Eq("fabrikamit", SetupWizard.OrganizationOf("x@fabrikam-it.dk"), "only letters and digits");
            T.Eq("", SetupWizard.OrganizationOf("no account"), "no @");
            T.Eq("", SetupWizard.OrganizationOf("x@"), "nothing after @");
            T.Eq("northwind.onmicrosoft.com", SetupWizard.DomainOf("admin@northwind.onmicrosoft.com"), "domain");
            T.Eq("", SetupWizard.DomainOf(null), "no domain");
        }

        static void StoragePlanFound()
        {
            // Nothing there: a new account with a name from the sign-in, in rg-trackvice.
            Kit k = new Kit("azure");
            StoragePlan p = k.Plan();
            T.Check(p.NewAccount && !p.Ready, "nothing found: a new account");
            T.Eq("northwindtrackvice", p.AccountName, "named after the organization of the sign-in");
            T.Eq("rg-trackvice", p.ResourceGroup, "the default resource group");
            T.Check(p.NewGroup, "which is new");
            T.Eq("Northwind Production", p.Subscription.Name, "the first subscription");
            T.Eq(null, p.Problem(), "the defaults are good");
            T.Check(p.Headline.Contains("northwindtrackvice"), "the headline names it");
            T.Check(string.Join(" ", p.Lines().ToArray()).Contains("deleted after"), "and says how long uploads are kept");
            foreach (string line in p.Lines()) T.Check(!line.Contains("SAS") && !line.Contains("access polic") && !line.Contains("lifecycle"), "no Azure internals: " + line);
            T.Eq(0, k.Web.Count("PUT", "") + k.Web.Count("PATCH", "") + k.Web.Count("DELETE", ""), "finding changes nothing");
            p.AccountName = "No";
            T.Check(p.Problem() != null, "a bad name is a problem");
            p.AccountName = "northwindtrackvice";
            p.ResourceGroup = " ";
            T.Check(p.Problem() != null, "an empty group is a problem");

            // An account that looks like ours is found and used.
            Web w = new Web();
            Arm a = new Arm(new Answer(w, "/providers/Microsoft.Storage/storageAccounts?", 200, "{\"value\":[{\"id\":\"/subscriptions/s/resourceGroups/rg-trackvice/providers/Microsoft.Storage/storageAccounts/acmetrackvice\",\"name\":\"acmetrackvice\",\"location\":\"northeurope\",\"properties\":{\"primaryEndpoints\":{\"blob\":\"https://acmetrackvice.blob.core.windows.net/\"}}}]}"), delegate { return "t"; });
            List<AzureSubscription> subs = a.Subscriptions();
            p = SetupStorage.Plan(a, subs, null, new List<Customer>(), DemoWizardWeb.Account);
            T.Check(p.Existing != null && p.Existing.Name == "acmetrackvice", "an account TrackVice made is found");
            T.Eq("northeurope", p.Region, "with its region");
            T.Check(!p.NewAccount && p.FoundWhy.Contains("rg-trackvice"), "and why it was picked");
            T.Check(SetupStorage.LooksOurs(p.Existing), "it looks like ours");
            AzureAccount other = new AzureAccount();
            other.Name = "trackvice";
            other.ResourceGroup = "rg-x";
            T.Check(!SetupStorage.LooksOurs(other) && !SetupStorage.LooksOurs(null), "a bare name does not");

            // Hosted storage saved: nothing to find.
            Kit s = new Kit("azure");
            YourStorageSaved(s);
            p = SetupStorage.Plan(null, null, OwnStorage.Load(s.Secrets), null, "");
            T.Check(p.Ready && p.Headline.Contains("contosotrackvice"), "saved storage is used as it is");
            T.Eq(null, p.Problem(), "and has no problem");

            p = SetupStorage.Plan(k.Arm(), new List<AzureSubscription>(), null, null, "");
            T.Check(p.Subscription == null && p.Problem().Contains("Contributor"), "no subscription: ask for Contributor");
        }

        static void YourStorageSaved(Kit k)
        {
            MemorySecrets demo = YourStorageUi_DemoSecrets();
            foreach (KeyValuePair<string, string> kv in demo.Values) k.Secrets.Values[kv.Key] = kv.Value;
            bool made;
            using (UpdateKeys.LoadOrCreate(k.Keys, out made)) { }
        }

        // The same made-up storage the window's demo uses (YourStorageUi is a window file, not in the test build).
        static MemorySecrets YourStorageUi_DemoSecrets()
        {
            MemorySecrets s = new MemorySecrets();
            AzureAccount a = new AzureAccount();
            a.Name = "contosotrackvice";
            a.BlobEndpoint = "https://contosotrackvice.blob.core.windows.net/";
            a.Location = "westeurope";
            OwnStorage o = OwnStorage.Make(a, Convert.ToBase64String(Encoding.UTF8.GetBytes("made-up key for the TrackVice demo, not a real one")), "Contoso Production", Now);
            o.Save(s);
            return s;
        }

        static readonly byte[] Exe = Encoding.ASCII.GetBytes("MZ TrackVice test");

        static void AzureFlow()
        {
            Kit k = new Kit("azure");
            T.Eq(Now, k.Run.State.StartedUtc, "the start is noted");
            T.Eq(SetupWizard.TargetAutopilot, k.Run.State.Target, "Autopilot devices by default");
            StoragePlan plan = k.Plan();
            k.Run.RunStorage(k.Arm(), plan, Exe, "2.2.0");
            OwnStorage own = OwnStorage.Load(k.Secrets);
            T.Check(own != null && own.Account == "northwindtrackvice", "Hosted storage is set up and saved");
            T.Check(k.Run.State.StorageDone, "storage is done");
            T.Check(k.Run.State.Made.Exists(delegate (SetupMade m) { return m.Title == "Storage account northwindtrackvice" && m.Link.StartsWith("https://portal.azure.com/"); }), "the checklist links to the portal");
            T.Check(k.Run.State.Made.Exists(delegate (SetupMade m) { return m.Title == "TrackVice 2.2.0 is there for the devices"; }), "the first version is published");
            T.Eq(1, k.Web.Count("PUT", "/storageAccounts/northwindtrackvice?"), "one account is made");

            // Running Storage again changes nothing.
            StoragePlan saved = k.Plan();
            T.Check(saved.Ready, "the plan finds the saved storage");
            int calls = k.Web.Calls.Count;
            k.Run.RunStorage(k.Arm(), saved, Exe, "2.2.0");
            T.Eq(calls, k.Web.Calls.Count, "storage again: no request");
            T.Check(k.Run.State.Made.Exists(delegate (SetupMade m) { return m.WasThere && m.Title.StartsWith("Storage account"); }), "and says it was there");

            // The customer.
            T.Eq(CustomerSituation.New, k.Run.Situation("Northwind Traders"), "a new name");
            k.Run.RunCustomer("Northwind Traders", DemoWizardWeb.TenantId, null, false);
            T.Check(k.Run.State.CustomerDone && k.Run.State.Customer == "Northwind Traders", "the customer is added");
            T.Check(k.Book.Find("Northwind Traders") != null, "to the list");
            T.Eq(1, k.Saves, "which is saved");
            T.Check(k.Run.Code != null && k.Run.Code.StartsWith("tv1:"), "with a customer code kept");
            T.Check(k.Run.Script.Contains(k.Run.Code), "the script holds the code");
            T.Check(k.Run.TaskSequenceCommand() != null, "a task sequence step can be made");
            T.Check(!k.Run.State.Text().Contains("tv1:"), "the code is not in the state");
            int containers = k.Web.Count("PUT", "restype=container");
            T.Check(containers >= 1, "the container is made");

            // The devices.
            k.Run.RunDevices(SetupWizard.TargetAutopilot, null, k.Intune(), delegate { return false; }, null);
            T.Check(k.Run.State.DevicesDone, "devices done");
            T.Eq(DemoAddCustomerWeb.ScriptId, k.Run.State.ScriptId, "the script ID is kept");
            T.Eq(AddCustomerRun.GroupName, k.Run.State.GroupName, "the group is kept");
            T.Eq(1, k.Web.Calls.FindAll(delegate (WebCall c) { return c.Method == "POST" && c.Url == IntuneScripts.ScriptsUrl; }).Count, "one script is added");
            T.Eq(DemoWizardWeb.TenantId, k.Run.State.Tenant, "the tenant from the sign-in");
            T.Check(k.Run.State.Made.Exists(delegate (SetupMade m) { return m.Link.StartsWith("https://intune.microsoft.com/"); }), "links to Intune");
            T.Eq("done", SetupWizard.Resume(k.Run.State, Facts(true, true, true, false, false)), "resumes at Done");

            // What is kept between runs, in plain settings: names and IDs only.
            string kept = k.Run.State.Text();
            foreach (string secret in new string[] { "tv1:", "sig=", "sv=", "eyJ", "Bearer", "AccountKey", Convert.ToBase64String(Encoding.UTF8.GetBytes("made-up key for the TrackVice demo, not a real one")) })
                T.Check(kept.IndexOf(secret, StringComparison.OrdinalIgnoreCase) < 0, "the kept state holds no secret: " + secret);
            T.Check(kept.IndexOf(k.Run.Code.Substring(4, 20), StringComparison.Ordinal) < 0, "nor any part of the customer code");
            foreach (SetupMade m in k.Run.State.Made)
                T.Check(m.Detail.IndexOf("tv1:", StringComparison.Ordinal) < 0 && m.Detail.IndexOf("sig=", StringComparison.Ordinal) < 0, "a checklist line shows no code or link: " + m.Title);
        }

        static void AzureFlowTwice()
        {
            Kit k = new Kit("azure");
            k.Run.RunStorage(k.Arm(), k.Plan(), Exe, "2.2.0");
            k.Run.RunCustomer("Northwind Traders", "", null, false);
            k.Run.ConfirmTenant(DemoWizardWeb.TenantId);
            string code = k.Run.Code;
            int containers = k.Web.Count("PUT", "restype=container");
            int acl = k.Web.Count("PUT", "comp=acl");

            // A wizard opened again, with a new run on the same state: the customer is there with its code.
            SetupWizardRun again = new SetupWizardRun(SetupWizardState.Parse(k.Run.State.Text()), k.Web, k.Secrets, k.Keys, k.Book);
            again.Now = delegate { return Now; };
            T.Eq(CustomerSituation.Reuse, again.Situation("northwind traders"), "the name is found without regard to case");
            T.Check(again.LoadScript().Contains(code), "the script is made again from the kept code");
            again.RunCustomer("northwind traders", "", null, false);
            T.Eq(code, again.Code, "the code is the same");
            T.Eq(containers, k.Web.Count("PUT", "restype=container"), "no container is made again");
            T.Eq(acl, k.Web.Count("PUT", "comp=acl"), "no new links");
            T.Eq("Northwind Traders", again.State.Customer, "the name as it is kept");
            T.Check(again.State.Made.Exists(delegate (SetupMade m) { return m.WasThere; }), "says it was there");

            // Devices twice: the second run finds the group and the script it added and adds nothing.
            again.RunDevices(SetupWizard.TargetAutopilot, null, k.Intune(), delegate { return false; }, null);
            int posts = k.Web.Count("POST", "graph.microsoft.com");
            bool asked = false;
            again.RunDevices(SetupWizard.TargetAutopilot, null, k.Intune(), delegate { asked = true; return false; }, null);
            T.Eq(posts, k.Web.Count("POST", "graph.microsoft.com"), "devices again: no new group, script or assignment");
            T.Check(!asked, "the script this wizard added is updated without a question");
            T.Eq(1, k.Web.Count("PATCH", "deviceManagementScripts"), "its content is brought up to date");
            T.Check(again.State.Made.Exists(delegate (SetupMade m) { return m.Title.StartsWith("Device group") && m.WasThere; }), "the group was there");

            // A script of that name that this wizard did not add is replaced only after a question.
            again.State.ScriptId = "";
            asked = false;
            again.RunDevices(SetupWizard.TargetAutopilot, null, k.Intune(), delegate { asked = true; return false; }, null);
            T.Check(asked, "someone else's script: asked");
        }

        static void CustomerUpdateAsks()
        {
            Kit k = new Kit("azure");
            k.Run.RunStorage(k.Arm(), k.Plan(), Exe, "2.2.0");
            Customer c = new Customer();
            c.Name = "Contoso";
            c.AgentLocation = "https://other.blob.core.windows.net/trackvice?sp=rl&sig=x";
            k.Book.Add(c);
            T.Eq(CustomerSituation.Update, k.Run.Situation("Contoso"), "a customer with other storage");
            SetupProblem p = SetupErrorMap.Explain(Catch(delegate { k.Run.RunCustomer("Contoso", "", null, false); }), "add the customer");
            T.Check(p != null && p.Why.Contains("already exists") && p.Do.Contains("Update Contoso"), "it is not replaced without being asked");
            T.Check(!k.Run.State.CustomerDone, "and nothing is done");
            k.Run.RunCustomer("Contoso", "", null, true);
            T.Check(k.Run.State.CustomerDone && k.Book.Find("Contoso").AgentLocation.Contains("northwindtrackvice"), "Update replaces it");

            // A customer with nothing yet is used as it is.
            Customer b = new Customer();
            b.Name = "Woodgrove";
            k.Book.Add(b);
            T.Eq(CustomerSituation.Reuse, k.Run.Situation("Woodgrove"), "a customer without storage is filled in");

            T.Check(k.Run.NameProblem("") != null, "an empty name is refused");
            T.Check(Throws(delegate { k.Run.RunCustomer("Fabrikam", "not a tenant!", null, false); }), "a bad tenant is refused");
        }

        static void ChooseAnother()
        {
            Kit k = new Kit("azure");
            k.Run.State.StorageDone = true;
            k.Run.State.Note("storage", "x", "", "", false);
            k.Run.Choose("azure");
            T.Check(k.Run.State.StorageDone, "choosing the same keeps what was done");
            k.Run.Choose("intune");
            T.Check(!k.Run.State.StorageDone && k.Run.State.Made.Count == 0, "another destination starts its own list");
            T.Eq(SetupWizard.TargetAutopilot, k.Run.State.Target, "Intune: Autopilot devices");
            k.Run.Choose("share");
            T.Eq(SetupWays.TaskSequence, k.Run.State.Way, "a share: a task sequence by default");
            T.Check(Throws(delegate { k.Run.Choose("billing"); }), "an unknown destination is refused");
            T.Check(Throws(delegate { k.Run.RunDevices("ts", null, null, null, null); }), "devices before a customer is refused");
        }

        static void TaskSequence()
        {
            Kit k = new Kit("azure");
            k.Run.RunStorage(k.Arm(), k.Plan(), Exe, "2.2.0");
            k.Run.RunCustomer("Northwind Traders", "", null, false);
            k.Run.ConfirmTenant(DemoWizardWeb.TenantId);
            int calls = k.Web.Calls.Count;
            k.Run.RunDevices(SetupWizard.TargetTaskSequence, null, null, null, null);
            T.Eq(calls, k.Web.Calls.Count, "a task sequence changes nothing online");
            T.Check(k.Run.State.DevicesDone && k.Run.State.Way == SetupWays.TaskSequence && k.Run.State.TsDone, "devices done with a task sequence (by hand)");
            T.Check(k.Run.TaskSequenceCommand().Contains("TrackVice"), "the step to copy");
            k.Run.RunDevices(SetupWizard.TargetNone, null, null, null, null);
            T.Check(k.Run.State.Made.Exists(delegate (SetupMade m) { return m.Title == "Script for the devices"; }), "myself: the script is offered to copy or save");
            T.Check(Throws(delegate { k.Run.RunDevices(SetupWizard.TargetGroup, null, k.Intune(), null, null); }), "a group must be picked");
            T.Check(Throws(delegate { k.Run.RunDevices(SetupWizard.TargetAutopilot, null, null, null, null); }), "Intune needs a sign-in");
        }

        static void ShareFlow()
        {
            string dir = Path.Combine(Path.GetTempPath(), "tv-wizard-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                Kit k = new Kit("share");
                bool made;
                using (UpdateKeys.LoadOrCreate(k.Keys, out made)) { }
                T.Check(Throws(delegate { k.Run.RunShare("fs01 trackvice", Exe, "2.2.0"); }), "a path that is not a share is refused");
                T.Check(!k.Run.State.StorageDone, "and is not done");
                k.Run.RunShare(dir, Exe, "2.2.0");
                T.Check(k.Run.State.StorageDone && k.Run.State.Share.Length > 0, "the share is checked and used");
                T.Check(File.Exists(Path.Combine(Path.Combine(k.Run.State.Share, ShareStorage.AgentFolder), ShareStorage.ExeName)), "TrackVice is put there");
                k.Run.RunShare(dir, Exe, "2.2.0");
                T.Check(k.Run.State.StorageDone, "the share again is fine");
                k.Run.RunCustomer("Northwind Traders", "", null, false);
                T.Eq(k.Run.State.Share, k.Book.Find("Northwind Traders").AgentLocation, "the customer reads the share");
                T.Check(k.Run.Script.Length > 0, "a script for the devices");
                T.Eq(CustomerSituation.Reuse, k.Run.Situation("Northwind Traders"), "again: reused");
                T.Check(k.Run.TaskSequenceCommand() != null, "a task sequence step");
                k.Run.RunDevices(SetupWizard.TargetTaskSequence, null, null, null, null);
                T.Check(k.Run.State.DevicesDone, "devices done");
                T.Eq(0, k.Web.Calls.Count, "a share sends nothing to Microsoft");
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch (Exception) { }
            }
        }

        static void IntuneOnly()
        {
            Kit k = new Kit("intune");
            k.Run.RunCustomer("Northwind Traders", "northwind.onmicrosoft.com", null, false);
            Customer c = k.Book.Find("Northwind Traders");
            T.Check(c != null && c.Tenant == "northwind.onmicrosoft.com", "the customer with its tenant");
            T.Check(Customer.Blank(c.AgentLocation), "and no storage");
            T.Eq(null, k.Run.Code, "no customer code");
            T.Eq(0, k.Web.Calls.Count, "nothing is sent");
            k.Run.RunCustomer("Northwind Traders", "", null, false);
            T.Eq("northwind.onmicrosoft.com", k.Book.Find("Northwind Traders").Tenant, "again: the tenant is kept");
            T.Eq(1, k.Book.All.Count, "and the customer is not added twice");
            T.Eq("done", SetupWizard.Resume(k.Run.State, Facts(false, false, true, false, false)), "resumes at Done");
        }

        static void FirstDevice()
        {
            ListStore s = new ListStore();
            T.Eq(null, SetupWizard.FirstDevice(s, Now), "nothing yet");
            s.Add("sessions/old.json.gz", Now.AddHours(-2));
            s.Add("sessions/new.json.gz.meta", Now.AddMinutes(3));
            T.Eq(null, SetupWizard.FirstDevice(s, Now), "an old upload and a meta file do not count");
            s.Add("sessions/b.json.gz", Now.AddMinutes(9));
            s.Add("sessions/a.json.gz", Now.AddMinutes(4));
            T.Eq("sessions/a.json.gz", SetupWizard.FirstDevice(s, Now).Name, "the first one since the start");
            T.Eq("sessions/old.json.gz", SetupWizard.FirstDevice(s, DateTime.MinValue).Name, "start not known: any");
            T.Eq("", SetupWizard.DeviceName(null), "no device, no name");
        }

        static void StartOver()
        {
            Kit k = new Kit("azure");
            k.Run.RunStorage(k.Arm(), k.Plan(), Exe, "2.2.0");
            k.Run.RunCustomer("Northwind Traders", "", null, false);
            k.Run.ConfirmTenant(DemoWizardWeb.TenantId);
            k.Run.StartOver();
            T.Check(!k.Run.State.HasStarted && k.Run.State.Made.Count == 0 && k.Run.State.Customer.Length == 0, "starting over forgets the setup");
            T.Check(OwnStorage.Load(k.Secrets) != null && k.Book.Find("Northwind Traders") != null, "but keeps the storage and the customer");
            k.Run.Choose("azure");
            T.Eq(SetupWizard.PlaceCustomer, k.Run.State.Place, "the next customer keeps its data in its own Azure by default");
            T.Eq("signin", SetupWizard.Resume(k.Run.State, Facts(true, true, false, false, false)), "so it signs in first, for the customer's tenant");
            k.Run.ChoosePlace(SetupWizard.PlaceYours);
            T.Eq("customer", SetupWizard.Resume(k.Run.State, Facts(true, true, false, false, false)), "with Hosted storage chosen the next customer starts at Customer");
        }

        static void TestSteps()
        {
            SetupWizardState s = State("azure", true, true, true);
            s.Customer = "Northwind Traders";
            T.Check(string.Join(" ", SetupWizard.TestSteps(s).ToArray()).Contains("Autopilot"), "Autopilot test");
            s.Target = SetupWizard.TargetGroup;
            s.GroupName = "Pilot devices";
            T.Check(string.Join(" ", SetupWizard.TestSteps(s).ToArray()).Contains("Pilot devices"), "names the group");
            s.Target = "ts";
            T.Check(string.Join(" ", SetupWizard.TestSteps(s).ToArray()).Contains("task sequence"), "task sequence test");
            s.Target = "none";
            T.Check(string.Join(" ", SetupWizard.TestSteps(s).ToArray()).Contains("PowerShell"), "run it yourself");
            s.Destination = "intune";
            T.Check(string.Join(" ", SetupWizard.TestSteps(s).ToArray()).Contains("Northwind Traders"), "Intune only names the customer");
        }

        static void DemoFailures()
        {
            Kit k = new Kit("azure");
            k.Web.Inner.Fail = "storage";
            Exception ex = Catch(delegate { k.Run.RunStorage(k.Arm(), k.Plan(), Exe, "2.2.0"); });
            SetupProblem p = SetupErrorMap.Explain(ex, "set up the storage");
            T.Check(p != null && !k.Run.State.StorageDone, "a refused account fails the step");
            T.Check(p.Do.EndsWith("Then press Retry."), "and says to retry: " + (p == null ? "" : p.Text));
            k.Web.Inner.Fail = "";
            int groups = k.Web.Count("PUT", "/resourcegroups/");
            k.Run.RunStorage(k.Arm(), k.Plan(), Exe, "2.2.0");
            T.Check(k.Run.State.StorageDone, "Retry works");
            T.Eq(groups, k.Web.Count("PUT", "/resourcegroups/"), "the resource group made before the failure is not made again");

            k.Run.RunCustomer("Northwind Traders", "", null, false);
            k.Run.ConfirmTenant(DemoWizardWeb.TenantId);
            k.Web.Status = 503;
            k.Web.Only = "graph.microsoft.com";
            p = SetupErrorMap.Explain(Catch(delegate { k.Run.RunDevices(SetupWizard.TargetAutopilot, null, k.Intune(), null, null); }), "add the script");
            T.Check(p != null && p.Do.StartsWith("Wait a minute"), "Graph busy: wait and retry");
            T.Check(!k.Run.State.DevicesDone, "devices not done");
        }

        static bool Throws(Action a)
        {
            return Catch(a) != null;
        }

        static Exception Catch(Action a)
        {
            try { a(); return null; }
            catch (Exception ex) { return ex; }
        }
    }
}
