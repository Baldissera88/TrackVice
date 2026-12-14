namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.Security.Cryptography;
    using System.Text;

    // names.json for the live view page (2.9.1): what TrackVice writes, where, when, and the device link's signature
    // for it. Made-up names and IDs.
    public static class LiveViewNamesTests
    {
        const string Script = "bd9d626e-1a2b-4c3d-8e4f-5a6b7c8d9e0f", Rem = "3d8b4e5f-6071-4c8d-8e9f-1a2b3c4d5e6f", App = "1b6f2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c4d";
        static readonly DateTime Now = new DateTime(2026, 12, 10, 9, 0, 0, DateTimeKind.Utc);

        public static void Run()
        {
            Builds();
            Caps();
            Signature();
            Fragment();
            Service();
            Readers();
            Deleted();
            PageVersions();
        }

        static Dictionary<string, string> Names()
        {
            Dictionary<string, string> n = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            n[MdmWatch.ScriptKey(Script)] = "Contoso - Set time zone";
            n[RemediationKeys.Key(Rem)] = "Clear the Teams cache";
            n[IntuneKeys.App(App)] = "Contoso <VPN> & \"Client\"";
            n["sccm:ABC00012"] = "Not an Intune item";
            n["script:not-a-guid"] = "No";
            n[MdmWatch.ScriptKey("c0ffee00-1111-4222-8333-444455556666")] = "Reads anna.hansen@contoso.com C:\\Users\\anna\\x.ps1";
            return n;
        }

        static Dictionary<string, object> Parse(byte[] b)
        {
            return (Dictionary<string, object>)ImeJson.Parse(new UTF8Encoding(false, true).GetString(b));
        }

        static void Builds()
        {
            byte[] b = LiveViewNames.Build(Names(), Now);
            T.Check(b != null, "names.json is built");
            Dictionary<string, object> d = Parse(b);
            T.Eq(LiveViewNames.Schema, (string)d["schema"], "its schema");
            T.Eq("2026-12-10T09:00:00Z", (string)d["written"], "when it was written");
            Dictionary<string, object> items = (Dictionary<string, object>)d["items"], labels = (Dictionary<string, object>)d["labels"];
            // The page knows items by the first 12 hex of SHA-256 of their key, as the summaries write them.
            T.Eq("Contoso - Set time zone", (string)items[LiveViewId.ItemId("script:" + Script)], "a script by the ID the summary gives it");
            T.Eq("Clear the Teams cache", (string)items[LiveViewId.ItemId("remediation:" + Rem)], "a remediation");
            T.Eq("Contoso <VPN> & \"Client\"", (string)items[LiveViewId.ItemId("intune:" + App)], "an app, its text as it is");
            T.Eq(4, items.Count, "only item keys with an Intune ID");
            T.Eq("Contoso - Set time zone", (string)labels["Platform script bd9d626e"], "the label a device gives a script");
            T.Eq("Clear the Teams cache", (string)labels["Remediation 3d8b4e5f"], "and a remediation");
            T.Eq(3, labels.Count, "apps have no label of their own");
            string text = Encoding.UTF8.GetString(b);
            T.Check(!text.Contains("<") && !text.Contains(">") && !text.Contains("&"), "markup characters are escaped in the file");
            T.Check(!text.Contains(Script) && !text.Contains(App) && !text.Contains(Rem), "no whole Intune ID in the file");
            T.Check(!text.Contains("anna.hansen@contoso.com") && !text.Contains("C:\\\\Users"), "mail addresses and paths in a name are taken out, as in the summaries");
            T.Check(Encoding.UTF8.GetString(LiveViewNames.Build(Names(), Now)) == text, "the same names give the same bytes");
            T.Check(LiveViewNames.Build(null, Now) == null && LiveViewNames.Build(new Dictionary<string, string> { { "sccm:x", "y" } }, Now) == null, "nothing to name: no file");
        }

        static void Caps()
        {
            Dictionary<string, string> many = new Dictionary<string, string>();
            for (int i = 0; i < 3000; i++) many[MdmWatch.ScriptKey(Guid.NewGuid().ToString())] = "Script " + i + " " + new string('x', 100);
            byte[] b = LiveViewNames.Build(many, Now);
            T.Check(b.Length <= LiveViewNames.MaxBytes, "names.json stays under its size: " + b.Length);
            Dictionary<string, object> d = Parse(b);
            int n = ((Dictionary<string, object>)d["items"]).Count + ((Dictionary<string, object>)d["labels"]).Count;
            T.Check(n <= LiveViewNames.MaxEntries && n > 100, "and its number of names: " + n);
            Dictionary<string, string> longName = new Dictionary<string, string>();
            longName[MdmWatch.ScriptKey(Script)] = new string('y', 1000);
            Dictionary<string, object> one = (Dictionary<string, object>)Parse(LiveViewNames.Build(longName, Now))["items"];
            foreach (object v in one.Values) T.Check(((string)v).Length <= LiveViewContract.CapName, "a name is capped as an item name");
        }

        static string Hmac(string sts)
        {
            using (HMACSHA256 h = new HMACSHA256(Convert.FromBase64String(DemoLiveWeb.Key)))
                return Convert.ToBase64String(h.ComputeHash(Encoding.UTF8.GetBytes(sts)));
        }

        static void Signature()
        {
            DateTime st = new DateTime(2026, 12, 10, 8, 30, 0, DateTimeKind.Utc), se = new DateTime(2026, 12, 11, 8, 45, 0, DateTimeKind.Utc);
            string q = LiveViewSas.Device(DemoLiveWeb.Account, LiveViewFixtures.Did, "live-dev-3", st, se, Now, DemoLiveWeb.Key);
            string sig = LiveViewSas.Names(DemoLiveWeb.Account, q, DemoLiveWeb.Key);
            // Azure's 2022-11-02 string-to-sign for this one blob in trackvice-web, read through the same policy and times.
            string sts = string.Join("\n", new string[] { "", "2026-12-10T08:30:00Z", "2026-12-11T08:45:00Z", "/blob/" + DemoLiveWeb.Account + "/trackvice-web/live/names.json", "live-dev-3", "", "https", "2022-11-02", "b", "", "", "", "attachment", "", "", "application/json" });
            T.Eq(Hmac(sts), sig, "the names signature is Azure's for trackvice-web/live/names.json under the device link's policy and times");
            T.Check(!q.Contains(Uri.EscapeDataString(sig)), "it is not the summary's signature");
            T.Check(LiveViewLink.IsSig(sig), "a signature");
            string qc = LiveViewSas.Customer(DemoLiveWeb.Account, "live-cust-a-1", st, se, Now, DemoLiveWeb.Key);
            string sc = LiveViewSas.Names(DemoLiveWeb.Account, qc, DemoLiveWeb.Key);
            string stsC = string.Join("\n", new string[] { "", "2026-12-10T08:30:00Z", "2026-12-11T08:45:00Z", "/blob/" + DemoLiveWeb.Account + "/trackvice-web/live/names.json", "live-cust-a-1", "", "https", "2022-11-02", "b", "", "", "", "attachment", "", "", "application/json" });
            T.Eq(Hmac(stsC), sc, "a customer link gets one too: that blob only (sr=b), not the container");
            T.Check(LiveViewSas.Names(DemoLiveWeb.Account, "sv=x", DemoLiveWeb.Key) == null, "not a link, no signature");
            T.Check(!LiveViewContract.In(LiveViewContract.FragmentKeys, "n"), "n is not a token key: pages before 2.9.1 refuse unknown keys");
            T.Eq("live/names.json", LiveViewNames.Blob, "the blob, next to the page in trackvice-web");
            T.Check(!LiveViewContract.UpPerms.Contains("r") && LiveViewContract.UpPerms.Length > 0, "the agents' upload link is for trackvice-live only");
        }

        static void Fragment()
        {
            DateTime st = new DateTime(2026, 12, 10, 8, 30, 0, DateTimeKind.Utc), se = new DateTime(2026, 12, 11, 8, 45, 0, DateTimeKind.Utc);
            LiveViewFragment f = new LiveViewFragment();
            f.Scope = "d";
            f.Id = "K3F7QW";
            f.Blob = LiveViewContract.BlobOf(LiveViewFixtures.Did);
            f.Query = LiveViewSas.Device(DemoLiveWeb.Account, LiveViewFixtures.Did, "live-dev-1", st, se, Now, DemoLiveWeb.Key);
            f.View = "s";
            string token = LiveViewLink.Encode(f);
            T.Eq(token, LiveViewLink.Fragment(f), "no n without a signature: the link as before");
            f.NamesSig = LiveViewSas.Names(DemoLiveWeb.Account, f.Query, DemoLiveWeb.Key);
            T.Eq(token, LiveViewLink.Encode(f), "the token is the same with a names signature, so a page before 2.9.1 takes it");
            string frag = LiveViewLink.Fragment(f);
            T.Eq(token + "&n=" + Uri.EscapeDataString(f.NamesSig), frag, "n is a viewer parameter after the token");
            string why;
            LiveViewFragment back = LiveViewLink.Decode("https://x.blob.core.windows.net/trackvice-web/live/index.html?sig=1#" + frag + "&theme=light", out why);
            T.Check(back != null && back.NamesSig == f.NamesSig, "n comes back from a link " + why);
            T.Check(LiveViewLink.Decode(token + "&n=abc", out why).NamesSig == null, "an n that is not a signature is left out, as the page does");
            T.Check(LiveViewLink.Decode(token, out why).NamesSig == null, "a link without n has none");
            string json = "{\"s\":\"d\",\"i\":\"K3F7QW\",\"b\":\"" + f.Blob + "\",\"q\":" + LiveJson.Str(f.Query) + ",\"n\":" + LiveJson.Str(f.NamesSig) + "}";
            T.Check(LiveViewLink.Decode("tvl1." + LiveViewLink.ToBase64Url(Encoding.UTF8.GetBytes(json)), out why) == null, "n inside the token is refused");
        }

        static void Service()
        {
            using (RSACryptoServiceProvider key = UpdateKeys.Create())
            {
                DemoLiveWeb w = new DemoLiveWeb();
                LiveViewPlace place = LiveViewPlace.Of(LiveViewDemo.Code(key), null);
                LiveViewConfig cfg = LiveViewConfig.New("Contoso");
                LiveViewLinks links = new LiveViewLinks();
                byte[] page = Page("2.9.1");
                Arm arm = new Arm(w, delegate { return "t"; });

                // Without names from Intune nothing is written.
                LiveViewTurnOn on = LiveViewService.TurnOn(arm, w, Acct(null), place, cfg, key, links, page, "Contoso", Now, null);
                T.Check(!w.Has(LiveViewContract.WebContainer, LiveViewNames.Blob), "no names: no names.json");
                T.Check(!on.Done.Exists(delegate (string s) { return s.Contains(LiveViewNames.Blob); }), "and turn on does not mention it");
                List<string> web = w.Policies(LiveViewContract.WebContainer);
                T.Check(web.Contains(on.Policies.Dev) && web.Contains(on.Policies.CustA) && web.Contains(on.Policies.CustB), "turn on mirrors the readers on trackvice-web");
                T.Check(!web.Contains(on.Policies.Up), "never the upload policy");

                // Turn on again with names: written in trackvice-web, not where agents write.
                LiveViewConfig cfg2 = cfg.Copy();
                string kept = null;
                LiveViewAccount withNames = Acct(Names());
                withNames.KeepNamesLink = delegate (string l) { kept = l; };
                LiveViewTurnOn on2 = LiveViewService.TurnOn(arm, w, withNames, place, cfg2, key, links, page, "Contoso", Now, null);
                T.Check(w.Has(LiveViewContract.WebContainer, LiveViewNames.Blob), "turn on writes live/names.json in trackvice-web");
                T.Check(!w.Has(LiveViewContract.LiveContainer, "names.json"), "nothing in trackvice-live, which the agents' upload link can write");
                T.Check(on2.Done.Exists(delegate (string s) { return s.Contains(LiveViewNames.Blob); }), "and says so");
                WebCall put = w.Calls.Find(delegate (WebCall c) { return c.Method == "PUT" && c.Url.EndsWith("/" + LiveViewContract.WebContainer + "/" + LiveViewNames.Blob); });
                T.Check(put != null && put.ContentType == "application/json" && put.Headers.ContainsKey("Authorization"), "as JSON, with the account key");
                T.Check(LiveViewNames.WriteUrl(kept) != null, "the window gets its own write link for the refresh");

                LiveShareTarget t = new LiveShareTarget();
                t.Sid = LiveViewFixtures.Sid; t.Device = "CONTOSO-LT0417"; t.LiveId = LiveViewFixtures.Did; t.AgentVersion = "2.9.1";
                w.Calls.Clear();
                LiveLink dl = LiveViewService.DeviceLink(w, Acct(Names()), cfg2, t, 24, "s", "", links, page, Now);
                string why;
                LiveViewFragment f = LiveViewLink.Decode(dl.Link, out why);
                T.Check(f != null && f.NamesSig != null, "a new device link has the names signature " + why);
                T.Eq(LiveViewSas.Names(DemoLiveWeb.Account, f.Query, DemoLiveWeb.Key), f.NamesSig, "for its own policy and times");
                T.Check(dl.Link.Contains("#" + LiveViewLink.Encode(f) + "&n="), "as a parameter after the token");
                T.Check(w.Calls.Exists(delegate (WebCall c) { return c.Method == "PUT" && c.Url.EndsWith("/" + LiveViewNames.Blob); }), "making a link writes the names again");

                w.Calls.Clear();
                LiveLink cl = LiveViewService.CustomerLink(w, Acct(Names()), "b", 7, "", links, page, Now);
                LiveViewFragment cf = LiveViewLink.Decode(cl.Link, out why);
                T.Check(cf != null && cf.NamesSig == LiveViewSas.Names(DemoLiveWeb.Account, cf.Query, DemoLiveWeb.Key), "a customer link has its own names signature");
                T.Check(w.Calls.Exists(delegate (WebCall c) { return c.Method == "PUT" && c.Url.EndsWith("/" + LiveViewNames.Blob); }), "a customer link writes the names too");

                // Renewed links: stop device links signs again, n with the new policy.
                List<LiveLink> re = LiveViewService.StopDeviceLinks(w, Acct(Names()), links, new string[] { dl.Id }, Now);
                LiveViewFragment r1 = LiveViewLink.Decode(re[0].Link, out why);
                T.Check(r1 != null && r1.NamesSig != null && r1.NamesSig != f.NamesSig, "a renewed link gets a names signature for its new policy");
                T.Eq(LiveViewSas.Names(DemoLiveWeb.Account, r1.Query, DemoLiveWeb.Key), r1.NamesSig, "that matches its new query");

                // A failing write never stops a link.
                LiveViewAccount broken = Acct(Names());
                broken.BlobEndpoint = "";
                T.Check(!LiveViewNames.Write(w, broken, Now), "a write that fails says so and does not throw");
                T.Check(!LiveViewNames.Write(w, Acct(new Dictionary<string, string>()), Now), "no names, no write");
            }
        }

        // The readers on trackvice-web follow the live policies: a stopped link cannot read names.json either.
        static void Readers()
        {
            using (RSACryptoServiceProvider key = UpdateKeys.Create())
            {
                DemoLiveWeb w = new DemoLiveWeb();
                LiveViewLinks links = new LiveViewLinks();
                Arm arm = new Arm(w, delegate { return "t"; });
                LiveViewTurnOn on = LiveViewService.TurnOn(arm, w, Acct(Names()), LiveViewPlace.Of(LiveViewDemo.Code(key), null), LiveViewConfig.New("Contoso"), key, links, Page("2.9.1"), "Contoso", Now, null);
                string dev = on.Policies.Dev, a = on.Policies.CustA;
                LiveViewService.StopDeviceLinks(w, Acct(Names()), links, new string[0], Now);
                List<string> web = w.Policies(LiveViewContract.WebContainer);
                LiveViewPolicies now = LiveViewAccess.Policies(w, Acct(null).Own(), Now);
                T.Check(!web.Contains(dev) && web.Contains(now.Dev), "Stop device links replaces the reader on trackvice-web too");
                T.Check(web.Contains(a), "the customer readers stay");
                LiveViewService.StopSlot(w, Acct(null), "a", links, Now);
                T.Check(!w.Policies(LiveViewContract.WebContainer).Contains(a), "stopping a customer slot stops its reader");
                LiveViewPolicies all = LiveViewService.StopAll(w, Acct(null), links, Now);
                web = w.Policies(LiveViewContract.WebContainer);
                T.Check(web.Contains(all.Dev) && web.Contains(all.CustA) && web.Contains(all.CustB) && !web.Contains(now.Dev), "Stop all: only the new readers");
                T.Check(web.Exists(delegate (string n) { return LiveViewAccess.Page.Generation(n) > 0; }), "the page policy stays");
                T.Eq(0, LiveViewAccess.Policies(w, Acct(null).Own(), Now).WebForeign.Count, "readers are TrackVice's, not foreign");
                foreach (string n in web) if (LiveViewAccess.IsLive(n)) T.Check(LiveViewAccess.HasReader(w, Acct(null).Own(), n, Now), "read only: " + n);

                // An account turned on before 2.9.1: the readers are made with the first link.
                LiveViewAccess.SyncReaders(w, Acct(null).Own(), Now, new LiveViewPolicies());
                T.Check(!w.Policies(LiveViewContract.WebContainer).Exists(LiveViewAccess.IsLive), "no readers left");
                LiveShareTarget t = new LiveShareTarget();
                t.Sid = LiveViewFixtures.Sid; t.Device = "CONTOSO-LT0417"; t.LiveId = LiveViewFixtures.Did; t.AgentVersion = "2.9.1";
                LiveLink dl = LiveViewService.DeviceLink(w, Acct(Names()), LiveViewConfig.New("Contoso"), t, 24, "s", "", links, Page("2.9.1"), Now);
                string why;
                T.Check(LiveViewLink.Decode(dl.Link, out why).NamesSig != null && w.Policies(LiveViewContract.WebContainer).Contains(all.Dev), "the first link makes the reader and has n");

                // No room on trackvice-web (Azure allows 5): the link is made without n, stale readers still go.
                List<AccessPolicy> full = new List<AccessPolicy>();
                foreach (AccessPolicy x in ContainerAcl.Get(w, Acct(null).Own(), LiveViewContract.WebContainer, Now)) if (LiveViewAccess.Page.Generation(x.Id) > 0) full.Add(x);
                for (int i = 0; i < 3; i++) { AccessPolicy p = new AccessPolicy(); p.Id = "other-" + i; p.Permission = "r"; full.Add(p); }
                AccessPolicy stale = new AccessPolicy(); stale.Id = "live-dev-1"; stale.Permission = "r"; full.Add(stale);
                ContainerAcl.Set(w, Acct(null).Own(), LiveViewContract.WebContainer, full, Now);
                T.Check(!LiveViewAccess.SyncReaders(w, Acct(null).Own(), Now, all), "no room: says so");
                T.Check(!w.Policies(LiveViewContract.WebContainer).Contains("live-dev-1"), "a stale reader goes even then");
                LiveLink no = LiveViewService.DeviceLink(w, Acct(Names()), LiveViewConfig.New("Contoso"), t, 24, "s", "", links, null, Now);
                T.Check(no != null && LiveViewLink.Decode(no.Link, out why).NamesSig == null, "and the link works without n");
            }
        }

        // Turn off and Stop all delete names.json.
        static void Deleted()
        {
            using (RSACryptoServiceProvider key = UpdateKeys.Create())
            {
                DemoLiveWeb w = new DemoLiveWeb();
                LiveViewLinks links = new LiveViewLinks();
                Arm arm = new Arm(w, delegate { return "t"; });
                LiveViewConfig cfg = LiveViewConfig.New("Contoso");
                LiveViewService.TurnOn(arm, w, Acct(Names()), LiveViewPlace.Of(LiveViewDemo.Code(key), null), cfg, key, links, Page("2.9.1"), "Contoso", Now, null);
                T.Check(w.Has(LiveViewContract.WebContainer, LiveViewNames.Blob), "there after turn on");
                LiveViewService.StopAll(w, Acct(null), links, Now);
                T.Check(!w.Has(LiveViewContract.WebContainer, LiveViewNames.Blob), "Stop all deletes names.json");
                LiveViewNames.Write(w, Acct(Names()), Now);
                List<string> lines = LiveViewService.TurnOff(w, Acct(null), cfg, key, Now);
                T.Check(!w.Has(LiveViewContract.WebContainer, LiveViewNames.Blob), "Turn off deletes names.json");
                T.Check(lines.Exists(delegate (string s) { return s.Contains(LiveViewNames.Blob); }), "and says so");
                T.Check(!w.Policies(LiveViewContract.WebContainer).Exists(LiveViewAccess.IsLive), "and no reader is left on trackvice-web");
                T.Check(!LiveViewNames.Delete(w, Acct(null).Own(), Now), "deleting a file that is not there is fine");
                T.Check(LayoutTests.Src("src/OffboardStorage.cs").Contains("LiveOff("), "Offboard turns live view off, so the same happens there");
            }
        }

        // A page is never replaced by an older one; an older one is replaced.
        static void PageVersions()
        {
            T.Eq(1, LiveViewPage.CompareVersions("2.10.0", "2.9.1"), "numbers, not text");
            T.Eq(0, LiveViewPage.CompareVersions("2.9.1", "2.9.1.0"), "the same");
            T.Eq(-1, LiveViewPage.CompareVersions("2.9.0", "2.9.1"), "older");
            T.Eq(-1, LiveViewPage.CompareVersions("x", "2.9.1"), "not a version sorts first");
            DemoLiveWeb w = new DemoLiveWeb();
            OwnStorage own = Acct(null).Own();
            LiveViewPage.CreateContainer(w, own, LiveViewContract.WebContainer, Now);
            T.Check(LiveViewService.EnsurePage(w, own, Page("2.9.0"), Now), "an empty place gets the page");
            T.Check(LiveViewService.EnsurePage(w, own, Page("2.9.1"), Now), "an older page is replaced");
            T.Eq("2.9.1", LiveViewPage.Check(w, own, Now).Version, "by this one");
            T.Check(!LiveViewService.EnsurePage(w, own, Page("2.9.0"), Now), "a newer page is not replaced by an older TrackVice");
            T.Check(!LiveViewPage.Publish(w, own, Page("2.9.0"), Now), "not even by Publish");
            T.Eq("2.9.1", LiveViewPage.Check(w, own, Now).Version, "it stays");
            T.Check(LiveViewService.EnsurePage(w, own, Page("2.9.1", "changed"), Now), "the same version with other bytes is published, as before");
        }

        static byte[] Page(string version)
        {
            return Page(version, "");
        }

        static byte[] Page(string version, string extra)
        {
            return Encoding.UTF8.GetBytes("<!DOCTYPE html><html><head><meta name=\"tv-page\" content=\"" + version + "\"></head>" + extra + "</html>");
        }

        static LiveViewAccount Acct(Dictionary<string, string> names)
        {
            LiveViewAccount a = new LiveViewAccount();
            a.Name = DemoLiveWeb.Account;
            a.BlobEndpoint = DemoLiveWeb.Endpoint;
            a.Key = DemoLiveWeb.Key;
            a.Id = DemoLiveWeb.AccountId;
            a.Names = names;
            return a;
        }
    }
}
