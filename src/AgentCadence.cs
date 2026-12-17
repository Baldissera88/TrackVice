namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.Globalization;
    using System.IO;
    using System.IO.Compression;
    using System.Security.Cryptography;
    using System.Text;

    // What the agent does at one cycle.
    public enum UploadStep
    {
        None,
        // The session changed, or it is forced: built anew (masked, serialised) and uploaded.
        Change,
        // Nothing changed: the session built last time goes up again with the time of now, so every viewer sees the agent alive.
        Beat,
    }

    // When the agent uploads. Pure: the agent tells it what happened, it says what to do, so it is tested without a clock.
    //
    // A change goes up within seconds: at most CoalesceSeconds after the attempt before it, so a burst of log lines is one
    // upload. Building the upload (masking and serialising the whole session) may take at most CpuShare of the time: a
    // session that takes a second to build waits 20 seconds between changes, never more than MaxGapSeconds. With nothing
    // new, a heartbeat every ActiveBeatSeconds while the deployment runs and every IdleBeatSeconds once it is idle or done.
    // TrackVice 2.2.0 and older call a device silent when the session itself has not changed for 100 seconds while
    // something runs, and for 12 minutes when nothing runs, so the heartbeat stays the whole session, not only its summary.
    // A failed upload is tried again after 10, 20 and then every 30 seconds while the deployment runs (every 5 minutes
    // when idle), so an outage is measured to within half a minute, as before.
    public sealed class UploadCadence
    {
        public const int CoalesceSeconds = 3;
        public const int ActiveBeatSeconds = 60;
        public const int IdleBeatSeconds = 600;
        public const double CpuShare = 0.05;
        public const int MaxGapSeconds = 60;
        public const int RetryFirstSeconds = 10, RetryActiveMaxSeconds = 30, RetryIdleMaxSeconds = 300;
        // The session is built anew at least this often, also when nothing that is watched for changes changed.
        public const int RebuildSeconds = 600;

        DateTime lastTry = DateTime.MinValue, lastOk = DateTime.MinValue;
        int failures;
        double buildSeconds;

        // A clock that went back does not hold the uploads until it catches up.
        static double Since(DateTime now, DateTime then)
        {
            if (then == DateTime.MinValue) return double.MaxValue;
            double s = (now - then).TotalSeconds;
            return s < 0 ? double.MaxValue : s;
        }

        // The least time between two uploads of changes, from how long the last build took.
        public double ChangeGap
        {
            get { return Math.Min(MaxGapSeconds, Math.Max(CoalesceSeconds, buildSeconds / CpuShare)); }
        }

        // A change that waits this long for storage gets its upload done at normal priority (see Agent.Cycle): below
        // normal must never hold the uploads back for good on a device that is busy installing.
        public const int StarveSeconds = 120;

        public static bool Starved(DateTime pendingSinceUtc, DateTime nowUtc)
        {
            if (pendingSinceUtc == DateTime.MinValue) return false;
            double s = (nowUtc - pendingSinceUtc).TotalSeconds;
            return s >= StarveSeconds || s < -60;
        }

        public static int BeatSeconds(bool idle)
        {
            return idle ? IdleBeatSeconds : ActiveBeatSeconds;
        }

        // After failures in a row: 10, 20, 30, 30... seconds, or up to 5 minutes when idle.
        public static double RetrySeconds(int failures, bool idle)
        {
            double s = RetryFirstSeconds;
            for (int i = 1; i < failures && s < RetryIdleMaxSeconds; i++) s *= 2;
            return Math.Min(s, idle ? RetryIdleMaxSeconds : RetryActiveMaxSeconds);
        }

        // pending: the session holds something that is not in storage yet. paused: a resealed device waiting for its user,
        // which uploads only what changed.
        public UploadStep Next(bool pending, bool idle, bool paused, bool force, DateTime nowUtc)
        {
            if (force) return pending ? UploadStep.Change : UploadStep.Beat;
            if (paused && !pending) return UploadStep.None;
            double sinceTry = Since(nowUtc, lastTry);
            if (failures > 0 && sinceTry < (hold > 0 ? hold : RetrySeconds(failures, idle))) return UploadStep.None;
            if (pending) return sinceTry >= ChangeGap ? UploadStep.Change : UploadStep.None;
            return Since(nowUtc, lastOk) >= BeatSeconds(idle) ? UploadStep.Beat : UploadStep.None;
        }

        // built: seconds the build took, or a negative number when nothing was built.
        public void Done(DateTime nowUtc, bool ok, double built)
        {
            lastTry = nowUtc;
            if (built >= 0) buildSeconds = built;
            hold = 0;
            if (ok)
            {
                lastOk = nowUtc;
                failures = 0;
                fault = UploadFault.Other;
            }
            else failures++;
        }

        // The wait before the next try, set by Failed; 0 for the plain retry times above.
        double hold;
        UploadFault fault = UploadFault.Other;
        // Null: no jitter, so tests know every time. The agent sets one.
        public Random Jitter;

        // A failed upload of a known kind: throttled waits as long as the storage asks, a refused link stops the retries
        // (one check an hour), a proxy, TLS, a firewall or a full share are retried more slowly. See UploadRetry.
        public void Failed(DateTime nowUtc, UploadFault kind, TimeSpan? retryAfter, bool idle, double built)
        {
            Done(nowUtc, false, built);
            fault = kind;
            // A missing network is retried exactly as before 2.9: every 10, 20, then 30 seconds, so an outage is
            // measured to within half a minute. Each device has its own outage, so there is no crowd to spread.
            if (kind == UploadFault.Network || kind == UploadFault.Other) return;
            double s = UploadRetry.Seconds(kind, failures, idle, retryAfter);
            bool asked = retryAfter.HasValue && retryAfter.Value.TotalSeconds >= s;
            hold = UploadRetry.Jittered(s, asked, Jitter);
        }

        // The kind of the last failure, or Other after an upload that worked.
        public UploadFault Fault
        {
            get { return failures > 0 ? fault : UploadFault.Other; }
        }

        // The link was refused: uploads wait for the hourly check.
        public bool Stopped
        {
            get { return failures > 0 && fault == UploadFault.Refused; }
        }

        // The seconds from the last try to the next, while uploads fail.
        public double WaitSeconds(bool idle)
        {
            if (failures == 0) return 0;
            return hold > 0 ? hold : RetrySeconds(failures, idle);
        }

        public int Failures
        {
            get { return failures; }
        }

        // How long the last build took.
        public double BuildSeconds
        {
            get { return buildSeconds; }
        }
    }

    // The session as it was last built for upload: the JSON with the time of the upload left out, so a heartbeat only puts
    // the time in and packs it again, without masking and serialising the whole session again.
    public sealed class UploadBody
    {
        // The time the session is built with, found again in the JSON and replaced by the time of each upload.
        public static readonly DateTime Placeholder = new DateTime(2001, 2, 3, 4, 5, 6, 789, DateTimeKind.Utc);
        // As Session writes its times.
        const string Format = "yyyy'-'MM'-'dd'T'HH':'mm':'ss'.'fffK";

        byte[] head, tail;
        // A short hash of the content without the time: the same for every heartbeat, another one for every change.
        public string Content;
        // What the session looked like for ContentSignature when it was built, and when.
        public string Signature;
        public DateTime BuiltUtc;
        public double BuildSeconds;
        // Whether it was masked. A body is only used again for uploads with the same choice (Agent.Cycle).
        public bool Masked;

        static string Token(DateTime utc)
        {
            return "\"" + DateTime.SpecifyKind(utc, DateTimeKind.Utc).ToString(Format, CultureInfo.InvariantCulture) + "\"";
        }

        // Builds the session for upload: masked when mask is set. The session is left as it was.
        public static UploadBody Build(Session s, bool mask, string signature, DateTime nowUtc)
        {
            Stopwatch w = Stopwatch.StartNew();
            DateTime saved = s.SavedUtc;
            string json;
            s.SavedUtc = Placeholder;
            try { json = mask ? Secrets.MaskedCopy(s).ToJson() : s.ToJson(); }
            finally { s.SavedUtc = saved; }
            UploadBody b = new UploadBody();
            b.Signature = signature;
            b.BuiltUtc = nowUtc;
            b.Masked = mask;
            b.Content = ShortHash(json);
            string token = Token(Placeholder);
            int at = json.IndexOf(token, StringComparison.Ordinal);
            if (at < 0 || json.IndexOf(token, at + token.Length, StringComparison.Ordinal) >= 0)
            {
                // Not found once: the time cannot be put in later, so the session is serialised again at each upload.
                b.head = null;
                b.tail = null;
            }
            else
            {
                b.head = Encoding.UTF8.GetBytes(json.Substring(0, at));
                b.tail = Encoding.UTF8.GetBytes(json.Substring(at + token.Length));
            }
            w.Stop();
            b.BuildSeconds = w.Elapsed.TotalSeconds;
            return b;
        }

        public bool CanBeat
        {
            get { return head != null; }
        }

        // The gzip of the session with the time of the upload in it.
        public byte[] Pack(DateTime nowUtc)
        {
            if (head == null) throw new InvalidOperationException("This body cannot take another time.");
            byte[] token = Encoding.ASCII.GetBytes(Token(nowUtc));
            using (MemoryStream ms = new MemoryStream())
            {
                using (GZipStream gz = new GZipStream(ms, CompressionMode.Compress, true))
                {
                    gz.Write(head, 0, head.Length);
                    gz.Write(token, 0, token.Length);
                    gz.Write(tail, 0, tail.Length);
                }
                return ms.ToArray();
            }
        }

        public static string ShortHash(string text)
        {
            using (SHA256 h = SHA256.Create())
            {
                byte[] d = h.ComputeHash(Encoding.UTF8.GetBytes(text));
                StringBuilder b = new StringBuilder(32);
                for (int i = 0; i < 16; i++) b.Append(d[i].ToString("x2", CultureInfo.InvariantCulture));
                return b.ToString();
            }
        }
    }

    public static class AgentCadence
    {
        // Summary keys the agent adds for viewers of 2.2.1 and later. Older viewers read the summary by name and pass these by.
        // content: the short hash of the session without its upload time (UploadBody.Content); a viewer that has the session
        // with this hash does not need to read it again. beat: the most seconds the agent now waits between uploads.
        public const string MetaContent = "content", MetaBeat = "beat";

        // What is compared between two cycles to know whether the session changed: more than AgentData.Signature, which
        // decides when a deployment is idle and is kept as it is. Cheap: no serialising. The time zone and clock facts, which
        // each upload measures again, are left out; they go up with the next change or heartbeat.
        public static string ContentSignature(Session s)
        {
            ulong h = 14695981039346656037UL;
            h = Mix(h, s.Computer);
            h = Mix(h, s.User);
            h = Mix(h, s.OsVersion);
            h = Mix(h, s.Items.Count);
            foreach (Item i in s.Items)
            {
                h = Mix(h, i.Key);
                h = Mix(h, i.Name);
                h = Mix(h, i.StateName);
                h = Mix(h, i.StateUtc.Ticks);
                h = Mix(h, i.Percent.HasValue ? i.Percent.Value : -1);
                h = Mix(h, i.ExitCode.HasValue ? i.ExitCode.Value : long.MinValue);
                h = Mix(h, i.Reboot ? 1 : 0);
                h = Mix(h, i.LastUtc.Ticks);
                h = Mix(h, i.EndUtc.HasValue ? i.EndUtc.Value.Ticks : 0);
                h = Mix(h, i.Attempts.Count);
                h = Mix(h, i.Info.Count);
            }
            h = Mix(h, s.Events.Count);
            if (s.Events.Count > 0)
            {
                TEvent last = s.Events[s.Events.Count - 1];
                h = Mix(h, last.TimeUtc.Ticks);
                h = Mix(h, last.Text);
            }
            h = Mix(h, s.Findings.Count);
            foreach (Finding f in s.Findings)
            {
                h = Mix(h, f.Kind);
                h = Mix(h, f.Severity);
            }
            h = Mix(h, s.Notes.Count);
            // The device's app list: a new app or a new intent goes up soon. Its times are left out, so the hourly IME
            // check-in, which only makes them newer, rides on the next heartbeat instead of an upload of its own.
            if (s.Assigned != null)
            {
                h = Mix(h, s.Assigned.Count);
                foreach (AssignedApp a in s.Assigned)
                    if (a != null)
                    {
                        h = Mix(h, a.Id);
                        h = Mix(h, a.Intent);
                        h = Mix(h, a.Target);
                    }
            }
            h = Mix(h, s.Names.Count);
            h = Mix(h, s.Aliases.Count);
            foreach (Pair p in s.Info)
            {
                if (p == null || DeviceClock.IsFact(p.Key)) continue;
                h = Mix(h, p.Key);
                h = Mix(h, p.Value);
            }
            if (s.Outages != null)
            {
                h = Mix(h, s.Outages.Count);
                foreach (NetOutage o in s.Outages)
                    if (o != null)
                    {
                        h = Mix(h, o.FromUtc.Ticks);
                        h = Mix(h, o.ToUtc.Ticks);
                        h = Mix(h, o.Failures);
                    }
            }
            return h.ToString("x16", CultureInfo.InvariantCulture);
        }

        static ulong Mix(ulong h, string s)
        {
            if (s == null) return Mix(h, -7L);
            foreach (char c in s)
            {
                h ^= c;
                h *= 1099511628211UL;
            }
            return Mix(h, (long)s.Length);
        }

        static ulong Mix(ulong h, long v)
        {
            for (int k = 0; k < 8; k++)
            {
                h ^= (byte)(v >> (8 * k));
                h *= 1099511628211UL;
            }
            return h;
        }

        // The agent works below normal priority, so the apps and scripts of the deployment come first. Its reads after the
        // first are small, and its uploads wait for the CPU share above. Never throws.
        public static void LowerPriority(Action<string> log)
        {
            try
            {
                using (Process p = Process.GetCurrentProcess())
                    if (p.PriorityClass == ProcessPriorityClass.Normal || p.PriorityClass == ProcessPriorityClass.AboveNormal || p.PriorityClass == ProcessPriorityClass.High)
                        p.PriorityClass = ProcessPriorityClass.BelowNormal;
            }
            catch (Exception ex)
            {
                if (log != null) log("Could not lower the priority of the agent: " + ex.Message);
            }
        }
    }
}

namespace TrackVice
{
    using System;
    using System.Diagnostics;
    using System.Globalization;
    using System.Text;

    // The time the reads of the device took, by part, so agent.log can say what the agent costs on a real device.
    public sealed class ReadCost
    {
        public const int Events = 0, Logs = 1, Names = 2, Registry = 3, Wmi = 4;
        static readonly string[] Labels = { "event logs", "log files", "app names", "registry", "WMI" };
        readonly double[] ms = new double[Labels.Length];
        readonly double[] max = new double[Labels.Length];
        public int Reads;

        // Adds the time since the stopwatch was last restarted to a part, and restarts it.
        public void Add(int part, Stopwatch w)
        {
            double t = w.Elapsed.TotalMilliseconds;
            ms[part] += t;
            if (t > max[part]) max[part] = t;
            w.Reset();
            w.Start();
        }

        public double Total
        {
            get { double t = 0; foreach (double x in ms) t += x; return t; }
        }

        // "120 reads, 3.1 ms a read: log files 2.0 ms (most 40 ms), ..." Then starts counting again.
        public string TakeLine()
        {
            if (Reads == 0) return null;
            StringBuilder b = new StringBuilder();
            b.Append(Reads.ToString(CultureInfo.InvariantCulture)).Append(" reads, ").Append(F(Total / Reads)).Append(" a read:");
            for (int i = 0; i < Labels.Length; i++)
            {
                b.Append(i == 0 ? " " : ", ").Append(Labels[i]).Append(' ').Append(F(ms[i] / Reads)).Append(" (most ").Append(F(max[i])).Append(')');
                ms[i] = 0;
                max[i] = 0;
            }
            Reads = 0;
            return b.ToString();
        }

        static string F(double v)
        {
            return v.ToString(v < 10 ? "0.0" : "0", CultureInfo.InvariantCulture) + " ms";
        }
    }
}

namespace TrackVice
{
    using System;
    using System.Globalization;

    // Writes to agent.log, every 30 minutes and at the end, what the reads and the uploads cost since the line before.
    public sealed class AgentCostLog
    {
        public static readonly TimeSpan Every = TimeSpan.FromMinutes(30);
        readonly Action<string> log;
        DateTime next = DateTime.MinValue;
        int uploads, builds, beats;
        long bytes;

        public AgentCostLog(Action<string> log)
        {
            this.log = log;
        }

        public void Cycle(Engine e, Agent a, DateTime nowUtc, bool final)
        {
            if (next == DateTime.MinValue) next = nowUtc + Every;
            if (!final && nowUtc < next && nowUtc > next - Every - Every) return;
            next = nowUtc + Every;
            ReadCost c = e == null ? null : e.Cost;
            string reads = c == null ? null : c.TakeLine();
            string line = "Cost: " + (reads ?? "no reads") + ". Uploads " + (a.Uploads - uploads).ToString(CultureInfo.InvariantCulture)
                + " (" + (a.Builds - builds).ToString(CultureInfo.InvariantCulture) + " built, " + (a.Beats - beats).ToString(CultureInfo.InvariantCulture) + " heartbeats), "
                + ((a.Bytes - bytes) / 1024).ToString(CultureInfo.InvariantCulture) + " KB, the last build took " + (a.Cadence.BuildSeconds * 1000).ToString("0", CultureInfo.InvariantCulture) + " ms.";
            uploads = a.Uploads;
            builds = a.Builds;
            beats = a.Beats;
            bytes = a.Bytes;
            if (log != null) log(line);
        }
    }
}
