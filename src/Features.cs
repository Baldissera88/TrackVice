namespace TrackVice
{
    // Parts of TrackVice that are made but not offered to everyone yet. Each is turned on in one line here.
    public static class Features
    {
        // Hosted storage, one storage account in your Azure for all customers, for a PC that has none set up yet.
        // False: the Storage step of Set up a customer and the other ways in show it greyed out as coming later, and
        // customer storage is used. A PC with Hosted storage set up already keeps all of it, and so do its customers.
        // True offers it to everyone again.
        public static bool HostedStorageForNew = false;

        // The Mobile page: status of Android and iOS/iPadOS devices enrolled in Intune. False: the page, its sidebar item and
        // its command are not offered. It is turned on in release preparation.
        public static bool Mobile = false;

        // The small label on what is shown but not offered yet.
        public const string ComingLater = "Coming later";

        public const string HostedLater = "Hosted storage, one storage account in your Azure for all your customers, is coming later.";
        // The same for your own organization, which names no customers.
        public const string HostedLaterOwn = "Hosted storage, one storage account in your Azure for every organization you follow, is coming later.";

        // TrackVice Live: share a web page that follows a device, or every device of a customer, without TrackVice.
        public static bool LiveView = true;

        public const string LiveHostedLater = "Live view works with customer storage. For Hosted storage it is coming later.";

        // Whether Hosted storage can be chosen or set up on this PC. setUp: Hosted storage is saved on this PC.
        public static bool HostedOffered(bool setUp)
        {
            return setUp || HostedStorageForNew;
        }
    }
}
