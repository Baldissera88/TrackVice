namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;

    // 3.0.4, package C: the facts under the title of the detail panel.
    public static class V304FactsTests
    {
        public static void Run()
        {
            Order();
            EmptyLeftOut();
            TookAndRunning();
            SourceWithLog();
            GuidId();
            TriesAndExit();
            IntuneLabel();
            AsText();
            MaxRows();
        }

        static List<string> Labels(List<ItemFact> l)
        {
            List<string> r = new List<string>();
            foreach (ItemFact f in l) r.Add(f.Label);
            return r;
        }

        static string Val(List<ItemFact> l, string label)
        {
            foreach (ItemFact f in l) if (f.Label == label) return f.Value;
            return null;
        }

        static void Order()
        {
            Session s = V304Data.UserCase();
            Item i = s.Find("acct0");
            i.Origin = "Intune Management Extension";
            List<ItemFact> l = ItemFacts.Of(s, i, V304Data.Now, Modes.Live);
            List<string> got = Labels(l);
            T.Check(got.IndexOf("Started") == 0, "facts: Started comes first");
            T.Check(got.IndexOf("Started") < got.IndexOf("Ended") && got.IndexOf("Ended") < got.IndexOf("Took"), "facts: Started, Ended, Took in order");
            T.Check(got.IndexOf("Took") < got.IndexOf("Type") && got.IndexOf("Type") < got.IndexOf("Phase") && got.IndexOf("Phase") < got.IndexOf("Source"), "facts: Took, Type, Phase, Source in order");
            T.Eq("Account setup", Val(l, "Phase"), "facts: phase name");
            T.Eq(Kinds.Win32App, Val(l, "Type"), "facts: type");
            T.Eq("Intune Management Extension", Val(l, "Source"), "facts: source without a log is the origin");
        }

        static void EmptyLeftOut()
        {
            Session s = V304Data.UserCase();
            Item i = new Item();
            i.Key = "x1";
            i.Name = "Contoso Thing";
            i.State = State.Pending;
            List<ItemFact> l = ItemFacts.Of(s, i, V304Data.Now, Modes.Live);
            foreach (ItemFact f in l) T.Check(!string.IsNullOrEmpty(f.Value) && !string.IsNullOrEmpty(f.Label), "facts: no empty row (" + f.Label + ")");
            T.Check(Val(l, "Started") == null && Val(l, "Ended") == null, "facts: no start and end for an item without times");
            T.Check(Val(l, "Source") == null && Val(l, "ID") == null && Val(l, "Exit code") == null && Val(l, "Tries") == null, "facts: source, id, exit code, tries left out");
            T.Eq(0, ItemFacts.Of(s, null, V304Data.Now, Modes.Live).Count, "facts: null item gives none");
        }

        static void TookAndRunning()
        {
            Session s = V304Data.UserCase();
            List<ItemFact> done = ItemFacts.Of(s, s.Find("acct0"), V304Data.Now, Modes.Live);
            T.Check(Val(done, "Took") != null && Val(done, "Running for") == null, "facts: a finished item says Took");
            List<ItemFact> run = ItemFacts.Of(s, s.Find("app:portal"), V304Data.Now, Modes.Live);
            T.Check(Val(run, "Running for") != null && Val(run, "Took") == null, "facts: a running item says Running for");
            T.Eq("10 min", Val(run, "Running for") != null ? Val(run, "Running for").Replace(" 00 s", "") : null, "facts: running time of the Company Portal");
            T.Check(Val(run, "Ended") == null, "facts: a running item has no end");
            Item w = V304Data.Add(s, "app:wait", "Fabrikam Reader", Kinds.Win32App, Phases.AccountSetup, State.Pending, 12, null);
            List<ItemFact> wait = ItemFacts.Of(s, w, V304Data.Now, Modes.Live);
            T.Check(Val(wait, "Running for") == null && Val(wait, "Took") == null, "facts: a waiting item is neither running nor took");
        }

        static void SourceWithLog()
        {
            Session s = V304Data.UserCase();
            Item i = s.Find("acct1");
            i.Origin = "Intune";
            TEvent e = new TEvent();
            e.TimeUtc = V304Data.Now;
            e.Evidence = new Evidence(EvidenceKinds.LogLine, @"C:\ProgramData\Microsoft\IntuneManagementExtension\Logs\IntuneManagementExtension.log", 42, "line");
            i.Events.Add(e);
            List<ItemFact> l = ItemFacts.Of(s, i, V304Data.Now, Modes.Live);
            T.Eq("Intune \u00b7 IntuneManagementExtension.log", Val(l, "Source"), "facts: source is origin and log file name");
            i.Origin = null;
            l = ItemFacts.Of(s, i, V304Data.Now, Modes.Live);
            T.Eq("IntuneManagementExtension.log", Val(l, "Source"), "facts: source is the log name alone without an origin");
        }

        static void GuidId()
        {
            Session s = V304Data.UserCase();
            string g = "5b1d2f3e-8c4a-4e7b-9a10-0c2f6d7e8a91";
            Item i = V304Data.Add(s, g, "Contoso Script", Kinds.Script, Phases.Scripts, State.Succeeded, 8, 6);
            T.Eq(g, Val(ItemFacts.Of(s, i, V304Data.Now, Modes.Live), "ID"), "facts: a GUID key is the ID");
            T.Check(Val(ItemFacts.Of(s, s.Find("acct0"), V304Data.Now, Modes.Live), "ID") == null, "facts: a plain key is not an ID");
            i.Set("ID", "custom-id-7");
            T.Eq("custom-id-7", Val(ItemFacts.Of(s, i, V304Data.Now, Modes.Live), "ID"), "facts: the ID info wins over the key");
        }

        static void TriesAndExit()
        {
            Session s = V304Data.UserCase();
            Item i = s.Find("acct2");
            T.Check(Val(ItemFacts.Of(s, i, V304Data.Now, Modes.Live), "Tries") == null, "facts: no tries for none");
            i.Attempts.Add(new Attempt());
            T.Check(Val(ItemFacts.Of(s, i, V304Data.Now, Modes.Live), "Tries") == null, "facts: no tries for one attempt");
            i.Attempts.Add(new Attempt());
            T.Eq("2", Val(ItemFacts.Of(s, i, V304Data.Now, Modes.Live), "Tries"), "facts: tries when more than one");
            i.ExitCode = 0;
            T.Eq("0", Val(ItemFacts.Of(s, i, V304Data.Now, Modes.Live), "Exit code"), "facts: exit code 0 shows when set");
            Session f = V304Data.FailedOnly();
            T.Eq("1603", Val(ItemFacts.Of(f, f.Find("app:vpn"), V304Data.Now, Modes.Live), "Exit code"), "facts: exit code of the failed item");
        }

        static void IntuneLabel()
        {
            Session s = V304Data.UserCase();
            Item i = s.Find("app:portal");
            List<ItemFact> live = ItemFacts.Of(s, i, V304Data.Now, Modes.Live);
            List<ItemFact> intune = ItemFacts.Of(s, i, V304Data.Now, Modes.Intune);
            T.Check(Val(live, "Last heard of") != null && Val(intune, "Last heard of") == null, "facts: live mode says Last heard of");
            T.Check(Val(intune, "Last news from Intune") != null, "facts: Intune mode says Last news from Intune");
        }

        static void AsText()
        {
            Session s = V304Data.UserCase();
            List<ItemFact> l = ItemFacts.Of(s, s.Find("app:portal"), V304Data.Now, Modes.Live);
            string t = ItemFacts.AsText(l);
            T.Check(t.StartsWith("Started: ", StringComparison.Ordinal), "facts text: label and value lines");
            T.Check(t.Contains("Phase: Account setup\r\n"), "facts text: one line per fact");
            T.Eq("", ItemFacts.AsText(null), "facts text: null gives empty");
        }

        static void MaxRows()
        {
            Session s = V304Data.UserCase();
            Item i = s.Find("app:portal");
            i.Origin = "Intune";
            i.Set("ID", "abc");
            i.ExitCode = 5;
            i.Attempts.Add(new Attempt()); i.Attempts.Add(new Attempt());
            TEvent e = new TEvent();
            e.Evidence = new Evidence(EvidenceKinds.LogLine, @"C:\x\a.log", 1, "t");
            i.Events.Add(e);
            T.Check(ItemFacts.Of(s, i, V304Data.Now, Modes.Live).Count <= ItemFacts.MaxRows, "facts: at most nine rows");
        }
    }
}
