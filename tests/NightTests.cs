namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Text;

    // The seams between the night's four branches: what each new reader takes in, what each new writer puts out, and the
    // rules that hold across them.
    public static partial class NightTests
    {
        public static void Run()
        {
            FuzzFinds();
            Segments();
        }

        // One rule for every ID put into a Graph or ARM path, in the new code too.
        static void Segments()
        {
            foreach (string bad in new string[] { "..", ".", "", " ", "\uD800x", new string('a', 1025) })
            {
                string v = bad;
                T.Check(IntuneStatusReader.StatesUrl(v).IndexOf("/" + GraphLinks.NotAnId + "/", StringComparison.Ordinal) > 0, "night: a status ID that climbs or breaks the link is not put in it");
                T.Check(ExpectedIntune.DeviceUrl(v).IndexOf("/managedDevices/" + GraphLinks.NotAnId, StringComparison.Ordinal) > 0, "night: a device ID from a session is checked as a segment");
                bool threw = false;
                try { IntuneScripts.Segment(v); }
                catch (SetupException) { threw = true; }
                T.Check(threw, "night: a write with such an ID stops");
            }
            T.Eq(GraphLinks.Segment("a/b c"), IntuneScripts.Segment("a/b c"), "night: both segment helpers give the same text");
        }

        // Found by running the fuzz targets with other seeds after the merge.
        static void FuzzFinds()
        {
            // A CMTrace time with the smallest bias there is: Math.Abs threw and stopped the reading of the log.
            T.Check(CmLog.Time("11-28-2026", "08:00:00.000-2147483648", TimeZoneInfo.Utc) == null, "night: a bias of int.MinValue is no time, not an exception");
            T.Check(CmLog.Time("11-28-2026", "08:00:00.000+060", TimeZoneInfo.Utc) != null, "night: a normal bias still reads");

            // A receiver link is taken only in its plain form: the text before "?" becomes the address of every file.
            string tok = new string('A', 43);
            T.Check(ReceiverStore.LinkProblem("https://receiver.contoso.com/contoso-tv?tvr=1&sig=" + tok) == null, "night: a plain receiver link is taken");
            T.Check(ReceiverStore.LinkProblem("https://receiver.contoso.com:8443/contoso-tv/?tvr=1&sig=" + tok) == null, "night: a port and a closing slash are fine");
            foreach (string bad in new string[] {
                "https://receiver.contoso.com/\\contoso-tv?tvr=1&sig=", "https://receiver.contoso.com////contoso-tv?tvr=1&sig=",
                "https://receiver.contoso.com/\u0000contoso-tv?tvr=1&sig=", "https://re\u0011ceiver.contoso.com/contoso-tv?tvr=1&sig=",
                "https://receiver.contosoé.com/contoso-tv?tvr=1&sig=", "https://receiver.contoso.com/contoso%2Dtv?tvr=1&sig=",
                "https://receiver.contoso.com/a/contoso-tv?tvr=1&sig=", "https://-receiver.contoso.com/contoso-tv?tvr=1&sig=" })
                T.Check(ReceiverStore.LinkProblem(bad + tok) != null, "night: a receiver link that is not plain is refused: " + bad);

            // Release files: this repository in its own spelling and a plain tag.
            string json = "\"browser_download_url\":\"https://github.com/Baldissera88/TrackVice/releases/download/v2.2.0/TrackVice.msi\"";
            T.Check(GitHubFiles.Assets(json, AppUpdate.Repo, new string[] { "TrackVice.msi" }).Count == 1, "night: a normal release asset is found");
            foreach (string tag in new string[] { "v..220", "..", "v2%2F", "v2 x", "-v2" })
                T.Check(GitHubFiles.Assets(json.Replace("v2.2.0", tag), AppUpdate.Repo, new string[] { "TrackVice.msi" }).Count == 0, "night: a release asset under tag " + tag + " is refused");
            T.Check(GitHubFiles.Assets(json.Replace("Baldissera88/TrackVice", "baldissera88/trackvice"), AppUpdate.Repo, new string[] { "TrackVice.msi" }).Count == 0, "night: another spelling of the repository is refused");
            T.Check(!GitHubFiles.AllowedUrl("https://-1e309x.githubusercontent.com/a"), "night: a host that is not a DNS name is not GitHub");
            T.Check(GitHubFiles.AllowedUrl("https://objects.githubusercontent.com/github-production-release-asset/1"), "night: GitHub's storage is still allowed");

            // An import preview never shows a token, also of a link written without "?".
            T.Check(CustomerRules.Where("https://contoso.blob.core.windows.net/tvsv=2022-11-02&sp=rl&sig=SECRETSIG0123456789%3D").IndexOf("SECRETSIG", StringComparison.Ordinal) < 0, "night: Where hides a token after a missing ?");
            T.Check(CustomerRules.Where("\\\\fs01\\trackvice1-02&sp=rl&sig=SECRETSIG0123456789%3D").IndexOf("SECRETSIG", StringComparison.Ordinal) < 0, "night: Where hides a token in a share path");
            T.Eq("\\\\fs01\\TrackVice$\\Uploads", CustomerRules.Where("\\\\fs01\\TrackVice$\\Uploads"), "night: a plain share path is shown as it is");

            // The attributes of a CMTrace line are masked as well; a clean line keeps its exact text.
            string line = "<![LOG[Install]LOG]!><time=\"11:58:48.000-060\" date=\"11-28-2026\" component=\"AppEnforce\" context=\"AccountKey=SECRETKEY0123456789abcdef==\" type=\"1\" thread=\"4\" file=\"\">";
            string m = Secrets.Mask(line);
            T.Check(m.IndexOf("SECRETKEY", StringComparison.Ordinal) < 0 && m.StartsWith("<![LOG[Install]LOG]!><time=", StringComparison.Ordinal), "night: a secret in a CMTrace attribute is masked: " + m);
            string clean = "<![LOG[Install]LOG]!><time=\"11:58:48.000-060\" date=\"11-28-2026\" component=\"AppEnforce\" context=\"NT AUTHORITY\\SYSTEM\" type=\"1\" thread=\"4\" file=\"\">";
            T.Check(ReferenceEquals(clean, Secrets.Mask(clean)) || Secrets.Mask(clean) == clean, "night: a clean CMTrace line is unchanged");
        }
    }
}
