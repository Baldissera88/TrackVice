namespace TrackVice
{
    using System;
    using System.Collections.Generic;

    // Whether the welcome page shows at start. It never shows on a device that deploys, the same checks that stop the
    // update check, nor when TrackVice was started to do one thing, such as a demo, a file or the wall.
    public static class WelcomeGate
    {
        public const string SeenPref = "WelcomeSeen";

        // Null when the welcome shows, otherwise why not.
        public static string Reason(UpdateContext c, bool startedForSomething, bool seen)
        {
            if (c == null || !c.Window) return "No window.";
            if (startedForSomething) return "Started with an option.";
            if (c.WinPE) return "Windows PE.";
            if (c.System) return "Runs as SYSTEM.";
            if (c.TaskSequence) return "A task sequence runs.";
            if (c.Oobe) return "Windows setup or the Enrollment Status Page runs.";
            if (c.Deploying) return "A deployment runs on this device.";
            if (seen) return "Seen before.";
            return null;
        }
    }

    // What the steps of Getting started look at. Each one comes from real state on this PC.
    public interface ISetupFacts
    {
        bool StorageReady { get; }
        bool CustomerMade { get; }
        bool UploadSeen { get; }
        bool ListOpened { get; }
    }

    // For a PC whose customers are all read from Intune: there is no agent to test, and the list to open is another one.
    public interface IIntuneFacts
    {
        bool OnlyIntune { get; }
        bool IntuneListOpened { get; }
    }

    public sealed class FixedSetupFacts : ISetupFacts, IIntuneFacts
    {
        public bool Storage, Customer, Upload, List;
        public bool Intune, IntuneList;

        public bool OnlyIntune { get { return Intune; } }
        public bool IntuneListOpened { get { return IntuneList; } }

        public FixedSetupFacts(bool storage, bool customer, bool upload, bool list)
        {
            Storage = storage;
            Customer = customer;
            Upload = upload;
            List = list;
        }

        public bool StorageReady { get { return Storage; } }
        public bool CustomerMade { get { return Customer; } }
        public bool UploadSeen { get { return Upload; } }
        public bool ListOpened { get { return List; } }
    }

    public sealed class SetupStep
    {
        public string Id, Title, Text, Action;
        public bool Done;
    }

    // Getting started for following devices from your own PC: the same four steps for your own organization and for
    // customers, with the words for each.
    public static class GettingStarted
    {
        public const string Storage = "storage", Customer = "customer", Test = "test", Follow = "follow";
        public const string Own = "own", Customers = "customers";
        public const string AudiencePref = "SetupFor", UploadPref = "SetupUploadSeen", ListPref = "SetupListOpened", HiddenPref = "SetupHidden", IntuneListPref = "SetupIntuneListOpened";

        public static List<SetupStep> Steps(string audience, ISetupFacts f)
        {
            return Steps(audience, f, Features.HostedStorageForNew);
        }

        // hostedOffered: Hosted storage is set up on this PC or offered for new setups (Features.HostedOffered). When
        // not, the storage step says it is coming later instead of offering it.
        public static List<SetupStep> Steps(string audience, ISetupFacts f, bool hostedOffered)
        {
            bool own = audience == Own;
            List<SetupStep> l = new List<SetupStep>();
            bool storage = f.StorageReady;
            // Only a PC that has Hosted storage (or is offered it) sees a storage step: for everyone else the storage is
            // made by Set up a customer, as one of its steps.
            if (hostedOffered)
                l.Add(Step(Storage, "Storage for the devices' data",
                    own ? "Your organization's storage: a storage account in your own Azure. The devices download TrackVice from it and upload what they see to it. Or Hosted storage, in Settings > Agents and updates."
                        : "Customer storage is a storage account in each customer's own Azure that Set up a customer makes. Or Hosted storage: one storage account in your Azure that holds all your customers (Settings > Agents and updates).",
                    storage ? "Open" : "Set up a customer", storage));
            l.Add(Step(Customer, own ? "Set up your organization" : "Set up a customer",
                own ? "One window: storage, a code and the platform script for your tenant. Then the first device. About 10 minutes."
                    : "One window: storage, the customer code, the platform script in the customer's tenant, then the first device. About 10 minutes.",
                own ? "Set up your organization" : "Set up a customer", f.CustomerMade));
            IIntuneFacts only = f as IIntuneFacts;
            if (only != null && f.CustomerMade && only.OnlyIntune)
                l.Add(Step(Follow, GetStarted.ListTitle, own ? "The Autopilot devices of your organization, as Intune reports them, after a sign-in. No program is installed on them." : GetStarted.ListText,
                    GetStarted.ListButton, only.IntuneListOpened));
            else
            {
                l.Add(Step(Test, "Test with one device",
                    "Install the agent on one test PC or virtual machine, and check that it uploads. The guide says what to look for.",
                    "Open the guide", f.UploadSeen));
                l.Add(Step(Follow, "Open the device list",
                    "A device shows up in the list during device setup, and you can watch it as if you sat at it.",
                    "Open the device list", f.ListOpened));
            }
            foreach (SetupStep st in l) st.Text += SetupNeeds.StepNeeds(st.Id);
            // Without a storage step, the customer step also needs what the storage needs.
            if (!hostedOffered) foreach (SetupStep st in l) if (st.Id == Customer) st.Text += " It also needs an Azure account with Contributor on the subscription that keeps the data, or Storage Account Contributor on an existing account.";
            return l;
        }

        static SetupStep Step(string id, string title, string text, string action, bool done)
        {
            SetupStep s = new SetupStep();
            s.Id = id;
            s.Title = title;
            s.Text = text;
            s.Action = action;
            s.Done = done;
            return s;
        }

        public static int DoneCount(List<SetupStep> steps)
        {
            int n = 0;
            foreach (SetupStep s in steps) if (s.Done) n++;
            return n;
        }

        public static bool AllDone(List<SetupStep> steps)
        {
            return DoneCount(steps) == steps.Count;
        }

        // The first step that is not done, or null.
        public static SetupStep Next(List<SetupStep> steps)
        {
            foreach (SetupStep s in steps) if (!s.Done) return s;
            return null;
        }

        // The line in the main window while setting up: shown once the person chose to follow devices from this PC,
        // until every step is done or they hid it.
        public static bool ShowBar(string audience, bool hidden, List<SetupStep> steps)
        {
            if (!MayShowBar(audience, hidden)) return false;
            return !AllDone(steps);
        }

        // Whether the bar can show at all, before the steps are looked at: looking at them reads the storage and the
        // saved code of every customer.
        public static bool MayShowBar(string audience, bool hidden)
        {
            return (audience == Own || audience == Customers) && !hidden;
        }

        public static string BarText(List<SetupStep> steps)
        {
            SetupStep next = Next(steps);
            string s = "Get started: " + DoneCount(steps) + " of " + steps.Count + " done.";
            return next == null ? s : s + " Next: " + next.Title + ".";
        }
    }
}
