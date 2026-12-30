namespace TrackVice.Tests
{
    using System;
    using System.IO;
    using System.Text;

    // 3.1.6, the security pass: the release key as the owner's steps make it. The modulus, the fingerprint and the
    // signatures below were made with openssl by the commands of docs/RELEASE.md with a key that was thrown away
    // afterwards (only its public half is here): what openssl writes is what TrackVice reads.
    public static class V316RevSecKeyTests
    {
        const string Modulus = "Modulus=DE3672F226CE80ADDAC0A162CD632EFD712D5C03CF5D92B59D4A0509F54369068CCE67F29BA78A1E612026C6940ABDF720259326F6FEBF76CE9A17786E67441495F56EF57624F63D4ADA48D7E75B94823A1CA3C1F50F1C0C84DA113313C6738B0929BBF84BD3684BCAB00B50B6358ADF9BDFFFBCA3D18D003B21F13C5A2531E386A2A2DFDE066BA681D5C68DA74652ED60816EB3AE0F9C4768B380724FD05BA9E9109DAF6633B426B819AD55FB51BC98A95EF9A4C90A714EBDB8AC3F17B17385A556F87172AAD4D424C0FBE7F4CA0B9E029C2F539037AE32D858C1B223A561E1EC4729BF172EDADF0BB3F233DFA495C6A7CA6E5526A7654549D5417A9FBB439BDB6B3A3B3CA71DB60356BB5D0426700AF3E95C18B5D4F9141DFA74611CBA5819D6D047708C0B78ACECF472A6DBF697428925562EB2E7B589AE668ED05DDDE94B0AF6A520A55E2FA1DD19569A7955E8B42CE1EDF6C4302AF9D8FBC3FB16B7C8DD8802859F89416FFE3DD16D04C1F0297494BBC292550D9220EF92FBB52A9F1DFB";
        const string Fingerprint = "F24FBCB0A468C346671C2B7C6ADF4B46B5B0EB1A2F2A7F6354FD9F8A93C6F7A9";
        // openssl dgst -sha256 -sign key -sigopt rsa_padding_mode:pkcs1
        const string Sig = "2Czyv87UgCKZP2YFfiTRJq6s3ZWbO8LKws3haRyFck76LEVKOYzq0/IBmY7JJ0R/uNAadFyICHLkG+6EkpPjowlMyLQZpqkarZnj5YNlhm25wZqGama8bk0Zunb4lFPe1gv3357s70uhzgtdotAPiRSoa/tMZYDPmCS1f9G6lrOaDSnadYYvkOogufmcV7V773WBM2ZbA4/GgQGqmbUG5otapIWbCOrRS2V/HtTZ3L1EQPxaDph19j6cOjfeni+kVXTOFWnR7OZMmJPOqNIwO20mFV0wfiBmF8SBFZzBmvAI9rZT9cia/LdkRcP8JxPZeww522ZESDKoXWtyWA2yLT/DCP9gYce6bPQ7EtIkT//hR6AH2jE1R/EObI4ZQZVf/D0jifejQw69iD75vv0FeV05q9LQfYN5RzC6z4VoG7oAKU8bHm8HYFSXL5sGX/9Ot3JzMFnaG7aPhCyuF48hhOAydQPyK6H7fSVT4ZriSZKd9/MJqPHHpfOw7KDFkfvR";
        // The same with rsa_padding_mode:pss, which TrackVice does not take.
        const string Pss = "pq+4osb2a8AqyLZq8f8M4Jv5w2DVh8ZxM+orZbxNFh4f8KUR1aDWRmn/4PILYKGkPm9EHI1hEE9iP+6Vu1x7FpvU28IcPSEjFHtd0Ze9rYCXb8YPNcqIR+hRkcxypyNNkdOrxEcgaodAZogOMd9hsn3vuND529IOthFn3eTGzm4/TATtXmqYRlv9z1jhy2w9hhCCRdFaRNlNdwKzl6GwFUW3lvY+Zb8tnrr44RVCjJCxCe36Ssd9pdB3giq+OOEZvmHuhD+LDaK6fCXZ+EHUfDORj5q1Hr+56CkLtiCNqSbenS5D+7F/qisjLPALPqSob7ULOoFbnFFat4y80yYNo1oRoGds5yqNhp8WnUIQEA86f6ZYUmC7oJtmHXzS2ltbm3tk4vNTyK5jp27yNlRt5lzWCwwey5BHnDBWGLjOQOsCuzeMDgWa2FEVt3MS4m2X9G5mk0ukuJ0Egothxd3Sy51oQmSEDidp6Ojsy5c8M8gQF357eCXob3XlUAawhyC7";
        const string Sums = "2c26b46b68ffc68ff99b453c1d30413413422d706483bfa0f98a5e886266e7ae  PolicyVice.exe\n# PolicyVice 2.3.0\n";

        public static void Run()
        {
            byte[] sums = Encoding.ASCII.GetBytes(Sums), sig = Convert.FromBase64String(Sig);
            T.Check(ReleaseSignature.Modulus(Modulus) != null, "key: the line openssl prints with -modulus is taken as it is");
            T.Eq(Fingerprint, ReleaseSignature.Fingerprint(Modulus), "key: the fingerprint is the SHA-256 of the DER file openssl writes");
            T.Eq(null, ReleaseSignature.Problem(sums, sig, "PolicyVice", "2.3.0", Modulus), "key: a signature made with openssl dgst -sha256 -sign is valid");
            T.Check(ReleaseSignature.Problem(sums, Convert.FromBase64String(Pss), "PolicyVice", "2.3.0", Modulus) != null, "key: a PSS signature is refused");
            T.Check(ReleaseSignature.Problem(sums, sig, "PolicyVice", "2.3.1", Modulus) != null, "key: the list of 2.3.0 is refused for 2.3.1");
            T.Check(ReleaseSignature.Problem(sums, sig, "PolicyVice", "2.3", Modulus) != null && ReleaseSignature.Problem(sums, sig, "PolicyVice", "2.3.0 ", Modulus) != null, "key: the version must be the whole line");
            T.Check(ReleaseSignature.Problem(sums, sig, "LogVice", "2.3.0", Modulus) != null && ReleaseSignature.Problem(sums, sig, "TrackVice", "2.3.0", Modulus) != null, "key: the list of one tool is refused for another");
            T.Check(ReleaseSignature.Problem(sums, sig, "Policy", "Vice 2.3.0", Modulus) != null, "key: a product and version that only together make the line are refused");
            T.Check(ReleaseSignature.Problem(sums, null, "PolicyVice", "2.3.0", Modulus) != null && ReleaseSignature.Problem(sums, new byte[0], "PolicyVice", "2.3.0", Modulus) != null, "key: no signature is refused once there is a key");
            byte[] more = Encoding.ASCII.GetBytes(Sums + "0000000000000000000000000000000000000000000000000000000000000000  PolicyVice.exe\n");
            T.Check(ReleaseSignature.Problem(more, sig, "PolicyVice", "2.3.0", Modulus) != null, "key: a line added after signing is refused");
            byte[] cut = new byte[sig.Length - 1];
            Array.Copy(sig, cut, cut.Length);
            byte[] longer = new byte[sig.Length + 1];
            Array.Copy(sig, longer, sig.Length);
            T.Check(ReleaseSignature.Problem(sums, cut, "PolicyVice", "2.3.0", Modulus) != null && ReleaseSignature.Problem(sums, longer, "PolicyVice", "2.3.0", Modulus) != null, "key: a signature of another length is refused");
            T.Check(ReleaseSignature.Problem(sums, Encoding.ASCII.GetBytes(Sig), "PolicyVice", "2.3.0", Modulus) != null, "key: the signature as Base64 text is refused: the file is the bare signature");

            // Every caller goes through the one check, and none falls back to the checksum alone when there is a key.
            string old = ReleaseSignature.KeyForTests;
            ReleaseSignature.KeyForTests = Modulus;
            try
            {
                T.Check(ReleaseSignature.Configured && ReleaseSignature.CheckWords == "signature and checksum", "key: with a key the app says signature and checksum");
                T.Eq(Sums, ReleaseSignature.CheckedSums(sums, sig, "PolicyVice", "2.3.0"), "key: the checked list is the signed text");
                foreach (byte[] bad in new byte[][] { null, new byte[0], Convert.FromBase64String(Pss) })
                {
                    bool threw = false;
                    try { ReleaseSignature.CheckedSums(sums, bad, "PolicyVice", "2.3.0"); }
                    catch (InvalidOperationException) { threw = true; }
                    T.Check(threw, "key: with a key, a list without a valid signature is never returned");
                }
                bool refused = false;
                try { AppUpdate.SignedSums(sums, sig, "2.3.0"); }
                catch (InvalidOperationException) { refused = true; }
                T.Check(refused, "key: TrackVice's own update does not take the list of PolicyVice");
            }
            finally { ReleaseSignature.KeyForTests = old; }

            // Without a key: as 3.1.5, and it says checksum only.
            T.Check(!ReleaseSignature.Configured && ReleaseSignature.PublicKeyHex == ReleaseSignature.Placeholder, "key: this build has no key yet");
            T.Eq(Sums, ReleaseSignature.CheckedSums(sums, null, "PolicyVice", "9.9.9"), "key: without a key the list is taken as it is, as before");
            T.Check(ReleaseSignature.CheckWords.StartsWith("checksum only", StringComparison.Ordinal) && ReleaseSignature.StateText.Contains("checksum only") && ReleaseSignature.Fingerprint() == null, "key: without a key the app says checksum only and shows no fingerprint");

            // The three downloads read the list through the shared check, and nowhere else is a list read for a download.
            string app = File.ReadAllText(Path.Combine("src", "AppUpdate.cs")), tool = File.ReadAllText(Path.Combine("src", "LogViceGet.cs")), pack = File.ReadAllText(Path.Combine("src", "MdmPack.cs"));
            T.Check(app.Contains("string sums = SignedSums(ReadCapped(sumsPath, MaxSums, SumsName), SignatureOf(r, dir), r.Latest);") && app.Contains("return ReleaseSignature.CheckedSums(sums, sig, ReleaseSignature.Product, version);"), "key: the app update reads the list through the shared check");
            T.Check(tool.Contains("if (!ReleaseSignature.Configured) return AppUpdate.ReadSums(sumsPath);") && tool.Contains("return ReleaseSignature.CheckedSums(File.ReadAllBytes(sumsPath), sig, Name, r.Version);"), "key: LogVice and PolicyVice read the list through the shared check");
            T.Check(System.Text.RegularExpressions.Regex.Matches(tool, @"AppUpdate\.ReadSums\(").Count == 1 && !pack.Contains("ReadSums(") && pack.Contains("ToolGet.PolicyVice.GetExe(r, work,"), "key: the agent's download of PolicyVice is the same download, and no other place reads a list");

            // The steps for the owner name the same commands this test's values were made with.
            string steps = File.ReadAllText(Path.Combine("docs", "RELEASE.md")), release = File.ReadAllText("release.ps1");
            T.Check(steps.Contains("-noout -modulus") && release.Contains("'dgst', '-sha256', '-sign'") && release.Contains("'rsa_padding_mode:pkcs1'"), "key: docs/RELEASE.md and release.ps1 use the openssl commands these values were made with");
        }
    }
}
