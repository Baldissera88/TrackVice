namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.IO;
    using System.Text;

    // ---------- Remove everything: the plan, the run and the report ----------

    public enum OffboardArea { Storage, Intune, Sccm, Hosted, ThisPc }

    // Waiting: not run yet. Held: not run because a step before it failed, so a retry still has what it needs.
    public enum OffboardState { Waiting, Done, Failed, Skipped, Held }

    // The sign-in a step uses: Azure (Hosted storage or the customer's subscription), Intune (Graph in the customer's
    // tenant), the Key Vault, or the Configuration Manager site (reached with the Windows account once it is confirmed).
    public enum OffboardNeed { None, Azure, Intune, Vault, Sccm }

    // One thing that is there and can be removed, read live before it is shown. An item that is refused or manual has
    // no switch: Refused says why TrackVice does not remove it, Manual that it is a step to do by hand.
    public sealed class OffboardItem
    {
        public string Id = "", Title = "", Detail = "";
        public OffboardArea Area;
        // The place in the run: smaller first. Links stop before anything is deleted, and this PC forgets last.
        public int Order;
        public bool Checked;
        public string Refused;
        public bool Manual;
        // Looked for and not there: nothing to do.
        public bool Absent;
        // Deletes something in Azure or Intune: shown again in the final summary before the run.
        public bool Deletes;
        // Runs only when every step before it is done, because it removes what a retry of those would need.
        public bool AfterAll;
        // The ID of a step that must be done (or not be there) before this one runs.
        public string Requires;
        // Does the step. Returns what was done; throws with the reason when it fails.
        public Func<string> Run;
        public OffboardState State = OffboardState.Waiting;
        public string Result = "";
        // The sign-in the step uses, and whose (an account or tenant) for the page.
        public OffboardNeed Need;
        public string NeedWho = "";
        // The sign-in is not there: the step is shown with its switch and a Sign in button, and does not run.
        public bool NeedMissing;
        // The step failed because its sign-in was not there or had expired: the result offers Sign in, then Retry.
        public bool SignInFailed;

        public bool Offered
        {
            get { return Refused == null && !Manual && !Absent && Run != null; }
        }

        public bool WillRun
        {
            get { return Offered && Checked && !NeedMissing; }
        }

        // Ticked, but its sign-in is missing: Next waits for the sign-in or for Continue without these.
        public bool Blocked
        {
            get { return Offered && Checked && NeedMissing; }
        }

        // Needs sign-in to Azure (ada@contoso.com).
        public string NeedLine
        {
            get { return OffboardSignIn.Line(Need, NeedWho); }
        }

        // The step uses this sign-in. missing: it is not there now.
        public OffboardItem Uses(OffboardNeed need, string who, bool missing)
        {
            Need = need;
            NeedWho = who ?? "";
            NeedMissing = missing && need != OffboardNeed.None;
            return this;
        }

        // A step that cannot be read before the sign-in: ticked, shown with its Sign in button, and read after it.
        public static OffboardItem Wait(OffboardArea area, int order, string id, string title, string detail, bool on, OffboardNeed need, string who)
        {
            OffboardSignIn.Check(need);
            OffboardNeed n = need;
            string w = who;
            OffboardItem i = Do(area, order, id, title, detail, on, delegate { throw OffboardSignIn.Missing(n, w); });
            return i.Uses(need, who, true);
        }

        public static OffboardItem Do(OffboardArea area, int order, string id, string title, string detail, bool on, Func<string> run)
        {
            OffboardItem i = new OffboardItem();
            i.Area = area;
            i.Order = order;
            i.Id = id;
            i.Title = title;
            i.Detail = detail ?? "";
            i.Checked = on;
            i.Run = run;
            return i;
        }

        public static OffboardItem No(OffboardArea area, int order, string id, string title, string why)
        {
            OffboardItem i = new OffboardItem();
            i.Area = area;
            i.Order = order;
            i.Id = id;
            i.Title = title;
            i.Refused = why ?? "";
            return i;
        }

        public static OffboardItem Gone(OffboardArea area, int order, string id, string title, string why)
        {
            OffboardItem i = new OffboardItem();
            i.Area = area;
            i.Order = order;
            i.Id = id;
            i.Title = title;
            i.Detail = why ?? "";
            i.Absent = true;
            return i;
        }

        public static OffboardItem Hand(OffboardArea area, int order, string id, string title, string what)
        {
            OffboardItem i = new OffboardItem();
            i.Area = area;
            i.Order = order;
            i.Id = id;
            i.Title = title;
            i.Detail = what ?? "";
            i.Manual = true;
            return i;
        }
    }

    public sealed class OffboardPlan
    {
        public string Name = "";
        public readonly List<OffboardItem> Items = new List<OffboardItem>();
        // What could not be read, as lines for the plan page.
        public readonly List<string> Notes = new List<string>();
        public DateTime ReadUtc;
        // The tenant check of each sign-in, made before every step that uses it: see OffboardTenant.
        public readonly Dictionary<OffboardNeed, OffboardTenant> Tenants = new Dictionary<OffboardNeed, OffboardTenant>();

        public void Add(OffboardItem i)
        {
            if (i != null) Items.Add(i);
        }

        public void AddRange(IEnumerable<OffboardItem> l)
        {
            if (l != null) foreach (OffboardItem i in l) Add(i);
        }

        public OffboardItem Find(string id)
        {
            foreach (OffboardItem i in Items) if (i.Id == id) return i;
            return null;
        }

        // In the order they run.
        public List<OffboardItem> Ordered()
        {
            List<OffboardItem> l = new List<OffboardItem>(Items);
            // A stable sort: items with the same order keep the order they were read in.
            List<KeyValuePair<int, OffboardItem>> k = new List<KeyValuePair<int, OffboardItem>>();
            for (int n = 0; n < l.Count; n++) k.Add(new KeyValuePair<int, OffboardItem>(n, l[n]));
            k.Sort(delegate (KeyValuePair<int, OffboardItem> a, KeyValuePair<int, OffboardItem> b)
            {
                int c = a.Value.Order.CompareTo(b.Value.Order);
                return c != 0 ? c : a.Key.CompareTo(b.Key);
            });
            l.Clear();
            foreach (KeyValuePair<int, OffboardItem> p in k) l.Add(p.Value);
            return l;
        }

        public List<OffboardItem> Chosen()
        {
            return Ordered().FindAll(delegate (OffboardItem i) { return i.WillRun; });
        }

        // Ticked steps whose sign-in is missing.
        public List<OffboardItem> Blocked()
        {
            return Ordered().FindAll(delegate (OffboardItem i) { return i.Blocked; });
        }

        // Steps that failed for a missing or expired sign-in, and still have not run.
        public List<OffboardItem> FailedForSignIn()
        {
            return Ordered().FindAll(delegate (OffboardItem i) { return i.WillRun && i.State == OffboardState.Failed && i.SignInFailed; });
        }

        // The chosen items that delete something in Azure or Intune.
        public List<OffboardItem> ChosenDeletes()
        {
            return Chosen().FindAll(delegate (OffboardItem i) { return i.Deletes; });
        }

        public int Count(OffboardState s)
        {
            int n = 0;
            foreach (OffboardItem i in Items) if (i.WillRun && i.State == s) n++;
            return n;
        }

        public bool AnyFailed
        {
            get { return Count(OffboardState.Failed) > 0 || Count(OffboardState.Held) > 0; }
        }

        public static string AreaName(OffboardArea a)
        {
            switch (a)
            {
                case OffboardArea.Intune: return "Intune";
                case OffboardArea.Sccm: return "Configuration Manager";
                case OffboardArea.Storage: return "Storage";
                case OffboardArea.Hosted: return "Hosted storage";
                default: return "This PC";
            }
        }

        // The text the person can copy: every item with what happened to it. Links and keys are masked.
        public string Report(string version, DateTime nowLocal)
        {
            StringBuilder b = new StringBuilder();
            b.Append("TrackVice ").Append(version).Append(": remove ").Append(Name).Append(", ").Append(nowLocal.ToString("d MMMM yyyy HH:mm", CultureInfo.InvariantCulture)).Append("\r\n\r\n");
            foreach (OffboardItem i in Ordered())
            {
                string state;
                string text = i.Result;
                if (i.Manual) { state = "BY HAND"; text = i.Detail; }
                else if (i.Absent) { state = "NONE"; text = i.Detail; }
                else if (i.Refused != null) { state = "KEPT"; text = i.Refused; }
                else if (!i.Checked) { state = "KEPT"; text = "Not ticked."; }
                else if (i.NeedMissing) { state = "KEPT"; text = i.NeedLine + ", not run"; }
                else state = StateWord(i.State);
                b.Append(state.PadRight(8)).Append(AreaName(i.Area)).Append(": ").Append(i.Title);
                if (!string.IsNullOrEmpty(text)) b.Append(". ").Append(text.TrimEnd('.')).Append('.');
                b.Append("\r\n");
            }
            foreach (string n in Notes) b.Append("NOTE    ").Append(n).Append("\r\n");
            return Secrets.Mask(b.ToString());
        }

        public static string StateWord(OffboardState s)
        {
            switch (s)
            {
                case OffboardState.Done: return "DONE";
                case OffboardState.Failed: return "FAILED";
                case OffboardState.Held: return "WAITS";
                case OffboardState.Skipped: return "KEPT";
                default: return "TO DO";
            }
        }
    }

    // Runs the chosen items in order. A step that fails does not stop the others; one marked AfterAll waits while any
    // step before it has failed. Done steps are never run again, so Retry runs only what failed or waited.
    public static class OffboardRunner
    {
        public static void Run(OffboardPlan p, Action<OffboardItem> changed)
        {
            bool failed = false;
            foreach (OffboardItem i in p.Ordered())
            {
                if (!i.WillRun)
                {
                    if (i.State == OffboardState.Waiting) i.State = OffboardState.Skipped;
                    continue;
                }
                if (i.State == OffboardState.Done) continue;
                OffboardItem need = i.Requires != null ? p.Find(i.Requires) : null;
                if (need != null && need.Offered && need.State != OffboardState.Done)
                {
                    string what = need.Title.Substring(0, 1).ToLowerInvariant() + need.Title.Substring(1);
                    if (need.Checked)
                    {
                        i.State = OffboardState.Held;
                        i.Result = "Not run: it runs only after " + what + ", which did not work. Retry runs it when that is done";
                        failed = true;
                    }
                    else
                    {
                        i.State = OffboardState.Skipped;
                        i.Result = "Not run: it runs only after " + what + ", which is not ticked";
                    }
                    Tell(changed, i);
                    continue;
                }
                if (i.AfterAll && failed)
                {
                    i.State = OffboardState.Held;
                    i.Result = "Not run, because a step before it failed. Retry runs it when they are done";
                    Tell(changed, i);
                    continue;
                }
                // The sign-in is checked before each step: after Sign in again it may be another account or tenant.
                bool retry = i.State == OffboardState.Failed || i.State == OffboardState.Held;
                OffboardTenant check;
                string no = null;
                if (p.Tenants.TryGetValue(i.Need, out check) && check != null)
                {
                    try { no = check.Refusal(retry); }
                    catch (Exception ex)
                    {
                        i.State = OffboardState.Failed;
                        string m = ex.Message ?? "";
                        i.Result = Secrets.Mask(LaunchGuard.Hide(m) ?? m);
                        i.SignInFailed = OffboardSignIn.IsSignInError(ex);
                        failed = true;
                        Tell(changed, i);
                        continue;
                    }
                }
                if (no != null)
                {
                    i.State = OffboardState.Failed;
                    i.Result = no;
                    i.SignInFailed = true;
                    failed = true;
                    Tell(changed, i);
                    continue;
                }
                try
                {
                    string r = i.Run();
                    i.Result = string.IsNullOrEmpty(r) ? "Done" : r;
                    i.State = OffboardState.Done;
                    i.SignInFailed = false;
                }
                catch (Exception ex)
                {
                    i.State = OffboardState.Failed;
                    string m = ex.Message ?? "";
                    i.Result = Secrets.Mask(LaunchGuard.Hide(m) ?? m);
                    i.SignInFailed = i.Need != OffboardNeed.None && OffboardSignIn.IsSignInError(ex);
                    failed = true;
                }
                Tell(changed, i);
            }
        }

        static void Tell(Action<OffboardItem> changed, OffboardItem i)
        {
            if (changed == null) return;
            try { changed(i); }
            catch (Exception) { }
        }
    }

    // The sign-ins of the steps: what the page says, which failures a sign-in fixes, and the choices kept over a new read.
    public static class OffboardSignIn
    {
        // The code of the error a step throws when its sign-in is not there.
        public const string Code = "TrackViceSignIn";

        public static void Check(OffboardNeed need)
        {
            if (need == OffboardNeed.None) throw new ArgumentException("A step that waits for a sign-in needs one.");
        }

        public static string Name(OffboardNeed need)
        {
            switch (need)
            {
                case OffboardNeed.Azure: return "Azure";
                case OffboardNeed.Intune: return "Intune";
                case OffboardNeed.Vault: return "the Key Vault";
                case OffboardNeed.Sccm: return "Configuration Manager";
                default: return "";
            }
        }

        // Needs sign-in to Azure (ada@contoso.com). Configuration Manager needs the server confirmed, then the Windows account.
        public static string Line(OffboardNeed need, string who)
        {
            if (need == OffboardNeed.None) return "";
            string w = string.IsNullOrEmpty(who) ? "" : " (" + who.Trim() + ")";
            if (need == OffboardNeed.Sccm) return "Needs a connection to Configuration Manager" + w;
            return "Needs sign-in to " + Name(need) + w;
        }

        // The text of the button on a step.
        public static string Button(OffboardNeed need)
        {
            return need == OffboardNeed.Sccm ? "Connect" : "Sign in";
        }

        public static SetupException Missing(OffboardNeed need, string who)
        {
            string what = need == OffboardNeed.Sccm ? "Connect to Configuration Manager" : "Sign in to " + Name(need);
            return new SetupException(what + (string.IsNullOrEmpty(who) ? "" : " (" + who.Trim() + ")") + " first, then Retry.", 401, Code);
        }

        // A failure a sign-in fixes: no sign-in, or one that expired or was refused as signed out (HTTP 401).
        public static bool IsSignInError(Exception ex)
        {
            SetupException s = ex as SetupException;
            if (s != null && (s.Status == 401 || s.Code == Code)) return true;
            string m = ex == null ? "" : ex.Message ?? "";
            return m.IndexOf("Sign in to ", StringComparison.OrdinalIgnoreCase) >= 0 || m.IndexOf("Sign in again", StringComparison.OrdinalIgnoreCase) >= 0
                || m.IndexOf("sign-in has expired", StringComparison.OrdinalIgnoreCase) >= 0 || m.IndexOf("not signed in", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        // The sign-ins the ticked steps wait for, each once, in the order of the steps.
        public static List<OffboardItem> Needs(List<OffboardItem> items)
        {
            List<OffboardItem> l = new List<OffboardItem>();
            List<string> seen = new List<string>();
            foreach (OffboardItem i in items)
            {
                string k = i.Need + "|" + i.NeedWho;
                if (seen.Contains(k)) continue;
                seen.Add(k);
                l.Add(i);
            }
            return l;
        }

        // The line under Next while ticked steps wait for a sign-in, or null when none does.
        public static string BlockedText(OffboardPlan p)
        {
            List<OffboardItem> b = p.Blocked();
            if (b.Count == 0) return null;
            List<string> who = new List<string>();
            foreach (OffboardItem i in Needs(b)) who.Add(i.Need == OffboardNeed.Sccm ? "connect to Configuration Manager" + (i.NeedWho.Length > 0 ? " (" + i.NeedWho + ")" : "") : Name(i.Need) + (i.NeedWho.Length > 0 ? " (" + i.NeedWho + ")" : ""));
            string list = who.Count == 1 ? who[0] : string.Join(", ", who.GetRange(0, who.Count - 1).ToArray()) + " and " + who[who.Count - 1];
            if (list.StartsWith("connect", StringComparison.Ordinal)) list = list.Substring(0, 1).ToUpperInvariant() + list.Substring(1);
            else list = "Sign in to " + list;
            return (b.Count == 1 ? "1 ticked step waits" : b.Count + " ticked steps wait") + " for a sign-in: " + list + ". The plan reads again after it. Or continue without " + (b.Count == 1 ? "it" : "them") + ": " + (b.Count == 1 ? "it is" : "they are") + " unticked and stay as " + (b.Count == 1 ? "it is" : "they are") + ".";
        }

        // Continue without these: unticks every ticked step that waits for a sign-in. Returns how many.
        public static int WithoutBlocked(OffboardPlan p)
        {
            int n = 0;
            foreach (OffboardItem i in p.Blocked()) { i.Checked = false; n++; }
            return n;
        }

        // A new read keeps the switches the person set: each step that is in both plans is ticked as it was.
        public static void Keep(OffboardPlan old, OffboardPlan fresh)
        {
            if (old == null || fresh == null) return;
            foreach (OffboardItem i in fresh.Items)
            {
                if (!i.Offered) continue;
                OffboardItem o = old.Find(i.Id);
                if (o != null && o.Offered && o.Need == i.Need) { i.Checked = o.Checked; continue; }
                // A new step that a step waiting for this sign-in stood for: unticked there, it stays unticked.
                if (o == null)
                    foreach (OffboardItem w in old.Items)
                        if (w.Offered && w.NeedMissing && !w.Checked && w.Need == i.Need && w.Area == i.Area && fresh.Find(w.Id) == null) { i.Checked = false; break; }
            }
        }
    }

    // The tenant of a sign-in, checked before each step that uses it. Pinned is the tenant the plan was read in (already
    // checked against the customer then). A step runs only with a token of that tenant; a retry of a step on the customer's
    // side also needs the customer's tenant to be recorded, because a new sign-in could be any account.
    public sealed class OffboardTenant
    {
        public Func<string> Token;
        public string Pinned, CustomerTenant, Customer = "", What = "";
        // Intune or the customer's Azure: the customer's tenant. False for Hosted storage, which is your own Azure.
        public bool CustomerSide;

        public static OffboardTenant Of(string what, Func<string> token, bool customerSide, string customer, string customerTenant)
        {
            OffboardTenant t = new OffboardTenant();
            t.What = what ?? "";
            t.Token = token;
            t.CustomerSide = customerSide;
            t.Customer = customer ?? "";
            t.CustomerTenant = customerTenant ?? "";
            try { t.Pinned = token == null ? null : AddCustomerRun.TenantOf(token()); }
            catch (Exception) { t.Pinned = null; }
            return t;
        }

        // Null when the step may run; otherwise why not, as its result. Throws when no token can be had.
        public string Refusal(bool retry)
        {
            if (Token == null) return null;
            if (CustomerSide && retry && Blank(CustomerTenant))
                return "Not run: no tenant is recorded for " + Customer + ", so TrackVice cannot tell that a new sign-in is in " + Customer + "'s tenant. Add the tenant to the customer, then read again";
            string tid = AddCustomerRun.TenantOf(Token());
            if (string.IsNullOrEmpty(Pinned))
            {
                // Read without a tenant in the token (made-up tokens): a token that now has one is not taken on trust.
                if (string.IsNullOrEmpty(tid)) return null;
                return "Not run: the " + What + " sign-in is for the tenant " + tid + ", and the tenant the plan was read in is not known. Read again, then run it";
            }
            if (string.IsNullOrEmpty(tid)) return "Not run: the tenant of the " + What + " sign-in could not be read. Sign in again";
            if (!string.Equals(tid.Trim(), Pinned.Trim(), StringComparison.OrdinalIgnoreCase))
                return "Not run: the " + What + " sign-in is for the tenant " + tid + ", not " + (CustomerSide && !Blank(CustomerTenant) ? CustomerTenant.Trim() + " (" + Pinned + ")" : Pinned) + ", the one the plan was read in. Sign in with an account of that tenant, then Retry";
            return null;
        }

        static bool Blank(string s)
        {
            return string.IsNullOrEmpty(s) || s.Trim().Length == 0;
        }
    }

    // Typing the name before anything is removed.
    public static class OffboardConfirm
    {
        // The exact name, spaces at the ends aside. Case counts, so a slip of the shift key is not taken as yes.
        public static bool Matches(string typed, string name)
        {
            string t = (typed ?? "").Trim(), n = (name ?? "").Trim();
            return n.Length > 0 && string.Equals(t, n, StringComparison.Ordinal);
        }

        // Why the ticked steps cannot run as ticked, or null: a step that waits for a sign-in, or needs another one that
        // is not ticked.
        public static string Missing(OffboardPlan p)
        {
            string signIn = OffboardSignIn.BlockedText(p);
            if (signIn != null) return signIn;
            foreach (OffboardItem i in p.Chosen())
            {
                OffboardItem need = i.Requires != null ? p.Find(i.Requires) : null;
                if (need != null && need.Offered && !need.Checked) return "\"" + i.Title + "\" runs only after \"" + need.Title + "\". Tick that too, or untick it.";
            }
            return null;
        }

        // The lines of the final summary: what is deleted in Azure and Intune, and that it cannot be undone.
        public static List<string> Summary(OffboardPlan p)
        {
            List<string> l = new List<string>();
            foreach (OffboardItem i in p.ChosenDeletes()) l.Add(OffboardPlan.AreaName(i.Area) + ": " + i.Title);
            return l;
        }
    }

    // What the devices do afterwards, and the command for those who want the agents gone now.
    public static class OffboardDevices
    {
        public const string Text = "Agents that are installed can no longer upload once the links have stopped, and each removes itself when its time is up (48 hours after its deployment, at most 30 days). To remove them now, run the script below as a platform script or remediation in Intune, as System, on the devices.";

        // A platform script or remediation: runs the agent's own removal when it is there, and does nothing otherwise.
        // The removal stops the running agent and deletes its task, registry key and files. ProgramW6432: a remediation runs in 32-bit PowerShell unless told otherwise, and there $env:ProgramFiles is
        // Program Files (x86), where the agent is not, unless a 32-bit TrackVice 2.8 or older installed it there.
        public const string UninstallScript =
            "# Removes the TrackVice agent from this device. Run as System.\r\n" +
            "$programFiles = $env:ProgramW6432\r\n" +
            "if (-not $programFiles) {\r\n" +
            "    $programFiles = $env:ProgramFiles\r\n" +
            "}\r\n" +
            "$exe = Join-Path $programFiles 'TrackVice Agent\\TrackVice.exe'\r\n" +
            "# A 32-bit TrackVice 2.8 or older put the agent in Program Files (x86).\r\n" +
            "if (-not (Test-Path -LiteralPath $exe) -and ${env:ProgramFiles(x86)}) {\r\n" +
            "    $exe = Join-Path ${env:ProgramFiles(x86)} 'TrackVice Agent\\TrackVice.exe'\r\n" +
            "}\r\n" +
            "if (Test-Path -LiteralPath $exe) {\r\n" +
            "    # TrackVice.exe is a Windows program: PowerShell waits for it only with Start-Process -Wait.\r\n" +
            "    $process = Start-Process -FilePath $exe -ArgumentList '/agent-remove' -Wait -PassThru\r\n" +
            "    exit $process.ExitCode\r\n" +
            "}\r\n" +
            "exit 0\r\n";
    }

    // ---------- this PC ----------

    // What TrackVice keeps on this PC for one customer, under the names it uses, and forgetting it.
    public static class OffboardLocal
    {
        // Secrets kept per customer, encrypted for the Windows user: the customer code, live view links and secrets, the
        // publish link and the end date of the links.
        public static List<string> SecretNames(string customer)
        {
            string n = (customer ?? "").Trim();
            List<string> l = new List<string>();
            Add(l, "CustomerCode." + n);
            Add(l, LiveViewLinks.SecretName(n));
            Add(l, LiveViewService.UploadSecret(n));
            Add(l, LiveViewService.PageSecret(n));
            Add(l, LiveViewService.NamesSecret(n));
            Add(l, UpdateLocations.PublishSecret(n));
            Add(l, UpdateLocations.PublishSecret(customer ?? ""));
            Add(l, "CustomerLinksEnd." + n);
            return l;
        }

        // Settings kept per customer: the Intune sign-in this PC kept for it.
        public static List<string> SettingNames(string customer)
        {
            List<string> l = new List<string>();
            foreach (string p in SavedSignIns.Parts) Add(l, p + (customer ?? "").Trim());
            // When the live view names file was last written with the upload link (2.9.1).
            Add(l, "LiveNames.Written|" + (customer ?? "").Trim());
            Add(l, "LiveNames.Hash|" + (customer ?? "").Trim());
            return l;
        }

        static void Add(List<string> l, string s)
        {
            if (!l.Contains(s)) l.Add(s);
        }

        // Forgets the customer: removed from the book, and every secret and setting under its name. extra does what
        // only the window can (the customer list, names and reference files). Running it again finds nothing and says so.
        public static string Forget(CustomerBook book, ISecretStore secrets, ISettingStore settings, string customer, Action<string> extra)
        {
            int n = 0;
            // First, as it ends the customer's sign-in: a read that still runs cannot write it back after it is deleted here.
            if (extra != null) extra(customer);
            bool inBook = book != null && book.Find(customer) != null;
            if (inBook) book.Remove(customer);
            foreach (string s in SecretNames(customer))
            {
                string have = null;
                try { have = secrets.Load(s); }
                catch (Exception) { have = null; }
                if (!string.IsNullOrEmpty(have)) n++;
                secrets.Save(s, null);
            }
            if (settings != null)
                foreach (string s in SettingNames(customer))
                {
                    if (!string.IsNullOrEmpty(settings.Get(s))) n++;
                    settings.Set(s, null);
                }
            if (!inBook && n == 0) return customer + " was not kept on this PC any more";
            return "Forgot " + customer + (inBook ? "" : " (it was not in the customer list)") + ", and " + n + " secret" + (n == 1 ? "" : "s") + " and sign-in" + (n == 1 ? "" : "s") + " kept for it";
        }
    }

    // Deletes the TrackVice folder of this Windows user without ever following a link: a junction or symbolic link in it
    // is left as it is, so nothing outside the folder is touched.
    public static class OffboardFolder
    {
        static string Norm(string p)
        {
            return Path.GetFullPath(p).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }

        static bool IsLink(FileSystemInfo i)
        {
            return (i.Attributes & FileAttributes.ReparsePoint) != 0;
        }

        // root must be exactly expected (%LOCALAPPDATA%\TrackVice) and not itself a link.
        public static string Delete(string root, string expected)
        {
            if (string.IsNullOrEmpty(root) || string.IsNullOrEmpty(expected) || !string.Equals(Norm(root), Norm(expected), StringComparison.OrdinalIgnoreCase))
                throw new SetupException("TrackVice only deletes its own folder " + expected + ", so " + root + " was not deleted.");
            DirectoryInfo d = new DirectoryInfo(Norm(root));
            if (!d.Exists) return "The folder " + root + " is not there any more";
            if (IsLink(d)) throw new SetupException("The folder " + root + " is a link to another place, so it was not deleted. Remove the link yourself.");
            int left = 0, links = 0;
            Walk(d, ref left, ref links);
            try { d.Delete(false); }
            catch (Exception) { }
            d.Refresh();
            if (!d.Exists) return "Deleted " + root;
            List<string> why = new List<string>();
            if (left > 0) why.Add(left + (left == 1 ? " file or folder is" : " files or folders are") + " in use and stay: delete them after closing TrackVice");
            if (links > 0) why.Add(links + (links == 1 ? " link was" : " links were") + " left as they are and not followed");
            return "Deleted what could be deleted in " + root + ". " + string.Join("; ", why.ToArray());
        }

        static void Walk(DirectoryInfo d, ref int left, ref int links)
        {
            FileSystemInfo[] all;
            try { all = d.GetFileSystemInfos(); }
            catch (Exception) { left++; return; }
            foreach (FileSystemInfo e in all)
            {
                if (IsLink(e)) { links++; continue; }
                DirectoryInfo sub = e as DirectoryInfo;
                if (sub != null)
                {
                    Walk(sub, ref left, ref links);
                    try { sub.Delete(false); }
                    catch (Exception) { left++; }
                    continue;
                }
                try { e.Attributes = FileAttributes.Normal; e.Delete(); }
                catch (Exception) { left++; }
            }
        }
    }

    // The customer's secret in the Key Vault: deleted only when asked, because other PCs get their customers from it.
    public static class OffboardVault
    {
        public const string Why = "Other PCs that get their customers from the vault lose this customer too. The vault keeps a deleted secret for its retention days (soft delete), so an administrator can still bring it back.";

        public static string Delete(IVaultHttp http, Func<string> token, VaultTarget target, string customer)
        {
            string name = VaultCustomers.SecretName(customer);
            string url = target.BaseUrl + "/secrets/" + Uri.EscapeDataString(name) + "?" + VaultAddress.Api;
            WebReply r = http.Send("DELETE", url, token(), null);
            if (r.Status == 404) return "The vault has no secret " + name + " any more";
            if (r.Status < 200 || r.Status > 299) throw KeyVaultStore.Fail(r, "delete the secret " + name);
            return "Deleted the secret " + name + " in " + target.Display + ". The vault keeps it for its retention days";
        }
    }
}
