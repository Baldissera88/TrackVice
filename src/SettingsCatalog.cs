namespace TrackVice
{
    using System;
    using System.Collections.Generic;

    // Where settings are kept, so tests can use memory instead of HKCU\Software\TrackVice.
    public interface ISettingStore
    {
        string Get(string name);
        // A null value removes the setting, so its default applies again.
        void Set(string name, string value);
    }

    public sealed class MemorySettingStore : ISettingStore
    {
        public readonly Dictionary<string, string> Values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public string Get(string name)
        {
            string v;
            return Values.TryGetValue(name, out v) ? v : null;
        }

        public void Set(string name, string value)
        {
            if (value == null) Values.Remove(name);
            else Values[name] = value;
        }
    }

    // One subject of the Settings window.
    public sealed class SettingPage
    {
        public string Id, Title, Summary;
    }

    // One setting as Settings shows and finds it.
    public sealed class SettingDef
    {
        public string Id, Page, Title, Summary, More, Keywords;
        // The title of the row when another part of TrackVice makes the row, such as Hosted storage or Updates.
        public string Row;
        // The values under HKCU\Software\TrackVice and what each is when nothing is saved. Only settings with
        // defaults get the changed mark and are reset. Customers, sign-ins and Hosted storage have none.
        public string[] Keys = new string[0];
        public string[] Defaults = new string[0];

        public bool Resettable
        {
            get { return Keys.Length > 0 && Defaults.Length == Keys.Length; }
        }

        public bool Changed(ISettingStore s)
        {
            if (!Resettable || s == null) return false;
            for (int i = 0; i < Keys.Length; i++)
            {
                if (!Same(s.Get(Keys[i]), Defaults[i])) return true;
            }
            return false;
        }

        // Removes the saved values, so the defaults apply again.
        public int Reset(ISettingStore s)
        {
            if (!Resettable || s == null) return 0;
            int n = 0;
            foreach (string k in Keys)
            {
                if (s.Get(k) == null) continue;
                s.Set(k, null);
                n++;
            }
            return n;
        }

        // Nothing saved is the default. Yes and no are kept as 1 and 0, and some older values as true and false.
        static bool Same(string value, string fallback)
        {
            if (value == null) return true;
            string v = value.Trim();
            if (fallback == "1" || fallback == "0")
            {
                bool on = v == "1" || string.Equals(v, "true", StringComparison.OrdinalIgnoreCase);
                bool off = v == "0" || string.Equals(v, "false", StringComparison.OrdinalIgnoreCase);
                if (on || off) return on == (fallback == "1");
            }
            return string.Equals(v, fallback, StringComparison.OrdinalIgnoreCase);
        }
    }

    public enum SettingApply
    {
        Now,
        WhenClosed,
        NextStart,
    }

    // The value of a setting in words, as the changed list and the import show it.
    public static class SettingValues
    {
        // A saved value, or the default when nothing is saved.
        public static string Text(string key, string value, string fallback)
        {
            string v = value ?? fallback;
            if (v == null) return "";
            string t = v.Trim();
            int n;
            bool num = int.TryParse(t, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out n);
            switch (key)
            {
                case "Hours":
                    if (!num) return t;
                    if (n <= 0) return "Since install";
                    if (n <= 24 || n % 24 != 0) return n + " h";
                    return (n / 24) + " d";
                case "PollMs":
                    if (!num) return t;
                    return n % 1000 == 0 ? (n / 1000) + " s" : n + " ms";
                case "StuckMinutes":
                    return num ? n + " min" : t;
                case RefreshModes.PrefName:
                    RefreshMode? m = RefreshModes.Parse(t);
                    return m.HasValue ? RefreshModes.Names[(int)m.Value] : t;
                case SignInMethod.SettingName:
                    return SignInMethod.Normalize(t) == SignInMethod.DeviceCode ? "A code" : "Browser";
                case LayoutChoice.PrefKey:
                    return string.Equals(t, LayoutChoice.New, StringComparison.OrdinalIgnoreCase) ? "New" : "Classic";
                case "TimeRange":
                    return TimeRange.Parse(t).Label;
                case "LogVicePath":
                    return t.Length == 0 ? "Found by TrackVice" : t;
                case NamingPattern.StyleKey:
                    string st = t.ToLowerInvariant();
                    return st == NamingPattern.Caf ? "Cloud Adoption Framework" : st == NamingPattern.Classic ? "Classic" : st == NamingPattern.Custom ? "Custom" : t.Length == 0 ? "The default of this PC" : t;
                case NamingPattern.PrefixKey:
                case NamingPattern.SuffixKey:
                    return t.Length == 0 ? "None" : t;
                case NamingPattern.TemplatesKey:
                    return t.Length == 0 ? "The default templates" : "Your own templates";
            }
            if (fallback == "1" || fallback == "0")
            {
                bool on = t == "1" || string.Equals(t, "true", StringComparison.OrdinalIgnoreCase);
                return on ? "On" : "Off";
            }
            return t;
        }

        // What a setting is now: each of its values that is saved, in words.
        public static string Now(SettingDef d, ISettingStore s)
        {
            return Join(d, s, false);
        }

        public static string Default(SettingDef d)
        {
            return Join(d, null, true);
        }

        static string Join(SettingDef d, ISettingStore s, bool defaults)
        {
            if (d == null || !d.Resettable) return "";
            List<string> parts = new List<string>();
            for (int i = 0; i < d.Keys.Length; i++)
            {
                string saved = defaults || s == null ? null : s.Get(d.Keys[i]);
                // A setting of several values names only the ones that are saved, or all of them for the default.
                if (d.Keys.Length > 1 && !defaults && saved == null) continue;
                string t = Text(d.Keys[i], saved, d.Defaults[i]);
                parts.Add(d.Keys.Length > 1 ? Part(d.Keys[i]) + ": " + t : t);
            }
            if (parts.Count == 0) return Join(d, null, true);
            return string.Join("; ", parts.ToArray());
        }

        static string Part(string key)
        {
            int dot = key.LastIndexOf('.');
            return dot >= 0 ? key.Substring(dot + 1) : key;
        }
    }

    // The subjects of the Settings window and every setting on them, in the order they are shown.
    public static class SettingsCatalog
    {
        // The rows of Hosted storage itself. While Hosted storage is not set up on this PC and not offered for new
        // setups, the command palette leaves them out: Settings shows Hosted storage as coming later.
        public static readonly string[] HostedOnly = { "yourstorage", "publish", "security", "retention", "accountkey", "agentlinks", "removestorage" };

        public static bool IsHostedOnly(string id)
        {
            return Array.IndexOf(HostedOnly, id) >= 0;
        }

        public const string General = "general", Appearance = "appearance", ThisDevice = "device", Customers = "customers", Intune = "intune",
            Sccm = "sccm", Storage = "storage", LogVice = "logvice", Updates = "updates", Data = "data";

        // The subject Settings opened on last.
        public const string LastPagePref = "SettingsPage";

        public static readonly SettingPage[] Pages =
        {
            P(General, "General", "The theme, what TrackVice does when it opens, and how often it reads other devices."),
            P(Appearance, "Appearance", "The layout of the window, the time range pages start with, and the sidebar."),
            P(ThisDevice, "This device", "What TrackVice reads on this PC, how far back and how often."),
            P(Customers, "Customers", "The customers you work for and their customer codes."),
            P(Intune, "Intune / cloud", "The sign-in to Intune, and what TrackVice reads from it."),
            P(Sccm, "SCCM / on-premises", "The SMS Provider TrackVice connects to."),
            P(Storage, "Agents and updates", "Update the agents: TrackVice for the devices, and the agent links."),
            P(LogVice, "LogVice", "Where LogVice is."),
            P(Updates, "Updates", "The version you have and the newest one on GitHub."),
            P(Data, "Data and privacy", "What TrackVice keeps on this PC and what it sends."),
        };

        public static readonly SettingDef[] All =
        {
            // General
            D("theme", General, "Theme", "The colours of TrackVice.",
                "System follows the Windows app mode. Terminal and Amber look like old green and amber screens, with numbers and times in a monospace font.",
                "appearance colour color dark light vice terminal amber synthwave", "Theme", Palettes.Default),
            D("watchonstart", General, "Watch when TrackVice opens", "Start following this device as soon as TrackVice has read it.",
                "When it is off, press Watch or Ctrl+W.", "start open follow", "WatchOnStart", "1"),
            D("refresh", General, "Refresh", "How often device lists, Overview, the wall and a device you watch on another PC are read again.",
                "Automatic reads a watched device every 5 seconds while it changes and less often when it is quiet (Intune every 30 seconds), and lists every 15 to 60 seconds, faster while a device deploys. Nothing is read while the window is minimised; coming back or F5 reads at once. Fast keeps the shortest times; Battery saver reads less often. Administrators can set it for everyone with the value Refresh (Automatic, Fast or BatterySaver) under HKLM\\SOFTWARE\\Policies\\TrackVice.",
                "refresh poll interval often battery saver fast automatic cadence", "Refresh", "Automatic"),

            // Appearance
            D("layout", Appearance, "Use the new layout", "The new layout has a sidebar and one time range for every page. The classic layout is the one TrackVice has always had.",
                "You can switch back at any time. Nothing is lost or read again. Administrators can fix the choice for everyone with the value Layout (Classic or New) under HKLM\\SOFTWARE\\Policies\\TrackVice.",
                "new layout classic sidebar redesign try new ui back to classic policy layout", LayoutChoice.PrefKey, LayoutChoice.Classic),
            D("timerange", Appearance, "Start with time range", "The range every page starts with in the new layout. You can change it at the top of any page.",
                "A change at the top of a page is for this session only. This is the range TrackVice starts with.",
                "time range period days today 24 hours 7 days 30 days 90 days 12 months", "TimeRange", "7d"),
            D("sidebar", Appearance, "Fold the sidebar", "Show only the icons of the sidebar. It also folds by itself when the window is narrow.",
                "Ctrl+B folds or unfolds it in the new layout.", "sidebar fold icons narrow collapse", "SidebarFolded", "0"),
            D("watchrows", Appearance, "Row size on Watch", "Comfortable rows show two lines per item; compact rows one, so about twice as many fit.",
                "The same switch is above the item list when there is room.", "row size compact comfortable dense list watch items", "WatchRows", "comfortable"),

            // This device
            D("history", ThisDevice, "History to read", "How far back to read logs and event logs.",
                "Since install reads everything since Windows was installed. ESP and Win32 app states are always read, with the time they were saved.",
                "hours days since install", "Hours", "24"),
            D("wmi", ThisDevice, "ConfigMgr client WMI", "Read application, package and update states from root\\ccm\\ClientSDK.",
                "Turn it off on a device where WMI is slow.", "sccm configmgr", "UseWmi", "1"),
            D("events", ThisDevice, "Event logs", "Read the Autopilot, MDM, device registration and Entra ID event logs.",
                "The Autopilot event log is read in full; the others for errors and warnings.", "event viewer", "UseEvents", "1"),
            D("interval", ThisDevice, "Read every", "How often TrackVice reads the device while watching.",
                "Log files and registry keys are read every time, WMI every third time.", "poll interval seconds how often look again", "PollMs", "2000"),
            D("stuck", ThisDevice, "Warn when nothing changes for", "How long a download or install may be silent before it gets a No progress finding.",
                null, "stuck no progress minutes", "StuckMinutes", "15"),
            D("admin", ThisDevice, "Administrator rights", "The ConfigMgr and Intune logs, the ESP keys and some event logs need administrator rights.",
                null, "elevated restart"),

            // Customers
            D("customers", Customers, "Customers", "Saved connections for each customer: the Intune tenant, where its agents upload to and its SCCM site.",
                "Add, edit, remove, import and export them in the list. Choose one at the top of a device list to connect to it.",
                "import export json list tenant connection manage customers add without the guide add by hand"),
            D("customercode", Customers, "Customer code", "The code that installs the agent for the customer in use.",
                "It holds the link that uploads to the customer's container, so keep it like a password. From it you can also update the platform script in Intune.",
                "agent install platform script"),
            D("downloads", Customers, "Allow downloading scripts and app details", "Adds Download to the right-click menu of a script, task sequence step or app in a deployment. Off until you turn it on, and kept with the customer in use.",
                "It saves the text of a platform script, a remediation or a task sequence step, or the details of an app: commands, detection rules, requirements, return codes and assignments. App files are not downloaded. The text is read with the same sign-in or site connection as the rest of TrackVice, so it can only read what that account can read.",
                "download save script app details permission"),
            D("downloads.ask", Customers, "Ask before each download", "TrackVice says what it will save and asks first. It is on unless you turn it off.",
                null, "download confirm question"),
            D("downloads.mask", Customers, "Hide secrets in downloads", "Passwords, keys and tokens in a downloaded text are hidden, as they are in a session.",
                "The save window says when something was hidden. The hiding looks for names such as password, secret, token and key, so it can miss a secret that has another name.",
                "download mask secrets passwords"),
            D("downloads.log", Customers, "Download log", "Every download adds a line: the time, your Windows user, the customer, the item and the file name. The text is not logged.",
                null, "download log history who"),
            D("naming", Customers, "Naming", "The names Set up a customer suggests for what it makes: the resource group, the storage account, the platform script and the group.",
                "Cloud Adoption Framework uses Microsoft's abbreviations, such as rg-trackvice-contoso-weu and stcontosotv01. Classic keeps the names TrackVice has always used, such as rg-trackvice and contosotrackvice; a PC that had customers before 2.8.2 starts with it, so nothing changes. Custom fills your templates with {customer}, {region}, {env} and {nn}. The containers (trackvice, trackvice-agent, trackvice-live, trackvice-web), the vault secrets, the remediation and the task sequence package keep their names: the agents and TrackVice find them by name. Every name can still be changed in Set up a customer.",
                "naming names convention resource group name storage account name caf cloud adoption framework classic custom template prefix suffix region",
                NamingPattern.StyleKey, "", NamingPattern.PrefixKey, "", NamingPattern.SuffixKey, "", NamingPattern.TemplatesKey, ""),

            // Intune / cloud
            D("signin", Intune, "Intune sign-in", "The sign-in kept for the customer in use. Sign out deletes it and the kept names.",
                AdminConsent.KeptText, "autopilot sign out graph account refresh token kept"),
            D("signinmethod", Intune, "Sign in with", "Browser opens your default browser to sign in, often with no password or code on a PC joined to Entra ID. A code signs in with a code you enter on a Microsoft page. Browser is the default.",
                "The browser sign-in uses the PC's own sign-in (single sign-on) when the browser can. It needs the redirect URI http://localhost for an app registration of your own (Mobile and desktop applications). If the browser cannot be started, or Microsoft says the redirect is missing, TrackVice changes to a code. Administrators can fix the choice for every user with the policy SignInMethod (Browser or DeviceCode) under HKLM\\SOFTWARE\\Policies\\TrackVice.",
                "browser code device code sso single sign-on policy signinmethod localhost redirect", "SignInMethod", "Browser"),
            D("clientid", Intune, "Client ID", "The app registration TrackVice signs in with. Empty uses Microsoft Graph Command Line Tools.",
                "Your own app needs the delegated permission DeviceManagementManagedDevices.Read.All, public client flows turned on and the redirect URI http://localhost under Mobile and desktop applications (for the browser sign-in). The client ID and tenant come from the customer in use when you switch customers.",
                "app registration graph"),
            D("tenant", Intune, "Tenant", "The tenant ID or domain, such as contoso.onmicrosoft.com. Empty uses the tenant of the account you sign in with.",
                null, "domain tenant id"),
            D("appreg", Intune, "Your own app registration", "TrackVice signs in with Microsoft Graph Command Line Tools. An app registration of the customer's own can be used in its place.",
                AdminConsent.SharedAppText + " Your own app is better when the customer should control it: they can see it and remove it, it can be limited to the read permissions TrackVice uses, Conditional Access and the sign-in logs can target it, and some tenants block Microsoft Graph Command Line Tools or ask for admin consent for it. Microsoft Graph Command Line Tools needs nothing made, which is why it is the default.",
                "app registration entra enterprise application own app microsoft graph command line tools"),
            D("appreg.needs", Intune, "What your own app needs", "A public client with no secret. For the browser sign-in it needs the redirect URI http://localhost under Mobile and desktop applications. For the sign-in with a code it needs Allow public client flows turned on, and no redirect URI. It needs the delegated Microsoft Graph permissions below, with admin consent.",
                "Who can make it: an Application Developer, Application Administrator or Cloud Application Administrator, or any user when the tenant lets users register applications. Who can give admin consent for delegated permissions: a Global Administrator, Privileged Role Administrator, Cloud Application Administrator or Application Administrator. In the Microsoft Entra admin center: Identity > Applications > App registrations > New registration. Name it TrackVice, choose this organizational directory only and register. Under Authentication, add the platform Mobile and desktop applications with the redirect URI http://localhost. Copy the Application (client) ID into Client ID above. Under Authentication > Advanced settings set Allow public client flows to Yes and save. Under API permissions add each permission below as a delegated Microsoft Graph permission, then choose Grant admin consent.",
                "public client flows redirect uri device code consent administrator permissions"),
            D("appreg.permissions", Intune, "Permissions of the app", "Only read: " + AppPermissions.Names(AppPermissions.Reading()) + ". Used only by Set up a customer and Customer code, which write: " + AppPermissions.Names(AppPermissions.Writing()) + ".",
                "The read permissions are used when you read Intune: Autopilot in Intune, names from Intune and the check before enrollment. Each is asked for only when the feature that needs it is on. The two that write are asked for only when you add a customer or update its script. An app that has only the read permissions cannot add or change anything.",
                "delegated graph read only scopes devicemanagement group"),
            D("appreg.make", Intune, "Make the app registration", "TrackVice can make it in the customer's tenant, after you sign in with an account that may make apps. It asks first, shows what it makes, and fills in the Client ID above.",
                null, "create register button"),
            D("names.scripts", Intune, "Script names", "Show platform scripts by their name. Needs DeviceManagementScripts.Read.All.",
                null, "names from intune", "IntuneNames.Scripts", "1"),
            D("names.apps", Intune, "App names", "Show Intune apps the device only knows by ID by their name. Needs DeviceManagementApps.Read.All.",
                null, "names from intune", "IntuneNames.Apps", "0"),
            D("names.remediations", Intune, "Remediation names", "Show remediations by their name. Needs DeviceManagementScripts.Read.All.",
                null, "names from intune", "IntuneNames.Remediations", "0"),
            D("names.profiles", Intune, "Configuration profiles", "Read every configuration profile Intune has for the device, with its state. Needs DeviceManagementConfiguration.Read.All.",
                null, "names from intune policy", "IntuneNames.Profiles", "0"),

            D("expected.intune", Intune, "Expected apps from Intune", "List the apps Intune has assigned as required to the device and its user from the start, as waiting, instead of letting the count grow while the user apps arrive. Needs an Intune sign-in for the customer.",
                "TrackVice asks Intune which apps it will deliver to this device and its user (the app list of the device in the Intune admin center, read with Microsoft Graph) and shows the ones the device has not shown yet as Expected. They count in the totals, the percentage and the time left, never as failed, and are not saved or uploaded. If the deployment is done and an app never came, Findings says it was not installed. It uses the permission DeviceManagementManagedDevices.Read.All of the sign-in, and DeviceManagementApps.Read.All if Intune asks for it (tick App names). If Intune cannot be read, the earlier deployments are used instead.",
                "expected apps required list totals percentage", "Expected.Intune", "1"),
            D("expected.history", Intune, "Expected apps from earlier deployments", "List the apps that earlier deployments of the same customer and profile usually had, from the start, as waiting. No sign-in needed.",
                "An app counts as expected when it was in at least 60 % of the last ten earlier deployments of the customer and profile, and there are at least two of them. When the deployment is done, apps that did not come are dropped without a finding.",
                "expected apps history usual earlier totals percentage", "Expected.History", "1"),

            // SCCM / on-premises
            D("smsprovider", Sccm, "SMS Provider", "The server that runs the SMS Provider, usually the site server.",
                "It is saved with the customer in use, so a customer can have Intune and SCCM. TrackVice uses your Windows account, as the console does.",
                "server site configmgr", "SccmServer", null),
            D("sitecode", Sccm, "Site code", "Optional. TrackVice finds it when it connects.", null, "site configmgr", "SccmSite", null),
            D("earlierruns", Sccm, "Show earlier runs", "Task sequences in SCCM lists every run of a device and deployment, not only the newest.",
                null, "task sequence runs history", "SccmEarlierRuns", "0"),

            // Agents and updates
            Row(D("yourstorage", Storage, "Hosted storage", "The storage account in your Azure that the agents of all customers upload to.", null, "azure storage account container set up your storage"), "Hosted storage"),
            Row(D("publish", Storage, "TrackVice for the devices in Hosted storage", "Put this TrackVice.exe in Hosted storage. New devices get it, and installed agents update to it.", null, "publish version agent update the agents"), "TrackVice for the devices"),
            Row(D("security", Storage, "Check security", "Check the settings of the Hosted storage account against what TrackVice needs.", null, "security check"), "Security"),
            Row(D("retention", Storage, "Delete uploads after", "How long uploads stay in Hosted storage.", null, "days retention lifecycle"), "Delete uploads after"),
            Row(D("accountkey", Storage, "Keep the account key", "Keep the account key of Hosted storage on this PC, or sign in to Azure each time you add a customer.", null, "account key sign in azure"), "Ask for Azure sign-in when adding a customer instead of keeping the account key on this PC"),
            Row(D("agentlinks", Storage, "Agent links", "Whether the links the agents read updates and Collect diagnostics requests with can be stopped. Make new agent links makes links signed with access policies and stops the ones before.",
                "Then update the script in Intune of each customer, and the task sequence package: devices with the old customer code keep uploading but find no updates. Check my setup names the customers whose script still has the old link.",
                "new agent links revoke stop access policy renew sas read link"), "Agent links"),
            Row(D("removestorage", Storage, "Remove Hosted storage", "Forget the account key and the links on this PC. Nothing in Azure is deleted.", null, "forget remove your storage"), "Remove"),
            D("agentupdate", Storage, "Update the agents", "Put this TrackVice in every place your customers' agents check for updates.",
                "Each place gets agent/TrackVice-<version>.exe and agent/latest.json, signed by this PC. Installed agents update within 30 minutes during a deployment and within 6 hours after it, so the platform script stays the same. The update signature is kept in %LOCALAPPDATA%\\TrackVice\\agent-update-key.bin, encrypted for your Windows account.",
                "publish agent update update key signing key signature links"),

            // LogVice
            D("logvice", LogVice, "LogVice", "Where LogVice.exe is. TrackVice opens logs in it.",
                "TrackVice looks for the LogVice MSI install, App Paths and LogVice.exe next to TrackVice.exe. Download gets the latest LogVice from GitHub after it asks; Browse chooses another one.",
                "log viewer path exe", "LogVicePath", ""),

            // Updates
            D("updatecheck", Updates, "Check for updates", "At every start and every 6 hours while it is open, TrackVice asks GitHub for the latest version.",
                "A line in the status bar shows when there is a newer one. Nothing about you or your devices is sent. Never on the command line, as the agent, in Windows PE, during Windows setup or the ESP, or as SYSTEM. Administrators can turn it off for everyone with the DWORD DisableUpdateCheck = 1 under HKLM\\SOFTWARE\\Policies\\TrackVice.",
                "github version release", "UpdateCheck", "1"),
            Row(D("updates", Updates, "Updates", "The version you have and the newest on GitHub, with Check now and Install.", null, "github version release install download"), "Updates"),
            D("releasepage", Updates, "Release page", AppUpdate.ReleasesUrl, "Opens the TrackVice releases on GitHub in your browser.", "github releases download web browser"),
            D("whatsnew", Updates, "What's new", "Read what changed in this version and the ones before it.", "Shows the changelog that comes with TrackVice, newest first.", "changelog changes release notes history"),

            // Data and privacy
            D("settingsstore", Data, "Where settings are stored", "Settings are kept for your Windows account in the registry.", null, "registry hkcu"),
            D("settingsfile", Data, "Settings file", "Export saves every setting that has a default to a file. Import reads one, such as from another PC, and shows each change before it is made.",
                "The file has the settings you can reset: the theme, what is read on this device, names from Intune, expected apps, naming, LogVice and the update check. It never has customers, sign-ins, keys, Hosted storage or the usage data choice. Import checks every value and skips what TrackVice would not use. A setting your organization sets by policy keeps the policy value.",
                "export import backup copy file another pc move json transfer"),
            D("files", Data, "Files on this PC", "Names from Intune, logs from devices, references and the agent update signature are kept under %LOCALAPPDATA%\\TrackVice.",
                null, "folder localappdata cache"),
            D("sends", Data, "What TrackVice sends", "Only what a feature you use needs, to the place it needs.",
                "GitHub: which version is the latest, at start and every 6 hours while TrackVice is open, unless turned off. Microsoft Graph: what you read from Intune, after you sign in. Azure Storage: the uploads of the agents, to Hosted storage or the customer's. A Teams workflow or other webhook: alerts, when you give one. To the author of TrackVice: only anonymous usage data, and only when you turn it on below.",
                "privacy network github graph azure webhook telemetry"),
            D("usagedata", Data, "Send anonymous usage data", UsageText.Setting, UsageText.SettingMore,
                "usage data telemetry analytics statistics anonymous crash privacy"),
            D("usagesent", Data, "What is sent", "The exact text of the next message, and your anonymous install ID.", null, "usage data telemetry message json install id"),
            D("signins", Data, "Sign-ins", "The Intune sign-in is kept for each customer, encrypted for your Windows account.", null, "forget sign out token"),
            D("securitycheck", Data, "Security check of this PC", "The permissions of the TrackVice folders, the update signature, the kept sign-ins with Sign out everywhere, what is kept on this PC, and Forget a device.",
                null, "security privacy acl permissions key dpapi forget device gdpr"),
            D("removeall", Data, "Remove TrackVice from this PC", "Remove what TrackVice made for your customers and in Hosted storage, then everything it keeps on this PC, and uninstall it.",
                "Reads first and changes nothing until you type TrackVice. Each customer is removed with its own plan: links stop first, data is deleted only where you tick it, and an account, resource group or Intune group is offered only when it holds nothing that is not TrackVice's.",
                "remove uninstall offboard delete everything forget leave gdpr"),
            D("keptdata", Data, "Kept names and logs", "Delete the names read from Intune and the logs downloaded from devices, for every customer.",
                null, "forget delete cache"),
        };

        static SettingPage P(string id, string title, string summary)
        {
            SettingPage p = new SettingPage();
            p.Id = id;
            p.Title = title;
            p.Summary = summary;
            return p;
        }

        // keyDefault holds pairs of a key and its default. A null default means the value has none, so it is not reset.
        static SettingDef D(string id, string page, string title, string summary, string more, string keywords, params string[] keyDefault)
        {
            SettingDef d = new SettingDef();
            d.Id = id;
            d.Page = page;
            d.Title = title;
            d.Summary = summary;
            d.More = more;
            d.Keywords = keywords;
            List<string> keys = new List<string>(), defaults = new List<string>();
            for (int i = 0; i + 1 < keyDefault.Length; i += 2)
            {
                keys.Add(keyDefault[i]);
                if (keyDefault[i + 1] != null) defaults.Add(keyDefault[i + 1]);
            }
            d.Keys = keys.ToArray();
            d.Defaults = defaults.ToArray();
            return d;
        }

        static SettingDef Row(SettingDef d, string row)
        {
            d.Row = row;
            return d;
        }

        public static SettingPage Page(string id)
        {
            foreach (SettingPage p in Pages) if (string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase)) return p;
            return null;
        }

        public static SettingDef Find(string id)
        {
            foreach (SettingDef d in All) if (d.Id == id) return d;
            return null;
        }

        public static List<SettingDef> On(string page)
        {
            List<SettingDef> l = new List<SettingDef>();
            foreach (SettingDef d in All) if (d.Page == page) l.Add(d);
            return l;
        }

        // The saved subject, or General when none is saved or it is not known any more.
        public static string Remembered(string stored)
        {
            SettingPage p = Page(stored);
            return p != null ? p.Id : General;
        }

        public static bool Resettable(string page)
        {
            foreach (SettingDef d in On(page)) if (d.Resettable) return true;
            return false;
        }

        // Every setting changed from its default, on every page, in the order Settings shows them.
        public static List<SettingDef> ChangedAll(ISettingStore s)
        {
            List<SettingDef> l = new List<SettingDef>();
            foreach (SettingPage p in Pages) l.AddRange(ChangedOn(p.Id, s));
            return l;
        }

        // Puts back the default of one setting. Returns how many saved values were removed.
        public static int ResetOne(string id, ISettingStore s)
        {
            SettingDef d = Find(id);
            return d == null ? 0 : d.Reset(s);
        }

        // When a change is used. Most are used at once; what is read from the device is read again when Settings
        // closes, and Watch when TrackVice opens is only about the next start.
        public static SettingApply Applies(string id)
        {
            switch (id)
            {
                case "history": case "wmi": case "events": case "layout": return SettingApply.WhenClosed;
                case "watchonstart": return SettingApply.NextStart;
                default: return SettingApply.Now;
            }
        }

        // The words under one setting. The layout is used when Settings closes (the Settings page of the new layout
        // switches at once), and nothing is read from the device again for it.
        public static string ApplyTextOf(string id)
        {
            if (id == "layout") return "The window changes when you close Settings, or at once on the Settings page.";
            return ApplyText(Applies(id));
        }

        // Whether a change of this setting reads the device again when Settings closes.
        public static bool ReadsAgain(string id)
        {
            return Applies(id) == SettingApply.WhenClosed && id != "layout";
        }

        public static string ApplyText(SettingApply a)
        {
            if (a == SettingApply.WhenClosed) return "Used when you close Settings: the device is read again.";
            if (a == SettingApply.NextStart) return "Used the next time TrackVice opens.";
            return null;
        }

        public static List<SettingDef> ChangedOn(string page, ISettingStore s)
        {
            List<SettingDef> l = new List<SettingDef>();
            foreach (SettingDef d in On(page)) if (d.Changed(s)) l.Add(d);
            return l;
        }

        // Puts back the defaults of one subject. Returns how many saved values were removed.
        public static int Reset(string page, ISettingStore s)
        {
            int n = 0;
            foreach (SettingDef d in On(page)) n += d.Reset(s);
            return n;
        }

        // Settings whose name, description or subject has every word of the text. Names that match come first.
        public static List<SettingDef> Search(string text)
        {
            List<SettingDef> hits = new List<SettingDef>();
            string q = (text ?? "").Trim().ToLowerInvariant();
            if (q.Length == 0) return hits;
            string[] words = q.Split(new char[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            List<int> ranks = new List<int>();
            foreach (SettingDef d in All)
            {
                string title = d.Title.ToLowerInvariant();
                SettingPage p = Page(d.Page);
                string all = title + " " + (d.Summary ?? "") + " " + (d.More ?? "") + " " + (d.Keywords ?? "") + " " + (p != null ? p.Title : "");
                all = all.ToLowerInvariant();
                bool every = true, inTitle = true;
                foreach (string w in words)
                {
                    if (all.IndexOf(w, StringComparison.Ordinal) < 0) every = false;
                    if (title.IndexOf(w, StringComparison.Ordinal) < 0) inTitle = false;
                }
                if (!every) continue;
                int rank = title == q ? 0 : title.StartsWith(q, StringComparison.Ordinal) ? 1 : inTitle ? 2 : 3;
                // Among names that start with the text the shorter one is the closer match: "update" finds Updates before
                // Update the agents.
                int at = 0;
                while (at < hits.Count && (ranks[at] < rank || (ranks[at] == rank && !(rank == 1 && title.Length < hits[at].Title.Length)))) at++;
                hits.Insert(at, d);
                ranks.Insert(at, rank);
            }
            return hits;
        }
    }
}
