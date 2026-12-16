namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;

    // 3.0.1, package B: the Win32, Store and MSI app rules W1-W4 (with the Uninstall key) and M1-M4. Made-up apps.
    public static class V301AppTests
    {
        const string AppId = "c0ffee00-1111-4222-8333-444455556666", Code = "9c8b7a65-4321-4fed-8cba-0123456789ab";
        const long Err1603 = 2147944003L;

        static DateTime At(int hour, int minute)
        {
            return new DateTime(2026, 12, 15, hour, minute, 0, DateTimeKind.Utc);
        }

        // One observation: source, state, text, time; Info as key/value pairs.
        sealed class Step
        {
            public string Source, Text;
            public State? State;
            public DateTime Time;
            public string[] Info;
        }

        static Step S(string source, State? state, string text, DateTime time, params string[] info)
        {
            Step s = new Step();
            s.Source = source;
            s.State = state;
            s.Text = text;
            s.Time = time;
            s.Info = info;
            return s;
        }

        static readonly Dictionary<Item, Session> sessions = new Dictionary<Item, Session>();

        static Item Make(string key, string kind, string name, string phase, params Step[] steps)
        {
            Session ses = new Session();
            Tracker t = new Tracker(ses);
            List<Obs> list = new List<Obs>();
            foreach (Step s in steps)
            {
                Obs o = new Obs();
                o.TimeUtc = s.Time;
                o.Source = s.Source;
                o.ItemKey = key;
                o.ItemKind = kind;
                o.ItemName = name;
                o.PhaseKey = phase;
                o.State = s.State;
                o.Text = s.Text;
                for (int k = 0; s.Info != null && k + 1 < s.Info.Length; k += 2) o.AddInfo(s.Info[k], s.Info[k + 1]);
                list.Add(o);
            }
            t.ApplyAll(list);
            Item it = ses.Find(key);
            sessions[it] = ses;
            return it;
        }

        static Item Win32(params Step[] steps)
        {
            return Make(IntuneKeys.App(AppId), Kinds.Win32App, "Contoso Reader", Phases.DeviceSetup, steps);
        }

        static Item Msi(params Step[] steps)
        {
            return Make("msi:" + Code, Kinds.MsiApp, "Contoso Viewer", Phases.DeviceSetup, steps);
        }

        static Verdict Of(Item i, DateTime now)
        {
            return AppVerdict.Of(sessions[i], i, now);
        }

        public static void Run()
        {
            Win32EspLag();
            Win32NewAttempt();
            Win32Detected();
            Win32UninstallKey();
            Win32Restart();
            StoreEspLag();
            MsiEspLag();
            MsiInstalledRetry();
            MsiRetryFail();
            MsiFailed();
            AppsNeverChange();
        }

        static void Win32EspLag()
        {
            Item i = Win32(S("IME registry", State.Succeeded, "IME registry: installed", At(21, 58)), S("ESP", State.Installing, "ESP: in progress (InstallationState 2)", At(22, 10)));
            T.Eq(State.Installing, i.State, "Win32EspLag: the later ESP row puts the item back to Installing");
            Verdict v = Of(i, At(22, 30));
            T.Check(v != null, "Win32EspLag: a verdict");
            if (v == null) return;
            T.Eq(VerdictCodes.DoneEspLag, v.Code, "Win32EspLag: code");
            T.Eq(State.Succeeded, v.State, "Win32EspLag: Succeeded, proven by the IME");
            T.Check(!v.Attention, "Win32EspLag: no attention");
            T.Check(v.What.Contains(Txt.LocalTime(At(21, 58))) && v.What.Contains(Txt.LocalTime(At(22, 10))) && v.What.Contains("Intune Management Extension"), "Win32EspLag: what: " + v.What);
            T.Check(v.Sub.Contains("ESP behind") && v.Chip == "Done", "Win32EspLag: chip and sub");
            T.Check(Of(i, At(22, 30) + TimeSpan.FromDays(3)).Code == VerdictCodes.DoneEspLag, "Win32EspLag: it never turns into attention");

            // The IME log counts as the IME as well.
            Item log = Win32(S("AppWorkload", State.Succeeded, "Enforcement state: InProgress → Success", At(21, 58)), S("ESP", State.Pending, "ESP: not installed", At(22, 10)));
            T.Check(Of(log, At(22, 30)) != null && Of(log, At(22, 30)).Code == VerdictCodes.DoneEspLag, "Win32EspLag: from the IME log");

            // Only an ESP row: nothing proves it.
            Item onlyEsp = Win32(S("ESP", State.Installing, "ESP: in progress", At(22, 10)));
            T.Check(Of(onlyEsp, At(22, 30)) == null, "Win32EspLag: the ESP alone is no proof");

            // The ESP row is older than the IME's: the item is simply done.
            Item fine = Win32(S("ESP", State.Installing, "ESP: in progress", At(21, 50)), S("IME registry", State.Succeeded, "IME registry: installed", At(21, 58)));
            T.Check(fine.State == State.Succeeded && Of(fine, At(22, 30)) == null, "Win32EspLag: nothing to say when the item is done");
        }

        static void Win32NewAttempt()
        {
            Item i = Win32(S("IME registry", State.Succeeded, "IME registry: installed", At(21, 58)), S("AppWorkload", State.Installing, "Install started", At(22, 5)), S("ESP", State.Installing, "ESP: in progress", At(22, 10)));
            T.Check(Of(i, At(22, 30)) == null, "Win32NewAttempt: an install that began after the success is a reinstall, no verdict");
        }

        static void Win32Detected()
        {
            Step start = S("AppWorkload", State.Installing, "Install started: setup.exe /quiet", At(9, 5));
            Step detect = S("AppWorkload", null, "Detection: installed", At(9, 20), "Last detection", "Detected");
            Step progress = S("AppWorkload", State.Installing, "Enforcement state: InProgress", At(9, 31));
            Item i = Win32(start, detect, progress);
            Verdict v = Of(i, At(9, 45));
            T.Check(v != null && v.Code == VerdictCodes.InstalledWaiting && v.State == State.Pending, "Win32Detected: InstalledWaiting");
            if (v == null) return;
            T.Check(v.What.Contains("found it at " + Txt.LocalTime(At(9, 20))) && v.What.Contains("still reports it as installing"), "Win32Detected: what: " + v.What);
            T.Check(v.Why.Contains("installer process is still running") && v.Todo.Contains("max run time"), "Win32Detected: why and what to do");
            T.Eq(At(9, 20), v.WaitingSinceUtc ?? DateTime.MinValue, "Win32Detected: waiting since the detection");
            T.Check(!v.Attention, "Win32Detected: no attention at first");
            T.Check(Of(i, At(9, 20).AddHours(25)).Attention, "Win32Detected: attention after 24 h");
            T.Check(Of(i, At(9, 25)) == null, "Win32Detected: not before the IME was quiet for 10 min");

            Item before = Win32(S("AppWorkload", null, "Detection: installed", At(9, 0), "Last detection", "Detected"), S("AppWorkload", State.Installing, "Install started", At(9, 5)), progress);
            T.Check(Of(before, At(9, 45)) == null, "Win32Detected: detected before the install start is no verdict");

            Item done = Win32(start, detect, S("AppWorkload", State.Failed, "Enforcement state: Error", At(9, 31)));
            T.Check(Of(done, At(9, 45)) == null, "Win32Detected: a failed install is not reported as installed");
        }

        static void Win32UninstallKey()
        {
            Item i = Win32(S("IME registry", State.Installing, "IME registry: in progress", At(9, 0), InfoKeys.InstalledProduct, "yes", InfoKeys.InstalledVersion, "4.2.1"));
            Verdict v = Of(i, At(9, 30));
            T.Check(v != null && v.Code == VerdictCodes.InstalledWaiting, "Win32UninstallKey: in Programs and Features and still installing");
            T.Check(v != null && v.What.Contains("4.2.1") && v.What.Contains("Programs and Features") && v.What.Contains("Contoso Reader"), "Win32UninstallKey: what: " + (v != null ? v.What : ""));
            T.Check(Of(i, At(9, 5)) == null, "Win32UninstallKey: not while the installer may still be writing");
            Item no = Win32(S("IME registry", State.Installing, "IME registry: in progress", At(9, 0), InfoKeys.InstalledProduct, "no"));
            T.Check(Of(no, At(9, 30)) == null, "Win32UninstallKey: not in the key, no verdict");
            Item none = Win32(S("IME registry", State.Installing, "IME registry: in progress", At(9, 0)));
            T.Check(Of(none, At(9, 30)) == null, "Win32UninstallKey: an app without the check, no verdict");
            Item failed = Win32(S("IME registry", State.Failed, "IME registry: error", At(9, 0), InfoKeys.InstalledProduct, "yes"));
            T.Check(Of(failed, At(9, 30)) == null, "Win32UninstallKey: a failed app stays failed");
        }

        static void Win32Restart()
        {
            Item seen = Win32(S("IME registry", State.Pending, "IME registry: waiting for reboot", At(9, 0), "Status in the registry", "Waiting for reboot", "Last detection", "Detected"));
            Verdict v = Of(seen, At(9, 30));
            T.Check(v != null && v.Code == VerdictCodes.InstalledWaiting && v.Todo.Contains("Restart"), "Win32Restart: installed and waits for a restart");
            Item notSeen = Win32(S("IME registry", State.Pending, "IME registry: waiting for reboot", At(9, 0), "Status in the registry", "Waiting for reboot"));
            Verdict n = Of(notSeen, At(9, 30));
            T.Check(n != null && n.Code == AppVerdict.WaitsForRestart && n.State == State.Pending && !n.Attention, "Win32Restart: not seen as installed, waits for a restart");
        }

        static void StoreEspLag()
        {
            Item i = Make(IntuneKeys.App(AppId), Kinds.StoreApp, "Contoso Notes", Phases.DeviceSetup, S("IME registry", State.Succeeded, "IME registry: installed", At(21, 58)), S("ESP", State.Installing, "ESP: in progress", At(22, 10)));
            Verdict v = Of(i, At(22, 30));
            T.Check(v != null && v.Code == VerdictCodes.DoneEspLag, "StoreEspLag: a Store app (new) is treated like a Win32 app");
        }

        static void MsiEspLag()
        {
            Item i = Msi(S("MDM", State.Succeeded, "MSI: installed", At(21, 40)), S("ESP", State.Installing, "ESP: in progress", At(21, 45)));
            Verdict v = Of(i, At(22, 0));
            T.Check(v != null && v.Code == VerdictCodes.DoneEspLag && v.State == State.Succeeded && !v.Attention, "MsiEspLag: Done, no attention");
            T.Check(v != null && v.What.Contains("MDM status 70") && v.What.Contains(Txt.LocalTime(At(21, 40))) && v.What.Contains(Txt.LocalTime(At(21, 45))), "MsiEspLag: what: " + (v != null ? v.What : ""));
            Item onlyEsp = Msi(S("ESP", State.Installing, "ESP: in progress", At(21, 45)));
            T.Check(Of(onlyEsp, At(22, 0)) == null, "MsiEspLag: the ESP alone is no proof");
        }

        static void MsiInstalledRetry()
        {
            Item i = Msi(S("MDM", State.Installing, "MSI: waiting to retry the install, error 0x80070643", At(9, 0), AppVerdict.MsiStatusKey, "55", AppVerdict.MsiLastErrorKey, Err1603.ToString(), InfoKeys.InstalledProduct, "yes", InfoKeys.InstalledVersion, "4.2.1"));
            Verdict v = Of(i, At(9, 30));
            T.Check(v != null && v.Code == VerdictCodes.InstalledWaiting && v.State == State.Pending, "MsiInstalledRetry: InstalledWaiting");
            if (v == null) return;
            T.Check(v.What.Contains("Contoso Viewer 4.2.1 is installed") && v.What.Contains("status 55") && v.What.Contains("waiting to retry the install") && v.What.Contains("0x80070643"), "MsiInstalledRetry: what: " + v.What);
            T.Check(v.Todo.Contains("MSI log") && v.Todo.Contains("%windir%\\Temp"), "MsiInstalledRetry: what to do");
            T.Check(!v.Attention && Of(i, At(9, 0).AddHours(25)).Attention, "MsiInstalledRetry: attention after 24 h");
            Item running = Msi(S("MDM", State.Installing, "MSI: installing", At(9, 0), AppVerdict.MsiStatusKey, "50", AppVerdict.MsiLastErrorKey, "0", InfoKeys.InstalledProduct, "yes"));
            T.Check(Of(running, At(9, 3)) == null && Of(running, At(9, 30)) != null, "MsiInstalledRetry: an install under way is left alone for 10 min");
            Item old = Msi(S("MDM", State.Installing, "MSI: waiting to retry the install", At(9, 0)));
            T.Check(Of(old, At(12, 0)) == null, "MsiInstalledRetry: an older agent sends no check, no verdict");
        }

        static void MsiRetryFail()
        {
            Item i = Msi(S("MDM", State.Installing, "MSI: waiting to retry the install, error 0x80070643", At(9, 0), AppVerdict.MsiStatusKey, "55", AppVerdict.MsiLastErrorKey, Err1603.ToString(), InfoKeys.InstalledProduct, "no"));
            Verdict v = Of(i, At(10, 0));
            T.Check(v != null && v.Code == VerdictCodes.CspRetrying && v.State == State.Pending, "MsiRetryFail: CspRetrying, never Succeeded");
            if (v == null) return;
            T.Check(v.What.StartsWith("Not installed.") && v.What.Contains("0x80070643") && v.What.Contains("fatal error"), "MsiRetryFail: what: " + v.What);
            T.Check(!v.Attention, "MsiRetryFail: no attention within 2 h");
            T.Check(Of(i, At(12, 0)).Attention, "MsiRetryFail: attention after 2 h");
            Item noError = Msi(S("MDM", State.Installing, "MSI: waiting to retry the install", At(9, 0), AppVerdict.MsiStatusKey, "55", AppVerdict.MsiLastErrorKey, "0", InfoKeys.InstalledProduct, "no"));
            T.Check(Of(noError, At(10, 0)) == null, "MsiRetryFail: a retry without an error is a normal wait");
        }

        static void MsiFailed()
        {
            Item i = Msi(S("MDM", State.Failed, "MSI: install failed, error 0x80070643", At(9, 0), AppVerdict.MsiStatusKey, "60", AppVerdict.MsiLastErrorKey, Err1603.ToString(), InfoKeys.InstalledProduct, "no"));
            Verdict v = Of(i, At(10, 0));
            T.Check(v != null && v.Code == VerdictCodes.FailedClear && v.State == State.Failed && v.Attention, "MsiFailed: M4 stays failed");
            T.Check(v != null && v.What.Contains("0x80070643"), "MsiFailed: names the error");
            Item dl = Msi(S("MDM", State.Failed, "MSI: download failed", At(9, 0), AppVerdict.MsiStatusKey, "30", AppVerdict.MsiLastErrorKey, "0"));
            T.Check(Of(dl, At(10, 0)) != null && Of(dl, At(10, 0)).State == State.Failed, "MsiFailed: status 30");
        }

        static void AppsNeverChange()
        {
            Item i = Win32(S("IME registry", State.Succeeded, "IME registry: installed", At(21, 58)), S("ESP", State.Installing, "ESP: in progress", At(22, 10)));
            string state = i.StateName;
            int events = i.Events.Count;
            Verdict a = Of(i, At(22, 30)), b = Of(i, At(22, 30));
            T.Check(i.StateName == state && i.Events.Count == events && i.Verdict == null, "AppsNeverChange: the rules set nothing");
            T.Check(a.Code == b.Code && a.What == b.What, "AppsNeverChange: the same data gives the same verdict");
            T.Check(AppVerdict.Of(null, null, At(22, 30)) == null, "AppsNeverChange: null item");
            Item script = Make("script:x", Kinds.Script, "Script", Phases.Scripts, S("IME registry", State.Failed, "Failed", At(9, 0)));
            T.Check(Of(script, At(10, 0)) == null, "AppsNeverChange: other kinds are not touched");
        }
    }
}
