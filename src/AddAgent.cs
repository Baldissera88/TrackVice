namespace TrackVice
{
    using System;

    // Add the agent: Set up a customer for a customer that is in the list and has no storage yet. Its devices are read
    // from Intune so far; the run gives it storage in its own Azure and the agent, under the name it has.
    public static class AddAgent
    {
        // Beside SetupWays.Intune and SetupWays.TaskSequence: what the Customers window asks the main window to open.
        public const string Way = "agent";

        // True when the card of the customer offers it: nothing uploads for it yet.
        public static bool Offered(Customer c)
        {
            return c != null && !Customer.Blank(c.Name) && Customer.Blank(c.AgentLocation) && c.UnreadLink == null;
        }

        // Set up a customer remembers one setup that is not finished. Add the agent for c starts a new one in its place
        // when the one kept is another customer's: this is the question to ask first, or null when nothing is replaced
        // (none is kept, it is finished, or it is this customer's and goes on).
        public static string Replaces(Customer c, SetupWizardState kept)
        {
            if (c == null || kept == null || !kept.HasStarted || kept.AddOnly || SetupWizard.Finished(kept)) return null;
            string other = (kept.Customer ?? "").Trim();
            if (string.Equals(other, (c.Name ?? "").Trim(), StringComparison.OrdinalIgnoreCase)) return null;
            string name = Txt.Clean(c.Name, 100, false);
            string who = other.Length > 0 ? "The setup of " + Txt.Clean(other, 100, false) : "A setup that was started";
            string rest;
            if (kept.CustomerDone && other.Length > 0)
                rest = Txt.Clean(other, 100, false) + " is saved and stays in your list with everything that was made for it. Only the place where its setup stopped is forgotten: Set up a customer no longer opens on its next step.";
            else
                rest = "Its customer is not saved in your list yet. What it made so far stays where it is, but the place where it stopped is forgotten: to finish it, Set up a customer starts from the first page again.";
            return who + " is not finished, and TrackVice remembers one unfinished setup. " + rest + "\n\nStart Add the agent for " + name + " in its place?";
        }

        // The state the window opens with. kept: the setup this PC kept, or null. A setup for this customer that was
        // started and not finished goes on where it stopped; any other is replaced by a new one for this customer, with
        // customer storage chosen, its name filled in and its tenant known. fresh says which of the two it is.
        public static SetupWizardState For(Customer c, SetupWizardState kept, DateTime nowUtc, out bool fresh)
        {
            if (!Offered(c)) throw new SetupException(c == null ? "Choose a customer first." : c.Name + " has storage already. Use Add Intune or Add a task sequence in Manage customers.");
            fresh = false;
            if (kept != null && kept.HasStarted && !kept.AddOnly && !SetupWizard.Finished(kept)
                && string.Equals(kept.Customer.Trim(), c.Name.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                ISetupDestination d = SetupDestinations.Find(kept.Destination);
                if (d != null && d.HasAgent) return kept;
            }
            fresh = true;
            SetupWizardState s = new SetupWizardState();
            s.Destination = SetupDestinations.Azure;
            s.Place = SetupWizard.PlaceCustomer;
            s.Customer = c.Name.Trim();
            s.Tenant = (c.Tenant ?? "").Trim();
            s.Target = SetupWizard.TargetAutopilot;
            s.Way = SetupWays.Default(SetupDestinations.Azure);
            s.StartedUtc = nowUtc;
            return s;
        }
    }
}
