namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;

    // Names for sessions the agent uploaded, read with the Intune sign-in the window already has, with a made-up
    // tenant behind a fake Graph.
    public static class AgentNamesTests
    {
        const string Script = "bd9d626e-1a2b-4c3d-8e4f-5a6b7c8d9e0f", Rem = "3d8b4e5f-6071-4c8d-8e9f-1a2b3c4d5e6f", App = "1b6f2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c4d";
        const string NewScript = "c0ffee00-1111-4222-8333-444455556666";
        static readonly DateTime Now = new DateTime(2026, 12, 14, 9, 0, 0, DateTimeKind.Utc);

        sealed class FakeGraph : IGraph
        {
            public readonly Dictionary<string, string> Answers = new Dictionary<string, string>();
            public readonly Dictionary<string, int> Refuse = new Dictionary<string, int>();
            public readonly List<string> Asked = new List<string>();

            public Dictionary<string, object> Post(string url, string body) { throw new GraphException("POST is not expected here."); }
            public Dictionary<string, object> Get(string url)
            {
                Asked.Add(url);
                foreach (KeyValuePair<string, int> r in Refuse) if (url.StartsWith(r.Key, StringComparison.Ordinal)) throw new GraphException("Refused.", r.Value);
                string best = null;
                foreach (string k in Answers.Keys) if (url.StartsWith(k, StringComparison.Ordinal) && (best == null || k.Length > best.Length)) best = k;
                if (best == null) throw new GraphException("Access denied.", 403);
                return (Dictionary<string, object>)ImeJson.Parse(Answers[best]);
            }
        }

        static string Item(string id, string name)
        {
            return "{\"id\":\"" + id + "\",\"displayName\":" + SetupJson.Write(name) + "}";
        }

        static FakeGraph Tenant()
        {
            FakeGraph g = new FakeGraph();
            g.Answers[IntuneNames.ScriptsUrl] = "{\"value\":[" + Item(Script.ToUpperInvariant(), "Contoso - Set time zone") + "," + Item("not-a-guid", "Odd") + "]}";
            g.Answers[IntuneLookup.RemediationsUrl] = "{\"value\":[" + Item(Rem, "Clear the Teams cache") + "]}";
            g.Answers[IntuneLookup.AppsUrl] = "{\"value\":[" + Item(App, "Contoso VPN") + "]}";
            return g;
        }

        public static void Run()
        {
            Possible();
            Reads();
            RefusedKind();
            CleanText();
            Applied();
            Timing();
            Cache();
            WindowRules();
        }

        static void Possible()
        {
            LookupChoice c = AgentNames.Possible(GraphClient.Scope);
            T.Check(!c.Any, "a sign-in with only the device permission reads no names");
            c = AgentNames.Possible(GraphClient.Scope + " " + GraphClient.ScriptScope);
            T.Check(c.Scripts && c.Remediations && !c.Apps && !c.Profiles, "the script permission reads script and remediation names");
            c = AgentNames.Possible(GraphClient.Scope + " " + LookupChoice.AppScope + " " + LookupChoice.ConfigScope);
            T.Check(c.Apps && !c.Scripts && !c.Profiles, "the app permission reads app names, and configuration profiles are never read for this");
            T.Check(!AgentNames.Possible(GraphClient.ScriptScope + "x").Scripts, "a scope is matched whole");
            T.Check(!AgentNames.Possible(null).Any, "no scopes, nothing");
        }

        static LookupChoice All()
        {
            LookupChoice c = new LookupChoice();
            c.Scripts = c.Remediations = c.Apps = true;
            return c;
        }

        static void Reads()
        {
            FakeGraph g = Tenant();
            AgentNameRead r = AgentNames.Read(g, All());
            T.Eq(3, g.Asked.Count, "one read per kind");
            T.Eq("Contoso - Set time zone", r.ByKey[MdmWatch.ScriptKey(Script)], "a script is keyed as the device keys it, whatever the case of its ID");
            T.Eq("Clear the Teams cache", r.ByKey[RemediationKeys.Key(Rem)], "a remediation");
            T.Eq("Contoso VPN", r.ByKey[IntuneKeys.App(App)], "an app");
            T.Eq(3, r.ByKey.Count, "an ID that is not a GUID is left out");
            T.Eq(0, r.Problems.Count, "no problems");
            Dictionary<string, string> ids = AgentNames.ById(r.ByKey);
            T.Eq("Contoso - Set time zone", ids[Script], "ID to name");
            string kind;
            T.Eq(Script, AgentNames.IdOf(MdmWatch.ScriptKey(Script), out kind), "the ID of a key");
            T.Eq(AgentNames.Scripts, kind, "and its kind");
            T.Check(AgentNames.IdOf("sccm:ABC00012", out kind) == null && kind == null, "another key has no ID");
            T.Check(AgentNames.IdOf("script:short", out kind) == null, "a key without a GUID has no ID");
        }

        static void RefusedKind()
        {
            FakeGraph g = Tenant();
            g.Refuse[IntuneLookup.AppsUrl] = 403;
            g.Refuse[IntuneLookup.RemediationsUrl] = 503;
            AgentNameRead r = AgentNames.Read(g, All());
            T.Eq(1, r.ByKey.Count, "a refused kind is left out, the others still come");
            T.Eq(2, r.Problems.Count, "both failures are said");
            T.Check(r.Refused.Contains(AgentNames.Apps) && !r.Refused.Contains(AgentNames.Remediations), "only a 403 counts as refused");
            T.Check(r.Problems[1].Contains("access denied"), "a 403 says what is missing: " + r.Problems[1]);
            AgentNameRead none = AgentNames.Read(g, null);
            T.Eq(0, none.ByKey.Count, "no choice, no read");
        }

        static void CleanText()
        {
            T.Eq("Line one line two", AgentNames.Clean("Line one\r\nline two"), "one line");
            T.Check(AgentNames.Clean("   ") == null && AgentNames.Clean(null) == null, "an empty name is no name");
            string bidi = AgentNames.Clean("Contoso\u202Eexe.txt");
            T.Check(bidi != null && bidi.IndexOf('\u202E') < 0, "a direction override is taken out");
            T.Check(AgentNames.Clean(new string('a', 5000)).Length <= AgentNames.MaxName, "a long name is capped");
            T.Eq("<b>Contoso</b> & \"x\"", AgentNames.Clean("<b>Contoso</b> & \"x\""), "markup stays plain text: the window draws it as text");
            FakeGraph g = new FakeGraph();
            g.Answers[IntuneNames.ScriptsUrl] = "{\"value\":[" + Item(Script, "\u0007\u0008") + "]}";
            LookupChoice c = new LookupChoice();
            c.Scripts = true;
            T.Eq(0, AgentNames.Read(g, c).ByKey.Count, "a name of control characters only is left out");
        }

        static Obs ScriptObs(string id)
        {
            Obs o = new Obs();
            o.TimeUtc = Now;
            o.Source = "IME registry";
            o.ItemKey = MdmWatch.ScriptKey(id);
            o.ItemName = MdmWatch.ScriptName(id);
            o.WeakName = true;
            o.ItemKind = Kinds.Script;
            o.Origin = Origins.Intune;
            o.PhaseKey = Phases.Scripts;
            o.State = State.Succeeded;
            o.AddInfo("ID", id);
            return o;
        }

        static Obs RemObs(string id)
        {
            Obs o = RemediationKeys.New(Now, "IME registry", id);
            o.State = State.Succeeded;
            return o;
        }

        static void Applied()
        {
            Engine dev = Engine.ForDemo("autopilot");
            Batch b = new Batch();
            b.Obs.Add(ScriptObs(Script));
            b.Obs.Add(ScriptObs(NewScript));
            b.Obs.Add(RemObs(Rem));
            dev.Apply(b);
            Item s = dev.S.Find(MdmWatch.ScriptKey(Script));
            T.Eq("Platform script bd9d626e", s.Name, "a script shows the start of its ID until its name is known");
            T.Check(AgentNames.Unknown(dev.S, new Dictionary<string, string>()), "the session has IDs without names");
            AgentNameRead r = AgentNames.Read(Tenant(), All());
            T.Eq(2, dev.AddNames(AgentNames.ById(r.ByKey)), "the script and the remediation get their names");
            T.Eq("Contoso - Set time zone", dev.S.Find(MdmWatch.ScriptKey(Script)).Name, "the script's name");
            T.Eq("Clear the Teams cache", dev.S.Find(RemediationKeys.Key(Rem)).Name, "the remediation's name");
            T.Eq(Script, dev.S.Find(MdmWatch.ScriptKey(Script)).Get("ID"), "the ID stays in the details");
            T.Eq("Platform script c0ffee00", dev.S.Find(MdmWatch.ScriptKey(NewScript)).Name, "a script Intune did not name keeps its ID");
            T.Check(AgentNames.Unknown(dev.S, r.ByKey), "and still counts as unknown");
            // A new upload from the agent replaces the session: the names stay.
            Session again = new Session();
            new Tracker(again).ApplyAll(new List<Obs> { ScriptObs(Script) });
            Batch up = new Batch();
            up.Replace = again;
            dev.Apply(up);
            T.Eq("Contoso - Set time zone", dev.S.Find(MdmWatch.ScriptKey(Script)).Name, "a new upload keeps the name");

            // An item with a real name of its own is not renamed.
            Engine other = Engine.ForDemo("autopilot");
            Batch nb = new Batch();
            Obs named = ScriptObs(Script);
            named.ItemName = "Set the time zone (from the log)";
            named.WeakName = false;
            nb.Obs.Add(named);
            other.Apply(nb);
            other.AddNames(AgentNames.ById(r.ByKey));
            T.Eq("Set the time zone (from the log)", other.S.Find(MdmWatch.ScriptKey(Script)).Name, "a name the device knew is kept");
        }

        static void Timing()
        {
            T.Check(AgentNames.Due(Now, DateTime.MinValue, DateTime.MinValue, false), "never read: due");
            T.Check(!AgentNames.Due(Now, Now.AddHours(-1), Now.AddHours(-1), false), "read an hour ago and nothing unknown: not due");
            T.Check(AgentNames.Due(Now, Now.AddHours(-1), Now.AddHours(-1), true), "an unknown ID asks again");
            T.Check(!AgentNames.Due(Now, Now.AddHours(-1), Now.AddMinutes(-5), true), "but not more often than every 15 minutes");
            T.Check(AgentNames.Due(Now, Now.AddHours(-13), Now.AddHours(-13), false), "names older than 12 hours are read again");
            T.Check(!AgentNames.Due(Now, DateTime.MinValue, Now.AddMinutes(-1), false), "a failed read is not tried again at once");
        }

        static string Folder()
        {
            string f = Path.Combine(Path.GetTempPath(), "tv-agentnames-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(f);
            return f;
        }

        static void Cache()
        {
            string folder = Folder();
            try
            {
                AgentNameCache c = new AgentNameCache(folder);
                LookupChoice all = All();
                Session s = new Session();
                new Tracker(s).ApplyAll(new List<Obs> { ScriptObs(Script) });
                LookupChoice go = c.Start("Contoso", all, s, Now);
                T.Check(go != null && go.Scripts && go.Apps, "the first read starts");
                T.Check(c.Start("Contoso", all, s, Now) == null, "one read at a time per customer");
                T.Check(c.Start("Fabrikam", all, s, Now) != null, "another customer reads on its own");
                T.Check(c.Start("Contoso", null, s, Now) == null, "nothing to read without a permission");
                AgentNameRead r = AgentNames.Read(Tenant(), go);
                r.Refused.Add(AgentNames.Apps);
                Dictionary<string, string> changed = c.Store("Contoso", r, Now);
                T.Eq(3, changed.Count, "the new names are returned");
                T.Eq(0, c.Store("Contoso", r, Now).Count, "the same names again change nothing");
                T.Eq(Now, c.ReadUtc("Contoso"), "when they were read");
                T.Check(c.Start("Contoso", all, s, Now.AddMinutes(20)) == null, "names just read and nothing unknown: no read");
                Session s2 = new Session();
                new Tracker(s2).ApplyAll(new List<Obs> { ScriptObs(NewScript) });
                LookupChoice again = c.Start("Contoso", all, s2, Now.AddMinutes(20));
                T.Check(again != null && again.Scripts && !again.Apps, "an unknown ID reads again, without the kind Intune refused");
                c.Failed("Contoso");
                T.Check(c.Start("Contoso", all, s2, Now.AddMinutes(21)) == null, "after a failed read it waits");

                // Kept on disk: another window has them at once, without Graph.
                AgentNameCache later = new AgentNameCache(folder);
                T.Eq("Contoso - Set time zone", later.Get("Contoso")[MdmWatch.ScriptKey(Script)], "the names are kept on this PC");
                T.Eq(0, later.Get("Fabrikam").Count, "per customer");
                T.Check(later.ReadUtc("Contoso") > Now.AddMinutes(-1), "with when they were read");
                T.Check(AgentNameCache.FileKey("Contoso") != "Contoso", "apart from the names of Names from Intune");
                later.Forget("Contoso");
                T.Eq(0, new AgentNameCache(folder).Get("Contoso").Count, "Sign out deletes them");

                // A read that ends after Sign out or Offboard forgot the customer does not write the file again.
                AgentNameCache busy = new AgentNameCache(folder);
                LookupChoice started = busy.Start("Northwind", all, s, Now);
                T.Check(started != null, "a read starts");
                busy.Forget("Northwind");
                T.Eq(0, busy.Store("Northwind", AgentNames.Read(Tenant(), started), Now).Count, "a read of a forgotten customer is dropped");
                T.Eq(0, new AgentNameCache(folder).Get("Northwind").Count, "and no file comes back");
                busy.Start("Northwind", all, s, Now);
                busy.Clear();
                busy.Store("Northwind", AgentNames.Read(Tenant(), started), Now);
                T.Eq(0, new AgentNameCache(folder).Get("Northwind").Count, "nor after Delete kept names");
                T.Eq(0, busy.Store("Adatum", AgentNames.Read(Tenant(), started), Now).Count, "a read never started is not kept");

                // The customer of an agent session, as the caches key it.
                T.Eq("Default", AgentNames.SessionCustomer(null), "no customer is Default");
                T.Check(AgentNames.SameCustomer(" contoso", "Contoso"), "the same customer in another case");
                T.Check(!AgentNames.SameCustomer("Fabrikam", "Contoso"), "another customer");

                // A changed file is read as text: odd lines and keys that are not item keys are left out.
                File.WriteAllText(Path.Combine(folder, "x.txt"), "x");
                new NameCache(folder).Save(AgentNameCache.FileKey("Adatum"), new Dictionary<string, string> { { "script:" + Script, "Ok" }, { "C:\\evil", "No" }, { "script:nope", "No" } }, Now);
                Dictionary<string, string> got = new AgentNameCache(folder).Get("Adatum");
                T.Eq(1, got.Count, "only item keys with a GUID are taken from the file");
            }
            finally
            {
                try { Directory.Delete(folder, true); } catch (Exception) { }
            }
        }

        // The window reads in the background with the sign-in it has, and never signs in for this.
        static void WindowRules()
        {
            string ui = LayoutTests.Src("src/Ui.AgentNames.cs");
            T.Check(ui.Contains("ThreadPool.QueueUserWorkItem"), "names are read off the UI thread");
            T.Check(!ui.Contains("RemoteDialog") && !ui.Contains("SignIn("), "no sign-in is started for names");
            T.Check(ui.Contains("AgentNames.Possible(g.Scopes)"), "only what the sign-in already allows");
            T.Check(ui.Contains("!AgentNames.SameCustomer(customer, IntuneKey) || e != engine"), "names that come late are not put on another customer's device");
            T.Check(ui.Contains("string customer = AgentCustomer;") && ui.Contains("!g.SignedIn || !AgentNames.SameCustomer(customer, IntuneKey)"), "a device of another customer than the one in use is not read with its sign-in");
            T.Check(LayoutTests.Src("src/Ui.Offboard.cs").Contains("MainForm.agentNames.Forget(name)"), "Offboard forgets the names in memory too");
            T.Check(LayoutTests.Src("src/Ui.Settings.cs").Contains("MainForm.agentNames.Clear(); MainForm.AgentSeen.Clear();"), "Delete kept names clears memory too");
            string main = LayoutTests.Src("src/Ui.MainForm.cs");
            T.Check(main.Contains("if (err == null) AgentNamesOnLoad(e);"), "an opened session gets the names");
            string names = LayoutTests.Src("src/Ui.Names.cs");
            T.Check(names.Contains("agentNames.Forget(key);"), "Sign out forgets them");
            // Both delete the files with SignInKeeper.DeleteNames (V312SecASignOutTests).
            T.Check(names.Contains("SignInKeeper.SignOut("), "Sign out deletes the file");
            T.Check(LayoutTests.Src("src/Ui.Offboard.cs").Contains("CustomerLocal.ClearFiles("), "Offboard deletes the file");
        }
    }
}
