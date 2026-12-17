namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;

    // 3.0.5 Package A: where each app is shown (by target), the source order, after setup, naming, the duplicate guard.
    public static class V305PlaceTests
    {
        static readonly DateTime Now = V305Data.Now;

        public static void Run()
        {
            Targets();
            SourceOrder();
            Layout();
            AfterSetup();
            Naming();
            NoEsp();
            Duration();
            DuplicateStore();
            Unchanged();
        }

        static Item Find(Session s, string key)
        {
            Item i = s.Find(key);
            T.Check(i != null, "item exists: " + key);
            return i;
        }

        static string ViewKey(AppLayout l, Item i)
        {
            string k;
            return l.PhaseOf.TryGetValue(i, out k) ? k : null;
        }

        static void Targets()
        {
            Session s = V305Data.UserCase();
            T.Eq(AppGroups.Device, AppPlace.TargetOf(s, Find(s, IntuneKeys.App(V305Data.NotesId))), "target: a device app the ESP tracked in Account setup is Device");
            T.Eq(AppGroups.User, AppPlace.TargetOf(s, Find(s, IntuneKeys.App(V305Data.FtpId))), "target: a user app is User");
            T.Eq(AppGroups.Device, AppPlace.TargetOf(s, Find(s, "msi:" + V305Data.AgentMsiCode)), "target: the IME agent MSI is Device");
            T.Eq(AppGroups.Device, AppPlace.TargetOf(s, Find(s, "msi:" + V305Data.LabelPrinterCode)), "target: the MSI LOB of the registry (device context) is Device");
            T.Eq(AppGroups.User, AppPlace.TargetOf(s, Find(s, "store:" + V305Data.WhiteboardPfn)), "target: the store app of the user is User");
            // 3.0.3 agents: no list, the item's own Target says.
            Session o = V305Data.OldAgent();
            T.Eq(AppGroups.Device, AppPlace.TargetOf(o, Find(o, IntuneKeys.App(V305Data.NotesId))), "target: an old agent's item Target still places it");
            T.Eq(AppGroups.User, AppPlace.TargetOf(o, Find(o, IntuneKeys.App(V305Data.FtpId))), "target: ... User too");
            T.Eq(null, AppPlace.TargetOf(o, null), "target: null item");
        }

        static void SourceOrder()
        {
            // 1. The IME record wins over the item's own Target and over the ESP phase.
            Session s = V305Data.UserCase();
            Item ftp = Find(s, IntuneKeys.App(V305Data.FtpId));
            ftp.Set(AppGroups.TargetKey, AppGroups.Device);
            T.Eq(AppGroups.User, AppPlace.TargetOf(s, ftp), "order: the IME record (User) wins over the item's Target (Device)");
            // Both targets listed: Device.
            s.Upsert(V305Data.Ime(V305Data.FtpId, "Contoso FTP", AppGroups.Device, AppGroups.Required, 72));
            T.Eq(AppGroups.Device, AppPlace.TargetOf(s, ftp), "order: both targets listed: Device wins");
            T.Eq("Device-IME", AppPlace.SourceOf(s, ftp), "source: the IME list");

            // 2. For an MSI the ESP phase that tracked it comes before the item's Target.
            Session m = new Session();
            Phase acct = new Phase { Key = Phases.AccountSetup, Name = "Account setup", Order = Phases.Order(Phases.AccountSetup) };
            m.Phases.Add(acct);
            Item msi = V305Data.Add(m, "msi:cc000000-0000-4000-8000-000000000001", "Contoso Msi", Kinds.MsiApp, Phases.AccountSetup, State.Succeeded, 20, 10);
            msi.Set(AppGroups.TargetKey, AppGroups.Device);
            m.Rebuild();
            T.Eq(AppGroups.User, AppPlace.TargetOf(m, msi), "order: an MSI tracked in Account setup is User, whatever its Target says");
            msi.PhaseKey = Phases.IntuneApps;
            msi.Set("ESP phase", "Device setup");
            T.Eq(AppGroups.Device, AppPlace.TargetOf(m, msi), "order: the ESP phase named in the Info places an MSI");

            // 3. The item's Target, then 4. the MDM context, then null.
            msi.Info.RemoveAll(delegate (Pair p) { return p.Key == "ESP phase"; });
            T.Eq(AppGroups.Device, AppPlace.TargetOf(m, msi), "order: the item's Target");
            msi.Info.RemoveAll(delegate (Pair p) { return p.Key == AppGroups.TargetKey; });
            T.Eq(null, AppPlace.TargetOf(m, msi), "order: nothing says: null");
            m.Upsert(V305Data.Mdm("cc000000-0000-4000-8000-000000000001", "Contoso Msi", Kinds.MsiApp, "User", "70", 5));
            T.Eq(AppGroups.User, AppPlace.TargetOf(m, msi), "order: the MDM context says");
            T.Eq("Device-MDM", AppPlace.SourceOf(m, msi), "source: the MDM registry");

            // A placeholder from Graph has no record: Graph says.
            Session g = V305Data.OldAgent();
            ExpectedSet gs = new ExpectedSet { Source = ExpectedSources.Intune };
            gs.Apps.Add(new ExpectedApp { Id = "a1000000-0000-4000-8000-0000000000ff", Name = "Contoso Graph App", Target = AppGroups.User, Assignment = AppGroups.Required });
            ExpectedApps.Merge(g, gs, Now, true);
            Item ph = g.Find(ExpectedApps.Key(gs.Apps[0]));
            T.Eq(AppGroups.User, AppPlace.TargetOf(g, ph), "order: a Graph placeholder carries its target");
            T.Eq("Graph", AppPlace.SourceOf(g, ph), "source: Graph");
            T.Eq(null, AppPlace.SourceOf(g, Find(g, IntuneKeys.App(V305Data.NotesId))), "source: an old agent's item has none");
        }

        static void Layout()
        {
            Session s = V305Data.UserCase();
            ExpectedApps.Merge(s, DeviceApps.Set(s), Now, true);
            AppLayout l = AppPlace.Of(s, Now);
            T.Eq(Phases.DeviceSetup, ViewKey(l, Find(s, IntuneKeys.App(V305Data.NotesId))), "layout: Contoso Notes (device) is under Device setup");
            T.Eq(Phases.DeviceSetup, ViewKey(l, Find(s, IntuneKeys.App(V305Data.ZipId))), "layout: Fabrikam Zip (device) is under Device setup");
            T.Eq(Phases.AccountSetup, ViewKey(l, Find(s, IntuneKeys.App(V305Data.FtpId))), "layout: Contoso FTP (user) is under Account setup");
            T.Eq(Phases.AccountSetup, ViewKey(l, Find(s, IntuneKeys.App(V305Data.ShotId))), "layout: Fabrikam Screenshot (user) is under Account setup");
            T.Eq(Phases.DeviceSetup, ViewKey(l, Find(s, "msi:" + V305Data.AgentMsiCode)), "layout: the IME agent MSI is under Device setup");
            T.Eq(Phases.DeviceSetup, ViewKey(l, Find(s, "msi:" + V305Data.LabelPrinterCode)), "layout: the MSI LOB is under Device setup");
            T.Eq(Phases.AccountSetup, ViewKey(l, Find(s, "store:" + V305Data.WhiteboardPfn)), "layout: the user's store app is under Account setup");
            T.Eq(null, ViewKey(l, Find(s, IntuneKeys.App(V305Data.TrainingId))), "layout: an Available app is in no phase");
            T.Check(l.Available.Contains(Find(s, IntuneKeys.App(V305Data.TrainingId))), "layout: it is in Available");
            T.Eq(1, l.Available.Count, "layout: one Available app");
            T.Eq(1, l.NotSeen.Count, "layout: one required app not seen");
            T.Eq("Contoso Intranet Shortcut", l.NotSeen[0].Name, "layout: it is the Intranet shortcut");
            T.Eq(0, l.Waiting.Count, "layout: nothing waits on a finished deployment");
            T.Eq(1, l.NotSeenIn(Phases.DeviceSetup), "layout: it would have been in Device setup");
            T.Eq(null, ViewKey(l, l.NotSeen[0]), "layout: a not-seen app is in no phase");
            // The ESP step "Apps" stays in its phase and is called Apps (ESP).
            Item step = Find(s, "esp:step:user:" + V305Data.Sid + ":apps");
            T.Eq(Phases.AccountSetup, ViewKey(l, step), "layout: the ESP step stays in Account setup");
            T.Eq("Apps (ESP)", ExpectedApps.TitleOf(step), "layout: the step is called Apps (ESP)");
            T.Eq("Apps", step.Name, "layout: the saved name is not changed");
            // No intune:apps phase is left: every app has a place.
            T.Check(l.View(Phases.IntuneApps) == null, "layout: no Apps phase when every app has a target phase");
            // A phase holds only counted items: no placeholder, no available app.
            foreach (Phase p in l.Phases) foreach (Item i in p.Items) T.Check(!i.Expected && !AppGroups.Idle(i), "layout: only counted items in " + p.Name);
        }

        static void AfterSetup()
        {
            Session s = V305Data.UserCase();
            AppLayout l = AppPlace.Of(s, Now);
            T.Check(l.AfterSetup.Contains(Find(s, IntuneKeys.App(V305Data.NotesId))), "after: Notes started after Device setup ended");
            T.Check(l.AfterSetup.Contains(Find(s, IntuneKeys.App(V305Data.ZipId))), "after: Zip too");
            T.Check(l.AfterSetup.Contains(Find(s, "store:" + V305Data.WhiteboardPfn)), "after: the whiteboard started after Account setup ended");
            T.Check(!l.AfterSetup.Contains(Find(s, IntuneKeys.App(V305Data.FtpId))), "after: FTP was tracked by the ESP in its phase");
            T.Check(!l.AfterSetup.Contains(Find(s, "msi:" + V305Data.LabelPrinterCode)), "after: the label printer is in its own phase");
            T.Check(!l.AfterSetup.Contains(Find(s, "msi:" + V305Data.AgentMsiCode)), "after: the agent MSI is not after setup");
            // A running phase has no end: nothing is after it.
            Session r = V305Data.Running();
            AppLayout rl = AppPlace.Of(r, Now);
            T.Check(!rl.AfterSetup.Contains(Find(r, "store:" + V305Data.WhiteboardPfn)), "after: Account setup still runs, so the whiteboard is not after it");
            // A placeholder is never after setup.
            Session p = V305Data.Running();
            ExpectedApps.Merge(p, DeviceApps.Set(p), Now, true);
            foreach (Item i in AppPlace.Of(p, Now).AfterSetup) T.Check(!i.Expected, "after: never a placeholder");
        }

        static void Naming()
        {
            // An app whose target phase is missing goes to Apps; with an ESP it is called Other apps.
            Session s = V305Data.UserCase();
            Item x = V305Data.Add(s, IntuneKeys.App("a1000000-0000-4000-8000-0000000000aa"), "Contoso Unknown Target", Kinds.Win32App, Phases.IntuneApps, State.Succeeded, 5, 4);
            s.Rebuild();
            AppLayout l = AppPlace.Of(s, Now);
            T.Eq(Phases.IntuneApps, ViewKey(l, x), "naming: an app with no target is in intune:apps");
            T.Eq("Other apps", l.View(Phases.IntuneApps).Name, "naming: with an ESP the phase is Other apps");
            T.Eq(AppPlace.OtherAppsName, l.View(Phases.IntuneApps).Name, "naming: the constant");
            T.Check(AppPlace.HasEsp(s), "naming: HasEsp");
            // The real phase keeps its name: the session is not changed.
            T.Eq("Apps", s.FindPhase(Phases.IntuneApps).Name, "naming: the session's phase is still Apps");
            // A user app in an ESP session that has no Account setup phase.
            Session d = new Session();
            d.Computer = "PC-SELF-01";
            d.SinceUtc = Now.AddMinutes(-60);
            foreach (string k in new string[] { Phases.DeviceSetup, Phases.IntuneApps })
                d.Phases.Add(new Phase { Key = k, Name = Phases.Name(k), Order = Phases.Order(k) });
            V305Data.Add(d, "dev0", "Contoso dev", Kinds.Policy, Phases.DeviceSetup, State.Succeeded, 40, 30);
            Item u = V305Data.Add(d, IntuneKeys.App(V305Data.FtpId), "Contoso FTP", Kinds.Win32App, Phases.IntuneApps, State.Succeeded, 20, 10);
            u.Set(AppGroups.TargetKey, AppGroups.User);
            d.Rebuild();
            AppLayout dl = AppPlace.Of(d, Now);
            T.Eq(Phases.IntuneApps, ViewKey(dl, u), "naming: a user app without an Account setup phase is not lost");
            T.Eq("Other apps", dl.View(Phases.IntuneApps).Name, "naming: and is in Other apps");
        }

        static void NoEsp()
        {
            Session s = V305Data.NoEsp();
            AppLayout l = AppPlace.Of(s, Now);
            T.Check(!AppPlace.HasEsp(s), "noesp: no ESP");
            T.Eq(1, l.Phases.Count, "noesp: one phase");
            T.Eq("Apps", l.Phases[0].Name, "noesp: it is called Apps, no ESP step to clash with");
            T.Eq(2, l.Phases[0].Items.Count, "noesp: both apps");
            T.Eq(AppGroups.Device, AppPlace.TargetOf(s, Find(s, IntuneKeys.App(V305Data.NotesId))), "noesp: targets are kept");
            T.Eq(AppGroups.User, AppPlace.TargetOf(s, Find(s, IntuneKeys.App(V305Data.ZipId))), "noesp: user target");
            T.Eq(0, l.AfterSetup.Count, "noesp: nothing is after setup");
        }

        static void Duration()
        {
            Session s = V305Data.UserCase();
            AppLayout l = AppPlace.Of(s, Now);
            Phase dev = l.View(Phases.DeviceSetup);
            TimeSpan real = s.FindPhase(Phases.DeviceSetup).Duration(Now).Value;
            T.Eq(real, l.Duration(dev, Now).Value, "duration: Device setup shows the ESP time of its own items");
            T.Check(dev.Duration(Now).Value > real, "duration: the view phase alone would be longer (after-setup apps), so the layout must be used");
            T.Check(l.Duration(dev, Now).Value < TimeSpan.FromHours(1), "duration: not hours");
            T.Eq(null, l.Duration(null, Now), "duration: null phase");
        }

        static void DuplicateStore()
        {
            Session s = V305Data.UserCase();
            // The ESP tracked the same app by its Intune ID; the registry made a store: item named after the PFN.
            Item byId = V305Data.Add(s, "esp:modern:a1000000-0000-4000-8000-0000000000bb", "Contoso Whiteboard", Kinds.StoreApp, Phases.AccountSetup, State.Succeeded, 30, 20);
            byId.Set("ID", "a1000000-0000-4000-8000-0000000000bb");
            byId.Set(AppGroups.TargetKey, AppGroups.User);
            Item reg = Find(s, "store:" + V305Data.WhiteboardPfn);
            reg.Name = V305Data.WhiteboardPfn;
            s.Rebuild();
            AppLayout l = AppPlace.Of(s, Now);
            T.Check(l.Duplicates.ContainsKey(reg), "duplicate: the registry's store item is hidden");
            T.Check(l.Duplicates[reg] == byId, "duplicate: in favour of the item with the Intune ID");
            T.Eq(null, ViewKey(l, reg), "duplicate: it is in no phase");
            T.Check(!l.AfterSetup.Contains(reg), "duplicate: and not after setup");
            T.Eq(Phases.AccountSetup, ViewKey(l, byId), "duplicate: the other item is placed");
            List<ItemFact> facts = ItemFacts.Of(s, byId, Now, null);
            bool also = false;
            foreach (ItemFact f in facts) if (f.Label == "Also seen as" && f.Value.Contains("MDM registry")) also = true;
            T.Check(also, "duplicate: its state is given in the details of the other item");
            // A different app is not hidden.
            Session t = V305Data.UserCase();
            Item other = V305Data.Add(t, "esp:modern:a1000000-0000-4000-8000-0000000000cc", "Fabrikam Sketch", Kinds.StoreApp, Phases.AccountSetup, State.Succeeded, 30, 20);
            other.Set("ID", "a1000000-0000-4000-8000-0000000000cc");
            t.Rebuild();
            T.Eq(0, AppPlace.Of(t, Now).Duplicates.Count, "duplicate: another app's store item stays");
            // microsoft prefix and dots are not significant.
            Session u = new Session();
            u.Phases.Add(new Phase { Key = Phases.AccountSetup, Name = "Account setup", Order = Phases.Order(Phases.AccountSetup) });
            Item a = V305Data.Add(u, "esp:modern:a1000000-0000-4000-8000-0000000000dd", "Windows Terminal", Kinds.StoreApp, Phases.AccountSetup, State.Succeeded, 30, 20);
            a.Set("ID", "a1000000-0000-4000-8000-0000000000dd");
            Item b = V305Data.Add(u, "store:Microsoft.WindowsTerminal_8wekyb3d8bbwe", "Microsoft.WindowsTerminal_8wekyb3d8bbwe", Kinds.StoreApp, Phases.AccountSetup, State.Succeeded, 30, 20);
            u.Rebuild();
            T.Check(AppPlace.Of(u, Now).Duplicates.ContainsKey(b), "duplicate: Microsoft.WindowsTerminal matches Windows Terminal");
        }

        static void Unchanged()
        {
            Session s = V305Data.UserCase();
            ExpectedApps.Merge(s, DeviceApps.Set(s), Now, true);
            string before = V305Data.Json(s);
            int items = s.Items.Count;
            List<int> counts = new List<int>();
            foreach (Phase p in s.Phases) counts.Add(p.Items.Count);
            AppPlace.Of(s, Now);
            WatchGroups.Build(s, Now);
            WatchSummary.Strip(s, Now);
            T.Eq(items, s.Items.Count, "unchanged: no item added or removed");
            for (int k = 0; k < s.Phases.Count; k++) T.Eq(counts[k], s.Phases[k].Items.Count, "unchanged: phase " + s.Phases[k].Key + " keeps its items");
            T.Eq(before, V305Data.Json(s), "unchanged: the session is the same");
            T.Eq("Account setup", s.FindPhase(Phases.AccountSetup).Name, "unchanged: phase names");
        }
    }
}
