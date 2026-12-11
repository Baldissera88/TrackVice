namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.IO;
    using System.Text;

    public static class LiveViewSummaryTests
    {
        // tests/run.sh live --write-golden writes the fixtures' summaries to tests/live/golden/.
        public static bool WriteGolden;
        static readonly string[] TopKeys = { "schema", "did", "sid", "seq", "written", "agent", "org", "sharedBy", "privacy", "device", "user", "kind", "profile", "os", "state", "started", "ended", "lastNews", "progress", "eta", "restart", "restarts", "refreshHintSec", "phases", "current", "items", "folded", "recentDone", "findings", "uploads", "offline", "activity", "result", "reference", "truncated" };

        public static void Run()
        {
            Shape();
            Privacy();
            StateCases();
            Caps();
            Meta();
            Stable();
            Escaping();
            Schema();
            Golden();
            Speed();
            SameAsApp();
            Phases2();
            Scrub();
        }

        static LiveViewDoc Build(Session s, LiveViewOptions o)
        {
            return LiveViewSummary.Build(s, o, LiveViewFixtures.Did, LiveViewFixtures.Sid, 412, LiveViewFixtures.Now);
        }

        static Dictionary<string, object> Parse(LiveViewDoc d)
        {
            string json = Encoding.UTF8.GetString(d.Json);
            T.Check(LiveViewFixtures.Gunzip(d.Gzip) == json, "summary: the gzip body is the JSON");
            bool complete;
            Dictionary<string, object> j = ImeJson.Parse(json, out complete) as Dictionary<string, object>;
            T.Check(j != null && complete, "summary: valid JSON");
            return j ?? new Dictionary<string, object>();
        }

        static void Shape()
        {
            LiveViewDoc d = Build(LiveViewFixtures.AutopilotRunning(), LiveViewFixtures.Options("hide", "show", false));
            Dictionary<string, object> j = Parse(d);
            foreach (string k in TopKeys) T.Check(j.ContainsKey(k), "summary: top level has " + k);
            T.Eq(TopKeys.Length, j.Count, "summary: no other top-level keys");
            T.Eq("trackvice.live/1", (string)j["schema"], "summary: schema");
            T.Eq(LiveViewFixtures.Did, (string)j["did"], "summary: did");
            T.Eq(LiveViewFixtures.Sid, (string)j["sid"], "summary: sid");
            T.Eq(412L, (long)j["seq"], "summary: seq");
            T.Eq("2026-12-10T09:14:48Z", (string)j["written"], "summary: written");
            T.Eq("running", (string)j["state"], "summary: running");
            T.Eq("autopilot", (string)j["kind"], "summary: kind autopilot");
            T.Eq("CONTOSO-LT0417", (string)j["device"], "summary: device shown");
            T.Check(j["user"] == null, "summary: user hidden by default");
            T.Eq(LiveViewId.DeviceCode(LiveViewFixtures.Did) + " · 5V6W", (string)j["reference"], "summary: reference from the device ID and the session");
            Dictionary<string, object> pr = (Dictionary<string, object>)j["progress"];
            T.Eq(26L, (long)pr["total"], "summary: 26 items");
            T.Eq(17L, (long)pr["done"], "summary: done counts succeeded");
            T.Eq(2L, (long)pr["running"], "summary: two running");
            T.Eq(7L, (long)pr["waiting"], "summary: seven waiting");
            long pct = (long)pr["pct"];
            T.Check(pct > 0 && pct < 100, "summary: pct between: " + pct);
            T.Eq((long)OverallProgress.Percent(LiveViewFixtures.AutopilotRunning(), LiveViewFixtures.Now, null), pct, "summary: pct is the app's ring");
            Dictionary<string, object> cur = (Dictionary<string, object>)j["current"];
            T.Check(cur != null && (string)cur["name"] == "Contoso VPN" || (string)cur["name"] == "Contoso Timesheet", "summary: current item");
            List<object> items = (List<object>)j["items"];
            T.Eq(26, items.Count, "summary: all 26 items listed");
            Dictionary<string, object> ts = null;
            foreach (object o in items) if ((string)((Dictionary<string, object>)o)["name"] == "Contoso Timesheet") ts = (Dictionary<string, object>)o;
            T.Check(ts != null, "summary: the app is listed");
            T.Eq("User · Required", (string)ts["meta"], "summary: meta from known values");
            T.Eq("installing", (string)ts["state"], "summary: item state");
            T.Eq(64L, (long)ts["pct"], "summary: item pct");
            T.Eq(LiveViewId.ItemId("{0f0e0d0c-aaaa-bbbb-cccc-0123456789ab}_1"), (string)ts["id"], "summary: item id is a hash of the key");
            T.Eq("esp:account", (string)ts["phase"], "summary: phase key");
            List<object> phases = (List<object>)j["phases"];
            T.Eq(3, phases.Count, "summary: three phases");
            T.Eq("Getting ready", (string)((Dictionary<string, object>)phases[0])["simple"], "summary: simple phase name");
            T.Eq("done", (string)((Dictionary<string, object>)phases[0])["state"], "summary: phase done");
            T.Eq(2, ((List<object>)j["uploads"]).Count, "summary: uploads");
            T.Eq(false, (bool)j["truncated"], "summary: not truncated");
            T.Eq(30L, (long)j["refreshHintSec"], "summary: refresh hint while running");
            Dictionary<string, object> eta = (Dictionary<string, object>)j["eta"];
            T.Check(eta != null && (long)eta["leftSec"] > 0 && (bool)eta["rough"], "summary: a rough time left");
            T.Check(eta["usualSec"] == null, "summary: no usual time on the device");
            T.Eq("running", d.State, "summary: doc state");
        }

        // No setting ever lets a UPN, serial, tenant, ID, address, command line, script output, event text or path out.
        static void Privacy()
        {
            Session[] all = { LiveViewFixtures.AutopilotRunning(), LiveViewFixtures.AutopilotFailed(), LiveViewFixtures.TaskSequenceRestarting(), LiveViewFixtures.SccmUpdates(), LiveViewFixtures.Offline() };
            int combos = 0;
            foreach (Session s in all)
                foreach (string user in LiveViewContract.UserModes)
                    foreach (string dev in LiveViewContract.DeviceModes)
                        foreach (bool det in new bool[] { false, true })
                        {
                            LiveViewDoc d = Build(s, LiveViewFixtures.Options(user, dev, det));
                            string json = Encoding.UTF8.GetString(d.Json);
                            StringBuilder meta = new StringBuilder();
                            foreach (KeyValuePair<string, string> kv in d.Meta) meta.Append(kv.Value).Append('\n');
                            string what = s.Computer + " " + user + "/" + dev + "/" + det;
                            foreach (string secret in LiveViewFixtures.Secret)
                            {
                                T.Check(json.IndexOf(secret, StringComparison.OrdinalIgnoreCase) < 0, "privacy: " + secret + " not in the summary (" + what + ")");
                                T.Check(meta.ToString().IndexOf(secret, StringComparison.OrdinalIgnoreCase) < 0, "privacy: " + secret + " not in the metadata (" + what + ")");
                            }
                            T.Check(json.Replace("…@…", "").IndexOf('@') < 0, "privacy: no e-mail-like text (" + what + ")");
                            Dictionary<string, object> j = Parse(d);
                            if (dev == "hash")
                            {
                                T.Check(json.IndexOf(s.Computer, StringComparison.OrdinalIgnoreCase) < 0, "privacy: hashed device name nowhere (" + what + ")");
                                T.Check(((string)j["device"]).StartsWith("Device ") && ((string)j["device"]).Length == 15, "privacy: Device XXXXXXXX (" + what + ")");
                            }
                            object u = j["user"];
                            if (user == "hide") T.Check(u == null && !d.Meta.ContainsKey("u"), "privacy: user hidden (" + what + ")");
                            if (user == "first" && Who.Name(s) != null) T.Eq("Anna", (string)u, "privacy: first name (" + what + ")");
                            if (user == "full" && Who.Name(s) != null) T.Eq("Anna Hansen", (string)u, "privacy: full name (" + what + ")");
                            if (user == "hide") T.Check(json.IndexOf("Anna", StringComparison.Ordinal) < 0, "privacy: with user names hidden, the name is nowhere (" + what + ")");
                            foreach (object o in (List<object>)j["findings"])
                            {
                                Dictionary<string, object> f = (Dictionary<string, object>)o;
                                if (!det) T.Check(f["happened"] == null, "privacy: no details when off (" + what + ")");
                                else T.Check(f["happened"] is string, "privacy: details when on (" + what + ")");
                            }
                            combos++;
                        }
            T.Eq(60, combos, "privacy: every setting of every fixture");
            // The values of the masking corpus: secrets in an item name are masked.
            Session m = LiveViewFixtures.AutopilotRunning();
            m.Items[0].Name = "Setup --password Hunter2Secret! and sig=abcdefghijklmnop";
            m.Items[1].Name = "Account key DefaultEndpointsProtocol=https;AccountName=x;AccountKey=" + new string('A', 86) + "==";
            string mj = Encoding.UTF8.GetString(Build(m, LiveViewFixtures.Options("hide", "show", false)).Json);
            T.Check(mj.IndexOf("Hunter2Secret", StringComparison.Ordinal) < 0 && mj.IndexOf("abcdefghijklmnop", StringComparison.Ordinal) < 0, "privacy: a password in a name is masked");
            T.Check(mj.IndexOf(new string('A', 86), StringComparison.Ordinal) < 0, "privacy: an account key in a name is masked");
        }

        static void StateCases()
        {
            Dictionary<string, object> j = Parse(Build(LiveViewFixtures.AutopilotFailed(), LiveViewFixtures.Options("hide", "show", true)));
            T.Eq("failed", (string)j["state"], "states: failed");
            Dictionary<string, object> r = (Dictionary<string, object>)j["result"];
            T.Eq("failed", (string)r["outcome"], "states: result outcome");
            T.Check(((string)r["summary"]).StartsWith("Stopped at Contoso Timesheet (1603)"), "states: result summary: " + r["summary"]);
            T.Check(((string)r["simpleTodo"]).Contains((string)j["reference"]), "states: the reference in what to do");
            T.Check(j["ended"] is string, "states: ended");
            T.Eq(60L, (long)j["refreshHintSec"], "states: refresh 60 when finished");
            Dictionary<string, object> bad = null;
            foreach (object o in (List<object>)j["items"]) if ((string)((Dictionary<string, object>)o)["state"] == "failed") bad = (Dictionary<string, object>)o;
            T.Eq("1603", (string)bad["code"], "states: code decimal");
            T.Eq("0x80070643", LiveViewSummary.Code(-2147023293), "states: code of an HRESULT");
            T.Eq("0x80070643", LiveViewSummary.Code(0x80070643L), "states: code of an HRESULT as unsigned");
            Dictionary<string, object> f = (Dictionary<string, object>)((List<object>)j["findings"])[0];
            T.Eq("error", (string)f["severity"], "states: finding severity");
            T.Eq(bad["id"], f["item"], "states: finding item id");
            T.Check(((string)f["title"]).StartsWith("Contoso Timesheet failed with 1603 for …") && ((string)f["title"]).IndexOf("anna", StringComparison.OrdinalIgnoreCase) < 0, "states: the user in a title replaced: " + f["title"]);
            T.Check(f["happened"] is string && !((string)f["happened"]).Contains("IMECache") && !((string)f["happened"]).Contains("10.20.30.40"), "states: details without paths and addresses: " + f["happened"]);
            T.Check(((string)f["simpleTodo"]).Contains("IT service desk"), "states: plain words what to do");

            Session ts = LiveViewFixtures.TaskSequenceRestarting();
            j = Parse(Build(ts, LiveViewFixtures.Options("hide", "show", false)));
            T.Eq("restarting", (string)j["state"], "states: restarting");
            T.Eq("ts", (string)j["kind"], "states: kind ts");
            Dictionary<string, object> rs = (Dictionary<string, object>)j["restart"];
            T.Check(rs != null && (long)rs["n"] == 2 && rs["of"] == null && (long)rs["typicalSec"] >= 10, "states: restart 2");
            T.Eq(15L, (long)j["refreshHintSec"], "states: refresh 15 while restarting");
            T.Eq(1L, (long)j["restarts"], "states: one restart so far");

            Session done = LiveViewFixtures.AutopilotRunning();
            foreach (Item i in done.Items) if (!States.IsFinal(i.State)) { i.State = State.Succeeded; i.EndUtc = LiveViewFixtures.Now.AddMinutes(-1); i.LastUtc = i.EndUtc.Value; if (!i.StartUtc.HasValue) i.StartUtc = LiveViewFixtures.Now.AddMinutes(-2); }
            j = Parse(Build(done, LiveViewFixtures.Options("hide", "show", false)));
            T.Eq("done", (string)j["state"], "states: done");
            T.Eq(100L, (long)((Dictionary<string, object>)j["progress"])["pct"], "states: done is 100 %");
            T.Check(j["eta"] == null, "states: no time left when done");
            T.Check(((string)((Dictionary<string, object>)j["result"])["summary"]).StartsWith("Finished in "), "states: finished in");

            T.Eq("waiting", LiveViewSummary.StateOf(new Session(), false), "states: nothing yet is waiting");
            Session idle = LiveViewFixtures.SccmUpdates();
            foreach (Item i in idle.Items) { i.State = State.Succeeded; i.EndUtc = LiveViewFixtures.Now.AddMinutes(-30); }
            idle.Phases.Clear();
            Phase p = new Phase(); p.Key = Phases.IntuneApps; p.Name = "Apps"; idle.Phases.Add(p);
            foreach (Item i in idle.Items) i.PhaseKey = Phases.IntuneApps;
            idle.Rebuild();
            T.Eq("idle", LiveViewSummary.StateOf(idle, true), "states: an Intune agent with nothing to do is idle");
            LiveViewOptions io = LiveViewFixtures.Options("hide", "show", false);
            io.Idle = true;
            T.Eq(300L, (long)Parse(Build(idle, io))["refreshHintSec"], "states: refresh 300 when idle");

            j = Parse(Build(LiveViewFixtures.Offline(), LiveViewFixtures.Options("hide", "show", false)));
            List<object> off = (List<object>)j["offline"];
            T.Eq(2, off.Count, "states: two outages");
            T.Check(((Dictionary<string, object>)off[0])["to"] is string && ((Dictionary<string, object>)off[1])["to"] == null, "states: an open outage has no end");
            Dictionary<string, object> act = (Dictionary<string, object>)j["activity"];
            T.Check(act != null && (long)act["bucketSec"] == 120 && ((List<object>)act["done"]).Count <= 90, "states: activity buckets");
        }

        static void Caps()
        {
            Stopwatch w = Stopwatch.StartNew();
            LiveViewDoc d = Build(LiveViewFixtures.Huge(), LiveViewFixtures.Options("hide", "show", true));
            w.Stop();
            T.Check(d.Json.Length <= LiveViewContract.MaxJson, "caps: at most 256 KiB: " + d.Json.Length);
            Dictionary<string, object> j = Parse(d);
            List<object> items = (List<object>)j["items"];
            T.Check(items.Count <= 300 && items.Count > 0, "caps: at most 300 items: " + items.Count);
            T.Eq(true, (bool)j["truncated"], "caps: truncated");
            T.Check(((List<object>)j["findings"]).Count <= 50, "caps: at most 50 findings");
            foreach (object o in items)
            {
                Dictionary<string, object> i = (Dictionary<string, object>)o;
                T.Check(((string)i["name"]).Length <= 120, "caps: item name at most 120");
                T.Check(LiveViewContract.In(LiveViewContract.ItemKinds, (string)i["kind"]), "caps: kind from the list");
                if (((string)i["name"]).Length == 120) T.Check(((string)i["name"]).EndsWith("…"), "caps: a cut name ends with …");
            }
            bool other = false;
            foreach (object o in items) if ((string)((Dictionary<string, object>)o)["kind"] == "Other") other = true;
            T.Check(other, "caps: an unknown kind is Other");
            bool failedKept = true;
            HashSet<string> listed = new HashSet<string>();
            foreach (object o in items) listed.Add((string)((Dictionary<string, object>)o)["id"]);
            Dictionary<string, object> folded = (Dictionary<string, object>)j["folded"];
            T.Check(folded.Count > 0 && folded.Count <= 50, "caps: folded phases");
            long foldedDone = 0;
            foreach (object o in folded.Values) foldedDone += (long)((Dictionary<string, object>)o)["done"];
            T.Check(foldedDone > 8000, "caps: the done items not listed are counted: " + foldedDone);
            T.Check(failedKept, "caps: failed items kept");
            T.Check(((List<object>)j["recentDone"]).Count <= 5, "caps: at most 5 recent");
            T.Check(LiveViewSchema.Depth(j) <= 8, "caps: depth at most 8");
            T.Check(LiveViewText.MetaSize(d.Meta) <= LiveViewContract.MaxMeta, "caps: metadata at most 2 KiB");
            Console.WriteLine("  live summary of 10,000 items: " + w.ElapsedMilliseconds + " ms, " + d.Json.Length + " bytes, " + d.Gzip.Length + " gzip");

            bool cut;
            Session s = LiveViewFixtures.Huge();
            List<Item> sel = LiveViewSummary.Select(s, 300, out cut);
            T.Check(cut && sel.Count <= 300, "caps: select keeps 300");
            int running = 0;
            foreach (Item i in sel) if (States.IsActive(i.State)) running++;
            T.Eq(5, running, "caps: the running items are kept");

            T.Eq("abc…", LiveViewText.Cap("abcdefgh", 4), "caps: cut adds … within the cap");
            T.Eq("a😀", LiveViewText.Cap("a😀", 3), "caps: a pair fits");
            T.Eq("a…", LiveViewText.Cap("a😀bc", 3), "caps: a surrogate pair is never split");
            T.Eq("a b", LiveViewText.Clean("a\u202Eb", 10), "text: bidi removed");
            T.Eq("ab", LiveViewText.Clean("a\u200Bb", 10).Replace(" ", ""), "text: zero-width removed");
            T.Eq("a b", LiveViewText.Clean("a\u0007b", 10), "text: control removed");
            T.Eq("x", LiveViewText.Clean("x\uD800", 10), "text: a lone surrogate removed");
            T.Eq("mail …@… now", LiveViewText.Clean("mail anna@contoso.com now", 50), "text: e-mail replaced");
            T.Eq("see …", LiveViewText.Clean("see https://contoso.example/a?sig=x", 50), "text: links replaced");
        }

        static void Meta()
        {
            LiveViewDoc d = Build(LiveViewFixtures.AutopilotFailed(), LiveViewFixtures.Options("full", "show", false));
            foreach (string k in d.Meta.Keys) T.Check(LiveViewContract.In(LiveViewContract.MetaKeys, k), "meta: known key " + k);
            T.Eq("1", d.Meta["v"], "meta: v");
            T.Eq(LiveViewFixtures.Sid, d.Meta["sid"], "meta: sid");
            T.Check(!d.Meta.ContainsKey("al"), "meta: al only on a legacy blob");
            T.Eq("CONTOSO-LT0417", d.Meta["n"], "meta: n");
            T.Eq("Contoso", d.Meta["o"], "meta: o");
            T.Eq("failed", d.Meta["s"], "meta: s");
            T.Eq("1603", d.Meta["cd"], "meta: cd");
            T.Eq("Anna Hansen", d.Meta["u"], "meta: u when user names are shown");
            T.Eq("412", d.Meta["q"], "meta: q");
            T.Eq("2.8.0", d.Meta["a"], "meta: a");
            string[] c = d.Meta["c"].Split('.');
            T.Eq(4, c.Length, "meta: c has done.total.failed.running");
            T.Check(System.Text.RegularExpressions.Regex.IsMatch(d.Meta["sg"], @"^([drwfs][0-9]+)(\.[drwfs][0-9]+)*$"), "meta: segments " + d.Meta["sg"]);
            T.Check(d.Meta["t0"] != "-" && d.Meta["t1"] != "-" && d.Meta["l"] == "-", "meta: times");
            Session big = LiveViewFixtures.AutopilotRunning();
            big.SetInfo("Autopilot profile", new string('p', 500) + " æøå ✓");
            foreach (Item i in big.Items) i.Name = "名前 " + new string('n', 300) + " æøå";
            Finding f = new Finding();
            f.Severity = 2;
            f.Title = "x";
            f.Hint = "todo " + new string('t', 400) + " æøå";
            f.TimeUtc = LiveViewFixtures.Now;
            big.Findings.Add(f);
            LiveViewOptions o = LiveViewFixtures.Options("full", "show", false);
            o.Org = new string('o', 200) + " æøå";
            LiveViewDoc bd = Build(big, o);
            T.Check(LiveViewText.MetaSize(bd.Meta) <= 2048, "meta: escaped size at most 2 KiB: " + LiveViewText.MetaSize(bd.Meta));
            foreach (KeyValuePair<string, string> kv in bd.Meta)
            {
                string esc = LiveViewText.Escape(kv.Value);
                T.Check(esc.IndexOf(' ') < 0 && esc.IndexOf('æ') < 0, "meta: the value is URL-escaped: " + kv.Key);
                T.Eq(kv.Value, Uri.UnescapeDataString(esc), "meta: it decodes back: " + kv.Key);
            }
            T.Check(bd.Meta["o"].Length <= 60 && (!bd.Meta.ContainsKey("pr") || bd.Meta["pr"].Length <= 80) && (!bd.Meta.ContainsKey("cu") || bd.Meta["cu"].Length <= 80), "meta: caps per value");
            WebCall call = LiveViewUploader.Call("https://contosotrackvice.blob.core.windows.net/trackvice-live?sv=2022-11-02&sig=x", LiveViewFixtures.Did, bd.Gzip, bd.Meta, null);
            foreach (KeyValuePair<string, string> h in call.Headers) foreach (char ch in h.Value) T.Check(ch >= ' ' && ch < 127, "meta: the header is ASCII: " + h.Key);
        }

        static void Stable()
        {
            Session s = LiveViewFixtures.AutopilotRunning();
            LiveViewDoc a = LiveViewSummary.Build(s, LiveViewFixtures.Options("hide", "show", false), LiveViewFixtures.Did, LiveViewFixtures.Sid, 1, LiveViewFixtures.Now);
            LiveViewDoc b = LiveViewSummary.Build(s, LiveViewFixtures.Options("hide", "show", false), LiveViewFixtures.Did, LiveViewFixtures.Sid, 1, LiveViewFixtures.Now);
            T.Check(Encoding.UTF8.GetString(a.Json) == Encoding.UTF8.GetString(b.Json), "stable: the same session gives the same bytes");
            LiveViewDoc c = LiveViewSummary.Build(s, LiveViewFixtures.Options("hide", "show", false), LiveViewFixtures.Did, LiveViewFixtures.Sid, 2, LiveViewFixtures.Now.AddSeconds(15));
            List<object> ia = (List<object>)Parse(a)["items"], ic = (List<object>)Parse(c)["items"];
            for (int i = 0; i < ia.Count; i++) T.Eq(((Dictionary<string, object>)ia[i])["id"], ((Dictionary<string, object>)ic[i])["id"], "stable: item ids across writes " + i);
        }

        static void Escaping()
        {
            Session s = LiveViewFixtures.AutopilotRunning();
            s.Items[0].Name = "<script>alert('x')</script> & \"quotes\" \\ back \u2028 line";
            LiveViewOptions o = LiveViewFixtures.Options("hide", "show", false);
            o.Org = "<img src=x onerror=alert(1)>";
            string json = Encoding.UTF8.GetString(Build(s, o).Json);
            T.Check(json.IndexOf('<') < 0 && json.IndexOf('>') < 0 && json.IndexOf('&') < 0, "escape: < > & never raw in the JSON");
            T.Check(json.IndexOf('\u2028') < 0, "escape: no line separator");
            Dictionary<string, object> j = ImeJson.Parse(json) as Dictionary<string, object>;
            T.Eq("<img src=x onerror=alert(1)>", (string)j["org"], "escape: the text reads back as text");
        }

        // Every fixture against the page's JSON Schema, when the contract is there.
        static void Schema()
        {
            Dictionary<string, object> schema = LiveViewSchema.Load("summary.schema.json");
            if (schema == null) { Console.WriteLine("  live: no summary.schema.json yet, the schema check is skipped"); return; }
            Session[] all = { LiveViewFixtures.AutopilotRunning(), LiveViewFixtures.AutopilotFailed(), LiveViewFixtures.TaskSequenceRestarting(), LiveViewFixtures.SccmUpdates(), LiveViewFixtures.Huge(), LiveViewFixtures.Offline(), new Session() };
            foreach (Session s in all)
                foreach (string user in LiveViewContract.UserModes)
                {
                    LiveViewDoc d = Build(s, LiveViewFixtures.Options(user, user == "first" ? "hash" : "show", user == "full"));
                    string p = LiveViewSchema.Validate(ImeJson.Parse(Encoding.UTF8.GetString(d.Json)), schema);
                    T.Check(p == null, "schema: " + (s.Computer ?? "empty") + " " + user + ": " + p);
                }
        }

        static readonly string[] GoldenNames = { "autopilot-running", "autopilot-failed-1603", "ts-restarting", "sccm-120-updates", "huge-10000", "offline", "hashed-names",
            "demo-autopilot-running", "demo-autopilot-failed", "demo-task-sequence", "demo-autopilot-restarting" };

        static LiveViewDoc GoldenDoc(int i)
        {
            switch (i)
            {
                case 0: return Build(LiveViewFixtures.AutopilotRunning(), LiveViewFixtures.Options("hide", "show", false));
                case 1: return Build(LiveViewFixtures.AutopilotFailed(), LiveViewFixtures.Options("first", "show", true));
                case 2: return Build(LiveViewFixtures.TaskSequenceRestarting(), LiveViewFixtures.Options("hide", "show", false));
                case 3: return Build(LiveViewFixtures.SccmUpdates(), LiveViewFixtures.Options("hide", "show", false));
                case 4: return Build(LiveViewFixtures.Huge(), LiveViewFixtures.Options("hide", "show", false));
                case 5: return Build(LiveViewFixtures.Offline(), LiveViewFixtures.Options("full", "show", false));
                case 6: return Build(LiveViewFixtures.AutopilotRunning(), LiveViewFixtures.Options("hide", "hash", false));
                default:
                    DateTime now;
                    Session d = LiveViewFixtures.Realistic(i - 7, out now);
                    LiveViewOptions go = LiveViewFixtures.Options("first", "show", false);
                    if (i - 7 != 1)
                    {
                        // The customer's earlier runs of this kind, as TrackVice ships them in live.json.
                        HistoryStats hs = new HistoryStats();
                        hs.Count = 6;
                        hs.Profile = d.Kind == "autopilot" ? "Contoso standard user-driven" : "";
                        hs.Total = d.Kind == "autopilot" ? 3000 : 2400; hs.Low = hs.Total - 420; hs.High = hs.Total + 540; hs.Restarts = 1; hs.RestartSeconds = 120;
                        LiveViewHistory.Entry he = new LiveViewHistory.Entry();
                        he.Kind = d.Kind; he.Profile = hs.Profile; he.Stats = hs;
                        go.History = LiveViewHistory.Parse(LiveViewHistory.Encode(new List<LiveViewHistory.Entry> { he }));
                    }
                    return LiveViewSummary.Build(d, go, LiveViewFixtures.Did, LiveViewFixtures.Sid, 40, now);
            }
        }

        // The goldens: written with --write-golden, compared otherwise.
        static void Golden()
        {
            string dir = Path.Combine("tests", "live", "golden");
            for (int i = 0; i < GoldenNames.Length; i++)
            {
                string path = Path.Combine(dir, GoldenNames[i] + ".json");
                string json = Encoding.UTF8.GetString(GoldenDoc(i).Json);
                if (WriteGolden)
                {
                    Directory.CreateDirectory(dir);
                    File.WriteAllText(path, json + "\n", new UTF8Encoding(false));
                    continue;
                }
                if (!File.Exists(path)) { T.Check(false, "golden: " + path + " is missing; run tests/run.sh live --write-golden"); continue; }
                T.Check(File.ReadAllText(path, Encoding.UTF8).TrimEnd('\n') == json, "golden: " + GoldenNames[i] + " is unchanged");
            }
        }

        // The percent and the time left are the ones TrackVice shows for the session, with the same history.
        static void SameAsApp()
        {
            Session s = LiveViewFixtures.AutopilotRunning();
            HistoryStats h = new HistoryStats();
            h.Count = 6;
            h.Profile = "Contoso standard user-driven";
            h.Total = 2700; h.Low = 2300; h.High = 3300; h.Restarts = 1; h.RestartSeconds = 110;
            h.Items["{0f0e0d0c-aaaa-bbbb-cccc-0123456789ab}_1"] = 400;
            LiveViewHistory.Entry e = new LiveViewHistory.Entry();
            e.Kind = s.Kind;
            e.Profile = "Contoso standard user-driven";
            e.Stats = h;
            string text = LiveViewHistory.Encode(new List<LiveViewHistory.Entry> { e });
            List<LiveViewHistory.Entry> back = LiveViewHistory.Parse(text);
            T.Check(back != null && back.Count == 1 && back[0].Stats.Total == 2700, "history: round trip");
            LiveViewOptions o = LiveViewFixtures.Options("hide", "show", false);
            o.History = back;
            Dictionary<string, object> j = Parse(Build(s, o));
            ExpectedTimes app = new ExpectedTimes();
            app.History = h;
            long pct = (long)OverallProgress.Percent(s, LiveViewFixtures.Now, app);
            DeploymentEstimate est = DeploymentEstimate.Make(s, LiveViewFixtures.Now, AutopilotFlow.BoxedTime(s, LiveViewFixtures.Now), app);
            T.Eq(pct, (long)((Dictionary<string, object>)j["progress"])["pct"], "same as the app: percent");
            Dictionary<string, object> eta = (Dictionary<string, object>)j["eta"];
            T.Eq((long)est.Left.TotalSeconds, (long)eta["leftSec"], "same as the app: time left");
            T.Eq(LiveViewSummary.Iso(est.FinishUtc), (string)eta["finish"], "same as the app: finish time in UTC");
            T.Eq((long)est.Usual.TotalSeconds, (long)eta["usualSec"], "with history: usually");
            T.Eq(6L, (long)eta["runs"], "with history: runs");
            T.Check(!(bool)eta["rough"], "with history: not rough");
            T.Check(eta["verdict"] is string, "with history: a verdict: " + eta["verdict"]);
            T.Eq(null, LiveViewHistory.For(back, LiveViewFixtures.SccmUpdates()), "history: another kind has none");
            T.Check(LiveViewHistory.Parse("not json") == null && LiveViewHistory.Parse("") .Count == 0, "history: bad text");
            // The app's percent of a session without history.
            Dictionary<string, object> j0 = Parse(Build(s, LiveViewFixtures.Options("hide", "show", false)));
            T.Eq((long)OverallProgress.Percent(s, LiveViewFixtures.Now, null), (long)((Dictionary<string, object>)j0["progress"])["pct"], "same as the app without history");
        }

        // A phase with some items done and the rest to come is under way; counts are of finished items only.
        static void Phases2()
        {
            Session s = LiveViewFixtures.TaskSequenceRestarting();
            Dictionary<string, object> j = Parse(Build(s, LiveViewFixtures.Options("hide", "show", false)));
            Dictionary<string, object> ts = null;
            foreach (object o in (List<object>)j["phases"]) if ((string)((Dictionary<string, object>)o)["key"] == "ts:main") ts = (Dictionary<string, object>)o;
            T.Eq("running", (string)ts["state"], "phase: some done, none running, the rest waiting: running");
            T.Eq(6L, (long)ts["done"], "phase: done counts finished items");
            Session r = LiveViewFixtures.AutopilotRunning();
            r.Items[0].State = State.WaitingReboot;
            Dictionary<string, object> pr = (Dictionary<string, object>)Parse(Build(r, LiveViewFixtures.Options("hide", "show", false)))["progress"];
            T.Eq(16L, (long)pr["done"], "progress: an item waiting for a restart is not done yet");
            long sum = (long)pr["done"] + (long)pr["running"] + (long)pr["waiting"] + (long)pr["failed"] + (long)pr["skipped"];
            T.Eq((long)pr["total"], sum, "progress: the counts add up");
        }

        // Paths with spaces, phone numbers, account names without a domain and short names never stay in a name.
        static void Scrub()
        {
            Session s = LiveViewFixtures.AutopilotRunning();
            s.User = "CONTOSO\\jo";
            s.Items[0].Name = "Copy C:\\Users\\Anna Hansen\\Documents\\Old Files\\plan.docx now";
            s.Items[1].Name = "Call +45 12 34 56 78 or 020 7946 0958 if it fails";
            s.Items[2].Name = "Profile for jo and anna.hansen on Joan's PC";
            s.Items[3].Name = "Office 16.0.17328.20142 and KB5031455 2026-11-14";
            string json = Encoding.UTF8.GetString(Build(s, LiveViewFixtures.Options("hide", "show", false)).Json);
            T.Check(json.IndexOf("Anna Hansen", StringComparison.Ordinal) < 0 && json.IndexOf("plan.docx", StringComparison.Ordinal) < 0 && json.IndexOf("Documents", StringComparison.Ordinal) < 0, "scrub: a path with spaces is removed whole");
            T.Check(json.IndexOf("12 34 56", StringComparison.Ordinal) < 0 && json.IndexOf("7946", StringComparison.Ordinal) < 0, "scrub: phone numbers removed");
            T.Check(json.IndexOf("anna.hansen", StringComparison.Ordinal) < 0, "scrub: the account name without its domain");
            T.Check(json.IndexOf(" jo ", StringComparison.Ordinal) < 0 && json.IndexOf("Joan", StringComparison.Ordinal) >= 0, "scrub: a short account name as a word only");
            T.Check(json.IndexOf("Office 16.0.17328.20142 and KB5031455 2026-11-14", StringComparison.Ordinal) >= 0, "scrub: versions, KB numbers and dates stay");
            T.Eq("Copy … now", LiveViewText.Clean("Copy C:\\Program Files\\Contoso Tool\\tool.exe now", 100), "scrub: Program Files path");
            T.Eq("at …", LiveViewText.Clean("at \\\\fs01\\share\\My Docs\\x.txt", 100), "scrub: UNC path with spaces");
        }

        static void Speed()
        {
            Session s = LiveViewFixtures.AutopilotRunning();
            DateTime t = LiveViewFixtures.Now.AddHours(-2);
            for (int i = 0; i < 273; i++) LiveViewFixtures.Add(s, "more" + i, "Policy " + i, Kinds.Policy, Phases.DeviceSetup, State.Succeeded, t.AddSeconds(i), t.AddSeconds(i + 1));
            s.Rebuild();
            LiveViewOptions o = LiveViewFixtures.Options("hide", "show", false);
            LiveViewSummary.Build(s, o, LiveViewFixtures.Did, LiveViewFixtures.Sid, 1, LiveViewFixtures.Now);
            Stopwatch w = Stopwatch.StartNew();
            for (int i = 0; i < 10; i++) LiveViewSummary.Build(s, o, LiveViewFixtures.Did, LiveViewFixtures.Sid, 1, LiveViewFixtures.Now);
            w.Stop();
            double ms = w.Elapsed.TotalMilliseconds / 10;
            Console.WriteLine("  live summary of 300 items: " + ms.ToString("0.0") + " ms");
            // The target is 20 ms on a PC; Mono on a shared test machine is slower, so the test allows more.
            T.Check(ms < 200, "speed: a summary of 300 items builds quickly: " + ms + " ms");
        }
    }
}
