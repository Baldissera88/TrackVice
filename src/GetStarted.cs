namespace TrackVice
{
    using System;
    using System.Collections.Generic;

    // What the Get started page looks at. Each value comes from real state on this PC, so a test can set it.
    public sealed class GetStartedState
    {
        // Hosted storage is saved on this PC; StorageExpired: its agent links have run out.
        public bool StorageSet, StorageExpired;
        // Customers whose devices upload to a storage account in their own Azure, as Set up a customer makes by default.
        public int CustomerStorages;
        // The version published to Hosted storage is known, and this TrackVice is newer than it.
        public bool PublishedKnown, PublishedOlder;
        // Customers: all in the list. CustomersWithLocation: their devices send to a storage account, a file share or a web
        // server. CustomersFromIntune: read from Intune only, or through Intune, so nothing is missing. CustomersUnread:
        // Windows cannot read the saved storage link now.
        public int Customers, CustomersWithLocation, CustomersFromIntune, CustomersUnread;
        // The list Autopilot in Intune was opened and read on this PC.
        public bool IntuneListOpened;
        // A customer code was made on this PC, or the agent was added to a task sequence.
        public bool ScriptMade, TaskSequenceAdded;
        public bool UploadSeen;
        public bool SccmSide;
        // The "Do not show again" tick, and whether the page has opened by itself before.
        public bool Hidden, AutoShown;
        // Hosted storage is offered for new setups (Features.HostedStorageForNew). With StorageSet it is always offered.
        public bool HostedForNew = Features.HostedStorageForNew;

        public bool HostedOffered
        {
            get { return StorageSet || HostedForNew; }
        }

        // Counts one customer of the list.
        public void Take(Customer c)
        {
            if (c == null) return;
            Customers++;
            switch (CustomerReady.Of(c))
            {
                case ReadyKind.Storage: CustomersWithLocation++; break;
                case ReadyKind.Intune: CustomersFromIntune++; break;
                case ReadyKind.Unread: CustomersUnread++; break;
            }
        }

        // Every customer that is set up is read from Intune: there is no agent to test and no script to add.
        public bool OnlyIntune
        {
            get { return CustomersFromIntune > 0 && CustomersWithLocation == 0; }
        }
    }

    // Storage: its devices send to storage, a share or a web server. Intune: read from Intune (also Status through
    // Intune). Sccm: only a site server is saved. Unread: the saved link cannot be read by Windows now.
    public enum ReadyKind { None, Storage, Intune, Sccm, Unread }

    // Whether a customer in the list is set up, for every way Set up a customer offers.
    public static class CustomerReady
    {
        public static ReadyKind Of(Customer c)
        {
            if (c == null || Customer.Blank(c.Name)) return ReadyKind.None;
            if (!Customer.Blank(c.AgentLocation)) return ReadyKind.Storage;
            if (c.UnreadLink != null) return ReadyKind.Unread;
            if (!Customer.Blank(c.SccmServer) && Customer.Blank(c.Tenant)) return ReadyKind.Sccm;
            return ReadyKind.Intune;
        }

        public static bool Done(Customer c)
        {
            ReadyKind k = Of(c);
            return k == ReadyKind.Storage || k == ReadyKind.Intune;
        }

        // True when at least one customer is set up and all that are, are read from Intune.
        public static bool OnlyIntune(IEnumerable<Customer> all)
        {
            GetStartedState s = new GetStartedState();
            if (all != null) foreach (Customer c in all) s.Take(c);
            return s.OnlyIntune;
        }
    }

    public enum StepStatus { Done, ToDo, Attention, Check }

    public sealed class GetStartedStep
    {
        public string Id, Title, Text, Button, Reason;
        // Not needed to see the first device: not counted in the progress, never the next step.
        public bool Optional;
        public StepStatus Status;
        // The roles and consents the step needs, shown behind "What do I need?".
        public List<string> Needs = new List<string>();
        public bool IsDone
        {
            get { return Status == StepStatus.Done; }
        }
    }

    // The steps of the Get started page in order, with a status each and the next one to do.
    public static class GetStarted
    {
        public const string Storage = "storage", Publish = "publish", Customer = "customer", Script = "script", Test = "test", Sccm = "sccm", List = "list";
        public const string UnreadReason = "Windows could not decrypt the saved storage link of a customer. It is kept: start TrackVice again, or enter the link again under Edit in Customers.";
        public const string SccmReason = "A customer with only an SCCM server is saved. Set up a customer adds where its devices send their progress.";
        public const string ListTitle = "See its devices", ListText = "The Autopilot devices of the customer, as Intune reports them, after a sign-in. No program is installed on them.", ListButton = "Open Autopilot in Intune";
        public const string HiddenPref = "GetStartedHidden", ShownPref = "GetStartedShown";
        public const string GuideLink = "The guide, in the part \"Test on one device first\",";

        public static List<GetStartedStep> Steps(GetStartedState s)
        {
            if (!s.HostedOffered) return Simple(s);
            List<GetStartedStep> l = new List<GetStartedStep>();

            bool theirs = s.CustomerStorages > 0, hosted = s.HostedOffered;
            GetStartedStep st = Make(Storage, "Storage for the devices' data", "Recommended: customer storage, a storage account in each customer's own Azure that Set up a customer makes. The customer owns its devices' data and pays for it: usually less than 1 USD or EUR a month. "
                + (hosted ? "Or Hosted storage: one storage account in your Azure that holds all your customers, and you keep every customer's data." : Features.HostedLater),
                s.StorageSet ? "Open Hosted storage" : "Set up a customer");
            if (s.StorageSet && s.StorageExpired) { st.Status = StepStatus.Attention; st.Reason = "The agent links of Hosted storage have run out. New agent links make them again."; }
            else if (s.StorageSet || theirs) st.Status = StepStatus.Done;
            else st.Status = StepStatus.ToDo;
            SignInNeed own = SetupNeeds.Find("own-azure");
            if (own != null) st.Needs.Add("For customer storage: " + own.Account + ", with " + own.Role + ". " + own.Who + ".");
            if (hosted) foreach (NeedItem n in SetupNeeds.StorageChecklist()) st.Needs.Add("For Hosted storage: " + char.ToLowerInvariant(n.Text[0]) + n.Text.Substring(1));
            l.Add(st);

            st = Make(Publish, "Update the agents", "Puts this version of TrackVice where the agents read updates: " + (hosted ? "customer storage and Hosted storage" : "each customer's storage") + ". Setting up the storage does it the first time; the devices update themselves from there later.",
                "Update the agents");
            if (s.PublishedKnown && s.PublishedOlder) { st.Status = StepStatus.Attention; st.Reason = "This TrackVice is newer than the one in Hosted storage."; }
            else if (s.PublishedKnown || (theirs && !s.StorageSet)) st.Status = StepStatus.Done;
            else st.Status = StepStatus.ToDo;
            st.Needs.Add("A storage set up in step 1.");
            st.Needs.Add("The update signature on this PC, made when the storage is set up. It signs the version, so devices accept only versions from you.");
            SignInNeed key = SetupNeeds.Find("storage-key");
            if (key != null && hosted) st.Needs.Add("For Hosted storage, if you chose not to keep the account key on this PC: " + key.Role + ". " + key.Who + ".");
            l.Add(st);

            st = Make(Customer, "Set up a customer", "Set up a customer adds it with its storage and a customer code with the links the devices use. Use your own organization as the customer if you follow your own devices.",
                "Set up a customer");
            CustomerStatus(st, s);
            foreach (NeedItem n in SetupNeeds.Checklist(true, false)) st.Needs.Add(n.Text);
            l.Add(st);
            if (s.OnlyIntune) { l.Add(ListStep(s)); return l; }

            st = Make(Script, "Put the script in Intune or the agent in a task sequence", "The platform script installs the agent on a device during Autopilot. In SCCM, a step in the task sequence starts it.",
                s.SccmSide ? "Agent in a task sequence" : "Open the customer code");
            if (s.ScriptMade || s.TaskSequenceAdded) st.Status = StepStatus.Done;
            else if (s.CustomersWithLocation == 0) st.Status = StepStatus.ToDo;
            else { st.Status = StepStatus.Check; st.Reason = "TrackVice cannot see whether the script is in Intune. Open it to check."; }
            SignInNeed intune = SetupNeeds.Find("intune-add");
            if (intune != null)
            {
                st.Needs.Add("For Intune: " + intune.Role + ".");
                st.Needs.Add(intune.Consent + ". " + intune.Who);
            }
            st.Needs.Add("For SCCM: a package with TrackVice.exe and the right to change the task sequence in the console.");
            l.Add(st);

            st = Make(Test, "Test on one device", "Install the agent on one test PC or virtual machine and check that it uploads. " + GuideLink + " says what to look for.",
                "Open the guide");
            st.Status = s.UploadSeen ? StepStatus.Done : StepStatus.ToDo;
            l.Add(st);
            return l;
        }

        // A PC without Hosted storage: three rows. Set up a customer does the storage, the publish and the script, so
        // those are not rows of their own.
        static List<GetStartedStep> Simple(GetStartedState s)
        {
            List<GetStartedStep> l = new List<GetStartedStep>();
            GetStartedStep st = Make(Customer, "Set up a customer", "One window: storage, the customer code, the platform script in Intune and the first device. Use your own organization as the customer if you follow your own devices. About 10 minutes.", "Set up a customer");
            CustomerStatus(st, s);
            SignInNeed own = SetupNeeds.Find("own-azure");
            if (own != null) st.Needs.Add("For the storage: " + own.Account + ", with " + own.Role + ". " + own.Who + ".");
            foreach (NeedItem n in SetupNeeds.Checklist(true, false)) st.Needs.Add(n.Text);
            l.Add(st);

            if (s.OnlyIntune) st = ListStep(s);
            else
            {
                st = Make(Test, "Test with one device", "Install the agent on one test PC or virtual machine and check that it uploads. " + GuideLink + " says what to look for.", "Open the guide");
                st.Status = s.UploadSeen ? StepStatus.Done : StepStatus.ToDo;
            }
            l.Add(st);

            // Optional until SCCM is in use here (the SCCM side is open, or the agent was added to a task sequence): then it counts.
            bool sccm = s.SccmSide || s.TaskSequenceAdded;
            st = Make(Sccm, sccm ? "SCCM task sequence" : "SCCM task sequence (optional)", "Using SCCM? Put the agent in a task sequence, so its devices show up too.", "Agent in a task sequence");
            st.Optional = !sccm;
            st.Status = s.TaskSequenceAdded ? StepStatus.Done : StepStatus.ToDo;
            st.Needs.Add("A package with TrackVice.exe and the right to change the task sequence in the console.");
            l.Add(st);
            return l;
        }

        // Done with any of the ways: storage, a share, Intune only, Status through Intune. Red only for a link that Windows
        // cannot read.
        static void CustomerStatus(GetStartedStep st, GetStartedState s)
        {
            if (s.CustomersWithLocation > 0 || s.CustomersFromIntune > 0) { st.Status = StepStatus.Done; return; }
            st.Status = s.CustomersUnread > 0 ? StepStatus.Attention : StepStatus.ToDo;
            if (s.CustomersUnread > 0) st.Reason = UnreadReason;
            else if (s.Customers > 0) st.Reason = SccmReason;
        }

        // In place of the test of the agent, when no customer has one.
        static GetStartedStep ListStep(GetStartedState s)
        {
            GetStartedStep st = Make(List, ListTitle, ListText, ListButton);
            st.Status = s.IntuneListOpened ? StepStatus.Done : StepStatus.ToDo;
            return st;
        }

        static GetStartedStep Make(string id, string title, string text, string button)
        {
            GetStartedStep s = new GetStartedStep();
            s.Id = id;
            s.Title = title;
            s.Text = text;
            s.Button = button;
            return s;
        }

        public static int DoneCount(List<GetStartedStep> steps)
        {
            int n = 0;
            foreach (GetStartedStep s in steps) if (s.IsDone && !s.Optional) n++;
            return n;
        }

        // The first step that is not done, or null.
        public static GetStartedStep Next(List<GetStartedStep> steps)
        {
            foreach (GetStartedStep s in steps) if (!s.IsDone && !s.Optional) return s;
            return null;
        }

        public static string Progress(List<GetStartedStep> steps)
        {
            int total = 0;
            foreach (GetStartedStep s in steps) if (!s.Optional) total++;
            string t = DoneCount(steps) + " of " + total + " done";
            foreach (GetStartedStep s in steps) if (s.Optional && s.Id == Sccm) return t + " \u00b7 SCCM is optional";
            return t;
        }

        public static string StatusText(StepStatus s)
        {
            switch (s)
            {
                case StepStatus.Done: return "Done";
                case StepStatus.Attention: return "Needs attention";
                case StepStatus.Check: return "Check";
                default: return "To do";
            }
        }

        // The page opens by itself once, when nothing is set up yet and the person did not tick "Do not show again".
        public static bool AutoShow(GetStartedState s)
        {
            if (s.Hidden || s.AutoShown) return false;
            return !s.StorageSet && s.CustomerStorages == 0 && s.CustomersWithLocation == 0 && s.CustomersFromIntune == 0;
        }
    }
}
