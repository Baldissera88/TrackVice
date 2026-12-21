namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Management;
    using System.Text;
    using System.Threading;

    // 3.1.2: what the reader of a device does with event logs, a slow or late ConfigMgr WMI, and folders it may not read.
    public static class V312StabLiveTests
    {
        static readonly DateTime Now = new DateTime(2026, 12, 21, 12, 0, 0, DateTimeKind.Utc);

        public static void Run()
        {
            EventTime();
            SlowWmi();
            LateClient();
        }

        static WmiStates One(string name)
        {
            WmiStates w = new WmiStates();
            Obs o = new Obs();
            o.TimeUtc = Now; o.ItemKey = "app|" + name; o.ItemName = name; o.State = State.Installing;
            w.Obs.Add(o);
            return w;
        }

        static bool Has(Batch b, string name)
        {
            return b.Obs.Exists(delegate (Obs o) { return o.ItemName == name; });
        }

        // S-11: a read that takes longer than its time. Its states come with a later read, and no second one runs beside it.
        static void SlowWmi()
        {
            using (LiveCollector c = new LiveCollector(Now.AddHours(-1)))
            using (ManualResetEvent go = new ManualResetEvent(false))
            {
                c.UseEvents = false;
                c.SmstsSource = delegate { return new List<string>(); };
                c.WmiTimeout = TimeSpan.FromMilliseconds(50);
                int calls = 0, at = 0, most = 0;
                c.WmiRead = delegate
                {
                    int n = Interlocked.Increment(ref calls), now = Interlocked.Increment(ref at);
                    if (now > most) most = now;
                    if (n == 1) go.WaitOne(10000);
                    Interlocked.Decrement(ref at);
                    return One("App" + n);
                };
                Predicate<string> said = delegate (string s) { return s.StartsWith("The ConfigMgr client WMI did not answer", StringComparison.Ordinal); };
                Batch b = c.Read(Now);
                T.Check(!Has(b, "App1") && b.Notes.Exists(said), "slow WMI: the read goes on without it and says so");
                bool again = false;
                for (int i = 0; i < 6; i++) again |= c.Read(Now).Notes.Exists(said);
                T.Check(calls == 1 && !again, "slow WMI: no second reader while the first one runs, and it is said once");
                go.Set();
                c.WmiTimeout = TimeSpan.FromSeconds(10);
                bool first = false, second = false;
                for (int i = 0; i < 30 && !second; i++) { b = c.Read(Now); first |= Has(b, "App1"); second |= Has(b, "App2"); Thread.Sleep(10); }
                T.Check(first && second, "slow WMI: the late states come with a later read, and the reads go on");
                T.Eq(1, most, "slow WMI: one at a time");
            }
            LateRead<string> l = new LateRead<string>();
            bool late;
            T.Check(l.Run(delegate { throw new InvalidOperationException(); }, TimeSpan.FromSeconds(5), out late).Count == 0 && !late, "slow WMI: a read that throws gives nothing");
            T.Check(l.Run(delegate { return "x"; }, TimeSpan.FromSeconds(5), out late)[0] == "x", "slow WMI: and does not stop the next one");
        }

        // The queries themselves need Windows.
        static void Look(WmiWatch w, DateTime at)
        {
            try { w.Read(at); }
            catch (NotImplementedException) { }
        }

        // S-12: the ConfigMgr client is installed after TrackVice started.
        static void LateClient()
        {
            WmiWatch w = new WmiWatch();
            int calls = 0;
            w.Connect = delegate
            {
                calls++;
                if (calls == 1) throw new ManagementException("Invalid namespace");
                return null;
            };
            Look(w, Now);
            Look(w, Now.AddSeconds(90));
            T.Eq(1, calls, "late client: not looked for at every read");
            Look(w, Now.AddMinutes(2));
            T.Eq(2, calls, "late client: looked for again after 2 minutes");
            Look(w, Now.AddMinutes(2).AddSeconds(5));
            T.Eq(3, calls, "late client: once it is there, every read asks it");
        }

        // S-03: no record found yet: the time limit stays in every read.
        static void EventTime()
        {
            string f = AutopilotEvents.Filter(AutopilotEvents.ShellCore, "ids");
            T.Eq("*[System[" + f + " and TimeCreated[@SystemTime>='2026-12-20T12:00:00.000Z']]]", EventWatch.QueryText(f, 0, Now.AddDays(-1)), "events: with nothing read yet, only since the history starts");
            T.Eq("*[System[" + f + " and (EventRecordID>42)]]", EventWatch.QueryText(f, 42, Now.AddDays(-1)), "events: after that, the records after the last one");
            string live = File.ReadAllText(Path.Combine("src", "Live.cs"));
            T.Check(live.Contains("events.Read(SinceUtc)") && !live.Contains("(DateTime?)null"), "events: every read gets the time");
        }
    }
}
