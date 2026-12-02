namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.IO;
    using System.Threading;

    // The viewer's speed work: what runs away from the window's thread, what is skipped, and time budgets for the hot paths.
    public static class ViewerSpeedTests
    {
        public static void Run()
        {
            HistoryReadsAway();
            HistorySavesCoalesce();
            HistorySaveFailsMarksDirty();
            Trace();
            SetupBarSkipsSteps();
            StateParse();
            Idle();
        }

        static void Idle()
        {
            T.Check(UiIdle.Animate(true, true, false), "idle: spinners turn while something runs and the window shows");
            T.Check(!UiIdle.Animate(true, true, true), "idle: no spinners in a minimised window");
            T.Check(!UiIdle.Animate(true, false, false), "idle: no spinners in a hidden window");
            T.Check(!UiIdle.Animate(false, true, false), "idle: no spinners when nothing runs");
            T.Check(UiIdle.DrawClocks(true, 3, true, false), "idle: clocks move while watching what runs");
            T.Check(!UiIdle.DrawClocks(true, 3, true, true) && !UiIdle.DrawClocks(true, 0, true, false) && !UiIdle.DrawClocks(false, 3, true, false), "idle: clocks rest when minimised, nothing runs or not watching");
            Session s = BenchSession(50, 0);
            T.Check(UiIdle.AnyActive(s.OrderedPhases), "idle: a running item is found");
            foreach (Item i in s.Items) if (States.IsActive(i.State)) i.State = State.Succeeded;
            T.Check(!UiIdle.AnyActive(s.OrderedPhases) && !UiIdle.AnyActive(null), "idle: nothing runs");
        }

        // A session like a big customer's, smaller: every 40th item runs.
        public static Session BenchSession(int items, int events)
        {
            Session s = new Session();
            s.Computer = "PC1";
            Phase ph = new Phase();
            ph.Key = Phases.IntuneApps;
            ph.Name = "Apps";
            s.Phases.Add(ph);
            DateTime t0 = new DateTime(2026, 12, 1, 8, 0, 0, DateTimeKind.Utc);
            for (int k = 0; k < items; k++)
            {
                Item i = new Item();
                i.Key = "app-" + k;
                i.Name = "App " + k;
                i.Kind = Kinds.Win32App;
                i.PhaseKey = ph.Key;
                i.Order = k;
                i.FirstUtc = t0.AddSeconds(k);
                i.StartUtc = i.FirstUtc;
                i.LastUtc = i.FirstUtc.AddMinutes(1);
                i.State = k % 40 == 0 ? State.Installing : State.Succeeded;
                if (i.State == State.Succeeded) i.EndUtc = i.LastUtc;
                s.Items.Add(i);
            }
            for (int e = 0; e < events; e++)
            {
                TEvent ev = new TEvent();
                ev.ItemKey = "app-" + (e % Math.Max(1, items));
                ev.TimeUtc = t0.AddMilliseconds(e * 100.0);
                ev.Source = "AppWorkload.log";
                ev.Text = "Event " + e;
                ev.Seq = e;
                s.Events.Add(ev);
            }
            s.Rebuild();
            return s;
        }
        static void StateParse()
        {
            List<string> inputs = new List<string> { null, "", " ", "1", "6", "-1", "succeeded", "SUCCEEDED", " Succeeded", "Succeeded ", "Succeeded,Failed",
                "Failed, Succeeded", "0x1", "Unknown", "NotApplicable", "Not applicable", "WaitingReboot\0", "Installing\u0000", "State.Failed", "\u00c5" };
            foreach (State v in Enum.GetValues(typeof(State))) inputs.Add(v.ToString());
            foreach (string i in inputs) T.Eq(States.ParseSlow(i), States.Parse(i), "state parse: same as before for '" + i + "'");
            Item it = new Item();
            it.State = State.Detecting;
            T.Eq(State.Detecting, it.State, "state parse: an item keeps its state");
            Stopwatch w = Stopwatch.StartNew();
            int n = 0;
            for (int k = 0; k < 200000; k++) if (States.Parse(k % 2 == 0 ? "Installing" : "Nonsense") == State.Installing) n++;
            long fast = w.ElapsedMilliseconds;
            w.Restart();
            for (int k = 0; k < 200000; k++) if (States.ParseSlow(k % 2 == 0 ? "Installing" : "Nonsense") == State.Installing) n++;
            long slow = w.ElapsedMilliseconds;
            Console.WriteLine("speed: 200,000 state parses " + fast + " ms, before " + slow + " ms");
            T.Check(n == 200000 && fast < 2000, "state parse: 200,000 parses within 2 s (" + fast + " ms)");
        }

        static void HistoryReadsAway()
        {
            int reads = 0;
            ManualResetEvent go = new ManualResetEvent(false);
            HistoryLoader l = new HistoryLoader(delegate { Interlocked.Increment(ref reads); go.WaitOne(5000); return null; }, delegate (string j) { return true; });
            T.Check(!l.Ready && l.Loaded == null, "history: nothing before the read");
            ManualResetEvent done = new ManualResetEvent(false);
            Stopwatch w = Stopwatch.StartNew();
            l.Start(delegate { done.Set(); });
            l.Start(delegate { done.Set(); });
            T.Check(w.ElapsedMilliseconds < 1000, "history: Start does not wait for the read");
            T.Check(!l.Ready, "history: not ready while the read runs");
            go.Set();
            T.Check(done.WaitOne(5000), "history: done is called");
            T.Check(l.Ready && l.Loaded != null, "history: a read that gives nothing is an empty history");
            T.Eq(1, reads, "history: read once however often Start is called");
            HistoryLoader bad = new HistoryLoader(delegate { throw new IOException("x"); }, delegate (string j) { return true; });
            bad.Read(null);
            T.Check(bad.Ready && bad.Loaded != null && bad.Loaded.Count == 0, "history: a read that throws is an empty history");
        }

        static void HistorySavesCoalesce()
        {
            int writes = 0;
            ManualResetEvent gate = new ManualResetEvent(false);
            List<string> written = new List<string>();
            HistoryLoader l = new HistoryLoader(delegate { return new DeploymentHistory(); }, delegate (string j)
            {
                gate.WaitOne(5000);
                lock (written) written.Add(j);
                Interlocked.Increment(ref writes);
                return true;
            });
            DeploymentHistory h = new DeploymentHistory();
            l.Save(h, null);
            T.Eq(0, writes, "history save: nothing written when nothing changed");
            h.Dirty = true;
            l.Save(h, null);
            T.Check(!h.Dirty, "history save: dirty is taken at once");
            T.Check(!l.WaitSaved(50), "history save: a write is in progress");
            for (int k = 0; k < 5; k++) { h.Dirty = true; l.Save(h, null); }
            gate.Set();
            T.Check(l.WaitSaved(5000), "history save: done");
            T.Eq(2, writes, "history save: changes during a write are written once after it");
            T.Check(written.Count == 2 && written[1].Contains(DeploymentHistory.DocKind), "history save: the history is written as json");
        }

        static void HistorySaveFailsMarksDirty()
        {
            HistoryLoader l = new HistoryLoader(delegate { return null; }, delegate (string j) { return false; });
            DeploymentHistory h = new DeploymentHistory();
            h.Dirty = true;
            ManualResetEvent failed = new ManualResetEvent(false);
            l.Save(h, delegate { failed.Set(); });
            T.Check(failed.WaitOne(5000), "history save: a failed write is reported, so it is tried again later");
            T.Check(l.WaitSaved(5000), "history save: idle after a failed write");
        }

        static void Trace()
        {
            string p = Path.Combine(Path.GetTempPath(), "tv-trace-" + Guid.NewGuid().ToString("N") + ".txt");
            try
            {
                StartTrace.Stop();
                StartTrace.Mark("off");
                T.Check(!StartTrace.On && !StartTrace.Has("off"), "trace: off unless started");
                StartTrace.Start(p, 100);
                StartTrace.Mark("a");
                StartTrace.Once("b");
                StartTrace.Once("b");
                StartTrace.Count("reads");
                StartTrace.Count("reads");
                for (int k = 0; k < StartTrace.MaxMarks + 50; k++) StartTrace.Mark("loop");
                StartTrace.Write();
                string t = File.ReadAllText(p);
                T.Check(t.Contains(" ms  a") && t.Contains("count reads = 2"), "trace: marks and counters written");
                T.Eq(1, t.Split(new string[] { " ms  b" }, StringSplitOptions.None).Length - 1, "trace: Once marks once");
                T.Check(t.Split('\n').Length < StartTrace.MaxMarks + 10, "trace: marks are capped");
                T.Check(StartTrace.Now >= 100, "trace: counts from the start of the process");
            }
            finally
            {
                StartTrace.Stop();
                try { File.Delete(p); } catch (Exception) { }
            }
        }

        sealed class CountingFacts : ISetupFacts
        {
            public int Storage, Customer;
            public bool StorageReady { get { Storage++; return true; } }
            public bool CustomerMade { get { Customer++; return false; } }
            public bool UploadSeen { get { return false; } }
            public bool ListOpened { get { return false; } }
        }

        static void SetupBarSkipsSteps()
        {
            T.Check(!GettingStarted.MayShowBar(null, false), "setup bar: no audience, no bar");
            T.Check(!GettingStarted.MayShowBar(GettingStarted.Customers, true), "setup bar: hidden, no bar");
            T.Check(GettingStarted.MayShowBar(GettingStarted.Own, false), "setup bar: may show for own");
            CountingFacts f = new CountingFacts();
            List<SetupStep> steps = GettingStarted.Steps(GettingStarted.Customers, f);
            T.Eq(1, f.Storage, "setup steps: storage looked at once");
            T.Eq(1, f.Customer, "setup steps: customers looked at once");
            T.Check(GettingStarted.ShowBar(GettingStarted.Customers, false, steps) && !GettingStarted.ShowBar(null, false, steps), "setup bar: ShowBar as before");
        }
    }
}
