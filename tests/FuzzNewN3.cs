namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.Text;

    // Hostile input for the code of branch n3/n4: the status line a device writes for Intune, the receiver's listing,
    // metadata and links, and the saved state of Set up a customer.
    public static partial class FuzzTests
    {
        static void NewN3()
        {
            DeviceStatus seed = new DeviceStatus();
            seed.TimeUtc = new DateTime(2026, 11, 28, 21, 40, 0, DateTimeKind.Utc);
            seed.Parts = "SRN";
            for (int k = 0; k < 6; k++)
            {
                StatusItem it = new StatusItem();
                it.Id = new Guid(k + 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11);
                it.Scope = "duos"[k % 4];
                it.State = k % 3 == 0 ? State.Failed : k % 3 == 1 ? State.Installing : State.Succeeded;
                if (it.State == State.Failed) it.Code = -2147024891;
                seed.Items.Add(it);
                if (it.Scope == 'd') seed.DeviceApps.Add(it.State);
            }
            string line = StatusFormat.Encode(seed);
            Fuzz.Run("intune status line", 4000, null, delegate (FuzzRng r, int i)
            {
                string text = r.Chance(85) ? Fuzz.Mutate(r, line) : Fuzz.NastyText(r);
                string problem;
                DeviceStatus st = StatusFormat.Decode(text, out problem);
                if (st == null) return problem == null ? "no status and no reason" : null;
                if (st.Items.Count > StatusFormat.MaxItems) return st.Items.Count + " items";
                if (st.TimeUtc.Year < 2020 || st.TimeUtc.Year > 2100) return "the time " + st.TimeUtc;
                foreach (StatusCounts c in new StatusCounts[] { st.DeviceApps, st.UserApps, st.OtherApps, st.Scripts })
                    if (c.Done < 0 || c.Running < 0 || c.Waiting < 0 || c.Failed < 0 || c.Total > 4 * (StatusFormat.MaxCount + StatusFormat.MaxItems)) return "counts " + c.Total;
                // What is read is written again as the same status.
                DeviceStatus again = StatusFormat.Decode(StatusFormat.Encode(st));
                if (again == null || again.Items.Count > st.Items.Count) return "a status that does not survive writing it again";
                return null;
            });

            string listing = "[{\"name\":\"PC1-20261128080000.json.gz\",\"type\":\"file\",\"mtime\":\"Sat, 28 Nov 2026 11:58:00 GMT\",\"size\":4312},"
                + "{\"name\":\"PC1-20261128080000.json.gz.meta\",\"type\":\"file\",\"mtime\":\"Sat, 28 Nov 2026 11:58:00 GMT\",\"size\":120},{\"name\":\"sub\",\"type\":\"directory\"}]";
            Fuzz.Run("receiver listing", 3000, new Type[] { typeof(StoreException) }, delegate (FuzzRng r, int i)
            {
                string json = r.Chance(85) ? Fuzz.Mutate(r, listing) : Fuzz.NastyText(r) ?? "";
                List<StoreEntry> l = ReceiverStore.ParseListing(Encoding.UTF8.GetBytes(json), r.Chance(50) ? "sessions" : "logs");
                foreach (StoreEntry e in l)
                {
                    if (!TrackVice.Stores.SafeName(e.Name)) return "an unsafe name " + Fuzz.Show(e.Name);
                    foreach (string part in e.Name.Split('/', '\\')) if (part == "." || part == "..") return "a name that climbs: " + Fuzz.Show(e.Name);
                    if (e.Size < 0) return "a negative size";
                    RemoteDeployment d = AgentData.ToDeployment(e, Now);
                    string why = Shown("receiver", d);
                    if (why != null) return why;
                }
                return null;
            });

            string meta = "computer=PC1\nkind=Autopilot\nprofile=Contoso%20standard\nitems=12\ndone=7\nuser=anna%40contoso.com\n";
            Fuzz.Run("receiver meta", 3000, null, delegate (FuzzRng r, int i)
            {
                string text = r.Chance(85) ? Fuzz.Mutate(r, meta) : Fuzz.NastyText(r) ?? "";
                Dictionary<string, string> d = ReceiverStore.ParseMeta(Encoding.UTF8.GetBytes(text));
                if (d.Count > 64) return d.Count + " values";
                StoreEntry e = new StoreEntry();
                e.Name = "sessions/PC1.json.gz";
                foreach (KeyValuePair<string, string> kv in d) e.Meta[kv.Key] = kv.Value;
                return Shown("receiver meta", AgentData.ToDeployment(e, Now));
            });

            string link = "https://receiver.contoso.com/contoso-tv?tvr=1&sig=" + new string('A', 43);
            Fuzz.Run("receiver link", 5000, null, delegate (FuzzRng r, int i)
            {
                string l = r.Chance(80) ? Fuzz.Mutate(r, link) : r.Pick(Fuzz.Nasty);
                if (l == null || ReceiverStore.LinkProblem(l) != null) return null;
                ReceiverStore st = new ReceiverStore(l, null);
                string url = st.UrlOf("sessions/PC1.json.gz");
                Uri u = new Uri(url), base0 = new Uri(l.Trim());
                if (u.Scheme != "https" || u.Host != base0.Host || u.Port != base0.Port || u.UserInfo.Length > 0) return "the token goes to " + Fuzz.Show(url);
                if (!u.AbsolutePath.EndsWith("/sessions/PC1.json.gz", StringComparison.Ordinal) || u.AbsolutePath.Split('/').Length != 4) return "a file outside the folder: " + Fuzz.Show(url);
                return null;
            });

            SetupWizardState s0 = new SetupWizardState();
            s0.Destination = SetupDestinations.Share;
            s0.Customer = "Contoso";
            s0.Share = "\\\\fs01\\trackvice$";
            s0.Note(SetupWizard.Customer, "Customer Contoso", "Added.", "https://intune.microsoft.com/#view/x", false);
            string state = s0.Text();
            Fuzz.Run("wizard state", 2000, null, delegate (FuzzRng r, int i)
            {
                SetupWizardState s = SetupWizardState.Parse(r.Chance(85) ? Fuzz.Mutate(r, state) : Fuzz.NastyText(r));
                if (s == null) return "no state";
                foreach (SetupMade m in s.Made)
                    if (m.Link.Length > 0 && !LaunchGuard.IsWebLink(m.Link)) return "a link TrackVice would not open: " + Fuzz.Show(m.Link);
                if (s.Destination.Length > 0 && SetupDestinations.Find(s.Destination) == null) return "a destination that is gone";
                s.Text();
                return null;
            });

            // The statuses read back through a hostile Graph: the remediation list, its script and the run states.
            DateTime now = DateTime.UtcNow;
            Fuzz.Run("intune status read", 300, new Type[] { typeof(GraphException) }, delegate (FuzzRng r, int i)
            {
                HostileGraph g = new HostileGraph(new DemoGraph(now), r);
                StatusReadResult res = IntuneStatusReader.Read(g, now, i % 2 == 0 ? DemoGraph.StatusScriptId : null);
                if (res.ScriptId != null && !GraphClient.IsGuid(res.ScriptId)) return "a remediation ID that is not one: " + Fuzz.Show(res.ScriptId);
                if (res.Problem != null) { string why = Text("status problem", res.Problem, 4096, false); if (why != null) return why; }
                foreach (StatusRecord rec in res.Records)
                {
                    if (rec.WhenUtc > now) return "a status from the future";
                    foreach (string s in new string[] { rec.Device, rec.Serial, rec.User, rec.Os })
                    {
                        string why = Text("status device field", s, 512, false);
                        if (why != null) return why;
                    }
                    if (rec.Status == null || rec.Status.Items.Count > StatusFormat.MaxItems) return "a status that is not one";
                }
                return g.Refused == null ? null : "the token went to " + Fuzz.Show(g.Refused);
            });
        }
    }
}
