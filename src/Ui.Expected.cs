namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Threading;
    using System.Windows.Forms;

    // Settings > Intune / cloud > Expected apps. Two sources, each its own switch.
    public static class ExpectedPrefs
    {
        public const string IntuneKey = "Expected.Intune", HistoryKey = "Expected.History";

        // Needs an Intune sign-in for the customer; without one this source cannot be read, whatever the switch says.
        public static bool Intune
        {
            get { return Prefs.GetBool(IntuneKey, true); }
        }

        public static bool History
        {
            get { return Prefs.GetBool(HistoryKey, true); }
        }

        public static bool Any
        {
            get { return Intune || History; }
        }
    }

    public sealed partial class MainForm
    {
        // What Intune said about the device that is open, and when. Read again every few minutes while the deployment runs.
        ExpectedSet intuneExpected;
        Engine intuneExpectedFor;
        DateTime intuneExpectedUtc;
        bool intuneExpectedBusy, intuneExpectedUserSeen;
        string intuneExpectedNote;
        public static readonly TimeSpan ExpectedEvery = TimeSpan.FromMinutes(5);

        // The set the open device is shown with: the device's own list of assigned apps first, then Intune (Graph) for a device
        // that has no list yet, then the earlier deployments as a hint.
        ExpectedSet ChooseExpected()
        {
            if (engine == null) return null;
            Session s = engine.S;
            if (engine.Mode == Modes.Demo)
            {
                DemoPlayer p = engine.Player;
                ExpectedSet fromDevice = ExpectedPrefs.Intune ? DeviceApps.Set(s) : null;
                ExpectedSet demo = ExpectedPrefs.Intune && p != null ? p.Scenario.Expected : null;
                if (fromDevice != null) DeviceApps.FillNames(fromDevice, demo);
                return ExpectedChoice.Pick(fromDevice, demo, null, true, false);
            }
            ExpectedSet device = DeviceApps.Set(s);
            ExpectedSet graphSet = null;
            if (ExpectedPrefs.Intune && intuneExpectedFor == engine && intuneExpected != null && graph != null && graph.SignedIn) graphSet = intuneExpected;
            if (device != null) DeviceApps.FillNames(device, graphSet);
            ExpectedSet history = null;
            if (ExpectedPrefs.History && (device == null || graphSet == null))
            {
                DeploymentHistory h = HistoryFor(start.Shot == null);
                if (h != null)
                {
                    string customer = watchedCustomer ?? "";
                    history = ExpectedApps.FromHistory(h.Recent(customer, s.Kind, s.GetInfo("Task sequence") ?? s.GetInfo("Autopilot profile")));
                }
            }
            return ExpectedChoice.Pick(device, graphSet, history, ExpectedPrefs.Intune, ExpectedPrefs.History);
        }

        // Merges the expected apps into the session. True when what shows of them changed.
        bool RefreshExpectedApps()
        {
            if (engine == null) return false;
            try { return engine.SetExpected(ChooseExpected()); }
            catch (Exception) { return false; }
        }

        // Asks Intune for the apps assigned to the device, at most every ExpectedEvery while the deployment runs, and once more
        // when the user phase starts.
        void ReadExpectedFromIntune()
        {
            Engine e = engine;
            GraphClient g = graph;
            if (e == null || e.Mode == Modes.Demo || intuneExpectedBusy || !ExpectedPrefs.Intune || g == null || !g.SignedIn) return;
            Session s = e.S;
            if (s.Items.Count == 0) return;
            // Once the device lists its own apps, Graph is only asked for names it still lacks: a Graph wait changes nothing.
            if (!ExpectedChoice.GraphNeeded(s, DeviceApps.Set(s))) return;
            ExpectedQuery q = ExpectedQuery.Of(s);
            if (!q.Usable) return;
            bool first = intuneExpectedFor != e;
            bool userNow = ExpectedApps.UserStarted(s);
            bool due = first || DateTime.UtcNow - intuneExpectedUtc >= ExpectedEvery && TimeLeft.StillRuns(s) || userNow && !intuneExpectedUserSeen;
            if (!due) return;
            intuneExpectedBusy = true;
            intuneExpectedUtc = DateTime.UtcNow;
            ThreadPool.QueueUserWorkItem(delegate
            {
                ExpectedSet set = null;
                string note = null;
                try { set = ExpectedIntune.Read(g, q, DateTime.UtcNow, out note); }
                catch (Exception ex) { note = ExpectedIntune.Problem(ex); }
                try
                {
                    BeginInvoke((MethodInvoker)delegate { Safe.Run(delegate { ExpectedRead(e, set, note, userNow); }); });
                }
                catch (Exception) { }
            });
        }

        void ExpectedRead(Engine e, ExpectedSet set, string note, bool userSeen)
        {
            intuneExpectedBusy = false;
            if (e != engine) return;
            intuneExpectedFor = e;
            intuneExpectedUserSeen = userSeen;
            if (set != null)
            {
                intuneExpected = set;
                intuneExpectedNote = null;
                // A device that only knows an app by its ID shows the name Intune gave it.
                Dictionary<string, string> names = set.Names();
                if (names.Count > 0) e.AddNames(names);
            }
            else if (note != null && note != intuneExpectedNote)
            {
                intuneExpectedNote = note;
                // A device that already lists its apps needs no word about Graph.
                if (!DeviceApps.Known(e.S)) Status(note + " Expected apps come from this device once it has its app list.");
            }
            OldAgentNote(e);
            RefreshExpectedApps();
            Bind();
        }

        string oldAgentNoted;

        // An agent before 3.0.5 does not keep the apps assigned to the device: said once per device, in plain words.
        void OldAgentNote(Engine e)
        {
            Session s = e.S;
            if (e.Mode != Modes.Agent || DeviceApps.Known(s) || string.IsNullOrEmpty(s.AppVersion)) return;
            Version v;
            if (!Version.TryParse(s.AppVersion, out v) || v >= new Version(3, 0, 5)) return;
            if (oldAgentNoted == s.Computer) return;
            oldAgentNoted = s.Computer;
            Status("Agent 3.0.5 reads the apps assigned to this device; this device runs agent " + s.AppVersion + ".");
        }

        // Forgets what was read for another device or customer.
        void ForgetExpected()
        {
            intuneExpected = null;
            intuneExpectedFor = null;
            intuneExpectedNote = null;
            intuneExpectedUserSeen = false;
            oldAgentNoted = null;
        }
    }
}
