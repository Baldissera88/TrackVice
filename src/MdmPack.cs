namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.Globalization;
    using System.IO;
    using System.IO.Compression;
    using System.Text;
    using System.Threading;

    // ---------- what an MDM pack is ----------

    // The MDM pack: what the agent sends by itself when it sees MDM errors, so the viewer can open the device's MDM event
    // log in LogVice and its policies in PolicyVice. It holds the two DeviceManagement channels as .evtx files and a
    // PolicyVice snapshot, and goes up beside the session as logs/<session id>-mdm.zip. Every Collect diagnostics bundle
    // gets the same files.
    public static class MdmPack
    {
        public const string AdminChannel = "Microsoft-Windows-DeviceManagement-Enterprise-Diagnostics-Provider/Admin";
        public const string OperationalChannel = "Microsoft-Windows-DeviceManagement-Enterprise-Diagnostics-Provider/Operational";
        public const string AdminName = "mdm-admin.evtx";
        public const string OperationalName = "mdm-operational.evtx";
        public const string SnapshotName = "policyvice-snapshot.json";
        public const string NotesName = "mdm-pack-notes.txt";
        // How the index of a bundle names the files, so the viewer finds them by what they are and not by their name in the zip.
        public const string AdminPath = LogViceLink.MdmAdmin;
        public const string OperationalPath = LogViceLink.MdmOperational;
        public const string SnapshotPath = "policyvice:snapshot";

        // The first agent that sends it.
        public const string FirstVersion = "2.6.0";
        // The value under the agent's registry key that turns it off ("0"), and the switch that writes it.
        public const string RegValue = "MdmPack";
        public const string Switch = "/no-mdm-pack";

        // A new pack goes up at most this often, and only when there are more MDM errors than in the one before.
        public static readonly TimeSpan MinGap = TimeSpan.FromMinutes(30);
        // The first errors usually come in a burst: the pack waits this long after it saw them.
        public static readonly TimeSpan Settle = TimeSpan.FromMinutes(1);
        // The events from this long before the session started, or before the first MDM error, are in it.
        public static readonly TimeSpan Before = TimeSpan.FromHours(1);
        // At most this many packs in one session.
        public const int MaxPacks = 12;
        // One exported channel, the snapshot and the whole zip. A part above its limit is left out with a note.
        public const long MaxEvtxBytes = 8L * 1024 * 1024;
        public const long MaxSnapshotBytes = 16L * 1024 * 1024;
        public const long MaxBytes = 16L * 1024 * 1024;
        public const int ExportSeconds = 60;
        public const int SnapshotSeconds = 180;

        static string Clean(string s)
        {
            StringBuilder b = new StringBuilder();
            foreach (char ch in s ?? "") b.Append(char.IsLetterOrDigit(ch) || ch == '-' || ch == '_' ? ch : '_');
            return b.ToString();
        }

        // Where the agent puts the pack: beside the log bundle of the session.
        public static string BlobName(string sessionId)
        {
            return LogBundle.Prefix + Clean(sessionId) + "-mdm.zip";
        }

        // A session blob that LogBundle.NameFor maps to BlobName, so DeviceLogs downloads and unpacks the pack as it does the logs.
        public static string Key(string sessionId)
        {
            return AgentData.Prefix + Clean(sessionId) + "-mdm.json.gz";
        }

        // The arguments of wevtutil for one of the two channels. Nothing else can be exported, and a file name with a
        // quote is never put on a command line.
        public static string ExportArguments(string channel, string file, DateTime? sinceUtc)
        {
            if (channel != AdminChannel && channel != OperationalChannel) throw new ArgumentException("Not a channel the MDM pack exports.");
            if (string.IsNullOrEmpty(file) || file.IndexOf('"') >= 0) throw new ArgumentException("The file for the events cannot be used.");
            string a = "epl \"" + channel + "\" \"" + file + "\"";
            if (sinceUtc.HasValue)
                a += " \"/q:*[System[TimeCreated[@SystemTime>='" + (sinceUtc.Value.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(sinceUtc.Value, DateTimeKind.Utc) : sinceUtc.Value.ToUniversalTime()).ToString("yyyy'-'MM'-'dd'T'HH':'mm':'ss'.000Z'", CultureInfo.InvariantCulture) + "']]]\"";
            return a + " /ow:true";
        }

        public static string SnapshotArguments(string file)
        {
            if (string.IsNullOrEmpty(file) || file.IndexOf('"') >= 0) throw new ArgumentException("The file for the snapshot cannot be used.");
            return "/snapshot \"" + file + "\"";
        }

        // PolicyVice ends with 0 when it saved the snapshot, and 2 when it saved it and found conflicts or errors.
        public static bool SnapshotSaved(int exitCode)
        {
            return exitCode == 0 || exitCode == 2;
        }

        // How many MDM errors the session has, when its findings name them. 0 without the finding.
        public static int Errors(Session s)
        {
            if (s == null || s.Findings == null) return 0;
            bool finding = false;
            foreach (Finding f in s.Findings) if (f != null && f.Kind == FindingKinds.MdmErrors) finding = true;
            if (!finding) return 0;
            int n = 0;
            foreach (TEvent e in s.Events) if (e.Source == "MDM" && e.Severity >= 2) n++;
            return Math.Max(1, n);
        }

        // The events to export: from an hour before the session started, or before the first MDM error when that is
        // earlier. Null when the session has neither: then the whole channel goes.
        public static DateTime? Since(Session s)
        {
            if (s == null) return null;
            DateTime? first = s.FirstUtc;
            foreach (TEvent e in s.Events)
                if (e.Source == "MDM" && e.Severity >= 2 && e.TimeUtc.Year > 2000 && (first == null || e.TimeUtc < first.Value)) first = e.TimeUtc;
            if (first == null || first.Value.Year < 2001) return null;
            return first.Value - Before;
        }

        // The zip of a pack: the files, the notes and the index. Without the parts that make it larger than MaxBytes, in
        // this order: the Operational channel, then the snapshot. Null when there is nothing to send. left: what was left out.
        public static byte[] Build(MdmPackParts p, int errors, DateTime nowUtc, out List<string> left)
        {
            left = new List<string>();
            if (p == null || !p.Any) return null;
            string[][] tries = new string[][]
            {
                new string[0],
                new string[] { OperationalName },
                new string[] { SnapshotName },
                new string[] { OperationalName, SnapshotName }
            };
            foreach (string[] without in tries)
            {
                List<KeyValuePair<string, byte[]>> files = new List<KeyValuePair<string, byte[]>>();
                List<string> drop = new List<string>();
                foreach (KeyValuePair<string, byte[]> f in p.Files)
                {
                    if (Array.IndexOf(without, f.Key) >= 0) drop.Add(f.Key);
                    else files.Add(f);
                }
                if (files.Count == 0) continue;
                // The same try as the one before, when what it would leave out is not there.
                if (without.Length > 0 && drop.Count < without.Length) continue;
                List<string> more = new List<string>();
                foreach (string d in drop) more.Add(d + " was left out: with it the pack is above " + (MaxBytes / (1024 * 1024)) + " MB.");
                byte[] zip = Zip(files, Notes(p, errors, nowUtc, more));
                if (zip.Length > MaxBytes) continue;
                left = more;
                return zip;
            }
            return null;
        }

        static string Notes(MdmPackParts p, int errors, DateTime nowUtc, List<string> more)
        {
            StringBuilder b = new StringBuilder();
            b.Append("TrackVice MDM pack\r\n");
            b.Append("Made: ").Append(nowUtc.ToUniversalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)).Append(" UTC\r\n");
            b.Append("Agent: ").Append(Program.Version).Append("\r\n");
            b.Append("MDM errors in the session: ").Append(errors.ToString(CultureInfo.InvariantCulture)).Append("\r\n");
            foreach (string n in p.Notes) b.Append(n).Append("\r\n");
            foreach (string n in more) b.Append(n).Append("\r\n");
            return b.ToString();
        }

        static byte[] Zip(List<KeyValuePair<string, byte[]>> files, string notes)
        {
            StringBuilder index = new StringBuilder();
            foreach (KeyValuePair<string, byte[]> f in files) index.Append(f.Key).Append('\t').Append(PathOf(f.Key)).Append("\r\n");
            index.Append(NotesName).Append('\t').Append("mdm\\").Append(NotesName).Append("\r\n");
            using (MemoryStream o = new MemoryStream())
            {
                using (ZipArchive z = new ZipArchive(o, ZipArchiveMode.Create, true))
                {
                    foreach (KeyValuePair<string, byte[]> f in files) Put(z, f.Key, f.Value);
                    Put(z, NotesName, new UTF8Encoding(false).GetBytes(notes));
                    Put(z, LogBundle.IndexName, new UTF8Encoding(false).GetBytes(index.ToString()));
                }
                return o.ToArray();
            }
        }

        static void Put(ZipArchive z, string name, byte[] data)
        {
            using (Stream w = z.CreateEntry(name, CompressionLevel.Optimal).Open()) w.Write(data, 0, data.Length);
        }

        // What the index of a bundle names a file of the pack by.
        public static string PathOf(string name)
        {
            if (name == AdminName) return AdminPath;
            if (name == OperationalName) return OperationalPath;
            if (name == SnapshotName) return SnapshotPath;
            return "mdm\\" + name;
        }

        // The sentence about masking, for the notes and the docs.
        public const string NotMasked = "The event logs and the snapshot are as Windows and PolicyVice wrote them: nothing in them is masked.";
    }

    // ---------- what the agent says about the packs it sent ----------

    // One pack the agent uploaded: on its own ("pack") or inside the bundle of a Collect diagnostics request (its id).
    public sealed class MdmPackEntry
    {
        public string From = "";
        public DateTime Utc;
        public int Errors;
        public bool Admin, Operational, Snapshot;
        // Why a part is not there, such as why there is no snapshot.
        public string Note = "";

        public bool Events
        {
            get { return Admin || Operational; }
        }
    }

    // The packs the agent sent, in the session, so the viewer knows what it can open without listing the storage.
    // One line per pack, "from|utc|errors|flags|note", the newest last. "off" alone: the MDM pack is turned off.
    public static class MdmPackInfo
    {
        public const string InfoKey = "MDM pack";
        public const string FromPack = "pack";
        public const string Off = "off";
        public const int Keep = 6;
        public const int MaxFrom = 64, MaxNote = 300, MaxText = 16 * 1024;

        static string Clean(string s)
        {
            return (s ?? "").Replace('\r', ' ').Replace('\n', ' ').Replace('|', '/');
        }

        static string Cut(string s, int max)
        {
            return s.Length > max ? s.Substring(0, max) : s;
        }

        public static string Encode(IList<MdmPackEntry> list)
        {
            StringBuilder b = new StringBuilder();
            int from = Math.Max(0, list.Count - Keep);
            for (int k = from; k < list.Count; k++)
            {
                MdmPackEntry e = list[k];
                if (b.Length > 0) b.Append('\n');
                b.Append(Clean(e.From)).Append('|').Append(e.Utc.ToUniversalTime().ToString("yyyy'-'MM'-'dd'T'HH':'mm':'ss'Z'", CultureInfo.InvariantCulture))
                    .Append('|').Append(Math.Max(0, e.Errors).ToString(CultureInfo.InvariantCulture))
                    .Append('|').Append(e.Admin ? "a" : "").Append(e.Operational ? "o" : "").Append(e.Snapshot ? "s" : "")
                    .Append('|').Append(Clean(Cut(e.Note ?? "", MaxNote)));
            }
            return b.ToString();
        }

        // The session comes from the storage, where anyone with the upload link can write: only the newest Keep lines are
        // read, and every field is cut to the longest the agent writes.
        public static List<MdmPackEntry> Decode(string text)
        {
            List<MdmPackEntry> l = new List<MdmPackEntry>();
            if (string.IsNullOrEmpty(text) || text.Length > MaxText) return l;
            foreach (string line in text.Split('\n'))
            {
                string[] p = line.Split(new char[] { '|' }, 5);
                if (p.Length < 5 || p[0].Length == 0 || p[0].Length > MaxFrom) continue;
                MdmPackEntry e = new MdmPackEntry();
                e.From = p[0];
                e.Utc = AgentVersions.Time(p[1]) ?? DateTime.MinValue;
                int n;
                e.Errors = int.TryParse(p[2], NumberStyles.None, CultureInfo.InvariantCulture, out n) ? n : 0;
                e.Admin = p[3].IndexOf('a') >= 0;
                e.Operational = p[3].IndexOf('o') >= 0;
                e.Snapshot = p[3].IndexOf('s') >= 0;
                e.Note = Cut(p[4].TrimEnd('\r'), MaxNote);
                l.Add(e);
            }
            if (l.Count > Keep) l.RemoveRange(0, l.Count - Keep);
            return l;
        }

        public static List<MdmPackEntry> Of(Session s)
        {
            return s == null ? new List<MdmPackEntry>() : Decode(s.GetInfo(InfoKey));
        }

        // True when the agent says the MDM pack is turned off on the device.
        public static bool IsOff(Session s)
        {
            return s != null && s.GetInfo(InfoKey) == Off;
        }

        public static void Write(Session s, bool off, IList<MdmPackEntry> list)
        {
            if (s == null) return;
            if (off) s.SetInfo(InfoKey, Off);
            else if (list.Count > 0) s.SetInfo(InfoKey, Encode(list));
        }

        // The newest pack with the MDM events (events) or with a snapshot, or null.
        public static MdmPackEntry Newest(Session s, bool snapshot)
        {
            MdmPackEntry best = null;
            foreach (MdmPackEntry e in Of(s))
                if ((snapshot ? e.Snapshot : e.Events) && (best == null || e.Utc >= best.Utc)) best = e;
            return best;
        }

        // The pack that came with a Collect diagnostics request, or null.
        public static MdmPackEntry ForRequest(Session s, string requestId)
        {
            foreach (MdmPackEntry e in Of(s)) if (string.Equals(e.From, requestId, StringComparison.OrdinalIgnoreCase)) return e;
            return null;
        }

        // The blob the viewer downloads for a pack: made here from the session and the request id, never taken as a name
        // from what the device reports. Null for anything that is not a pack or a request id.
        public static string KeyFor(MdmPackEntry e, string sessionBlob)
        {
            if (e == null) return null;
            string sid = DiagnosticsRequest.SessionIdOf(sessionBlob);
            if (string.IsNullOrEmpty(sid)) return null;
            if (e.From == FromPack) return MdmPack.Key(sid);
            if (DiagnosticsRequest.IsRequestId(e.From)) return DiagnosticsRequest.BundleKey(sid, e.From);
            return null;
        }
    }

    // ---------- collecting ----------

    // What one collection gave.
    public sealed class MdmPackParts
    {
        public readonly List<KeyValuePair<string, byte[]>> Files = new List<KeyValuePair<string, byte[]>>();
        // A sentence for each file and for each part that is missing, for the notes in the zip.
        public readonly List<string> Notes = new List<string>();
        public bool Admin, Operational, Snapshot;
        // Why a part is missing, in short, for the viewer.
        public string Missing = "";
        // The snapshot is missing for a reason that can pass, such as no network or the rate limit of GitHub: worth another try.
        public bool SnapshotLater;

        public bool Any
        {
            get { return Admin || Operational || Snapshot; }
        }

        public MdmPackEntry Entry(string from, DateTime nowUtc, int errors)
        {
            MdmPackEntry e = new MdmPackEntry();
            e.From = from;
            e.Utc = nowUtc;
            e.Errors = errors;
            e.Admin = Admin;
            e.Operational = Operational;
            e.Snapshot = Snapshot;
            e.Note = Missing;
            return e;
        }
    }

    // The programs the pack starts. Faked in the tests, so nothing is started there.
    public interface IMdmPackTools
    {
        // Writes the events of the channel since the time (all when null) to a new .evtx file. Throws with a sentence when it cannot.
        void Export(string channel, string file, DateTime? sinceUtc);
        // Saves a PolicyVice snapshot of this device to the file. Null when it did, else why there is none. tool: the
        // PolicyVice that made it, such as "PolicyVice 2.2.0". later: the reason can pass, so it is worth another try.
        string Snapshot(string file, out string tool, out bool later);
        // Stops what runs now, for a collection that is given up. The collection then ends soon.
        void Stop();
    }

    // Collects the files of a pack in a folder of its own, reads them and deletes the folder.
    public sealed class MdmPackMaker
    {
        readonly IMdmPackTools tools;
        readonly string tempDir;

        public MdmPackMaker(IMdmPackTools tools, string tempDir)
        {
            this.tools = tools;
            this.tempDir = tempDir;
        }

        // Stops the program a collection runs now.
        public void Stop()
        {
            try { tools.Stop(); }
            catch (Exception) { }
        }

        static string Short(string s)
        {
            s = (s ?? "").Replace('\r', ' ').Replace('\n', ' ').Trim();
            return s.Length > 200 ? s.Substring(0, 200) + "..." : s;
        }

        static string Utc(DateTime t)
        {
            return t.ToUniversalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + " UTC";
        }

        // Runs the programs and reads what they wrote. Never throws. Call it on a thread of its own: it can take minutes.
        public MdmPackParts Collect(DateTime? sinceUtc)
        {
            MdmPackParts p = new MdmPackParts();
            string folder = Path.Combine(tempDir, "TrackVice-mdm-" + Guid.NewGuid().ToString("N"));
            try
            {
                // The files are not masked, and the agent's folder can be read by every user: this folder is for SYSTEM and administrators.
                AgentDiagnostics.MakePrivateFolder(folder);
                p.Admin = Export(p, MdmPack.AdminChannel, MdmPack.AdminName, folder, sinceUtc);
                p.Operational = Export(p, MdmPack.OperationalChannel, MdmPack.OperationalName, folder, sinceUtc);
                string file = Path.Combine(folder, MdmPack.SnapshotName);
                string tool = null, why;
                bool later = false;
                try { why = tools.Snapshot(file, out tool, out later); }
                catch (Exception ex) { why = Short(ex.Message); later = true; }
                if (why == null && !File.Exists(file)) why = "PolicyVice made no snapshot.";
                if (why == null && new FileInfo(file).Length > MdmPack.MaxSnapshotBytes) { why = "The snapshot is above " + (MdmPack.MaxSnapshotBytes / (1024 * 1024)) + " MB."; later = false; }
                if (why == null)
                {
                    p.Files.Add(new KeyValuePair<string, byte[]>(MdmPack.SnapshotName, File.ReadAllBytes(file)));
                    p.Snapshot = true;
                    p.Notes.Add(MdmPack.SnapshotName + ": the policies of this device, saved with " + (tool ?? "PolicyVice") + " /snapshot.");
                }
                else
                {
                    p.Missing = "No PolicyVice snapshot: " + why;
                    p.SnapshotLater = later;
                    p.Notes.Add(p.Missing);
                }
            }
            catch (Exception ex) { p.Notes.Add("Collecting stopped early: " + Short(ex.Message)); }
            finally
            {
                try { if (Directory.Exists(folder)) Directory.Delete(folder, true); } catch (Exception) { }
            }
            if (p.Any) p.Notes.Add(MdmPack.NotMasked);
            return p;
        }

        bool Export(MdmPackParts p, string channel, string name, string folder, DateTime? sinceUtc)
        {
            string file = Path.Combine(folder, name);
            try
            {
                tools.Export(channel, file, sinceUtc);
                if (!File.Exists(file)) { p.Notes.Add(name + " is missing: wevtutil.exe wrote no file."); return false; }
                if (new FileInfo(file).Length > MdmPack.MaxEvtxBytes)
                {
                    p.Notes.Add(name + " was left out: it is above " + (MdmPack.MaxEvtxBytes / (1024 * 1024)) + " MB.");
                    return false;
                }
                p.Files.Add(new KeyValuePair<string, byte[]>(name, File.ReadAllBytes(file)));
                p.Notes.Add(name + ": the events of " + channel + (sinceUtc.HasValue ? " since " + Utc(sinceUtc.Value) : "") + ", exported with wevtutil.exe.");
                return true;
            }
            catch (Exception ex)
            {
                p.Notes.Add(name + " is missing: " + Short(ex.Message));
                return false;
            }
        }
    }

    // ---------- the setting the administrator controls ----------

    // agent/settings.json: settings for every agent that reads its updates from a place, signed with the update key like
    // agent/latest.json. Publish agent update writes it. It holds one setting: whether the agents send the MDM pack.
    // A device follows it at its next check, also an agent that runs already.
    public sealed class AgentSettings
    {
        public const string Name = "agent/settings.json";
        public const int MaxJson = 8 * 1024;
        const string IsoFormat = "yyyy'-'MM'-'dd'T'HH':'mm':'ss'Z'";

        public bool MdmPack = true;
        // 3.1.6: the agents may download PolicyVice.exe from its GitHub release for the snapshot. Off unless it is turned
        // on here or on the device. Never on in a file that turns the MDM pack off.
        public bool PolicyViceDownload;
        public const string DownloadWord = "download";
        public DateTime PublishedUtc;
        public string Signature;
        // As read: "on" or "off". Anything else is not valid.
        string mdmText;
        // As read: nothing, or "download". Anything else is not valid.
        string pvText;

        public static AgentSettings Make(bool mdmPack, DateTime nowUtc)
        {
            return Make(mdmPack, false, nowUtc);
        }

        public static AgentSettings Make(bool mdmPack, bool policyViceDownload, DateTime nowUtc)
        {
            AgentSettings s = new AgentSettings();
            s.MdmPack = mdmPack;
            s.PolicyViceDownload = mdmPack && policyViceDownload;
            s.PublishedUtc = DiagnosticsRequest.Whole(nowUtc);
            return s;
        }

        string MdmText
        {
            get { return mdmText ?? (MdmPack ? "on" : "off"); }
        }

        string PvText
        {
            get { return pvText ?? (PolicyViceDownload && MdmPack ? DownloadWord : ""); }
        }

        // The exact text that is signed. It starts with its own title, so a signed latest.json or request is never one.
        // The policyvice line is there only when the download is on: a file without it is signed as before 3.1.6, so
        // agents of 3.1.5 and older still follow it. They ignore a file that has the line, and keep what they followed.
        public byte[] Payload()
        {
            string pv = PvText;
            return Encoding.UTF8.GetBytes("TrackVice agent settings\nmdmpack=" + MdmText + (pv.Length > 0 ? "\npolicyvice=" + pv : "") + "\npublished=" + PublishedUtc.ToUniversalTime().ToString(IsoFormat, CultureInfo.InvariantCulture) + "\n");
        }

        public void Sign(System.Security.Cryptography.RSACryptoServiceProvider key)
        {
            if (key.KeySize < UpdateManifest.KeyBits) throw new ArgumentException("The update signature is shorter than " + UpdateManifest.KeyBits + " bits.");
            mdmText = null;
            pvText = null;
            Signature = Convert.ToBase64String(key.SignData(Payload(), "SHA256"));
        }

        public bool Verify(string publicKey)
        {
            if (string.IsNullOrEmpty(Signature)) return false;
            byte[] sig;
            try { sig = Convert.FromBase64String(Signature); }
            catch (FormatException) { return false; }
            using (System.Security.Cryptography.RSACryptoServiceProvider rsa = UpdateKeys.FromPublic(publicKey))
                return rsa.VerifyData(Payload(), "SHA256", sig);
        }

        [System.Runtime.Serialization.DataContract(Namespace = "")]
        sealed class Doc
        {
            [System.Runtime.Serialization.DataMember(Name = "mdmpack", Order = 1)] public string MdmPack;
            [System.Runtime.Serialization.DataMember(Name = "published", Order = 2)] public string Published;
            [System.Runtime.Serialization.DataMember(Name = "signature", Order = 3)] public string Signature;
            [System.Runtime.Serialization.DataMember(Name = "policyvice", Order = 4, EmitDefaultValue = false)] public string PolicyVice;
        }

        public byte[] ToJson()
        {
            Doc d = new Doc();
            d.MdmPack = MdmText;
            d.Published = PublishedUtc.ToUniversalTime().ToString(IsoFormat, CultureInfo.InvariantCulture);
            d.Signature = Signature;
            d.PolicyVice = PvText.Length > 0 ? PvText : null;
            using (MemoryStream ms = new MemoryStream())
            {
                new System.Runtime.Serialization.Json.DataContractJsonSerializer(typeof(Doc)).WriteObject(ms, d);
                return ms.ToArray();
            }
        }

        public static AgentSettings Parse(byte[] json)
        {
            if (json == null || json.Length == 0) throw new StoreException(Name + " is empty.");
            if (json.Length > MaxJson) throw new StoreException(Name + " has " + json.Length + " bytes, which is too large to be one.");
            Doc d;
            try
            {
                using (MemoryStream ms = new MemoryStream(json)) d = (Doc)new System.Runtime.Serialization.Json.DataContractJsonSerializer(typeof(Doc)).ReadObject(ms);
            }
            catch (Exception ex) { throw new StoreException(Name + " could not be read: " + ex.Message); }
            if (d == null) throw new StoreException(Name + " is empty.");
            AgentSettings s = new AgentSettings();
            s.mdmText = d.MdmPack ?? "";
            s.MdmPack = s.mdmText != "off";
            s.pvText = d.PolicyVice ?? "";
            s.PolicyViceDownload = s.MdmPack && s.pvText == DownloadWord;
            s.Signature = d.Signature;
            DateTime t;
            if (d.Published != null && DateTime.TryParseExact(d.Published, IsoFormat, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out t))
                s.PublishedUtc = DateTime.SpecifyKind(t, DateTimeKind.Utc);
            return s;
        }

        // Reads the file as the agent does. Null when it is to be followed, else why it is ignored. newestUtc: the newest
        // one followed so far; an older one, put back in the place, is ignored. Nothing of an unsigned file is used.
        public static string Refuse(byte[] raw, string publicKey, DateTime newestUtc, out AgentSettings settings)
        {
            settings = null;
            AgentSettings s;
            try { s = Parse(raw); }
            catch (Exception ex) { return ex.Message; }
            bool ok;
            try { ok = s.Verify(publicKey); }
            catch (Exception ex) { return "The update signature cannot be used: " + ex.Message; }
            if (!ok) return Name + " is not signed with the update signature of this device.";
            if (s.mdmText != "on" && s.mdmText != "off") return Name + " is signed but its mdmpack is not on or off.";
            if (s.pvText != "" && s.pvText != DownloadWord) return Name + " is signed but its policyvice is not " + DownloadWord + ".";
            if (s.PublishedUtc.Year < 2020) return Name + " is signed but has no time it was made.";
            if (s.PublishedUtc < newestUtc) return Name + " is older than the one the agent follows.";
            settings = s;
            return null;
        }
    }

    // The sentences of the two settings in Update the agents.
    public static class MdmPackWords
    {
        public const string DownloadTitle = "Let the agents download PolicyVice from GitHub";
        public const string DownloadPref = "AgentPolicyViceDownload";

        public static string PackDesc(bool on)
        {
            return on
                ? "On: agents send their MDM event logs by themselves when MDM errors appear, with a PolicyVice snapshot where there is one (see the next setting). Update the agents, or Save to the places, writes this to agent/settings.json in the places turned on above, signed by this PC."
                : "Off: the agents of the places turned on above send no MDM pack, and Collect diagnostics leaves the event logs and the snapshot out. Agents that run follow it within 10 minutes once it is saved. Update the agents, or Save to the places, writes it.";
        }

        // pack: Send the MDM pack is on. Without it there is no snapshot, so the download cannot be on.
        public static string DownloadDesc(bool pack, bool on, bool releaseKey)
        {
            if (!pack) return "Not used while Send the MDM pack is off: the agents ask GitHub for nothing.";
            return on
                ? "On: an agent of 3.1.6 or later on a device without PolicyVice " + AgentPolicyVice.MinVersion + " or later downloads PolicyVice.exe from github.com/" + ToolGet.PolicyVice.Repo + " and runs it as SYSTEM for the snapshot. It is checked against the release's " + AppUpdate.SumsName + (releaseKey ? " and its signature with the release key." : " only: this build has no release key, so GitHub is trusted for it.") + " Those devices then talk to github.com. Agents of 3.1.5 and older do not read a setting saved with this on."
                : "Off: the agents ask GitHub for nothing. The snapshot is made only where PolicyVice " + AgentPolicyVice.MinVersion + " or later is installed on the device under Program Files, for example as a required app. The event logs are sent either way.";
        }

        public static string Saved(bool pack, bool download)
        {
            return "the MDM pack is " + (pack ? "on" : "off") + (pack ? (download ? ", with the PolicyVice download," : ", without the PolicyVice download,") : "") + " for its agents from their next check, within 10 minutes.";
        }
    }

    // ---------- the agent ----------

    // Sends the MDM pack by itself: once when the session first has an MDM errors finding, and again when there are more
    // MDM errors, at most every 30 minutes and at most 12 times. A pack without the snapshot, for a reason that can pass,
    // is sent again up to 3 times. What it sent is remembered over a restart, for this session only, so the same errors
    // read again after a restart do not send it again.
    public sealed class AgentMdmPack
    {
        public const string StateFile = "mdm-pack.txt";
        const string NewSuffix = ".new";
        // The programs take a few minutes at most. A collection that takes longer is stopped.
        public static readonly TimeSpan Longest = TimeSpan.FromMinutes(10);
        // How often agent/settings.json is read.
        public static readonly TimeSpan SettingsEvery = TimeSpan.FromMinutes(10);
        public const int MaxSnapshotRetries = 3;

        readonly ISessionStore upload;
        readonly string sid, statePath;
        readonly MdmPackMaker maker;
        readonly Action<string> log;
        readonly List<MdmPackEntry> entries = new List<MdmPackEntry>();
        int sent, packs, retries;
        bool noSnapshot, retrying, centralOff;
        // 3.1.6: the PolicyVice download. localDownload: turned on at install on this device. centralDownload: turned on
        // in agent/settings.json. settingsRead: the file was read and followed, or is not there, so its word is known.
        bool localDownload, centralDownload, settingsRead;
        DateTime triedUtc = DateTime.MinValue, seenUtc = DateTime.MinValue, settingsUtc = DateTime.MinValue, nextSettingsUtc = DateTime.MinValue;
        bool toldMax;
        string settingsTold;
        Job job;
        // False in tests: the programs then run inside Cycle.
        public bool Background = true;
        public int Uploads;
        // agent/settings.json from the place the agent reads its updates from, or null when it is not there. Throws when it
        // cannot be read. Null when the agent has no update link or key: then only the switch on the device counts.
        public Func<byte[]> ReadSettings;
        public string UpdateKey;
        // True while something else collects the same files, such as Collect diagnostics: the pack waits.
        public Func<bool> Hold;

        sealed class Job
        {
            public int Errors;
            public DateTime? Since;
            public DateTime StartedUtc;
            public MdmPackParts Parts;
            public bool GivenUp;
            public volatile bool Done;
        }

        // maker null: the MDM pack is turned off on the device. The session then says so, and nothing is collected.
        public AgentMdmPack(ISessionStore upload, string sessionId, MdmPackMaker maker, string statePath, Action<string> log)
        {
            this.upload = upload;
            sid = sessionId ?? "";
            this.maker = maker;
            this.statePath = statePath;
            this.log = log ?? delegate (string s) { };
            LoadState();
        }

        // The agent installed on a device. on: false with /no-mdm-pack or MdmPack = 0 under the agent's key.
        public static AgentMdmPack For(bool on, ISessionStore upload, string sessionId, string installDir, string updateKey, string updateLink, Action<string> log)
        {
            return For(on, false, upload, sessionId, installDir, updateKey, updateLink, log);
        }

        // download: /policyvice-download at install, PolicyViceDownload = 1 under the agent's key. Without it, and without
        // the same in agent/settings.json, the agent asks GitHub for nothing.
        public static AgentMdmPack For(bool on, bool download, ISessionStore upload, string sessionId, string installDir, string updateKey, string updateLink, Action<string> log)
        {
            string tmp = Path.Combine(installDir, AgentDiagnostics.TempFolder);
            MdmPackMaker maker = null;
            AgentPolicyVice pv = null;
            if (on)
            {
                // What an earlier run left there, such as its copy of PolicyVice, is not used again.
                try { if (Directory.Exists(tmp)) Directory.Delete(tmp, true); } catch (Exception) { }
                pv = new AgentPolicyVice(tmp, delegate
                {
                    using (LiveRegistry reg = new LiveRegistry()) return UpdateGate.BlockedByPolicy(reg);
                }, log);
                maker = new MdmPackMaker(new WinMdmPackTools(pv), tmp);
            }
            AgentMdmPack p = new AgentMdmPack(upload, sessionId, maker, Path.Combine(installDir, StateFile), log);
            p.localDownload = download;
            if (pv != null) pv.NoDownload = p.NoDownload;
            if (on && !string.IsNullOrWhiteSpace(updateKey) && UpdateKeys.Problem(updateKey) == null && !string.IsNullOrWhiteSpace(updateLink))
            {
                try
                {
                    ISessionStore place = Stores.Open(updateLink);
                    p.UpdateKey = updateKey;
                    p.ReadSettings = delegate
                    {
                        try { return UpdateSource.Read(place, AgentSettings.Name, AgentSettings.MaxJson); }
                        catch (StoreMissingException) { return null; }
                    };
                }
                catch (Exception) { }
            }
            return p;
        }

        // Off on the device, or turned off in agent/settings.json.
        public bool IsOff
        {
            get { return maker == null || centralOff; }
        }

        public bool CentrallyOff
        {
            get { return centralOff; }
        }

        // Set by the tests, as /policyvice-download sets it on a device.
        public bool LocalDownload
        {
            get { return localDownload; }
            set { localDownload = value; }
        }

        public const string DownloadNotOn = "PolicyVice " + AgentPolicyVice.MinVersion + " or later is not installed on the device, and its download from GitHub is not turned on (Update the agents, or $PolicyViceDownload in the script).";
        public const string DownloadNotYet = "PolicyVice " + AgentPolicyVice.MinVersion + " or later is not installed on the device, and " + AgentSettings.Name + " has not been read yet, so the agent does not know whether it may download it.";

        // Null when the agent may download PolicyVice.exe from GitHub now, else why not. later: the reason can pass.
        // Closed until it is known: an agent that reads its settings from a place downloads nothing before it has read
        // them, or found that there are none. A file that is unsigned, changed or cannot be read does not count as read.
        public string NoDownload(out bool later)
        {
            later = false;
            if (centralOff) return "The MDM pack is turned off in " + AgentSettings.Name + ".";
            if (ReadSettings != null && !string.IsNullOrEmpty(UpdateKey) && !settingsRead) { later = true; return DownloadNotYet; }
            return localDownload || centralDownload ? null : DownloadNotOn;
        }

        // The same collector serves Collect diagnostics, so PolicyVice is downloaded once.
        public MdmPackMaker Maker
        {
            get { return maker; }
        }

        // A pack is being collected, or a collection that was given up has not ended yet. The agent does not update itself meanwhile.
        public bool Busy
        {
            get { return job != null; }
        }

        public List<MdmPackEntry> Entries
        {
            get { return entries; }
        }

        public int Sent
        {
            get { return sent; }
        }

        // Writes what was sent into the session, to go up with the next upload.
        public void Stamp(Session s)
        {
            MdmPackInfo.Write(s, IsOff, entries);
        }

        // A Collect diagnostics bundle that had the files of the pack in it: its errors count as sent, so no pack with the
        // same files follows.
        public void Record(MdmPackEntry e)
        {
            if (e == null) return;
            entries.Add(e);
            if (entries.Count > MdmPackInfo.Keep) entries.RemoveRange(0, entries.Count - MdmPackInfo.Keep);
            if (e.Errors > sent) sent = e.Errors;
            if (e.Snapshot) noSnapshot = false;
            seenUtc = DateTime.MinValue;
            SaveState();
        }

        // ---- what is remembered over a restart ----

        static string Iso(DateTime t)
        {
            return t.ToUniversalTime().ToString("yyyy'-'MM'-'dd'T'HH':'mm':'ss'Z'", CultureInfo.InvariantCulture);
        }

        // The file starts with the session id. A file of another session, such as one left by an agent installed before
        // on the device, is not read: that session's packs are not this one's.
        void LoadState()
        {
            if (statePath == null) return;
            try
            {
                string path = File.Exists(statePath) ? statePath : File.Exists(statePath + NewSuffix) ? statePath + NewSuffix : null;
                if (path == null) return;
                string[] lines = File.ReadAllLines(path, Encoding.UTF8);
                if (lines.Length == 0 || lines[0] != "session " + sid) return;
                for (int k = 1; k < lines.Length; k++)
                {
                    string l = lines[k];
                    int n;
                    if (l.StartsWith("sent ", StringComparison.Ordinal) && int.TryParse(l.Substring(5), NumberStyles.None, CultureInfo.InvariantCulture, out n)) sent = n;
                    else if (l.StartsWith("packs ", StringComparison.Ordinal) && int.TryParse(l.Substring(6), NumberStyles.None, CultureInfo.InvariantCulture, out n)) packs = n;
                    else if (l.StartsWith("retries ", StringComparison.Ordinal) && int.TryParse(l.Substring(8), NumberStyles.None, CultureInfo.InvariantCulture, out n)) retries = n;
                    else if (l == "nosnapshot") noSnapshot = true;
                    else if (l == "central off") centralOff = true;
                    else if (l == "central download") centralDownload = true;
                    else if (l.StartsWith("tried ", StringComparison.Ordinal)) triedUtc = AgentVersions.Time(l.Substring(6)) ?? DateTime.MinValue;
                    else if (l.StartsWith("settings ", StringComparison.Ordinal)) settingsUtc = AgentVersions.Time(l.Substring(9)) ?? DateTime.MinValue;
                    else if (l.StartsWith("entry ", StringComparison.Ordinal)) entries.AddRange(MdmPackInfo.Decode(l.Substring(6)));
                }
                if (entries.Count > MdmPackInfo.Keep) entries.RemoveRange(0, entries.Count - MdmPackInfo.Keep);
                // A file this agent followed before, in this session: its word is known until a newer one is read.
                if (settingsUtc != DateTime.MinValue) settingsRead = true;
                else centralDownload = false;
            }
            catch (Exception ex) { log("The MDM pack state could not be read from " + statePath + ": " + ex.Message); }
        }

        void SaveState()
        {
            if (statePath == null) return;
            try
            {
                StringBuilder b = new StringBuilder();
                b.Append("session ").Append(sid).Append("\r\n");
                b.Append("sent ").Append(sent.ToString(CultureInfo.InvariantCulture)).Append("\r\n");
                b.Append("packs ").Append(packs.ToString(CultureInfo.InvariantCulture)).Append("\r\n");
                b.Append("retries ").Append(retries.ToString(CultureInfo.InvariantCulture)).Append("\r\n");
                if (noSnapshot) b.Append("nosnapshot\r\n");
                if (centralOff) b.Append("central off\r\n");
                if (centralDownload) b.Append("central download\r\n");
                if (triedUtc != DateTime.MinValue) b.Append("tried ").Append(Iso(triedUtc)).Append("\r\n");
                if (settingsUtc != DateTime.MinValue) b.Append("settings ").Append(Iso(settingsUtc)).Append("\r\n");
                foreach (MdmPackEntry e in entries)
                {
                    List<MdmPackEntry> one = new List<MdmPackEntry>();
                    one.Add(e);
                    b.Append("entry ").Append(MdmPackInfo.Encode(one)).Append("\r\n");
                }
                string tmp = statePath + NewSuffix;
                File.WriteAllText(tmp, b.ToString(), new UTF8Encoding(false));
                if (File.Exists(statePath)) File.Replace(tmp, statePath, null);
                else File.Move(tmp, statePath);
            }
            catch (Exception ex) { log("Could not save the MDM pack state to " + statePath + ": " + ex.Message); }
        }

        // ---- the setting from the update place ----

        // Reads agent/settings.json at most every 10 minutes. Never throws.
        void CheckSettings(DateTime nowUtc)
        {
            if (maker == null || ReadSettings == null || string.IsNullOrEmpty(UpdateKey)) return;
            if (nextSettingsUtc - nowUtc > SettingsEvery) nextSettingsUtc = nowUtc;
            if (nowUtc < nextSettingsUtc) return;
            nextSettingsUtc = nowUtc + SettingsEvery;
            byte[] raw;
            try { raw = ReadSettings(); }
            catch (Exception ex)
            {
                Tell(AgentSettings.Name + " could not be read: " + ex.Message);
                return;
            }
            // Not there: what was followed last stays. With no file ever followed, only the switch on the device counts.
            if (raw == null) { settingsRead = true; return; }
            AgentSettings st;
            string why = AgentSettings.Refuse(raw, UpdateKey, settingsUtc, out st);
            if (why != null)
            {
                Tell(AgentSettings.Name + " is ignored: " + why);
                return;
            }
            settingsTold = null;
            bool off = !st.MdmPack;
            if (off != centralOff) log(off ? "The MDM pack is turned off in " + AgentSettings.Name + "." : "The MDM pack is turned on again in " + AgentSettings.Name + ".");
            bool download = st.PolicyViceDownload;
            if (download != centralDownload) log(download ? "The PolicyVice download is turned on in " + AgentSettings.Name + "." : "The PolicyVice download is not turned on in " + AgentSettings.Name + " any more.");
            bool changed = off != centralOff || download != centralDownload || st.PublishedUtc != settingsUtc;
            centralOff = off;
            centralDownload = download;
            settingsRead = true;
            settingsUtc = st.PublishedUtc;
            if (changed) SaveState();
        }

        void Tell(string text)
        {
            if (text == settingsTold) return;
            settingsTold = text;
            log(text);
        }

        // ---- when ----

        // Whether a pack should be collected now: for more MDM errors than were sent, or again for a snapshot that was
        // missing for a reason that can pass.
        public bool Due(Session s, DateTime nowUtc)
        {
            retrying = false;
            if (IsOff) return false;
            if (Hold != null && Hold()) return false;
            int n = MdmPack.Errors(s);
            bool more = n > sent;
            bool again = !more && sent > 0 && noSnapshot && retries < MaxSnapshotRetries;
            if (!more && !again)
            {
                seenUtc = DateTime.MinValue;
                return false;
            }
            if (packs >= MdmPack.MaxPacks)
            {
                if (!toldMax) log("No more MDM packs in this session: " + MdmPack.MaxPacks + " were sent.");
                toldMax = true;
                return false;
            }
            // A clock that was set back does not hold the pack back until the old time comes again.
            if (triedUtc != DateTime.MinValue && triedUtc - nowUtc > MdmPack.MinGap) triedUtc = DateTime.MinValue;
            if (more)
            {
                if (seenUtc == DateTime.MinValue || seenUtc > nowUtc) seenUtc = nowUtc;
                if (nowUtc - seenUtc < MdmPack.Settle) return false;
            }
            if (triedUtc != DateTime.MinValue && nowUtc - triedUtc < MdmPack.MinGap) return false;
            retrying = !more;
            return true;
        }

        // Called at every cycle of the agent. True when a pack was uploaded: the caller then uploads the session at once.
        public bool Cycle(Session s, DateTime nowUtc)
        {
            try
            {
                CheckSettings(nowUtc);
                if (job != null)
                {
                    if (!job.Done)
                    {
                        if (nowUtc < job.StartedUtc) job.StartedUtc = nowUtc;
                        if (!job.GivenUp && nowUtc - job.StartedUtc >= Longest)
                        {
                            // Every program has its own time limit, so this is not expected. What runs is stopped, and the
                            // pack stays busy until the collection has really ended.
                            job.GivenUp = true;
                            log("MDM pack not uploaded: collecting took more than " + (int)Longest.TotalMinutes + " minutes. What runs is stopped.");
                            maker.Stop();
                        }
                        return false;
                    }
                    Job done = job;
                    job = null;
                    if (done.GivenUp) return false;
                    return Finish(done, nowUtc);
                }
                if (!Due(s, nowUtc)) return false;
                triedUtc = nowUtc;
                if (retrying) retries++;
                SaveState();
                Job j = new Job();
                j.Errors = MdmPack.Errors(s);
                j.Since = MdmPack.Since(s);
                j.StartedUtc = nowUtc;
                job = j;
                log(retrying ? "Collecting the MDM pack again, for the PolicyVice snapshot (try " + retries + " of " + MaxSnapshotRetries + ")." : "MDM errors found (" + j.Errors + "): collecting the MDM pack.");
                if (Background)
                {
                    Thread t = new Thread(delegate () { Run(j); });
                    t.IsBackground = true;
                    t.Name = "TrackVice MDM pack";
                    t.Start();
                    return false;
                }
                Run(j);
                job = null;
                return Finish(j, nowUtc);
            }
            catch (Exception ex)
            {
                if (job != null && job.Done) job = null;
                log("MDM pack failed: " + ex.Message);
                return false;
            }
        }

        void Run(Job j)
        {
            try { j.Parts = maker.Collect(j.Since); }
            catch (Exception ex)
            {
                j.Parts = new MdmPackParts();
                j.Parts.Notes.Add("Collecting failed: " + ex.Message);
            }
            finally { j.Done = true; }
        }

        // Uploads in the agent's own cycle, as the logs are. A failed upload is tried again after the gap.
        bool Finish(Job j, DateTime nowUtc)
        {
            if (IsOff)
            {
                log("MDM pack not uploaded: it was turned off while it was collected.");
                return false;
            }
            List<string> left;
            byte[] zip = MdmPack.Build(j.Parts, j.Errors, nowUtc, out left);
            if (zip == null)
            {
                log("MDM pack not uploaded: nothing could be collected. " + string.Join(" ", j.Parts == null ? new string[0] : j.Parts.Notes.ToArray()));
                return false;
            }
            try { upload.Put(MdmPack.BlobName(sid), zip, null); }
            catch (Exception ex)
            {
                log("MDM pack not uploaded: " + ex.Message);
                return false;
            }
            sent = Math.Max(sent, j.Errors);
            packs++;
            Uploads++;
            seenUtc = DateTime.MinValue;
            MdmPackParts p = j.Parts;
            // What was left out for size is not in the pack.
            foreach (string l in left)
            {
                if (l.StartsWith(MdmPack.OperationalName, StringComparison.Ordinal)) p.Operational = false;
                if (l.StartsWith(MdmPack.SnapshotName, StringComparison.Ordinal))
                {
                    p.Snapshot = false;
                    p.SnapshotLater = false;
                    p.Missing = l;
                }
            }
            noSnapshot = !p.Snapshot && p.SnapshotLater;
            entries.Add(p.Entry(MdmPackInfo.FromPack, nowUtc, Math.Max(sent, j.Errors)));
            if (entries.Count > MdmPackInfo.Keep) entries.RemoveRange(0, entries.Count - MdmPackInfo.Keep);
            SaveState();
            log("MDM pack uploaded, " + (zip.Length / 1024) + " KB." + (p.Missing.Length > 0 ? " " + p.Missing : "") + (noSnapshot && retries < MaxSnapshotRetries ? " The snapshot is tried again in 30 minutes." : ""));
            return true;
        }
    }

    // ---------- the programs on Windows ----------

    // Starts a program without a shell and reads what it writes, with a time limit.
    public static class ProgramRun
    {
        // More text than this from one program is cut.
        public const int MaxOutputChars = 8 * 1024 * 1024;

        // Throws TimeoutException, after stopping it, when the program runs longer than timeoutMs. name: for the message.
        public static int Run(string exe, string arguments, string workDir, int timeoutMs, string name, out string output)
        {
            return Run(exe, arguments, workDir, timeoutMs, name, null, out output);
        }

        // started: told of the process, so it can be stopped from outside.
        public static int Run(string exe, string arguments, string workDir, int timeoutMs, string name, Action<Process> started, out string output)
        {
            ProcessStartInfo psi = new ProcessStartInfo(exe, arguments);
            // No shell: the arguments go to the program as they are.
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.WorkingDirectory = workDir;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            StringBuilder sb = new StringBuilder();
            object gate = new object();
            using (Process p = Process.Start(psi))
            {
                if (started != null) started(p);
                DataReceivedEventHandler got = delegate (object s, DataReceivedEventArgs e)
                {
                    if (e.Data == null) return;
                    lock (gate) WinDiagRunner.AddLine(sb, e.Data, MaxOutputChars);
                };
                p.OutputDataReceived += got;
                p.ErrorDataReceived += got;
                p.BeginOutputReadLine();
                p.BeginErrorReadLine();
                if (!p.WaitForExit(timeoutMs))
                {
                    try { p.Kill(); } catch (Exception) { }
                    throw new TimeoutException(name + " did not finish in " + (timeoutMs / 1000) + " seconds.");
                }
                // Lets the readers deliver what is left.
                p.WaitForExit();
                lock (gate) output = sb.ToString();
                return p.ExitCode;
            }
        }

        // The last line a program wrote that has text, cut short, or "".
        public static string LastLine(string output)
        {
            string last = "";
            foreach (string l in (output ?? "").Replace("\r\n", "\n").Split('\n')) if (l.Trim().Length > 0) last = l.Trim();
            return last.Length > 200 ? last.Substring(0, 200) + "..." : last;
        }
    }

    // wevtutil from the Windows system folder, and PolicyVice.
    public sealed class WinMdmPackTools : IMdmPackTools
    {
        readonly AgentPolicyVice policyVice;
        volatile Process exporting;

        public WinMdmPackTools(AgentPolicyVice policyVice)
        {
            this.policyVice = policyVice;
        }

        public void Export(string channel, string file, DateTime? sinceUtc)
        {
            string output;
            // Always the program in the Windows system folder, by its full path.
            int code;
            try { code = ProgramRun.Run(Path.Combine(Environment.SystemDirectory, "wevtutil.exe"), MdmPack.ExportArguments(channel, file, sinceUtc), Environment.SystemDirectory, MdmPack.ExportSeconds * 1000, "wevtutil.exe", delegate (Process p) { exporting = p; }, out output); }
            finally { exporting = null; }
            if (code != 0) throw new IOException("wevtutil.exe ended with code " + code + (ProgramRun.LastLine(output).Length > 0 ? ": " + ProgramRun.LastLine(output) : "."));
        }

        public string Snapshot(string file, out string tool, out bool later)
        {
            tool = null;
            later = false;
            if (policyVice == null) return "PolicyVice is not used here.";
            return policyVice.Snapshot(file, out tool, out later);
        }

        public void Stop()
        {
            Process p = exporting;
            if (p != null) { try { if (!p.HasExited) p.Kill(); } catch (Exception) { } }
            if (policyVice != null) policyVice.Stop();
        }
    }

    // PolicyVice on the device, for the MDM pack. A PolicyVice of MinVersion or later installed under Program Files is used
    // as it is. Otherwise there is no snapshot, unless the download was turned on (3.1.6: it is off by default, and
    // NoDownload decides): then PolicyVice.exe is downloaded from its GitHub release once per agent run, into a folder
    // that only SYSTEM and the administrators can use, and checked against the release's SHA256SUMS.txt, and against its
    // signature when this build has a release key. Before each run the file is checked again and held open, so it cannot
    // be changed while it runs. Not downloaded when the organization turned GitHub downloads off with DisableUpdateCheck.
    public sealed class AgentPolicyVice
    {
        // The first PolicyVice whose /snapshot the agent relies on: snapshots with size limits, exit codes 0 and 2. An older
        // one installed on the device is passed over for the download.
        public const string MinVersion = "2.1.0";
        // After a failed download, the next try waits this long: a pack tried again after 30 minutes tries again.
        public static readonly TimeSpan RetryAfter = TimeSpan.FromMinutes(25);

        readonly string root;
        readonly Func<bool> blocked;
        readonly Action<string> log;
        readonly object gate = new object();
        string exe, hash, version, failed, toldOld, toldNo;
        bool failedLater;
        DateTime failedUtc = DateTime.MinValue;
        volatile bool stopping;
        volatile Process running;
        // Null when PolicyVice may be downloaded from GitHub now, else why not, and whether that can pass. Not set: no download.
        public delegate string DownloadCheck(out bool later);
        public DownloadCheck NoDownload = delegate (out bool later) { later = false; return AgentMdmPack.DownloadNotOn; };
        // Where an installed PolicyVice is, its version, and how to check that a file is there. Replaced in the tests.
        public Func<string> Installed = delegate { return ToolGet.PolicyVice.InstalledExe(); };
        public Func<string, string> VersionOf = ToolGet.VersionOf;
        public Func<string, bool> Exists = File.Exists;
        // Runs PolicyVice and tells of the process, so Stop can end it. Replaced in the tests.
        public Func<string, string, Action<Process>, int> RunSnapshot = delegate (string program, string file, Action<Process> started)
        {
            string output;
            return ProgramRun.Run(program, MdmPack.SnapshotArguments(file), Path.GetDirectoryName(file), MdmPack.SnapshotSeconds * 1000, "PolicyVice.exe", started, out output);
        };

        public AgentPolicyVice(string root, Func<bool> blocked, Action<string> log)
        {
            this.root = root;
            this.blocked = blocked;
            this.log = log ?? delegate (string s) { };
        }

        // An installed PolicyVice that knows /snapshot as the agent needs it.
        public static bool NewEnough(string version)
        {
            return SemVer.IsValid(version) && SemVer.Compare(version, MinVersion) >= 0;
        }

        // Ends a PolicyVice that runs, and a download under way, for a collection that is given up.
        public void Stop()
        {
            stopping = true;
            Process p = running;
            if (p != null) { try { if (!p.HasExited) p.Kill(); } catch (Exception) { } }
        }

        // Saves a snapshot of this device to file. Null when it did, else why not. later: the reason can pass. Never throws.
        public string Snapshot(string file, out string tool, out bool later)
        {
            tool = null;
            later = false;
            lock (gate)
            {
                stopping = false;
                try
                {
                    string installed = Installed();
                    if (!string.IsNullOrEmpty(installed) && ToolGet.UnderProgramFiles(installed) && Exists(installed))
                    {
                        string v = VersionOf(installed);
                        if (NewEnough(v))
                        {
                            tool = "PolicyVice " + v + " (installed)";
                            return Saved(Run(installed, file), out later);
                        }
                        string old = "The installed PolicyVice " + (v ?? "of an unknown version") + " is older than " + MinVersion + ", so it is not used.";
                        if (old != toldOld) log(old);
                        toldOld = old;
                    }
                    // A copy this run already downloaded and checked is used again without asking GitHub.
                    if (exe == null || !Exists(exe))
                    {
                        DownloadCheck check = NoDownload;
                        string no = check == null ? AgentMdmPack.DownloadNotOn : check(out later);
                        if (no != null)
                        {
                            if (no != toldNo) log(no);
                            toldNo = no;
                            return no;
                        }
                    }
                    string why = Ensure(DateTime.UtcNow, out later);
                    if (why != null) return why;
                    tool = string.IsNullOrEmpty(version) ? "PolicyVice" : "PolicyVice " + version;
                    // Checked again and held open while it runs: nothing can swap it in between.
                    using (FileStream held = AppUpdate.OpenChecked(exe, hash)) return Saved(Run(exe, file), out later);
                }
                catch (TimeoutException ex) { later = true; return ex.Message; }
                catch (InvalidOperationException ex)
                {
                    // The file was changed after it was checked: it and its folder are not used again.
                    try { if (exe != null) Directory.Delete(Path.GetDirectoryName(exe), true); } catch (Exception) { }
                    exe = null;
                    later = true;
                    return ex.Message;
                }
                catch (Exception ex) { later = true; return "PolicyVice could not be run: " + ex.Message; }
                finally
                {
                    running = null;
                    if (stopping) later = false;
                }
            }
        }

        int Run(string program, string file)
        {
            if (stopping) throw new OperationCanceledException("The MDM pack was given up.");
            return RunSnapshot(program, file, delegate (Process p) { running = p; });
        }

        static string Saved(int code, out bool later)
        {
            later = !MdmPack.SnapshotSaved(code);
            return MdmPack.SnapshotSaved(code) ? null : "PolicyVice.exe /snapshot ended with code " + code + ".";
        }

        // Gets PolicyVice.exe once. Null when it is there, else why not. later: the reason can pass.
        string Ensure(DateTime nowUtc, out bool later)
        {
            later = false;
            if (exe != null && Exists(exe)) return null;
            if (blocked != null && blocked()) return "Your organization has turned off downloads from GitHub with the policy value " + UpdateGate.PolicyValue + ", so the device has no PolicyVice.";
            if (failed != null && nowUtc - failedUtc < RetryAfter && nowUtc >= failedUtc) { later = failedLater; return failed; }
            string work = Path.Combine(root, "PolicyVice-" + Guid.NewGuid().ToString("N"));
            bool canPass = true;
            try
            {
                LogViceRelease r = ToolGet.PolicyVice.Latest();
                if (r.Error != null) throw new LogViceException(r.Error);
                if (!NewEnough(r.Version))
                {
                    canPass = false;
                    throw new LogViceException("the PolicyVice release on GitHub is " + r.Version + ", older than the " + MinVersion + " the agent needs.");
                }
                AgentDiagnostics.MakePrivateFolder(work);
                string h;
                string file = ToolGet.PolicyVice.GetExe(r, work, delegate { return stopping; }, out h);
                exe = file;
                hash = h;
                version = r.Version;
                failed = null;
                log("PolicyVice " + r.Version + " downloaded for the MDM pack and checked against its " + AppUpdate.SumsName + (ReleaseSignature.Configured ? " and the release key." : "."));
                return null;
            }
            catch (Exception ex)
            {
                // Nothing of a download that stopped or did not match is kept.
                try { if (Directory.Exists(work)) Directory.Delete(work, true); } catch (Exception) { }
                failed = "PolicyVice could not be downloaded: " + ex.Message.TrimEnd('.') + ".";
                failedLater = later = canPass && !stopping;
                failedUtc = nowUtc;
                log(failed);
                return failed;
            }
        }
    }
}

namespace TrackVice
{
    using System;
    using System.Collections.Generic;

    // The demo: one device with the agent has MDM errors, and its MDM pack has arrived.
    public static class MdmPackDemo
    {
        public const string Computer = "CONTOSO-LT0433";

        public static void Apply(Session s, string computer, DateTime nowUtc)
        {
            if (s == null || !string.Equals(computer, Computer, StringComparison.OrdinalIgnoreCase)) return;
            DateTime first = nowUtc.AddMinutes(-21);
            string[][] errors =
            {
                new string[] { "404", "MDM ConfigurationManager: Command failure status. Provider Name: (Policy), CSP URI: (./Device/Vendor/MSFT/Policy/Config/Update/ActiveHoursStart), Result: (The parameter is incorrect.)." },
                new string[] { "454", "MDM PolicyManager: Set policy int, Policy: (ActiveHoursStart), Area: (Update), Int: (0x19), Result:(0x80070057) The parameter is incorrect." },
                new string[] { "404", "MDM ConfigurationManager: Command failure status. Provider Name: (Policy), CSP URI: (./Device/Vendor/MSFT/Policy/Config/Browser/HomePages), Result: (Unknown Win32 Error code: 0x82d00007)." }
            };
            List<Obs> l = new List<Obs>();
            for (int k = 0; k < errors.Length; k++)
            {
                Obs o = new Obs();
                o.TimeUtc = first.AddSeconds(k == 0 ? 0 : 4 + k * 3);
                o.Source = "MDM";
                o.Severity = 2;
                o.Text = "Event " + errors[k][0] + ": " + errors[k][1];
                o.Evidence = new Evidence(EvidenceKinds.EventRecord, MdmPack.AdminChannel, 1180 + k, o.Text);
                l.Add(o);
            }
            new Tracker(s).ApplyAll(l);
            MdmPackEntry e = new MdmPackEntry();
            e.From = MdmPackInfo.FromPack;
            e.Utc = first.AddSeconds(95);
            e.Errors = errors.Length;
            e.Admin = e.Operational = e.Snapshot = true;
            List<MdmPackEntry> list = new List<MdmPackEntry>();
            list.Add(e);
            MdmPackInfo.Write(s, false, list);
        }
    }
}
