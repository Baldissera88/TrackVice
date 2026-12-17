namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;

    // 3.0.5 Package A: AppGroups.Group(layout, item), the classic list's groups, follow the same layout as the new Watch page.
    public static class V305ClassicGroupTests
    {
        static readonly DateTime Now = V305Data.Now;

        public static void Run()
        {
            Cases();
            Running();
            Rest();
            Fallbacks();
        }

        static string G(Session s, AppLayout l, string key)
        {
            Item i = s.Find(key);
            T.Check(i != null, "item exists: " + key);
            return AppGroups.Group(l, i);
        }

        static void Cases()
        {
            Session s = V305Data.UserCase();
            ExpectedApps.Merge(s, DeviceApps.Set(s), Now, true);
            AppLayout l = AppPlace.Of(s, Now);
            T.Eq(AppGroups.DeviceAfter, G(s, l, IntuneKeys.App(V305Data.NotesId)), "classic: a device app that installed after Device setup");
            T.Eq(AppGroups.DeviceAfter, G(s, l, IntuneKeys.App(V305Data.ZipId)), "classic: same for Zip");
            T.Eq(AppGroups.AccountWaits, G(s, l, IntuneKeys.App(V305Data.FtpId)), "classic: a user app of Account setup");
            T.Eq(AppGroups.AccountWaits, G(s, l, IntuneKeys.App(V305Data.ShotId)), "classic: same for the screenshot app");
            T.Eq(AppGroups.DeviceWaits, G(s, l, "msi:" + V305Data.AgentMsiCode), "classic: the IME agent MSI is Device setup");
            T.Eq(AppGroups.DeviceWaits, G(s, l, "msi:" + V305Data.LabelPrinterCode), "classic: the MSI LOB is Device setup");
            T.Eq(AppGroups.UserAfter, G(s, l, "store:" + V305Data.WhiteboardPfn), "classic: the user's store app after setup");
            T.Eq(AppGroups.InCompanyPortal, G(s, l, IntuneKeys.App(V305Data.TrainingId)), "classic: Available");
            Item ph = null;
            foreach (Item i in s.Items) if (i.Expected) ph = i;
            T.Eq(AppGroups.NotOnDevice, AppGroups.Group(l, ph), "classic: required, not seen");
            T.Eq("Not on the device", AppGroups.NotOnDevice, "classic: the words");
            T.Eq("Other apps", AppGroups.OtherApps, "classic: the words 2");
            // A device-tracked Win32 app in Device setup, not after.
            Session d = V305Data.UserCase();
            Item early = V305Data.Add(d, IntuneKeys.App("a1000000-0000-4000-8000-0000000000b1"), "Contoso Early", Kinds.Win32App, Phases.DeviceSetup, State.Succeeded, 60, 50);
            early.Set(AppGroups.TargetKey, AppGroups.Device);
            d.Rebuild();
            T.Eq(AppGroups.DeviceWaits, AppGroups.Group(AppPlace.Of(d, Now), early), "classic: a device app the ESP tracked in Device setup");
            // Order lists every group once, in the plan's order.
            string[] want = { AppGroups.DeviceWaits, AppGroups.AccountWaits, AppGroups.DeviceAfter, AppGroups.UserAfter, AppGroups.OtherApps, AppGroups.ExpectedApps, AppGroups.NotOnDevice, AppGroups.InCompanyPortal, AppGroups.Dependencies, AppGroups.Uninstalls };
            T.Eq(string.Join("|", want), string.Join("|", AppGroups.Order), "classic: the order of the groups");
        }

        static void Running()
        {
            Session s = V305Data.Running();
            ExpectedApps.Merge(s, DeviceApps.Set(s), Now, true);
            AppLayout l = AppPlace.Of(s, Now);
            Item ph = null;
            foreach (Item i in s.Items) if (i.Expected) ph = i;
            T.Eq(AppGroups.ExpectedApps, AppGroups.Group(l, ph), "running: not on the device yet");
            T.Eq(AppGroups.AccountWaits, G(s, l, IntuneKeys.App(V305Data.FtpId)), "running: the running app is in its phase's group");
        }

        static void Rest()
        {
            // Dependencies and removals, in Apps, are what they were.
            Session s = V305Data.UserCase();
            Item dep = V305Data.Add(s, IntuneKeys.App("a1000000-0000-4000-8000-0000000000c1"), "Contoso Runtime", Kinds.Win32App, Phases.IntuneApps, State.Succeeded, 30, 25);
            dep.Set(AppGroups.AssignmentKey, "Not targeted (dependency)");
            Item un = V305Data.Add(s, IntuneKeys.App("a1000000-0000-4000-8000-0000000000c2"), "Contoso Old Tool", Kinds.Win32App, Phases.IntuneApps, State.Succeeded, 30, 25);
            un.Set(AppGroups.AssignmentKey, "Uninstall");
            Item other = V305Data.Add(s, IntuneKeys.App("a1000000-0000-4000-8000-0000000000c3"), "Contoso Lone", Kinds.Win32App, Phases.IntuneApps, State.Succeeded, 30, 25);
            s.Rebuild();
            AppLayout l = AppPlace.Of(s, Now);
            T.Eq(AppGroups.Dependencies, AppGroups.Group(l, dep), "rest: dependency");
            T.Eq(AppGroups.Uninstalls, AppGroups.Group(l, un), "rest: uninstall");
            T.Eq(AppGroups.OtherApps, AppGroups.Group(l, other), "rest: an app whose target nobody knows is in Other apps");
            // Known target but the target's phase is missing: after the ESP.
            Session d = new Session();
            foreach (string k in new string[] { Phases.DeviceSetup, Phases.IntuneApps })
                d.Phases.Add(new Phase { Key = k, Name = Phases.Name(k), Order = Phases.Order(k) });
            V305Data.Add(d, "dev1", "Contoso dev 1", Kinds.Policy, Phases.DeviceSetup, State.Succeeded, 40, 30);
            Item u = V305Data.Add(d, IntuneKeys.App(V305Data.FtpId), "Contoso FTP", Kinds.Win32App, Phases.IntuneApps, State.Succeeded, 20, 10);
            u.Set(AppGroups.TargetKey, AppGroups.User);
            d.Rebuild();
            T.Eq(AppGroups.UserAfter, AppGroups.Group(AppPlace.Of(d, Now), u), "rest: a user app with no Account setup phase");
            // An app the ESP tracked in a phase keeps it, whatever its assignment words say.
            Session e = V305Data.UserCase();
            e.Find(IntuneKeys.App(V305Data.FtpId)).Set(AppGroups.AssignmentKey, "Not targeted (dependency)");
            T.Eq(AppGroups.AccountWaits, AppGroups.Group(AppPlace.Of(e, Now), e.Find(IntuneKeys.App(V305Data.FtpId))), "rest: an ESP-tracked dependency stays with its phase");
        }

        static void Fallbacks()
        {
            Session s = V305Data.UserCase();
            Item notes = s.Find(IntuneKeys.App(V305Data.NotesId));
            T.Eq(AppGroups.Group(notes), AppGroups.Group(null, notes), "fallback: no layout: the old rule");
            T.Eq(null, AppGroups.Group(AppPlace.Of(s, Now), null), "fallback: no item");
            T.Eq(null, AppGroups.Group(AppPlace.Of(s, Now), s.Find("esp:step:user:" + V305Data.Sid + ":apps")), "fallback: an ESP step is no app");
            Item policy = null;
            foreach (Item i in s.Items) if (i.Kind == Kinds.Policy) { policy = i; break; }
            T.Eq(null, AppGroups.Group(AppPlace.Of(s, Now), policy), "fallback: a policy is no app");
            T.Eq(AppGroups.Group(notes), AppGroups.Group(new AppLayout(), notes), "fallback: an item the layout does not know uses the old rule");
        }
    }
}
