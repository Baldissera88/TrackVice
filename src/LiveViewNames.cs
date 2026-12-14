namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Text;

    // names.json in trackvice-live: the names of platform scripts, remediations and apps that a device only knows by ID,
    // for the live view page. TrackVice writes it with the account key when it publishes the page or makes or renews
    // links, from the names it read from Intune for the customer. It holds item IDs (the same hashes the summaries use)
    // and the label a device shows for a script or remediation, each with a name: no user, device or tenant data. A
    // customer link reads it with its own SAS (read on the container); a device link carries a second signature for
    // this one blob, under the same policy and times. The page treats it as untrusted text and falls back to the ID.
    public static class LiveViewNames
    {
        public const string Blob = "names.json";
        public const string Schema = "trackvice.live.names/1";
        public const int MaxEntries = 2000;
        public const int MaxBytes = 128 * 1024;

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

        // Writes the file with the account key when the window gave names for it. Never throws: the page shows IDs
        // without it, and a link or a page must not fail for it. True when it was written.
        public static bool Write(IWeb web, LiveViewAccount acct, DateTime nowUtc)
        {
            if (web == null || acct == null || acct.Names == null || string.IsNullOrEmpty(acct.Key)) return false;
            try
            {
                byte[] data = Build(acct.Names, nowUtc);
                if (data == null) return false;
                LiveViewPage.PutWithKey(web, acct.Own(), LiveViewContract.LiveContainer, Blob, data, LiveViewContract.ReadType, nowUtc);
                return true;
            }
            catch (Exception) { return false; }
        }
    }
}
