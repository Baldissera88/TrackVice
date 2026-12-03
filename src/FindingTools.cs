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
