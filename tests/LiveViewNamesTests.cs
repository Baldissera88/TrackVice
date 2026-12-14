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
            string sig = LiveViewSas.DeviceNames(DemoLiveWeb.Account, q, DemoLiveWeb.Key);
            // Azure's 2022-11-02 string-to-sign for this one blob, read only through the same policy and times.
            string sts = string.Join("\n", new string[] { "", "2026-12-10T08:30:00Z", "2026-12-11T08:45:00Z", "/blob/" + DemoLiveWeb.Account + "/trackvice-live/names.json", "live-dev-3", "", "https", "2022-11-02", "b", "", "", "", "attachment", "", "", "application/json" });
            T.Eq(Hmac(sts), sig, "the names signature is Azure's for names.json under the device link's policy and times");
            T.Check(!q.Contains(Uri.EscapeDataString(sig)), "it is not the summary's signature");
            T.Check(LiveViewLink.IsSig(sig), "a signature");
            string qc = LiveViewSas.Customer(DemoLiveWeb.Account, "live-cust-a-1", st, se, Now, DemoLiveWeb.Key);
            T.Check(LiveViewSas.DeviceNames(DemoLiveWeb.Account, qc, DemoLiveWeb.Key) == null, "a customer link needs none: it reads the container");
            T.Check(LiveViewSas.DeviceNames(DemoLiveWeb.Account, "sv=x", DemoLiveWeb.Key) == null, "not a link, no signature");
            T.Check(LiveViewContract.In(LiveViewContract.FragmentKeys, "n"), "n is a fragment key");
            T.Eq("names.json", LiveViewNames.Blob, "the blob, at the top of trackvice-live, outside d/ that the list reads");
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
            string without = LiveViewLink.Encode(f);
            T.Check(!Encoding.UTF8.GetString(LiveViewLink.FromBase64Url(without.Substring(5))).Contains("\"n\""), "no n without a signature: the link as before");
            f.NamesSig = LiveViewSas.DeviceNames(DemoLiveWeb.Account, f.Query, DemoLiveWeb.Key);
            string why;
            LiveViewFragment back = LiveViewLink.Decode(LiveViewLink.Encode(f), out why);
            T.Check(back != null && back.NamesSig == f.NamesSig, "n goes into the link and back " + why);
            T.Check(LiveViewLink.Encode(f).Length < LiveViewContract.MaxFragment, "the link stays short");
            LiveViewFragment c = new LiveViewFragment();
            c.Scope = "c"; c.Id = "M4PQ2Z"; c.View = "t";
            c.Query = LiveViewSas.Customer(DemoLiveWeb.Account, "live-cust-a-1", st, se.AddDays(6), Now, DemoLiveWeb.Key);
            c.NamesSig = f.NamesSig;
            T.Check(!Encoding.UTF8.GetString(LiveViewLink.FromBase64Url(LiveViewLink.Encode(c).Substring(5))).Contains("\"n\""), "a customer link never carries n");
            string json = "{\"s\":\"c\",\"i\":\"M4PQ2Z\",\"q\":" + LiveJson.Str(c.Query) + ",\"n\":" + LiveJson.Str(f.NamesSig) + "}";
            T.Check(LiveViewLink.Decode("tvl1." + LiveViewLink.ToBase64Url(Encoding.UTF8.GetBytes(json)), out why) == null && why == "n", "a customer link with n is refused");
            string bad = "{\"s\":\"d\",\"i\":\"K3F7QW\",\"b\":\"" + f.Blob + "\",\"q\":" + LiveJson.Str(f.Query) + ",\"n\":\"abc\"}";
            T.Check(LiveViewLink.Decode("tvl1." + LiveViewLink.ToBase64Url(Encoding.UTF8.GetBytes(bad)), out why) == null && why == "n", "an n that is not a signature is refused");
        }

        static void Service()
        {
            using (RSACryptoServiceProvider key = UpdateKeys.Create())
            {
                DemoLiveWeb w = new DemoLiveWeb();
                LiveViewPlace place = LiveViewPlace.Of(LiveViewDemo.Code(key), null);
                LiveViewConfig cfg = LiveViewConfig.New("Contoso");
                LiveViewLinks links = new LiveViewLinks();
                byte[] page = Encoding.UTF8.GetBytes("<!DOCTYPE html><html><head><meta name=\"tv-page\" content=\"2.9.1\"></head></html>");
                Arm arm = new Arm(w, delegate { return "t"; });

                // Without names from Intune nothing is written, and links are as before.
                LiveViewTurnOn on = LiveViewService.TurnOn(arm, w, Acct(null), place, cfg, key, links, page, "Contoso", Now, null);
                T.Check(!w.Has(LiveViewContract.LiveContainer, LiveViewNames.Blob), "no names: no names.json");
                T.Check(!on.Done.Exists(delegate (string s) { return s.Contains(LiveViewNames.Blob); }), "and turn on does not mention it");

                // Turn on again with names: written next to the summaries.
                LiveViewConfig cfg2 = cfg.Copy();
                LiveViewTurnOn on2 = LiveViewService.TurnOn(arm, w, Acct(Names()), place, cfg2, key, links, page, "Contoso", Now, null);
                T.Check(w.Has(LiveViewContract.LiveContainer, LiveViewNames.Blob), "turn on writes names.json in trackvice-live");
                T.Check(on2.Done.Exists(delegate (string s) { return s.Contains(LiveViewNames.Blob); }), "and says so");
                WebCall put = w.Calls.Find(delegate (WebCall c) { return c.Method == "PUT" && c.Url.EndsWith("/" + LiveViewContract.LiveContainer + "/" + LiveViewNames.Blob); });
                T.Check(put != null && put.ContentType == "application/json", "as JSON, with the account key");

                LiveShareTarget t = new LiveShareTarget();
                t.Sid = LiveViewFixtures.Sid; t.Device = "CONTOSO-LT0417"; t.LiveId = LiveViewFixtures.Did; t.AgentVersion = "2.9.1";
                w.Calls.Clear();
                LiveLink dl = LiveViewService.DeviceLink(w, Acct(Names()), cfg2, t, 24, "s", "", links, page, Now);
                string why;
                LiveViewFragment f = LiveViewLink.Decode(dl.Link, out why);
                T.Check(f != null && f.NamesSig != null, "a new device link has the names signature " + why);
                T.Eq(LiveViewSas.DeviceNames(DemoLiveWeb.Account, f.Query, DemoLiveWeb.Key), f.NamesSig, "for its own policy and times");
                T.Check(w.Calls.Exists(delegate (WebCall c) { return c.Method == "PUT" && c.Url.EndsWith("/" + LiveViewNames.Blob); }), "making a link writes the names again");
                LiveLink noPage = LiveViewService.DeviceLink(w, Acct(null), cfg2, t, 24, "s", "", links, null, Now);
                T.Check(LiveViewLink.Decode(noPage.Link, out why).NamesSig == null, "without the page of this TrackVice in place, no n: an older page would refuse the link");

                w.Calls.Clear();
                LiveLink cl = LiveViewService.CustomerLink(w, Acct(Names()), "b", 7, "", links, page, Now);
                T.Check(LiveViewLink.Decode(cl.Link, out why).NamesSig == null, "a customer link reads names.json with its own access");
                T.Check(w.Calls.Exists(delegate (WebCall c) { return c.Method == "PUT" && c.Url.EndsWith("/" + LiveViewNames.Blob); }), "a customer link writes the names too");

                // Renewed links: stop device links signs again; n stays only on a link that had it.
                List<LiveLink> re = LiveViewService.StopDeviceLinks(w, Acct(Names()), links, new string[] { dl.Id, noPage.Id }, Now);
                LiveViewFragment r1 = null, r2 = null;
                foreach (LiveLink l in re)
                {
                    if (l.Id == dl.Id) r1 = LiveViewLink.Decode(l.Link, out why);
                    if (l.Id == noPage.Id) r2 = LiveViewLink.Decode(l.Link, out why);
                }
                T.Check(r1 != null && r1.NamesSig != null && r1.NamesSig != f.NamesSig, "a renewed link gets a names signature for its new policy");
                T.Eq(LiveViewSas.DeviceNames(DemoLiveWeb.Account, r1.Query, DemoLiveWeb.Key), r1.NamesSig, "that matches its new query");
                T.Check(r2 != null && r2.NamesSig == null, "a link that had none gets none");

                // A failing write never stops a link.
                LiveViewAccount broken = Acct(Names());
                broken.BlobEndpoint = "";
                T.Check(!LiveViewNames.Write(w, broken, Now), "a write that fails says so and does not throw");
                T.Check(!LiveViewNames.Write(w, Acct(new Dictionary<string, string>()), Now), "no names, no write");
            }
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
