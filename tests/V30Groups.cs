namespace TrackVice.Tests
{
    using System;

    // The groups of the 3.0 packages. "tests/run.sh v30" runs all of them; "v30shell" and the others run one.
    public static class V30Groups
    {
        public static int Run(string group)
        {
            bool all = group == "v30";
            bool known = all;
            if (all || group == "v30shell") { V30ShellTests.Run(); known = true; }
            if (all || group == "v30overview") { V30OverviewTests.Run(); known = true; }
            if (all || group == "v30devices") { V30DevicesTests.Run(); known = true; }
            if (all || group == "v30customers") { V30CustomersTests.Run(); known = true; }
            if (all || group == "v30reports") { V30ReportsTests.Run(); known = true; }
            if (all || group == "v30settings") { V30SettingsTests.Run(); known = true; }
            if (all || group == "v30offline") { V30OfflineTests.Run(); known = true; }
            if (all || group == "v30int") { V30IntegrationTests.Run(); known = true; }
            if (!known) { Console.WriteLine("Unknown group " + group); return 2; }
            Console.WriteLine(T.Passed + " passed, " + T.Failed + " failed");
            return T.Failed == 0 ? 0 : 1;
        }

        // Added to the full suite.
        public static void RunAll()
        {
            V30ShellTests.Run();
            V30OverviewTests.Run();
            V30DevicesTests.Run();
            V30CustomersTests.Run();
            V30ReportsTests.Run();
            V30SettingsTests.Run();
            V30OfflineTests.Run();
            V30IntegrationTests.Run();
        }
    }
}
