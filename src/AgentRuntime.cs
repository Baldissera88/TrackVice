namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.Globalization;
    using System.IO;
    using System.Runtime.InteropServices;
    using System.Text;
    using System.Threading;

    // Time that only goes forward, in milliseconds since Windows started. Setting the clock does not move it, and
    // it goes on while the device sleeps. Waiting is measured with it, never with the clock.
    public static class AgentTicks
    {
        [DllImport("kernel32.dll")]
        static extern ulong GetTickCount64();

        static readonly Stopwatch watch = Stopwatch.StartNew();
        static bool noKernel;

        public static long NowMs()
        {
            if (!noKernel)
            {
                try { return (long)GetTickCount64(); }
                catch (Exception) { noKernel = true; }
            }
            // Not on Windows: the time since this process started.
            return watch.ElapsedMilliseconds;
        }
    }

    // Tells a clock that was set from a clock that ran: the clock moved more, or less, than the time that passed.
    public sealed class ClockJump
    {
        // A smaller difference is the clock being kept right, and is left alone.
        public static readonly TimeSpan Least = TimeSpan.FromHours(1);

        bool any;
        DateTime lastUtc;
        long lastMs;

        // How far the clock was set since the call before: zero, or more than an hour forward or back.
        public TimeSpan Note(DateTime nowUtc, long tickMs)
        {
            TimeSpan jump = TimeSpan.Zero;
            if (any)
            {
                TimeSpan clock = nowUtc - lastUtc, real = TimeSpan.FromMilliseconds(tickMs - lastMs);
                // Ticks that went back: Windows started again, and nothing can be said.
                if (tickMs >= lastMs && (clock - real).Duration() >= Least) jump = clock - real;
            }
            any = true;
            lastUtc = nowUtc;
            lastMs = tickMs;
            return jump;
        }

        public static string Text(TimeSpan jump)
        {
            TimeSpan d = jump.Duration();
            string size = d.TotalDays >= 2 ? ((int)d.TotalDays).ToString(CultureInfo.InvariantCulture) + " days"
                : d.TotalHours >= 2 ? ((int)d.TotalHours).ToString(CultureInfo.InvariantCulture) + " hours"
                : ((int)d.TotalMinutes).ToString(CultureInfo.InvariantCulture) + " minutes";
            return "The clock of the device was set " + (jump > TimeSpan.Zero ? "forward" : "back") + " by " + size + ".";
        }
    }

    // How long no task sequence step has started, ended or changed, measured in time that passed.
    public sealed class QuietWatch
    {
        string seen;
        long sinceMs;

        public static string Signature(Session s)
        {
            int steps = 0, active = 0;
            long last = 0;
            foreach (Item i in s.Items)
            {
                if (i.Kind != Kinds.Step) continue;
                steps++;
                if (States.IsActive(i.State)) active++;
                if (i.LastUtc.Ticks > last) last = i.LastUtc.Ticks;
            }
            return steps.ToString(CultureInfo.InvariantCulture) + "/" + active.ToString(CultureInfo.InvariantCulture) + "/" + last.ToString(CultureInfo.InvariantCulture);
        }

        public TimeSpan Note(Session s, long tickMs)
        {
            string now = Signature(s);
            if (seen == null || now != seen || tickMs < sinceMs)
            {
                seen = now;
                sinceMs = tickMs;
            }
            return TimeSpan.FromMilliseconds(tickMs - sinceMs);
        }
    }

    // Holds the removal of the agent back for a while when its last upload does not get through: a laptop that wakes
    // after the weekend has no network in its first seconds.
    public sealed class LastUploadWait
    {
        public const int MaxMinutes = 30;
        public const int TrySeconds = 60;

        long sinceMs = -1, triedMs = -1;
        public bool Told;

        // tryUpload makes the upload and says whether it got through. True: wait, the agent is not removed in this cycle.
        public bool Hold(long tickMs, Func<bool> tryUpload)
        {
            if (sinceMs < 0 || tickMs < sinceMs) sinceMs = tickMs;
            if (tickMs - sinceMs >= MaxMinutes * 60000L) return false;
            if (triedMs >= 0 && tickMs >= triedMs && tickMs - triedMs < TrySeconds * 1000L) return true;
            triedMs = tickMs;
            return !tryUpload();
        }

        public void Reset()
        {
            sinceMs = -1;
            triedMs = -1;
            Told = false;
        }

        public const string Text = "The last upload before the agent is removed did not get through. Waiting up to 30 minutes for the network.";
    }

    // Keeps one failed cycle from ending the agent, and keeps agent.log readable when every cycle fails.
    public sealed class CycleGuard
    {
        readonly Action<string> log;
        string told;
        public int Failed, InRow;

        public CycleGuard(Action<string> log)
        {
            this.log = log;
        }

        public void Fail(Exception ex)
        {
            Failed++;
            InRow++;
            string text = ex.GetType().Name + ": " + ex.Message;
            if (text == told && InRow % 240 != 0) return;
            told = text;
            if (log != null) log("A cycle failed and the agent goes on: " + AgentEnd.Describe(ex));
        }

        public void Worked()
        {
            if (InRow > 0 && log != null) log("The cycles work again after " + InRow + " that failed.");
            InRow = 0;
            told = null;
        }
    }

    // Why the agent ended, written to agent.log, and what the next start can say about a run that ended without a line.
    public static class AgentEnd
    {
        public const string Mark = "Agent ends: ";
        public const string RemovedLine = "Agent removed.";

        // The kind and text of an error with the place it came from, on one line, without the values of the session.
        public static string Describe(Exception ex)
        {
            if (ex == null) return "no error";
            StringBuilder b = new StringBuilder();
            b.Append(ex.GetType().Name).Append(": ").Append(OneLine(ex.Message));
            string at = Where(ex);
            if (at != null) b.Append(" (in ").Append(at).Append(")");
            if (ex.InnerException != null) b.Append(" Caused by ").Append(ex.InnerException.GetType().Name).Append(": ").Append(OneLine(ex.InnerException.Message));
            string text = Secrets.Mask(b.ToString());
            return text.Length > 600 ? text.Substring(0, 600) + "…" : text;
        }

        static string OneLine(string s)
        {
            return (s ?? "").Replace("\r", " ").Replace("\n", " ").Trim();
        }

        // The first two frames of the stack: method names only.
        static string Where(Exception ex)
        {
            string st = ex.StackTrace;
            if (string.IsNullOrEmpty(st)) return null;
            List<string> frames = new List<string>();
            foreach (string line in st.Split('\n'))
            {
                string l = line.Trim();
                if (l.StartsWith("at ", StringComparison.Ordinal)) l = l.Substring(3);
                int paren = l.IndexOf('(');
                if (paren > 0) l = l.Substring(0, paren);
                l = l.Trim();
                if (l.Length == 0) continue;
                frames.Add(l);
                if (frames.Count == 2) break;
            }
            return frames.Count == 0 ? null : string.Join(" < ", frames.ToArray());
        }

        // True when the last line of agent.log says how the run ended.
        public static bool SaidEnd(string lastLine)
        {
            if (string.IsNullOrEmpty(lastLine)) return true;
            return lastLine.IndexOf(Mark, StringComparison.Ordinal) >= 0 || lastLine.IndexOf(RemovedLine, StringComparison.Ordinal) >= 0
                || lastLine.IndexOf(" installed.", StringComparison.Ordinal) >= 0 || lastLine.IndexOf("so this one ends", StringComparison.Ordinal) >= 0;
        }

        // The time at the start of a line of agent.log (local time), or null.
        public static DateTime? TimeOf(string line)
        {
            DateTime t;
            if (line != null && line.Length >= 19 && DateTime.TryParseExact(line.Substring(0, 19), "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out t)) return t;
            return null;
        }

        // What a new start writes about the run before, or null when that run said how it ended, or there was none.
        // bootLocal: when Windows started, in local time, or null when it is not known.
        public static string Earlier(string lastLine, DateTime? bootLocal)
        {
            if (SaidEnd(lastLine)) return null;
            DateTime? t = TimeOf(lastLine);
            if (!t.HasValue) return null;
            string at = t.Value.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            if (bootLocal.HasValue && bootLocal.Value > t.Value.AddSeconds(-30))
                return "The run before wrote its last line at " + at + " and Windows has started since then: it ended with Windows.";
            return "The run before wrote its last line at " + at + " and did not say that it ended, and Windows has run since before that: the process was ended from outside, the device was shut down with fast startup, or it failed without a line.";
        }

        public static string LastLine(string path)
        {
            try
            {
                if (!File.Exists(path)) return null;
                string last = null;
                foreach (string l in File.ReadAllLines(path))
                    if (l.Trim().Length > 0) last = l;
                return last;
            }
            catch (Exception) { return null; }
        }
    }

    // The scheduled task of an agent installed before 3.1.6 starts at boot only. An agent that updated itself is not
    // installed again, so it gives its task the repetition when it starts.
    public static class AgentTaskRepeat
    {
        public const string Interval = "PT15M";

        public static bool Has(string taskXml)
        {
            return taskXml != null && taskXml.IndexOf("<Repetition>", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        // The task is ours to change when it runs exe with /agent as SYSTEM, as Agent.TaskXml writes it.
        public static bool Ours(string taskXml, string exe)
        {
            if (string.IsNullOrEmpty(taskXml) || string.IsNullOrEmpty(exe)) return false;
            AgentCheck.TaskFacts t = AgentCheck.ParseTask(taskXml);
            if (t == null || t.Actions != 1) return false;
            return string.Equals((t.Command ?? "").Trim('"'), exe, StringComparison.OrdinalIgnoreCase) && (t.Arguments ?? "").Trim() == "/agent"
                && (t.UserId == "S-1-5-18" || string.Equals(t.UserId, "SYSTEM", StringComparison.OrdinalIgnoreCase));
        }

        // Never stops the agent: without the repetition the task works as it did. register returns schtasks' code.
        public static bool Ensure(Func<string> readXml, string exe, Func<int> register, Action<string> log)
        {
            try
            {
                string xml = readXml();
                if (Has(xml) || !Ours(xml, exe)) return false;
                int rc = register();
                if (rc != 0)
                {
                    log("The scheduled task could not be given its repetition (schtasks returned " + rc + "). It starts the agent with Windows, as before.");
                    return false;
                }
                log("The scheduled task now starts the agent again within 15 minutes when it is not running.");
                return true;
            }
            catch (Exception ex)
            {
                Exception e = ex is System.Reflection.TargetInvocationException && ex.InnerException != null ? ex.InnerException : ex;
                log("Could not check the repetition of the scheduled task: " + e.Message);
                return false;
            }
        }
    }

    // What the agent's loops need from the device. Tests give another one, with a clock and a store of their own.
    public class AgentRunHost
    {
        public virtual DateTime UtcNow
        {
            get { return DateTime.UtcNow; }
        }

        public virtual long TickMs
        {
            get { return AgentTicks.NowMs(); }
        }

        public virtual void Sleep(int ms)
        {
            Thread.Sleep(ms);
        }

        public virtual Engine NewEngine(bool wmi, bool events)
        {
            return Engine.ForLive(0, wmi, events, 2000);
        }

        public virtual void Read(Engine e)
        {
            e.Apply(e.Poll());
        }

        public virtual ISessionStore Open(string upload)
        {
            return Stores.Open(upload);
        }

        // ---- the installed agent ----

        public virtual string Reg(string name)
        {
            return Agent.RegValue(name);
        }

        public virtual void SetReg(string name, string value)
        {
            Agent.SetRegValue(name, value);
        }

        public virtual void Log(string text)
        {
            Agent.Log(text);
        }

        public virtual string InstallDir
        {
            get { return Agent.InstallDir; }
        }

        // Null with created false: an agent runs already.
        public virtual Mutex Single(out bool created)
        {
            return AgentGuard.Single(WinAgentHost.MutexName, out created);
        }

        // True when another process runs the installed agent's exe: then the scheduled task only tried to start a second one.
        public virtual bool InstalledAgentRuns()
        {
            return Agent.InstalledRuns();
        }

        // What an installed agent does to the device before its loop starts.
        public virtual void Starting()
        {
            Agent.StartInstalled();
        }

        public virtual bool RemovalAsked()
        {
            return Agent.RemovalIsAsked();
        }

        public virtual void Remove()
        {
            Agent.Remove();
        }

        // When Windows started, in local time, or null.
        public virtual DateTime? BootLocal
        {
            get
            {
                try { return DateTime.Now.AddMilliseconds(-TickMs); }
                catch (Exception) { return null; }
            }
        }
    }
}
