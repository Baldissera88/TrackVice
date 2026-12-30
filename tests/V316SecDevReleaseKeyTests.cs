namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Security.Cryptography;
    using System.Text;

    // 3.1.6, the release key: one check for TrackVice, LogVice and PolicyVice downloads, an unsigned or wrongly signed
    // release refused once a key is built in, and plain words about whether this build has a key.
    public static class V316SecDevReleaseKeyTests
    {
        // A public key made with openssl for this test only (its private half was thrown away), the fingerprint
        // "openssl pkey -pubin -outform DER | openssl dgst -sha256" printed for it, and what
        // "openssl dgst -sha256 -sign" made of the list below. It is not the release key of any build.
        const string VectorModulus = "A59DF33D8883628B8903B76A0C6260B89E56179DF3B80B50878BA5D6F412E6A19E8ECE664B6A4A892B8CBA0BACAFD108961B8579FC419C633A3CE36E30F8A02856804AB182DCF360803F4CE7AA8FB40DBB20CCC43845BE5B1AEEDDB13109A8639B09017EDC99548BB8CDDE19751339E73A0B1E53BCCD8F778E6C28E82D606778BC8937B70BE5DF3563C15A60766ACA5B9407A7B8012C437F044CA338A5841C7F6A50575808DEAD5B60A630081793629C569354191EE7F8916EAC7BEA7B570A2282E36D7ABA6E8C1243F249635ABC0F7F77B78B1B0ABB231099F6B0B7CE1DD34DCBDB3156E6712E00EB0A2505C1800A5A4DEC2847EC4A8E61D4D29BF9F0657429F8328FD9F61680D9669142EEB2E18E1ABC025DBA98733E14D10BFDEF232DDD398ACD9FAFA0CBB294A665A600CB3883DAFC4555A931368D370ED1F4F24555C26E1C6621E7D1A7BD8F6F5FCC3B716E6497EA789781D53C841233F2C7D725D74B02E7560F202A076396F988A25C23602FB4CDD7A0757F25837278446A9E19409395";
        const string VectorFingerprint = "837E633F6516AD2F1D5A1FFED9593473582768F058D327AA482738FE0DC03CDB";
        const string VectorList = "abc\n# LogVice 1.2.3\n";
        const string VectorSig = "C+l7QSzXi9/wdZLNK01H5jV7su++0bPuTBP8I1+k61EnKvnrxjTwCl8+ZzNEEO9G0JU3EzLp+W2jOrOHtscvgyDVFVXeX6v06sTkBg9di5x+Eac7gUKp+u+jdnHTS6M35YjDZl9AVRoj/8mqpTNy9d1Mx5XuvhgAvY+r4t0wOhKWU2PZhP6DkEQjs7fbdotqnu+jati3gCRyx2CwELj/TbN/E1m/jt1BEJcBfsxl4/tk+wcLTAJ2v2ZlNi2/5XE+bGJyQ3LJ2Vw8Kq0WlOjPowvGSZQtljhMUuYF1dvdaFrGk269lLyiHZZdRsmoGWtjRjEuC7jqDnkC/M9aytb0VKs+rZUU07edM1pIEbGBPqPTAdSXMcvdAEy9OkpmTpxAxT11XNWaHgHOpX4zu6xvtpRZmpk+uEbk/dYbkgAbphzOVr3LCk+NFnPvRKQVXg+564xcwYnOyLduRIfhNcGQUx/fE+R4afOiOnpIJ2roko2vyBd4LjIbx2yyxPXWgBJY";

        public static void Run()
        {
            Vector();
            OneCheck();
            Tools();
            Words();
        }

        static byte[] B(string t) { return Encoding.UTF8.GetBytes(t); }

        static void Vector()
        {
            T.Eq(VectorFingerprint, ReleaseSignature.Fingerprint(VectorModulus), "release key: the fingerprint is the one openssl prints for the public key");
            T.Eq(VectorFingerprint, ReleaseSignature.Fingerprint("Modulus=" + VectorModulus.ToLowerInvariant()), "release key: the same for the text as openssl prints it");
            T.Check(ReleaseSignature.Fingerprint(ReleaseSignature.Placeholder) == null && ReleaseSignature.Fingerprint("") == null, "release key: no fingerprint without a key");
            byte[] sig = Convert.FromBase64String(VectorSig);
            T.Eq(null, ReleaseSignature.Problem(B(VectorList), sig, "LogVice", "1.2.3", VectorModulus), "release key: a LogVice list signed with openssl passes");
            T.Check(ReleaseSignature.Problem(B(VectorList), sig, "PolicyVice", "1.2.3", VectorModulus) != null, "release key: the signed list of one tool is not another tool's");
            T.Check(ReleaseSignature.Problem(B(VectorList), sig, "TrackVice", "1.2.3", VectorModulus) != null && ReleaseSignature.Problem(B(VectorList), sig, "1.2.3", VectorModulus) != null, "release key: and not TrackVice's");
            T.Check(ReleaseSignature.Problem(B(VectorList), sig, "LogVice", "1.2.4", VectorModulus) != null, "release key: nor another version's");
        }

        static void OneCheck()
        {
            RSACryptoServiceProvider key = FuzzTests.ReleaseKeyForTests();
            string pub = ReleaseSignature.PublicKeyText(key);
            string list = "aaaa  PolicyVice.exe\n# PolicyVice 2.2.0\n";
            byte[] sig = ReleaseSignature.Sign(B(list), key);
            T.Eq(null, ReleaseSignature.Problem(B(list), sig, "PolicyVice", "2.2.0", pub), "one check: a signed PolicyVice list passes");
            string unsigned = ReleaseSignature.Problem(B(list), null, "PolicyVice", "2.2.0", pub);
            T.Check(unsigned != null && unsigned.Contains("PolicyVice release is not signed") && unsigned.Contains("not used"), "one check: an unsigned one is refused, in words about PolicyVice: " + unsigned);
            T.Check(ReleaseSignature.Problem(B(list + " "), sig, "PolicyVice", "2.2.0", pub) != null, "one check: a changed list is refused");
            string two = "aaaa  PolicyVice.exe\n# PolicyVice 2.2.0\n# PolicyVice 2.1.0\n";
            T.Check(ReleaseSignature.Problem(B(two), ReleaseSignature.Sign(B(two), key), "PolicyVice", "2.2.0", pub) != null, "one check: two version lines are for no version");
            string mixed = "aaaa  PolicyVice.exe\n# TrackVice 2.2.0\n";
            T.Check(ReleaseSignature.Problem(B(mixed), ReleaseSignature.Sign(B(mixed), key), "PolicyVice", "2.2.0", pub) != null, "one check: a list signed for TrackVice is not PolicyVice's");
            T.Check(ReleaseSignature.Problem(B(list), sig, "Policy Vice\n#", "2.2.0", pub) != null, "one check: a tool name is letters only");
            T.Eq(null, ReleaseSignature.Problem(B(list), null, "PolicyVice", "2.2.0", ReleaseSignature.Placeholder), "one check: without a key nothing is asked, as before");
            // TrackVice's own sentences are the ones of 3.1.5.
            string own = "aaaa  TrackVice.msi\n# TrackVice 9.0.0\n";
            T.Eq("This release is not signed with the TrackVice release key, so it was not installed. Download it from the release page only if you trust it.", ReleaseSignature.Problem(B(own), null, "9.0.0", pub), "one check: TrackVice's own words are unchanged");
            T.Eq(null, ReleaseSignature.Problem(B(own), ReleaseSignature.Sign(B(own), key), "9.0.0", pub), "one check: and its signed list passes");
            string src = Doc(Path.Combine("src", "AppUpdate.cs")), tool = Doc(Path.Combine("src", "LogViceGet.cs"));
            T.Check(src.Contains("return ReleaseSignature.CheckedSums(sums, sig, ReleaseSignature.Product, version);"), "one check: TrackVice's update goes through ReleaseSignature.CheckedSums");
            T.Check(tool.Contains("ReleaseSignature.CheckedSums(File.ReadAllBytes(sumsPath), sig, Name, r.Version)"), "one check: and so do LogVice and PolicyVice");
            T.Check(Count(tool, "string sums = CheckedSums(r, work, cancelled);") == 2 && !tool.Contains("string sums = AppUpdate.ReadSums(sumsPath);"), "one check: both ways a tool is downloaded use it");
        }

        sealed class Web : IReleaseWeb
        {
            public readonly Dictionary<string, byte[]> Files = new Dictionary<string, byte[]>();
            public string Reply;
            public List<string> Saved = new List<string>();
            public string Text(string url) { return Reply; }
            public void Save(string url, string path, Action<long, long> progress, Func<bool> cancelled)
            {
                Saved.Add(url);
                byte[] b;
                if (!Files.TryGetValue(url, out b)) throw new System.Net.WebException("not found");
                File.WriteAllBytes(path, b);
            }
        }

        const string Dl = "https://github.com/Baldissera88/PolicyVice/releases/download/v2.2.0/";

        static string Release(bool sig)
        {
            return "{\"tag_name\":\"v2.2.0\",\"html_url\":\"https://github.com/Baldissera88/PolicyVice/releases/tag/v2.2.0\",\"assets\":["
                + "{\"name\":\"PolicyVice.exe\",\"size\":5,\"browser_download_url\":\"" + Dl + "PolicyVice.exe\"},"
                + (sig ? "{\"name\":\"SHA256SUMS.txt.sig\",\"size\":384,\"browser_download_url\":\"" + Dl + "SHA256SUMS.txt.sig\"}," : "")
                + "{\"name\":\"SHA256SUMS.txt\",\"size\":90,\"browser_download_url\":\"" + Dl + "SHA256SUMS.txt\"}]}";
        }

        static string Sha(byte[] b)
        {
            StringBuilder s = new StringBuilder();
            using (SHA256 sha = SHA256.Create()) foreach (byte x in sha.ComputeHash(b)) s.Append(x.ToString("x2"));
            return s.ToString();
        }

        static string TempDir()
        {
            string d = Path.Combine(Path.GetTempPath(), "tv316-secdev-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(d);
            return d;
        }

        // What GetExe says for this release: null when the file was taken, else the reason.
        static string Take(Web web, bool sigAsset, out bool ran)
        {
            ran = false;
            string work = TempDir();
            try
            {
                web.Reply = Release(sigAsset);
                web.Saved.Clear();
                LogViceRelease r = ToolGet.PolicyVice.Latest();
                if (r.Error != null) return r.Error;
                string hash;
                try
                {
                    string file = ToolGet.PolicyVice.GetExe(r, work, null, out hash);
                    ran = File.Exists(file);
                    return null;
                }
                catch (LogViceException ex) { return ex.Message; }
            }
            finally
            {
                try { Directory.Delete(work, true); } catch (Exception) { }
            }
        }

        static void Tools()
        {
            IReleaseWeb before = ToolGet.Web;
            RSACryptoServiceProvider key = FuzzTests.ReleaseKeyForTests();
            try
            {
                byte[] exe = Encoding.ASCII.GetBytes("MZexe");
                string list = Sha(exe) + "  PolicyVice.exe\n# PolicyVice 2.2.0\n";
                Web web = new Web();
                web.Files[Dl + "PolicyVice.exe"] = exe;
                web.Files[Dl + "SHA256SUMS.txt"] = B(list);
                web.Files[Dl + "SHA256SUMS.txt.sig"] = ReleaseSignature.Sign(B(list), key);
                ToolGet.Web = web;
                bool ran;

                // No key in the build: as before 3.1.6, with or without a signature in the release.
                T.Eq(null, Take(web, false, out ran), "tools: without a release key an unsigned release is taken by its checksum, as before");
                T.Check(ran && !web.Saved.Contains(Dl + "SHA256SUMS.txt.sig"), "tools: and no signature is asked for");

                ReleaseSignature.KeyForTests = ReleaseSignature.PublicKeyText(key);
                T.Eq(null, Take(web, true, out ran), "tools: with a release key a signed PolicyVice release is taken");
                T.Check(ran && web.Saved.Contains(Dl + "SHA256SUMS.txt.sig"), "tools: after its signature was read");
                string why = Take(web, false, out ran);
                T.Check(why != null && why.Contains("not signed with the TrackVice release key") && !ran, "tools: with a release key an unsigned release is refused: " + why);
                T.Check(web.Saved.Count == 0, "tools: and nothing of it is downloaded");

                // The exe and its checksum replaced by someone who can change the release, the old signature left in place.
                byte[] evil = Encoding.ASCII.GetBytes("MZevil");
                web.Files[Dl + "PolicyVice.exe"] = evil;
                web.Files[Dl + "SHA256SUMS.txt"] = B(Sha(evil) + "  PolicyVice.exe\n# PolicyVice 2.2.0\n");
                why = Take(web, true, out ran);
                T.Check(why != null && why.Contains("does not match the TrackVice release key") && !ran, "tools: a release changed after it was signed is refused: " + why);
                T.Check(!web.Saved.Contains(Dl + "PolicyVice.exe"), "tools: its exe is never downloaded");

                // An older signed release published again under the new version.
                string old = Sha(exe) + "  PolicyVice.exe\n# PolicyVice 2.1.0\n";
                web.Files[Dl + "PolicyVice.exe"] = exe;
                web.Files[Dl + "SHA256SUMS.txt"] = B(old);
                web.Files[Dl + "SHA256SUMS.txt.sig"] = ReleaseSignature.Sign(B(old), key);
                why = Take(web, true, out ran);
                T.Check(why != null && why.Contains("another version than PolicyVice 2.2.0") && !ran, "tools: a signed list of an older version is refused: " + why);

                // A signature file that is no signature.
                web.Files[Dl + "SHA256SUMS.txt.sig"] = new byte[ReleaseSignature.MaxSigBytes + 1];
                why = Take(web, true, out ran);
                T.Check(why != null && why.Contains("larger than a signature") && !ran, "tools: a signature file that is too large is refused: " + why);

                // The window's way (Keep): the same check.
                web.Files[Dl + "SHA256SUMS.txt"] = B(list);
                web.Files[Dl + "SHA256SUMS.txt.sig"] = new byte[384];
                web.Reply = Release(true);
                string work = TempDir(), keep = TempDir();
                ToolGet t = new ToolGet("PolicyVice");
                t.KeepFolder = keep;
                try
                {
                    LogViceContext c = new LogViceContext();
                    c.Window = true;
                    string err = null;
                    try { t.Get(t.Latest(), c, work, null, null, null); }
                    catch (LogViceException ex) { err = ex.Message; }
                    T.Check(err != null && err.Contains("does not match the TrackVice release key") && !File.Exists(Path.Combine(keep, "PolicyVice.exe")), "tools: Download in the window refuses a wrong signature too: " + err);
                    web.Files[Dl + "SHA256SUMS.txt.sig"] = ReleaseSignature.Sign(B(list), key);
                    LogViceResult res = t.Get(t.Latest(), c, work, null, null, null);
                    T.Check(res != null && File.Exists(Path.Combine(keep, "PolicyVice.exe")), "tools: and takes a signed release");
                    T.Check(t.WhatHappens(LogViceWay.Keep, t.Latest(), true).Contains("SHA256SUMS.txt and its signature with the release key"), "tools: the question says the signature is checked");
                }
                finally
                {
                    try { Directory.Delete(work, true); } catch (Exception) { }
                    try { Directory.Delete(keep, true); } catch (Exception) { }
                }
            }
            finally
            {
                ReleaseSignature.KeyForTests = null;
                ToolGet.Web = before;
            }
            T.Check(!new ToolGet("LogVice").WhatHappens(LogViceWay.Keep, null, true).Contains("signature"), "tools: without a key the question names the checksum list only");
        }

        static PcFacts Facts(bool key)
        {
            PcFacts f = new PcFacts();
            f.ReleaseKey = key;
            return f;
        }

        static void Words()
        {
            RSACryptoServiceProvider key = FuzzTests.ReleaseKeyForTests();
            T.Check(!ReleaseSignature.Configured || ReleaseSignature.Fingerprint() != null, "words: a build with a key has a fingerprint");
            if (!ReleaseSignature.Configured)
            {
                T.Check(ReleaseSignature.StateText.Contains("no release key") && ReleaseSignature.StateText.Contains("verified by checksum only"), "words: without a key the app says updates are verified by checksum only: " + ReleaseSignature.StateText);
                T.Check(ReleaseSignature.CheckWords.StartsWith("checksum only", StringComparison.Ordinal), "words: and so does the update card");
            }
            CheckLine none = PcSecurity.ReleaseLine(Facts(false));
            T.Check(none.Level == CheckLevel.Unknown && none.Title == "This build has no release key" && none.Detail.Contains("verified by checksum only") && none.Detail.Contains("LogVice and PolicyVice"), "words: Security check of this PC says it too: " + none.Detail);
            try
            {
                ReleaseSignature.KeyForTests = ReleaseSignature.PublicKeyText(key);
                string fp = ReleaseSignature.Fingerprint();
                T.Check(fp != null && fp.Length == 64, "words: the fingerprint is a SHA-256");
                T.Check(ReleaseSignature.StateText.Contains("has the release key") && ReleaseSignature.StateText.Contains(fp), "words: with a key the app names its fingerprint");
                T.Eq("signature and checksum", ReleaseSignature.CheckWords, "words: and the update card says signature and checksum");
                CheckLine good = PcSecurity.ReleaseLine(Facts(true));
                T.Check(good.Level == CheckLevel.Good && good.Title.Contains("TrackVice, LogVice and PolicyVice") && good.Detail.Contains(fp), "words: Security check of this PC shows the fingerprint to compare: " + good.Detail);
            }
            finally { ReleaseSignature.KeyForTests = null; }
            T.Check(Doc(Path.Combine("src", "Ui.AppUpdate.cs")).Contains("checks it against the release's \" + ReleaseSignature.CheckWords + \", and installs it."), "words: the update row uses these words");
            T.Check(Doc(Path.Combine("src", "Ui.Publish.cs")).Contains("MdmPackWords.DownloadDesc(tMdm.On, tPv.On, ReleaseSignature.Configured)"), "words: Update the agents says how a PolicyVice download would be checked");
            // The private key is never in the repository.
            foreach (string f in Directory.GetFiles(Root(), "*", SearchOption.TopDirectoryOnly))
                T.Check(!f.EndsWith(".key", StringComparison.OrdinalIgnoreCase) && !f.EndsWith(".pem", StringComparison.OrdinalIgnoreCase), "words: no key file in the repository: " + Path.GetFileName(f));
        }

        static int Count(string text, string part)
        {
            int n = 0, at = 0;
            while ((at = text.IndexOf(part, at, StringComparison.Ordinal)) >= 0) { n++; at += part.Length; }
            return n;
        }

        static string Root()
        {
            string dir = AppDomain.CurrentDomain.BaseDirectory;
            for (int k = 0; k < 6 && dir != null; k++)
            {
                if (File.Exists(Path.Combine(dir, "build.sh")) && Directory.Exists(Path.Combine(dir, "src"))) return dir;
                dir = Path.GetDirectoryName(dir.TrimEnd(Path.DirectorySeparatorChar));
            }
            return Directory.GetCurrentDirectory();
        }

        static string Doc(string path)
        {
            return File.ReadAllText(Path.Combine(Root(), path));
        }
    }
}
