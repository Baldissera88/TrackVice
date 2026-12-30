namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Threading;
    using System.Windows.Forms;

    // Picks what to read from Intune. Each lookup needs a permission of its own, and the sign-in asks only for
    // the ones ticked here.
    public sealed class NamesDialog : PageForm
    {
        public bool Accepted;
        readonly FlatButton bRead = new FlatButton("Read from Intune", Glyphs.Refresh);
        readonly LookupChoice choice = Saved();

        public NamesDialog(Theme t, string deviceName) : base("Names from Intune", t)
        {
            Size = new System.Drawing.Size(Dpi.S(720), Dpi.S(640));
            string device = string.IsNullOrEmpty(deviceName) ? "the device you watch" : deviceName;
            Add(new SectionTitle("What to read"));
            Add(Row(Glyphs2.Code, "Script names", "Platform scripts show their name instead of the start of their ID. Needs DeviceManagementScripts.Read.All.", choice.Scripts, delegate (bool on) { choice.Scripts = on; }));
            Add(Row(Glyphs2.Apps, "App names", "Intune apps that the device only knows by ID show their name. Needs DeviceManagementApps.Read.All.", choice.Apps, delegate (bool on) { choice.Apps = on; }));
            Add(Row(Glyphs.Shield, "Remediation names", "Remediations show their name instead of the start of their ID. Needs DeviceManagementScripts.Read.All.", choice.Remediations, delegate (bool on) { choice.Remediations = on; }));
            Add(Row(Glyphs2.Device, "Configuration profiles of this device", "Every configuration profile Intune has for " + device + ", with its state: succeeded, error, conflict or not applicable. This is what the device last reported to Intune. Needs DeviceManagementConfiguration.Read.All.", choice.Profiles, delegate (bool on) { choice.Profiles = on; }));
            Add(new SectionTitle("Sign-in"));
            Add(new SettingRow(Glyphs.Info, "Read-only, one permission per lookup", "TrackVice signs in to Microsoft Graph with a device code and asks only for the permissions ticked here. Each one needs consent in your tenant. A lookup without its permission fails on its own and the others still apply. Names are kept and used for devices you open later.", null));

            bClose.Primary = false;
            bClose.ApplyTheme(t);
            bRead.Primary = true;
            bRead.Width = Math.Max(bRead.Width, Dpi.S(150));
            bRead.Dock = DockStyle.Right;
            bRead.ApplyTheme(t);
            bRead.Enabled = choice.Any;
            bRead.Click += Safe.Wrap(delegate
            {
                Save(choice);
                Accepted = true;
                Close();
            });
            Panel gap = new Panel();
            gap.Dock = DockStyle.Right;
            gap.Width = Dpi.S(8);
            footer.Controls.Add(gap);
            footer.Controls.Add(bRead);
        }

        delegate void Set(bool on);

        SettingRow Row(string glyph, string title, string desc, bool on, Set set)
        {
            Toggle tg = new Toggle();
            tg.On = on;
            tg.Changed += Safe.Wrap(delegate
            {
                set(tg.On);
                bRead.Enabled = choice.Any;
            });
            return new SettingRow(glyph, title, desc, tg);
        }

        // The choice last made. Before this dialog existed, "IntuneNames" meant script names only.
        public static LookupChoice Saved()
        {
            LookupChoice c = new LookupChoice();
            c.Scripts = Prefs.GetBool("IntuneNames.Scripts", true);
            c.Apps = Prefs.GetBool("IntuneNames.Apps", false);
            c.Remediations = Prefs.GetBool("IntuneNames.Remediations", false);
            c.Profiles = Prefs.GetBool("IntuneNames.Profiles", false);
            return c;
        }

        public static void Save(LookupChoice c)
        {
            Prefs.SetBool("IntuneNames.Scripts", c.Scripts);
            Prefs.SetBool("IntuneNames.Apps", c.Apps);
            Prefs.SetBool("IntuneNames.Remediations", c.Remediations);
            Prefs.SetBool("IntuneNames.Profiles", c.Profiles);
            Prefs.Set("IntuneNames", c.Any ? "1" : "0");
        }

        // The permissions an Intune sign-in asks for besides the one it always needs, with a leading space.
        public static string ExtraScopes()
        {
            if (Prefs.Get("IntuneNames", "0") != "1") return "";
            string s = "";
            foreach (string scope in Saved().Scopes()) s += " " + scope;
            return s;
        }

        public static bool Has(GraphClient g, string scope)
        {
            return g != null && g.Scopes.IndexOf(scope, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        // The ticked lookups this sign-in has the permission for.
        public static LookupChoice Allowed(GraphClient g)
        {
            LookupChoice c = Saved();
            bool scripts = Has(g, GraphClient.ScriptScope);
            c.Scripts &= scripts;
            c.Remediations &= scripts;
            c.Apps &= Has(g, LookupChoice.AppScope);
            c.Profiles &= Has(g, LookupChoice.ConfigScope);
            return c;
        }
    }

    public sealed partial class MainForm
    {
        Dictionary<string, string> intuneNames;
        Engine profilesFor, diffFor;
        SnapshotDiff profileDiff;

        // A device knows scripts, remediations and some apps by ID only. Their names, and the configuration
        // profiles of the watched device, are read from Intune with the permissions picked in the dialog.
        void NamesFromIntune()
        {
            using (NamesDialog d = new NamesDialog(theme, engine != null ? engine.S.Computer : null))
            {
                d.ShowDialog(this);
                if (!d.Accepted) return;
            }
            LookupChoice want = NamesDialog.Saved();
            bool missing = false;
            foreach (string s in want.Scopes()) if (!NamesDialog.Has(graph, s)) missing = true;
            if (graph == null || !graph.SignedIn || missing)
            {
                // The sign-in in use stays until the new one has worked.
                bool signed = false;
                using (RemoteDialog d = new RemoteDialog(RemoteDialog.Intune, theme, null, null, false))
                {
                    d.Text = "Sign in to read from Intune";
                    d.NamesOnly = true;
                    d.ShowDialog(this);
                    if (d.Graph != null && d.Graph.SignedIn)
                    {
                        signed = true;
                        intuneCatalog = d.Catalog;
                        graph = d.Graph;
                    }
                }
                if (signed) KeepSignIn(graph);
                else
                {
                    Status("Not signed in, so nothing was read from Intune.");
                    return;
                }
            }
            profilesFor = null;
            LoadIntuneNames(true);
        }

        // ---- kept between starts ----

        readonly NameCache nameCache = new NameCache(NameCache.DefaultFolder);
        DateTime namesReadUtc, unknownAskedUtc;
        readonly HashSet<string> unknownAsked = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        static string IntuneKey
        {
            get { return CustomerUi.CurrentName ?? "Default"; }
        }

        // The names and the sign-in kept for the customer in use. Names older than a day are read again in the background.
        // The kept sign-in is used only while it is for the customer's tenant and app; else it is deleted with its names.
        void RestoreIntune()
        {
            string key = IntuneKey;
            if (graph == null)
            {
                KeptSignIn kept = KeptSignIn.Load(new PrefsSecrets(), new PrefsSettingStore(), key);
                if (kept != null)
                {
                    string tenant, client;
                    CustomerUi.SignInOf(out tenant, out client);
                    TenantMatch m = kept.Match(tenant, client, null);
                    // A domain on one side and a tenant ID or another domain on the other: Microsoft says whether they are one.
                    if (m == TenantMatch.Unknown) { AskTenant(key, kept, tenant, client); return; }
                    TakeKept(key, kept, m);
                }
            }
            UseKeptNames(key);
            KeepSignIn(graph);
            if (graph != null && DateTime.UtcNow - namesReadUtc > TimeSpan.FromDays(1)) LoadIntuneNames(false);
        }

        void TakeKept(string key, KeptSignIn kept, TenantMatch m)
        {
            if (m == TenantMatch.Same) { graph = kept.Resume(); return; }
            agentNames.Forget(key);
            SignInKeeper.Forget(new PrefsSettingStore(), key, NameCache.DefaultFolder);
        }

        static void DeleteKeptNames(string key)
        {
            agentNames.Forget(key);
            SignInKeeper.DeleteNames(key, NameCache.DefaultFolder);
        }

        // Looks up the tenant IDs in the background, from the public sign-in address of Microsoft. Without an answer the kept
        // sign-in is not used and not deleted: the next start asks again.
        void AskTenant(string key, KeptSignIn kept, string tenant, string client)
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                HttpWeb web = new HttpWeb();
                web.TimeoutMs = 20000;
                TenantMatch m = kept.Match(tenant, client, delegate (string d) { return SetupCheck.TenantIds.Of(d, delegate (string x) { return SetupWizard.TenantIdOf(web, x); }); });
                if (m == TenantMatch.Unknown) return;
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        Safe.Run(delegate
                        {
                            string t, c;
                            CustomerUi.SignInOf(out t, out c);
                            // Another customer, another tenant or a new sign-in meanwhile: this answer is not for it.
                            if (graph != null || key != IntuneKey || t != tenant || c != client || Secret.Load("GraphToken|" + key) != kept.Token) return;
                            // The same tenant under another name: kept under that name, so it is not asked again.
                            if (m == TenantMatch.Same) kept.Tenant = tenant;
                            TakeKept(key, kept, m);
                            UseKeptNames(key);
                            KeepSignIn(graph);
                            if (graph != null && DateTime.UtcNow - namesReadUtc > TimeSpan.FromDays(1)) LoadIntuneNames(false);
                        });
                    });
                }
                catch (Exception) { }
            });
        }

        void UseKeptNames(string key)
        {
            DateTime read;
            Dictionary<string, string> kept = nameCache.Load(key, out read);
            namesReadUtc = read;
            if (kept.Count > 0)
            {
                intuneNames = kept;
                AgentCatalog.KnownNames = new Dictionary<string, string>(kept, StringComparer.OrdinalIgnoreCase);
                if (engine != null && engine.AddNames(kept) > 0) Bind();
            }
        }

        // Keeps a sign-in for the customer in use, encrypted for this Windows user, and follows each new token.
        void KeepSignIn(GraphClient g)
        {
            if (g == null || !g.SignedIn) return;
            string key = IntuneKey;
            // Signed in to another tenant than before: the phones and names read there are not this one's.
            if (SignInKeeper.TenantMoved(new PrefsSettingStore(), key, g))
            {
                ForgetMobile();
                ForgetIntuneNames();
                DeleteKeptNames(key);
            }
            SignInKeeper.Keep(new PrefsSecrets(), new PrefsSettingStore(), key, g);
        }

        // Settings > Sign out: the kept sign-in and names of the customer in use are deleted.
        public static void SignOutIntune()
        {
            string key = IntuneKey;
            // What is in memory first, so that it is not written back to the files.
            agentNames.Forget(key);
            AgentSeen.Forget(key);
            SignInKeeper.SignOut(new PrefsSettingStore(), key, NameCache.DefaultFolder);
            SignedOut = true;
        }

        // Security check > Sign out everywhere: every kept sign-in on this PC, and every name read with one.
        public static int SignOutEverywhere(IEnumerable<string> valueNames)
        {
            agentNames.Clear();
            AgentSeen.Clear();
            int n = SignInKeeper.SignOutAll(new PrefsSettingStore(), valueNames, NameCache.DefaultFolder);
            SignedOut = true;
            return n;
        }

        // After a window that can sign out has closed: what the main window still holds of the sign-in goes. True when it did.
        bool DropSignIn()
        {
            if (!SignedOut) return false;
            SignedOut = false;
            if (graph != null) graph.Close();
            graph = null;
            intuneCatalog = null;
            ForgetMobile();
            ForgetIntuneNames();
            return true;
        }

        public static bool SignedOut;

        public static string KeptAccount
        {
            get { return Secret.Load("GraphToken|" + IntuneKey).Length > 0 ? (Prefs.Get("GraphAccount|" + IntuneKey, null) ?? "an account") : null; }
        }

        // A script, app or remediation that shows as an ID asks Intune for names, at most every few minutes and once per ID.
        void FetchUnknownNames()
        {
            if (engine == null || engine.Mode == Modes.Demo || graph == null || !graph.SignedIn || Prefs.Get("IntuneNames", "0") != "1") return;
            if (DateTime.UtcNow - unknownAskedUtc < TimeSpan.FromMinutes(3)) return;
            List<string> ids = NameCache.Unknown(engine.S, intuneNames);
            bool fresh = false;
            foreach (string id in ids) if (unknownAsked.Add(id)) fresh = true;
            if (!fresh) return;
            unknownAskedUtc = DateTime.UtcNow;
            LoadIntuneNames(false);
        }

        // Names and profiles read from one customer's tenant are not used for another.
        void ForgetIntuneNames()
        {
            intuneNames = null;
            AgentCatalog.KnownNames = null;
            unknownAsked.Clear();
            ForgetExpected();
            profilesFor = null;
            profileDiff = null;
            diffFor = null;
        }

        // Reads what was picked, for the device that is open now. Runs again at every Intune sign-in.
        void LoadIntuneNames(bool say)
        {
            GraphClient g = graph;
            if (g == null || !g.SignedIn || Prefs.Get("IntuneNames", "0") != "1") return;
            LookupChoice c = NamesDialog.Allowed(g);
            Engine e = engine;
            if (e == null || e.Mode == Modes.Demo) c.Profiles = false;
            else profilesFor = e;
            if (!c.Any) return;
            Run(g, c, e, say);
        }

        // A device opened later gets the names already read; its profiles are read for it.
        void IntuneOnLoad(Engine e)
        {
            FetchUnknownNames();
            GraphClient g = graph;
            if (e == null || e == profilesFor || e.Mode == Modes.Demo || g == null || !g.SignedIn || Prefs.Get("IntuneNames", "0") != "1") return;
            LookupChoice c = new LookupChoice();
            c.Profiles = NamesDialog.Allowed(g).Profiles;
            if (!c.Profiles) return;
            profilesFor = e;
            Run(g, c, e, false);
        }

        void Run(GraphClient g, LookupChoice c, Engine e, bool say)
        {
            string device = e != null ? e.S.Computer : null;
            string key = IntuneKey;
            if (say) Status("Reading from Intune…");
            ThreadPool.QueueUserWorkItem(delegate
            {
                LookupResult r = null;
                try { r = IntuneLookup.Run(g, c, device, DateTime.UtcNow); }
                catch (Exception ex) { r = new LookupResult(); r.Problems.Add(ex.Message); }
                try
                {
                    BeginInvoke((MethodInvoker)delegate { Safe.Run(delegate { Found(key, g, r, e, say); }); });
                }
                catch (Exception) { }
            });
        }

        // key and g: the customer and the sign-in the read was made for.
        void Found(string key, GraphClient g, LookupResult r, Engine e, bool say)
        {
            if (!SignInKeeper.StillCurrent(key, g, IntuneKey, graph)) return;
            if (r.Names.Count > 0)
            {
                if (intuneNames == null) intuneNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (KeyValuePair<string, string> kv in r.Names) intuneNames[kv.Key] = kv.Value;
                AgentCatalog.KnownNames = new Dictionary<string, string>(intuneNames, StringComparer.OrdinalIgnoreCase);
                namesReadUtc = DateTime.UtcNow;
                nameCache.Save(key, r.Names, namesReadUtc);
            }
            int n = engine != null && r.Names.Count > 0 ? engine.AddNames(r.Names) : 0;
            if (r.Profiles.Count > 0 && e != null && e == engine)
            {
                if (profileDiff == null || diffFor != e) { profileDiff = new SnapshotDiff(); diffFor = e; }
                List<Obs> changed = new List<Obs>();
                foreach (Obs o in r.Profiles) if (profileDiff.Changed(o.ItemKey, o.State + "|" + o.ItemName)) changed.Add(o);
                IntuneLookup.ApplyProfiles(e, changed);
                if (changed.Count > 0) Bind();
            }
            if (n > 0) Bind();
            string text = r.Summary();
            // One sentence instead of the same reason for scripts, apps and profiles.
            if (g.ExpiredText != null && r.Problems.Count > 0) text = "Names from Intune were not read. " + g.ExpiredText;
            // "12 items here got their names." only when some did.
            if (n > 0) text += (text.Length > 0 ? " " : "") + n.ToString(System.Globalization.CultureInfo.InvariantCulture) + (n == 1 ? " item here got its name." : " items here got their names.");
            bool problem = r.Problems.Count > 0 || r.AnySkipped;
            // A problem line is kept per place, so a later good read takes it away.
            if (!problem) ProblemStatus("names", null);
            if ((say || n > 0 || r.Profiles.Count > 0 || problem) && text.Length > 0)
            {
                if (problem) ProblemStatus("names", text);
                else Status(text);
            }
            ScheduleNamesRetry(r, e);
        }

        readonly NamesRetry namesRetryPlan = new NamesRetry();
        System.Windows.Forms.Timer namesRetry;
        LookupChoice namesRetryChoice;
        Engine namesRetryEngine;
        static readonly Random NamesJitter = new Random();

        // The parts Graph asked to wait for are read again by themselves, a little after the time Graph named.
        void ScheduleNamesRetry(LookupResult r, Engine e)
        {
            if (namesRetry != null) { namesRetry.Stop(); }
            namesRetryChoice = null;
            if (!r.AnySkipped) return;
            TimeSpan delay;
            LookupChoice c = namesRetryPlan.Next(r, DateTime.UtcNow, out delay);
            if (c == null) return;
            namesRetryChoice = c;
            namesRetryEngine = e;
            double ms = Math.Max(1000, delay.TotalMilliseconds + 500 + NamesJitter.Next(0, 2000));
            if (namesRetry == null)
            {
                namesRetry = new System.Windows.Forms.Timer();
                namesRetry.Tick += delegate { Safe.Run(NamesRetryDue); };
            }
            namesRetry.Interval = (int)Math.Min(ms, 3600000);
            namesRetry.Start();
        }

        void NamesRetryDue()
        {
            namesRetry.Stop();
            LookupChoice c = namesRetryChoice;
            Engine e = namesRetryEngine;
            namesRetryChoice = null;
            GraphClient g = graph;
            if (c == null || g == null || !g.SignedIn || Prefs.Get("IntuneNames", "0") != "1") return;
            // A profile read is for the device it was asked for; another device reads its own.
            if (c.Profiles && (e == null || e != engine)) c.Profiles = false;
            if (!c.Any) return;
            Run(g, c, e, false);
        }
    }
}
