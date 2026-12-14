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
        readonly AgentNameCache agentNames = new AgentNameCache(NameCache.DefaultFolder);

        bool AgentSession(Engine e)
        {
            return e != null && e.Mode == Modes.Agent && !demoOpen;
        }

        // When an agent session is opened: the names kept for the customer at once, then a read when one is due.
        void AgentNamesOnLoad(Engine e)
        {
            if (!AgentSession(e)) return;
            Dictionary<string, string> kept = AgentNames.ById(agentNames.Get(IntuneKey));
            if (kept.Count > 0)
            {
                KnowAgentNames(kept);
                e.AddNames(kept);
            }
            ReadAgentNames(e);
        }

        // Starts a read when the sign-in allows one and it is due; returns at once.
        void ReadAgentNames(Engine e)
        {
            if (!AgentSession(e)) return;
            GraphClient g = graph;
            if (g == null || !g.SignedIn) return;
            string customer = IntuneKey;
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
                try { BeginInvoke((MethodInvoker)delegate { Safe.Run(delegate { AgentNamesFound(customer, e); }); }); }
                catch (Exception) { }
            });
        }

        void AgentNamesFound(string customer, Engine e)
        {
            // Another customer, or another device, by now: the names are kept for later and not put on this one.
            if (customer != IntuneKey || e != engine || !AgentSession(e)) return;
            Dictionary<string, string> names = AgentNames.ById(agentNames.Get(customer));
            KnowAgentNames(names);
            if (e.AddNames(names) > 0) Bind();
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
