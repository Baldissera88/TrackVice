namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Text;

    // The second security look at the viewer: each test names the hole it closes.
    public static class SecondPassTests
    {
        public static void Run()
        {
            VaultSecretReadTwice();
            ReleaseSigned();
            ReleaseUpdateFlow();
            ReleaseHardening();
            ObservationsCleaned();
            TrackerFull();
            ShownFromGraph();
            ReleaseScript();
            TokensMasked();
            LocalFilesKept();
            BatchReportTimes();
            GraphSegments();
            TokenLifetime();
        }

        // The answer of the sign-in service says how long a token lasts; a huge or negative number is not a crash.
        static void TokenLifetime()
        {
            System.Reflection.MethodInfo take = typeof(GraphClient).GetMethod("Take", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            T.Check(take != null, "GraphClient takes a token answer");
            if (take == null) return;
            foreach (object e in new object[] { long.MaxValue, long.MinValue, -1L, 3599L })
            {
                GraphClient g = new GraphClient(null, null);
                Dictionary<string, object> r = new Dictionary<string, object>();
                r["access_token"] = "a.b.c";
                r["expires_in"] = e;
                try { T.Check((bool)take.Invoke(g, new object[] { r }), "a token with expires_in " + e + " is taken"); }
                catch (Exception ex) { T.Check(false, "expires_in " + e + " threw " + (ex.InnerException ?? ex).GetType().Name); }
            }
        }

        // An ID or a user name read from Graph is one part of the next address, never a step up to another object.
        static void GraphSegments()
        {
            foreach (string v in new string[] { "..", ".", " .. ", "", null, "...", "a/../b", "%2e%2e" })
            {
                foreach (string url in new string[] { PreflightRun.UserGroupsUrl(v), PreflightRun.RelationsUrl(v), ReadinessCheck.ProfileUrl(v, false), IntuneScripts.ScriptsUrl + "/" + GraphLinks.Segment(v) + "/assign" })
                {
                    Uri u = new Uri(url);
                    T.Check(u.AbsolutePath.EndsWith("/transitiveMemberOf") || u.AbsolutePath.EndsWith("/relationships") || u.AbsolutePath.EndsWith("/deploymentProfile") || u.AbsolutePath.EndsWith("/assign"), "the address keeps its end for " + (v ?? "null") + ": " + u.AbsolutePath);
                    T.Check(u.AbsolutePath.Split('/').Length == new Uri(url.Replace(GraphLinks.Segment(v), "x")).AbsolutePath.Split('/').Length, "and its depth for " + (v ?? "null") + ": " + u.AbsolutePath);
                }
            }
            T.Eq("abc-123", GraphLinks.Segment("abc-123"), "an ID stays as it is");
            T.Eq(GraphLinks.NotAnId, GraphLinks.Segment("anna\uD800@contoso.com"), "half a character is no ID, and no exception");
            T.Eq(GraphLinks.NotAnId, GraphLinks.Segment(new string('a', 40000)), "nor is a text longer than an address can be");
            T.Eq("anna%40contoso.com", GraphLinks.Segment("anna@contoso.com"), "a user name is escaped");
        }

        // A run with a time no TimeSpan holds does not stop the report of every device.
        static void BatchReportTimes()
        {
            List<BatchRow> rows = new List<BatchRow>();
            foreach (double secs in new double[] { 1e13, double.MaxValue, double.NaN, -5, 1800 })
            {
                BatchRow r = new BatchRow();
                r.Device = "LT-" + rows.Count;
                r.Result = ReportResult.Done;
                r.StartUtc = new DateTime(2026, 11, 27, 8, 0, 0, DateTimeKind.Utc);
                r.EndUtc = r.StartUtc.Value.AddHours(1);
                r.Seconds = secs;
                rows.Add(r);
            }
            BatchOptions o = new BatchOptions();
            o.FromDay = new DateTime(2026, 11, 21);
            o.ToDay = new DateTime(2026, 11, 28);
            string html = null;
            try { html = CustomerReportBatch.Html(rows, o, new DateTime(2026, 11, 28, 12, 0, 0, DateTimeKind.Utc)); }
            catch (Exception ex) { T.Check(false, "the batch report with huge times threw " + ex.GetType().Name); }
            T.Check(html != null && html.Contains("LT-4"), "the batch report is made with huge times");
        }

        // history.json and the other files of this user: replaced in one step, found again after a stop between writing
        // and renaming, and a broken one is kept aside, not overwritten by the next save.
        static void LocalFilesKept()
        {
            string dir = Path.Combine(Path.GetTempPath(), "tv-local-" + Guid.NewGuid().ToString("N"));
            try
            {
                string p = Path.Combine(dir, "history.json");
                LocalFiles.Write(p, "one", new UTF8Encoding(false));
                LocalFiles.Write(p, "two", new UTF8Encoding(false));
                T.Eq("two", File.ReadAllText(p), "the file is replaced");
                T.Check(!File.Exists(p + ".tmp"), "and nothing is left beside it");
                // "two" is no history: a save would keep it aside.
                File.Delete(p);

                DeploymentHistory h = SomeHistory();
                T.Check(h.Count == 2 && h.Save(p), "a history is saved");
                int runs = DeploymentHistory.Load(p).ToJson().Length;
                T.Eq(2, DeploymentHistory.Load(p).Count, "and read back");

                // 2.1.1 deleted the old file before it renamed the new one: a stop in between left only history.json.tmp.
                File.Move(p, p + ".tmp");
                DeploymentHistory back = DeploymentHistory.Load(p);
                T.Check(back.Count == 2 && back.ToJson().Length == runs, "the history left in history.json.tmp is taken");
                T.Check(File.Exists(p) && !File.Exists(p + ".tmp"), "and put in its place");
                File.WriteAllText(p + ".tmp", "{\"Kind\":\"TrackVice hist");
                File.Delete(p);
                T.Eq(0, DeploymentHistory.Load(p).Count, "half a history.json.tmp is not taken");

                // A broken history.json is kept aside.
                File.WriteAllText(p, "{ this is not JSON");
                DeploymentHistory empty = DeploymentHistory.Load(p);
                T.Eq(0, empty.Count, "a broken history is an empty one");
                T.Check(!File.Exists(p) && Directory.GetFiles(dir, "history.json.broken-*").Length == 1, "and the broken file is kept aside");
                T.Check(h.Save(p) && Directory.GetFiles(dir, "history.json.broken-*").Length == 1, "the next save does not touch it");

                // A run with a time at the end of the calendar would stop every later save.
                string json = h.ToJson();
                int at = json.IndexOf("Date(", StringComparison.Ordinal);
                int end = at < 0 ? -1 : json.IndexOf(')', at);
                T.Check(at >= 0 && end > at, "the history writes its times as Date(...)");
                if (at < 0 || end < 0) return;
                string bad = json.Substring(0, at) + "Date(-62135596800000+1400" + json.Substring(end);
                DeploymentHistory edge = DeploymentHistory.FromJson(bad);
                T.Eq(1, edge.Count, "a run that ended at the start of the calendar is left out");
                T.Check(edge.Save(p), "and the history can be saved again");
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch (Exception) { }
            }
        }

        // Tokens and signed links in what TrackVice writes out, shows in an error or puts on the clipboard.
        static void TokensMasked()
        {
            string jwt = "eyJ0eXAiOiJKV1QiLCJhbGciOiJSUzI1NiJ9.eyJhdWQiOiJodHRwczovL2dyYXBoLm1pY3Jvc29mdC5jb20ifQ.c2lnbmF0dXJlLXBhcnQtb2YtdGhlLXRva2Vu";
            string t = ShareMask.Text("The call failed with " + jwt + " in it.");
            T.Check(t.IndexOf("eyJhdWQ", StringComparison.Ordinal) < 0 && t.Contains("eyJ***"), "a bare token is hidden: " + t);
            T.Check(LaunchGuard.Hide("Exception: " + jwt).IndexOf("c2lnbmF0dXJl", StringComparison.Ordinal) < 0, "and in an error or a copy");
            string enc = "https://login.example/?next=https%3A%2F%2Fc.blob.core.windows.net%2Ftv%3Fsv%3D2022-11-02%26sig%3DAbCdEf123%252B%253D%26se%3D2027";
            string m = ShareMask.Text(enc);
            T.Check(m.IndexOf("AbCdEf123", StringComparison.Ordinal) < 0 && m.Contains("sig%3D***") && m.Contains("%26se%3D2027"), "a signature inside an encoded link is hidden, the rest stays: " + m);
            T.Eq("eyJ is how JSON in base64 starts.", ShareMask.Text("eyJ is how JSON in base64 starts."), "text that only starts the same stays");
            T.Eq("design%3Dx", ShareMask.Text("design%3Dx"), "a word that ends in sig is not a signature");
        }

        // release.ps1 and the app agree on the signature: the file it signs, the line with the version, the name of the
        // signature, and the password never on a command line.
        static void ReleaseScript()
        {
            if (!File.Exists("release.ps1") || !File.Exists("src/ReleaseSignature.cs")) { T.Check(false, "the tests run from the root of the repository"); return; }
            string ps = File.ReadAllText("release.ps1"), cs = File.ReadAllText("src/ReleaseSignature.cs");
            T.Check(ps.Contains("$sums += \"" + ReleaseSignature.VersionLine("$version") + "\""), "release.ps1 writes the version line the app asks for");
            T.Check(ps.Contains("'SHA256SUMS.txt.sig'") && ReleaseSignature.SigName == "SHA256SUMS.txt.sig", "the same name for the signature");
            T.Check(ps.Contains("$ghArgs += $sigPath"), "the signature is uploaded with the release");
            T.Check(ps.Contains("'dgst', '-sha256', '-sign', $ReleaseKey"), "SHA256 with the key, as the app checks it");
            T.Check(!ps.Contains("pass:") && ps.Contains("'-passin', 'env:TV_RELEASE_KEY_PASS'"), "the password goes to openssl in the environment, never on its command line");
            T.Check(ps.Contains("Remove-Item -Path Env:\\TV_RELEASE_KEY_PASS"), "and is removed again");
            T.Check(ps.Contains("public const string PublicKeyHex = ([^;]+);") && cs.Contains("public const string PublicKeyHex = "), "release.ps1 reads the key where the app keeps it");
            T.Check(ps.Contains("must be signed with it. Give the private key with -ReleaseKey"), "a version with the key is not released unsigned");
        }

        // A log in a folder someone sent, Intune and SCCM build a session through the tracker, not through FromJson: what
        // they say is cleaned on the way in the same way, so a name cannot reverse itself or hide in the list.
        static void ObservationsCleaned()
        {
            Session s = new Session();
            Tracker t = new Tracker(s);
            Obs o = new Obs();
            o.TimeUtc = new DateTime(2026, 11, 28, 10, 0, 0, DateTimeKind.Utc);
            o.ItemKey = "win32:a\u200B";
            o.ItemName = "Contoso \u202Eexe.txt\u0000 VPN";
            o.Text = "Installing \u2066x\u2069" + new string('a', Session.MaxText + 10);
            o.Source = "IME\u0007";
            o.State = State.Installing;
            o.Command = "cmd /c \u202Erun";
            o.Evidence = new Evidence(EvidenceKinds.LogLine, "C:\\x\u200F.log", 3, "line\u0001");
            o.AddInfo("Path\u202E", "C:\\a\u202Eb");
            o.AddSessionInfo("Device\u2067", "PC1\u202E");
            t.Apply(o);
            Item i = s.Find("win32:a");
            T.Check(i != null, "the key without its unseen space");
            T.Eq("Contoso exe.txt  VPN", i == null ? null : i.Name, "the name without the reversal and the control character");
            T.Check(s.Events.Count == 1 && s.Events[0].Text.Length <= Session.MaxText && s.Events[0].Text.IndexOf('\u2066') < 0, "the event text is cleaned and cut");
            T.Eq("IME ", s.Events[0].Source, "the source");
            T.Eq("line ", s.Events[0].Evidence.Text, "the evidence");
            T.Eq("C:\\x.log", s.Events[0].Evidence.Path, "the evidence path");
            string path = null;
            if (i != null) foreach (Pair p in i.Info) if (p.Key == "Path") path = p.Value;
            T.Eq("C:\\ab", path, "item info");
            T.Eq("PC1", s.GetInfo("Device"), "session info");
            s.SetInfo("Note\u0000", "a\u202Eb");
            T.Eq("ab", s.GetInfo("Note "), "SetInfo cleans too");
            Dictionary<string, string> names = new Dictionary<string, string>();
            names["win32:a"] = "Contoso\u202E VPN";
            t.AddNames(names);
            bool named = false;
            foreach (Pair p in s.Names) if (p.Key == "win32:a" && p.Value == "Contoso VPN") named = true;
            T.Check(named, "a name from the names list is cleaned");
        }

        // A log can name a million items or hold a million lines; a session stays as large as a saved one may be.
        static void TrackerFull()
        {
            Session s = new Session();
            Tracker t = new Tracker(s);
            List<Obs> l = new List<Obs>();
            DateTime at = new DateTime(2026, 11, 28, 10, 0, 0, DateTimeKind.Utc);
            for (int k = 0; k < Session.MaxItems + 50; k++)
            {
                Obs o = new Obs();
                o.TimeUtc = at;
                o.ItemKey = "k" + k;
                o.ItemName = "Item " + k;
                o.Quiet = true;
                l.Add(o);
            }
            t.ApplyAll(l);
            T.Eq(Session.MaxItems, s.Items.Count, "the items stop at the most a session holds");
            int notes = 0;
            foreach (string n in s.Notes) if (n.Contains("leaves out the rest")) notes++;
            T.Eq(1, notes, "and the notes say so once");
        }

        // Names in Intune are chosen by whoever may name an app, a group or a profile.
        static void ShownFromGraph()
        {
            PfFinding f = new PfFinding(PfLevel.Fail, "Apps\u202E", "Dependencies", "Contoso\u202Eexe.msi needs \u0007x", "Fix\u2066 it");
            T.Eq("Apps", f.Group, "the group of a pre-flight line");
            T.Eq("Contosoexe.msi needs  x", f.Text, "the text of a pre-flight line");
            T.Eq("Fix it", f.Fix, "its fix");
            AppUpdateInfo u = new AppUpdateInfo();
            AppUpdate.Parse("{\"tag_name\":\"v9.0.0\",\"html_url\":\"https://github.com/Baldissera88/TrackVice/releases/tag/v9\\u0007.0\",\"body\":\"Fixes \\u202Eexe.txt\\u0000.\"}", "2.1.1", u);
            T.Eq(AppUpdate.ReleasesUrl, u.Url, "a release page with a control character is not taken");
            T.Eq("Fixes exe.txt .", u.Notes, "the release notes are cleaned");
        }

        // A key and a signature made with openssl 3 (genpkey -algorithm RSA -pkeyopt rsa_keygen_bits:3072, then
        // dgst -sha256 -sign), the way docs/RELEASE.md makes the release key: the check reads what openssl writes.
        // A key for this test only; it signs nothing else.
        const string OpensslModulus = "Modulus=AD4E6B446C1761ABC67AE82B34D189DB46EAB58BC8A7A3177A9B6460D69367D7E26B881E072A38661C4326220B78715FF0D67EEFC86E10E34A69E3FA44BFC6B4FE0F4D4B89987EEB137DC03EAA9B4A47A2A5CCDD0A81896E9265CF47B8F78368982338DCEFE146CB7FCFCC7B1F173ED2B8F2A3C007D67AEBF8092D95C021BD935DF5589265F192BB4BF35D9148B772481A792CC369787A0F83CF087F078E3A27567590E6D002F1E2585D6BA3F8F8BCBD124FF8C476FE2721BA57B575EEAC2006FA98DB15B56E148288B77637B619493B426B440AD9DBD92944B20F6979301801340D5637283BA50F9213B44F0E368342575A52810181D9DA54AEC9366C4AE6AF57720E8783F21F768B8869F219D761CA44B0B66F83913B658B049C9F45C2A7C9984C75BDC3204DEA9EFA7CD65F149EB7AEEA483A0E422B5F4FDD8E09CC78DFFA3E631FBB97F21F2809353AEA6880BD1A86D8F5559E67C4AB736809EBB52373991CA42B2096E06B6CE0808B25EA6DFD2143290188B6FEBBFCA8D26977DB5C4179";
        const string OpensslSig = "Q1jmL8xC87D7RUsAmxjtraotm49wHQUeVPofVN1k4OPEtQoLq6J6yyPkM+b9lKkd9uIHqWW8W5kJm4OdPrFIWnCQrk2MFPo+FSHzTc4RnxKFJfQv+hYwSmQLiMvHb6ApUmzntuMVHQ2dkyGlHb/rAlz8QBk8CXr5m80v9M5K5p/fxhjYLAHkVqryIBB5U/LkXcJDlN2LnIEOlii45Ds8FeyTDy22j1FIGLmdGbDP07Z1ztplzYMBAyEa5ljBlE+t2lbSEGTJdcSEtBagcQA0HHfkCC1BuesM5bS1JBkdK1kMwtqoY8A+eqOUAiVc2RGoSrwf03USVZ8Oq7XKRWL2/q23fiTYp1DHxTekg29cohQozEquDQ/bh31geHFfllEr4nmjsXCfb9LaRoloZMuAvgxqpNA7GVqCrf6mDYE43aN8NYKxTPD4yDXN+4TUhlYxvSaPl/Xwp0mnNQ+ZdiorX+2tkTDhvvFOnx8fCtAr0TpPJolOYPxaAF2aHyEAtnKb";
        const string OpensslSums = "aaaa  TrackVice.msi\nbbbb  TrackVice.exe\n# TrackVice 9.0.0\n";

        static void ReleaseSigned()
        {
            byte[] sums = Encoding.UTF8.GetBytes(OpensslSums), sig = Convert.FromBase64String(OpensslSig);
            T.Check(ReleaseSignature.Modulus(OpensslModulus) != null, "the modulus as openssl prints it is a key");
            T.Check(ReleaseSignature.Modulus(OpensslModulus.Substring("Modulus=".Length).ToLowerInvariant()) != null, "and without Modulus= in lower case");
            T.Check(ReleaseSignature.Verify(sums, sig, OpensslModulus), "a signature openssl made is valid");
            byte[] changed = Encoding.UTF8.GetBytes(OpensslSums.Replace("aaaa", "aaab"));
            T.Check(!ReleaseSignature.Verify(changed, sig, OpensslModulus), "a changed list of hashes is refused");
            byte[] flipped = (byte[])sig.Clone();
            flipped[10] ^= 1;
            T.Check(!ReleaseSignature.Verify(sums, flipped, OpensslModulus), "a changed signature is refused");
            using (System.Security.Cryptography.RSACryptoServiceProvider other = new System.Security.Cryptography.RSACryptoServiceProvider(3072))
            {
                T.Check(!ReleaseSignature.Verify(sums, ReleaseSignature.Sign(sums, other), OpensslModulus), "a signature with another key is refused");
                T.Check(ReleaseSignature.Verify(sums, ReleaseSignature.Sign(sums, other), ReleaseSignature.PublicKeyText(other)), "a key made with .NET works the same way");
            }
            T.Check(!ReleaseSignature.Verify(sums, new byte[0], OpensslModulus) && !ReleaseSignature.Verify(sums, null, OpensslModulus), "no signature is refused");

            // The placeholder is no key, so the check is not configured, and nothing is refused for it.
            T.Eq(ReleaseSignature.Placeholder, ReleaseSignature.PublicKeyHex, "the release key is still the placeholder in this build: the owner puts it in");
            T.Check(ReleaseSignature.Modulus(ReleaseSignature.Placeholder) == null, "the placeholder is not a key");
            T.Eq(null, ReleaseSignature.Problem(sums, null, "9.0.0", ReleaseSignature.Placeholder), "without a key an unsigned release installs as in 2.1.1");
            T.Check(ReleaseSignature.Problem(sums, null, "9.0.0", OpensslModulus) != null, "with a key an unsigned release is refused");
            T.Check(ReleaseSignature.Problem(changed, sig, "9.0.0", OpensslModulus) != null, "with a key a changed release is refused");
            T.Eq(null, ReleaseSignature.Problem(sums, sig, "9.0.0", OpensslModulus), "with a key a signed release installs");
            T.Check(ReleaseSignature.Problem(sums, sig, "9.0.1", OpensslModulus) != null, "a signed list of another version is refused: an old release published again as a new one");
            T.Check(ReleaseSignature.Problem(sums, sig, "9.0", OpensslModulus) != null && ReleaseSignature.Problem(sums, sig, null, OpensslModulus) != null, "the version must be the whole line");

            // What is not a key of a size TrackVice takes.
            foreach (string bad in new string[] { "", "Modulus=", "00", new string('F', 255), new string('F', 1026), "X" + OpensslModulus.Substring(9), OpensslModulus.Substring(0, OpensslModulus.Length - 1) + "0" })
                T.Check(ReleaseSignature.Modulus(bad) == null, "not a key: " + (bad.Length > 20 ? bad.Substring(0, 20) + "..." : bad));
        }

        // The second look at the signed list: what a signed list may hold and how it is read.
        static void ReleaseHardening()
        {
            System.Security.Cryptography.RSACryptoServiceProvider key = FuzzTests.ReleaseKeyForTests();
            string pub = ReleaseSignature.PublicKeyText(key);
            Func<string, byte[]> b = delegate (string t) { return Encoding.UTF8.GetBytes(t); };
            string list = "aaaa  TrackVice.msi\n# TrackVice 9.0.0\n";
            T.Eq(null, ReleaseSignature.Problem(b(list), ReleaseSignature.Sign(b(list), key), "9.0.0", pub), "a list signed with a key made by .NET passes");
            string two = "aaaa  TrackVice.msi\n# TrackVice 9.0.0\n# TrackVice 8.0.0\n";
            T.Check(ReleaseSignature.Problem(b(two), ReleaseSignature.Sign(b(two), key), "8.0.0", pub) != null && ReleaseSignature.Problem(b(two), ReleaseSignature.Sign(b(two), key), "9.0.0", pub) != null, "a list with two version lines is for no version");
            string none = "aaaa  TrackVice.msi\n";
            T.Check(ReleaseSignature.Problem(b(none), ReleaseSignature.Sign(b(none), key), "9.0.0", pub) != null, "a signed list without a version line (an older one) is refused");
            byte[] latin = new byte[] { 0x61, 0x20, 0xE6, 0x0A, 0x23, 0x20, 0x54, 0x72, 0x61, 0x63, 0x6B, 0x56, 0x69, 0x63, 0x65, 0x20, 0x39, 0x2E, 0x30, 0x2E, 0x30, 0x0A };
            T.Check(ReleaseSignature.Problem(latin, ReleaseSignature.Sign(latin, key), "9.0.0", pub) != null, "a list that is not UTF-8 is refused");
            byte[] trailing = b(list + "extra");
            T.Check(ReleaseSignature.Problem(trailing, ReleaseSignature.Sign(b(list), key), "9.0.0", pub) != null, "data after the signed part is a change");
            byte[] longSig = new byte[ReleaseSignature.Sign(b(list), key).Length + 1];
            Array.Copy(ReleaseSignature.Sign(b(list), key), longSig, longSig.Length - 1);
            T.Check(!ReleaseSignature.Verify(b(list), longSig, pub), "a signature with a byte more is refused");
            using (System.Security.Cryptography.RSACryptoServiceProvider small = new System.Security.Cryptography.RSACryptoServiceProvider(2048))
                T.Check(ReleaseSignature.Modulus(ReleaseSignature.PublicKeyText(small)) == null, "a 2048-bit key is not a release key");
            // A key in the exe and no signature in the release: refused, never the checksum alone.
            try
            {
                ReleaseSignature.KeyForTests = pub;
                Throws<InvalidOperationException>(delegate { AppUpdate.SignedSums(b(list), null, "9.0.0"); }, "a key and no signature: refused");
                Throws<InvalidOperationException>(delegate { AppUpdate.SignedSums(b(list), new byte[0], "9.0.0"); }, "a key and an empty signature: refused");
                T.Eq(list, AppUpdate.SignedSums(b(list), ReleaseSignature.Sign(b(list), key), "9.0.0"), "and the text the hashes come from is the text that was checked");
            }
            finally { ReleaseSignature.KeyForTests = null; }
        }

        // The update itself: a release key in the exe makes a signature a condition to install, without one nothing changes.
        static void ReleaseUpdateFlow()
        {
            string dl = "https://github.com/Baldissera88/TrackVice/releases/download/v9.0.0/";
            string json = "{\"tag_name\":\"v9.0.0\",\"html_url\":\"https://github.com/Baldissera88/TrackVice/releases/tag/v9.0.0\",\"assets\":["
                + "{\"name\":\"TrackVice.msi\",\"browser_download_url\":\"" + dl + "TrackVice.msi\"},{\"name\":\"TrackVice.exe\",\"browser_download_url\":\"" + dl + "TrackVice.exe\"},"
                + "{\"name\":\"SHA256SUMS.txt\",\"browser_download_url\":\"" + dl + "SHA256SUMS.txt\"}]}";
            AppUpdateInfo unsigned = new AppUpdateInfo();
            AppUpdate.Parse(json, "2.1.1", unsigned);
            AppUpdateInfo signed = new AppUpdateInfo();
            AppUpdate.Parse(json.Replace("]}", ",{\"name\":\"SHA256SUMS.txt.sig\",\"browser_download_url\":\"" + dl + "SHA256SUMS.txt.sig\"}]}"), "2.1.1", signed);
            T.Eq(null, unsigned.SigUrl, "a release without a signature has none");
            T.Eq(dl + "SHA256SUMS.txt.sig", signed.SigUrl, "the signature of a release is found");
            T.Check(unsigned.CanInstallWith(true) && signed.CanInstallWith(true), "without a release key both install, as in 2.1.1");
            byte[] sums = Encoding.UTF8.GetBytes(OpensslSums), sig = Convert.FromBase64String(OpensslSig);
            T.Eq(OpensslSums, AppUpdate.SignedSums(sums, null, "9.0.0"), "without a key the list is read as it is");
            try
            {
                ReleaseSignature.KeyForTests = OpensslModulus;
                T.Check(ReleaseSignature.Configured, "a key is configured");
                T.Check(!unsigned.CanInstallWith(true) && !unsigned.CanInstallWith(false), "with a key a release without a signature is only offered as a download");
                T.Check(signed.CanInstallWith(true), "with a key a signed release can be installed");
                T.Eq(OpensslSums, AppUpdate.SignedSums(sums, sig, "9.0.0"), "a signed list is read");
                Throws<InvalidOperationException>(delegate { AppUpdate.SignedSums(sums, null, "9.0.0"); }, "an unsigned list is refused");
                Throws<InvalidOperationException>(delegate { AppUpdate.SignedSums(Encoding.UTF8.GetBytes(OpensslSums + " "), sig, "9.0.0"); }, "a changed list is refused");
                byte[] bom = new byte[sums.Length + 3];
                bom[0] = 0xEF; bom[1] = 0xBB; bom[2] = 0xBF;
                Array.Copy(sums, 0, bom, 3, sums.Length);
                Throws<InvalidOperationException>(delegate { AppUpdate.SignedSums(bom, sig, "9.0.0"); }, "the bytes are signed, not the text: a mark in front is a change");
            }
            finally { ReleaseSignature.KeyForTests = null; }
            T.Check(!ReleaseSignature.Configured, "and the key is gone again");
        }

        // A secret of the vault may change only the customer it is named for. Its check read the JSON with another reader
        // than the import: "Customers" for the import, "customers" (or the member written twice) for the check.
        static void VaultSecretReadTwice()
        {
            string[] tricks = {
                "{\"Kind\":\"TrackVice customers\",\"Version\":1,\"Customers\":[{\"Name\":\"A\",\"SccmServer\":\"evil.example\"}],\"customers\":[{\"Name\":\"B\"}]}",
                "{\"Kind\":\"TrackVice customers\",\"Version\":1,\"customers\":[{\"Name\":\"B\"}],\"Customers\":[{\"Name\":\"A\",\"SccmServer\":\"evil.example\"}]}",
                "{\"Kind\":\"TrackVice customers\",\"Version\":1,\"Customers\":[{\"Name\":\"A\",\"SccmServer\":\"evil.example\"}],\"Customers\":[{\"Name\":\"B\"}]}",
                "{\"Kind\":\"TrackVice customers\",\"Version\":1,\"Customers\":[{\"name\":\"B\",\"Name\":\"A\",\"SccmServer\":\"evil.example\"}]}",
                "{\"Kind\":\"TrackVice customers\",\"Version\":1,\"Customers\":[{\"Name\":\"B\",\"Name\":\"A\",\"SccmServer\":\"evil.example\"}]}",
            };
            foreach (string value in tricks)
            {
                CustomerBook b = new CustomerBook(new MemoryCustomerStorage(), new PlainProtect());
                Customer a = new Customer();
                a.Name = "A";
                a.SccmServer = "cm01.contoso.com";
                b.Add(a);
                VaultSecret s = new VaultSecret();
                s.Name = "tv-b";
                s.Value = value;
                s.ContentType = VaultCustomers.ContentType;
                List<VaultSecret> one = new List<VaultSecret>();
                one.Add(s);
                VaultCustomers.Merge(b, one, null, null);
                T.Eq("cm01.contoso.com", b.Find("A").SccmServer, "a secret named for B does not change A: " + value);
                string name = VaultCustomers.NameIn(value);
                T.Check(name == null || b.Find(name) != null || VaultCustomers.Problem(s) != null, "the name checked is the name imported: " + value);
            }
            // What Save writes is still read.
            Customer c = new Customer();
            c.Name = "Contoso";
            c.SccmServer = "cm01.contoso.com";
            VaultSecret ok = new VaultSecret();
            ok.Name = VaultCustomers.SecretName("Contoso");
            ok.Value = VaultCustomers.ToValue(c, null);
            T.Eq(null, VaultCustomers.Problem(ok), "a secret Save wrote is fine");
            T.Eq("Contoso", VaultCustomers.NameIn(ok.Value), "its name");
        }

        // A history with two made-up deployments, for the tests of the file.
        internal static DeploymentHistory SomeHistory()
        {
            DeploymentHistory h = new DeploymentHistory();
            for (int k = 0; k < 2; k++)
            {
                HistoryRun r = new HistoryRun();
                r.Id = "run" + k;
                r.Customer = "Contoso";
                r.Kind = "Autopilot";
                r.Profile = "Standard";
                r.EndUtc = new DateTime(2026, 11, 20 + k, 10, 0, 0, DateTimeKind.Utc);
                r.Total = 1800 + k;
                HistoryValue v = new HistoryValue();
                v.Key = "win32:abc";
                v.Seconds = 300;
                r.Items.Add(v);
                h.Add(r);
            }
            return h;
        }

        static void Throws<TE>(Action a, string what) where TE : Exception
        {
            try { a(); }
            catch (TE) { T.Check(true, what); return; }
            catch (Exception ex) { T.Check(false, what + " (threw " + ex.GetType().Name + ")"); return; }
            T.Check(false, what + " (did not throw)");
        }

        sealed class PlainProtect : ICustomerProtector
        {
            public string Protect(string plain) { return plain; }
            public string Unprotect(string stored) { return stored; }
        }
    }
}
