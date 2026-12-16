namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;

    // 3.0.1 section 4: real waiting time, no "for 0 s", no "100 %" while waiting, the time off of a restart that never started.
    public static class V301TimeTests
    {
        static readonly DateTime T0 = V301Data.T0;

        static Obs Obs(string key, double sec, State st, int? percent, bool newAttempt)
        {
            Obs o = new Obs();
            o.TimeUtc = T0.AddSeconds(sec);
            o.Source = "Office CSP";
            o.ItemKey = key;
            o.ItemName = "Microsoft 365 Apps";
            o.ItemKind = Kinds.Office;
            o.PhaseKey = Phases.DeviceSetup;
            o.State = st;
            o.Percent = percent;
            o.NewAttempt = newAttempt;
            o.Text = "x";
            return o;
        }

        static Item Office(State st, int? percent, DateTime start)
        {
            Item i = new Item();
            i.Key = "office:" + V301Data.PolicyId;
            i.Name = "Microsoft 365 Apps for enterprise";
            i.Kind = Kinds.Office;
            i.PhaseKey = Phases.DeviceSetup;
            i.State = st;
            i.StateUtc = start;
            i.Percent = percent;
            i.FirstUtc = i.LastUtc = start;
            i.StartUtc = start;
            Attempt a = new Attempt();
            a.Index = 1;
            a.StartUtc = start;
            a.State = st;
            i.Attempts.Add(a);
            return i;
        }

        static Item Restart(DateTime from, DateTime? to)
        {
            Item r = new Item();
            r.Key = "restart:1";
            r.Name = "Restart";
            r.Kind = Kinds.Restart;
            r.PhaseKey = Phases.Restarts;
            r.StartUtc = from;
            r.FirstUtc = r.LastUtc = from;
            r.State = to.HasValue ? State.Succeeded : State.Installing;
            r.StateUtc = to ?? from;
            if (to.HasValue) { r.EndUtc = to; r.LastUtc = to.Value; }
            return r;
        }

        static void Event(Item i, DateTime t)
        {
            TEvent e = new TEvent();
            e.TimeUtc = t;
            e.Source = "Office CSP";
            e.Text = "Office CSP: still waiting";
            e.ItemKey = i.Key;
            i.Events.Add(e);
        }

        public static void Run()
        {
            Percent();
            Text();
            OpenRestart();
            Waiting();
            Guard();
            Rows();
        }

        static void Percent()
        {
            // 100 % from an earlier success does not stay when the item is reported as running again.
            Session s = new Session();
            Tracker t = new Tracker(s);
            string key = "office:" + V301Data.PolicyId;
            t.ApplyAll(new List<Obs> { Obs(key, 0, State.Installing, 40, true), Obs(key, 60, State.Succeeded, null, false) });
            Item i = s.Find(key);
            T.Eq(100, i.Percent ?? -1, "done shows 100");
            t.ApplyAll(new List<Obs> { Obs(key, 3600, State.Installing, null, false) });
            T.Check(i.Percent == null, "reported as running again without a new attempt: no percent left");
            T.Eq("Installing", WatchHead.Chip(i), "the chip is not Installing 100 %");
            t.ApplyAll(new List<Obs> { Obs(key, 3700, State.Installing, 30, false) });
            T.Eq("Installing 30 %", WatchHead.Chip(i), "a real percent shows");

            // A restart-needed item that runs again as well.
            Session s2 = new Session();
            Tracker t2 = new Tracker(s2);
            Obs w = Obs(key, 0, State.Succeeded, null, true);
            w.Reboot = true;
            t2.ApplyAll(new List<Obs> { w });
            Item i2 = s2.Find(key);
            T.Eq(State.WaitingReboot, i2.State, "restart needed");
            t2.ApplyAll(new List<Obs> { Obs(key, 3600, State.Pending, null, false) });
            T.Check(i2.Percent == null, "waiting again: no percent");

            // The chip and the clock.
            Item o = Office(State.Installing, 100, T0);
            T.Check(!ItemClock.ShowPercent(o), "Installing 100 % is not progress");
            T.Eq("Installing", WatchHead.Chip(o), "no 100 % in the chip");
            o.Percent = 0;
            T.Check(!ItemClock.ShowPercent(o), "0 % is not progress either");
            o.Percent = 45;
            T.Check(ItemClock.ShowPercent(o) && WatchHead.Chip(o) == "Installing 45 %" && ItemClock.ChipPercent(o) == "45 %", "45 % is");
            o.State = State.Downloading;
            T.Check(ItemClock.ShowPercent(o), "a download shows its percent");
            o.State = State.Detecting;
            T.Check(!ItemClock.ShowPercent(o), "detecting shows none");
            o.State = State.Installing;
            o.Verdict = new Verdict();
            o.Verdict.State = State.Installing;
            T.Check(!ItemClock.ShowPercent(o), "never with a verdict");
            T.Check(!ItemClock.ShowPercent(null) && !ItemClock.ShowPercent(new Item()), "nothing to show");
        }

        static void Text()
        {
            DateTime now = T0.AddMinutes(2);
            Item i = Office(State.Installing, 100, T0);
            Session s = V301ScriptTests.Sess(Modes.Live, i);
            WatchHead.Explain e = WatchHead.Of(s, i, now);
            T.Eq("Installing for 2 min.", e.What, "installing: no 100 % and no 0 s");
            i.Percent = 40;
            T.Eq("Installing, 40 %, for 2 min.", WatchHead.Of(s, i, now).What, "installing with a real percent");

            // An item that started a moment ago says so in seconds.
            T.Eq("Installing for 30 s.", WatchHead.Of(s, i, T0.AddSeconds(30)).What.Replace(", 40 %,", ""), "seconds");

            // Old agent: eleven hours, no retries in the data.
            Item old = Office(State.Installing, 100, T0);
            Session so = V301ScriptTests.Sess(Modes.Live, old);
            DateTime late = T0.AddHours(11);
            string what = WatchHead.Of(so, old, late).What;
            T.Check(what.StartsWith("Installing for 11 h"), "old agent: the clock says Installing for 11 h");
            T.Check(what.Contains("Agents before 3.0.1 do not send the Office CSP retries"), "old agent: and why it is not known");
            V301Data.Info(old, InfoKeys.OfficeCspTries, "12");
            T.Check(!WatchHead.Of(so, old, late).What.Contains("Agents before 3.0.1"), "a new agent: no such words");
            Item young = Office(State.Installing, null, T0);
            T.Check(!WatchHead.Of(V301ScriptTests.Sess(Modes.Live, young), young, T0.AddMinutes(5)).What.Contains("Agents before"), "five minutes: no words yet");

            // A verdict gives the words; the waiting sentence follows.
            Item w = Office(State.Pending, null, T0);
            Verdict v = new Verdict();
            v.Code = VerdictCodes.InstalledWaiting;
            v.State = State.Pending;
            v.Chip = "Installed · Intune waiting";
            v.Sub = "installed · Intune waiting";
            v.What = "Microsoft 365 Apps 16.0.20625.20232 is installed.";
            v.Why = "The channel changes with the next update.";
            v.Todo = "Wait.";
            v.Level = WatchHead.Warn;
            v.WaitingSinceUtc = T0.AddMinutes(5);
            w.Verdict = v;
            DateTime n = new DateTime(2026, 12, 16, 9, 7, 0, DateTimeKind.Utc);
            WatchHead.Explain ev = WatchHead.Of(V301ScriptTests.Sess(Modes.Live, w), w, n);
            T.Check(ev.What.StartsWith("Microsoft 365 Apps 16.0.20625.20232 is installed. The channel changes with the next update."), "explain: what and why of the verdict");
            T.Check(ev.What.EndsWith("Waiting for 11 h 02 min, since " + Txt.LocalTime(T0.AddMinutes(5)).Substring(0, 5) + "."), "explain: the waiting sentence");
            T.Eq("Wait.", ev.Todo, "explain: what to do from the verdict");
            T.Eq("Installed · Intune waiting", WatchHead.Chip(w), "chip of the verdict");
            T.Eq(WatchHead.Warn, WatchHead.ChipLevel(w), "level of the verdict");
            T.Check(WatchHead.Sub(w, n).EndsWith("installed · Intune waiting"), "sub line of the verdict");

            // A verdict that no longer fits the state is not used.
            w.State = State.Installing;
            T.Eq("Installing", WatchHead.Chip(w), "a verdict of another state is not shown");
        }

        static void OpenRestart()
        {
            DateTime off = T0.AddMinutes(-30);
            Item r = Restart(off, null);
            Item o = Office(State.Installing, null, T0);
            DateTime now = T0.AddHours(11).AddMinutes(22);
            for (int k = 0; k <= 11; k++) Event(o, T0.AddHours(k));
            Event(o, now);
            Session s = V301ScriptTests.Sess(Modes.Live, r, o);
            OffTime.Mark(s);
            List<OffSpan> spans = OffTime.Spans(s);
            T.Eq(1, spans.Count, "one span");
            T.Check(spans[0].ToUtc.HasValue && spans[0].ToUtc.Value == T0, "the span ends at the first event of another item");
            TimeSpan? d = o.Duration(now);
            T.Check(d.HasValue && d.Value > TimeSpan.FromHours(10), "active time of the Office item is more than 10 h, not 0 s");
            T.Check(ItemClock.Running(o, now).StartsWith("11 h"), "the clock says 11 h");
            string el = OffTime.Elapsed(s, now);
            T.Check(el.EndsWith("off 30 min"), "the off time of the hero ends at the first event: " + el);
            T.Check(!OffTime.OffSince(s).HasValue, "the device is not off");

            // The upload of an agent proves it too.
            Item r2 = Restart(off, null);
            Item o2 = Office(State.Installing, null, T0);
            Session s2 = V301ScriptTests.Sess(Modes.Agent, r2, o2);
            s2.SavedUtc = off.AddHours(2);
            List<OffSpan> sp2 = OffTime.Spans(s2);
            T.Check(sp2.Count == 1 && sp2[0].ToUtc.HasValue && sp2[0].ToUtc.Value == s2.SavedUtc, "the span ends at the upload of the agent");

            // A restart in progress: the agent uploaded a minute after it, no other news. The device is going down.
            Item r3 = Restart(off, null);
            Item o3 = Office(State.Installing, null, T0.AddHours(-1));
            Session s3 = V301ScriptTests.Sess(Modes.Agent, r3, o3);
            s3.SavedUtc = off.AddSeconds(40);
            Event(o3, off.AddSeconds(30));
            List<OffSpan> sp3 = OffTime.Spans(s3);
            T.Check(sp3.Count == 1 && !sp3[0].ToUtc.HasValue, "events within a minute and an early upload do not close it");
            T.Check(OffTime.OffSince(s3).HasValue, "the device is off since the restart");

            // A restart that has a start of Windows is as before.
            Item r4 = Restart(off, off.AddMinutes(20));
            Item o4 = Office(State.Installing, null, T0);
            Event(o4, off.AddMinutes(25));
            List<OffSpan> sp4 = OffTime.Spans(V301ScriptTests.Sess(Modes.Live, r4, o4));
            T.Check(sp4.Count == 1 && sp4[0].ToUtc.Value == off.AddMinutes(20), "a closed restart keeps its end");
        }

        static void Waiting()
        {
            Item w = Office(State.Pending, null, T0);
            Verdict v = new Verdict();
            v.State = State.Pending;
            v.WaitingSinceUtc = T0.AddMinutes(5);
            w.Verdict = v;
            DateTime now = new DateTime(2026, 12, 16, 9, 7, 0, DateTimeKind.Utc);
            T.Eq("waiting 11 h 02 min", ItemClock.Waiting(w, v, now), "waiting on the wall clock");
            T.Eq("11 h 02 min", ItemClock.TimeText(w, now), "the cell holds the time");
            T.Eq("11 h 02 min", ItemClock.ListTime(w, now), "and the classic cell");
            T.Eq("11 h 02 min", WatchHead.Time(w, now), "and the row");

            // The device was off for 33 min of it.
            Item r = Restart(T0.AddHours(1), T0.AddHours(1).AddMinutes(33));
            Session s = V301ScriptTests.Sess(Modes.Live, r, w);
            OffTime.Mark(s);
            T.Eq("waiting 11 h 02 min (device off 33 min of it)", ItemClock.Waiting(w, v, now), "off time named apart");

            // Without a verdict: from the last attempt.
            Item p = Office(State.Pending, null, T0);
            T.Eq("waiting 9 h 12 min", ItemClock.Waiting(p, null, now.AddMinutes(-115)), "from the attempt");
            Item none = new Item();
            none.State = State.Pending;
            T.Check(ItemClock.Waiting(none, null, now) == null && ItemClock.TimeText(none, now) == null, "nothing to count from");
            T.Eq("–", WatchHead.Time(none, now), "a dash");
            T.Check(ItemClock.Waiting(Office(State.Installing, null, T0), null, now) == null, "an active item does not wait");
            T.Check(ItemClock.Waiting(w, v, T0) == null, "no time before it began");
            Item ex = Office(State.Pending, null, T0);
            ex.Expected = true;
            T.Check(ItemClock.TimeText(ex, now) == null, "an expected item has no time");

            // The pane signature moves with the clock for an item that waits.
            w.Verdict = v;
            T.Check(DetailClock.Stamp(w, now) != DetailClock.Stamp(w, now.AddMinutes(1)), "the pane is built again while it waits");
        }

        static void Guard()
        {
            // The time off covers all of it: the wall time shows, never 0 s.
            Item i = Office(State.Installing, null, T0);
            OffSpans off = new OffSpans();
            OffSpan o = new OffSpan();
            o.FromUtc = T0.AddHours(-1);
            o.ToUtc = T0.AddHours(5);
            o.ItemKey = "x";
            off.List.Add(o);
            i.Off = off;
            DateTime now = T0.AddHours(2);
            T.Check(i.Duration(now).Value < TimeSpan.FromSeconds(1), "the item itself has nothing left");
            T.Eq("2 h 00 min", ItemClock.Running(i, now), "the clock shows the wall time instead of 0 s");
            T.Eq("2 h 00 min", ItemClock.Running(i, now), "same again");
            // Under a minute of wall time it stays as it is.
            T.Eq("0 s", ItemClock.Running(i, T0.AddSeconds(20)), "a start 20 s ago is 0 s");
            // A restart item is left alone.
            Item r = Restart(T0, T0.AddMinutes(20));
            r.Off = off;
            T.Check(ItemClock.Running(r, T0.AddHours(1)) != null, "a restart item has its own time");
            T.Check(ItemClock.Running(null, T0) == null && ItemClock.Running(new Item(), T0) == null, "nothing to show");
        }

        static void Rows()
        {
            Item d = V301Data.Script("Set time zone", new object[] { 0, 3, State.Succeeded, 0, "Device" }, new object[] { 310, 9, State.Failed, null, "User" });
            Session s = V301ScriptTests.Sess(Modes.Intune, d);
            Finder.Run(s, T0.AddMinutes(30), false);
            WatchHead.ItemRow row = WatchHead.Row(d, T0.AddMinutes(30));
            T.Eq("Done", row.Chip, "row: chip Done");
            T.Eq("Script · finished: success · note", row.Sub, "row: the note in the sub line");
            T.Eq(WatchHead.Good, row.Level, "row: good");
            T.Check(!row.Failed, "row: not failed");
            WatchHead.Explain e = WatchHead.Of(s, d, T0.AddMinutes(30));
            T.Check(e.What.Contains("reported that run as failed") && e.Todo.Contains("Nothing is needed"), "explain: from the verdict");
            T.Check(!e.Bad, "explain: not bad");
            T.Eq("Reported failed", WatchHead.AttemptState(d, d.Attempts[1]), "attempt list: the run that was reported failed");
            T.Eq("Done", WatchHead.AttemptState(d, d.Attempts[0]), "attempt list: the first run");

            Item f = V301Data.Script("Client setup", new object[] { 0, 9, State.Failed, 0, "Device" });
            Session sf = V301ScriptTests.Sess(Modes.Intune, f);
            Finder.Run(sf, T0.AddMinutes(30), false);
            WatchHead.ItemRow fr = WatchHead.Row(f, T0.AddMinutes(30));
            T.Check(fr.Failed && fr.Chip == "Failed" && fr.Level == WatchHead.Bad, "row: a failed report with no error is Failed");
            T.Eq("Script · finished: failed", fr.Sub, "row: sub of a failure");
            T.Check(WatchHead.Of(sf, f, T0).What.Contains("PowerShell exited with 0") && WatchHead.Of(sf, f, T0).Bad, "explain: a failure says what PowerShell did");
            T.Eq("Reported failed", WatchHead.AttemptState(f, f.Attempts[0]), "attempt list: failed with exit 0");

            // The signature changes with the verdict.
            V3WatchState w = new V3WatchState();
            w.S = s;
            w.NowUtc = T0;
            string sig = WatchHead.Signature(w);
            d.Verdict = null;
            T.Check(sig != WatchHead.Signature(w), "the signature has the verdict");
        }
    }
}
