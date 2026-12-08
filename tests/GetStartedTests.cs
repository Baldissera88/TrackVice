namespace TrackVice.Tests
{
    using System.Collections.Generic;

    public static class GetStartedTests
    {
        public static void Run()
        {
            NothingSetUp();
            OnlyStorage();
            StorageAndPublished();
            AllDone();
            CustomerWithoutLocation();
            PublishedOlderNeedsAttention();
            ScriptCannotBeKnown();
            TaskSequenceCountsAsDone();
            DoNotShowAgain();
            CustomerStorageFirst();
        }

        static StepStatus Of(List<GetStartedStep> l, string id)
        {
            foreach (GetStartedStep s in l) if (s.Id == id) return s.Status;
            T.Check(false, "step " + id + " exists");
            return StepStatus.ToDo;
        }

        static GetStartedState Storage()
        {
            GetStartedState s = new GetStartedState();
            s.StorageSet = true;
            return s;
        }

        static void NothingSetUp()
        {
            List<GetStartedStep> l = GetStarted.Steps(new GetStartedState());
            T.Eq(5, l.Count, "five steps");
            T.Eq(0, GetStarted.DoneCount(l), "nothing done");
            T.Eq("0 of 5 done", GetStarted.Progress(l), "progress");
            T.Eq(GetStarted.Storage, GetStarted.Next(l).Id, "storage is next");
            foreach (GetStartedStep s in l) T.Eq(StepStatus.ToDo, s.Status, s.Id + " is to do");
            T.Eq("Set up a customer", l[0].Button, "storage button: the customer's own Azure first, through Set up a customer");
            T.Check(l[0].Text.StartsWith("Recommended: customer storage, a storage account in each customer's own Azure") && l[0].Text.Contains(Features.HostedLater) && !l[0].Text.Contains("Or Hosted storage"), "storage text: customer storage first, Hosted storage coming later");
            GetStartedState offered = new GetStartedState();
            offered.HostedForNew = true;
            T.Check(GetStarted.Steps(offered)[0].Text.Contains("Or Hosted storage"), "storage text: Hosted storage as the alternative when it is offered");
            T.Eq("Set up a customer", l[2].Button, "customer button: Set up a customer");
        }

        static void OnlyStorage()
        {
            List<GetStartedStep> l = GetStarted.Steps(Storage());
            T.Eq(StepStatus.Done, Of(l, GetStarted.Storage), "storage done");
            T.Eq(StepStatus.ToDo, Of(l, GetStarted.Publish), "publish to do");
            T.Eq(GetStarted.Publish, GetStarted.Next(l).Id, "publish is next");
            T.Eq("1 of 5 done", GetStarted.Progress(l), "progress");
        }

        static void StorageAndPublished()
        {
            GetStartedState s = Storage();
            s.PublishedKnown = true;
            List<GetStartedStep> l = GetStarted.Steps(s);
            T.Eq(StepStatus.Done, Of(l, GetStarted.Publish), "publish done");
            T.Eq(StepStatus.ToDo, Of(l, GetStarted.Customer), "customer to do");
            T.Eq(GetStarted.Customer, GetStarted.Next(l).Id, "customer is next");
            T.Eq("2 of 5 done", GetStarted.Progress(l), "progress");
        }

        static void AllDone()
        {
            GetStartedState s = Storage();
            s.PublishedKnown = true;
            s.Customers = s.CustomersWithLocation = 1;
            s.ScriptMade = true;
            s.UploadSeen = true;
            List<GetStartedStep> l = GetStarted.Steps(s);
            T.Eq(5, GetStarted.DoneCount(l), "all done");
            T.Check(GetStarted.Next(l) == null, "no next step");
            T.Eq("5 of 5 done", GetStarted.Progress(l), "progress");
        }

        static void CustomerWithoutLocation()
        {
            GetStartedState s = Storage();
            s.PublishedKnown = true;
            s.Customers = 1;
            List<GetStartedStep> l = GetStarted.Steps(s);
            T.Eq(StepStatus.Attention, Of(l, GetStarted.Customer), "customer without location needs attention");
            T.Eq(StepStatus.ToDo, Of(l, GetStarted.Script), "script is not asked for yet");
            T.Eq(GetStarted.Customer, GetStarted.Next(l).Id, "customer is still next");
            T.Check(l[2].Reason != null && l[2].Reason.Length > 0, "a reason is given");
        }

        static void PublishedOlderNeedsAttention()
        {
            GetStartedState s = Storage();
            s.PublishedKnown = s.PublishedOlder = true;
            List<GetStartedStep> l = GetStarted.Steps(s);
            T.Eq(StepStatus.Attention, Of(l, GetStarted.Publish), "older published version");
            s.StorageExpired = true;
            T.Eq(StepStatus.Attention, Of(GetStarted.Steps(s), GetStarted.Storage), "expired links");
        }

        // A customer exists, but nothing shows that its script was made: Check, never Done.
        static void ScriptCannotBeKnown()
        {
            GetStartedState s = Storage();
            s.Customers = s.CustomersWithLocation = 1;
            List<GetStartedStep> l = GetStarted.Steps(s);
            T.Eq(StepStatus.Check, Of(l, GetStarted.Script), "script is Check");
            T.Eq("Open the customer code", l[3].Button, "Intune side button");
            s.SccmSide = true;
            T.Eq("Add to a task sequence", GetStarted.Steps(s)[3].Button, "SCCM side button");
        }

        static void TaskSequenceCountsAsDone()
        {
            GetStartedState s = Storage();
            s.Customers = s.CustomersWithLocation = 1;
            s.TaskSequenceAdded = true;
            T.Eq(StepStatus.Done, Of(GetStarted.Steps(s), GetStarted.Script), "task sequence step added");
        }

        static void DoNotShowAgain()
        {
            GetStartedState s = new GetStartedState();
            T.Check(GetStarted.AutoShow(s), "shows at first");
            s.Hidden = true;
            T.Check(!GetStarted.AutoShow(s), "do not show again is honoured");
            s.Hidden = false;
            s.AutoShown = true;
            T.Check(!GetStarted.AutoShow(s), "shows only once");
            s.AutoShown = false;
            s.StorageSet = true;
            T.Check(!GetStarted.AutoShow(s), "not when storage is set up");
            s.StorageSet = false;
            s.CustomersWithLocation = 1;
            T.Check(!GetStarted.AutoShow(s), "not when a customer has a location");
            s.CustomersWithLocation = 0;
            s.CustomerStorages = 1;
            T.Check(!GetStarted.AutoShow(s), "not when a customer has its own storage");
        }

        // A customer set up in its own Azure counts as the storage and as published; Hosted storage is not asked for.
        static void CustomerStorageFirst()
        {
            GetStartedState s = new GetStartedState();
            s.Customers = s.CustomersWithLocation = s.CustomerStorages = 1;
            List<GetStartedStep> l = GetStarted.Steps(s);
            T.Eq(StepStatus.Done, Of(l, GetStarted.Storage), "customer storage: the storage step is done without Hosted storage");
            T.Eq(StepStatus.Done, Of(l, GetStarted.Publish), "customer storage: published when it was set up");
            T.Eq(StepStatus.Done, Of(l, GetStarted.Customer), "customer storage: the customer is there");
            T.Eq(GetStarted.Script, GetStarted.Next(l).Id, "customer storage: the script is next");
            T.Eq("Set up a customer", l[0].Button, "customer storage: no Hosted storage to open");
            bool own = false, yours = false;
            foreach (string n in l[0].Needs) { if (n.StartsWith("For customer storage:")) own = true; if (n.StartsWith("For Hosted storage:")) yours = true; }
            T.Check(own && !yours, "customer storage: what is needed, for customer storage, and nothing for Hosted storage while it is coming later");
            s.HostedForNew = true;
            yours = false;
            foreach (string n in GetStarted.Steps(s)[0].Needs) if (n.StartsWith("For Hosted storage:")) yours = true;
            T.Check(yours, "customer storage: and for Hosted storage too when it is offered");
            s.HostedForNew = false;
            T.Check(l[0].Needs[0].Contains("guest account"), "customer storage: a guest account in the customer's tenant is named");
            s.StorageSet = s.StorageExpired = true;
            T.Eq(StepStatus.Attention, Of(GetStarted.Steps(s), GetStarted.Storage), "customer storage: Hosted storage's expired agent links still need attention");
            s.StorageExpired = false;
            s.PublishedKnown = false;
            T.Eq(StepStatus.ToDo, Of(GetStarted.Steps(s), GetStarted.Publish), "customer storage: with Hosted storage too, its version must be published");
        }
    }
}
