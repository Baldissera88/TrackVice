namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.Security.Cryptography;
    using System.Text;

    // 3.0.2, package C: Publish agent update names the right place for a refused or missing storage, and says a problem once.
    public static class V302PublishTests
    {
        static readonly DateTime Now = new DateTime(2026, 12, 16, 9, 0, 0, DateTimeKind.Utc);

        sealed class Mem : ISessionStore, IFindStore
        {
            public string FailFind;
            public string Title { get { return "mem"; } }
            public void Put(string name, byte[] data, Dictionary<string, string> meta) { }
            public List<StoreEntry> List(string prefix) { return new List<StoreEntry>(); }
            public byte[] Find(string name)
            {
                if (FailFind != null) throw new StoreException(FailFind);
                return null;
            }
            public byte[] Get(string name) { return Find(name); }
        }

        static string Link(string account, string perms)
        {
            return "https://" + account + ".blob.core.windows.net/trackvice-agent?sv=2022-11-02&sp=" + perms + "&se=2030-01-01T00%3A00%3A00Z&sig=made-up";
        }

        static UpdateLocation Place(bool hosted, string account)
        {
            UpdateLocation l = new UpdateLocation();
            l.Key = account; l.Account = account; l.Container = "trackvice-agent"; l.IsYourStorage = hosted; l.Confirmed = true;
            l.ReadLink = Link(account, "r"); l.WriteLink = Link(account, "cw");
            if (!hosted) l.Customers.Add("Contoso");
            return l;
        }

        public static void Run()
        {
            // TV_ALSO=1 tests/run.sh v302publish also runs the older group for the same code.
            if (Environment.GetEnvironmentVariable("TV_ALSO") == "1") UpdateLocationTests.Run();
            Advice();
            Once();
            Sentences();
        }

        static void Advice()
        {
            UpdateLocation c = Place(false, "stcontosotv01");
            string a = UpdateLocations.Advice("agent/latest.json could not be read (HTTP 403).", c);
            T.Check(a.Contains("stcontosotv01") && a.Contains("Contoso") && a.Contains("Get the new links"), "v302 publish: customer storage advice names the account, the customer and Get the new links");
            T.Check(!a.Contains("Hosted storage") && !a.Contains("New agent links"), "v302 publish: customer storage advice has no Hosted storage and no New agent links");
            T.Check(a.Contains("Networking"), "v302 publish: customer storage advice keeps the network hint");
            string n = UpdateLocations.Advice("agent/latest.json could not be read (HTTP 404).", c);
            T.Check(n.Contains("trackvice-agent") && n.Contains("stcontosotv01") && n.Contains("Set up a customer again for Contoso") && !n.Contains("Hosted"), "v302 publish: a missing container in customer storage says Set up a customer again");
            UpdateLocation h = Place(true, "hostedtv");
            string ha = UpdateLocations.Advice("x (HTTP 403)", h);
            T.Check(ha.Contains("Hosted") && ha.Contains("Make new agent links") && !ha.Contains("Get the new links"), "v302 publish: a Hosted place keeps Hosted advice with the current button name");
            T.Check(UpdateLocations.Advice("x (HTTP 404)", h).Contains("Set up Hosted storage again"), "v302 publish: Hosted 404 keeps its Hosted text");
            T.Eq("", UpdateLocations.Advice("other problem", c), "v302 publish: other problems get no advice");
            T.Eq("", UpdateLocations.Advice(null, c), "v302 publish: no problem, no advice");
        }

        static void Once()
        {
            using (RSACryptoServiceProvider key = UpdateKeys.Create())
            {
                UpdateLocation p = Place(false, "stcontosotv01");
                Mem m = new Mem();
                m.FailFind = "agent/latest.json could not be read (HTTP 403).";
                List<PublishLine> lines = UpdateLocations.PublishTo(new UpdateLocation[] { p }, Encoding.ASCII.GetBytes("MZ"), "3.0.2", key, Now, delegate (string w) { return m; });
                T.Eq(PublishOutcome.Skipped, lines[0].Outcome, "v302 publish: a refused read skips the place");
                string all = lines[0].Full + " " + UpdateLocations.Summary(lines, "3.0.2");
                T.Check(!all.Contains("403") && !all.Contains("Get the new links"), "v302 publish: the result does not repeat the problem");
                T.Check(lines[0].Full.StartsWith("Skipped stcontosotv01/trackvice-agent: see above."), "v302 publish: the result says see above");
                T.Check(p.Problem.Contains("Get the new links") && p.VersionText == "not read", "v302 publish: the problem is on the place only");
                T.Check(!p.Problem.Contains("..") && !p.Problem.Contains(". ."), "v302 publish: the problem has no double full stop");
                T.Check(!p.HasText.Contains("..") && p.HasText.EndsWith("portal"), "v302 publish: HasText leaves the stop to its caller");
            }
        }

        static void Sentences()
        {
            T.Eq("A. B.", Txt.Sentences("A.", "B"), "v302 sentences: one stop each");
            T.Eq("A. B.", Txt.Sentences("A..", "", null, " B. "), "v302 sentences: empty parts and double stops go");
            T.Eq("Reading...", Txt.Sentences("Reading..."), "v302 sentences: an ellipsis stays");
            T.Eq("", Txt.Sentences(), "v302 sentences: nothing is empty");
        }
    }
}
