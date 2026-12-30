namespace TrackVice
{
    using System;
    using System.Text.RegularExpressions;

    // TrackVice Live: the names, rules and limits that the agent, TrackVice and the live view page share. The page has the
    // same values in its contract file; a test checks that both say the same.
    public static class LiveViewContract
    {
        public const string Schema = "trackvice.live/1";
        public const string FragmentPrefix = "tvl1.";
        // The version of the page this TrackVice publishes, and its footer name.
        // The TrackVice version, from the assembly, so it cannot drift from it; bump.sh sets pageVersion in
        // live/contract/contract.json to the same, and release-check.sh compares them.
        public static readonly string PageVersion = AppVersion();

        static string AppVersion()
        {
            object[] a = typeof(LiveViewContract).Assembly.GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false);
            return a.Length > 0 ? ((System.Reflection.AssemblyInformationalVersionAttribute)a[0]).InformationalVersion : typeof(LiveViewContract).Assembly.GetName().Version.ToString(3);
        }
        public const string PageFooter = "TrackVice Live 2.8";
        // Agents from this version write the live summary.
        public const string MinAgent = "2.8.0";

        // ---- storage ----
        public const string LiveContainer = "trackvice-live";
        public const string WebContainer = "trackvice-web";
        public const string PageBlob = "live/index.html";
        // In trackvice-web next to the page (2.9.1): only TrackVice writes there, with the account key or its own link
        // for this one blob. The agents' upload link is for trackvice-live and cannot write it.
        public const string NamesBlob = "live/names.json";
        public const string BlobPrefix = "d/";
        public const string SettingsName = "agent/live.json";
        public const string RuleName = "trackvice-live-cleanup";
        public const int KeepDays = 7;
        public const string PageResource = "TrackVice.live.html";

        // ---- stored access policies ----
        public const string Up = "live-up", Dev = "live-dev", CustA = "live-cust-a", CustB = "live-cust-b", Page = "page";
        public const string UpPerms = "cw", DevPerms = "r", CustPerms = "rl", PagePerms = "r";

        // ---- link expiry ----
        public static readonly int[] DeviceHours = { 8, 24, 72, 168 };
        public const int DeviceDefaultHours = 24;
        public static readonly int[] CustomerDays = { 1, 7, 30 };
        public const int CustomerDefaultDays = 7;
        public const int PageYears = 2, UploadYears = 2;
        public const int UploadWarnDays = 60;
        // Links start this long before now, so a clock that is a little behind can use them at once.
        public const int StartBackMinutes = 15;
        // Entries of the local list are kept this long after they ended.
        public const int ForgetDays = 30;

        // ---- the agent ----
        public const int DefaultInterval = 15, MinInterval = 10, MaxInterval = 120;
        public const int ActiveBeatSeconds = 60, IdleBeatSeconds = 600;
        public const int SettingsEverySeconds = 600;
        public const int TimeoutSeconds = 15;
        public static readonly int[] BackoffSeconds = { 30, 120, 300 };
        public const int OtherBackoffSeconds = 300;
        public const int FinalTries = 3, FinalSeconds = 120;

        // ---- sizes ----
        public const int MaxItems = 300, MaxPhases = 50, MaxFolded = 50, MaxRecent = 5, MaxFindings = 50, MaxUploads = 60, MaxOffline = 20, MaxActivity = 90;
        public const int CutItems = 150, CutFindings = 20, CurrentPhaseItems = 200, KeepDoneOther = 5;
        public const int MaxJson = 256 * 1024;
        public const int MaxMeta = 2048;
        public const int MaxFragment = 4096;
        // live.json with the deployment history of the customer (time left like TrackVice's).
        public const int MaxSettings = 64 * 1024;
        public const int MaxHistoryEntries = 40, MaxHistoryItems = 400;
        public const int ActivityBucketSeconds = 120;
        public const int MaxCount = 100000, MaxSeconds = 604800, MaxTries = 999, MaxRestarts = 100;

        // ---- text caps (UTF-16 code units after cleaning) ----
        public const int CapDevice = 63, CapUser = 64, CapOrg = 60, CapSharedBy = 60, CapProfile = 120, CapOs = 80, CapName = 120,
            CapPhaseName = 60, CapSimple = 40, CapFoldLabel = 80, CapMeta = 80, CapCode = 16, CapFindingKind = 40, CapTitle = 160,
            CapHappened = 300, CapTodo = 300, CapSimpleTodo = 200, CapSummary = 120, CapReference = 24, CapVersion = 16, CapNote = 80, CapChip = 40;
        // Metadata caps (decoded).
        public const int MetaDevice = 63, MetaOrg = 60, MetaPhase = 60, MetaCurrent = 80, MetaCode = 16, MetaProfile = 80, MetaTodo = 160, MetaUser = 64, MetaVersion = 16, MetaSegments = 20;

        // ---- enumerations ----
        public static readonly string[] Kinds = { "autopilot", "ts", "sccm", "intune", "none" };
        public static readonly string[] States = { "waiting", "running", "restarting", "idle", "done", "failed" };
        public static readonly string[] PhaseStates = { "waiting", "running", "done", "failed", "skipped" };
        public static readonly string[] ItemStates = { "waiting", "downloading", "installing", "detecting", "restart", "done", "failed", "skipped", "na", "unknown" };
        public static readonly string[] ItemKinds = { "Step", "Application", "Package", "Update", "Content", "Win32 app", "MSI app", "Store app", "Policy", "Certificate", "Profile", "Enrollment", "Agent", "Script", "Office", "ESP", "Restart", "Other" };
        public static readonly string[] Severities = { "error", "warning", "info" };
        public static readonly string[] Verdicts = { "onTrack", "slower", "muchSlower" };
        public static readonly string[] UserModes = { "hide", "first", "full" };
        public static readonly string[] DeviceModes = { "show", "hash" };
        public static readonly string[] DetailModes = { "off", "on" };
        public static readonly string[] MetaKeys = { "v", "sid", "al", "n", "o", "k", "s", "p", "c", "t0", "t1", "tn", "tw", "l", "ph", "cu", "cd", "sg", "pr", "td", "u", "a", "q", "nt" };
        public static readonly string[] FragmentKeys = { "s", "i", "b", "q", "w", "o" };
        // n (2.9.1): the link's signature for names.json, as a viewer parameter after the token (#tvl1.x&n=...), so a
        // page from before 2.9.1 ignores it instead of refusing the link.
        public const string NamesParam = "n";
        // The fields of a read link (device and customer): the answer comes as JSON to download, never as a page.
        public static readonly string[] QueryKeys = { "sv", "st", "se", "sr", "si", "spr", "rscd", "rsct", "sig" };
        // The agents' upload link has no response headers to set.
        public static readonly string[] UploadKeys = { "sv", "st", "se", "sr", "si", "spr", "sig" };
        public const string ReadType = "application/json", ReadDisposition = "attachment";

        // ---- patterns ----
        public static readonly Regex Did = new Regex(@"\A[0-9a-f]{32}\z");
        public static readonly Regex BlobName = new Regex(@"\Ad/[0-9a-f]{32}\.json\z");
        public static readonly Regex Sid = new Regex(@"\A([0-9a-f]{32}|ts-[0-9a-f]{20})\z");
        public static readonly Regex Iso = new Regex(@"\A[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9]{2}:[0-9]{2}:[0-9]{2}Z\z");
        public static readonly Regex PhaseKey = new Regex(@"\A[a-z0-9:._-]{1,40}\z");
        public static readonly Regex ItemId = new Regex(@"\A[0-9a-f]{12}\z");
        public static readonly Regex LinkId = new Regex(@"\A[A-Z2-7]{6}\z");
        public static readonly Regex LinkPolicy = new Regex(@"\Alive-(dev|cust-a|cust-b)-[0-9]{1,7}\z");
        public static readonly Regex UpPolicy = new Regex(@"\Alive-up-[0-9]{1,7}\z");
        public static readonly Regex Version = new Regex(@"\A[0-9]{4}-[0-9]{2}-[0-9]{2}\z");

        public static bool In(string[] list, string v)
        {
            return v != null && Array.IndexOf(list, v) >= 0;
        }

        public static string BlobOf(string did)
        {
            return BlobPrefix + did + ".json";
        }
    }
}
