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
