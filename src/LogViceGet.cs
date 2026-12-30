namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.IO;
    using System.Net;
    using System.Text.RegularExpressions;

    // What GitHub says about the latest release of LogVice.
    public sealed class LogViceRelease
    {
        public string Version, Url, Error;
        public GitHubAsset Msi, Exe, Sums;
        // SHA256SUMS.txt.sig, when the release has one. Needed once this TrackVice has a release key.
        public GitHubAsset Sig;
    }

    // How LogVice can be got here, decided before anything is downloaded.
    public enum LogViceWay
    {
        // Install LogVice.msi: the user is an administrator on a PC that is not deploying.
        Install,
        // Keep LogVice.exe in TrackVice's folder under %LOCALAPPDATA%.
        Keep,
        // A device that deploys: LogVice.exe in a temporary folder for this session only.
        Temp,
        // Windows PE: LogVice needs the full Windows.
        NeedsWindows,
        Blocked
    }

    // What decides the way. Filled from the same checks as the update gate.
    public sealed class LogViceContext
    {
        public bool Window, Screenshot, WinPE, System, Oobe, TaskSequence, Deploying, Policy, Admin;

        public static LogViceContext From(UpdateContext u, bool admin)
        {
            LogViceContext c = new LogViceContext();
            if (u == null) return c;
            c.Window = u.Window;
            c.Screenshot = u.Screenshot;
            c.WinPE = u.WinPE;
            c.System = u.System;
            c.Oobe = u.Oobe;
            c.TaskSequence = u.TaskSequence;
            c.Deploying = u.Deploying;
            c.Policy = u.Policy;
            c.Admin = admin;
            return c;
        }

        public bool DeviceDeploys
        {
            get { return Oobe || TaskSequence || Deploying; }
        }
    }

    // The web as LogViceGet uses it. Replaced in the tests.
    public interface IReleaseWeb
    {
        string Text(string url);
        // progress gets the bytes so far and the whole size, or 0. cancelled is asked while it downloads.
        void Save(string url, string path, Action<long, long> progress, Func<bool> cancelled);
    }

    public sealed class GitHubReleaseWeb : IReleaseWeb
    {
        public string Text(string url)
        {
            return GitHubFiles.FetchText(url);
        }

        public void Save(string url, string path, Action<long, long> progress, Func<bool> cancelled)
        {
            GitHubFiles.Download(url, path, progress, cancelled);
        }
    }

    public sealed class LogViceException : Exception
    {
        public LogViceException(string message) : base(message) { }
    }

    // Where LogVice ended up.
    public sealed class LogViceResult
    {
        public string Exe;
        public LogViceWay Way;
        public string Version;
    }

    // Gets one of the Vice tools from its GitHub releases when it is not on this PC, only after the user asked for it.
    // LogVice and PolicyVice have the same kind of release: <Name>.exe, <Name>.msi and SHA256SUMS.txt.
    public sealed class ToolGet
    {
        public readonly string Name, Repo, ReleasesUrl, ApiUrl, MsiName, ExeName, PrefName;

        public static readonly ToolGet LogVice = new ToolGet("LogVice");
        public static readonly ToolGet PolicyVice = new ToolGet("PolicyVice");

        public ToolGet(string name)
        {
            Name = name;
            Repo = "Baldissera88/" + name;
            ReleasesUrl = "https://github.com/" + Repo + "/releases";
            ApiUrl = "https://api.github.com/repos/" + Repo + "/releases/latest";
            MsiName = name + ".msi";
            ExeName = name + ".exe";
            PrefName = name + "Path";
            rxUrl = new Regex("\"html_url\"\\s*:\\s*\"(https://github\\.com/" + Regex.Escape(Repo) + "/releases/tag/[^\"]+)\"", RegexOptions.IgnoreCase);
            string n = name;
            InstalledExe = delegate
            {
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), n + "\\" + n + ".exe");
            };
        }

        public static IReleaseWeb Web = new GitHubReleaseWeb();
        // Installs the MSI and returns the exit code of msiexec. Replaced in the tests.
        public static Func<string, int> RunMsi = InstallMsi;
        // Where the MSI puts the exe.
        public Func<string> InstalledExe;
        // A copy in a temporary folder, for this session only, on a device that deploys.
        public string SessionExe;

        // Says how the tool can be got here, and why not when it cannot.
        public LogViceWay Way(LogViceContext c, out string reason)
        {
            reason = null;
            if (c == null || !c.Window) { reason = "TrackVice downloads " + Name + " only from its window."; return LogViceWay.Blocked; }
            if (c.Screenshot) { reason = "No download while TrackVice takes a screenshot."; return LogViceWay.Blocked; }
            if (c.WinPE) { reason = Name + " needs the full Windows and does not run in Windows PE. " + (Name == "LogVice" ? "Open the logs after Windows is installed, or copy them to another PC." : "Open it after Windows is installed."); return LogViceWay.NeedsWindows; }
            if (c.Policy) { reason = "Your organization has turned off downloads from GitHub with the policy value " + UpdateGate.PolicyValue + ". Find " + ExeName + ", or ask for it to be installed."; return LogViceWay.Blocked; }
            if (c.DeviceDeploys) return LogViceWay.Temp;
            if (c.System) { reason = "TrackVice does not download " + Name + " while it runs as SYSTEM."; return LogViceWay.Blocked; }
            return c.Admin ? LogViceWay.Install : LogViceWay.Keep;
        }

        // The question before anything is downloaded.
        public string Question(LogViceRelease r)
        {
            string v = r != null && r.Version != null ? " " + r.Version : "";
            return Name + " is not on this PC. Download " + Name + v + " from GitHub?";
        }

        // What it opens, for the sentences below: LogVice opens logs, PolicyVice the policies of this PC.
        string Opens
        {
            get { return Name == "LogVice" ? "opens the logs in it" : "opens it"; }
        }

        // What Download and open does, in one or two sentences.
        public string WhatHappens(LogViceWay w, LogViceRelease r, bool open)
        {
            string size = r != null ? SizeText(w == LogViceWay.Install ? r.Msi : r.Exe) : null;
            string from = "TrackVice downloads " + (w == LogViceWay.Install ? MsiName : ExeName) + (size != null ? " (" + size + ")" : "") + " from github.com/" + Repo + " and checks it against the release's " + AppUpdate.SumsName + (ReleaseSignature.Configured ? " and its signature with the release key" : "") + ". ";
            switch (w)
            {
                case LogViceWay.Install: return from + "Then it installs " + Name + " for everyone on this PC" + (open ? " and " + Opens + "." : ".");
                case LogViceWay.Keep: return from + "Then it keeps " + ExeName + " in " + KeepFolder + (open ? " and " + Opens : "") + ". Nothing is installed.";
                case LogViceWay.Temp: return from + "This device is deploying, so nothing is installed: " + ExeName + " is kept in a temporary folder until TrackVice closes.";
                default: return null;
            }
        }

        public static string SizeText(GitHubAsset a)
        {
            if (a == null || a.Size <= 0) return null;
            return Bytes(a.Size);
        }

        public static string Bytes(long n)
        {
            if (n < 1024 * 1024) return Math.Max(1, (n + 1023) / 1024).ToString(CultureInfo.InvariantCulture) + " KB";
            return (n / (1024.0 * 1024.0)).ToString("0.0", CultureInfo.InvariantCulture) + " MB";
        }

        // Asks GitHub for the latest release. Only the release information is read, nothing is downloaded.
        public LogViceRelease Latest()
        {
            LogViceRelease r = new LogViceRelease();
            try { Parse(Web.Text(ApiUrl), r); }
            catch (WebException ex)
            {
                HttpWebResponse hr = ex.Response as HttpWebResponse;
                string limit = hr == null ? null : RateLimit((int)hr.StatusCode, hr.Headers["X-RateLimit-Remaining"], hr.Headers["Retry-After"], hr.Headers["X-RateLimit-Reset"]);
                r.Error = limit ?? (hr != null && hr.StatusCode == HttpStatusCode.NotFound ? Name + " has no release on GitHub yet." : "GitHub could not be reached.");
            }
            catch (Exception) { r.Error = "GitHub could not be reached."; }
            return r;
        }

        // GitHub answers 403 or 429 when the hourly limit of questions without a sign-in is used up, from this network
        // address. Then it says so, with the time it ends when GitHub gives it. Null for any other answer.
        public static string RateLimit(int status, string remaining, string retryAfter, string resetEpoch)
        {
            if (status != 403 && status != 429) return null;
            bool limited = (remaining != null && remaining.Trim() == "0") || !string.IsNullOrEmpty(retryAfter) || status == 429;
            if (!limited) return null;
            string when = "";
            long epoch;
            if (resetEpoch != null && long.TryParse(resetEpoch.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out epoch) && epoch > 0 && epoch < 32503680000L)
                when = " It ends at " + new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(epoch).ToString("HH:mm", CultureInfo.InvariantCulture) + " UTC.";
            else
            {
                int seconds;
                if (retryAfter != null && int.TryParse(retryAfter.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out seconds) && seconds > 0)
                    when = " Try again in " + Math.Max(1, (seconds + 59) / 60) + " minutes.";
            }
            return "GitHub's rate limit for this network address is used up for now." + when;
        }

        static readonly Regex RxTag = new Regex("\"tag_name\"\\s*:\\s*\"([^\"]+)\"");
        readonly Regex rxUrl;

        public void Parse(string json, LogViceRelease r)
        {
            json = json ?? "";
            Match tag = RxTag.Match(json);
            if (!tag.Success) { r.Error = "GitHub returned no version of " + Name + "."; return; }
            r.Version = tag.Groups[1].Value.Trim().TrimStart('v', 'V');
            Match url = rxUrl.Match(json);
            r.Url = url.Success ? LaunchGuard.WebLinkOr(url.Groups[1].Value, ReleasesUrl) : ReleasesUrl;
            Dictionary<string, GitHubAsset> a = GitHubFiles.Assets(json, Repo, new string[] { MsiName, ExeName, AppUpdate.SumsName, ReleaseSignature.SigName });
            a.TryGetValue(ReleaseSignature.SigName, out r.Sig);
            a.TryGetValue(MsiName, out r.Msi);
            a.TryGetValue(ExeName, out r.Exe);
            a.TryGetValue(AppUpdate.SumsName, out r.Sums);
            if (r.Sums == null) r.Error = "The " + Name + " release has no " + AppUpdate.SumsName + ", so its files cannot be checked.";
            else if (r.Exe == null && r.Msi == null) r.Error = "The " + Name + " release has no " + ExeName + " or " + MsiName + ".";
            // With a release key in this build, a release without a signature is told before anything is downloaded.
            else if (ReleaseSignature.Configured && r.Sig == null) r.Error = ReleaseSignature.Problem(new byte[0], null, Name, r.Version, ReleaseSignature.PublicKeyForCheck);
        }

        string keepFolder;

        // TrackVice's own folder for the tool, under %LOCALAPPDATA%. Set in the tests.
        public string KeepFolder
        {
            set { keepFolder = value; }
            get
            {
                if (keepFolder != null) return keepFolder;
                string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                if (string.IsNullOrEmpty(local)) local = Path.GetTempPath();
                return Path.Combine(Path.Combine(local, "TrackVice"), Name);
            }
        }

        // A new folder for this session under the temporary folder. As SYSTEM in a task sequence that is C:\Windows\Temp,
        // where every user may add files to new folders, and the exe would then start as SYSTEM from it. So the folder
        // gets its own access list: only SYSTEM, the administrators and this user, nothing inherited.
        public string NewTempFolder()
        {
            // As administrator the person's own temporary folder will not do either: see UpdateFolder.
            if (UpdateFolder.Elevated()) return UpdateFolder.NewAdmin("TrackVice-" + Name);
            string dir = Path.Combine(Path.GetTempPath(), "TrackVice-" + Name + "-" + Guid.NewGuid().ToString("N"));
            CreatePrivateFolder(dir);
            return dir;
        }

        // The folder the MSI or exe is downloaded to before it is installed or kept.
        public string NewWorkFolder()
        {
            if (UpdateFolder.Elevated()) return UpdateFolder.NewAdmin("TrackVice-" + Name);
            return Path.Combine(AppUpdate.UpdatesRoot, Name + "-" + Guid.NewGuid().ToString("N").Substring(0, 8));
        }

        // The access list of such a folder, for the user with the SID given.
        public static string PrivateFolderSddl(string userSid)
        {
            string sddl = "D:P(A;OICI;FA;;;SY)(A;OICI;FA;;;BA)";
            if (!string.IsNullOrEmpty(userSid) && userSid != "S-1-5-18" && System.Text.RegularExpressions.Regex.IsMatch(userSid, "^S-1-[0-9-]+$"))
                sddl += "(A;OICI;FA;;;" + userSid + ")";
            return sddl;
        }

        // Makes a new folder that nobody else made first, with the access list above on Windows.
        public static void CreatePrivateFolder(string dir)
        {
            if (Directory.Exists(dir) || File.Exists(dir)) throw new IOException("The folder " + dir + " is already there, so it was not used.");
            if (Environment.OSVersion.Platform != PlatformID.Win32NT)
            {
                Directory.CreateDirectory(dir);
                return;
            }
            string sid;
            using (System.Security.Principal.WindowsIdentity id = System.Security.Principal.WindowsIdentity.GetCurrent()) sid = id.User.Value;
            System.Security.AccessControl.DirectorySecurity ds = new System.Security.AccessControl.DirectorySecurity();
            ds.SetSecurityDescriptorSddlForm(PrivateFolderSddl(sid));
            ds.SetAccessRuleProtection(true, false);
            Directory.CreateDirectory(dir, ds);
        }

        // Downloads SHA256SUMS.txt of the release into work and returns its text, after the same check TrackVice's own
        // update goes through (ReleaseSignature.CheckedSums): with a release key in this build the list must carry a valid
        // SHA256SUMS.txt.sig and name this tool and version; without a key the list is taken as it is, as before 3.1.6.
        string CheckedSums(LogViceRelease r, string work, Func<bool> cancelled)
        {
            string sumsPath = Path.Combine(work, AppUpdate.SumsName);
            Web.Save(r.Sums.Url, sumsPath, null, cancelled);
            if (!ReleaseSignature.Configured) return AppUpdate.ReadSums(sumsPath);
            byte[] sig = null;
            if (r.Sig != null)
            {
                string sigPath = Path.Combine(work, ReleaseSignature.SigName);
                Web.Save(r.Sig.Url, sigPath, null, cancelled);
                if (new FileInfo(sigPath).Length > ReleaseSignature.MaxSigBytes) throw new LogViceException(ReleaseSignature.SigName + " in the " + Name + " release is larger than a signature, so nothing was used.");
                sig = File.ReadAllBytes(sigPath);
            }
            if (new FileInfo(sumsPath).Length > AppUpdate.MaxSums) throw new LogViceException(AppUpdate.SumsName + " in the " + Name + " release is larger than expected, so nothing was used.");
            try { return ReleaseSignature.CheckedSums(File.ReadAllBytes(sumsPath), sig, Name, r.Version); }
            catch (InvalidOperationException ex) { throw new LogViceException(ex.Message); }
        }

        // Downloads, checks and puts the tool where the way says. work is an empty folder for the download.
        // Throws LogViceException with a plain message when it stops; OperationCanceledException when cancelled.
        public LogViceResult Get(LogViceRelease r, LogViceContext c, string work, IUpdatePrefs prefs, Action<long, long> progress, Func<bool> cancelled)
        {
            string reason;
            LogViceWay w = Way(c, out reason);
            if (w == LogViceWay.Blocked || w == LogViceWay.NeedsWindows) throw new LogViceException(reason);
            if (r == null || r.Error != null) throw new LogViceException(r == null ? "There is no " + Name + " release to download." : r.Error);
            // An administrator without an MSI in the release still gets the exe in the folder.
            if (w == LogViceWay.Install && r.Msi == null) w = LogViceWay.Keep;
            GitHubAsset asset = w == LogViceWay.Install ? r.Msi : r.Exe;
            if (asset == null) throw new LogViceException("The " + Name + " release has no " + (w == LogViceWay.Install ? MsiName : ExeName) + ". Download it from " + (r.Url ?? ReleasesUrl) + ".");
            Directory.CreateDirectory(work);
            string file = Path.Combine(work, asset.Name);
            string sums = CheckedSums(r, work, cancelled);
            if (AppUpdate.ExpectedHash(sums, asset.Name) == null)
                throw new LogViceException(AppUpdate.SumsName + " in the " + Name + " release does not list " + asset.Name + ", so it cannot be checked. Nothing was installed.");
            Web.Save(asset.Url, file, progress, cancelled);
            if (!AppUpdate.Matches(sums, asset.Name, file))
            {
                try { File.Delete(file); } catch (Exception) { }
                throw new LogViceException("The downloaded " + asset.Name + " does not match its checksum in " + AppUpdate.SumsName + ", so it was not used and nothing was installed. Try again later, or download " + Name + " from " + (r.Url ?? ReleasesUrl) + ".");
            }
            LogViceResult res = new LogViceResult();
            res.Way = w;
            res.Version = r.Version;
            switch (w)
            {
                case LogViceWay.Install:
                    // Held open for reading while Windows asks for administrator rights and installs, so the MSI cannot be swapped.
                    int code;
                    using (FileStream held = AppUpdate.OpenChecked(file, AppUpdate.ExpectedHash(sums, asset.Name))) code = RunMsi(file);
                    if (code == 1223) throw new LogViceException(Name + " was not installed, because administrator rights were not given.");
                    if (code == 1618) throw new LogViceException("Another installation is running. Try again when it has finished.");
                    if (code != 0 && code != 3010 && code != 1641) throw new LogViceException("The " + Name + " installation ended with code " + code + ".");
                    res.Exe = InstalledExe();
                    // The MSI registers the tool, so it is found without a saved path.
                    if (prefs != null) prefs.Set(PrefName, null);
                    break;
                case LogViceWay.Keep:
                    Directory.CreateDirectory(KeepFolder);
                    string target = Path.Combine(KeepFolder, ExeName);
                    File.Copy(file, target, true);
                    res.Exe = target;
                    if (prefs != null) prefs.Set(PrefName, target);
                    break;
                default:
                    // The checked file stays where it is, in the temporary folder, and is not remembered after this session.
                    res.Exe = file;
                    SessionExe = file;
                    break;
            }
            return res;
        }

        // For the agent, which has no window and asks no one: downloads <Name>.exe of the release into work, an empty
        // folder made for it, and checks it against the release's SHA256SUMS.txt. Returns the file; hash is the one it was
        // checked against, to check it again before it runs. Throws LogViceException when it stops.
        public string GetExe(LogViceRelease r, string work, Func<bool> cancelled, out string hash)
        {
            hash = null;
            if (r == null || r.Error != null) throw new LogViceException(r == null ? "There is no " + Name + " release to download." : r.Error);
            if (r.Exe == null) throw new LogViceException("The " + Name + " release has no " + ExeName + ".");
            string file = Path.Combine(work, ExeName);
            string sums = CheckedSums(r, work, cancelled);
            string want = AppUpdate.ExpectedHash(sums, r.Exe.Name);
            if (want == null) throw new LogViceException(AppUpdate.SumsName + " in the " + Name + " release does not list " + r.Exe.Name + ", so it cannot be checked.");
            Web.Save(r.Exe.Url, file, null, cancelled);
            if (!AppUpdate.Matches(sums, r.Exe.Name, file))
            {
                try { File.Delete(file); } catch (Exception) { }
                throw new LogViceException("The downloaded " + r.Exe.Name + " does not match its checksum in " + AppUpdate.SumsName + ", so it was not used.");
            }
            hash = want;
            return file;
        }

        static int InstallMsi(string file)
        {
            string log = Path.Combine(Path.GetDirectoryName(file), "install.log");
            System.Diagnostics.ProcessStartInfo psi = new System.Diagnostics.ProcessStartInfo(
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "msiexec.exe"),
                "/i \"" + file + "\" /passive /norestart /l*v \"" + log + "\"");
            psi.UseShellExecute = true;
            psi.Verb = "runas";
            try
            {
                using (System.Diagnostics.Process p = System.Diagnostics.Process.Start(psi))
                {
                    p.WaitForExit();
                    return p.ExitCode;
                }
            }
            catch (System.ComponentModel.Win32Exception ex) { return ex.NativeErrorCode == 1223 ? 1223 : 1603; }
        }

        // Removes the temporary copy when TrackVice closes. The tool may still have it open, so this only tries.
        public void CleanUpSession()
        {
            string exe = SessionExe;
            if (exe == null) return;
            try { Directory.Delete(Path.GetDirectoryName(exe), true); } catch (Exception) { }
        }

        // The version of an exe, or null.
        public static string VersionOf(string exe)
        {
            try
            {
                if (string.IsNullOrEmpty(exe) || !File.Exists(exe)) return null;
                System.Diagnostics.FileVersionInfo v = System.Diagnostics.FileVersionInfo.GetVersionInfo(exe);
                string s = v.ProductVersion ?? v.FileVersion;
                return string.IsNullOrEmpty(s) ? null : s.Trim();
            }
            catch (Exception) { return null; }
        }

        // Where the tool is on this PC, or null: the path the user chose, where its MSI registered it, beside TrackVice,
        // Program Files, and the copies Download keeps. tests replace the registry and the file check.
        public string Find(string custom, bool admin, Func<string, string> installDir, Func<string, string> appPath, string beside, Func<string, bool> exists)
        {
            List<string> candidates = new List<string>();
            // The chosen path is stored per user. When TrackVice runs as administrator it would start that program
            // as administrator, so only trust it then when it is in a folder that only administrators can change.
            if (!string.IsNullOrEmpty(custom) && (!admin || UnderProgramFiles(custom))) candidates.Add(custom);
            try
            {
                string dir = installDir == null ? null : installDir(Name);
                if (!string.IsNullOrEmpty(dir)) candidates.Add(Path.Combine(dir, ExeName));
                string exe = appPath == null ? null : appPath(ExeName);
                if (!string.IsNullOrEmpty(exe)) candidates.Add(exe.Trim('"'));
            }
            catch (Exception) { }
            if (!string.IsNullOrEmpty(beside)) candidates.Add(Path.Combine(beside, ExeName));
            candidates.Add(InstalledExe());
            if (!admin) candidates.Add(Path.Combine(KeepFolder, ExeName));
            if (SessionExe != null) candidates.Add(SessionExe);
            foreach (string c in candidates)
            {
                try { if (!string.IsNullOrEmpty(c) && exists(c)) return c; } catch (Exception) { }
            }
            return null;
        }

        public static bool UnderProgramFiles(string path)
        {
            try
            {
                string full = Path.GetFullPath(path);
                foreach (Environment.SpecialFolder f in new Environment.SpecialFolder[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86 })
                {
                    string root = Environment.GetFolderPath(f);
                    if (!string.IsNullOrEmpty(root) && full.StartsWith(root.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase)) return true;
                }
            }
            catch (Exception) { }
            return false;
        }
    }

    // LogVice, as the rest of TrackVice and the tests have always asked for it.
    public static class LogViceGet
    {
        public const string Repo = "Baldissera88/LogVice";
        public const string ReleasesUrl = "https://github.com/" + Repo + "/releases";
        public const string ApiUrl = "https://api.github.com/repos/" + Repo + "/releases/latest";
        public const string MsiName = "LogVice.msi";
        public const string ExeName = "LogVice.exe";
        public const string PrefName = "LogVicePath";

        static ToolGet T { get { return ToolGet.LogVice; } }

        public static IReleaseWeb Web { get { return ToolGet.Web; } set { ToolGet.Web = value; } }
        public static Func<string, int> RunMsi { get { return ToolGet.RunMsi; } set { ToolGet.RunMsi = value; } }
        public static Func<string> InstalledExe { get { return T.InstalledExe; } set { T.InstalledExe = value; } }
        public static string SessionExe { get { return T.SessionExe; } set { T.SessionExe = value; } }
        public static string KeepFolder { get { return T.KeepFolder; } set { T.KeepFolder = value; } }

        public static LogViceWay Way(LogViceContext c, out string reason) { return T.Way(c, out reason); }
        public static string Question(LogViceRelease r) { return T.Question(r); }
        public static string WhatHappens(LogViceWay w, LogViceRelease r, bool open) { return T.WhatHappens(w, r, open); }
        public static string SizeText(GitHubAsset a) { return ToolGet.SizeText(a); }
        public static string Bytes(long n) { return ToolGet.Bytes(n); }
        public static LogViceRelease Latest() { return T.Latest(); }
        public static void Parse(string json, LogViceRelease r) { T.Parse(json, r); }
        public static string NewTempFolder() { return T.NewTempFolder(); }
        public static string PrivateFolderSddl(string userSid) { return ToolGet.PrivateFolderSddl(userSid); }
        public static void CreatePrivateFolder(string dir) { ToolGet.CreatePrivateFolder(dir); }
        public static LogViceResult Get(LogViceRelease r, LogViceContext c, string work, IUpdatePrefs prefs, Action<long, long> progress, Func<bool> cancelled) { return T.Get(r, c, work, prefs, progress, cancelled); }
        public static void CleanUpSession() { T.CleanUpSession(); }
        public static string VersionOf(string exe) { return ToolGet.VersionOf(exe); }
    }
}
