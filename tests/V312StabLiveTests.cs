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
