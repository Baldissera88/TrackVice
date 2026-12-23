namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Security.Cryptography;
    using System.Text;

    // agent/live.json: whether the agents of a customer write a live summary, where to, and what they may put in it.
    // Signed with the update key like agent/settings.json, with its own title, so no other signed file is ever one.
    // A separate file: agents before 2.8 verify settings.json over a fixed text and would refuse new fields there.
    public sealed class LiveViewSettings
    {
        public const string Name = LiveViewContract.SettingsName;
        public const string Title = "TrackVice live view settings";
        const string IsoFormat = "yyyy'-'MM'-'dd'T'HH':'mm':'ss'Z'";

        public string Live = "on";
        public string Upload = "";
        public string Salt = "";
        public string User = "hide", Device = "show", Details = "off";
        public int Interval = LiveViewContract.DefaultInterval;
        public string Org = "", SharedBy = "";
        // The customer's deployment history for the agents' time left (LiveViewHistory), or empty.
        public string History = "";
        public DateTime PublishedUtc;
        public string Signature;

        public bool On
        {
            get { return Live == "on"; }
        }

        public static string Time(DateTime t)
        {
            return t.ToUniversalTime().ToString(IsoFormat, CultureInfo.InvariantCulture);
        }

        // Whole seconds, so the time in the file and the one signed are the same.
        public static DateTime Whole(DateTime t)
        {
            DateTime u = t.ToUniversalTime();
            return new DateTime(u.Year, u.Month, u.Day, u.Hour, u.Minute, u.Second, DateTimeKind.Utc);
        }

        // The exact text that is signed: UTF-8, \n line ends, one at the end.
        public byte[] Payload()
        {
            StringBuilder b = new StringBuilder();
            b.Append(Title).Append('\n');
            b.Append("live=").Append(Live).Append('\n');
            b.Append("upload=").Append(Upload).Append('\n');
            b.Append("salt=").Append(Salt).Append('\n');
            b.Append("user=").Append(User).Append('\n');
            b.Append("device=").Append(Device).Append('\n');
            b.Append("details=").Append(Details).Append('\n');
            b.Append("interval=").Append(Interval.ToString(CultureInfo.InvariantCulture)).Append('\n');
            b.Append("org=").Append(Uri.EscapeDataString(Org ?? "")).Append('\n');
            b.Append("sharedby=").Append(Uri.EscapeDataString(SharedBy ?? "")).Append('\n');
            b.Append("history=").Append(LiveViewPage.Sha256(new UTF8Encoding(false).GetBytes(History ?? ""))).Append('\n');
            b.Append("published=").Append(Time(PublishedUtc)).Append('\n');
            return new UTF8Encoding(false).GetBytes(b.ToString());
        }

        public void Sign(RSACryptoServiceProvider key)
        {
            if (key.KeySize < UpdateManifest.KeyBits) throw new ArgumentException("The update signature is shorter than " + UpdateManifest.KeyBits + " bits.");
            Signature = Convert.ToBase64String(key.SignData(Payload(), "SHA256"));
        }

        public bool Verify(string publicKey)
        {
            if (string.IsNullOrEmpty(Signature)) return false;
            byte[] sig;
            try { sig = Convert.FromBase64String(Signature); }
            catch (FormatException) { return false; }
            using (RSACryptoServiceProvider rsa = UpdateKeys.FromPublic(publicKey))
                return rsa.VerifyData(Payload(), "SHA256", sig);
        }

        public byte[] ToJson()
        {
            LiveJson j = new LiveJson();
            j.Open().Prop("live", Live).Prop("upload", Upload).Prop("salt", Salt).Prop("user", User).Prop("device", Device).Prop("details", Details)
                .Prop("interval", (long)Interval).Prop("org", Org).Prop("sharedby", SharedBy).Prop("history", History ?? "").Prop("published", Time(PublishedUtc)).Prop("signature", Signature).Close();
            return new UTF8Encoding(false).GetBytes(j.ToString());
        }

        static readonly string[] Keys = { "live", "upload", "salt", "user", "device", "details", "interval", "org", "sharedby", "history", "published", "signature" };

        // Reads the file. Throws StoreException when it is not one. Nothing is checked beyond its shape: see Refuse.
        public static LiveViewSettings Parse(byte[] json)
        {
            if (json == null || json.Length == 0) throw new StoreException(Name + " is empty.");
            if (json.Length > LiveViewContract.MaxSettings) throw new StoreException(Name + " has " + json.Length + " bytes, which is too large to be one.");
            string text;
            try { text = new UTF8Encoding(false, true).GetString(json).TrimStart('\uFEFF'); }
            catch (Exception) { throw new StoreException(Name + " is not UTF-8."); }
            bool complete;
            Dictionary<string, object> d = ImeJson.Parse(text, out complete) as Dictionary<string, object>;
            if (d == null || !complete) throw new StoreException(Name + " could not be read.");
            foreach (string k in d.Keys) if (Array.IndexOf(Keys, k) < 0) throw new StoreException(Name + " has a field it may not have: " + LiveViewText.Clean(k, 40) + ".");
            LiveViewSettings s = new LiveViewSettings();
            s.Live = Str(d, "live");
            s.Upload = Str(d, "upload");
            s.Salt = Str(d, "salt");
            s.User = Str(d, "user");
            s.Device = Str(d, "device");
            s.Details = Str(d, "details");
            long? n = ImeJson.Get(d, "interval") is long || ImeJson.Get(d, "interval") is double ? ImeJson.Long(ImeJson.Get(d, "interval")) : null;
            s.Interval = n.HasValue && n.Value >= int.MinValue && n.Value <= int.MaxValue ? (int)n.Value : -1;
            s.Org = Str(d, "org");
            s.SharedBy = Str(d, "sharedby");
            s.History = Str(d, "history");
            s.Signature = Str(d, "signature");
            DateTime t;
            string p = Str(d, "published");
            if (LiveViewContract.Iso.IsMatch(p) && DateTime.TryParseExact(p, IsoFormat, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out t))
                s.PublishedUtc = DateTime.SpecifyKind(t, DateTimeKind.Utc);
            return s;
        }

        static string Str(Dictionary<string, object> d, string k)
        {
            return ImeJson.Get(d, k) as string ?? "";
        }

        // Null when the agent follows the file, else why it is ignored. newestUtc: the newest file the agent accepted, so an
        // older one put back is refused. agentRead and sessionUpload: the device's own links; the live link must be on the
        // same storage account.
        public static string Refuse(byte[] raw, string publicKey, DateTime newestUtc, string agentRead, string sessionUpload, DateTime nowUtc, out LiveViewSettings settings)
        {
            settings = null;
            LiveViewSettings s;
            try { s = Parse(raw); }
            catch (Exception ex) { return ex.Message; }
            bool ok;
            try { ok = s.Verify(publicKey); }
            catch (Exception ex) { return "The update signature cannot be used: " + ex.Message; }
            if (!ok) return Name + " is not signed with the update signature of this device.";
            string bad = s.Problem();
            if (bad != null) return Name + " is signed but " + bad;
            if (s.PublishedUtc < newestUtc) return Name + " is older than the one the agent follows.";
            if (s.On)
            {
                string up = CheckUpload(s.Upload, agentRead, sessionUpload, nowUtc);
                if (up != null) return Name + " is signed but its upload link is refused: " + up;
            }
            settings = s;
            return null;
        }

        // Null when every value is one of those allowed, else what is wrong.
        public string Problem()
        {
            if (Live != "on" && Live != "off") return "live is not on or off.";
            if (!LiveViewContract.In(LiveViewContract.UserModes, User)) return "user is not hide, first or full.";
            if (!LiveViewContract.In(LiveViewContract.DeviceModes, Device)) return "device is not show or hash.";
            if (!LiveViewContract.In(LiveViewContract.DetailModes, Details)) return "details is not off or on.";
            if (Interval < LiveViewContract.MinInterval || Interval > LiveViewContract.MaxInterval) return "interval is not 10 to 120 seconds.";
            if (LiveViewId.Salt(Salt) == null) return "salt is not 16 bytes.";
            if (PublishedUtc.Year < 2020) return "it has no time it was made.";
            if (LiveViewHistory.Parse(History) == null) return "its history is not a list.";
            foreach (string v in new string[] { Org, SharedBy })
            {
                if (v == null) return "a name is missing.";
                string c = LiveViewText.Clean(v, 1000);
                if (c.Length > LiveViewContract.CapOrg) return "a name is longer than " + LiveViewContract.CapOrg + " characters.";
            }
            return null;
        }

        // The live upload link: https, on the account of the device's agent-read link and its session upload link, the
        // container trackvice-live itself, exactly the SAS fields TrackVice signs, a live-up policy, not expired.
        public static string CheckUpload(string upload, string agentRead, string sessionUpload, DateTime nowUtc)
        {
            Uri u, a, s;
            if (!Uri.TryCreate(upload ?? "", UriKind.Absolute, out u) || u.Scheme != Uri.UriSchemeHttps) return "it is not an https link.";
            if (u.UserInfo.Length > 0 || u.Fragment.Length > 0 || !u.IsDefaultPort) return "it is not a plain storage link.";
            if (!Uri.TryCreate(agentRead ?? "", UriKind.Absolute, out a) || !string.Equals(a.Host, u.Host, StringComparison.OrdinalIgnoreCase)) return "it is not on the storage account the agent reads its updates from.";
            if (!Uri.TryCreate(sessionUpload ?? "", UriKind.Absolute, out s) || !string.Equals(s.Host, u.Host, StringComparison.OrdinalIgnoreCase)) return "it is not on the storage account the agent uploads to.";
            if (u.AbsolutePath != "/" + LiveViewContract.LiveContainer) return "it does not point at the container " + LiveViewContract.LiveContainer + ".";
            Dictionary<string, string> q = LiveViewLink.ParseQuery(u.Query.TrimStart('?'));
            if (q == null || q.Count != LiveViewContract.UploadKeys.Length) return "its fields are not the ones TrackVice signs.";
            foreach (string k in LiveViewContract.UploadKeys) if (!q.ContainsKey(k)) return "its fields are not the ones TrackVice signs.";
            if (q["sr"] != "c") return "it is not a container link.";
            if (!LiveViewContract.UpPolicy.IsMatch(q["si"])) return "it does not name a live-up policy.";
            if (q["spr"] != "https") return "it is not https only.";
            DateTime se;
            if (!LiveViewLink.TryTime(q["se"], out se)) return "its expiry is not a time.";
            if (se <= nowUtc) return "it has expired.";
            return null;
        }
    }
}
