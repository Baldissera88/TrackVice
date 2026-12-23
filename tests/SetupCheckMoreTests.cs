namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.Threading;
    using TrackVice;

    // Check my setup in 2.9: lines that say only what is true, the new lines, Fix all and the reads that run together.
    public static class SetupCheckMoreTests
    {
        static readonly DateTime Now = new DateTime(2026, 12, 10, 12, 0, 0, DateTimeKind.Utc);
        const string Contoso = "6b1d3a5e-2f48-4c97-a0be-5d7e9f1c3a24", Fabrikam = "0c9e2a4b-6d8f-4a1c-9e3b-5f7a9c1e3b5d";

        static StoreEntry E(string name, DateTime modified, params string[] meta)
        {
            StoreEntry e = new StoreEntry();
            e.Name = name;
            e.ModifiedUtc = modified;
            for (int i = 0; i + 1 < meta.Length; i += 2) e.Meta[meta[i]] = meta[i + 1];
            return e;
        }

        static string Iso(DateTime t) { return t.ToString("yyyy-MM-ddTHH:mm:ssZ", System.Globalization.CultureInfo.InvariantCulture); }

        sealed class DateWeb : IWeb
        {
            public string Date;
            public int Calls;
            public WebReply Send(WebCall c)
            {
                Interlocked.Increment(ref Calls);
                WebReply r = new WebReply(200, "{}");
                if (Date != null) r.Headers["Date"] = Date;
                return r;
            }
        }

        // The platform scripts of a tenant where the chosen title belongs to a script someone else made.
        sealed class TitleWeb : IWeb
        {
            public WebReply Send(WebCall c)
            {
                if (c.Method != "GET") return new WebReply(405, "{}");
                if (c.Url.Contains("/deviceManagementScripts?"))
                    return new WebReply(200, "{\"value\":[{\"id\":\"a1b2c3d4-0000-4000-8000-000000000001\",\"displayName\":\"Contoso device agent\",\"description\":\"Inventory for the service desk\",\"fileName\":\"inventory.ps1\"}]}");
                if (c.Url.Contains("/assignments"))
                    return new WebReply(200, "{\"value\":[{\"target\":{\"@odata.type\":\"#microsoft.graph.allLicensedUsersAssignmentTarget\"}},{\"target\":{\"@odata.type\":\"#microsoft.graph.allDevicesAssignmentTarget\"}}]}");
                if (c.Url.Contains("/groupAssignments")) return new WebReply(200, "{\"value\":[]}");
                if (c.Url.Contains("/deviceManagementScripts/"))
                    return new WebReply(200, "{\"id\":\"a1b2c3d4-0000-4000-8000-000000000001\",\"displayName\":\"Contoso device agent\",\"runAsAccount\":\"system\",\"enforceSignatureCheck\":false,\"runAs32Bit\":false}");
                return new WebReply(404, "{}");
            }
        }

        sealed class GroupWeb : IWeb
        {
            public int Reads;
            public WebReply Send(WebCall c)
            {
                if (c.Url.Contains("/groups/")) { Reads++; return new WebReply(404, "{}"); }
                return new WebReply(404, "{}");
            }
        }

        public static void Run()
        {
            FalseLines();
            NotAssigned();
            Tenant();
            Uploads();
            Clocks();
            FixAll();
            Together();
            Caches();
        }

        // Lines that said OK or warned when nothing was known.
        static void FalseLines()
        {
            CheckLine l = SetupCheck.AgentsLine(null, "2.9.0", Now);
            T.Check(l.Level == CheckLevel.Unknown && l.Detail.Contains("could not be read"), "false: agents line does not say no device when the uploads could not be read");
            l = SetupCheck.LastLine(null, Now);
            T.Check(l.Level == CheckLevel.Unknown && l.ActionId.Length == 0, "false: last line does not say no device yet when the uploads could not be read");
            T.Eq(CheckLevel.Unknown, LiveViewCheck.CoverageLine(null, Now).Level, "false: coverage not checked without uploads");

            List<StoreEntry> some = new List<StoreEntry>();
            some.Add(E("sessions/a.json.gz", Now.AddHours(-2), "version", "2.8.2"));
            l = SetupCheck.AgentsLine(some, null, Now);
            T.Check(l.Level == CheckLevel.Unknown && l.Title.IndexOf("that is there", StringComparison.Ordinal) < 0 && l.Detail.Contains("not compared"), "false: no version known for the devices, not 'they run the version that is there for them'");
            T.Eq(CheckLevel.Good, SetupCheck.AgentsLine(some, "2.8.2", Now).Level, "false: same version still good");
            some.Add(E("sessions/b.json.gz", Now.AddHours(-1), "version", "garbage"));
            T.Eq(CheckLevel.Good, SetupCheck.AgentsLine(some, "2.8.2", Now).Level, "false: a version that is not one is not counted older");

            // The access policy the link names is gone from the container: Azure refuses the link.
            string upload = "https://contosotrackvice.blob.core.windows.net/tv-contoso?sv=2024-11-04&si=upload2&sr=c&sig=x";
            List<AccessPolicy> pol = new List<AccessPolicy>();
            AccessPolicy p = new AccessPolicy();
            p.Id = "upload1";
            p.Expiry = "2028-11-15T09:00:00Z";
            pol.Add(p);
            l = SetupCheck.LinksLine(upload, pol, true, Now);
            T.Check(l.Level == CheckLevel.Bad && l.ActionId == SetupCheck.DoNewLinks && l.Detail.Contains("upload2"), "false: link with a removed access policy is to fix");
            T.Eq(CheckLevel.Unknown, SetupCheck.LinksLine(upload, null, true, Now).Level, "false: policies not read stays unknown");
            p.Id = "upload2";
            T.Eq(CheckLevel.Good, SetupCheck.LinksLine(upload, pol, true, Now).Level, "false: the policy there is good");

            // A device clock behind does not make the device that just sent look quiet.
            List<StoreEntry> behind = new List<StoreEntry>();
            behind.Add(E("sessions/c.json.gz", Now.AddMinutes(-10), "updated", Iso(Now.AddDays(-40)), "computer", "CONTOSO-LT0501"));
            l = SetupCheck.LastLine(behind, Now);
            T.Check(l.Level == CheckLevel.Good && l.Title == "Last device 10 minutes ago", "false: last device by the store's time when the device clock is behind (" + l.Title + ")");
            T.Eq(CheckLevel.Good, SetupCheck.AgentsLine(behind, "2.8.2", Now).Level, "false: a device clock behind is still a recent device");

            // .meta files are not devices of an old agent.
            List<StoreEntry> live = new List<StoreEntry>();
            StoreEntry d = E("sessions/d.json.gz", Now.AddHours(-1));
            d.Meta[AgentData.LiveIdMeta] = LiveViewId.ItemId("d") + "00000000000000000000";
            live.Add(d);
            live.Add(E("sessions/d.json.gz.meta", Now.AddHours(-1)));
            T.Eq(CheckLevel.Good, LiveViewCheck.CoverageLine(live, Now).Level, "false: a .meta file is not an old agent");

            // Not checked lines do not make a customer set up well.
            List<CheckLine> lines = new List<CheckLine>();
            lines.Add(SetupCheck.PublishedLine("2.9.0", "2.9.0", null));
            lines.Add(SetupCheck.ScriptLine(false, null, null));
            T.Eq(CheckLevel.Good, SetupCheck.Overall(lines), "false: overall still good");
            T.Eq("Nothing to fix in what was checked; 1 line was not checked.", SetupCheck.Headline(lines, "Contoso"), "false: headline names what was not checked");

            // The script runs only for All users: the customer code cannot change that, Intune can.
            ScriptCheck sc = new ScriptCheck();
            sc.Lines.Add("Assigned to: All users (users).");
            sc.UserTargets.Add(new ScriptAssignment());
            l = SetupCheck.ScriptLine(true, sc, null);
            T.Check(l.Level == CheckLevel.Bad && l.ActionId == ScriptOverlaps.DoOpenScripts && !l.Safe, "false: only All users opens Intune, not the customer code");
        }

        static ScriptAssignment A(TargetKind k, string g)
        {
            ScriptAssignment a = new ScriptAssignment();
            a.Kind = k;
            a.GroupId = g ?? "";
            return a;
        }

        static void NotAssigned()
        {
            ScriptSettings s = new ScriptSettings();
            s.Id = "s1";
            s.Name = "TrackVice agent · Contoso";
            s.RunAsAccount = "system";
            Dictionary<string, GroupFacts> groups = new Dictionary<string, GroupFacts>();
            GroupFacts kiosk = new GroupFacts(); kiosk.Id = "ex"; kiosk.Name = "Kiosk devices"; kiosk.HasUsers = false;
            groups["ex"] = kiosk;
            List<ScriptAssignment> only = new List<ScriptAssignment>();
            only.Add(A(TargetKind.Exclusion, "ex"));
            ScriptCheck c = ScriptChecker.Evaluate(s, only, groups);
            T.Check(c.NotAssigned && c.Text.Contains("only exclusions") && !c.Text.Contains("runs for the device only"), "unassigned: only exclusions");
            CheckLine l = SetupCheck.ScriptLine(true, c, null, true);
            T.Check(l.Level == CheckLevel.Bad && l.Title == "The script is not assigned to any group" && l.ActionId == SetupCheck.DoAddIntune, "unassigned: Add Intune assigns it");
            T.Eq(SetupCheck.DoWizard, SetupCheck.ScriptLine(true, c, null, false).ActionId, "unassigned: without a code, Set up a customer");

            GroupFacts gone = new GroupFacts(); gone.Id = "g1"; gone.Name = "g1"; gone.Problem = ScriptCheckApi.GroupGone;
            groups["g1"] = gone;
            List<ScriptAssignment> deleted = new List<ScriptAssignment>();
            deleted.Add(A(TargetKind.Group, "g1"));
            deleted.Add(A(TargetKind.Exclusion, "ex"));
            c = ScriptChecker.Evaluate(s, deleted, groups);
            T.Check(c.NotAssigned && c.Text.Contains("no longer exists"), "unassigned: every group deleted");
            T.Eq(CheckLevel.Bad, SetupCheck.ScriptLine(true, c, null, true).Level, "unassigned: deleted groups are to fix");

            GroupFacts dev = new GroupFacts(); dev.Id = "g2"; dev.Name = "TrackVice - Autopilot devices"; dev.HasUsers = false;
            groups["g2"] = dev;
            deleted.Add(A(TargetKind.Group, "g2"));
            c = ScriptChecker.Evaluate(s, deleted, groups);
            T.Check(!c.NotAssigned, "unassigned: one group left is assigned");
            T.Eq(CheckLevel.Good, SetupCheck.ScriptLine(true, c, null, true).Level, "unassigned: then good");

            List<ScriptAssignment> all = new List<ScriptAssignment>();
            all.Add(A(TargetKind.AllDevices, null));
            T.Check(!ScriptChecker.Evaluate(s, all, groups).NotAssigned, "unassigned: All devices is assigned");
            GroupFacts noRead = new GroupFacts(); noRead.Id = "g3"; noRead.Name = "g3"; noRead.Problem = ScriptCheckApi.NoGroupPermission;
            groups["g3"] = noRead;
            List<ScriptAssignment> unknown = new List<ScriptAssignment>();
            unknown.Add(A(TargetKind.Group, "g3"));
            T.Check(!ScriptChecker.Evaluate(s, unknown, groups).NotAssigned, "unassigned: a group that could not be read is not called gone");
        }

        static void Tenant()
        {
            T.Check(SetupCheck.TenantLine("Contoso", "", null, null, null, "", null) == null, "tenant: no sign-in, no line");
            CheckLine l = SetupCheck.TenantLine("Contoso", "contoso.onmicrosoft.com", "contoso.onmicrosoft.com", null, null, "", null);
            T.Eq(CheckLevel.Good, l.Level, "tenant: signed in to the kept tenant by name");
            l = SetupCheck.TenantLine("Contoso", Contoso, "organizations", Fabrikam, null, "", "Fabrikam");
            T.Check(l.Level == CheckLevel.Bad && l.ActionId == SetupCheck.DoSignInAgain && l.Detail.Contains("Fabrikam") && SetupCheck.WrongTenant(l), "tenant: another tenant than the kept ID");
            T.Eq(CheckLevel.Good, SetupCheck.TenantLine("Contoso", Contoso, "organizations", Contoso.ToUpperInvariant(), null, "", null).Level, "tenant: same ID, any case");
            T.Eq(CheckLevel.Bad, SetupCheck.TenantLine("Contoso", "contoso.com", "organizations", Fabrikam, Contoso, "", null).Level, "tenant: kept domain looked up to another ID");
            l = SetupCheck.TenantLine("Contoso", "contoso.com", "organizations", Fabrikam, null, "", null);
            T.Check(l.Level == CheckLevel.Unknown && !SetupCheck.WrongTenant(l), "tenant: a domain that could not be looked up is not a mismatch");
            l = SetupCheck.TenantLine("Contoso", "", "organizations", Fabrikam, null, Contoso, null);
            T.Check(l.Level == CheckLevel.Bad && l.Detail.Contains(Contoso), "tenant: the script was added in another tenant");
            T.Eq(CheckLevel.Good, SetupCheck.TenantLine("Contoso", "", "organizations", Contoso, null, Contoso, null).Level, "tenant: the tenant the script was added in");
            l = SetupCheck.TenantLine("Contoso", "", "organizations", Contoso, null, "", "Contoso Test");
            T.Check(l.Level == CheckLevel.Unknown && l.Detail.Contains("Contoso Test"), "tenant: nothing kept, says it cannot tell");
            T.Eq(CheckLevel.Unknown, SetupCheck.TenantLine("Contoso", Contoso, "organizations", "not-a-token", null, "", null).Level, "tenant: unreadable token");
        }

        static void Uploads()
        {
            T.Check(SetupCheck.UploadsLine(null, Now) == null, "uploads: no listing, no line");
            List<StoreEntry> l = new List<StoreEntry>();
            l.Add(E("sessions/old.json.gz", Now.AddHours(-3), "computer", "OLDAGENT"));
            T.Check(SetupCheck.UploadsLine(l, Now) == null, "uploads: agents that do not say idle tell nothing");
            l.Add(E("sessions/a.json.gz", Now.AddMinutes(-3), "computer", "CONTOSO-A", "idle", "0", "beat", "60"));
            l.Add(E("sessions/b.json.gz", Now.AddHours(-5), "computer", "CONTOSO-B", "idle", "1"));
            l.Add(E("sessions/c.json.gz", Now.AddHours(-5), "computer", "CONTOSO-C", "idle", "0", "ended", Iso(Now.AddHours(-5))));
            l.Add(E("sessions/d.json.gz", Now.AddHours(-5), "computer", "CONTOSO-D", "idle", "0", OffTime.MetaKey, Iso(Now.AddHours(-5))));
            l.Add(E("sessions/e.json.gz", Now.AddDays(-9), "computer", "CONTOSO-E", "idle", "0"));
            CheckLine x = SetupCheck.UploadsLine(l, Now);
            T.Check(x.Level == CheckLevel.Good && x.Detail.StartsWith("4 devices"), "uploads: idle, ended, off and sending devices are fine (" + x.Detail + ")");
            l.Add(E("sessions/f.json.gz", Now.AddHours(-2), "computer", "CONTOSO-F", "idle", "0", "beat", "60"));
            l.Add(E("sessions/g.json.gz", Now.AddMinutes(-50), "computer", "CONTOSO-G", "idle", "0", "beat", "900"));
            x = SetupCheck.UploadsLine(l, Now);
            T.Check(x.Level == CheckLevel.Warn && x.Title.StartsWith("1 device stopped") && x.Detail.StartsWith("CONTOSO-F") && x.ActionId == SetupCheck.DoList, "uploads: stopped mid-deployment; a long beat is waited for (" + x.Title + ")");
            l.Add(E("sessions/f.json.gz.meta", Now.AddHours(-2), "idle", "0"));
            T.Check(SetupCheck.UploadsLine(l, Now).Title.StartsWith("1 device"), "uploads: .meta files are not devices");
            l.Add(E("sessions/h.json.gz", Now.AddHours(-3), "computer", "CONTOSO-H", "idle", "0", "beat", "60", AgentRemoval.Meta, Iso(Now.AddHours(-3))));
            x = SetupCheck.UploadsLine(l, Now);
            T.Check(x.Title.StartsWith("1 device stopped") && !x.Detail.Contains("CONTOSO-H"), "uploads: a device whose agent was removed with /agent-remove did not stop sending (" + x.Detail + ")");
        }

        static void Clocks()
        {
            T.Check(SetupCheck.DeviceClockLine(new List<StoreEntry>(), Now) == null, "clock: nothing measured, no line");
            List<StoreEntry> l = new List<StoreEntry>();
            l.Add(E("sessions/a.json.gz", Now.AddMinutes(-5), "computer", "CONTOSO-A", "updated", Iso(Now.AddMinutes(-5).AddSeconds(-20))));
            CheckLine x = SetupCheck.DeviceClockLine(l, Now);
            T.Check(x.Level == CheckLevel.Good, "clock: an upload that took a while is right");
            l.Add(E("sessions/b.json.gz", Now.AddMinutes(-5), "computer", "CONTOSO-B", "updated", Iso(Now.AddHours(2))));
            l.Add(E("sessions/c.json.gz", Now.AddMinutes(-5), "computer", "CONTOSO-C", "updated", Iso(Now.AddHours(-3))));
            l.Add(E("sessions/d.json.gz", Now.AddDays(-20), "computer", "CONTOSO-D", "updated", Iso(Now.AddDays(-10))));
            x = SetupCheck.DeviceClockLine(l, Now);
            T.Check(x.Level == CheckLevel.Warn && x.Title.StartsWith("2 devices") && x.Detail.Contains("CONTOSO-B 2 h 05 min ahead") && x.Detail.Contains("CONTOSO-C 2 h 55 min behind"), "clock: ahead and behind named (" + x.Detail + ")");

            T.Check(SetupCheck.PcClockLine(null) == null, "pc clock: not measured, no line");
            T.Eq(CheckLevel.Good, SetupCheck.PcClockLine(TimeSpan.FromMinutes(-3)).Level, "pc clock: right");
            x = SetupCheck.PcClockLine(TimeSpan.FromMinutes(20));
            T.Check(x.Level == CheckLevel.Bad && x.ActionId == SetupCheck.DoClock && x.Title.Contains("20 min ahead"), "pc clock: ahead past the start of links");
            T.Eq(CheckLevel.Warn, SetupCheck.PcClockLine(TimeSpan.FromMinutes(-40)).Level, "pc clock: behind, links still work");
            T.Eq(CheckLevel.Bad, SetupCheck.PcClockLine(TimeSpan.FromMinutes(-90)).Level, "pc clock: behind past the short links");
            T.Eq(CheckLevel.Warn, SetupCheck.PcClockLine(TimeSpan.FromMinutes(10)).Level, "pc clock: a little ahead");

            DateWeb w = new DateWeb();
            ClockWatch c = new ClockWatch(w);
            c.Send(WebCall.Json("GET", "https://x.blob.core.windows.net/", null, null));
            T.Check(c.Offset == null, "pc clock: no Date header, not measured");
            w.Date = DateTime.UtcNow.AddMinutes(-30).ToString("r", System.Globalization.CultureInfo.InvariantCulture);
            c.Send(WebCall.Json("GET", "https://x.blob.core.windows.net/", null, null));
            T.Check(c.Offset.HasValue && Math.Abs(c.Offset.Value.TotalMinutes - 30) < 1, "pc clock: offset from the Date header");
            DateTime t0 = DateTime.UtcNow;
            c.Saw(t0, t0.AddSeconds(20), t0.ToString("r", System.Globalization.CultureInfo.InvariantCulture));
            T.Check(Math.Abs(c.Offset.Value.TotalMinutes - 30) < 1, "pc clock: the quickest answer is kept");
        }

        static void FixAll()
        {
            List<CheckLine> lines = new List<CheckLine>();
            lines.Add(SetupCheck.PublishedLine("2.0.4", "2.9.0", null));
            PlaceLook other = new PlaceLook();
            other.Found = PlaceFound.OtherKey;
            other.Version = "2.9.1";
            other.Running = "2.9.0";
            other.Where = "contosotrackvice";
            lines.Add(SetupCheck.VersionLine(other, "2.9.0", null));
            lines.Add(SetupCheck.LinksLine("https://x.blob.core.windows.net/tv-a?sp=cw&se=2026-01-01T00%3A00%3A00Z&sig=x", null, true, Now));
            ScriptCheck sc = new ScriptCheck();
            sc.Lines.Add("Assigned to: All users (users).");
            sc.UserTargets.Add(new ScriptAssignment());
            sc.KeepNames.Add("TrackVice - Autopilot devices");
            lines.Add(SetupCheck.ScriptLine(true, sc, null));
            FoundScript f = new FoundScript();
            f.Id = "s1";
            f.Name = AddCustomerRun.ScriptName;
            CheckLine named = SetupCheck.ScriptNameLine(f, "Contoso");
            if (named != null) lines.Add(named);
            lines.Add(SetupCheck.PublishedLine("2.9.0", "2.9.0", null));
            List<CheckLine> safe = SetupCheck.SafeFixes(lines);
            T.Eq(named != null ? 3 : 2, safe.Count, "fix all: publish, assignments and rename; not another key, not new links");
            T.Check(safe[0].Id == SetupCheck.Published && safe[1].ActionId == SetupCheck.DoFixScript, "fix all: in the order of the lines");
            string q = SetupCheck.FixAllQuestion(safe);
            T.Check(q.StartsWith("Fix these " + safe.Count + " things now?") && q.Contains(": Update\u2026"), "fix all: one question names each fix");
            if (named != null)
            {
                f.Unsure = true;
                T.Check(!SetupCheck.ScriptNameLine(f, "Contoso").Safe, "fix all: a script found by its old name only is not renamed by Fix all");
            }
            // A script found by its chosen name only (no TrackVice marks) may be someone else's: Fix all leaves its assignments.
            sc.Unsure = true;
            CheckLine unsure = SetupCheck.ScriptLine(true, sc, null);
            T.Check(unsure.ActionId == SetupCheck.DoFixScript && !unsure.Safe && unsure.Detail.Contains("by its name only"), "fix all: the assignments of a script found by its name only are not changed by Fix all");
            T.Eq(0, SetupCheck.SafeFixes(new List<CheckLine>(new CheckLine[] { unsure })).Count, "fix all: nothing safe on an unsure script");
            FoundScript byTitle;
            ScriptCheck theirs = new ScriptCheckApi(new TitleWeb(), delegate { return "t"; }, delegate { return "t"; }).CheckFor("Contoso", "", "Contoso device agent", out byTitle);
            CheckLine otherLine = SetupCheck.ScriptLine(true, theirs, null);
            T.Check(byTitle != null && byTitle.Unsure && theirs.Unsure && theirs.UsersTargeted, "fix all: a script found by the chosen title only is unsure: " + theirs.Text);
            T.Check(otherLine.ActionId == SetupCheck.DoFixScript && !otherLine.Safe, "fix all: its assignments are not changed by Fix all");
            T.Eq("Fixed: Publish; Rename. Not fixed: Assign (sign in).", SetupCheck.FixAllResult(new List<string>(new string[] { "Publish", "Rename" }), new List<string>(new string[] { "Assign (sign in)" })), "fix all: what was done");
            T.Eq("Nothing was changed.", SetupCheck.FixAllResult(new List<string>(), new List<string>()), "fix all: nothing");
        }

        // The reads run at the same time: each job waits for the other, which works only when both run together.
        static void Together()
        {
            ManualResetEvent a = new ManualResetEvent(false), b = new ManualResetEvent(false);
            bool sawB = false, sawA = false;
            Exception[] err = CheckWork.Run(true,
                delegate { a.Set(); sawB = b.WaitOne(5000); },
                delegate { b.Set(); sawA = a.WaitOne(5000); },
                delegate { throw new InvalidOperationException("boom"); });
            T.Check(sawA && sawB, "together: the jobs run at the same time");
            T.Check(err[0] == null && err[1] == null && err[2] is InvalidOperationException, "together: an error stays with its job");
            List<int> order = new List<int>();
            CheckWork.Run(false, delegate { order.Add(1); }, delegate { order.Add(2); });
            T.Check(order.Count == 2 && order[0] == 1 && order[1] == 2, "together: off runs them in order (the demo)");
        }

        static void Caches()
        {
            GroupWeb w = new GroupWeb();
            ScriptCheckApi api = new ScriptCheckApi(w, delegate { return "t"; }, delegate { return "t"; });
            api.Cache = new Dictionary<string, GroupFacts>(StringComparer.OrdinalIgnoreCase);
            GroupFacts g1 = api.Group("11111111-1111-1111-1111-111111111111");
            GroupFacts g2 = api.Group("11111111-1111-1111-1111-111111111111");
            T.Check(w.Reads == 1 && g1.Problem == ScriptCheckApi.GroupGone && ReferenceEquals(g1, g2), "cache: a group is read once per check");
            ScriptCheckApi none = new ScriptCheckApi(w, delegate { return "t"; }, null);
            none.Cache = new Dictionary<string, GroupFacts>();
            none.Group("22222222-2222-2222-2222-222222222222");
            T.Check(none.Cache.Count == 0, "cache: a group not read for want of permission is not kept");

            SetupCheck.TenantIds.Clear();
            int asked = 0;
            Func<string, string> look = delegate (string d) { asked++; return d == "contoso.com" ? Contoso : null; };
            T.Eq(Contoso, SetupCheck.TenantIds.Of("contoso.com", look), "cache: domain looked up");
            T.Eq(Contoso, SetupCheck.TenantIds.Of("CONTOSO.com", look), "cache: second time from the cache");
            T.Eq(1, asked, "cache: one lookup");
            T.Check(SetupCheck.TenantIds.Of("fabrikam.com", look) == null && SetupCheck.TenantIds.Of("fabrikam.com", look) == null && asked == 3, "cache: a failed lookup is tried again");
            T.Eq(Fabrikam, SetupCheck.TenantIds.Of(Fabrikam, null), "cache: an ID is its own");
            SetupCheck.TenantIds.Clear();

            WebSignIn s = SignIns.Get(w, null, "contoso.onmicrosoft.com", "x");
            T.Check(ReferenceEquals(s, SignIns.Get(w, null, "contoso.onmicrosoft.com", "x")), "sign in again: kept before");
            SignIns.Forget(s);
            T.Check(!ReferenceEquals(s, SignIns.Get(w, null, "contoso.onmicrosoft.com", "x")), "sign in again: a new sign-in after Forget");
            SignIns.Clear();
        }
    }
}
