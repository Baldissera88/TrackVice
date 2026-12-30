namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;

    // What setting up a customer needs from other people, said before the first sign-in: the short lines on the Where
    // page, and one request to send to the customer that holds all of it.
    public static class SetupAsk
    {
        public const string ButtonLabel = "Copy request to the customer";
        public const string Copied = "The request is copied. Send it to the customer by mail or chat.";
        // The same for your own organization.
        public const string OwnButtonLabel = "Copy request", OwnCopied = "The request is copied. Send it to whoever gives the roles in your organization.";

        public static string Label(bool ownOrg)
        {
            return ownOrg ? OwnButtonLabel : ButtonLabel;
        }

        const string Approval = "Approval of the sign-in app, once, by an administrator of the tenant.";
        const string AddScripts = "The role Intune Administrator, or an Intune role that can add and assign platform scripts.";
        public const string AzureLine = "The Azure role Contributor on the subscription, or on a resource group that already exists.";

        // The lines under the chosen choice on the Where page.
        public static List<string> Lines(string destination)
        {
            List<string> l = new List<string>();
            if (destination == SetupDestinations.Share)
            {
                l.Add("A folder on a file server that the devices can write to.");
                l.Add("Only with Intune: approval of the sign-in app, once, by an administrator of the tenant.");
                l.Add("Only with Intune: the role Intune Administrator, or a role that can add and assign platform scripts.");
                return l;
            }
            l.Add(Approval);
            if (destination == SetupDestinations.Intune) l.Add("An Intune role that can read devices, such as Read Only Operator.");
            else if (destination == SetupDestinations.Status)
            {
                l.Add("The role Intune Administrator, or an Intune role that can add and assign remediations.");
                l.Add("Intune Remediations: Windows Enterprise E3 or E5, Microsoft 365 F3, E3 or E5, Education A3 or A5, or VDA.");
            }
            else
            {
                l.Add(AddScripts);
                l.Add(AzureLine);
            }
            return l;
        }

        static bool Ready(List<PreflightLine> known, string id)
        {
            if (known != null) foreach (PreflightLine p in known) if (p.Id == id && p.State == PreflightState.Ok) return true;
            return false;
        }

        // The message to the customer. known are the lines of "what your account can do" that were checked, or null before
        // any sign-in: what is Ready there is left out. Empty when nothing is left to ask for. account and tenant may be
        // empty.
        public static string Request(string destination, string account, string tenant, List<PreflightLine> known)
        {
            bool share = destination == SetupDestinations.Share;
            bool read = destination == SetupDestinations.Intune;
            bool status = destination == SetupDestinations.Status;
            bool azure = !share && !read && !status;
            string only = share ? ", only if Intune installs the agent" : "";
            List<PreflightLine> l = new List<PreflightLine>();
            if (share) l.Add(Item("share", "a folder on a file server that the devices can write to", "An administrator of that server", "can make it."));
            if (!Ready(known, "consent"))
            {
                PreflightLine c = Item("consent", "approval of the app \"" + SetupErrors.AppName(GraphClient.DefaultClientId) + "\" in the tenant, once, unless it is approved already" + only, SetupNeeds.ConsentWho, "gives it.");
                c.Scopes = read ? GraphClient.Scope : IntuneSetup.Scopes;
                l.Add(c);
            }
            if (!Ready(known, "role"))
            {
                string role = read ? "an Intune role that can read devices, such as Read Only Operator"
                    : "the role Intune Administrator, or an Intune role that can add and assign " + (status ? "remediations" : "platform scripts") + only;
                l.Add(Item("role", role, SetupNeeds.IntuneRoleWho, ""));
            }
            if (status) l.Add(Item("licence", "licences that include Intune Remediations: Windows Enterprise E3 or E5, Microsoft 365 F3, E3 or E5, Education A3 or A5, or VDA", "", ""));
            if ((azure || status) && !Ready(known, "group"))
                l.Add(Item("group", "for the device group that TrackVice can make: Microsoft Entra ID P1 in the tenant and the right to make groups; without them, a group that exists", "", ""));
            if (azure && !Ready(known, "storage"))
                l.Add(Item("storage", "the Azure role Contributor on the subscription that will hold the storage account, or on a resource group that already exists", SetupNeeds.AzureWho, "gives it."));
            if (azure && known != null)
                foreach (PreflightLine p in known) if (p.Id == "provider" && p.State == PreflightState.Missing) l.Add(p);
            return SetupPreflight.Request(account, l, tenant);
        }

        static PreflightLine Item(string id, string ask, string who, string verb)
        {
            PreflightLine p = new PreflightLine();
            p.Id = id;
            p.State = PreflightState.Missing;
            p.Ask = ask;
            p.Who = verb.Length > 0 ? who + " " + verb : who;
            return p;
        }
    }

    // "What this makes" on the Customer step, in plain words. The customer code is named, because the person meets that
    // name again (Customer code, Check my setup), after what it is for.
    public static class SetupMakes
    {
        const string Code = " That is the customer code: it is kept on this PC, encrypted, and goes into the script or the task sequence step for the devices.";

        // account: the storage account, or empty when it is not known yet.
        public static string InCustomerAzure(string account)
        {
            return "The customer in your list, with what its devices need to send their progress to " + (string.IsNullOrEmpty(account) ? "its storage account" : account)
                + " in the customer's Azure and to get TrackVice from there." + Code;
        }

        public static string InHosted(string account)
        {
            return "A private space for this customer in " + (string.IsNullOrEmpty(account) ? "Hosted storage" : account) + ", with what its devices need to send their progress there." + Code;
        }
    }

    // The last page while no device has sent anything: how long it has waited, what is normal, and the quick test.
    public static class SetupWaiting
    {
        public const string CopyLabel = "Copy test command";
        public const string Turns = "This turns green when a device of {0} has sent its progress. You can close this window: the device list shows it too.";
        public const string WhereToRun = "Quick test: run it in PowerShell as administrator on a test PC or VM, in the folder with TrackVice.exe. It holds the customer code.";

        public static string Title(TimeSpan waited)
        {
            int minutes = waited.Ticks > 0 ? (int)Math.Min(waited.TotalMinutes, 100000) : 0;
            string t = "Waiting for the first device\u2026";
            if (minutes < 1) return t;
            if (minutes < 120) return t + " " + minutes.ToString(CultureInfo.InvariantCulture) + " min so far";
            if (minutes < 48 * 60) return t + " " + (minutes / 60).ToString(CultureInfo.InvariantCulture) + " hours so far";
            return t + " " + (minutes / (24 * 60)).ToString(CultureInfo.InvariantCulture) + " days so far";
        }

        // What is normal, by how the devices get the agent.
        public static string Normal(SetupWizardState s)
        {
            bool ts = s.Way == SetupWays.TaskSequence || s.Target == SetupWizard.TargetTaskSequence;
            if (ts) return "A device shows when the task sequence has run the TrackVice step on it.";
            const string intune = "A device usually shows a few minutes after Intune hands out the script during its Autopilot setup; it can take longer. The script leaves a PC enrolled more than 24 hours ago alone.";
            if (s.Way == SetupWays.Both) return intune + " With a task sequence, a device shows when the sequence has run the step.";
            return intune;
        }

        // The command that installs the agent on a test PC with the customer code, or null when there is none for it.
        public static string Command(string code)
        {
            return AgentCommand.Line(".\\TrackVice.exe /agent-install", code);
        }
    }
}
