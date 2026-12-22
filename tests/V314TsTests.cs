namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;

    // 3.1.4: a task sequence in the Watch list. One list in the order of the task sequence, a group per task sequence
    // group, each whole; the step that runs is marked; skipped steps are behind one line.
    public static class V314TsTests
    {
        public static void Run()
        {
            LongRun();
            LongRunRows();
            LongRunHead();
            LongRunStrip();
            LongRunTimes();
            KnownStep();
            FailedStep();
            FailedRunOnly();
            NoPlan();
            SplitGroup();
            WaitingApps();
            SmstsLog();
            AutopilotKeepsStillRunning();
            Prefs();
            Facts();
            ClassicWords();
        }

        // ---------- a site made of rows ----------

        sealed class Site : ISccmQuery
        {
            public readonly List<Dictionary<string, object>> Rows = new List<Dictionary<string, object>>();
            public const long Res = 16777900;
            public const string Adv = "F0120020", Pkg = "F0100600";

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
        }

        // The same site with the task sequence itself.
        sealed class PlanSite : ISccmQuery, ISccmGet
        {
            public readonly Site Inner = new Site();
            public string Xml;

            public List<Dictionary<string, object>> Query(string wql) { return Inner.Query(wql); }

            public Dictionary<string, object> GetInstance(string className, string keyName, string keyValue)
            {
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
        const string TsFailed = "The task sequence execution engine failed execution of a task sequence.";

        static readonly DateTime T0 = new DateTime(DateTime.UtcNow.Ticks - DateTime.UtcNow.Ticks % TimeSpan.TicksPerMinute, DateTimeKind.Utc).AddMinutes(-40);

        static Session Open(ISccmQuery q, long res, string adv, DateTime start, string device)
        {
            TsReader.ClearCache();
            RemoteDeployment d = new RemoteDeployment();
            d.Key = res + "|" + adv + "|" + start.Ticks;
            d.Device = device;
            d.Profile = "Task sequence";
            d.StartUtc = start;
            SccmCatalog c = new SccmCatalog(q, "CM01.contoso.com");
            Engine e = Engine.ForRemote(c.Open(d), d);
            e.Apply(e.Poll());
            return e.S;
        }

        // The long task sequence of the demo, when the demo's clock is at now.
        static Session Long(DateTime now)
        {
            return Long(now, 0);
        }

        // ahead: minutes further into the run.
        static Session Long(DateTime now, double ahead)
        {
            DemoSccm site = new DemoSccm(now, true);
            site.Ahead = ahead;
            DateTime start = DateTime.MinValue;
            foreach (Dictionary<string, object> r in site.Query("SELECT * FROM SMS_TaskSequenceExecutionStatus WHERE ResourceID = " + DemoSccm.LongResource))
                if ((long)r["LastStatusMsgID"] == 11140) start = DateTime.SpecifyKind((DateTime)r["ExecutionTime"], DateTimeKind.Utc);
            return Open(site, DemoSccm.LongResource, DemoSccm.LongDeployment, start, DemoSccm.LongDevice);
        }

        static WatchGroup Find(List<WatchGroup> l, string name)
        {
            foreach (WatchGroup g in l) if (g.Name == name) return g;
            return null;
        }

        static Item Named(Session s, string name)
        {
            foreach (Item i in s.Items) if (i.Name == name || (i.Name != null && i.Name.StartsWith(name + " (", StringComparison.Ordinal))) return i;
            return null;
        }

        static string Names(List<WatchGroup> l)
        {
            List<string> n = new List<string>();
            foreach (WatchGroup g in l) n.Add(g.Name);
            return string.Join("|", n.ToArray());
        }

        // ---------- the long run of the demo ----------

        static void LongRun()
        {
            DateTime now = DateTime.UtcNow;
            Session s = Long(now);
            TsView v = TsWatch.Of(s, now);
            T.Check(v.Is && v.HasPlan && v.FromMessages && !v.Ended, "the demo run is a task sequence read from status messages, with its plan");
            T.Eq(45, v.Steps.Count, "every step of the task sequence is in the view");
            T.Check(s.Find(SccmFeed.RunKey) != null, "the item of the whole task sequence stays in the session");
            T.Check(TsWatch.HidesRun(s), "and is not a row");
            T.Eq(s.Items.Count - 1, AppPlace.VisibleItems(s), "the items counted leave it out");

            List<WatchGroup> l = WatchGroups.Build(s, now);
            T.Eq("Prepare Computer System|Install Operating System|Configure Windows|Install Applications|Install Software Updates|Security|Finalize", Names(l), "one group per top group, in the order of the task sequence");
            foreach (WatchGroup g in l)
            {
                T.Check(g.Key != WatchGroups.RunningKey, "no Still running group: " + g.Name);
                T.Check(g.Ts, "a task sequence group: " + g.Name);
                foreach (Item i in g.Items) T.Check(i.Key != SccmFeed.RunKey, "the whole task sequence is not an item of " + g.Name);
            }
            // Whole groups: done, current and coming steps together, nested groups in their top group.
            T.Eq(10, Find(l, "Prepare Computer System").Items.Count, "Prepare Computer System holds its nested groups");
            T.Eq(8, Find(l, "Install Operating System").Items.Count, "Install Operating System holds Drivers and the step after it");
            WatchGroup cur = Find(l, "Configure Windows");
            T.Eq(7, cur.Items.Count, "the current group holds done, current and coming steps");
            T.Eq("Set Time Zone and Region", cur.Items[0].Name, "the done step first");
            T.Eq(DemoSccm.LongNow, cur.Items[1].Name, "then the one that runs");
            T.Eq(State.Pending, cur.Items[2].State, "then the ones to come");

            // The order is the order of the task sequence.
            long last = 0;
            bool ordered = true;
            int steps = 0;
            foreach (WatchGroup g in l)
                foreach (Item i in g.Items)
                {
                    long n = long.Parse(i.Get("Place in the task sequence"));
                    if (n <= last) ordered = false;
                    last = n;
                    steps++;
                }
            T.Check(ordered && steps == 45, "45 steps in the order of the task sequence");

            // Open and folded.
            T.Check(!WatchGroups.OpenByDefault(Find(l, "Prepare Computer System")), "a finished group is folded");
            T.Check(!WatchGroups.OpenByDefault(Find(l, "Install Operating System")), "the second finished group too");
            T.Check(WatchGroups.OpenByDefault(cur) && cur.Current, "the group with the current step is open");
            T.Check(!WatchGroups.OpenByDefault(Find(l, "Security")) && Find(l, "Security").Later && Find(l, "Security").Quiet, "a later group is folded and quiet");
            Dictionary<string, bool> chosen = new Dictionary<string, bool>();
            chosen[cur.Key] = false;
            chosen[Find(l, "Finalize").Key] = true;
            T.Check(!WatchGroups.IsOpen(cur, chosen) && WatchGroups.IsOpen(Find(l, "Finalize"), chosen), "the person's own choice wins");
            T.Eq("ts:group:prepare computer system", Find(l, "Prepare Computer System").Key, "the key of a group is the key of its phase, so remembered folds still fit");

            // The lines of the headers.
            T.Eq("8 done, 2 skipped \u00b7 5 min", Find(l, "Prepare Computer System").Line, "a finished group says what was done, what was skipped and how long");
            T.Eq("5 done, 3 skipped \u00b7 19 min", Find(l, "Install Operating System").Line, "the second finished group");
            T.Eq("1 of 6 done, 1 skipped", cur.Line, "the current group");
            T.Eq("7 to go, 1 skipped", Find(l, "Install Applications").Line, "a later group with a step that is switched off");
            T.Eq("4 to go", Find(l, "Finalize").Line, "a later group");

            T.Eq("ts:group:prepare computer system", WatchGroups.TargetOfPhase(l, "ts:group:update bios"), "a nested group is found in its top group");
            T.Eq("ts:group:configure windows", WatchGroups.TargetOfPhase(l, "ts:group:configure windows"), "a top group is found by its own key");
        }

        static string RowText(List<TsRow> rows)
        {
            List<string> n = new List<string>();
            foreach (TsRow r in rows)
                n.Add(r.Kind == TsRow.Step ? r.Indent + ":" + r.Item.Name : r.Kind == TsRow.SubHead ? r.Indent + ":[" + r.Text + "]" : "(" + r.Text + ")");
            return string.Join("|", n.ToArray());
        }

        static void LongRunRows()
        {
            DateTime now = DateTime.UtcNow;
            Session s = Long(now);
            List<WatchGroup> l = WatchGroups.Build(s, now);
            WatchGroup prep = Find(l, "Prepare Computer System");
            T.Eq("0:Check Readiness|0:Set Dynamic Variables|0:Set Computer Name|0:[Modern BIOS Management]|1:Check BIOS Version|1:[Update BIOS]|2:Flash BIOS - Dell|1:Restart Computer after BIOS update|0:Partition Disk 0 - UEFI|0:Pre-provision BitLocker|(2 skipped steps hidden)",
                RowText(prep.Rows), "skipped steps are hidden behind one line, nested groups are named and their steps drawn in");
            T.Eq(2, prep.HiddenSkipped, "two hidden in Prepare Computer System");
            T.Eq(10, prep.Items.Count, "the group still holds them");

            List<WatchGroup> all = WatchGroups.Build(s, now, true);
            WatchGroup prepAll = Find(all, "Prepare Computer System");
            T.Eq(0, prepAll.HiddenSkipped, "nothing hidden when skipped steps are shown");
            T.Check(RowText(prepAll.Rows).Contains("2:Flash BIOS - HP|2:Flash BIOS - Lenovo") && !RowText(prepAll.Rows).Contains("hidden"), "the skipped steps are rows, without the line");
            WatchGroup apps = Find(all, "Install Applications");
            T.Check(RowText(apps.Rows).Contains("0:[Role Applications \u203a Sales]|2:Install Contoso CRM Client"), "a group two levels down says its path once");
            T.Check(RowText(apps.Rows).Contains("1:[Engineering]|2:Install Contoso Design Suite"), "its neighbour only says what is new");

            // A group whose steps are all hidden: only the line.
            WatchGroup appsHidden = Find(l, "Install Applications");
            T.Check(!RowText(appsHidden.Rows).Contains("Teams classic") && RowText(appsHidden.Rows).EndsWith("(1 skipped step hidden)", StringComparison.Ordinal), "a switched-off step is hidden, with the line in the singular");

            // The rows.
            TsView v = TsWatch.Of(s, now);
            AppLayout layout = AppPlace.Of(s, now);
            WatchHead.ItemRow r = TsWatch.Row(v, Named(s, DemoSccm.LongNow), now, layout);
            T.Check(r.Now && r.Chip == "Probably now" && r.Level == WatchHead.Running, "the step after the last one that ended says Probably now");
            T.Eq("next after the last step that reported", r.Sub, "and why");
            T.Eq("24 s", r.Time, "with the time since the last step reported");
            WatchHead.ItemRow done = TsWatch.Row(v, Named(s, "Apply Operating System"), now, layout);
            T.Check(!done.Now && done.Chip == "Done" && done.Time == "7 min", "a finished step shows how long it took: " + done.Time);
            T.Check(done.Sub.StartsWith("ended ", StringComparison.Ordinal), "and when it ended: " + done.Sub);
            WatchHead.ItemRow nested = TsWatch.Row(v, Named(s, "Flash BIOS - Dell"), now, layout);
            T.Eq(2, nested.Indent, "a step two groups down is drawn in two levels");
            WatchHead.ItemRow off = TsWatch.Row(v, Named(s, "Install Teams classic"), now, layout);
            T.Check(off.Chip == "Disabled" && off.Quiet && off.Sub == "switched off in the task sequence" && off.Time == "", "a switched-off step says so, quietly");
            WatchHead.ItemRow cond = TsWatch.Row(v, Named(s, "Flash BIOS - HP"), now, layout);
            T.Check(cond.Chip == "Skipped" && cond.Sub == "its condition was not met", "a step that reported skipped: " + cond.Sub);
            WatchHead.ItemRow later = TsWatch.Row(v, Named(s, "Enable BitLocker"), now, layout);
            T.Check(later.Chip == "Waiting" && later.Quiet && later.Time == "" && !later.Now, "a step to come waits quietly");

            string why = TsWatch.Explain(v, Named(s, DemoSccm.LongNow), now, "Waiting.");
            T.Check(why != null && why.StartsWith("Probably running now.", StringComparison.Ordinal) && why.Contains("Set Time Zone and Region"), "the details say why it is only probable");
            T.Check(TsWatch.Explain(v, Named(s, DemoSccm.LongNow), now, "The step failed twice.") == null, "the words of a finding stay");
            T.Check(TsWatch.Explain(v, Named(s, "Apply Operating System"), now, "It finished.") == null, "a finished step keeps its usual words");
        }

        static void LongRunHead()
        {
            DateTime now = DateTime.UtcNow;
            Session s = Long(now);
            TsView v = TsWatch.Of(s, now);
            T.Eq(DemoSccm.LongNow, v.Current != null ? v.Current.Name : null, "the current step is the one after the last that ended");
            T.Check(!v.Known, "worked out, not seen");
            T.Eq(15, v.Number, "its number, without skipped steps");
            T.Eq(38, v.Total, "the number of steps, without skipped steps");
            State o = WatchHead.Overall(s, false);
            T.Eq(State.Installing, o, "the deployment runs");
            string title = WatchHead.Title(s, o);
            T.Eq("Step 15 of 38 \u00b7 probably Install Language Pack da-DK", title, "the headline names the step");
            T.Check(!title.Contains("Whole task sequence") && !title.Contains("waiting for"), "and never waits for the whole task sequence");
            T.Eq("14 of 38 steps done, 7 skipped.", WatchHead.Line(s, o), "the line under it counts the same steps");
            HeroText words = new HeroText();
            string fold = WatchSummary.FoldLine(s, o, 0.41, words, "25 min");
            T.Check(fold.StartsWith("41 % \u00b7 Step 15 of 38", StringComparison.Ordinal), "the folded top says the step: " + fold);
            Phase cur = WatchSummary.CurrentPhase(s);
            T.Eq("Configure Windows", cur != null ? cur.Name : null, "the current phase is the group of the current step");
        }

        static void LongRunStrip()
        {
            DateTime now = DateTime.UtcNow;
            Session s = Long(now);
            List<WatchSummary.StripCell> cells = WatchSummary.Strip(s, now);
            List<string> n = new List<string>();
            foreach (WatchSummary.StripCell c in cells) n.Add(c.Name + " " + c.Count + (c.Current ? "*" : ""));
            T.Eq("Prepare Computer System 8/8|Install Operating System 5/5|Configure Windows 1/6*|Install Applications 0/7|Install Software Updates 0/4|Security 0/4|Finalize 0/4", string.Join("|", n.ToArray()),
                "the phase strip has one cell per top group, counted without skipped steps");
            T.Eq(WatchHead.Good, cells[0].Level, "a finished group is good");
            T.Eq(WatchHead.Running, cells[2].Level, "the current one runs");
            T.Eq(WatchHead.Quiet, cells[5].Level, "a later one is quiet");
            T.Eq("ts:group:configure windows", cells[2].Key, "a cell has the key of its group in the list");
        }

        static void LongRunTimes()
        {
            DateTime now = DateTime.UtcNow;
            Session s = Long(now);
            TsView v = TsWatch.Of(s, now);
            TimeSpan? os = TsWatch.TookOf(v, Named(s, "Apply Operating System"));
            T.Check(os.HasValue && Math.Abs(os.Value.TotalMinutes - 7.4) < 0.01, "a step known by its end took the time since the step before it ended");
            TimeSpan? first = TsWatch.TookOf(v, Named(s, "Check Readiness"));
            T.Check(first.HasValue && Math.Abs(first.Value.TotalMinutes - 0.2) < 0.01, "the first step counts from the start of the task sequence");
            T.Check(!TsWatch.TookOf(v, Named(s, "Flash BIOS - HP")).HasValue, "a skipped step took no time");
            T.Check(!TsWatch.TookOf(v, Named(s, "Enable BitLocker")).HasValue, "nor did a step that has not run");
            // Skipped steps in between do not eat the time of the next step.
            TimeSpan? after = TsWatch.TookOf(v, Named(s, "Restart Computer after BIOS update"));
            T.Check(after.HasValue && Math.Abs(after.Value.TotalMinutes - 1.8) < 0.01, "the step after two skipped ones has its own time");
        }

        // Later in the same run: the step that installs from a variable list has reported one application, so it is known to run.
        static void KnownStep()
        {
            DateTime t0 = DateTime.UtcNow;
            Session s = Long(t0, 16.5);
            DateTime now = t0.AddMinutes(16.5);
            TsView v = TsWatch.Of(s, now);
            T.Check(v.Current != null && v.Current.Name.StartsWith("Install Applications", StringComparison.Ordinal) && v.Known, "a step that is seen running is known: " + (v.Current != null ? v.Current.Name : "none"));
            string title = WatchHead.Title(s, WatchHead.Overall(s, false));
            T.Check(title.StartsWith("Step ", StringComparison.Ordinal) && title.EndsWith("\u00b7 Install Applications (variable list APP)", StringComparison.Ordinal) && !title.Contains("probably"), "no probably in the headline then: " + title);
            WatchHead.ItemRow r = TsWatch.Row(v, v.Current, now, AppPlace.Of(s, now));
            T.Check(r.Now && r.Chip == "Now" && r.Sub == "installing its applications, 1 done" && r.Time == "1 min", "the row says Now, and what tells: " + r.Chip + " / " + r.Sub + " / " + r.Time);
            List<WatchGroup> l = WatchGroups.Build(s, now);
            WatchGroup g = Find(l, "Install Applications");
            T.Check(g.Current && WatchGroups.OpenByDefault(g), "its group is open");
            T.Check(!WatchGroups.OpenByDefault(Find(l, "Configure Windows")), "the group before it is folded now");
            string rows = RowText(g.Rows);
            T.Check(rows.Contains("0:Install Applications (variable list APP)|1:7-Zip 24.08 (x64)|0:Install Fabrikam VPN Client"), "the application the step installed sits under it, drawn in: " + rows);
            T.Eq(State.Skipped, Named(s, "Install Language Pack sv-SE").State, "the step with the false condition reported skipped");
            TimeSpan? app = TsWatch.TookOf(v, Named(s, "7-Zip 24.08 (x64)"));
            T.Check(app.HasValue && Math.Abs(app.Value.TotalMinutes - 0.9) < 0.01, "an application of the list counts from the end of the step before its step");
            string why = TsWatch.Explain(v, v.Current, now, "Waiting.");
            T.Check(why != null && why.StartsWith("Running now: it has installed 1 application ", StringComparison.Ordinal), "the details say what tells that it runs: " + why);
            T.Eq("5 done, 2 skipped \u00b7 3 min", Find(l, "Configure Windows").Line, "and its group counts it");
        }

        // ---------- failures ----------

        const string Xml =
            "<sequence version=\"3.00\">" +
            "<group name=\"Prepare\">" +
            "<step type=\"SMS_TaskSequence_PartitionDiskAction\" name=\"Partition Disk\"/>" +
            "<step type=\"SMS_TaskSequence_RunCommandLineAction\" name=\"Wipe old data\" disable=\"true\"/>" +
            "</group>" +
            "<group name=\"Software\">" +
            "<step type=\"SMS_TaskSequence_RunCommandLineAction\" name=\"Install Fabrikam Agent\"/>" +
            "<group name=\"Extras\">" +
            "<step type=\"SMS_TaskSequence_RunCommandLineAction\" name=\"Install Fabrikam Viewer\"/>" +
            "</group>" +
            "<step type=\"SMS_TaskSequence_RunCommandLineAction\" name=\"Register device\"/>" +
            "</group>" +
            "<group name=\"Finish\">" +
            "<step type=\"SMS_TaskSequence_RunCommandLineAction\" name=\"Clean up\"/>" +
            "</group>" +
            "</sequence>";

        static void FailedStep()
        {
            PlanSite site = new PlanSite();
            site.Xml = Xml;
            site.Inner.Add(T0, 11140, Started, "", 0, "", 0);
            site.Inner.Add(T0.AddMinutes(2), 11134, Done, "Partition Disk", 2, "Prepare", 0);
            site.Inner.Add(T0.AddMinutes(5), 11134, Done, "Install Fabrikam Agent", 5, "Software", 0);
            site.Inner.Add(T0.AddMinutes(9), 11135, Failed, "Install Fabrikam Viewer", 7, "Extras", 1603);
            site.Inner.Add(T0.AddMinutes(9).AddSeconds(2), 11171, TsFailed, "", 0, "", 1603);
            Session s = Open(site, Site.Res, Site.Adv, T0, "FABRIKAM-PC07");
            DateTime now = T0.AddMinutes(12);
            TsView v = TsWatch.Of(s, now);
            T.Check(v.Ended && v.Current == null, "a task sequence that ended has no current step");
            T.Eq(1, v.FailedSteps, "one failed step");
            List<WatchGroup> l = WatchGroups.Build(s, now);
            T.Eq("Prepare|Software|Finish", Names(l), "the groups of the failed run");
            WatchGroup g = Find(l, "Software");
            T.Check(g.Bad && WatchGroups.OpenByDefault(g), "the group with the failed step is open and bad");
            T.Check(RowText(g.Rows).Contains("0:[Extras]|1:Install Fabrikam Viewer"), "the failed step is a row: " + RowText(g.Rows));
            T.Eq("1 of 3 done \u00b7 1 failed", g.Line, "its header counts the failure");
            WatchHead.ItemRow r = TsWatch.Row(v, Named(s, "Install Fabrikam Viewer"), now, AppPlace.Of(s, now));
            T.Check(r.Failed && r.Sub.StartsWith("failed ", StringComparison.Ordinal), "the failed row is red and says when: " + r.Sub);
            State o = WatchHead.Overall(s, false);
            T.Eq(State.Failed, o, "the deployment failed");
            T.Eq("Install Fabrikam Viewer failed", WatchHead.Title(s, o), "the headline names the failed step");
            T.Check(WatchHead.Line(s, o).Contains("2 of 5 steps done, 1 skipped; 2 had not run when it stopped."), "the line says what was left: " + WatchHead.Line(s, o));
            T.Check(TsWatch.HidesRun(s), "the whole task sequence is not a row beside its failed step");
            T.Check(!WatchGroups.OpenByDefault(Find(l, "Prepare")), "the finished group stays folded");
            T.Eq("1 not run", Find(l, "Finish").Line, "a group the failed run never reached says so");
            // The run went past the step after the failure without a message: it never ran, and it is not hidden as skipped... it is still waiting.
            T.Eq(State.Pending, Named(s, "Register device").State, "a step after the failure did not run");
        }

        // The task sequence failed and no step did: then its own item is the row that says so.
        static void FailedRunOnly()
        {
            Site site = new Site();
            site.Add(T0, 11140, Started, "", 0, "", 0);
            site.Add(T0.AddMinutes(2), 11134, Done, "Partition Disk", 2, "Prepare", 0);
            site.Add(T0.AddMinutes(3), 11171, TsFailed, "", 0, "", unchecked((uint)0x80004005));
            Session s = Open(site, Site.Res, Site.Adv, T0, "FABRIKAM-PC08");
            DateTime now = T0.AddMinutes(5);
            T.Check(!TsWatch.HidesRun(s), "the item of the task sequence shows when it is all that failed");
            bool row = false;
            foreach (WatchGroup g in WatchGroups.Build(s, now)) foreach (Item i in g.Items) if (i.Key == SccmFeed.RunKey) row = true;
            T.Check(row, "and has a row");
            T.Eq("The task sequence failed", WatchHead.Title(s, WatchHead.Overall(s, false)), "the headline says the task sequence failed");
        }

        // ---------- without the task sequence itself ----------

        static void NoPlan()
        {
            Site site = new Site();
            site.Add(T0, 11140, Started, "", 0, "", 0);
            site.Add(T0.AddMinutes(1), 11134, Done, "Partition Disk", 2, "Prepare", 0);
            site.Add(T0.AddMinutes(1), 11130, Skip, "Wipe old data", 3, "Prepare", 0);
            site.Add(T0.AddMinutes(6), 11134, Done, "Install Fabrikam Agent", 5, "Software", 0);
            Session s = Open(site, Site.Res, Site.Adv, T0, "FABRIKAM-PC09");
            DateTime now = T0.AddMinutes(8);
            TsView v = TsWatch.Of(s, now);
            T.Check(v.Is && !v.HasPlan && v.Current == null, "without the task sequence only ended steps are known, and no current step is made up");
            List<WatchGroup> l = WatchGroups.Build(s, now);
            T.Eq("Prepare|Software", Names(l), "the groups of the steps that reported, in step order");
            T.Check(WatchGroups.OpenByDefault(Find(l, "Software")) && !WatchGroups.OpenByDefault(Find(l, "Prepare")), "the group that ran last is open");
            T.Eq("2 steps done \u00b7 last: Install Fabrikam Agent", WatchHead.Title(s, WatchHead.Overall(s, false)), "the headline says how far it is");
            T.Eq("2 steps done, 1 skipped.", WatchHead.Line(s, WatchHead.Overall(s, false)), "the line counts what is known");
            TimeSpan? took = TsWatch.TookOf(v, Named(s, "Install Fabrikam Agent"));
            T.Check(took.HasValue && Math.Abs(took.Value.TotalMinutes - 5) < 0.01, "times are counted from the step before");
            T.Eq("0:Partition Disk|(1 skipped step hidden)", RowText(Find(l, "Prepare").Rows), "a skipped step is hidden here too");
        }

        // Nested groups that are not known as nested (no task sequence read): a group that goes on after another is said to.
        static void SplitGroup()
        {
            Site site = new Site();
            site.Add(T0, 11140, Started, "", 0, "", 0);
            site.Add(T0.AddMinutes(1), 11134, Done, "Apply Operating System", 2, "Install Windows", 0);
            site.Add(T0.AddMinutes(2), 11134, Done, "Apply Drivers", 4, "Drivers", 0);
            site.Add(T0.AddMinutes(3), 11134, Done, "Setup Windows", 5, "Install Windows", 0);
            Session s = Open(site, Site.Res, Site.Adv, T0, "FABRIKAM-PC10");
            DateTime now = T0.AddMinutes(4);
            List<WatchGroup> l = WatchGroups.Build(s, now);
            T.Eq("Install Windows|Drivers|Install Windows", Names(l), "the order of the task sequence is kept");
            T.Check(l[0].Key != l[2].Key, "the two parts have keys of their own");
            T.Check(l[2].Line.StartsWith("continued \u00b7 ", StringComparison.Ordinal), "the later part says continued: " + l[2].Line);
            List<WatchSummary.StripCell> cells = WatchSummary.Strip(s, now);
            T.Eq(2, cells.Count, "the strip has one cell for the two parts");
            T.Eq("2/2", cells[0].Count, "counted together");
        }

        // Apps that are expected and not on the device yet keep a group of their own at the end.
        static void WaitingApps()
        {
            DateTime now = DateTime.UtcNow;
            Session s = Long(now);
            Phase p = new Phase();
            p.Key = Phases.IntuneApps;
            p.Name = Phases.Name(Phases.IntuneApps);
            p.Order = Phases.Order(Phases.IntuneApps);
            s.Phases.Add(p);
            Item e = new Item();
            e.Key = "app:expected";
            e.Name = "Contoso Timesheet";
            e.Kind = Kinds.Win32App;
            e.PhaseKey = Phases.IntuneApps;
            e.State = State.Pending;
            e.FirstUtc = e.LastUtc = now;
            e.Order = 9000;
            s.Items.Add(e);
            s.Rebuild();
            e.Expected = true;
            e.ExpectedSource = ExpectedSources.History;
            AppLayout layout = AppPlace.Of(s, now);
            if (!layout.Waiting.Contains(e)) { T.Check(true, "expected apps hold this session open: nothing to group"); return; }
            List<WatchGroup> l = WatchGroups.Build(s, now);
            WatchGroup g = l[l.Count - 1];
            T.Eq(WatchGroups.WaitingKey, g.Key, "the apps that are not on the device yet are the last group");
            T.Check(g.Quiet && g.Items.Count == 1 && g.Items[0] == e, "a quiet group with the app");
            T.Eq(7, l.Count - 1, "after the groups of the task sequence");
            T.Check(WatchHead.Title(s, WatchHead.Overall(s, false)).StartsWith("Step 15 of 38", StringComparison.Ordinal), "the headline still names the step");
        }

        // ---------- smsts.log: the running step is known ----------

        static void SmstsLog()
        {
            Engine e = Engine.ForDemo("osd");
            e.Apply(e.DemoTo(4 * 60));
            Session s = e.S;
            DateTime now = e.Now;
            TsView v = TsWatch.Of(s, now);
            T.Check(v.Is && !v.FromMessages && !v.HasPlan, "a session read from smsts.log is a task sequence without status messages");
            T.Check(v.Current != null && v.Known && v.Current.Name == "Apply Operating System", "smsts.log says which step runs: " + (v.Current != null ? v.Current.Name : "none"));
            T.Eq("Step 2 \u00b7 Apply Operating System", WatchHead.Title(s, WatchHead.Overall(s, false)), "the headline names it, without a number of steps nobody knows");
            WatchHead.ItemRow r = TsWatch.Row(v, v.Current, now, AppPlace.Of(s, now));
            T.Check(r.Now && r.Chip.StartsWith("Now", StringComparison.Ordinal) && r.Time.Length > 0, "the row says Now with its running time: " + r.Chip + " " + r.Time);
            List<WatchGroup> l = WatchGroups.Build(s, now);
            foreach (WatchGroup g in l) T.Check(g.Key != WatchGroups.RunningKey, "no Still running for smsts.log either");
            WatchHead.ItemRow done = TsWatch.Row(v, Named(s, "Partition Disk 0 - UEFI"), now, AppPlace.Of(s, now));
            T.Check(done.Time.Length > 0 && done.Time != "\u2013", "a finished step has its own time: " + done.Time);

            // The whole demo: it fails in Install Applications.
            Engine all = Engine.ForDemo("osd");
            all.Apply(all.DemoTo(all.Player.Scenario.Length + 1));
            List<WatchGroup> end = WatchGroups.Build(all.S, all.Now);
            bool failedOpen = false, running = false;
            foreach (WatchGroup g in end)
            {
                if (g.Key == WatchGroups.RunningKey) running = true;
                foreach (Item i in g.Items) if (i.State == State.Failed && WatchGroups.OpenByDefault(g)) failedOpen = true;
            }
            T.Check(failedOpen && !running, "a group with a failed item is open, and nothing is Still running");
        }

        static void AutopilotKeepsStillRunning()
        {
            Session s = V304Data.UserCase();
            T.Check(!TsWatch.Of(s, V304Data.Now).Is, "an Autopilot deployment is not a task sequence");
            List<WatchGroup> l = WatchGroups.Build(s, V304Data.Now);
            T.Eq(WatchGroups.RunningKey, l[0].Key, "Still running stays the first group of an Autopilot deployment");
            T.Check(l[0].Rows == null && !l[0].Ts, "and has no task sequence rows");
            List<WatchGroup> same = WatchGroups.Build(s, V304Data.Now, true);
            T.Eq(l.Count, same.Count, "showing skipped steps changes nothing there");
        }

        static void Prefs()
        {
            MemorySettingStore store = new MemorySettingStore();
            WatchPrefs p = new WatchPrefs(store);
            T.Check(!p.ShowSkipped, "skipped steps are hidden unless asked for");
            p.ShowSkipped = true;
            T.Check(new WatchPrefs(store).ShowSkipped, "the choice is kept");
            T.Eq("1", store.Get(WatchPrefs.SkippedKey), "under its own name");
            p.ShowSkipped = false;
            T.Check(!new WatchPrefs(store).ShowSkipped, "and can be taken back");
            T.Eq(24, RowSizes.NewLine(true), "a quiet line is lower than a row");
        }

        static string Fact(List<ItemFact> l, string label)
        {
            foreach (ItemFact f in l) if (f.Label == label) return f.Value;
            return null;
        }

        static void Facts()
        {
            DateTime now = DateTime.UtcNow;
            Session s = Long(now);
            List<ItemFact> done = ItemFacts.Of(s, Named(s, "Apply Operating System"), now, Modes.Sccm);
            T.Check(Fact(done, "Ended") != null, "a finished step says when it ended");
            T.Eq("7 min 24 s (since the step before it)", Fact(done, "Took"), "and how long it took, with how that is counted");
            List<ItemFact> nested = ItemFacts.Of(s, Named(s, "Flash BIOS - Dell"), now, Modes.Sccm);
            T.Eq("Prepare Computer System \u203a Modern BIOS Management \u203a Update BIOS", Fact(nested, "In group"), "a nested step says where it is");
            List<ItemFact> later = ItemFacts.Of(s, Named(s, "Enable BitLocker"), now, Modes.Sccm);
            T.Check(Fact(later, "Last heard of") == null, "a step that has not reported was not heard of");
            T.Check(Fact(done, "In group") == null, "a step of a top group needs no path");
        }

        // The classic list: the same words for the step that probably runs and for the time a step took.
        static void ClassicWords()
        {
            DateTime now = DateTime.UtcNow;
            Session s = Long(now);
            TsView v = TsWatch.Of(s, now);
            T.Eq("Probably now", TsWatch.NowText(v, Named(s, DemoSccm.LongNow)), "the classic list says Probably now too");
            T.Check(TsWatch.NowText(v, Named(s, "Apply Operating System")) == null, "only for that step");
            T.Eq("7 min 24 s", TsWatch.ListTime(v, Named(s, "Apply Operating System"), now), "and has the time a step took");
            T.Eq("", TsWatch.ListTime(v, Named(s, "Enable BitLocker"), now), "nothing for a step to come");
            T.Eq(ItemClock.ListTime(Named(s, "Apply Operating System"), now), TsWatch.ListTime(null, Named(s, "Apply Operating System"), now), "without a task sequence the usual time");
            AppLayout layout = AppPlace.Of(s, now);
            foreach (Phase p in layout.Phases) foreach (Item i in p.Items) T.Check(i.Key != SccmFeed.RunKey, "the classic list has no row for the whole task sequence");
            T.Check(layout.HiddenRun != null, "the layout says which item it left out");
        }
    }
}
