namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;

    // 3.1.4: how one phone is read. No read ahead; the parts arrive in steps; a call Microsoft Graph asks to wait for keeps
    // the other answers; after the wait only the missing parts are asked for, once; the phone opened last goes first.
    public static class V314MobReadTests
    {
        static readonly DateTime Now = V314MobData.Start;

        public static void Run()
        {
            PartsArriveInSteps();
            ReportIsAlone();
            ThrottledCallKeepsTheOthers();
            RetryAsksOnlyForWhatIsMissing();
            OneAttemptPerWait();
            NoLoopWithoutTheClock();
            LongWaitIsLeftToThePerson();
            ReportWaitHoldsOnlyTheReport();
            NewestPhoneFirst();
            UnbegunPhoneIsDropped();
            SleepersAreFew();
            RefreshKeepsWhatIsShown();
            OneGoReadSendsNothingTwice();
            SameCallerTwice();
            CancelStops();
            ConnectionGone();
            OnItsOwnThread();
        }

        static void ConnectionGone()
        {
            V314MobData x = new V314MobData();
            x.Down = true;
            MobileDevice d = V314MobData.Phone("a01", "CON-IPH-0142");
            Seen s = Ask(x, d, false);
            x.Reader.Drain();
            T.Check(s.Ended == 1 && States(s.Last) == "Failed,Failed,Failed,Failed", "gone: every part says it was not read, and the read ends");
            T.Eq(0, x.Reports.Count, "gone: the report is not sent into a connection that is gone");
            T.Check(s.Last.Problems.Count == 3 && s.Last.Problems.TrueForAll(delegate (string p) { return p.Contains("Could not reach"); }), "gone: each line says why");
            int sent = x.Asked.Count;
            for (int i = 0; i < 1000; i++) x.Reader.Step();
            x.Clock = Now.AddSeconds(5);
            Ask(x, d, false);
            x.Reader.Drain();
            T.Eq(sent, x.Asked.Count, "gone: opening the phone again a moment later sends nothing");
            // The connection is back: opening the phone reads it, and the lost connection of before is not held against it.
            x.Down = false;
            x.Clock = Now.AddSeconds(40);
            Seen back = Ask(x, d, false);
            x.Reader.Drain();
            T.Check(States(back.Last) == "Read,Read,Read,Read" && back.Last.Problems.Count == 0 && back.Last.Apps.Count == 2, "gone: when the connection is back the phone is read in full");
        }

        // The reader as the page runs it: on a thread of its own, with the real clock. Graph asks to wait one second for the
        // apps; the read ends by itself after it, with one more call.
        static void OnItsOwnThread()
        {
            V314MobData x = new V314MobData();
            x.Source.Clock = delegate { return DateTime.UtcNow; };
            x.Reader.Clock = delegate { return DateTime.UtcNow; };
            x.Reader.Manual = false;
            x.WaitOnce[V314MobData.Apps] = 1;
            MobileDetail last = null;
            int shots = 0;
            System.Threading.ManualResetEvent ended = new System.Threading.ManualResetEvent(false);
            object gate = new object();
            x.Reader.Ask(V314MobData.Phone("a01", "CON-IPH-0142"), false,
                delegate (MobileDetail d) { lock (gate) { last = d; shots++; } },
                delegate (bool ok) { ended.Set(); });
            bool done = ended.WaitOne(TimeSpan.FromSeconds(20));
            lock (gate)
            {
                T.Check(done && last != null && States(last) == "Read,Read,Read,Read", "thread: the read ends by itself after Graph's wait");
                T.Check(shots >= 4, "thread: the page heard of every step, " + shots + " times");
            }
            T.Eq(5, x.Asked.Count, "thread: five calls (the batch of three, the report, the apps once more)");
            System.Threading.Thread.Sleep(300);
            T.Eq(0, x.Reader.Waiting, "thread: nothing is left to do, and the thread ends");
        }

        sealed class Seen
        {
            public readonly List<MobileDetail> Shots = new List<MobileDetail>();
            public int Ended, Dropped;
            public MobileDetail Last { get { return Shots.Count == 0 ? null : Shots[Shots.Count - 1]; } }
        }

        static Seen Ask(V314MobData x, MobileDevice d, bool refresh)
        {
            Seen s = new Seen();
            x.Reader.Ask(d, refresh, delegate (MobileDetail det) { s.Shots.Add(det); }, delegate (bool ended) { if (ended) s.Ended++; else s.Dropped++; });
            return s;
        }

        static string States(MobileDetail d)
        {
            MobileParts p = d.Parts;
            return p.Compliance.State + "," + p.Profiles.State + "," + p.Apps.State + "," + p.Catalog.State;
        }

        static void PartsArriveInSteps()
        {
            V314MobData x = new V314MobData();
            MobileDevice d = V314MobData.Phone("a01", "CON-IPH-0142");
            Seen s = Ask(x, d, false);
            T.Eq(1, s.Shots.Count, "steps: the page hears at once, before anything is sent");
            T.Eq(0, x.Asked.Count, "steps: nothing was sent yet");
            T.Eq("Reading,Reading,Reading,Reading", States(s.Last), "steps: every part is being read");
            MobileViewModel m = V314MobData.Model(Now, d);
            m.SetDetail(d.Id, s.Last);
            MobileDetailView v = m.Detail(d.Id);
            T.Check(v.Facts.Count >= 4 && v.Sections.Count == 3, "steps: the facts of the phone and its three sections are there from the start");
            foreach (MobileSection sec in v.Sections) T.Check(sec.Reading && sec.Status == MobileViewModel.ReadingText && sec.Open, "steps: " + sec.Key + " says Reading and is open, never an empty panel");

            T.Check(x.Reader.Step(), "steps: the first request");
            T.Eq(1, x.Graph.Batches, "steps: one batch");
            T.Eq(3, x.Asked.Count, "steps: with compliance, profiles and apps in it");
            T.Eq(0, x.Count(V314MobData.Report), "steps: the report is not in it");
            T.Eq("Read,Read,Read,Reading", States(s.Last), "steps: the three answers show; the report is still asked for");
            T.Check(s.Last.Compliance.Count == 1 && s.Last.Profiles.Count == 1 && s.Last.Apps.Count == 2, "steps: with what they hold");
            m.SetDetail(d.Id, s.Last);
            v = m.Detail(d.Id);
            T.Eq("Settings catalog profiles: reading\u2026", V314MobData.Section(v, "profiles").Status, "steps: the profiles section says the Settings catalog profiles are still read");
            T.Eq(1, V314MobData.Section(v, "profiles").Items.Count, "steps: and shows the profiles that came");
            T.Check(V314MobData.Section(v, "apps").Status == "" && V314MobData.Section(v, "apps").Items.Count == 2, "steps: the apps are simply there");
            T.Eq(MobileGroup.Healthy, m.RowOf(d.Id).Group, "steps: the phone keeps its group while it is read");

            T.Check(x.Reader.Step(), "steps: the second request");
            T.Eq(1, x.Count(V314MobData.Report), "steps: the report, alone");
            T.Eq("Read,Read,Read,Read", States(s.Last), "steps: everything is read");
            T.Eq(2, s.Last.Profiles.Count, "steps: the Settings catalog profile is added");
            x.Reader.Drain();
            T.Check(s.Ended == 1 && s.Dropped == 0 && x.Reader.Waiting == 0, "steps: the read ends once");
            T.Eq(4, x.Asked.Count, "steps: four calls in all for a phone with nothing wrong");
            T.Check(s.Last.Problems.Count == 0 && !s.Last.WaitUntilUtc.HasValue, "steps: nothing is missing");
            T.Check(!ReferenceEquals(s.Shots[0], s.Last), "steps: each time the page gets a copy of its own");
        }

        static void ReportIsAlone()
        {
            V314MobData x = new V314MobData();
            x.CallMs = 100;
            MobileDevice d = V314MobData.Phone("a01", "CON-IPH-0142");
            Seen s = Ask(x, d, false);
            x.Reader.Drain();
            T.Eq(1, x.Graph.InnerPosts, "report: in a batch of its own");
            T.Eq(2, x.Graph.Batches, "report: the batch of the phone, and the batch of one that carries the report");
            MobileDiagLine rep = s.Last.Diag.Find(delegate (MobileDiagLine l) { return l.Part == GraphMobileSource.ReportPart; });
            MobileDiagLine apps = s.Last.Diag.Find(delegate (MobileDiagLine l) { return l.Part == "Apps"; });
            T.Check(rep != null && rep.Batch == 1 && rep.Ms == 100, "report: its line says a batch of one and how long it took, " + (rep == null ? "none" : rep.Ms.ToString()));
            T.Check(apps != null && apps.Batch == 3 && apps.Ms == 300, "report: a call of the batch says the size and the time of the batch, " + (apps == null ? "none" : apps.Ms.ToString()));
            string copy = MobileDiag.Copy(s.Last.Diag);
            T.Check(copy.Contains("| 300 ms, in a batch of 3 |") && copy.Contains("| 100 ms, in a batch of 1 |"), "report: Copy diagnostics has both: " + copy);
            T.Check(copy.Contains("| 14:00:00") && !copy.Contains(d.Id) && !copy.Contains("anna"), "report: with the time it was sent, and no id or user");
        }

        static void ThrottledCallKeepsTheOthers()
        {
            V314MobData x = new V314MobData();
            x.WaitFor[V314MobData.Apps] = 40;
            MobileDevice d = V314MobData.Phone("a01", "CON-IPH-0142");
            Seen s = Ask(x, d, false);
            x.Reader.Step();
            T.Eq("Read,Read,Waiting,Reading", States(s.Last), "inner wait: compliance and profiles of the same batch are kept");
            T.Check(s.Last.Compliance.Count == 1 && s.Last.Profiles.Count == 1 && s.Last.Apps.Count == 0, "inner wait: with their answers");
            T.Eq(Now.AddSeconds(40), s.Last.Parts.Apps.WaitUntilUtc.Value, "inner wait: the apps wait exactly as long as Graph said");
            x.Reader.Drain();
            T.Eq("Read,Read,Waiting,Read", States(s.Last), "inner wait: the report is read all the same");
            T.Eq(Now.AddSeconds(40), x.Source.HeldUntil(MobileParts.AppsKey).Value, "inner wait: only the apps endpoint is held");
            T.Check(x.Source.HeldUntil(MobileParts.ComplianceKey) == null && x.Source.HeldUntil(MobileParts.CatalogKey) == null, "inner wait: the other endpoints are not");
            MobileViewModel m = V314MobData.Model(Now, d);
            m.SetDetail(d.Id, s.Last);
            MobileDetailView v = m.Detail(d.Id);
            MobileSection apps = V314MobData.Section(v, "apps");
            T.Eq("Microsoft Graph asked to wait. Reads again at 14:00.", apps.Status, "inner wait: the apps section says so, with the time");
            T.Check(apps.StatusWaits && apps.Open && apps.Items.Count == 0 && apps.Empty == "", "inner wait: it is not called empty or not assigned");
            T.Check(V314MobData.Section(v, "compliance").Items.Count == 1 && V314MobData.Section(v, "compliance").Status == "", "inner wait: compliance shows");
            T.Eq(0, v.Problems.Count, "inner wait: the wait is not said a second time under the lists");
            T.Eq(0, v.Diagnostics.Count, "inner wait: nor in the plain lines");
            T.Check(v.DiagText.Contains("Apps | GET /users/{id}/mobileAppIntentAndStates/{id} | HTTP 429") && v.DiagText.Contains("asked to wait until 14:00"), "inner wait: Copy diagnostics names the call that waits: " + v.DiagText);
            T.Check(s.Ended == 0 && x.Reader.NextDueUtc.HasValue && x.Reader.NextDueUtc.Value == Now.AddSeconds(40), "inner wait: the phone sleeps until Graph's time");
        }

        static void RetryAsksOnlyForWhatIsMissing()
        {
            V314MobData x = new V314MobData();
            x.WaitOnce[V314MobData.Apps] = 40;
            MobileDevice d = V314MobData.Phone("a01", "CON-IPH-0142");
            Seen s = Ask(x, d, false);
            x.Reader.Drain();
            T.Eq(4, x.Asked.Count, "retry: the first round is the batch of three and the report");
            x.Clock = Now.AddSeconds(39);
            T.Check(!x.Reader.Step(), "retry: a second before Graph's time nothing is sent");
            x.Clock = Now.AddSeconds(40);
            int before = x.Asked.Count;
            x.Reader.Drain();
            T.Eq(1, x.Asked.Count - before, "retry: at Graph's time one call is sent");
            T.Check(x.Asked[x.Asked.Count - 1].Contains(V314MobData.Apps + "/"), "retry: for the apps");
            T.Eq(1, x.Count(V314MobData.Compliance), "retry: compliance is not asked for again");
            T.Eq(1, x.Count(V314MobData.Profiles), "retry: nor the profiles");
            T.Eq(1, x.Count(V314MobData.Report), "retry: nor the report");
            T.Eq("Read,Read,Read,Read", States(s.Last), "retry: now everything is read");
            T.Check(s.Last.Apps.Count == 2 && s.Last.Compliance.Count == 1 && s.Last.Profiles.Count == 2, "retry: what was read before is still there, with the apps added");
            T.Check(s.Ended == 1 && s.Last.Problems.Count == 0 && !s.Last.WaitUntilUtc.HasValue, "retry: the read ended clean");
            MobileDiagLine again = s.Last.Diag.FindLast(delegate (MobileDiagLine l) { return l.Part == "Apps"; });
            T.Check(again.Again && again.Ok && MobileDiag.Copy(s.Last.Diag).Contains("second read after the wait"), "retry: the diagnostics say it was the read after the wait");
            // The apps came 40 seconds after the rest: not a minute, so the section says nothing about its time.
            MobileViewModel m = V314MobData.Model(x.Clock, d);
            m.SetDetail(d.Id, s.Last);
            T.Eq("", V314MobData.Section(m.Detail(d.Id), "apps").Status, "retry: a part read within the minute says nothing");
            T.Eq(0, m.Detail(d.Id).Diagnostics.Count, "retry: a wait that ended well leaves no line under the lists");
        }

        // The proof against a loop: Graph asks to wait for the apps every time. One ask, one ask after the wait, and then none,
        // however often the reader is run and however far the clock moves.
        static void OneAttemptPerWait()
        {
            V314MobData x = new V314MobData();
            x.WaitFor[V314MobData.Apps] = 30;
            MobileDevice d = V314MobData.Phone("a01", "CON-IPH-0142");
            Seen s = Ask(x, d, false);
            x.Reader.Drain();
            T.Eq(1, x.Count(V314MobData.Apps), "one attempt: the apps are asked for once");
            for (int i = 0; i < 5000; i++) x.Reader.Step();
            T.Eq(1, x.Count(V314MobData.Apps), "one attempt: 5,000 runs of the reader while Graph's wait runs send nothing");
            x.Clock = Now.AddSeconds(30);
            x.Reader.Drain();
            T.Eq(2, x.Count(V314MobData.Apps), "one attempt: after the wait they are asked for once more");
            T.Eq(1, s.Ended, "one attempt: told to wait again, the read ends");
            T.Check(s.Last.Parts.Apps.State == MobilePartState.Waiting && s.Last.Parts.Apps.Retried, "one attempt: the apps still wait, and the automatic read is used up");
            T.Eq(x.Clock.AddSeconds(30), s.Last.Parts.Apps.WaitUntilUtc.Value, "one attempt: with Graph's new time");
            for (int i = 0; i < 5000; i++) { x.Clock = x.Clock.AddMinutes(1); x.Reader.Step(); }
            T.Eq(2, x.Count(V314MobData.Apps), "one attempt: 5,000 more runs over 83 hours send nothing: there is no third ask");
            T.Eq(5, x.Asked.Count, "one attempt: five calls in all (the batch of three, the report, the apps once more)");
            // The page does not ask by itself either.
            x.Clock = Now.AddSeconds(31);
            MobileViewModel m = V314MobData.Model(x.Clock, d);
            m.SetDetail(d.Id, s.Last);
            m.Tried(d.Id, x.Clock);
            T.Check(!m.ShouldRead(d.Id, x.Clock.AddSeconds(5), false), "one attempt: the page does not read the phone again by itself");
            T.Check(!m.MayReadAgain(d.Id, x.Clock.AddSeconds(5)), "one attempt: a plain read by the person does not go before Graph's time either (MayTryNow is the button)");
            T.Check(m.NotYetText(d.Id, x.Clock.AddSeconds(5)).StartsWith("Microsoft Graph asked to wait.", StringComparison.Ordinal), "one attempt: Refresh this says why not yet");
            T.Check(m.MayReadAgain(d.Id, x.Clock.AddSeconds(40)), "one attempt: after Graph's time the person may");
            T.Eq("Microsoft Graph asked to wait until 14:01. Refresh this reads it now.", V314MobData.Section(m.Detail(d.Id), "apps").Status, "one attempt: the section says what the person can do");
        }

        static void NoLoopWithoutTheClock()
        {
            // Every call is told to wait, and the clock never moves: the reader comes to rest after one round.
            V314MobData x = new V314MobData();
            x.WaitFor["graph.microsoft.com"] = 20;
            MobileDevice d = V314MobData.Phone("a01", "CON-IPH-0142");
            Seen s = Ask(x, d, false);
            int runs = 0;
            while (x.Reader.Step() && runs < 100000) runs++;
            T.Check(runs < 10, "no loop: the reader comes to rest, after " + runs + " steps");
            T.Eq(4, x.Asked.Count, "no loop: each of the four endpoints was asked once (the batch of three and the report)");
            for (int i = 0; i < 87000; i++) x.Reader.Step();
            T.Eq(4, x.Asked.Count, "no loop: 87,000 more runs send nothing while the wait runs");
            T.Eq("Waiting,Waiting,Waiting,Reading", States(s.Shots[1]), "no loop: every part of the batch waits");
            x.Clock = Now.AddSeconds(20);
            x.Reader.Drain();
            for (int i = 0; i < 87000; i++) x.Reader.Step();
            T.Check(x.Asked.Count == 8 && s.Ended == 1, "no loop: after the wait each part is asked for once more and the read ends: " + x.Asked.Count + " calls in all");
            T.Eq(2, x.Count(V314MobData.Report), "no loop: the report twice in all");
            T.Eq(2, x.Count(V314MobData.Compliance), "no loop: compliance twice in all");
            T.Eq(2, x.Count(V314MobData.Apps), "no loop: apps twice in all");
        }

        static void LongWaitIsLeftToThePerson()
        {
            V314MobData x = new V314MobData();
            // (A wait is at most five minutes, the longest TrackVice takes from Retry-After. A wait that long may have been cut,
            // so it is not slept for either.)
            x.WaitFor[V314MobData.Report] = 400;
            MobileDevice d = V314MobData.Phone("a01", "CON-IPH-0142");
            Seen s = Ask(x, d, false);
            x.Reader.Drain();
            T.Check(s.Ended == 1 && x.Reader.NextDueUtc == null, "long wait: more than five minutes are not slept for");
            T.Check(s.Last.Parts.Catalog.State == MobilePartState.Waiting && s.Last.Parts.Catalog.Retried, "long wait: the part says until when and that the person reads again");
            x.Clock = Now.AddSeconds(401);
            x.Reader.Drain();
            T.Eq(1, x.Count(V314MobData.Report), "long wait: nothing is sent by itself afterwards");
            // The person opens the phone again: only the report is asked for.
            x.WaitFor.Clear();
            Seen again = Ask(x, d, false);
            x.Reader.Drain();
            T.Check(x.Count(V314MobData.Report) == 2 && x.Count(V314MobData.Compliance) == 1 && again.Last.Profiles.Count == 2, "long wait: opening the phone again reads only the report");
        }

        static void ReportWaitHoldsOnlyTheReport()
        {
            V314MobData x = new V314MobData();
            x.WaitFor[V314MobData.Report] = 60;
            MobileDevice a = V314MobData.Phone("a01", "CON-IPH-0142"), b = V314MobData.Phone("a02", "CON-IPH-0150");
            Seen sa = Ask(x, a, false);
            x.Reader.Drain();
            T.Eq("Read,Read,Read,Waiting", States(sa.Last), "report wait: the three answers are there and only the report waits");
            MobileViewModel m = V314MobData.Model(Now, a, b);
            m.SetDetail(a.Id, sa.Last);
            MobileSection prof = V314MobData.Section(m.Detail(a.Id), "profiles");
            T.Check(prof.Items.Count == 1 && prof.Status == "Settings catalog profiles: Microsoft Graph asked to wait. Reads again at 14:01.", "report wait: the profiles show, and the section says what waits: " + prof.Status);
            // Another phone meanwhile: its batch goes out, its report is not sent before Graph's time.
            Seen sb = Ask(x, b, false);
            x.Reader.Drain();
            T.Eq("Read,Read,Read,Waiting", States(sb.Last), "report wait: the next phone gets its three answers");
            T.Eq(1, x.Count(V314MobData.Report), "report wait: the report is not asked for again for any phone before the time");
            MobileDiagLine held = sb.Last.Diag.Find(delegate (MobileDiagLine l) { return l.Part == GraphMobileSource.ReportPart; });
            T.Check(held != null && held.NotSent && MobileDiag.Copy(sb.Last.Diag).Contains("| not sent"), "report wait: the diagnostics say it was not sent");
            x.WaitFor.Clear();
            x.Clock = Now.AddSeconds(60);
            x.Reader.Drain();
            T.Eq(3, x.Count(V314MobData.Report), "report wait: after the time each phone asks once");
            T.Check(States(sa.Last) == "Read,Read,Read,Read" && States(sb.Last) == "Read,Read,Read,Read", "report wait: both are read in full");
            T.Eq(1, x.Count(a.Id + V314MobData.Compliance), "report wait: nothing else was asked for again");
            // Read a minute after the rest: the section says when.
            m.SetDetail(a.Id, sa.Last);
            T.Eq("Read 14:01.", V314MobData.Section(m.Detail(a.Id), "profiles").Status, "report wait: a part read later than the rest says when");
        }

        static void NewestPhoneFirst()
        {
            V314MobData x = new V314MobData();
            MobileDevice a = V314MobData.Phone("a01", "CON-IPH-0142"), b = V314MobData.Phone("a02", "CON-IPH-0150");
            Seen sa = Ask(x, a, false);
            x.Reader.Step();
            T.Eq(3, x.CountFor(a), "newest: the first phone has sent its batch");
            Seen sb = Ask(x, b, false);
            x.Reader.Step();
            T.Check(x.CountFor(b) == 3 && x.CountFor(a) == 3, "newest: the next request is for the phone opened last, not the report of the first");
            x.Reader.Step();
            T.Check(x.CountFor(b) == 4 && sb.Ended == 1 && sa.Ended == 0, "newest: the phone opened last is read in full before the first goes on");
            T.Eq("Read,Read,Read,Read", States(sb.Last), "newest: and shows in full");
            x.Reader.Drain();
            T.Check(x.CountFor(a) == 4 && sa.Ended == 1 && States(sa.Last) == "Read,Read,Read,Read", "newest: then the first is finished, with one request and nothing asked twice");
            T.Eq(8, x.Asked.Count, "newest: eight calls for two phones");
            // Opening the first again while the second is read puts the first in front again.
            x = new V314MobData();
            Ask(x, a, false);
            x.Reader.Step();
            Ask(x, b, false);
            x.Reader.Step();
            Seen back = Ask(x, a, false);
            T.Check(back.Shots.Count == 1 && back.Last.Compliance.Count == 1, "newest: a phone opened again hears at once what is there");
            x.Reader.Step();
            T.Eq(4, x.CountFor(a), "newest: and is the next to be read on");
        }

        static void UnbegunPhoneIsDropped()
        {
            V314MobData x = new V314MobData();
            MobileDevice a = V314MobData.Phone("a01", "CON-IPH-0142"), b = V314MobData.Phone("a02", "CON-IPH-0150"), c = V314MobData.Phone("a03", "CON-IPH-0151");
            Seen sa = Ask(x, a, false);
            Seen sb = Ask(x, b, false);
            Seen sc = Ask(x, c, false);
            T.Check(sa.Dropped == 1 && sb.Dropped == 1 && sc.Dropped == 0, "dropped: phones the person moved past before anything was sent are let go");
            x.Reader.Drain();
            T.Check(x.CountFor(a) == 0 && x.CountFor(b) == 0 && x.CountFor(c) == 4, "dropped: only the phone the person stopped at is read");
            // The page reads a dropped phone when it is opened again, at once.
            MobileViewModel m = V314MobData.Model(Now, a, b, c);
            m.SetDetail(a.Id, sa.Last);
            m.Tried(a.Id, Now);
            T.Check(!m.DetailIsFresh(a.Id, Now.AddSeconds(2)) && m.MayReadAgain(a.Id, Now.AddSeconds(2)) && m.ShouldRead(a.Id, Now.AddSeconds(2), false), "dropped: its read is not ended, so opening it again reads it");
            Seen again = Ask(x, a, false);
            x.Reader.Drain();
            T.Check(x.CountFor(a) == 4 && again.Ended == 1 && States(again.Last) == "Read,Read,Read,Read", "dropped: and it is read in full then");
        }

        static void SleepersAreFew()
        {
            // The apps endpoint waits. The person clicks through six phones: each sleeps for the apps, but only the newest three
            // are read by themselves when the wait ends.
            V314MobData x = new V314MobData();
            x.WaitFor[V314MobData.Apps] = 60;
            List<Seen> seen = new List<Seen>();
            for (int i = 1; i <= 6; i++)
            {
                seen.Add(Ask(x, V314MobData.Phone("a0" + i, "CON-IPH-020" + i), false));
                x.Reader.Drain();
            }
            T.Eq(1, x.Count(V314MobData.Apps), "sleepers: the endpoint that waits is asked once, not once a phone");
            T.Eq(MobileReader.MaxSleeping, x.Reader.Waiting, "sleepers: at most three phones sleep for the read after the wait");
            T.Check(seen[0].Ended == 1 && seen[0].Last.Parts.Apps.Retried && seen[5].Ended == 0, "sleepers: an older one ends as it is and says the person reads again");
            x.WaitFor.Clear();
            x.Clock = Now.AddSeconds(60);
            x.Reader.Drain();
            T.Eq(1 + MobileReader.MaxSleeping, x.Count(V314MobData.Apps), "sleepers: when the wait ends three calls go out, not six");
        }

        static void RefreshKeepsWhatIsShown()
        {
            V314MobData x = new V314MobData();
            MobileDevice d = V314MobData.Phone("a01", "CON-IPH-0142");
            Ask(x, d, false);
            x.Reader.Drain();
            // Within 30 seconds a refresh reads nothing: a held key cannot hammer Intune.
            x.Clock = Now.AddSeconds(10);
            Seen soon = Ask(x, d, true);
            x.Reader.Drain();
            T.Check(x.Asked.Count == 4 && soon.Ended == 1 && soon.Last.Apps.Count == 2, "refresh: within 30 seconds nothing is sent and what is there is given");
            // Later a refresh asks for everything, and what was read stays shown until its new answer is there.
            x.Clock = Now.AddMinutes(3);
            x.WaitFor[V314MobData.Apps] = 30;
            Seen s = Ask(x, d, true);
            T.Check(s.Shots[0].Apps.Count == 2 && s.Shots[0].Parts.Apps.State == MobilePartState.Reading && s.Shots[0].Parts.Apps.Has, "refresh: the apps stay shown while they are read again");
            MobileViewModel m = V314MobData.Model(x.Clock, d);
            m.SetDetail(d.Id, s.Shots[0]);
            MobileSection apps = V314MobData.Section(m.Detail(d.Id), "apps");
            T.Check(apps.Items.Count == 2 && apps.Status == MobileViewModel.ReadingAgainText && !apps.Reading, "refresh: the section shows them and says Reading again");
            T.Eq(MobileGroup.Healthy, m.RowOf(d.Id).Group, "refresh: the phone is still judged on what is shown");
            x.Reader.Drain();
            T.Check(s.Last.Apps.Count == 2 && s.Last.Parts.Apps.State == MobilePartState.Waiting, "refresh: told to wait, the apps read before are kept");
            m.SetDetail(d.Id, s.Last);
            apps = V314MobData.Section(m.Detail(d.Id), "apps");
            T.Eq("Shown as read 14:00. Microsoft Graph asked to wait. Reads again at 14:03.", apps.Status, "refresh: the section says how old they are and when they are read again");
            T.Eq(2, apps.Items.Count, "refresh: and shows them");
            // Not refreshed and not old: opening the phone again sends nothing.
            x = new V314MobData();
            Ask(x, d, false);
            x.Reader.Drain();
            x.Clock = Now.AddMinutes(5);
            Seen open = Ask(x, d, false);
            x.Reader.Drain();
            T.Check(x.Asked.Count == 4 && open.Ended == 1 && open.Last.Apps.Count == 2, "refresh: a phone read five minutes ago is shown from memory");
            x.Clock = Now.AddMinutes(11);
            Ask(x, d, false);
            x.Reader.Drain();
            T.Eq(8, x.Asked.Count, "refresh: after ten minutes it is read anew");
        }

        static void OneGoReadSendsNothingTwice()
        {
            // The read in one call (not the page): every step once, no wait, no second ask.
            V314MobData x = new V314MobData();
            x.WaitFor[V314MobData.Apps] = 30;
            MobileDetail d = x.Source.ReadDetail(V314MobData.Phone("a01", "CON-IPH-0142"));
            T.Eq(4, x.Asked.Count, "one go: the batch of three and the report");
            T.Check(d.Problems.Count == 1 && d.Problems[0] == "App status not read: Microsoft Graph asked to wait. Reads again at " + Now.AddSeconds(30).ToLocalTime().ToString("HH:mm") + ".", "one go: the line of the part that waits");
            T.Check(d.WaitUntilUtc == Now.AddSeconds(30) && d.Compliance.Count == 1 && d.Profiles.Count == 2, "one go: the rest is read");
        }

        static void SameCallerTwice()
        {
            V314MobData x = new V314MobData();
            MobileDevice d = V314MobData.Phone("a01", "CON-IPH-0142");
            Seen one = Ask(x, d, false);
            Seen two = Ask(x, d, false);
            x.Reader.Drain();
            T.Eq(4, x.Asked.Count, "twice: a phone asked for twice is read once");
            T.Check(one.Ended == 1 && two.Ended == 1 && two.Last.Apps.Count == 2, "twice: and both hear of it");
        }

        static void CancelStops()
        {
            V314MobData x = new V314MobData();
            x.WaitFor[V314MobData.Apps] = 30;
            MobileDevice d = V314MobData.Phone("a01", "CON-IPH-0142");
            Seen s = Ask(x, d, false);
            x.Reader.Drain();
            int shots = s.Shots.Count;
            x.Reader.CancelAll();
            x.Clock = Now.AddSeconds(31);
            x.Reader.Drain();
            T.Check(x.Count(V314MobData.Apps) == 1 && s.Shots.Count == shots && x.Reader.Waiting == 0, "cancel: leaving the page ends the sleep, and nothing is read behind it");
            // Coming back reads what is missing, once.
            x.WaitFor.Clear();
            Seen back = Ask(x, d, false);
            x.Reader.Drain();
            T.Check(x.Count(V314MobData.Apps) == 2 && x.Count(V314MobData.Compliance) == 1 && States(back.Last) == "Read,Read,Read,Read", "cancel: coming back reads only the apps");
            x.Reader.Clear();
            T.Check(x.Reader.Kept(d.Id) == null, "cancel: sign-out forgets what was read");
        }
    }
}
