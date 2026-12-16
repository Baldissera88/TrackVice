namespace TrackVice
{
    // The Item.Info keys the 3.0.1 readers write and the reconciler reads.
    public static class InfoKeys
    {
        public const string OfficeCspStatus = "Office CSP status";
        public const string OfficeCspTries = "Office CSP tries";
        public const string OfficeCspLastTry = "Office CSP last try";
        public const string OfficeCspRetryMinutes = "Office CSP retry minutes";
        public const string WantedProducts = "Wanted products";
        public const string MigrateArchitecture = "Migrate architecture";

        public const string C2RVersion = "C2R version";
        public const string C2RProducts = "C2R products";
        public const string C2RAudience = "C2R audience";
        public const string C2RChannelId = "C2R channel id";
        public const string C2RUpdateChannel = "C2R update channel";
        public const string C2RPlatform = "C2R platform";
        public const string C2RChannelChanged = "C2R channel changed";
        public const string OfficeUpdatePolicyChannel = "Office update policy channel";

        public const string InstalledProduct = "Installed product";
        public const string InstalledVersion = "Installed version";

        // EnterpriseDesktopAppManagement status and last error of an MSI app, and the product code a Win32 app's detection names.
        public const string MsiStatus = "MSI status";
        public const string MsiLastError = "MSI last error";
        public const string MsiProductCode = "MSI product code";

        public const string ScriptResultAsDevice = "Script result as device";
        public const string ScriptResultAsUser = "Script result as user";
        public const string ImeFailDetails = "IME fail details";
        public const string ImeRunAsSystem = "IME run as System";

        public const string RemediationResultAsDevice = "Remediation result as device";
        public const string RemediationResultAsUser = "Remediation result as user";
    }
}
