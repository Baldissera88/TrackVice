namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Threading;
    using System.Windows.Forms;

    // Names for sessions the agent uploaded: read in the background with the Intune sign-in the window already has for
    // the customer, and never with a new one. Anything that goes wrong leaves the ID.
    public sealed partial class MainForm
    {
        // Static, so Offboard and Delete kept names reach what is in memory too.
        internal static readonly AgentNameCache agentNames = new AgentNameCache(NameCache.DefaultFolder);
        // The items the customer's agent uploads named by ID, for the live view names file.
        internal static readonly AgentSeenStore AgentSeen = new AgentSeenStore(NameCache.DefaultFolder);
        static int liveNamesBusy;

        bool AgentSession(Engine e)
        {
            return e != null && e.Mode == Modes.Agent && !demoOpen;
        }

        // The customer whose agent uploaded the open session. The overview and the recent list open devices of a
        // customer that is not the one in use, and the sign-in at hand is the one of the customer in use.
        string AgentCustomer
        {
            get { return AgentNames.SessionCustomer(watchedCustomer); }
        }

        // When an agent session is opened: the names kept for the customer at once, then a read when one is due.
        void AgentNamesOnLoad(Engine e)
        {
            if (!AgentSession(e)) return;
            string customer = AgentCustomer;
            AgentSeen.Add(customer, e.S, DateTime.UtcNow);
            RefreshLiveNames(customer);
            Dictionary<string, string> kept = AgentNames.ById(agentNames.Get(customer));
            if (kept.Count > 0)
            {
                if (AgentNames.SameCustomer(customer, IntuneKey)) KnowAgentNames(kept);
                e.AddNames(kept);
            }
            ReadAgentNames(e);
        }

        // Starts a read when the sign-in allows one and it is due; returns at once.
        void ReadAgentNames(Engine e)
        {
            if (!AgentSession(e)) return;
            string customer = AgentCustomer;
            // A new upload with items not noted yet: the live view names file may need them.
            if (AgentSeen.Add(customer, e.S, DateTime.UtcNow)) RefreshLiveNames(customer);
            GraphClient g = graph;
            // Only the sign-in of the session's own customer: another customer's tenant has other names.
            if (g == null || !g.SignedIn || !AgentNames.SameCustomer(customer, IntuneKey)) return;
            LookupChoice c = agentNames.Start(customer, AgentNames.Possible(g.Scopes), e.S, DateTime.UtcNow);
            if (c == null) return;
            ThreadPool.QueueUserWorkItem(delegate
            {
                AgentNameRead r = null;
                try { r = AgentNames.Read(g, c); }
                catch (Exception) { r = null; }
                if (r == null) { agentNames.Failed(customer); return; }
                Dictionary<string, string> changed = agentNames.Store(customer, r, DateTime.UtcNow);
                if (changed.Count == 0) return;
                try { BeginInvoke((MethodInvoker)delegate { Safe.Run(delegate { RefreshLiveNames(customer); }); }); }
                catch (Exception) { }
                try { BeginInvoke((MethodInvoker)delegate { Safe.Run(delegate { AgentNamesFound(customer, e); }); }); }
                catch (Exception) { }
            });
        }

        void AgentNamesFound(string customer, Engine e)
        {
            // Another customer, or another device, by now: the names are kept for later and not put on this one.
            if (!AgentNames.SameCustomer(customer, IntuneKey) || e != engine || !AgentSession(e) || !AgentNames.SameCustomer(customer, AgentCustomer)) return;
            Dictionary<string, string> names = AgentNames.ById(agentNames.Get(customer));
            KnowAgentNames(names);
            if (e.AddNames(names) > 0) Bind();
        }

        public const string LiveNamesWritten = "LiveNames.Written|", LiveNamesHash = "LiveNames.Hash|";

        // Writes the live view names file with the write link TrackVice keeps for it (never the agents' upload link),
        // when the customer has live view on, in the background, at most every few hours (LiveViewNames.RefreshDue). No
        // Azure sign-in, never a question.
        static void RefreshLiveNames(string customer)
        {
            Customer c = null;
            try { c = CustomerUi.Book.Find(customer); } catch (Exception) { c = null; }
            if (c == null || !c.LiveOn) return;
            string link;
            try { link = YourStorageUi.Secrets.Load(LiveViewService.NamesSecret(c.Name)); } catch (Exception) { link = null; }
            DateTime now = DateTime.UtcNow;
            if (LiveViewNames.WriteUrl(link) == null || LiveViewNames.WriteEnds(link) <= now) return;
            Dictionary<string, string> names = LiveViewUi.NamesFor(c.Name);
            if (names == null) return;
            string hash = LiveViewNames.Hash(names);
            DateTime last;
            if (!DateTime.TryParse(Prefs.Get(LiveNamesWritten + c.Name, "") ?? "", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal, out last)) last = DateTime.MinValue;
            if (!LiveViewNames.RefreshDue(last, Prefs.Get(LiveNamesHash + c.Name, ""), hash, now)) return;
            if (Interlocked.CompareExchange(ref liveNamesBusy, 1, 0) != 0) return;
            // Noted before the write, so a write that fails is not tried again at every upload.
            Prefs.Set(LiveNamesWritten + c.Name, now.ToString("o", System.Globalization.CultureInfo.InvariantCulture));
            IWeb web = YourStorageUi.Web;
            string name = c.Name;
            ThreadPool.QueueUserWorkItem(delegate
            {
                try { if (LiveViewNames.WriteWithLink(web, link, names, now)) Prefs.Set(LiveNamesHash + name, hash); }
                catch (Exception) { }
                finally { Interlocked.Exchange(ref liveNamesBusy, 0); }
            });
        }

        // Statistics, Compare and reports read sessions outside the window: they get the names too.
        static void KnowAgentNames(Dictionary<string, string> names)
        {
            Dictionary<string, string> all = AgentCatalog.KnownNames == null ? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) : new Dictionary<string, string>(AgentCatalog.KnownNames, StringComparer.OrdinalIgnoreCase);
            foreach (KeyValuePair<string, string> kv in names) if (!all.ContainsKey(kv.Key)) all[kv.Key] = kv.Value;
            AgentCatalog.KnownNames = all;
        }
    }
}
