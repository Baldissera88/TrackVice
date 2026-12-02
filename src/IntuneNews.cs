namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Text;

    // What a remote source last said about a deployment, for the window that shows it: when that was, whether it has gone
    // quiet, and the newer deployment of the same device that took its place. Set by the Intune feed on every read.
    public sealed class RemoteNews
    {
        // The last news of the deployment: Intune's own newest time of it, or when TrackVice saw it change.
        public DateTime LastUtc;
        // Not final, and nothing new for longer than IntuneNews.QuietAfter.
        public bool Quiet;
        // A newer deployment of the same device, so this one will never finish. Null when there is none.
        public RemoteDeployment Newer;

        // The clocks of the deployment stop at the last news: nothing is known after it.
        public bool Stopped
        {
            get { return Quiet || Newer != null; }
        }
    }

    // Intune updates an Autopilot deployment late, and sometimes only when it ends. A deployment that Intune has said
    // nothing new about for a while is shown as not known, with its clocks stopped at the last news, rather than as
    // installing with a clock that runs on for hours. And a device that was reset or reinstalled gets a new record while
    // the old one stays in progress for ever: the old one is replaced, as an agent session of a reinstalled device is.
    public static class IntuneNews
    {
        // Longer than Intune usually takes to pass on a step of a deployment that is moving.
        public static readonly TimeSpan QuietAfter = TimeSpan.FromMinutes(45);
        // How often a quiet deployment is checked for a newer one of the same device: that needs the whole list.
        public static readonly TimeSpan LookForNewerEvery = TimeSpan.FromMinutes(10);
        public const string Late = "Intune reports Autopilot deployments late, sometimes only when they end.";
        public const string StateWords = "Not known";

        static readonly string[] Times = { "eventDateTime", "deploymentStartDateTime", "enrollmentStartDateTime", "deploymentEndDateTime" };
        public static string[] SignatureFields
        {
            get { return (string[])Fields.Clone(); }
        }

        static readonly string[] Fields =
        {
            "deploymentState", "deviceSetupStatus", "accountSetupStatus", "enrollmentState", "deploymentEndDateTime",
            "deviceSetupDuration", "accountSetupDuration", "deploymentDuration", "deploymentTotalDuration", "eventDateTime",
            "enrollmentFailureDetails", "managedDeviceName",
        };

        // The newest of Intune's own times of the deployment and of what it reported for its apps and policies. Never
        // later than now: a time in the future is not news.
        public static DateTime Last(Dictionary<string, object> e, List<Dictionary<string, object>> details, DateTime nowUtc)
        {
            DateTime last = DateTime.MinValue;
            foreach (string k in Times)
            {
                DateTime? t = IntuneCatalog.Time(e, k);
                if (t.HasValue && t.Value > last) last = t.Value;
            }
            DateTime? start = Txt.Sane(IntuneCatalog.Time(e, "deploymentStartDateTime") ?? IntuneCatalog.Time(e, "enrollmentStartDateTime"));
            TimeSpan? dev = IntuneFeed.Dur(Http.Str(e, "deviceSetupDuration")), acc = IntuneFeed.Dur(Http.Str(e, "accountSetupDuration"));
            if (start.HasValue && dev.HasValue && start.Value + dev.Value > last) last = start.Value + dev.Value;
            if (start.HasValue && dev.HasValue && acc.HasValue && start.Value + dev.Value + acc.Value > last) last = start.Value + dev.Value + acc.Value;
            if (details != null)
                foreach (Dictionary<string, object> x in details)
                {
                    DateTime? t = IntuneCatalog.Time(x, "lastReportedDateTime");
                    if (t.HasValue && t.Value > last) last = t.Value;
                }
            if (last > nowUtc) last = nowUtc;
            return Txt.Sane(last);
        }

        // The fields that change when Intune has news of the deployment. A read that returns the same signature has none.
        public static string Signature(Dictionary<string, object> e)
        {
            StringBuilder b = new StringBuilder();
            foreach (string k in Fields) b.Append(Http.Str(e, k) ?? "").Append('|');
            return b.ToString();
        }

        public static bool IsQuiet(State deployment, DateTime lastUtc, DateTime nowUtc)
        {
            return !States.IsFinal(deployment) && lastUtc.Year > 2000 && nowUtc - lastUtc > QuietAfter;
        }

        // "No news from Intune since 15:18. Intune reports Autopilot deployments late, sometimes only when they end."
        public static string Line(DateTime lastUtc, DateTime nowUtc)
        {
            return Since(lastUtc, nowUtc) + ". " + Late;
        }

        public static string Since(DateTime lastUtc, DateTime nowUtc)
        {
            return "No news from Intune since " + OffTime.At(lastUtc, nowUtc);
        }

        // "Replaced by a newer deployment: the device started again at 20:31." for the window and the list.
        public static string ReplacedLine(RemoteDeployment newer, DateTime nowUtc)
        {
            string s = OverviewModel.ReplacedText;
            if (newer == null) return s + ".";
            DateTime t = newer.StartUtc ?? newer.LastUtc;
            return s + ": the device started again at " + OffTime.At(t, nowUtc) + (string.IsNullOrEmpty(newer.Device) ? "" : " as " + newer.Device) + ". This one will not finish.";
        }

        // The same device: the same Intune/Entra device ID when both have one. The serial number counts only when neither
        // has an ID: anyone who can enroll a VM with a chosen serial number could otherwise hide another device's
        // deployment or mark it replaced. Not the name: a reinstalled PC often gets a new one, and two PCs can share one.
        public static bool SameDevice(RemoteDeployment a, RemoteDeployment b)
        {
            return Match(a, b) != DeviceMatch.None;
        }

        public enum DeviceMatch { None, Serial, Id }

        public static DeviceMatch Match(RemoteDeployment a, RemoteDeployment b)
        {
            if (a == null || b == null) return DeviceMatch.None;
            bool ida = !string.IsNullOrEmpty(a.DeviceId), idb = !string.IsNullOrEmpty(b.DeviceId);
            if (ida && idb) return string.Equals(a.DeviceId, b.DeviceId, StringComparison.OrdinalIgnoreCase) ? DeviceMatch.Id : DeviceMatch.None;
            if (ida || idb) return DeviceMatch.None;
            return !string.IsNullOrEmpty(a.Serial) && string.Equals(a.Serial, b.Serial, StringComparison.OrdinalIgnoreCase) ? DeviceMatch.Serial : DeviceMatch.None;
        }

        static DateTime Start(RemoteDeployment d)
        {
            return d.StartUtc ?? d.LastUtc;
        }

        // The newest deployment of the same device that started after d, or null.
        public static RemoteDeployment NewerOf(RemoteDeployment d, IEnumerable<RemoteDeployment> all)
        {
            RemoteDeployment best = null;
            if (d == null || all == null) return null;
            foreach (RemoteDeployment x in all)
            {
                if (x == null || ReferenceEquals(x, d) || string.Equals(x.Key, d.Key, StringComparison.OrdinalIgnoreCase)) continue;
                if (Start(x) <= Start(d) || !SameDevice(d, x)) continue;
                if (best == null || Start(x) > Start(best)) best = x;
            }
            return best;
        }

        // The list as it is shown: a deployment that has a newer one of the same device is left out when it ended (the
        // device shows its latest try), and marked replaced when it never ended. One that Intune has said nothing about for
        // longer than QuietAfter is not known. Both are no longer counted as running.
        public static List<RemoteDeployment> Shape(List<RemoteDeployment> list, DateTime nowUtc)
        {
            List<RemoteDeployment> result = new List<RemoteDeployment>();
            foreach (RemoteDeployment d in list)
            {
                RemoteDeployment newer = NewerOf(d, list);
                bool ended = States.IsFinal(d.State) || d.EndUtc.HasValue;
                if (newer != null && ended) continue;
                if (newer != null)
                {
                    d.Replaced = true;
                    d.Stopped = true;
                    d.StateText = Txt.Clean(OverviewModel.ReplacedText + " · Intune: " + (d.StateText ?? "").ToLowerInvariant(), Session.MaxName, false);
                    d.State = State.Unknown;
                }
                else if (IsQuiet(d.State, d.LastUtc, nowUtc))
                {
                    d.StateText = Txt.Clean(StateWords + " · " + Since(d.LastUtc, nowUtc).Replace("No news", "no news") + " · Intune: " + (d.StateText ?? "").ToLowerInvariant(), Session.MaxName, false);
                    d.State = State.Unknown;
                    d.Stopped = true;
                }
                result.Add(d);
            }
            return result;
        }
    }
}
