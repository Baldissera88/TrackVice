namespace TrackVice
{
    // Where a page is, in the words of the layout in use: the classic layout has menus, the new one a sidebar. The main
    // window sets NewLayout before it opens a window that sends the person there.
    public static class SetupPaths
    {
        public static bool NewLayout;

        // Completes "open ...": the list of Autopilot devices as Intune reports them.
        public static string AutopilotList
        {
            get { return AutopilotListIn(NewLayout); }
        }

        public static string AutopilotListIn(bool newLayout)
        {
            return newLayout ? "Devices in the sidebar and choose Intune list" : "Devices > Intune / cloud > Autopilot in Intune";
        }

        // Where the customer code is shown again, the same in both layouts since 3.1.6: under More on the customer.
        public const string CustomerCodeAgain = "In Customers, More > Customer code\u2026 on the customer shows it again.";

        // Completes "open ...": the phones and tablets.
        public static string Phones
        {
            get { return PhonesIn(NewLayout); }
        }

        public static string PhonesIn(bool newLayout)
        {
            return newLayout ? "Mobile in the sidebar" : "Devices > " + MobilePageText.MenuEntry.TrimEnd('\u2026');
        }
    }
}
