namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;

    // The Storage step of Set up a customer in one sentence: what pressing Set up storage makes. The settings behind it
    // (subscription, names, region, how long data is kept) are under Change, as they were.
    public static class StorageSummary
    {
        public const string ChangeButton = "Change\u2026", DoneButton = "Done";
        public const string MakeTitle = "This will be made", UseTitle = "This will be used";

        static readonly string[][] Regions =
        {
            new string[] { "westeurope", "West Europe" }, new string[] { "northeurope", "North Europe" },
            new string[] { "swedencentral", "Sweden Central" }, new string[] { "norwayeast", "Norway East" },
            new string[] { "germanywestcentral", "Germany West Central" }, new string[] { "francecentral", "France Central" },
            new string[] { "uksouth", "UK South" }, new string[] { "ukwest", "UK West" },
            new string[] { "switzerlandnorth", "Switzerland North" }, new string[] { "italynorth", "Italy North" },
            new string[] { "polandcentral", "Poland Central" }, new string[] { "spaincentral", "Spain Central" },
            new string[] { "eastus", "East US" }, new string[] { "eastus2", "East US 2" }, new string[] { "centralus", "Central US" },
            new string[] { "westus", "West US" }, new string[] { "westus2", "West US 2" }, new string[] { "westus3", "West US 3" },
            new string[] { "canadacentral", "Canada Central" }, new string[] { "australiaeast", "Australia East" },
            new string[] { "southeastasia", "Southeast Asia" }, new string[] { "japaneast", "Japan East" },
        };

        // "West Europe" for westeurope. A region that is not in the list is shown as Azure writes it.
        public static string RegionName(string region)
        {
            string r = (region ?? "").Trim().ToLowerInvariant().Replace(" ", "");
            foreach (string[] k in Regions) if (k[0] == r) return k[1];
            return (region ?? "").Trim();
        }

        public static string Title(StoragePlan p)
        {
            return p != null && p.Existing != null ? UseTitle : MakeTitle;
        }

        // "In Azure, West Europe: the storage account stcontosotv01 in the resource group rg-trackvice-contoso-weu,
        // subscription Contoso Production. Uploads are deleted after 30 days; the small summaries for reports after 13 months."
        // Only what the plan holds: nothing here is read again or checked.
        public static string Sentence(StoragePlan p)
        {
            if (p == null) return "";
            string sub = p.Subscription != null && !string.IsNullOrEmpty(p.Subscription.Name) ? ", subscription " + p.Subscription.Name : "";
            string kept = " Uploads are deleted after " + Retention.Days(p.RetentionDays) + "; the small summaries for reports after 13 months.";
            if (p.Existing != null)
            {
                string group = string.IsNullOrEmpty(p.ResourceGroup) ? "" : " in the resource group " + p.ResourceGroup;
                return "In Azure: the storage account " + p.Existing.Name + group + sub + ". It is there already, and its settings are kept." + kept;
            }
            string region = RegionName(p.Region);
            string where = region.Length > 0 ? "In Azure, " + region + ": " : "In Azure: ";
            return where + "the storage account " + p.AccountName + " in the resource group " + p.ResourceGroup + (p.NewGroup ? " (new)" : "") + sub + "." + kept;
        }

        // The page shows the one sentence unless Change was pressed, or a name must be changed before anything can be made:
        // then the settings are open, so the problem and its box are in view.
        public static bool Folded(StoragePlan p, bool changing)
        {
            if (p == null || changing) return false;
            if (p.Existing == null && p.Names != null && p.Names.Problem() != null) return false;
            return true;
        }
    }
}
