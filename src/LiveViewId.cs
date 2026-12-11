namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Security.Cryptography;
    using System.Text;

    // The name of a device's live summary blob: d/<did>.json. did is an HMAC of the device's hardware ID with the
    // customer's salt, so the name is the same for every deployment of the device, says nothing about the hardware, and
    // cannot be guessed or linked across customers. A device without a hardware ID gets one from its session only.
    public static class LiveViewId
    {
        public const string FromUuid = "uuid", FromMac = "mac", FromSession = "sid";
        const string Base30 = "ABCDEFGHJKMNPQRSTVWXYZ23456789";

        // The salt of live.json: 16 bytes, base64url without padding. Null when it is not one.
        public static byte[] Salt(string text)
        {
            byte[] b = LiveViewLink.FromBase64Url(text);
            return b != null && b.Length == 16 ? b : null;
        }

        public static string NewSalt()
        {
            byte[] b = new byte[16];
            using (RandomNumberGenerator r = RandomNumberGenerator.Create()) r.GetBytes(b);
            return LiveViewLink.ToBase64Url(b);
        }

        public static string Hmac(byte[] salt, string source)
        {
            using (HMACSHA256 h = new HMACSHA256(salt))
            {
                byte[] d = h.ComputeHash(Encoding.UTF8.GetBytes(source));
                StringBuilder s = new StringBuilder(32);
                for (int i = 0; i < 16; i++) s.Append(d[i].ToString("x2"));
                return s.ToString();
            }
        }

        // The did of a device and where it came from: the SMBIOS UUID, else the lowest wired MAC address (as TsId takes
        // them), else the session.
        public static string Derive(byte[] salt, IDeviceIdSource src, string sid, out string source)
        {
            string uuid = null;
            try { uuid = src == null ? null : src.SmbiosUuid(); }
            catch (Exception) { uuid = null; }
            uuid = (uuid ?? "").Trim().Trim('{', '}').ToUpperInvariant();
            if (uuid.Length >= 32 && !TsId.IsBogus(uuid))
            {
                source = FromUuid;
                return Hmac(salt, "uuid:" + uuid);
            }
            List<string> macs = null;
            try { macs = src == null ? null : src.WiredMacs(); }
            catch (Exception) { macs = null; }
            string best = TsId.LowestMac(macs);
            if (best != null)
            {
                source = FromMac;
                return Hmac(salt, "mac:" + best);
            }
            source = FromSession;
            return ForSession(salt, sid);
        }

        // The did of one session only: for a device without a hardware ID, and for links to a device whose agent was older.
        public static string ForSession(byte[] salt, string sid)
        {
            return Hmac(salt, "sid:" + (sid ?? ""));
        }

        // Four base30 characters of SHA-256(prefix + value), big-endian, least significant digit first. Base30 has no
        // 0, 1, I, L, O or U, so the code reads aloud without mix-ups.
        static string Code(string prefix, string value)
        {
            byte[] h;
            using (SHA256 sha = SHA256.Create()) h = sha.ComputeHash(Encoding.UTF8.GetBytes(prefix + (value ?? "")));
            uint n = ((uint)h[0] << 24) | ((uint)h[1] << 16) | ((uint)h[2] << 8) | h[3];
            StringBuilder b = new StringBuilder(4);
            for (int i = 0; i < 4; i++) { b.Append(Base30[(int)(n % 30)]); n /= 30; }
            return b.ToString();
        }

        // The four characters of a deployment: base30 of the first 4 bytes of SHA-256("ref:" + sid).
        public static string Code(string sid)
        {
            return Code("ref:", sid);
        }

        // The four characters of a device: from its live view ID, so they stay when the device is renamed (MININT-...
        // to its final name) and say nothing of the name, also when names are hidden.
        public static string DeviceCode(string did)
        {
            return Code("dev:", did);
        }

        // "7KQM · 5V6W": the device, then the deployment. Ctrl+K finds a device by either.
        public static string Reference(string did, string sid)
        {
            return DeviceCode(did) + " · " + Code(sid);
        }

        // The reference code of a session from the key a list has for it, such as sessions/<id>.json.gz, so Ctrl+K finds a
        // device by the reference a user reads from the live view page. Null when the key names no session.
        public static string CodeOfKey(string key)
        {
            string k = key ?? "";
            int slash = k.LastIndexOf('/');
            if (slash >= 0) k = k.Substring(slash + 1);
            if (k.EndsWith(".json.gz", StringComparison.Ordinal)) k = k.Substring(0, k.Length - 8);
            if (k.Length == 0 || k.Length > 80) return null;
            return Code(LiveViewWriter.LiveSid(k));
        }

        // "Device 7F3A9C1B": for customers whose device names hold user names. The first 8 hex of SHA-256(salt + name).
        public static string HashedName(byte[] salt, string name)
        {
            byte[] n = Encoding.UTF8.GetBytes((name ?? "").Trim().ToUpperInvariant());
            byte[] all = new byte[(salt == null ? 0 : salt.Length) + n.Length];
            if (salt != null) Buffer.BlockCopy(salt, 0, all, 0, salt.Length);
            Buffer.BlockCopy(n, 0, all, salt == null ? 0 : salt.Length, n.Length);
            byte[] h;
            using (SHA256 sha = SHA256.Create()) h = sha.ComputeHash(all);
            StringBuilder b = new StringBuilder("Device ");
            for (int i = 0; i < 4; i++) b.Append(h[i].ToString("X2"));
            return b.ToString();
        }

        // The first 12 hex of SHA-256 of an item's key: stable across writes, and it hides paths and IDs in the key.
        public static string ItemId(string key)
        {
            byte[] h;
            using (SHA256 sha = SHA256.Create()) h = sha.ComputeHash(Encoding.UTF8.GetBytes(key ?? ""));
            StringBuilder b = new StringBuilder(12);
            for (int i = 0; i < 6; i++) b.Append(h[i].ToString("x2"));
            return b.ToString();
        }
    }
}
