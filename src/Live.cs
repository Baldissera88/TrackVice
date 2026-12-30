namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics.Eventing.Reader;
    using System.Globalization;
    using System.IO;
    using System.Management;
    using System.Text;
    using System.Threading;
    using Microsoft.Win32;

    // One log file and the parser that reads it.
    sealed class Feed
    {
        public LogTail Tail;
        public LogParser Parser;
    }

    // What one read of the device returned.
    public sealed class Batch
    {
        public List<Obs> Obs = new List<Obs>();
        public List<Pair> Aliases = new List<Pair>();
        public Dictionary<string, string> Names;
        public List<Pair> Info = new List<Pair>();
        public List<string> Notes = new List<string>();
        public List<string> Sources = new List<string>();
        // A whole session read from somewhere else, which takes the place of the current one.
        public Session Replace;
        // From a remote source that knows it: when it last had news of the deployment. Null from the others.
        public RemoteNews News;
    }

    // Reads this device: logs, ESP and IME registry keys, ConfigMgr client WMI and event logs. The first read takes
    // everything since SinceUtc, every later read only what is new. Runs on a background thread.
    public sealed class LiveCollector : IDisposable
    {
        public DateTime SinceUtc;
        public bool UseWmi = true, UseEvents = true;
        readonly List<Feed> feeds = new List<Feed>();
        readonly HashSet<string> known = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        readonly SmstsParser smsts = new SmstsParser();
        readonly EspWatch esp = new EspWatch();
        readonly Win32AppWatch win32 = new Win32AppWatch();
        readonly MdmWatch mdm = new MdmWatch();
        readonly EspFirstSync firstSync = new EspFirstSync();
        readonly RemediationWatch remediations = new RemediationWatch();
        readonly LateRead<WmiStates> wmiReads = new LateRead<WmiStates>();
        // How ConfigMgr WMI is read, and how long one read of the device waits for it. Tests set their own.
        public Func<DateTime, WmiStates> WmiRead = new WmiWatch().Read;
        public TimeSpan WmiTimeout = TimeSpan.FromSeconds(20);
        readonly EventWatch events = new EventWatch();
        readonly FactWatch facts = new FactWatch();
        readonly LiveRegistry reg = new LiveRegistry();
        readonly Dictionary<string, string> names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        // The app names in the IME logs: only what was added to them is read again.
        ImeNames imeNames;
        int reads;
        // What the reads cost, by part, for the agent's log.
        public readonly ReadCost Cost = new ReadCost();
        string lastInfo;
        // Where smsts.log is looked for. Tests set it to folders of their own.
        public Func<List<string>> SmstsSource;
        // Which smsts.log files are believed. Some of its places can be created by a standard user, and the agent runs as SYSTEM.
        public Func<FileStream, bool> SmstsTrust = LogTrust.Smsts;

        public LiveCollector(DateTime sinceUtc)
        {
            SinceUtc = sinceUtc;
            Func<string, string> n = delegate (string id) { string v; return id != null && names.TryGetValue(id, out v) ? v : null; };
            esp.Names = n;
            win32.Names = n;
        }

        public static string CcmLogFolder
        {
            get
            {
                try
                {
                    object v = Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\CCM\Logging\@Global", "LogDirectory", null);
                    string s = v as string;
                    if (!string.IsNullOrEmpty(s)) return s.TrimEnd('\\');
                }
                catch (Exception) { }
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), @"CCM\Logs");
            }
        }

        public static string ImeLogFolder
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), @"Microsoft\IntuneManagementExtension\Logs"); }
        }

        // Every place smsts.log lives during a task sequence, in the order it moves through them.
        public static List<string> SmstsPaths()
        {
            List<string> l = new List<string>();
            l.Add(@"X:\Windows\Temp\SMSTSLog\smsts.log");
            try
            {
                foreach (DriveInfo d in DriveInfo.GetDrives())
                {
                    try
                    {
                        if (d.DriveType != DriveType.Fixed || !d.IsReady) continue;
                        l.Add(Path.Combine(d.RootDirectory.FullName, @"_SMSTaskSequence\Logs\Smstslog\smsts.log"));
                    }
                    catch (Exception) { }
                }
            }
            catch (Exception) { }
            string ccm = CcmLogFolder;
            l.Add(Path.Combine(ccm, @"SMSTSLog\smsts.log"));
            l.Add(Path.Combine(ccm, "smsts.log"));
            l.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), @"Temp\SMSTSLog\smsts.log"));
            return l;
        }

        void Discover(Batch b)
        {
            foreach (string p in SmstsSource != null ? SmstsSource() : SmstsPaths()) AddSmsts(p, b);
            string ccm = CcmLogFolder;
            foreach (string n in LogParser.SccmLogs) AddWithHistory(Path.Combine(ccm, n + ".log"), b);
            string ime = ImeLogFolder;
            foreach (string n in LogParser.ImeLogs) AddWithHistory(Path.Combine(ime, n + ".log"), b);
        }

        // smsts.log and its rolled-over copies (smsts-<date>-<time>.log) in the same folder. A copy is read once, through the
        // one smsts parser, so steps from before a restart are there and lines seen in another copy are skipped.
        void AddSmsts(string path, Batch b)
        {
            try
            {
                string dir = Path.GetDirectoryName(path);
                if (Directory.Exists(dir))
                {
                    List<FileInfo> old = new List<FileInfo>();
                    foreach (FileInfo f in new DirectoryInfo(dir).GetFiles("smsts-*.log"))
                        if (!known.Contains(f.FullName) && f.LastWriteTimeUtc >= SinceUtc && string.Equals(CmLog.BaseName(f.FullName), "smsts", StringComparison.OrdinalIgnoreCase)) old.Add(f);
                    old.Sort(CmLog.RollOrder);
                    foreach (FileInfo f in old)
                    {
                        known.Add(f.FullName);
                        string cut;
                        foreach (LogLine l in LogTail.ReadAll(f.FullName, null, SmstsTrust, out cut)) Feed(smsts, l, b);
                        if (cut != null) b.Notes.Add(cut);
                        b.Sources.Add(f.FullName);
                    }
                }
            }
            catch (Exception) { }
            Feed added = Add(path, smsts, b);
            if (added != null) added.Tail.Trusted = SmstsTrust;
        }

        void AddWithHistory(string path, Batch b)
        {
            if (known.Contains(path)) return;
            if (!File.Exists(path)) return;
            LogParser parser = LogParser.For(CmLog.BaseName(path));
            if (parser == null) return;
            // Rolled-over copies written since SinceUtc are read once, oldest first, through the same parser.
            try
            {
                string dir = Path.GetDirectoryName(path), bn = CmLog.BaseName(path);
                List<FileInfo> old = new List<FileInfo>();
                foreach (FileInfo f in new DirectoryInfo(dir).GetFiles(bn + "*"))
                {
                    if (string.Equals(f.FullName, path, StringComparison.OrdinalIgnoreCase)) continue;
                    if (!string.Equals(CmLog.BaseName(f.FullName), bn, StringComparison.OrdinalIgnoreCase)) continue;
                    if (f.LastWriteTimeUtc < SinceUtc) continue;
                    old.Add(f);
                }
                old.Sort(CmLog.RollOrder);
                foreach (FileInfo f in old)
                {
                    string cut;
                    foreach (LogLine l in LogTail.ReadAll(f.FullName, null, null, out cut)) Feed(parser, l, b);
                    if (cut != null) b.Notes.Add(cut);
                    b.Sources.Add(f.FullName);
                }
            }
            catch (Exception) { }
            Add(path, parser, b);
        }

        Feed Add(string path, LogParser parser, Batch b)
        {
            if (known.Contains(path)) return null;
            bool exists;
            try { exists = File.Exists(path); } catch (Exception) { exists = false; }
            if (!exists) return null;
            known.Add(path);
            Feed f = new Feed();
            f.Tail = new LogTail(path);
            f.Parser = parser;
            feeds.Add(f);
            b.Sources.Add(path);
            return f;
        }

        // When the device changed time zone, such as from the Pacific time of the image to the zone of its region.
        public readonly ZoneHistory Zones = new ZoneHistory();

        void Feed(LogParser p, LogLine l, Batch b)
        {
            // Read with TimeZoneInfo.Local, as LogTail does without a zone.
            if (l.LocalTime && l.Utc.HasValue && Zones.Count > 0) l.Utc = Zones.Fix(l.Utc.Value, TimeZoneInfo.Local);
            int before = b.Obs.Count;
            // A line the parser cannot handle is skipped. Thrown out of here it would lose the rest of the read: the other
            // lines, the registry, WMI and the event logs.
            if (!LogParser.Safe(p, l, b.Obs)) return;
            // Lines from before the window still move the parser's state, but are not shown.
            for (int i = b.Obs.Count - 1; i >= before; i--)
                if (b.Obs[i].TimeUtc != DateTime.MinValue && b.Obs[i].TimeUtc < SinceUtc && b.Obs[i].SessionInfo == null) b.Obs.RemoveAt(i);
        }

        public Batch Read(DateTime nowUtc)
        {
            Batch b = new Batch();
            reads++;
            System.Diagnostics.Stopwatch spent = System.Diagnostics.Stopwatch.StartNew();
            // Before any log line is read, so the lines written before a change of time zone get the zone they were written in.
            if (UseEvents)
            {
                try { Zones.Read(SinceUtc); }
                catch (Exception) { }
            }
            Cost.Add(ReadCost.Events, spent);
            if (reads == 1 || reads % 5 == 0) Discover(b);
            if (reads == 1 || reads % 15 == 0)
            {
                if (imeNames == null) imeNames = new ImeNames(ImeLogFolder);
                Dictionary<string, string> n = imeNames.Read();
                bool changed = false;
                foreach (KeyValuePair<string, string> kv in n)
                {
                    string old;
                    if (!names.TryGetValue(kv.Key, out old) || old != kv.Value) { names[kv.Key] = kv.Value; changed = true; }
                }
                if (changed || reads == 1) b.Names = new Dictionary<string, string>(names, StringComparer.OrdinalIgnoreCase);
                Cost.Add(ReadCost.Names, spent);
            }
            foreach (Feed f in feeds)
            {
                List<LogLine> lines;
                try { lines = f.Tail.Read(); }
                catch (Exception) { continue; }
                foreach (LogLine l in lines) Feed(f.Parser, l, b);
                if (f.Tail.Note != null)
                {
                    b.Notes.Add(f.Tail.Note);
                    f.Tail.Note = null;
                }
            }
            Cost.Add(ReadCost.Logs, spent);
            b.Obs.AddRange(esp.Read(reg, nowUtc));
            if (reads == 1 || reads % 3 == 0) b.Obs.AddRange(win32.Read(reg, nowUtc));
            if (reads == 1 || reads % 2 == 0) b.Obs.AddRange(mdm.Read(reg, nowUtc));
            if (reads == 1 || reads % 2 == 0) b.Obs.AddRange(firstSync.Read(reg, nowUtc));
            if (reads == 1 || reads % 3 == 0) b.Obs.AddRange(remediations.Read(reg, nowUtc));
            if (reads == 1 || reads % 10 == 0) b.Info.AddRange(DeviceClock.Facts(TimeZoneInfo.Local, Zones.Changes, nowUtc));
            if (reads == 1 || reads % 10 == 0)
            {
                List<Pair> info = AutopilotInfo.Read(reg);
                StringBuilder sig = new StringBuilder();
                foreach (Pair p in info) sig.Append(p.Key).Append('=').Append(p.Value).Append(';');
                if (sig.ToString() != lastInfo)
                {
                    lastInfo = sig.ToString();
                    b.Info.AddRange(info);
                }
            }
            b.Info.AddRange(facts.Read(reg, reads, UseWmi));
            Cost.Add(ReadCost.Registry, spent);
            if (UseWmi && (reads == 1 || reads % 3 == 0))
            {
                bool late;
                foreach (WmiStates w in wmiReads.Run(delegate { return WmiRead(nowUtc); }, WmiTimeout, out late))
                {
                    b.Obs.AddRange(w.Obs);
                    b.Aliases.AddRange(w.Aliases);
                }
                if (late) b.Notes.Add("The ConfigMgr client WMI did not answer within 20 seconds. Application states from WMI follow when it does.");
            }
            Cost.Add(ReadCost.Wmi, spent);
            if (UseEvents)
            {
                if (reads == 1 || reads % 10 == 0)
                {
                    try { foreach (string id in EventWatch.ReadEnrollments(reg)) events.Enrollments.Add(id); }
                    catch (Exception) { }
                }
                if (reads == 1)
                {
                    events.RestartFloor = RestartFloor(b.Obs, nowUtc);
                    try { events.Server = EventWatch.IsServer(reg); } catch (Exception) { }
                }
                try { b.Obs.AddRange(events.Read(SinceUtc)); }
                catch (Exception) { }
            }
            Cost.Add(ReadCost.Events, spent);
            Cost.Reads++;
            if (reg.Denied.Count > 0 && reads == 1) b.Notes.Add("Some registry keys could not be read. Run TrackVice as administrator to see every ESP and Intune app state.");
            return b;
        }

        // An hour before the earliest thing the deployment logged, and not before Intune Management Extension came on the
        // device. Without either, two hours back. The System log keeps restarts from long before, such as when Windows was
        // installed months ago and enrolled today.
        public DateTime RestartFloor(List<Obs> found, DateTime nowUtc)
        {
            // Not from an app: its time can come from the image, months before.
            DateTime? first = EnrollmentAnchor.Of(found, SinceUtc, nowUtc);
            DateTime floor = first.HasValue ? first.Value.AddHours(-1) : nowUtc.AddHours(-2);
            try
            {
                string ime = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), @"Microsoft\IntuneManagementExtension");
                if (Directory.Exists(ime))
                {
                    DateTime made = Directory.GetCreationTimeUtc(ime).AddHours(-2);
                    if (made > floor && made < nowUtc) floor = made;
                }
            }
            catch (Exception) { }
            return floor < SinceUtc ? SinceUtc : floor;
        }

        public void Dispose()
        {
            try { reg.Dispose(); } catch (Exception) { }
        }
    }

    // What one read of ConfigMgr WMI gave.
    public sealed class WmiStates
    {
        public readonly List<Obs> Obs = new List<Obs>();
        public readonly List<Pair> Aliases = new List<Pair>();
    }

    // Runs a read that can take long, or hang, on a thread of its own. Only one runs at a time, and what a read gave after
    // its time was up comes with a later call instead of being lost.
    public sealed class LateRead<TResult> where TResult : class
    {
        readonly object gate = new object();
        readonly List<TResult> done = new List<TResult>();
        bool running;

        // late: this read was not ready within timeout. False while an earlier one still runs: no second one is started.
        public List<TResult> Run(Func<TResult> read, TimeSpan timeout, out bool late)
        {
            late = false;
            bool start;
            lock (gate)
            {
                start = !running;
                running = true;
            }
            if (start)
            {
                Thread t = new Thread(delegate ()
                {
                    TResult r = null;
                    try { r = read(); }
                    catch (Exception) { }
                    lock (gate)
                    {
                        if (r != null) done.Add(r);
                        running = false;
                    }
                });
                t.IsBackground = true;
                t.Name = "TrackVice WMI reader";
                t.Start();
                late = !t.Join(timeout);
            }
            lock (gate)
            {
                List<TResult> l = new List<TResult>(done);
                done.Clear();
                return l;
            }
        }
    }

    // ConfigMgr client WMI, root\ccm\ClientSDK: applications, programs and software updates, with their evaluation state.
    public sealed class WmiWatch
    {
        readonly Dictionary<string, string> last = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string, bool> aliased = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        // The ConfigMgr client can be installed while TrackVice runs, as Autopilot does: it is looked for again after this.
        public static readonly TimeSpan LookAgain = TimeSpan.FromMinutes(2);
        DateTime? absentUtc;
        // Tests put their own here.
        internal Func<ManagementScope> Connect = delegate
        {
            ManagementScope s = new ManagementScope(@"\\.\root\ccm\ClientSDK");
            s.Connect();
            return s;
        };

        public WmiStates Read(DateTime nowUtc)
        {
            WmiStates r = new WmiStates();
            List<Obs> list = r.Obs;
            List<Pair> al = r.Aliases;
            if (absentUtc.HasValue && nowUtc >= absentUtc.Value && nowUtc - absentUtc.Value < LookAgain) return r;
            ManagementScope scope;
            try { scope = Connect(); }
            catch (Exception)
            {
                absentUtc = nowUtc;
                return r;
            }
            absentUtc = null;
            EnumerationOptions opt = new EnumerationOptions();
            opt.Timeout = TimeSpan.FromSeconds(15);
            opt.ReturnImmediately = false;
            Query(scope, "SELECT * FROM CCM_Application", opt, delegate (ManagementObject o)
            {
                int ev = Int(o, "EvaluationState");
                string id = Str(o, "Id"), name = Str(o, "Name"), install = Str(o, "InstallState");
                long err = Long(o, "ErrorCode");
                bool installed = string.Equals(install, "Installed", StringComparison.OrdinalIgnoreCase);
                if (ev < 2 && err == 0 && !installed) return;
                Obs x = Make(nowUtc, SccmKeys.App(id), name, Kinds.Application, Phases.SccmApps, ev, Int(o, "PercentComplete"), err);
                x.OnlyIfExists = ev < 2 && err == 0;
                if (installed && ev < 2) x.State = State.Succeeded;
                x.AddInfo("Application ID", id).AddInfo("Revision", Str(o, "Revision")).AddInfo("Install state", install);
                x.Evidence = new Evidence(EvidenceKinds.Wmi, "root\\ccm\\ClientSDK:CCM_Application", 0, "Id=" + id + ", EvaluationState=" + ev + ", InstallState=" + install + ", ErrorCode=" + err);
                Add(list, x);
                if (!aliased.ContainsKey(id)) AddAliases(o, id, al);
            });
            Query(scope, "SELECT * FROM CCM_Program", opt, delegate (ManagementObject o)
            {
                if (Bool(o, "TaskSequence")) return;
                int ev = Int(o, "EvaluationState");
                long err = Long(o, "ErrorCode");
                if (ev < 2 && err == 0) return;
                string pkg = Str(o, "PackageID"), prog = Str(o, "ProgramID");
                Obs x = Make(nowUtc, SccmKeys.Package(pkg, prog), prog + " (" + (Str(o, "PackageName") ?? pkg) + ")", Kinds.Package, Phases.SccmPackages, ev, Int(o, "PercentComplete"), err);
                x.WeakName = true;
                x.AddInfo("Package", pkg).AddInfo("Program", prog);
                x.Evidence = new Evidence(EvidenceKinds.Wmi, "root\\ccm\\ClientSDK:CCM_Program", 0, "PackageID=" + pkg + ", ProgramID=" + prog + ", EvaluationState=" + ev);
                Add(list, x);
            });
            Query(scope, "SELECT * FROM CCM_SoftwareUpdate", opt, delegate (ManagementObject o)
            {
                int ev = Int(o, "EvaluationState");
                long err = Long(o, "ErrorCode");
                if (ev < 2 && err == 0) return;
                string uid = Str(o, "UpdateID");
                Obs x = Make(nowUtc, SccmKeys.Update(uid), Str(o, "Name"), Kinds.Update, Phases.SccmUpdates, ev, Int(o, "PercentComplete"), err);
                x.AddInfo("Article", "KB" + Str(o, "ArticleID")).AddInfo("Update ID", uid);
                x.Evidence = new Evidence(EvidenceKinds.Wmi, "root\\ccm\\ClientSDK:CCM_SoftwareUpdate", 0, "UpdateID=" + uid + ", EvaluationState=" + ev);
                Add(list, x);
            });
            return r;
        }

        void Add(List<Obs> list, Obs o)
        {
            string sig = (o.State.HasValue ? o.State.Value.ToString() : "") + "|" + o.Percent + "|" + o.ExitCode;
            string old;
            if (last.TryGetValue(o.ItemKey, out old) && old == sig) return;
            last[o.ItemKey] = sig;
            list.Add(o);
        }

        void AddAliases(ManagementObject o, string appId, List<Pair> aliases)
        {
            aliased[appId] = true;
            try
            {
                o.Get();
                ManagementBaseObject[] dts = o["AppDTs"] as ManagementBaseObject[];
                if (dts == null) return;
                foreach (ManagementBaseObject dt in dts)
                {
                    string dtId = Convert.ToString(dt["Id"], CultureInfo.InvariantCulture);
                    if (!string.IsNullOrEmpty(dtId)) aliases.Add(new Pair(SccmKeys.App(dtId), SccmKeys.App(appId)));
                }
            }
            catch (Exception) { }
        }

        static Obs Make(DateTime now, string key, string name, string kind, string phase, int ev, int pct, long err)
        {
            Obs o = new Obs();
            o.TimeUtc = now;
            o.Source = "WMI";
            o.ItemKey = key;
            o.ItemName = name;
            o.ItemKind = kind;
            o.Origin = Origins.Sccm;
            o.PhaseKey = phase;
            o.State = EvalStates.Map(ev);
            if (pct > 0 && pct <= 100) o.Percent = pct;
            if (err != 0)
            {
                o.ExitCode = err;
                if (o.State == null) o.State = State.Failed;
            }
            if (o.State == State.Failed) o.Severity = 2;
            o.Text = "WMI: " + EvalStates.Name(ev) + (o.Percent.HasValue ? ", " + o.Percent + " %" : "") + (err != 0 ? ", " + Errors.Short(err) : "");
            return o;
        }

        static void Query(ManagementScope scope, string wql, EnumerationOptions opt, Action<ManagementObject> each)
        {
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher(scope, new ObjectQuery(wql), opt))
                using (ManagementObjectCollection c = s.Get())
                {
                    foreach (ManagementBaseObject b in c)
                    {
                        ManagementObject o = b as ManagementObject;
                        if (o == null) continue;
                        try { each(o); }
                        catch (Exception) { }
                        finally { o.Dispose(); }
                    }
                }
            }
            catch (Exception) { }
        }

        static string Str(ManagementBaseObject o, string p)
        {
            try { object v = o[p]; return v == null ? null : Convert.ToString(v, CultureInfo.InvariantCulture); }
            catch (Exception) { return null; }
        }

        static int Int(ManagementBaseObject o, string p)
        {
            try { object v = o[p]; return v == null ? 0 : Convert.ToInt32(v, CultureInfo.InvariantCulture); }
            catch (Exception) { return 0; }
        }

        static long Long(ManagementBaseObject o, string p)
        {
            try
            {
                object v = o[p];
                if (v == null) return 0;
                long n = Convert.ToInt64(v, CultureInfo.InvariantCulture);
                return n > int.MaxValue && n <= uint.MaxValue ? unchecked((int)(uint)n) : n;
            }
            catch (Exception) { return 0; }
        }

        static bool Bool(ManagementBaseObject o, string p)
        {
            try { object v = o[p]; return v is bool && (bool)v; }
            catch (Exception) { return false; }
        }
    }

    // Autopilot, MDM and device registration event logs. They go on the timeline; MDM errors also become a finding.
    public sealed class EventWatch
    {
        public static readonly string[][] Channels =
        {
            new string[] { "Microsoft-Windows-ModernDeployment-Diagnostics-Provider/Autopilot", "Autopilot", "all" },
            new string[] { "Microsoft-Windows-DeviceManagement-Enterprise-Diagnostics-Provider/Admin", "MDM", "errors+policy" },
            new string[] { "Microsoft-Windows-User Device Registration/Admin", "Device registration", "errors" },
            new string[] { "Microsoft-Windows-AAD/Operational", "Entra ID", "errors" },
            new string[] { AutopilotEvents.MdmOperational, "Hybrid join", "ids" },
            new string[] { AutopilotEvents.ShellCore, "Windows setup", "ids" },
        };

        readonly Dictionary<string, long> lastRecord = new Dictionary<string, long>();
        readonly RestartWatch restarts = new RestartWatch();

        // Where restarts start to count, and that this is the device itself. See RestartWatch.Floor.
        public DateTime? RestartFloor
        {
            get { return restarts.Floor; }
            set { restarts.Floor = value; restarts.Clock = delegate { return DateTime.UtcNow; }; }
        }

        // The device's MDM enrollments. Policies set by anything else, such as the Windows image, are left out.
        public readonly HashSet<string> Enrollments = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // A Windows Server does not enroll with Autopilot or register for Hybrid Entra join as a deployment, so its
        // Autopilot and device registration events stay on the timeline and do not become items.
        public bool Server;

        public static bool IsServer(IRegSource reg)
        {
            RegValue v = reg.Get(@"HKLM\SYSTEM\CurrentControlSet\Control\ProductOptions", "ProductType");
            string t = v == null ? "" : (v.Data ?? "").Trim();
            return t.Equals("ServerNT", StringComparison.OrdinalIgnoreCase) || t.Equals("LanmanNT", StringComparison.OrdinalIgnoreCase);
        }

        public const string EnrollmentsKey = @"HKLM\SOFTWARE\Microsoft\Enrollments";

        public static List<string> ReadEnrollments(IRegSource reg)
        {
            List<string> l = new List<string>();
            foreach (string id in reg.SubKeys(EnrollmentsKey))
            {
                RegValue v = reg.Get(EnrollmentsKey + "\\" + id, "ProviderID");
                if (v != null && !string.IsNullOrEmpty(v.Data)) l.Add(id);
            }
            return l;
        }

        public bool FromEnrollment(IList<object> props)
        {
            if (Enrollments.Count == 0) return true;
            return props.Count > 2 && Enrollments.Contains(Convert.ToString(props[2], CultureInfo.InvariantCulture) ?? "");
        }

        public List<Obs> Read(DateTime? sinceUtc)
        {
            List<Obs> list = new List<Obs>();
            foreach (string[] ch in Channels)
            {
                try { ReadChannel(ch[0], ch[1], ch[2], sinceUtc, list); }
                catch (Exception) { }
            }
            try { list.AddRange(restarts.Read(sinceUtc)); }
            catch (Exception) { }
            return list;
        }

        // The events of the filter after the last record that was read. Before any was found, those from sinceUtc on: a
        // channel without one in that time would else be read from its start, with events from months ago.
        public static string QueryText(string filter, long after, DateTime? sinceUtc)
        {
            StringBuilder q = new StringBuilder("*[System[");
            q.Append(filter);
            if (after > 0) q.Append(" and (EventRecordID>").Append(after.ToString(CultureInfo.InvariantCulture)).Append(")");
            else if (sinceUtc.HasValue) q.Append(" and TimeCreated[@SystemTime>='").Append(sinceUtc.Value.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture)).Append("']");
            return q.Append("]]").ToString();
        }

        void ReadChannel(string channel, string source, string what, DateTime? sinceUtc, List<Obs> list)
        {
            bool errorsOnly = what != "all", policy = what == "errors+policy";
            long after;
            lastRecord.TryGetValue(channel, out after);
            EventLogQuery query = new EventLogQuery(channel, PathType.LogName, QueryText(AutopilotEvents.Filter(channel, errorsOnly ? what : "all"), after, sinceUtc));
            int n = 0;
            using (EventLogReader r = new EventLogReader(query))
            {
                for (EventRecord e = r.ReadEvent(); e != null && n < 4000; e = r.ReadEvent(), n++)
                {
                    using (e)
                    {
                        long rec = e.RecordId ?? 0;
                        if (rec > after) lastRecord[channel] = Math.Max(rec, lastRecord.ContainsKey(channel) ? lastRecord[channel] : 0);
                        string msg = null;
                        try { msg = e.FormatDescription(); } catch (Exception) { }
                        if (policy && (e.Id == MdmEvents.SetInt || e.Id == MdmEvents.SetString))
                        {
                            // A policy the MDM client set: it goes under its policy area, not on the list of errors.
                            try
                            {
                                List<object> props = new List<object>();
                                foreach (EventProperty p in e.Properties) props.Add(p.Value);
                                if (!FromEnrollment(props)) continue;
                                Obs po = MdmEvents.Map(e.Id, props, e.TimeCreated.HasValue ? e.TimeCreated.Value.ToUniversalTime() : DateTime.UtcNow, channel, rec, msg);
                                if (po != null) list.Add(po);
                            }
                            catch (Exception) { }
                            continue;
                        }
                        // Autopilot milestones in plain words. Channels read only for them ("ids") add nothing else.
                        List<Obs> ap = null;
                        try
                        {
                            List<object> props = new List<object>();
                            foreach (EventProperty p in e.Properties) props.Add(p.Value);
                            ap = Server ? null : AutopilotEvents.Map(channel, e.Id, props, msg, e.TimeCreated.HasValue ? e.TimeCreated.Value.ToUniversalTime() : DateTime.UtcNow, rec);
                        }
                        catch (Exception) { }
                        if (ap != null && ap.Count > 0) { list.AddRange(ap); continue; }
                        if (what == "ids") continue;
                        if (string.IsNullOrEmpty(msg)) msg = "Event " + e.Id;
                        Obs o = new Obs();
                        o.TimeUtc = e.TimeCreated.HasValue ? e.TimeCreated.Value.ToUniversalTime() : DateTime.UtcNow;
                        o.Source = source;
                        byte lvl = e.Level ?? 4;
                        o.Severity = lvl <= 2 ? 2 : lvl == 3 ? 1 : 0;
                        o.Text = "Event " + e.Id + ": " + msg.Trim();
                        o.Evidence = new Evidence(EvidenceKinds.EventRecord, channel, (int)Math.Min(int.MaxValue, rec), msg.Trim());
                        list.Add(o);
                    }
                }
            }
        }
    }

    // A folder of logs: a CCM Logs folder, IME logs, or a collected bundle. Every known log in it is read once.
    public static class FolderReader
    {
        // A link to a folder above itself would go round for ever.
        const int MaxDepth = 40;

        // Every file in the folder and under it. A folder that Windows does not let this user read, or whose path is too
        // long, is left out and named in skipped; the folder itself must be readable, else this throws.
        public static List<FileInfo> Files(string folder, out List<string> skipped)
        {
            List<FileInfo> files = new List<FileInfo>();
            skipped = new List<string>();
            Walk(new DirectoryInfo(folder), 0, files, skipped);
            return files;
        }

        static void Walk(DirectoryInfo d, int depth, List<FileInfo> files, List<string> skipped)
        {
            DirectoryInfo[] under;
            try
            {
                files.AddRange(d.GetFiles());
                under = d.GetDirectories();
            }
            catch (Exception)
            {
                if (depth == 0) throw;
                skipped.Add(d.FullName);
                return;
            }
            foreach (DirectoryInfo u in under)
            {
                if (depth >= MaxDepth) skipped.Add(u.FullName);
                else Walk(u, depth + 1, files, skipped);
            }
        }

        // Null when nothing was left out.
        public static string SkippedText(List<string> skipped)
        {
            if (skipped.Count == 0) return null;
            string named = string.Join(", ", skipped.GetRange(0, Math.Min(3, skipped.Count)).ToArray());
            if (skipped.Count > 3) named += " and " + (skipped.Count - 3).ToString(CultureInfo.InvariantCulture) + " more";
            return (skipped.Count == 1 ? "A folder" : "Some folders") + " could not be read and " + (skipped.Count == 1 ? "was" : "were") + " left out: " + named + ".";
        }

        public static Batch Read(string folder, TimeZoneInfo zone)
        {
            Batch b = new Batch();
            List<FileInfo> files = new List<FileInfo>();
            List<string> skipped;
            List<FileInfo> all = Files(folder, out skipped);
            foreach (FileInfo f in all)
            {
                string ext = f.Extension.ToLowerInvariant();
                if (ext != ".log" && ext != ".lo_") continue;
                if (LogParser.For(CmLog.BaseName(f.FullName)) == null) continue;
                files.Add(f);
            }
            // Oldest first per log, so a rolled-over copy comes before the current one.
            files.Sort(delegate (FileInfo x, FileInfo y) { return x.LastWriteTimeUtc.CompareTo(y.LastWriteTimeUtc); });
            CmLog.SortRolled(files);
            Dictionary<string, LogParser> parsers = new Dictionary<string, LogParser>(StringComparer.OrdinalIgnoreCase);
            foreach (FileInfo f in files)
            {
                string bn = CmLog.BaseName(f.FullName);
                LogParser p;
                if (!parsers.TryGetValue(bn, out p))
                {
                    p = LogParser.For(bn);
                    parsers[bn] = p;
                }
                try
                {
                    // A log over 64 MB is read from its end, and the session says so and from where (LogTail.CutNote).
                    string cut;
                    foreach (LogLine l in LogTail.ReadAll(f.FullName, zone, null, out cut)) LogParser.Safe(p, l, b.Obs);
                    if (cut != null) b.Notes.Add(cut);
                    b.Sources.Add(f.FullName);
                }
                catch (Exception ex) { b.Notes.Add("Could not read " + f.FullName + ": " + ex.Message); }
            }
            Dictionary<string, string> names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string dir in DirsWith(files, LogParser.ImeLogs))
                foreach (KeyValuePair<string, string> kv in ImeLogParser.NamesFromFolder(dir)) names[kv.Key] = kv.Value;
            b.Names = names;
            int regs = ReadRegistryExports(all, names, b);
            string left = SkippedText(skipped);
            if (left != null) b.Notes.Add(left);
            if (files.Count == 0 && regs == 0) b.Notes.Add("No logs TrackVice reads were found in " + folder + ". It reads smsts.log, AppEnforce.log, AppDiscovery.log, AppIntentEval.log, execmgr.log, CAS.log, UpdatesDeployment.log, UpdatesHandler.log and the Intune Management Extension logs.");
            return b;
        }

        // Registry exports (.reg) in the folder are read like the registry of the device they came from.
        static int ReadRegistryExports(List<FileInfo> all, Dictionary<string, string> names, Batch b)
        {
            MemoryRegistry mem = new MemoryRegistry();
            DateTime now = DateTime.MinValue;
            int n = 0;
            foreach (FileInfo f in all)
            {
                if (!string.Equals(f.Extension, ".reg", StringComparison.OrdinalIgnoreCase)) continue;
                try
                {
                    mem.Clock = f.LastWriteTimeUtc;
                    RegFile.Load(f.FullName, mem);
                    if (f.LastWriteTimeUtc > now) now = f.LastWriteTimeUtc;
                    b.Sources.Add(f.FullName);
                    n++;
                }
                catch (Exception ex) { b.Notes.Add("Could not read " + f.FullName + ": " + ex.Message); }
            }
            if (n == 0) return 0;
            Func<string, string> name = delegate (string id) { string v; return id != null && names.TryGetValue(id, out v) ? v : null; };
            EspWatch esp = new EspWatch();
            esp.Names = name;
            Win32AppWatch win32 = new Win32AppWatch();
            win32.Names = name;
            b.Obs.AddRange(esp.Read(mem, now));
            b.Obs.AddRange(win32.Read(mem, now));
            b.Obs.AddRange(new MdmWatch().Read(mem, now));
            b.Obs.AddRange(new EspFirstSync().Read(mem, now));
            b.Obs.AddRange(new RemediationWatch().Read(mem, now));
            try { b.Info.AddRange(AutopilotInfo.Read(mem)); } catch (Exception) { }
            b.Notes.Add("Registry exports in this folder were read. They have no times of their own, so their states carry the time the export was saved, except where the registry itself holds a time.");
            return n;
        }

        static List<string> DirsWith(List<FileInfo> files, string[] bases)
        {
            List<string> dirs = new List<string>();
            foreach (FileInfo f in files)
            {
                string bn = CmLog.BaseName(f.FullName);
                foreach (string x in bases)
                    if (string.Equals(bn, x, StringComparison.OrdinalIgnoreCase) && !dirs.Contains(f.DirectoryName)) dirs.Add(f.DirectoryName);
            }
            return dirs;
        }
    }
}
