namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Text;

    // live/names.json in trackvice-web: the names of platform scripts, remediations and apps that a device only knows by
    // ID, for the live view page. TrackVice writes it with the account key when it publishes the page or makes or renews
    // links, and in the background with its own write link for this one blob, from the names it read from Intune for the
    // customer. The agents' upload link is for trackvice-live and cannot change it. It holds item IDs (the same hashes the
    // summaries use) and the label a device shows for a script or remediation, each with a name: no user, device or
    // tenant data. A device or customer link carries a second signature (n) for this one blob, read only, under the same
    // policy and times, mirrored on trackvice-web. The page treats it as untrusted text and falls back to the ID.
    public static class LiveViewNames
    {
        public const string Blob = LiveViewContract.NamesBlob;
        public const string Schema = "trackvice.live.names/1";
        public const int MaxEntries = 2000;
        public const int MaxBytes = 128 * 1024;
        // Only names of items seen in the customer's agent uploads of this many days.
        public const int SeenDays = 7;
        // The kept write link writes the file at most this often, and an unchanged file at most once a day.
        public static readonly TimeSpan RefreshEvery = TimeSpan.FromHours(3);
        public static readonly TimeSpan SameEvery = TimeSpan.FromDays(1);

        // The names of the items seen in the last SeenDays (AgentSeenStore), by item key.
        public static Dictionary<string, string> OnlySeen(Dictionary<string, string> names, Dictionary<string, DateTime> seen, DateTime nowUtc)
        {
            Dictionary<string, string> r = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (names == null || seen == null) return r;
            foreach (KeyValuePair<string, string> kv in names)
            {
                DateTime t;
                if (seen.TryGetValue(kv.Key, out t) && nowUtc - t < TimeSpan.FromDays(SeenDays) && t <= nowUtc.AddMinutes(10)) r[kv.Key] = kv.Value;
            }
            return r;
        }

        // A short hash of the names in a file, without the time it was written, to tell an unchanged file.
        public static string Hash(Dictionary<string, string> byKey)
        {
            byte[] b = Build(byKey, new DateTime(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc));
            return b == null ? "" : LiveViewPage.Sha256(b).Substring(0, 16);
        }

        // True when the upload link may write the file now: never written, or RefreshEvery since the last write and the
        // names changed, or SameEvery since then.
        public static bool RefreshDue(DateTime lastUtc, string lastHash, string hash, DateTime nowUtc)
        {
            if (string.IsNullOrEmpty(hash)) return false;
            if (lastUtc == DateTime.MinValue || lastUtc > nowUtc.AddMinutes(10)) return true;
            TimeSpan since = nowUtc - lastUtc;
            if (since < RefreshEvery) return false;
            return hash != lastHash || since >= SameEvery;
        }

        // The kept write link when it is TrackVice's own link for names.json (NamesWrite): https, that blob, write only,
        // no policy. Null otherwise, so no other link is ever used for it.
        public static string WriteUrl(string link)
        {
            string u = (link ?? "").Trim();
            int q = u.IndexOf('?');
            if (q < 0 || !u.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) return null;
            if (!u.Substring(0, q).EndsWith("/" + LiveViewContract.WebContainer + "/" + Blob, StringComparison.Ordinal)) return null;
            Dictionary<string, string> p = LiveViewLink.ParseQuery(u.Substring(q + 1));
            if (p == null || p.ContainsKey("si") || !p.ContainsKey("sp") || p["sp"] != "w" || !p.ContainsKey("sr") || p["sr"] != "b" || !p.ContainsKey("sig")) return null;
            return u;
        }

        // When the kept write link ends, or MinValue.
        public static DateTime WriteEnds(string link)
        {
            string u = WriteUrl(link);
            if (u == null) return DateTime.MinValue;
            Dictionary<string, string> p = LiveViewLink.ParseQuery(u.Substring(u.IndexOf('?') + 1));
            DateTime t;
            return p.ContainsKey("se") && LiveViewLink.TryTime(p["se"], out t) ? t : DateTime.MinValue;
        }

        // Writes the file with the kept write link: no Azure sign-in. Never throws. True when it was written.
        public static bool WriteWithLink(IWeb web, string link, Dictionary<string, string> byKey, DateTime nowUtc)
        {
            try
            {
                string url = WriteUrl(link);
                byte[] data = Build(byKey, nowUtc);
                if (web == null || url == null || data == null || WriteEnds(link) <= nowUtc) return false;
                WebCall c = new WebCall();
                c.Method = "PUT";
                c.Url = url;
                c.ContentType = LiveViewContract.ReadType;
                c.Body = data;
                c.Headers["x-ms-blob-type"] = "BlockBlob";
                c.Headers["x-ms-blob-content-type"] = LiveViewContract.ReadType;
                c.Headers["x-ms-version"] = LiveViewSas.Version;
                WebReply r = web.Send(c);
                return r != null && (r.Status == 201 || r.Status == 200);
            }
            catch (Exception) { return false; }
        }

        // The file, or null when there is no name to write. Entries are sorted, so the same names give the same bytes,
        // and the file stops growing at MaxEntries or MaxBytes.
        public static byte[] Build(Dictionary<string, string> byKey, DateTime nowUtc)
        {
            if (byKey == null) return null;
            SortedDictionary<string, string> items = new SortedDictionary<string, string>(StringComparer.Ordinal);
            SortedDictionary<string, string> labels = new SortedDictionary<string, string>(StringComparer.Ordinal);
            List<string> keys = new List<string>(byKey.Keys);
            keys.Sort(StringComparer.Ordinal);
            foreach (string key in keys)
            {
                string kind;
                string id = AgentNames.IdOf(key, out kind);
                if (id == null) continue;
                string name = LiveViewText.Clean(AgentNames.Clean(byKey[key]) ?? "", LiveViewContract.CapName);
                if (string.IsNullOrEmpty(name)) continue;
                items[LiveViewId.ItemId(AgentNames.KeyOf(kind, id))] = name;
                if (kind == AgentNames.Scripts) labels[MdmWatch.ScriptName(id)] = name;
                else if (kind == AgentNames.Remediations) labels[RemediationKeys.Name(id)] = name;
            }
            if (items.Count == 0) return null;
            int entries = 0, bytes = 128;
            Dictionary<string, string> keepItems = new Dictionary<string, string>(StringComparer.Ordinal), keepLabels = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (KeyValuePair<string, string> kv in items)
            {
                int size = Size(kv.Key, kv.Value);
                if (entries >= MaxEntries || bytes + size > MaxBytes) break;
                keepItems[kv.Key] = kv.Value;
                entries++;
                bytes += size;
            }
            foreach (KeyValuePair<string, string> kv in labels)
            {
                int size = Size(kv.Key, kv.Value);
                if (entries >= MaxEntries || bytes + size > MaxBytes) break;
                keepLabels[kv.Key] = kv.Value;
                entries++;
                bytes += size;
            }
            LiveJson j = new LiveJson();
            j.Open().Prop("schema", Schema).Prop("written", LiveViewSettings.Time(nowUtc));
            j.Key("items").Open();
            foreach (KeyValuePair<string, string> kv in items) if (keepItems.ContainsKey(kv.Key)) j.Prop(kv.Key, kv.Value);
            j.Close();
            j.Key("labels").Open();
            foreach (KeyValuePair<string, string> kv in labels) if (keepLabels.ContainsKey(kv.Key)) j.Prop(kv.Key, kv.Value);
            j.Close();
            j.Close();
            return new UTF8Encoding(false).GetBytes(j.ToString());
        }

        // The bytes an entry takes at most, escaped.
        static int Size(string k, string v)
        {
            return LiveJson.Str(k).Length + LiveJson.Str(v).Length * 3 + 2;
        }

        // Writes the file with the account key when the window gave names for it, and hands the window a new write link
        // for the background refresh. Never throws: the page shows IDs without it, and a link or a page must not fail
        // for it. True when it was written.
        public static bool Write(IWeb web, LiveViewAccount acct, DateTime nowUtc)
        {
            if (web == null || acct == null || acct.Names == null || string.IsNullOrEmpty(acct.Key)) return false;
            try
            {
                byte[] data = Build(acct.Names, nowUtc);
                if (data == null) return false;
                LiveViewPage.PutWithKey(web, acct.Own(), LiveViewContract.WebContainer, Blob, data, LiveViewContract.ReadType, nowUtc);
                Action<string> keep = acct.KeepNamesLink;
                if (keep != null) { try { keep(LiveViewSas.NamesWrite(acct.BlobEndpoint, acct.Name, nowUtc, acct.Key)); } catch (Exception) { } }
                return true;
            }
            catch (Exception) { return false; }
        }

        // Turn off and Stop all: the file goes. Not there is fine. Throws when Azure refuses.
        public static bool Delete(IWeb web, OwnStorage own, DateTime nowUtc)
        {
            LiveViewAccess.RequireEndpoint(own);
            WebCall c = new WebCall();
            c.Method = "DELETE";
            c.Url = own.BlobEndpoint.TrimEnd('/') + "/" + LiveViewContract.WebContainer + "/" + Blob;
            SharedKey.Sign(c, own.Account, own.Key, nowUtc);
            WebReply r = web.Send(c);
            if (r.Status == 404) return false;
            if (r.Status != 202 && r.Status != 200) throw new SetupException(Blob + " could not be deleted (HTTP " + r.Status + ").", r.Status, r.Header("x-ms-error-code"));
            return true;
        }
    }
}
