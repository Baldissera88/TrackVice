namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;

    // 3.1.4: the task sequence list under the cases a site really gives: a child task sequence, a status message that is
    // lost or late, a group that is skipped or switched off as a whole, and counts that tell one story everywhere.
    public static class V314RevTsTests
    {
        public static void Run()
        {
            ChildTaskSequence();
            LostAndLateMessage();
            SkippedGroup();
            NoPlan();
            OneStory();
            FailedRunStory();
            OtherSessionsAsBefore();
            Following();
            FoldsPerDevice();
            StripWidths();
            UnheardStep();
        }

        sealed class Site : ISccmQuery, ISccmGet
        {
            public readonly List<Dictionary<string, object>> Rows = new List<Dictionary<string, object>>();
            public const long Res = 16777901;
            public const string Adv = "F0120021", Pkg = "F0100601";
            public string Xml;

            public void Add(DateTime t, long msg, string name, string action, int step, string group, long exit)
            {
                Dictionary<string, object> r = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
                r["ResourceID"] = Res;
                r["AdvertisementID"] = Adv;
                r["PackageID"] = Pkg;
                r["ExecutionTime"] = t;
                r["LastStatusMsgID"] = msg;
                r["LastStatusMsgName"] = name;
                r["ActionName"] = action;
                r["Step"] = (long)step;
                r["GroupName"] = group;
                r["ExitCode"] = exit;
                Rows.Add(r);
            }

            public List<Dictionary<string, object>> Query(string wql)
            {
                List<Dictionary<string, object>> l = new List<Dictionary<string, object>>();
                if (wql.Contains("FROM SMS_R_System")) return l;
                if (wql.Contains("FROM SMS_TaskSequencePackage"))
                {
                    Dictionary<string, object> x = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
                    x["PackageID"] = Pkg;
                    x["Name"] = "Fabrikam Standard PC";
                    x["Version"] = "";
                    x["SourceVersion"] = 1L;
                    l.Add(x);
                    return l;
                }
                foreach (Dictionary<string, object> r in Rows) l.Add(new Dictionary<string, object>(r, StringComparer.OrdinalIgnoreCase));
                return l;
            }

            public Dictionary<string, object> GetInstance(string className, string keyName, string keyValue)
            {
                if (Xml == null) return null;
                Dictionary<string, object> r = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
                r["PackageID"] = keyValue;
                r["Sequence"] = Xml;
                return r;
            }
        }

        const string Done = "The task sequence execution engine successfully completed an action.";
        const string Skip = "The task sequence execution engine skipped the action because the condition was evaluated to be false.";
        const string Started = "The task sequence execution engine started execution of a task sequence.";
        const string Failed = "The task sequence execution engine failed executing an action.";

        static readonly DateTime T0 = new DateTime(DateTime.UtcNow.Ticks - DateTime.UtcNow.Ticks % TimeSpan.TicksPerMinute, DateTimeKind.Utc).AddMinutes(-40);

        static Engine OpenEngine(Site q)
        {
            TsReader.ClearCache();
            RemoteDeployment d = new RemoteDeployment();
            d.Key = Site.Res + "|" + Site.Adv + "|" + T0.Ticks;
            d.Device = "FABRIKAM-PC09";
            d.Profile = "Task sequence";
            d.StartUtc = T0;
            SccmCatalog c = new SccmCatalog(q, "CM01.contoso.com");
            Engine e = Engine.ForRemote(c.Open(d), d);
            e.Apply(e.Poll());
            return e;
        }

        const string Xml =
            "<sequence version=\"3.00\">" +
            "<group name=\"Prepare\">" +
            "<step type=\"A\" name=\"Partition Disk\"/>" +
            "<step type=\"A\" name=\"Wipe old data\" disable=\"true\"/>" +
            "<step type=\"A\" name=\"Apply image\"/>" +
            "</group>" +
            "<group name=\"Old hardware\" disable=\"true\">" +
            "<step type=\"A\" name=\"Legacy driver\"/>" +
            "<step type=\"A\" name=\"Legacy tool\"/>" +
            "</group>" +
            "<group name=\"Software\">" +
            "<step type=\"A\" name=\"Install Fabrikam Agent\"/>" +
            "<step type=\"SMS_TaskSequence_SubTasksequence\" name=\"Run Fabrikam Apps\"/>" +
            "<step type=\"A\" name=\"Register device\"/>" +
            "<step type=\"A\" name=\"Restart Computer\"/>" +
            "</group>" +
            "<group name=\"Finish\">" +
            "<step type=\"A\" name=\"Clean up\"/>" +
            "</group>" +
            "</sequence>";

        static WatchGroup Group(List<WatchGroup> l, string name, int nth)
        {
            foreach (WatchGroup g in l) if (g.Name == name && nth-- == 0) return g;
            return null;
        }

        static Item Named(Session s, string name, string group)
        {
            foreach (Item i in s.Items) if (i.Name == name && (group == null || i.Get("Group") == group)) return i;
            return null;
        }

        static string RowNames(WatchGroup g)
        {
            List<string> l = new List<string>();
            foreach (TsRow r in g.Rows) l.Add(r.Kind == TsRow.Step ? r.Item.Name : "(" + r.Text + ")");
            return string.Join("|", l.ToArray());
        }

        static Site Begin()
        {
            Site site = new Site();
            site.Xml = Xml;
            site.Add(T0, 11140, Started, "", 0, "", 0);
            site.Add(T0.AddMinutes(2), 11134, Done, "Partition Disk", 2, "Prepare", 0);
            return site;
        }

        // A step of a child task sequence with the name of a later step of the parent took that step's place: the steps in
        // between were hidden as skipped and the headline named a step far ahead.
        static void ChildTaskSequence()
        {
            Site site = Begin();
            site.Add(T0.AddMinutes(5), 11134, Done, "Apply image", 4, "Prepare", 0);
            site.Add(T0.AddMinutes(6), 11134, Done, "Install Fabrikam Agent", 9, "Software", 0);
            site.Add(T0.AddMinutes(8), 11134, Done, "Child one", 12, "Child group", 0);
            site.Add(T0.AddMinutes(9), 11134, Done, "Restart Computer", 13, "Child group", 0);
            Engine e = OpenEngine(site);
            DateTime now = T0.AddMinutes(10);
            TsView v = TsWatch.Of(e.S, now);
            T.Check(v.Current != null && v.Current.Name == "Run Fabrikam Apps" && !v.Known, "child: while the child runs, the step that runs it is the probable step: " + (v.Current != null ? v.Current.Name : "none"));
            Item later = Named(e.S, "Restart Computer", "Software");
            T.Check(later != null && later.State == State.Pending, "child: the parent's own Restart Computer has not run");
            T.Eq(State.Pending, Named(e.S, "Register device", null).State, "child: the step between is not taken for skipped");
            List<WatchGroup> l = WatchGroups.Build(e.S, now);
            T.Eq("Child one|Restart Computer", RowNames(Group(l, "Child group", 0)), "child: the steps of the child are together, in their own group");
            T.Check(Group(l, "Child group", 1) == null, "child: the group of the child is not split");
            T.Eq(0, v.UnreportedSteps, "child: no step is said to be passed");
            // The step that ran the child reports: the next step of the parent is the probable one.
            site.Add(T0.AddMinutes(11), 11134, Done, "Run Fabrikam Apps", 10, "Software", 0);
            e.Apply(e.Poll());
            v = TsWatch.Of(e.S, T0.AddMinutes(12));
            T.Check(v.Current != null && v.Current.Name == "Register device", "child: after the child the next step of the parent: " + (v.Current != null ? v.Current.Name : "none"));
            T.Eq(State.Pending, Named(e.S, "Restart Computer", "Software").State, "child: the child's step never takes the place of the parent's later");
            // The parent's own step then reports under its own group and takes its place.
            site.Add(T0.AddMinutes(13), 11134, Done, "Register device", 14, "Software", 0);
            site.Add(T0.AddMinutes(14), 11134, Done, "Restart Computer", 15, "Software", 0);
            e.Apply(e.Poll());
            v = TsWatch.Of(e.S, T0.AddMinutes(15));
            T.Check(v.Current != null && v.Current.Name == "Clean up", "child: the parent goes on in its own order: " + (v.Current != null ? v.Current.Name : "none"));
            T.Check(new TsNode().RunsChild == false, "child: an ordinary step runs no child");
        }

        // A step whose status message is lost or late was hidden as skipped, although it ran.
        static void LostAndLateMessage()
        {
            Site site = Begin();
            site.Add(T0.AddMinutes(6), 11134, Done, "Install Fabrikam Agent", 9, "Software", 0);
            Engine e = OpenEngine(site);
            DateTime now = T0.AddMinutes(7);
            TsView v = TsWatch.Of(e.S, now);
            Item lost = Named(e.S, "Apply image", null);
            T.Check(lost.State == State.Skipped && TsWatch.Unreported(lost) && !TsWatch.KnownSkipped(lost), "lost: the step the run went past is not known skipped");
            List<WatchGroup> l = WatchGroups.Build(e.S, now);
            WatchGroup prepare = Group(l, "Prepare", 0);
            T.Eq("Partition Disk|Apply image|(1 skipped step hidden)", RowNames(prepare), "lost: it stays a row; only the step that is switched off is hidden");
            T.Eq(1, prepare.HiddenSkipped, "lost: one hidden");
            WatchHead.ItemRow r = TsWatch.Row(v, lost, now, AppPlace.Of(e.S, now));
            T.Check(r.Chip == TsWatch.UnreportedChip && r.Sub == "the run went past it without a status message" && r.Quiet, "lost: the row says so: " + r.Chip + " / " + r.Sub);
            T.Eq("1 done, 1 skipped, 1 not reported \u00b7 2 min", prepare.Line, "lost: its group counts it apart");
            T.Eq("2 of 6 steps done, 3 skipped, 1 not reported.", TsWatch.Counts(v, false), "lost: and so does the headline");
            T.Eq(TsWatch.UnreportedText, TsWatch.Explain(v, lost, now, null), "lost: the details say that nothing tells which");
            T.Check(v.Current != null && v.Current.Name == "Run Fabrikam Apps", "lost: the probable step is the one after the last that reported");
            // The message comes after all.
            site.Add(T0.AddMinutes(5), 11134, Done, "Apply image", 4, "Prepare", 0);
            e.Apply(e.Poll());
            v = TsWatch.Of(e.S, now);
            T.Check(Named(e.S, "Apply image", null).State == State.Succeeded && v.UnreportedSteps == 0, "late: a message that comes late puts the step right");
            T.Check(v.Current != null && v.Current.Name == "Run Fabrikam Apps", "late: and the probable step does not go back");
            // A step that reports that it was skipped is known skipped, and hidden.
            site.Add(T0.AddMinutes(8), 11130, Skip, "Run Fabrikam Apps", 10, "Software", 0);
            e.Apply(e.Poll());
            Item skipped = Named(e.S, "Run Fabrikam Apps", null);
            T.Check(skipped.State == State.Skipped && TsWatch.KnownSkipped(skipped), "skipped: a step that reported skipped is known skipped");
            T.Check(!RowNames(Group(WatchGroups.Build(e.S, now), "Software", 0)).Contains("Run Fabrikam Apps"), "skipped: and is hidden");
            T.Check(RowNames(Group(WatchGroups.Build(e.S, now, true), "Software", 0)).Contains("Run Fabrikam Apps"), "skipped: until the skipped steps are asked for");
        }

        const string GroupSkipped = "The task sequence execution engine skipped the group (Software) because the condition was evaluated to be false.";

        // A group that is switched off, and a group that reports that it was skipped as a whole.
        static void SkippedGroup()
        {
            Site site = Begin();
            site.Add(T0.AddMinutes(5), 11134, Done, "Apply image", 4, "Prepare", 0);
            Engine e = OpenEngine(site);
            DateTime now = T0.AddMinutes(6);
            TsView v = TsWatch.Of(e.S, now);
            T.Check(v.Current != null && v.Current.Name == "Install Fabrikam Agent", "off: the probable step is never one of a group that is switched off: " + (v.Current != null ? v.Current.Name : "none"));
            WatchGroup off = Group(WatchGroups.Build(e.S, now), "Old hardware", 0);
            T.Check(off != null && off.Line == "2 skipped" && RowNames(off) == "(2 skipped steps hidden)" && !WatchGroups.OpenByDefault(off), "off: the group is there, folded, with its steps hidden: " + (off == null ? "none" : off.Line + " " + RowNames(off)));
            WatchHead.ItemRow r = TsWatch.Row(v, Named(e.S, "Legacy driver", null), now, AppPlace.Of(e.S, now));
            T.Check(r.Chip == "Disabled" && r.Sub == "switched off in the task sequence", "off: shown, a step of it says Disabled");
            // The group Software reports that it was skipped, and the run goes on after it.
            site.Add(T0.AddMinutes(6), 11128, GroupSkipped, "Software", 8, "", 0);
            site.Add(T0.AddMinutes(7), 11134, Done, "Clean up", 16, "Finish", 0);
            e.Apply(e.Poll());
            now = T0.AddMinutes(8);
            v = TsWatch.Of(e.S, now);
            Item agent = Named(e.S, "Install Fabrikam Agent", null);
            T.Check(agent.State == State.Skipped && TsWatch.KnownSkipped(agent) && v.UnreportedSteps == 0, "group: the steps of a group that reported skipped are known skipped");
            WatchGroup sw = Group(WatchGroups.Build(e.S, now), "Software", 0);
            T.Check(RowNames(sw) == "(4 skipped steps hidden)" && sw.Line == "4 skipped", "group: they are hidden behind the line: " + RowNames(sw) + " / " + sw.Line);
            T.Eq("its group was skipped", TsWatch.Row(v, agent, now, AppPlace.Of(e.S, now)).Sub, "group: shown, the row says why");

            // The same message for a group in which a step reported is not believed for the others.
            Site two = Begin();
            two.Add(T0.AddMinutes(4), 11128, GroupSkipped, "Software", 8, "", 0);
            two.Add(T0.AddMinutes(5), 11134, Done, "Register device", 14, "Software", 0);
            two.Add(T0.AddMinutes(7), 11134, Done, "Clean up", 16, "Finish", 0);
            Engine e2 = OpenEngine(two);
            Item a2 = Named(e2.S, "Install Fabrikam Agent", null);
            T.Check(a2.State == State.Skipped && TsWatch.Unreported(a2), "group: a group with a step that reported was not skipped as a whole");
        }

        static void NoPlan()
        {
            Site site = new Site();
            site.Add(T0, 11140, Started, "", 0, "", 0);
            site.Add(T0.AddMinutes(2), 11134, Done, "Partition Disk", 2, "Prepare", 0);
            site.Add(T0.AddMinutes(6), 11130, Skip, "Wipe old data", 3, "Prepare", 0);
            Engine e = OpenEngine(site);
            DateTime now = T0.AddMinutes(7);
            TsView v = TsWatch.Of(e.S, now);
            T.Check(v.Is && !v.HasPlan && v.Current == null, "no plan: without the task sequence no step is guessed");
            T.Eq("1 step done \u00b7 last: Wipe old data (skipped)", TsWatch.Title(v, 2), "no plan: the headline does not call a skipped step done");
            T.Eq("Steps 1", WatchSummary.ListTab(e.S, now), "no plan: the tab counts the steps that ran");
            T.Eq("Task sequence: 1 step done, 1 skipped.", WatchSummary.StatusCounts(e.S, now, false), "no plan: the status bar says the same as the head");
        }

        static Session Demo(DateTime now, long resource, string deployment, string device)
        {
            DemoSccm site = new DemoSccm(now, true);
            DateTime start = DateTime.MinValue;
            foreach (Dictionary<string, object> r in site.Query("SELECT * FROM SMS_TaskSequenceExecutionStatus WHERE ResourceID = " + resource))
                if ((long)r["LastStatusMsgID"] == 11140) start = DateTime.SpecifyKind((DateTime)r["ExecutionTime"], DateTimeKind.Utc);
            TsReader.ClearCache();
            RemoteDeployment d = new RemoteDeployment();
            d.Key = resource + "|" + deployment + "|" + start.Ticks;
            d.Device = device;
            d.Profile = "Task sequence";
            d.StartUtc = start;
            SccmCatalog c = new SccmCatalog(site, "CM01.contoso.com");
            Engine e = Engine.ForRemote(c.Open(d), d);
            e.Apply(e.Poll());
            return e.S;
        }

        // The headline, the phase strip, the tab, the group headers and the status bar count the same steps.
        static void OneStory()
        {
            DateTime now = DateTime.UtcNow;
            Session s = Demo(now, DemoSccm.LongResource, DemoSccm.LongDeployment, DemoSccm.LongDevice);
            TsView v = TsWatch.Of(s, now);
            T.Check(WatchSummary.OnlyTs(s, v, AppPlace.Of(s, now)), "story: the long run is only a task sequence");
            string head = TsWatch.Counts(v, false);
            T.Eq("Task sequence: " + head, WatchSummary.StatusCounts(s, now, false), "story: the status bar says what the head says");
            T.Eq("Steps " + v.Total, WatchSummary.ListTab(s, now), "story: the tab counts to the number of the headline");
            T.Check(TsWatch.Title(v, 2).Contains(" of " + v.Total + " "), "story: the headline counts to it: " + TsWatch.Title(v, 2));
            int done = 0, total = 0, skipped = 0, rows = 0, hidden = 0;
            foreach (WatchGroup g in WatchGroups.Build(s, now))
            {
                if (!g.Ts) continue;
                hidden += g.HiddenSkipped;
                foreach (TsRow r in g.Rows) if (r.Kind == TsRow.Step && r.Item.Kind == Kinds.Step) rows++;
            }
            foreach (TsGroup g in v.Groups) { done += g.Done; total += g.Steps.Count - g.Skipped; skipped += g.Skipped; }
            T.Check(done == v.DoneSteps && total == v.Total && skipped == v.SkippedSteps, "story: the group headers add up to the head");
            T.Eq(v.Total + v.UnreportedSteps, rows, "story: the rows are the steps the head counts, and those the run went past");
            T.Eq(v.SkippedSteps - v.UnreportedSteps, hidden, "story: the hidden steps are the known skipped ones");
            int cellDone = 0, cellTotal = 0;
            foreach (WatchSummary.StripCell c in WatchSummary.Strip(s, now))
            {
                string[] p = c.Count.Split('/');
                cellDone += int.Parse(p[0]);
                cellTotal += int.Parse(p[1]);
            }
            T.Check(cellDone == v.DoneSteps && cellTotal == v.Total, "story: the phase strip adds up to the head: " + cellDone + "/" + cellTotal);
            T.Check(!head.Contains("item") && !WatchSummary.StatusCounts(s, now, false).Contains("items"), "story: nothing counts items beside steps");
            Item run = s.Find(SccmFeed.RunKey);
            T.Check(run != null && States.IsActive(run.State) && AppPlace.VisibleActive(s) == s.CountActive - 1, "story: the item that stands for the whole run is not counted as in progress");
        }

        static void FailedRunStory()
        {
            DateTime now = DateTime.UtcNow;
            Session s = null;
            DemoSccm site = new DemoSccm(now, true);
            SccmCatalog c = new SccmCatalog(site, "CM01.contoso.com");
            foreach (RemoteDeployment d in c.List(now.AddDays(-30)))
            {
                if (d.Device != "CONTOSO-PC117" || s != null) continue;
                TsReader.ClearCache();
                Engine e = Engine.ForRemote(c.Open(d), d);
                e.Apply(e.Poll());
                s = e.S;
            }
            T.Check(s != null, "failed: the demo has the run that failed");
            if (s == null) return;
            TsView v = TsWatch.Of(s, now);
            string bar = WatchSummary.StatusCounts(s, now, false);
            int left = v.Total - v.DoneSteps - v.FailedSteps;
            T.Eq("Task sequence: " + v.DoneSteps + " of " + v.Total + " steps done, 1 failed, " + v.SkippedSteps + " skipped, " + left + " not run.", bar, "failed: the status bar of a failed run counts the steps of the head, in one short line");
            T.Check(v.Ended && v.FailedSteps == 1 && left > 0 && TsWatch.Counts(v, true).Contains(left + " had not run when it stopped"), "failed: (the head says the same numbers in its own words)");
            T.Eq("Steps " + v.Total, WatchSummary.ListTab(s, now), "failed: the tab counts the same steps");
            T.Eq(0, AppPlace.VisibleActive(s), "failed: nothing is in progress");
        }

        static void OtherSessionsAsBefore()
        {
            Session s = V304Data.UserCase();
            DateTime now = V304Data.Now;
            T.Eq("Items " + AppPlace.VisibleItems(s), WatchSummary.ListTab(s, now), "others: an Autopilot deployment counts items in its tab, as before");
            T.Eq(s.Kind + ": " + AppPlace.VisibleItems(s) + " items, " + s.CountComplete + " done, " + s.CountActive + " in progress, " + s.Count(State.Failed) + " failed.", WatchSummary.StatusCounts(s, now, false), "others: and in its status bar, word for word");
            T.Eq(s.CountActive, AppPlace.VisibleActive(s), "others: every item in progress counts");
            T.Check(!WatchSummary.OnlyTs(s, TsWatch.Of(s, now), AppPlace.Of(s, now)), "others: it is no task sequence");
            T.Eq("Items", WatchSummary.ListTab(null, now), "others: no session, no number");
        }

        // The chosen row follows the step that runs, and never takes the choice or the scroll position from the person.
        static void Following()
        {
            T.Check(TsWatch.Follows(false, false, "a", "a", "b", true, true), "follow: from the step that was chosen for the person to the next");
            T.Check(!TsWatch.Follows(true, false, "a", "a", "b", true, true), "follow: not after the person picked a row, even the same row");
            T.Check(!TsWatch.Follows(false, false, "x", "a", "b", true, true), "follow: not while another row is chosen");
            T.Check(!TsWatch.Follows(false, true, "a", "a", "b", true, true), "follow: not when a row was asked for");
            T.Check(!TsWatch.Follows(false, false, "a", "a", "b", false, true), "follow: not while the keys stand on a header");
            T.Check(!TsWatch.Follows(false, false, "a", "a", "b", true, false), "follow: not after the person scrolled the row out of sight");
            T.Check(!TsWatch.Follows(false, false, "a", "a", "a", true, true), "follow: not when the step is the same");
            T.Check(!TsWatch.Follows(false, false, "a", "a", null, true, true) && !TsWatch.Follows(false, false, null, null, "b", true, true), "follow: not without a step or a row");
            T.Check(TsWatch.Follows(false, false, "a", "a", "c", true, true), "follow: back in sight, it goes on from where it stood");
            T.Check(TsWatch.MayScroll(true, false, true, true), "scroll: with the row that was in the window");
            T.Check(!TsWatch.MayScroll(true, false, true, false), "scroll: a list the person scrolled away is left where it is");
            T.Check(TsWatch.MayScroll(true, true, true, false) && TsWatch.MayScroll(true, false, false, false), "scroll: a row that was asked for, and the first row, are shown");
            T.Check(TsWatch.MayScroll(false, false, true, false), "scroll: any other deployment scrolls as before");
        }

        static void FoldsPerDevice()
        {
            MemorySettingStore store = new MemorySettingStore();
            WatchPrefs p = new WatchPrefs(store);
            Dictionary<string, bool> a = new Dictionary<string, bool>();
            a["ts:group:prepare"] = true;
            a["ts:group:software#2"] = false;
            p.SetFolds("CONTOSO-LT0530", a);
            T.Eq(2, p.Folds("contoso-lt0530").Count, "folds: a device has its own, whatever the case of its name");
            T.Check(p.Folds("contoso-lt0530").ContainsKey("ts:group:software#2"), "folds: the later part of a group keeps its key");
            T.Eq(0, p.Folds("CONTOSO-PC117").Count, "folds: another device has none of them");
            T.Eq("", WatchPrefs.FoldsKey(null), "folds: a device without a name has no key, so it takes none over");
            T.Eq("", WatchPrefs.FoldsKey("  "), "folds: nor one whose name is blank");
            T.Check(WatchPrefs.FoldsKey("contoso-lt0530") == WatchPrefs.FoldsKey("CONTOSO-LT0530") && WatchPrefs.FoldsKey("CONTOSO-LT0530") != WatchPrefs.FoldsKey("CONTOSO-PC117"), "folds: the key tells devices apart");
            T.Eq(0, p.Folds(null).Count, "folds: nothing is read for no device");
        }

        static int Sum(int[] w)
        {
            int n = 0;
            foreach (int x in w) n += x;
            return n;
        }

        static void StripWidths()
        {
            // Every name fits in an equal share: equal cells, as before.
            int[] eq = WatchSummary.StripWidths(4, 1000, 6, 72);
            int[] same = WatchSummary.StripWidths(new int[] { 120, 90, 200, 60 }, 1000, 6, 72, 1);
            T.Check(same.Length == 4 && same[0] == eq[0] && same[1] == eq[1] && same[2] == eq[2] && same[3] == eq[3], "strip: equal cells while every name fits");
            // Seven groups of a task sequence in 1200 pixels: the short names give room to the long ones.
            int[] need = { 190, 180, 150, 160, 195, 105, 100 };
            int[] old = WatchSummary.StripWidths(7, 1200, 6, 72);
            int[] w = WatchSummary.StripWidths(need, 1200, 6, 72, 2);
            T.Check(old[0] < need[0], "strip: (an equal share cut the long names)");
            T.Eq(1200 - 6 * 6, Sum(w), "strip: the cells fill the row");
            bool whole = true;
            for (int k = 0; k < need.Length; k++) if (w[k] < need[k]) whole = false;
            T.Check(whole, "strip: every name has the room it needs when the row has it");
            // Too little room for all: the phase that runs keeps its name, the longest are cut to the same width, none under the least.
            w = WatchSummary.StripWidths(need, 900, 6, 72, 2);
            T.Eq(900 - 6 * 6, Sum(w), "strip: a narrow row is filled too");
            T.Check(w[2] >= need[2], "strip: the phase that runs is cut last");
            T.Check(w[5] >= need[5] && w[6] >= need[6], "strip: a short name is not cut for a long one");
            T.Check(Math.Abs(w[0] - w[4]) <= 1 && w[0] < need[0], "strip: the longest names are cut alike: " + w[0] + " " + w[4]);
            foreach (int x in WatchSummary.StripWidths(need, 300, 6, 72, 2)) T.Check(x >= 72, "strip: never under the least width");
            T.Eq(0, WatchSummary.StripWidths(new int[0], 500, 6, 72, -1).Length, "strip: no cells, no widths");
            T.Eq(0, WatchSummary.StripWidths(null, 500, 6, 72, -1).Length, "strip: nor for nothing");
        }

        // The classic details said "Last heard of 25 min ago" of a step that has said nothing.
        static void UnheardStep()
        {
            Site site = Begin();
            site.Add(T0.AddMinutes(6), 11134, Done, "Install Fabrikam Agent", 9, "Software", 0);
            Engine e = OpenEngine(site);
            DateTime now = T0.AddMinutes(7);
            TsView v = TsWatch.Of(e.S, now);
            string probable = TsWatch.Unheard(v, v.Current, now);
            T.Check(probable != null && probable.StartsWith("Probably running now.", StringComparison.Ordinal), "unheard: the probable step says why it is probable");
            T.Eq(TsWatch.NotYetText, TsWatch.Unheard(v, Named(e.S, "Clean up", null), now), "unheard: a step whose turn has not come says so");
            T.Eq(TsWatch.UnreportedText, TsWatch.Unheard(v, Named(e.S, "Apply image", null), now), "unheard: a step the run went past says that nothing tells");
            T.Check(TsWatch.Unheard(v, Named(e.S, "Wipe old data", null), now).StartsWith("Switched off", StringComparison.Ordinal), "unheard: a step that is switched off says so");
            T.Check(TsWatch.Unheard(v, Named(e.S, "Partition Disk", null), now) == null, "unheard: a step that reported keeps its time");
            T.Check(TsWatch.Unheard(null, Named(e.S, "Clean up", null), now) == null && TsWatch.Unheard(v, null, now) == null, "unheard: nothing for nothing");
        }
    }
}
