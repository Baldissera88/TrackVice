namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.IO;
    using System.Net;
    using System.Threading;
    using System.Xml;

    // 3.1.6: the agent's two loops run from start to end with a clock, a registry and a store of the test's own.
    public static class V316StabAgentTests
    {
        static readonly DateTime T0 = new DateTime(2026, 11, 2, 8, 0, 0, DateTimeKind.Utc);

        public static void Run()
        {
            Pieces();
            Task();
            WholeLife();
            ClockSetForward();
            ClockSetAtRestart();
            WakesWithoutNetwork();
            OtherAgent();
            RemovalAsked();
            LoopFails();
            TaskSequence();
            TaskSequenceClock();
            Installer();
        }

        // A store that can lose its network.
        sealed class FlakyStore : ISessionStore
        {
            readonly ISessionStore inner;
            public bool Down;
            public int Puts, Refused;

            public FlakyStore(ISessionStore s)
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

        // The device of the test: time passes only when the agent sleeps, and the demo deployment plays along with it.
        sealed class Host : AgentRunHost
        {
            public DateTime Clock = T0;
            public long Ticks = 100000;
            public readonly Dictionary<string, string> Registry = new Dictionary<string, string>();
            public readonly List<string> Lines = new List<string>();
            public FlakyStore Store;
            public Engine Demo;
            public double Speed = 1, Played;
            double readTo = -1;
            public bool Removed, Asked, OtherHolds, InstalledRunning;
            public int Cycles, Sleeps, ReadThrows, AskThrows, Started;
            // Called at the start of every cycle with its number.
            public Action<int> Before;
            public int StopAfter = 200000;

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
                Sleeps++;
                Clock = Clock.AddMilliseconds(ms);
                Ticks += ms;
                Played += ms / 1000.0 * Speed;
            }

            public override Engine NewEngine(bool wmi, bool events)
            {
                return Demo;
            }

            public override void Read(Engine e)
            {
                Cycles++;
                // The test has seen enough: the agent is asked to end, as /agent-remove does.
                if (Cycles >= StopAfter) Asked = true;
                if (Before != null) Before(Cycles);
                if (ReadThrows > 0)
                {
                    ReadThrows--;
                    throw new IOException("the log is in use");
                }
                // Once the demo has played to its end there is nothing new to read.
                double to = Math.Min(Played, e.Player.Scenario.Length + 5);
                if (to == readTo) return;
                readTo = to;
                e.Apply(e.DemoTo(to));
            }

            public override ISessionStore Open(string upload)
            {
                if (Store == null) throw new ArgumentException("The upload location is not a link or a folder.");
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
                if (Environment.GetEnvironmentVariable("STABDBG") != null) Console.WriteLine(Clock.ToString("u") + " c" + Cycles + " " + text);
                Lines.Add(text);
            }

            public override string InstallDir
            {
                get { return Path.Combine(Path.GetTempPath(), "tv316-stab-agent"); }
            }

            public override Mutex Single(out bool created)
            {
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
                if (AskThrows > 0)
                {
                    AskThrows--;
                    throw new UnauthorizedAccessException("Access to the path is denied.");
                }
                return Asked;
            }

            public override void Remove()
            {
                Removed = true;
            }

            public bool Said(string part)
            {
                foreach (string l in Lines) if (l.IndexOf(part, StringComparison.Ordinal) >= 0) return true;
                return false;
            }

            public int Count(string part)
            {
                int n = 0;
                foreach (string l in Lines) if (l.IndexOf(part, StringComparison.Ordinal) >= 0) n++;
                return n;
            }
        }

        static string NewDir(string name)
        {
            string dir = Path.Combine(Path.GetTempPath(), "tv316-stab-" + name + "-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            return dir;
        }

        static Host NewHost(string dir, string demo)
        {
            Host h = new Host();
            h.Store = new FlakyStore(new FolderStore(dir));
            h.Demo = Engine.ForDemo(demo, T0);
            h.Registry["Upload"] = dir;
            h.Registry["KeepHours"] = "2";
            h.Registry["MaxDays"] = "30";
            h.Registry["MdmPack"] = "0";
            return h;
        }

        static AgentOptions Installed()
        {
            // Idle after 5 quiet minutes and removed 2 hours after the deployment, so the test has fewer cycles to run.
            AgentOptions o = new AgentOptions();
            o.MdmPack = false;
            o.IdleMinutes = 5;
            return o;
        }

        static void Pieces()
        {
            ClockJump c = new ClockJump();
            T.Check(c.Note(T0, 1000) == TimeSpan.Zero, "clock: the first reading says nothing");
            T.Check(c.Note(T0.AddSeconds(15), 16000) == TimeSpan.Zero, "clock: time that passed is no jump");
            T.Check(c.Note(T0.AddSeconds(15).AddMinutes(20), 17000) == TimeSpan.Zero, "clock: a small correction is left alone");
            TimeSpan j = c.Note(T0.AddDays(40), 19000);
            T.Check(j > TimeSpan.FromDays(39) && j < TimeSpan.FromDays(41), "clock: 40 days forward in two seconds is a jump");
            T.Check(c.Note(T0.AddDays(40).AddHours(60), 19000 + 60 * 3600000L) == TimeSpan.Zero, "clock: a weekend asleep is time that passed, not a jump");
            j = c.Note(T0, 19000 + 60 * 3600000L + 2000);
            T.Check(j < TimeSpan.FromDays(-40), "clock: set back is a jump too");
            T.Check(c.Note(T0.AddSeconds(2), 500) == TimeSpan.Zero, "clock: after a restart of Windows nothing is said");
            T.Check(ClockJump.Text(TimeSpan.FromDays(40)).Contains("forward by 40 days") && ClockJump.Text(TimeSpan.FromHours(-3)).Contains("back by 3 hours"), "clock: the line says which way and how far");

            AgentLifetime life = new AgentLifetime(T0, 48, 30);
            life.DoneUtc = T0.AddHours(1);
            life.Moved(TimeSpan.FromDays(40));
            T.Check(life.InstalledUtc == T0.AddDays(40) && life.DoneUtc == T0.AddHours(1).AddDays(40), "lifetime: both times move with the clock");
            T.Check(!life.Check(new Session(), false, T0.AddDays(40).AddMinutes(1)).Remove, "lifetime: 40 days on the clock, one minute of life: not removed");

            T.Check(AgentLifetime.RestartJump(T0, null, null, T0.AddDays(40), "30") == TimeSpan.Zero, "restart: an agent before 3.1.6 wrote no time, and nothing changes for it");
            T.Check(AgentLifetime.RestartJump(T0, T0.AddMinutes(10), null, T0.AddDays(40), "30") == TimeSpan.FromDays(40) - TimeSpan.FromMinutes(10), "restart: a new agent that finds 40 days gone had its clock set");
            T.Check(AgentLifetime.RestartJump(T0, T0.AddDays(29), null, T0.AddDays(40), "30") == TimeSpan.Zero, "restart: an agent that ran for 29 days is at its longest stay");
            T.Check(AgentLifetime.RestartJump(T0, T0.AddMinutes(10), T0.AddMinutes(9), T0.AddDays(40), "30") == TimeSpan.Zero, "restart: a finished deployment is not followed again");
            T.Check(AgentLifetime.RestartJump(T0, T0.AddMinutes(10), null, T0.AddDays(3), "30") == TimeSpan.Zero, "restart: three days off is three days");
            T.Check(AgentLifetime.RestartJump(T0, T0.AddDays(5), null, T0.AddDays(2), "30") == TimeSpan.FromDays(-3), "restart: a clock that went back is a jump");

            QuietWatch q = new QuietWatch();
            Session s = new Session();
            T.Check(q.Note(s, 1000) == TimeSpan.Zero && q.Note(s, 61000) == TimeSpan.FromMinutes(1), "quiet: counts the time that passed");
            Item step = new Item();
            step.Key = "ts:1:Apply Operating System";
            step.Kind = Kinds.Step;
            step.State = State.Succeeded;
            step.LastUtc = T0;
            s.Items.Add(step);
            T.Check(q.Note(s, 62000) == TimeSpan.Zero, "quiet: a new step starts the count again");
            T.Eq(null, TsEnd.Check(s, TimeSpan.FromMinutes(29), 30), "quiet: 29 minutes are not the end");
            T.Check(TsEnd.Check(s, TimeSpan.FromMinutes(30), 30) != null, "quiet: 30 minutes are");
            T.Eq(null, TsEnd.Check(new Session(), TimeSpan.FromHours(9), 30), "quiet: no end before any step was seen");

            LastUploadWait w = new LastUploadWait();
            int tries = 0;
            Func<bool> fail = delegate { tries++; return false; };
            T.Check(w.Hold(0, fail) && tries == 1, "last upload: a failed one holds the removal");
            T.Check(w.Hold(15000, fail) && tries == 1, "last upload: tried once a minute, not in every cycle");
            T.Check(w.Hold(61000, fail) && tries == 2, "last upload: tried again after a minute");
            T.Check(!w.Hold(61000 + 60000, delegate { return true; }), "last upload: once it gets through, the agent is removed");
            T.Check(!new LastUploadWait().Hold(5, delegate { return true; }), "last upload: one that works holds nothing");
            w = new LastUploadWait();
            w.Hold(0, fail);
            T.Check(!w.Hold(30 * 60000L, fail), "last upload: after 30 minutes the agent is removed anyway");

            List<string> log = new List<string>();
            CycleGuard g = new CycleGuard(delegate (string x) { log.Add(x); });
            for (int i = 0; i < 10; i++) g.Fail(new InvalidOperationException("no key"));
            T.Eq(1, log.Count, "guard: the same failure is written once, not in every cycle");
            g.Worked();
            T.Check(log.Count == 2 && log[1].Contains("after 10 that failed"), "guard: and that it works again");

            string d = AgentEnd.Describe(new InvalidOperationException("Could not read https://contoso.blob.core.windows.net/tv?sv=2024&sig=abcDEF123456789012345678901234567890%3D"));
            T.Check(d.StartsWith("InvalidOperationException: ") && !d.Contains("abcDEF1234567890"), "end: the line names the error and holds no signature: " + d);
            T.Eq(null, AgentEnd.Earlier("2026-11-02 08:00:00 Agent removed.", null), "earlier run: one that said its end needs no line");
            T.Eq(null, AgentEnd.Earlier(null, null), "earlier run: a first start needs no line");
            string e1 = AgentEnd.Earlier("2026-11-02 08:00:00 First upload done, 12 items.", new DateTime(2026, 11, 2, 9, 0, 0));
            T.Check(e1 != null && e1.Contains("ended with Windows"), "earlier run: Windows started since the last line");
            string e2 = AgentEnd.Earlier("2026-11-02 08:00:00 First upload done, 12 items.", new DateTime(2026, 11, 1, 9, 0, 0));
            T.Check(e2 != null && e2.Contains("ended from outside") && e2.Contains("2026-11-02 08:00:00"), "earlier run: ended while Windows ran, with the time of its last line");
        }

        static void Task()
        {
            string exe = @"C:\Program Files\TrackVice Agent\TrackVice.exe";
            string xml = Agent.TaskXml(exe);
            XmlDocument doc = new XmlDocument();
            doc.LoadXml(xml.Replace("encoding=\"UTF-16\"", ""));
            XmlNamespaceManager ns = new XmlNamespaceManager(doc.NameTable);
            ns.AddNamespace("t", "http://schemas.microsoft.com/windows/2004/02/mit/task");
            XmlNode rep = doc.SelectSingleNode("/t:Task/t:Triggers/t:BootTrigger/t:Repetition", ns);
            T.Check(rep != null && rep["Interval"].InnerText == "PT15M" && rep["StopAtDurationEnd"].InnerText == "false" && rep["Duration"] == null, "task: the boot trigger repeats every 15 minutes with no end");
            T.Eq(1, doc.SelectNodes("/t:Task/t:Triggers/*", ns).Count, "task: still one trigger");
            T.Eq("IgnoreNew", doc.SelectSingleNode("/t:Task/t:Settings/t:MultipleInstancesPolicy", ns).InnerText, "task: a running agent is never started twice");
            T.Check(AgentTaskRepeat.Has(xml) && !AgentTaskRepeat.Has(Agent.TaskXml(exe, true, false)), "task: the repetition is seen in a definition");
            T.Check(AgentCheck.ParseTask(xml).Boot, "task: Check the agent still finds the boot trigger");

            // Windows refuses the repetition: the task of 3.1.5 is registered.
            List<string> written = new List<string>(), log = new List<string>();
            int calls = 0;
            int rc = Agent.CreateTask("t.xml", exe, delegate (string x) { written.Add(x); }, delegate (string a) { calls++; return calls <= 2 ? 1 : 0; }, delegate (string x) { log.Add(x); });
            T.Check(rc == 0 && written.Count == 3 && !AgentTaskRepeat.Has(written[2]) && written[2].Contains("SecurityDescriptor"), "task: without the repetition when Windows refuses it");
            T.Check(log.Count == 2 && log[1].Contains("start with Windows only"), "task: and the log says so");

            // An agent that updated itself from 3.1.5 gives its task the repetition.
            string old = Agent.TaskXml(exe, true, false);
            int registered = 0;
            log.Clear();
            T.Check(AgentTaskRepeat.Ensure(delegate { return old; }, exe, delegate { registered++; return 0; }, delegate (string x) { log.Add(x); }) && registered == 1, "task: an old definition is registered again");
            T.Check(log.Count == 1 && log[0].Contains("within 15 minutes"), "task: and the log says what changed");
            T.Check(!AgentTaskRepeat.Ensure(delegate { return xml; }, exe, delegate { registered++; return 0; }, delegate (string x) { }) && registered == 1, "task: a definition with the repetition is left alone");
            T.Check(!AgentTaskRepeat.Ensure(delegate { return old.Replace("/agent", "/agent /no-mask"); }, exe, delegate { registered++; return 0; }, delegate (string x) { }) && registered == 1, "task: a task someone changed is left alone");
            T.Check(!AgentTaskRepeat.Ensure(delegate { return old; }, @"C:\Other\TrackVice.exe", delegate { registered++; return 0; }, delegate (string x) { }) && registered == 1, "task: a task for another exe is left alone");
            T.Check(!AgentTaskRepeat.Ensure(delegate { throw new InvalidOperationException("no scheduler"); }, exe, delegate { registered++; return 0; }, delegate (string x) { log.Add(x); }) && registered == 1, "task: a scheduler that cannot be read does not stop the agent");
            string src = File.ReadAllText(Path.Combine("src", "Agent.cs"));
            T.Check(src.Contains("AgentTaskRepeat.Ensure(task.ReadXml, exe, delegate { return RegisterTask(InstallDir, exe); }, Log);"), "task: the installed agent checks its task when it starts");
        }

        // Start, deployment, network gone, a part that throws, done, 48 hours, removed.
        static void WholeLife()
        {
            string dir = NewDir("life");
            try
            {
                Host h = NewHost(dir, "office");
                double length = h.Demo.Player.Scenario.Length;
                h.Speed = 8;
                bool wasDown = false;
                h.Before = delegate (int n)
                {
                    // The network is gone for a while in the middle, one read fails, and one cycle fails outside every part.
                    h.Store.Down = n >= 40 && n < 70;
                    if (h.Store.Down) wasDown = true;
                    if (n == 20) h.ReadThrows = 1;
                    if (n == 25) h.AskThrows = 1;
                    // Once the deployment is over, time goes faster for the test: 15 seconds of sleep are 15 seconds.
                    if (h.Played > length + 10) h.Speed = 1;
                };
                int rc = Agent.Run(Installed(), h);
                T.Eq(0, rc, "life: the agent ends with 0");
                T.Check(h.Removed, "life: it removed itself");
                T.Eq(1, h.Started, "life: the start work ran once");
                T.Check(h.Said("Agent " + TrackVice.Program.Version + " started"), "life: the start is in the log");
                T.Check(h.Said("First upload done"), "life: the first upload is in the log");
                T.Check(h.Said("Reading failed: the log is in use"), "life: a failed read is logged and the agent goes on");
                T.Check(h.Said("A cycle failed and the agent goes on: UnauthorizedAccessException"), "life: a cycle that throws is logged and the agent goes on");
                T.Check(h.Said("The cycles work again after 1 that failed."), "life: and the log says when it works again");
                T.Check(wasDown && h.Store.Refused > 0 && h.Said("Upload failed: ") && h.Said("Upload works again."), "life: the lost network is logged, and that it came back");
                T.Check(h.Said("Deployment done"), "life: the end of the deployment is found");
                T.Check(h.Said("The deployment was done 2 hours ago. Removing the agent."), "life: the reason for the removal is the last line");
                TimeSpan lived = h.Clock - T0;
                DateTime done = DateTime.Parse(h.Registry["DoneUtc"], CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal);
                T.Check(h.Clock - done >= TimeSpan.FromHours(2) && h.Clock - done < TimeSpan.FromHours(2) + TimeSpan.FromMinutes(1), "life: removed the given hours after the deployment was done (" + lived + ")");
                T.Check(!h.Said(LastUploadWait.Text), "life: with a network the removal is not held back");
                List<StoreEntry> list = h.Store.List(AgentData.Prefix);
                T.Eq(1, list.Count, "life: one session in storage");
                Session up = AgentData.Unpack(h.Store.Get(list[0].Name));
                T.Check(up.Items.Count > 5 && up.CountActive == 0, "life: the stored session is the finished deployment");
                T.Check(h.Registry.ContainsKey("SessionId") && h.Registry.ContainsKey("StartedUtc") && h.Registry.ContainsKey("DoneUtc") && h.Registry.ContainsKey(AgentLifetime.SeenValue), "life: the session, its start, its end and the last cycle are saved");
                T.Check(h.Store.Puts < 600, "life: an idle device sends heartbeats, not an upload in every cycle (" + h.Store.Puts + ")");
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch (Exception) { }
            }
        }

        // R4-07: a device from the shelf whose clock is set 40 days forward in the middle of the deployment.
        static void ClockSetForward()
        {
            string dir = NewDir("clock");
            try
            {
                Host h = NewHost(dir, "autopilot");
                h.Speed = 0.2;
                h.StopAfter = 300;
                h.Before = delegate (int n)
                {
                    if (n == 30) h.Clock = h.Clock.AddDays(40);
                };
                Agent.Run(Installed(), h);
                T.Check(h.Cycles == 300 && h.Lines[h.Lines.Count - 1] == AgentRemoval.Reason, "clock forward: the agent is not removed in the middle of the deployment");
                T.Check(!h.Said("Installed 30 days ago"), "clock forward: its longest stay is not over");
                T.Check(h.Said("The clock of the device was set forward by 40 days. The agent's times moved with it"), "clock forward: the log says what happened");
                DateTime started = DateTime.Parse(h.Registry["StartedUtc"], CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal);
                T.Check(started > T0.AddDays(39) && started < T0.AddDays(41), "clock forward: the saved start moved with the clock");
                T.Check(!h.Said("Deployment done"), "clock forward: a deployment that still runs is not called done");
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch (Exception) { }
            }
        }

        // The clock is set while the agent does not run: the setup restarts the device.
        static void ClockSetAtRestart()
        {
            string dir = NewDir("restart");
            try
            {
                Host h = NewHost(dir, "autopilot");
                h.Registry["SessionId"] = "0123456789abcdef0123456789abcdef";
                h.Registry["StartedUtc"] = T0.AddDays(-40).ToString("o", CultureInfo.InvariantCulture);
                h.Registry[AgentLifetime.SeenValue] = T0.AddDays(-40).AddMinutes(6).ToString("o", CultureInfo.InvariantCulture);
                h.Speed = 0.2;
                h.StopAfter = 20;
                Agent.Run(Installed(), h);
                T.Check(h.Cycles == 20 && !h.Said("Installed 30 days ago"), "clock at restart: a new agent is not removed");
                T.Check(h.Said("That happened while the agent was not running."), "clock at restart: the log says so");

                // Without the time of the last cycle (an agent of 3.1.5) the 30 days hold as before.
                Host old = NewHost(dir, "autopilot");
                old.Registry["SessionId"] = "0123456789abcdef0123456789abcdef";
                old.Registry["StartedUtc"] = T0.AddDays(-40).ToString("o", CultureInfo.InvariantCulture);
                old.StopAfter = 20;
                Agent.Run(Installed(), old);
                T.Check(old.Removed && old.Said("Installed 30 days ago, the longest the agent stays. Removing the agent."), "30 days: an agent that is 40 days old is removed at once");
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch (Exception) { }
            }
        }

        // R4-16: the laptop wakes after the weekend, the 48 hours are over, and the network is not back yet.
        static void WakesWithoutNetwork()
        {
            string dir = NewDir("wake");
            try
            {
                Host h = NewHost(dir, "office");
                double length = h.Demo.Player.Scenario.Length;
                h.Speed = 8;
                bool slept = false;
                long wokeAt = 0, backAt = 0;
                h.Before = delegate (int n)
                {
                    if (h.Played > length + 10) h.Speed = 1;
                    if (!slept && h.Registry.ContainsKey("DoneUtc") && h.Registry["DoneUtc"] != "")
                    {
                        // Asleep for 60 hours: the clock and the time that passed move together.
                        slept = true;
                        h.Clock = h.Clock.AddHours(60);
                        h.Ticks += 60 * 3600000L;
                        h.Store.Down = true;
                        wokeAt = h.Ticks;
                    }
                    if (slept && h.Store.Down && h.Ticks - wokeAt >= 5 * 60000)
                    {
                        h.Store.Down = false;
                        backAt = h.Ticks;
                    }
                };
                Agent.Run(Installed(), h);
                T.Check(slept && h.Removed, "wake: the agent is removed after the sleep");
                T.Check(h.Said(LastUploadWait.Text), "wake: the log says that the removal waits for the network");
                T.Eq(1, h.Count(LastUploadWait.Text), "wake: once");
                T.Check(backAt > 0 && h.Ticks >= backAt && h.Ticks - backAt < 2 * 60000, "wake: it is removed within two minutes after the network is back");
                T.Check(!h.Said("The clock of the device was set"), "wake: sleep is not taken for a clock that was set");
                List<StoreEntry> list = h.Store.List(AgentData.Prefix);
                RemoteDeployment d = AgentData.ToDeployment(list[0], h.Clock);
                T.Check(h.Clock - d.LastUtc < TimeSpan.FromMinutes(3), "wake: the session in storage is from after the sleep");

                // No network at all: removed after 30 minutes.
                Host n2 = NewHost(NewDir("wake2"), "office");
                n2.Speed = 8;
                bool s2 = false;
                long woke2 = 0;
                n2.Before = delegate (int n)
                {
                    if (n2.Played > length + 10) n2.Speed = 1;
                    if (!s2 && n2.Registry.ContainsKey("DoneUtc") && n2.Registry["DoneUtc"] != "")
                    {
                        s2 = true;
                        n2.Clock = n2.Clock.AddHours(60);
                        n2.Ticks += 60 * 3600000L;
                        n2.Store.Down = true;
                        woke2 = n2.Ticks;
                    }
                };
                Agent.Run(Installed(), n2);
                T.Check(n2.Removed && n2.Ticks - woke2 >= 30 * 60000 && n2.Ticks - woke2 < 32 * 60000, "wake: without a network the agent is removed after 30 minutes");
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch (Exception) { }
            }
        }

        // R4-04: the agent of a task sequence holds the name, and the installed agent says why it ends.
        static void OtherAgent()
        {
            Host h = NewHost(NewDir("other"), "autopilot");
            h.OtherHolds = true;
            T.Eq(0, Agent.Run(Installed(), h), "other agent: ends with 0, so the task counts as run");
            T.Check(h.Lines.Count == 1 && h.Lines[0] == Agent.OtherRunsText, "other agent: the reason is in agent.log");
            T.Check(Agent.OtherRunsText.Contains("within 15 minutes"), "other agent: and when it comes back");
            T.Eq(0, h.Started, "other agent: nothing on the device was touched");

            Host again = NewHost(NewDir("other2"), "autopilot");
            again.OtherHolds = true;
            again.InstalledRunning = true;
            Agent.Run(Installed(), again);
            T.Eq(0, again.Lines.Count, "repetition: finding the installed agent running writes nothing, every 15 minutes");
        }

        // /agent-remove: the running agent makes its last upload, says why, and removes itself.
        static void RemovalAsked()
        {
            string dir = NewDir("asked");
            try
            {
                Host h = NewHost(dir, "autopilot");
                h.Before = delegate (int n) { if (n == 10) h.Asked = true; };
                T.Eq(0, Agent.Run(Installed(), h), "asked: ends with 0");
                T.Check(h.Removed && h.Cycles == 10, "asked: removed in the cycle that saw the request");
                T.Check(h.Lines[h.Lines.Count - 1] == AgentRemoval.Reason, "asked: the reason is the last line");
                List<StoreEntry> list = h.Store.List(AgentData.Prefix);
                T.Check(AgentData.Unpack(h.Store.Get(list[0].Name)).GetInfo(AgentRemoval.Info) != null, "asked: the last upload says the agent is removed");
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch (Exception) { }
            }
        }

        // Cycles that fail for good: the agent goes on, writes one line, and still leaves at its longest stay.
        static void LoopFails()
        {
            Host h = NewHost(NewDir("fails"), "autopilot");
            h.Registry["StartedUtc"] = T0.AddDays(-30).AddMinutes(10).ToString("o", CultureInfo.InvariantCulture);
            h.AskThrows = int.MaxValue;
            h.Speed = 0.01;
            Agent.Run(Installed(), h);
            T.Check(h.Removed, "failing cycles: the agent still removes itself at its longest stay");
            T.Check(h.Said("and its cycles fail. Removing the agent."), "failing cycles: the reason is logged");
            T.Check(h.Count("A cycle failed and the agent goes on") >= 1 && h.Count("A cycle failed and the agent goes on") <= 3, "failing cycles: the log is not filled with the same line");
            T.Check(h.Sleeps >= 30, "failing cycles: it waits between them (" + h.Sleeps + ")");

            // What ends the agent outside its cycles is written to its log before the process ends.
            Host bad = NewHost(NewDir("bad"), "autopilot");
            bad.Store = null;
            bool threw = false;
            try { Agent.Run(Installed(), bad); }
            catch (ArgumentException) { threw = true; }
            T.Check(threw && bad.Lines.Count == 1 && bad.Lines[0].StartsWith(AgentEnd.Mark + "it failed. ArgumentException: The upload location is not a link or a folder."), "an agent that ends on an error says so in its log");
            T.Check(bad.Lines[0].EndsWith("The scheduled task starts it again within 15 minutes."), "and that it comes back");

            AgentOptions once = new AgentOptions();
            once.Once = true;
            once.Upload = "x";
            Host o = NewHost(NewDir("once"), "autopilot");
            o.AskThrows = 0;
            o.Before = delegate (int n) { throw new OutOfMemoryException("no memory"); };
            T.Eq(0, Agent.Run(once, o), "once: a failed read is logged and the one upload is made");
            T.Check(!o.Removed && o.Store.Puts >= 1 && o.Cycles == 1, "once: one cycle with its upload, nothing removed");
        }

        static AgentOptions Ts(string dir)
        {
            AgentOptions o = new AgentOptions();
            o.Upload = dir;
            o.TaskSequence = true;
            o.Id = "contoso-ts-0001";
            o.KeepHours = 12;
            return o;
        }

        static void TaskSequence()
        {
            string dir = NewDir("ts"), state = NewDir("ts-state");
            try
            {
                Host h = NewHost(dir, "osd");
                h.Speed = 8;
                h.Before = delegate (int n)
                {
                    if (n == 15) h.AskThrows = 0;
                    if (n == 30) h.ReadThrows = 1;
                    h.Store.Down = n >= 50 && n < 60;
                };
                List<string> folders = new List<string>();
                folders.Add(state);
                int rc = TsAgent.Loop(Ts(dir), null, h, folders, h.Log);
                T.Eq(0, rc, "ts: the agent ends with 0");
                T.Check(h.Said(AgentEnd.Mark + "The task sequence ended"), "ts: it ends with the task sequence, and the log says why");
                T.Check(h.Said("Last upload done."), "ts: the last upload is made");
                T.Check(h.Said("Reading failed: the log is in use") && h.Said("Upload works again."), "ts: a failed read and a lost network do not end it");
                List<StoreEntry> list = h.Store.List(AgentData.Prefix);
                T.Eq(1, list.Count, "ts: one session in storage");
                T.Check(list[0].Name.Contains("contoso-ts-0001"), "ts: under the ID given with /id");
                T.Check(!h.Removed, "ts: nothing is removed, as nothing was installed");
                string src = File.ReadAllText(Path.Combine("src", "AgentTs.cs"));
                T.Check(src.Contains("DeviceClock.FromStore(store, e.S);") && src.Contains("Agent.NoteClock(store, e.S);") && src.Contains("OffTime.ShuttingDown(e.S, ref offTold)"), "ts: the clock is measured and a shutdown is uploaded, as the installed agent does");
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch (Exception) { }
                try { Directory.Delete(state, true); } catch (Exception) { }
            }
        }

        // R4-09: the clock is moved on by an hour between two steps of a running task sequence.
        static void TaskSequenceClock()
        {
            string dir = NewDir("tsclock"), state = NewDir("tsclock-state");
            try
            {
                Host h = NewHost(dir, "osd");
                h.Speed = 8;
                bool moved = false;
                int cycleOfJump = 0;
                h.Before = delegate (int n)
                {
                    // Stop the deployment between two steps for a while, 20 minutes in, and set the clock there.
                    if (!moved && h.Ticks - 100000 >= 20 * 60000 / 8)
                    {
                        moved = true;
                        cycleOfJump = n;
                        h.Clock = h.Clock.AddHours(1);
                    }
                };
                List<string> folders = new List<string>();
                folders.Add(state);
                TsAgent.Loop(Ts(dir), null, h, folders, h.Log);
                T.Check(moved && h.Said("The clock of the device was set forward by 60 minutes. The agent goes on"), "ts clock: the jump is logged");
                T.Check(!h.Said("No task sequence step has run"), "ts clock: the agent does not take the jump for 30 quiet minutes");
                T.Check(h.Said(AgentEnd.Mark + "The task sequence ended") && h.Cycles > cycleOfJump + 20, "ts clock: it goes on to the end of the task sequence");

                // A task sequence that stops without an end line is over after 30 quiet minutes of time that passed.
                Session s = new Session();
                Item step = new Item();
                step.Key = "ts:1:Partition Disk 0 - UEFI";
                step.Kind = Kinds.Step;
                step.State = State.Succeeded;
                step.LastUtc = T0.AddHours(-5);
                s.Items.Add(step);
                QuietWatch q = new QuietWatch();
                T.Eq(null, TsEnd.Check(s, q.Note(s, 0), 30), "ts quiet: an agent that just started waits, however old the last step is");
                T.Check(TsEnd.Check(s, q.Note(s, 30 * 60000L), 30) != null, "ts quiet: 30 minutes without a step are the end");
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch (Exception) { }
                try { Directory.Delete(state, true); } catch (Exception) { }
            }
        }

        // R4-01: the installer closes windows only, never the agent in session 0.
        static void Installer()
        {
            string wxs = File.ReadAllText("TrackVice.wxs"), patch = File.ReadAllText("patch_msi.sh");
            T.Check(wxs.Contains("ExeCommand=\"&quot;[System64Folder]taskkill.exe&quot; /F /FI &quot;SESSION ne 0&quot; /IM TrackVice.exe\""), "msi: taskkill leaves session 0 alone, where the agent runs");
            T.Check(!wxs.Contains("taskkill.exe&quot; /F /IM"), "msi: no taskkill for every TrackVice.exe");
            T.Check(patch.Contains("'\"[System64Folder]taskkill.exe\" /F /FI \"SESSION ne 0\" /IM TrackVice.exe'") && !patch.Contains("taskkill.exe\" /F /IM"), "msi: patch_msi.sh writes the same command");
            T.Check(!wxs.Contains("USERNAME") && !patch.Contains("USERNAME"), "msi: no account name, which Windows translates");
            T.Check(wxs.Contains("NOT REINSTALL AND NOT QUIETCLOSE"), "msi: the condition is unchanged");
        }
    }
}
