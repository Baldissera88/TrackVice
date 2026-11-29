namespace TrackVice.Tests
{
    using System;
    using System.IO;

    // Checks of the final review of the release branch (tests/run.sh final runs only these and FirstRunTests).
    public static class FinalTests
    {
        public static void Run()
        {
            // The pages that send the admin to the one-device test of Status through Intune point at a section that is there.
            string without = File.ReadAllText(Path.Combine("docs", "WITHOUT-AZURE.md"));
            T.Check(without.Contains("\n### The test on one device\n"), "final: WITHOUT-AZURE.md has the section the Done page names");
            T.Check(StatusSetupRun.Next.Contains("Test with one device"), "final: Intune status says to test with one device first");
            T.Check(File.ReadAllText(Path.Combine("docs", "QUICKSTART.md")).Contains("WITHOUT-AZURE.md#the-test-on-one-device"), "final: QUICKSTART links the one-device test");
            // The setup steps of Status through Intune are numbered once each.
            T.Check(!without.Contains("2. **Sign in** to the customer's tenant.\n2."), "final: no step numbered twice in WITHOUT-AZURE.md");

            // Two receivers on one server name: the configuration for each is complete on its own (its own maps, zones and
            // log format), so the conflict is only the server name the UI and docs warn about.
            ReceiverLinks a = ReceiverLinks.Make("trackvice.example.com", "tv-alpha");
            ReceiverLinks b = ReceiverLinks.Make("trackvice.example.com", "tv-beta");
            string ca = a.Nginx("/srv/trackvice"), cb = b.Nginx("/srv/trackvice");
            T.Check(ca.Contains("$trackvice_role_tv_alpha") && cb.Contains("$trackvice_role_tv_beta") && !ca.Contains("tv_beta"), "final: receiver configurations do not share names");
            T.Check(!ca.Contains(b.UploadToken) && !ca.Contains(b.ViewerToken), "final: a configuration holds only its own tokens");
        }
    }
}
