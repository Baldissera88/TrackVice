namespace TrackVice.Tests
{
    using System;
    using System.IO;

    // 3.1.2: docs/PRIVACY.md and SECURITY.md name everything that is kept on the PC and say how it goes.
    public static class V312SecADocsTests
    {
        public static void Run()
        {
            string p = File.ReadAllText(Path.Combine("docs", "PRIVACY.md")), s = File.ReadAllText("SECURITY.md");
            foreach (LocalDataItem i in LocalData.Inventory("none")) T.Check(p.Contains("`" + i.Name), "privacy: " + i.Name + " is in the table");
            T.Check(p.Contains("| `OverviewLists` |") && p.Contains(OverviewListCache.MaxAge.Days + " days after it was last read") && p.Contains("up to 5,000 rows") && OverviewListCache.MaxRows == 5000, "privacy: the device lists, with the numbers of the code");
            T.Check(p.Contains("The Key Vault sign-in") && p.Contains("signs out of the Key Vault"), "privacy: the Key Vault sign-in");
            T.Check(p.Contains("pseudonymous"), "privacy: what the install ID is");
            T.Check(s.Contains("is never sent on") && s.Contains("never replaced and never called good") && s.Contains("asks for consent only"), "security: redirects, the page and the consent link");
            T.Check(!File.ReadAllText(Path.Combine("docs", "TROUBLESHOOTING.md")).Contains("It holds no phone, user, id or token"), "help: no promise about Graph's own words");
        }
    }
}
