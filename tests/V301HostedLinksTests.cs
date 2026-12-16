namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;

    // 3.0.1: no path writes the access policies of a container that holds links in use, unless New links was confirmed.
    // Get it from Hosted storage, Add customer (Hosted and own Azure) and setting up Hosted storage sign the links again.
    public static class V301HostedLinksTests
    {
        const string Key = "AAECAwQFBgcICQoLDA0ODxAREhMUFRYXGBkaGxwdHh8gISIjJCUmJygpKissLS4vMDEyMzQ1Njc4OTo7PD0+Pw==";
        const string Sub = "00000000-0000-4000-8000-0000000000aa";
        static readonly DateTime Now = new DateTime(2026, 12, 16, 9, 0, 0, DateTimeKind.Utc);

        sealed class Web : IWeb
        {
            public readonly List<WebCall> Calls = new List<WebCall>();
            public string Acl = "<?xml version=\"1.0\" encoding=\"utf-8\"?><SignedIdentifiers />";
            public int ContainerStatus = 409;
            public WebReply Send(WebCall c)
            {
                Calls.Add(c);
                if (c.Url.Contains("comp=acl")) return c.Method == "GET" ? new WebReply(200, Acl) : new WebReply(200, "");
                if (c.Method == "PUT" && c.Url.Contains("restype=container")) return new WebReply(ContainerStatus, "");
                if (c.Method == "PUT" && c.Url.Contains("/blobServices/default/containers/")) return new WebReply(200, "{}");
                if (c.Url.Contains("/managementPolicies/default")) return new WebReply(c.Method == "GET" ? 404 : 200, "{}");
                if (c.Method == "POST" && c.Url.Contains("/listKeys")) return new WebReply(200, "{\"keys\":[{\"keyName\":\"key1\",\"permissions\":\"FULL\",\"value\":\"" + Key + "\"}]}");
                return new WebReply(404, "");
            }
            public int AclPuts()
            {
                int n = 0;
                foreach (WebCall c in Calls) if (c.Method == "PUT" && c.Url.Contains("comp=acl")) n++;
                return n;
            }
        }

        static string Pair(string a, string b, string expiry)
        {
            return "<?xml version=\"1.0\" encoding=\"utf-8\"?><SignedIdentifiers>"
                + "<SignedIdentifier><Id>" + a + "</Id><AccessPolicy><Start>2026-01-01T00:00:00Z</Start><Expiry>" + expiry + "</Expiry><Permission>cw</Permission></AccessPolicy></SignedIdentifier>"
                + "<SignedIdentifier><Id>" + b + "</Id><AccessPolicy><Start>2026-01-01T00:00:00Z</Start><Expiry>" + expiry + "</Expiry><Permission>rl</Permission></AccessPolicy></SignedIdentifier>"
                + "</SignedIdentifiers>";
        }

        static OwnStorage Own()
        {
            AzureAccount a = new AzureAccount();
            a.Name = "contosotrackvice";
            a.BlobEndpoint = "https://contosotrackvice.blob.core.windows.net/";
            return AgentAccess.Account(a, Key);
        }

        public static void Run()
        {
            GetFromHosted();
            AgentPolicies();
            OwnAzureAdd();
        }

        static void GetFromHosted()
        {
            Web w = new Web();
            w.Acl = Pair("upload-2", "viewer-2", "2028-01-01T00:00:00Z");
            CustomerStorageResult r = CustomerStorageLink.Make(w, Own(), "Contoso", Now);
            T.Eq(0, w.AclPuts(), "get from hosted: links in use are not replaced");
            T.Check(r.LinksReused && LinkRotation.PolicyOf(r.Upload) == "upload-2" && LinkRotation.PolicyOf(r.Viewer) == "viewer-2", "get from hosted: they are signed again");
            Web n = new Web();
            n.Acl = w.Acl;
            CustomerStorageResult nr = CustomerStorageLink.Make(n, Own(), "Contoso", Now, true);
            T.Check(n.AclPuts() == 1 && !nr.LinksReused && LinkRotation.PolicyOf(nr.Upload) == "upload-3", "get from hosted: a confirmed New links replaces them");
            Web gone = new Web();
            gone.Acl = Pair("upload-2", "viewer-2", "2026-06-01T00:00:00Z");
            CustomerStorageLink.Make(gone, Own(), "Contoso", Now);
            T.Eq(1, gone.AclPuts(), "get from hosted: expired links are replaced, nothing in use stops");
            Web fresh = new Web();
            fresh.ContainerStatus = 201;
            CustomerStorageLink.Make(fresh, Own(), "Contoso", Now);
            T.Eq(1, fresh.AclPuts(), "get from hosted: a new container gets its policies");
            // Add customer (Hosted) uses the same default.
            Web add = new Web();
            add.Acl = w.Acl;
            AddCustomerRun ar = new AddCustomerRun();
            ar.Customer = "Contoso";
            ar.MakeStorage(add, Own(), Now);
            T.Eq(0, add.AclPuts(), "add customer: a private space in use keeps its links");
        }

        static void AgentPolicies()
        {
            Web w = new Web();
            w.Acl = Pair("agent-read-3", "agent-publish-3", "2027-12-01T00:00:00Z");
            OwnStorage own = Own();
            AgentAccessLinks l = own.UsePolicies(w, Now);
            T.Eq(0, w.AclPuts(), "hosted setup: agent links in use are not replaced");
            T.Check(l.ReadPolicy == "agent-read-3" && LinkRotation.PolicyOf(own.AgentRead) == "agent-read-3", "hosted setup: the agent links are signed again");
            Web n = new Web();
            n.Acl = w.Acl;
            AgentAccessLinks l2 = Own().UsePolicies(n, Now, true);
            T.Check(n.AclPuts() == 1 && l2.ReadPolicy == "agent-read-4", "hosted setup: New agent links replaces them");
            Web half = new Web();
            half.Acl = "<?xml version=\"1.0\" encoding=\"utf-8\"?><SignedIdentifiers><SignedIdentifier><Id>agent-read-3</Id><AccessPolicy><Start>2026-01-01T00:00:00Z</Start><Expiry>2027-12-01T00:00:00Z</Expiry><Permission>r</Permission></AccessPolicy></SignedIdentifier></SignedIdentifiers>";
            bool refused = false;
            try { Own().UsePolicies(half, Now); } catch (SetupException) { refused = true; }
            T.Check(refused && half.AclPuts() == 0, "hosted setup: half a pair in use is not replaced without New links");
        }

        static void OwnAzureAdd()
        {
            Web w = new Web();
            w.Acl = Pair("upload-4", "viewer-4", "2028-06-01T00:00:00Z");
            AddCustomerRun r = new AddCustomerRun();
            r.Customer = "Fabrikam";
            r.OwnAzure = true;
            NewCustomerRun st = new NewCustomerRun();
            AzureSubscription s = new AzureSubscription();
            s.Id = Sub;
            s.Name = "Fabrikam";
            st.Subscription = s;
            st.NewAccount = false;
            AzureAccount a = new AzureAccount();
            a.Id = "/subscriptions/" + Sub + "/resourceGroups/rg-a/providers/Microsoft.Storage/storageAccounts/fabrikamtrackvice";
            a.Name = "fabrikamtrackvice";
            a.BlobEndpoint = "https://fabrikamtrackvice.blob.core.windows.net/";
            st.Account = a;
            r.Storage = st;
            r.SetUpOwnAzure(new Arm(w, delegate { return "arm"; }), Now, delegate { });
            T.Eq(0, w.AclPuts(), "own azure add: the links of an account in use are not replaced");
            T.Check(LinkRotation.PolicyOf(r.Upload) == "upload-4", "own azure add: they are signed again");
        }
    }
}
