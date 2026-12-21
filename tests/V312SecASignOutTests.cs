namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Reflection;
    using System.Text;

    // 3.1.2: signing out ends the sign-ins in use, so a read that still runs cannot write one back, and every way to sign
    // out deletes the same things.
    public static class V312SecASignOutTests
    {
        public static void Run()
        {
            LateRenewal();
            LateVaultRenewal();
            OnlyTheNewestIsKept();
            SignOutOne();
            Everywhere();
            Remove();
            CheckLines();
        }

        internal static string Jwt(string json)
        {
            return "h." + Convert.ToBase64String(Encoding.UTF8.GetBytes(json)).TrimEnd('=').Replace('+', '-').Replace('/', '_') + ".s";
        }

        // Gives a sign-in the answer of Microsoft's token address, as a renewal does.
        internal static bool Answer(GraphClient g, string refresh, string claims)
        {
            Dictionary<string, object> r = new Dictionary<string, object>();
            r["access_token"] = Jwt(claims);
            r["refresh_token"] = refresh;
            r["expires_in"] = "3600";
            return (bool)typeof(GraphClient).GetMethod("Take", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(g, new object[] { r });
        }

        internal static string Folder()
        {
            string d = Path.Combine(Path.GetTempPath(), "tv-seca-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(d);
            return d;
        }

        static GraphClient Signed(MemorySecrets sec, MemorySettingStore set, string key, string token)
        {
            GraphClient g = GraphClient.Resume(null, "contoso.com", null, token, "anna@contoso.com");
            SignInKeeper.Keep(sec, set, key, g);
            return g;
        }

        static void LateRenewal()
        {
            string dir = Folder();
            try
            {
                MemorySecrets sec = new MemorySecrets();
                MemorySettingStore set = new MemorySettingStore();
                GraphClient g = Signed(sec, set, "Contoso", "RT1");
                T.Check(sec.Load("GraphToken|Contoso") == "RT1" && set.Get("GraphTenantOf|Contoso") == "contoso.com" && set.Get("GraphAccount|Contoso") == "anna@contoso.com", "sign-out: the sign-in is kept while signed in");
                T.Check(Answer(g, "RT2", "{}") && sec.Load("GraphToken|Contoso") == "RT2", "sign-out: a renewal is kept while signed in");
                SignInKeeper.SignOut(new Both(sec, set), "Contoso", dir);
                T.Check(!Answer(g, "RT3", "{}"), "sign-out: a renewal that comes late is refused");
                T.Check(sec.Values.Count == 0 && set.Values.Count == 0, "sign-out: and nothing is written back");
                T.Check(!g.SignedIn && g.RefreshToken == null, "sign-out: no token is left in memory");
                string said = null;
                try { g.Get("https://graph.microsoft.com/v1.0/me"); } catch (GraphException ex) { said = ex.Message; }
                T.Check(said != null, "sign-out: the old sign-in reads nothing more");
                SignInKeeper.Keep(sec, set, "Contoso", g);
                T.Eq(0, sec.Values.Count, "sign-out: a closed sign-in is not kept again");

                // Another customer: the watched device goes on, but its tokens are not kept.
                GraphClient w = Signed(sec, set, "Contoso", "RT1");
                w.Detach();
                T.Check(Answer(w, "RT2", "{}") && w.SignedIn && sec.Load("GraphToken|Contoso") == "RT1", "switch: it goes on, and what is kept stays as it was");
                SignInKeeper.Close("contoso");
                T.Check(!w.SignedIn, "switch: signing out later ends it too");
            }
            finally { Directory.Delete(dir, true); }
        }

        // Secrets and settings are one registry key in TrackVice: a setting that is taken out takes the secret out.
        internal sealed class Both : ISettingStore
        {
            readonly MemorySecrets sec;
            readonly MemorySettingStore set;
            public Both(MemorySecrets sec, MemorySettingStore set) { this.sec = sec; this.set = set; }
            public string Get(string name) { return set.Get(name) ?? sec.Load(name); }
            public void Set(string name, string value) { if (value == null) sec.Save(name, null); set.Set(name, value); }
        }

        sealed class SlowWeb : IWeb
        {
            public Action Before;
            public WebReply Send(WebCall c)
            {
                if (Before != null) Before();
                return new WebReply(200, "{\"access_token\":\"" + Jwt("{\"upn\":\"anna@contoso.com\"}") + "\",\"refresh_token\":\"RT9\",\"expires_in\":3600}");
            }
        }

        static void LateVaultRenewal()
        {
            string p;
            SlowWeb web = new SlowWeb();
            MemorySettingStore set = new MemorySettingStore();
            VaultSignIn s = new VaultSignIn(web, VaultAddress.Parse("contoso-vault", out p), null, null);
            s.Resume("RT1", "anna@contoso.com");
            SignInKeeper.FollowVault(s, delegate (string rt) { set.Set(SignInKeeper.VaultToken, rt); });
            T.Check(s.Token().Length > 0 && set.Get("VaultToken") == "RT9", "vault: a renewal is kept while signed in");
            VaultSignIn late = new VaultSignIn(web, VaultAddress.Parse("contoso-vault", out p), null, null);
            late.Resume("RT1", "anna@contoso.com");
            SignInKeeper.FollowVault(late, delegate (string rt) { set.Set(SignInKeeper.VaultToken, rt); });
            // Signed out while the answer is on its way.
            web.Before = delegate { SignInKeeper.SignOutVault(set); };
            string said = null;
            try { late.Token(); } catch (SetupException ex) { said = ex.Message; }
            T.Check(said != null && said.StartsWith("Signed out") && set.Get("VaultToken") == null, "vault: a renewal under way at sign-out is refused and not kept");
            T.Check(!late.SignedIn && !s.SignedIn, "vault: every vault sign-in in use ends");
        }

        static void OnlyTheNewestIsKept()
        {
            MemorySecrets sec = new MemorySecrets();
            MemorySettingStore set = new MemorySettingStore();
            GraphClient a = Signed(sec, set, "Northwind", "OLD1"), b = Signed(sec, set, "Northwind", "NEW1");
            Answer(a, "OLD2", "{}");
            T.Eq("NEW1", sec.Load("GraphToken|Northwind"), "sign-in: an earlier sign-in does not write over the new one");
            Answer(b, "NEW2", "{}");
            T.Eq("NEW2", sec.Load("GraphToken|Northwind"), "sign-in: the new one is followed");
            SignInKeeper.Close("Northwind");
            T.Check(!a.SignedIn && !b.SignedIn, "sign-in: signing out ends both");
        }

        static void Names(string dir, string customer)
        {
            Dictionary<string, string> n = new Dictionary<string, string>();
            n["11111111-2222-3333-4444-555555555555"] = "Map drives";
            NameCache c = new NameCache(dir);
            c.Save(customer, n, DateTime.UtcNow);
            c.Save(AgentNameCache.FileKey(customer), n, DateTime.UtcNow);
            c.Save(AgentSeenStore.FileKey(customer), n, DateTime.UtcNow);
        }

        static void SignOutOne()
        {
            string dir = Folder();
            try
            {
                MemorySecrets sec = new MemorySecrets();
                MemorySettingStore set = new MemorySettingStore();
                Signed(sec, set, "Contoso", "A");
                GraphClient other = Signed(sec, set, "Fabrikam", "B");
                set.Set("GraphTenant", "contoso.com");
                Names(dir, "Contoso");
                Names(dir, "Fabrikam");
                SignInKeeper.SignOut(new Both(sec, set), "Contoso", dir);
                foreach (string part in SavedSignIns.Parts) T.Check(set.Get(part + "Contoso") == null && sec.Load(part + "Contoso") == null, "sign out: " + part + " is gone");
                T.Check(sec.Load("GraphToken|Fabrikam") == "B" && other.SignedIn && set.Get("GraphTenant") == "contoso.com", "sign out: another customer and the settings stay");
                T.Eq(3, Directory.GetFiles(dir).Length, "sign out: the names files of this customer go, those of another stay");
                SignInKeeper.Close("Fabrikam");
            }
            finally { Directory.Delete(dir, true); }
        }

        static void Everywhere()
        {
            string dir = Folder();
            try
            {
                MemorySecrets sec = new MemorySecrets();
                MemorySettingStore set = new MemorySettingStore();
                GraphClient a = Signed(sec, set, "Contoso", "A"), b = Signed(sec, set, "Fabrikam", "B");
                string p;
                VaultSignIn v = new VaultSignIn(new SlowWeb(), VaultAddress.Parse("contoso-vault", out p), null, null);
                v.Resume("V", "anna@contoso.com");
                SignInKeeper.FollowVault(v, delegate (string rt) { sec.Save("VaultToken", rt); });
                sec.Save("VaultToken", "V");
                set.Set("VaultLogin", "login.microsoftonline.com");
                set.Set("VaultAccount", "anna@contoso.com");
                set.Set("VaultAddress", "contoso-vault");
                set.Set("Theme", "dark");
                sec.Save("CustomerCode.Contoso", "code");
                Names(dir, "Contoso");
                Names(dir, "Woodgrove Bank");
                List<string> values = new List<string>(sec.Values.Keys);
                values.AddRange(set.Values.Keys);
                T.Check(SignInKeeper.SignOutAll(new Both(sec, set), values, dir) > 0, "everywhere: something was kept");
                T.Check(!a.SignedIn && !b.SignedIn && !v.SignedIn, "everywhere: every sign-in in use ends, the vault's too");
                T.Check(sec.Values.Count == 1 && sec.Load("CustomerCode.Contoso") == "code", "everywhere: only the sign-ins go, the customer codes stay");
                T.Check(set.Values.Count == 2 && set.Get("Theme") == "dark" && set.Get("VaultAddress") == "contoso-vault", "everywhere: the settings stay");
                T.Eq(0, Directory.GetFiles(dir).Length, "everywhere: no names file is left");
                T.Eq(0, SignInKeeper.SignOutAll(new Both(sec, set), new string[0], Path.Combine(dir, "none")), "everywhere: a second time finds nothing");
            }
            finally { Directory.Delete(dir, true); }
        }

        static void Remove()
        {
            MemorySecrets sec = new MemorySecrets();
            MemorySettingStore set = new MemorySettingStore();
            GraphClient g = Signed(sec, set, "Contoso", "A");
            OffboardLocal.Forget(CustomerBook.Demo(), sec, new Both(sec, set), "Contoso", delegate (string name) { SignInKeeper.Close(name); });
            T.Check(!Answer(g, "B", "{}") && sec.Load("GraphToken|Contoso") == null && set.Get("GraphAccount|Contoso") == null, "remove: a late renewal does not bring the sign-in back");
        }

        static void CheckLines()
        {
            PcFacts f = new PcFacts();
            T.Check(PcSecurity.SignInLine(f).ActionId.Length == 0, "check: nothing kept, nothing to do");
            f.VaultSignedIn = true;
            T.Check(PcSecurity.SignInLine(f).ActionId == PcSecurity.DoSignOutAll && PcSecurity.SignInLine(f).Title.Contains("Key Vault"), "check: a Key Vault sign-in alone can be signed out");
            f.SignedIn.Add("Contoso");
            string q = PcSecurity.SignOutAllQuestion(f);
            T.Check(q.Contains("1 customer") && q.Contains("Key Vault") && q.Contains("names"), "check: the question says what goes: " + q);
            string ui = File.ReadAllText(Path.Combine("src", "Ui.PcSecurity.cs")), names = File.ReadAllText(Path.Combine("src", "Ui.Names.cs")), main = File.ReadAllText(Path.Combine("src", "Ui.MainForm.cs"));
            T.Check(ui.Contains("if (DropSignIn())") && main.Contains("if (DropSignIn())") && names.Contains("ForgetMobile();"), "check: both windows use the same sign-out, which forgets the phones");
        }
    }
}
