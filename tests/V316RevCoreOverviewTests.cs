namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.IO;
    using System.Net.Sockets;
    using System.Threading;

    // 3.1.6: what Overview shows (one percent, one count, one success rate, Not finished) together with how it reads
    // (customers side by side, a customer that is not reached, lists kept from the last time, uploads not read again).
    public static class V316RevCoreOverviewTests
    {
        public static void Run()
        {
            NotReached();
            LateAnswer();
            KeptOnly();
            UnchangedUpload();
            DemoState();
            ManyCustomers();
        }

        // A source that can stop answering, over another one.
        sealed class Gate : IOverviewSource, IOverviewRuns
        {
            readonly IOverviewSource inner;
            public bool Dead;
            public int Lists, Loads;

            public Gate(IOverviewSource s)
            {
                inner = s;
            }

            public string Customer { get { return inner.Customer; } }
            public string Kind { get { return inner.Kind; } }
            public int RefreshSeconds { get { return 60; } }
            public IRemoteCatalog Catalog { get { return inner.Catalog; } }

            public List<RemoteDeployment> List(DateTime sinceUtc)
            {
                Interlocked.Increment(ref Lists);
                if (Dead) throw new SocketException(10060);
                return inner.List(sinceUtc);
            }

            public List<RemoteDeployment> Runs(DateTime sinceUtc)
            {
                if (Dead) throw new SocketException(10060);
                IOverviewRuns r = inner as IOverviewRuns;
                return r != null ? r.Runs(sinceUtc) : null;
            }

            public Session Load(RemoteDeployment d)
            {
                Interlocked.Increment(ref Loads);
                if (Dead) throw new SocketException(10060);
                return inner.Load(d);
            }
        }

        static List<Gate> Gates(DateTime now, out List<IOverviewSource> all)
        {
            List<Gate> g = new List<Gate>();
            all = new List<IOverviewSource>();
            foreach (IOverviewSource s in OverviewDemo.Sources(now))
            {
                Gate x = new Gate(s);
                g.Add(x);
                all.Add(x);
            }
            return g;
        }

        static OverviewLoader Loader(IEnumerable<IOverviewSource> sources)
        {
            OverviewLoader l = new OverviewLoader(sources);
            l.Hidden = null;
            return l;
        }

        // What a person reads of one device, on Overview, Devices and in the reports.
        static string Facts(OverviewSnapshot snap, OverviewDevice o, DateTime now)
        {
            o.In = snap;
            int? p = DevicePercent.Of(o, now);
            BatchRow r = CustomerReportBatch.RowOf(o, now);
            return (p.HasValue ? p.Value.ToString(CultureInfo.InvariantCulture) : "-") + "|" + (o.HasFailed ? "failed" : "") + "|" + (o.Silent ? "silent" : "") + "|" + r.Result;
        }

        static Dictionary<string, string> AllFacts(OverviewSnapshot snap, string customer, DateTime now)
        {
            Dictionary<string, string> m = new Dictionary<string, string>();
            foreach (OverviewDevice o in snap.Devices)
                if (o.Customer == customer && o.D.Key != null) m[o.Kind + "|" + o.D.Key] = Facts(snap, o, now);
            return m;
        }

        static CustomerReportBatch.Numbers Week(OverviewSnapshot snap, string customer, DateTime now)
        {
            OverviewFilter f = new OverviewFilter();
            f.Customer = customer;
            return CustomerReportBatch.Count(CustomerReportBatch.Rows(snap, f, now.AddDays(-7), now.AddMinutes(1), now));
        }

        // A customer whose storage stops answering: its devices stay as they were read last. None becomes failed or
        // silent, the percent is the one of its last upload, and the success rate does not move.
        static void NotReached()
        {
            DateTime now = DateTime.UtcNow;
            List<IOverviewSource> all;
            List<Gate> gates = Gates(now, out all);
            OverviewLoader l = Loader(all);
            OverviewSnapshot good = l.Read(now, false);
            Dictionary<string, string> before = AllFacts(good, "Contoso", now);
            CustomerReportBatch.Numbers n0 = Week(good, "Contoso", now), f0 = Week(good, "Fabrikam", now);
            OverviewData d0 = OverviewModel.Build(good, new OverviewFilter(), now, now.Date, null);
            T.Check(before.Count >= 5 && n0.Ended > 0, "not reached: the demo has devices and ended runs of Contoso (" + before.Count + ", " + n0.Ended + ")");

            foreach (Gate g in gates) if (g.Customer == "Contoso") g.Dead = true;
            DateTime t1 = now.AddMinutes(3);
            OverviewSnapshot snap = l.Read(t1, false);
            T.Check(snap.NotReachedOf("Contoso") != null && snap.NotReachedOf("Fabrikam") == null, "not reached: Contoso says so, Fabrikam does not");
            Dictionary<string, string> after = AllFacts(snap, "Contoso", t1);
            T.Eq(before.Count, after.Count, "not reached: every device of the customer is still shown");
            int same = 0;
            foreach (KeyValuePair<string, string> kv in before)
            {
                string a;
                after.TryGetValue(kv.Key, out a);
                if (a == kv.Value) same++;
                else T.Check(false, "not reached: " + kv.Key + " reads " + a + ", was " + kv.Value);
            }
            T.Eq(before.Count, same, "not reached: percent, failed, silent and result of every device are those of the last read");
            foreach (OverviewDevice o in snap.Devices)
                if (o.Customer == "Contoso") T.Check(o.AsOfUtc.HasValue && o.AsOfUtc.Value == now, "not reached: " + o.D.Device + " says when it was read");
            CustomerReportBatch.Numbers n1 = Week(snap, "Contoso", t1);
            T.Check(n1.Ended == n0.Ended && n1.Success == n0.Success && n1.Failed == n0.Failed, "not reached: the success rate of the customer does not move (" + n0.RunsText + ", then " + n1.RunsText + ")");
            OverviewData d1 = OverviewModel.Build(snap, new OverviewFilter(), t1, t1.Date, null);
            T.Eq(d0.Now.Count, d1.Now.Count, "not reached: the devices that deploy are still under Now");
            foreach (NowRow r in d1.Now)
                if (r.Dev.Customer == "Contoso") T.Check(r.AsOfUtc.HasValue, "not reached: " + r.Dev.D.Device + " under Now says that it is from the last read");

            // A day later it still does not answer: nothing of it deploys "now", what had ended is still counted as it
            // ended, and what was running is Not finished, not failed.
            DateTime t2 = now.AddHours(25);
            for (int i = 0; i < 6; i++) l.Read(now.AddMinutes(20 * (i + 1)), false);
            OverviewSnapshot late = l.Read(t2, true);
            SourceReach sr = late.NotReachedOf("Contoso");
            T.Check(sr != null && sr.LastGoodUtc == now && sr.NextTryUtc == t2.AddMinutes(15), "a day later: last seen at the last good read, asked again every 15 minutes");
            CustomerReportBatch.Numbers n2 = Week(late, "Contoso", t2);
            T.Check(n2.Ended == n0.Ended && n2.Success == n0.Success, "a day later: the runs that ended are counted as they ended (" + n2.RunsText + ")");
            T.Eq(n0.Failed, n2.Failed, "a day later: no run became failed because its customer was not reached");
            OverviewData d2 = OverviewModel.Build(late, new OverviewFilter(), t2, t2.Date, null);
            foreach (NowRow r in d2.Now) T.Check(r.Dev.Customer != "Contoso", "a day later: " + r.Dev.D.Device + " of a customer not reached for a day is not shown as deploying now");
            CustomerReportBatch.Numbers f2 = Week(late, "Fabrikam", now);
            T.Check(f2.Ended == f0.Ended && f2.Success == f0.Success, "a day later: the other customer is read as before");

            // By customer: a run that is not finished is not said to be still running.
            RangeReport rep = RangeReport.Build(late, null, new OverviewFilter(), TimeRange.Week, t2, false);
            int more;
            foreach (CustomerBar b in OverviewRange.ByCustomer(rep, 5, out more))
                T.Check(!b.Text.Contains("still running") && (b.Name != "Contoso" || b.Text.Contains(" not ended")), "a day later: By customer says not ended, not still running: " + b.Name + ": " + b.Text);

            // It answers again: read at once with Refresh, and reached.
            foreach (Gate g in gates) g.Dead = false;
            OverviewSnapshot back = l.Read(t2.AddMinutes(1), true);
            T.Check(back.NotReachedOf("Contoso") == null && back.Offline.Count == 0, "back: reached again after Refresh");
            foreach (OverviewDevice o in back.Devices)
                if (o.Customer == "Contoso") T.Check(!o.AsOfUtc.HasValue, "back: " + o.D.Device + " is read now");
        }

        sealed class Slow : IOverviewSource
        {
            public List<RemoteDeployment> Rows = new List<RemoteDeployment>();
            public int SleepMs, Lists;
            public bool Fail;
            public string Customer { get { return "Northwind"; } }
            public string Kind { get { return OverviewKinds.Agents; } }
            public int RefreshSeconds { get { return 60; } }
            public IRemoteCatalog Catalog { get { return null; } }

            public List<RemoteDeployment> List(DateTime sinceUtc)
            {
                Interlocked.Increment(ref Lists);
                if (SleepMs > 0) Thread.Sleep(SleepMs);
                if (Fail) throw new SocketException(10060);
                return new List<RemoteDeployment>(Rows);
            }

            public Session Load(RemoteDeployment d)
            {
                Session s = new Session();
                s.Computer = d.Device;
                return s;
            }
        }

        static RemoteDeployment Row(string device, DateTime last, string tag)
        {
            RemoteDeployment d = new RemoteDeployment();
            d.Key = "sessions/" + device.ToLowerInvariant() + ".json.gz";
            d.Device = device;
            d.LastUtc = last;
            d.StartUtc = last.AddMinutes(-40);
            d.State = State.Succeeded;
            d.StoreTag = tag;
            d.Size = 4000;
            return d;
        }

        // A read that came back too late with an error, and then Refresh: the answer of the Refresh counts, not the old error.
        static void LateAnswer()
        {
            DateTime now = new DateTime(2026, 12, 1, 9, 0, 0, DateTimeKind.Utc);
            Slow s = new Slow();
            s.Rows.Add(Row("NORTHWIND-PC01", now.AddMinutes(-2), null));
            OverviewLoader l = Loader(new IOverviewSource[] { s });
            l.ListTimeout = TimeSpan.FromMilliseconds(150);
            s.SleepMs = 500;
            s.Fail = true;
            OverviewSnapshot snap = l.Read(now, false);
            T.Check(snap.NotReachedOf("Northwind") != null, "late: a source that does not answer in time is not reached");
            Thread.Sleep(700);
            // The network is back, and the person presses Refresh.
            s.SleepMs = 0;
            s.Fail = false;
            snap = l.Read(now.AddSeconds(30), true);
            T.Eq(1, snap.Devices.Count, "late: the device is listed after Refresh");
            T.Check(snap.NotReachedOf("Northwind") == null && snap.Offline.Count == 0, "late: a customer that answered the Refresh is not called Not reached for the error of the read before");
            T.Check(snap.Devices.Count == 1 && !snap.Devices[0].AsOfUtc.HasValue, "late: and its device is not marked as from an older read");
            l.Read(now.AddSeconds(95), false);
            T.Eq(3, s.Lists, "late: it is read at the usual pace again, with no wait of 2 minutes");
        }

        // The lists kept on this PC, shown before the first read: a day old. No percent, nothing deploys now, and no
        // device counts as failed or not finished that did not when it was read.
        static void KeptOnly()
        {
            string dir = Path.Combine(Path.GetTempPath(), "tv316-revcore-kept-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                DateTime now = DateTime.UtcNow;
                List<IOverviewSource> all;
                Gates(now, out all);
                OverviewLoader first = Loader(all);
                first.Cache = new OverviewListCache(dir);
                OverviewSnapshot good = first.Read(now, false);
                CustomerReportBatch.Numbers n0 = Week(good, "Contoso", now);
                int deploying = OverviewModel.Build(good, new OverviewFilter(), now, now.Date, null).Now.Count;
                T.Check(deploying > 0, "kept: the demo has devices that deploy");

                // TrackVice is closed and opened 26 hours later.
                DateTime t = now.AddHours(26);
                List<IOverviewSource> again;
                Gates(now, out again);
                OverviewLoader l = Loader(again);
                l.Cache = new OverviewListCache(dir);
                OverviewSnapshot kept = l.Kept(t);
                T.Check(kept != null && kept.KeptOnly, "kept: the lists of the last time are there");
                if (kept == null) return;
                OverviewData d = OverviewModel.Build(kept, new OverviewFilter(), t, t.Date, null);
                T.Eq(0, d.Now.Count, "kept: a list of yesterday shows no device as deploying now");
                foreach (OverviewDevice o in kept.Devices)
                {
                    o.In = kept;
                    T.Check(!DevicePercent.Of(o, t).HasValue, "kept: no percent without a session, " + o.D.Device);
                    T.Check(o.AsOfUtc.HasValue, "kept: " + o.D.Device + " says when it was read");
                }
                CustomerReportBatch.Numbers n1 = Week(kept, "Contoso", t);
                T.Check(n1.Failed <= n0.Failed + n0.WithFailures, "kept: no more failed runs than were read (" + n1.Failed + ", read " + n0.Failed + " and " + n0.WithFailures + " with failures)");
                T.Check(kept.KeptStatus(t).StartsWith("Showing what was read at ", StringComparison.Ordinal) && kept.KeptStatus(t).Contains(now.ToLocalTime().ToString("d MMM HH:mm", CultureInfo.InvariantCulture)), "kept: the status line says the day and time of a list from another day: " + kept.KeptStatus(t));
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch (Exception) { }
            }
        }

        sealed class Tagged : IOverviewSource
        {
            public List<RemoteDeployment> Rows = new List<RemoteDeployment>();
            public Dictionary<string, Session> Sessions = new Dictionary<string, Session>();
            public int Loads;
            public string Customer { get { return "Adatum"; } }
            public string Kind { get { return OverviewKinds.Agents; } }
            public int RefreshSeconds { get { return 60; } }
            public IRemoteCatalog Catalog { get { return null; } }

            public List<RemoteDeployment> List(DateTime sinceUtc)
            {
                return new List<RemoteDeployment>(Rows);
            }

            public Session Load(RemoteDeployment d)
            {
                Interlocked.Increment(ref Loads);
                return Sessions[d.Key];
            }
        }

        static Session Deploying(DateTime start, bool done)
        {
            Session s = new Session();
            s.Computer = "ADATUM-PC01";
            for (int i = 0; i < 4; i++)
            {
                Item it = new Item();
                it.Key = "app:" + i;
                it.Name = "App " + i;
                it.Kind = Kinds.Win32App;
                it.PhaseKey = "esp:device";
                it.StartUtc = start.AddMinutes(i * 5);
                bool ended = done || i < 2;
                it.State = ended ? State.Succeeded : i == 2 ? State.Installing : State.Pending;
                if (ended) it.EndUtc = it.StartUtc.Value.AddMinutes(5);
                it.LastUtc = it.EndUtc ?? it.StartUtc.Value;
                s.Items.Add(it);
            }
            s.ClockUtc = start.AddMinutes(done ? 20 : 12);
            return s;
        }

        // An upload the store says is unchanged is not read again, for hours. One that changed is read, however short
        // the time since the last read, so a device never stays at the percent of an older upload.
        static void UnchangedUpload()
        {
            DateTime now = new DateTime(2026, 12, 1, 9, 0, 0, DateTimeKind.Utc);
            Tagged src = new Tagged();
            RemoteDeployment d = Row("ADATUM-PC01", now, "\"0x8DD01\"");
            d.State = State.Installing;
            src.Rows.Add(d);
            src.Sessions[d.Key] = Deploying(now.AddMinutes(-12), false);
            OverviewLoader l = Loader(new IOverviewSource[] { src });
            OverviewSnapshot a = l.Read(now, false);
            T.Check(a.Devices[0].Running(now) && src.Loads == 1, "unchanged: read once, and it deploys");

            // A heartbeat: the agent wrote the upload again, with the same content. Its version in the store is new.
            RemoteDeployment beat = Row("ADATUM-PC01", now.AddMinutes(1), "\"0x8DD02\"");
            beat.State = State.Installing;
            beat.Stamp = d.Stamp;
            src.Rows[0] = beat;
            l.Read(now.AddMinutes(1), false);

            // The deployment ends: a new upload with a new version, 61 seconds after the last read.
            RemoteDeployment end = Row("ADATUM-PC01", now.AddMinutes(2), "\"0x8DD03\"");
            end.Size = 4100;
            src.Rows[0] = end;
            src.Sessions[d.Key] = Deploying(now.AddMinutes(-12), true);
            int loads = src.Loads;
            OverviewSnapshot c = l.Read(now.AddMinutes(2).AddSeconds(1), false);
            T.Eq(loads + 1, src.Loads, "unchanged: an upload with a new version is read at once");
            T.Check(c.Devices[0].Finished(now.AddMinutes(3)) && !c.Devices[0].Running(now.AddMinutes(3)), "unchanged: and the device is finished, not left at its last percent");
            c.Devices[0].In = c;
            T.Eq(100, DevicePercent.Of(c.Devices[0], now.AddMinutes(3)) ?? -1, "unchanged: at 100 percent");

            // Twelve hours of the same version: not read again.
            loads = src.Loads;
            int kept = l.SessionsKept;
            for (int i = 1; i <= 12; i++) l.Read(now.AddHours(i), false);
            T.Eq(loads, src.Loads, "unchanged: the same version is not downloaded again in 12 hours");
            T.Check(l.SessionsKept > kept, "unchanged: it is counted as kept");

            // Same version but another size: the listing is not believed, and it is read.
            RemoteDeployment odd = Row("ADATUM-PC01", now.AddHours(13), "\"0x8DD03\"");
            odd.Size = 9000;
            src.Rows[0] = odd;
            l.Read(now.AddHours(13), false);
            T.Eq(loads + 1, src.Loads, "unchanged: the same version with another size is read");
        }

        sealed class Customer : IOverviewSource
        {
            readonly string name;
            readonly int devices;
            readonly DateTime now;
            public int SleepMs;
            public static int Running, Most;
            public static readonly HashSet<int> Threads = new HashSet<int>();

            public Customer(string name, int devices, DateTime now)
            {
                this.name = name;
                this.devices = devices;
                this.now = now;
            }

            public string Customer_ { get { return name; } }
            string IOverviewSource.Customer { get { return name; } }
            public string Kind { get { return OverviewKinds.Agents; } }
            public int RefreshSeconds { get { return 60; } }
            public IRemoteCatalog Catalog { get { return null; } }

            static void In()
            {
                int n = Interlocked.Increment(ref Running);
                lock (Threads)
                {
                    if (n > Most) Most = n;
                    Threads.Add(Thread.CurrentThread.ManagedThreadId);
                }
            }

            public List<RemoteDeployment> List(DateTime sinceUtc)
            {
                In();
                try
                {
                    if (SleepMs > 0) Thread.Sleep(SleepMs);
                    List<RemoteDeployment> l = new List<RemoteDeployment>();
                    for (int i = 0; i < devices; i++) l.Add(Row(name.ToUpperInvariant() + "-PC" + i.ToString("000", CultureInfo.InvariantCulture), now.AddMinutes(-i), "\"v1\""));
                    return l;
                }
                finally { Interlocked.Decrement(ref Running); }
            }

            public Session Load(RemoteDeployment d)
            {
                In();
                try
                {
                    Thread.Sleep(2);
                    return Deploying(now.AddMinutes(-30), true);
                }
                finally { Interlocked.Decrement(ref Running); }
            }
        }

        // 20 customers with 25 devices each: read side by side with a bounded number of threads, off the caller's
        // thread, and the second round downloads nothing.
        // The demo state of the pictures: one customer not reached, and its card says so.
        public static void DemoState()
        {
            DateTime now = DateTime.UtcNow;
            OverviewLoader l = Loader(OverviewDemo.Sources(now));
            OverviewSnapshot snap = l.Read(now, true);
            OverviewDemo.MarkNotReached(snap, now);
            SourceReach r = snap.NotReachedOf(OverviewDemo.NotReachedCustomer);
            T.Check(r != null && r.Text(now).StartsWith("Not reached, last seen ", StringComparison.Ordinal) && r.Text(now).Contains("Asked again at "), "demo: the customer is not reached: " + (r != null ? r.Text(now) : ""));
            int marked = 0;
            foreach (OverviewDevice o in snap.Devices) if (o.AsOfUtc.HasValue) { marked++; T.Check(o.Customer == OverviewDemo.NotReachedCustomer && o.Kind == OverviewKinds.Agents, "demo: only its devices with the agent are from the last read"); }
            T.Check(marked > 0, "demo: its devices say when they were read");
            string shell = File.ReadAllText(Path.Combine("src", "Ui.ShellHost.cs")), cust = File.ReadAllText(Path.Combine("src", "Ui.V3Customers.cs"));
            T.Check(shell.Contains("if (start.Select == OverviewDemo.NotReachedSelect) OverviewDemo.MarkNotReached(overviewSnap, now);") && cust.Contains("OverviewDemo.MarkNotReached(snap, now);"), "demo: --select notreached shows it on Overview and Customers");
        }

        static void ManyCustomers()
        {
            DateTime now = new DateTime(2026, 12, 1, 9, 0, 0, DateTimeKind.Utc);
            string[] names = { "Contoso", "Northwind", "Fabrikam", "Adatum", "Woodgrove", "Tailspin" };
            List<IOverviewSource> all = new List<IOverviewSource>();
            for (int i = 0; i < 20; i++)
            {
                Customer c = new Customer(names[i % names.Length] + (i / names.Length + 1), 25, now);
                c.SleepMs = 100;
                all.Add(c);
            }
            Customer.Most = 0;
            lock (Customer.Threads) Customer.Threads.Clear();
            OverviewLoader l = Loader(all);
            int mine = Thread.CurrentThread.ManagedThreadId;
            System.Diagnostics.Stopwatch w = System.Diagnostics.Stopwatch.StartNew();
            OverviewSnapshot snap = l.Read(now, false);
            long took = w.ElapsedMilliseconds;
            T.Eq(500, snap.Devices.Count, "500 devices: all are listed");
            T.Eq(500, l.SessionReads, "500 devices: each session is read once");
            T.Check(Customer.Most <= OverviewLoader.ListParallel, "500 devices: at most " + OverviewLoader.ListParallel + " reads at the same time (" + Customer.Most + ")");
            bool onCaller;
            lock (Customer.Threads) onCaller = Customer.Threads.Contains(mine);
            T.Check(!onCaller, "500 devices: no list or session is read on the thread that asked");
            T.Check(took < 20 * 100 + 500 * 2, "500 devices: side by side, not one customer after the other (" + took + " ms)");
            int reads = l.SessionReads;
            OverviewSnapshot again = l.Read(now.AddMinutes(11), false);
            T.Eq(500, again.Devices.Count, "500 devices: the second round lists all");
            T.Eq(reads, l.SessionReads, "500 devices: and downloads no session again");
            OverviewData d = OverviewModel.Build(again, new OverviewFilter(), now.AddMinutes(11), now.Date, null);
            T.Eq(500, d.Devices.Count, "500 devices: Overview has them all");
        }
    }
}
