namespace TrackVice.Tests
{
    using System.IO;
    using System.Text.RegularExpressions;

    // The live view page version is the TrackVice version, in the app, in contract.json and in the built page.
    public static class ReleaseVersionTests
    {
        public static void Run()
        {
            string asm = Regex.Match(File.ReadAllText(Path.Combine("src", "AssemblyInfo.cs")), "AssemblyInformationalVersion\\(\"([^\"]+)\"\\)").Groups[1].Value;
            T.Eq(asm, LiveViewContract.PageVersion, "release: PageVersion is the assembly version");
            string contract = Regex.Match(File.ReadAllText(Path.Combine(Path.Combine("live", "contract"), "contract.json")), "\"pageVersion\": *\"([^\"]+)\"").Groups[1].Value;
            T.Eq(asm, contract, "release: contract.json pageVersion is the assembly version");
            string page = Path.Combine("live", "TrackVice.live.html");
            if (File.Exists(page)) T.Eq(asm, Regex.Match(File.ReadAllText(page), "\"pageVersion\":\"([^\"]+)\"").Groups[1].Value, "release: the built page has the assembly version");
        }
    }
}
