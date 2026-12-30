namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Text;

    // 3.1.6: a task sequence read from smsts.log names only the steps that started. Nowhere does it get a percent, a
    // total, a bar or a time left that is worked out from them: not in the lists, on the wall or on the live view page.
    public static class V316RevCoreNoTotalTests
    {
        static readonly DateTime T0 = new DateTime(2026, 12, 1, 9, 0, 0, DateTimeKind.Utc);
        const string Start = "Start executing an instruction. Instruction name: {0}. Instruction pointer: {1}";
        const string Ok = "Successfully completed the action ({0}) with the exit win32 code 0";

        public static void Run()
        {
            Upload();
            Wall();
            OlderAgent();
            LivePage();
            Page();
        }

        // Four steps done and the fifth running, with no plan of the task sequence.
        static Session NoPlan()
        {
            return V316WatchOutcomeTests.Smsts(0, "Set a global environment variable _SMSTSPackageName=Windows 11",
                0, string.Format(Start, "Partition Disk", 1), 1, string.Format(Ok, "Partition Disk"),
                1, string.Format(Start, "Apply Operating System", 2), 9, string.Format(Ok, "Apply Operating System"),
                9, string.Format(Start, "Apply Windows Settings", 3), 10, string.Format(Ok, "Apply Windows Settings"),
                10, string.Format(Start, "Apply Network Settings", 4), 11, string.Format(Ok, "Apply Network Settings"),
                11, string.Format(Start, "Setup Windows and Configuration Manager", 5));
        }

        static Session Ended()
        {
            return V316WatchOutcomeTests.Smsts(0, "Set a global environment variable _SMSTSPackageName=Windows 11",
                0, string.Format(Start, "Partition Disk", 1), 1, string.Format(Ok, "Partition Disk"), 1, "Task sequence completed 0x00000000");
        }

        static StoreEntry Entry(Dictionary<string, string> meta, DateTime now)
        {
            StoreEntry e = new StoreEntry();
            e.Name = "sessions/contoso-pc01.json.gz";
            e.ModifiedUtc = now;
            e.Size = 4000;
            foreach (KeyValuePair<string, string> kv in meta) if (kv.Value != null) e.Meta[kv.Key] = kv.Value;
            return e;
        }

        static void Upload()
        {
            DateTime now = T0.AddMinutes(20);
            Dictionary<string, string> m = AgentData.Summary(NoPlan(), now, false);
            T.Check(m.ContainsKey(AgentData.NoTotalMeta) && m[AgentData.NoTotalMeta] == "1", "upload: the summary says that the total is not known");
            T.Check(m.ContainsKey("items") && m.ContainsKey("done") && m.ContainsKey("active"), "upload: the counts an older viewer reads are still there");
            RemoteDeployment d = AgentData.ToDeployment(Entry(m, now), now);
            T.Check(d.StateText.StartsWith("4 done", StringComparison.Ordinal) && !d.StateText.Contains(" of "), "list: what is done, and no total: " + d.StateText);
            T.Eq(State.Installing, d.State, "list: it deploys");

            T.Check(!AgentData.Summary(Ended(), now, true).ContainsKey(AgentData.NoTotalMeta), "upload: a task sequence that ended has its total");
            DateTime n2;
            Session auto = LiveViewFixtures.Realistic(0, out n2);
            T.Check(!AgentData.Summary(auto, n2, false).ContainsKey(AgentData.NoTotalMeta), "upload: an Autopilot deployment has its total");
            // Masking keeps the mark.
            T.Eq("1", AgentData.MaskedSummary(m)[AgentData.NoTotalMeta], "upload: also with masking");
        }

        static void Wall()
        {
            DateTime now = T0.AddMinutes(20);
            DevicePercent.Latest = null;
            WallTile t = WallModel.Tile(Entry(AgentData.Summary(NoPlan(), now, false), now), now);
            t.Known = DevicePercent.OfTile(t, now);
            T.Check(t.NoTotal && t.CountOnly && !t.Known.HasValue, "wall: the tile knows that there is no total");
            T.Eq(0.0, t.Bar, "wall: no bar");
            T.Eq(4, t.Done, "wall: it counts what is done");
            T.Check(!t.Line(now).Contains(" of "), "wall: the line under it names no total: " + t.Line(now));
            t.Current = null;
            T.Eq("4 done", t.Line(now), "wall: and with nothing running it says what is done");
            string ui = File.ReadAllText(Path.Combine("src", "Ui.Wall.cs"));
            T.Check(ui.Contains("string unit = t.Known.HasValue ? \"%\" : t.CountOnly ? \"done\" : \"of \" + t.Items"), "wall: the number is followed by \"done\", not by \"of 5\"");
            T.Check(ui.Contains("if (!t.CountOnly) StateLook.Bar("), "wall: the bar is not drawn");

            // The viewer has seen this task sequence end before: then it has a percent, and the tile shows it.
            WallTile k = WallModel.Tile(Entry(AgentData.Summary(NoPlan(), now, false), now), now);
            k.Known = 31;
            T.Check(!k.CountOnly && Math.Abs(k.Bar - 0.31) < 1e-9, "wall: a percent from earlier runs is shown as on the other pages");

            // Finished: 100 % as before.
            Dictionary<string, string> done = AgentData.Summary(Ended(), now, true);
            WallTile f = WallModel.Tile(Entry(done, now), now);
            T.Check(f.State == WallState.Finished && !f.CountOnly, "wall: a task sequence that ended is finished, with its bar");
        }

        // An agent before 3.1.6 does not write the mark. With the session Overview read, the wall knows it all the same.
        static void OlderAgent()
        {
            DateTime now = T0.AddMinutes(20);
            Dictionary<string, string> m = AgentData.Summary(NoPlan(), now, false);
            m.Remove(AgentData.NoTotalMeta);
            StoreEntry e = Entry(m, now);
            RemoteDeployment d = AgentData.ToDeployment(e, now);
            T.Check(d.StateText.StartsWith("4 of ", StringComparison.Ordinal), "older agent: the list reads its counts as before: " + d.StateText);
            WallTile t = WallModel.Tile(e, now);
            T.Check(!t.NoTotal, "older agent: the upload alone does not say it");

            OverviewSnapshot snap = new OverviewSnapshot();
            OverviewDevice o = new OverviewDevice();
            o.Customer = "Contoso";
            o.Kind = OverviewKinds.Agents;
            o.D = d;
            o.S = NoPlan();
            o.S.ClockUtc = now;
            snap.Devices.Add(o);
            OverviewSnapshot before = DevicePercent.Latest;
            try
            {
                DevicePercent.Latest = snap;
                t.Known = DevicePercent.OfTile(t, now);
                T.Check(!t.Known.HasValue && t.NoTotal && t.CountOnly, "older agent: with the session Overview read, the tile has no total and no bar");
            }
            finally { DevicePercent.Latest = before; }
        }

        static string Json(Session s, DateTime now, out Dictionary<string, string> meta)
        {
            LiveViewDoc d = LiveViewSummary.Build(s, LiveViewFixtures.Options("hide", "show", false), LiveViewFixtures.Did, LiveViewFixtures.Sid, 3, now);
            meta = d.Meta;
            return Encoding.UTF8.GetString(d.Json);
        }

        static void LivePage()
        {
            DateTime now = T0.AddMinutes(20);
            Dictionary<string, string> meta;
            Session s = NoPlan();
            string j = Json(s, now, out meta);
            Dictionary<string, object> doc = (Dictionary<string, object>)ImeJson.Parse(j);
            Dictionary<string, object> p = (Dictionary<string, object>)doc["progress"];
            T.Check(p.ContainsKey("noTotal") && Equals(true, p["noTotal"]), "live: the summary says that the total is not known");
            T.Check(p.ContainsKey("pct"), "live: the percent an older page needs is still in the summary");
            T.Check(doc["eta"] == null, "live: no time left");
            T.Check(meta.ContainsKey("nt") && meta["nt"] == "1", "live: the customer's list of devices is told too");
            T.Check(LiveViewContract.In(LiveViewContract.MetaKeys, "nt"), "live: the key is one of the contract");
            Dictionary<string, object> schema = LiveViewSchema.Load("summary.schema.json");
            if (schema != null) T.Check(LiveViewSchema.Validate(doc, schema) == null, "live: the summary is valid by the schema: " + LiveViewSchema.Validate(doc, schema));

            j = Json(Ended(), now, out meta);
            T.Check(!j.Contains("noTotal") && !meta.ContainsKey("nt"), "live: a task sequence that ended has no such mark");
            DateTime n2;
            Session auto = LiveViewFixtures.Realistic(0, out n2);
            j = Json(auto, n2, out meta);
            T.Check(!j.Contains("noTotal") && !meta.ContainsKey("nt"), "live: nor has an Autopilot deployment");
        }

        // The page that is built in shows the count and no percent for it.
        static void Page()
        {
            byte[] page = LiveViewPage.Embedded();
            if (page == null || LiveViewPage.IsPlaceholder(page)) return;
            string html = Encoding.UTF8.GetString(page);
            T.Check(html.Contains("own(pr, 'noTotal') === true"), "page: it reads the mark of the summary");
            T.Check(html.Contains("metaVal(meta, 'nt') === '1'"), "page: and of the list");
            T.Check(html.Contains("center: mode === 'ready' ? 'tick' : nt ? 'count' : 'pct'"), "page: the ring holds the count then");
            T.Check(html.Contains("title = nt ? t('tRunning') : t('tPct', { pct })"), "page: the tab's title has no percent then");
            T.Check(html.Contains("\"nt\""), "page: the key is in the contract the page reads lists by");
            // The page 3.1.5 was released with stays known: a customer who has not published the new one is told that
            // the page is the one of 3.1.5, not that it was changed by someone.
            T.Check(LiveViewPage.IsReleased("3.1.5", "6637eeaefc4de3148ec4cd80a4b7febcfd03e5d6b7ca4d2f2ee264532cb534f8"), "page: the page of 3.1.5 is a released page");
            T.Check(!LiveViewPage.IsReleased("3.1.5", LiveViewPage.Sha256(page)), "page: and the new page is not taken for it");
        }
    }
}
