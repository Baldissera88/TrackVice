namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Text.RegularExpressions;

    // The MSI product codes the apps' policies name in their detection rule, by app ID. The IME log has them in the
    // "Get policies" line; the agent checks them against the Uninstall key of the device (MdmWatch.ReadWin32Uninstall).
    // One list for the process: the log parser and the registry reader are separate objects of one agent.
    public static class AppProductCodes
    {
        static readonly object gate = new object();
        static readonly Dictionary<string, string> codes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        const int Max = 2000;

        static readonly Regex RxId = new Regex("\"Id\"\\s*:\\s*\"(?<id>[0-9A-Fa-f]{8}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{12})\"", RegexOptions.Compiled);
        // The rule is JSON inside a JSON string, so the quotes before the code can carry any number of backslashes.
        static readonly Regex RxCode = new Regex(@"ProductCode[\\""\s:]*\{?(?<g>[0-9A-Fa-f]{8}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{12})", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        // The product code each app of a "Get policies" line names, by app ID (lower case) as "{code}" (lower case).
        public static Dictionary<string, string> Find(string text)
        {
            Dictionary<string, string> d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrEmpty(text)) return d;
            if (text.Length > 262144) text = text.Substring(0, 262144);
            MatchCollection all = RxId.Matches(text);
            for (int k = 0; k < all.Count; k++)
            {
                int from = all[k].Index, to = k + 1 < all.Count ? all[k + 1].Index : text.Length;
                int len = Math.Min(to - from, 20000);
                Match c = RxCode.Match(text.Substring(from, len));
                if (c.Success) d[all[k].Groups["id"].Value.ToLowerInvariant()] = "{" + c.Groups["g"].Value.ToLowerInvariant() + "}";
            }
            return d;
        }

        public static void Remember(string appId, string code)
        {
            if (string.IsNullOrEmpty(appId) || string.IsNullOrEmpty(code)) return;
            lock (gate)
            {
                if (codes.Count >= Max && !codes.ContainsKey(appId)) return;
                codes[appId.ToLowerInvariant()] = code;
            }
        }

        public static List<KeyValuePair<string, string>> Snapshot()
        {
            lock (gate) return new List<KeyValuePair<string, string>>(codes);
        }

        public static void Clear()
        {
            lock (gate) codes.Clear();
        }
    }

    // Win32 and Store app rules W1-W4 (with the Uninstall-key check), MSI line-of-business rules M1-M4.
    // Returns a verdict as data; it never changes the item.
    public static class AppVerdict
    {
        // Info keys of the MSI reader (EnterpriseDesktopAppManagement status and last error) and of the Win32 policy.
        public const string MsiStatusKey = InfoKeys.MsiStatus;
        public const string MsiLastErrorKey = InfoKeys.MsiLastError;
        public const string ProductCodeKey = InfoKeys.MsiProductCode;

        // The app waits for a restart and is not known to be installed.
        public const string WaitsForRestart = VerdictCodes.WaitsForRestart;

        // The same wait is not a reason to act on for this long.
        public static readonly TimeSpan AttentionAfter = TimeSpan.FromHours(24);
        public static readonly TimeSpan RetryAttentionAfter = TimeSpan.FromHours(2);
        // How long the IME or the MDM client can be quiet before an installed app that is still reported as installing is told.
        public static readonly TimeSpan QuietBefore = TimeSpan.FromMinutes(10);

        public static Verdict Of(Session s, Item i, DateTime nowUtc)
        {
            if (i == null) return null;
            if (i.Kind == Kinds.MsiApp) return Msi(s, i, nowUtc);
            if (i.Kind == Kinds.Win32App || i.Kind == Kinds.StoreApp) return Win32(s, i, nowUtc);
            return null;
        }

        static bool Open(State st)
        {
            return st == State.Installing || st == State.Pending || st == State.Downloading || st == State.Detecting;
        }

        static string Clock(DateTime utc)
        {
            return Txt.LocalTime(utc);
        }

        // Installed, and Intune still reports it as not finished.
        internal static Verdict Waiting(Session s, Item i, DateTime nowUtc, DateTime sinceUtc, bool actionable, string what, string why, string todo, string sub)
        {
            Verdict v = new Verdict();
            v.Code = VerdictCodes.InstalledWaiting;
            v.State = State.Pending;
            v.Chip = "Installed · Intune waiting";
            v.Sub = sub;
            v.What = what;
            v.Why = why;
            v.Todo = todo;
            Phase p = s == null || i.PhaseKey == null ? null : s.FindPhase(i.PhaseKey);
            bool esp = Phases.IsEsp(i.PhaseKey) && (p == null || !States.IsComplete(p.State));
            v.Level = esp ? WatchHead.Warn : WatchHead.Quiet;
            v.WaitingSinceUtc = sinceUtc;
            v.Attention = actionable || nowUtc - sinceUtc >= AttentionAfter;
            return v;
        }

        // The ESP lags behind the source that owns the install.
        static Verdict EspLag(string what)
        {
            Verdict v = new Verdict();
            v.Code = VerdictCodes.DoneEspLag;
            v.State = State.Succeeded;
            v.Chip = "Done";
            v.Sub = "finished: success · ESP behind";
            v.What = what;
            v.Level = WatchHead.Good;
            v.Attention = false;
            return v;
        }

        // ---- Win32 apps and Store apps (new) ----

        static Verdict Win32(Session s, Item i, DateTime now)
        {
            // Succeeded too: a 3.0.1 agent uploads the state W1 gave, and the app works the verdict out again from it.
            if (!Open(i.State) && i.State != State.Succeeded) return null;
            SourceState ime = SourceStates.Latest(i, SourceStates.ImeReg, SourceStates.ImeLog);
            SourceState esp = SourceStates.Latest(i, SourceStates.Esp);

            // W1 and W4: the IME said it is installed; an ESP row written later still says in progress.
            if (ime != null && ime.State == State.Succeeded && esp != null && esp.TimeUtc > ime.TimeUtc && (esp.State == State.Installing || esp.State == State.Pending))
                return EspLag("Installed at " + Clock(ime.TimeUtc) + " (Intune Management Extension). The Enrollment Status Page still showed it as " + (esp.State == State.Installing ? "in progress" : "not installed") + " at " + Clock(esp.TimeUtc) + "; it catches up at its next check.");

            if (!Open(i.State)) return null;
            if (ime == null || (ime.State != State.Installing && ime.State != State.Pending && ime.State != State.Downloading)) return null;

            // W2: the detection rule found it after the install began, and the IME has not finished for more than 10 minutes.
            // The IME log says "Detection: installed" (detection line) or "Detection: detected" (DetectionState change).
            DateTime? detected = Later(SourceStates.LastText(i, SourceStates.ImeLog, "Detection: installed"), SourceStates.LastText(i, SourceStates.ImeLog, "Detection: detected"));
            DateTime? started = SourceStates.LastText(i, SourceStates.ImeLog, "Install started");
            if (!started.HasValue && i.Current != null) started = i.Current.StartUtc;
            if (detected.HasValue && started.HasValue && detected.Value > started.Value && now - detected.Value >= QuietBefore)
            {
                return Waiting(s, i, now, detected.Value, false,
                    "The detection rule found it at " + Clock(detected.Value) + ", but the Intune Management Extension still reports it as " + (ime.State == State.Installing ? "installing" : "not finished") + ".",
                    "Usually the installer process is still running (for example a child process that waits), or the IME waits for a restart.",
                    "Check that the install command ends when the install is done. The IME waits up to the max run time set for the app (60 min by default).", null);
            }

            // W3: the registry says it waits for a restart.
            string regStatus = (i.Get("Status in the registry") ?? "").ToLowerInvariant();
            bool installedKey = string.Equals(i.Get(InfoKeys.InstalledProduct), "yes", StringComparison.OrdinalIgnoreCase);
            bool seen = string.Equals(i.Get("Last detection"), "Detected", StringComparison.OrdinalIgnoreCase) || installedKey;
            if (regStatus.Contains("waiting for reboot"))
            {
                if (seen)
                    return Waiting(s, i, now, ime.TimeUtc, false, "The app is installed, but the Intune Management Extension waits for a restart before it reports it.",
                        "Windows has a restart pending.", "Restart the device. The IME reports the app as installed afterwards.", null);
                Verdict r = new Verdict();
                r.Code = WaitsForRestart;
                r.State = State.Pending;
                r.Chip = "Waiting for a restart";
                r.Sub = "needs a restart";
                r.What = "The Intune Management Extension waits for a restart before it goes on with this app.";
                r.Todo = "Restart the device.";
                r.Level = WatchHead.Quiet;
                r.WaitingSinceUtc = ime.TimeUtc;
                return r;
            }

            // The product code of the app is in Programs and Features, and the IME has been quiet for more than 10 minutes.
            if (installedKey && now - ime.TimeUtc >= QuietBefore)
            {
                string ver = i.Get(InfoKeys.InstalledVersion);
                return Waiting(s, i, now, ime.TimeUtc, false,
                    (i.DisplayName ?? "The app") + (ver != null ? " " + ver : "") + " is in Programs and Features, but the Intune Management Extension still reports it as " + (ime.State == State.Installing ? "installing" : "not finished") + ".",
                    "The installer wrote its product code, so Windows has the app. The IME has said nothing new since " + Clock(ime.TimeUtc) + ".",
                    "Check that the install command ends when the install is done, and look at the IME log lines of this app (Show log lines).", "in Programs and Features");
            }
            return null;
        }

        static DateTime? Later(DateTime? a, DateTime? b)
        {
            if (!a.HasValue) return b;
            if (!b.HasValue) return a;
            return a.Value > b.Value ? a : b;
        }

        // ---- MSI line-of-business apps ----

        static long InfoNumber(Item i, string key, long missing)
        {
            long n;
            return long.TryParse(i.Get(key), NumberStyles.Integer, CultureInfo.InvariantCulture, out n) ? n : missing;
        }

        static Verdict Msi(Session s, Item i, DateTime now)
        {
            SourceState csp = SourceStates.Latest(i, SourceStates.MdmCsp);
            SourceState esp = SourceStates.Latest(i, SourceStates.Esp);
            long status = InfoNumber(i, MsiStatusKey, -1), err = InfoNumber(i, MsiLastErrorKey, 0);
            string installed = i.Get(InfoKeys.InstalledProduct);

            // M4: the MDM client says it failed (the item already is Failed).
            if (i.State == State.Failed && (status == 60 || status == 30) && csp != null && csp.State == State.Failed)
            {
                Verdict f = new Verdict();
                f.Code = VerdictCodes.FailedClear;
                f.State = State.Failed;
                f.Chip = "Failed";
                f.What = "The MDM client reported the install as failed at " + Clock(csp.TimeUtc) + (err != 0 ? ", " + ErrorText(err) : "") + ".";
                f.Todo = err != 0 ? Errors.Hint(err) : null;
                f.Level = WatchHead.Bad;
                f.Attention = true;
                return f;
            }
            if (!Open(i.State) && i.State != State.Succeeded) return null;

            // M1: the MDM client says installed (status 70); an ESP row written later still waits.
            if (csp != null && csp.State == State.Succeeded && esp != null && esp.TimeUtc > csp.TimeUtc && (esp.State == State.Installing || esp.State == State.Pending))
                return EspLag("Installed at " + Clock(csp.TimeUtc) + " (MDM status 70). The Enrollment Status Page still waited for it at " + Clock(esp.TimeUtc) + ".");
            if (!Open(i.State)) return null;

            bool retry = status == 25 || status == 55;
            DateTime since = SourceStates.First(i, SourceStates.MdmCsp) ?? i.StartUtc ?? i.FirstUtc;

            // M2: it is in the Uninstall key, and the MDM client still retries or installs.
            if ((retry || status == 50) && string.Equals(installed, "yes", StringComparison.OrdinalIgnoreCase) && csp != null && now - csp.TimeUtc >= QuietBefore)
            {
                string label;
                MdmWatch.MsiState(status, out label);
                string ver = i.Get(InfoKeys.InstalledVersion);
                return Waiting(s, i, now, since, false,
                    (i.DisplayName ?? "The app") + (ver != null ? " " + ver : "") + " is installed (it is in Programs and Features), but the MDM client still reports status " + status.ToString(CultureInfo.InvariantCulture) + ", " + label + (err != 0 ? ", last error " + Errors.Short(err) : "") + ".",
                    "Windows has the app, but the MDM client has not finished.",
                    "Check the MSI log in %windir%\\Temp; a restart often lets the MDM client finish.", "status " + status.ToString(CultureInfo.InvariantCulture));
            }

            // M3: it retries with an error, and the product is not in the Uninstall key.
            if (retry && err != 0 && string.Equals(installed, "no", StringComparison.OrdinalIgnoreCase))
            {
                Verdict v = new Verdict();
                v.Code = VerdictCodes.CspRetrying;
                v.State = State.Pending;
                v.Chip = "Waiting · retrying";
                v.Sub = "status " + status.ToString(CultureInfo.InvariantCulture);
                v.What = "Not installed. The MDM client retries; " + ErrorText(err) + ".";
                v.Todo = Errors.Hint(err) ?? "Check the MSI log in %windir%\\Temp.";
                v.Level = WatchHead.Warn;
                v.WaitingSinceUtc = since;
                v.Attention = now - since >= RetryAttentionAfter;
                return v;
            }
            return null;
        }

        // "last error 0x80070643 (fatal error during installation)"
        static string ErrorText(long err)
        {
            string m = Errors.Meaning(err);
            if (m != null)
            {
                m = m.TrimEnd('.');
                if (m.Length > 1 && char.IsUpper(m[0]) && char.IsLower(m[1])) m = char.ToLowerInvariant(m[0]) + m.Substring(1);
            }
            return "last error " + Errors.Short(err) + (m != null ? " (" + m + ")" : "");
        }
    }
}
