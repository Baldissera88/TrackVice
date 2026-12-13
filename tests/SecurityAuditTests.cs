namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.Text;

    // Fixes from the 2.9 security review: each test names what it keeps from coming back.
    public static class SecurityAuditTests
    {
        sealed class Web : IWeb
        {
            public readonly List<WebCall> Calls = new List<WebCall>();
            public Func<WebCall, WebReply> Answer;

            public WebReply Send(WebCall c)
            {
                Calls.Add(c);
                WebReply r = Answer != null ? Answer(c) : null;
                return r ?? new WebReply(404, "{}");
            }

            public int Count(string method)
            {
                int n = 0;
                foreach (WebCall c in Calls) if (c.Method == method) n++;
                return n;
            }
        }

        public static void Run()
        {
            ChosenTitleIsNotEnough();
            ChosenResourceGroupMustBeMade();
        }

        static OffboardItem Item(OffboardPlan p, string idStart)
        {
            foreach (OffboardItem i in p.Items) if (i.Id.StartsWith(idStart, StringComparison.Ordinal)) return i;
            return null;
        }

        // A resource group picked by name in Set up a customer may have been there before. Remove deletes a group with a
        // name of its own only when it carries the tag createdBy TrackVice, which a group TrackVice makes now gets.
        static void ChosenResourceGroupMustBeMade()
        {
            DemoOffboardWeb web = new DemoOffboardWeb();
            web.CustomerGroup = "rg-fabrikam-storage";
            web.GroupHasOthers = false;
            web.GroupTagged = false;
            OffboardContext x = OffboardDemo.Context(web, CustomerBook.Demo(), new MemorySecrets(), new MemorySettingStore(), OffboardDemo.Site(), new MemoryKeyStore());
            OffboardDemo.SignedIn(x, new DemoOffboardVault());
            x.Customer.Names = new CustomerNames();
            x.Customer.Names.ResourceGroup = "rg-fabrikam-storage";
            OffboardPlan p = OffboardCustomer.Build(x);
            OffboardItem g = Item(p, "storage-group");
            T.Check(g != null && !g.Offered && g.Refused != null && g.Refused.Contains("createdBy TrackVice"), "rg: a recorded group without the tag is kept");
            OffboardItem a = Item(p, "storage-account");
            T.Check(a != null && a.Offered, "rg: the account in it may still go");

            bool threw = false;
            try { OffboardStorage.DeleteGroup(x.Azure, DemoOffboardWeb.SubCustomer, "rg-fabrikam-storage", "/subscriptions/" + DemoOffboardWeb.SubCustomer + "/resourceGroups/rg-fabrikam-storage/providers/Microsoft.Storage/storageAccounts/none", "rg-fabrikam-storage"); }
            catch (SetupException ex) { threw = ex.Message.Contains("createdBy TrackVice"); }
            T.Check(threw && !web.Deleted.Contains("rg/" + DemoOffboardWeb.SubCustomer), "rg: deleting it is refused when it is read again");

            web.GroupTagged = true;
            g = Item(OffboardCustomer.Build(x), "storage-group");
            T.Check(g != null && g.Offered, "rg: a recorded group with the tag is offered");

            // rg-trackvice keeps the rules of 2.8: by its name.
            DemoOffboardWeb old = new DemoOffboardWeb();
            old.GroupHasOthers = false;
            old.GroupTagged = false;
            OffboardContext y = OffboardDemo.Context(old, CustomerBook.Demo(), new MemorySecrets(), new MemorySettingStore(), OffboardDemo.Site(), new MemoryKeyStore());
            OffboardDemo.SignedIn(y, new DemoOffboardVault());
            g = Item(OffboardCustomer.Build(y), "storage-group");
            T.Check(g != null && g.Offered, "rg: rg-trackvice without the tag is still offered");

            // A group Set up makes gets the tag.
            Web w = new Web();
            w.Answer = delegate (WebCall c) { return c.Method == "PUT" ? new WebReply(201, "{}") : null; };
            bool made = new Arm(w, delegate { return "token"; }).CreateResourceGroup("00000000-0000-4000-8000-000000000001", "rg-contoso", "westeurope");
            WebCall put = w.Calls.Find(delegate (WebCall c) { return c.Method == "PUT"; });
            string body = put != null && put.Body != null ? Encoding.UTF8.GetString(put.Body) : "";
            T.Check(made && body.Contains("\"createdBy\"") && body.Contains("\"TrackVice\""), "rg: a new group is tagged createdBy TrackVice: " + body);

            // A group that is there (the list of groups could not be read, or its name was typed) is not put again: a PUT
            // would replace its tags and mark it createdBy TrackVice, so Remove would offer to delete it.
            Web there = new Web();
            there.Answer = delegate (WebCall c)
            {
                if (c.Method == "GET" && c.Url.Contains("/resourcegroups/rg-fabrikam-ops?")) return new WebReply(200, "{\"name\":\"rg-fabrikam-ops\",\"location\":\"westeurope\",\"tags\":{\"owner\":\"ops\"}}");
                return c.Method == "PUT" ? new WebReply(200, "{}") : null;
            };
            made = new Arm(there, delegate { return "token"; }).CreateResourceGroup("00000000-0000-4000-8000-000000000001", "rg-fabrikam-ops", "westeurope");
            T.Check(!made && there.Count("PUT") == 0, "rg: a group that is there keeps its tags and is not tagged createdBy TrackVice");
            NewCustomerRun run = new NewCustomerRun();
            run.Customer = "Fabrikam";
            run.Subscription = new AzureSubscription();
            run.Subscription.Id = "00000000-0000-4000-8000-000000000001";
            run.ResourceGroup = "rg-fabrikam-ops";
            run.NewGroup = true;
            run.AccountName = "fabrikamtrackvice";
            try { run.SetUpStorage(new Arm(there, delegate { return "token"; }), delegate (string said) { }); }
            catch (SetupException) { }
            T.Check(there.Count("PUT") == 0 || !there.Calls.Exists(delegate (WebCall c) { return c.Method == "PUT" && c.Url.Contains("/resourcegroups/rg-fabrikam-ops?"); }), "rg: setup with a group it took for new does not put it");
            T.Check(run.Done.Contains("Resource group rg-fabrikam-ops, there already"), "rg: setup says the group was there");
        }

        static Dictionary<string, object> Script(string id, string name, string description, string file)
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["id"] = id;
            d["displayName"] = name;
            d["description"] = description;
            d["fileName"] = file;
            return d;
        }

        static string Code()
        {
            CustomerCode c = new CustomerCode();
            c.Name = "Contoso";
            c.Upload = "https://contosostore.blob.core.windows.net/tv-contoso?sp=cw&sig=abc";
            c.Agent = "https://contosostore.blob.core.windows.net/trackvice-agent?sp=r&sig=def";
            c.Key = UpdateKeys.PublicKey(UpdateKeys.Create());
            return c.ToString();
        }

        // A name chosen in Set up a customer can be the name of a script someone else made. Found by that name alone, the
        // script is unsure: Update in Intune never replaces its content, and Remove does not tick it.
        static void ChosenTitleIsNotEnough()
        {
            DateTime now = new DateTime(2026, 12, 1, 9, 0, 0, DateTimeKind.Utc);
            string ours = ScriptNames.Description("Contoso", "", "2.8.2", now);
            List<Dictionary<string, object>> l = new List<Dictionary<string, object>>();
            l.Add(Script("a", "Agent install", "Installs the Adatum inventory agent", "Install-Adatum.ps1"));
            FoundScript f = ScriptNames.Pick(l, "Contoso", "", "Agent install");
            T.Check(f != null && f.Id == "a" && f.Unsure, "title: a script someone else made with the chosen name is found, but unsure");

            l.Add(Script("b", "Agent install", ours, "Install-TrackViceAgent-Contoso.ps1"));
            f = ScriptNames.Pick(l, "Contoso", "", "Agent install");
            T.Check(f != null && f.Id == "b" && !f.Unsure, "title: the one TrackVice made with that name is taken over the other");

            l.Clear();
            l.Add(Script("a", "Agent install", "Installs the Adatum inventory agent", ""));
            l.Add(Script("c", "TrackVice agent · Contoso", ours, "Install-TrackViceAgent-Contoso.ps1"));
            f = ScriptNames.Pick(l, "Contoso", "", "Agent install");
            T.Check(f != null && f.Id == "c" && !f.Unsure, "title: the customer's own script by its usual name comes before a foreign one with the title");

            l.Clear();
            l.Add(Script("d", "NW agent", ours, ""));
            f = ScriptNames.Pick(l, "Contoso", "", "nw agent");
            T.Check(f != null && f.Id == "d" && !f.Unsure, "title: a TrackVice script renamed in Set up a customer is still found and sure");

            // Update in Intune with the chosen title: the foreign script gets no new content.
            Web w = new Web();
            w.Answer = delegate (WebCall c)
            {
                if (c.Method == "GET" && c.Url.StartsWith(IntuneScripts.ScriptsUrl + "?", StringComparison.Ordinal))
                    return new WebReply(200, "{\"value\":[{\"id\":\"b1b2c3d4-0000-4000-8000-000000000009\",\"displayName\":\"Agent install\",\"description\":\"Installs the Adatum inventory agent\",\"fileName\":\"Install-Adatum.ps1\"}]}");
                if (c.Method == "PATCH") return new WebReply(204, "");
                return null;
            };
            bool refused = false;
            try { CustomerCodeChange.UpdateIntune(new IntuneSetup(w, delegate { return "token"; }), "Contoso", Code(), "", "Agent install"); }
            catch (SetupException ex) { refused = ex.Message.Contains("does not say whose it is"); }
            T.Check(refused, "title: Update in Intune refuses a script found by the chosen name only");
            T.Eq(0, w.Count("PATCH"), "title: nothing is written to the foreign script");

            // Remove: the foreign script is listed but not ticked.
            Web o = new Web();
            o.Answer = delegate (WebCall c)
            {
                if (c.Method == "GET" && c.Url.StartsWith(IntuneScripts.ScriptsUrl + "?", StringComparison.Ordinal))
                    return new WebReply(200, "{\"value\":[{\"id\":\"b1b2c3d4-0000-4000-8000-000000000009\",\"displayName\":\"Agent install\",\"description\":\"Installs the Adatum inventory agent\",\"fileName\":\"Install-Adatum.ps1\"}]}");
                if (c.Method == "GET" && c.Url.Contains("/assignments")) return new WebReply(200, "{\"value\":[]}");
                return null;
            };
            List<OffboardIntune.Script> s = new OffboardIntune(o, delegate { return "token"; }, null).Scripts("Contoso", "", "Agent install");
            T.Check(s.Count == 1 && s[0].Unsure, "title: Remove shows the foreign script as unsure");
        }
    }
}
