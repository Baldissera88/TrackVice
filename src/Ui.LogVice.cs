namespace TrackVice
{
    using System;
    using System.Diagnostics;
    using System.Drawing;
    using System.IO;
    using System.Threading;
    using System.Windows.Forms;

    // A thin progress bar for a row.
    public sealed class ThinBar : FlatControl
    {
        double value;

        public ThinBar()
        {
            Size = new Size(Dpi.S(220), Dpi.S(8));
            TabStop = false;
        }

        public double Value
        {
            get { return value; }
            set { this.value = Math.Max(0, Math.Min(1, value)); Invalidate(); }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(T.Card);
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            StateLook.Bar(g, new RectangleF(0, 0, Width - 1, Height - 1), value, T.Accent, Theme.Mix(T.Card, T.Text3, 0.3f));
        }
    }

    // Asks before LogVice is downloaded, then shows the download with its size and Cancel.
    public sealed class LogViceDialog : PageForm
    {
        public LogViceResult Result;
        // The user chose Find LogVice.exe instead.
        public bool FindChosen;
        // True for screenshots: nothing is asked or downloaded.
        public bool Demo;

        readonly ToolGet tool;
        readonly LogViceContext ctx;
        readonly bool open;
        readonly FlatButton bGo, bFind, bPage;
        readonly ThinBar bar = new ThinBar();
        static bool cleanUpHooked;
        LogViceRelease rel;
        LogViceWay way;
        string reason;
        volatile bool cancel;
        bool working, closeAfter;

        public LogViceDialog(Theme t, LogViceContext c, bool open) : this(t, c, open, ToolGet.LogVice) { }

        // The same window for any of the Vice tools.
        public LogViceDialog(Theme t, LogViceContext c, bool open, ToolGet tool) : base("Get " + tool.Name, t)
        {
            this.tool = tool;
            ctx = c;
            this.open = open;
            Size = new Size(Dpi.S(700), Dpi.S(430));
            way = tool.Way(c, out reason);
            bClose.Text = "Cancel";
            bClose.Primary = false;
            bClose.AutoWidth();
            bClose.Width = Math.Max(bClose.Width + Dpi.S(8), Dpi.S(96));
            bClose.ApplyTheme(t);
            // Docked from the right: Cancel, then Find LogVice.exe, then Release page, then Download and open.
            bFind = Footer("Find " + tool.ExeName, false, delegate { FindChosen = true; DialogResult = DialogResult.OK; Close(); });
            bPage = Footer("Release page", false, delegate { try { LaunchGuard.OpenWeb(LaunchGuard.WebLinkOr(rel != null ? rel.Url : null, tool.ReleasesUrl)); } catch (Exception) { } });
            bGo = Footer(open ? "Download and open" : "Download", true, delegate { Start(); });
            bGo.Enabled = false;
            bPage.Visible = false;
            FormClosing += delegate (object s, FormClosingEventArgs e)
            {
                // Cancel during the download stops it; the dialog closes when the download has ended.
                if (working) { cancel = true; closeAfter = true; e.Cancel = true; Say("Cancelling", "Stopping the download…", false); }
            };
            if (way == LogViceWay.Blocked || way == LogViceWay.NeedsWindows)
            {
                Card(way == LogViceWay.NeedsWindows ? "This is Windows PE" : tool.Name + " cannot be downloaded here", reason, false);
                bGo.Visible = false;
            }
            else Card(tool.Question(null), "Asking GitHub for the latest version of " + tool.Name + "…", false);
        }

        FlatButton Footer(string text, bool primary, MethodInvoker click)
        {
            FlatButton b = new FlatButton(text, null);
            b.Primary = primary;
            b.AutoWidth();
            b.Width = Math.Max(b.Width + Dpi.S(8), Dpi.S(96));
            b.Dock = DockStyle.Right;
            b.Click += Safe.Wrap(delegate { click(); });
            b.ApplyTheme(theme);
            Panel gap = new Panel();
            gap.Width = Dpi.S(8);
            gap.Dock = DockStyle.Right;
            footer.Controls.Add(gap);
            footer.Controls.Add(b);
            gap.BringToFront();
            b.BringToFront();
            return b;
        }

        // One card with what is going on, and the progress bar under it while downloading.
        void Card(string title, string text, bool progress)
        {
            ClearItems();
            Add(new SectionTitle(tool.Name));
            SettingRow row = new SettingRow(tool == ToolGet.LogVice ? Glyphs.Log : Glyphs.Shield, title, text, progress ? bar : null);
            row.WrapAccessory = true;
            Add(row);
            if (!progress && !working && rel != null && rel.Error == null && (way == LogViceWay.Install || way == LogViceWay.Keep || way == LogViceWay.Temp))
                Add(new SettingRow(Glyphs.Info, "Or find it yourself", "Find " + tool.ExeName + " chooses a " + tool.Name + " that is on this PC or a share. TrackVice remembers it.", null));
            Relayout();
        }

        void Say(string title, string text, bool progress)
        {
            Card(title, text, progress);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            if (Demo || way == LogViceWay.Blocked || way == LogViceWay.NeedsWindows) return;
            ThreadPool.QueueUserWorkItem(delegate
            {
                LogViceRelease r = tool.Latest();
                Ui(delegate { Asked(r); });
            });
        }

        // Shows the question with the version GitHub gave. Nothing has been downloaded yet.
        public void Asked(LogViceRelease r)
        {
            rel = r;
            if (r.Error != null)
            {
                Say(tool.Name + " could not be downloaded", r.Error + " Find " + tool.ExeName + ", or download it from the release page.", false);
                bPage.Visible = true;
                return;
            }
            Say(tool.Question(r), tool.WhatHappens(way, r, open), false);
            bGo.Enabled = true;
        }

        void Start()
        {
            if (rel == null || rel.Error != null || working) return;
            working = true;
            cancel = false;
            bGo.Enabled = false;
            bFind.Enabled = false;
            Progress(0, 0);
            string work;
            try { work = way == LogViceWay.Temp ? tool.NewTempFolder() : tool.NewWorkFolder(); }
            catch (Exception ex)
            {
                Failed(ex.Message);
                return;
            }
            IUpdatePrefs prefs = new PrefsUpdateStore();
            LogViceRelease r = rel;
            LogViceContext c = ctx;
            Thread th = new Thread(delegate ()
            {
                LogViceResult res = null;
                string err = null;
                bool stopped = false;
                try { res = tool.Get(r, c, work, prefs, delegate (long done, long all) { Ui(delegate { Progress(done, all); }); }, delegate { return cancel; }); }
                catch (OperationCanceledException) { stopped = true; }
                catch (LogViceException ex) { err = ex.Message; }
                catch (Exception ex) { err = tool.Name + " could not be downloaded: " + ex.Message; }
                // The download folder is not needed after the exe was copied or the MSI installed.
                if (res == null || res.Way != LogViceWay.Temp)
                    try { if (Directory.Exists(work)) Directory.Delete(work, true); } catch (Exception) { }
                Ui(delegate { Ended(res, err, stopped); });
            });
            th.IsBackground = true;
            th.Start();
        }

        public void Progress(long done, long all)
        {
            bGo.Enabled = false;
            bFind.Enabled = false;
            long size = all > 0 ? all : (way == LogViceWay.Install ? SizeOf(rel.Msi) : SizeOf(rel.Exe));
            bar.Value = size > 0 ? (double)done / size : 0;
            string name = way == LogViceWay.Install ? tool.MsiName : tool.ExeName;
            string text = done == 0 ? "Starting…" : ToolGet.Bytes(done) + (size > 0 ? " of " + ToolGet.Bytes(size) : "");
            Say("Downloading " + name + " " + (rel.Version ?? ""), text + ". Cancel stops the download; nothing is kept.", true);
        }

        static long SizeOf(GitHubAsset a)
        {
            return a == null ? 0 : a.Size;
        }

        void Ended(LogViceResult res, string err, bool stopped)
        {
            working = false;
            bFind.Enabled = true;
            if (stopped)
            {
                if (closeAfter) { Close(); return; }
                bGo.Enabled = true;
                Say("The download was cancelled", "Nothing was kept or installed. " + tool.WhatHappens(way, rel, open), false);
                return;
            }
            if (err != null)
            {
                Failed(err);
                return;
            }
            Result = res;
            if (res.Way == LogViceWay.Temp && !cleanUpHooked)
            {
                cleanUpHooked = true;
                Application.ApplicationExit += delegate { ToolGet.LogVice.CleanUpSession(); ToolGet.PolicyVice.CleanUpSession(); };
            }
            DialogResult = DialogResult.OK;
            Close();
        }

        public void Failed(string err)
        {
            working = false;
            Say(tool.Name + " was not downloaded", err, false);
            bPage.Visible = true;
            bGo.Enabled = false;
        }

        void Ui(MethodInvoker a)
        {
            if (IsDisposed || !IsHandleCreated) return;
            try { BeginInvoke((MethodInvoker)delegate { Safe.Run(delegate { a(); }); }); } catch (InvalidOperationException) { }
        }

        // A made-up release, for screenshots.
        public static LogViceRelease DemoRelease()
        {
            return DemoRelease(ToolGet.LogVice);
        }

        public static LogViceRelease DemoRelease(ToolGet tool)
        {
            string v = tool == ToolGet.LogVice ? "1.5.6" : "2.2.0";
            string at = tool.ReleasesUrl + "/download/v" + v + "/";
            LogViceRelease r = new LogViceRelease();
            r.Version = v;
            r.Url = tool.ReleasesUrl + "/tag/v" + v;
            r.Exe = new GitHubAsset();
            r.Exe.Name = tool.ExeName;
            r.Exe.Url = at + tool.ExeName;
            r.Exe.Size = 1843200;
            r.Msi = new GitHubAsset();
            r.Msi.Name = tool.MsiName;
            r.Msi.Url = at + tool.MsiName;
            r.Msi.Size = 2211840;
            r.Sums = new GitHubAsset();
            r.Sums.Name = AppUpdate.SumsName;
            r.Sums.Url = at + "SHA256SUMS.txt";
            return r;
        }
    }

    public sealed partial class MainForm
    {
        // What decides how LogVice can be got on this PC now: the same checks as the update gate, read on this thread.
        internal LogViceContext LogViceContextNow()
        {
            RefreshUpdateDeploying();
            UpdateContext u = new UpdateContext();
            u.Window = true;
            u.Screenshot = start.Shot != null;
            u.Deploying = updateDeploying;
            bool system = false;
            try
            {
                using (System.Security.Principal.WindowsIdentity id = System.Security.Principal.WindowsIdentity.GetCurrent()) system = id.IsSystem;
            }
            catch (Exception) { }
            bool ts = false;
            try
            {
                foreach (string n in new string[] { "TSManager", "TsProgressUI" })
                {
                    Process[] ps = Process.GetProcessesByName(n);
                    if (ps.Length > 0) ts = true;
                    foreach (Process p in ps) p.Dispose();
                }
            }
            catch (Exception) { }
            using (LiveRegistry reg = new LiveRegistry()) UpdateGate.ReadDevice(u, reg, Environment.UserName, system, ts);
            return LogViceContext.From(u, Program.IsAdmin);
        }

        // LogVice is not found: asks first, then downloads it or lets the user find it. Returns the exe, or null.
        string GetLogVice()
        {
            return GetTool(ToolGet.LogVice);
        }

        // The same for any of the Vice tools.
        string GetTool(ToolGet tool)
        {
            LogViceContext c = LogViceContextNow();
            LogViceResult res;
            bool find;
            using (LogViceDialog d = new LogViceDialog(theme, c, true, tool))
            {
                if (d.ShowDialog(this) != DialogResult.OK) return null;
                res = d.Result;
                find = d.FindChosen;
            }
            if (find) return FindToolExe(tool);
            if (res == null) return null;
            string exe = LogViceLink.Find(tool) ?? res.Exe;
            Status(res.Way == LogViceWay.Install ? tool.Name + " " + res.Version + " is installed." : res.Way == LogViceWay.Temp ? tool.Name + " " + res.Version + " is in a temporary folder until TrackVice closes." : tool.Name + " " + res.Version + " is in " + tool.KeepFolder + ".");
            return exe;
        }

        string FindLogViceExe()
        {
            return FindToolExe(ToolGet.LogVice);
        }

        string FindToolExe(ToolGet tool)
        {
            using (OpenFileDialog d = new OpenFileDialog())
            {
                d.Filter = tool.Name + "|" + tool.ExeName + "|Programs (*.exe)|*.exe";
                d.Title = "Locate " + tool.ExeName;
                if (d.ShowDialog(this) != DialogResult.OK) return null;
                Prefs.Set(tool.PrefName, d.FileName);
                return d.FileName;
            }
        }

        // Opens PolicyVice, which shows the policies of the PC it runs on. Not there yet: asks, then gets it.
        void OpenPolicyVice()
        {
            Telemetry.Count("open_policyvice");
            string exe = LogViceLink.Find(ToolGet.PolicyVice);
            if (exe == null) exe = GetTool(ToolGet.PolicyVice);
            if (exe == null) return;
            try
            {
                LogViceLink.OpenPolicyVice(exe, null);
                Status("PolicyVice shows the policies of this PC" + (PolicyViceIsOtherDevice() ? ", not of the device TrackVice shows." : "."));
            }
            catch (Exception ex) { Status("PolicyVice could not be started: " + ex.Message); }
        }

        // True when TrackVice shows a device that is not this PC: a saved session, or one from the agent or Intune.
        bool PolicyViceIsOtherDevice()
        {
            return engine != null && engine.Mode != Modes.Live;
        }

        public static readonly string[] LogVicePages = { "policyvice-get", "logvice-get", "logvice-progress", "logvice-failed", "logvice-pe", "logvice-deploying" };

        // Screenshots: the question, the download, a failed check, Windows PE and a device that deploys.
        Form ShotLogVice()
        {
            LogViceContext c = new LogViceContext();
            c.Window = true;
            if (start.Page == "logvice-pe") c.WinPE = true;
            if (start.Page == "logvice-deploying") c.Oobe = true;
            ToolGet tool = start.Page == "policyvice-get" ? ToolGet.PolicyVice : ToolGet.LogVice;
            LogViceDialog d = new LogViceDialog(theme, c, true, tool);
            d.Demo = true;
            LogViceRelease r = LogViceDialog.DemoRelease(tool);
            d.Shown += delegate
            {
                if (start.Page == "logvice-pe") return;
                d.Asked(r);
                if (start.Page == "logvice-progress") d.Progress(1048576, r.Exe.Size);
                else if (start.Page == "logvice-failed") d.Failed("The downloaded LogVice.exe does not match its checksum in SHA256SUMS.txt, so it was not used and nothing was installed. Try again later, or download LogVice from " + r.Url + ".");
            };
            return d;
        }
    }
}
