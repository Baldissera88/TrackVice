namespace TrackVice
{
    using System;

    // The texts of the Vice tools menu at the top of the window.
    public static class ToolsMenu
    {
        // The heading over a tool's entries: its name, and its version or that it is not on this PC.
        public static string Heading(string name, string version, bool found)
        {
            if (!found) return name + "  \u00b7  not on this PC yet";
            return string.IsNullOrEmpty(version) ? name : name + " " + version;
        }

        public static string PolicyEntry(bool found)
        {
            return found ? "Policies on this PC" : "Get PolicyVice and open it\u2026";
        }
    }

    // Which of the Vice tools help with a finding, and where each one should open.
    public static class FindingTools
    {
        // What LogVice opens for a finding: an event channel as evt:<name>, or a log file with its line. Null when the
        // finding has nothing to open.
        public static string LogTarget(Finding f, out int line)
        {
            line = 0;
            if (f == null) return null;
            if (f.Kind == FindingKinds.MdmErrors) return LogViceLink.MdmAdmin;
            Evidence ev = f.Evidence;
            if (ev == null || string.IsNullOrEmpty(ev.Path)) return null;
            if (ev.IsLogFile)
            {
                line = ev.Line;
                return ev.Path;
            }
            if (ev.Kind == EvidenceKinds.EventRecord) return ev.Path.StartsWith("evt:", StringComparison.Ordinal) ? ev.Path : "evt:" + ev.Path;
            return null;
        }

        // The text of the LogVice button for a finding, or null when there is nothing to open.
        public static string LogLabel(Finding f)
        {
            int line;
            string t = LogTarget(f, out line);
            if (t == null) return null;
            if (f.Kind == FindingKinds.MdmErrors) return "MDM events in LogVice";
            return t.StartsWith("evt:", StringComparison.Ordinal) ? "Event log in LogVice" : "Open in LogVice";
        }

        public const string CollectLabel = "Collect diagnostics\u2026";

        // The button for a finding on the device TrackVice shows. An event log of this PC opens as it is. A device with
        // the agent uploads log files and not event logs, so there the button collects diagnostics, which bring the MDM
        // event log. A saved session or a device read from Intune has no event log to open: no button.
        public static string LogLabel(Finding f, bool thisPc, bool agent)
        {
            int line;
            string t = LogTarget(f, out line);
            if (t == null) return null;
            if (!t.StartsWith("evt:", StringComparison.Ordinal) || thisPc) return LogLabel(f);
            return agent ? CollectLabel : null;
        }

        public const string MdmEventsLabel = "MDM events in LogVice", PoliciesLabel = "Policies in PolicyVice";

        // The same, for a device with the agent that sent its MDM pack. events: the newest pack with the MDM event log, or
        // null. With one, an MDM errors finding opens that event log; without one it still collects diagnostics.
        public static string LogLabel(Finding f, bool thisPc, bool agent, MdmPackEntry events)
        {
            if (OpensPack(f, thisPc, agent, events)) return MdmEventsLabel;
            return LogLabel(f, thisPc, agent);
        }

        // True when the button opens what the device sent, and not this PC's own event log or PolicyVice.
        public static bool OpensPack(Finding f, bool thisPc, bool agent, MdmPackEntry pack)
        {
            return f != null && f.Kind == FindingKinds.MdmErrors && !thisPc && agent && pack != null;
        }

        // True when PolicyVice helps: the finding is about a policy that MDM could not apply.
        public static bool Policy(Finding f)
        {
            return f != null && f.Kind == FindingKinds.MdmErrors;
        }

        // The text of the PolicyVice button. PolicyVice reads the PC it runs on, so the button says so when TrackVice
        // shows another device.
        public static string PolicyLabel(bool thisPc)
        {
            return thisPc ? "Policies in PolicyVice" : "PolicyVice on this PC";
        }

        // The PolicyVice button for a device with the agent. snapshot: the newest pack with a PolicyVice snapshot, or null.
        public static string PolicyLabel(bool thisPc, MdmPackEntry snapshot)
        {
            return thisPc || snapshot != null ? PoliciesLabel : PolicyLabel(false);
        }

        // What to check, on this PC, on a device with the agent, or on a device TrackVice read some other way. events and
        // snapshot: the newest packs the agent sent with each, or null. off: the agent says the MDM pack is turned off.
        public static string Hint(Finding f, bool thisPc, bool agent, MdmPackEntry events, MdmPackEntry snapshot, bool off, string agentVersion)
        {
            if (f == null || f.Kind != FindingKinds.MdmErrors || thisPc) return Hint(f, thisPc);
            if (!agent) return "The MDM event log and the policies are on the device itself. PolicyVice reads the PC it runs on: start it there to see every setting the device got and the ones with an error.";
            const string cab = "Collect diagnostics brings the MDM event log in MDMDiagnostics.cab.";
            if (events != null || snapshot != null)
            {
                if (events != null && snapshot != null && events.Utc == snapshot.Utc)
                    return MdmEventsLabel + " and " + PoliciesLabel + " open what the device sent at " + Txt.LocalTime(events.Utc) + ": its MDM event log, at the first error, and a snapshot of every setting it got, with the ones in conflict or with an error.";
                string t = "";
                if (events != null) t += MdmEventsLabel + " opens the MDM event log the device sent at " + Txt.LocalTime(events.Utc) + ", at the first error. ";
                if (snapshot != null) t += PoliciesLabel + " opens the snapshot of its policies from " + Txt.LocalTime(snapshot.Utc) + ": every setting it got, where it came from, and the ones in conflict or with an error.";
                else
                {
                    string why = events.Note.StartsWith("No PolicyVice snapshot: ", StringComparison.Ordinal) ? events.Note.Substring(24).TrimEnd('.') : "";
                    t += "The device sent no PolicyVice snapshot" + (why.Length > 0 ? " (" + why + ")" : "") + ". PolicyVice on this PC shows this PC, not the device.";
                }
                if (events == null) t += " " + cab;
                return t.Trim();
            }
            if (off) return "The MDM pack is turned off for this device, on the device or in Update the agents, so it sends no MDM event log or PolicyVice snapshot by itself. " + cab;
            if (SemVer.IsValid(agentVersion) && SemVer.Compare(agentVersion, MdmPack.FirstVersion) < 0)
                return "This agent is " + agentVersion + ". Agents from " + MdmPack.FirstVersion + " send the MDM event log, and a PolicyVice snapshot where there is one, by themselves when MDM errors appear; Update the agents brings them there. " + cab;
            return "The agent sends the MDM event log by itself when MDM errors appear, about a minute after it sees them, with a PolicyVice snapshot when PolicyVice is installed on the device or its download is turned on in Update the agents. When they have come, these buttons open them. Collect diagnostics asks for them now, with the rest of the diagnostics.";
        }

        // What to check, for a finding where the tools help. thisPc: TrackVice follows the PC it runs on.
        public static string Hint(Finding f, bool thisPc)
        {
            if (f == null || f.Kind != FindingKinds.MdmErrors) return f == null ? null : f.Hint;
            return thisPc
                ? "MDM events in LogVice shows each error with its time. Policies in PolicyVice shows every setting this PC got, where it came from, and the ones in conflict or with an error."
                : "Collect diagnostics brings the MDM event log of the device, with each error and its time. PolicyVice reads the PC it runs on: start it on the device itself to see every setting it got and the ones with an error.";
        }
    }
}
