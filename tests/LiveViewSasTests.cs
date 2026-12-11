namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Text;

    // SAS, links, device IDs and the contract file of the page.
    public static class LiveViewSasTests
    {
        const string Key = "VHJhY2tWaWNlIExpdmUgdGVzdCBrZXkgLSBub3QgYSByZWFsIGtleSEh";
        const string Acct = "contosotrackvice";
        static readonly DateTime Now = new DateTime(2026, 12, 10, 8, 45, 0, DateTimeKind.Utc);

        public static void Run()
        {
            Sas();
            Fragments();
            Corpus();
            Ids();
            Contract();
        }

        static void Sas()
        {
            string sts = LiveViewSas.StringToSign("", "2026-12-10T08:30:00Z", "2026-12-11T08:45:00Z", "/blob/contosotrackvice/trackvice-live/d/3f2a9c0d1e4b5a6978f0e1d2c3b4a596.json", "live-dev-1", "https", "2022-11-02", "b");
            T.Eq(16, sts.Split('\n').Length, "sas: 16 fields");
            T.Eq("\n2026-12-10T08:30:00Z\n2026-12-11T08:45:00Z\n/blob/contosotrackvice/trackvice-live/d/3f2a9c0d1e4b5a6978f0e1d2c3b4a596.json\nlive-dev-1\n\nhttps\n2022-11-02\nb\n\n\n\n\n\n\n", sts, "sas: string to sign");
            T.Check(!sts.EndsWith("\n\n\n\n\n\n\n\n"), "sas: no trailing newline");
            T.Eq("Yrt7ovAx66W8BX6dFp61fERE5xf7cc/sQI4B+2MUwU4=", SasLinks.Sign(sts, Key), "sas: device vector");
            T.Eq("nlbTiZz2nhmYSkNWNmdcAhrv9aBxN9DZZ3i4M/eSUzE=", SasLinks.Sign(LiveViewSas.StringToSign("", "2026-12-10T08:30:00Z", "2026-12-17T08:45:00Z", "/blob/contosotrackvice/trackvice-live", "live-cust-a-1", "https", "2022-11-02", "c"), Key), "sas: customer vector");

            DateTime st = new DateTime(2026, 12, 10, 8, 30, 0, DateTimeKind.Utc);
            string q = LiveViewSas.Device(Acct, "3f2a9c0d1e4b5a6978f0e1d2c3b4a596", "live-dev-1", st, new DateTime(2026, 12, 11, 8, 45, 0, DateTimeKind.Utc), Now, Key);
            string rsts = LiveViewSas.StringToSign("", "2026-12-10T08:30:00Z", "2026-12-11T08:45:00Z", "/blob/contosotrackvice/trackvice-live/d/3f2a9c0d1e4b5a6978f0e1d2c3b4a596.json", "live-dev-1", "https", "2022-11-02", "b", "attachment", "application/json");
            string[] f16 = rsts.Split('\n');
            T.Check(f16.Length == 16 && f16[12] == "attachment" && f16[15] == "application/json", "sas: rscd is field 13 and rsct field 16 of the string to sign");
            T.Eq("sv=2022-11-02&st=2026-12-10T08%3A30%3A00Z&se=2026-12-11T08%3A45%3A00Z&sr=b&si=live-dev-1&spr=https&rscd=attachment&rsct=application%2Fjson&sig=" + Uri.EscapeDataString(SasLinks.Sign(rsts, Key)), q, "sas: device query in order, escaped, with rscd and rsct");
            Dictionary<string, string> d = LiveViewLink.ParseQuery(q);
            T.Check(!d.ContainsKey("sp") && !d.ContainsKey("sip"), "sas: no sp, no sip");
            T.Check(d["sig"] != "Yrt7ovAx66W8BX6dFp61fERE5xf7cc/sQI4B+2MUwU4=", "sas: rscd and rsct are signed");
            string cq = LiveViewSas.Customer(Acct, "live-cust-a-1", st, new DateTime(2026, 12, 17, 8, 45, 0, DateTimeKind.Utc), Now, Key);
            T.Eq(SasLinks.Sign(LiveViewSas.StringToSign("", "2026-12-10T08:30:00Z", "2026-12-17T08:45:00Z", "/blob/contosotrackvice/trackvice-live", "live-cust-a-1", "https", "2022-11-02", "c", "attachment", "application/json"), Key), LiveViewLink.ParseQuery(cq)["sig"], "sas: customer query signature with rscd and rsct");
            T.Eq("application/json", LiveViewLink.ParseQuery(cq)["rsct"], "sas: the customer link carries rsct");
            T.Eq("c", LiveViewLink.ParseQuery(cq)["sr"], "sas: customer is a container SAS");
            T.Eq(Now.AddMinutes(-15), LiveViewSas.Start(Now), "sas: st is now - 15 min");
            T.Eq(Now.AddMinutes(-15), LiveViewSas.Start(Now.AddMilliseconds(700)), "sas: whole seconds");
            T.Check(Throws(delegate { LiveViewSas.Device(Acct, "3f2a9c0d1e4b5a6978f0e1d2c3b4a596", "live-dev-1", st, Now.AddDays(8), Now, Key); }), "sas: a device link of 8 days is refused");
            T.Check(!Throws(delegate { LiveViewSas.Device(Acct, "3f2a9c0d1e4b5a6978f0e1d2c3b4a596", "live-dev-1", st, Now.AddDays(7), Now, Key); }), "sas: 7 days is fine");
            T.Check(Throws(delegate { LiveViewSas.Customer(Acct, "live-cust-a-1", st, Now.AddDays(31), Now, Key); }), "sas: a customer link of 31 days is refused");
            T.Check(Throws(delegate { LiveViewSas.Device(Acct, "3f2a9c0d1e4b5a6978f0e1d2c3b4a596", "live-dev-1", st, Now.AddMinutes(-1), Now, Key); }), "sas: an end in the past is refused");
            T.Check(Throws(delegate { LiveViewSas.Device(Acct, "../trackvice/sessions/x", "live-dev-1", st, Now.AddDays(1), Now, Key); }), "sas: a did that is not one is refused");
            T.Check(Throws(delegate { LiveViewSas.Device(Acct, "3f2a9c0d1e4b5a6978f0e1d2c3b4a596", "live-cust-a-1", st, Now.AddDays(1), Now, Key); }), "sas: a device link needs a live-dev policy");
            T.Check(Throws(delegate { LiveViewSas.Customer(Acct, "live-dev-1", st, Now.AddDays(1), Now, Key); }), "sas: a customer link needs a live-cust policy");
            string page = LiveViewSas.PageUrl("https://contosotrackvice.blob.core.windows.net/", Acct, "page-1", Key);
            T.Check(page.StartsWith("https://contosotrackvice.blob.core.windows.net/trackvice-web/live/index.html?sv=2022-11-02&si=page-1&sr=b&spr=https&sig="), "sas: page url: " + page);
            Dictionary<string, string> pq = LiveViewLink.ParseQuery(page.Substring(page.IndexOf('?') + 1));
            T.Check(!pq.ContainsKey("st") && !pq.ContainsKey("se"), "sas: the page link has no st and no se: its policy has the end");
            T.Eq(SasLinks.Sign(LiveViewSas.StringToSign("", "", "", "/blob/contosotrackvice/trackvice-web/live/index.html", "page-1", "https", "2022-11-02", "b"), Key), pq["sig"], "sas: page signature");
            string up = LiveViewSas.Upload("https://contosotrackvice.blob.core.windows.net/", Acct, "live-up-1", st, Now.AddYears(2), Now, Key);
            T.Check(up.StartsWith("https://contosotrackvice.blob.core.windows.net/trackvice-live?sv=2022-11-02&st="), "sas: upload link");
            T.Eq(null, LiveViewSettings.CheckUpload(up, "https://contosotrackvice.blob.core.windows.net/trackvice-agent?si=agent-read-2&sig=x", "https://contosotrackvice.blob.core.windows.net/trackvice?si=upload-2&sig=x", Now), "sas: the upload link passes the agent's checks");
            // A blob name with characters that need escaping: canonical unescaped, URL escaped.
            T.Eq("https://a.blob.core.windows.net/trackvice-live/d/" + LiveViewFixtures.Did + ".json?sv=1&sig=x", LiveViewUploader.BlobUrl("https://a.blob.core.windows.net/trackvice-live?sv=1&sig=x", LiveViewFixtures.Did), "sas: the blob address");
            T.Check(Throws(delegate { LiveViewUploader.BlobUrl("https://a.blob.core.windows.net/trackvice-live?sv=1", "x/../y"); }), "sas: the uploader refuses a name that is not a did");
        }

        static bool Throws(Action a)
        {
            try { a(); return false; }
            catch (Exception) { return true; }
        }

        static LiveViewFragment Golden()
        {
            LiveViewFragment f = new LiveViewFragment();
            f.Scope = "d";
            f.Id = "K3F7QW";
            f.Blob = "d/3f2a9c0d1e4b5a6978f0e1d2c3b4a596.json";
            f.Query = "sv=2022-11-02&st=2026-12-10T08%3A30%3A00Z&se=2026-12-11T08%3A45%3A00Z&sr=b&si=live-dev-1&spr=https&rscd=attachment&rsct=application%2Fjson&sig=DPsqSGQZgrqUpvGUQYUGnIZwYZLR0ST0eSgds22PqI4%3D";
            f.View = "s";
            return f;
        }

        static void Fragments()
        {
            string why0;
            string g = LiveViewLink.Encode(Golden());
            T.Eq(368, g.Length, "fragment: the golden with rscd and rsct is 368 characters (the page's 2.8 form)");
            T.Check(g.StartsWith("tvl1.eyJzIjoiZCIs"), "fragment: prefix and start");
            T.Check(g.IndexOf('=') < 0 && g.IndexOf('+') < 0 && g.IndexOf('/') < 0, "fragment: base64url without padding");
            Dictionary<string, object> vec = LiveViewSchema.Load("vectors.json");
            if (vec != null)
            {
                Dictionary<string, object> gf = (Dictionary<string, object>)vec["goldenFragment"];
                if (((string)gf["json"]).Contains("rsct"))
                {
                    string json = Encoding.UTF8.GetString(LiveViewLink.FromBase64Url(g.Substring(5)));
                    T.Eq((string)gf["json"], json, "fragment: the JSON of the contract's golden");
                    T.Eq((long)gf["length"], (long)g.Length, "fragment: the contract's length");
                }
                else Console.WriteLine("  live: vectors.json has no rsct/rscd in its golden yet; compared after the contract update");
            }
            LiveViewFragment noRs = Golden();
            noRs.Query = noRs.Query.Replace("&rscd=attachment&rsct=application%2Fjson", "");
            T.Check(LiveViewLink.Decode(LiveViewLink.Encode(noRs), out why0) == null && why0.StartsWith("q"), "fragment: a read link without rscd and rsct is refused");
            noRs.Query = Golden().Query.Replace("&rscd=attachment", "");
            T.Check(LiveViewLink.Decode(LiveViewLink.Encode(noRs), out why0) == null, "fragment: rsct without rscd is refused");
            noRs.Query = Golden().Query.Replace("rscd=attachment", "rscd=inline");
            T.Check(LiveViewLink.Decode(LiveViewLink.Encode(noRs), out why0) == null, "fragment: rscd must be attachment");
            noRs.Query = Golden().Query.Replace("rsct=application%2Fjson", "rsct=text%2Fhtml");
            T.Check(LiveViewLink.Decode(LiveViewLink.Encode(noRs), out why0) == null, "fragment: rsct must be application/json");
            string why;
            T.Check(LiveViewLink.Decode(g, out why) != null, "fragment: the golden is valid: " + why);
            LiveViewFragment ok = Golden();
            ok.Id = "K3F7QW";
            string enc = LiveViewLink.Encode(ok);
            LiveViewFragment back = LiveViewLink.Decode("#" + enc + "&view=t&theme=dark", out why);
            T.Check(back != null, "fragment: round trip with # and viewer parameters: " + why);
            T.Eq(ok.Query, back.Query, "fragment: query back");
            T.Eq(ok.Blob, back.Blob, "fragment: blob back");
            T.Eq("s", back.View, "fragment: view back");
            T.Eq(new DateTime(2026, 12, 11, 8, 45, 0, DateTimeKind.Utc), back.ExpiresUtc.Value, "fragment: expiry from se");
            T.Eq("live-dev-1", back.Policy, "fragment: policy");
            ok.Old = true;
            T.Check(LiveViewLink.Decode(LiveViewLink.Encode(ok), out why).Old, "fragment: o:1 round trip");
            for (int i = 0; i < 200; i++) T.Check(LiveViewContract.LinkId.IsMatch(LiveViewLink.NewId()), "fragment: new IDs are base32");
            string link = LiveViewLink.Compose("https://contosotrackvice.blob.core.windows.net/trackvice-web/live/index.html?sv=2022-11-02&si=page-1&sr=b&spr=https&sig=abc%3D", enc);
            T.Check(link.Length < 600, "fragment: a whole device link is short: " + link.Length);
            string masked = LiveViewLink.Masked(link);
            T.Check(masked.IndexOf("sig", StringComparison.Ordinal) < 0 && masked.IndexOf(enc.Substring(5, 10), StringComparison.Ordinal) < 0, "fragment: the masked link hides the page signature and the data part: " + masked);
        }

        // (fragment, valid) pairs: ours, and the shared corpus when it is there.
        static void Corpus()
        {
            LiveViewFragment b = Golden();
            b.Id = "K3F7QW";
            List<KeyValuePair<string, bool>> l = new List<KeyValuePair<string, bool>>();
            l.Add(new KeyValuePair<string, bool>(LiveViewLink.Encode(b), true));
            LiveViewFragment c = new LiveViewFragment();
            c.Scope = "c";
            c.Id = "ABCDE2";
            c.Query = "sv=2022-11-02&st=2026-12-10T08%3A30%3A00Z&se=2026-12-17T08%3A45%3A00Z&sr=c&si=live-cust-a-1&spr=https&rscd=attachment&rsct=application%2Fjson&sig=noFRnzZILdW9Y8mqVyexwh9W4IVIPy%2FssEswdVHTqZM%3D";
            c.View = "t";
            l.Add(new KeyValuePair<string, bool>(LiveViewLink.Encode(c), true));
            Func<string, string> enc = delegate (string json) { return "tvl1." + LiveViewLink.ToBase64Url(Encoding.UTF8.GetBytes(json)); };
            string q = b.Query;
            l.Add(new KeyValuePair<string, bool>("tv1." + LiveViewLink.Encode(b).Substring(5), false));
            l.Add(new KeyValuePair<string, bool>(LiveViewLink.Encode(b) + "=", false));
            l.Add(new KeyValuePair<string, bool>(enc("{\"s\":\"d\",\"i\":\"K3F7QW\",\"b\":\"d/3f2a9c0d1e4b5a6978f0e1d2c3b4a596.json\",\"q\":\"" + q + "\",\"x\":1}"), false));
            l.Add(new KeyValuePair<string, bool>(enc("{\"s\":\"d\",\"i\":\"K3F7QW\",\"b\":\"d/../trackvice/x.json\",\"q\":\"" + q + "\"}"), false));
            l.Add(new KeyValuePair<string, bool>(enc("{\"s\":\"c\",\"i\":\"K3F7QW\",\"q\":\"" + q + "\"}"), false));
            l.Add(new KeyValuePair<string, bool>(enc("{\"s\":\"d\",\"i\":\"K3F7QW\",\"b\":\"d/3f2a9c0d1e4b5a6978f0e1d2c3b4a596.json\",\"q\":\"" + q.Replace("&spr=https", "&spr=https,http") + "\"}"), false));
            l.Add(new KeyValuePair<string, bool>(enc("{\"s\":\"d\",\"i\":\"K3F7QW\",\"b\":\"d/3f2a9c0d1e4b5a6978f0e1d2c3b4a596.json\",\"q\":\"" + q + "&sp=r\"}"), false));
            l.Add(new KeyValuePair<string, bool>(enc("{\"s\":\"d\",\"i\":\"K3F7QW\",\"b\":\"d/3f2a9c0d1e4b5a6978f0e1d2c3b4a596.json\",\"q\":\"" + q.Replace("live-dev-1", "upload-1") + "\"}"), false));
            l.Add(new KeyValuePair<string, bool>(enc("{\"s\":\"d\",\"i\":\"K3F7QW\",\"b\":\"d/3f2a9c0d1e4b5a6978f0e1d2c3b4a596.json\",\"q\":\"" + q + "\",\"o\":2}"), false));
            l.Add(new KeyValuePair<string, bool>(enc("{\"s\":\"d\",\"i\":\"K3F7QW\",\"b\":\"d/3f2a9c0d1e4b5a6978f0e1d2c3b4a596.json\",\"q\":\"" + q + "\",\"w\":\"x\"}"), false));
            l.Add(new KeyValuePair<string, bool>(enc("[1,2]"), false));
            l.Add(new KeyValuePair<string, bool>(enc("{\"s\":\"d\",\"i\":\"K3F7QW\",\"b\":\"d/3f2a9c0d1e4b5a6978f0e1d2c3b4a596.json\",\"q\":\"" + q + "\",\"w\":\"" + new string('s', 5000) + "\"}"), false));
            l.Add(new KeyValuePair<string, bool>("tvl1.", false));
            l.Add(new KeyValuePair<string, bool>("", false));
            foreach (KeyValuePair<string, bool> kv in l)
            {
                string why;
                bool valid = LiveViewLink.Decode(kv.Key, out why) != null;
                T.Eq(kv.Value, valid, "corpus: " + (kv.Key.Length > 40 ? kv.Key.Substring(0, 40) : kv.Key) + " (" + why + ")");
            }
            string dir = LiveViewSchema.ContractDir();
            string path = dir == null ? null : Path.Combine(dir, "fragments.json");
            if (path == null || !File.Exists(path)) { Console.WriteLine("  live: no fragments.json yet, the shared corpus is skipped"); return; }
            Dictionary<string, object> cj = LiveViewSchema.Load("contract.json");
            List<object> sk = cj == null ? null : (cj.ContainsKey("sasOrder") ? cj["sasOrder"] : cj["sasKeys"]) as List<object>;
            if (sk == null || !sk.Contains("rsct")) { Console.WriteLine("  live: the contract has no rsct/rscd yet; the shared corpus is checked after its update"); return; }
            List<object> corpus = ImeJson.Parse(File.ReadAllText(path)) as List<object>;
            foreach (object o in corpus ?? new List<object>())
            {
                Dictionary<string, object> e = o as Dictionary<string, object>;
                if (e != null && (string)e["name"] == "device link with rscd/rsct (2.8 form)")
                    T.Eq((string)e["fragment"], LiveViewLink.Encode(Golden()), "shared corpus: TrackVice makes the page's 2.8 device link byte for byte");
            }
            List<object> required = cj["sasKeys"] as List<object>;
            bool optional = required == null || !required.Contains("rsct");
            if (optional) Console.WriteLine("  live: the contract still has rscd/rsct optional; its links without them are not compared (TrackVice requires both)");
            int n = 0;
            foreach (object o in corpus ?? new List<object>())
            {
                Dictionary<string, object> e = o as Dictionary<string, object>;
                if (e == null || !(e.ContainsKey("fragment")) || !(e["valid"] is bool)) continue;
                if (optional && ((string)e["name"]).Contains("without rscd/rsct")) continue;
                string why;
                bool valid = LiveViewLink.Decode((string)e["fragment"], out why) != null;
                T.Eq((bool)e["valid"], valid, "shared corpus: " + e["name"] + " (" + why + ")");
                n++;
            }
            T.Check(n >= 38, "shared corpus: at least 38 entries: " + n);
        }

        sealed class Src : IDeviceIdSource
        {
            public string Uuid;
            public List<string> Macs = new List<string>();
            public string SmbiosUuid() { return Uuid; }
            public List<string> WiredMacs() { return Macs; }
        }

        static void Ids()
        {
            byte[] salt = LiveViewId.Salt("q83vEjRWeJCrze8SNFZ4kA");
            T.Check(salt != null && salt.Length == 16, "id: the salt is 16 bytes");
            T.Check(LiveViewId.Salt("q83vEjRWeJCrze8SNFZ4") == null && LiveViewId.Salt("q83vEjRWeJCrze8SNFZ4kA==") == null, "id: a salt of another length or with padding is refused");
            string src;
            Src s = new Src();
            s.Uuid = "{4c4c4544-0051-3510-8052-b7c04f4b3732}";
            T.Eq("3b34c9fa3546c0fb44a45f68139a516a", LiveViewId.Derive(salt, s, "x", out src), "id: uuid vector (case and braces do not matter)");
            T.Eq("uuid", src, "id: from the uuid");
            T.Eq("d315d24adde25b8b8d66a63486e8675a", LiveViewId.ForSession(salt, "9b1f6a2c3d4e5f60718293a4b5c6d7e8"), "id: sid vector");
            s.Uuid = "03000200-0400-0500-0006-000700080009";
            s.Macs.Add("00-1A-2B-3C-4D-5F");
            s.Macs.Add("00:1A:2B:3C:4D:5E");
            string mac = LiveViewId.Derive(salt, s, "x", out src);
            T.Eq("mac", src, "id: a bogus uuid falls back to the MAC");
            T.Eq(LiveViewId.Hmac(salt, "mac:001A2B3C4D5E"), mac, "id: the lowest wired MAC");
            s.Uuid = "FFFFFFFF-FFFF-FFFF-FFFF-FFFFFFFFFFFF";
            s.Macs.Clear();
            s.Macs.Add("000000000000");
            T.Eq(LiveViewId.ForSession(salt, "9b1f6a2c3d4e5f60718293a4b5c6d7e8"), LiveViewId.Derive(salt, s, "9b1f6a2c3d4e5f60718293a4b5c6d7e8", out src), "id: no hardware ID: the session");
            T.Eq("sid", src, "id: from the session");
            T.Eq(LiveViewId.ForSession(salt, "x"), LiveViewId.Derive(salt, null, "x", out src), "id: no source at all");
            byte[] other = LiveViewId.Salt("AAAAAAAAAAAAAAAAAAAAAA");
            T.Check(LiveViewId.Hmac(other, "uuid:4C4C4544-0051-3510-8052-B7C04F4B3732") != "3b34c9fa3546c0fb44a45f68139a516a", "id: another customer's salt gives another name");
            T.Eq("5V6W", LiveViewId.Code("9b1f6a2c3d4e5f60718293a4b5c6d7e8"), "id: reference vector");
            string rf = LiveViewId.Reference("3b34c9fa3546c0fb44a45f68139a516a", "9b1f6a2c3d4e5f60718293a4b5c6d7e8");
            T.Check(System.Text.RegularExpressions.Regex.IsMatch(rf, "^[ABCDEFGHJKMNPQRSTVWXYZ2-9]{4} · 5V6W$"), "id: reference is device · deployment: " + rf);
            T.Eq(LiveViewId.DeviceCode("3b34c9fa3546c0fb44a45f68139a516a"), rf.Substring(0, 4), "id: the device part comes from the did, not the name");
            T.Check(rf.IndexOfAny("01ILOU".ToCharArray()) < 0, "id: no confusing letters");
            T.Eq("5V6W", LiveViewId.CodeOfKey("sessions/9b1f6a2c3d4e5f60718293a4b5c6d7e8.json.gz"), "id: the code from a session key");
            string h = LiveViewId.HashedName(salt, "CONTOSO-LT0417");
            T.Check(System.Text.RegularExpressions.Regex.IsMatch(h, "^Device [0-9A-F]{8}$"), "id: hashed name has 32 bits " + h);
            T.Eq(h, LiveViewId.HashedName(salt, "contoso-lt0417"), "id: the hashed name ignores case");
            T.Eq(12, LiveViewId.ItemId("x").Length, "id: item id");
            T.Eq("ts-" , LiveViewWriter.LiveSid("my custom id").Substring(0, 3), "id: a custom task sequence ID becomes ts-<hash>");
            T.Check(LiveViewContract.Sid.IsMatch(LiveViewWriter.LiveSid("my custom id")), "id: and matches the sid rule");
            T.Eq("ts-0123456789abcdef0123", LiveViewWriter.LiveSid("ts-0123456789abcdef0123"), "id: a task sequence ID stays");
            Dictionary<string, object> vec = LiveViewSchema.Load("vectors.json");
            if (vec != null)
            {
                Dictionary<string, object> dv = (Dictionary<string, object>)vec["did"];
                byte[] vs = LiveViewId.Salt((string)dv["salt"]);
                foreach (object o in (List<object>)dv["cases"])
                {
                    Dictionary<string, object> cs = (Dictionary<string, object>)o;
                    T.Eq((string)cs["did"], LiveViewId.Hmac(vs, (string)cs["source"]), "id: contract vector " + cs["source"]);
                }
                Dictionary<string, object> rv = (Dictionary<string, object>)vec["reference"];
                T.Eq((string)rv["code"], LiveViewId.Code((string)rv["sid"]), "id: contract reference vector");
                foreach (object o in (List<object>)vec["sas"])
                {
                    Dictionary<string, object> v = (Dictionary<string, object>)o;
                    string sts = LiveViewSas.StringToSign("", (string)v["st"], (string)v["se"], (string)v["resource"], (string)v["si"], (string)v["spr"], (string)v["sv"], (string)v["sr"],
                        v.ContainsKey("rscd") ? (string)v["rscd"] : null, v.ContainsKey("rsct") ? (string)v["rsct"] : null);
                    T.Eq((string)v["sig"], SasLinks.Sign(sts, (string)vec["testKey"]), "sas: contract vector " + v["name"]);
                }
            }
        }

        // The constants equal the page's contract file.
        static void Contract()
        {
            Dictionary<string, object> c = LiveViewSchema.Load("contract.json");
            if (c == null) { Console.WriteLine("  live: no contract.json yet, the contract check is skipped"); return; }
            T.Eq(LiveViewContract.Schema, (string)c["schema"], "contract: schema");
            T.Eq(LiveViewContract.PageVersion, (string)c["pageVersion"], "contract: page version");
            T.Eq(LiveViewContract.FragmentPrefix, (string)c["fragmentPrefix"], "contract: fragment prefix");
            T.Eq((long)LiveViewContract.MaxFragment, (long)c["fragmentMaxDecoded"], "contract: fragment size");
            Dictionary<string, object> ct = (Dictionary<string, object>)c["containers"];
            T.Eq(LiveViewContract.LiveContainer, (string)ct["live"], "contract: live container");
            T.Eq(LiveViewContract.WebContainer, (string)ct["web"], "contract: web container");
            T.Eq(Arm.AgentFiles, (string)ct["agent"], "contract: agent container");
            T.Eq("/" + LiveViewContract.WebContainer + "/" + LiveViewContract.PageBlob, (string)c["pagePath"], "contract: page path");
            Dictionary<string, object> p = (Dictionary<string, object>)c["policies"];
            T.Eq(LiveViewContract.Up, (string)p["upload"], "contract: upload policy");
            T.Eq(LiveViewContract.Dev, (string)p["device"], "contract: device policy");
            T.Eq(LiveViewContract.CustA, (string)p["customerA"], "contract: slot A");
            T.Eq(LiveViewContract.CustB, (string)p["customerB"], "contract: slot B");
            T.Eq(LiveViewContract.Page, (string)p["page"], "contract: page policy");
            T.Eq(SasLinks.Version, (string)c["sasVersion"], "contract: sv");
            List<object> sasKeys = (c.ContainsKey("sasOrder") ? c["sasOrder"] : c["sasKeys"]) as List<object>;
            if (sasKeys != null && sasKeys.Contains("rsct"))
            {
                SameSet(LiveViewContract.QueryKeys, sasKeys, "contract: SAS keys");
                for (int i = 0; i < sasKeys.Count && i < LiveViewContract.QueryKeys.Length; i++)
                    T.Eq((string)sasKeys[i], LiveViewContract.QueryKeys[i], "contract: SAS key order " + i);
                Dictionary<string, object> rh = c.ContainsKey("sasResponseHeaders") ? c["sasResponseHeaders"] as Dictionary<string, object> : null;
                if (rh != null)
                {
                    T.Eq((string)rh["rsct"], LiveViewContract.ReadType, "contract: rsct");
                    T.Eq((string)rh["rscd"], LiveViewContract.ReadDisposition, "contract: rscd");
                }
            }
            else Console.WriteLine("  live: contract.json sasKeys has no rsct/rscd yet");
            Same(LiveViewContract.FragmentKeys, c["fragmentKeys"], "contract: fragment keys");
            Dictionary<string, object> rx = (Dictionary<string, object>)c["regex"];
            Rx(LiveViewContract.Did, (string)rx["did"], "did");
            Rx(LiveViewContract.Sid, (string)rx["sid"], "sid");
            Rx(LiveViewContract.BlobName, (string)rx["blob"], "blob");
            Rx(LiveViewContract.LinkId, (string)rx["linkId"], "linkId");
            Rx(LiveViewContract.LinkPolicy, (string)rx["si"], "si");
            Rx(LiveViewContract.UpPolicy, (string)rx["siUpload"], "siUpload");
            Rx(LiveViewContract.PhaseKey, (string)rx["phaseKey"], "phaseKey");
            Rx(LiveViewContract.ItemId, (string)rx["itemId"], "itemId");
            Rx(LiveViewContract.Iso, (string)rx["iso"], "iso");
            Dictionary<string, object> caps = (Dictionary<string, object>)c["caps"];
            Cap(caps, "agentVersion", LiveViewContract.CapVersion); Cap(caps, "org", LiveViewContract.CapOrg); Cap(caps, "sharedBy", LiveViewContract.CapSharedBy);
            Cap(caps, "device", LiveViewContract.CapDevice); Cap(caps, "user", LiveViewContract.CapUser); Cap(caps, "profile", LiveViewContract.CapProfile);
            Cap(caps, "os", LiveViewContract.CapOs); Cap(caps, "phaseName", LiveViewContract.CapPhaseName); Cap(caps, "phaseSimple", LiveViewContract.CapSimple);
            Cap(caps, "itemName", LiveViewContract.CapName); Cap(caps, "itemMeta", LiveViewContract.CapMeta); Cap(caps, "itemCode", LiveViewContract.CapCode);
            Cap(caps, "foldedLabel", LiveViewContract.CapFoldLabel); Cap(caps, "findingKind", LiveViewContract.CapFindingKind); Cap(caps, "findingTitle", LiveViewContract.CapTitle);
            Cap(caps, "findingHappened", LiveViewContract.CapHappened); Cap(caps, "findingTodo", LiveViewContract.CapTodo); Cap(caps, "findingSimpleTodo", LiveViewContract.CapSimpleTodo);
            Cap(caps, "resultSummary", LiveViewContract.CapSummary); Cap(caps, "reference", LiveViewContract.CapReference);
            Cap(caps, "phases", LiveViewContract.MaxPhases); Cap(caps, "items", LiveViewContract.MaxItems); Cap(caps, "folded", LiveViewContract.MaxFolded);
            Cap(caps, "recentDone", LiveViewContract.MaxRecent); Cap(caps, "findings", LiveViewContract.MaxFindings); Cap(caps, "uploads", LiveViewContract.MaxUploads);
            Cap(caps, "offline", LiveViewContract.MaxOffline); Cap(caps, "activity", LiveViewContract.MaxActivity); Cap(caps, "count", LiveViewContract.MaxCount);
            Cap(caps, "sec", LiveViewContract.MaxSeconds); Cap(caps, "restarts", LiveViewContract.MaxRestarts); Cap(caps, "tries", LiveViewContract.MaxTries);
            Dictionary<string, object> en = (Dictionary<string, object>)c["enums"];
            Same(LiveViewContract.States, en["state"], "contract: states");
            Same(LiveViewContract.Kinds, en["kind"], "contract: kinds");
            Same(LiveViewContract.PhaseStates, en["phaseState"], "contract: phase states");
            Same(LiveViewContract.ItemStates, en["itemState"], "contract: item states");
            Same(LiveViewContract.ItemKinds, en["itemKind"], "contract: item kinds");
            Same(LiveViewContract.Severities, en["severity"], "contract: severities");
            Same(LiveViewContract.Verdicts, en["verdict"], "contract: verdicts");
            Same(LiveViewContract.UserModes, en["privacyUser"], "contract: user modes");
            Same(LiveViewContract.DeviceModes, en["privacyDevice"], "contract: device modes");
            Dictionary<string, object> md = (Dictionary<string, object>)c["metadata"];
            Same(LiveViewContract.MetaKeys, md["keys"], "contract: metadata keys");
            T.Eq((long)LiveViewContract.MaxMeta, (long)md["maxBytes"], "contract: metadata size");
            T.Eq((long)LiveViewContract.MetaSegments, (long)md["maxSegments"], "contract: segments");
            Dictionary<string, object> mc = (Dictionary<string, object>)md["caps"];
            Cap(mc, "n", LiveViewContract.MetaDevice); Cap(mc, "o", LiveViewContract.MetaOrg); Cap(mc, "ph", LiveViewContract.MetaPhase); Cap(mc, "cu", LiveViewContract.MetaCurrent);
            Cap(mc, "cd", LiveViewContract.MetaCode); Cap(mc, "pr", LiveViewContract.MetaProfile); Cap(mc, "td", LiveViewContract.MetaTodo); Cap(mc, "u", LiveViewContract.MetaUser); Cap(mc, "a", LiveViewContract.MetaVersion);
            Dictionary<string, object> ex = (Dictionary<string, object>)c["expiry"];
            SameInts(LiveViewContract.DeviceHours, ex["deviceHours"], "contract: device hours");
            SameInts(LiveViewContract.CustomerDays, ex["customerDays"], "contract: customer days");
            T.Eq((long)LiveViewContract.DeviceDefaultHours, (long)ex["deviceDefault"], "contract: device default");
            T.Eq((long)LiveViewContract.CustomerDefaultDays, (long)ex["customerDefault"], "contract: customer default");
        }

        static void SameSet(string[] mine, List<object> theirs, string what)
        {
            T.Eq(mine.Length, theirs.Count, what + ": count");
            foreach (string k in mine) T.Check(theirs.Contains(k), what + ": " + k);
        }

        static void Cap(Dictionary<string, object> caps, string key, int mine)
        {
            T.Check(caps.ContainsKey(key), "contract: cap " + key + " is there");
            if (caps.ContainsKey(key)) T.Eq((long)mine, (long)caps[key], "contract: cap " + key);
        }

        static void Rx(System.Text.RegularExpressions.Regex mine, string theirs, string what)
        {
            // The same set of strings: both accept the samples of the other's shape and refuse the same bad ones.
            string m = mine.ToString().Replace("\\A", "^").Replace("\\z", "$").Replace("\\d", "[0-9]");
            T.Eq(theirs, m, "contract: regex " + what);
        }

        static void Same(string[] mine, object theirs, string what)
        {
            List<object> l = theirs as List<object>;
            T.Check(l != null && l.Count == mine.Length, what + ": count");
            if (l == null) return;
            for (int i = 0; i < Math.Min(l.Count, mine.Length); i++) T.Eq(mine[i], (string)l[i], what + " " + i);
        }

        static void SameInts(int[] mine, object theirs, string what)
        {
            List<object> l = theirs as List<object>;
            T.Check(l != null && l.Count == mine.Length, what + ": count");
            if (l == null) return;
            for (int i = 0; i < Math.Min(l.Count, mine.Length); i++) T.Eq((long)mine[i], (long)l[i], what + " " + i);
        }
    }
}
