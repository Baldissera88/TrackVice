namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.IO;
    using System.Runtime.Serialization;
    using System.Runtime.Serialization.Json;
    using System.Security.Cryptography;
    using System.Text;

    // ---------- where the devices send their progress ----------

    // One place the devices of a customer can send their progress to. The wizard asks nothing else of a destination:
    // its words for the first page and the steps it needs, in order. A new one is added with SetupDestinations.Register.
    public interface ISetupDestination
    {
        string Id { get; }
        string Title { get; }
        // One sentence each: what it needs, and what you get.
        string Needs { get; }
        string Gives { get; }
        bool Recommended { get; }
        // The steps of the wizard for this destination, from SetupWizard.Where to SetupWizard.Done.
        string[] Steps { get; }
        // True when the devices get the agent. False reads from Intune only, and nothing is installed.
        bool HasAgent { get; }
    }

    // A destination that puts something else in Intune than the agent script, such as a remediation, does that work
    // itself in the Devices step. The wizard does the sign-in, the customer and the tenant checks before it.
    public interface ISetupDevicesWork
    {
        // What the Devices step makes, in a sentence or two.
        string Plan(SetupWizardState s);
        // Makes it, and notes each thing with s.Note(SetupWizard.Devices, ...). Must find and use what is there when it
        // runs again. replace is asked before content that is there is replaced. web and token are those of api.
        void Run(SetupWizardState s, IntuneSetup api, IWeb web, Func<string> token, TenantGroup chosen, Func<bool> replace);
        // One sentence for the last page: what happens next and when.
        string Next { get; }
        // How to test with one device, as short lines.
        List<string> TestSteps(SetupWizardState s);
    }

    public sealed class SetupDestination : ISetupDestination
    {
        readonly string id, title, needs, gives;
        readonly bool recommended, agent;
        readonly string[] steps;

        public SetupDestination(string id, string title, string needs, string gives, bool recommended, bool agent, params string[] steps)
        {
            this.id = id;
            this.title = title;
            this.needs = needs;
            this.gives = gives;
            this.recommended = recommended;
            this.agent = agent;
            this.steps = steps;
        }

        public string Id { get { return id; } }
        public string Title { get { return title; } }
        public string Needs { get { return needs; } }
        public string Gives { get { return gives; } }
        public bool Recommended { get { return recommended; } }
        public bool HasAgent { get { return agent; } }
        public string[] Steps { get { return (string[])steps.Clone(); } }
    }

    public static class SetupDestinations
    {
        public const string Azure = "azure", Share = "share", Intune = "intune", Status = StatusDestination.Id;

        static readonly List<ISetupDestination> list = new List<ISetupDestination>(new ISetupDestination[]
        {
            new SetupDestination(Azure, "Azure",
                "An Azure subscription, the customer's or yours, where you may create a storage account.",
                "Every step and log line from each device, wherever it is, also during Autopilot at home.",
                true, true, SetupWizard.Where, SetupWizard.SignIn, SetupWizard.Storage, SetupWizard.Customer, SetupWizard.Devices, SetupWizard.Done),
            new SetupDestination(Share, "A file share in your network",
                "A folder on a file server that the devices can write to.",
                "The same detail as Azure, for devices on the company network: task sequences and Hybrid Autopilot.",
                false, true, SetupWizard.Where, SetupWizard.Storage, SetupWizard.Customer, SetupWizard.Devices, SetupWizard.Done),
            new SetupDestination(Intune, "No agent: Intune only",
                "An account that can read devices in Intune.",
                "What Intune reports about each Autopilot device. Nothing is installed, and there are no log lines.",
                false, false, SetupWizard.Where, SetupWizard.SignIn, SetupWizard.Customer, SetupWizard.Done),
            new StatusDestination(),
        });

        public static List<ISetupDestination> All
        {
            get { lock (list) return new List<ISetupDestination>(list); }
        }

        public static ISetupDestination Find(string id)
        {
            lock (list) foreach (ISetupDestination d in list) if (string.Equals(d.Id, id, StringComparison.OrdinalIgnoreCase)) return d;
            return null;
        }

        // Adds a destination, or replaces the one with the same ID. A destination whose steps the wizard does not know
        // is refused, since the window could not show them.
        public static void Register(ISetupDestination d)
        {
            if (d == null || string.IsNullOrEmpty(d.Id)) throw new ArgumentException("A destination needs an ID.");
            string[] steps = d.Steps ?? new string[0];
            if (steps.Length < 2 || steps[0] != SetupWizard.Where || steps[steps.Length - 1] != SetupWizard.Done)
                throw new ArgumentException("The steps of a destination start with " + SetupWizard.Where + " and end with " + SetupWizard.Done + ".");
            foreach (string s in steps) if (SetupWizard.Title(s, d.Id) == null) throw new ArgumentException("The wizard has no step called " + s + ".");
            lock (list)
            {
                for (int i = 0; i < list.Count; i++)
                    if (string.Equals(list[i].Id, d.Id, StringComparison.OrdinalIgnoreCase)) { list[i] = d; return; }
                list.Add(d);
            }
        }

        // Takes a destination out again. The four built in stay.
        public static void Remove(string id)
        {
            if (id == Azure || id == Share || id == Intune || id == Status) return;
            lock (list) list.RemoveAll(delegate (ISetupDestination d) { return string.Equals(d.Id, id, StringComparison.OrdinalIgnoreCase); });
        }
    }

    // ---------- what the wizard remembers ----------

    // One line of the checklist on the last page: what was made, and where to see it.
    [DataContract(Namespace = "")]
    public sealed class SetupMade
    {
        [DataMember(Order = 1)] public string Step = "";
        [DataMember(Order = 2)] public string Title = "";
        [DataMember(Order = 3, EmitDefaultValue = false)] public string Detail = "";
        // A page in the Azure portal or the Intune admin center, or empty.
        [DataMember(Order = 4, EmitDefaultValue = false)] public string Link = "";
        // True when it was there already and was used as it is.
        [DataMember(Order = 5, EmitDefaultValue = false)] public bool WasThere;
    }

    // Where the wizard is and what it has made, kept on this PC so that closing it and opening it again continues.
    // It holds names only: the account key, the links and the customer code stay where TrackVice keeps secrets.
    [DataContract(Namespace = "")]
    public sealed class SetupWizardState
    {
        [DataMember(Order = 1)] public string Destination = "";
        [DataMember(Order = 2)] public string Step = SetupWizard.Where;
        [DataMember(Order = 3, EmitDefaultValue = false)] public string Customer = "";
        [DataMember(Order = 4, EmitDefaultValue = false)] public string Tenant = "";
        [DataMember(Order = 5, EmitDefaultValue = false)] public string Share = "";
        [DataMember(Order = 6, EmitDefaultValue = false)] public string Target = "";
        [DataMember(Order = 7, EmitDefaultValue = false)] public string GroupId = "";
        [DataMember(Order = 8, EmitDefaultValue = false)] public string GroupName = "";
        [DataMember(Order = 9, EmitDefaultValue = false)] public bool StorageDone;
        [DataMember(Order = 10, EmitDefaultValue = false)] public bool CustomerDone;
        [DataMember(Order = 11, EmitDefaultValue = false)] public bool DevicesDone;
        [DataMember(Order = 12, EmitDefaultValue = false)] public bool FirstDeviceSeen;
        [DataMember(Order = 13, EmitDefaultValue = false)] public string FirstDevice = "";
        [DataMember(Order = 14, EmitDefaultValue = false)] public string ScriptId = "";
        [DataMember(Order = 15, EmitDefaultValue = false)] public string ScriptPath = "";
        [DataMember(Order = 16, EmitDefaultValue = false)] public string Started = "";
        [DataMember(Order = 17, EmitDefaultValue = false)] public List<SetupMade> Made = new List<SetupMade>();
        [DataMember(Order = 18, EmitDefaultValue = false)] public string Account = "";
        // The SHA-256 of the TrackVice.exe this wizard put on the share. A hash, not a secret.
        [DataMember(Order = 19, EmitDefaultValue = false)] public string ShareSha256 = "";
        // The tenant ID the person confirmed for a customer that had none.
        [DataMember(Order = 20, EmitDefaultValue = false)] public string ConfirmedTenant = "";
        // The tenant ID the platform script of ScriptId was added in.
        [DataMember(Order = 21, EmitDefaultValue = false)] public string ScriptTenant = "";
        // How the devices are installed (SetupWays), and the done mark of each sub-step.
        [DataMember(Order = 22, EmitDefaultValue = false)] public string Way = "";
        [DataMember(Order = 23, EmitDefaultValue = false)] public bool IntuneDone;
        [DataMember(Order = 24, EmitDefaultValue = false)] public bool TsDone;
        // The person read that a file share is not reached from the internet, and goes on with Intune.
        [DataMember(Order = 25, EmitDefaultValue = false)] public bool ShareIntuneOk;
        // A run that adds a way to a customer that exists: only the Devices step and the last page.
        [DataMember(Order = 26, EmitDefaultValue = false)] public bool AddOnly;
        // The task sequence sub-step: names and IDs of the site, never a code.
        [DataMember(Order = 27, EmitDefaultValue = false)] public string TsServer = "";
        [DataMember(Order = 28, EmitDefaultValue = false)] public string TsSequence = "";
        [DataMember(Order = 29, EmitDefaultValue = false)] public string TsSequenceId = "";
        [DataMember(Order = 30, EmitDefaultValue = false)] public string TsPackageId = "";
        [DataMember(Order = 31, EmitDefaultValue = false)] public string TsSource = "";
        // Azure only: where the storage is, SetupWizard.PlaceCustomer (a storage account in the customer's own Azure) or
        // SetupWizard.PlaceYours (Hosted storage). Empty in a state kept by 2.6.0 or before, which used Hosted storage.
        [DataMember(Order = 32, EmitDefaultValue = false)] public string Place = "";
        // The storage account in the customer's Azure and the tenant ID the Azure sign-in for it went to. Names only.
        [DataMember(Order = 33, EmitDefaultValue = false)] public string StorageAccount = "";
        [DataMember(Order = 34, EmitDefaultValue = false)] public string StorageTenant = "";
        // The names chosen on the Names cards, so that the guide opened again makes and finds the same things.
        [DataMember(Order = 35, EmitDefaultValue = false)] public List<SetupName> Names = new List<SetupName>();
        // How long the customer's storage keeps sessions and logs, and Live view summaries (Retention). 0: the defaults.
        [DataMember(Order = 36, EmitDefaultValue = false)] public int KeepDays;
        [DataMember(Order = 37, EmitDefaultValue = false)] public int LiveKeepDays;

        // When the last page first showed for a customer, as "time|customer".
        [DataMember(Order = 38, EmitDefaultValue = false)] public string Waiting = "";

        // When the wait for the first device of this customer began: now when it had not begun.
        public DateTime WaitingSince(DateTime nowUtc)
        {
            string w = Waiting ?? "";
            int bar = w.IndexOf('|');
            DateTime t;
            if (bar > 0 && w.Substring(bar + 1) == (Customer ?? "") && DateTime.TryParse(w.Substring(0, bar), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out t) && t <= nowUtc) return t;
            Waiting = nowUtc.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture) + "|" + (Customer ?? "");
            return nowUtc;
        }

        // The days chosen, or the defaults.
        public int SessionDays
        {
            get { int d = Retention.CleanSession(KeepDays); return d > 0 ? d : Retention.DefaultSessionDays; }
        }

        public int LiveDays
        {
            get { int d = Retention.CleanLive(LiveKeepDays); return d > 0 ? d : Retention.DefaultLiveDays; }
        }

        public DateTime StartedUtc
        {
            get
            {
                DateTime t;
                return DateTime.TryParse(Started, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out t) ? t : DateTime.MinValue;
            }
            set { Started = value.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture); }
        }

        public string Text()
        {
            using (MemoryStream ms = new MemoryStream())
            {
                new DataContractJsonSerializer(typeof(SetupWizardState)).WriteObject(ms, this);
                return Encoding.UTF8.GetString(ms.ToArray());
            }
        }

        // The state in the text, or a new one when the text is empty, damaged or of a destination that is gone.
        public static SetupWizardState Parse(string text)
        {
            SetupWizardState s = null;
            if (!string.IsNullOrEmpty(text) && text.Length < 256 * 1024)
            {
                try
                {
                    using (MemoryStream ms = new MemoryStream(Encoding.UTF8.GetBytes(text))) s = (SetupWizardState)new DataContractJsonSerializer(typeof(SetupWizardState)).ReadObject(ms);
                }
                catch (Exception) { s = null; }
            }
            if (s == null) return new SetupWizardState();
            s.Destination = s.Destination ?? "";
            s.Step = s.Step ?? SetupWizard.Where;
            s.Customer = s.Customer ?? "";
            s.Tenant = s.Tenant ?? "";
            s.Share = s.Share ?? "";
            s.Target = s.Target ?? "";
            s.GroupId = s.GroupId ?? "";
            s.GroupName = s.GroupName ?? "";
            s.FirstDevice = s.FirstDevice ?? "";
            s.ScriptId = s.ScriptId ?? "";
            s.ScriptPath = s.ScriptPath ?? "";
            s.Started = s.Started ?? "";
            s.Account = s.Account ?? "";
            s.ShareSha256 = s.ShareSha256 ?? "";
            s.ConfirmedTenant = s.ConfirmedTenant ?? "";
            s.ScriptTenant = s.ScriptTenant ?? "";
            s.Way = SetupWays.Known(s.Way) ? s.Way : "";
            s.TsServer = SetupWays.CleanServer(s.TsServer);
            s.TsSequence = Txt.Clean(s.TsSequence ?? "", 200, false) ?? "";
            s.TsSequenceId = TsReader.SafeId(s.TsSequenceId) ? s.TsSequenceId : "";
            s.TsPackageId = TsReader.SafeId(s.TsPackageId) ? s.TsPackageId : "";
            s.TsSource = (s.TsSource ?? "").Length > 260 ? "" : s.TsSource ?? "";
            s.Place = s.Place == SetupWizard.PlaceCustomer || s.Place == SetupWizard.PlaceYours ? s.Place : "";
            s.StorageAccount = Arm.NameRule(s.StorageAccount) == null ? s.StorageAccount : "";
            s.StorageTenant = GraphClient.IsGuid(s.StorageTenant) ? s.StorageTenant.Trim() : "";
            if (s.Names == null) s.Names = new List<SetupName>();
            s.Names.RemoveAll(delegate (SetupName n)
            {
                NameKind k;
                return n == null || n.Kind == null || n.Name == null || !Enum.TryParse(n.Kind, false, out k) || Naming.IsFixed(k) || Naming.Problem(k, n.Name) != null;
            });
            if (s.Names.Count > 16) s.Names.RemoveRange(16, s.Names.Count - 16);
            // A state kept by 2.2.0 or before has only the target: a task sequence there was the command to copy.
            if (s.Way.Length == 0 && s.Destination.Length > 0 && s.Target.Length > 0)
            {
                if (s.Target == SetupWizard.TargetTaskSequence) { s.Way = SetupWays.TaskSequence; s.Target = SetupWizard.TargetAutopilot; s.TsDone = s.DevicesDone; }
                else { s.Way = SetupWays.Intune; s.IntuneDone = s.DevicesDone; }
            }
            if (s.Made == null) s.Made = new List<SetupMade>();
            s.Made.RemoveAll(delegate (SetupMade m) { return m == null; });
            foreach (SetupMade m in s.Made)
            {
                m.Step = m.Step ?? "";
                m.Title = m.Title ?? "";
                m.Detail = m.Detail ?? "";
                // A link is opened in the browser, so only one TrackVice itself would open is kept.
                m.Link = LaunchGuard.IsWebLink(m.Link) ? m.Link : "";
            }
            s.KeepDays = Retention.CleanSession(s.KeepDays);
            s.LiveKeepDays = Retention.CleanLive(s.LiveKeepDays);
            if (SetupDestinations.Find(s.Destination) == null) return new SetupWizardState();
            return s;
        }

        // True when something was chosen or made, so that opening the wizard again offers to continue.
        public bool HasStarted
        {
            get { return Destination.Length > 0; }
        }

        public void Note(string step, string title, string detail, string link, bool wasThere)
        {
            // Running a step again replaces its line of the same title.
            Made.RemoveAll(delegate (SetupMade m) { return m.Step == step && m.Title == title; });
            SetupMade made = new SetupMade();
            made.Step = step;
            made.Title = title;
            made.Detail = detail ?? "";
            made.Link = LaunchGuard.IsWebLink(link) ? link : "";
            made.WasThere = wasThere;
            Made.Add(made);
        }

        public void Forget(string step)
        {
            Made.RemoveAll(delegate (SetupMade m) { return m.Step == step; });
        }
    }

    // ---------- the steps ----------

    // The tenant check of Set up a customer, for the windows that write a customer's script or remediation to Intune on
    // their own (Add customer, Customer code, Status through Intune, Own web server): the sign-in must be to the
    // customer's kept tenant (a kept domain is looked up and never passes unchecked), and a customer without a tenant
    // is written only after the person confirmed the signed-in tenant by name and ID.
    public static class TenantGate
    {
        public static void Check(CustomerBook book, string customer, string tid, IWeb web, Func<string, bool> confirm)
        {
            string t = (tid ?? "").Trim();
            if (!GraphClient.IsGuid(t)) throw new SetupException("Nothing was changed in Intune: TrackVice could not read which tenant you signed in to. Sign in again.");
            string n = (customer ?? "").Trim();
            Customer have = book == null ? null : book.Find(n);
            string clash = SetupWizard.TenantClash(have, t, delegate (string d) { return web == null ? null : SetupWizard.TenantIdOf(web, d); });
            if (clash != null) throw new SetupException("Nothing was changed in Intune. " + clash);
            if ((have == null || Customer.Blank(have.Tenant)) && (confirm == null || !confirm(t)))
                throw new SetupException("Nothing was changed in Intune: the tenant you signed in to (" + t + ") was not confirmed as the tenant of " + n + ".");
        }

        // The question for a customer without a tenant. name is the tenant's name and domain, or null when it cannot be read.
        public static string Question(string customer, string tid, string name, string account)
        {
            return "Is this the tenant of " + Txt.Clean(customer, 100, false) + "?\n\n"
                + (string.IsNullOrEmpty(name) ? "" : Txt.Clean(name, 200, false) + "\n")
                + "Tenant ID: " + tid + "\n"
                + (string.IsNullOrEmpty(account) ? "" : "Signed in as: " + Txt.Clean(account, 200, false) + "\n")
                + "\n" + Txt.Clean(customer, 100, false) + " has no tenant in TrackVice yet. Yes writes to this tenant; No changes nothing.";
        }
    }

    public static class SetupWizard
    {
        public const string Where = "where", SignIn = "signin", Storage = "storage", Customer = "customer", Devices = "devices", Done = "done";
        // Which devices get the agent.
        public const string TargetAutopilot = "autopilot", TargetGroup = "group", TargetTaskSequence = "ts", TargetNone = "none";
        public const string StatePref = "SetupWizard";
        // Where the storage of an Azure customer is: a storage account in the customer's own Azure (the default), or
        // Hosted storage, one account in your Azure for all customers.
        public const string PlaceCustomer = "customer", PlaceYours = "yours";

        // True when the run keeps the devices' data in a storage account in the customer's own Azure.
        public static bool InCustomerAzure(SetupWizardState s)
        {
            return s != null && s.Destination == SetupDestinations.Azure && s.Place == PlaceCustomer;
        }

        // The last page of a setup with Hosted storage, about the next one.
        public const string AnotherHosted = "The next setup starts with customer storage. Hosted storage can be chosen again in its Storage step.";
        public const string SwitchedToCustomer = "Hosted storage is coming later, so this setup goes on with customer storage.";

        // A kept Azure setup with Hosted storage (or no place, as 2.6.0 kept it) goes on with customer storage when
        // Hosted storage is not offered on this PC. Not once the customer is added: it stays as it was made. The line
        // to show, or null when nothing changed.
        public static string SettleHosted(SetupWizardState s, bool hostedOffered)
        {
            if (hostedOffered || s == null || s.Destination != SetupDestinations.Azure || s.Place == PlaceCustomer) return null;
            if (s.CustomerDone || s.AddOnly) return null;
            s.Place = PlaceCustomer;
            s.StorageDone = false;
            s.StorageAccount = "";
            s.Forget(Storage);
            return SwitchedToCustomer;
        }
        // The kept state the window opens with. A finished setup, and one whose customer was added and then removed, is
        // over: the next one starts new, and its Storage step has customer storage chosen, whatever the last setup used
        // and whether Hosted storage is still set up on this PC. A setup in progress keeps its choice. An Azure state
        // kept by 2.6.0 or before with no place and nothing made has made no choice yet: customer storage too. listed
        // says whether a customer is in the list.
        public static SetupWizardState Opening(SetupWizardState s, Func<string, bool> listed)
        {
            if (s == null || Finished(s)) return new SetupWizardState();
            if (s.CustomerDone && !s.AddOnly && s.Customer.Length > 0 && listed != null && !listed(s.Customer)) return new SetupWizardState();
            if (s.Destination == SetupDestinations.Azure && s.Place.Length == 0 && !s.StorageDone && !s.CustomerDone && !s.AddOnly && s.Made.Count == 0)
                s.Place = PlaceCustomer;
            return s;
        }

        // One read in each pre-flight: one platform script, and one managed device. Nothing is changed.
        public const string ScriptsProbe = IntuneScripts.ScriptsUrl + "?$select=id&$top=1";
        public const string DevicesProbe = "https://graph.microsoft.com/v1.0/deviceManagement/managedDevices?$select=id&$top=1";

        public static readonly string[] AllSteps = { Where, SignIn, Storage, Customer, Devices, Done };

        // The name of a step on the rail, or null for a step the wizard does not have.
        public static string Title(string step, string destination)
        {
            switch (step)
            {
                case Where: return "Where";
                case SignIn: return "Sign in";
                case Storage: return destination == SetupDestinations.Share ? "File share" : "Storage";
                case Customer: return "Customer";
                case Devices: return "Devices";
                case Done: return "Done";
                default: return null;
            }
        }

        // The steps for a destination. Before one is chosen: the steps of the recommended one, so the rail shows the way.
        public static List<string> Steps(string destination)
        {
            ISetupDestination d = SetupDestinations.Find(destination);
            if (d == null) foreach (ISetupDestination x in SetupDestinations.All) if (x.Recommended) { d = x; break; }
            return d == null ? new List<string>(new string[] { Where, Done }) : new List<string>(d.Steps);
        }

        // The steps of a run: those of its destination, or only Devices and Done for a run that adds a way to a
        // customer that exists.
        public static List<string> Steps(SetupWizardState s)
        {
            if (s != null && s.AddOnly) return new List<string>(new string[] { Devices, Done });
            return Steps(s == null ? null : s.Destination);
        }

        public static string Next(SetupWizardState s, string step)
        {
            List<string> l = Steps(s);
            int i = l.IndexOf(step);
            return i < 0 ? l[0] : i + 1 < l.Count ? l[i + 1] : l[l.Count - 1];
        }

        public static string Back(SetupWizardState s, string step)
        {
            List<string> l = Steps(s);
            int i = l.IndexOf(step);
            return i <= 0 ? null : l[i - 1];
        }

        public static string Next(string destination, string step)
        {
            List<string> l = Steps(destination);
            int i = l.IndexOf(step);
            return i < 0 ? l[0] : i + 1 < l.Count ? l[i + 1] : l[l.Count - 1];
        }

        // The step before, or null on the first page. Back is always allowed: a step that is done shows what it made.
        public static string Back(string destination, string step)
        {
            List<string> l = Steps(destination);
            int i = l.IndexOf(step);
            return i <= 0 ? null : l[i - 1];
        }

        // True when the step has made what it makes. Where and Sign in make nothing.
        public static bool IsDone(SetupWizardState s, string step)
        {
            switch (step)
            {
                case Where: return s.Destination.Length > 0;
                case Storage: return s.StorageDone;
                case Customer: return s.CustomerDone;
                case Devices: return s.DevicesDone;
                case Done: return s.FirstDeviceSeen;
                default: return false;
            }
        }

        // What is true on this PC now, to check the remembered state against.
        public sealed class Facts
        {
            // Hosted storage is saved on this PC. KeyKept: with its account key.
            public bool StorageSaved, KeyKept;
            // The share of the state can be reached.
            public bool ShareThere;
            // The customer of the state is in the list, and has what its destination gives it.
            public bool CustomerSaved;
            // The sign-ins of this run. They are never kept between runs.
            public bool AzureSignedIn, IntuneSignedIn;
            // The links of the storage account in the customer's Azure are held by this run. They are made in the Storage
            // step and kept in memory only, until the customer step puts them in the customer code.
            public bool CustomerStorageHeld;
        }

        // Puts the remembered state in line with what is really there, and returns the step to open: the first one whose
        // work is not done. Sign in is opened only when the step after it needs a sign-in that is not there.
        public static string Resume(SetupWizardState s, Facts f)
        {
            ISetupDestination d = SetupDestinations.Find(s.Destination);
            if (d == null) { s.Step = Where; return Where; }
            if (s.AddOnly)
            {
                // Adding a way to a customer that is gone or lost what it uploads with: nothing to add to.
                if (!f.CustomerSaved || (d.Id == SetupDestinations.Share && !f.ShareThere)) { s.AddOnly = false; s.Destination = ""; s.Step = Where; return Where; }
                s.StorageDone = s.CustomerDone = true;
                SetupWays.Sync(s);
                s.Step = s.DevicesDone ? Done : Devices;
                return s.Step;
            }
            if (InCustomerAzure(s))
            {
                // The customer's own storage: done with the customer that holds its code, else only while this run holds
                // the links. A run opened again finds the account and makes them again in the Storage step.
                if (s.CustomerDone && f.CustomerSaved) s.StorageDone = true;
                else if (!f.CustomerStorageHeld) s.StorageDone = false;
            }
            else
            {
                if (d.Id == SetupDestinations.Azure && !f.StorageSaved) s.StorageDone = false;
                if (d.Id == SetupDestinations.Azure && f.StorageSaved) s.StorageDone = true;
            }
            if (d.Id == SetupDestinations.Share && (!f.ShareThere || s.Share.Length == 0)) s.StorageDone = false;
            if (!f.CustomerSaved) s.CustomerDone = false;
            if (!s.CustomerDone) s.DevicesDone = false;
            else if (d.HasAgent && SetupWays.Known(s.Way) && !(d is ISetupDevicesWork)) SetupWays.Sync(s);
            List<string> steps = new List<string>(d.Steps);
            string open = Done;
            foreach (string step in steps)
            {
                if (step == Where || step == SignIn || step == Done) continue;
                if (!IsDone(s, step)) { open = step; break; }
            }
            if (steps.Contains(SignIn) && open != Done && NeedsSignIn(s, open, f)) open = SignIn;
            s.Step = open;
            return open;
        }

        // True when nothing is left to wait for: the first device has arrived, or the destination has no agent and the
        // customer is added. Opening the wizard then starts a new setup instead of showing the last page again.
        public static bool Finished(SetupWizardState s)
        {
            ISetupDestination d = SetupDestinations.Find(s.Destination);
            if (d == null || !s.CustomerDone) return false;
            if (d.HasAgent) return s.FirstDeviceSeen || (s.Way == SetupWays.Later && s.DevicesDone);
            return Array.IndexOf(d.Steps, Devices) < 0 || s.DevicesDone;
        }

        // True when the step cannot do its work without a sign-in that is not there.
        public static bool NeedsSignIn(SetupWizardState s, string step, Facts f)
        {
            if (InCustomerAzure(s))
            {
                // The Storage step has its own sign-in to the customer's Azure. Before it, the Intune sign-in gives the
                // customer's tenant; without it (a task sequence only) the Storage step asks for the tenant.
                if (step == Storage) return !f.AzureSignedIn && !f.IntuneSignedIn && s.StorageTenant.Length == 0 && !s.StorageDone;
                if (step == Devices) return IntuneAtDevices(s) && !f.IntuneSignedIn;
                return false;
            }
            if (s.Destination == SetupDestinations.Azure)
            {
                bool azure = !f.StorageSaved || !f.KeyKept;
                if (step == Storage) return !f.StorageSaved && !f.AzureSignedIn;
                if (step == Customer) return azure && !f.AzureSignedIn;
                if (step == Devices) return IntuneAtDevices(s) && !f.IntuneSignedIn;
            }
            if (s.Destination == SetupDestinations.Intune) return step == Customer && !f.IntuneSignedIn && s.Tenant.Length == 0;
            ISetupDestination d = SetupDestinations.Find(s.Destination);
            if (d != null && Array.IndexOf(d.Steps, SignIn) >= 0 && step == Devices) return IntuneAtDevices(s) && !f.IntuneSignedIn;
            // Without an agent the tenant of the customer comes from the sign-in.
            if (d != null && !d.HasAgent && Array.IndexOf(d.Steps, SignIn) >= 0 && step == Customer) return !f.IntuneSignedIn && s.Tenant.Length == 0;
            return false;
        }

        public const string WrongTenant = "WrongTenant", ConfirmTenant = "ConfirmTenant", ShareChanged = "ShareChanged";

        public const string OrganizationUrl = "https://graph.microsoft.com/v1.0/organization?$select=id,displayName,verifiedDomains";

        // The name and default domain of the signed-in tenant, such as "Northwind Traders (northwind.onmicrosoft.com)", or
        // null when the sign-in may not read it.
        public static string TenantName(IWeb web, string token)
        {
            try
            {
                WebReply r = web.Send(WebCall.Json("GET", OrganizationUrl, token, null));
                if (r.Status != 200) return null;
                List<object> v = ImeJson.Get(r.Json, "value") as List<object>;
                Dictionary<string, object> org = v != null && v.Count > 0 ? v[0] as Dictionary<string, object> : null;
                string name = Http.Str(org, "displayName");
                if (string.IsNullOrEmpty(name)) return null;
                string domain = "";
                List<object> ds = ImeJson.Get(org, "verifiedDomains") as List<object>;
                if (ds != null)
                    foreach (object o in ds)
                    {
                        Dictionary<string, object> d = o as Dictionary<string, object>;
                        object def = ImeJson.Get(d, "isDefault");
                        if (d != null && (domain.Length == 0 || (def is bool && (bool)def))) domain = Http.Str(d, "name") ?? domain;
                    }
                return domain.Length > 0 ? name + " (" + domain + ")" : name;
            }
            catch (Exception) { return null; }
        }

        // Null, or why the sign-in, to the tenant with the ID signedTid, does not fit a customer that is kept with another
        // tenant: Intune would then be changed in the wrong tenant. A domain that is kept is turned into its tenant ID with
        // resolve, which may return null when it cannot tell; then nothing is compared.
        public static string TenantClash(Customer have, string signedTid, Func<string, string> resolve)
        {
            if (have == null) return null;
            string kept = (have.Tenant ?? "").Trim(), now = (signedTid ?? "").Trim();
            // No sign-in: nothing is written to a tenant in this step.
            if (kept.Length == 0 || now.Length == 0) return null;
            if (!GraphClient.IsGuid(now))
                return "TrackVice could not read which tenant you signed in to, so it cannot check that it is the one of " + have.Name + " (" + kept + "). Sign in again.";
            string keptTid = GraphClient.IsGuid(kept) ? kept : null;
            if (keptTid == null && resolve != null)
            {
                try { keptTid = resolve(kept); }
                catch (Exception) { keptTid = null; }
            }
            // A tenant that cannot be looked up is never taken as a match: the script holds the customer code.
            if (!GraphClient.IsGuid(keptTid))
                return "TrackVice could not check that " + kept + ", the tenant of " + have.Name + ", is the tenant you signed in to (" + now + "). Check the network, then try again, or edit " + have.Name + " in Customers and enter its tenant ID.";
            if (string.Equals(keptTid.Trim(), now, StringComparison.OrdinalIgnoreCase)) return null;
            return have.Name + " is in the tenant " + kept + ", but you signed in to another tenant. Sign in again with an account of " + kept + ", or give another name.";
        }

        public const string OpenIdUrl = "https://login.microsoftonline.com/{0}/v2.0/.well-known/openid-configuration";

        // The tenant ID of a verified domain, read from the public sign-in configuration of Microsoft Entra ID, or null.
        public static string TenantIdOf(IWeb web, string domain)
        {
            string d = (domain ?? "").Trim().ToLowerInvariant();
            if (d.Length == 0 || d.Length > 253 || d.IndexOf('.') < 0) return null;
            foreach (char c in d) if (!((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '.' || c == '-')) return null;
            WebReply r = web.Send(WebCall.Json("GET", string.Format(CultureInfo.InvariantCulture, OpenIdUrl, d), null, null));
            if (r.Status != 200) return null;
            string issuer = Http.Str(r.Json, "issuer") ?? "";
            const string start = "https://login.microsoftonline.com/";
            if (!issuer.StartsWith(start, StringComparison.OrdinalIgnoreCase)) return null;
            string rest = issuer.Substring(start.Length);
            int slash = rest.IndexOf('/');
            string tid = slash > 0 ? rest.Substring(0, slash) : rest;
            return GraphClient.IsGuid(tid) ? tid : null;
        }

        // The tenant the list has for the customer of this run, or empty: the customer is not in the list yet, or has none.
        // A sign-in for that customer is asked for this tenant, and one to another tenant is refused.
        public static string KnownTenant(SetupWizardState s, CustomerBook book)
        {
            Customer c = s == null || book == null || (s.Customer ?? "").Length == 0 ? null : book.Find(s.Customer);
            return c == null ? "" : (c.Tenant ?? "").Trim();
        }

        // Whether a sign-in made earlier in this TrackVice may be shown for a run that belongs to the tenant known: the
        // same tenant ID, or the account's own domain. Not known is no: the person signs in, and nothing is guessed.
        public static bool FitsTenant(string known, string signedTid, string account)
        {
            string k = (known ?? "").Trim();
            if (k.Length == 0) return true;
            if (GraphClient.IsGuid(k)) return string.Equals(k.Trim('{', '}'), (signedTid ?? "").Trim(), StringComparison.OrdinalIgnoreCase);
            return (account ?? "").IndexOf('#') < 0 && string.Equals(k, DomainOf(account), StringComparison.OrdinalIgnoreCase);
        }

        // Whether the Devices step still writes to Intune: the Intune sub-step is open with a target that writes there,
        // or the destination does its own Intune work.
        public static bool IntuneAtDevices(SetupWizardState s)
        {
            if (SetupDestinations.Find(s.Destination) is ISetupDevicesWork) return UsesIntune(s.Target);
            if (!SetupWays.Known(s.Way)) return UsesIntune(s.Target);
            return SetupWays.IntuneNow(s);
        }

        public static bool UsesIntune(string target)
        {
            return target == TargetAutopilot || target == TargetGroup || string.IsNullOrEmpty(target);
        }

        // The sign-ins the Sign in page asks for. Azure is left out when Hosted storage is saved with its key, since
        // nothing in Azure Resource Manager is needed then.
        // The same for a run: in the customer's own Azure the Sign in page asks for Intune only, which gives the tenant;
        // the Storage step signs in to Azure in that tenant.
        public static List<string> SignIns(SetupWizardState s, bool storageSaved, bool keyKept)
        {
            if (InCustomerAzure(s))
            {
                List<string> l = new List<string>();
                l.Add("intune");
                return l;
            }
            return SignIns(s == null ? null : s.Destination, storageSaved, keyKept);
        }

        public static List<string> SignIns(string destination, bool storageSaved, bool keyKept)
        {
            List<string> l = new List<string>();
            if (destination == SetupDestinations.Azure && (!storageSaved || !keyKept)) l.Add("azure");
            ISetupDestination d = SetupDestinations.Find(destination);
            if (d != null && Array.IndexOf(d.Steps, SignIn) >= 0) l.Add("intune");
            return l;
        }

        // Why the main button of a step cannot be pressed now, as one sentence for the footer note; null when it can.
        // The window enables the button exactly when this is null, so a disabled button always comes with its reason.
        public static string Blocked(WizardGate g)
        {
            if (g == null) return null;
            if (g.Busy) return Working;
            switch (g.Step)
            {
                case SignIn:
                    if (g.Question) return AnswerAbove;
                    if (g.OtherTenant) return "Choose Sign in again above to use the tenant you typed.";
                    if (g.NeedsAzure) return "Sign in to Azure above.";
                    if (g.NeedsIntune) return "Sign in to " + SetupWords.Whose(g.OwnOrg) + " Intune above.";
                    return null;
                case Storage:
                    if (g.IsShare) return (g.Share ?? "").Trim().Length > 0 ? null : "Type the path of the file share.";
                    if (g.StorageGone) return "Choose Set up storage again above.";
                    if (g.NeedsAzure) return g.CustomerAzure ? "Sign in to " + SetupWords.Whose(g.OwnOrg) + " Azure above." : "Sign in to Azure above.";
                    if (g.StorageReady && !string.IsNullOrEmpty(g.NamesProblem)) return g.NamesProblem;
                    return g.StorageReady ? null : "Choose a subscription for the storage above.";
                case Customer:
                    if (g.Question) return AnswerAbove;
                    if ((g.Name ?? "").Trim().Length == 0) return "Type a name.";
                    if (!TenantTypedOk(g.Tenant)) return "Type the tenant as a domain or a tenant ID, or leave it empty.";
                    return null;
                case Devices:
                    if (g.Question) return AnswerAbove;
                    if (g.UsesWays)
                    {
                        if (!SetupWays.Known(g.Way)) return "Choose how the devices are installed.";
                        if (g.NeedsShareOk) return "Read the note about the file share above and choose Go on with Intune.";
                        if (g.Sub == SetupWays.TaskSequence) return SetupWays.TsBlocked(g);
                        if (g.Sub != SetupWays.Intune) return null;
                    }
                    if (g.NeedsIntune) return "Sign in to " + SetupWords.Whose(g.OwnOrg) + " Intune above.";
                    if (g.NeedsGroup) return "Search for the group and choose it.";
                    return string.IsNullOrEmpty(g.NamesProblem) ? null : g.NamesProblem;
                default:
                    return null;
            }
        }

        public const string AnswerAbove = "Answer the question above.";
        // Set up a customer is open in this or another TrackVice window: two would make the same things at once.
        public const string OpenAlready = "Set up a customer is open already, in this or another TrackVice window. Switch to that window to go on; it continues where it is. Or close it there and choose Set up a customer again.";
        public const string Working = "Checking\u2026";

        // The tenant box of the Customer step: empty, a domain such as contoso.onmicrosoft.com, or a tenant ID.
        public static bool TenantTypedOk(string typed)
        {
            string t = (typed ?? "").Trim();
            return t.Length == 0 || CustomerRules.TenantOk(t);
        }

        // Whether a question still asked on a step blocks it: it is asked only on its own step, and only for the name it
        // was asked about. A question left from another step or another name is dropped, so it never blocks unseen.
        public static bool QuestionStands(string step, string askedOnStep, string askedFor, string name)
        {
            if (string.IsNullOrEmpty(askedFor) || string.IsNullOrEmpty(askedOnStep)) return false;
            if (step != askedOnStep || (step != SignIn && step != Customer && step != Devices)) return false;
            return string.Equals(askedFor.Trim(), (name ?? "").Trim(), StringComparison.OrdinalIgnoreCase);
        }

        // The text on the button that leaves a step: it says what pressing it does.
        public static string NextButton(SetupWizardState s, string step, bool storageSaved)
        {
            switch (step)
            {
                case Where: return "Next";
                case SignIn: return "Next";
                case Storage:
                    if (s.StorageDone || (storageSaved && !InCustomerAzure(s))) return "Next";
                    return s.Destination == SetupDestinations.Share ? "Use this share" : "Set up storage";
                case Customer: return s.CustomerDone ? "Next" : "Save the customer";
                case Devices:
                    if (s.DevicesDone) return "Next";
                    if (SetupWays.Known(s.Way) && !(SetupDestinations.Find(s.Destination) is ISetupDevicesWork))
                    {
                        string sub = SetupWays.Current(s);
                        if (sub == SetupWays.TaskSequence) return "Add the steps";
                        if (sub == null) return "Next";
                    }
                    return UsesIntune(s.Target) ? "Add to Intune" : "Next";
                default: return "Close";
            }
        }

        // The device that uploaded first since the wizard started, or null. Any device counts when since is not known.
        public static StoreEntry FirstDevice(ISessionStore store, DateTime sinceUtc)
        {
            StoreEntry first = null;
            foreach (StoreEntry e in store.List(AgentData.Prefix))
            {
                if (e == null || string.IsNullOrEmpty(e.Name) || e.Name.EndsWith(".meta", StringComparison.OrdinalIgnoreCase)) continue;
                if (sinceUtc > DateTime.MinValue && e.ModifiedUtc < sinceUtc.AddMinutes(-5)) continue;
                if (first == null || e.ModifiedUtc < first.ModifiedUtc) first = e;
            }
            return first;
        }

        public static string DeviceName(StoreEntry e)
        {
            if (e == null) return "";
            try { return AgentData.ToDeployment(e, DateTime.UtcNow).Device ?? ""; }
            catch (Exception) { return ""; }
        }

        // The first label of the domain of an account, for names made from it: admin@northwind.onmicrosoft.com gives northwind.
        public static string OrganizationOf(string account)
        {
            string a = account ?? "";
            int at = a.IndexOf('@');
            if (at < 0 || at + 1 >= a.Length) return "";
            string domain = a.Substring(at + 1);
            int dot = domain.IndexOf('.');
            string label = dot > 0 ? domain.Substring(0, dot) : domain;
            StringBuilder b = new StringBuilder();
            foreach (char c in label.ToLowerInvariant()) if ((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9')) b.Append(c);
            return b.ToString();
        }

        // The label of the domain in a tenant's name as TenantName gives it: "Northwind Traders (northwind.onmicrosoft.com)"
        // gives northwind. Empty when there is no domain in it.
        public static string DomainLabel(string tenantName)
        {
            string t = (tenantName ?? "").Trim();
            int open = t.LastIndexOf('('), close = t.LastIndexOf(')');
            if (open < 0 || close <= open + 1) return "";
            return OrganizationOf("x@" + t.Substring(open + 1, close - open - 1).Trim());
        }

        // What the storage account in the customer's Azure is named after, the first that is known: the customer's name,
        // the domain of the tenant (right for a guest account too), then the domains of the Intune and the Azure accounts.
        public static string StorageHint(string customer, string tenantName, string intuneAccount, string azureAccount)
        {
            string c = SetupStorage.CustomerLabel(customer);
            if (c.Length > 0) return c;
            string d = DomainLabel(tenantName);
            if (d.Length > 0) return d;
            d = OrganizationOf(intuneAccount);
            return d.Length > 0 ? d : OrganizationOf(azureAccount);
        }

        public static string DomainOf(string account)
        {
            string a = account ?? "";
            int at = a.IndexOf('@');
            return at >= 0 && at + 1 < a.Length ? a.Substring(at + 1) : "";
        }

        // How to test with one device, as short lines.
        public static List<string> TestSteps(SetupWizardState s)
        {
            ISetupDevicesWork w = SetupDestinations.Find(s.Destination) as ISetupDevicesWork;
            if (w != null) return w.TestSteps(s);
            List<string> l = new List<string>();
            if (s.Destination == SetupDestinations.Intune)
            {
                l.Add("Choose " + s.Customer + " at the top, then open " + SetupPaths.AutopilotList + ".");
                l.Add("Enroll or reset one device with Autopilot. It shows up when Intune knows it.");
                return l;
            }
            if (SetupWays.Known(s.Way)) return SetupWays.TestSteps(s);
            if (s.Target == TargetTaskSequence)
            {
                l.Add("Add the step to the task sequence, after Partition Disk and again after Setup Windows and ConfigMgr.");
                l.Add("Run the task sequence on one test device.");
            }
            else if (s.Target == TargetNone)
            {
                l.Add("On a test PC, in PowerShell as administrator, run the script.");
                l.Add("Or add it to Intune as a platform script: system context, no signature check, 64-bit PowerShell.");
            }
            else
            {
                string group = s.Target == TargetGroup && s.GroupName.Length > 0 ? " that is in the group " + s.GroupName : "";
                l.Add("Enroll or reset one device" + group + " with Autopilot.");
                l.Add("The script runs during device setup. Intune can take a few minutes to hand it out.");
            }
            l.Add("This page turns green when the device has uploaded. Then choose Open the device list.");
            return l;
        }
    }

    // ---------- pre-flight: what the account can do ----------

    public enum PreflightState { Ok, Missing, Unknown }

    // One line of "what your account can do": what was checked, how it went, and for a missing right the exact role
    // to ask for and who can give it.
    public sealed class PreflightLine
    {
        public string Id = "", Title = "", Detail = "", Ask = "", Who = "";
        // The resource group the account may make the storage in, when it may not on the whole subscription.
        public string Group = "";
        // For a consent that is missing: the permissions the sign-in asks for, which the link in the request approves.
        public string Scopes = "";
        public PreflightState State;
    }

    public static class SetupPreflight
    {
        public const string PermissionsApi = "2022-04-01";
        // The Microsoft Entra roles, by the ID of their template, that the wizard knows to be enough.
        public const string GlobalAdmin = "62e90394-69f5-4237-9190-012177145e10";
        public const string IntuneAdmin = "3a2c62db-5318-420d-8d74-23affee5d9d5";
        public const string GroupsAdmin = "fdd7a751-b60b-444a-984c-02652fe8fa1c";
        public const string UserAdmin = "fe930be7-5e62-47db-91af-98c3a49a38b1";

        public const string StorageWrite = "Microsoft.Storage/storageAccounts/write";
        public const string StorageKeys = "Microsoft.Storage/storageAccounts/listKeys/action";
        public const string GroupWrite = "Microsoft.Resources/subscriptions/resourceGroups/write";

        static PreflightLine Line(string id, PreflightState state, string title, string detail, string ask, string who)
        {
            PreflightLine l = new PreflightLine();
            l.Id = id;
            l.State = state;
            l.Title = title;
            l.Detail = detail ?? "";
            l.Ask = ask ?? "";
            l.Who = who ?? "";
            return l;
        }

        // True when action matches the pattern of a role, where * stands for any text. Case is ignored, as Azure does.
        public static bool Matches(string pattern, string action)
        {
            string p = (pattern ?? "").ToLowerInvariant(), a = (action ?? "").ToLowerInvariant();
            int pi = 0, ai = 0, star = -1, mark = 0;
            while (ai < a.Length)
            {
                if (pi < p.Length && p[pi] == '*') { star = pi++; mark = ai; }
                else if (pi < p.Length && p[pi] == a[ai]) { pi++; ai++; }
                else if (star >= 0) { pi = star + 1; ai = ++mark; }
                else return false;
            }
            while (pi < p.Length && p[pi] == '*') pi++;
            return pi == p.Length;
        }

        // True when one of the permission sets allows the action: it is in actions and not in notActions.
        public static bool Allowed(List<Dictionary<string, object>> permissions, string action)
        {
            foreach (Dictionary<string, object> set in permissions)
            {
                bool yes = false, no = false;
                foreach (string p in Strings(ImeJson.Get(set, "actions"))) if (Matches(p, action)) yes = true;
                foreach (string p in Strings(ImeJson.Get(set, "notActions"))) if (Matches(p, action)) no = true;
                if (yes && !no) return true;
            }
            return false;
        }

        static List<string> Strings(object o)
        {
            List<string> l = new List<string>();
            List<object> v = o as List<object>;
            if (v != null) foreach (object x in v) { string s = x as string; if (s != null) l.Add(s); }
            return l;
        }

        // What the Azure account may do on the subscription, read with one request. Nothing is changed.
        public static List<PreflightLine> Azure(Arm arm, List<AzureSubscription> subs, AzureSubscription sub)
        {
            return Azure(arm, subs, sub, null);
        }

        // groups are the resource groups the account sees in the subscription, or null. When it may not make the storage
        // account on the subscription, up to MaxGroups of them are asked about too: a role on one of them is enough.
        public static List<PreflightLine> Azure(Arm arm, List<AzureSubscription> subs, AzureSubscription sub, IList<string> groups)
        {
            List<PreflightLine> l = new List<PreflightLine>();
            if (subs == null || subs.Count == 0 || sub == null)
            {
                l.Add(Line("subscription", PreflightState.Missing, "No Azure subscription",
                    "Your account sees no enabled subscription in this tenant.",
                    "the Azure role Contributor on a subscription", SetupNeeds.AzureWho));
                return l;
            }
            l.Add(Line("subscription", PreflightState.Ok, "Azure subscription", subs.Count == 1 ? sub.Name : sub.Name + " (" + subs.Count + " to choose from)", "", ""));
            PreflightLine provider = Provider(arm, sub);
            if (provider != null) l.Add(provider);
            List<Dictionary<string, object>> perms = Permissions(arm, "/subscriptions/" + GraphLinks.Segment(sub.Id));
            if (perms == null)
            {
                l.Add(Line("storage", PreflightState.Unknown, "Create the storage account",
                    "Azure did not say what your account may do. TrackVice finds out when it sets up the storage.", "", ""));
                return l;
            }
            bool account = Allowed(perms, StorageWrite) && Allowed(perms, StorageKeys);
            bool group = Allowed(perms, GroupWrite);
            string one = account ? null : GroupWithRights(arm, sub, groups);
            if (one != null)
            {
                PreflightLine line = Line("storage", PreflightState.Ok, "Create the storage account", "Your account may create a storage account in the resource group " + one + " in " + sub.Name + ".", "", "");
                line.Group = one;
                l.Add(line);
            }
            else if (account && group)
                l.Add(Line("storage", PreflightState.Ok, "Create the storage account", "Your account may create a resource group and a storage account in " + sub.Name + ".", "", ""));
            else if (account)
                l.Add(Line("storage", PreflightState.Unknown, "Create the storage account",
                    "Your account may create storage accounts in " + sub.Name + ", but not a new resource group. Under Change, pick a resource group that exists.",
                    "the Azure role Contributor on the subscription " + sub.Name, SetupNeeds.AzureWho));
            else
                l.Add(Line("storage", PreflightState.Missing, "Create the storage account",
                    "Your account may not create a storage account in " + sub.Name + ".",
                    "the Azure role Contributor on the subscription " + sub.Name + " (" + sub.Id + "), or on a resource group that already exists", SetupNeeds.AzureWho));
            return l;
        }

        // The permissions of the account at a scope, or null when Azure did not say.
        static List<Dictionary<string, object>> Permissions(Arm arm, string scope)
        {
            try
            {
                WebReply r = arm.Send("GET", scope + "/providers/Microsoft.Authorization/permissions?api-version=" + PermissionsApi, null);
                if (r.Status != 200) return null;
                List<Dictionary<string, object>> perms = new List<Dictionary<string, object>>();
                List<object> v = ImeJson.Get(r.Json, "value") as List<object>;
                if (v != null) foreach (object o in v) { Dictionary<string, object> d = o as Dictionary<string, object>; if (d != null) perms.Add(d); }
                return perms;
            }
            catch (Exception) { return null; }
        }

        public const int MaxGroups = 5;

        // A resource group the account may make a storage account in, or null. rg-trackvice and the names that start with
        // it are asked about first.
        static string GroupWithRights(Arm arm, AzureSubscription sub, IList<string> groups)
        {
            if (groups == null) return null;
            List<string> order = new List<string>();
            foreach (string g in groups) if (g.StartsWith(StoragePlan.DefaultGroup, StringComparison.OrdinalIgnoreCase)) order.Add(g);
            foreach (string g in groups) if (!order.Contains(g)) order.Add(g);
            for (int i = 0; i < order.Count && i < MaxGroups; i++)
            {
                List<Dictionary<string, object>> p = Permissions(arm, "/subscriptions/" + GraphLinks.Segment(sub.Id) + "/resourcegroups/" + GraphLinks.Segment(order[i]));
                if (p != null && Allowed(p, StorageWrite) && Allowed(p, StorageKeys)) return order[i];
            }
            return null;
        }

        public const string ProviderApi = "2021-04-01";

        // Whether Microsoft.Storage is registered in the subscription, read with the rights the account has. Null when the
        // account may not read it or Azure did not say.
        static PreflightLine Provider(Arm arm, AzureSubscription sub)
        {
            try
            {
                WebReply r = arm.Send("GET", "/subscriptions/" + GraphLinks.Segment(sub.Id) + "/providers/Microsoft.Storage?api-version=" + ProviderApi, null);
                if (r.Status != 200) return null;
                string state = Http.Str(r.Json, "registrationState") ?? "";
                const string title = "Storage accounts in the subscription";
                if (string.Equals(state, "Registered", StringComparison.OrdinalIgnoreCase))
                    return Line("provider", PreflightState.Ok, title, "Microsoft.Storage is registered in " + sub.Name + ".", "", "");
                if (string.Equals(state, "NotRegistered", StringComparison.OrdinalIgnoreCase) || string.Equals(state, "Unregistered", StringComparison.OrdinalIgnoreCase))
                    return Line("provider", PreflightState.Missing, title, "Microsoft.Storage is not registered in " + sub.Name + ", so no storage account can be made there.",
                        "the resource provider Microsoft.Storage registered on the subscription " + sub.Name + " (Azure portal > Subscriptions > " + sub.Name + " > Resource providers)", "An Owner or Contributor of the subscription");
                return null;
            }
            catch (Exception) { return null; }
        }

        // The claims of an access token as a dictionary, or null. The token is not checked here; the service checks it.
        public static Dictionary<string, object> Claims(string jwt)
        {
            try
            {
                string[] parts = (jwt ?? "").Split('.');
                if (parts.Length < 2) return null;
                string p = parts[1].Replace('-', '+').Replace('_', '/');
                while (p.Length % 4 != 0) p += "=";
                return ImeJson.Parse(Encoding.UTF8.GetString(Convert.FromBase64String(p))) as Dictionary<string, object>;
            }
            catch (Exception) { return null; }
        }

        static bool HasScope(Dictionary<string, object> claims, string scope)
        {
            string scp = Http.Str(claims, "scp") ?? "";
            foreach (string s in scp.Split(' ')) if (string.Equals(s, scope, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        static bool HasRole(Dictionary<string, object> claims, params string[] templates)
        {
            foreach (string w in Strings(ImeJson.Get(claims, "wids")))
                foreach (string t in templates) if (string.Equals(w, t, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        // What the Intune account may do: the consent and the roles in its token, and one read of the platform scripts.
        // probe reads the platform scripts and returns the HTTP status, or 0 when it could not ask. Nothing is changed.
        public static List<PreflightLine> Intune(string token, Func<int> probe, bool makesGroup)
        {
            List<PreflightLine> l = new List<PreflightLine>();
            Dictionary<string, object> claims = Claims(token);
            bool knowsScopes = claims != null && Http.Str(claims, "scp") != null;
            if (knowsScopes && !HasScope(claims, "DeviceManagementScripts.ReadWrite.All"))
            {
                l.Add(Line("consent", PreflightState.Missing, "Consent to add platform scripts",
                    "The sign-in came back without the permission DeviceManagementScripts.ReadWrite.All.",
                    "admin consent for DeviceManagementScripts.ReadWrite.All and Group.ReadWrite.All for the app Microsoft Graph Command Line Tools", SetupNeeds.ConsentWho));
                l[l.Count - 1].Scopes = IntuneSetup.Scopes;
            }
            else
                l.Add(Line("consent", knowsScopes ? PreflightState.Ok : PreflightState.Unknown, "Consent to add platform scripts",
                    knowsScopes ? "The tenant has given consent." : "The sign-in does not say which permissions it has. TrackVice finds out when it adds the script.", "", ""));

            bool admin = claims != null && HasRole(claims, GlobalAdmin, IntuneAdmin);
            int status = 0;
            if (probe != null)
            {
                try { status = probe(); }
                catch (Exception) { status = 0; }
            }
            const string askRole = "the role Intune Administrator, or an Intune role that can add and assign platform scripts";
            if (status == 403)
                l.Add(Line("role", PreflightState.Missing, "Add the platform script", "Intune refused to show the platform scripts to your account.", askRole, SetupNeeds.IntuneRoleWho));
            else if (admin)
                l.Add(Line("role", PreflightState.Ok, "Add the platform script", "Your account is an Intune Administrator or a Global Administrator.", "", ""));
            else if (status == 200)
                l.Add(Line("role", PreflightState.Unknown, "Add the platform script",
                    "Your account can read the platform scripts. Whether it may add one shows when TrackVice adds it.", askRole, SetupNeeds.IntuneRoleWho));
            else
                l.Add(Line("role", PreflightState.Unknown, "Add the platform script", "Could not be checked now. TrackVice finds out when it adds the script.", askRole, SetupNeeds.IntuneRoleWho));

            if (makesGroup)
            {
                bool groups = claims != null && HasRole(claims, GlobalAdmin, IntuneAdmin, GroupsAdmin, UserAdmin);
                l.Add(Line("group", groups ? PreflightState.Ok : PreflightState.Unknown, "Make the device group",
                    groups ? "Your account may make groups." : "Most tenants let every user make groups. If this one does not, pick a group that exists in the Devices step.",
                    groups ? "" : "the role Groups Administrator, or pick a group that exists", groups ? "" : "A Global Administrator or Privileged Role Administrator"));
            }
            return l;
        }

        public const string ReadScope = "DeviceManagementManagedDevices.Read.All";

        // What the account may read for No agent: Intune only. probe reads one managed device and returns the HTTP status,
        // or 0 when it could not ask. Nothing is changed.
        public static List<PreflightLine> IntuneRead(string token, Func<int> probe)
        {
            return IntuneRead(token, probe, false);
        }

        public const string MobileAppsScope = "DeviceManagementApps.Read.All";
        public const string MobileConfigScope = "DeviceManagementConfiguration.Read.All";

        // With mobile on, the account is also checked for reading phones and tablets: consent for the apps and configuration
        // permissions (a line of its own), and the role to read devices, apps and configuration.
        public static List<PreflightLine> IntuneRead(string token, Func<int> probe, bool mobile)
        {
            List<PreflightLine> l = new List<PreflightLine>();
            Dictionary<string, object> claims = Claims(token);
            bool knowsScopes = claims != null && Http.Str(claims, "scp") != null;
            if (knowsScopes && !HasScope(claims, ReadScope))
            {
                l.Add(Line("consent", PreflightState.Missing, "Consent to read devices",
                    "The sign-in came back without the permission " + ReadScope + ".",
                    "admin consent for " + ReadScope + " for the app Microsoft Graph Command Line Tools", SetupNeeds.ConsentWho));
                l[l.Count - 1].Scopes = GraphClient.Scope;
            }
            else
                l.Add(Line("consent", knowsScopes ? PreflightState.Ok : PreflightState.Unknown, "Consent to read devices",
                    knowsScopes ? "The tenant has given consent." : "The sign-in does not say which permissions it has. The device list finds out.", "", ""));
            if (mobile)
            {
                List<string> lacking = new List<string>();
                if (knowsScopes)
                    foreach (string sc in new string[] { MobileAppsScope, MobileConfigScope })
                        if (!HasScope(claims, sc)) lacking.Add(sc);
                if (!knowsScopes)
                    l.Add(Line("mobile", PreflightState.Unknown, "Consent to read phones and tablets",
                        "The sign-in does not say which permissions it has. The phones page finds out.", "", ""));
                else if (lacking.Count == 0)
                    l.Add(Line("mobile", PreflightState.Ok, "Consent to read phones and tablets", "The tenant has given consent to read the apps and profiles of phones and tablets.", "", ""));
                else
                    l.Add(Line("mobile", PreflightState.Missing, "Consent to read phones and tablets",
                        "The sign-in came back without " + string.Join(" and ", lacking.ToArray()) + ".",
                        "admin consent for " + string.Join(" and ", lacking.ToArray()) + " for the app Microsoft Graph Command Line Tools", SetupNeeds.ConsentWho));
                if (lacking.Count > 0 && knowsScopes) l[l.Count - 1].Scopes = MobileConsent.ScopesWith(GraphClient.Scope);
            }
            int status = 0;
            if (probe != null)
            {
                try { status = probe(); }
                catch (Exception) { status = 0; }
            }
            string askRole = mobile ? "an Intune role that can read devices, apps and configuration, such as Read Only Operator" : "an Intune role that can read devices, such as Read Only Operator";
            if (status == 403)
                l.Add(Line("role", PreflightState.Missing, "Read devices in Intune", "Intune refused to show devices to your account.", askRole, SetupNeeds.IntuneRoleWho));
            else if (status == 200)
                l.Add(Line("role", PreflightState.Ok, "Read devices in Intune", "Your account can read devices in Intune.", "", ""));
            else
                l.Add(Line("role", PreflightState.Unknown, "Read devices in Intune", "Could not be checked now. The device list finds out.", askRole, SetupNeeds.IntuneRoleWho));
            return l;
        }

        public static bool AnyMissing(List<PreflightLine> lines)
        {
            if (lines != null) foreach (PreflightLine l in lines) if (l.State == PreflightState.Missing) return true;
            return false;
        }

        // The Azure role on one resource group, which the Owner of the subscription makes first. TrackVice makes no
        // resource group then, and does not register Microsoft.Storage.
        static string GroupOnly(string account)
        {
            string to = string.IsNullOrEmpty(account) ? "<my account>" : PsArg(account.Trim());
            return "  For a resource group only, the Owner of the subscription can make one and give the role on it in Azure PowerShell (the name and the region are a suggestion):\r\n"
                + "  New-AzResourceGroup -Name " + StoragePlan.DefaultGroup + " -Location " + Arm.DefaultRegion + "\r\n"
                + "  New-AzRoleAssignment -SignInName " + to + " -RoleDefinitionName Contributor -ResourceGroupName " + StoragePlan.DefaultGroup + "\r\n"
                + "  For a guest account, -ObjectId with its object ID takes the place of -SignInName.\r\n"
                + "  In a subscription that never had a storage account, the Owner also runs: Register-AzResourceProvider -ProviderNamespace Microsoft.Storage\r\n";
        }

        // A value on a PowerShell line: as it is when it holds only letters, digits and . _ @ + -, else in single quotes,
        // so that an account such as o'neil@contoso.com or a guest's name with #EXT# is one argument.
        public static string PsArg(string value)
        {
            string v = value ?? "";
            // A value that starts with - would be read as the name of a parameter: it is quoted.
            bool plain = v.Length > 0 && v[0] != '-';
            foreach (char ch in v) if (!(char.IsLetterOrDigit(ch) && ch < 128) && ".-_@+".IndexOf(ch) < 0) plain = false;
            if (plain) return v;
            // PowerShell reads the typographic quotes U+2018, U+2019, U+201A and U+201B as a single quote too: each is
            // doubled like the plain one, so none of them ends the value. A line break or another control character
            // never belongs in an account name and is left out.
            System.Text.StringBuilder b = new System.Text.StringBuilder("'");
            foreach (char ch in v)
            {
                if (char.IsControl(ch) || ch == '\u2028' || ch == '\u2029') continue;
                b.Append(ch);
                if (ch == '\'' || ch == '\u2018' || ch == '\u2019' || ch == '\u201A' || ch == '\u201B') b.Append(ch);
            }
            return b.Append('\'').ToString();
        }

        // A short message to send to whoever gives the roles: what to give, to which account, and why.
        public static string Request(string account, List<PreflightLine> lines)
        {
            return Request(account, lines, null);
        }

        // The request holds what is needed to act on it: the link that approves the sign-in app, and for the Azure role
        // the two lines that give it on a resource group only. tenant may be empty.
        public static string Request(string account, List<PreflightLine> lines, string tenant)
        {
            StringBuilder b = new StringBuilder();
            b.Append("To set up TrackVice I need the following for " + (string.IsNullOrEmpty(account) ? "my account" : account) + ":\r\n");
            int n = 0;
            if (lines != null)
                foreach (PreflightLine l in lines)
                {
                    if (l.State != PreflightState.Missing || l.Ask.Length == 0) continue;
                    b.Append("- " + char.ToUpperInvariant(l.Ask[0]) + l.Ask.Substring(1) + ".");
                    if (l.Who.Length > 0) b.Append(" " + l.Who + (l.Who.EndsWith(".", StringComparison.Ordinal) ? "" : " can give it."));
                    b.Append("\r\n");
                    n++;
                    if (l.Scopes.Length > 0)
                    {
                        b.Append("  Link to approve it (the page that opens afterwards can say that localhost cannot be reached: the approval is given by then):\r\n");
                        b.Append("  " + AdminConsent.Link(tenant, GraphClient.DefaultClientId, l.Scopes) + "\r\n");
                        b.Append("  Permissions: " + SetupErrors.Permissions(l.Scopes) + ".\r\n");
                    }
                    if (l.Id == "storage") b.Append(GroupOnly(account));
                }
            if (n == 0) return "";
            foreach (PreflightLine l in lines)
            {
                if (l.Id != "storage" || l.State != PreflightState.Missing) continue;
                b.Append("If the sign-in to Azure asks for approval of the app \"" + SetupErrors.AppName(Arm.ClientId) + "\" too, this link approves it:\r\n  " + AdminConsent.Link(tenant, Arm.ClientId, Arm.Scope) + "\r\n");
                break;
            }
            bool phones = false;
            foreach (PreflightLine x in lines) if (x.State == PreflightState.Missing && x.Id == "mobile") phones = true;
            b.Append("It is for TrackVice, which follows Windows deployments with Autopilot and task sequences" + (phones ? ", and the status of phones and tablets." : "."));
            return b.ToString();
        }

        // The card under "what your account can do" when something is Missing: what to do, and that the setup can go on and
        // what does not work until then.
        public static string MissingText(string destination, List<PreflightLine> lines)
        {
            string t = "Ask for what is marked Missing, then choose Sign in again. Copy request puts a short message with the exact roles on the clipboard.";
            bool azure = false, intune = false;
            if (lines != null)
                foreach (PreflightLine l in lines)
                {
                    if (l == null || l.State != PreflightState.Missing) continue;
                    if (l.Id == "subscription" || l.Id == "storage" || l.Id == "provider") azure = true;
                    else intune = true;
                }
            if (!azure && !intune) return t;
            string later = azure ? "Set up storage" : destination == SetupDestinations.Intune ? "the list of devices" : "Add to Intune";
            if (azure && intune) later += " and Add to Intune";
            return t + "\nYou can go on with Next, but " + later + " will not work until it is there.";
        }

        // Azure refused to make the storage account: the line that said Ready, or could not say, is put right, so the page
        // does not say yes and no at once and the request asks for the role. False for any other failure, such as a policy.
        public static bool MarkDenied(List<PreflightLine> lines, Exception failure)
        {
            SetupException se = failure as SetupException;
            if (lines == null || se == null) return false;
            bool denied = se.Code == "AuthorizationFailed" || (se.Status == 403 && se.Message.StartsWith("Your account may not", StringComparison.Ordinal) && se.Code != "LinkedAuthorizationFailed" && se.Code != "RequestDisallowedByPolicy");
            if (!denied) return false;
            PreflightLine line = lines.Find(delegate (PreflightLine l) { return l != null && l.Id == "storage"; });
            if (line == null)
            {
                line = Line("storage", PreflightState.Missing, "Create the storage account", "", "", "");
                lines.Add(line);
            }
            line.State = PreflightState.Missing;
            line.Detail = "Azure refused it when TrackVice tried.";
            line.Ask = "the Azure role Contributor on the subscription, or on a resource group that already exists";
            line.Who = SetupNeeds.AzureWho + " gives it.";
            return true;
        }

        public static string StateText(PreflightState s)
        {
            return s == PreflightState.Ok ? "Ready" : s == PreflightState.Missing ? "Missing" : "Checked later";
        }
    }

    // ---------- errors ----------

    // A failure in three parts, so the window can always say what happened, why, and the one thing to do.
    public sealed class SetupProblem
    {
        public string What = "", Why = "", Do = "";
        // The one thing to do is to sign in again: the window offers that instead of Retry.
        public bool SignInAgain;
        // The storage account is not there any more: the window offers to set up the storage again.
        public bool StorageGone;
        // The message for an administrator who must approve the sign-in app, or empty. The window offers to copy it.
        public string Admin = "";

        public string Text
        {
            get { return What + " " + Why + " " + Do; }
        }
    }

    public static class SetupErrorMap
    {
        public const string RetrySafe = "Nothing is made twice.";

        // doing completes "Could not ...", such as "set up the storage".
        public static SetupProblem Explain(Exception ex, string doing)
        {
            if (ex == null || ex is OperationCanceledException) return null;
            SetupProblem p = new SetupProblem();
            p.What = "Could not " + doing + ".";
            // Shown on the page and copied with Copy details: never with a token or key in it.
            string msg = (ShareMask.Text(Txt.Clean(ex.Message, 2000, false) ?? "") ?? "").Trim().Replace(SetupErrors.PickGroup, SetupErrors.PickGroupWizard);
            SetupException se = ex as SetupException;
            int status = se != null ? se.Status : 0;
            string code = se != null ? se.Code ?? "" : "";
            string gone = StorageReach.Explain(msg);
            if (gone != null)
            {
                p.Why = gone;
                p.Do = "If it was deleted, set up the storage again: customers that used it then need a new customer code. If it was restored in the Azure portal, press Retry.";
                p.StorageGone = true;
                return p;
            }
            if (msg.StartsWith("Could not reach ", StringComparison.Ordinal) || ex is System.Net.WebException || ex is System.Net.Sockets.SocketException || ex is TimeoutException)
            {
                p.Why = msg.Length > 0 ? Sentence(msg) : "This PC could not reach Microsoft.";
                p.Do = "Check the internet connection and the proxy, then press Retry. " + RetrySafe;
                return p;
            }
            if (code == SetupWizard.ConfirmTenant || code == SetupWizard.ShareChanged)
            {
                p.What = code == SetupWizard.ConfirmTenant ? "Confirm the tenant first." : p.What;
                p.Why = First(msg);
                p.Do = Rest(msg);
                if (p.Do.Length == 0) p.Do = "Then press Retry.";
                return p;
            }
            if (code == SetupWizard.WrongTenant)
            {
                p.Why = First(msg);
                p.Do = Rest(msg);
                p.SignInAgain = true;
                return p;
            }
            if (status == 401 || msg.IndexOf("Sign in again", StringComparison.OrdinalIgnoreCase) >= 0 || msg == "Not signed in.")
            {
                if (status == 401 || msg == "Not signed in.")
                {
                    p.Why = "The sign-in has expired or is not there.";
                    p.Do = "Sign in again, then press Retry. " + RetrySafe;
                }
                else
                {
                    // The reason is every sentence but the one that says to sign in again, which, with what follows it,
                    // is the advice: "Nothing was changed. The sign-in is to the tenant of Fabrikam. Sign in again to ...".
                    List<string> why = new List<string>(), todo = new List<string>();
                    foreach (string x in Sentences(msg))
                        (todo.Count > 0 || x.IndexOf("Sign in again", StringComparison.OrdinalIgnoreCase) >= 0 ? todo : why).Add(x);
                    p.Why = why.Count > 0 ? string.Join(" ", why.ToArray()) : "The sign-in cannot be used for this step.";
                    p.Do = string.Join(" ", todo.ToArray()) + " Then press Retry. " + RetrySafe;
                }
                p.SignInAgain = true;
                return p;
            }
            if (status == 429 || status >= 500)
            {
                p.Why = "Microsoft's service is busy or not answering (HTTP " + status.ToString(CultureInfo.InvariantCulture) + ").";
                p.Do = "Wait a minute, then press Retry. " + RetrySafe;
                return p;
            }
            if (status == 403 || code == "AuthorizationFailed" || msg.StartsWith("Access denied", StringComparison.OrdinalIgnoreCase) || msg.StartsWith("Your account may not", StringComparison.OrdinalIgnoreCase))
            {
                p.Why = First(msg);
                string rest = Rest(msg);
                p.Do = (rest.Length > 0 ? rest + " " : "Ask for the role that is missing. ") + "Then press Retry.";
                return p;
            }
            bool nameTaken = msg.IndexOf("already taken", StringComparison.OrdinalIgnoreCase) >= 0 || msg.IndexOf("already in use", StringComparison.OrdinalIgnoreCase) >= 0
                || code.IndexOf("AlreadyTaken", StringComparison.OrdinalIgnoreCase) >= 0 || code.IndexOf("AlreadyExists", StringComparison.OrdinalIgnoreCase) >= 0;
            if (nameTaken)
            {
                p.Why = Sentence(msg);
                p.Do = "Choose Change and give another name, then press Retry.";
                return p;
            }
            if (status == 409)
            {
                // A conflict that is not about a name, such as a resource group that is being deleted or a lock: another
                // name does not help.
                p.Why = First(msg);
                string rest = Rest(msg);
                p.Do = (rest.Length > 0 ? rest + " " : "Wait a minute, then press Retry. If it happens again, look at the resource in the Azure portal. ") + (rest.Length > 0 ? "Then press Retry. " : "") + RetrySafe;
                return p;
            }
            if (ex is UnauthorizedAccessException || ex is IOException)
            {
                p.Why = Sentence(msg);
                p.Do = "Check the path and that your account may write there, then press Retry.";
                return p;
            }
            if (se != null || ex is ArgumentException)
            {
                p.Why = First(msg);
                string rest = Rest(msg);
                p.Do = rest.Length > 0 ? rest : "Correct this, then press Retry.";
                return p;
            }
            p.Why = msg.Length > 0 ? Sentence(msg) : ex.GetType().Name + ".";
            p.Do = "Press Retry. If it happens again, choose Help > Report a problem. " + RetrySafe;
            return p;
        }

        public const string SignInRetry = "Press Retry to sign in again.";
        public const string CodeAfterRetry = "To sign in with a code, press Retry, then Sign in with a code instead at the bottom of the window.";
        public const string SignInCancelled = "The sign-in was cancelled in the browser.";

        // A sign-in that failed or was cancelled. The card's Retry starts the same sign-in again, so the advice says that,
        // and everything Microsoft's answer says to do (who can give consent, where) is kept. Nothing was changed by it.
        public static SetupProblem ExplainSignIn(string message, string doing, string adminMessage = null)
        {
            SetupProblem p = ExplainSignInText(message, doing);
            if (!string.IsNullOrEmpty(adminMessage) && AdminConsent.Helps(message))
            {
                p.Admin = adminMessage;
                string todo = p.Do.EndsWith(SignInRetry, StringComparison.Ordinal) ? p.Do.Substring(0, p.Do.Length - SignInRetry.Length).Trim() : p.Do;
                p.Do = (todo + " Press \"" + AdminConsent.CopyLabel + "\" and send it to an administrator of the tenant. When it is approved, press Retry.").Trim();
            }
            return p;
        }

        static SetupProblem ExplainSignInText(string message, string doing)
        {
            SetupProblem p = new SetupProblem();
            p.What = "Could not " + doing + ".";
            string msg = (ShareMask.Text(Txt.Clean(message ?? "", 2000, false) ?? "") ?? "").Trim();
            if (msg.Length == 0 || msg == SignInCancelled)
            {
                p.What = "The sign-in was not finished.";
                p.Why = msg.Length == 0 ? "The sign-in stopped before an account was chosen." : SignInCancelled;
                p.Do = SignInRetry + " Nothing was changed.";
                return p;
            }
            if (msg.StartsWith("Could not reach ", StringComparison.Ordinal))
            {
                p.Why = Sentence(msg);
                p.Do = "Check the internet connection and the proxy. " + SignInRetry;
                return p;
            }
            p.Why = First(msg);
            // The button for a code shows only while a sign-in waits, so the way to it is Retry.
            string rest = Rest(msg).Replace(BrowserErrors.CodeHelp, CodeAfterRetry);
            p.Do = (rest.Length > 0 ? rest + " " : "") + SignInRetry;
            return p;
        }

        static string Sentence(string s)
        {
            string t = (s ?? "").Trim();
            if (t.Length == 0) return "";
            char end = t[t.Length - 1];
            return end == '.' || end == '!' || end == '?' || end == ')' ? t : t + ".";
        }

        // Where the first sentence ends: a full stop followed by a space and a capital letter.
        static int Cut(string s)
        {
            for (int i = 0; i + 2 < s.Length; i++)
                if (s[i] == '.' && s[i + 1] == ' ' && char.IsUpper(s[i + 2])) return i + 1;
            return -1;
        }

        static List<string> Sentences(string msg)
        {
            List<string> l = new List<string>();
            string s = (msg ?? "").Trim();
            while (s.Length > 0)
            {
                int c = Cut(s);
                if (c < 0) { l.Add(Sentence(s)); break; }
                l.Add(Sentence(s.Substring(0, c)));
                s = s.Substring(c).Trim();
            }
            return l;
        }

        static string First(string msg)
        {
            int c = Cut(msg);
            return Sentence(c < 0 ? msg : msg.Substring(0, c));
        }

        static string Rest(string msg)
        {
            int c = Cut(msg);
            return c < 0 ? "" : Sentence(msg.Substring(c).Trim());
        }
    }

    // ---------- storage, found or made with defaults ----------

    // What the Storage page shows before anything is made: Hosted storage as it is saved, an account that was found, or
    // the names a new one gets. Change edits the names; the defaults are right for most.
    public sealed class StoragePlan
    {
        public const string DefaultGroup = "rg-trackvice";

        // Hosted storage is saved on this PC: nothing to make.
        public OwnStorage Saved;
        public List<AzureSubscription> Subscriptions = new List<AzureSubscription>();
        public AzureSubscription Subscription;
        // An account that is there and is used. Null makes a new one.
        public AzureAccount Existing;
        // Why the account that is there was picked, as a sentence.
        public string FoundWhy = "";
        public string AccountName = "", ResourceGroup = DefaultGroup, Region = Arm.DefaultRegion;
        public bool NewGroup = true;
        public int RetentionDays = StorageSecurity.DefaultDays;
        public List<string> Groups = new List<string>();
        public List<AzureAccount> Accounts = new List<AzureAccount>();
        // A storage account in the customer's own Azure, for this customer only (SetupStorage.PlanForCustomer).
        public bool ForCustomer;
        // ForCustomer, and the customer is your own organization (SetupWords.OwnOrganization): no customer is named.
        public bool OwnOrganization;
        // The name the new account is made from, such as northwind for northwindtrackvice.
        public string Customer = "";
        // The naming style of a new account in the customer's Azure. Null: the names of TrackVice 2.8.1, rg-trackvice and
        // northwindtrackvice, as the Hosted storage window and older callers make them.
        public NamingPattern Pattern;
        // The Names card of a storage account in the customer's Azure: what is made, or what is there and is used. The
        // names are taken from it before the account is made (TakeNames). Null for Hosted storage.
        public NamePlan Names;
        // The names an earlier run of this setup chose, so that it finds and makes the same ones.
        public List<SetupName> Kept;
        // The subscriptions whose storage accounts could not be read, by ID, with what Azure answered. A new account is
        // not made in one of them: an account an earlier setup made may be there, and would be made twice.
        public Dictionary<string, string> ReadErrors = new Dictionary<string, string>();

        // True when the storage accounts of the subscription for a new account could not be read: Look again first.
        public bool LookAgain
        {
            get { return ForCustomer && NewAccount && Subscription != null && ReadErrors.ContainsKey(Subscription.Id ?? ""); }
        }

        public NamingContext NameContext()
        {
            NamingContext c = new NamingContext();
            c.Customer = Customer ?? "";
            c.Region = Region ?? "";
            c.OwnOrganization = OwnOrganization;
            return c;
        }

        // Puts the names of the Names card into the plan, for a new account. An account that is there keeps its names.
        public void TakeNames()
        {
            if (Names == null || Saved != null || Existing != null) return;
            AccountName = Names.Name(NameKind.StorageAccount);
            string g = Names.Name(NameKind.ResourceGroup);
            if (g.Length > 0) ResourceGroup = g;
            bool known = false;
            foreach (string x in Groups)
                if (string.Equals(x, ResourceGroup, StringComparison.OrdinalIgnoreCase)) { known = true; ResourceGroup = x; }
            NewGroup = !known;
        }

        // The other way: what Change picked or typed, onto the Names card.
        public void SyncNames()
        {
            if (Names == null) return;
            if (Existing != null)
            {
                Names.Reuse(NameKind.StorageAccount, Existing.Name, FoundWhy.Length > 0 ? FoundWhy : "Picked in Change.");
                Names.Reuse(NameKind.ResourceGroup, Existing.ResourceGroup, "The resource group of " + Existing.Name + ".");
                return;
            }
            Names.NotReused(NameKind.StorageAccount);
            Names.NotReused(NameKind.ResourceGroup);
            Names.Edit(NameKind.StorageAccount, AccountName);
            Names.Edit(NameKind.ResourceGroup, ResourceGroup);
            MarkGroup();
        }

        // The resource group on the card is there already in the subscription: it is used.
        public void MarkGroup()
        {
            if (Names == null) return;
            NameRow r = Names.Row(NameKind.ResourceGroup);
            if (r == null || r.Reused) return;
            bool there = false;
            foreach (string x in Groups) if (string.Equals(x, r.Value, StringComparison.OrdinalIgnoreCase)) there = true;
            if (there) Names.Take(NameKind.ResourceGroup, r.Value, NameCheck.Of(NameState.Exists, "It is in the subscription" + (Subscription != null ? " " + Subscription.Name : "") + "."), null);
            else if (Groups.Count > 0) Names.Take(NameKind.ResourceGroup, r.Value, NameCheck.Of(NameState.Free, "A new resource group."), null);
        }

        public bool Ready
        {
            get { return Saved != null; }
        }

        public bool NewAccount
        {
            get { return Saved == null && Existing == null; }
        }

        // One sentence for the top of the page.
        public string Headline
        {
            get
            {
                if (Saved != null) return "Hosted storage is set up: " + Saved.Account + ".";
                if (ForCustomer && Existing != null) return "Found the storage account " + Existing.Name + " in " + SetupWords.Whose(OwnOrganization) + " Azure. TrackVice uses it.";
                if (ForCustomer && Names != null && Names.Problem() != null) return "TrackVice makes a storage account in " + SetupWords.Whose(OwnOrganization) + " Azure once the names below are right.";
                if (ForCustomer) return "TrackVice makes the storage account " + AccountName + " in " + SetupWords.Whose(OwnOrganization) + " Azure.";
                if (Existing != null) return "Found the storage account " + Existing.Name + ". TrackVice uses it.";
                return "TrackVice makes the storage account " + AccountName + ".";
            }
        }

        // What pressing the button makes, in the words of the glossary. Nothing here is an Azure internal.
        public List<string> Lines()
        {
            List<string> l = new List<string>();
            if (Saved != null)
            {
                l.Add("Storage account " + Saved.Account + (Saved.Region.Length > 0 ? " in " + Saved.Region : "") + ", set up on this PC already.");
                if (Saved.PublishedVersion.Length > 0) l.Add("TrackVice " + Saved.PublishedVersion + " is there for the devices.");
                return l;
            }
            string sub = Subscription != null ? Subscription.Name : "";
            if (Existing != null)
                l.Add("In the subscription " + sub + ", resource group " + ResourceGroup + ". Its settings are kept.");
            else
                l.Add("In the subscription " + sub + ", region " + Region + ", resource group " + ResourceGroup + (NewGroup ? " (new)." : "."));
            l.Add(ForCustomer ? "Sessions and logs are deleted after " + Retention.Days(RetentionDays) + ", the small history records after 13 months." : "Uploads are deleted after " + RetentionDays + " days.");
            l.Add(Existing != null
                ? "TrackVice is put there for the devices to download, signed by this PC, in place of an older version. A newer one is kept."
                : "TrackVice is put there for the devices to download, signed by this PC.");
            return l;
        }

        // What is wrong with the names of a new account, or null.
        public string Problem()
        {
            if (Saved != null || Existing != null) return null;
            if (Subscription == null && ForCustomer && OwnOrganization) return "Your account sees no Azure subscription in your organization's tenant. Ask for Contributor on a subscription, then sign in again.";
            if (Subscription == null && ForCustomer) return "Your account sees no Azure subscription in the customer's tenant. Ask the customer for Contributor on a subscription, then sign in again.";
            if (Subscription == null) return "Your account sees no Azure subscription. Ask for Contributor on a subscription, then sign in again.";
            if (LookAgain)
                return "TrackVice could not read the storage accounts in the subscription " + Subscription.Name + ", so it cannot tell whether " + SetupWords.Whose(OwnOrganization) + " storage account is there already, and would make a second one. "
                    + "What Azure answered: " + Txt.Short(ReadErrors[Subscription.Id ?? ""], 300) + " Press Retry to look again. If it happens again, check that your account has Reader or Contributor on the subscription.";
            if (Names != null)
            {
                string np = Names.Problem();
                if (np != null) return np;
                TakeNames();
            }
            string rule = Arm.NameRule(AccountName);
            if (rule != null) return rule;
            if ((ResourceGroup ?? "").Trim().Length == 0) return "Enter a resource group.";
            return null;
        }
    }

    public static class SetupStorage
    {
        // How many subscriptions are read to find an account that is there.
        public const int MaxSubscriptions = 10;

        // True for an account TrackVice most likely made: it is in rg-trackvice, or its name ends in trackvice.
        public static bool LooksOurs(AzureAccount a)
        {
            if (a == null) return false;
            if (string.Equals(a.ResourceGroup, StoragePlan.DefaultGroup, StringComparison.OrdinalIgnoreCase)) return true;
            // The resource groups of the CAF style: rg-trackvice-<customer>-<region>.
            if ((a.ResourceGroup ?? "").StartsWith(StoragePlan.DefaultGroup + "-", StringComparison.OrdinalIgnoreCase)) return true;
            string n = (a.Name ?? "").ToLowerInvariant();
            return n.EndsWith("trackvice", StringComparison.Ordinal) && n.Length > "trackvice".Length;
        }

        // Finds the storage or the names for a new one. Reads only: the subscriptions, their storage accounts and
        // resource groups, and whether the name is free. saved is Hosted storage on this PC, or null.
        public static StoragePlan Plan(Arm arm, List<AzureSubscription> subs, OwnStorage saved, IEnumerable<Customer> customers, string account)
        {
            StoragePlan p = new StoragePlan();
            if (saved != null) { p.Saved = saved; p.RetentionDays = saved.RetentionDays; return p; }
            p.Subscriptions = subs ?? new List<AzureSubscription>();
            if (p.Subscriptions.Count == 0) return p;
            p.Subscription = p.Subscriptions[0];

            // 1. The account the customers on this PC upload to.
            List<UsedAccount> used = StorageFinder.Used(customers ?? new List<Customer>());
            Dictionary<string, List<AzureAccount>> bySub = new Dictionary<string, List<AzureAccount>>();
            int read = 0;
            foreach (AzureSubscription s in p.Subscriptions)
            {
                if (read++ >= MaxSubscriptions) break;
                try { bySub[s.Id] = arm.StorageAccounts(s.Id); }
                catch (SetupException) { }
            }
            foreach (UsedAccount u in used)
                foreach (AzureSubscription s in p.Subscriptions)
                {
                    List<AzureAccount> accts;
                    if (!bySub.TryGetValue(s.Id, out accts)) continue;
                    foreach (AzureAccount a in accts)
                        if (string.Equals(a.Name, u.Name, StringComparison.OrdinalIgnoreCase))
                        {
                            Take(p, s, a, accts, StorageFinder.UsedLine(u.Customers));
                            return p;
                        }
                }
            // 2. An account that looks like one TrackVice made, such as after a setup that stopped half way.
            foreach (AzureSubscription s in p.Subscriptions)
            {
                List<AzureAccount> accts;
                if (!bySub.TryGetValue(s.Id, out accts)) continue;
                foreach (AzureAccount a in accts)
                    if (LooksOurs(a))
                    {
                        Take(p, s, a, accts, "It is in the resource group " + a.ResourceGroup + ".");
                        return p;
                    }
            }
            // 3. A new one, with names that are free.
            List<AzureAccount> have;
            if (bySub.TryGetValue(p.Subscription.Id, out have)) p.Accounts = have;
            Names(arm, p, account);
            return p;
        }

        // The name a customer's own storage account gets from a customer name or a domain label: letters and digits,
        // lower case, such as northwind from Northwind Traders' northwind.onmicrosoft.com.
        public static string CustomerLabel(string name)
        {
            // As the container names of Hosted storage: Nørdvind gives nordvind, Æble gives aeble.
            string t = (name ?? "").ToLowerInvariant().Replace("æ", "ae").Replace("ø", "o").Replace("ß", "ss").Normalize(NormalizationForm.FormD);
            StringBuilder b = new StringBuilder();
            foreach (char c in t) if ((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9')) b.Append(c);
            return b.ToString();
        }

        // Finds the storage account in the customer's own Azure, or the names for a new one. subs are the subscriptions
        // the Azure sign-in to the customer's tenant sees; own is Hosted storage, which is never used for this; customer
        // is the customer's name or a label of its domain. Reads only. In order:
        // 1. the account a customer of that name on this PC uploads to;
        // 2. the account with the name TrackVice gives the customer;
        // 3. an account TrackVice most likely made (rg-trackvice, or a name that ends in trackvice) that no other
        //    customer on this PC uses;
        // 4. a new one in rg-trackvice, named after the customer.
        public static StoragePlan PlanForCustomer(Arm arm, List<AzureSubscription> subs, OwnStorage own, IEnumerable<Customer> customers, string customer)
        {
            return PlanForCustomer(arm, subs, own, customers, customer, null, null);
        }

        // pattern names a new account (null: the names of 2.8.1); kept are the names an earlier run of this setup chose,
        // and an account with the kept name or the name of the pattern is found in step 2 as well.
        public static StoragePlan PlanForCustomer(Arm arm, List<AzureSubscription> subs, OwnStorage own, IEnumerable<Customer> customers, string customer, NamingPattern pattern, List<SetupName> kept)
        {
            StoragePlan p = new StoragePlan();
            p.ForCustomer = true;
            p.Pattern = pattern;
            p.Kept = kept;
            string label = CustomerLabel(customer);
            p.Customer = label;
            p.Subscriptions = subs ?? new List<AzureSubscription>();
            if (p.Subscriptions.Count == 0) return p;
            p.Subscription = p.Subscriptions[0];
            string yours = own != null ? (own.Account ?? "").ToLowerInvariant() : "";
            List<Customer> all = new List<Customer>(customers ?? new List<Customer>());
            Dictionary<string, List<AzureAccount>> bySub = new Dictionary<string, List<AzureAccount>>();
            int read = 0;
            foreach (AzureSubscription s in p.Subscriptions)
            {
                if (read++ >= MaxSubscriptions) break;
                try
                {
                    List<AzureAccount> accts = arm.StorageAccounts(s.Id);
                    accts.RemoveAll(delegate (AzureAccount a) { return string.Equals(a.Name, yours, StringComparison.OrdinalIgnoreCase); });
                    bySub[s.Id] = accts;
                }
                catch (SetupException ex)
                {
                    // A role on a resource group only: the accounts of the groups the account sees are read instead.
                    List<AzureAccount> inGroups = ex.Status == 403 ? arm.StorageAccountsInGroups(s.Id) : null;
                    if (inGroups == null) { p.ReadErrors[s.Id ?? ""] = ex.Message ?? ""; continue; }
                    inGroups.RemoveAll(delegate (AzureAccount a) { return string.Equals(a.Name, yours, StringComparison.OrdinalIgnoreCase); });
                    bySub[s.Id] = inGroups;
                }
            }
            Customer named = null;
            foreach (Customer c in all) if (CustomerLabel(c.Name) == label && label.Length > 0) named = c;
            string usedByNamed = named != null ? StorageFinder.AccountOf(named.AgentLocation) : null;
            string want = Arm.Suggest(label, 0);
            List<string> wanted = new List<string>();
            wanted.Add(want);
            string keptName = NamePlan.Kept(kept, NameKind.StorageAccount);
            if (keptName != null) wanted.Add(keptName.ToLowerInvariant());
            if (pattern != null) wanted.Add((Naming.Suggest(NameKind.StorageAccount, p.NameContext(), pattern) ?? "").ToLowerInvariant());
            for (int pass = 0; pass < 3; pass++)
                foreach (AzureSubscription s in p.Subscriptions)
                {
                    List<AzureAccount> accts;
                    if (!bySub.TryGetValue(s.Id, out accts)) continue;
                    foreach (AzureAccount a in accts)
                    {
                        string n = (a.Name ?? "").ToLowerInvariant();
                        if (pass == 0 && usedByNamed != null && n == usedByNamed)
                        {
                            Take(p, s, a, accts, StorageFinder.UsedLine(new List<string>(new string[] { named.Name })));
                            return p;
                        }
                        if (pass == 1 && wanted.Contains(n))
                        {
                            Take(p, s, a, accts, "It has the name TrackVice would give it.");
                            return p;
                        }
                        if (pass == 2 && LooksOurs(a) && UsedBy(all, n).Count == 0)
                        {
                            Take(p, s, a, accts, "It is in the resource group " + a.ResourceGroup + ".");
                            return p;
                        }
                    }
                }
            List<AzureAccount> have;
            if (bySub.TryGetValue(p.Subscription.Id, out have)) p.Accounts = have;
            NamesFrom(arm, p, label);
            return p;
        }

        // A new account goes in this resource group, which is there: the one the account has its role on.
        public static void UseGroup(StoragePlan p, string group)
        {
            if (p == null || !p.NewAccount || string.IsNullOrEmpty(group) || string.Equals(p.ResourceGroup, group, StringComparison.OrdinalIgnoreCase) && !p.NewGroup) return;
            p.ResourceGroup = group;
            p.NewGroup = false;
            if (p.Names == null) return;
            p.Names.Edit(NameKind.ResourceGroup, group);
            p.MarkGroup();
        }

        // What the account may do for the plan's storage, read only. A role on one resource group only: the plan's new
        // account goes in that group, and no group is made.
        public static List<PreflightLine> Checked(Arm arm, List<AzureSubscription> subs, StoragePlan p)
        {
            List<PreflightLine> lines = SetupPreflight.Azure(arm, subs, p.Subscription, p.Groups);
            foreach (PreflightLine line in lines) if (line.Group.Length > 0) UseGroup(p, line.Group);
            return lines;
        }

        // The customers on this PC whose devices upload to the storage account with this name.
        public static List<string> UsedBy(IEnumerable<Customer> customers, string account)
        {
            List<string> l = new List<string>();
            string a = (account ?? "").ToLowerInvariant();
            if (a.Length == 0 || customers == null) return l;
            foreach (Customer c in customers)
                if (StorageFinder.AccountOf(c.AgentLocation) == a && !l.Contains(c.Name)) l.Add(c.Name);
            return l;
        }

        static void Take(StoragePlan p, AzureSubscription s, AzureAccount a, List<AzureAccount> accts, string why)
        {
            p.Subscription = s;
            p.Existing = a;
            p.Accounts = accts;
            p.FoundWhy = why;
            p.ResourceGroup = a.ResourceGroup ?? "";
            p.Region = string.IsNullOrEmpty(a.Location) ? p.Region : a.Location;
            p.NewGroup = false;
            if (!p.ForCustomer || p.Pattern == null) return;
            // What is there wins over the names a new one would get.
            p.Names = NamePlan.ForStorage(p.NameContext(), p.Pattern);
            p.SyncNames();
        }

        // The names of a new account in the plan's subscription: the resource group rg-trackvice, used when it is there,
        // and an account name made from the organization of the sign-in, with a number when the name is taken.
        public static void Names(Arm arm, StoragePlan p, string account)
        {
            NamesFrom(arm, p, SetupWizard.OrganizationOf(account));
        }

        // The same with the name made from org, such as northwind for northwindtrackvice. With the customer's own Azure
        // (ForCustomer) the names come from the naming style of the plan and go on its Names card; without a style they
        // are the ones of 2.8.1. The resource group is used when it is there; a taken account name gives the next one.
        public static void NamesFrom(Arm arm, StoragePlan p, string org)
        {
            p.Existing = null;
            p.FoundWhy = "";
            NamingPattern pat = p.Pattern ?? NamingPattern.Of(NamingPattern.Classic);
            NamingContext ctx = p.NameContext();
            ctx.Customer = org ?? "";
            string keptGroup = p.ForCustomer ? NamePlan.Kept(p.Kept, NameKind.ResourceGroup) : null;
            string keptAccount = p.ForCustomer ? NamePlan.Kept(p.Kept, NameKind.StorageAccount) : null;
            string group = keptGroup ?? Naming.Suggest(NameKind.ResourceGroup, ctx, pat);
            p.ResourceGroup = group;
            p.NewGroup = true;
            p.Groups = new List<string>();
            try
            {
                foreach (KeyValuePair<string, string> g in arm.ResourceGroups(p.Subscription.Id))
                {
                    p.Groups.Add(g.Key);
                    if (string.Equals(g.Key, group, StringComparison.OrdinalIgnoreCase))
                    {
                        p.NewGroup = false;
                        p.ResourceGroup = g.Key;
                        if (!string.IsNullOrEmpty(g.Value)) p.Region = g.Value;
                    }
                }
            }
            catch (SetupException) { }
            string first = Naming.Suggest(NameKind.StorageAccount, ctx, pat);
            List<string> tries = new List<string>();
            if (keptAccount != null) tries.Add(keptAccount);
            tries.Add(first);
            foreach (string a in Naming.Alternatives(NameKind.StorageAccount, ctx, pat, 4)) if (!tries.Contains(a)) tries.Add(a);
            p.AccountName = keptAccount ?? first;
            string takenFirst = null;
            bool free = false;
            foreach (string name in tries)
            {
                try
                {
                    string why = arm.NameProblem(p.Subscription.Id, name);
                    if (why == null) { p.AccountName = name; free = true; break; }
                    if (name == first) takenFirst = why;
                }
                catch (SetupException) { p.AccountName = name; break; }
            }
            // A Names card only for a caller that gave a style: the others set the names of the plan themselves.
            if (!p.ForCustomer || p.Pattern == null) { p.Names = null; return; }
            ctx.Region = p.Region;
            p.Names = NamePlan.ForStorage(ctx, pat);
            NameRow rg = p.Names.Row(NameKind.ResourceGroup);
            rg.Value = rg.Initial = p.ResourceGroup;
            p.MarkGroup();
            NameRow st = p.Names.Row(NameKind.StorageAccount);
            st.Suggested = first;
            st.Value = st.Initial = p.AccountName;
            if (free) p.Names.Take(NameKind.StorageAccount, p.AccountName, NameCheck.Of(NameState.Free, null), null);
            if (takenFirst != null && p.AccountName != first) st.Note = first + " is taken, so the next free name is used.";
        }
    }

    // ---------- the work of each step ----------

    // What the customer step finds for a name.
    public enum CustomerSituation { New, Reuse, Update }

    // Does the work of the steps with the logic TrackVice already has, and writes what it made into the state. Every
    // method can run twice: what is there is found and used, and the state says so.
    public sealed partial class SetupWizardRun
    {
        public readonly SetupWizardState State;
        readonly IWeb web;
        readonly ISecretStore secrets;
        readonly IUpdateKeyStore keys;
        readonly CustomerBook book;
        // Saves the customer list after a change. The window gives one; tests count the calls.
        public Action SaveBook = delegate { };
        public Func<DateTime> Now = delegate { return DateTime.UtcNow; };
        public Action<string> Progress = delegate { };
        // The folder the platform scripts are saved in, or null to save none.
        public string ScriptFolder;
        // Kept between tries, so that a storage account made before a failure is not made again.
        OwnStorageRun storageRun;
        // The storage account in the customer's own Azure: kept between tries, so an account made before a failure is
        // not made again, and until the Customer step, which puts its links in the customer code. In memory only.
        NewCustomerRun customerStorage;
        bool customerStorageOk;
        // Whether agent/settings.json, written once to the customer's storage, turns the MDM pack on.
        public bool MdmPackOn = true;
        public string Script = "";
        // The tenant ID of the Intune sign-in of this run, or empty. A customer kept with another tenant is refused.
        public string SignedTenantId = "";
        // The bytes of the TrackVice.exe that runs, which is the one put on a share. The script pins its SHA-256.
        public Func<byte[]> RunningExe;
        // Why the script could not be made again, such as a TrackVice.exe on the share that was changed, or empty.
        public string ScriptProblem = "";

        public SetupWizardRun(SetupWizardState state, IWeb web, ISecretStore secrets, IUpdateKeyStore keys, CustomerBook book)
        {
            State = state ?? new SetupWizardState();
            this.web = web;
            this.secrets = secrets;
            this.keys = keys;
            this.book = book;
            // Read once, so a run that sets up storage again after the account was deleted keeps Hosted storage.
            HostedOffered = Features.HostedOffered(OwnStorage.Load(secrets) != null);
        }

        // Whether Hosted storage can be chosen in this run: it is set up on this PC, or offered for new setups
        // (Features.HostedStorageForNew). Otherwise its card is shown greyed out and customer storage is used.
        public bool HostedOffered;
        // The person said yes to AgentPlace.AskReplace: the customer storage step replaces latest.json signed with
        // another update key. Only for this run.
        public bool ReplaceOtherKey;
        // What the customer storage step found when it stopped for another key, for the question.
        public PlaceLook OtherKeyPlace;
        // The Names card of the Devices step, as the window shows it, or null: then the names kept in the state are used,
        // else those of 2.8.1.
        public NamePlan DeviceNames;

        // A setup in progress with Hosted storage on a PC that has none, while Hosted storage is not offered for new
        // setups: it goes on with customer storage. A customer that was added already is left as it is. The line to
        // show, or null when nothing changed.
        public string SettleHostedPlace()
        {
            return SetupWizard.SettleHosted(State, HostedOffered);
        }

        // True when the devices of this destination get the agent and its customer code or share.
        public bool HasAgent
        {
            get { ISetupDestination d = SetupDestinations.Find(State.Destination); return d == null || d.HasAgent; }
        }

        // The Devices work of a destination that does its own, or null.
        public ISetupDevicesWork Work
        {
            get { return SetupDestinations.Find(State.Destination) as ISetupDevicesWork; }
        }

        public OwnStorage Own
        {
            get { return OwnStorage.Load(secrets); }
        }

        string PublicKey()
        {
            try
            {
                using (RSACryptoServiceProvider k = UpdateKeys.Load(keys)) return k == null ? "" : UpdateKeys.PublicKey(k);
            }
            catch (Exception) { return ""; }
        }

        public void Choose(string destination)
        {
            ISetupDestination d = SetupDestinations.Find(destination);
            if (d == null) throw new SetupException("Choose where the devices send their progress.");
            if (State.Destination != d.Id)
            {
                // Another destination: what the earlier one made stays where it is, but is no longer part of this setup.
                State.Destination = d.Id;
                State.StorageDone = State.CustomerDone = State.DevicesDone = State.FirstDeviceSeen = false;
                State.IntuneDone = State.TsDone = State.ShareIntuneOk = false;
                State.Made.Clear();
                State.Target = SetupWizard.TargetAutopilot;
                State.Way = SetupWays.Default(d.Id);
                // Azure keeps the devices' data in the customer's own Azure unless Hosted storage is chosen.
                State.Place = d.Id == SetupDestinations.Azure ? SetupWizard.PlaceCustomer : "";
                State.StorageAccount = State.StorageTenant = "";
                State.Names.Clear();
                customerStorage = null;
                customerStorageOk = false;
            }
            if (State.Target.Length == 0 || State.Target == SetupWizard.TargetTaskSequence) State.Target = SetupWizard.TargetAutopilot;
            if (State.Way.Length == 0) State.Way = SetupWays.Default(d.Id);
            if (State.StartedUtc == DateTime.MinValue) State.StartedUtc = Now();
        }

        // ---------- storage ----------

        // Where the storage of an Azure customer is: SetupWizard.PlaceCustomer or SetupWizard.PlaceYours. Another place
        // starts the Storage step again; what the other one made stays where it is. Not after the customer is added.
        public void ChoosePlace(string place)
        {
            if (State.Destination != SetupDestinations.Azure) return;
            if (place != SetupWizard.PlaceCustomer && place != SetupWizard.PlaceYours) throw new SetupException("Choose where the storage is.");
            if (State.Place == place) return;
            if (place == SetupWizard.PlaceYours && !HostedOffered) throw new SetupException(Features.HostedLater + " Use customer storage.");
            if (State.CustomerDone) throw new SetupException(State.Customer + " is added already. Start over to keep its data somewhere else.");
            State.Place = place;
            State.StorageDone = false;
            State.StorageAccount = "";
            State.Forget(SetupWizard.Storage);
            customerStorage = null;
            customerStorageOk = false;
        }

        // True when this run holds what the Customer step needs of the storage account in the customer's Azure.
        public bool HoldsCustomerStorage
        {
            get { return customerStorageOk && customerStorage != null && customerStorage.StorageReady; }
        }

        public static string PortalLink(string resourceId)
        {
            return string.IsNullOrEmpty(resourceId) ? "" : "https://portal.azure.com/#resource" + resourceId;
        }

        // Whether the saved storage is still there, before it is trusted: Azure is asked when arm is given, else DNS.
        public StorageCheck CheckStorage(Arm arm)
        {
            OwnStorage own = Own;
            StorageCheck c = StorageReach.Check(own, web, arm, book != null ? book.All : null);
            if (c.Confirmed)
            {
                State.StorageDone = false;
                State.Forget(SetupWizard.Storage);
            }
            return c;
        }

        // What Set up storage again forgets on this PC, for the question before it: the saved storage, its key and its
        // agent links. The update key, the customers and everything in Azure stay.
        public static string ForgetText(OwnStorage own, StorageCheck check)
        {
            string name = own != null ? own.Account : check != null ? check.Account : "";
            string t = "TrackVice forgets the storage account " + name + " on this PC: its address, its account key, the agent links and the version for the devices noted here. Nothing in Azure is changed, and the update signature stays.";
            if (check != null && check.Customers.Count > 0) t += "\n\n" + check.CustomersLine;
            return t;
        }

        // Forgets the saved storage on this PC, so the Storage step finds or makes one again. Nothing in Azure is changed.
        // Only after Azure Resource Manager said the account is gone: DNS alone can be wrong or spoofed. False: kept.
        public bool ForgetStorage(StorageCheck check)
        {
            if (check == null || !check.Confirmed) return false;
            OwnStorage own = Own;
            if (own != null && !string.Equals(own.Account, check.Account, StringComparison.OrdinalIgnoreCase)) return false;
            OwnStorage.Forget(secrets);
            storageRun = null;
            State.StorageDone = false;
            State.Forget(SetupWizard.Storage);
            return true;
        }

        // Sets up Hosted storage as the plan says. With Hosted storage saved already it changes nothing.
        public void RunStorage(Arm arm, StoragePlan plan, byte[] exe, string version)
        {
            OwnStorage own = Own;
            if (own == null && !HostedOffered) throw new SetupException(Features.HostedLater + " Use customer storage.");
            if (State.Destination == SetupDestinations.Azure) State.Place = SetupWizard.PlaceYours;
            if (own != null)
            {
                State.Forget(SetupWizard.Storage);
                State.Note(SetupWizard.Storage, "Storage account " + own.Account, "Set up on this PC already.", PortalLink(own.Id), true);
                State.StorageDone = true;
                return;
            }
            if (plan == null || arm == null) throw new SetupException("Not signed in.");
            string problem = plan.Problem();
            if (problem != null) throw new SetupException(problem);
            if (storageRun == null || storageRun.Result != null || !SamePlan(storageRun, plan))
            {
                storageRun = new OwnStorageRun();
                storageRun.Subscription = plan.Subscription;
                storageRun.RetentionDays = plan.RetentionDays;
                if (plan.Existing != null)
                {
                    storageRun.NewAccount = false;
                    storageRun.Account = plan.Existing;
                }
                else
                {
                    storageRun.NewAccount = true;
                    storageRun.AccountName = plan.AccountName.Trim();
                    storageRun.ResourceGroup = plan.ResourceGroup.Trim();
                    storageRun.NewGroup = plan.NewGroup;
                    storageRun.Region = plan.Region;
                }
            }
            OwnStorageRun r = storageRun;
            r.Run(arm, web, keys, secrets, exe, version, Now(), Progress);
            State.Forget(SetupWizard.Storage);
            State.Note(SetupWizard.Storage, "Storage account " + r.Account.Name,
                (plan.Existing != null ? "Was there. " : "") + "In " + plan.Subscription.Name + ". Uploads are deleted after " + r.RetentionDays + " days.", PortalLink(r.Account.Id), plan.Existing != null);
            if (r.KeyCreated) State.Note(SetupWizard.Storage, "Update signature", "Made on this PC. It signs the TrackVice versions the devices accept.", "", false);
            if (r.PublishedNow) State.Note(SetupWizard.Storage, "TrackVice " + version + " is there for the devices", "The devices download it from Hosted storage.", "", false);
            else if (r.Result != null && r.Result.PublishedVersion.Length > 0) State.Note(SetupWizard.Storage, "TrackVice " + r.Result.PublishedVersion + " is there for the devices", "It was there already.", "", true);
            if (r.RuleError.Length > 0) State.Note(SetupWizard.Storage, "Uploads are not deleted by themselves", r.RuleError, "", false);
            // The agent links are signed with access policies, so New agent links can stop them; say so when that failed.
            if (r.Result != null)
                State.Note(SetupWizard.Storage, "Agent links", r.Result.AgentLinksRevocable
                    ? "Signed with access policies: New agent links in Settings can stop them."
                    : "Signed without an access policy, so they cannot be stopped before they expire. Settings > Agents and updates > New agent links makes ones that can.", "", false);
            State.StorageDone = true;
        }

        // Sets up the storage account in the customer's own Azure as the plan says, signed in to the customer's tenant:
        // the account (StorageV2, private, HTTPS only, TLS 1.2, no anonymous access), the containers trackvice for the
        // devices' uploads and trackvice-agent for the TrackVice versions, the lifecycle rule, and the links for the
        // customer code, signed with access policies. TrackVice and agent/settings.json are published there, signed with
        // the update key of this PC. Nothing goes to Hosted storage. Running it again finds and uses what is there; an
        // account whose customer code is kept on this PC gets no new links, so its devices keep sending.
        // True only after the owner confirmed Make new links for an account that holds TrackVice's links already
        // (RotationWords.Warning is shown first). Without it an account in use gets its links signed again, not replaced.
        public bool ReplaceLinks;

        // The Storage step used the links that were in the account (made here before, or on another PC). Make new links is
        // offered for it until the customer code is saved.
        public bool LinksInUse
        {
            get { return customerStorage != null && customerStorage.LinksReused && customerStorage.Links != null && State.StorageDone && !State.CustomerDone; }
        }

        // The owner confirmed new links (RotationWords.Ask): the Storage step runs again and replaces the account's policies.
        public bool MakeNewLinksInstead()
        {
            if (!LinksInUse) return false;
            ReplaceLinks = true;
            customerStorage.Links = null;
            customerStorage.LinksReused = false;
            State.Made.RemoveAll(delegate (SetupMade m) { return m.Step == SetupWizard.Storage && m.Title == "Links for the customer code"; });
            State.StorageDone = false;
            return true;
        }

        public void RunCustomerStorage(Arm arm, StoragePlan plan, byte[] exe, string version)
        {
            if (plan == null || arm == null) throw new SetupException("Not signed in.");
            if (State.Destination != SetupDestinations.Azure) throw new SetupException("Choose Azure first.");
            string problem = plan.Problem();
            if (problem != null) throw new SetupException(problem);
            // Checked here again, before the first request that makes something: the Azure sign-in, else the Intune one.
            if (State.StorageTenant.Length > 0 || SignedTenantId.Length > 0) CheckSignIn(State.StorageTenant.Length > 0 ? State.StorageTenant : SignedTenantId);
            string name = plan.Existing != null ? plan.Existing.Name : (plan.AccountName ?? "").Trim();
            OwnStorage own = Own;
            if (own != null && string.Equals(own.Account, name, StringComparison.OrdinalIgnoreCase))
                throw new SetupException(name + " is Hosted storage, which holds the data of all your customers. Choose Change and pick or name another storage account in the customer's Azure.");
            State.Place = SetupWizard.PlaceCustomer;
            customerStorageOk = false;
            TakeKeptDays();
            plan.RetentionDays = State.SessionDays;
            // An account that is there (such as one made by an older setup, or by hand) with account key access turned
            // off: the links of the customer code are signed with the key, so its devices could not send. Stopped before
            // anything is changed; read again on Retry, so it goes on once the setting is turned on.
            if (plan.Existing != null && plan.Existing.SharedKeyOff) plan.Existing = KeyAccessOn(arm, plan.Subscription, plan.Existing, false);
            NewCustomerRun st = customerStorage;
            if (st == null || !SameCustomerPlan(st, plan))
            {
                st = new NewCustomerRun();
                st.Subscription = plan.Subscription;
                st.RetentionDays = plan.RetentionDays;
                st.AgentContainer = true;
                st.LinkDays = AddCustomerRun.LinkDays;
                if (plan.Existing != null)
                {
                    st.NewAccount = false;
                    st.Account = plan.Existing;
                }
                else
                {
                    st.NewAccount = true;
                    st.AccountName = name;
                    st.ResourceGroup = plan.ResourceGroup.Trim();
                    st.NewGroup = plan.NewGroup;
                    st.Region = plan.Region;
                }
                customerStorage = st;
            }
            // The days were changed after the storage was set up: only the rules are set again.
            if (st.StorageReady && st.RetentionDays != plan.RetentionDays)
            {
                Progress("Setting the lifecycle rules...");
                st.HistoryRule = arm.SetCleanup(st.Account, plan.RetentionDays);
                st.RetentionDays = plan.RetentionDays;
            }
            // A storage set up before 2.9.2 (or in an earlier run of this guide) gets trackvice-history, nothing else changed.
            else if (st.StorageReady && !st.HistoryRule && st.Account != null && !string.IsNullOrEmpty(st.Account.Id))
            {
                Progress("Checking the lifecycle rule " + Retention.HistoryRule + "...");
                st.HistoryRule = Retention.EnsureHistory(arm, st.Account.Id);
                if (!st.HistoryRule && !st.Warnings.Contains(Retention.FullText)) st.Warnings.Add(Retention.FullText);
            }
            if (!st.StorageReady)
            {
                try { st.SetUpStorage(arm, Progress); }
                catch (SetupException ex)
                {
                    SetupException taken = TakenAtCreate(arm, plan, st, ex);
                    if (taken != null) throw taken;
                    throw;
                }
            }
            // The account is there from now on: its name is kept at once, so a run that fails further on and is opened
            // again finds this account by its name, whatever naming style made it, and does not make a second one.
            State.StorageAccount = st.Account.Name;
            if (plan.Names != null) plan.Names.Keep(State.Names);
            // A new account that an Azure Policy made without account key access.
            if (st.Account.SharedKeyOff) st.Account = KeyAccessOn(arm, plan.Subscription, st.Account, st.NewAccount);
            AzureAccount acct = st.Account;
            List<string> users = KeptOn(acct.Name);
            if (users.Count == 0 && st.Links == null)
            {
                // An account that holds TrackVice's policies already is in use, here or on another PC: new policies would
                // stop its links everywhere. Its links are signed again from them, and nothing is written, unless the owner
                // confirmed new links (ReplaceLinks).
                ExistingLinks found = null;
                if (!ReplaceLinks && !st.NewAccount)
                {
                    Progress("Looking for links made before...");
                    // Policies that cannot be read are not replaced either: signing the links reads them again and falls back to
                    // links without a policy when it cannot.
                    try { found = ExistingLinks.Find(arm.Web, AgentAccess.Account(acct, arm.Key(acct)), st.AgentContainer, Now()); }
                    catch (SetupException ex) { if (ex.Message.Contains("TrackVice policies")) throw; found = null; }
                }
                if (found != null) st.UseExisting(found);
                else
                {
                    Progress("Signing the links...");
                    st.MakeLinks(arm, Now());
                }
            }
            Progress("Reading the account key...");
            string key = arm.Key(acct);
            DateTime now = Now();
            // A link for this setup only, signed with the key: new access policies take up to 30 seconds to work.
            WebContainer box = new WebContainer(web, SasLinks.Container(acct.BlobEndpoint, acct.Name, Arm.AgentFiles, "rcw", now.AddMinutes(-15), now.AddHours(2), key));
            key = null;
            bool keyCreated, publishedNow = false;
            string published = "";
            PlaceLook place = null;
            try
            {
                using (RSACryptoServiceProvider k = UpdateKeys.LoadOrCreate(keys, out keyCreated))
                {
                    Progress("Reading " + UpdateManifest.Name + "...");
                    // An account that was there (made by an older TrackVice) may hold an older version, or this one without
                    // its exe: the running one is published over it, so new devices never install an old agent. A newer
                    // one is kept. Signed with another key: asked first (AgentPlace.AskReplace), then ReplaceOtherKey.
                    place = AgentPlace.Ensure(box, exe, version, k, now, ReplaceOtherKey, acct.Name);
                    if (place.Found == PlaceFound.OtherKey && !place.Published) { OtherKeyPlace = place; throw AgentPlace.OtherKeyError(place); }
                    publishedNow = place.Published;
                    published = place.DevicesGet;
                    if (box.Find(AgentSettings.Name, AgentSettings.MaxJson) == null)
                    {
                        AgentSettings set = AgentSettings.Make(MdmPackOn, now);
                        set.Sign(k);
                        box.Put(AgentSettings.Name, set.ToJson(), null);
                    }
                    // The agents write history records only once this says the rule that deletes them is there.
                    if (st.HistoryRule)
                    {
                        Progress("Writing " + HistorySettings.Name + "...");
                        HistoryFlag.Publish(box, acct.Name, true, Retention.HistoryDays, k, now);
                    }
                }
            }
            catch (StoreException ex) { throw new SetupException(ex.Message); }
            State.StorageAccount = acct.Name;
            State.Forget(SetupWizard.Storage);
            bool there = plan.Existing != null;
            State.Note(SetupWizard.Storage, "Storage account " + acct.Name, (there ? "Was there. " : "") + "In the customer's subscription " + plan.Subscription.Name + ". Sessions and logs are deleted after " + Retention.Days(st.RetentionDays) + ", history records after 13 months." + (HostedOffered ? " Nothing of this customer goes to Hosted storage." : ""), PortalLink(acct.Id), there);
            foreach (string w in st.Warnings) State.Note(SetupWizard.Storage, "History records off", w, "", false);
            if (keyCreated) State.Note(SetupWizard.Storage, "Update signature", "Made on this PC. It signs the TrackVice versions the devices accept.", "", false);
            if (publishedNow && place.Found != PlaceFound.Nothing) State.Note(SetupWizard.Storage, "TrackVice " + published + " is there for the devices", place.Line + " Update the agents lists it.", "", false);
            else if (publishedNow) State.Note(SetupWizard.Storage, "TrackVice " + published + " is there for the devices", "In " + acct.Name + ": the devices download it from the customer's storage. Update the agents lists it.", "", false);
            else if (place != null && place.Found == PlaceFound.Newer) State.Note(SetupWizard.Storage, "TrackVice " + published + " is there for the devices", place.Line, "", true);
            else if (published.Length > 0) State.Note(SetupWizard.Storage, "TrackVice " + published + " is there for the devices", "It was there already.", "", true);
            if (users.Count > 0)
                State.Note(SetupWizard.Storage, "Customer code", "Kept: " + string.Join(", ", users.ToArray()) + (users.Count == 1 ? " uses" : " use") + " this storage account already, so no new links were made and the devices keep sending.", "", true);
            else if (st.Links != null && st.LinksReused)
                State.Note(SetupWizard.Storage, "Links for the customer code", RotationWords.InUse(st.LinksMadeUtc) + " They work until " + st.Links.ExpiresUtc.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + ".", "", true);
            else if (st.Links != null)
                State.Note(SetupWizard.Storage, "Links for the customer code", st.Links.Revocable
                    ? "Signed with access policies, so they can be stopped. They work until " + st.Links.ExpiresUtc.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + "."
                    : "Signed without an access policy, so they cannot be stopped before they expire on " + st.Links.ExpiresUtc.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + ".", "", false);
            if (plan.Names != null) plan.Names.Keep(State.Names);
            customerStorageOk = true;
            State.StorageDone = true;
        }

        // made: the account was made by this run (an Azure Policy turned key access off), else it was there.
        public static string KeyAccessOff(string account, bool made)
        {
            return "The storage account " + account + " does not allow storage account key access, and the links in the customer code are signed with the key, so its devices could not send. " + (made ? "The account and its containers were made and stay; no links were made. " : "Nothing was changed. ") + "If an Azure Policy turns it off, ask the Owner of the subscription for an exception. In the Azure portal, open " + account + ", then Settings > Configuration, set Allow storage account key access to Enabled and save. Then press Retry. Or choose Change and pick or name another storage account.";
        }

        // The account as Azure has it now, when its account key access is on; otherwise stops with what to do.
        static AzureAccount KeyAccessOn(Arm arm, AzureSubscription sub, AzureAccount a, bool made)
        {
            AzureAccount now = null;
            if (sub != null)
            {
                try
                {
                    foreach (AzureAccount x in arm.StorageAccounts(sub.Id))
                        if (string.Equals(x.Name, a.Name, StringComparison.OrdinalIgnoreCase)) now = x;
                }
                catch (SetupException) { now = null; }
            }
            if (now == null || now.SharedKeyOff) throw new SetupException(KeyAccessOff(a.Name, made));
            return now;
        }

        // The account name was free when it was checked and taken when the account was made (storage account names are
        // unique in all of Azure). The resource group made already stays and is used, so it is not made again; the Names
        // card shows the name as taken, with free ones from Naming.Alternatives. Null when the name is not the problem.
        SetupException TakenAtCreate(Arm arm, StoragePlan plan, NewCustomerRun st, SetupException ex)
        {
            if (st.Account != null || !st.NewAccount || plan.Existing != null || plan.Subscription == null) return null;
            string name = st.AccountName;
            string why;
            try { why = arm.NameProblem(plan.Subscription.Id, name); }
            catch (SetupException) { return null; }
            if (why == null || Arm.NameRule(name) != null) return null;
            if (!st.NewGroup)
            {
                // Made by this try, or there before: from now on it is one that is there.
                plan.NewGroup = false;
                bool known = false;
                foreach (string g in plan.Groups) if (string.Equals(g, st.ResourceGroup, StringComparison.OrdinalIgnoreCase)) known = true;
                if (!known) plan.Groups.Add(st.ResourceGroup);
            }
            customerStorage = null;
            List<string> free = new List<string>();
            if (plan.Names != null)
            {
                NameRow r = plan.Names.Row(NameKind.StorageAccount);
                foreach (string a in NamePlan.AlternativesFor(NameKind.StorageAccount, name, plan.Names.Context, plan.Names.Pattern, r != null ? r.Suggested : name, 5))
                {
                    if (free.Count >= 2) break;
                    try { if (arm.NameProblem(plan.Subscription.Id, a) == null) free.Add(a); }
                    catch (SetupException) { }
                }
                plan.Names.Take(NameKind.StorageAccount, name, NameCheck.Of(NameState.Taken, why), free);
                plan.MarkGroup();
            }
            string msg = "The storage account name " + name + " was taken just before TrackVice could make it." + (free.Count > 0 ? " Use " + free[0] + " on the Names card, then set up the storage again." : " Type another name on the Names card, then set up the storage again.")
                + (st.ResourceGroup.Length > 0 ? " The resource group " + st.ResourceGroup + " stays and is used." : "");
            return new SetupException(msg);
        }

        static bool SameCustomerPlan(NewCustomerRun r, StoragePlan p)
        {
            if (r.Subscription == null || p.Subscription == null || r.Subscription.Id != p.Subscription.Id) return false;
            if (p.Existing != null) return r.Account != null && string.Equals(r.Account.Name, p.Existing.Name, StringComparison.OrdinalIgnoreCase);
            return r.NewAccount && string.Equals(r.AccountName, (p.AccountName ?? "").Trim(), StringComparison.OrdinalIgnoreCase) && string.Equals(r.ResourceGroup, (p.ResourceGroup ?? "").Trim(), StringComparison.OrdinalIgnoreCase);
        }

        // The customers on this PC whose devices upload to the storage account with this name, with their customer code kept.
        List<string> KeptOn(string account)
        {
            List<string> l = new List<string>();
            foreach (Customer c in book.All) if (KeptCodeOn(c, account) != null) l.Add(c.Name);
            return l;
        }

        // The customer code kept for a customer whose devices upload to the storage account with this name, or null.
        CustomerCode KeptCodeOn(Customer have, string account)
        {
            string a = (account ?? "").ToLowerInvariant();
            if (have == null || a.Length == 0) return null;
            string text = CustomerCodes.Load(secrets, have.Name);
            if (text == null) return null;
            try
            {
                CustomerCode c = CustomerCode.Parse(CustomerCodes.Checked(text));
                if (StorageFinder.AccountOf(c.Upload) != a || StorageFinder.AccountOf(have.AgentLocation) != a) return null;
                return c;
            }
            catch (Exception) { return null; }
        }

        static bool SamePlan(OwnStorageRun r, StoragePlan p)
        {
            if (r.Subscription == null || p.Subscription == null || r.Subscription.Id != p.Subscription.Id) return false;
            if (p.Existing != null) return r.Account != null && string.Equals(r.Account.Name, p.Existing.Name, StringComparison.OrdinalIgnoreCase);
            return r.NewAccount && string.Equals(r.AccountName, p.AccountName.Trim(), StringComparison.OrdinalIgnoreCase) && string.Equals(r.ResourceGroup, p.ResourceGroup.Trim(), StringComparison.OrdinalIgnoreCase);
        }

        // Checks the share from this PC and puts TrackVice there for the devices. Running it again writes the same files.
        public ShareCheck RunShare(string path, byte[] exe, string version)
        {
            NewCustomerRun r = new NewCustomerRun();
            r.UseShare = true;
            ShareCheck c = r.CheckShare(path);
            if (!c.Ok) throw new SetupException(c.Message);
            string keyProblem = PublicKey().Length > 0 ? ShareStorage.KeyProblem(r.Share, PublicKey()) : null;
            if (keyProblem != null) throw new SetupException(keyProblem);
            Progress("Copying TrackVice to " + ShareStorage.AgentDir(r.Share) + "...");
            r.UploadToShare(exe, version, keys, Now());
            State.Share = r.Share;
            State.ShareSha256 = r.ExeSha256;
            Script = "";
            ScriptProblem = "";
            State.Forget(SetupWizard.Storage);
            State.Note(SetupWizard.Storage, "File share " + r.Share, "This PC can write to it." + (c.Warning.Length > 0 ? " " + c.Warning : ""), "", false);
            State.Note(SetupWizard.Storage, "TrackVice " + r.PublishedVersion + " in the folder agent", "The devices copy it from the share.", "", false);
            State.StorageDone = true;
            return c;
        }

        // ---------- customer ----------

        // What is wrong with the name, or null.
        public string NameProblem(string name)
        {
            string n = (name ?? "").Trim();
            if (book.Find(n) == null)
            {
                string p = book.NameProblem(n, null);
                if (p != null) return p;
            }
            if (!CustomerRules.NameOk(n)) return "The name has a character that cannot be shown. Type it again.";
            if (State.Destination == SetupDestinations.Azure && !SetupWizard.InCustomerAzure(State)) return AddCustomerRun.ContainerClash(book, n, null);
            return null;
        }

        // New: nothing is there. Reuse: the customer is there with what this destination gives it, so nothing is made.
        // Update: the customer is there with something else, and going on replaces it.
        public CustomerSituation Situation(string name)
        {
            Customer have = book.Find((name ?? "").Trim());
            if (have == null) return CustomerSituation.New;
            if (!HasAgent) return CustomerSituation.Reuse;
            if (State.Destination == SetupDestinations.Share)
                return string.Equals(ShareStorage.Normalize(have.AgentLocation), State.Share, StringComparison.OrdinalIgnoreCase) || Customer.Blank(have.AgentLocation) ? CustomerSituation.Reuse : CustomerSituation.Update;
            CustomerCode kept = SetupWizard.InCustomerAzure(State) ? KeptCodeOn(have, State.StorageAccount) : KeptCode(have);
            if (kept != null || Customer.Blank(have.AgentLocation)) return CustomerSituation.Reuse;
            // A run that stopped after the customer was saved and before its code was kept: the customer reads the same
            // storage account in the customer's Azure, so going on gives it its code and replaces nothing else.
            if (SetupWizard.InCustomerAzure(State) && State.StorageAccount.Length > 0 && StorageFinder.AccountOf(have.AgentLocation) == State.StorageAccount.ToLowerInvariant())
                return CustomerSituation.Reuse;
            return CustomerSituation.Update;
        }

        // The customer code kept for a customer whose data is in Hosted storage, or null.
        CustomerCode KeptCode(Customer have)
        {
            OwnStorage own = Own;
            if (have == null || own == null) return null;
            string text = CustomerCodes.Load(secrets, have.Name);
            if (text == null) return null;
            try
            {
                CustomerCode c = CustomerCode.Parse(CustomerCodes.Checked(text));
                if (CustomerAccess.ContainerOf(own, c.Upload) == null) return null;
                if (StorageFinder.AccountOf(have.AgentLocation) != own.Account.ToLowerInvariant()) return null;
                return c;
            }
            catch (Exception) { return null; }
        }

        // The customer code of the state's customer, or null when it has none on this PC.
        public string Code
        {
            get { return State.Customer.Length == 0 ? null : CustomerCodes.Load(secrets, State.Customer); }
        }

        // Refuses a customer that is kept with another tenant than the one of the Intune sign-in. May look up a domain.
        // Whether the Customer step takes the tenant from the Intune sign-in. A share writes nothing to Intune, so a
        // sign-in made earlier for something else is not taken as the customer's tenant and asks no question there.
        public bool UsesSignedTenant
        {
            get { return State.Destination != SetupDestinations.Share; }
        }

        public void CheckTenant(string name)
        {
            if (!UsesSignedTenant) return;
            string clash = SetupWizard.TenantClash(book.Find((name ?? "").Trim()), SignedTenantId, delegate (string domain) { return SetupWizard.TenantIdOf(web, domain); });
            if (clash != null) throw new SetupException(clash, 0, SetupWizard.WrongTenant);
        }

        // Before the Sign in step is left, and before anything is made in Azure, for a customer that is in the list with a
        // tenant (Add the agent): the sign-in must be to that tenant. A guest account signs in to its own tenant unless
        // told otherwise, and the storage would be made there. tid is the tenant ID of the sign-in; one that cannot be
        // read is refused too.
        public void CheckSignIn(string tid)
        {
            if (!UsesSignedTenant || SetupWizard.KnownTenant(State, book).Length == 0) return;
            string t = (tid ?? "").Trim();
            string clash = SetupWizard.TenantClash(book.Find(State.Customer), t.Length > 0 ? t : "unknown", delegate (string domain) { return SetupWizard.TenantIdOf(web, domain); });
            // The customer is chosen already: there is no other name to give here.
            if (clash != null) throw new SetupException(clash.Replace(", or give another name.", ".") + " Nothing was made.", 0, SetupWizard.WrongTenant);
        }

        // The person signed in again, to another tenant: storage made before in the tenant of the earlier sign-in is not
        // this customer's. It stays where it is, and the Storage step starts again. Not once the customer is saved.
        // The storage account SignedInElsewhere left in the earlier tenant, or empty. It is not deleted, and nothing on this
        // PC names it any more, so the person is told once.
        public string LeftBehind = "";

        public static string LeftBehindText(string account)
        {
            return "The storage account " + account + " was made in the tenant you were signed in to before. It stays there and is not used here: delete it in the Azure portal if nobody needs it. This setup makes the storage again in the tenant you are signed in to now.";
        }

        public bool SignedInElsewhere(string tid)
        {
            if (!SetupWizard.InCustomerAzure(State) || State.CustomerDone || !GraphClient.IsGuid(tid)) return false;
            if (State.StorageTenant.Length == 0 || string.Equals(State.StorageTenant, tid.Trim(), StringComparison.OrdinalIgnoreCase)) return false;
            LeftBehind = State.StorageDone ? State.StorageAccount : "";
            State.StorageDone = false;
            State.StorageAccount = State.StorageTenant = "";
            State.Forget(SetupWizard.Storage);
            customerStorage = null;
            customerStorageOk = false;
            return true;
        }

        // True when the customer has no tenant yet and the sign-in's tenant was not confirmed: nothing may be written for
        // it in that tenant before the person has seen its name and ID.
        public bool NeedsTenantConfirm(string name)
        {
            if (!UsesSignedTenant) return false;
            if (!GraphClient.IsGuid(SignedTenantId)) return false;
            Customer have = book.Find((name ?? "").Trim());
            if (have != null && !Customer.Blank(have.Tenant)) return false;
            return !string.Equals(State.ConfirmedTenant, SignedTenantId, StringComparison.OrdinalIgnoreCase);
        }

        public void ConfirmTenant(string tid)
        {
            if (!GraphClient.IsGuid(tid)) throw new SetupException("Not a tenant ID.");
            State.ConfirmedTenant = tid.Trim();
        }

        // Adds the customer. update says the person agreed to replace what a customer of this name has.
        // arm is needed only when Hosted storage keeps no account key.
        public void RunCustomer(string name, string tenant, Arm arm, bool update)
        {
            string n = (name ?? "").Trim();
            string problem = NameProblem(n);
            if (problem != null) throw new SetupException(problem);
            CheckTenant(n);
            if (NeedsTenantConfirm(n))
                throw new SetupException("Confirm the tenant you signed in to (" + SignedTenantId + "). " + n + " has no tenant yet, and its script will go there.", 0, SetupWizard.ConfirmTenant);
            CustomerSituation sit = Situation(n);
            if (sit == CustomerSituation.Update && !update)
                throw new SetupException(n + " already exists with other storage. Choose Update " + n + " to replace it, or give another name.");
            Customer have = book.Find(n);
            if (have != null) n = have.Name;
            string t = (tenant ?? "").Trim();
            if (t.Length > 0 && !CustomerRules.TenantOk(t)) throw new SetupException("The tenant is not a tenant ID or a domain.");
            State.Forget(SetupWizard.Customer);
            if (!HasAgent || State.Destination == SetupDestinations.Share)
            {
                Customer d = have != null ? have.Copy() : new Customer();
                d.Name = n;
                if (t.Length > 0) d.Tenant = t;
                if (State.Destination == SetupDestinations.Share)
                {
                    if (State.Share.Length == 0) throw new SetupException("Choose the file share first.");
                    d.AgentLocation = State.Share;
                    // Checked before anything is saved: the share and the TrackVice.exe this wizard put there.
                    ScriptProblem = "";
                    Script = ShareScript();
                }
                if (have != null) book.Update(have.Name, d); else book.Add(d);
                SaveBook();
                State.Note(SetupWizard.Customer, "Customer " + n, (have != null ? "Was in your list. " : "Added to your list. ") + (State.Destination == SetupDestinations.Share ? "Its devices upload to " + State.Share + "." : State.Destination == SetupDestinations.Intune ? "TrackVice reads its devices from Intune." : ""), "", have != null);
            }
            else if (SetupWizard.InCustomerAzure(State))
            {
                CustomerInOwnAzure(n, t, have, sit);
            }
            else
            {
                OwnStorage own = Own;
                if (own == null) throw new SetupException("Hosted storage is not set up. Go back to Storage and set it up.");
                string key = PublicKey();
                CustomerCode kept = sit == CustomerSituation.Reuse ? KeptCode(have) : null;
                if (kept != null)
                {
                    // The customer and its code are there: no new links, so devices that have the code keep uploading.
                    Script = CustomerScript.For(kept.ToString());
                    if (t.Length > 0 && Customer.Blank(have.Tenant))
                    {
                        Customer d = have.Copy();
                        d.Tenant = t;
                        book.Update(have.Name, d);
                        SaveBook();
                    }
                    State.Note(SetupWizard.Customer, "Customer " + n, "Was in your list, with its customer code. Nothing was changed.", "", true);
                }
                else
                {
                    Progress("Checking the update signature...");
                    string keyProblem = OwnPublish.KeyProblem(web, own, key);
                    if (keyProblem != null) throw new SetupException(keyProblem);
                    OwnStorage withKey = own;
                    if (!own.KeyKept)
                    {
                        if (arm == null) throw new SetupException("Sign in again to Azure. The account key of Hosted storage is not kept on this PC.");
                        withKey = StorageFinder.WithKey(arm, own, Now());
                    }
                    AddCustomerRun r = new AddCustomerRun();
                    r.Customer = n;
                    r.Tenant = t;
                    Progress("Making a private space for " + n + "...");
                    // A private space that holds links already (set up on another PC) keeps them: nothing stops.
                    r.MakeStorage(web, withKey, Now(), true);
                    r.MakeCode(own, key);
                    r.SaveTo(book);
                    SaveBook();
                    CustomerCodes.Save(secrets, n, r.Code.ToString());
                    Script = r.Script;
                    State.Note(SetupWizard.Customer, "Customer " + n, (have != null ? "Updated in your list. " : "Added to your list. ") + "Its devices send their progress to a private space in Hosted storage.", "", false);
                    State.Note(SetupWizard.Customer, "Customer code", (r.LinksReused ? RotationWords.UseTitle.Replace("storage account", "private space") + ": its links are used and nothing in Azure is changed. " : "") + "Kept on this PC, encrypted. It works until " + r.LinksExpireUtc.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + "; Check my setup says when to renew it.", "", false);
                    // New links: a script that is in Intune, and a code file in the package, must get them.
                    State.DevicesDone = State.IntuneDone = State.TsDone = false;
                }
            }
            if (!string.Equals(State.Customer, n, StringComparison.OrdinalIgnoreCase))
            {
                State.DevicesDone = State.IntuneDone = State.TsDone = State.ShareIntuneOk = false;
                State.FirstDeviceSeen = false;
                State.FirstDevice = "";
                State.Forget(SetupWizard.Devices);
                State.Forget(NotesTs);
                State.Forget(NotesLater);
            }
            State.Customer = n;
            if (t.Length > 0) State.Tenant = t;
            State.CustomerDone = true;
            SetupWays.Sync(State);
            SaveNames(null, false);
        }

        // The names chosen on the Names cards go on the customer record (Customer.Names), so that a later run, Publish
        // agent update, Check my setup and Remove everything use and find them. Only names this setup chose: a run without
        // Names cards changes nothing. scriptTitle is the title of the platform script in Intune; groupMade says the group
        // of State.GroupName was made or found by its name.
        void SaveNames(string scriptTitle, bool groupMade)
        {
            if (State.Names.Count == 0 || State.Customer.Length == 0) return;
            Customer have = book.Find(State.Customer);
            if (have == null) return;
            CustomerNames n = have.Names == null ? new CustomerNames() : have.Names.Copy();
            if (SetupWizard.InCustomerAzure(State))
            {
                string rg = NamePlan.Kept(State.Names, NameKind.ResourceGroup), st = NamePlan.Kept(State.Names, NameKind.StorageAccount);
                if (rg != null) n.Set(NameKind.ResourceGroup, rg);
                if (st != null) n.Set(NameKind.StorageAccount, State.StorageAccount.Length > 0 ? State.StorageAccount : st);
            }
            bool scriptNamed = NamePlan.Kept(State.Names, NameKind.IntuneScript) != null || (DeviceNames != null && DeviceNames.Has(NameKind.IntuneScript));
            if (!string.IsNullOrEmpty(scriptTitle) && scriptNamed) n.Set(NameKind.IntuneScript, scriptTitle);
            if (groupMade && State.GroupName.Length > 0 && NamePlan.Kept(State.Names, NameKind.EntraGroup) != null)
            {
                n.Set(NameKind.EntraGroup, State.GroupName);
                n.GroupId = GraphClient.IsGuid(State.GroupId) ? State.GroupId : "";
            }
            CustomerNames c = CustomerNames.Checked(n);
            if (CustomerNames.Same(c, have.Names)) return;
            Customer d = have.Copy();
            d.Names = c;
            book.Update(have.Name, d);
            SaveBook();
        }

        // The names on the record of the customer of this setup fill in what the state does not have, so the Names cards
        // and the steps start from them: a run for a customer that exists makes nothing twice.
        public void FillNamesFromCustomer()
        {
            Customer have = State.Customer.Length > 0 ? book.Find(State.Customer) : null;
            if (have == null || have.Names == null) return;
            foreach (NameKind k in new NameKind[] { NameKind.ResourceGroup, NameKind.StorageAccount, NameKind.IntuneScript, NameKind.EntraGroup })
            {
                string v = have.Names.Get(k);
                if (v.Length == 0 || NamePlan.Kept(State.Names, k) != null) continue;
                SetupName s = new SetupName();
                s.Kind = k.ToString();
                s.Name = v;
                State.Names.Add(s);
            }
        }

        // The customer step of the customer's own storage: the customer code holds the links of its storage account, for
        // the uploads (trackvice) and for TrackVice versions, Collect diagnostics requests and agent/settings.json
        // (trackvice-agent). The publish link is kept for Publish agent update. A customer whose code is kept is used as it is.
        // A customer that is there keeps its days until they are changed on the Storage step.
        public void TakeKeptDays()
        {
            if (State.KeepDays != 0 || State.LiveKeepDays != 0) return;
            Customer have = book.Find(State.Customer);
            if (have == null) return;
            State.KeepDays = Retention.CleanSession(have.KeepDays);
            State.LiveKeepDays = Retention.CleanLive(have.LiveKeepDays);
        }

        // The days chosen on the Storage step, kept with the customer. The defaults are kept as 0, as for customers of 2.9.1.
        void KeepChosen(Customer c)
        {
            c.KeepDays = State.SessionDays == Retention.DefaultSessionDays ? 0 : State.SessionDays;
            c.LiveKeepDays = State.LiveDays == Retention.DefaultLiveDays ? 0 : State.LiveDays;
        }

        void CustomerInOwnAzure(string n, string t, Customer have, CustomerSituation sit)
        {
            string account = State.StorageAccount;
            if (account.Length == 0 || !State.StorageDone) throw new SetupException("The storage is not set up. Go back to Storage and set it up.");
            CustomerCode kept = sit == CustomerSituation.Reuse ? KeptCodeOn(have, account) : null;
            if (kept != null)
            {
                Script = CustomerScript.For(kept.ToString());
                bool days = Retention.SessionDays(have) != State.SessionDays || Retention.LiveDays(have) != State.LiveDays;
                if ((t.Length > 0 && Customer.Blank(have.Tenant)) || days)
                {
                    Customer d = have.Copy();
                    if (t.Length > 0 && Customer.Blank(have.Tenant)) d.Tenant = t;
                    KeepChosen(d);
                    book.Update(have.Name, d);
                    SaveBook();
                }
                State.Note(SetupWizard.Customer, "Customer " + n, "Was in your list, with its customer code for " + account + ". Nothing was changed.", "", true);
                return;
            }
            AgentLinks links = HoldsCustomerStorage ? customerStorage.Links : null;
            if (links == null)
            {
                List<string> users = KeptOn(account);
                throw new SetupException(users.Count > 0
                    ? "The storage account " + account + " is used by " + string.Join(", ", users.ToArray()) + " already. Give that name to keep its customer code, or go back to Storage and choose Change for another storage account."
                    : "The links of the storage account " + account + " are not held any more. Go back to Storage and choose Set up storage: it finds the account.");
            }
            string key = PublicKey();
            if (key.Length == 0) throw new SetupException("This PC has no update signature. Go back to Storage and choose Set up storage.");
            CustomerCode c = new CustomerCode();
            c.Name = n;
            c.Upload = links.Upload;
            c.Agent = links.UpdateRead;
            c.Key = key;
            string p = c.Problem();
            if (p != null) throw new SetupException(p);
            string code = c.ToString();
            Script = CustomerScript.For(code);
            Customer x = have != null ? have.Copy() : new Customer();
            x.Name = n;
            if (t.Length > 0) x.Tenant = t;
            x.AgentLocation = links.Viewer;
            KeepChosen(x);
            if (have != null) book.Update(have.Name, x); else book.Add(x);
            SaveBook();
            CustomerCodes.Save(secrets, n, code);
            secrets.Save(UpdateLocations.PublishSecret(n), links.Publish);
            SetupCheck.LinkEnds.Save(secrets, n, links.ExpiresUtc);
            State.Note(SetupWizard.Customer, "Customer " + n, (have != null ? "Updated in your list. " : "Added to your list. ") + "Its devices send their progress to its own storage account " + account + ", in the customer's Azure.", "", false);
            State.Note(SetupWizard.Customer, "Customer code", "Kept on this PC, encrypted. It works until " + links.ExpiresUtc.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + "; Check my setup says when to renew it.", "", false);
            State.Note(SetupWizard.Customer, "Agent updates", "Update the agents lists " + account + "/" + Arm.AgentFiles + " for " + n + ". The agents get new versions and Collect diagnostics requests from there.", "", false);
            State.DevicesDone = State.IntuneDone = State.TsDone = false;
        }

        // The SHA-256 the script pins: that of the TrackVice.exe that runs, which RunShare put on the share.
        string PinnedSha256()
        {
            string want = "";
            if (RunningExe != null)
            {
                byte[] b = null;
                try { b = RunningExe(); }
                catch (Exception) { b = null; }
                if (b != null && b.Length > 0) want = AgentUpdate.Sha256Hex(b).ToUpperInvariant();
            }
            if (want.Length == 0) want = (State.ShareSha256 ?? "").ToUpperInvariant();
            if (want.Length == 0) throw new SetupException("TrackVice could not read its own TrackVice.exe. Go back to File share and choose Use this share.");
            if (State.ShareSha256.Length > 0 && !string.Equals(State.ShareSha256, want, StringComparison.OrdinalIgnoreCase))
                throw new SetupException("This TrackVice is another version than the one on the share. Go back to File share and choose Use this share, to put this one there.");
            return want;
        }

        // Checks the share again, for real, and that its TrackVice.exe is the one this wizard put there, right before the
        // script that pins it is made. Throws with what to do otherwise.
        public string VerifyShare()
        {
            string want = PinnedSha256();
            NewCustomerRun r = new NewCustomerRun();
            r.UseShare = true;
            ShareCheck c = r.CheckShare(State.Share);
            if (!c.Ok) throw new SetupException(c.Message);
            string file = Path.Combine(Path.Combine(r.Share, ShareStorage.AgentFolder), ShareStorage.ExeName);
            string have;
            try { have = AgentUpdate.Sha256OfFile(file).ToUpperInvariant(); }
            catch (Exception) { throw new SetupException("TrackVice.exe is not in " + ShareStorage.AgentDir(r.Share) + ". Go back to File share and choose Use this share."); }
            if (!string.Equals(have, want, StringComparison.OrdinalIgnoreCase))
                throw new SetupException("TrackVice.exe on the share is not the one this PC put there. Its SHA-256 is " + have.Substring(0, 12) + "..., this TrackVice's is " + want.Substring(0, 12) + "... Someone who can write to " + ShareStorage.AgentDir(r.Share) + " may have changed it. Check who can write there, then choose Use this share again.", 0, SetupWizard.ShareChanged);
            return want;
        }

        string ShareScript()
        {
            string pinned = VerifyShare();
            NewCustomerRun r = new NewCustomerRun();
            r.UseShare = true;
            r.CheckShare(State.Share);
            r.UpdateKey = PublicKey();
            r.ExeSha256 = pinned;
            return r.Script();
        }

        // Writes the script, which holds the customer code, to a file the person chose. Nothing is saved otherwise.
        public string SaveScriptTo(string path)
        {
            if (LoadScript().Length == 0) throw new SetupException(ScriptProblem.Length > 0 ? ScriptProblem : "There is no script for this customer yet.");
            AgentScript.Save(path, Script);
            State.ScriptPath = path;
            return path;
        }

        // The script for the state's customer, made again from what is kept, for a wizard that was opened again.
        public string LoadScript()
        {
            if (Script.Length > 0) return Script;
            if (ScriptProblem.Length > 0) return "";
            try
            {
                if (State.Destination == SetupDestinations.Share && State.Share.Length > 0) Script = ShareScript();
                else if (Code != null) Script = CustomerScript.For(CustomerCodes.Checked(Code));
            }
            catch (Exception ex) { Script = ""; ScriptProblem = ex.Message; }
            return Script;
        }

        // ---------- devices ----------

        // The step for a task sequence, to copy. Null when the customer has no code or share yet.
        public string TaskSequenceCommand()
        {
            if (State.Destination == SetupDestinations.Share) return State.Share.Length > 0 ? ShareStorage.TaskSequenceCommand(State.Share, "") : null;
            string code = Code;
            return code == null || !TsAgentPackage.SafeCode(code) ? null : TsAgentPackage.CommandLine(code);
        }

        public const string ScriptsLink = "https://intune.microsoft.com/#view/Microsoft_Intune_DeviceSettings/DevicesMenu/~/powershell";
        public const string RemediationsLink = "https://intune.microsoft.com/#view/Microsoft_Intune_DeviceSettings/DevicesMenu/~/remediations";

        public static string GroupLink(string id)
        {
            return GraphClient.IsGuid(id) ? "https://intune.microsoft.com/#view/Microsoft_AAD_IAM/GroupDetailsMenuBlade/~/Overview/groupId/" + id.Trim() : "";
        }

        // Puts the script where the devices get it. For Intune: finds or makes the group, adds or updates the platform
        // script and assigns it. replace is asked only for a script this wizard did not add; otherTenant is asked when
        // the sign-in is to the tenant of another customer. A task sequence and "myself" change nothing.
        public void RunDevices(string target, TenantGroup chosen, IntuneSetup api, Func<bool> replace, Func<Customer, bool> otherTenant)
        {
            RunDevices(target, chosen, api, null, replace, otherTenant);
        }

        // token is the one api signs in with; a destination that does its own work needs it for its own requests.
        public void RunDevices(string target, TenantGroup chosen, IntuneSetup api, Func<string> token, Func<bool> replace, Func<Customer, bool> otherTenant)
        {
            if (!State.CustomerDone || State.Customer.Length == 0) throw new SetupException("Save the customer first.");
            FillNamesFromCustomer();
            string t = string.IsNullOrEmpty(target) ? SetupWizard.TargetAutopilot : target;
            if (t != SetupWizard.TargetTaskSequence) State.Forget(SetupWizard.Devices);
            if (State.Destination == SetupDestinations.Share)
            {
                // The devices copy TrackVice.exe from the share: it must still be the one this wizard put there.
                Script = "";
                ScriptProblem = "";
                VerifyShare();
            }
            if (t == SetupWizard.TargetTaskSequence)
            {
                if (TaskSequenceCommand() == null) throw new SetupException("The customer has no customer code on this PC. Go back to Customer.");
                State.Forget(NotesTs);
                State.Note(NotesTs, "Task sequence step", "You add it to the task sequence. The command is on this page.", "", false);
            }
            else if (t == SetupWizard.TargetNone)
            {
                State.Note(SetupWizard.Devices, "Script for the devices", "You add it to Intune or run it: copy it, or save it with Save the script.", "", false);
            }
            else if (Work != null)
            {
                if (api == null) throw new SetupException("Not signed in.");
                if (t == SetupWizard.TargetGroup && (chosen == null || string.IsNullOrEmpty(chosen.Id))) throw new SetupException("Search for the group and pick it.");
                KeepDeviceNames();
                GuardTenant(api, otherTenant);
                Progress("Adding to Intune...");
                if (token == null) throw new SetupException("Not signed in.");
                Work.Run(State, api, web, token, chosen, replace ?? delegate { return false; });
                SaveNames(null, t == SetupWizard.TargetAutopilot);
            }
            else
            {
                if (api == null) throw new SetupException("Not signed in.");
                if (LoadScript().Length == 0) throw new SetupException("The customer has no customer code on this PC. Go back to Customer.");
                if (t == SetupWizard.TargetGroup && (chosen == null || string.IsNullOrEmpty(chosen.Id))) throw new SetupException("Search for the group and pick it.");
                KeepDeviceNames();
                string tid = GuardTenant(api, otherTenant);
                AddCustomerRun r = new AddCustomerRun();
                r.Customer = State.Customer;
                r.Script = Script;
                // The names of the Names card, else those kept for this customer.
                NameRow sr = DeviceNames != null ? DeviceNames.Row(NameKind.IntuneScript) : null;
                // A reused script keeps the name it has, except the old TrackVice agent of before 2.8.1, which gets this
                // customer's name as before.
                r.ScriptTitleWanted = sr != null ? (sr.Reused && string.Equals(sr.Value, ScriptNames.Legacy, StringComparison.OrdinalIgnoreCase) ? "" : sr.Value) : NamePlan.Kept(State.Names, NameKind.IntuneScript) ?? "";
                r.NewGroupName = NamePlan.Kept(State.Names, NameKind.EntraGroup) ?? "";
                r.AddScript = true;
                r.Target = t == SetupWizard.TargetGroup ? ScriptTarget.ChosenGroup : ScriptTarget.NewGroup;
                r.Chosen = chosen;
                // The script this wizard added is only its own in the tenant it was added in.
                string mine = string.Equals(State.ScriptTenant, tid, StringComparison.OrdinalIgnoreCase) ? State.ScriptId : "";
                r.KnownScriptId = mine;
                r.Upload = UploadOfCode();
                r.MadeUtc = Now();
                Progress("Adding the platform script to Intune...");
                try
                {
                    r.ToIntune(api, delegate
                    {
                        // The script this wizard added for this customer gets the new content without a question.
                        if (mine.Length > 0 && string.Equals(r.ScriptId, mine, StringComparison.OrdinalIgnoreCase)) return true;
                        return replace != null && replace();
                    });
                }
                catch (Exception)
                {
                    // The script was added and a later part (such as its assignment) failed: it is this wizard's own, so
                    // Retry updates and assigns it without asking whether to replace a script it did not add.
                    if (!r.ScriptExisted && GraphClient.IsGuid(r.ScriptId)) { State.ScriptId = r.ScriptId; State.ScriptTenant = tid; }
                    throw;
                }
                State.ScriptId = r.ScriptId;
                State.ScriptTenant = tid;
                if (r.Group != null)
                {
                    State.GroupId = r.Group.Id ?? "";
                    State.GroupName = r.Group.Name ?? "";
                    State.Note(SetupWizard.Devices, "Device group " + r.Group.Name,
                        t == SetupWizard.TargetGroup ? "The group you picked." : r.GroupReused ? "Was there. Every Autopilot device is in it." : "Made. Every Autopilot device is in it.",
                        GroupLink(r.Group.Id), t == SetupWizard.TargetGroup || r.GroupReused);
                }
                State.Note(SetupWizard.Devices, "Platform script " + (r.ScriptTitle.Length > 0 ? r.ScriptTitle : ScriptNames.Name(State.Customer)),
                    (!r.ScriptExisted ? "Added to Intune" : r.ScriptReplaced ? "Was there, and got this customer's script" : r.ScriptRenamed ? "Was there, and got the name and description of this customer; its content was kept" : "Was there, and its content was kept") + (r.Group != null ? ", assigned to " + r.Group.Name + "." : "."),
                    ScriptsLink, r.ScriptExisted);
                SaveNames(r.ScriptTitle, r.Group != null && t == SetupWizard.TargetAutopilot);
                if (GraphClient.IsGuid(tid) && State.Tenant.Length == 0)
                {
                    State.Tenant = tid;
                    Customer have = book.Find(State.Customer);
                    if (have != null && Customer.Blank(have.Tenant))
                    {
                        Customer d = have.Copy();
                        d.Tenant = tid;
                        book.Update(have.Name, d);
                        SaveBook();
                    }
                }
            }
            if (t == SetupWizard.TargetTaskSequence)
            {
                // The command copied from the page: the task sequence sub-step, done by hand.
                if (!SetupWays.Known(State.Way) || State.Way == SetupWays.Later || State.Way == SetupWays.Intune) State.Way = SetupWays.TaskSequence;
                State.TsDone = true;
            }
            else
            {
                State.Target = t;
                if (!SetupWays.Known(State.Way) || State.Way == SetupWays.Later || State.Way == SetupWays.TaskSequence) State.Way = SetupWays.Intune;
                State.IntuneDone = true;
            }
            SetupWays.Sync(State);
        }

        // Before anything is written to Intune: the sign-in's tenant is the customer's, or was confirmed for a customer
        // that has none. Returns the tenant ID.
        string GuardTenant(IntuneSetup api, Func<Customer, bool> otherTenant)
        {
            string tid = api.Tenant() ?? "";
            if (GraphClient.IsGuid(tid)) SignedTenantId = tid;
            else throw new SetupException("TrackVice could not read which tenant you signed in to. Sign in again.", 0, SetupWizard.WrongTenant);
            CheckTenant(State.Customer);
            string tp = AddCustomerRun.TenantProblem(book, State.Customer, tid);
            if (tp != null) throw new SetupException(tp);
            if (NeedsTenantConfirm(State.Customer))
                throw new SetupException("Confirm the tenant you signed in to (" + tid + "). " + State.Customer + " has no tenant yet, and its script would go there.", 0, SetupWizard.ConfirmTenant);
            Customer other = AddCustomerRun.OtherInTenant(book, State.Customer, tid);
            if (other != null && (otherTenant == null || !otherTenant(other)))
                throw new SetupException("Nothing was changed in Intune. The sign-in is to the tenant of " + other.Name + ". Sign in again to the tenant of " + State.Customer + ".");
            return tid;
        }

        // The names of the Names card of the Devices step go into the state before anything is made, so that the work
        // and a run opened again use them. A name that breaks the rules or is taken stops it.
        void KeepDeviceNames()
        {
            if (DeviceNames == null) return;
            string p = DeviceNames.Problem();
            if (p != null) throw new SetupException(p);
            foreach (NameRow r in DeviceNames.Rows)
                if (r.Reused) State.Names.RemoveAll(delegate (SetupName n) { return n.Kind == r.Kind.ToString(); });
            NamePlan keep = new NamePlan(DeviceNames.Context, DeviceNames.Pattern);
            foreach (NameRow r in DeviceNames.Rows) if (!r.Reused) keep.Rows.Add(r);
            keep.Keep(State.Names);
        }

        // Starts again for another customer. Hosted storage and the customers that were made stay.
        // The upload link of the customer code kept for the customer of this run, for the description of its script.
        string UploadOfCode()
        {
            try
            {
                string c = CustomerCodes.Load(secrets, State.Customer);
                return c == null ? "" : CustomerCode.Parse(c).Upload ?? "";
            }
            catch (Exception) { return ""; }
        }

        public void StartOver()
        {
            ReplaceOtherKey = false;
            ReplaceLinks = false;
            SetupWizardState fresh = new SetupWizardState();
            State.Destination = fresh.Destination;
            State.Step = fresh.Step;
            State.Customer = State.Tenant = State.Share = State.Target = State.GroupId = State.GroupName = State.FirstDevice = State.ScriptId = State.ScriptPath = State.Started = State.Account = State.ShareSha256 = State.ConfirmedTenant = State.ScriptTenant = "";
            State.StorageDone = State.CustomerDone = State.DevicesDone = State.FirstDeviceSeen = false;
            State.Way = State.TsServer = State.TsSequence = State.TsSequenceId = State.TsPackageId = State.TsSource = "";
            State.IntuneDone = State.TsDone = State.ShareIntuneOk = State.AddOnly = false;
            State.Place = State.StorageAccount = State.StorageTenant = "";
            State.Names.Clear();
            State.Made.Clear();
            Script = ScriptProblem = "";
            // The tenant of the last customer's sign-in is not the next one's.
            SignedTenantId = "";
            DeviceNames = null;
            OtherKeyPlace = null;
            State.KeepDays = State.LiveKeepDays = 0;
            State.Waiting = "";
            storageRun = null;
            customerStorage = null;
            customerStorageOk = false;
        }
    }

    // ---------- demo ----------

    // Answers the requests of the wizard with made-up data, so it can be shown and tried without an account. The
    // account is an Intune Administrator of Northwind with Contributor on one subscription. Fail makes one kind of
    // request fail, to show what an error looks like.
    public sealed class DemoWizardWeb : IWeb
    {
        public const string TenantId = "6b1d3a5e-2f48-4c97-a0be-5d7e9f1c3a24";
        public const string Account = "admin@northwind.onmicrosoft.com";
        readonly IWeb inner = new DemoStatusWeb();
        public readonly List<WebCall> Calls = new List<WebCall>();
        // "storage": creating the storage account is refused. "roles": the account has no role in Azure or Intune.
        // "busy": Microsoft Graph answers 503.
        public string Fail = "";
        // Storage account names that are taken in all of Azure, and resource groups that are there, for the Names card.
        public readonly HashSet<string> TakenAccounts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public readonly List<string> Groups = new List<string>();

        public static string Token(string scp, params string[] wids)
        {
            StringBuilder w = new StringBuilder();
            foreach (string x in wids) w.Append(w.Length > 0 ? "," : "").Append("\"" + x + "\"");
            string json = "{\"upn\":\"" + Account + "\",\"tid\":\"" + TenantId + "\",\"scp\":\"" + scp + "\",\"wids\":[" + w + "]}";
            string p = Convert.ToBase64String(Encoding.UTF8.GetBytes(json)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
            return "eyJhbGciOiJub25lIn0." + p + ".demo";
        }

        public WebReply Send(WebCall c)
        {
            Calls.Add(c);
            string u = c.Url;
            bool roles = Fail == "roles";
            if (u.Contains("/oauth2/v2.0/token"))
            {
                bool graph = c.Text.IndexOf("graph.microsoft.com", StringComparison.OrdinalIgnoreCase) >= 0 || c.Text.IndexOf("device_code", StringComparison.OrdinalIgnoreCase) >= 0;
                string token = roles ? Token("DeviceManagementScripts.ReadWrite.All Group.ReadWrite.All") : Token(graph ? "DeviceManagementScripts.ReadWrite.All Group.ReadWrite.All DeviceManagementManagedDevices.Read.All user_impersonation" : "user_impersonation", SetupPreflight.IntuneAdmin);
                return new WebReply(200, "{\"access_token\":\"" + token + "\",\"refresh_token\":\"demo\",\"expires_in\":3600}");
            }
            if (u.Contains("/providers/Microsoft.Authorization/permissions"))
                return new WebReply(200, roles ? "{\"value\":[{\"actions\":[\"*/read\"],\"notActions\":[]}]}" : "{\"value\":[{\"actions\":[\"*\"],\"notActions\":[\"Microsoft.Authorization/*/Delete\",\"Microsoft.Authorization/*/Write\"]}]}");
            if (u.StartsWith(SetupWizard.OrganizationUrl, StringComparison.Ordinal))
                return new WebReply(200, "{\"value\":[{\"id\":\"" + TenantId + "\",\"displayName\":\"Northwind Traders\",\"verifiedDomains\":[{\"name\":\"northwind.example\",\"isDefault\":false},{\"name\":\"northwind.onmicrosoft.com\",\"isDefault\":true}]}]}");
            if (u.EndsWith("/v2.0/.well-known/openid-configuration", StringComparison.Ordinal))
            {
                string tid = u.Contains("/contoso.onmicrosoft.com/") ? "0c7e1f3a-2b5d-4e8f-9a1c-3d5e7f9b1c2e" : TenantId;
                return new WebReply(200, "{\"issuer\":\"https://login.microsoftonline.com/" + tid + "/v2.0\"}");
            }
            if (u.StartsWith(SetupWizard.DevicesProbe, StringComparison.Ordinal))
                return roles ? new WebReply(403, "{\"error\":{\"code\":\"Forbidden\",\"message\":\"The user is not authorized for this action.\"}}") : new WebReply(200, "{\"value\":[]}");
            if (roles && u.StartsWith(IntuneScripts.ScriptsUrl, StringComparison.Ordinal))
                return new WebReply(403, "{\"error\":{\"code\":\"Forbidden\",\"message\":\"The user is not authorized for this action.\"}}");
            if (Fail == "storage" && c.Method == "PUT" && u.Contains("/providers/Microsoft.Storage/storageAccounts/") && !u.Contains("/blobServices/"))
                return new WebReply(403, "{\"error\":{\"code\":\"AuthorizationFailed\",\"message\":\"The client does not have authorization to perform action Microsoft.Storage/storageAccounts/write.\"}}");
            // "gone": the storage account saved on this PC was deleted in Azure, so DNS no longer finds its name.
            if (Fail == "gone" && u.IndexOf(".blob.core.windows.net", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                string host = new Uri(u).Host;
                throw new SetupException("Could not reach " + host + ": The remote name could not be resolved: '" + host + "'");
            }
            if (Fail == "gone" && c.Method == "GET" && u.Contains("/providers/Microsoft.Storage/storageAccounts/") && u.Contains("?api-version="))
                return new WebReply(404, "{\"error\":{\"code\":\"ResourceNotFound\",\"message\":\"The Resource 'Microsoft.Storage/storageAccounts/northwindtrackvice' was not found.\"}}");
            if (c.Method == "POST" && u.Contains("/checkNameAvailability") && TakenAccounts.Count > 0)
            {
                string asked = Http.Str(ImeJson.Parse(c.Text ?? "") as Dictionary<string, object>, "name") ?? "";
                if (TakenAccounts.Contains(asked)) return new WebReply(200, "{\"nameAvailable\":false,\"reason\":\"AlreadyExists\",\"message\":\"The storage account named " + asked + " is already taken.\"}");
            }
            if (c.Method == "GET" && u.Contains("/resourcegroups?") && Groups.Count > 0)
            {
                StringBuilder b = new StringBuilder("{\"value\":[{\"name\":\"rg-intune\",\"location\":\"westeurope\"},{\"name\":\"rg-monitoring\",\"location\":\"northeurope\"}");
                foreach (string g in Groups) b.Append(",{\"name\":").Append(SetupJson.Write(g)).Append(",\"location\":\"westeurope\"}");
                return new WebReply(200, b.Append("]}").ToString());
            }
            if (Fail == "busy" && u.StartsWith("https://graph.microsoft.com/", StringComparison.Ordinal))
                return new WebReply(503, "{\"error\":{\"code\":\"serviceNotAvailable\",\"message\":\"The service is temporarily unavailable.\"}}");
            return inner.Send(c);
        }
    }
    // What the main button of a wizard step depends on; SetupWizard.Blocked says why it cannot be pressed.
    public sealed class WizardGate
    {
        public string Step = "";
        public bool Busy;
        // A question is on the page (a tenant to confirm, or a customer of that name to update).
        public bool Question;
        // Signed in to Intune, and another tenant was typed since: the sign-in is not for that one.
        public bool OtherTenant;
        public string Name = "";
        public string Tenant = "";
        public bool IsShare;
        public string Share = "";
        public bool StorageGone;
        public bool StorageReady;
        public bool NeedsAzure;
        // The Azure sign-in the Storage step needs is the one to the customer's tenant.
        public bool CustomerAzure;
        // ... and that tenant is your own organization's (SetupWords.OwnOrganization).
        public bool OwnOrg;
        public bool NeedsIntune;
        public bool NeedsGroup;
        // The Devices step asks how the devices are installed (SetupWays): the way, its open sub-step, and the
        // task sequence sub-step's state.
        public bool UsesWays;
        public string Way = "", Sub;
        public bool NeedsShareOk;
        public string TsServer = "", TsSource = "", TsProblem;
        // The upload share of a file share customer: the package source may not be in it.
        public string TsUploadShare = "";
        public bool TsConnected, TsHasPackage, TsPackageCurrent, TsChosen;
        // What is wrong with a name on the Names card of the step (NamePlan.Problem), or empty.
        public string NamesProblem = "";
    }
}
