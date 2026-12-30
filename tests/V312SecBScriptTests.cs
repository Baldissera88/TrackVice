namespace TrackVice.Tests
{
    using System;
    using System.IO;
    using System.Text.RegularExpressions;

    // 3.1.2: New-TrackViceCustomer.ps1 signs its links with access policies as TrackVice does, and the documentation says
    // where a customer code can be read.
    public static class V312SecBScriptTests
    {
        public static void Run()
        {
            string ps = File.ReadAllText(Path.Combine("agent", "New-TrackViceCustomer.ps1"));
            MatchCollection sas = Regex.Matches(ps, "= New-AzStorage(Container|Blob)SASToken [^\r\n]*");
            T.Eq(4, sas.Count, "script links: four links");
            foreach (Match m in sas) T.Check(m.Value.Contains(" -Policy $") && !m.Value.Contains("-Permission") && !m.Value.Contains("Time"), "script links: signed with a policy: " + m.Value);
            string splat = Regex.Match(ps, "\\$sas = @\\{[^}]*\\}").Value;
            T.Check(splat.Contains("HttpsOnly") && !splat.Contains("Time"), "script links: https only, and no end of their own");
            T.Check(ps.Contains("-Name '" + CustomerAccess.Upload + "', '" + CustomerAccess.Viewer + "' -Permission '" + CustomerAccess.UploadPerms + "', '" + CustomerAccess.ViewerPerms + "'"), "script links: the names and rights TrackVice uses on trackvice");
            T.Check(ps.Contains("-Name '" + AgentAccess.Read + "', '" + AgentAccess.Publish + "' -Permission '" + AgentAccess.ReadPerms + "', '" + AgentAccess.PublishPerms + "'"), "script links: and on trackvice-agent");
            T.Check(!ps.Contains("Remove-AzStorageContainerStoredAccessPolicy") && !ps.Contains("Set-AzStorageContainerStoredAccessPolicy"), "script links: policies in use are not removed or changed");
            T.Check(ps.Contains("'-' + ($last + 1)"), "script links: new policies get the next number");
            T.Check(ps.Contains("$end = [datetime]::MaxValue") && ps.Contains("LinksExpire    = $expiry"), "script links: links signed again show the end of their policies");
            int depth = 0;
            bool bad = false;
            foreach (char c in ps) { if (c == '{') depth++; else if (c == '}') { depth--; bad |= depth < 0; } }
            T.Check(depth == 0 && !bad, "script links: the braces are in pairs");
            T.Check(!Regex.IsMatch(ps, "\\?\\?|\\?\\.|&&|\\|\\|| \\? "), "script links: nothing Windows PowerShell 5.1 does not know");

            string sec = File.ReadAllText("SECURITY.md"), agent = File.ReadAllText(Path.Combine("docs", "AGENT.md"));
            T.Check(sec.Contains("can end up in the PowerShell event log") && sec.Contains("Intune Management Extension log") && sec.Contains("It cannot read or list sessions") && sec.Contains("/customer-file"), "docs: SECURITY.md says where a code can be read, what it gives and what to do");
            T.Check(agent.Contains("| Install command | `TrackVice.exe /agent-install /customer-file Contoso.customer`") && agent.Contains("**Customer code\u2026 > Make new links** stops"), "docs: the Win32 app takes the code from a file");
            T.Check(!sec.Contains("Downloads are checked against a signed manifest (agents) or"), "docs: SECURITY.md does not say every download is checked against a signed manifest");
        }
    }
}
