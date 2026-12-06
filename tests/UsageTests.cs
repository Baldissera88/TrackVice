namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;

    // Anonymous usage data: off until turned on, only fixed names in a message, and nothing that names anyone.
    public static class UsageTests
    {
        const string TestKey = "6f1c2d3e-4a5b-4c6d-8e7f-0a1b2c3d4e5f";
        const string TestConnection = "InstrumentationKey=" + TestKey + ";IngestionEndpoint=https://northeurope-2.in.applicationinsights.azure.com/;LiveEndpoint=https://northeurope.livediagnostics.monitor.azure.com/";

        sealed class Rig
        {
            public MemorySettingStore Store = new MemorySettingStore();
            public MemoryRegistry Reg = new MemoryRegistry();
            public DateTime Now = new DateTime(2026, 12, 5, 9, 0, 0);
            public UsageData Data;
            public List<string> Posted = new List<string>();
            public List<string> Urls = new List<string>();
            public bool Accept = true;
            public UsageEnvironment Env = Good();

            public Rig(bool connection)
            {
                Data = Make(connection);
            }

            public UsageData Make(bool connection)
            {
                UsageData d = new UsageData(Store, Reg, connection ? ConnectionInfo.Parse(TestConnection) : null, delegate { return Now; });
                d.Post = delegate (string url, string body) { Urls.Add(url); Posted.Add(body); return Accept; };
                d.Env = delegate { return Env; };
                return d;
            }
        }

        static UsageEnvironment Good()
        {
            UsageEnvironment e = new UsageEnvironment();
            e.Version = "2.5.0"; e.WindowsBuild = "26100"; e.WindowsVersion = "24H2"; e.DotNetRelease = "533320"; e.Theme = "dark"; e.Language = "en-US"; e.InstallType = "msi";
            e.Customers = "2-5"; e.Destinations = "azure,share"; e.Ways = "intune,ts";
            return e;
        }

        public static void Run()
        {
            Connection();
            OffUntilOn();
            Counting();
            Days();
            Sending();
            Policy();
            NothingNamed();
            Facts();
            Crash();
            Texts();
        }

        static void Connection()
        {
            ConnectionInfo c = ConnectionInfo.Parse(TestConnection);
            T.Check(c != null && c.InstrumentationKey == TestKey, "a connection string gives its key");
            T.Eq("https://northeurope-2.in.applicationinsights.azure.com/v2/track", c.TrackUrl, "and the address messages go to");
            T.Eq(null, ConnectionInfo.Parse(""), "an empty string: no usage data in this build");
            T.Eq(null, ConnectionInfo.Parse(null), "no string: no usage data in this build");
            T.Eq(null, ConnectionInfo.Parse("InstrumentationKey=not-a-guid"), "a key that is no GUID is not used");
            T.Eq(null, ConnectionInfo.Parse("InstrumentationKey=" + TestKey + ";IngestionEndpoint=http://plain.example/"), "an address without HTTPS is not used");
            T.Eq(ConnectionInfo.DefaultEndpoint, ConnectionInfo.Parse("InstrumentationKey=" + TestKey).IngestionEndpoint, "no address given: the default one");
        }

        static void OffUntilOn()
        {
            Rig none = new Rig(false);
            T.Check(!none.Data.Available && !none.Data.IsOn && !none.Data.NeedsQuestion, "a build without a connection string has no usage data and never asks");
            none.Data.SetOn(true);
            T.Check(!none.Data.IsOn && none.Store.Get(UsageData.IdKey) == null, "and it cannot be turned on");

            Rig r = new Rig(true);
            T.Check(r.Data.Available && !r.Data.IsOn, "off until someone turns it on");
            T.Check(r.Data.NeedsQuestion, "nobody has decided: the question may be asked");
            r.Data.Count("starts");
            T.Check(r.Store.Get(UsageData.CountsKey) == null && r.Store.Get(UsageData.IdKey) == null, "while off nothing is counted and there is no install ID");
            T.Check(!r.Data.SendPending(r.Now) && r.Posted.Count == 0, "while off nothing is sent");

            r.Data.SetOn(false);
            T.Check(!r.Data.NeedsQuestion && !r.Data.IsOn, "No thanks: off, and the question does not come again");
            T.Check(!new Rig(true).Data.IsOn, "another PC starts off too");
            UsageData again = r.Make(true);
            T.Check(!again.NeedsQuestion, "the answer is remembered after a restart, and after an update: the settings are the same");

            r.Data.SetOn(true);
            string id = r.Store.Get(UsageData.IdKey);
            Guid g;
            T.Check(r.Data.IsOn && Guid.TryParse(id, out g), "turned on: on, with a random install ID");
            r.Data.Count("starts");
            r.Data.Flush();
            T.Check((r.Store.Get(UsageData.CountsKey) ?? "").Contains("starts=1"), "and it counts");
            r.Data.SetOn(false);
            foreach (string k in new string[] { UsageData.IdKey, UsageData.DayKey, UsageData.CountsKey, UsageData.PendingKey, UsageData.CrashKey })
                T.Check(r.Store.Get(k) == null, "turned off: " + k + " is deleted");
            r.Data.SetOn(true);
            T.Check(r.Store.Get(UsageData.IdKey) != id, "turned on again: a new install ID, not the old one");
        }

        static void Counting()
        {
            Rig r = new Rig(true);
            r.Data.SetOn(true);
            r.Data.Count("overview");
            r.Data.Count("overview");
            r.Data.Count("watch_agent");
            r.Data.Count("Contoso");
            r.Data.Count(null);
            r.Data.Count("overview;starts=99");
            T.Eq(2, r.Data.Counted("overview"), "a known name is counted");
            T.Eq(0, r.Data.Counted("Contoso"), "an unknown name is not: nothing but the fixed list can be counted");
            r.Data.Flush();
            T.Eq("overview=2;watch_agent=1", r.Store.Get(UsageData.CountsKey), "the day so far, as it is kept");
            T.Eq(0, UsageData.DecodeCounts("Contoso=4;overview=x;=3;wall=-2").Count, "kept text with unknown names or bad numbers is dropped");
            T.Eq(1, UsageData.DecodeCounts("wall=2;secret=1").Count, "and only the known part of mixed text is read");

            T.Eq("follow_this_pc", UsageNames.ModeCounter(Modes.Live), "following this PC is counted as that");
            T.Eq("watch_agent", UsageNames.ModeCounter(Modes.Agent), "a device with the agent");
            T.Eq("watch_intune", UsageNames.ModeCounter(Modes.Intune), "a device read from Intune");
            T.Eq("watch_sccm", UsageNames.ModeCounter(Modes.Sccm), "a task sequence read from SCCM");
            T.Eq("open_session", UsageNames.ModeCounter(Modes.File), "a saved session");
            T.Eq("demo", UsageNames.ModeCounter(Modes.Demo), "the demo");
            T.Eq(null, UsageNames.ModeCounter("something new"), "an unknown way is not counted");
            foreach (string m in new string[] { Modes.Live, Modes.Agent, Modes.Intune, Modes.Sccm, Modes.File, Modes.Folder, Modes.Demo })
                T.Check(UsageNames.IsCounter(UsageNames.ModeCounter(m)), "the counter for " + m + " is in the fixed list");
        }

        static void Days()
        {
            Rig r = new Rig(true);
            r.Data.SetOn(true);
            r.Data.Count("overview");
            r.Now = r.Now.AddDays(1);
            r.Data.Count("wall");
            T.Eq(1, r.Data.PendingDays().Count, "a day that has passed waits to be sent");
            T.Eq("2026-12-05", r.Data.PendingDays()[0], "under its date");
            T.Eq(1, r.Data.Counted("wall"), "and the new day starts from nothing");
            T.Eq(0, r.Data.Counted("overview"), "without yesterday's counts");
            r.Now = r.Now.AddDays(UsageData.KeepDays + 2);
            r.Data.Count("wall");
            T.Check(!r.Data.PendingDays().Contains("2026-12-05"), "a day older than " + UsageData.KeepDays + " days is dropped, not sent late");
        }

        static void Sending()
        {
            Rig r = new Rig(true);
            r.Data.SetOn(true);
            r.Data.Count("overview");
            r.Data.Count("open_logvice");
            T.Check(r.Data.SendPending(r.Now) && r.Posted.Count == 0, "today is not sent while it is today");
            r.Now = r.Now.AddDays(1);
            r.Accept = false;
            T.Check(!r.Data.SendPending(r.Now), "a send that fails says so");
            T.Eq(1, r.Data.PendingDays().Count, "and the day keeps waiting");
            r.Accept = true;
            T.Check(r.Data.SendPending(r.Now), "the next try sends it");
            T.Eq(0, r.Data.PendingDays().Count, "and then nothing waits");
            string body = r.Posted[r.Posted.Count - 1];
            T.Check(r.Urls[0].StartsWith("https://") && r.Urls[0].EndsWith("/v2/track"), "sent over HTTPS to the address of the build");
            T.Check(body.Contains("\"DailyUsage\"") && body.Contains("\"overview\":1") && body.Contains("\"open_logvice\":1"), "the message has the counts of the day");
            T.Check(body.Contains("\"day\":\"2026-12-05\""), "and says which day they are for");
            T.Check(body.Contains("\"ai.location.ip\":\"0.0.0.0\""), "it tells the service not to keep the address of the PC");
            T.Check(body.Contains("\"ai.cloud.roleInstance\":\"TrackVice\""), "the place of the computer name holds the word TrackVice");
            T.Check(body.Contains("\"customers\":\"2-5\"") && body.Contains("\"destinations\":\"azure,share\"") && body.Contains("\"ways\":\"intune,ts\""), "customers as a range, kinds of place and ways as fixed words");
            int before = r.Posted.Count;
            T.Check(r.Data.SendPending(r.Now) && r.Posted.Count == before, "nothing waits: nothing is sent again");

            string id;
            bool today;
            Rig p = new Rig(true);
            string preview = p.Data.Preview(p.Now, out id, out today);
            T.Check(id == UsageData.SampleId && today && preview.Contains(UsageData.SampleId), "What is sent, while off: an example with an empty ID");
            T.Eq(null, p.Store.Get(UsageData.IdKey), "and looking at it makes no ID");
        }

        static void Policy()
        {
            Rig r = new Rig(true);
            r.Data.SetOn(true);
            r.Data.Count("overview");
            r.Reg.Set(UsageData.PolicyKey, UsageData.PolicyValue, "REG_DWORD", "1");
            T.Check(r.Data.PolicyOff && !r.Data.IsOn && !r.Data.NeedsQuestion, "the policy turns it off, also when the user had turned it on, and nobody is asked");
            r.Data.Count("wall");
            T.Eq(0, r.Data.Counted("wall"), "nothing is counted under the policy");
            r.Now = r.Now.AddDays(1);
            T.Check(!r.Data.SendPending(r.Now) && r.Posted.Count == 0, "and nothing is sent");
            Rig n = new Rig(true);
            n.Reg.Set(UsageData.PolicyKey, UsageData.PolicyValue, "REG_DWORD", "1");
            n.Data.SetOn(true);
            T.Check(!n.Data.IsOn && n.Store.Get(UsageData.IdKey) == null, "it cannot be turned on under the policy");
            r.Reg.Set(UsageData.PolicyKey, UsageData.PolicyValue, "REG_DWORD", "0");
            T.Check(!r.Data.PolicyOff, "the value 0 is not the policy");
            T.Eq(@"HKLM\SOFTWARE\Policies\TrackVice", UsageData.PolicyKey, "the policy is under TrackVice's own key");
        }

        // Whatever the facts about this PC say, a message holds only letters, digits and a few signs in fixed places.
        static void NothingNamed()
        {
            Rig r = new Rig(true);
            r.Env = new UsageEnvironment();
            r.Env.Version = "2.5.0\"},\"x\":{\"y";
            r.Env.WindowsBuild = "26100 CONTOSO-PC";
            r.Env.WindowsVersion = "24H2";
            r.Env.Theme = "C:\\Users\\anna.hansen\\theme";
            r.Env.Language = "da-DK";
            r.Env.InstallType = "msi";
            r.Env.Customers = "Contoso A/S (12)";
            r.Env.Destinations = "https://contosostore.blob.core.windows.net/tv-contoso?sig=abc";
            r.Env.Ways = "\\\\NV-SCCM\\share$";
            r.Data.SetOn(true);
            r.Data.Count("overview");
            r.Now = r.Now.AddDays(1);
            r.Data.SendPending(r.Now);
            string body = r.Posted[0];
            foreach (string bad in new string[] { " ", "\\", "/tv-contoso", "://contoso", "?sig", "(12)", "\"x\":", "$" + "\"" })
                T.Check(!ValueHas(body, bad), "a message cannot carry: " + bad);
            T.Check(body.Contains("\"theme\":\"C__Users_anna.hansen_theme\""), "signs outside the allowed ones become _ so a path cannot be read back as a path");

            // Every name in a message is on the fixed lists.
            Rig g = new Rig(true);
            g.Data.SetOn(true);
            foreach (string c in UsageNames.Counters) g.Data.Count(c);
            g.Now = g.Now.AddDays(1);
            g.Data.SendPending(g.Now);
            string all = g.Posted[0];
            foreach (string c in UsageNames.Counters) T.Check(all.Contains("\"" + c + "\":1"), "every counter can be sent: " + c);
            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(all, "\"([A-Za-z_.]+)\":"))
            {
                string name = m.Groups[1].Value;
                bool known = UsageNames.IsCounter(name) || Array.IndexOf(UsageNames.Properties, name) >= 0 || Array.IndexOf(UsageNames.Tags, name) >= 0
                    || Array.IndexOf(new string[] { "name", "time", "iKey", "tags", "data", "baseType", "baseData", "ver", "properties", "measurements" }, name) >= 0;
                T.Check(known, "a name in the message that is on no list: " + name);
            }
            foreach (string never in new string[] { "computer", "device", "user", "tenant", "customerName", "serial", "account", "url", "path" })
                T.Check(Array.IndexOf(UsageNames.Properties, never) < 0 && !UsageNames.IsCounter(never), "there is no field for: " + never);
        }

        // True when the text is inside a value of the message, between the quotes after a colon. The fixed parts (the
        // envelope name, the address of the build) are not values that facts about the PC can reach.
        static bool ValueHas(string body, string text)
        {
            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(body, "\"(version|windowsBuild|windowsVersion|dotnetRelease|theme|uiLanguage|installType|customers|destinations|ways|ai\\.application\\.ver|ai\\.device\\.osVersion|ai\\.internal\\.sdkVersion)\":\"([^\"]*)\""))
                if (m.Groups[2].Value.Contains(text)) return true;
            return false;
        }

        static void Facts()
        {
            T.Eq("0", UsageNames.Range(0), "no customers");
            T.Eq("1", UsageNames.Range(1), "one customer");
            T.Eq("2-5", UsageNames.Range(2), "two is a range");
            T.Eq("2-5", UsageNames.Range(5), "five is the same range");
            T.Eq("6-20", UsageNames.Range(6), "six");
            T.Eq("6-20", UsageNames.Range(20), "twenty");
            T.Eq("21+", UsageNames.Range(21), "more than twenty has no upper number");
            T.Eq("21+", UsageNames.Range(5000), "and never the number itself");
            T.Eq("0", UsageNames.Range(-3), "a negative number is none");

            T.Eq("azure", UsageFacts.Destination("https://contosostore.blob.core.windows.net/tv-contoso?sv=1&sig=x"), "Azure storage is the word azure");
            T.Eq("share", UsageFacts.Destination(@"\\NV-SCCM\TrackViceStorage$"), "a file share is the word share");
            T.Eq("web", UsageFacts.Destination("https://trackvice.contoso.dk/up"), "an own web server is the word web");
            T.Eq("intune", UsageFacts.Destination(""), "no place: Intune only");
            T.Eq("intune", UsageFacts.Destination(null), "no place (null): Intune only");
            T.Eq("web", UsageFacts.Destination("https://evil.example/x.blob.core.windows.net"), "only the host name decides what is Azure");

            T.Eq("azure,share", UsageNames.Words(UsageNames.DestinationWords, new string[] { "share", "azure", "share", "Contoso" }), "kinds of place: fixed words, fixed order, each once, nothing else");
            T.Eq("", UsageNames.Words(UsageNames.DestinationWords, new string[] { "https://x", "contoso" }), "words that are not on the list are left out");
            T.Eq("", UsageNames.Words(UsageNames.WayWords, null), "nothing known: empty");
            T.Eq("intune,ts", UsageNames.Words(UsageNames.WayWords, new string[] { "ts", "intune" }), "ways in a fixed order");
        }

        static void Crash()
        {
            Exception ex;
            try { throw new InvalidOperationException(@"Could not read C:\Users\anna\secret.log for CONTOSO-PC"); }
            catch (Exception e) { ex = e; }
            string text = UsageData.CrashText(ex);
            T.Check(text.StartsWith("System.InvalidOperationException"), "a crash is its type");
            T.Check(!text.Contains("anna") && !text.Contains("CONTOSO") && !text.Contains("secret"), "never its message");
            T.Check(text.Contains("TrackVice.Tests.UsageTests.Crash"), "and the TrackVice functions it went through: " + text);
            T.Eq(null, UsageData.CrashText(null), "no exception, no text");

            Rig r = new Rig(true);
            r.Data.RecordCrash(ex);
            T.Eq(null, r.Store.Get(UsageData.CrashKey), "while off a crash is not kept");
            r.Data.SetOn(true);
            r.Data.RecordCrash(ex);
            T.Check(r.Data.SendPending(r.Now) && r.Posted.Count == 1 && r.Posted[0].Contains("\"Crash\"") && r.Posted[0].Contains("System.InvalidOperationException"), "turned on: the crash is sent at the next start");
            T.Check(!r.Posted[0].Contains("anna") && !r.Posted[0].Contains("secret"), "without the message");
            T.Eq(null, r.Store.Get(UsageData.CrashKey), "and then forgotten");
        }

        static void Texts()
        {
            T.Check(UsageText.What.Contains("Never the name of a customer, device, user, tenant or storage account"), "the text says what is never sent");
            T.Check(UsageText.What.Contains("the agent on a device sends nothing"), "and that the agent sends nothing");
            T.Check(UsageText.Question.Contains("turn it off at any time"), "the question says it can be turned off");
            T.Check(UsageText.SettingMore.Contains("off until you turn it on") && UsageText.SettingMore.Contains("DisableUsageData"), "Settings names the policy and that it starts off");
            SettingDef d = null;
            foreach (SettingDef x in SettingsCatalog.All) if (x.Id == "usagedata") d = x;
            T.Check(d != null && d.Page == SettingsCatalog.Data, "Send anonymous usage data is under Data and privacy");
            T.Check(d != null && d.Keys.Length == 0, "and Reset settings does not touch the answer: it is not a setting with a default");
        }
    }
}
