namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;

    // The made-up task sequence of the SCCM demo, as the Sequence property of its package holds it.
    public sealed partial class DemoSccm : ISccmGet
    {
        public const string PackageId = "P0100231";

        public const string SequenceXml =
            "<sequence version=\"3.00\">" +
            "<group name=\"Prepare disk\" description=\"\">" +
            "<step type=\"SMS_TaskSequence_PartitionDiskAction\" name=\"Partition Disk 0 - UEFI\" description=\"\" runIn=\"WinPE\" successCodeList=\"0 3010\" retryCount=\"0\"><action>TSDiskPart.exe</action></step>" +
            "</group>" +
            "<group name=\"Install Windows\" description=\"\">" +
            "<step type=\"SMS_TaskSequence_ApplyOperatingSystemAction\" name=\"Apply Operating System\" description=\"\" runIn=\"WinPE\" successCodeList=\"0 3010\" retryCount=\"0\"></step>" +
            "<step type=\"SMS_TaskSequence_ApplyWindowsSettingsAction\" name=\"Apply Windows Settings\" description=\"\" runIn=\"WinPE\" successCodeList=\"0 3010\" retryCount=\"0\"></step>" +
            "<step type=\"SMS_TaskSequence_ApplyDriverPackageAction\" name=\"Apply Device Drivers - Dell Latitude 7450\" description=\"\" runIn=\"WinPE\" successCodeList=\"0 3010\" retryCount=\"0\"><condition><expression type=\"SMS_TaskSequence_WMIConditionExpression\"/></condition></step>" +
            "<step type=\"SMS_TaskSequence_SetupWindowsAndSMSAction\" name=\"Setup Windows and Configuration Manager\" description=\"\" runIn=\"WinPE\" successCodeList=\"0 3010\" retryCount=\"0\"></step>" +
            "</group>" +
            "<group name=\"Applications\" description=\"\">" +
            "<step type=\"SMS_TaskSequence_InstallApplicationAction\" name=\"Install Microsoft 365 Apps\" description=\"\" runIn=\"FullOS\" successCodeList=\"0 3010\" retryCount=\"2\"><defaultVarList><variable name=\"ApplicationName\" property=\"ApplicationName\">Microsoft 365 Apps</variable></defaultVarList></step>" +
            "<step type=\"SMS_TaskSequence_RunCommandLineAction\" name=\"Install Language Pack da-DK\" description=\"\" runIn=\"FullOS\" successCodeList=\"0 3010\" retryCount=\"0\"><action>lpksetup.exe /i da-DK</action></step>" +
            "<step type=\"SMS_TaskSequence_RunCommandLineAction\" name=\"Install Language Pack fr-FR\" description=\"\" runIn=\"FullOS\" successCodeList=\"0 3010\" retryCount=\"0\"><action>lpksetup.exe /i fr-FR</action><condition><expression type=\"SMS_TaskSequence_VariableConditionExpression\"/></condition></step>" +
            "<step type=\"SMS_TaskSequence_InstallApplicationAction\" name=\"Install Applications\" description=\"\" runIn=\"FullOS\" successCodeList=\"0 3010\" retryCount=\"2\"><defaultVarList><variable name=\"BaseVariableName\" property=\"BaseVariableName\">APP</variable><variable name=\"ContinueOnInstallError\" property=\"ContinueOnInstallError\">true</variable></defaultVarList></step>" +
            "<step type=\"SMS_TaskSequence_InstallApplicationAction\" name=\"Install Teams classic\" description=\"\" disable=\"true\" runIn=\"FullOS\" successCodeList=\"0 3010\" retryCount=\"2\"></step>" +
            "</group>" +
            "<group name=\"Updates\" description=\"\">" +
            "<step type=\"SMS_TaskSequence_InstallUpdateAction\" name=\"Install Software Updates\" description=\"\" runIn=\"FullOS\" successCodeList=\"0 3010\" retryCount=\"0\"></step>" +
            "<step type=\"SMS_TaskSequence_RebootAction\" name=\"Restart Computer\" description=\"\" runIn=\"FullOS\" successCodeList=\"0 3010\" retryCount=\"0\"></step>" +
            "</group>" +
            "<group name=\"Finish\" description=\"\">" +
            "<step type=\"SMS_TaskSequence_EnableBitLockerAction\" name=\"Enable BitLocker\" description=\"\" runIn=\"FullOS\" successCodeList=\"0 3010\" retryCount=\"0\"></step>" +
            "<step type=\"SMS_TaskSequence_RunCommandLineAction\" name=\"Remove temporary files\" description=\"\" runIn=\"FullOS\" successCodeList=\"0 3010\" retryCount=\"0\" continueOnError=\"true\"><action>cmd /c rd /s /q C:\\Temp\\Setup</action></step>" +
            "</group>" +
            "</sequence>";

        public Dictionary<string, object> GetInstance(string className, string keyName, string keyValue)
        {
            if (className != "SMS_TaskSequencePackage") return null;
            bool big = longRun && keyValue == LongPackageId;
            if (!big && keyValue != PackageId) return null;
            Dictionary<string, object> r = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            r["PackageID"] = big ? LongPackageId : PackageId;
            r["Name"] = big ? LongName : "Windows 11 24H2 Standard";
            r["Sequence"] = big ? LongSequenceXml() : SequenceXml;
            return r;
        }

        // ---------- a long task sequence in the middle of its run ----------

        // A made-up task sequence of 45 steps in 13 groups, three levels deep, with steps that are switched off, steps whose
        // condition is false and a group that is skipped as a whole. One line per node: "g|name" opens a group, "e" closes
        // it, "s|name|minutes|flags" is a step. Flags: c the condition is false (the step reports that it was skipped),
        // q no report at all (its group was skipped), d switched off in the task sequence, v installs from the variable
        // list APP, r the device restarts after it.
        public const string LongPackageId = "P0100260", LongDeployment = "P0120011", LongName = "Windows 11 24H2 Field laptops", LongDevice = "CONTOSO-LT0530";
        public const long LongResource = 16777320;
        // The step the picture shows as the one that probably runs: the run is this far when the demo opens.
        public const string LongNow = "Install Language Pack da-DK";

        public static readonly string[] LongPlan =
        {
            "g|Prepare Computer System",
            "s|Check Readiness|0.2",
            "s|Set Dynamic Variables|0.1",
            "s|Set Computer Name|0.1",
            "g|Modern BIOS Management",
            "s|Check BIOS Version|0.2",
            "g|Update BIOS",
            "s|Flash BIOS - Dell|2.6",
            "s|Flash BIOS - HP|0|c",
            "s|Flash BIOS - Lenovo|0|c",
            "e",
            "s|Restart Computer after BIOS update|1.8|r",
            "e",
            "s|Partition Disk 0 - UEFI|0.5",
            "s|Pre-provision BitLocker|0.3",
            "e",
            "g|Install Operating System",
            "s|Apply Operating System|7.4",
            "s|Apply Windows Settings|0.2",
            "s|Apply Network Settings|0.1",
            "g|Drivers",
            "s|Dynamically Apply Drivers|3.1",
            "s|Apply Driver Package - Dell Latitude 7450|0|c",
            "s|Apply Driver Package - HP EliteBook 840|0|c",
            "s|Apply Driver Package - Lenovo ThinkPad T14|0|c",
            "e",
            "s|Setup Windows and Configuration Manager|8.2|r",
            "e",
            "g|Configure Windows",
            "s|Set Time Zone and Region|0.2",
            "s|Install Language Pack da-DK|1.4",
            "s|Install Language Pack sv-SE|0|c",
            "s|Enable .NET Framework 3.5|0.9",
            "s|Remove Built-in Apps|1.1",
            "s|Apply Start Layout|0.2",
            "s|Copy Legacy Wallpaper|0|d",
            "e",
            "g|Install Applications",
            "s|Install Microsoft 365 Apps|11.6",
            "s|Install Applications|9.8|v",
            "s|Install Fabrikam VPN Client|1.3",
            "s|Install Teams classic|0|d",
            "g|Role Applications",
            "g|Sales",
            "s|Install Contoso CRM Client|0|q",
            "s|Install Contoso Quote Tool|0|q",
            "e",
            "g|Engineering",
            "s|Install Contoso Design Suite|6.4",
            "s|Install Fabrikam CAD Viewer|2.2",
            "e",
            "e",
            "e",
            "g|Install Software Updates",
            "s|Scan for Updates|1.2",
            "s|Install Software Updates|14.5",
            "s|Restart Computer|3.2|r",
            "s|Install Software Updates - second pass|4.1",
            "e",
            "g|Security",
            "s|Enable BitLocker|0.6",
            "s|Escrow Recovery Key|0.2",
            "s|Configure Local Administrator Password|0.3",
            "s|Join Wired 802.1X Network|0|c",
            "e",
            "g|Finalize",
            "s|Set Registered Owner|0.1",
            "s|Run Inventory Cycle|0.4",
            "s|Remove Temporary Files|0.2",
            "s|Write Deployment Tattoo|0.1",
            "e",
        };

        static readonly string[][] LongApps =
        {
            new string[] { "7-Zip 24.08 (x64)", "ScopeId_7E3A/Application_5a6b7c8d-0001-4a1b-9c2d-3e4f5a6b7c81", "0.9" },
            new string[] { "Notepad++ 8.7 (x64)", "ScopeId_7E3A/Application_5a6b7c8d-0002-4a1b-9c2d-3e4f5a6b7c82", "1.6" },
            new string[] { "Contoso Intranet Shortcuts", "ScopeId_7E3A/Application_5a6b7c8d-0003-4a1b-9c2d-3e4f5a6b7c83", "0.7" },
            new string[] { "Fabrikam PDF Tools", "ScopeId_7E3A/Application_5a6b7c8d-0004-4a1b-9c2d-3e4f5a6b7c84", "4.3" },
        };

        static string Flags(string[] p)
        {
            return p.Length > 3 ? p[3] : "";
        }

        static string XmlText(string s)
        {
            return s.Replace("&", "&amp;").Replace("\"", "&quot;").Replace("<", "&lt;").Replace(">", "&gt;");
        }

        // The Sequence property of the long task sequence, made from LongPlan.
        public static string LongSequenceXml()
        {
            System.Text.StringBuilder b = new System.Text.StringBuilder("<sequence version=\"3.00\">");
            foreach (string line in LongPlan)
            {
                string[] p = line.Split('|');
                if (p[0] == "e") { b.Append("</group>"); continue; }
                if (p[0] == "g")
                {
                    b.Append("<group name=\"").Append(XmlText(p[1])).Append("\" description=\"\">");
                    if (p[1] == "Sales") b.Append("<condition><expression type=\"SMS_TaskSequence_VariableConditionExpression\"/></condition>");
                    continue;
                }
                string f = Flags(p);
                bool list = f.Contains("v");
                string type = list || p[1].StartsWith("Install ", StringComparison.Ordinal) && !p[1].Contains("Language") && !p[1].Contains("Updates") ? "SMS_TaskSequence_InstallApplicationAction" : "SMS_TaskSequence_RunCommandLineAction";
                b.Append("<step type=\"").Append(type).Append("\" name=\"").Append(XmlText(p[1])).Append("\" description=\"\"");
                if (f.Contains("d")) b.Append(" disable=\"true\"");
                b.Append(" successCodeList=\"0 3010\" retryCount=\"0\">");
                if (list) b.Append("<defaultVarList><variable name=\"BaseVariableName\" property=\"BaseVariableName\">APP</variable></defaultVarList>");
                if (f.Contains("c")) b.Append("<condition><expression type=\"SMS_TaskSequence_WMIConditionExpression\"/></condition>");
                b.Append("</step>");
            }
            return b.Append("</sequence>").ToString();
        }

        // Minutes from the start of the long run to the middle of the step LongNow.
        static double LongStartAgo()
        {
            double sum = 0;
            foreach (string line in LongPlan)
            {
                string[] p = line.Split('|');
                if (p[0] != "s") continue;
                double min = double.Parse(p[2], CultureInfo.InvariantCulture);
                if (p[1] == LongNow) return sum + 0.4;
                sum += min;
            }
            return sum;
        }

        // The status messages of the long run. Step is the place of the step among all groups and steps, as the site counts.
        void RunLong()
        {
            DateTime t = t0.AddMinutes(-LongStartAgo());
            Row(LongResource, LongDeployment, LongPackageId, t, 11140, "The task sequence execution engine started execution of a task sequence.", "", 0, "", 0, null);
            List<string> open = new List<string>();
            int index = 0;
            foreach (string line in LongPlan)
            {
                string[] p = line.Split('|');
                if (p[0] == "e") { open.RemoveAt(open.Count - 1); continue; }
                index++;
                if (p[0] == "g") { open.Add(p[1]); continue; }
                string f = Flags(p), group = open.Count > 0 ? open[open.Count - 1] : "";
                if (f.Contains("d") || f.Contains("q")) continue;
                if (f.Contains("c"))
                {
                    Row(LongResource, LongDeployment, LongPackageId, t, 11130, "The task sequence execution engine skipped the action because the condition was evaluated to be false.", p[1], index, group, 0, null);
                    continue;
                }
                double min = double.Parse(p[2], CultureInfo.InvariantCulture);
                if (f.Contains("v"))
                {
                    DateTime at = t;
                    foreach (string[] app in LongApps)
                    {
                        at = at.AddMinutes(double.Parse(app[2], CultureInfo.InvariantCulture));
                        Row(LongResource, LongDeployment, LongPackageId, at, 11904, "The task sequence execution engine installed application from TS variable list.", p[1], 0, "", 0, app[0] + " (" + app[1] + ")");
                    }
                }
                t = t.AddMinutes(min);
                Row(LongResource, LongDeployment, LongPackageId, t, 11134, "The task sequence execution engine successfully completed an action.", p[1], index, group, 0, null);
                if (f.Contains("r")) Row(LongResource, LongDeployment, LongPackageId, t.AddSeconds(5), 11144, "The task sequence execution engine performed a reboot.", "", 0, "", 0, null);
            }
            Row(LongResource, LongDeployment, LongPackageId, t.AddSeconds(4), 11143, "The task sequence execution engine successfully completed the task sequence.", "", 0, "", 0, null);
        }
    }
}
