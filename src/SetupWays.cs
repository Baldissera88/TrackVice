namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Runtime.Serialization;
    using System.Runtime.Serialization.Json;
    using System.Text;

    // How the devices of a customer get the agent: Intune (a platform script), an SCCM task sequence, both, or later.
    // The Devices step of Set up a customer asks this one question; Both runs Intune, then the task sequence, as two
    // sub-steps with their own done marks.
    public static class SetupWays
    {
        public const string Intune = "intune", TaskSequence = "ts", Both = "both", Later = "later";
        public static readonly string[] All = { Intune, TaskSequence, Both, Later };

        // A server name as kept: empty stays empty (Normalize would make it "." for this PC), and a name that cannot
        // be a server is dropped.
        public static string CleanServer(string server)
        {
            if ((server ?? "").Trim().TrimStart('\\').Trim().Length == 0) return "";
            return SccmServerName.Problem(server) == null ? SccmServerName.Normalize(server) : "";
        }

        public static bool Known(string way)
        {
            return Array.IndexOf(All, way ?? "") >= 0;
        }

        public static string Title(string way)
        {
            switch (way)
            {
                case Intune: return "Intune / Autopilot";
                case TaskSequence: return "SCCM task sequence";
                case Both: return "Both";
                case Later: return "I do this later";
                default: return "";
            }
        }

        // The sub-steps of a way, in the order they run.
        public static List<string> SubSteps(string way)
        {
            List<string> l = new List<string>();
            if (way == Intune || way == Both) l.Add(Intune);
            if (way == TaskSequence || way == Both) l.Add(TaskSequence);
            return l;
        }

        public static bool SubDone(SetupWizardState s, string sub)
        {
            return sub == Intune ? s.IntuneDone : sub == TaskSequence && s.TsDone;
        }

        // The sub-step to work on now: the first one of the way that is not done, or null when all are (or for Later).
        public static string Current(SetupWizardState s)
        {
            foreach (string sub in SubSteps(s.Way)) if (!SubDone(s, sub)) return sub;
            return null;
        }

        // True when the Devices step has done what the chosen way asks. Later is done at once: the customer is usable.
        public static bool AllDone(SetupWizardState s)
        {
            if (!Known(s.Way)) return false;
            return Current(s) == null;
        }

        // Sets DevicesDone from the sub-steps.
        public static void Sync(SetupWizardState s)
        {
            s.DevicesDone = s.CustomerDone && AllDone(s);
        }

        // Chooses a way. Sub-steps already done stay done, so adding the other way later makes nothing twice.
        public static void Choose(SetupWizardState s, string way)
        {
            if (!Known(way)) throw new SetupException("Choose how the devices are installed.");
            s.Way = way;
            if (way != Later && s.Target == SetupWizard.TargetTaskSequence) s.Target = SetupWizard.TargetAutopilot;
            Sync(s);
        }

        // The way a destination starts with: a file share is reached on the company network, which is where task
        // sequences run; Azure fits Autopilot devices anywhere.
        public static string Default(string destination)
        {
            return destination == SetupDestinations.Share ? TaskSequence : Intune;
        }

        // Whether the Intune part still needs the customer's Intune sign-in now.
        public static bool IntuneNow(SetupWizardState s)
        {
            return Current(s) == Intune && SetupWizard.UsesIntune(s.Target);
        }

        // One line each: what the way needs, and what happens. They must be true for the destination.
        public static string Needs(string way, string destination)
        {
            string intune = "An account that may add scripts in the customer's Intune (the role Intune Administrator).";
            string ts = "This PC can reach the SMS Provider of the site, and your Windows account may edit task sequences and packages.";
            if (destination == SetupDestinations.Share) intune = "Devices on your network that can reach the file share, and an Intune Administrator account.";
            switch (way)
            {
                case Intune: return intune;
                case TaskSequence: return ts;
                case Both: return "Both of the above: an Intune Administrator account, and this PC can reach the SMS Provider.";
                case Later: return "Nothing now.";
                default: return "";
            }
        }

        public static string Happens(string way, string customer)
        {
            string who = string.IsNullOrEmpty(customer) ? "the customer" : customer;
            switch (way)
            {
                case Intune: return "TrackVice adds a script in Intune" + (string.IsNullOrEmpty(customer) ? "" : " (" + ScriptNames.Name(customer) + ", under Platform scripts)") + " and assigns it, so new devices install the agent during setup.";
                case TaskSequence: return "TrackVice makes the package " + TsAgentPackage.Name + " on the site and adds two steps to the task sequence you pick, after you confirm. Undo puts it back.";
                case Both: return "Intune first, then the task sequence, each with its own done mark.";
                case Later: return who + " is saved and usable. Customers and Check my setup show what is missing, with their own buttons.";
                default: return "";
            }
        }

        public const string InternetWarning = "A file share is only reached from your network. Autopilot devices on the internet cannot upload to it: choose Azure for those.";
        // On a PC that has Hosted storage, your own web server is a choice too (OldWays.ReceiverOffered).
        public const string InternetWarningServer = "A file share is only reached from your network. Autopilot devices on the internet cannot upload to it: choose Azure or your own web server for those.";

        // The note for a way that does not fit the destination, or null. It does not block: it asks to confirm.
        public static string Warning(string destination, string way)
        {
            if (destination != SetupDestinations.Share) return null;
            return way == Intune || way == Both ? InternetWarning : null;
        }

        // What the page says about the steps before they are added. The line about the code in the command line is true of
        // a package without the file with the code: it is not said before there is a package, because the one TrackVice
        // makes has that file, and the page says so.
        public static string PlanShown(string plan, bool hasPackage)
        {
            string p = plan ?? "";
            if (hasPackage) return p;
            List<string> keep = new List<string>();
            foreach (string line in p.Split('\n')) if (line != TsAgentPlan.CodeInCommandLine) keep.Add(line);
            return string.Join("\n", keep.ToArray()).Trim('\n');
        }

        // True when the warning is on the page and not confirmed yet.
        public static bool NeedsShareOk(SetupWizardState s)
        {
            return Warning(s.Destination, s.Way) != null && !s.ShareIntuneOk && !s.IntuneDone;
        }

        // The text of the main button while the task sequence sub-step is open: it does the next thing to do.
        public static string TsButton(bool connected, bool hasPackage, bool packageCurrent)
        {
            if (!connected) return "Connect";
            if (!hasPackage) return "Make the package";
            if (!packageCurrent) return "Update the package";
            return "Add the steps";
        }

        // Why the task sequence sub-step's main button cannot be pressed, or null.
        public static string TsBlocked(WizardGate g)
        {
            if (!g.TsConnected) return (g.TsServer ?? "").Trim().Length == 0 ? "Type the name of the SMS Provider server." : null;
            if (!g.TsHasPackage && (g.TsSource ?? "").Trim().Length == 0) return "Type a source folder for the package.";
            if (!g.TsHasPackage && InUploadShare(g.TsSource, g.TsUploadShare)) return "Choose a source folder outside the upload share.";
            if (g.TsHasPackage && g.TsPackageCurrent)
            {
                if (g.TsProblem != null) return "The steps cannot be made for this customer: see above.";
                if (!g.TsChosen) return "Pick the task sequence.";
            }
            return null;
        }

        // The guide never makes a package whose source is the upload share or a folder in it: devices write there, and
        // their uploads would go to every distribution point. (The task sequence window warns; this path refuses.)
        public static bool InUploadShare(string source, string uploadShare)
        {
            if (string.IsNullOrEmpty(uploadShare) || (source ?? "").Trim().Length == 0) return false;
            return TsAgentSetup.UploadsInSource(source, null, uploadShare) != null;
        }

        // The package needs to be made or updated before the steps: missing, older than this TrackVice, of a version
        // that cannot be read, or without the file of the customer code that the steps would read.
        public static bool PackageCurrent(TsAgentState st, TsAgentSetup setup, TsAgentTarget target)
        {
            if (st == null || st.Package == null) return false;
            if (!SemVer.IsValid(st.PackageVersion) || st.Older) return false;
            if (target != null && !target.IsShare && setup != null && setup.UseCodeFile && TsAgentPackage.SafeCode(target.Code))
                return setup.CodeInPackage(st.Package.PackageId, target.Code);
            return true;
        }

        // The source folder to suggest for a new package: the one of the package on the site, the one used last time,
        // or a folder of its own on the SMS Provider's server. Never the upload share or a folder in it: devices may add
        // files there, and their uploads would go to every distribution point.
        public static string SuggestSource(string packageSource, string remembered, string smsServer, string uploadShare)
        {
            if (!string.IsNullOrEmpty(packageSource)) return packageSource;
            string r = (remembered ?? "").Trim();
            if (r.Length > 0 && TsAgentSetup.CheckSource(r) == null && TsAgentSetup.UploadsInSource(r, null, uploadShare) == null) return r;
            string server = SccmServerName.Problem(smsServer) == null ? SccmServerName.Normalize(smsServer) : "";
            if (server.Length == 0 || SccmServerName.IsLocal(server)) return "";
            return "\\\\" + server + "\\Sources\\TrackVice";
        }

        // The two steps in plain words, for the page and the confirm.
        public static List<string> PlainSteps()
        {
            List<string> l = new List<string>();
            l.Add("After Partition Disk: start the agent in Windows PE, so the device shows up from the first minutes.");
            l.Add("After Setup Windows and ConfigMgr: start it again in Windows, after the restart that ended it in Windows PE.");
            l.Add("Both continue on error, so the task sequence never stops because of TrackVice.");
            return l;
        }

        // What the devices of a customer are tested with, per way, as short lines.
        public static List<string> TestSteps(SetupWizardState s)
        {
            List<string> l = new List<string>();
            bool intune = s.Way == Intune || s.Way == Both;
            bool ts = s.Way == TaskSequence || s.Way == Both;
            if (s.Way == Later)
            {
                l.Add("Nothing to test yet. When you are ready, open Customers and choose Add Intune or Add a task sequence for " + s.Customer + ".");
                return l;
            }
            if (ts)
            {
                string seq = s.TsSequence.Length > 0 ? " " + s.TsSequence : "";
                if (s.TsDone && s.TsPackageId.Length == 0) l.Add("Add the step to the task sequence" + seq + ", after Partition Disk and again after Setup Windows and ConfigMgr.");
                l.Add("Start the task sequence" + seq + " on one device; it shows here within a minute of Partition Disk.");
            }
            if (intune)
            {
                if (s.Target == SetupWizard.TargetNone)
                {
                    l.Add("On a test PC, in PowerShell as administrator, run the script. Or add it to Intune as a platform script: system context, no signature check, 64-bit PowerShell.");
                }
                else
                {
                    string group = s.Target == SetupWizard.TargetGroup && s.GroupName.Length > 0 ? " that is in the group " + s.GroupName : "";
                    l.Add("Enroll or reset one device" + group + " with Autopilot. Intune hands out the script during setup, which can take a few minutes.");
                }
            }
            l.Add("This page turns green when the device has sent its progress. Then choose Open the device list.");
            return l;
        }
    }

    // The line at the top of every step, and the sentence at the bottom of it.
    public static class SetupWords
    {
        // Who the setup is for and where its devices' progress goes, such as "Nørdvind · file share \\NV-SCCM\TrackVice$".
        // name is the name typed so far, or empty; account the storage account of Hosted storage, or empty; c the
        // customer as kept, or null.
        public static string Context(SetupWizardState s, string name, string account, Customer c)
        {
            return Context(s, name, account, c, false);
        }

        // ownOrg: the customer is the organization of the person setting up (OwnOrganization), so no customer is named.
        public static string Context(SetupWizardState s, string name, string account, Customer c, bool ownOrg)
        {
            string who = s.Customer.Length > 0 ? s.Customer : (name ?? "").Trim().Length > 0 ? (name ?? "").Trim() : ownOrg ? "Your organization" : "New customer";
            who = Txt.Clean(who, 80, false) ?? "";
            string where;
            switch (s.Destination)
            {
                case SetupDestinations.Share:
                    where = s.Share.Length > 0 ? "file share " + s.Share : "a file share in your network";
                    break;
                case SetupDestinations.Intune:
                    where = "read from Intune, nothing installed";
                    break;
                case SetupDestinations.Status:
                    where = "status through Intune";
                    break;
                case SetupDestinations.Azure:
                    if (c != null && !Customer.Blank(c.AgentLocation) && ReceiverStore.IsReceiver(c.AgentLocation)) where = "your own web server " + Host(c.AgentLocation);
                    else if (c != null && s.AddOnly && !Customer.Blank(c.AgentLocation) && StorageFinder.AccountOf(c.AgentLocation) != (account ?? "").ToLowerInvariant()) where = "Azure storage " + Host(c.AgentLocation);
                    else if (SetupWizard.InCustomerAzure(s))
                    {
                        where = ownOrg ? "your organization's storage" : "customer storage";
                        if (s.StorageAccount.Length > 0) where += " " + s.StorageAccount;
                    }
                    else where = account.Length > 0 ? "Hosted storage " + account : "Hosted storage";
                    break;
                default:
                    where = "where its devices send their progress is not chosen yet";
                    break;
            }
            return who + " \u00b7 " + where;
        }

        static string Host(string link)
        {
            try { return new Uri(CustomerRules.Where(link)).Host; }
            catch (Exception) { return ""; }
        }

        // The names of the two places for the data of an Azure customer, as the Storage step shows them.
        public const string CustomerStorage = "Customer storage (recommended)", OwnStorage = "Your organization's storage (recommended)", Hosted = "Hosted storage";
        public const string CustomerStorageText = "A storage account in the customer's own Azure, for this customer only. The customer owns the data and pays for it: usually less than 1 USD or EUR a month.";
        public const string OwnStorageText = "A storage account in your own Azure, for your own devices.";
        public const string HostedText = "One storage account in your Azure that holds all your customers, each in a private space. You then keep every customer's data and are their data processor.";
        public const string HostedOwnText = "One storage account in your Azure for every organization you follow, each in a private space of its own.";

        public const string HostedLaterText = "One storage account in your Azure that holds all your customers. Not available yet.";

        // The title and text of a place card: SetupWizard.PlaceCustomer or PlaceYours, in the words for ownOrg.
        public static string[] PlaceCard(string place, bool ownOrg)
        {
            return PlaceCard(place, ownOrg, true);
        }

        // hostedOffered false: the Hosted storage card is shown greyed out, with the text that says it is not available yet.
        public static string[] PlaceCard(string place, bool ownOrg, bool hostedOffered)
        {
            if (place == SetupWizard.PlaceYours) return new string[] { Hosted, !hostedOffered ? HostedLaterText : ownOrg ? HostedOwnText : HostedText };
            return ownOrg ? new string[] { OwnStorage, OwnStorageText } : new string[] { CustomerStorage, CustomerStorageText };
        }

        // True when the customer being set up is the organization of the person setting up. The tenants decide when
        // both are known: the tenant of the Intune sign-in (customerTenant) is the tenant of Hosted storage. Otherwise
        // "My own organization" on the welcome page (audience GettingStarted.Own) says so.
        public static bool OwnOrganization(string customerTenant, string hostedTenant, string audience)
        {
            string c = (customerTenant ?? "").Trim(), h = (hostedTenant ?? "").Trim();
            Guid a, b;
            if (Guid.TryParse(c, out a) && Guid.TryParse(h, out b)) return a == b;
            return audience == GettingStarted.Own;
        }

        // A sentence about the customer, in the words for your own organization when that is who is set up.
        public static string For(string text, bool ownOrg)
        {
            if (!ownOrg || text == null) return text;
            return text.Replace("The customer's", "Your organization's").Replace("the customer's", "your organization's");
        }

        // "the customer's" or "your organization's", for a sentence about the customer's Azure.
        public static string Whose(bool ownOrg)
        {
            return ownOrg ? "your organization's" : "the customer's";
        }

        // Beside Sign in again: the account, and the tenant by its name, with its ID when the name is not known or to tell
        // two apart. tenantName is what SetupWizard.TenantName gives, or empty.
        public static string SignedIn(string account, string tenantName, string tid)
        {
            string t = "Signed in" + (string.IsNullOrEmpty(account) ? "." : " as " + account + ".");
            string n = (tenantName ?? "").Trim();
            if (n.Length > 0) t += "\nTenant: " + n;
            if (!string.IsNullOrEmpty(tid)) t += "\nTenant ID: " + tid;
            return t + (t.IndexOf('\n') > 0 ? "\n" : " ") + "Another account or a new role? Choose Sign in again.";
        }

        // One sentence for the bottom of a step: what the main button does, and what comes after it.
        public static string Next(SetupWizardState s, string step, bool storageSaved)
        {
            return Next(s, step, storageSaved, false);
        }

        public static string Next(SetupWizardState s, string step, bool storageSaved, bool ownOrg)
        {
            string after = After(s, step);
            if (ownOrg && after == "you name the customer.") after = "you name your organization.";
            switch (step)
            {
                case SetupWizard.Where:
                    return "Next: " + after;
                case SetupWizard.SignIn:
                    return "Next: " + after;
                case SetupWizard.Storage:
                    if (s.Destination == SetupDestinations.Share)
                        return s.StorageDone ? "Next: " + after : "Use this share checks that this PC can write there and copies TrackVice to it; then " + after;
                    if (SetupWizard.InCustomerAzure(s))
                        return s.StorageDone ? "Next: " + after : "Set up storage finds or makes the storage account in " + Whose(ownOrg) + " subscription and puts TrackVice there for the devices to download, in about a minute; then " + after;
                    return s.StorageDone || storageSaved ? "Next: " + after : "Set up storage makes the storage account and puts TrackVice there for the devices, in about a minute; then " + after;
                case SetupWizard.Customer:
                    if (s.CustomerDone) return "Next: " + after;
                    if (s.Destination == SetupDestinations.Share) return "TrackVice saves the customer with the share and makes the script for its devices. Next " + after;
                    if (SetupWizard.InCustomerAzure(s)) return "TrackVice saves the customer, with the access its devices need to send their progress. Next you choose which devices get the agent.";
                    if (s.Destination == SetupDestinations.Azure) return "TrackVice saves the customer and makes its private space in Hosted storage and its customer code. Next you choose which devices get the agent.";
                    return "TrackVice saves the customer in your list. Next " + after;
                case SetupWizard.Devices:
                    if (s.Way == SetupWays.Later && SetupDestinations.Find(s.Destination) as ISetupDevicesWork == null)
                        return "Next saves " + (s.Customer.Length > 0 ? s.Customer : "the customer") + " as it is; Customers has the buttons for the rest.";
                    if (s.DevicesDone) return "Next: " + after;
                    if (SetupDestinations.Find(s.Destination) is ISetupDevicesWork) return "Add to Intune adds the remediation and assigns it; then " + after;
                    string sub = SetupWays.Current(s);
                    if (!SetupWays.Known(s.Way)) return "Choose a way above; the button below then does its first part.";
                    if (s.Way == SetupWays.Later) return "Next saves " + (s.Customer.Length > 0 ? s.Customer : "the customer") + " as it is; Customers has the buttons for the rest.";
                    string then = s.Way == SetupWays.Both && sub == SetupWays.Intune ? "then the task sequence." : "then " + after;
                    if (sub == SetupWays.Intune)
                        return (SetupWizard.UsesIntune(s.Target) ? "Add to Intune adds the script in Intune and assigns it; " : "Next keeps the script for you to add; ") + then;
                    return "The button below connects, makes the package, and adds the steps after you confirm; " + then;
                default:
                    return s.FirstDeviceSeen || s.Way == SetupWays.Later ? "Close when you like: the customer stays in Customers." : "You can close this window: the first device shows up in the device list too.";
            }
        }

        // The sentence for the task sequence sub-step, by what the main button does now.
        public static string TsNext(SetupWizardState s, bool connected, bool hasPackage, bool packageCurrent, string sequence)
        {
            string seq = string.IsNullOrEmpty(sequence) ? "the task sequence" : sequence;
            if (!connected) return "Connect reads the packages and task sequences of the site and changes nothing; then TrackVice makes or updates its package.";
            if (!hasPackage) return "Make the package copies TrackVice to the source folder and sends it to the ticked distribution point groups; then you add the steps.";
            if (!packageCurrent) return "Update the package puts this TrackVice in it and sends it to its distribution points again; then you add the steps.";
            return "Add the steps shows what changes in " + seq + " and asks first; then " + (s.Way == SetupWays.Both && !s.IntuneDone ? "Intune." : "you test with one device.");
        }

        static string After(SetupWizardState s, string step)
        {
            string n = SetupWizard.Next(s, step);
            switch (n)
            {
                case SetupWizard.SignIn: return "you sign in. Signing in changes nothing.";
                case SetupWizard.Storage: return s.Destination == SetupDestinations.Share ? "you give the path of the file share."
                    // The sign-in to Azure is asked there, under another app name: said before it comes.
                    : step == SetupWizard.SignIn && SetupWizard.InCustomerAzure(s) && !s.StorageDone ? "you sign in to Azure, for the storage." : "TrackVice finds or makes the storage.";
                case SetupWizard.Customer: return "you name the customer.";
                case SetupWizard.Devices: return "you choose how the devices are installed.";
                default: return "you test with one device.";
            }
        }
    }

    // ---------- what each customer has, as recorded on this PC ----------

    // How the devices of one customer were set up from this PC: names and IDs only, never a code or a link.
    [DataContract(Namespace = "")]
    public sealed class CustomerWay
    {
        [DataMember(Order = 1)] public string Customer = "";
        [DataMember(Order = 2, EmitDefaultValue = false)] public bool Intune;
        [DataMember(Order = 3, EmitDefaultValue = false)] public string IntuneGroup = "";
        [DataMember(Order = 4, EmitDefaultValue = false)] public bool IntuneMyself;
        [DataMember(Order = 5, EmitDefaultValue = false)] public string ScriptId = "";
        [DataMember(Order = 6, EmitDefaultValue = false)] public string ScriptTenant = "";
        [DataMember(Order = 7, EmitDefaultValue = false)] public bool Ts;
        [DataMember(Order = 8, EmitDefaultValue = false)] public string TsName = "";
        [DataMember(Order = 9, EmitDefaultValue = false)] public string TsId = "";
        [DataMember(Order = 10, EmitDefaultValue = false)] public string TsServer = "";
        [DataMember(Order = 11, EmitDefaultValue = false)] public string TsPackageId = "";
        [DataMember(Order = 12, EmitDefaultValue = false)] public bool TsByHand;
        // The Entra ID group the script was assigned to (2.8.1), so overlaps are found by ID, not by name.
        [DataMember(Order = 13, EmitDefaultValue = false)] public string IntuneGroupId = "";
        // The source folder of the TrackVice package on this customer's site (3.1.4), so its card can say when the package
        // is older than this TrackVice. A share path, nothing secret. An older TrackVice does not know it and leaves it out.
        [DataMember(Order = 14, EmitDefaultValue = false)] public string TsSource;
    }

    // The ways of every customer, kept as one setting of this Windows account (CustomerWays.Pref). Nothing secret.
    public sealed class CustomerWays
    {
        public const string Pref = "CustomerWays";
        public const int MaxText = 256 * 1024, MaxCustomers = 500, MaxField = 200;
        readonly List<CustomerWay> list = new List<CustomerWay>();

        public List<CustomerWay> All
        {
            get { return new List<CustomerWay>(list); }
        }

        public static CustomerWays Parse(string text)
        {
            CustomerWays w = new CustomerWays();
            if (string.IsNullOrEmpty(text) || text.Length > MaxText) return w;
            List<CustomerWay> got = null;
            try
            {
                using (MemoryStream ms = new MemoryStream(Encoding.UTF8.GetBytes(text)))
                    got = (List<CustomerWay>)new DataContractJsonSerializer(typeof(List<CustomerWay>)).ReadObject(ms);
            }
            catch (Exception) { got = null; }
            if (got == null) return w;
            foreach (CustomerWay x in got)
            {
                if (x == null || w.list.Count >= MaxCustomers) continue;
                Clean(x);
                if (x.Customer.Length == 0 || w.Find(x.Customer) != null) continue;
                w.list.Add(x);
            }
            return w;
        }

        // What the setting holds is shown on the Customers page: cleaned and cut, and IDs only when they are IDs.
        static void Clean(CustomerWay x)
        {
            x.Customer = Txt.Clean(x.Customer ?? "", MaxField, false) ?? "";
            x.IntuneGroup = Txt.Clean(x.IntuneGroup ?? "", MaxField, false) ?? "";
            x.TsName = Txt.Clean(x.TsName ?? "", MaxField, false) ?? "";
            x.ScriptId = GraphClient.IsGuid(x.ScriptId) ? x.ScriptId.Trim() : "";
            x.ScriptTenant = GraphClient.IsGuid(x.ScriptTenant) ? x.ScriptTenant.Trim() : "";
            x.IntuneGroupId = GraphClient.IsGuid(x.IntuneGroupId) ? x.IntuneGroupId.Trim() : "";
            x.TsId = TsReader.SafeId(x.TsId) ? x.TsId : "";
            x.TsPackageId = TsReader.SafeId(x.TsPackageId) ? x.TsPackageId : "";
            x.TsServer = SetupWays.CleanServer(x.TsServer);
            x.TsSource = CleanSource(x.TsSource);
        }

        // A source folder is kept only when it is a share path the package could have: else nothing (null, so the setting
        // does not grow a field for a customer without one).
        public static string CleanSource(string folder)
        {
            string f = (folder ?? "").Trim();
            if (f.Length == 0 || f.Length > 260 || TsAgentSetup.CheckSource(f) != null) return null;
            foreach (char c in f) if (c < 0x20) return null;
            return f;
        }

        // The source folder of the package on the customer's site was used with success: its card looks there.
        public void RecordSource(string customer, string folder)
        {
            if (string.IsNullOrEmpty(customer)) return;
            string f = CleanSource(folder);
            if (f == null) return;
            Get(customer).TsSource = f;
        }

        public string Text()
        {
            using (MemoryStream ms = new MemoryStream())
            {
                new DataContractJsonSerializer(typeof(List<CustomerWay>)).WriteObject(ms, list);
                return Encoding.UTF8.GetString(ms.ToArray());
            }
        }

        public CustomerWay Find(string customer)
        {
            string n = (customer ?? "").Trim();
            foreach (CustomerWay x in list) if (string.Equals(x.Customer, n, StringComparison.OrdinalIgnoreCase)) return x;
            return null;
        }

        CustomerWay Get(string customer)
        {
            CustomerWay x = Find(customer);
            if (x != null) return x;
            x = new CustomerWay();
            x.Customer = (customer ?? "").Trim();
            if (list.Count >= MaxCustomers) list.RemoveAt(0);
            list.Add(x);
            return x;
        }

        public void RecordIntune(string customer, string group, bool myself, string scriptId, string tenant)
        {
            RecordIntune(customer, group, myself, scriptId, tenant, "");
        }

        public void RecordIntune(string customer, string group, bool myself, string scriptId, string tenant, string groupId)
        {
            if (string.IsNullOrEmpty(customer)) return;
            CustomerWay x = Get(customer);
            x.Intune = true;
            x.IntuneMyself = myself;
            x.IntuneGroup = myself ? "" : group ?? "";
            if (!myself && GraphClient.IsGuid(scriptId)) x.ScriptId = scriptId.Trim();
            if (!myself && GraphClient.IsGuid(tenant)) x.ScriptTenant = tenant.Trim();
            x.IntuneGroupId = !myself && GraphClient.IsGuid(groupId) ? groupId.Trim() : "";
            Clean(x);
        }

        public void RecordTs(string customer, string name, string id, string server, string packageId, bool byHand)
        {
            if (string.IsNullOrEmpty(customer)) return;
            CustomerWay x = Get(customer);
            x.Ts = true;
            x.TsByHand = byHand;
            x.TsName = byHand ? "" : name ?? "";
            x.TsId = byHand ? "" : id ?? "";
            x.TsServer = server ?? "";
            x.TsPackageId = byHand ? "" : packageId ?? "";
            Clean(x);
        }

        // What a run of Set up a customer did, recorded for its customer. Later records nothing.
        public void Record(SetupWizardState s)
        {
            if (s == null || s.Customer.Length == 0) return;
            if (s.IntuneDone && s.Destination != SetupDestinations.Status)
                RecordIntune(s.Customer, s.GroupName.Length > 0 ? s.GroupName : AddCustomerRun.GroupName, s.Target == SetupWizard.TargetNone, s.ScriptId, s.ScriptTenant, s.GroupId);
            if (s.TsDone) RecordTs(s.Customer, s.TsSequence, s.TsSequenceId, s.TsServer, s.TsPackageId, s.TsSequenceId.Length == 0);
        }

        // Undo put the task sequence back: the steps recorded for it are gone. Another task sequence stays recorded.
        public void ForgetTs(string customer, string sequenceId)
        {
            CustomerWay x = Find(customer);
            if (x == null || !x.Ts) return;
            if (x.TsId.Length > 0 && !string.Equals(x.TsId, (sequenceId ?? "").Trim(), StringComparison.OrdinalIgnoreCase)) return;
            x.Ts = x.TsByHand = false;
            x.TsName = x.TsId = x.TsPackageId = "";
        }

        public void Rename(string from, string to)
        {
            CustomerWay x = Find(from);
            if (x == null || string.IsNullOrEmpty(to)) return;
            CustomerWay clash = Find(to);
            if (clash != null && clash != x) list.Remove(clash);
            x.Customer = to.Trim();
            Clean(x);
        }

        public void Remove(string customer)
        {
            CustomerWay x = Find(customer);
            if (x != null) list.Remove(x);
        }

        // Two customers became one (3.1.5): the record of from goes to to when to has none that says anything; else the
        // one of to stays, and the one of from goes only when it says nothing. False when both say something: nothing changed.
        public bool Join(string from, string to)
        {
            CustomerWay x = Find(from), y = Find(to);
            if (x == null || x == y) return true;
            if (!CustomerMerge.Holds(x)) { list.Remove(x); return true; }
            if (CustomerMerge.Holds(y)) return false;
            Rename(from, to);
            return true;
        }

        public const string NotSetUp = "Not set up yet";

        // The lines for a customer's row, in words. intuneThere and tsThere are what a live check found (null: not checked).
        public static List<string> Lines(CustomerWay x, bool? intuneThere, bool? tsThere)
        {
            List<string> l = new List<string>();
            if (x != null && x.Intune)
            {
                string t = x.IntuneMyself ? "Intune: you add the script yourself" : "Intune: script assigned to " + (x.IntuneGroup.Length > 0 ? x.IntuneGroup : AddCustomerRun.GroupName);
                if (intuneThere == false) t = "Intune: the script " + ScriptNames.Name(x.Customer) + " is not in Intune any more";
                else if (intuneThere == true) t += " (checked just now)";
                l.Add(t);
            }
            if (x != null && x.Ts)
            {
                string t = x.TsByHand || x.TsName.Length == 0 ? "Task sequence: steps added by hand" : "Task sequence: " + x.TsName;
                if (tsThere == false) t = "Task sequence: the TrackVice steps are not in " + (x.TsName.Length > 0 ? x.TsName : "the task sequence") + " any more";
                else if (tsThere == true) t += " (checked just now)";
                l.Add(t);
            }
            if (l.Count == 0) l.Add(NotSetUp);
            return l;
        }

        // Whether the live check can say anything about the script of x: it was added from this PC in the tenant that
        // is signed in now. Another tenant says nothing (null).
        public static bool CanCheckIntune(CustomerWay x, string signedTenant)
        {
            return x != null && x.Intune && !x.IntuneMyself && x.ScriptId.Length > 0 && x.ScriptTenant.Length > 0
                && string.Equals(x.ScriptTenant, (signedTenant ?? "").Trim(), StringComparison.OrdinalIgnoreCase);
        }

        // Which customers each sign-in that is held can be asked about: those whose script this PC added in the tenant of that
        // sign-in. A tenant is asked once, and a sign-in whose tenant cannot be read is left out. tenantOf gives the tenant ID.
        public static List<LiveCheck> LiveChecks(List<CustomerWay> all, List<WebSignIn> held, Func<WebSignIn, string> tenantOf)
        {
            List<LiveCheck> r = new List<LiveCheck>();
            if (all == null || held == null) return r;
            foreach (WebSignIn s in held)
            {
                string tenant;
                try { tenant = (tenantOf(s) ?? "").Trim(); }
                catch (Exception) { continue; }
                if (tenant.Length == 0 || r.Exists(delegate (LiveCheck c) { return string.Equals(c.Tenant, tenant, StringComparison.OrdinalIgnoreCase); })) continue;
                List<CustomerWay> check = all.FindAll(delegate (CustomerWay x) { return CanCheckIntune(x, tenant); });
                if (check.Count == 0) continue;
                LiveCheck one = new LiveCheck();
                one.SignIn = s;
                one.Tenant = tenant;
                one.Customers = check;
                r.Add(one);
            }
            return r;
        }

        // What the live check found: the script of that name in Intune is still the one this PC added.
        public static bool? IntuneThere(CustomerWay x, string signedTenant, string foundScriptId)
        {
            if (!CanCheckIntune(x, signedTenant)) return null;
            return string.Equals(x.ScriptId, (foundScriptId ?? "").Trim(), StringComparison.OrdinalIgnoreCase);
        }

        public static bool HasIntune(CustomerWay x)
        {
            return x != null && x.Intune;
        }

        public static bool HasTs(CustomerWay x)
        {
            return x != null && x.Ts;
        }
    }

    // One look at Intune with a sign-in that is held: its tenant, and the customers whose script was added there.
    public sealed class LiveCheck
    {
        public WebSignIn SignIn;
        public string Tenant = "";
        public List<CustomerWay> Customers = new List<CustomerWay>();
    }

    // ---------- the run's part of the ways ----------

    public sealed partial class SetupWizardRun
    {
        // The step names of the notes of each sub-step, for the checklists of the last page.
        public const string NotesIntune = SetupWizard.Devices, NotesTs = "devices-ts", NotesLater = "devices-later";

        public void ChooseWay(string way)
        {
            SetupWays.Choose(State, way);
            if (way == SetupWays.Later)
            {
                State.Forget(NotesLater);
                State.Note(NotesLater, "Devices: you do this later", State.Customer + " is saved and usable. Customers and Check my setup show what is missing.", "", false);
            }
            else State.Forget(NotesLater);
        }

        // Starts a run that adds a way to a customer that exists: only the Devices step and the last page. What the
        // customer has stays; the record of this PC says which ways are there, so nothing is made twice.
        public static SetupWizardState ForAdd(Customer c, string way, CustomerWay rec, bool hasCode)
        {
            if (c == null) throw new SetupException("Choose a customer first.");
            if (way != SetupWays.Intune && way != SetupWays.TaskSequence) throw new SetupException("Choose Intune or a task sequence.");
            bool share = !Customer.Blank(c.AgentLocation) && ShareStorage.KindOf(c.AgentLocation) == SharePathKind.Unc;
            if (!share && !hasCode) throw new SetupException(c.Name + " has no customer code on this PC. Open Set up a customer to make one.");
            SetupWizardState s = new SetupWizardState();
            s.AddOnly = true;
            s.Destination = share ? SetupDestinations.Share : SetupDestinations.Azure;
            s.Customer = c.Name;
            s.Tenant = c.Tenant ?? "";
            s.Share = share ? ShareStorage.Normalize(c.AgentLocation) : "";
            s.StorageDone = s.CustomerDone = true;
            s.Target = SetupWizard.TargetAutopilot;
            s.TsServer = c.SccmServer ?? "";
            bool hasIntune = CustomerWays.HasIntune(rec), hasTs = CustomerWays.HasTs(rec);
            // The other way, when it is there, is part of this run as done; the one to add is not.
            s.IntuneDone = way != SetupWays.Intune && hasIntune;
            s.TsDone = way != SetupWays.TaskSequence && hasTs;
            s.Way = way == SetupWays.Intune ? (hasTs ? SetupWays.Both : SetupWays.Intune) : (hasIntune ? SetupWays.Both : SetupWays.TaskSequence);
            if (rec != null)
            {
                s.ScriptId = rec.ScriptId;
                s.ScriptTenant = rec.ScriptTenant;
                if (rec.IntuneGroup.Length > 0) s.GroupName = rec.IntuneGroup;
                s.TsSequence = rec.TsName;
                s.TsSequenceId = rec.TsId;
                s.TsPackageId = rec.TsPackageId;
                if (rec.TsServer.Length > 0) s.TsServer = rec.TsServer;
            }
            s.Step = SetupWizard.Devices;
            s.StartedUtc = DateTime.UtcNow;
            SetupWays.Sync(s);
            return s;
        }

        // Who the task sequence steps are for: the share of a share customer, else the customer code kept on this PC.
        public TsAgentTarget TsTarget()
        {
            if (State.Destination == SetupDestinations.Share) return TsAgentTarget.ForShare(State.Customer, State.Share, null);
            return TsAgentTarget.ForCode(State.Customer, Code);
        }

        // Makes the package, or updates it, with the task sequence window's logic (TsAgentSetup).
        public TsResult RunTsPackage(TsAgentSetup setup, TsAgentState st, string source, List<SmsDpGroup> groups)
        {
            if (setup == null || st == null) throw new SetupException("Connect to the SMS Provider first.");
            TsAgentTarget target = TsTarget();
            if (st.Package == null && target.IsShare && SetupWays.InUploadShare(source, target.Share))
                throw new SetupException("The source folder is in the upload share " + target.Share + ". Devices write there, and their uploads would go to every distribution point. Use a folder of its own, such as \\\\server\\Sources\\TrackVice.");
            TsResult r = setup.MakePackage(st, source, groups ?? new List<SmsDpGroup>(), TsTarget());
            if (r.Done)
            {
                State.TsPackageId = r.PackageId ?? "";
                State.TsSource = st.Package != null && !string.IsNullOrEmpty(st.Package.SourcePath) ? st.Package.SourcePath : (source ?? "").Trim();
                State.Forget(NotesTs);
                State.Note(NotesTs, "Package " + TsAgentPackage.Name + " (" + r.PackageId + ")", st.Package == null ? "Made on " + setup.Site.Name + ", with its files in " + State.TsSource + "." : "Updated with this TrackVice and sent to its distribution points.", "", st.Package != null);
            }
            return r;
        }

        // Adds the two steps (or finds them there) with the task sequence window's logic, and marks the sub-step done.
        public TsResult RunTsSteps(TsAgentSetup setup, string packageId, SmsTaskSequence seq, string server)
        {
            if (setup == null) throw new SetupException("Connect to the SMS Provider first.");
            if (seq == null) throw new SetupException("Pick the task sequence.");
            TsResult r = setup.AddSteps(seq.PackageId, seq.Name, packageId, TsTarget());
            if (!r.Done) return r;
            State.TsSequence = seq.Name ?? "";
            State.TsSequenceId = seq.PackageId ?? "";
            State.TsPackageId = packageId ?? "";
            State.TsServer = server ?? "";
            State.Note(NotesTs, "Steps in " + seq.Name, r.CopyPath != null ? "Added after Partition Disk and after Setup Windows and ConfigMgr. A copy of the task sequence from before is kept for Undo." : "They were there already. Nothing was changed.", "", r.CopyPath == null);
            State.TsDone = true;
            SetupWays.Sync(State);
            return r;
        }

        // The person adds the steps by hand from the command on the page: the sub-step is done, and says so.
        public void TsByHand()
        {
            if (TsTarget().Problem != null) throw new SetupException(TsTarget().Problem);
            State.TsSequence = State.TsSequenceId = State.TsPackageId = "";
            State.Forget(NotesTs);
            State.Note(NotesTs, "Task sequence steps", "You add them by hand, with the command on the Devices step.", "", false);
            State.TsDone = true;
            SetupWays.Sync(State);
        }

        // After Undo on the page: the steps are gone, so the sub-step is open again.
        public void TsUndone()
        {
            State.TsDone = false;
            State.Forget(NotesTs);
            SetupWays.Sync(State);
        }
    }
}
