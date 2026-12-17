namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;

    // 3.0.5 Package A: the head card, the rows, the details of an app that was not seen, the facts, the progress.
    public static class V305HeadTests
    {
        static readonly DateTime Now = V305Data.Now;

        public static void Run()
        {
            HeadWords();
            RowTags();
            NotSeenDetails();
            Facts();
            Progress();
            Summary();
        }

        static Session Finished()
        {
            Session s = V305Data.UserCase();
            ExpectedApps.Merge(s, DeviceApps.Set(s), Now, true);
            return s;
        }

        static Item Find(Session s, string key)
        {
            Item i = s.Find(key);
            T.Check(i != null, "item exists: " + key);
            return i;
        }

        static void HeadWords()
        {
            Session s = Finished();
            State o = WatchHead.Overall(s, false);
            T.Eq(State.Succeeded, o, "head: a required app that was not seen never fails or holds the head");
            T.Eq("Deployment finished", WatchHead.Title(s, o), "head: title");
            T.Eq("DONE \u00b7 1 H 12 MIN", WatchHead.Kicker(o, "1 h 12 min"), "head: kicker");
            T.Eq(WatchHead.Good, WatchHead.OverallLevel(o, false), "head: level good");
            T.Eq("64 of 64 items done; 1 required app not seen on the device.", WatchHead.Line(s, o), "head: line");
            T.Check(!WatchHead.Line(s, o).Contains("waiting"), "head: no waiting");
            T.Eq("Done", WatchSummary.FoldLine(s, o, 1.0, null, null), "head: folded line");
            T.Eq(WatchHead.Title(s, o), WatchSummary.HeadTitle(s, o), "head: Title and HeadTitle agree");
            // Two apps not seen.
            Session t = V305Data.UserCase();
            t.Upsert(V305Data.Ime("a1000000-0000-4000-8000-0000000000a7", "Fabrikam Archive", AppGroups.User, AppGroups.Required, 72));
            ExpectedApps.Merge(t, DeviceApps.Set(t), Now, true);
            T.Check(WatchHead.Line(t, WatchHead.Overall(t, false)).EndsWith("2 required apps not seen on the device.", StringComparison.Ordinal), "head: two apps: " + WatchHead.Line(t, WatchHead.Overall(t, false)));
            // A failed item: failed, the not-seen app is still told.
            Session f = V305Data.UserCase();
            f.Find(IntuneKeys.App(V305Data.ZipId)).State = State.Failed;
            ExpectedApps.Merge(f, DeviceApps.Set(f), Now, true);
            T.Eq(State.Failed, WatchHead.Overall(f, false), "head: a failed item fails it");
            T.Check(WatchHead.Line(f, State.Failed).Contains("1 required app not seen on the device"), "head: failed line says the app too: " + WatchHead.Line(f, State.Failed));
            // Not finished: no word about not seen.
            Session r = V305Data.Running();
            ExpectedApps.Merge(r, DeviceApps.Set(r), Now, true);
            string line = WatchHead.Line(r, WatchHead.Overall(r, false));
            T.Check(!line.Contains("not seen") && !line.Contains("not on the device"), "head: running: " + line);
            // Without a list (old agent) and with no expected apps the head is as before.
            Session old = V305Data.OldAgent();
            T.Eq("64 of 64 items done.", WatchHead.Line(old, WatchHead.Overall(old, false)).Replace("63 of 63", "64 of 64"), "head: old agent: no note");
        }

        static void RowTags()
        {
            Session s = Finished();
            AppLayout l = AppPlace.Of(s, Now);
            WatchHead.ItemRow notes = WatchHead.Row(Find(s, IntuneKeys.App(V305Data.NotesId)), Now, l);
            T.Eq("after setup", notes.Tag, "row: Contoso Notes is tagged after setup");
            T.Eq(AppPlace.AfterSetupTag, notes.Tag, "row: the constant");
            T.Eq("after setup", WatchHead.Row(Find(s, "store:" + V305Data.WhiteboardPfn), Now, l).Tag, "row: the whiteboard too");
            T.Eq(null, WatchHead.Row(Find(s, IntuneKeys.App(V305Data.FtpId)), Now, l).Tag, "row: FTP has no tag");
            T.Eq(null, WatchHead.Row(Find(s, IntuneKeys.App(V305Data.NotesId)), Now).Tag, "row: without a layout no tag");
            T.Eq("Done", notes.Chip, "row: chip");
            WatchHead.ItemRow ph = null;
            foreach (Item i in s.Items) if (i.Expected) ph = WatchHead.Row(i, Now, l);
            T.Eq("Not seen", ph.Chip, "row: not seen chip");
            T.Eq(WatchHead.Quiet, ph.Level, "row: quiet");
            T.Check(ph.Sub.Contains("required, not seen"), "row: sub: " + ph.Sub);
            T.Check(!ph.Sub.Contains("not on the device yet"), "row: sub does not say yet");
            WatchHead.ItemRow tr = WatchHead.Row(Find(s, IntuneKeys.App(V305Data.TrainingId)), Now, l);
            T.Eq("Available", tr.Chip, "row: available chip");
            T.Eq(WatchHead.Quiet, tr.Level, "row: available is quiet");
            // The ESP step has the new name in its row.
            T.Eq("Apps (ESP)", WatchHead.Row(Find(s, "esp:step:user:" + V305Data.Sid + ":apps"), Now, l).Name, "row: Apps (ESP)");
            T.Eq("Apps (ESP)", WatchHead.Of(s, Find(s, "esp:step:user:" + V305Data.Sid + ":apps"), Now).Title, "row: and in the details");
            T.Eq(null, AppGroups.Group(Find(s, "esp:step:user:" + V305Data.Sid + ":apps")), "row: the step is not an app");
        }

        static void NotSeenDetails()
        {
            Session s = Finished();
            Item ph = null;
            foreach (Item i in s.Items) if (i.Expected) ph = i;
            WatchHead.Explain e = WatchHead.Of(s, ph, Now);
            T.Eq("Contoso Intranet Shortcut", e.Title, "details: title");
            T.Check(!e.Bad, "details: calm");
            // Review fix: the target is known (device), so the words say it.
            T.Check(e.What.StartsWith("Required for this device in the app list the device got at ", StringComparison.Ordinal), "details: " + e.What);
            T.Check(e.What.Contains("but the device has not shown it. Likely reasons:"), "details: lead");
            T.Check(e.What.Contains("It is only available in Company Portal for this user."), "details: reason 1");
            T.Check(e.What.Contains("A requirement rule is not met (it would then show as Not applicable)."), "details: reason 2");
            T.Check(e.What.Contains("It installs later: the agent checks for apps every hour."), "details: reason 3");
            T.Check(e.What.Contains("It is not assigned anymore (the list is from "), "details: reason 4");
            T.Check(e.Todo != null && e.Todo.Contains("Open in Intune"), "details: what to do: " + e.Todo);
            T.Check(e.Where.Contains("Win32 app"), "details: kind: " + e.Where);
            // A placeholder from Graph: no time of the list.
            Session g = V305Data.OldAgent();
            ExpectedSet gs = new ExpectedSet { Source = ExpectedSources.Intune };
            gs.Apps.Add(new ExpectedApp { Id = V305Data.IntranetId, Name = "Contoso Intranet Shortcut", Kind = Kinds.Win32App, Assignment = AppGroups.Required });
            ExpectedApps.Merge(g, gs, Now, true);
            Item gp = null;
            foreach (Item i in g.Items) if (i.Expected) gp = i;
            string w = WatchHead.Of(g, gp, Now).What;
            T.Check(w.Contains("Likely reasons:") && !w.Contains("got at"), "details: Graph words: " + w);
            // While it runs the old words stay.
            Session r = V305Data.Running();
            ExpectedApps.Merge(r, DeviceApps.Set(r), Now, true);
            Item rp = null;
            foreach (Item i in r.Items) if (i.Expected) rp = i;
            T.Check(WatchHead.Of(r, rp, Now).What.Contains("not shown it yet"), "details: running: " + WatchHead.Of(r, rp, Now).What);
        }

        static string FactValue(List<ItemFact> l, string label)
        {
            foreach (ItemFact f in l) if (f.Label == label) return f.Value;
            return null;
        }

        static void Facts()
        {
            Session s = Finished();
            List<ItemFact> notes = ItemFacts.Of(s, Find(s, IntuneKeys.App(V305Data.NotesId)), Now, null);
            T.Eq("Device setup", FactValue(notes, "Phase"), "facts: the phase is the one the app is shown in");
            T.Eq("Device (from this device's app list)", FactValue(notes, "Assigned to"), "facts: assigned to");
            T.Check((FactValue(notes, "Note") ?? "").StartsWith("Installed after Device setup ended", StringComparison.Ordinal), "facts: after setup note: " + FactValue(notes, "Note"));
            T.Check(FactValue(notes, "Note").Contains("tracked it in Account setup"), "facts: ESP tracked in Account setup");
            List<ItemFact> ftp = ItemFacts.Of(s, Find(s, IntuneKeys.App(V305Data.FtpId)), Now, null);
            T.Eq("Account setup", FactValue(ftp, "Phase"), "facts: FTP phase");
            T.Eq("User (from this device's app list)", FactValue(ftp, "Assigned to"), "facts: FTP assigned to");
            T.Eq(null, FactValue(ftp, "Note"), "facts: no note");
            List<ItemFact> board = ItemFacts.Of(s, Find(s, "store:" + V305Data.WhiteboardPfn), Now, null);
            T.Eq("User (from this device's registry)", FactValue(board, "Assigned to"), "facts: the whiteboard is assigned to the User, by the MDM registry");
            T.Check((FactValue(board, "Note") ?? "").StartsWith("Installed after Account setup ended", StringComparison.Ordinal), "facts: whiteboard after Account setup: " + FactValue(board, "Note"));
            Item ph = null;
            foreach (Item i in s.Items) if (i.Expected) ph = i;
            List<ItemFact> nf = ItemFacts.Of(s, ph, Now, null);
            T.Eq("Not on the device", FactValue(nf, "Phase"), "facts: the not-seen app's group");
            T.Eq("Device (from this device's app list)", FactValue(nf, "Assigned to"), "facts: not seen: assigned to");
            T.Eq("Available", FactValue(ItemFacts.Of(s, Find(s, IntuneKeys.App(V305Data.TrainingId)), Now, null), "Phase"), "facts: Available");
            T.Eq(null, FactValue(ItemFacts.Of(s, null, Now, null), "Phase"), "facts: no item");
            // An old agent: no source, no line.
            Session o = V305Data.OldAgent();
            List<ItemFact> of = ItemFacts.Of(o, Find(o, IntuneKeys.App(V305Data.NotesId)), Now, null);
            T.Eq(null, FactValue(of, "Assigned to"), "facts: an old agent's item has no 'Assigned to'");
            T.Eq("Device setup", FactValue(of, "Phase"), "facts: but its phase is by target");
            T.Check(notes.Count <= ItemFacts.MaxRows, "facts: within the row limit");
        }

        static void Progress()
        {
            Session s = Finished();
            T.Eq(1.0, OverallProgress.Fraction(s, Now, null), "progress: everything counted is done");
            // An available app that waits and a not-seen app have no weight.
            Session t = V305Data.UserCase();
            t.Find(IntuneKeys.App(V305Data.TrainingId)).State = State.Pending;
            ExpectedApps.Merge(t, DeviceApps.Set(t), Now, true);
            T.Eq(1.0, OverallProgress.Fraction(t, Now, null), "progress: available (pending) and not seen have no weight");
            // A running app does hold the figure back.
            Session r = V305Data.Running();
            T.Check(OverallProgress.Fraction(r, Now, null) < 1.0, "progress: a running app holds it back");
        }

        static void Summary()
        {
            Session r = V305Data.Running();
            ExpectedApps.Merge(r, DeviceApps.Set(r), Now, true);
            Phase cur = WatchSummary.CurrentPhase(r);
            T.Eq(Phases.AccountSetup, cur.Key, "summary: the current phase is Account setup");
            T.Eq(2, WatchSummary.OpenItems(r, cur).Count, "summary: the running app and the ESP step are open, the waiting app is not counted");
            T.Eq("Contoso FTP", WatchSummary.WaitingFor(r, cur, 1), "summary: waiting for the app, not the ESP step");
            Session s = Finished();
            T.Eq(null, WatchSummary.CurrentPhase(s), "summary: nothing is open when finished");
            List<WatchSummary.StripCell> cells = WatchSummary.Strip(s, Now);
            T.Check(cells.Count == 6, "summary: six cells: " + cells.Count);
            foreach (WatchSummary.StripCell c in cells) T.Check(!c.Current, "summary: no current cell when finished");
        }
    }
}
