namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;

    // The Step 0 seams of 3.1.0 (Mobile): Post through the gate, the batch skeleton, the scopes, the admin message, the flag.
    public static class V310SeamTests
    {
        const string Base = "https://graph.microsoft.com/beta/";

        public static void Run()
        {
            Scopes();
            AdminMessage();
            PostThroughGate();
            PostRetryAfter();
            FlagOff();
            Batch();
            BatchInner429();
            DemoName();
        }

        sealed class Fake
        {
            public GraphClient Client;
            public DateTime Now = new DateTime(2026, 12, 20, 10, 0, 0, DateTimeKind.Utc);
            public readonly List<TimeSpan> Slept = new List<TimeSpan>();
            public readonly List<string> Posted = new List<string>();
            public readonly List<string> Bodies = new List<string>();
            public int PostStatus = 200;
            public string PostRetry;
            public Func<string, string> Answer = delegate (string body) { return "{}"; };

            public Fake()
            {
                Client = GraphClient.ForTest(
                    delegate (string url, string token, out int status, out string retry) { status = 200; retry = null; return new Dictionary<string, object>(); },
                    SendBody);
                Client.Gate.Clock = delegate { return Now; };
                Client.Gate.Sleep = delegate (TimeSpan t) { Slept.Add(t); Now = Now + t; };
            }

            Dictionary<string, object> SendBody(string url, string token, string body, out int status, out string retry)
            {
                Posted.Add(url);
                Bodies.Add(body);
                status = PostStatus;
                retry = PostRetry;
                if (PostStatus == 429) { PostStatus = 200; PostRetry = null; return new Dictionary<string, object>(); }
                return (Dictionary<string, object>)ImeJson.Parse(Answer(body));
            }
        }

        static void Scopes()
        {
            List<string> l = AppPermissions.MobileScopes();
            T.Eq(3, l.Count, "mobile scopes: three");
            T.Check(l.Contains(GraphClient.Scope), "mobile scopes: managed devices");
            T.Check(l.Contains(GraphClient.MobileAppsScope), "mobile scopes: apps");
            T.Check(l.Contains(GraphClient.MobileConfigScope), "mobile scopes: configuration");
            foreach (string s in l) T.Check(AppPermissions.Find(s) != null && !AppPermissions.Find(s).Write, "mobile scopes: a known read permission " + s);
            GraphClient g = new GraphClient(null, null);
            T.Check(!g.CanReadMobile, "CanReadMobile is off with the default scope");
            g.Scopes = string.Join(" ", l.ToArray());
            T.Check(g.CanReadMobile, "CanReadMobile is on with the mobile scopes");
        }

        static void AdminMessage()
        {
            string plain = AdminConsent.Message("", GraphClient.DefaultClientId, GraphClient.Scope);
            T.Check(plain.IndexOf("phones", StringComparison.OrdinalIgnoreCase) < 0 && plain.IndexOf("tablets", StringComparison.OrdinalIgnoreCase) < 0, "admin message: no phones without the mobile scopes");
            T.Check(plain.Contains("follow Windows installations and Autopilot in your Intune."), "admin message: the Windows purpose is unchanged");
            string names = GraphClient.Scope + " " + GraphClient.ScriptScope + " " + GraphClient.MobileAppsScope;
            string noMobile = AdminConsent.Message("", GraphClient.DefaultClientId, names);
            T.Check(noMobile.IndexOf("phones", StringComparison.OrdinalIgnoreCase) < 0, "admin message: apps alone do not name phones");
            string scopes = string.Join(" ", AppPermissions.MobileScopes().ToArray());
            string mobile = AdminConsent.Message("", GraphClient.DefaultClientId, scopes);
            T.Check(mobile.Contains("the status of phones and tablets"), "admin message: names phones and tablets when asked");
            T.Check(mobile.Contains("It only reads."), "admin message: says it only reads");
            T.Check(mobile.Contains("DeviceManagementApps.Read.All: "), "admin message: a used-for line per permission");
            T.Check(plain.Contains("DeviceManagementManagedDevices.Read.All: "), "admin message: the used-for line is there for one permission too");
        }

        static void PostThroughGate()
        {
            Fake f = new Fake();
            f.Client.Gate.Block(TimeSpan.FromSeconds(4));
            Dictionary<string, object> r = f.Client.Post(Base + "$batch", "{\"requests\":[]}");
            T.Check(r != null, "Post answers");
            T.Eq(1, f.Posted.Count, "Post sent once");
            T.Eq(1, f.Slept.Count, "Post waits for the gate like a read");
            T.Eq(4.0, f.Slept[0].TotalSeconds, "Post waits what the gate holds");
            try { f.Client.Post("https://example.com/x", "{}"); T.Check(false, "Post to another host is refused"); }
            catch (GraphException) { T.Check(true, "Post to another host is refused"); }
        }

        static void PostRetryAfter()
        {
            Fake f = new Fake();
            f.PostStatus = 429;
            f.PostRetry = "3";
            Dictionary<string, object> r = f.Client.Post(Base + "$batch", "{}");
            T.Eq(2, f.Posted.Count, "Post retried once after a short Retry-After");
            T.Eq(3.0, f.Slept[0].TotalSeconds, "Post waited the Retry-After");
            T.Check(r != null, "Post answered after the wait");
            Fake g = new Fake();
            g.PostStatus = 429;
            g.PostRetry = "60";
            try { g.Client.Post(Base + "$batch", "{}"); T.Check(false, "a long Retry-After is handed back"); }
            catch (GraphWaitException ex) { T.Eq(60.0, ex.RetryAfter.Value.TotalSeconds, "a long Retry-After is handed back"); }
            T.Check(g.Client.Gate.Remaining().HasValue, "a throttled Post blocks the gate for every reader");
        }

        static void FlagOff()
        {
            T.Check(!Features.Mobile, "Features.Mobile is off");
            T.Check(!ShellPages.Is(ShellPages.Mobile), "flag off: the Mobile page is not a page");
            T.Eq(6, ShellPages.All.Length, "flag off: six pages");
            Features.Mobile = true;
            try
            {
                T.Check(ShellPages.Is(ShellPages.Mobile), "flag on: the Mobile page is a page");
                T.Eq(7, ShellPages.All.Length, "flag on: seven pages");
            }
            finally { Features.Mobile = false; }
        }

        static List<BatchRequest> Calls(int n)
        {
            List<BatchRequest> l = new List<BatchRequest>();
            for (int i = 1; i <= n; i++)
            {
                BatchRequest r = new BatchRequest();
                r.Id = "d" + i;
                r.Url = "/deviceManagement/managedDevices/id" + i + "/deviceCompliancePolicyStates";
                l.Add(r);
            }
            return l;
        }

        // Answers every call of a batch body with 200 and its own id, except the ids in throttled, which get 429.
        static string Answer(string body, string throttled)
        {
            Dictionary<string, object> req = (Dictionary<string, object>)ImeJson.Parse(body);
            List<object> items = (List<object>)req["requests"];
            System.Text.StringBuilder b = new System.Text.StringBuilder("{\"responses\":[");
            for (int i = items.Count - 1; i >= 0; i--)
            {
                string id = Http.Str((Dictionary<string, object>)items[i], "id");
                if (i != items.Count - 1) b.Append(',');
                if (id == throttled) b.Append("{\"id\":\"" + id + "\",\"status\":429,\"headers\":{\"Retry-After\":\"7\"},\"body\":{\"error\":{\"code\":\"TooManyRequests\"}}}");
                else b.Append("{\"id\":\"" + id + "\",\"status\":200,\"body\":{\"value\":[{\"id\":\"" + id + "-state\"}]}}");
            }
            return b.Append("]}").ToString();
        }

        static void Batch()
        {
            List<List<BatchRequest>> parts = GraphBatch.Split(Calls(45));
            T.Eq(3, parts.Count, "batch: 45 calls make three groups");
            T.Eq(20, parts[0].Count, "batch: the first group holds 20");
            T.Eq(5, parts[2].Count, "batch: the last group holds the rest");
            string body = GraphBatch.BuildRequest(Calls(2));
            Dictionary<string, object> o = (Dictionary<string, object>)ImeJson.Parse(body);
            List<object> reqs = (List<object>)o["requests"];
            T.Eq(2, reqs.Count, "batch: the request lists the calls");
            T.Eq("GET", Http.Str((Dictionary<string, object>)reqs[0], "method"), "batch: the method");
            Fake f = new Fake();
            f.Answer = delegate (string b) { return Answer(b, null); };
            List<BatchAnswer> all = GraphBatch.Run(f.Client, Calls(25), true);
            T.Eq(2, f.Posted.Count, "batch: 25 calls are two requests");
            T.Eq(GraphBatch.BetaUrl, f.Posted[0], "batch: sent to the beta batch address");
            T.Eq(25, all.Count, "batch: one answer per call");
            T.Check(all[0].Id == "d1" && all[24].Id == "d25" && all[0].Ok && all[24].Ok, "batch: answers are in the order of the calls, whatever order they came in");
        }

        static void BatchInner429()
        {
            Fake f = new Fake();
            f.Answer = delegate (string b) { return Answer(b, "d22"); };
            List<BatchRequest> calls = Calls(25);
            List<BatchAnswer> all = GraphBatch.Run(f.Client, calls, true);
            BatchAnswer bad = all[21];
            T.Eq("d22", bad.Id, "inner 429: the throttled call is found by its id");
            T.Eq(429, bad.Status, "inner 429: its own status");
            T.Eq(7.0, bad.RetryAfter.Value.TotalSeconds, "inner 429: its own Retry-After");
            T.Check(all[20].Ok && all[23].Ok, "inner 429: the others are kept");
            List<BatchRequest> again = GraphBatch.Again(calls, all);
            T.Eq(1, again.Count, "inner 429: only that call is sent again");
            T.Eq("d22", again[0].Id, "inner 429: the right call");
            T.Check(f.Client.Gate.Remaining().HasValue, "inner 429: the gate is blocked for every reader");
        }

        static void DemoName()
        {
            T.Check(MobileDemo.Is("mobile") && MobileDemo.Is("Mobile"), "demo: the name mobile is accepted");
            T.Check(!MobileDemo.Is("autopilot") && !MobileDemo.Is(null), "demo: other names are not mobile");
            T.Check(Demo.Mobile("mobile") != null && Demo.Mobile("mobile").Devices.Count == 142, "demo: the made-up phones for mobile");
            T.Check(Demo.Mobile("apps") == null, "demo: null for other names");
        }
    }
}
