namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.IO;

    public static class Modes
    {
        public const string Live = "Live";
        public const string Folder = "Folder";
        public const string File = "File";
        public const string Demo = "Demo";
        public const string Intune = "Intune";
        public const string Sccm = "SCCM";
        public const string Agent = "Agent";
    }

    // Holds the session and where it comes from. Poll can run on a background thread; Apply runs on the UI thread.
    public sealed class Engine : IDisposable
    {
        public Session S;
        public Tracker T;
        public string Mode;
        LiveCollector live;
        DemoPlayer demo;
        public double DemoSpeed = 10;
        DateTime lastPoll = DateTime.MinValue;
        readonly HashSet<string> notes = new HashSet<string>();
        readonly HashSet<string> sources = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public static Engine ForLive(int hours)
        {
            return ForLive(hours, true, true, 2000);
        }

        // hours 0 reads everything since Windows was installed.
        public static Engine ForLive(int hours, bool wmi, bool events, int pollMs)
        {
            Engine e = new Engine();
            e.Mode = Modes.Live;
            e.S = NewSession(Modes.Live);
            e.S.SinceUtc = SinceFor(hours);
            e.live = new LiveCollector(e.S.SinceUtc);
            e.live.UseWmi = wmi;
            e.live.UseEvents = events;
            e.pollMs = Math.Max(500, pollMs);
            e.T = new Tracker(e.S);
            return e;
        }

        public static DateTime SinceFor(int hours)
        {
            DateTime now = DateTime.UtcNow;
            if (hours > 0) return now.AddHours(-hours);
            DateTime? installed = null;
            try
            {
                using (LiveRegistry reg = new LiveRegistry()) installed = AutopilotInfo.WindowsInstalled(reg);
            }
            catch (Exception) { }
            // A day before the install date, so the task sequence that installed Windows is read too.
            return installed.HasValue && installed.Value < now ? installed.Value.AddDays(-1) : now.AddDays(-30);
        }

        int pollMs = 2000;

        // Set when the deployment on this device started before the history TrackVice reads: the time it started.
        public DateTime? StartedBeforeHistory;

        public static Engine ForFolder(string folder)
        {
            Engine e = new Engine();
            e.Mode = Modes.Folder;
            e.S = NewSession(Modes.Folder);
            e.S.SourcePath = folder;
            e.S.Computer = Path.GetFileName(folder.TrimEnd('\\', '/'));
            e.S.OsVersion = "Logs from a folder";
            e.S.User = null;
            e.T = new Tracker(e.S);
            return e;
        }

        public static Engine ForFile(string path)
        {
            Engine e = new Engine();
            e.Mode = Modes.File;
            e.S = Session.Load(path);
            e.T = new Tracker(e.S);
            return e;
        }

        // Another device, through Intune or SCCM.
        public static Engine ForRemote(IRemoteFeed feed, RemoteDeployment d)
        {
            Engine e = new Engine();
            e.Mode = feed.Mode;
            e.remote = feed;
            e.S = new Session();
            e.S.Mode = feed.Mode;
            e.S.AppVersion = Program.Version;
            e.S.Computer = d.Device;
            e.S.User = feed.Mode == Modes.Intune ? d.User : null;
            e.S.OsVersion = null;
            e.S.SourcePath = d.Key;
            e.pollMs = feed.PollMs;
            e.T = new Tracker(e.S);
            return e;
        }

        IRemoteFeed remote;

        // What the remote source last said of the deployment, from its last read. Null when the source does not say.
        public RemoteNews News;

        // Intune has had no news for a long time, or a newer deployment of the device took this one's place: the clocks
        // stop at the last news, and the window says so instead of showing a deployment that still installs.
        public bool NewsStopped
        {
            get { return remote != null && News != null && News.Stopped && News.LastUtc.Year > 2000; }
        }

        // The feed of another device, or null when this engine does not watch one.
        public IRemoteFeed Remote
        {
            get { return remote; }
        }
        DateTime replacedAt, clockAtUpload;

        // When the device last uploaded the session that is shown.
        public DateTime LastUploadUtc;
        int uploadsSeen;
        // The smallest difference seen between this clock and the device's, so a device clock that is off does not look like silence.
        TimeSpan clockLag;

        // How long the device has been silent, when that is longer than its agent ever waits between uploads.
        // A running agent uploads at least every 60 seconds while something installs, and every 10 minutes when nothing
        // does (UploadCadence.ActiveBeatSeconds and IdleBeatSeconds): the limits below are 100 seconds and 12 minutes.
        public TimeSpan? Silent
        {
            get
            {
                if (Mode != Modes.Agent || uploadsSeen == 0 || LastUploadUtc.Year < 2001) return null;
                TimeSpan age = DateTime.UtcNow - LastUploadUtc - (uploadsSeen >= 2 ? clockLag : TimeSpan.Zero);
                TimeSpan limit = S.CountActive > 0 ? TimeSpan.FromSeconds(100) : TimeSpan.FromMinutes(12);
                return age > limit ? age : (TimeSpan?)null;
            }
        }

        void MarkSilent()
        {
            S.Findings.RemoveAll(delegate (Finding f) { return f.Kind == FindingKinds.NoUploads; });
            TimeSpan? silent = Silent;
            if (!silent.HasValue) return;
            Finding n = new Finding();
            n.Kind = FindingKinds.NoUploads;
            n.Severity = 1;
            n.Title = S.Computer + " has stopped uploading";
            n.Message = "The last upload was " + Txt.Local(LastUploadUtc) + ", " + Txt.DurationShort(silent.Value) + " ago. Everything here is the state at that time: what shows as installing may have finished, failed or been cut off.";
            n.Hint = "The device is off, restarting, asleep or without network. The agent starts again with Windows and continues this session.";
            n.TimeUtc = LastUploadUtc;
            S.Findings.Insert(0, n);
            OffTime.Silent(S, LastUploadUtc, DateTime.UtcNow);
        }

        public bool IsRemote
        {
            get { return remote != null; }
        }

        public static Engine ForDemo(string name)
        {
            // The scenario starts so that its starting point is now.
            return ForDemo(name, null);
        }

        // With a start time, the demo plays at fixed times (the live view goldens use this).
        public static Engine ForDemo(string name, DateTime? startUtc)
        {
            Engine e = new Engine();
            e.Mode = Modes.Demo;
            DemoScenario sc = Demo.Get(name);
            e.demo = new DemoPlayer(sc, startUtc ?? DateTime.UtcNow.AddSeconds(-sc.StartAt));
            e.S = NewSession(Modes.Demo);
            e.S.Computer = sc.Computer;
            e.S.User = sc.User;
            e.S.OsVersion = sc.Os;
            e.S.Elevated = true;
            e.S.SourcePath = sc.Name;
            e.T = new Tracker(e.S);
            return e;
        }

        static Session NewSession(string mode)
        {
            Session s = new Session();
            s.Mode = mode;
            s.AppVersion = Program.Version;
            s.Computer = Environment.MachineName;
            try { s.User = Environment.UserDomainName + "\\" + Environment.UserName; } catch (Exception) { }
            s.OsVersion = Program.OsVersion();
            s.Elevated = Program.IsAdmin;
            return s;
        }

        public bool CanWatch
        {
            get { return Mode == Modes.Live || remote != null || (Mode == Modes.Demo && demo != null && !demo.Done); }
        }

        public DemoPlayer Player
        {
            get { return demo; }
        }

        // The time durations are measured against: the device clock, the demo clock, or the time a saved session was saved.
        public DateTime Now
        {
            get
            {
                if (Mode == Modes.Demo && demo != null) return demo.Clock;
                if (Mode == Modes.Agent)
                {
                    // The device's own clock at its last upload, moved on a little so durations keep counting between uploads.
                    if (clockAtUpload.Year < 2001) return DateTime.UtcNow;
                    TimeSpan since = DateTime.UtcNow - replacedAt;
                    return clockAtUpload + (since > TimeSpan.FromSeconds(90) ? TimeSpan.FromSeconds(90) : since < TimeSpan.Zero ? TimeSpan.Zero : since);
                }
                if (NewsStopped) return News.LastUtc < DateTime.UtcNow ? News.LastUtc : DateTime.UtcNow;
                if (Mode == Modes.Live || remote != null) return DateTime.UtcNow;
                if (S.ClockUtc != DateTime.MinValue && S.ClockUtc.Year > 2000) return S.ClockUtc;
                DateTime last = DateTime.MinValue;
                foreach (TEvent e in S.Events) if (e.TimeUtc > last) last = e.TimeUtc;
                return last == DateTime.MinValue ? DateTime.UtcNow : last;
            }
        }

        // The time the percent is measured at: a device with the agent said how far it was when it uploaded, so the figure
        // is the same here as in the lists; other sources are read now.
        public DateTime PercentClock
        {
            get { return Mode == Modes.Agent && clockAtUpload.Year > 2000 ? clockAtUpload : Now; }
        }

        // What reading this device costs, by part. Null when the engine does not read this device.
        public ReadCost Cost
        {
            get { return live == null ? null : live.Cost; }
        }

        public int PollIntervalMs
        {
            get { return Mode == Modes.Demo ? 400 : pollMs; }
            set { pollMs = Math.Max(500, value); }
        }

        // Reads what is new. The first call reads everything.
        public Batch Poll()
        {
            DateTime now = DateTime.UtcNow;
            Batch b;
            switch (Mode)
            {
                case Modes.Live:
                    b = live.Read(now);
                    break;
                case Modes.Demo:
                    double target = lastPoll == DateTime.MinValue ? demo.Scenario.StartAt : demo.Position + (now - lastPoll).TotalSeconds * DemoSpeed;
                    b = demo.AdvanceTo(target);
                    break;
                case Modes.Intune:
                case Modes.Sccm:
                case Modes.Agent:
                    b = remote.Read(now);
                    break;
                case Modes.Folder:
                    b = lastPoll == DateTime.MinValue ? FolderReader.Read(S.SourcePath, TimeZoneInfo.Local) : new Batch();
                    break;
                default:
                    b = new Batch();
                    break;
            }
            lastPoll = now;
            return b;
        }

        // Jumps the demo to a point, for screenshots and tests.
        public Batch DemoTo(double seconds)
        {
            lastPoll = DateTime.UtcNow;
            return demo.AdvanceTo(seconds);
        }

        // Names from Intune, kept so they survive a new upload from the device.
        readonly Dictionary<string, string> extraNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        // Observations from Intune, such as configuration profiles, applied again after a new upload from the device.
        public readonly List<Obs> Kept = new List<Obs>();

        public int AddNames(Dictionary<string, string> found)
        {
            foreach (KeyValuePair<string, string> kv in found) extraNames[kv.Key] = kv.Value;
            int before = T.Changes;
            T.AddNames(extraNames);
            return T.Changes - before;
        }

        // The apps the deployment is expected to bring, for the viewer. Null when the option is off or nothing is known.
        public ExpectedSet Expect;

        // Not while a saved session or a folder is read once: nothing more will come to it.
        bool Watched
        {
            get { return Mode != Modes.File && Mode != Modes.Folder; }
        }

        // Sets what is expected and merges it into the session. True when what the session shows of it changed.
        public bool SetExpected(ExpectedSet set)
        {
            Expect = set;
            return RefreshExpected();
        }

        // Merges again, for time passing or new names. True when the placeholders or their findings changed.
        public bool RefreshExpected()
        {
            string before = ExpectedApps.Signature(S);
            ExpectedApps.Merge(S, Expect, Now, Watched);
            return before != ExpectedApps.Signature(S);
        }

        public void Apply(Batch b)
        {
            if (b == null) return;
            // The expected apps are taken out while the readers work and merged in again after Finder.Run.
            ExpectedApps.Strip(S);
            try { ApplyBatch(b); }
            finally
            {
                if (extraNames.Count > 0) T.AddNames(extraNames);
                ExpectedApps.Merge(S, Expect, Now, Watched);
            }
        }

        void ApplyBatch(Batch b)
        {
            if (b.Replace != null)
            {
                string key = S.SourcePath;
                S = b.Replace;
                S.Mode = Mode;
                S.SourcePath = key;
                T = new Tracker(S);
                if (Kept.Count > 0) T.ApplyAll(new List<Obs>(Kept));
                clockAtUpload = S.ClockUtc;
                replacedAt = DateTime.UtcNow;
                LastUploadUtc = S.SavedUtc;
                uploadsSeen++;
                TimeSpan lag = replacedAt - S.SavedUtc;
                if (uploadsSeen == 1 || lag < clockLag) clockLag = lag;
            }
            foreach (Pair p in b.Info) S.SetInfo(p.Key, p.Value);
            if (b.News != null) News = b.News;
            // Intune can name the device only after it started: the window takes the name when it comes.
            if (remote != null && Mode == Modes.Intune && !string.IsNullOrEmpty(S.GetInfo("Device"))) S.Computer = S.GetInfo("Device");
            if (remote != null && Mode != Modes.Agent && S.GetInfo("Windows") != null) S.OsVersion = Txt.Clean("Windows " + S.GetInfo("Windows"), Session.MaxName, false);
            if (b.Names != null) T.AddNames(b.Names);
            T.ApplyAll(b.Obs);
            foreach (Pair a in b.Aliases) T.Alias(a.Key, a.Value);
            if (b.Names != null) T.AddNames(b.Names);
            foreach (string raw in b.Notes)
            {
                string n = Txt.Clean(raw, Session.MaxText, true);
                if (!string.IsNullOrEmpty(n) && notes.Add(n)) S.Notes.Add(n);
            }
            foreach (string src in b.Sources) sources.Add(src);
            if (Mode == Modes.Agent)
            {
                if (b.Replace != null) Finder.Run(S, clockAtUpload, true);
                if (b.Replace != null) NetworkOutages.AddEvents(S);
                MarkSilent();
                return;
            }
            S.ClockUtc = Now;
            if (Mode == Modes.Live && StartedBeforeHistory == null)
            {
                DateTime? first = S.FirstUtc;
                if (first.HasValue && first.Value < S.SinceUtc.AddMinutes(-30))
                {
                    StartedBeforeHistory = first;
                    S.Notes.Add("The deployment on this device started " + Txt.Local(first.Value) + ", before the history TrackVice reads (from " + Txt.Local(S.SinceUtc) + "). Older log lines were not read, so those items only show the state saved in the registry. To read everything, set History to read to Since Windows was installed in Settings.");
                }
            }
            Finder.Run(S, Now, Mode == Modes.Live || Mode == Modes.Demo || Mode == Modes.Sccm);
        }

        public int SourceCount
        {
            get { return sources.Count; }
        }

        public List<string> Sources
        {
            get { return new List<string>(sources); }
        }

        public void Dispose()
        {
            if (live != null) live.Dispose();
        }
    }
}
