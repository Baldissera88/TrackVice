namespace TrackVice
{
    using System;

    // The permissions a new Intune sign-in asks for. It replaces the one that is kept, so it asks for everything that one had
    // too: else signing in for the Autopilot list would take the permissions away that Mobile or the pre-flight check got.
    public static class SignInScopes
    {
        const string Graph = "https://graph.microsoft.com/";

        // more added to have, each permission once.
        public static string Union(string have, string more)
        {
            string r = (have ?? "").Trim();
            foreach (string s in (more ?? "").Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
                if (!Has(r, s)) r += (r.Length > 0 ? " " : "") + s;
            return r;
        }

        static bool Has(string scopes, string scope)
        {
            foreach (string s in scopes.Split(' ')) if (string.Equals(s, scope, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        // The permissions of the kept sign-in, when it is for the same tenant and app; else empty. What is kept is a setting,
        // so only read permissions of Microsoft Graph are taken from it.
        public static string Held(KeptSignIn kept, string tenant, string client)
        {
            if (kept == null || kept.Match(tenant, client, null) != TenantMatch.Same) return "";
            string r = "";
            foreach (string s in (kept.Scopes ?? "").Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
                if (s.StartsWith(Graph, StringComparison.OrdinalIgnoreCase) && s.EndsWith(".Read.All", StringComparison.OrdinalIgnoreCase) && s.IndexOf('/', Graph.Length) < 0) r = Union(r, s);
            return r;
        }
    }
}
