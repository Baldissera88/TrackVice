namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Text.RegularExpressions;

    // Findings for a device that did not get into Autopilot or Intune: the profile that did not come, no valid MDM, an
    // enrollment that was refused, TPM attestation, and a hybrid join that never registers. Built from the events Windows
    // wrote on the device itself. An enrollment that fails brings no agent, so these are seen with Follow this PC or in a
    // folder of logs, not from uploads.
    public static class FindingsEnroll
    {
        // How long a hybrid joined device may try to register before it is worth a look. Windows tries again by itself, and
        // the computer account must first reach Entra ID with the next sync, which runs every 30 minutes by default.
        public static readonly TimeSpan RegisterAfter = TimeSpan.FromMinutes(30);

        // Codes of the MDM enrollment client (0x8018....), of device registration (0x801C....) and of TPM attestation in
        // Autopilot (0x81039...).
        static readonly Regex RxCode = new Regex(@"\b0x(?<c>8018[0-9A-F]{4}|801C[0-9A-F]{4}|81039[0-9A-F]{3})\b", RegexOptions.IgnoreCase | RegexOptions.Compiled, CmLog.MatchTimeout);

        const string Profile = "profile", Mdm = "mdm", NotRegistered = "notregistered", NoProfile = "noprofile";

        // The profile events as AutopilotEvents words them, and the two names Windows itself uses in its messages.
        static string TopicOf(TEvent e)
        {
            if (e.Source != "Autopilot" || e.Text == null) return null;
            string t = e.Text;
            if (Has(t, "ZtdDeviceIsNotRegistered")) return NotRegistered;
            if (Has(t, "ZtdDeviceHasNoAssignedProfile")) return NoProfile;
            if (t.StartsWith("Autopilot found no valid MDM", StringComparison.Ordinal)) return Mdm;
            if (t.StartsWith("The Autopilot profile could not be downloaded", StringComparison.Ordinal)
                || t.StartsWith("The Autopilot profile download failed", StringComparison.Ordinal)
                || t.StartsWith("Autopilot could not mark the profile as available", StringComparison.Ordinal)
                || t.StartsWith("Autopilot could not read its settings", StringComparison.Ordinal)) return Profile;
            return null;
        }

        static bool Has(string t, string part)
        {
            return t.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        static bool GotProfile(TEvent e)
        {
            return e.Source == "Autopilot" && e.Text != null && (e.Text.StartsWith("Autopilot profile download complete", StringComparison.Ordinal)
                || e.Text.StartsWith("Autopilot profile downloaded", StringComparison.Ordinal) || e.Text.StartsWith("The Autopilot profile is already on this device", StringComparison.Ordinal));
        }

        // The device got into Intune after this time: something that only comes with an enrollment was seen.
        static bool EnrolledAfter(Session s, DateTime t)
        {
            foreach (Item i in s.Items)
            {
                if (i.Expected) continue;
                if ((i.Key == AutopilotEvents.MdmKey || i.Key == AutopilotEvents.EnrollKey) && i.State == State.Succeeded && i.StateUtc >= t) return true;
                bool intune = i.PhaseKey == Phases.DeviceSetup || i.PhaseKey == Phases.AccountSetup || i.PhaseKey == Phases.IntuneApps || i.PhaseKey == Phases.Scripts;
                if (intune && i.LastUtc > t) return true;
            }
            return false;
        }

        // The device is in Intune: something that only comes with an enrollment was seen, at any time. What Windows logs
        // about enrolling after that (the scheduled enrollment of a device that is enrolled already, a profile that is
        // asked for again) is not a device that did not get in.
        public static bool Enrolled(Session s)
        {
            return EnrolledAfter(s, DateTime.MinValue);
        }

        // A device a task sequence installs is not set up by Autopilot, and Windows still asks for a profile on it.
        static bool TaskSequence(Session s)
        {
            foreach (Item i in s.Items)
                if (!i.Expected && (i.PhaseKey ?? "").StartsWith("ts:", StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        static Finding New(string title, string message, string hint, TEvent e)
        {
            Finding f = new Finding();
            f.Kind = FindingKinds.Enrollment;
            f.Severity = 2;
            f.Title = title;
            f.Message = message;
            f.Hint = hint;
            f.TimeUtc = e.TimeUtc;
            f.Evidence = e.Evidence;
            return f;
        }

        public static void Apply(Session s, List<Finding> list, DateTime nowUtc)
        {
            Profiles(s, list);
            Refused(s, list);
            Tpm(s, list);
            Registration(s, list, nowUtc);
        }

        static void Profiles(Session s, List<Finding> list)
        {
            if (Enrolled(s) || TaskSequence(s)) return;
            Dictionary<string, TEvent> last = new Dictionary<string, TEvent>();
            DateTime got = DateTime.MinValue;
            foreach (TEvent e in s.Events)
            {
                if (GotProfile(e) && e.TimeUtc > got) got = e.TimeUtc;
                string t = TopicOf(e);
                if (t != null) last[t] = e;
            }
            // The most exact reason stands alone: a device that is not registered also logs that nothing was downloaded.
            foreach (string t in new string[] { NotRegistered, NoProfile, Mdm, Profile })
            {
                TEvent e;
                if (!last.TryGetValue(t, out e) || got > e.TimeUtc || EnrolledAfter(s, e.TimeUtc)) continue;
                string said = "Windows logged: " + Txt.Short(e.Text.Trim(), 260);
                if (!said.EndsWith(".", StringComparison.Ordinal)) said += ".";
                if (t == NotRegistered)
                    list.Add(New("The device is not registered in Autopilot", said, "Check in Intune, under Devices > Enrollment > Windows Autopilot devices, that this serial number is there. If it is not, import its hardware hash. If its mainboard was changed, remove the old entry and import the new hash. Then restart the setup.", e));
                else if (t == NoProfile)
                    list.Add(New("No Autopilot profile is assigned to the device", said, "Check in Intune, under Devices > Enrollment > Windows Autopilot devices, that the profile status of this serial number is Assigned, and that the device is in the group the profile is assigned to. Wait until it says Assigned, and restart the setup.", e));
                else if (t == Mdm)
                    list.Add(New("Autopilot found no valid MDM for the tenant", said, "Check in Entra ID, under Mobility (MDM and WIP), that Microsoft Intune is there and its MDM user scope is Some with this user in the group, or All, and that the user has a license with Intune and Entra ID P1.", e));
                else
                    list.Add(New("The Autopilot profile was not downloaded", said + " No later download was seen.", "Check in Intune, under Devices > Enrollment > Windows Autopilot devices, that this serial number is registered and its profile status is Assigned. Then check that the network lets the device reach the Autopilot service (ztd.dds.microsoft.com and cs.dds.microsoft.com), without a sign-in page or a proxy that asks for a password, and restart the setup.", e));
                return;
            }
        }

        // An enrollment code in the MDM or Autopilot events that no finding names yet.
        static void Refused(Session s, List<Finding> list)
        {
            if (Enrolled(s)) return;
            HashSet<long> named = new HashSet<long>();
            foreach (Item i in s.Items)
                if (i.State == State.Failed && i.ExitCode.HasValue) named.Add(unchecked((uint)i.ExitCode.Value));
            Dictionary<long, TEvent> found = new Dictionary<long, TEvent>();
            List<long> order = new List<long>();
            foreach (TEvent e in s.Events)
            {
                if (e.Severity < 1 || e.Text == null || (e.Source != "MDM" && e.Source != "Autopilot")) continue;
                Match m;
                try { m = RxCode.Match(e.Text); }
                catch (RegexMatchTimeoutException) { continue; }
                if (!m.Success) continue;
                long code = Convert.ToInt64(m.Groups["c"].Value, 16);
                if (!found.ContainsKey(code)) order.Add(code);
                found[code] = e;
            }
            foreach (long code in order)
            {
                TEvent e = found[code];
                if (named.Contains(code) || EnrolledAfter(s, e.TimeUtc)) continue;
                string meaning = Errors.Meaning(code), text = "0x" + code.ToString("X8", System.Globalization.CultureInfo.InvariantCulture);
                bool tpm = code >= 0x81039000 && code <= 0x81039FFF;
                list.Add(New((tpm ? "TPM attestation failed with " : "Enrollment failed with ") + text,
                    (meaning != null ? meaning + " " : "") + "The event: " + Txt.Short(e.Text.Trim(), 260),
                    Errors.Hint(code) ?? (tpm ? TpmHint : EnrollHint), e));
            }
        }

        const string TpmHint = "Check in the firmware setup that the device has a TPM 2.0 and that it is on, install the newest BIOS and TPM firmware of the maker, and check that the network lets the device reach the certificate service of the TPM maker. Self-deploying mode and pre-provisioning need TPM attestation; user-driven mode does not, and is a way on for a device that cannot do it.";
        // For a code TrackVice has no advice for: what most often refuses an enrollment, said as that.
        const string EnrollHint = "TrackVice has no advice for this code. What most often refuses an enrollment: the user has no Intune license, the enrollment restrictions in Intune do not allow this device or this user, or the user may not join devices to Entra ID or is at the device limit. Check these first.";

        // A failed step of Device preparation whose code has no advice of its own.
        static void Tpm(Session s, List<Finding> list)
        {
            foreach (Finding f in list)
            {
                if (f.Kind != FindingKinds.Failed || !string.IsNullOrEmpty(f.Hint)) continue;
                if (f.ItemKey == AutopilotEvents.TpmKey) f.Hint = TpmHint;
                else if (f.ItemKey == AutopilotEvents.EnrollKey || f.ItemKey == AutopilotEvents.MdmKey) f.Hint = EnrollHint;
            }
        }

        // Events 304 and 305 of User Device Registration: Windows tries again on its own, so it is a finding only after a while.
        static void Registration(Session s, List<Finding> list, DateTime nowUtc)
        {
            Item i = s.Find(AutopilotEvents.JoinKey);
            if (i == null || i.State != State.Pending) return;
            TEvent first = null, last = null;
            foreach (TEvent e in i.Events)
            {
                if (e.State != State.Pending) continue;
                if (first == null) first = e;
                last = e;
            }
            if (first == null || nowUtc - first.TimeUtc < RegisterAfter) return;
            // 0x801C001D: the domain has no service connection point for Entra ID, so hybrid join is not set up there at
            // all. Every domain joined Windows logs it, and it is nothing to repair on this device.
            if (last.Text != null && last.Text.IndexOf("801C001D", StringComparison.OrdinalIgnoreCase) >= 0) return;
            Finding f = New("Hybrid join: the device has not registered in Entra ID for " + Txt.DurationShort(nowUtc - first.TimeUtc),
                last.Text + " First seen " + Txt.Local(first.TimeUtc) + ". No successful registration was seen after it.",
                "Check that the computer account is in an organizational unit that Microsoft Entra Connect syncs, and that a sync has run since the device joined the domain. The device must reach a domain controller and the Entra ID sign-in addresses. Run dsregcmd /status on the device: it shows the last error of the registration.", last);
            f.Kind = AutopilotFlow.HybridJoin;
            f.Severity = 1;
            f.ItemKey = i.Key;
            list.Add(f);
        }

        // The finding that says why a device with nothing else to show did not get further, or null.
        public static Finding Blocks(Session s)
        {
            if (s == null) return null;
            foreach (Finding f in s.Findings) if (f.Kind == FindingKinds.Enrollment && f.Severity >= 2) return f;
            return null;
        }
    }
}
