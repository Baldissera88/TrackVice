namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Security.Cryptography;
    using System.Text;

    // agent/history.json: whether the agents of a place write history records. TrackVice publishes it, signed with the
    // update key, only once a lifecycle rule in that storage account deletes the records (trackvice-history in a
    // customer's own storage, trackvice-customers in Hosted storage). Without it, or with an older TrackVice that never
    // published one, agents write no history record, so no record is kept without a rule that deletes it. A file of its
    // own with its own title: agents verify agent/settings.json over a fixed text.
    public sealed class HistorySettings
    {
        public const string Name = "agent/history.json";
        public const string Title = "TrackVice history settings";
        public const int MaxJson = 4096;
        const string IsoFormat = "yyyy'-'MM'-'dd'T'HH':'mm':'ss'Z'";
        static readonly string[] Keys = { "history", "account", "days", "published", "signature" };

        public string History = "on";
        // The storage account whose rule deletes the records, lower case: the agents write only when they upload there.
        public string Account = "";
        public int Days = Retention.HistoryDays;
        public DateTime PublishedUtc;
        public string Signature;

        public bool On
        {
            get { return History == "on"; }
        }

        public static HistorySettings Make(string account, bool on, int days, DateTime nowUtc)
        {
            HistorySettings s = new HistorySettings();
            s.History = on ? "on" : "off";
            s.Account = (account ?? "").Trim().ToLowerInvariant();
            s.Days = days;
            DateTime u = nowUtc.ToUniversalTime();
            s.PublishedUtc = new DateTime(u.Year, u.Month, u.Day, u.Hour, u.Minute, u.Second, DateTimeKind.Utc);
            return s;
        }

        public byte[] Payload()
        {
            StringBuilder b = new StringBuilder();
            b.Append(Title).Append('\n');
            b.Append("history=").Append(History).Append('\n');
            b.Append("account=").Append(Account).Append('\n');
            b.Append("days=").Append(Days.ToString(CultureInfo.InvariantCulture)).Append('\n');
            b.Append("published=").Append(PublishedUtc.ToUniversalTime().ToString(IsoFormat, CultureInfo.InvariantCulture)).Append('\n');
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
            j.Open().Prop("history", History).Prop("account", Account).Prop("days", (long)Days)
                .Prop("published", PublishedUtc.ToUniversalTime().ToString(IsoFormat, CultureInfo.InvariantCulture)).Prop("signature", Signature).Close();
            return new UTF8Encoding(false).GetBytes(j.ToString());
        }

        public static HistorySettings Parse(byte[] json)
        {
            if (json == null || json.Length == 0) throw new StoreException(Name + " is empty.");
            if (json.Length > MaxJson) throw new StoreException(Name + " is too large to be one.");
            string text;
            try { text = new UTF8Encoding(false, true).GetString(json).TrimStart('﻿'); }
            catch (Exception) { throw new StoreException(Name + " is not UTF-8."); }
            bool complete;
            Dictionary<string, object> d = ImeJson.Parse(text, out complete) as Dictionary<string, object>;
            if (d == null || !complete) throw new StoreException(Name + " could not be read.");
            foreach (string k in d.Keys) if (Array.IndexOf(Keys, k) < 0) throw new StoreException(Name + " has a field it may not have.");
            HistorySettings s = new HistorySettings();
            s.History = ImeJson.Get(d, "history") as string ?? "";
            s.Account = ImeJson.Get(d, "account") as string ?? "";
            object n = ImeJson.Get(d, "days");
            long? days = n is long || n is double ? ImeJson.Long(n) : null;
            s.Days = days.HasValue && days.Value >= 0 && days.Value <= 100000 ? (int)days.Value : -1;
            s.Signature = ImeJson.Get(d, "signature") as string ?? "";
            string p = ImeJson.Get(d, "published") as string ?? "";
            DateTime t;
            if (LiveViewContract.Iso.IsMatch(p) && DateTime.TryParseExact(p, IsoFormat, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out t))
                s.PublishedUtc = DateTime.SpecifyKind(t, DateTimeKind.Utc);
            return s;
        }

        // The storage account of a blob link (the first label of its host), lower case; "" for a folder or a receiver.
        public static string AccountOf(string link)
        {
            Uri u;
            if (string.IsNullOrEmpty(link) || !Uri.TryCreate(link.Trim(), UriKind.Absolute, out u) || u.Scheme != Uri.UriSchemeHttps) return "";
            if (!u.Host.EndsWith(".blob.core.windows.net", StringComparison.OrdinalIgnoreCase) && u.Host.IndexOf(".blob.", StringComparison.OrdinalIgnoreCase) < 0) return "";
            return u.Host.Substring(0, u.Host.IndexOf('.')).ToLowerInvariant();
        }

        // Null when the agent writes history records by the file, else why not.
        public static string Refuse(byte[] raw, string publicKey, string upload, out HistorySettings settings)
        {
            settings = null;
            if (raw == null) return "There is no " + Name + " where the agent reads its updates, so it writes no history record.";
            HistorySettings s;
            try { s = Parse(raw); }
            catch (Exception ex) { return ex.Message; }
            bool ok;
            try { ok = s.Verify(publicKey); }
            catch (Exception ex) { return "The update signature cannot be used: " + ex.Message; }
            if (!ok) return Name + " is not signed with the update signature of this device.";
            if (s.History != "on" && s.History != "off") return Name + " is signed but history is not on or off.";
            if (s.Days < 1 || s.Days > 1000) return Name + " is signed but its days are not 1 to 1000.";
            if (s.PublishedUtc.Year < 2020) return Name + " is signed but has no time it was made.";
            string acct = AccountOf(upload);
            if (acct.Length == 0 || !string.Equals(acct, s.Account, StringComparison.Ordinal)) return Name + " is for another storage account than the one the agent uploads to.";
            settings = s;
            return null;
        }
    }

    // The agent's side: whether it may write history records now. It reads agent/history.json at most every 30 minutes
    // where it reads its updates. Off until a signed file says on for the storage account it uploads to.
    public sealed class HistoryGate
    {
        public static readonly TimeSpan Every = TimeSpan.FromMinutes(30);
        public Func<byte[]> Read;
        public string PublicKey = "", Upload = "";
        readonly Action<string> log;
        DateTime nextRead = DateTime.MinValue, newest = DateTime.MinValue;
        bool on;
        string said;
        public int Reads;

        public HistoryGate(Action<string> log)
        {
            this.log = log;
        }

        // The gate of an agent with an update key and link. Without them it is never on.
        public static HistoryGate For(string updateKey, string updateLink, string upload, Action<string> log)
        {
            HistoryGate g = new HistoryGate(log);
            g.Upload = upload ?? "";
            if (string.IsNullOrWhiteSpace(updateKey) || UpdateKeys.Problem(updateKey) != null || string.IsNullOrWhiteSpace(updateLink) || !Stores.IsUrl(updateLink)) return g;
            g.PublicKey = updateKey;
            ISessionStore place;
            try { place = Stores.Open(updateLink); }
            catch (Exception) { return g; }
            g.Read = delegate
            {
                try { return UpdateSource.Read(place, HistorySettings.Name, HistorySettings.MaxJson); }
                catch (StoreMissingException) { return null; }
            };
            return g;
        }

        public bool Allowed(DateTime nowUtc)
        {
            if (Read == null) return false;
            if (nowUtc < nextRead) return on;
            nextRead = nowUtc + Every;
            byte[] raw;
            try { raw = Read(); Reads++; }
            // Not read now: what was read before stays.
            catch (Exception) { return on; }
            HistorySettings s;
            string why = HistorySettings.Refuse(raw, PublicKey, Upload, out s);
            if (why == null && s.PublishedUtc < newest) why = HistorySettings.Name + " is older than the one the agent follows.";
            bool was = on;
            if (why == null) { newest = s.PublishedUtc; on = s.On; why = on ? null : "History records are off for this storage."; }
            else on = false;
            string text = on ? "History records: on." : "History records: off. " + why;
            if (log != null && (text != said || was != on)) log(text);
            said = text;
            return on;
        }

        public bool On
        {
            get { return on; }
        }
    }

    // The app's side: publishing agent/history.json.
    public static class HistoryFlag
    {
        public static byte[] Signed(string account, bool on, int days, RSACryptoServiceProvider key, DateTime nowUtc)
        {
            HistorySettings s = HistorySettings.Make(account, on, days, nowUtc);
            s.Sign(key);
            return s.ToJson();
        }

        // With a link or folder that can write where the agents read their updates.
        public static void Publish(ISessionStore place, string account, bool on, int days, RSACryptoServiceProvider key, DateTime nowUtc)
        {
            place.Put(HistorySettings.Name, Signed(account, on, days, key, nowUtc), null);
        }

        // With the account key, in the container trackvice-agent.
        public static void Publish(IWeb web, OwnStorage withKey, bool on, int days, RSACryptoServiceProvider key, DateTime nowUtc)
        {
            LiveViewPage.PutWithKey(web, withKey, Arm.AgentFiles, HistorySettings.Name, Signed(withKey.Account, on, days, key, nowUtc), "application/json", nowUtc);
        }

        // What a place has: null when there is no file, else the file (verified or not, see HistorySettings.Refuse).
        public static HistorySettings Read(ISessionStore place)
        {
            byte[] raw;
            try { raw = UpdateSource.Read(place, HistorySettings.Name, HistorySettings.MaxJson); }
            catch (StoreMissingException) { return null; }
            if (raw == null) return null;
            try { return HistorySettings.Parse(raw); }
            catch (StoreException) { return null; }
        }
    }
}
