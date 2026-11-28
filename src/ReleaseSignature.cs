namespace TrackVice
{
    using System;
    using System.Globalization;
    using System.Security.Cryptography;
    using System.Text;

    // The signature of a TrackVice release. SHA256SUMS.txt lists the hash of every file of a release, and
    // SHA256SUMS.txt.sig next to it is an RSA signature (PKCS #1 v1.5, SHA-256) over the exact bytes of that file, made
    // with the release key of the author. The private key stays with the author, off GitHub; the public key is built
    // into every TrackVice.exe. Someone who can change a release on GitHub, or the account that publishes it, can then
    // not make TrackVice install another file: they cannot sign the list of hashes.
    //
    // The signature is made with openssl and needs no code signing certificate. docs/RELEASE.md says how the key is
    // made and kept. Until the author puts the public key here, PublicKeyHex holds the placeholder and the check is not
    // configured: updates are checked against SHA256SUMS.txt alone, as in 2.1.1. A TrackVice built with a key refuses
    // every update that is not signed with it. There is no "trust the first signed release": the key is in the exe.
    public static class ReleaseSignature
    {
        public const string SigName = "SHA256SUMS.txt.sig";

        // The release key: the modulus of the RSA public key in hexadecimal, as "openssl rsa -noout -modulus" prints it
        // after "Modulus=". The exponent is 65537. Replace the placeholder with the output of that command (see
        // docs/RELEASE.md, "The release key").
        public const string PublicKeyHex = Placeholder;

        // RELEASE KEY NOT CONFIGURED. While PublicKeyHex is this text, Configured is false and updates are not checked for
        // a signature.
        public const string Placeholder = "NOT-CONFIGURED";

        // A release key is 3072 or 4096 bits. No key was ever made with less, so less is not taken.
        public const int MinBits = 3072, MaxBits = 4096;
        // The signature file is the bare signature: as long as the modulus, at most 512 bytes.
        public const int MaxSigBytes = MaxBits / 8;

        // Set by the tests only, to check the whole update with a key of their own.
        internal static string KeyForTests;

        static string Key
        {
            get { return KeyForTests ?? PublicKeyHex; }
        }

        public static bool Configured
        {
            get { return Modulus(Key) != null; }
        }

        // The modulus from its hexadecimal form, with or without "Modulus=" and white space, or null when it is not a
        // key of a size TrackVice takes.
        public static byte[] Modulus(string hex)
        {
            if (string.IsNullOrEmpty(hex)) return null;
            StringBuilder b = new StringBuilder();
            string t = hex.Trim();
            if (t.StartsWith("Modulus=", StringComparison.OrdinalIgnoreCase)) t = t.Substring("Modulus=".Length);
            foreach (char c in t)
            {
                if (c == ' ' || c == '\r' || c == '\n' || c == '\t' || c == ':') continue;
                if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F'))) return null;
                b.Append(c);
            }
            string h = b.ToString().TrimStart('0');
            if (h.Length % 2 == 1) h = "0" + h;
            int bytes = h.Length / 2;
            if (bytes * 8 < MinBits || bytes * 8 > MaxBits) return null;
            byte[] m = new byte[bytes];
            for (int i = 0; i < bytes; i++) m[i] = byte.Parse(h.Substring(2 * i, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            // A modulus has its top bit in the first byte and is odd.
            if (m[0] < 0x80 || (m[bytes - 1] & 1) == 0) return null;
            return m;
        }

        // True when sig is the signature of data with the key whose modulus is keyHex. PKCS #1 v1.5 with SHA-256: what
        // .NET Framework 4.5 can check (it has no PSS), and what "openssl dgst -sha256 -sign" makes. With the exponent
        // 65537 and the strict check of Windows (CryptoAPI compares the whole padded block), no forgery of v1.5 is known.
        // The exponent is not read from anywhere: a key with another one never verifies, and release.ps1 refuses it.
        public static bool Verify(byte[] data, byte[] sig, string keyHex)
        {
            byte[] modulus = Modulus(keyHex);
            if (data == null || sig == null || modulus == null || sig.Length != modulus.Length) return false;
            try
            {
                RSAParameters p = new RSAParameters();
                p.Modulus = modulus;
                p.Exponent = new byte[] { 1, 0, 1 };
                using (RSACryptoServiceProvider rsa = new RSACryptoServiceProvider())
                {
                    rsa.PersistKeyInCsp = false;
                    rsa.ImportParameters(p);
                    return rsa.VerifyData(data, "SHA256", sig);
                }
            }
            catch (CryptographicException) { return false; }
            catch (ArgumentException) { return false; }
        }

        // Null when the update may be installed: the key is not configured, or the list of hashes has a valid signature.
        // Otherwise why not, in words for the user.
        // The line release.ps1 writes at the end of SHA256SUMS.txt. It is signed with the hashes, so a signed list of an
        // older release cannot be published again as a newer one to take devices back to a version with a known flaw.
        public static string VersionLine(string version)
        {
            return "# TrackVice " + version;
        }

        public static string Problem(byte[] sums, byte[] sig, string version)
        {
            return Problem(sums, sig, version, Key);
        }

        public static string Problem(byte[] sums, byte[] sig, string version, string keyHex)
        {
            if (Modulus(keyHex) == null) return null;
            if (sig == null || sig.Length == 0) return "This release is not signed with the TrackVice release key, so it was not installed. Download it from the release page only if you trust it.";
            if (!Verify(sums, sig, keyHex)) return "The signature of this release does not match the TrackVice release key, so it was not installed. Someone may have changed the release.";
            if (!HasLine(sums, VersionLine(version))) return "The signed list of files is for another version than " + version + ", so it was not installed. Someone may have published an older release again.";
            return null;
        }

        // The text of a list of hashes, decoded one way for every reader: strict UTF-8, a byte order mark at the start left
        // out, null when the bytes are not UTF-8. The signature covers the bytes; the hashes and the version line are both
        // read from this one text, so two readers cannot see two different lists in the same signed bytes.
        public static string Text(byte[] sums)
        {
            if (sums == null) return null;
            int skip = sums.Length >= 3 && sums[0] == 0xEF && sums[1] == 0xBB && sums[2] == 0xBF ? 3 : 0;
            try { return new UTF8Encoding(false, true).GetString(sums, skip, sums.Length - skip); }
            catch (DecoderFallbackException) { return null; }
        }

        // Exactly one "# TrackVice ..." line, and it names this version.
        static bool HasLine(byte[] sums, string line)
        {
            string text = Text(sums);
            if (string.IsNullOrEmpty(line) || text == null) return false;
            int found = 0;
            bool same = false;
            foreach (string raw in text.Split('\n'))
            {
                string l = raw.TrimEnd('\r');
                if (!l.StartsWith("# TrackVice ", StringComparison.Ordinal)) continue;
                found++;
                same = string.Equals(l, line, StringComparison.Ordinal);
            }
            return found == 1 && same;
        }

        // ---------- for the tests, and for a key made with .NET ----------

        // The modulus of a key in the form PublicKeyHex takes.
        public static string PublicKeyText(RSACryptoServiceProvider key)
        {
            byte[] m = key.ExportParameters(false).Modulus;
            StringBuilder b = new StringBuilder();
            foreach (byte x in m) b.Append(x.ToString("X2", CultureInfo.InvariantCulture));
            return b.ToString();
        }

        public static byte[] Sign(byte[] data, RSACryptoServiceProvider key)
        {
            return key.SignData(data, "SHA256");
        }
    }
}
