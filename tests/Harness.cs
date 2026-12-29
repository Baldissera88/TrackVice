namespace TrackVice.Tests
{
    using System;

    public static class T
    {
        public static int Passed, Failed;

        public static void Check(bool ok, string what)
        {
            if (ok) Passed++;
            else
            {
                Failed++;
                Console.WriteLine("FAIL: " + what);
            }
        }

        public static void Eq<TV>(TV expected, TV actual, string what)
        {
            bool ok = Equals(expected, actual);
            Check(ok, what + " (expected " + expected + ", got " + actual + ")");
        }
    }

    public static class Program
    {
        public static int Main(string[] args)
        {
            if (args.Length > 0 && args[0].StartsWith("v315")) return V315Groups.Run(args[0]);
            if (args.Length > 0 && args[0].StartsWith("v316")) return V316Groups.Run(args[0]);
            if (args.Length > 0 && args[0].StartsWith("v314")) return V314Groups.Run(args[0]);
            if (args.Length > 0 && args[0] == "v312") return V312MobileTests.RunGroup();
            if (args.Length > 0 && args[0].StartsWith("v311")) return V311Groups.Run(args[0]);
            if (args.Length > 0 && args[0].StartsWith("v310")) return V310Groups.Run(args[0]);
            if (args.Length > 0 && args[0].StartsWith("v306")) return V306Groups.Run(args[0]);
            if (args.Length > 0 && args[0].StartsWith("v305")) return V305Groups.Run(args[0]);
            if (args.Length > 0 && args[0].StartsWith("v304")) return V304Groups.Run(args[0]);
            if (args.Length > 0 && args[0].StartsWith("v302")) return V302Groups.Run(args[0]);
            if (args.Length > 0 && args[0].StartsWith("v301")) return V301Groups.Run(args[0]);
            if (args.Length > 0 && args[0].StartsWith("v30")) return V30Groups.Run(args[0]);
            if (args.Length > 0 && args[0] == "check") { SetupCheckTests.Run(); SetupCheckMoreTests.Run(); IntuneScriptCheckTests.Run(); LiveViewCheckTests.Run(); Console.WriteLine(T.Passed + " passed, " + T.Failed + " failed"); return T.Failed == 0 ? 0 : 1; }
            if (args.Length > 0 && args[0] == "night") { NightTests.Run(); Console.WriteLine(T.Passed + " passed, " + T.Failed + " failed"); return T.Failed == 0 ? 0 : 1; }
            if (args.Length > 0 && args[0] == "final") { FirstRunTests.Run(); FinalTests.Run(); Console.WriteLine(T.Passed + " passed, " + T.Failed + " failed"); return T.Failed == 0 ? 0 : 1; }
            if (args.Length > 0 && args[0] == "speed") { ViewerSpeedTests.Run(); Console.WriteLine(T.Passed + " passed, " + T.Failed + " failed"); return T.Failed == 0 ? 0 : 1; }
            if (args.Length > 0 && args[0] == "signin") { BrowserSignInTests.Run(); Console.WriteLine(T.Passed + " passed, " + T.Failed + " failed"); return T.Failed == 0 ? 0 : 1; }
            if (args.Length > 0 && args[0] == "dump") { DemoTests.Dump(args.Length > 1 ? args[1] : "autopilot"); return 0; }
            if (args.Length > 0 && args[0] == "fuzz") return FuzzTests.Only(args);
            if (args.Length > 0 && args[0] == "qint") { AgentSecurityTests.Run(); IntuneNewsTests.Run(); RefreshTests.Run(); OverviewTests.Run(); RemoteTests.Run(); Console.WriteLine(T.Passed + " passed, " + T.Failed + " failed"); return T.Failed == 0 ? 0 : 1; }
            if (args.Length > 0 && args[0] == "tsagent") { TsAgentSetupTests.Run(); Round4Tests.Run(); Console.WriteLine(T.Passed + " passed, " + T.Failed + " failed"); return T.Failed == 0 ? 0 : 1; }
            if (args.Length > 0 && args[0] == "wizard") { SetupWizardTests.Run(); HostedLaterTests.Run(); AddCustomerTests.Run(); Console.WriteLine(T.Passed + " passed, " + T.Failed + " failed"); return T.Failed == 0 ? 0 : 1; }
            if (args.Length > 0 && args[0] == "hosted") { HostedLaterTests.Run(); GetStartedTests.Run(); WelcomeTests.Run(); OverviewTests.Run(); Console.WriteLine(T.Passed + " passed, " + T.Failed + " failed"); return T.Failed == 0 ? 0 : 1; }
            if (args.Length > 0 && args[0] == "a281") { SetupWizardTests.AgentPlaces(); Console.WriteLine(T.Passed + " passed, " + T.Failed + " failed"); return T.Failed == 0 ? 0 : 1; }
            if (args.Length > 0 && args[0] == "lifecycle") { AgentLifecycleTests.Run(); AgentUpdateTests.Run(); UpdateHardeningTests.Run(); AgentLifetimeTests.Run(); InstallScriptSecurityTests.Run(); SetupWizardTests.AgentPlaces(); AgentCheckTests.Run(); CustomerSetupTests.Run(); OffboardTests.Run(); Console.WriteLine(T.Passed + " passed, " + T.Failed + " failed"); return T.Failed == 0 ? 0 : 1; }
            if (args.Length > 0 && args[0] == "offboard") { OffboardTests.Run(); Console.WriteLine(T.Passed + " passed, " + T.Failed + " failed"); return T.Failed == 0 ? 0 : 1; }
            if (args.Length > 0 && args[0] == "third") { ThirdPassTests.Run(); StorageReachTests.Run(); Console.WriteLine(T.Passed + " passed, " + T.Failed + " failed"); return T.Failed == 0 ? 0 : 1; }
            if (args.Length > 0 && args[0] == "mdmpack") { MdmPackTests.Run(); PolicyViceTests.Run(); DiagnosticsTests.Run(); DeviceLogTests.Run(); Console.WriteLine(T.Passed + " passed, " + T.Failed + " failed"); return T.Failed == 0 ? 0 : 1; }
            if (args.Length > 0 && args[0] == "setupflow") { SetupFlowTests.Run(); Console.WriteLine(T.Passed + " passed, " + T.Failed + " failed"); return T.Failed == 0 ? 0 : 1; }
            if (args.Length > 0 && args[0] == "naming") { NamingTests.Run(); SettingsTests.Run(); Console.WriteLine(T.Passed + " passed, " + T.Failed + " failed"); return T.Failed == 0 ? 0 : 1; }
            if (args.Length > 0 && args[0] == "parse") { ParseTests.Run(); ParserTests.Run(); LogTests.Run(); ZoneHistoryTests.Run(); EspStepTests.Run(); AutopilotTests.Run(); AppGroupTests.Run(); SccmRunTests.Run(); Console.WriteLine(T.Passed + " passed, " + T.Failed + " failed"); return T.Failed == 0 ? 0 : 1; }
            if (args.Length > 0 && args[0] == "layout") { NarrowTests.Run(); ThemeTests.Run(); LayoutTests.Run(); Console.WriteLine(T.Passed + " passed, " + T.Failed + " failed"); return T.Failed == 0 ? 0 : 1; }
            if (args.Length > 0 && args[0] == "security") { SecurityAuditTests.Run(); CustomerSetupTests.Run(); Console.WriteLine(T.Passed + " passed, " + T.Failed + " failed"); return T.Failed == 0 ? 0 : 1; }
            if (args.Length > 0 && args[0] == "publishaccess") { PublishAccessTests.Run(); Console.WriteLine(T.Passed + " passed, " + T.Failed + " failed"); return T.Failed == 0 ? 0 : 1; }
            if (args.Length > 0 && args[0] == "docs") { DocsTests.Run(); Console.WriteLine(T.Passed + " passed, " + T.Failed + " failed"); return T.Failed == 0 ? 0 : 1; }
            if (args.Length > 0 && args[0] == "expected") { ExpectedAppsTests.Run(); Console.WriteLine(T.Passed + " passed, " + T.Failed + " failed"); return T.Failed == 0 ? 0 : 1; }
            if (args.Length > 0 && args[0] == "privacy") { PrivacyTests.Run(); Console.WriteLine(T.Passed + " passed, " + T.Failed + " failed"); return T.Failed == 0 ? 0 : 1; }
            if (args.Length > 0 && args[0] == "v292") { RetentionTests.Run(); HistoryTests.Run(); HistoryFlagTests.Run(); CustomerTests.Run(); StoragePolicyTests.Run(); FleetTests.Run(); ReportTests.Run(); CustomerReportTests.Run(); DataExportTests.Run(); Console.WriteLine(T.Passed + " passed, " + T.Failed + " failed"); return T.Failed == 0 ? 0 : 1; }
            if (args.Length > 0 && args[0] == "v291") { AgentListFitTests.Run(); AgentNamesTests.Run(); LiveViewNamesTests.Run(); LiveNamesRefreshTests.Run(); Console.WriteLine(T.Passed + " passed, " + T.Failed + " failed"); return T.Failed == 0 ? 0 : 1; }
            if (args.Length > 0 && args[0] == "bench") { AgentBench.Run(); return 0; }
            if (args.Length > 0 && args[0] == "live")
            {
                LiveViewSummaryTests.WriteGolden = Array.IndexOf(args, "--write-golden") >= 0;
                LiveViewTests.Run();
                ReleaseVersionTests.Run();
                Console.WriteLine(T.Passed + " passed, " + T.Failed + " failed");
                return T.Failed == 0 ? 0 : 1;
            }
            if (args.Length > 0 && args[0] == "net") { UploadResilienceTests.Run(); LiveViewAgentTests.Run(); NetworkOutageTests.Run(); AgentAlertTests.Run(); ReceiverStoreTests.Run(); CustomerInstallTests.Run(); ShareStorageTests.Run(); InstallScriptSecurityTests.Run(); AgentUpdateTests.Run(); Console.WriteLine(T.Passed + " passed, " + T.Failed + " failed"); return T.Failed == 0 ? 0 : 1; }
            if (args.Length > 0 && args[0] == "vcard") { Vice.Shared.Tests.VersionCardTests.Run(T.Check); VersionHostTests.Run(); AppUpdateTests.Run(); Console.WriteLine(T.Passed + " passed, " + T.Failed + " failed"); return T.Failed == 0 ? 0 : 1; }
            if (args.Length > 0 && args[0] == "cadence") { AgentTests.Run(); AgentCadenceTests.Run(); Console.WriteLine(T.Passed + " passed, " + T.Failed + " failed"); return T.Failed == 0 ? 0 : 1; }
            if (args.Length > 0 && args[0] == "refresh") { RefreshTests.Run(); if (args.Length > 1) RefreshBench.Run(); Console.WriteLine(T.Passed + " passed, " + T.Failed + " failed"); return T.Failed == 0 ? 0 : 1; }
            LogTests.Run();
            SecurityAuditTests.Run();
            ParserTests.Run();
            ParseTests.Run();
            TrackerTests.Run();
            DemoTests.Run();
            RemoteTests.Run();
            IntuneNewsTests.Run();
            StorageReachTests.Run();
            OffboardTests.Run();
            AgentLifecycleTests.Run();
            SignInTextTests.Run();
            BrowserSignInTests.Run();
            SccmRunTests.Run();
            SccmResumeTests.Run();
            AgentTests.Run();
            AgentCadenceTests.Run();
            AgentSecurityTests.Run();
            NetworkOutageTests.Run();
            UploadResilienceTests.Run();
            SignInsTests.Run();
            SetupFlowTests.Run();
            CommandSearchTests.Run();
            NameCacheTests.Run();
            EspStepTests.Run();
            MdmTests.Run();
            GanttTests.Run();
            WhyTests.Run();
            ScriptRerunTests.Run();
            FleetTests.Run();
            AgentAlertTests.Run();
            MaskCorpusTests.Run();
            LogMaskTests.Run();
            Round3Tests.Run();
            Round4Tests.Run();
            CompareTests.Run();
            DeviceLogTests.Run();
            ReportTests.Run();
            ShareSecurityTests.Run();
            CustomerTests.Run();
            VaultCustomerTests.Run();
            VaultSetupTests.Run();
            VaultStorageTrustTests.Run();
            TsAgentTests.Run();
            IntuneLookupTests.Run();
            AutopilotTests.Run();
            MergeTests.Run();
            WallTests.Run();
            SccmSecurityTests.Run();
            WallTimeLeftTests.Run();
            AgentUpdateTests.Run();
            ReadinessTests.Run();
            ReferenceTests.Run();
            RestartDownloadTests.Run();
            ZoneHistoryTests.Run();
            CustomerCodeTests.Run();
            NamingTests.Run();
            DataExportTests.Run();
            SettingsTests.Run();
            ChangelogTests.Run();
            ShownPathTests.Run();
            ReleaseVersionTests.Run();
            CustomerSetupTests.Run();
            RetentionTests.Run();
            HistoryTests.Run();
            HistoryFlagTests.Run();
            AgentLifetimeTests.Run();
            AppGroupTests.Run();
            CustomerInstallTests.Run();
            ShareStorageTests.Run();
            InstallScriptSecurityTests.Run();
            AddCustomerTests.Run();
            AddCustomerGroupTests.Run();
            IntuneScriptCheckTests.Run();
            CustomerFlowTests.Run();
            StoragePolicyTests.Run();
            AppUpdateTests.Run();
            WelcomeTests.Run();
            ThemeTests.Run();
            LogViceJumpTests.Run();
            FeedbackTests.Run();
            OverviewTests.Run();
            SupportTests.Run();
            OffTimeTests.Run();
            DeviceTimeTests.Run();
            ServerEventTests.Run();
            LogViceGetTests.Run();
            PolicyViceTests.Run();
            UsageTests.Run();
            UpdateSafetyTests.Run();
            AgentVersionTests.Run();
            SetupNeedsTests.Run();
            AppRegistrationTests.Run();
            MailTests.Run();
            NarrowTests.Run();
            LayoutTests.Run();
            HeroTextTests.Run();
            RowFitTests.Run();
            SccmPlanTests.Run();
            DownloadTests.Run();
            TsAgentSetupTests.Run();
            CustomerFileTests.Run();
            PublishTargetTests.Run();
            UpdateLocationTests.Run();
            PublishAccessTests.Run();
            UpdateHardeningTests.Run();
            GetStartedTests.Run();
            CustomerStorageLinkTests.Run();
            EnrollmentAnchorTests.Run();
            DeploymentEstimateTests.Run();
            ExpectedAppsTests.Run();
            DetailTextTests.Run();
            PreflightTests.Run();
            CustomerReportTests.Run();
            AgentListFitTests.Run();
            AgentNamesTests.Run();
            LiveViewNamesTests.Run();
            LiveNamesRefreshTests.Run();
            DiagnosticsTests.Run();
            MdmPackTests.Run();
            LogSafetyTests.Run();
            ViewerInputTests.Run();
            DiagnosticsHardeningTests.Run();
            OnboardingSecurityTests.Run();
            CustomerSecurityTests.Run();
            GraphReadTests.Run();
            LaunchGuardTests.Run();
            BuildSecurityTests.Run();
            CrossFileSecurityTests.Run();
            SecondPassTests.Run();
            ThirdPassTests.Run();
            LiveViewTests.Run();
            FuzzTests.Run();
            SetupWizardTests.Run();
            HostedLaterTests.Run();
            FirstRunTests.Run();
            SetupCheckTests.Run();
            SetupCheckMoreTests.Run();
            IntuneStatusTests.Run();
            ReceiverStoreTests.Run();
            PrivacyTests.Run();
            RefreshTests.Run();
            NightTests.Run();
            FinalTests.Run();
            DocsTests.Run();
            ViewerSpeedTests.Run();
            V30Groups.RunAll();
            V301Groups.RunAll();
            V302Groups.RunAll();
            V304Groups.RunAll();
            V305Groups.RunAll();
            V306Groups.RunAll();
            V310Groups.RunAll();
            V311Groups.RunAll();
            V312MobileTests.Run();
            V314Groups.RunAll();
            V315Groups.RunAll();
            V316Groups.RunAll();
            Vice.Shared.Tests.VersionCardTests.Run(T.Check);
            VersionHostTests.Run();
            Console.WriteLine(T.Passed + " passed, " + T.Failed + " failed");
            return T.Failed == 0 ? 0 : 1;
        }
    }
}
