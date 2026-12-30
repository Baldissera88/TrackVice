namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;

    // Intune names and HTTP 429: one gate for every read of a sign-in, a retry of only the skipped part, and plain text.
    public static class V301GraphTests
    {
        const string Script = "4e9c5f60-7182-4d9e-9fa0-2b3c4d5e6f70", AppA = "1b6f2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c4d";
        const string Rem = "3d8b4e5f-6071-4c8d-8e9f-1a2b3c4d5e6f", DevId = "5fad6071-8293-4eaf-8ab1-3c4d5e6f7081";
        const string Other = "https://graph.microsoft.com/beta/deviceManagement/managedDevices/count";

        // A made-up Graph behind GraphClient: answers by URL start; a URL in Throttle answers 429 with Retry-After until
        // the fake clock passes ThrottleUntil.
        sealed class Fake
        {
            public readonly GraphClient Client;
            public DateTime Now = new DateTime(2026, 12, 16, 8, 30, 0, DateTimeKind.Utc);
            public readonly List<string> Sent = new List<string>();
            public readonly List<TimeSpan> Slept = new List<TimeSpan>();
            public readonly HashSet<string> Throttle = new HashSet<string>();
            public DateTime ThrottleUntil = DateTime.MinValue;
            public string RetryHeader = "120";
            public string Body429 = "{\"error\":{\"code\":\"TooManyRequests\",\"message\":\"An error has occurred\"}}";

            public Fake()
            {
                Client = GraphClient.ForTest(Send);
                Client.Gate.Clock = delegate { return Now; };
                Client.Gate.Sleep = delegate (TimeSpan t) { Slept.Add(t); Now = Now + t; };
            }

            Dictionary<string, object> Send(string url, string token, out int status, out string retry)
            {
                Sent.Add(url);
                retry = null;
                status = 200;
                foreach (string k in Throttle)
                    if (url.StartsWith(k, StringComparison.Ordinal) && Now < ThrottleUntil)
                    {
                        status = 429;
                        retry = RetryHeader;
                        return (Dictionary<string, object>)ImeJson.Parse(Body429);
                    }
                string json;
                if (url.StartsWith(IntuneNames.ScriptsUrl, StringComparison.Ordinal)) json = List(Script, "Set time zone");
                else if (url.StartsWith(IntuneLookup.AppsUrl, StringComparison.Ordinal)) json = List(AppA, "Contoso VPN");
                else if (url.StartsWith(IntuneLookup.RemediationsUrl, StringComparison.Ordinal)) json = List(Rem, "Clear the Teams cache");
                else if (url.StartsWith(IntuneLookup.FindDevicesUrl + "?", StringComparison.Ordinal)) json = List(DevId, null).Replace("\"displayName\":null", "\"deviceName\":\"CONTOSO-PC01\"");
                else if (url.EndsWith("/deviceConfigurationStates", StringComparison.Ordinal))
                    json = "{\"value\":[{\"id\":\"6a1b2c3d-0000-4000-8000-000000000001\",\"displayName\":\"Contoso Wi-Fi\",\"state\":\"compliant\"}]}";
                else json = "{\"value\":[]}";
                return (Dictionary<string, object>)ImeJson.Parse(json);
            }

            static string List(string id, string name)
            {
                return "{\"value\":[{\"id\":\"" + id + "\",\"displayName\":" + (name == null ? "null" : "\"" + name + "\"") + "}]}";
            }

            public int Count(string start)
            {
                int n = 0;
                foreach (string s in Sent) if (s.StartsWith(start, StringComparison.Ordinal)) n++;
                return n;
            }
        }

        static LookupChoice All()
        {
            LookupChoice c = new LookupChoice();
            c.Scripts = c.Apps = c.Remediations = c.Profiles = true;
            return c;
        }

        public static void Run()
        {
            GateRules();
            ErrorText();
            SkippedParts();
            WatchAndNames();
            RetryOnlySkipped();
            RetryLimit();
            ServerBusy();
        }

        static void GateRules()
        {
            Fake f = new Fake();
            GraphGate g = f.Client.Gate;
            g.Enter(GraphPriority.Names, GraphClient.MaxInlineWait);
            g.Enter(GraphPriority.Names, GraphClient.MaxInlineWait);
            T.Eq(1, f.Slept.Count, "names reads are spread: the second waits the minimum gap");
            T.Eq(250.0, f.Slept[0].TotalMilliseconds, "the gap is 250 ms");
            f.Slept.Clear();
            g.Enter(GraphPriority.Watch, GraphClient.MaxInlineWait);
            T.Eq(0, f.Slept.Count, "a watch read is not spread");
            g.Block(TimeSpan.FromSeconds(5));
            g.Block(TimeSpan.FromSeconds(2));
            T.Eq(5.0, g.Remaining().Value.TotalSeconds, "the later end of two waits is kept");
            g.Enter(GraphPriority.Watch, GraphClient.MaxInlineWait);
            T.Eq(1, f.Slept.Count, "a watch read waits a short block out");
            T.Check(g.Remaining() == null, "the block is over after the wait");
            g.Block(TimeSpan.FromSeconds(90));
            GraphWaitException ex = null;
            try { g.Enter(GraphPriority.Names, GraphClient.MaxInlineWait); } catch (GraphWaitException e) { ex = e; }
            T.Check(ex != null && ex.RetryAfter.Value.TotalSeconds == 90, "a names read never waits inline: it is told when to come back");
            T.Eq(f.Now.AddSeconds(90), ex.RetryAfterUtc, "the time to come back");
            ex = null;
            try { g.Enter(GraphPriority.Watch, GraphClient.MaxInlineWait); } catch (GraphWaitException e) { ex = e; }
            T.Check(ex != null, "a watch read over the inline limit is thrown back too");
        }

        static void ErrorText()
        {
            T.Eq("Wait.", GraphClient.Sentence("Wait"), "a full stop is added");
            T.Eq("Wait.", GraphClient.Sentence("Wait. "), "an existing one stays");
            T.Eq("Why?", GraphClient.Sentence("Why?"), "a question mark ends it");
            T.Check(GraphClient.Sentence(null) == null, "null stays null");
            Fake f = new Fake();
            f.Throttle.Add(IntuneLookup.AppsUrl);
            f.ThrottleUntil = f.Now.AddMinutes(10);
            string msg = null;
            try { f.Client.Get(IntuneLookup.AppsUrl, GraphPriority.Names); } catch (GraphException e) { msg = e.Message; }
            T.Eq("Microsoft Graph asked TrackVice to wait (HTTP 429).", msg, "Graph's generic text is dropped when the status says it");
            f.Body429 = "{\"error\":{\"code\":\"TooManyRequests\",\"message\":\"Too many requests for this tenant\"}}";
            f.Client.Gate.BlockedUntilUtc = null;
            msg = null;
            try { f.Client.Get(IntuneLookup.AppsUrl, GraphPriority.Names); } catch (GraphException e) { msg = e.Message; }
            T.Eq("Microsoft Graph asked TrackVice to wait (HTTP 429). Too many requests for this tenant.", msg, "a specific text is kept, as a sentence");
        }

        static void SkippedParts()
        {
            Fake f = new Fake();
            f.Throttle.Add(IntuneLookup.AppsUrl);
            f.ThrottleUntil = f.Now.AddMinutes(10);
            LookupResult r = IntuneLookup.Run(f.Client, All(), "CONTOSO-PC01", f.Now);
            T.Eq(0, r.Problems.Count, "a 429 is not a problem");
            T.Check(r.Parts[LookupResult.PartScripts].Read, "script names were read before");
            T.Check(r.Parts[LookupResult.PartApps].Skipped, "the throttled part is skipped");
            T.Check(r.Parts[LookupResult.PartRemediations].Skipped && r.Parts[LookupResult.PartProfiles].Skipped, "the parts after it are skipped");
            T.Eq(1, f.Count(IntuneLookup.AppsUrl), "Graph was asked once for apps");
            T.Eq(0, f.Count(IntuneLookup.RemediationsUrl) + f.Count(IntuneLookup.DevicesUrl) + f.Count(IntuneLookup.FindDevicesUrl), "no read of the skipped parts reached Graph");
            T.Eq(f.Now.AddSeconds(120), r.RetryAtUtc.Value, "the retry time is Graph's Retry-After");
            string at = r.RetryAtUtc.Value.ToLocalTime().ToString("HH:mm");
            T.Eq("Read from Intune: 1 script name. App names, remediation names and configuration profile names will be read again at " + at + ".", r.Summary(), "the status text is plain");
            T.Check(r.Summary().IndexOf("An error has occurred", StringComparison.Ordinal) < 0, "no generic Graph text");
            LookupChoice again = r.SkippedChoice();
            T.Check(!again.Scripts && again.Apps && again.Remediations && again.Profiles, "only the skipped parts are chosen again");
            f.Throttle.Clear();
            f.Throttle.Add(IntuneNames.ScriptsUrl);
            LookupChoice c = new LookupChoice();
            c.Profiles = true;
            f.ThrottleUntil = f.Now.AddMinutes(10);
            f.Client.Gate.BlockedUntilUtc = null;
            f.Throttle.Clear();
            f.Throttle.Add(IntuneLookup.FindDevicesUrl);
            LookupResult p = IntuneLookup.Run(f.Client, c, "CONTOSO-PC01", f.Now);
            T.Eq("Configuration profile names will be read again at " + p.RetryAtUtc.Value.ToLocalTime().ToString("HH:mm") + ".", p.Summary(), "one skipped part is named alone");
        }

        static void WatchAndNames()
        {
            Fake f = new Fake();
            f.Throttle.Add(IntuneLookup.AppsUrl);
            f.ThrottleUntil = f.Now.AddMinutes(10);
            IntuneLookup.Run(f.Client, All(), "CONTOSO-PC01", f.Now);
            int before = f.Sent.Count;
            GraphWaitException ex = null;
            try { f.Client.Get(Other); } catch (GraphWaitException e) { ex = e; }
            T.Check(ex != null, "a watch read of another place sees the block of the names read");
            T.Eq(before, f.Sent.Count, "and does not call Graph while it is blocked");
            f.Now = f.Now.AddSeconds(121);
            f.Throttle.Clear();
            T.Check(f.Client.Get(Other) != null, "after the wait it reads again");
            // A 429 on a watch read blocks the names reads in turn.
            Fake w = new Fake();
            w.Throttle.Add(Other);
            w.ThrottleUntil = w.Now.AddMinutes(10);
            w.RetryHeader = "4";
            try { w.Client.Get(Other); } catch (GraphException) { }
            T.Eq(1, w.Slept.Count, "a short wait is waited by the watch read");
            T.Eq(4.0, w.Slept[0].TotalSeconds, "for as long as Graph said");
            w.RetryHeader = "200";
            ex = null;
            try { w.Client.Get(Other); } catch (GraphWaitException e) { ex = e; }
            T.Check(ex != null && ex.RetryAfter.Value.TotalSeconds == 200, "a long wait goes back to the caller with its time");
            int sent = w.Sent.Count;
            LookupResult r = IntuneLookup.Run(w.Client, All(), "CONTOSO-PC01", w.Now);
            T.Eq(sent, w.Sent.Count, "the names run sends nothing while the watch read's wait lasts");
            T.Check(r.Parts[LookupResult.PartScripts].Skipped && r.Parts[LookupResult.PartProfiles].Skipped, "every part is skipped");
            T.Eq(0, r.Problems.Count, "and there is no problem");
        }

        static void RetryOnlySkipped()
        {
            Fake f = new Fake();
            f.Throttle.Add(IntuneLookup.RemediationsUrl);
            f.ThrottleUntil = f.Now.AddMinutes(2);
            LookupResult first = IntuneLookup.Run(f.Client, All(), "CONTOSO-PC01", f.Now);
            T.Check(first.Parts[LookupResult.PartScripts].Read && first.Parts[LookupResult.PartApps].Read, "scripts and apps were read");
            NamesRetry plan = new NamesRetry();
            TimeSpan delay;
            LookupChoice next = plan.Next(first, f.Now, out delay);
            T.Check(next != null && !next.Scripts && !next.Apps && next.Remediations && next.Profiles, "the retry is the skipped parts only");
            T.Eq(120.0, delay.TotalSeconds, "after Retry-After");
            f.Now = f.Now.AddSeconds(121);
            f.Sent.Clear();
            LookupResult second = IntuneLookup.Run(f.Client, next, "CONTOSO-PC01", f.Now);
            T.Eq(0, f.Count(IntuneNames.ScriptsUrl) + f.Count(IntuneLookup.AppsUrl), "scripts and apps are not read again");
            T.Check(!second.AnySkipped && second.Problems.Count == 0, "the retry has nothing left");
            T.Eq("Clear the Teams cache", second.Names[Rem], "the remediation names came");
            T.Eq(1, second.Profiles.Count, "the profiles came");
            T.Eq("Read from Intune: 1 remediation name, 1 configuration profile for this device.", second.Summary(), "the line after a good retry has no old problem text");
            T.Check(plan.Next(second, f.Now, out delay) == null, "nothing more to plan");
        }

        static void RetryLimit()
        {
            Fake f = new Fake();
            f.Throttle.Add(IntuneLookup.AppsUrl);
            f.ThrottleUntil = DateTime.MaxValue;
            NamesRetry plan = new NamesRetry();
            TimeSpan d;
            LookupChoice c = new LookupChoice();
            c.Apps = true;
            for (int i = 0; i < 3; i++)
            {
                f.Client.Gate.BlockedUntilUtc = null;
                LookupResult r = IntuneLookup.Run(f.Client, c, null, f.Now);
                T.Check(plan.Next(r, f.Now, out d) != null, "retry " + (i + 1) + " is planned");
            }
            f.Client.Gate.BlockedUntilUtc = null;
            LookupResult last = IntuneLookup.Run(f.Client, c, null, f.Now);
            T.Check(plan.Next(last, f.Now, out d) == null, "a fourth retry in the hour is not planned");
            T.Check(plan.Next(last, f.Now.AddMinutes(61), out d) != null, "an hour later it is");
        }

        static void ServerBusy()
        {
            // A 429 without a Retry-After header waits the default 30 s.
            Fake f = new Fake();
            f.Throttle.Add(IntuneLookup.AppsUrl);
            f.ThrottleUntil = f.Now.AddMinutes(1);
            f.RetryHeader = null;
            LookupResult r = IntuneLookup.Run(f.Client, All(), null, f.Now);
            T.Check(r.Parts[LookupResult.PartApps].Skipped, "a throttled read without a header is skipped too");
            T.Eq(f.Now.AddSeconds(30), r.RetryAtUtc.Value, "with the default wait");
            LookupResult denied = IntuneLookup.Run(new DeniedGraph(), All(), null, f.Now);
            T.Eq(3, denied.Problems.Count, "a refusal stays a problem, one per part");
            T.Check(!denied.AnySkipped, "and is not read again");
            T.Check(denied.Summary().Contains("Script names were not read: access denied."), "with its own text");
        }

        sealed class DeniedGraph : IGraph
        {
            public Dictionary<string, object> Post(string url, string body) { throw new GraphException("POST is not expected here."); }
            public Dictionary<string, object> Get(string url) { throw new GraphException("Access denied.", 403); }
        }
    }
}
