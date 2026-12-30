namespace TrackVice
{
    using System;
    using System.Collections.Generic;

    // Status through Intune as a choice of Set up a customer: no agent and no storage. The Devices step adds the
    // remediation TrackVice status with StatusSetupRun, and the device list reads what it reports from Intune.
    public sealed class StatusDestination : ISetupDestination, ISetupDevicesWork
    {
        public const string Id = DeviceDestinations.IntuneStatus;

        static Destination Info
        {
            get { return DeviceDestinations.Find(DeviceDestinations.IntuneStatus); }
        }

        string ISetupDestination.Id { get { return Id; } }

        public string Title
        {
            get { Destination d = Info; return d != null ? d.Name : "Status through Intune"; }
        }

        // The licence is the one thing a customer often lacks, so it is the line on the first page.
        public string Needs
        {
            get { return "Intune Remediations: Windows Enterprise E3 or E5, Microsoft 365 F3, E3 or E5, Education A3 or A5, or VDA."; }
        }

        public string Gives
        {
            get { return "The status of each device's apps and setup steps, about once an hour. No storage, and nothing secret on the devices."; }
        }

        public bool Recommended { get { return false; } }
        public bool HasAgent { get { return false; } }

        public string[] Steps
        {
            get { return new string[] { SetupWizard.Where, SetupWizard.SignIn, SetupWizard.Customer, SetupWizard.Devices, SetupWizard.Done }; }
        }

        public static StatusSetupRun RunFor(SetupWizardState s, TenantGroup chosen)
        {
            StatusSetupRun r = new StatusSetupRun();
            r.Target = s.Target == SetupWizard.TargetGroup ? ScriptTarget.ChosenGroup : ScriptTarget.NewGroup;
            r.Chosen = chosen;
            r.GroupName = NamePlan.Kept(s.Names, NameKind.EntraGroup) ?? "";
            return r;
        }

        public string Plan(SetupWizardState s)
        {
            string where = s.Target == SetupWizard.TargetGroup ? (s.GroupName.Length > 0 ? s.GroupName : "the group you pick") : "the group " + (NamePlan.Kept(s.Names, NameKind.EntraGroup) ?? AddCustomerRun.GroupName) + " (made, or the one that is there)";
            return "The remediation " + StatusScript.Name + ", which reads the setup status on each device and reports it to Intune every hour, assigned to " + where + ".\n"
                + "A remediation of that name that is there keeps its other assignments; its script is replaced only after a question.";
        }

        public void Run(SetupWizardState s, IntuneSetup api, IWeb web, Func<string> token, TenantGroup chosen, Func<bool> replace)
        {
            StatusSetupRun r = RunFor(s, chosen);
            r.Run(api, new StatusSetup(web, token), replace);
            if (r.Group != null)
            {
                s.GroupId = r.Group.Id ?? "";
                s.GroupName = r.Group.Name ?? "";
            }
            s.ScriptId = r.ScriptId;
            s.Note(SetupWizard.Devices, "Remediation " + StatusScript.Name,
                (!r.Existed ? "Added to Intune." : r.Replaced ? "Was there; its script was replaced." : "Was there; its script was kept.")
                + (r.Group != null ? " Runs every hour on " + r.Group.Name + "." : " Not assigned: assign it in Intune, schedule Hourly."),
                SetupWizardRun.RemediationsLink, r.Existed);
            if (r.Group != null && s.Target != SetupWizard.TargetGroup)
                s.Note(SetupWizard.Devices, "Device group " + r.Group.Name, r.GroupReused ? "Was there." : "Made. Every Autopilot device is in it.", SetupWizardRun.GroupLink(r.Group.Id), r.GroupReused);
            foreach (string line in r.Done)
                if (line.IndexOf("check who can change", StringComparison.OrdinalIgnoreCase) >= 0 || line.IndexOf("could not check", StringComparison.OrdinalIgnoreCase) >= 0)
                    s.Note(SetupWizard.Devices, "Check this", line + ".", "", false);
        }

        // The part of the guide that says how to follow one device, and what to do when a status comes late.
        public const string GuideLink = "https://github.com/Baldissera88/TrackVice/blob/main/docs/WITHOUT-AZURE.md#the-test-on-one-device";

        public string Next
        {
            get { return "Devices pick the remediation up at their next restart or within 8 hours, and during Autopilot a few minutes into device setup. Then they report about once an hour."; }
        }

        public List<string> TestSteps(SetupWizardState s)
        {
            List<string> l = new List<string>();
            l.Add("Test on one device first: Intune can take longer than an hour to pass on a status. Follow one device for three hours before you rely on it.");
            l.Add("Enroll or reset one device" + (s.Target == SetupWizard.TargetGroup && s.GroupName.Length > 0 ? " that is in the group " + s.GroupName : "") + " with Autopilot.");
            l.Add("Choose " + s.Customer + " at the top, then open " + SetupPaths.AutopilotList + ". The next sign-in there may ask for one more permission, to read remediations. The device shows its apps and setup steps when Intune has the first report.");
            return l;
        }
    }
}
