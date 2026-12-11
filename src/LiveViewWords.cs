namespace TrackVice
{
    using System;

    // The plain words of the Simple view: what a phase is called for the person at the PC, and what they can do.
    public static class LiveViewWords
    {
        public static string Phase(string key)
        {
            switch (key ?? "")
            {
                case Phases.WinPE: return "Preparing Windows";
                case Phases.TaskSequence: return "Installing Windows";
                case Phases.FullOs: return "Setting up Windows";
                case Phases.DevicePreparation: return "Getting ready";
                case Phases.DeviceSetup: return "Setting up your PC";
                case Phases.AccountSetup: return "Your account";
                case Phases.Content: return "Downloading";
                case Phases.SccmApps: return "Your apps";
                case Phases.SccmPackages: return "Software";
                case Phases.SccmUpdates: return "Windows updates";
                case Phases.IntuneApps: return "Your apps";
                case Phases.Scripts: return "Settings";
                case Phases.Policies: return "Settings";
                case Phases.Restarts: return "Restarts";
                default:
                    if (key != null && key.StartsWith("ts:", StringComparison.Ordinal)) return "Installing Windows";
                    return null;
            }
        }

        // What the person at the PC can do about a finding, in plain words, with the reference to give the service desk.
        public static string Todo(Finding f, string reference)
        {
            if (f == null || f.Severity < 1) return null;
            string give = string.IsNullOrEmpty(reference) ? "" : " and give them the reference " + reference;
            string kind = f.Kind ?? "";
            if (kind == FindingKinds.Stuck)
                return "Leave the PC on and connected. If nothing changes in 30 minutes, contact your IT service desk" + give + ".";
            if (f.Severity >= 2)
                return "Leave the PC on and contact your IT service desk" + give + ".";
            return "Nothing to do now. If the PC is not ready in an hour, contact your IT service desk" + give + ".";
        }

        // What to do when the deployment stopped.
        public static string Failed(string reference)
        {
            return "Leave the PC as it is and contact your IT service desk" + (string.IsNullOrEmpty(reference) ? "" : ". Give them the reference " + reference) + ".";
        }
    }
}
