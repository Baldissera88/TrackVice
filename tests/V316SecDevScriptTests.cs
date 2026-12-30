namespace TrackVice.Tests
{
    using System;
    using System.IO;
    using System.Text.RegularExpressions;

    // 3.1.6, the install scripts: a first install takes no agent older than 3.1.6 from a signed latest.json, the size is
    // asked for before the download, and a folder that ends with a backslash does not break its argument.
    public static class V316SecDevScriptTests
    {
        public static void Run()
        {
            string main = Script("Install-TrackViceAgent.ps1"), links = Script("Install-TrackViceAgent-Links.ps1"), share = Script("Install-TrackViceAgent-Share.ps1");

            // The lowest version.
            Match floor = Regex.Match(main, @"(?m)^\$MinVersion = '([^']+)'$");
            T.Check(floor.Success && SemVer.IsValid(floor.Groups[1].Value), "lowest version: the script names the oldest agent it installs");
            T.Eq("3.1.6", floor.Groups[1].Value, "lowest version: 3.1.6, the first agent that asks GitHub for nothing by default");
            int signed = main.IndexOf("agent/latest.json is not signed with the update signature in the customer code", StringComparison.Ordinal);
            int older = main.IndexOf("if ((Get-VersionNumber $version) -lt (Get-VersionNumber $MinVersion)) {", StringComparison.Ordinal);
            int download = main.IndexOf("Invoke-WithRetry -HostName $storageHost -Path $exe -Name $blob", StringComparison.Ordinal);
            T.Check(signed > 0 && older > signed && download > older, "lowest version: checked after the signature and before anything of the agent is downloaded");
            T.Check(main.Contains("and this script installs no agent older than $MinVersion. It is refused. Run Update the agents in TrackVice (Customers > More)"), "lowest version: the message says what to do");
            T.Check(Regex.IsMatch(main, @"function Get-VersionNumber \{\s*param\(\[string\]\$Text\)\s*\$number = \$Text\.Split\('-'\)\[0\]\s*while \(\$number\.Split\('\.'\)\.Count -lt 4\) \{\s*\$number \+= '\.0'\s*\}\s*return \[version\]\$number\s*\}"), "lowest version: versions are compared as numbers, part by part, not as text");
            T.Check(!links.Contains("$MinVersion") && !share.Contains("$MinVersion"), "lowest version: the scripts that pin the SHA-256 of one TrackVice.exe need none");

            // The size first.
            int head = main.IndexOf("Invoke-WebRequest -Uri $blobLink -Method Head -UseBasicParsing", StringComparison.Ordinal);
            int refuse = main.IndexOf("if ($announced -ge 0 -and $announced -ne $size) {", StringComparison.Ordinal);
            T.Check(head > older && refuse > head && download > refuse, "size first: the storage is asked for the size, and a file of another size is refused before the download");
            T.Check(main.Contains("$announced = -1") && Regex.IsMatch(main, @"catch \{\s*\$announced = -1\s*\}"), "size first: a storage or proxy that does not answer the question changes nothing: the file is checked after the download as before");
            T.Check(main.Contains("if ($length -ne $size -or $hash -ne $sha256) {"), "size first: the size and the SHA-256 of the downloaded file are still checked");

            // A folder that ends with a backslash.
            T.Check(share.Contains("$Upload = ([string]$Upload).Trim().TrimEnd('\\')") && share.Contains("$UpdateLink = ([string]$UpdateLink).Trim().TrimEnd('\\')"), "backslash: the share script takes the last backslash off the folders it puts in quotes");
            T.Check(links.Contains("$UpdateLink = ([string]$UpdateLink).Trim().TrimEnd('\\')"), "backslash: and so does the links script for a folder in $UpdateLink");
            int trim = share.IndexOf("$Upload = ([string]$Upload).Trim().TrimEnd('\\')", StringComparison.Ordinal);
            int used = share.IndexOf("'/upload', \"`\"$Upload`\"\"", StringComparison.Ordinal);
            T.Check(trim > 0 && used > trim, "backslash: before the folder is used");
            // What TrackVice does with the same value for the task sequence agent.
            T.Check(share.IndexOf("(Get-Place $Upload)", StringComparison.Ordinal) < 0 || share.IndexOf("(Get-Place $Upload)", StringComparison.Ordinal) > trim, "backslash: and before it is compared with an installed agent's");

            // Each script is still the one inside TrackVice.
            T.Check(AgentScriptTemplate.Text.Replace("\r\n", "\n") == main && AgentScriptTemplate.Links.Replace("\r\n", "\n") == links && AgentScriptTemplate.Share.Replace("\r\n", "\n") == share, "the copies inside TrackVice are the same as the files");
            foreach (string s in new string[] { main, links, share })
            {
                int open = 0;
                foreach (char c in s) { if (c == '{') open++; else if (c == '}') open--; }
                T.Eq(0, open, "every { has its }");
            }
        }

        static string Script(string name)
        {
            return File.ReadAllText(Path.Combine("agent", name)).Replace("\r\n", "\n").TrimStart('\uFEFF');
        }
    }
}
