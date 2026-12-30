namespace TrackVice.Tests
{
    using System;
    using System.Globalization;
    using System.IO;
    using System.Reflection;

    // 3.1.6: the build day comes from the build, and the live view page of 3.1.5 is a known one.
    public static class V316StabBuildTests
    {
        public static void Run()
        {
            T.Check(LiveViewPage.IsReleased("3.1.5", "6637eeaefc4de3148ec4cd80a4b7febcfd03e5d6b7ca4d2f2ee264532cb534f8"), "live page: the page 3.1.5 was released with is known");
            T.Check(!LiveViewPage.IsReleased("3.1.5", "1f2a5fbaf89d359cef0449c6b0bdf403fa3f98d0ae7c35c493136b43ebaba052"), "live page: the page of 3.1.4 is not the one of 3.1.5");
            T.Check(LiveViewPage.IsReleased("3.1.4", "1f2a5fbaf89d359cef0449c6b0bdf403fa3f98d0ae7c35c493136b43ebaba052"), "live page: 3.1.4 is still known");

            string program = File.ReadAllText(Path.Combine("src", "Program.cs"));
            T.Check(program.Contains("public static readonly string BuildDate = BuildInfo.DateOf(typeof(Program).Assembly);"), "build date: read from the exe");
            T.Check(!System.Text.RegularExpressions.Regex.IsMatch(program, "BuildDate = \"[0-9]"), "build date: no fixed day in the source");
            string sh = File.ReadAllText("build.sh"), ps = File.ReadAllText("build.ps1");
            T.Check(sh.Contains("AssemblyMetadata(\"BuildDate\", \"%s\")") && sh.Contains("date -u '+%-d %B %Y'") && sh.Contains("SRC=\"$SRC out/BuildDate.cs\""), "build date: build.sh writes the day of the build into the exe");
            T.Check(ps.Contains("AssemblyMetadata(\"BuildDate\", \"' + $buildDate + '\")") && ps.Contains("[DateTime]::UtcNow.ToString('d MMMM yyyy', [Globalization.CultureInfo]::InvariantCulture)") && ps.Contains("$sources += 'out\\BuildDate.cs'"), "build date: build.ps1 does the same");
            T.Check(BuildInfo.IsDate("30 December 2026") && BuildInfo.IsDate("1 January 2027") && !BuildInfo.IsDate("") && !BuildInfo.IsDate("30/12/2026") && !BuildInfo.IsDate("23 November 2025"), "build date: only a day in the form the pages show");
            // The test build has no day in it: the day its file was written stands in.
            string own = BuildInfo.DateOf(typeof(V316StabBuildTests).Assembly);
            T.Check(BuildInfo.IsDate(own), "build date: without the build's day, the day the file was written (" + own + ")");
            // R4-19: the small file that says which version to fetch has 30 seconds, so a firewall that drops traffic
            // holds the script for minutes less. The exe keeps the default: a slow line needs longer for it.
            string script = File.ReadAllText(Path.Combine("agent", "Install-TrackViceAgent.ps1"));
            string line = "-Name 'agent/latest.json' -Action { Invoke-WebRequest -Uri $storageLink -OutFile $json -UseBasicParsing -TimeoutSec 30 }";
            T.Check(script.Contains(line) && AgentScriptTemplate.Text.Contains(line), "install script: latest.json is given 30 seconds, in the script and in the one TrackVice makes");
            T.Check(script.Contains("-Name $blob -Action { Invoke-WebRequest -Uri $blobLink -OutFile $exe -UseBasicParsing }"), "install script: the exe keeps its time");
            if (File.Exists("TrackVice.exe"))
            {
                string d = BuildInfo.DateOf(Assembly.ReflectionOnlyLoadFrom(Path.GetFullPath("TrackVice.exe")));
                DateTime t;
                T.Check(DateTime.TryParseExact(d, BuildInfo.Format, CultureInfo.InvariantCulture, DateTimeStyles.None, out t) && Math.Abs((DateTime.UtcNow.Date - t).TotalDays) <= 400 && d != "23 November 2026", "build date: the built exe says a day of its own (" + d + ")");
            }
        }
    }
}
