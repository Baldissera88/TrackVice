// Every P/Invoke of TrackVice names a Windows DLL, so each is loaded from System32 only, never from the folder of the exe.
[assembly: System.Runtime.InteropServices.DefaultDllImportSearchPaths(System.Runtime.InteropServices.DllImportSearchPath.System32)]

namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Drawing;
    using System.Globalization;
    using System.IO;
    using System.Runtime.InteropServices;
    using System.Windows.Forms;

    public static class Program
    {
        public const string Developer = "Daniel L. Baldissera";
        // The day this exe was built, written into it by the build (BuildInfo).
        public static readonly string BuildDate = BuildInfo.DateOf(typeof(Program).Assembly);

        [DllImport("kernel32.dll")]
        static extern bool AttachConsole(int pid);

        [DllImport("user32.dll")]
        static extern bool SetProcessDPIAware();

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        static extern bool SetDllDirectory(string path);

        [DllImport("kernel32.dll")]
        static extern bool SetDefaultDllDirectories(uint flags);

        // A portable TrackVice.exe often runs from Downloads. DLLs that Windows or .NET load by name later must not come
        // from that folder or from the current folder: the current folder leaves the search, and where Windows knows
        // how (8 and later, 7 with KB2533623), only System32 is searched.
        static void SafeDllSearch()
        {
            try { SetDllDirectory(""); } catch (Exception) { }
            try { SetDefaultDllDirectories(0x00000800); } catch (Exception) { }
        }

        public static string Version
        {
            get
            {
                object[] a = typeof(Program).Assembly.GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false);
                return a.Length > 0 ? ((System.Reflection.AssemblyInformationalVersionAttribute)a[0]).InformationalVersion : typeof(Program).Assembly.GetName().Version.ToString();
            }
        }

        public static string Location
        {
            get
            {
                try
                {
                    string p = typeof(Program).Assembly.Location;
                    return string.IsNullOrEmpty(p) ? Application.ExecutablePath : p;
                }
                catch (Exception) { return Application.ExecutablePath; }
            }
        }

        public static bool IsAdmin
        {
            get
            {
                try
                {
                    return new System.Security.Principal.WindowsPrincipal(System.Security.Principal.WindowsIdentity.GetCurrent()).IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
                }
                catch (Exception) { return false; }
            }
        }

        static Icon icon;

        public static Icon AppIcon()
        {
            if (icon != null) return icon;
            try
            {
                using (Stream s = typeof(Program).Assembly.GetManifestResourceStream("TrackVice.ico"))
                {
                    if (s != null) icon = new Icon(s);
                }
            }
            catch (Exception) { }
            return icon;
        }

        public static string OsVersion()
        {
            try
            {
                using (Microsoft.Win32.RegistryKey hklm = Microsoft.Win32.RegistryKey.OpenBaseKey(Microsoft.Win32.RegistryHive.LocalMachine, Microsoft.Win32.RegistryView.Registry64))
                using (Microsoft.Win32.RegistryKey k = hklm.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
                {
                    if (k != null)
                    {
                        string name = Convert.ToString(k.GetValue("ProductName"));
                        string disp = Convert.ToString(k.GetValue("DisplayVersion"));
                        string build = Convert.ToString(k.GetValue("CurrentBuild"));
                        object ubr = k.GetValue("UBR");
                        int b;
                        if (int.TryParse(build, out b) && b >= 22000) name = name.Replace("Windows 10", "Windows 11");
                        return (name + " " + disp).Trim() + " (" + build + (ubr != null ? "." + ubr : "") + ")";
                    }
                }
            }
            catch (Exception) { }
            return Environment.OSVersion.VersionString;
        }

        public static bool RestartElevated()
        {
            try
            {
                System.Diagnostics.ProcessStartInfo psi = new System.Diagnostics.ProcessStartInfo(Application.ExecutablePath);
                psi.UseShellExecute = true;
                psi.Verb = "runas";
                System.Diagnostics.Process.Start(psi);
                return true;
            }
            catch (Exception) { return false; }
        }

        [STAThread]
        public static int Main(string[] args)
        {
            // Every pattern without a time limit of its own gives up after 2 seconds: text from logs, uploads and answers
            // can be shaped to make a pattern run for minutes. Set before any pattern is made.
            AppDomain.CurrentDomain.SetData("REGEX_DEFAULT_MATCH_TIMEOUT", TimeSpan.FromSeconds(2));
            SafeDllSearch();
            ShownPath.Self = Location;
            args = args ?? new string[0];
            if (args.Length > 0 && args[0] == "--apply-update") return UpdatesUi.Apply(args);
            if (args.Length > 0 && (args[0].StartsWith("/") || (args[0].StartsWith("-") && !args[0].StartsWith("--"))))
            {
                try { AttachConsole(-1); } catch (Exception) { }
                Console.WriteLine();
                return Cli.Run(args);
            }
            // The names Report a problem takes out of an error are taken out of errors.log as well.
            ErrorLog.Names = delegate
            {
                List<string> names = new List<string>();
                names.Add(Environment.MachineName);
                names.Add(Environment.UserName);
                names.Add(Environment.UserDomainName);
                try { foreach (Customer c in CustomerUi.Book.All) names.Add(c.Name); }
                catch (Exception) { }
                return names;
            };
            string[] startArgs = args;
            AppDomain.CurrentDomain.UnhandledException += delegate (object sender, UnhandledExceptionEventArgs e)
            {
                Exception ex = e.ExceptionObject as Exception;
                Telemetry.Crash(ex);
                // Something is left to look at and to send: errors.log on this PC (ErrorLog). The next start offers it.
                ErrorLog.Write(ErrorLog.CrashKind, ex, DateTime.Now, Version);
                // A wall screen starts again once instead of staying on a box nobody closes.
                if (ErrorLog.ShouldRestart(startArgs))
                {
                    try
                    {
                        System.Diagnostics.ProcessStartInfo psi = new System.Diagnostics.ProcessStartInfo(Application.ExecutablePath, ErrorLog.RestartArgs(startArgs));
                        psi.UseShellExecute = false;
                        System.Diagnostics.Process.Start(psi).Dispose();
                        Environment.Exit(1);
                    }
                    catch (Exception) { }
                }
                MessageBox.Show(LaunchGuard.Details(ex) + ErrorLog.BoxNote(), "TrackVice", MessageBoxButtons.OK, MessageBoxIcon.Error);
            };
            StartTrace.Begin();
            StartTrace.Mark("main");
            NamingUi.Wire();
            try { SetProcessDPIAware(); } catch (Exception) { }
            try
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
            }
            catch (InvalidOperationException) { }
            try
            {
                using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) Dpi.Scale = Math.Max(1f, g.DpiX / 96f);
            }
            catch (Exception) { }
            Fonts.Init();
            StartTrace.Mark("fonts");
            SignInMethod.Store = new PrefsSettingStore();
            WatchPrefs.Current = new WatchPrefs(new PrefsSettingStore());
            // The Mobile page keeps layout choices only; its row size follows Watch until it has its own.
            MobilePrefs.Current = new MobilePrefs(new PrefsSettingStore(), delegate { return WatchPrefs.Current != null && WatchPrefs.Current.Compact; });
            try { Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException); } catch (Exception) { }
            Application.ThreadException += delegate (object sender, System.Threading.ThreadExceptionEventArgs e)
            {
                Telemetry.Crash(e.Exception);
                // Safe.Report writes it to errors.log; without a window to report to, it is written here.
                if (Safe.Reporter != null) Safe.Report(e.Exception);
                else
                {
                    ErrorLog.Write(ErrorLog.ErrorKind, e.Exception, DateTime.Now, Version);
                    MessageBox.Show(LaunchGuard.Message(e.Exception), "TrackVice", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            };

            if (args.Length == 2 && string.Equals(args[0], "--report-demo", StringComparison.OrdinalIgnoreCase)) return CustomerReportDemo.Write(args[1]);
            StartOptions o = new StartOptions();
            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i];
                string low = a.ToLowerInvariant();
                if (low == "--demo")
                {
                    o.Demo = "autopilot";
                    if (i + 1 < args.Length && !args[i + 1].StartsWith("-")) o.Demo = args[++i];
                }
                else if (low == "--shot" && i + 1 < args.Length) o.Shot = args[++i];
                else if (low == "--at" && i + 1 < args.Length) double.TryParse(args[++i], NumberStyles.Float, CultureInfo.InvariantCulture, out o.At);
                else if (low == "--theme" && i + 1 < args.Length) o.Theme = args[++i];
                else if (low == "--tab" && i + 1 < args.Length) int.TryParse(args[++i], out o.Tab);
                else if (low == "--select" && i + 1 < args.Length) o.Select = args[++i];
                else if (low == "--compact") o.Compact = true;
                else if (low == "--page" && i + 1 < args.Length) o.Page = args[++i];
                else if (low == "--remote" && i + 1 < args.Length) o.Remote = args[++i].ToLowerInvariant();
                else if (low == "--pick" && i + 1 < args.Length) o.Pick = args[++i];
                else if (low == "--size" && i + 1 < args.Length)
                {
                    string[] wh = args[++i].Split('x');
                    int w, h;
                    if (wh.Length == 2 && int.TryParse(wh[0], out w) && int.TryParse(wh[1], out h)) o.Size = new Size(w, h);
                }
                else if (low == "--scale" && i + 1 < args.Length) ShotScale.Apply(args[++i]);
                else if (low == "--wall") o.Wall = true;
                else if (low == "--layout" && i + 1 < args.Length) o.Layout = args[++i].ToLowerInvariant();
                else if (low == "--range" && i + 1 < args.Length) o.Range = args[++i].ToLowerInvariant();
                else if (low == "--customer" && i + 1 < args.Length) o.Customer = args[++i];
                else if (low == "--fold") o.Fold = true;
                else if (low == "--rows" && i + 1 < args.Length) o.Rows = args[++i].ToLowerInvariant();
                // --skipped show: a picture of Watch with the skipped steps of a task sequence as rows.
                else if (low == "--skipped" && i + 1 < args.Length) o.ShowSkipped = args[++i].ToLowerInvariant() == "show";
                else if (low == "--groups" && i + 1 < args.Length) o.Groups = args[++i].ToLowerInvariant();
                else if (low == "--top" && i + 1 < args.Length) o.TopFolded = args[++i].ToLowerInvariant() == "fold";
                else if (low == "--details" && i + 1 < args.Length) o.DetailsFolded = args[++i].ToLowerInvariant() == "fold";
                else if (low == "--offline") o.Offline = true;
                else if (low == VersionHost.StateArg && i + 1 < args.Length) o.UpdateState = args[++i].ToLowerInvariant();
                else if (AppUpdate.IsResumeWatch(a)) o.ResumeWatch = true;
                else if ((low == "/upload" || low == "--upload") && i + 1 < args.Length) o.Upload = args[++i];
                else if (Directory.Exists(a)) o.Folder = a;
                else if (a.EndsWith(".json", StringComparison.OrdinalIgnoreCase) && File.Exists(a)) o.File = a;
            }
            // --demo mobile (and --remote mobile, the classic window) turns the Mobile page on for this run, whatever Features.Mobile
            // says, so pictures can be taken before the page is offered to everyone. It reads made-up phones only: no network.
            if (o.Remote == "mobile") { o.Remote = null; o.Page = "mobile"; if (o.Demo == null) o.Demo = MobileDemo.Name; }
            if (o.IsMobileDemo) Features.Mobile = true;
            // Pictures and demos show made-up Windows paths, not the folder they run from.
            ShownPath.Pretend = o.Demo != null || o.Shot != null;
            if (o.Shot != null) { WatchPrefs.Current.ReadOnly = true; MobilePrefs.Current.ReadOnly = true; }
            StartTrace.Mark("arguments");
            // TrackVice ended unexpectedly the last time: this start says so once, and where the log of it is. Not in a
            // picture or a demo, and on a wall screen as a line in the status bar instead of a box.
            string crashed = o.Shot == null && o.Demo == null ? ErrorLog.PendingCrash() : null;
            using (MainForm f = new MainForm(o))
            {
                if (crashed != null)
                {
                    bool wall = o.Wall;
                    f.Shown += delegate
                    {
                        try
                        {
                            f.BeginInvoke((MethodInvoker)delegate
                            {
                                ErrorLog.MarkOffered(crashed);
                                if (wall) { Safe.Say(ErrorLog.OfferText(crashed)); return; }
                                if (MessageBox.Show(f, ErrorLog.OfferText(crashed) + "\r\n\r\nOpen the folder with the file?", "TrackVice", MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes)
                                {
                                    string show = LaunchGuard.ExplorerArgument(ErrorLog.Folder);
                                    try { if (show != null) System.Diagnostics.Process.Start(LaunchGuard.ExplorerPath, show); } catch (Exception) { }
                                }
                            });
                        }
                        catch (Exception) { }
                    };
                }
                StartTrace.Mark("window built");
                Application.Run(f);
            }
            Telemetry.Exit();
            return 0;
        }
    }

    public sealed class StartOptions
    {
        public string Demo, Folder, File, Shot, Theme, Select, Page, Remote, Pick;
        // --demo mobile: the made-up phones and tablets.
        public bool IsMobileDemo
        {
            get { return MobileDemo.Is(Demo); }
        }
        // --update: the state of the version card in a picture (VersionHost.ShotStates).
        public string UpdateState;
        public double At = -1;
        public int Tab = -1;
        public bool Compact;
        public bool Wall;
        // The new layout (3.0): --layout new|classic, and for pictures --range, --customer, --fold and --offline.
        public string Layout, Range, Customer;
        public bool Fold, Offline;
        // Pictures of Watch: --rows compact|comfortable, --groups open|folded|auto, --top fold, --details fold.
        public string Rows, Groups;
        public bool ShowSkipped;
        public bool TopFolded, DetailsFolded;
        // Set by an update that restarted TrackVice while it watched this device.
        public bool ResumeWatch;
        public string Upload;
        public Size Size;
    }

    // Command line use, for scripts and Intune remediations.
    public static class Cli
    {
        public static void Usage()
        {
            Console.WriteLine("TrackVice " + Program.Version + " - follows SCCM and Intune deployments on this device");
            Console.WriteLine();
            foreach (string[] r in AboutDialog.CommandLine) Console.WriteLine("  " + r[0].PadRight(34) + " " + r[1]);
            Console.WriteLine();
            Console.WriteLine("Exit codes: 0 done, 1 error, 2 failed items were found");
        }

        public static int Run(string[] args)
        {
            string report = null, csv = null, session = null, folder = null, agent = null;
            AgentOptions ao = new AgentOptions();
            int hours = 24;
            string title = null, fleet = null;
            string ship = null, from = null;
            string publishTo = null, publishExe = null, applyExe = null, applySha = null;
            bool publish = false;
            string exportData = null;
            try
            {
                for (int i = 0; i < args.Length; i++)
                {
                    string a = args[i].TrimStart('/', '-').ToLowerInvariant();
                    switch (a)
                    {
                        case "report": report = Next(args, ref i); break;
                        case "csv": csv = Next(args, ref i); break;
                        case "session": session = Next(args, ref i); break;
                        case "folder": folder = Next(args, ref i); break;
                        case "hours": hours = Math.Max(0, Math.Min(CustomerCode.MaxHours, int.Parse(Next(args, ref i), CultureInfo.InvariantCulture))); break;
                        case "agent": agent = "run"; break;
                        case "agent-install": agent = "install"; break;
                        case "agent-remove": agent = "remove"; break;
                        case "agent-start": agent = "start"; break;
                        case "agent-stop": agent = "stop"; break;
                        case "agent-check": agent = "check"; break;
                        case "ts": ao.TaskSequence = true; break;
                        case "id": ao.Id = Next(args, ref i); break;
                        case "upload": ao.Upload = Next(args, ref i); break;
                        // At most ten years, as in a customer code, so the dates they are added to cannot overflow.
                        case "keep": ao.KeepHours = Math.Max(1, Math.Min(CustomerCode.MaxHours, int.Parse(Next(args, ref i), CultureInfo.InvariantCulture))); break;
                        case "max-days": ao.MaxDays = Math.Max(1, Math.Min(CustomerCode.MaxDaysLimit, int.Parse(Next(args, ref i), CultureInfo.InvariantCulture))); break;
                        case "once": ao.Once = true; break;
                        case "alert": ao.Alert = Next(args, ref i); break;
                        case "alert-test": ao.AlertTest = true; break;
                        case "no-mask":
                        case "raw-logs":
                        case "no-mdm-pack": ao.Flag(a); break;
                        case "policyvice-download": ao.Flag(a); break;
                        case "auto-timezone": ao.AutoTimeZone = true; break;
                        case "title": title = Next(args, ref i); break;
                        case "fleet-report": fleet = Next(args, ref i); break;
                        case "ship-report": ship = Next(args, ref i); break;
                        case "from": from = Next(args, ref i); break;
                        case "export-data": exportData = Next(args, ref i); break;
                        case "side":
                            DeviceSides.CliFilter = DeviceSides.Parse(Next(args, ref i));
                            if (DeviceSides.CliFilter == null) throw new ArgumentException("/side takes intune, sccm or both.");
                            break;
                        case "update": ao.UpdateLink = Next(args, ref i); break;
                        case "update-key": ao.UpdateKey = Next(args, ref i); break;
                        case "customer": CustomerInstall.Apply(ao, Next(args, ref i)); break;
                        case "customer-file": CustomerInstall.Apply(ao, CustomerInstall.FromFile(System.IO.Path.GetDirectoryName(System.Reflection.Assembly.GetExecutingAssembly().Location), Next(args, ref i))); break;
                        case "agent-update-apply": agent = "update-apply"; applyExe = Next(args, ref i); break;
                        case "sha256": applySha = Next(args, ref i); break;
                        case "publish-agent": publish = true; break;
                        case "to": publishTo = Next(args, ref i); break;
                        case "exe": publishExe = Next(args, ref i); break;
                        case "?":
                        case "h":
                        case "help": Usage(); return 0;
                        default: throw new ArgumentException("Unknown option: " + args[i]);
                    }
                }
                if (publish) return UpdatePublisher.Cli(publishTo, publishExe ?? System.Reflection.Assembly.GetExecutingAssembly().Location, new DpapiKeyStore());
                if (agent == "update-apply") return Agent.ApplyUpdate(applyExe, applySha);
                if (agent == "install") return Agent.Install(ao, System.Reflection.Assembly.GetExecutingAssembly().Location);
                if (agent == "remove")
                {
                    if (!Program.IsAdmin) throw new UnauthorizedAccessException("Removing the agent needs administrator rights.");
                    Agent.Remove(true);
                    Console.WriteLine("The TrackVice agent is removed. Its files in " + Agent.InstallDir + " are deleted; those in use go at the next restart.");
                    return 0;
                }
                if (agent == "start") return AgentControl.Start(ao, new WinAgentHost(System.Reflection.Assembly.GetExecutingAssembly().Location), Console.WriteLine);
                if (agent == "check") return AgentCheck.Cli(Console.WriteLine);
                if (agent == "stop") return AgentControl.Stop(new WinAgentHost(System.Reflection.Assembly.GetExecutingAssembly().Location), 120000, Console.WriteLine);
                if (agent == "run" && ao.TaskSequence) return TsAgent.Run(ao);
                if (agent == "run" && ao.AlertTest) return AgentAlerts.Test(ao.Alert, Environment.MachineName);
                if (agent == "run") return Agent.Run(ao);
                if (fleet != null) return Report.FleetCli(fleet, ao.Upload, hours, title);
                if (ship != null) return ReferenceUi.ShipCli(ship, from, folder, hours);
                if (exportData != null) return DataExport.Cli(exportData, ao.Upload, hours);
                if (report == null && csv == null && session == null)
                {
                    Usage();
                    return 1;
                }
                using (Engine e = folder != null ? Engine.ForFolder(folder) : Engine.ForLive(hours))
                {
                    e.Apply(e.Poll());
                    Session s = e.S;
                    if (session != null) s.Save(session);
                    if (report != null) File.WriteAllText(report, Report.Html(s, e.Now, new ReportOptions { Title = title }));
                    if (csv != null) Report.Csv(s, csv);
                    int failed = s.Count(State.Failed);
                    Console.WriteLine(s.Computer + ": " + s.Kind + ", " + s.Items.Count + " items, " + s.CountComplete + " done, " + s.CountActive + " in progress, " + failed + " failed, " + s.Findings.Count + " findings");
                    foreach (Finding f in s.Findings) Console.WriteLine("  " + f.SeverityName.PadRight(8) + " " + f.Title);
                    return failed > 0 ? 2 : 0;
                }
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("TrackVice: " + LaunchGuard.Message(ex));
                return 1;
            }
        }

        static string Next(string[] args, ref int i)
        {
            if (i + 1 >= args.Length) throw new ArgumentException("Missing value after " + args[i]);
            return args[++i];
        }
    }
}
