namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.Globalization;
    using System.IO;
    using System.Runtime.Serialization;
    using System.Runtime.Serialization.Json;
    using System.Security.Cryptography;
    using System.Text;
    using System.Text.RegularExpressions;
    using System.Threading;

    // ---------- the signed release manifest ----------

    // agent/latest.json: which TrackVice.exe the agents should run. Signed by the administrator, so a device that can
    // write to the container cannot make other devices run something else.
    public sealed class UpdateManifest
    {
        public const string Name = "agent/latest.json";
        public const int KeyBits = 3072;
        public const long MaxSize = 200L * 1024 * 1024;
        // agent/latest.json is a few hundred bytes. Anything much larger is not one, and is not read into memory.
        public const int MaxJson = 64 * 1024;

        public string Version;
        public string Sha256;
        public long Size;
        public string Blob;
        public DateTime PublishedUtc;
        public string Signature;

        public static string BlobFor(string version)
        {
            return "agent/TrackVice-" + version + ".exe";
        }

        static string Iso(DateTime t)
        {
            return t.ToUniversalTime().ToString("yyyy'-'MM'-'dd'T'HH':'mm':'ss'Z'", CultureInfo.InvariantCulture);
        }

        // The exact text that is signed. Every field is in it.
        public byte[] Payload()
        {
            string s = "TrackVice agent update\n"
                + "version=" + Version + "\n"
                + "sha256=" + (Sha256 ?? "").ToUpperInvariant() + "\n"
                + "size=" + Size.ToString(CultureInfo.InvariantCulture) + "\n"
                + "blob=" + Blob + "\n"
                + "published=" + Iso(PublishedUtc) + "\n";
            return Encoding.UTF8.GetBytes(s);
        }

        // What is wrong with the fields, or null. A manifest that names another blob than its version is refused,
        // so it cannot point the agent at any other file in the container.
        public string Problem()
        {
            if (!SemVer.IsValid(Version)) return "The version \"" + Version + "\" is not a version number.";
            if (Sha256 == null || !Regex.IsMatch(Sha256, @"\A[0-9A-Fa-f]{64}\z")) return "The SHA-256 is not 64 hexadecimal characters.";
            if (Size <= 0 || Size > MaxSize) return "The size " + Size + " is not possible.";
            if (Blob != BlobFor(Version)) return "The file name " + Blob + " does not match the version " + Version + ".";
            return null;
        }

        public void Sign(RSACryptoServiceProvider key)
        {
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

        [DataContract(Namespace = "")]
        sealed class Doc
        {
            [DataMember(Name = "version", Order = 1)] public string Version;
            [DataMember(Name = "sha256", Order = 2)] public string Sha256;
            [DataMember(Name = "size", Order = 3)] public long Size;
            [DataMember(Name = "blob", Order = 4)] public string Blob;
            [DataMember(Name = "published", Order = 5)] public string Published;
            [DataMember(Name = "signature", Order = 6)] public string Signature;
        }

        public byte[] ToJson()
        {
            Doc d = new Doc();
            d.Version = Version;
            d.Sha256 = Sha256;
            d.Size = Size;
            d.Blob = Blob;
            d.Published = Iso(PublishedUtc);
            d.Signature = Signature;
            using (MemoryStream ms = new MemoryStream())
            {
                new DataContractJsonSerializer(typeof(Doc)).WriteObject(ms, d);
                return ms.ToArray();
            }
        }

        public static UpdateManifest Parse(byte[] json)
        {
            Doc d;
            if (json == null) throw new StoreException("agent/latest.json is empty.");
            if (json.Length > MaxJson) throw new StoreException("agent/latest.json has " + json.Length + " bytes, which is more than the " + MaxJson + " it can have.");
            try
            {
                using (MemoryStream ms = new MemoryStream(json)) d = (Doc)new DataContractJsonSerializer(typeof(Doc)).ReadObject(ms);
            }
            catch (Exception ex) { throw new StoreException("agent/latest.json could not be read: " + ex.Message); }
            if (d == null) throw new StoreException("agent/latest.json is empty.");
            UpdateManifest m = new UpdateManifest();
            m.Version = d.Version;
            m.Sha256 = d.Sha256;
            m.Size = d.Size;
            m.Blob = d.Blob;
            m.Signature = d.Signature;
            DateTime t;
            if (DateTime.TryParse(d.Published, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out t)) m.PublishedUtc = t;
            return m;
        }
    }

    // ---------- keys ----------

    // Where the administrator's private signing key is kept.
    public interface IUpdateKeyStore
    {
        string Where { get; }
        byte[] Load();
        void Save(byte[] privateBlob);
    }

    // A file under %LOCALAPPDATA%\TrackVice, encrypted with DPAPI for this Windows user. It is kept apart from the
    // settings, so resetting the settings does not lose the key the devices trust.
    public sealed class DpapiKeyStore : IUpdateKeyStore
    {
        static readonly byte[] Entropy = Encoding.UTF8.GetBytes("TrackVice agent update key");
        readonly string path;

        public DpapiKeyStore() : this(Path.Combine(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TrackVice"), "agent-update-key.bin"))
        {
        }

        public DpapiKeyStore(string file)
        {
            path = file;
        }

        public string Where
        {
            get { return path; }
        }

        public byte[] Load()
        {
            if (!File.Exists(path)) return null;
            return ProtectedData.Unprotect(File.ReadAllBytes(path), Entropy, DataProtectionScope.CurrentUser);
        }

        public void Save(byte[] privateBlob)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            // In one step: half a key could not sign the next agent update, and the agents trust no other key.
            LocalFiles.Write(path, ProtectedData.Protect(privateBlob, Entropy, DataProtectionScope.CurrentUser));
        }
    }

    public sealed class MemoryKeyStore : IUpdateKeyStore
    {
        public byte[] Blob;

        public string Where
        {
            get { return "memory"; }
        }

        public byte[] Load()
        {
            return Blob;
        }

        public void Save(byte[] privateBlob)
        {
            Blob = privateBlob;
        }
    }

    public static class UpdateKeys
    {
        static RSACryptoServiceProvider NewProvider(int bits)
        {
            // Type 24 is the provider with SHA-256. The key is not kept in a Windows key container.
            CspParameters p = new CspParameters(24);
            RSACryptoServiceProvider rsa = bits > 0 ? new RSACryptoServiceProvider(bits, p) : new RSACryptoServiceProvider(p);
            rsa.PersistKeyInCsp = false;
            return rsa;
        }

        public static RSACryptoServiceProvider Create()
        {
            return NewProvider(UpdateManifest.KeyBits);
        }

        public static string PublicKey(RSACryptoServiceProvider rsa)
        {
            return Convert.ToBase64String(rsa.ExportCspBlob(false));
        }

        // A short form of the public key, to compare what a device has with what this PC signs with.
        public static string Fingerprint(string publicKey)
        {
            using (SHA256 h = SHA256.Create())
            {
                byte[] d = h.ComputeHash(Encoding.ASCII.GetBytes(publicKey ?? ""));
                return BitConverter.ToString(d, 0, 8).Replace("-", " ");
            }
        }

        public static RSACryptoServiceProvider FromPublic(string publicKey)
        {
            byte[] blob;
            try { blob = Convert.FromBase64String((publicKey ?? "").Trim()); }
            catch (FormatException) { throw new ArgumentException("The update signature is not base64. Copy it again from TrackVice."); }
            RSACryptoServiceProvider rsa = NewProvider(0);
            try { rsa.ImportCspBlob(blob); }
            // A damaged blob can also throw other exceptions, depending on the runtime.
            catch (Exception) { rsa.Dispose(); throw new ArgumentException("The update signature is not an RSA public key. Copy it again from TrackVice."); }
            if (!rsa.PublicOnly)
            {
                rsa.Dispose();
                throw new ArgumentException("The update signature holds the private key. Use the public key only.");
            }
            if (rsa.KeySize < UpdateManifest.KeyBits)
            {
                rsa.Dispose();
                throw new ArgumentException("The update signature is shorter than " + UpdateManifest.KeyBits + " bits.");
            }
            return rsa;
        }

        // Null when the key can be used, otherwise why not.
        public static string Problem(string publicKey)
        {
            try
            {
                using (FromPublic(publicKey)) return null;
            }
            catch (ArgumentException ex) { return ex.Message; }
        }

        public static RSACryptoServiceProvider Load(IUpdateKeyStore store)
        {
            byte[] blob = store.Load();
            if (blob == null) return null;
            RSACryptoServiceProvider rsa = NewProvider(0);
            rsa.ImportCspBlob(blob);
            return rsa;
        }

        public static RSACryptoServiceProvider LoadOrCreate(IUpdateKeyStore store, out bool created)
        {
            created = false;
            RSACryptoServiceProvider rsa = Load(store);
            if (rsa != null) return rsa;
            rsa = Create();
            store.Save(rsa.ExportCspBlob(true));
            created = true;
            return rsa;
        }
    }

    // ---------- versions ----------

    // Versions such as 1.0.5 or 1.1.0-beta2. A version with a suffix comes before the same version without one.
    public static class SemVer
    {
        // [0-9], not \d, which also takes the digits of other scripts that Compare would read as 0.
        static readonly Regex Shape = new Regex(@"\A[0-9]{1,9}(\.[0-9]{1,9}){0,3}(-[0-9A-Za-z][0-9A-Za-z.]*)?\z");

        public static bool IsValid(string v)
        {
            return v != null && Shape.IsMatch(v);
        }

        public static int Compare(string a, string b)
        {
            string pa, pb;
            int[] na = Parts(a, out pa), nb = Parts(b, out pb);
            for (int i = 0; i < 4; i++)
                if (na[i] != nb[i]) return na[i] < nb[i] ? -1 : 1;
            if (pa == pb) return 0;
            if (pa == null) return 1;
            if (pb == null) return -1;
            return Math.Sign(string.CompareOrdinal(pa, pb));
        }

        static int[] Parts(string v, out string pre)
        {
            pre = null;
            v = (v ?? "").Trim();
            int plus = v.IndexOf('+');
            if (plus >= 0) v = v.Substring(0, plus);
            int dash = v.IndexOf('-');
            if (dash >= 0)
            {
                pre = v.Substring(dash + 1);
                v = v.Substring(0, dash);
            }
            int[] n = new int[4];
            string[] s = v.Split('.');
            for (int i = 0; i < s.Length && i < 4; i++) int.TryParse(s[i], NumberStyles.None, CultureInfo.InvariantCulture, out n[i]);
            return n;
        }

        // The version a TrackVice.exe says it is: its product version, which is the informational version.
        public static string OfFile(string path)
        {
            try
            {
                string v = FileVersionInfo.GetVersionInfo(path).ProductVersion;
                if (IsValid(v)) return v;
            }
            catch (Exception) { }
            try
            {
                Version v = System.Reflection.AssemblyName.GetAssemblyName(path).Version;
                return v.Revision == 0 ? v.ToString(3) : v.ToString();
            }
            catch (Exception) { return null; }
        }
    }

    // ---------- the decision and the download ----------

    public enum UpdateDecision
    {
        NoKey,
        NoLink,
        Invalid,
        Same,
        Older,
        Newer
    }

    // How a check ended, for deciding when to check next.
    public enum UpdateKind
    {
        // The check worked: same, older, newer or downloaded.
        Ok,
        // Network, DNS, timeout, 5xx, or a file that is still being published: try again soon.
        Transient,
        // agent/latest.json is not there yet.
        Nothing,
        // 403, a bad key, a bad signature or an unusable manifest: the same answer next time, so no quick retries.
        Refused
    }

    public sealed class UpdateCheck
    {
        public UpdateKind Kind = UpdateKind.Refused;
        public UpdateDecision Decision;
        public UpdateManifest Manifest;
        // The checked new TrackVice.exe, when it was downloaded.
        public string Path;
        public string Message;
        // A short code for why no update was installed, as the agent uploads it: see AgentVersions.
        public string Why = AgentVersions.Invalid;
    }

    public static class AgentUpdate
    {
        public static readonly TimeSpan Every = TimeSpan.FromHours(6);
        public const string HelperName = "TrackVice-apply.exe";
        public const string StageFolder = "update";
        // Written before the helper starts: the version it installs. Still there and not the running version at the
        // next start means the update failed, and the next check waits its 6 hours instead of trying again at once.
        public const string TriedFile = "update-tried.txt";
        // The highest version the agent found signed in the update location, kept over restarts and its own updates.
        public const string SeenFile = "update-seen.txt";
        // Written by the agent as soon as it runs as the installed agent: the version that runs. The update helper waits
        // for it after it put a new version in place, and puts the earlier one back when the new one never writes it.
        // Every later version must keep writing it, or the helper of the version before puts that one back.
        public const string StartedFile = "update-started.txt";
        // The version the helper had to take back because it did not start. It is not installed again; a newer one is.
        public const string FailedFile = "update-failed.txt";

        // Called by the installed agent when it starts.
        public static void MarkStarted(string installDir, string version)
        {
            try { File.WriteAllText(Path.Combine(installDir, StartedFile), version ?? ""); }
            catch (Exception) { }
        }

        // The version in FailedFile, or null.
        public static string ReadFailed(string installDir)
        {
            try
            {
                string f = Path.Combine(installDir ?? "", FailedFile);
                if (string.IsNullOrEmpty(installDir) || !File.Exists(f) || new FileInfo(f).Length > 256) return null;
                string v = File.ReadAllText(f).Trim();
                return SemVer.IsValid(v) ? v : null;
            }
            catch (Exception) { return null; }
        }

        public static string NotStartedText(string version)
        {
            return "Version " + version + " did not start on this device, so the agent went back to the version it had. It is not installed again; a newer version is.";
        }

        public static UpdateDecision Decide(string current, string key, string link, string published)
        {
            if (string.IsNullOrWhiteSpace(key)) return UpdateDecision.NoKey;
            if (string.IsNullOrWhiteSpace(link)) return UpdateDecision.NoLink;
            if (!SemVer.IsValid(published)) return UpdateDecision.Invalid;
            int c = SemVer.Compare(published, current);
            return c > 0 ? UpdateDecision.Newer : c == 0 ? UpdateDecision.Same : UpdateDecision.Older;
        }

        public static string Sha256Hex(byte[] data)
        {
            using (SHA256 h = SHA256.Create()) return BitConverter.ToString(h.ComputeHash(data)).Replace("-", "");
        }

        public static string Sha256OfFile(string path)
        {
            using (SHA256 h = SHA256.Create())
            using (FileStream f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                return BitConverter.ToString(h.ComputeHash(f)).Replace("-", "");
        }

        public static readonly TimeSpan DeployingEvery = TimeSpan.FromMinutes(30);
        public static readonly TimeSpan NothingEvery = TimeSpan.FromMinutes(30);
        public static readonly TimeSpan RetryFirst = TimeSpan.FromMinutes(5);

        // When to check next. attempt counts the checks in a row that ended like this one (1 for the first).
        // Transient: 5, 10, 20, 40 minutes and on, never more than the normal interval. Nothing published: 30 minutes.
        // Refused: the normal interval. The normal interval is 6 hours, or 30 minutes while a deployment runs.
        public static TimeSpan NextDelay(UpdateKind last, int attempt, bool deploying)
        {
            TimeSpan interval = deploying ? DeployingEvery : Every;
            if (last == UpdateKind.Transient)
            {
                double minutes = RetryFirst.TotalMinutes;
                for (int i = 1; i < attempt && minutes < interval.TotalMinutes; i++) minutes *= 2;
                TimeSpan d = TimeSpan.FromMinutes(minutes);
                return d < interval ? d : interval;
            }
            if (last == UpdateKind.Nothing) return NothingEvery < interval ? NothingEvery : interval;
            return interval;
        }

        // Sorts a store error by what the agent can do about it. 403 and other refusals are not retried quickly.
        public static UpdateKind KindOf(Exception ex)
        {
            if (ex is StoreMissingException) return UpdateKind.Nothing;
            string m = ex.Message ?? "";
            Match h = Regex.Match(m, @"HTTP (\d{3})");
            if (h.Success)
            {
                int code = int.Parse(h.Groups[1].Value, CultureInfo.InvariantCulture);
                return code >= 500 || code == 408 || code == 429 ? UpdateKind.Transient : UpdateKind.Refused;
            }
            if (m.Contains("refused the link") || m.Contains("does not allow") || m.Contains("container was not found")) return UpdateKind.Refused;
            return UpdateKind.Transient;
        }

        public static string Minutes(TimeSpan t)
        {
            return t.TotalMinutes >= 120 ? Math.Round(t.TotalHours, 1).ToString(CultureInfo.InvariantCulture) + " hours" : Math.Round(t.TotalMinutes).ToString(CultureInfo.InvariantCulture) + " min";
        }

        public static string MissingText(string location)
        {
            return "Nothing is in " + location + " for the devices yet (" + UpdateManifest.Name + " is missing). Update the agents in TrackVice puts it there.";
        }

        // Reads agent/latest.json, checks its signature and version, and downloads and checks the exe it names.
        // Nothing is written unless every check passes.
        public static UpdateCheck Check(ISessionStore store, string publicKey, string current, string stageDir)
        {
            return Check(store, publicKey, current, stageDir, null);
        }

        // seen: the highest version this agent found signed in the update location before, or null. A signed
        // agent/latest.json with an older version is an old one put back, which holds every agent at that version.
        public static UpdateCheck Check(ISessionStore store, string publicKey, string current, string stageDir, string seen)
        {
            return Check(store, publicKey, current, stageDir, seen, null);
        }

        // failed: a version that did not start on this device (FailedFile). It is not downloaded again.
        public static UpdateCheck Check(ISessionStore store, string publicKey, string current, string stageDir, string seen, string failed)
        {
            UpdateCheck r = new UpdateCheck();
            r.Decision = UpdateDecision.Invalid;
            UpdateManifest m;
            byte[] raw;
            try { raw = UpdateSource.Read(store, UpdateManifest.Name, UpdateManifest.MaxJson); }
            catch (StoreTooLargeException ex)
            {
                // Not a manifest, whoever put it there. The same answer next time, so no quick retries.
                r.Message = UpdateManifest.Name + " in " + store.Title + " cannot be used: " + ex.Message;
                r.Why = AgentVersions.Invalid;
                return r;
            }
            catch (StoreMissingException)
            {
                r.Message = MissingText(store.Title);
                r.Kind = UpdateKind.Nothing;
                r.Why = AgentVersions.Link;
                return r;
            }
            catch (Exception ex)
            {
                r.Message = "Could not read " + UpdateManifest.Name + " in " + store.Title + ": " + ex.Message;
                r.Kind = KindOf(ex);
                r.Why = AgentVersions.Link;
                return r;
            }
            try { m = UpdateManifest.Parse(raw); }
            catch (Exception ex)
            {
                r.Message = UpdateManifest.Name + " in " + store.Title + " cannot be used: " + ex.Message;
                r.Why = AgentVersions.Link;
                return r;
            }
            r.Manifest = m;
            bool signed;
            try { signed = m.Verify(publicKey); }
            catch (Exception ex)
            {
                r.Message = "The update signature cannot be used: " + ex.Message;
                r.Why = AgentVersions.BadKey;
                return r;
            }
            if (!signed)
            {
                r.Message = "agent/latest.json is not signed with the update signature of this device. It is ignored.";
                r.Why = AgentVersions.Signature;
                return r;
            }
            string problem = m.Problem();
            if (problem != null)
            {
                r.Message = "agent/latest.json is signed but not valid: " + problem;
                return r;
            }
            if (SemVer.IsValid(seen) && SemVer.Compare(m.Version, seen) < 0)
            {
                r.Kind = UpdateKind.Refused;
                r.Why = AgentVersions.Rollback;
                r.Message = "agent/latest.json in " + store.Title + " names version " + m.Version + ", older than version " + seen + " that this agent found there before. "
                    + "If it was not put there on purpose, someone who can write to the update location put an old one back. It is not used.";
                return r;
            }
            r.Decision = Decide(current, publicKey, store.Title, m.Version);
            r.Kind = UpdateKind.Ok;
            r.Why = AgentVersions.On;
            if (r.Decision == UpdateDecision.Same)
            {
                r.Message = "The agent runs the version in the update location, " + m.Version + ".";
                return r;
            }
            if (r.Decision == UpdateDecision.Older)
            {
                r.Message = "The version in the update location, " + m.Version + ", is older than " + current + ". It is not installed.";
                return r;
            }
            if (SemVer.IsValid(failed) && SemVer.Compare(m.Version, failed) == 0)
            {
                r.Decision = UpdateDecision.Same;
                r.Kind = UpdateKind.Refused;
                r.Why = AgentVersions.NotStarted;
                r.Message = NotStartedText(m.Version);
                return r;
            }
            byte[] exe;
            // Never more than the signed size is read, so a replaced file cannot fill the memory of the agent.
            try { exe = UpdateSource.Read(store, m.Blob, m.Size); }
            catch (StoreTooLargeException)
            {
                r.Decision = UpdateDecision.Invalid;
                r.Kind = UpdateKind.Transient;
                r.Message = m.Blob + " has more than the signed size of " + m.Size + " bytes. It is not installed.";
                r.Why = AgentVersions.Download;
                return r;
            }
            catch (Exception ex)
            {
                r.Decision = UpdateDecision.Invalid;
                r.Kind = ex is StoreMissingException ? UpdateKind.Transient : KindOf(ex);
                r.Message = "Version " + m.Version + " could not be downloaded: " + ex.Message;
                r.Why = AgentVersions.Link;
                return r;
            }
            if (exe.LongLength != m.Size)
            {
                r.Decision = UpdateDecision.Invalid;
                r.Kind = UpdateKind.Transient;
                r.Message = m.Blob + " has " + exe.LongLength + " bytes, the signed size is " + m.Size + ". It is not installed.";
                r.Why = AgentVersions.Download;
                return r;
            }
            string hash = Sha256Hex(exe);
            if (!string.Equals(hash, m.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                r.Decision = UpdateDecision.Invalid;
                r.Kind = UpdateKind.Transient;
                r.Message = m.Blob + " has SHA-256 " + hash + ", the signed one is " + m.Sha256.ToUpperInvariant() + ". It is not installed.";
                r.Why = AgentVersions.Download;
                return r;
            }
            Directory.CreateDirectory(stageDir);
            string path = System.IO.Path.Combine(stageDir, "TrackVice-" + m.Version + ".exe");
            File.WriteAllBytes(path, exe);
            r.Path = path;
            r.Kind = UpdateKind.Ok;
            r.Message = "Version " + m.Version + " is downloaded and its signature, size and SHA-256 are correct.";
            return r;
        }
    }

    // ---------- reading the update location ----------

    // The file is larger than what was asked for. Nothing of it is kept.
    public sealed class StoreTooLargeException : StoreException
    {
        public StoreTooLargeException(string message) : base(message) { }
    }

    // A store that stops reading at a size, so a file somebody else put there cannot fill the memory.
    public interface ICappedStore
    {
        byte[] Get(string name, long maxBytes);
    }

    // The update location as the agent reads it: a container link or a folder. Whoever can write there is not trusted,
    // so a file is never read past the size it may have, a download does not go on for ever, and a redirect is not followed.
    public sealed class UpdateSource : ISessionStore, ICappedStore
    {
        public static readonly TimeSpan MaxTime = TimeSpan.FromMinutes(30);
        readonly ISessionStore inner;
        // For a link: the container address and its token. For a folder: the folder.
        readonly string root, sas;

        UpdateSource(ISessionStore inner, string root, string sas)
        {
            this.inner = inner;
            this.root = root;
            this.sas = sas;
        }

        // Takes what Stores.Open takes, and refuses what it refuses.
        public static UpdateSource Open(string location)
        {
            ISessionStore s = Stores.Open(location);
            location = location.Trim().Trim('"');
            if (!Stores.IsUrl(location)) return new UpdateSource(s, location, null);
            int q = location.IndexOf('?');
            return new UpdateSource(s, location.Substring(0, q).TrimEnd('/'), location.Substring(q + 1).TrimStart('?', '&'));
        }

        public string Title
        {
            get { return inner.Title; }
        }

        public void Put(string name, byte[] data, Dictionary<string, string> meta)
        {
            inner.Put(name, data, meta);
        }

        public List<StoreEntry> List(string prefix)
        {
            return inner.List(prefix);
        }

        public byte[] Get(string name)
        {
            return Get(name, UpdateManifest.MaxSize);
        }

        public byte[] Get(string name, long maxBytes)
        {
            if (sas == null)
            {
                string path = Path.Combine(root, name.Replace('/', Path.DirectorySeparatorChar));
                if (!File.Exists(path)) throw new StoreMissingException(name + " is not in " + root + ".");
                using (FileStream f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    return ReadCapped(f, f.Length, maxBytes, name, MaxTime);
            }
            System.Net.HttpWebRequest req = Http.Request(root + "/" + name + "?" + sas);
            req.Method = "GET";
            // Azure Storage answers a read itself. An answer that sends the agent elsewhere is not followed.
            req.AllowAutoRedirect = false;
            try
            {
                using (System.Net.HttpWebResponse resp = (System.Net.HttpWebResponse)req.GetResponse())
                {
                    int status = (int)resp.StatusCode;
                    if (status != 200) throw new StoreException("The storage account answered HTTP " + status + ".");
                    using (Stream s = resp.GetResponseStream()) return ReadCapped(s, resp.ContentLength, maxBytes, name, MaxTime);
                }
            }
            catch (System.Net.WebException ex) { throw Explain(ex, name); }
        }

        // The same sentences as AzureStore, which AgentUpdate.KindOf sorts.
        StoreException Explain(System.Net.WebException ex, string name)
        {
            System.Net.HttpWebResponse resp = ex.Response as System.Net.HttpWebResponse;
            if (resp == null) return new StoreException("Could not reach " + new Uri(root).Host + ": " + ex.Message);
            int status = (int)resp.StatusCode;
            string code = resp.Headers["x-ms-error-code"] ?? "";
            try { resp.Close(); } catch (Exception) { }
            if (status == 403 && code == "AuthorizationPermissionMismatch") return new StoreException("The link does not allow TrackVice to read. The update link needs a SAS with Read.");
            if (status == 403) return new StoreException("The storage account refused the link (" + (code.Length > 0 ? code : "HTTP 403") + "). It may have expired, be mistyped, or the storage firewall may block this network.");
            if (status == 404) return new StoreMissingException(name + " is not in the container.");
            return new StoreException("The storage account answered HTTP " + status + (code.Length > 0 ? " (" + code + ")" : "") + ".");
        }

        // Reads to the end, and gives up when there is more than maxBytes or it takes longer than maxTime.
        // declared is the length the store says the file has, or -1 when it does not say.
        public static byte[] ReadCapped(Stream s, long declared, long maxBytes, string name, TimeSpan maxTime)
        {
            if (declared > maxBytes) throw TooLarge(name, maxBytes);
            Stopwatch sw = Stopwatch.StartNew();
            using (MemoryStream ms = new MemoryStream())
            {
                byte[] buf = new byte[81920];
                int n;
                while ((n = s.Read(buf, 0, buf.Length)) > 0)
                {
                    if (ms.Length + n > maxBytes) throw TooLarge(name, maxBytes);
                    ms.Write(buf, 0, n);
                    if (sw.Elapsed > maxTime) throw new StoreException("Reading " + name + " took longer than " + AgentUpdate.Minutes(maxTime) + ". It was given up.");
                }
                return ms.ToArray();
            }
        }

        static StoreTooLargeException TooLarge(string name, long maxBytes)
        {
            return new StoreTooLargeException(name + " has more than the " + maxBytes + " bytes it can have.");
        }

        // As the viewer reads a location: null when the file is not there, and an error when the folder itself is not.
        public byte[] Find(string name, long maxBytes)
        {
            if (sas == null && !Directory.Exists(root)) throw new StoreException("The folder " + root + " was not found.");
            try { return Get(name, maxBytes); }
            catch (StoreMissingException) { return null; }
        }

        // Reads name from any store, never keeping more than maxBytes.
        public static byte[] Read(ISessionStore store, string name, long maxBytes)
        {
            ICappedStore c = store as ICappedStore;
            byte[] b = c != null ? c.Get(name, maxBytes) : store.Get(name);
            if (b != null && b.LongLength > maxBytes) throw TooLarge(name, maxBytes);
            return b;
        }
    }

    // ---------- the agent side ----------

    // What the agent needs to hand an update to the helper. Faked in tests.
    public interface IUpdateLauncher
    {
        void CopySelf(string to);
        void StartDetached(string exe, string arguments);
    }

    // Keeps the log short: a line that says the same as the last one is written once an hour, as "still ...".
    // A line that differs from the last one, including the first good one after a failure, is always written.
    public sealed class UpdateLogGate
    {
        public static readonly TimeSpan Repeat = TimeSpan.FromHours(1);
        string lastKey;
        DateTime lastUtc;

        // The text to log, or null to stay quiet.
        public string Offer(UpdateKind kind, string message, DateTime nowUtc)
        {
            string key = kind + "|" + message;
            if (key != lastKey)
            {
                lastKey = key;
                lastUtc = nowUtc;
                return message;
            }
            if (nowUtc - lastUtc < Repeat) return null;
            lastUtc = nowUtc;
            return "Still the same: " + message;
        }
    }

    // Checks for an update at start and every 6 hours while the installed agent runs, sooner after a check that did not
    // work, and every 30 minutes while the deployment is running.
    public sealed class AgentSelfUpdate
    {
        readonly ISessionStore store;
        readonly string key, current, dir;
        readonly Action<string> log;
        readonly IUpdateLauncher launcher;
        DateTime nextUtc = DateTime.MinValue;
        DateTime lastCheckUtc = DateTime.MinValue;
        bool waitFirst;
        // After a failed update the next check waits the full interval, deployment or not.
        bool held;
        UpdateKind lastKind = UpdateKind.Ok;
        int attempt;
        readonly UpdateLogGate gate = new UpdateLogGate();
        // The result of the last check as an AgentVersions code, and when it ran.
        public string State = AgentVersions.On;
        public DateTime? CheckedUtc;
        // The highest signed version seen in the update location (SeenFile), or null.
        string seen;
        // Set when a check finds the update location changed by someone without the update key: an alert for the admin.
        // Read and cleared by the agent; each kind is offered once per run.
        public Alert Warning;
        readonly HashSet<string> warned = new HashSet<string>();

        public AgentSelfUpdate(ISessionStore store, string publicKey, string current, string installDir, IUpdateLauncher launcher, Action<string> log)
        {
            this.store = store;
            key = publicKey;
            this.current = current;
            dir = installDir;
            this.launcher = launcher;
            this.log = log ?? delegate (string s) { };
            seen = ReadSeen(installDir);
        }

        public string Seen
        {
            get { return seen; }
        }

        static string ReadSeen(string installDir)
        {
            try
            {
                string f = Path.Combine(installDir ?? "", AgentUpdate.SeenFile);
                if (string.IsNullOrEmpty(installDir) || !File.Exists(f) || new FileInfo(f).Length > 256) return null;
                string v = File.ReadAllText(f).Trim();
                return SemVer.IsValid(v) ? v : null;
            }
            catch (Exception) { return null; }
        }

        void SaveSeen(string v)
        {
            seen = v;
            try { File.WriteAllText(Path.Combine(dir, AgentUpdate.SeenFile), v); }
            catch (Exception ex) { log("Could not keep the version " + v + ": " + ex.Message); }
        }

        // The alert for a check that says the update location was changed, once for each kind.
        void Warn(UpdateCheck r)
        {
            if (r.Why != AgentVersions.Rollback && r.Why != AgentVersions.Signature) return;
            if (!warned.Add(r.Why)) return;
            Alert a = new Alert();
            a.Key = "update|" + r.Why;
            a.Level = "warning";
            a.Title = r.Why == AgentVersions.Rollback ? "The agent update location may have been changed" : "The agent update is not signed with the update signature";
            a.Text = (r.Why == AgentVersions.Rollback
                ? "The update location has an older signed version than one this agent found there before, so agents stay on the old version. "
                : "agent/latest.json in the update location is not signed with the update signature of this agent. Either it was put there from a PC with another update signature, or someone who can write there changed it. ")
                + "Agents do not install it. Check the update location, and run Update the agents again.";
            a.Facts.Add(new Pair("Update location", store.Title));
            if (r.Manifest != null && !string.IsNullOrEmpty(r.Manifest.Version)) a.Facts.Add(new Pair("Version there", r.Manifest.Version));
            if (seen != null) a.Facts.Add(new Pair("Seen before", seen));
            a.Facts.Add(new Pair("Agent", current));
            Warning = a;
        }

        public DateTime NextUtc
        {
            get { return nextUtc; }
        }

        // Null when self-update is off: no key, no link, or a key or link that cannot be used. Says why in the log.
        public static AgentSelfUpdate For(string publicKey, string link, string current, string installDir, IUpdateLauncher launcher, Action<string> log)
        {
            CleanUp(installDir);
            UpdateDecision d = AgentUpdate.Decide(current, publicKey, link, current);
            if (d == UpdateDecision.NoKey) return null;
            if (d == UpdateDecision.NoLink)
            {
                log("Self-update is off: there is an update signature but no update link.");
                return null;
            }
            string problem = UpdateKeys.Problem(publicKey);
            if (problem != null)
            {
                log("Self-update is off: " + problem);
                return null;
            }
            ISessionStore st;
            try { st = UpdateSource.Open(link); }
            catch (Exception ex)
            {
                log("Self-update is off: " + ex.Message);
                return null;
            }
            string tried = Tried(installDir);
            AgentSelfUpdate u = new AgentSelfUpdate(st, publicKey, current, installDir, launcher, log);
            if (tried != null && tried != current)
            {
                u.waitFirst = true;
                log("The update to " + tried + " did not finish. Self-update is on and checks " + st.Title + " again in " + AgentUpdate.Every.TotalHours + " hours.");
            }
            else log("Self-update is on. It checks " + st.Title + " now and every " + AgentUpdate.Every.TotalHours + " hours, every " + AgentUpdate.DeployingEvery.TotalMinutes + " minutes while the deployment runs.");
            return u;
        }

        // The version the last update started to install, or null. The file is removed once read.
        static string Tried(string installDir)
        {
            try
            {
                string f = Path.Combine(installDir, AgentUpdate.TriedFile);
                if (!File.Exists(f)) return null;
                string v = File.ReadAllText(f).Trim();
                File.Delete(f);
                return v;
            }
            catch (Exception) { return null; }
        }

        // Removes what an earlier update left. The helper may still be closing, so this only tries.
        public static void CleanUp(string installDir)
        {
            try
            {
                string helper = Path.Combine(installDir, AgentUpdate.HelperName);
                if (File.Exists(helper)) File.Delete(helper);
                string stage = Path.Combine(installDir, AgentUpdate.StageFolder);
                if (Directory.Exists(stage)) Directory.Delete(stage, true);
            }
            catch (Exception) { }
        }

        // True when a newer version was downloaded and the helper was started. The agent then makes its last upload and exits.
        public bool Cycle(DateTime nowUtc)
        {
            return Cycle(nowUtc, false);
        }

        // deploying: the deployment on this device is not done yet, so a publish made now should be found soon.
        public bool Cycle(DateTime nowUtc, bool deploying)
        {
            DateTime due = nextUtc;
            // A deployment that starts again after being done must not wait out the rest of 6 hours.
            if (deploying && !held && lastCheckUtc > DateTime.MinValue && lastCheckUtc + AgentUpdate.DeployingEvery < due) due = lastCheckUtc + AgentUpdate.DeployingEvery;
            if (nowUtc < due) return false;
            if (waitFirst)
            {
                waitFirst = false;
                held = true;
                nextUtc = nowUtc + AgentUpdate.Every;
                return false;
            }
            held = false;
            UpdateCheck r;
            CheckedUtc = nowUtc;
            lastCheckUtc = nowUtc;
            try { r = AgentUpdate.Check(store, key, current, Path.Combine(dir, AgentUpdate.StageFolder), seen, AgentUpdate.ReadFailed(dir)); }
            catch (Exception ex)
            {
                r = new UpdateCheck();
                r.Kind = AgentUpdate.KindOf(ex);
                r.Why = AgentVersions.Link;
                r.Message = "Could not check: " + ex.Message;
            }
            State = r.Why;
            // A signed, valid version: the highest one is kept, so an older one put back later is told apart.
            if (r.Why == AgentVersions.On && r.Manifest != null && SemVer.IsValid(r.Manifest.Version) && (seen == null || SemVer.Compare(r.Manifest.Version, seen) > 0))
                SaveSeen(r.Manifest.Version);
            Warn(r);
            attempt = r.Kind == lastKind && r.Kind != UpdateKind.Ok ? attempt + 1 : 1;
            lastKind = r.Kind;
            TimeSpan wait = AgentUpdate.NextDelay(r.Kind, attempt, deploying);
            nextUtc = nowUtc + wait;
            string line = gate.Offer(r.Kind, r.Message, nowUtc);
            if (line != null) log("Update check: " + line + (r.Kind == UpdateKind.Ok ? "" : " Next check in " + AgentUpdate.Minutes(wait) + "."));
            if (r.Path == null) return false;
            try
            {
                string helper = Path.Combine(dir, AgentUpdate.HelperName);
                File.WriteAllText(Path.Combine(dir, AgentUpdate.TriedFile), r.Manifest.Version);
                launcher.CopySelf(helper);
                launcher.StartDetached(helper, "/agent-update-apply \"" + r.Path + "\" /sha256 " + r.Manifest.Sha256.ToUpperInvariant());
                log("The update helper is started. The agent stops so version " + r.Manifest.Version + " can replace it.");
                return true;
            }
            catch (Exception ex)
            {
                try { File.Delete(Path.Combine(dir, AgentUpdate.TriedFile)); } catch (Exception) { }
                log("The update could not be started, the agent goes on with " + current + ": " + ex.Message);
                return false;
            }
        }
    }

    // ---------- the helper that replaces the agent ----------

    // What the helper does to the device. Faked in tests, so no process is started or stopped there.
    public interface IUpdateOps
    {
        bool Exists(string path);
        string Hash(string path);
        // True when the agent has ended within the time.
        bool WaitForAgentExit(int ms);
        // Stops the agent processes of the target exe. Returns a description of those still running, or null.
        string StopAgents(string target);
        // Puts source in place of target and keeps the old file as a backup. Throws when it cannot.
        void Replace(string source, string target);
        void Restore(string target);
        void StartTask();
        void Delete(string path);
        void Sleep(int ms);
    }

    // What the helper uses to see that the new version started. WinUpdateOps has it; an IUpdateOps without it
    // replaces the exe and starts the task, as before 2.9.
    public interface IUpdateWatch
    {
        // Deletes AgentUpdate.StartedFile before the task is started.
        void ClearStarted();
        // True when the new version wrote AgentUpdate.StartedFile within the time.
        bool WaitForStart(int ms);
        // The new version started: the backup of the earlier one is not needed any more.
        void Started(string target);
        // Keeps the version that did not start in AgentUpdate.FailedFile, from AgentUpdate.TriedFile.
        void MarkFailed();
    }

    // What the helper uses to see that the agent was removed while it waited: a new version may start and end its
    // lifetime at once. WinUpdateOps has it.
    public interface IUpdateRemoval
    {
        // True when the agent's registry key is gone: its removal deletes the key first, then its files.
        bool Removed();
    }

    public static class UpdateApply
    {
        public const int WaitMs = 60000;
        public const int Tries = 10;

        // Waits for the agent to exit, puts the new exe in its place and starts the task again.
        // On any failure the task is started with the exe that was there, so the agent keeps running.
        public static int Run(IUpdateOps ops, string newExe, string target, string sha256, Action<string> log)
        {
            log("Update helper started for " + newExe + ".");
            if (!ops.Exists(newExe)) return Fail(ops, log, "The new TrackVice.exe is not there.", null);
            // The hash is what ties the file to the signed manifest, so without it nothing is replaced.
            if (string.IsNullOrEmpty(sha256)) return Fail(ops, log, "No SHA-256 was given for the new TrackVice.exe.", newExe);
            if (!string.Equals(ops.Hash(newExe), sha256, StringComparison.OrdinalIgnoreCase))
                return Fail(ops, log, "The new TrackVice.exe does not have the SHA-256 that was checked.", newExe);
            if (!ops.WaitForAgentExit(WaitMs))
            {
                string still = ops.StopAgents(target);
                if (still != null)
                {
                    log("The agent did not stop: " + still + ". The update is not installed.");
                    ops.Delete(newExe);
                    return 1;
                }
                // The agent is stopped now. Any program on the device can make and hold a mutex with the name of the
                // agent's, so the mutex alone must not keep an update out or leave the device without an agent:
                // no process runs the exe any more, and the task is started again whatever happens below.
                if (!ops.WaitForAgentExit(15000)) log("No agent process runs any more, but another program holds the mutex of the agent. The update goes on.");
            }
            Exception last = null;
            for (int i = 0; i < Tries; i++)
            {
                try
                {
                    ops.Replace(newExe, target);
                    last = null;
                    break;
                }
                catch (Exception ex) { last = ex; }
                ops.Sleep(1000);
            }
            if (last != null) return Fail(ops, log, "TrackVice.exe could not be replaced: " + last.Message, newExe);
            if (!string.Equals(ops.Hash(target), sha256, StringComparison.OrdinalIgnoreCase))
            {
                ops.Restore(target);
                return Fail(ops, log, "The replaced TrackVice.exe does not have the checked SHA-256. The earlier one is put back.", newExe);
            }
            ops.Delete(newExe);
            IUpdateWatch watch = ops as IUpdateWatch;
            IUpdateRemoval removal = ops as IUpdateRemoval;
            if (watch != null) watch.ClearStarted();
            ops.StartTask();
            if (watch != null)
            {
                bool started = watch.WaitForStart(StartMs);
                // The new version started and its removal deleted the folder, its start mark with it. Nothing is put back,
                // marked or logged: the folder waits to be deleted at the restart and must stay empty.
                if (removal != null && removal.Removed()) return 0;
                if (!started)
                {
                    log("The new TrackVice.exe did not start within " + (StartMs / 1000) + " seconds. The earlier one is put back.");
                    string still = ops.StopAgents(target);
                    if (still != null) log("Still running: " + still + ".");
                    ops.Restore(target);
                    watch.MarkFailed();
                    return Fail(ops, log, "The update did not start.", null);
                }
                watch.Started(target);
            }
            if (removal != null && removal.Removed()) return 0;
            log("TrackVice.exe is replaced and the agent is started again.");
            return 0;
        }

        // How long the helper waits for the new version to write AgentUpdate.StartedFile.
        public const int StartMs = 180000;

        static int Fail(IUpdateOps ops, Action<string> log, string why, string delete)
        {
            log(why + " The agent is started again with the version it had.");
            if (delete != null) ops.Delete(delete);
            ops.StartTask();
            return 1;
        }
    }

    // ---------- finding the running agent ----------

    public sealed class AgentProc
    {
        public int Id;
        public string Name;
        // Null when Windows did not give the path.
        public string Path;
        public string CommandLine;

        public string Describe()
        {
            return Name + " (process " + Id + (Path != null ? ", " + Path : "") + ")";
        }
    }

    public interface IProcessSource
    {
        List<AgentProc> Find(string processName);
        void Kill(int id);
    }

    public static class AgentProcesses
    {
        // The processes that run target. When the path could not be read, the command line decides.
        public static List<AgentProc> Matching(IEnumerable<AgentProc> all, string target, int self)
        {
            List<AgentProc> l = new List<AgentProc>();
            foreach (AgentProc p in all)
            {
                if (p.Id == self) continue;
                if (p.Path != null)
                {
                    if (string.Equals(p.Path, target, StringComparison.OrdinalIgnoreCase)) l.Add(p);
                }
                else if (Runs(p.CommandLine, target)) l.Add(p);
            }
            return l;
        }

        static bool Runs(string commandLine, string target)
        {
            if (string.IsNullOrEmpty(commandLine)) return false;
            string c = commandLine.TrimStart();
            if (c.StartsWith("\""))
            {
                int end = c.IndexOf('"', 1);
                c = end > 0 ? c.Substring(1, end - 1) : c.Substring(1);
            }
            else if (c.Length > target.Length && c[target.Length] == ' ') c = c.Substring(0, target.Length);
            return string.Equals(c, target, StringComparison.OrdinalIgnoreCase);
        }

        // Stops every process that runs target. Returns those still running, described, or null.
        public static string Stop(IProcessSource source, string target, int self)
        {
            string name = System.IO.Path.GetFileNameWithoutExtension(target);
            foreach (AgentProc p in Matching(source.Find(name), target, self))
            {
                try { source.Kill(p.Id); } catch (Exception) { }
            }
            return Describe(Matching(source.Find(name), target, self));
        }

        public static string Describe(List<AgentProc> l)
        {
            if (l.Count == 0) return null;
            List<string> s = new List<string>();
            foreach (AgentProc p in l) s.Add(p.Describe());
            return string.Join(", ", s.ToArray());
        }

        // The message when /agent-install cannot replace the running agent.
        public static string ReplaceFailed(string target, string reason, string running)
        {
            return "The running agent could not be replaced: " + reason
                + (running != null ? " " + running + " still runs " + target + "." : " Another program has " + target + " open.")
                + " Restart the device and run the install again.";
        }
    }

    // Processes on Windows. The path comes from the process itself, or from WMI when that is not allowed.
    public sealed class WinProcessSource : IProcessSource
    {
        public List<AgentProc> Find(string processName)
        {
            List<AgentProc> l = new List<AgentProc>();
            bool missing = false;
            foreach (Process p in Process.GetProcessesByName(processName))
            {
                AgentProc a = new AgentProc();
                a.Id = p.Id;
                a.Name = processName + ".exe";
                try { a.Path = p.MainModule.FileName; }
                catch (Exception) { missing = true; }
                p.Dispose();
                l.Add(a);
            }
            if (missing) FromWmi(processName, l);
            return l;
        }

        static void FromWmi(string processName, List<AgentProc> l)
        {
            try
            {
                using (System.Management.ManagementObjectSearcher s = new System.Management.ManagementObjectSearcher(
                    "SELECT ProcessId, ExecutablePath, CommandLine FROM Win32_Process WHERE Name = '" + Wql.Text(processName) + ".exe'"))
                using (System.Management.ManagementObjectCollection c = s.Get())
                    foreach (System.Management.ManagementBaseObject o in c)
                    {
                        int id = Convert.ToInt32(o["ProcessId"], CultureInfo.InvariantCulture);
                        foreach (AgentProc a in l)
                            if (a.Id == id && a.Path == null)
                            {
                                a.Path = o["ExecutablePath"] as string;
                                a.CommandLine = o["CommandLine"] as string;
                            }
                        o.Dispose();
                    }
            }
            catch (Exception) { }
        }

        public void Kill(int id)
        {
            using (Process p = Process.GetProcessById(id))
            {
                p.Kill();
                p.WaitForExit(5000);
            }
        }
    }

    // ---------- Windows implementations ----------

    public sealed class WinUpdateLauncher : IUpdateLauncher
    {
        readonly string self;

        public WinUpdateLauncher(string selfPath)
        {
            self = selfPath;
        }

        public void CopySelf(string to)
        {
            File.Copy(self, to, true);
        }

        // Started through WMI, so the helper is not part of the scheduled task and lives on when the agent exits.
        public void StartDetached(string exe, string arguments)
        {
            string cmd = "\"" + exe + "\" " + arguments;
            try
            {
                using (System.Management.ManagementClass mc = new System.Management.ManagementClass(@"root\cimv2:Win32_Process"))
                {
                    object rc = mc.InvokeMethod("Create", new object[] { cmd, System.IO.Path.GetDirectoryName(exe), null, null });
                    if (Convert.ToInt32(rc, CultureInfo.InvariantCulture) == 0) return;
                }
            }
            catch (Exception) { }
            ProcessStartInfo psi = new ProcessStartInfo(exe, arguments);
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            Process.Start(psi).Dispose();
        }
    }

    public sealed class WinUpdateOps : IUpdateOps, IUpdateWatch, IUpdateRemoval
    {
        readonly Func<string, int> schtasks;
        readonly string dir;
        readonly Func<bool> removed;

        public WinUpdateOps(Func<string, int> schtasks) : this(schtasks, null) { }

        public WinUpdateOps(Func<string, int> schtasks, string installDir) : this(schtasks, installDir, null) { }

        // removed: true when the agent was removed. Null: never.
        public WinUpdateOps(Func<string, int> schtasks, string installDir, Func<bool> removed)
        {
            this.schtasks = schtasks;
            dir = installDir;
            this.removed = removed;
        }

        public bool Removed()
        {
            try { return removed != null && removed(); }
            catch (Exception) { return false; }
        }

        string Started()
        {
            return Path.Combine(dir, AgentUpdate.StartedFile);
        }

        public void ClearStarted()
        {
            if (dir != null) Delete(Started());
        }

        public bool WaitForStart(int ms)
        {
            // Without the folder there is nothing to wait for: taken as started, as before.
            if (dir == null) return true;
            DateTime end = DateTime.UtcNow.AddMilliseconds(ms);
            while (true)
            {
                if (File.Exists(Started())) return true;
                if (DateTime.UtcNow >= end) return false;
                Thread.Sleep(1000);
            }
        }

        public void Started(string target)
        {
            Delete(target + ".old");
            Delete(target + ".new");
        }

        public void MarkFailed()
        {
            if (dir == null) return;
            try
            {
                string tried = Path.Combine(dir, AgentUpdate.TriedFile);
                string v = File.Exists(tried) && new FileInfo(tried).Length <= 256 ? File.ReadAllText(tried).Trim() : "";
                if (SemVer.IsValid(v)) File.WriteAllText(Path.Combine(dir, AgentUpdate.FailedFile), v);
            }
            catch (Exception) { }
        }

        public bool Exists(string path)
        {
            return File.Exists(path);
        }

        public string Hash(string path)
        {
            return AgentUpdate.Sha256OfFile(path);
        }

        public bool WaitForAgentExit(int ms)
        {
            try
            {
                using (Mutex m = new Mutex(false, @"Global\TrackViceAgent"))
                {
                    bool got;
                    try { got = m.WaitOne(ms); }
                    catch (AbandonedMutexException) { got = true; }
                    if (got) m.ReleaseMutex();
                    return got;
                }
            }
            catch (Exception) { return false; }
        }

        public string StopAgents(string target)
        {
            return AgentProcesses.Stop(new WinProcessSource(), target, Process.GetCurrentProcess().Id);
        }

        public void Replace(string source, string target)
        {
            string tmp = target + ".new";
            File.Copy(source, tmp, true);
            File.Replace(tmp, target, target + ".old");
        }

        public void Restore(string target)
        {
            try { File.Copy(target + ".old", target, true); } catch (Exception) { }
        }

        public void StartTask()
        {
            schtasks("/Run /TN \"" + Agent.TaskName + "\"");
        }

        public void Delete(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); }
            catch (Exception) { }
        }

        public void Sleep(int ms)
        {
            Thread.Sleep(ms);
        }
    }

    // ---------- publishing, on the administrator's PC ----------

    public static class UpdatePublisher
    {
        // Uploads the exe first and the signed manifest last, so a device never reads a manifest whose exe is not there.
        public static UpdateManifest Publish(ISessionStore to, byte[] exe, string version, RSACryptoServiceProvider key, DateTime nowUtc)
        {
            if (!SemVer.IsValid(version)) throw new ArgumentException("\"" + version + "\" is not a version number.");
            if (key.KeySize < UpdateManifest.KeyBits) throw new ArgumentException("The update signature is shorter than " + UpdateManifest.KeyBits + " bits.");
            UpdateManifest m = new UpdateManifest();
            m.Version = version;
            m.Sha256 = AgentUpdate.Sha256Hex(exe);
            m.Size = exe.LongLength;
            m.Blob = UpdateManifest.BlobFor(version);
            m.PublishedUtc = new DateTime(nowUtc.Ticks - nowUtc.Ticks % TimeSpan.TicksPerSecond, DateTimeKind.Utc);
            string problem = m.Problem();
            if (problem != null) throw new ArgumentException(problem);
            m.Sign(key);
            to.Put(m.Blob, exe, null);
            to.Put(UpdateManifest.Name, m.ToJson(), null);
            return m;
        }

        // TrackVice.exe /publish-agent /to <link or folder> [/exe <path>]
        public static int Cli(string to, string exePath, IUpdateKeyStore keys)
        {
            if (string.IsNullOrWhiteSpace(to)) throw new ArgumentException("Give where to put it: /publish-agent /to <SAS link with Write, or a folder>");
            if (!File.Exists(exePath)) throw new FileNotFoundException("TrackVice.exe was not found: " + exePath);
            string version = SemVer.OfFile(exePath);
            if (version == null) throw new ArgumentException("The version of " + exePath + " could not be read.");
            ISessionStore store = Stores.Open(to);
            bool created;
            using (RSACryptoServiceProvider key = UpdateKeys.LoadOrCreate(keys, out created))
            {
                string pub = UpdateKeys.PublicKey(key);
                if (created) Console.WriteLine("A new update signature was made and saved in " + keys.Where + ".");
                UpdateManifest m = Publish(store, File.ReadAllBytes(exePath), version, key, DateTime.UtcNow);
                Console.WriteLine("TrackVice " + m.Version + " is there for the devices in " + store.Title + " as " + m.Blob + ", with a signed " + UpdateManifest.Name + ".");
                Console.WriteLine("Agents with this update signature install it within 6 hours. Put the public key in $UpdateKey in Install-TrackViceAgent.ps1:");
                Console.WriteLine(pub);
            }
            return 0;
        }
    }
}
