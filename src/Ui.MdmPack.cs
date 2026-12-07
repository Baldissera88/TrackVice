namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Threading;
    using System.Windows.Forms;

    // The MDM pack of a device with the agent: its MDM event log in LogVice and its policies in PolicyVice, from the buttons
    // under a finding about MDM errors.
    public sealed partial class MainForm
    {
        // --select for a screenshot of a finding about MDM errors, with the tools under it.
        public const string MdmShotSelect = "mdm-finding";
        // The demo device whose MDM pack has arrived.
        public const string MdmShotDevice = MdmPackDemo.Computer;

        // The packs downloaded in this window, by blob and the time the agent sent them.
        readonly Dictionary<string, DeviceLogCopy> mdmCopies = new Dictionary<string, DeviceLogCopy>(StringComparer.OrdinalIgnoreCase);
        bool fetchingMdm;

        // A screenshot of the tools under a finding about MDM errors: the demo device with the agent whose MDM pack has
        // arrived, instead of the demo of this PC, which has no MDM errors. True when it was opened.
        bool ShotMdmDevice()
        {
            if (start.Shot == null || start.Select != MdmShotSelect || start.Tab != TabFindings) return false;
            IRemoteCatalog c = RemoteDialog.DemoCatalog(RemoteDialog.Agents);
            foreach (RemoteDeployment d in c.List(DateTime.UtcNow.AddDays(-30)))
            {
                if (d.Device.IndexOf(MdmShotDevice, StringComparison.OrdinalIgnoreCase) < 0) continue;
                watchedCustomer = CustomerBook.Demo().Current.Name;
                Begin(Engine.ForRemote(c.Open(d), d), true);
                return true;
            }
            return false;
        }

        // Selects the device's own finding about MDM errors. False when it has none.
        bool SelectMdmFinding()
        {
            if (engine == null || engine.Mode != Modes.Agent) return false;
            foreach (Finding f in findings.Rows)
                if (f.Kind == FindingKinds.MdmErrors)
                {
                    findings.Select(f);
                    ShowFinding(f);
                    return true;
                }
            return false;
        }

        // The PolicyVice button under a finding: the snapshot the device sent, or PolicyVice on this PC.
        void OpenFindingPolicy(Finding f)
        {
            if (engine != null && engine.Mode == Modes.Agent && FindingTools.OpensPack(f, false, true, MdmPackInfo.Newest(engine.S, true)))
            {
                OpenMdmPack(f, true);
                return;
            }
            OpenPolicyVice();
        }

        // Downloads the newest pack once, then opens its MDM event log in LogVice at the time of the finding, or its
        // snapshot in PolicyVice.
        void OpenMdmPack(Finding f, bool policies)
        {
            Telemetry.Count(policies ? "mdm_pack_policyvice" : "mdm_pack_logvice");
            Engine e = engine;
            AgentFeed feed = e == null ? null : e.Remote as AgentFeed;
            if (feed == null) return;
            string computer = e.S.Computer;
            MdmPackEntry p = MdmPackInfo.Newest(e.S, policies);
            // The name is made here from the session, never taken from what the device reports.
            string key = MdmPackInfo.KeyFor(p, feed.Blob);
            if (key == null) { Status(computer + " has not sent " + (policies ? "a PolicyVice snapshot" : "its MDM event log") + " yet."); return; }
            if (feed.Store is DemoAgentStore)
            {
                Status(policies
                    ? "The demo has no real snapshot to open. On a real device PolicyVice opens the policies " + computer + " sent at " + Txt.LocalTime(p.Utc) + "."
                    : "The demo has no real event log to open. On a real device LogVice opens the MDM event log of " + computer + " at " + Txt.LocalTime(f != null ? f.TimeUtc : p.Utc) + ", the first error.");
                return;
            }
            string cache = key + "|" + p.Utc.Ticks;
            DeviceLogCopy have;
            if (mdmCopies.TryGetValue(cache, out have) && Directory.Exists(have.Folder)) { OpenMdmCopy(have, f, policies, computer, p); return; }
            if (fetchingMdm) { Status("The MDM pack of " + computer + " is still downloading."); return; }
            fetchingMdm = true;
            Status("Downloading the MDM pack of " + computer + "…");
            ThreadPool.QueueUserWorkItem(delegate
            {
                DeviceLogCopy c = null;
                Exception err = null;
                try { c = DeviceLogs.Download(new AgentCatalog(feed.Store), key, computer, DeviceLogs.Root, DateTime.UtcNow); }
                catch (Exception ex) { err = ex; }
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        Safe.Run(delegate
                        {
                            fetchingMdm = false;
                            if (err != null) { Status("The MDM pack of " + computer + " could not be downloaded: " + LaunchGuard.Message(err)); return; }
                            if (c == null) { Status("The MDM pack of " + computer + " is not in the storage. It may have been removed there."); return; }
                            mdmCopies[cache] = c;
                            if (e != engine) return;
                            OpenMdmCopy(c, f, policies, computer, p);
                        });
                    });
                }
                catch (Exception) { }
            });
        }

        void OpenMdmCopy(DeviceLogCopy c, Finding f, bool policies, string computer, MdmPackEntry p)
        {
            if (policies)
            {
                OpenSnapshotCopy(c, computer, p.Utc);
                return;
            }
            List<string> files = new List<string>();
            foreach (string t in new string[] { MdmPack.AdminPath, MdmPack.OperationalPath })
            {
                string m = DeviceLogs.Map(c, t);
                if (m != null && m.EndsWith(".evtx", StringComparison.OrdinalIgnoreCase)) files.Add(m);
            }
            if (files.Count == 0) { Status("The MDM pack of " + computer + " has no MDM event log. Its files are in " + c.Folder + "."); return; }
            LogViceJump jump = new LogViceJump();
            if (f != null && f.TimeUtc.Year > 2000) jump.Time = f.TimeUtc.ToLocalTime();
            openingDeviceCopy = true;
            try { OpenInLogViceWith(jump, null, files.ToArray()); }
            finally { openingDeviceCopy = false; }
            string exe = LogViceLink.Find();
            if (exe == null) return;
            string text = "Opened the MDM event log " + computer + " sent at " + Txt.LocalTime(p.Utc) + " in LogVice";
            if (!jump.Time.HasValue) text += ".";
            else if (LogViceLink.CanJump(exe)) text += " at " + Txt.LocalTime(f.TimeUtc) + ", the first error.";
            else text += ". The first error is at " + Txt.LocalTime(f.TimeUtc) + ". LogVice 2.0 or later opens at that time; Settings > LogVice can download it.";
            Status(text);
        }

        // The snapshot in a downloaded pack or diagnostics bundle, in PolicyVice.
        void OpenSnapshotCopy(DeviceLogCopy c, string computer, DateTime sentUtc)
        {
            string snap = DeviceLogs.Map(c, MdmPack.SnapshotPath);
            // Only the file the index names, in the folder TrackVice unpacked it to.
            if (snap == null || !snap.EndsWith(".json", StringComparison.OrdinalIgnoreCase) || !LaunchGuard.IsUnder(snap, DeviceLogs.Root))
            {
                Status("What " + computer + " sent has no PolicyVice snapshot. Its files are in " + c.Folder + ".");
                return;
            }
            string exe = LogViceLink.Find(ToolGet.PolicyVice);
            if (exe == null) exe = GetTool(ToolGet.PolicyVice);
            if (exe == null) return;
            try
            {
                LogViceLink.OpenPolicyVice(exe, snap);
                Status("Opened the policies of " + computer + " in PolicyVice, from the snapshot it sent at " + Txt.LocalTime(sentUtc) + ".");
            }
            catch (Exception ex) { Status("PolicyVice could not be started: " + ex.Message); }
        }
    }
}
