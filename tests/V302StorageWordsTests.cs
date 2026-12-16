namespace TrackVice.Tests
{
    using System;
    using System.IO;
    using System.Text.RegularExpressions;

    // 3.0.2, package C: the words for storage, links, diagnostics and settings.
    public static class V302StorageWordsTests
    {
        static readonly string[] Owned =
        {
            "UpdateLocations", "Ui.Publish", "Ui.UpdatePlaces", "PublishTarget", "PublishAccess", "StoragePolicy", "SetupCheck", "SetupCheckMore",
            "Ui.SetupCheck", "DiagnosticsRequest", "Ui.Diagnostics", "SettingsCatalog", "Ui.Settings", "Ui.V3Settings", "CustomerCards",
            "Ui.LiveViewCustomer", "Ui.LiveViewShare", "LiveViewText", "Ui.CustomerLink", "StorageSecurity", "Ui.YourStorage", "AppUpdate", "Ui.AppUpdate"
        };

        public static void Run()
        {
            Words();
            Scan();
            Settings();
        }

        static void Words()
        {
            string c = DiagnosticsSupport.WhatIsCollected();
            T.Check(!Regex.IsMatch(c, @"\d+\.\d+\.\d+") && !c.Contains("Agents from"), "v302 words: Collect diagnostics names no agent version");
            string open = PublishTarget.Decide("", "", false, "").Reason + " " + PublishTarget.Decide("", "", true, "").Reason;
            T.Check(!open.Contains("Hosted storage") && open.Contains("Set up a customer"), "v302 words: Publish names no Hosted storage where it is not set up");
        }

        static void Scan()
        {
            // No user-facing text with the old names in the files of this package. Comments and identifiers are left out.
            Regex old = new Regex("\"[^\"\\r\\n]*(Add customer|Add the customer|New agent links|Get diagnostics|slot A|slot B)[^\"\\r\\n]*\"");
            Regex bareNew = new Regex("\"New (agent )?links\"");
            foreach (string f in Owned)
            {
                string path = Path.Combine("src", f + ".cs");
                if (!File.Exists(path)) { T.Check(false, "v302 words: file is there " + path); continue; }
                int n = 0;
                foreach (string line in File.ReadAllLines(path))
                {
                    n++;
                    string t = line.TrimStart();
                    if (t.StartsWith("//", StringComparison.Ordinal)) continue;
                    int cut = line.IndexOf(" // ", StringComparison.Ordinal);
                    string code = cut > 0 ? line.Substring(0, cut) : line;
                    T.Check(!old.IsMatch(code), "v302 words: no old name in " + f + ".cs line " + n + ": " + code.Trim());
                    T.Check(!bareNew.IsMatch(code), "v302 words: no bare New links button in " + f + ".cs line " + n);
                    T.Check(!code.Contains("\"Hosted storage and agents") && !code.Contains("> Hosted storage and agents"), "v302 words: the Settings section is Agents and updates in " + f + ".cs line " + n);
                }
            }
        }

        static void Settings()
        {
            T.Eq("Agents and updates", SettingsCatalog.Page(SettingsCatalog.Storage).Title, "v302 words: the Settings section is Agents and updates");
            T.Check(SettingsCatalog.Find("agentupdate").Page == SettingsCatalog.Storage, "v302 words: Publish agent update is in that section");
            T.Check(!SettingsCatalog.IsHostedOnly("agentupdate") && SettingsCatalog.IsHostedOnly("yourstorage"), "v302 words: Hosted storage rows are hosted only, Publish agent update is not");
            string msg = UpdateLocations.Advice("x (HTTP 403)", new UpdateLocation { Account = "stcontosotv01", Container = "trackvice-agent" });
            T.Check(msg.Contains("Get the new links") && !msg.Contains("Hosted"), "v302 words: customer storage advice");
        }
    }
}
