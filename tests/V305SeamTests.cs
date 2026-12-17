namespace TrackVice.Tests
{
    using System;

    // The Step 0 seams of 3.0.5: the saved Assigned list, the Obs line, and the stubs the packages build on.
    public static class V305SeamTests
    {
        public static void Run()
        {
            RoundTrip();
            OldJson();
            UnknownMember();
            UpsertRules();
            SanitizeCaps();
            TrackerLine();
            Stubs();
        }

        static void RoundTrip()
        {
            Session s = V305Data.UserCase();
            Session b = Session.FromJson(V305Data.Json(s));
            T.Eq(s.Assigned.Count, b.Assigned.Count, "Assigned survives a round trip");
            AssignedApp a = b.Assigned[0];
            T.Eq(V305Data.NotesId, a.Id, "Id kept");
            T.Eq(AppGroups.Device, a.Target, "Target kept");
            T.Eq(AssignedSources.Ime, a.Source, "Source kept");
            T.Check(a.SeenUtc > DateTime.MinValue, "SeenUtc kept");
            T.Eq(IntuneKeys.App(V305Data.NotesId), a.ItemKey, "Ime item key");
            T.Eq("msi:" + V305Data.LabelPrinterCode, b.Assigned.Find(delegate (AssignedApp x) { return x.Kind == Kinds.MsiApp; }).ItemKey, "Mdm msi item key");
            T.Eq("store:" + V305Data.WhiteboardPfn, b.Assigned.Find(delegate (AssignedApp x) { return x.Kind == Kinds.StoreApp; }).ItemKey, "Mdm store item key");
        }

        static void OldJson()
        {
            string json = V305Data.Json(V305Data.OldAgent());
            T.Check(json.IndexOf("\"Assigned\":[]", StringComparison.Ordinal) >= 0, "sanity: old data writes an empty list");
            string cut = json.Replace("\"Assigned\":[],", "").Replace(",\"Assigned\":[]", "");
            T.Check(cut.IndexOf("\"Assigned\"", StringComparison.Ordinal) < 0, "sanity: member removed");
            Session b = Session.FromJson(cut);
            T.Check(b.Assigned != null && b.Assigned.Count == 0, "JSON without Assigned loads with an empty list");
        }

        static void UnknownMember()
        {
            string json = V305Data.WithUnknownMember(V305Data.Json(V305Data.UserCase()));
            Session b = Session.FromJson(json);
            T.Eq(V305Data.UserCase().Assigned.Count, b.Assigned.Count, "JSON with an unknown member loads and keeps Assigned");
        }

        static void UpsertRules()
        {
            Session s = new Session();
            AssignedApp a = V305Data.Ime("id1", "One", AppGroups.Device, AppGroups.Required, 30);
            T.Check(s.Upsert(a), "new record changes");
            T.Check(!s.Upsert(V305Data.Ime("ID1", "One", AppGroups.Device, AppGroups.Required, 30)), "same record, same time: no change (key ignores case)");
            T.Check(s.Upsert(V305Data.Ime("id1", "One", AppGroups.Device, AppGroups.Required, 10)), "newer SeenUtc changes");
            T.Eq(Now(-10), s.Assigned[0].SeenUtc, "SeenUtc is the newest");
            T.Check(!s.Upsert(V305Data.Ime("id1", "One", AppGroups.Device, AppGroups.Required, 50)), "older SeenUtc does not change");
            T.Eq(Now(-10), s.Assigned[0].SeenUtc, "SeenUtc not moved back");
            T.Check(s.Upsert(V305Data.Ime("id1", "One v2", AppGroups.Device, AppGroups.Required, 10)), "new name changes");
            T.Check(s.Upsert(V305Data.Ime("id1", "", AppGroups.Device, AppGroups.Available, 10)), "intent change counts");
            T.Eq("One v2", s.Assigned[0].Name, "empty name keeps the old name");
            s.Upsert(V305Data.Ime("id1", "One", AppGroups.User, AppGroups.Required, 10));
            T.Eq(2, s.Assigned.Count, "another Target is another record");
            T.Check(!s.Upsert(null), "null is refused");
            T.Check(!s.Upsert(new AssignedApp()), "empty Id is refused");
            Session m = new Session();
            for (int n = 0; n < Session.MaxAssigned + 5; n++) m.Upsert(V305Data.Ime("app" + n, "A", AppGroups.Device, AppGroups.Required, 1));
            T.Eq(Session.MaxAssigned, m.Assigned.Count, "Upsert stops at MaxAssigned");
        }

        static DateTime Now(int minutes) { return V305Data.Now.AddMinutes(minutes); }

        static void SanitizeCaps()
        {
            Session s = new Session();
            s.Assigned.Add(null);
            s.Assigned.Add(new AssignedApp { Id = "", Name = "no id" });
            s.Assigned.Add(new AssignedApp { Id = "ok", Name = new string('x', 5000), Kind = new string('k', 500), Source = AssignedSources.Ime, SeenUtc = DateTime.MaxValue });
            Session b = Session.FromJson(s.ToJson().Replace("[null,", "[null,"));
            T.Eq(1, b.Assigned.Count, "null and empty-Id entries are dropped");
            T.Check(b.Assigned[0].Name.Length <= Session.MaxName, "Name is capped");
            T.Check(b.Assigned[0].Kind.Length <= 64, "Kind is capped to 64");
            T.Check(b.Assigned[0].SeenUtc < DateTime.MaxValue, "SeenUtc is made sane");
        }

        static void TrackerLine()
        {
            Tracker t = new Tracker(new Session());
            Obs o = new Obs();
            o.TimeUtc = V305Data.Now;
            o.Source = "test";
            o.ItemKey = "intune:zzz";
            o.OnlyIfExists = true;
            o.Assigned = V305Data.Ime("zzz", "Contoso Zed", AppGroups.Device, AppGroups.Required, 1);
            int before = t.Changes;
            t.Apply(o);
            T.Eq(1, t.S.Assigned.Count, "an OnlyIfExists observation still keeps its Assigned record");
            T.Check(t.Changes > before, "a new record counts as a change");
            T.Eq(0, t.S.Items.Count, "and makes no item");
        }

        static void Stubs()
        {
            Session s = V305Data.UserCase();
            AppLayout l = AppPlace.Of(s, V305Data.Now);
            T.Check(l.Phases.Count > 0, "the stub layout holds the real phases");
            T.Eq(AppGroups.Target(s.Items[0]), AppPlace.TargetOf(s, s.Items[0]), "stub TargetOf = AppGroups.Target");
            T.Check(!DeviceApps.Known(s), "stub Known is false");
            T.Check(DeviceApps.Set(s) == null, "stub Set is null");
            T.Check(!ExpectedApps.NotSeen(s.Items[0]), "NotSeen false on a real item");
            T.Eq(AppGroups.Group(s.Items[0]), AppGroups.Group(l, s.Items[0]), "stub Group(layout, item) = Group(item)");
            T.Eq("Apps (ESP)", AppPlace.AppsStepName, "name constant");
        }
    }
}
