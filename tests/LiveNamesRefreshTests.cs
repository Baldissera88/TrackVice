namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Text;

    // The live view names file holds only items seen in the customer's agent uploads of the last 7 days, and is kept
    // fresh with TrackVice's own write link for that one blob, at most every few hours, without an Azure sign-in. Never
    // with the agents' upload link. Made-up IDs and names.
    public static class LiveNamesRefreshTests
    {
        const string Seen1 = "bd9d626e-1a2b-4c3d-8e4f-5a6b7c8d9e0f", Seen2 = "3d8b4e5f-6071-4c8d-8e9f-1a2b3c4d5e6f", Never = "1b6f2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c4d";
        static readonly DateTime Now = new DateTime(2026, 12, 14, 9, 0, 0, DateTimeKind.Utc);
        const string Upload = "https://contosotrackvice.blob.core.windows.net/trackvice-live?sv=2022-11-02&st=2026-12-01T08%3A00%3A00Z&se=2028-12-01T08%3A00%3A00Z&sr=c&si=live-up-2&spr=https&sig=Yrt7ovAx66W8BX6dFp61fERE5xf7cc%2FsQI4B%2B2MUwU4%3D";
        static readonly string Link = LiveViewSas.NamesWrite(DemoLiveWeb.Endpoint, DemoLiveWeb.Account, Now, DemoLiveWeb.Key);

        sealed class Web : IWeb
        {
            public readonly List<WebCall> Calls = new List<WebCall>();
            public int Status = 201;

            public WebReply Send(WebCall c)
            {
                Calls.Add(c);
                if (Status < 0) throw new IOException("offline");
                return new WebReply(Status, "");
            }
        }

        public static void Run()
        {
            OnlySeen();
            Store();
            Due();
            UploadLink();
            Writes();
            WindowRules();
        }

        static Dictionary<string, string> Names()
        {
            Dictionary<string, string> n = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            n[MdmWatch.ScriptKey(Seen1)] = "Contoso - Set time zone";
            n[RemediationKeys.Key(Seen2)] = "Clear the Teams cache";
            n[IntuneKeys.App(Never)] = "Contoso Secret Project";
            return n;
        }

        static void OnlySeen()
        {
            Dictionary<string, DateTime> seen = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
            seen[MdmWatch.ScriptKey(Seen1)] = Now.AddDays(-1);
            seen[RemediationKeys.Key(Seen2)] = Now.AddDays(-8);
            Dictionary<string, string> r = LiveViewNames.OnlySeen(Names(), seen, Now);
            T.Eq(1, r.Count, "only items seen in the last 7 days");
            T.Check(r.ContainsKey(MdmWatch.ScriptKey(Seen1)), "the script seen yesterday");
            T.Check(!r.ContainsKey(IntuneKeys.App(Never)), "an app no upload named is not in the file");
            T.Eq(0, LiveViewNames.OnlySeen(Names(), null, Now).Count, "nothing seen, nothing written");
            T.Check(LiveViewNames.Build(LiveViewNames.OnlySeen(Names(), new Dictionary<string, DateTime>(), Now), Now) == null, "and then no file");
        }

        static Session SessionWith(DateTime savedUtc, params string[] keys)
        {
            Session s = new Session();
            List<Obs> l = new List<Obs>();
            foreach (string k in keys)
            {
                Obs o = new Obs();
                o.TimeUtc = savedUtc;
                o.Source = "test";
                o.ItemKey = k;
                o.ItemName = k;
                o.ItemKind = Kinds.Script;
                o.Origin = Origins.Intune;
                o.PhaseKey = Phases.Scripts;
                o.State = State.Succeeded;
                l.Add(o);
            }
            new Tracker(s).ApplyAll(l);
            s.SavedUtc = savedUtc;
            return s;
        }

        static void Store()
        {
            string folder = Path.Combine(Path.GetTempPath(), "tv-seen-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                AgentSeenStore st = new AgentSeenStore(folder);
                Session s = SessionWith(Now.AddHours(-2), MdmWatch.ScriptKey(Seen1), "sccm:ABC00012", "script:not-a-guid");
                T.Check(st.Add("Contoso", s, Now), "a new upload notes its items");
                T.Check(!st.Add("Contoso", s, Now), "the same upload again changes nothing");
                T.Check(!st.Add("Contoso", SessionWith(Now.AddHours(-1.5), MdmWatch.ScriptKey(Seen1)), Now), "an upload half an hour later does not write the file again");
                T.Check(st.Add("Contoso", SessionWith(Now, MdmWatch.ScriptKey(Seen1)), Now), "one an hour or more later does");
                Dictionary<string, DateTime> got = st.Get("Contoso", Now);
                T.Eq(1, got.Count, "only item keys with an Intune ID");
                T.Eq(Now, got[MdmWatch.ScriptKey(Seen1)], "with the time of the newest upload");
                T.Check(!st.Add("Contoso", SessionWith(Now.AddDays(-9), RemediationKeys.Key(Seen2)), Now), "an upload older than 7 days is not noted");
                T.Check(!st.Add("Contoso", null, Now), "no session, nothing");
                T.Eq(0, st.Get("Fabrikam", Now).Count, "per customer");
                T.Eq(0, st.Get("Contoso", Now.AddDays(8)).Count, "after 7 days an item is no longer seen");
                AgentSeenStore again = new AgentSeenStore(folder);
                T.Eq(1, again.Get("Contoso", Now).Count, "kept on this PC");
                again.Forget("Contoso");
                T.Eq(0, new AgentSeenStore(folder).Get("Contoso", Now).Count, "Offboard forgets them");
                // Capped, newest first.
                AgentSeenStore big = new AgentSeenStore(folder);
                List<string> keys = new List<string>();
                for (int i = 0; i < AgentSeenStore.MaxKeys + 50; i++) keys.Add(MdmWatch.ScriptKey(Guid.NewGuid().ToString()));
                big.Add("Adatum", SessionWith(Now.AddHours(-3), keys.ToArray()), Now);
                T.Check(big.Get("Adatum", Now).Count <= AgentSeenStore.MaxKeys, "at most MaxKeys are kept");
            }
            finally { try { Directory.Delete(folder, true); } catch (Exception) { } }
        }

        static void Due()
        {
            T.Check(LiveViewNames.RefreshDue(DateTime.MinValue, "", "abc", Now), "never written: write");
            T.Check(!LiveViewNames.RefreshDue(DateTime.MinValue, "", "", Now), "no names: no write");
            T.Check(!LiveViewNames.RefreshDue(Now.AddHours(-1), "old", "new", Now), "changed names wait until 3 hours after the last write");
            T.Check(LiveViewNames.RefreshDue(Now.AddHours(-3), "old", "new", Now), "then they are written");
            T.Check(!LiveViewNames.RefreshDue(Now.AddHours(-5), "same", "same", Now), "the same names are not written again within a day");
            T.Check(LiveViewNames.RefreshDue(Now.AddDays(-1), "same", "same", Now), "but once a day, so the cleanup rule keeps the file");
            T.Check(LiveViewNames.RefreshDue(Now.AddDays(2), "same", "same", Now), "a time in the future does not block writes");
            T.Eq(LiveViewNames.Hash(Names()), LiveViewNames.Hash(new Dictionary<string, string>(Names())), "the hash does not depend on when");
            Dictionary<string, string> other = Names();
            other[MdmWatch.ScriptKey(Seen1)] = "Renamed";
            T.Check(LiveViewNames.Hash(other) != LiveViewNames.Hash(Names()), "a renamed item changes the hash");
        }

        static void UploadLink()
        {
            string u = LiveViewNames.WriteUrl(Link);
            T.Check(u != null && u.StartsWith(DemoLiveWeb.Endpoint.TrimEnd('/') + "/trackvice-web/live/names.json?sv="), "the write link is for live/names.json in trackvice-web: " + u);
            Dictionary<string, string> q = LiveViewLink.ParseQuery(u.Substring(u.IndexOf('?') + 1));
            T.Eq("w", q["sp"], "write only");
            T.Eq("b", q["sr"], "that one blob");
            T.Check(!q.ContainsKey("si"), "no policy");
            DateTime end;
            T.Check(LiveViewLink.TryTime(q["se"], out end) && end <= Now.AddDays(LiveViewSas.NamesWriteDays + 1) && end > Now.AddDays(LiveViewSas.NamesWriteDays - 1), "for 30 days");
            T.Eq(end, LiveViewNames.WriteEnds(Link), "its end");
            string sts = string.Join("\n", new string[] { "w", q["st"], q["se"], "/blob/" + DemoLiveWeb.Account + "/trackvice-web/live/names.json", "", "", "https", "2022-11-02", "b", "", "", "", "", "", "", "" });
            using (System.Security.Cryptography.HMACSHA256 h = new System.Security.Cryptography.HMACSHA256(Convert.FromBase64String(DemoLiveWeb.Key)))
                T.Eq(Convert.ToBase64String(h.ComputeHash(Encoding.UTF8.GetBytes(sts))), q["sig"], "Azure's signature for that blob, write only");
            T.Check(LiveViewNames.WriteUrl(Upload) == null, "never the agents' upload link");
            T.Check(LiveViewNames.WriteUrl(null) == null && LiveViewNames.WriteUrl("") == null, "no link");
            T.Check(LiveViewNames.WriteUrl(Link.Replace("https://", "http://")) == null, "only https");
            T.Check(LiveViewNames.WriteUrl(Link.Replace("/trackvice-web/live/names.json?", "/trackvice-web/live/index.html?")) == null, "only names.json, never the page");
            T.Check(LiveViewNames.WriteUrl(Link.Replace("/trackvice-web/", "/trackvice-live/")) == null, "only trackvice-web");
            T.Check(LiveViewNames.WriteUrl(Link.Replace("sp=w", "sp=rw")) == null, "only write");
            T.Check(LiveViewNames.WriteUrl(Link + "&si=live-dev-1") == null, "no policy link");
        }

        static void Writes()
        {
            Web w = new Web();
            Dictionary<string, string> names = Names();
            T.Check(LiveViewNames.WriteWithLink(w, Link, names, Now), "written with the kept write link");
            WebCall c = w.Calls[0];
            T.Eq("PUT", c.Method, "a PUT");
            T.Check(c.Url.StartsWith(DemoLiveWeb.Endpoint.TrimEnd('/') + "/trackvice-web/live/names.json?"), "to names.json in trackvice-web");
            T.Eq("BlockBlob", c.Headers["x-ms-blob-type"], "a block blob");
            T.Eq("application/json", c.Headers["x-ms-blob-content-type"], "as JSON");
            T.Check(!c.Headers.ContainsKey("Authorization"), "no sign-in: the link is the access");
            T.Check(Encoding.UTF8.GetString(c.Body).Contains(LiveViewNames.Schema), "the names file");
            w.Status = 403;
            T.Check(!LiveViewNames.WriteWithLink(w, Link, names, Now), "a refused write says so");
            w.Status = -1;
            T.Check(!LiveViewNames.WriteWithLink(w, Link, names, Now), "a network error does not throw");
            int before = w.Calls.Count;
            T.Check(!LiveViewNames.WriteWithLink(w, Upload, names, Now) && w.Calls.Count == before, "the upload link is never used");
            T.Check(!LiveViewNames.WriteWithLink(w, Link, names, Now.AddDays(31)) && w.Calls.Count == before, "an ended link is not used");
            T.Check(!LiveViewNames.WriteWithLink(w, Link, new Dictionary<string, string>(), Now) && w.Calls.Count == before, "no names, no write");
        }

        static void WindowRules()
        {
            string ui = LayoutTests.Src("src/Ui.AgentNames.cs");
            T.Check(ui.Contains("LiveViewNames.RefreshDue(") && ui.Contains("LiveViewNames.WriteWithLink(") && ui.Contains("LiveViewService.NamesSecret(c.Name)"), "the window writes with its own kept write link when due");
            T.Check(!ui.Contains("UploadSecret"), "never with the agents' upload link");
            T.Check(OffboardLocal.SecretNames("Contoso").Contains(LiveViewService.NamesSecret("Contoso")), "Offboard deletes the kept write link");
            T.Check(LayoutTests.Src("src/Ui.LiveViewCustomer.cs").Contains("x.NamesLink = null;"), "Turn off forgets it");
            T.Check(ui.Contains("!c.LiveOn") && ui.Contains("ThreadPool.QueueUserWorkItem"), "only with live view on, in the background");
            T.Check(!ui.Contains("LiveViewService.Open") && !ui.Contains("SignInAzure"), "never an Azure sign-in for it");
            T.Check(LayoutTests.Src("src/Ui.LiveViewShare.cs").Contains("LiveViewNames.OnlySeen("), "links and the page write only names of items seen in 7 days");
            T.Check(OffboardLocal.SettingNames("Contoso").Contains("LiveNames.Written|Contoso"), "Offboard forgets when it was written");
            T.Check(LayoutTests.Src("src/Ui.Offboard.cs").Contains("MainForm.AgentSeen.Forget(name)"), "and the items seen");
            T.Check(LayoutTests.Src("src/Agent.cs").Contains("Action<Session> seen = Seen;"), "Statistics and Compare note the items they read");
        }
    }
}
