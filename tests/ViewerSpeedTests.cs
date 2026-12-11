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
            PathsNotTouchedOnTheWindowThread();
            HistoryReadsAway();
            HistorySavesCoalesce();
            HistorySaveFailsMarksDirty();
            Trace();
            SetupBarSkipsSteps();
            StateParse();
            Idle();
            OverviewBig();
            ReplacedSameAsBefore();
            ExpectedTimesBig();
            ExpectedTimesKept();
            ClusterSameAsBefore();
            TextFindSameAsIndexOf();
            TextFindBig();
            MadeOnceAway();
        }

        // The demo's made-up fleet is read once, away from the window's thread, and kept.
        static void MadeOnceAway()
        {
            int makes = 0;
            ManualResetEvent go = new ManualResetEvent(false), done = new ManualResetEvent(false);
            MadeOnce<string> m = new MadeOnce<string>(delegate { Interlocked.Increment(ref makes); go.WaitOne(5000); return "fleet"; });
            Stopwatch w = Stopwatch.StartNew();
            T.Check(m.Get(delegate { done.Set(); }) == null, "made once: nothing before it is made");
            T.Check(m.Get(delegate { done.Set(); }) == null && w.ElapsedMilliseconds < 1000, "made once: Get does not wait");
            go.Set();
            T.Check(done.WaitOne(5000), "made once: done is called");
            T.Eq("fleet", m.Get(null), "made once: then it is there");
            T.Eq("fleet", m.Now(), "made once: Now gives it too");
            T.Eq(1, makes, "made once: made once however often asked");
            int tries = 0;
            MadeOnce<string> bad = new MadeOnce<string>(delegate { if (Interlocked.Increment(ref tries) == 1) throw new IOException("x"); return "second"; });
            T.Check(bad.Now() == null, "made once: a make that throws gives nothing");
            T.Eq("second", bad.Now(), "made once: and is tried again");
            MadeOnce<string> now = new MadeOnce<string>(delegate { return "here"; });
            T.Eq("here", now.Now(), "made once: Now makes it at once, for screenshots");
        }

        // The search of the lists gives what IndexOf with OrdinalIgnoreCase gives, also for text outside ASCII.
        static void TextFindSameAsIndexOf()
        {
            string[] fixedCases = { "", "a", "A", "ab", "Contoso", "CONTOSO-PC12", "pc1", "\u0131", "i", "I", "K", "\u212a", "\u00e5", "\u00c5", "Str\u00e5le", "STR\u00c5LE", "x\u0131y", "XIY", "\ud83d\ude00", "Number 4", "number 4 " };
            int differ = 0, n = 0;
            foreach (string a in fixedCases)
                foreach (string b in fixedCases)
                {
                    n++;
                    if (TextFind.Has(a, b) != TextFind.Slow(a, b)) { differ++; Console.WriteLine("textfind differs: '" + a + "' '" + b + "'"); }
                }
            Random r = new Random(9);
            string alphabet = "aAbBzZ09 -_.|@kKiI\u0131\u0130\u212a\u00e5\u00c5\u00df[]";
            for (int k = 0; k < 20000; k++)
            {
                char[] x = new char[r.Next(0, 12)], y = new char[r.Next(0, 4)];
                for (int i = 0; i < x.Length; i++) x[i] = alphabet[r.Next(r.Next(3) == 0 ? alphabet.Length : 18)];
                for (int i = 0; i < y.Length; i++) y[i] = alphabet[r.Next(r.Next(3) == 0 ? alphabet.Length : 18)];
                string a = new string(x), b = new string(y);
                n++;
                if (TextFind.Has(a, b) != TextFind.Slow(a, b)) differ++;
            }
            T.Eq(0, differ, "text find: the same as IndexOf with OrdinalIgnoreCase in " + n + " cases");
            T.Check(!TextFind.Has(null, "a") && !TextFind.Has("a", null) && TextFind.Has("a", ""), "text find: null finds nothing, an empty search finds everything");
        }

        // Typing in the timeline search of a session with 40,000 events: every event is looked at.
        static void TextFindBig()
        {
            List<string> texts = new List<string>();
            for (int e = 0; e < 40000; e++) texts.Add("[Win32App][ActionProcessor] Event number " + e + " for app " + (e % 9000) + ": detection, download and install progress line");
            string[] typed = { "n", "nu", "num", "numb", "number 4", "NUMBER 43", "zzz" };
            int hitsNew = 0, hitsOld = 0;
            long fast = long.MaxValue, slow = long.MaxValue;
            for (int round = 0; round < 3; round++)
            {
                Stopwatch w = Stopwatch.StartNew();
                foreach (string q in typed) foreach (string t in texts) if (TextFind.Has(t, q)) hitsNew++;
                fast = Math.Min(fast, w.ElapsedMilliseconds);
                w.Restart();
                foreach (string q in typed) foreach (string t in texts) if (TextFind.Slow(t, q)) hitsOld++;
                slow = Math.Min(slow, w.ElapsedMilliseconds);
            }
            Console.WriteLine("speed: 7 searches of 40,000 events " + fast + " ms, before " + slow + " ms");
            T.Eq(hitsOld, hitsNew, "text find: the same events are found");
            T.Check(fast < 10000, "text find: 7 searches of 40,000 events within 10 s (" + fast + " ms)");
        }

        // Kept answers follow every change: the name, the kind, Set, other history, and a share given by the caller.
        static void ExpectedTimesKept()
        {
            Item i = new Item { Key = "app-1", Name = "Contoso VPN", Kind = Kinds.Win32App };
            T.Eq(300.0, OverallProgress.DefaultFor(i), "kept times: a Win32 app by kind");
            i.Name = "Microsoft 365 Apps for enterprise";
            T.Eq(OverallProgress.OfficeSeconds, OverallProgress.DefaultFor(i), "kept times: a new name is looked at again");
            i.Kind = Kinds.Policy;
            T.Eq(5.0, OverallProgress.DefaultFor(i), "kept times: a new kind is looked at again");
            i.Name = null;
            T.Eq(5.0, OverallProgress.DefaultFor(i), "kept times: no name, the key");
            i.Kind = Kinds.Win32App;
            i.Name = "Contoso VPN";
            ExpectedTimes t = new ExpectedTimes();
            T.Check(t.Get(i) == null, "kept times: nothing known");
            t.Set(Kinds.Win32App, "Contoso VPN", 90);
            T.Eq((double?)90, t.Get(i), "kept times: a Set after a Get is seen");
            t.Set(Kinds.Win32App, "contoso vpn", 120);
            T.Eq((double?)120, t.Get(i), "kept times: a Set of the same key with another value is seen");
            ExpectedTimes o = t.WithHistory(null);
            T.Eq((double?)120, o.Get(i), "kept times: shared times");
            t.Set(Kinds.Win32App, "Contoso VPN", 150);
            T.Eq((double?)150, o.Get(i), "kept times: a Set on the other one of shared times is seen");
            HistoryStats h = new HistoryStats();
            o.History = h;
            T.Eq((double?)150, o.Get(i), "kept times: history without the item");
            h.Items[ExpectedTimes.KeyOf(Kinds.Win32App, "Contoso VPN")] = 400;
            T.Eq((double?)400, o.Get(i), "kept times: history that learns the item is seen");
            o.History = new HistoryStats();
            T.Eq((double?)150, o.Get(i), "kept times: other history is seen");
            T.Eq((double?)150, t.Get(i), "kept times: two owners of one item each get their own answer");
            T.Eq((double?)150, o.Get(i), "kept times: and back");
            i.Name = "Fabrikam Agent";
            T.Check(t.Get(i) == null, "kept times: a renamed item is looked up again");

            Session s = BenchSession(300, 0);
            DateTime now = s.Items[s.Items.Count - 1].LastUtc.AddMinutes(5);
            HistoryStats hs = new HistoryStats();
            hs.Count = 4; hs.Total = 9000; hs.Low = 7000; hs.High = 12000;
            ExpectedTimes e = new ExpectedTimes().WithHistory(hs);
            double f = OverallProgress.Fraction(s, now, e);
            DeploymentEstimate a = DeploymentEstimate.Make(s, now, TimeSpan.Zero, e), b = DeploymentEstimate.Make(s, now, TimeSpan.Zero, e, f);
            T.Check(a != null && b != null && a.Left == b.Left && a.Low == b.Low && a.High == b.High && a.Basis == b.Basis, "estimate: the same with the share given");
        }

        // The anchor's cluster, sorted as ticks, gives what sorting the times gave.
        static void ClusterSameAsBefore()
        {
            Random r = new Random(5);
            int differ = 0;
            for (int n = 0; n < 400; n++)
            {
                List<DateTime> l = new List<DateTime>();
                int c = r.Next(1, 40);
                DateTime b = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddDays(r.Next(300));
                for (int k = 0; k < c; k++) l.Add(b.AddHours(r.Next(-24 * 20, 24 * 20)));
                List<DateTime> old = new List<DateTime>(l);
                old.Sort();
                int from = old.Count - 1;
                while (from > 0 && old[from] - old[from - 1] <= EnrollmentAnchor.Gap) from--;
                DateTime? got = EnrollmentAnchor.Cluster(l);
                if (!got.HasValue || got.Value != old[from] || got.Value.Kind != old[from].Kind) differ++;
            }
            T.Eq(0, differ, "anchor: the same cluster start as before");
            T.Check(EnrollmentAnchor.Cluster(new List<DateTime>()) == null && EnrollmentAnchor.Cluster(null) == null, "anchor: no times, no cluster");
        }

        // The overall figure and the time left with 10,000 items: made on the window's thread at every bind and every second
        // while watching.
        static void ExpectedTimesBig()
        {
            Session s = BenchSession(10000, 0);
            for (int k = 0; k < s.Items.Count; k += 500) s.Items[k].Name = "Microsoft 365 Apps for enterprise " + k;
            DateTime now = s.Items[s.Items.Count - 1].LastUtc.AddMinutes(5);
            ExpectedTimes exp = new ExpectedTimes();
            for (int k = 0; k < 2000; k++) exp.Set(Kinds.Win32App, "App " + k, 30 + k % 90);
            HistoryStats h = new HistoryStats();
            h.Count = 4;
            h.Total = 40000;
            h.Low = 30000;
            h.High = 50000;
            for (int k = 1000; k < 1500; k++) h.Items[ExpectedTimes.KeyOf(Kinds.Win32App, "App " + k)] = 200;
            ExpectedTimes withH = exp.WithHistory(h);
            OverallProgress.Fraction(s, now, withH);
            DeploymentEstimate.Make(s, now, TimeSpan.Zero, withH);
            Stopwatch w = Stopwatch.StartNew();
            double f = 0;
            DeploymentEstimate e = null;
            for (int k = 0; k < 10; k++)
            {
                f = OverallProgress.Fraction(s, now, withH);
                e = DeploymentEstimate.Make(s, now, TimeSpan.Zero, withH);
            }
            long ms = w.ElapsedMilliseconds;
            Console.WriteLine("speed: overall figure and time left with 10,000 items, 10 times " + ms + " ms");
            T.Check(f > 0 && f < 1 && e != null, "expected times: a figure and an estimate for 10,000 items");
            T.Check(ms < 10000, "expected times: 10 binds of 10,000 items within 10 s (" + ms + " ms)");
        }

        // MarkReplaced as it was, comparing every pair, to check the indexed one against.
        static void OldMarkReplaced(IList<OverviewDevice> devices)
        {
            foreach (OverviewDevice o in devices)
            {
                if (o.Kind != OverviewKinds.Agents || o.D == null) continue;
                bool finished = States.IsFinal(o.D.State) || o.D.EndUtc.HasValue;
                DateTime start = o.D.StartUtc ?? o.D.LastUtc;
                foreach (OverviewDevice p in devices)
                {
                    if (ReferenceEquals(p, o) || p.Kind != OverviewKinds.Agents || p.D == null) continue;
                    if (!string.Equals(p.Customer ?? "", o.Customer ?? "", StringComparison.OrdinalIgnoreCase)) continue;
                    if ((p.D.StartUtc ?? p.D.LastUtc) <= start || p.D.LastUtc <= o.D.LastUtc) continue;
                    if (!OldSame(o, p)) continue;
                    o.Superseded = true;
                    if (finished) break;
                    o.Replaced = true;
                    string t = o.D.StateText ?? "";
                    if (!t.StartsWith(OverviewModel.ReplacedText, StringComparison.Ordinal))
                    {
                        int dot = t.IndexOf(" \u00b7 ", StringComparison.Ordinal);
                        o.D.StateText = OverviewModel.ReplacedText + (t.StartsWith("No upload for", StringComparison.Ordinal) && dot >= 0 ? t.Substring(dot) : t.Length > 0 ? " \u00b7 " + t : "");
                    }
                    break;
                }
            }
        }

        static bool OldSame(OverviewDevice a, OverviewDevice b)
        {
            if (!string.IsNullOrEmpty(a.D.Device) && string.Equals(a.D.Device, b.D.Device, StringComparison.OrdinalIgnoreCase)) return true;
            string[] ids = { DeviceFacts.IntuneId, DeviceFacts.EntraId, DeviceFacts.Serial };
            if (a.S != null && b.S != null)
                foreach (string k in ids)
                {
                    string x = a.S.GetInfo(k), y = b.S.GetInfo(k);
                    if (!string.IsNullOrEmpty(x) && string.Equals(x, y, StringComparison.OrdinalIgnoreCase)) return true;
                }
            if (!string.IsNullOrEmpty(a.D.Device) && !string.IsNullOrEmpty(b.D.Serial))
                foreach (string n in b.D.Serial.Split(new char[] { ',', ';', '|' }, StringSplitOptions.RemoveEmptyEntries))
                    if (string.Equals(n.Trim(), a.D.Device, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        static List<OverviewDevice> RandomFleet(int seed, int n)
        {
            Random r = new Random(seed);
            DateTime now = new DateTime(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);
            string[] names = { "PC1", "pc1", "PC2", "PC3", "", null, "LAPTOP-7", "pc3 " };
            string[] serials = { null, "", "PC1", "pc2, PC3", " ; |PC1", "LAPTOP-7|x", "  " };
            string[] states = { "Running", "No upload for 3 h \u00b7 12 of 30", "Done", "", null };
            List<OverviewDevice> l = new List<OverviewDevice>();
            for (int k = 0; k < n; k++)
            {
                OverviewDevice o = new OverviewDevice();
                o.Customer = r.Next(4) == 0 ? null : r.Next(3) == 0 ? "contoso" : r.Next(2) == 0 ? "Contoso" : "Fabrikam";
                o.Kind = r.Next(6) == 0 ? OverviewKinds.Sccm : OverviewKinds.Agents;
                if (r.Next(15) != 0)
                {
                    RemoteDeployment d = new RemoteDeployment();
                    d.Key = "k" + k;
                    d.Device = names[r.Next(names.Length)];
                    d.Serial = serials[r.Next(serials.Length)];
                    d.State = r.Next(3) == 0 ? State.Succeeded : State.Installing;
                    d.StateText = states[r.Next(states.Length)];
                    d.LastUtc = now.AddMinutes(-r.Next(500));
                    d.StartUtc = r.Next(4) == 0 ? (DateTime?)null : d.LastUtc.AddMinutes(-r.Next(300));
                    if (r.Next(4) == 0) d.EndUtc = d.LastUtc;
                    o.D = d;
                }
                if (r.Next(3) == 0)
                {
                    Session s = new Session();
                    if (r.Next(2) == 0) s.SetInfo(DeviceFacts.IntuneId, r.Next(2) == 0 ? "ID-1" : "id-1");
                    if (r.Next(3) == 0) s.SetInfo(DeviceFacts.Serial, "SER" + r.Next(3));
                    if (r.Next(4) == 0) s.SetInfo(DeviceFacts.EntraId, "E" + r.Next(2));
                    o.S = s;
                }
                l.Add(o);
            }
            return l;
        }

        static string Marks(List<OverviewDevice> l)
        {
            System.Text.StringBuilder b = new System.Text.StringBuilder();
            foreach (OverviewDevice o in l) b.Append(o.Replaced ? 'R' : '-').Append(o.Superseded ? 'S' : '-').Append(o.D != null ? o.D.StateText : "").Append('|');
            return b.ToString();
        }

        static void ReplacedSameAsBefore()
        {
            int differ = 0, marked = 0;
            for (int seed = 0; seed < 300; seed++)
            {
                List<OverviewDevice> a = RandomFleet(seed, 40), b = RandomFleet(seed, 40);
                OldMarkReplaced(a);
                OverviewModel.MarkReplaced(b);
                if (Marks(a) != Marks(b)) differ++;
                foreach (OverviewDevice o in b) if (o.Superseded) marked++;
            }
            T.Eq(0, differ, "replaced: the indexed check marks the same devices as comparing every pair");
            T.Check(marked > 100, "replaced: the random fleets do have replaced devices (" + marked + ")");
            OverviewModel.MarkReplaced(null);
        }

        // Overview with 2,000 devices of 50 customers: the model is made on the window's thread at every refresh.
        static void OverviewBig()
        {
            DateTime now = new DateTime(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);
            OverviewSnapshot snap = new OverviewSnapshot();
            snap.Agents = true;
            snap.ReadUtc = now;
            for (int c = 0; c < 50; c++) snap.Customers.Add("Customer " + c);
            for (int k = 0; k < 2000; k++)
            {
                RemoteDeployment d = new RemoteDeployment();
                d.Key = "sessions/pc-" + k;
                d.Device = "PC" + k;
                d.User = "Autopilot";
                d.Profile = "Profile " + (k % 9);
                d.State = k % 13 == 0 ? State.Failed : k % 5 == 0 ? State.Installing : State.Succeeded;
                d.StateText = d.State.ToString();
                d.StartUtc = now.AddMinutes(-k * 3);
                d.EndUtc = States.IsFinal(d.State) ? d.StartUtc.Value.AddMinutes(40) : (DateTime?)null;
                d.LastUtc = d.EndUtc ?? now;
                OverviewDevice o = new OverviewDevice();
                o.Customer = "Customer " + (k % 50);
                o.Kind = OverviewKinds.Agents;
                o.D = d;
                o.S = k % 15 == 0 ? BenchSession(30, 60) : null;
                snap.Devices.Add(o);
                snap.Runs.Add(o);
            }
            OverviewModel.Build(snap, new OverviewFilter(), now, now.Date, null);
            Stopwatch m = Stopwatch.StartNew();
            OverviewModel.MarkReplaced(snap.Devices);
            Console.WriteLine("speed: MarkReplaced with 2,000 devices " + m.ElapsedMilliseconds + " ms");
            Stopwatch w = Stopwatch.StartNew();
            OverviewData d2 = OverviewModel.Build(snap, new OverviewFilter(), now, now.Date, null);
            long ms = w.ElapsedMilliseconds;
            Console.WriteLine("speed: Overview model with 2,000 devices " + ms + " ms");
            T.Check(d2 != null && ms < 3000, "overview: 2,000 devices are modelled within 3 s (" + ms + " ms)");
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
            foreach (State v in Enum.GetValues(typeof(State))) T.Eq(v.ToString(), States.Name(v), "state name: the same as ToString for " + v);
            T.Eq(((State)42).ToString(), States.Name((State)42), "state name: a number for an unnamed state");
            T.Eq(((State)(-1)).ToString(), States.Name((State)(-1)), "state name: a negative one too");
            it.StateName = "Failed";
            T.Eq(State.Failed, it.State, "state kept: a new StateName is read again");
            it.StateName = new string("Succeeded".ToCharArray());
            T.Eq(State.Succeeded, it.State, "state kept: another string with a name");
            it.StateName = null;
            T.Eq(State.Unknown, it.State, "state kept: no name is unknown");
            it.StateName = "Nonsense";
            T.Eq(State.Unknown, it.State, "state kept: an unknown name is unknown");
            it.State = State.Installing;
            T.Check(it.StateName == "Installing" && it.State == State.Installing, "state kept: set and read back");
            Item copy = new Item();
            copy.StateName = it.StateName;
            T.Eq(State.Installing, copy.State, "state kept: another item with the same name");
            Stopwatch w = Stopwatch.StartNew();
            int n = 0;
            for (int k = 0; k < 200000; k++) if (States.Parse(k % 2 == 0 ? "Installing" : "Nonsense") == State.Installing) n++;
            long fast = w.ElapsedMilliseconds;
            w.Restart();
            for (int k = 0; k < 200000; k++) if (States.ParseSlow(k % 2 == 0 ? "Installing" : "Nonsense") == State.Installing) n++;
            long slow = w.ElapsedMilliseconds;
            Console.WriteLine("speed: 200,000 state parses " + fast + " ms, before " + slow + " ms");
            List<Item> many = new List<Item>();
            for (int k = 0; k < 10000; k++) { Item x = new Item(); x.State = k % 3 == 0 ? State.Installing : State.Succeeded; many.Add(x); }
            w.Restart();
            int act = 0;
            for (int r = 0; r < 20; r++) foreach (Item x in many) if (States.IsActive(x.State)) act++;
            long kept = w.ElapsedMilliseconds;
            w.Restart();
            int act2 = 0;
            for (int r = 0; r < 20; r++) foreach (Item x in many) if (States.IsActive(States.Parse(x.StateName))) act2++;
            long parsed = w.ElapsedMilliseconds;
            Console.WriteLine("speed: 200,000 item state reads " + kept + " ms, parsed each time " + parsed + " ms");
            T.Check(act == act2 && kept < 2000, "state kept: 200,000 item state reads within 2 s (" + kept + " ms)");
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
            // A share or another path that may wait for the network is not looked at on the window's thread.
        static void PathsNotTouchedOnTheWindowThread()
        {
            T.Check(PathReach.MaybeRemote(@"\\fs01.contoso.com\TrackVice\script.ps1"), "a share path may wait for the network");
            T.Check(PathReach.MaybeRemote(@"\\?\UNC\fs01\x"), "the long form of a share too");
            T.Check(PathReach.MaybeRemote("//fs01/x"), "and with forward slashes");
            T.Check(PathReach.MaybeRemote("relative\\x"), "a path that names no drive is not trusted to be local");
            T.Check(!PathReach.MaybeRemote(""), "an empty path is nothing to look at");
            Stopwatch w = Stopwatch.StartNew();
            T.Check(PathReach.ShowOpen(@"\\no-such-server-q-int.invalid\share\x.ps1"), "a script saved on a share keeps its Open button without a look");
            T.Check(w.ElapsedMilliseconds < 1000, "and costs no network wait: " + w.ElapsedMilliseconds + " ms");
            T.Check(!PathReach.ShowOpen(null), "no path, no button");
        }
    }
}
