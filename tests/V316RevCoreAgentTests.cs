namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.IO;
    using System.Net;
    using System.Threading;

    // 3.1.6: the installed agent's loop from start to end, with what happens to a real device in between: restarts, a
    // clock that is set forward and back, storage that cannot be reached, a second start by the task, and the two limits.
    public static class V316RevCoreAgentTests
    {
        static readonly DateTime T0 = new DateTime(2026, 11, 2, 8, 0, 0, DateTimeKind.Utc);

        public static void Run()
        {
            string only = Environment.GetEnvironmentVariable("REVONLY");
            if (only == null || only == "restarts") TwoRestarts();
            if (only == null || only == "clock") ClockSet(3);
            if (only == null || only == "clock") ClockSet(-3);
            if (only == null || only == "gone") StoreGoneForAnHour();
            if (only == null || only == "limits") Limits();
            if (only == null || only == "second") SecondStart();
        }

        // Windows restarts: the process is gone without a word.
        sealed class Killed : Exception { }

        sealed class Store : ISessionStore
        {
            readonly ISessionStore inner;
            public bool Down;
            public int Puts, Refused;
            public readonly List<long> PutTicks = new List<long>();
            public Func<long> Tick;

            public Store(ISessionStore s)
            {
                inner = s;
            }

            public string Title
            {
                get { return inner.Title; }
            }

            public void Put(string name, byte[] data, Dictionary<string, string> meta)
            {
                if (Down)
                {
                    Refused++;
                    throw new WebException("The remote name could not be resolved", WebExceptionStatus.NameResolutionFailure);
                }
                Puts++;
                if (Tick != null && name.StartsWith(AgentData.Prefix, StringComparison.Ordinal)) PutTicks.Add(Tick());
                inner.Put(name, data, meta);
            }

            public List<StoreEntry> List(string prefix)
            {
                return inner.List(prefix);
            }

            public byte[] Get(string name)
            {
                return inner.Get(name);
            }
        }

        // The device: time passes only when the agent sleeps. The registry, the store and the demo's position outlive a
        // restart; the engine does not, as on a device.
        sealed class Host : AgentRunHost
        {
            public DateTime Clock = T0;
            public long Ticks = 100000;
            public Dictionary<string, string> Registry = new Dictionary<string, string>();
            public readonly List<string> Lines = new List<string>();
            public Store Store;
            public string Demo = "autopilot";
            public double Speed = 1, Played;
            double readTo = -1;
            public bool Removed, OtherHolds, NameTaken, InstalledRunning;
            public int Cycles, Started, KillAt = -1;
            public Action<int> Before;
            Engine engine;

            public override DateTime UtcNow
            {
                get { return Clock; }
            }

            public override long TickMs
            {
                get { return Ticks; }
            }

            public override void Sleep(int ms)
            {
                if (KillAt >= 0 && Cycles >= KillAt) throw new Killed();
                Clock = Clock.AddMilliseconds(ms);
                Ticks += ms;
                Played += ms / 1000.0 * Speed;
            }

            public override Engine NewEngine(bool wmi, bool events)
            {
                engine = Engine.ForDemo(Demo, T0);
                readTo = -1;
                return engine;
            }

            public double Length
            {
                get { return Engine.ForDemo(Demo, T0).Player.Scenario.Length; }
            }

            public override void Read(Engine e)
            {
                Cycles++;
                if (Before != null) Before(Cycles);
                double to = Math.Min(Played, e.Player.Scenario.Length + 5);
                if (to == readTo) return;
                readTo = to;
                e.Apply(e.DemoTo(to));
            }

            public override ISessionStore Open(string upload)
            {
                return Store;
            }

            public override string Reg(string name)
            {
                string v;
                return Registry.TryGetValue(name, out v) ? v : null;
            }

            public override void SetReg(string name, string value)
            {
                Registry[name] = value;
            }

            public override void Log(string text)
            {
                if (Environment.GetEnvironmentVariable("REVDBG") != null) Console.WriteLine(Clock.ToString("u") + " c" + Cycles + " " + text);
                Lines.Add(text);
            }

            public override string InstallDir
            {
                get { return Path.Combine(Path.GetTempPath(), "tv316-revcore-agent"); }
            }

            public override Mutex Single(out bool created)
            {
                if (NameTaken) { created = true; return null; }
                created = !OtherHolds;
                return OtherHolds ? null : new Mutex();
            }

            public override bool InstalledAgentRuns()
            {
                return InstalledRunning;
            }

            public override void Starting()
            {
                Started++;
            }

            public override bool RemovalAsked()
            {
                return false;
            }

            public override void Remove()
            {
                Removed = true;
            }

            public bool Said(string part)
            {
                return Count(part) > 0;
            }

            public int Count(string part)
            {
                int n = 0;
                foreach (string l in Lines) if (l.IndexOf(part, StringComparison.Ordinal) >= 0) n++;
                return n;
            }

            public DateTime? Time(string name)
            {
                string v = Reg(name);
                DateTime t;
                if (!string.IsNullOrEmpty(v) && DateTime.TryParse(v, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out t)) return t;
                return null;
            }
        }

        static string NewDir(string name)
        {
            string dir = Path.Combine(Path.GetTempPath(), "tv316-revcore-" + name + "-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            return dir;
        }

        static Host NewHost(string dir, string demo, string keepHours)
        {
            Host h = new Host();
            h.Store = new Store(new FolderStore(dir));
            h.Store.Tick = delegate { return h.Ticks; };
            h.Demo = demo;
            h.Registry["Upload"] = dir;
            h.Registry["KeepHours"] = keepHours;
            h.Registry["MaxDays"] = "30";
            h.Registry["MdmPack"] = "0";
            return h;
        }

        static AgentOptions Installed()
        {
            AgentOptions o = new AgentOptions();
            o.MdmPack = false;
            o.IdleMinutes = 5;
            return o;
        }

        static int RunOnce(Host h)
        {
            try { return Agent.Run(Installed(), h); }
            catch (Killed) { return -1; }
        }

        static void Clean(string dir)
        {
            try { Directory.Delete(dir, true); } catch (Exception) { }
        }

        // The longest time between two uploads of the session, in minutes of time that passed, from a tick on.
        static double LongestGap(Store s, long fromTick, long toTick)
        {
            long last = fromTick, longest = 0;
            foreach (long t in s.PutTicks)
            {
                if (t < fromTick || t > toTick) continue;
                if (t - last > longest) longest = t - last;
                last = t;
            }
            if (toTick - last > longest) longest = toTick - last;
            return longest / 60000.0;
        }

        // An Autopilot deployment whose device restarts twice: three processes, one session, one removal.
        static void TwoRestarts()
        {
            string dir = NewDir("restarts");
            try
            {
                Host h = NewHost(dir, "office", "2");
                double length = h.Length;
                h.Speed = 2;
                h.KillAt = 40;
                T.Eq(-1, RunOnce(h), "restarts: the first process ends with Windows");
                string sid = h.Reg("SessionId"), started = h.Reg("StartedUtc");
                T.Check(!string.IsNullOrEmpty(sid) && !h.Removed, "restarts: the session is saved, nothing is removed");
                // Off for two minutes: the clock and the time that passed since Windows started.
                h.Clock = h.Clock.AddMinutes(2);
                h.Ticks = 5000;
                h.Played += 120 * h.Speed;
                h.KillAt = 140;
                T.Eq(-1, RunOnce(h), "restarts: the second process ends with Windows");
                h.Clock = h.Clock.AddMinutes(2);
                h.Ticks = 5000;
                h.Played += 120 * h.Speed;
                h.KillAt = -1;
                h.Before = delegate (int n) { if (h.Played > length + 10) h.Speed = 1; };
                T.Eq(0, RunOnce(h), "restarts: the third process runs to the end");
                T.Eq(3, h.Started, "restarts: three starts");
                T.Eq(3, h.Count("Agent " + TrackVice.Program.Version + " started, session " + sid), "restarts: each start goes on with the same session");
                T.Eq(started, h.Reg("StartedUtc"), "restarts: the start of the agent is kept");
                T.Check(!h.Said("The clock of the device was set"), "restarts: a restart is not taken for a clock that was set");
                T.Eq(1, h.Count("Deployment done"), "restarts: the deployment is done once");
                T.Check(h.Removed && h.Said("The deployment was done 2 hours ago. Removing the agent."), "restarts: removed the given hours after the end");
                List<StoreEntry> list = h.Store.List(AgentData.Prefix);
                T.Eq(1, list.Count, "restarts: one session in storage for the three processes");
                Session up = AgentData.Unpack(h.Store.Get(list[0].Name));
                T.Check(up.CountActive == 0 && up.Items.Count > 10, "restarts: and it is the whole deployment");
                T.Eq(2, h.Count("Windows has started since then: it ended with Windows.") + h.Count(AgentEnd.Mark + "it failed. Killed"), "restarts: the two ends are in the log");
                DateTime done = h.Time("DoneUtc") ?? DateTime.MinValue;
                T.Check(h.Clock - done >= TimeSpan.FromHours(2) && h.Clock - done < TimeSpan.FromHours(2) + TimeSpan.FromMinutes(1), "restarts: two hours after the deployment was done (" + (h.Clock - done) + ")");
            }
            finally { Clean(dir); }
        }

        // The clock is set by hours in the middle of the deployment, forward or back: the agent goes on uploading, calls
        // the deployment done once, and leaves the given hours of real time after it.
        static void ClockSet(int hours)
        {
            string name = "clock " + (hours > 0 ? "+" : "") + hours + " h: ";
            string dir = NewDir("clockset");
            try
            {
                Host h = NewHost(dir, "office", "2");
                double length = h.Length;
                h.Speed = 4;
                long jumpTick = 0, doneTick = 0;
                h.Before = delegate (int n)
                {
                    if (n == 60)
                    {
                        h.Clock = h.Clock.AddHours(hours);
                        jumpTick = h.Ticks;
                    }
                    if (h.Played > length + 10) h.Speed = 1;
                    if (doneTick == 0 && !string.IsNullOrEmpty(h.Reg("DoneUtc"))) doneTick = h.Ticks;
                };
                T.Eq(0, RunOnce(h), name + "the agent ends with 0");
                T.Check(h.Said("The clock of the device was set " + (hours > 0 ? "forward" : "back") + " by " + Math.Abs(hours) + " hours. The agent's times moved with it"), name + "the log says what happened");
                T.Eq(1, h.Count("The clock of the device was set"), name + "once");
                DateTime started = h.Time("StartedUtc").Value;
                T.Check((started - T0.AddHours(hours)).Duration() < TimeSpan.FromMinutes(1), name + "the saved start moved with the clock");
                T.Eq(1, h.Count("Deployment done"), name + "the deployment is done once");
                T.Check(h.Removed && h.Said("The deployment was done 2 hours ago. Removing the agent."), name + "removed for the usual reason");
                double after = (h.Ticks - doneTick) / 3600000.0;
                T.Check(doneTick > 0 && after >= 1.99 && after < 2.05, name + "two hours of time that passed after the deployment was done (" + after.ToString("0.00", CultureInfo.InvariantCulture) + ")");
                // While it deploys a change goes up within a minute or two, and an idle device sends a heartbeat every 10 minutes.
                double busy = LongestGap(h.Store, jumpTick, doneTick), idle = LongestGap(h.Store, doneTick, h.Ticks);
                T.Check(busy <= 6, name + "uploads go on after the clock was set (longest wait " + busy.ToString("0.0", CultureInfo.InvariantCulture) + " min)");
                T.Check(idle <= 12, name + "and the heartbeats of the idle device (longest wait " + idle.ToString("0.0", CultureInfo.InvariantCulture) + " min)");
                T.Check(!h.Said("Upload failed"), name + "no upload fails");
            }
            finally { Clean(dir); }
        }

        // Storage cannot be reached for an hour in the middle: the agent goes on, does not hammer, and catches up.
        static void StoreGoneForAnHour()
        {
            string dir = NewDir("gone");
            try
            {
                Host h = NewHost(dir, "office", "2");
                double length = h.Length;
                h.Speed = 0.5;
                long downAt = 0, upAt = 0;
                h.Before = delegate (int n)
                {
                    if (downAt == 0 && n == 40) { h.Store.Down = true; downAt = h.Ticks; }
                    if (h.Store.Down && h.Ticks - downAt >= 3600000) { h.Store.Down = false; upAt = h.Ticks; }
                    if (upAt > 0) h.Speed = 8;
                    if (h.Played > length + 10) h.Speed = 1;
                };
                T.Eq(0, RunOnce(h), "store gone: the agent ends with 0 once storage is back");
                T.Eq(1, h.Count("Upload failed: "), "store gone: the failure is logged once");
                T.Eq(1, h.Count("Upload works again."), "store gone: and that it works again");
                T.Check(h.Store.Refused > 3 && h.Store.Refused <= 130, "store gone: it tries again, but not in every cycle (" + h.Store.Refused + " tries in an hour)");
                long first = 0;
                foreach (long t in h.Store.PutTicks) if (t >= upAt) { first = t; break; }
                T.Check(first > 0 && first - upAt <= 5 * 60000, "store gone: the first upload comes within 5 minutes after storage is back (" + ((first - upAt) / 1000) + " s)");
                T.Check(!h.Said("A cycle failed"), "store gone: no cycle fails for it");
                T.Check(h.Removed && h.Said("The deployment was done 2 hours ago."), "store gone: the life of the agent ends as usual");
                List<StoreEntry> list = h.Store.List(AgentData.Prefix);
                T.Eq(1, list.Count, "store gone: one session");
                Session up = AgentData.Unpack(h.Store.Get(list[0].Name));
                T.Check(up.CountActive == 0 && up.Outages != null && up.Outages.Count >= 1, "store gone: the session is whole and says when uploads were not possible");
            }
            finally { Clean(dir); }
        }

        // Removed 48 hours after the end, and after 30 days when the deployment never ends, with no restart in between.
        static void Limits()
        {
            string dir = NewDir("limits");
            try
            {
                Host h = NewHost(dir, "office", "48");
                double length = h.Length;
                h.Speed = 8;
                long doneTick = 0;
                h.Before = delegate (int n)
                {
                    if (h.Played > length + 10) h.Speed = 1;
                    if (doneTick == 0 && !string.IsNullOrEmpty(h.Reg("DoneUtc"))) doneTick = h.Ticks;
                };
                T.Eq(0, RunOnce(h), "48 hours: ends with 0");
                double after = (h.Ticks - doneTick) / 3600000.0;
                T.Check(h.Removed && after >= 47.99 && after < 48.05, "48 hours: removed 48 hours after the deployment was done (" + after.ToString("0.00", CultureInfo.InvariantCulture) + ")");
                T.Check(h.Lines[h.Lines.Count - 1] == "The deployment was done 48 hours ago. Removing the agent.", "48 hours: the reason is the last line");
                T.Check(h.Store.Puts < 700, "48 hours: heartbeats, not an upload in every cycle (" + h.Store.Puts + ")");
                T.Check(LongestGap(h.Store, doneTick, h.Ticks) <= 12, "48 hours: a heartbeat at least every 12 minutes to the end");
            }
            finally { Clean(dir); }

            dir = NewDir("limit30");
            try
            {
                // A deployment that never ends (the demo leaves two items running), on a device that has run without a
                // restart since the agent was installed 30 days ago less an hour.
                Host h = NewHost(dir, "autopilot", "48");
                h.Registry["SessionId"] = "0123456789abcdef0123456789abcdef";
                h.Registry["StartedUtc"] = T0.AddDays(-30).AddHours(1).ToString("o", CultureInfo.InvariantCulture);
                h.Registry[AgentLifetime.SeenValue] = T0.AddMinutes(-1).ToString("o", CultureInfo.InvariantCulture);
                h.Speed = 20;
                T.Eq(0, RunOnce(h), "30 days: ends with 0");
                double days = (h.Clock - T0.AddDays(-30).AddHours(1)).TotalDays;
                T.Check(h.Removed && days >= 30 && days < 30.01, "30 days: removed at its longest stay without a restart (" + days.ToString("0.000", CultureInfo.InvariantCulture) + " days)");
                T.Check(h.Lines[h.Lines.Count - 1] == "Installed 30 days ago, the longest the agent stays. Removing the agent.", "30 days: the reason is the last line");
                T.Check(!h.Said("Deployment done"), "30 days: a deployment that never ended is not called done");
                T.Check(h.Store.Puts < 150, "30 days: a heartbeat a minute in the last hour, not an upload in every cycle (" + h.Store.Puts + ")");
                List<StoreEntry> list = h.Store.List(AgentData.Prefix);
                RemoteDeployment d = AgentData.ToDeployment(list[0], h.Clock);
                T.Check(h.Clock - d.LastUtc < TimeSpan.FromMinutes(1), "30 days: the last upload is made when the agent leaves");
            }
            finally { Clean(dir); }
        }

        // The task's repetition starts a second agent while the first runs.
        static void SecondStart()
        {
            string dir = NewDir("second");
            try
            {
                Host h = NewHost(dir, "autopilot", "2");
                h.Speed = 4;
                h.KillAt = 60;
                Host second = null;
                int rc2 = -5, putsBefore = 0, putsAfter = 0;
                string keyBefore = null, keyAfter = null;
                h.Before = delegate (int n)
                {
                    if (n != 30) return;
                    // The same device: the same registry key and the same storage.
                    second = new Host();
                    second.Store = h.Store;
                    second.Registry = h.Registry;
                    second.OtherHolds = true;
                    second.InstalledRunning = true;
                    putsBefore = h.Store.Puts;
                    keyBefore = string.Join("|", new List<string>(h.Registry.Values).ToArray());
                    rc2 = Agent.Run(Installed(), second);
                    putsAfter = h.Store.Puts;
                    keyAfter = string.Join("|", new List<string>(h.Registry.Values).ToArray());
                };
                RunOnce(h);
                T.Check(second != null && rc2 == 0, "second start: it ends with 0, so the task counts as run");
                T.Check(second.Cycles == 0 && second.Started == 0 && !second.Removed, "second start: it reads nothing and touches nothing on the device");
                T.Eq(putsBefore, putsAfter, "second start: it uploads nothing");
                T.Eq(keyBefore, keyAfter, "second start: it writes nothing to the agent's registry key");
                T.Eq(0, second.Lines.Count, "second start: and nothing to agent.log, every 15 minutes");
                T.Eq(1, h.Store.List(AgentData.Prefix).Count, "second start: one session in storage");

                // A program that is not the agent holds the agent's name, so the name cannot say whether an agent runs. The
                // installed agent that runs already still does: the second one ends.
                Host third = new Host();
                third.Store = h.Store;
                third.Registry = h.Registry;
                third.NameTaken = true;
                third.InstalledRunning = true;
                third.KillAt = 5;
                int puts = h.Store.Puts;
                int rc3 = RunOnce(third);
                T.Check(rc3 == 0 && third.Cycles == 0 && third.Started == 0, "name taken: a second agent does not run beside the installed one");
                T.Eq(puts, h.Store.Puts, "name taken: and uploads nothing");
                T.Eq(0, third.Lines.Count, "name taken: nothing in agent.log for it");

                // No agent runs: the one that starts goes on without the name, as before.
                Host alone = NewHost(NewDir("second-alone"), "autopilot", "2");
                alone.NameTaken = true;
                alone.KillAt = 5;
                RunOnce(alone);
                T.Check(alone.Cycles >= 5 && alone.Said("going on without it"), "name taken: an agent that is alone still starts");
            }
            finally { Clean(dir); }
        }
    }
}
