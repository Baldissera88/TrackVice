namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.Globalization;
    using System.IO;
    using System.IO.Compression;
    using System.Net;
    using System.Text;
    using System.Threading;
    using System.Xml;
    using Microsoft.Win32;

    // ---------- where sessions are uploaded ----------

    public sealed class StoreEntry
    {
        public string Name;
        public DateTime ModifiedUtc;
        public long Size;
        // What the store says of this version of the file, where it says it (Azure: Etag and Content-MD5 of the listing).
        // Cleaned by StoreVersion: they come from the store, which anyone with the upload link can write to.
        public string ETag;
        public string ContentMd5;
        public readonly Dictionary<string, string> Meta = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    }

    public class StoreException : Exception
    {
        public StoreException(string message) : base(message) { }
    }

    // The file asked for is not in the store (as against: the store cannot be reached or refuses).
    public sealed class StoreMissingException : StoreException
    {
        public StoreMissingException(string message) : base(message) { }
    }

    // A place devices upload their sessions to, and the viewer lists and reads them from.
    public interface ISessionStore
    {
        string Title { get; }
        void Put(string name, byte[] data, Dictionary<string, string> meta);
        List<StoreEntry> List(string prefix);
        byte[] Get(string name);
    }

    // A store that can say "unchanged" instead of sending a file again: If-None-Match for Azure and a receiver, the size
    // and time of the file for a folder.
    public interface IConditionalStore
    {
        // The file, or null when it is still the version given. version is then the one of the file returned. A null
        // version reads the file. At most maxBytes, as ICappedStore.
        byte[] GetIfChanged(string name, long maxBytes, ref string version);
    }

    public static class StoreVersion
    {
        public const int MaxLength = 128;

        // An ETag or hash as a store sent it, or null when it is not one TrackVice sends back: printable ASCII without
        // spaces, of a sensible length. It goes back in a header, so nothing can end the header or add one.
        public static string Clean(string v)
        {
            if (string.IsNullOrEmpty(v) || v.Length > MaxLength) return null;
            foreach (char c in v) if (c <= ' ' || c > '~') return null;
            return v;
        }

        // The summary key of the content hash newer agents upload.
        public const string ContentKey = "content";

        public static bool IsHex32(string s)
        {
            if (s == null || s.Length != 32) return false;
            foreach (char ch in s) if (!(ch >= '0' && ch <= '9' || ch >= 'a' && ch <= 'f' || ch >= 'A' && ch <= 'F')) return false;
            return true;
        }

        // The version of a file in a folder: its size and when it was last written.
        public static string OfFile(long size, DateTime modifiedUtc)
        {
            return "f" + size.ToString(CultureInfo.InvariantCulture) + "-" + modifiedUtc.Ticks.ToString(CultureInfo.InvariantCulture);
        }

        // What says the content of an entry: the hash of the content where the store gives one (unchanged when only the
        // metadata changes), else its ETag, else the size and time. Null when the entry says nothing.
        public static string Content(StoreEntry e)
        {
            if (e == null) return null;
            // Agents from 2.2.1 say it themselves: a hash of the session without its upload time, the same for every
            // heartbeat. Taken only as 32 hex characters.
            string c;
            if (e.Meta.TryGetValue(ContentKey, out c) && IsHex32(c)) return "c:" + c.ToLowerInvariant();
            if (e.ContentMd5 != null) return "md5:" + e.ContentMd5;
            if (e.ETag != null) return "etag:" + e.ETag;
            if (e.Size > 0 && e.ModifiedUtc.Year > 2000) return OfFile(e.Size, e.ModifiedUtc);
            return null;
        }
    }

    public static class Stores
    {
        // The most that is read into memory from a store in one piece: above the largest thing TrackVice itself writes.
        public const long MaxDownload = 256L * 1024 * 1024;
        // A .meta file holds a few short values.
        public const long MaxMeta = 64 * 1024;

        // A name inside a store is parts of letters and the like with / between them. It never leaves the store:
        // no "..", no drive, no share, no backslash, no stream name, nothing below a space.
        public static bool SafeName(string name)
        {
            if (string.IsNullOrEmpty(name) || name.Length > 1024) return false;
            foreach (char c in name)
                if (c < ' ' || c == '\\' || c == ':' || c == 127) return false;
            foreach (string part in name.Split('/'))
                if (part.Length == 0 || part == "." || part == ".." || part.Trim().Length == 0) return false;
            return true;
        }

        public static void CheckName(string name)
        {
            if (!SafeName(name)) throw new StoreException("That is not a name TrackVice reads or writes in a store.");
        }

        // Reads a stream to its end, and refuses one that holds more than max bytes.
        public static byte[] ReadCapped(Stream s, long max, string tooLarge)
        {
            using (MemoryStream ms = new MemoryStream())
            {
                byte[] buf = new byte[81920];
                int r;
                long total = 0;
                while ((r = s.Read(buf, 0, buf.Length)) > 0)
                {
                    total += r;
                    if (total > max) throw new StoreException(tooLarge);
                    ms.Write(buf, 0, r);
                }
                return ms.ToArray();
            }
        }

        public static string TooLarge(string what, long max)
        {
            if (max < 1024 * 1024) return what + " is larger than " + max.ToString(CultureInfo.InvariantCulture) + " bytes. It was not read.";
            return what + " is larger than " + (max / (1024 * 1024)) + " MB. It was not read.";
        }

        public static bool IsUrl(string location)
        {
            return location != null && location.Trim().StartsWith("https://", StringComparison.OrdinalIgnoreCase);
        }

        public static ISessionStore Open(string location)
        {
            if (string.IsNullOrWhiteSpace(location)) throw new StoreException("No upload location is set.");
            location = location.Trim().Trim('"');
            // A receiver of the customer's own: an https link with tvr=1 in it (ReceiverStore). Every other https link is Azure.
            if (IsUrl(location)) return ReceiverStore.IsReceiver(location) ? (ISessionStore)new ReceiverStore(location) : new AzureStore(location);
            if (location.StartsWith("http://", StringComparison.OrdinalIgnoreCase)) throw new StoreException("The upload location must use https.");
            return new FolderStore(location);
        }
    }

    // A folder or a share. Each session is a file with a small .meta file beside it.
    public sealed class FolderStore : ISessionStore, IFindStore, ICappedStore, IConditionalStore
    {
        readonly string root;
        // The most files one listing returns, as for a container (AzureStore.MaxListed). Tests lower it.
        public static int MaxListed = 250000;

        public FolderStore(string folder)
        {
            root = folder;
        }

        public string Title
        {
            get { return root; }
        }

        string PathOf(string name)
        {
            Stores.CheckName(name);
            string path = Path.Combine(root, name.Replace('/', Path.DirectorySeparatorChar));
            // The name was checked part by part. This also holds when the folder itself is given in an odd way.
            string full = Path.GetFullPath(path), top = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (!full.StartsWith(top + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) throw new StoreException("That is not a name TrackVice reads or writes in a store.");
            return path;
        }

        static byte[] ReadFile(string path)
        {
            return ReadFile(path, Stores.MaxDownload);
        }

        static byte[] ReadFile(string path, long maxBytes)
        {
            long max = Math.Min(Math.Max(0, maxBytes), Stores.MaxDownload);
            if (new FileInfo(path).Length > max) throw new StoreException(Stores.TooLarge(Path.GetFileName(path), max));
            using (FileStream f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                return Stores.ReadCapped(f, max, Stores.TooLarge(Path.GetFileName(path), max));
        }

        // A share: links on it are followed by the file server, not by this computer.
        static bool IsShare(string folder)
        {
            string f = (folder ?? "").Replace('/', '\\');
            return f.StartsWith(@"\\", StringComparison.Ordinal) && !f.StartsWith(@"\\?\", StringComparison.Ordinal) && !f.StartsWith(@"\\.\", StringComparison.Ordinal)
                || f.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase);
        }

        // The agent writes here as SYSTEM. A folder on this computer may be one users can write to: a link in it, to a folder or a
        // file, would send what the agent writes or deletes somewhere else. So nothing below the store's folder may be a link.
        void CheckNoLinks(string path)
        {
            if (IsShare(root)) return;
            string top = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            for (string cur = Path.GetFullPath(path); cur != null && cur.Length > top.Length; cur = Path.GetDirectoryName(cur))
                if (AgentFolder.IsLink(cur)) throw new StoreException(cur + " is a link. TrackVice does not write through links in the upload folder.");
        }

        public void Put(string name, byte[] data, Dictionary<string, string> meta)
        {
            string path = PathOf(name);
            // Before a folder is made as well: it would be made on the other side of a link.
            CheckNoLinks(path);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            foreach (string p in new string[] { path, path + ".tmp", path + ".meta", path + ".meta.tmp" }) CheckNoLinks(p);
            StringBuilder sb = new StringBuilder();
            if (meta != null)
                foreach (KeyValuePair<string, string> kv in meta) sb.Append(kv.Key).Append('=').Append(Uri.EscapeDataString(kv.Value ?? "")).Append('\n');
            try
            {
                Replace(path, data);
                Replace(path + ".meta", Encoding.UTF8.GetBytes(sb.ToString()));
            }
            catch (IOException ex)
            {
                if (!UploadFaults.IsDiskFull(ex)) throw;
                // Half a file is not left behind on a full share: it would take the space the next try needs.
                foreach (string t in new string[] { path + ".tmp", path + ".meta.tmp" })
                    try { if (File.Exists(t)) File.Delete(t); } catch (Exception) { }
                throw new UploadException(UploadFault.Full, UploadFaults.FullText(root, ex.Message));
            }
        }

        // How a file is written. Tests put a full disk in its place.
        public static Action<string, byte[]> WriteBytes = WriteNew;

        // Only a file that is not there yet: one that someone puts at the name after the check is not written to.
        static void WriteNew(string path, byte[] data)
        {
            using (FileStream f = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read)) f.Write(data, 0, data.Length);
        }

        // Writes beside the file and swaps, so a reader never sees half a file.
        static void Replace(string path, byte[] data)
        {
            string tmp = path + ".tmp";
            // A file left there is written anew, not through: it may be a link to another file.
            if (File.Exists(tmp)) File.Delete(tmp);
            WriteBytes(tmp, data);
            if (File.Exists(path))
            {
                try { File.Replace(tmp, path, null); return; }
                catch (Exception) { File.Delete(path); }
            }
            File.Move(tmp, path);
        }

        // The summary of an upload as its .meta file had it, kept by the size and time of that file: a list of 2,000
        // uploads on a share then opens only the .meta files that are new or were written since, not all of them each time.
        sealed class KeptMeta
        {
            public long Size;
            public DateTime ModifiedUtc;
            public Dictionary<string, string> Values;
        }

        static readonly Dictionary<string, KeptMeta> metaKept = new Dictionary<string, KeptMeta>(StringComparer.OrdinalIgnoreCase);
        const int MaxMetaKept = 20000;
        // How many .meta files were opened, for the tests.
        public static int MetaReads;

        // Forgets what was kept for a folder, after files were deleted there.
        public static void ForgetMeta(string folder)
        {
            string top = (folder ?? "").TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            lock (metaKept)
            {
                List<string> drop = new List<string>();
                foreach (string k in metaKept.Keys) if (k.StartsWith(top, StringComparison.OrdinalIgnoreCase)) drop.Add(k);
                foreach (string k in drop) metaKept.Remove(k);
            }
        }

        static Dictionary<string, string> MetaOf(FileInfo meta)
        {
            long size = meta.Length;
            DateTime at = meta.LastWriteTimeUtc;
            KeptMeta k;
            lock (metaKept)
            {
                if (metaKept.TryGetValue(meta.FullName, out k) && k.Size == size && k.ModifiedUtc == at) return k.Values;
            }
            Dictionary<string, string> v = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            Interlocked.Increment(ref MetaReads);
            foreach (string line in File.ReadAllLines(meta.FullName))
            {
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                try { v[line.Substring(0, eq)] = Uri.UnescapeDataString(line.Substring(eq + 1)); }
                catch (UriFormatException) { v[line.Substring(0, eq)] = line.Substring(eq + 1); }
            }
            k = new KeptMeta();
            k.Size = size;
            k.ModifiedUtc = at;
            k.Values = v;
            lock (metaKept)
            {
                if (metaKept.Count >= MaxMetaKept) metaKept.Clear();
                metaKept[meta.FullName] = k;
            }
            return v;
        }

        public List<StoreEntry> List(string prefix)
        {
            List<StoreEntry> l = new List<StoreEntry>();
            if (!Directory.Exists(root)) throw new StoreException("The folder " + root + " was not found.");
            string dir = PathOf(prefix.TrimEnd('/'));
            if (!Directory.Exists(dir)) return l;
            // One pass over the folder gives the name, size and time of every file, the .meta files among them: no
            // question to the file server per upload. No further than MaxListed uploads (and their .meta files): a device
            // that fills the share with files cannot make the list grow without end. The Azure and receiver listings
            // stop the same way.
            List<FileInfo> files = new List<FileInfo>();
            foreach (FileInfo x in new DirectoryInfo(dir).EnumerateFiles())
            {
                files.Add(x);
                if (files.Count >= 2L * MaxListed + 2) break;
            }
            Dictionary<string, FileInfo> metas = new Dictionary<string, FileInfo>(StringComparer.OrdinalIgnoreCase);
            foreach (FileInfo f in files)
                if (f.Name.EndsWith(".meta", StringComparison.OrdinalIgnoreCase)) metas[f.Name] = f;
            foreach (FileInfo fi in files)
            {
                if (fi.Name.EndsWith(".meta", StringComparison.OrdinalIgnoreCase) || fi.Name.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)) continue;
                if (l.Count >= MaxListed) break;
                StoreEntry e = new StoreEntry();
                e.Name = prefix.TrimEnd('/') + "/" + fi.Name;
                try
                {
                    e.ModifiedUtc = fi.LastWriteTimeUtc;
                    e.Size = fi.Length;
                    e.ETag = StoreVersion.OfFile(fi.Length, fi.LastWriteTimeUtc);
                    FileInfo meta;
                    if (metas.TryGetValue(fi.Name + ".meta", out meta) && meta.Length <= Stores.MaxMeta)
                        foreach (KeyValuePair<string, string> kv in MetaOf(meta)) e.Meta[kv.Key] = kv.Value;
                }
                catch (IOException) { continue; }
                catch (UnauthorizedAccessException) { continue; }
                l.Add(e);
            }
            return l;
        }

        // Null when the file is not there. The folder itself must be.
        public byte[] Find(string name)
        {
            if (!Directory.Exists(root)) throw new StoreException("The folder " + root + " was not found.");
            string path = PathOf(name);
            return File.Exists(path) ? ReadFile(path) : null;
        }

        public byte[] Get(string name)
        {
            return Get(name, Stores.MaxDownload);
        }

        // At most maxBytes: a larger file is not read at all.
        public byte[] Get(string name, long maxBytes)
        {
            string path = PathOf(name);
            if (!File.Exists(path)) throw new StoreMissingException("That session is no longer in " + root + ".");
            return ReadFile(path, maxBytes);
        }

        // Only the size and time of the file are read while it is unchanged. They are taken before the file is read, so a
        // file written during the read is read again the next time.
        public byte[] GetIfChanged(string name, long maxBytes, ref string version)
        {
            string path = PathOf(name);
            FileInfo fi = new FileInfo(path);
            if (!fi.Exists) throw new StoreMissingException("That session is no longer in " + root + ".");
            string now = StoreVersion.OfFile(fi.Length, fi.LastWriteTimeUtc);
            if (version != null && version == now) return null;
            byte[] data = ReadFile(path, maxBytes);
            version = now;
            return data;
        }
    }

    // An Azure Storage container, reached with a shared access signature (SAS) link to the container.
    // A device needs Create and Write. The viewer needs Read and List.
    public sealed class AzureStore : ISessionStore, ICappedStore, IConditionalStore
    {
        readonly string container;
        readonly string sas;
        // The Date header of the last upload's answer and when it was sent and answered, for DeviceClock.
        public string LastDate;
        public DateTime LastSentUtc, LastReceivedUtc;

        // The most blobs one listing returns to the viewer.
        public const int MaxListed = 250000;

        public AzureStore(string url)
        {
            int q = url.IndexOf('?');
            if (q < 0) throw new StoreException("The link has no access token. Use the container's SAS link, which ends with ?sv=...&sig=...");
            container = url.Substring(0, q).TrimEnd('/');
            sas = url.Substring(q + 1).TrimStart('?', '&');
            Uri u;
            if (!Uri.TryCreate(container, UriKind.Absolute, out u) || u.AbsolutePath.Trim('/').Length == 0)
                throw new StoreException("The link must point at a container: https://<account>.blob.core.windows.net/<container>?<token>");
            if (u.AbsolutePath.Trim('/').IndexOf('/') >= 0)
                throw new StoreException("The link points at a file in the container. Use the SAS link of the container itself.");
        }

        public string Title
        {
            get { return container; }
        }

        // The address of a blob. Every part of the name is escaped, so a name with ? or # or % in it stays a name:
        // it cannot cut the token off, add to it, or point at another blob.
        public string UrlOf(string name)
        {
            Stores.CheckName(name);
            StringBuilder b = new StringBuilder(container);
            foreach (string part in name.Split('/')) b.Append('/').Append(Uri.EscapeDataString(part));
            return b.Append('?').Append(sas).ToString();
        }

        // 3.1.6: an upload link lets its holder write any name in the container, so a holder of one customer code can
        // write over the file of another device. The storage cannot stop that with one link for every device. What this
        // store does: it remembers how the storage named what it wrote last under each name (the ETag), and the next
        // upload of that name asks for "only if it is still that one". When it is not, someone else wrote or removed the
        // file in between: that is counted, and the file is written again as before. Only for as long as this store lives:
        // after a restart of the agent the first upload of a name is not checked.
        readonly Dictionary<string, string> wrote = new Dictionary<string, string>(StringComparer.Ordinal);
        const int MaxRemembered = 256;
        // How often a file this store wrote was found changed or removed by another writer, the last such name, and when.
        public int OtherWriter;
        public string OtherWriterName;
        public DateTime OtherWriterUtc;

        sealed class ChangedByOther : Exception
        {
            // The storage said the file is not there (404) instead of "not that one" (412).
            public bool Gone;
        }

        void NoteOther(string name)
        {
            OtherWriter++;
            OtherWriterName = name;
            OtherWriterUtc = DateTime.UtcNow;
        }

        public void Put(string name, byte[] data, Dictionary<string, string> meta)
        {
            string expect;
            lock (wrote) wrote.TryGetValue(name, out expect);
            try { PutOnce(name, data, meta, expect); }
            catch (ChangedByOther other)
            {
                lock (wrote) wrote.Remove(name);
                // "Not found" can also be the container: then the second try fails as well, and nothing is counted.
                if (!other.Gone) NoteOther(name);
                PutOnce(name, data, meta, null);
                if (other.Gone) NoteOther(name);
            }
        }

        void PutOnce(string name, byte[] data, Dictionary<string, string> meta, string ifMatch)
        {
            HttpWebRequest req = Http.Request(UrlOf(name));
            req.Method = "PUT";
            req.Headers["x-ms-blob-type"] = "BlockBlob";
            if (ifMatch != null) req.Headers["If-Match"] = ifMatch;
            req.ContentType = "application/octet-stream";
            if (meta != null)
                foreach (KeyValuePair<string, string> kv in meta)
                    if (!string.IsNullOrEmpty(kv.Value)) req.Headers["x-ms-meta-" + kv.Key] = Uri.EscapeDataString(kv.Value);
            req.ContentLength = data.Length;
            try
            {
                DateTime sent = DateTime.UtcNow;
                using (Stream s = req.GetRequestStream()) s.Write(data, 0, data.Length);
                using (HttpWebResponse r = (HttpWebResponse)req.GetResponse())
                {
                    int status = (int)r.StatusCode;
                    if (status < 200 || status > 299) throw new UploadException(UploadFault.Other, "The storage account answered HTTP " + status + ". The upload was not stored.", status, null, null);
                    LastReceivedUtc = DateTime.UtcNow;
                    LastSentUtc = sent;
                    LastDate = r.Headers["Date"];
                    string etag = StoreVersion.Clean(r.Headers["ETag"]);
                    lock (wrote)
                    {
                        if (etag == null) wrote.Remove(name);
                        else if (wrote.ContainsKey(name) || wrote.Count < MaxRemembered) wrote[name] = etag;
                    }
                }
            }
            catch (WebException ex)
            {
                HttpWebResponse no = ex.Response as HttpWebResponse;
                // 412: the file is not the one this store wrote. 404 to a conditional write: it was removed (a lifecycle
                // rule, a clean-up), which must not read as "the container was not found" and stop the uploads for an hour.
                if (ifMatch != null && no != null && ((int)no.StatusCode == 412 || (int)no.StatusCode == 404))
                {
                    ChangedByOther other = new ChangedByOther();
                    other.Gone = (int)no.StatusCode == 404;
                    try { no.Close(); } catch (Exception) { }
                    throw other;
                }
                throw ExplainUpload(ex);
            }
            // The connection broke while the body was sent.
            catch (IOException ex) { throw new UploadException(UploadFault.Network, "Could not reach " + new Uri(container).Host + ": " + ex.Message); }
        }

        // What the device clock is known to be off by, for the text of a TLS failure. Set by the agent.
        public TimeSpan? ClockOffset;

        // An upload that failed, with its kind and how long the storage asked to wait. Every answer of the storage is
        // read here, so a throttled, refused or blocked upload is told apart from a missing network.
        UploadException ExplainUpload(WebException ex)
        {
            string host = new Uri(container).Host;
            HttpWebResponse resp = ex.Response as HttpWebResponse;
            if (resp == null)
            {
                UploadFault k = UploadFaults.OfWebStatus(ex.Status);
                if (k == UploadFault.Tls) return new UploadException(k, UploadFaults.TlsText(host, ex.Message, ClockOffset, DateTime.UtcNow));
                return new UploadException(k == UploadFault.Other ? UploadFault.Network : k, "Could not reach " + host + ": " + ex.Message);
            }
            int status = (int)resp.StatusCode;
            string code = StoreVersion.Clean(resp.Headers["x-ms-error-code"]) ?? "";
            TimeSpan? wait = UploadFaults.Wait(status, resp.Headers["Retry-After"], resp.Headers["Date"], DateTime.UtcNow);
            try { resp.Close(); } catch (Exception) { }
            UploadFault kind = UploadFaults.OfStatus(status, code);
            switch (kind)
            {
                case UploadFault.Refused:
                    if (status == 404) return new UploadException(kind, "The container was not found. Check the link. The agent stops retrying and checks once an hour.", status, code, null);
                    return new UploadException(kind, UploadFaults.RefusedText(host, code), status, code, null);
                case UploadFault.Blocked: return new UploadException(kind, UploadFaults.BlockedText(host, status, code), status, code, null);
                case UploadFault.Throttled: return new UploadException(kind, UploadFaults.ThrottledText(host, status, code), status, code, wait);
                case UploadFault.Proxy: return new UploadException(kind, UploadFaults.ProxyText(host), status, code, null);
            }
            return new UploadException(kind, "The storage account answered HTTP " + status + (code.Length > 0 ? " (" + code + ")" : "") + ". The upload was not stored.", status, code, wait);
        }

        public List<StoreEntry> List(string prefix)
        {
            List<StoreEntry> l = new List<StoreEntry>();
            string marker = null;
            for (int page = 0; page < 50; page++)
            {
                if (l.Count >= MaxListed) break;
                string url = container + "?restype=container&comp=list&include=metadata&prefix=" + Uri.EscapeDataString(prefix)
                    + (marker != null ? "&marker=" + Uri.EscapeDataString(marker) : "") + "&" + sas;
                string xml = Encoding.UTF8.GetString(Fetch(url, "list"));
                l.AddRange(ParseList(xml, out marker));
                if (string.IsNullOrEmpty(marker)) break;
            }
            return l;
        }

        public byte[] Get(string name)
        {
            return Fetch(UrlOf(name), "read");
        }

        // At most maxBytes, so a file someone put in the container cannot fill the memory.
        public byte[] Get(string name, long maxBytes)
        {
            return Fetch(UrlOf(name), "read", maxBytes);
        }

        // Azure answers 304 Not Modified, with no body, while the blob still has the ETag given.
        public byte[] GetIfChanged(string name, long maxBytes, ref string version)
        {
            string etag = StoreVersion.Clean(version);
            bool same;
            string now;
            byte[] data = Fetch(UrlOf(name), "read", maxBytes, etag, out now, out same);
            if (same) return null;
            version = now;
            return data;
        }

        byte[] Fetch(string url, string what)
        {
            return Fetch(url, what, Stores.MaxDownload);
        }

        byte[] Fetch(string url, string what, long maxBytes)
        {
            string etag;
            bool same;
            return Fetch(url, what, maxBytes, null, out etag, out same);
        }

        // ifNoneMatch: an ETag from an earlier read; same is then true when Azure says the blob is unchanged.
        byte[] Fetch(string url, string what, long maxBytes, string ifNoneMatch, out string etag, out bool same)
        {
            etag = null;
            same = false;
            long max = Math.Min(Math.Max(0, maxBytes), Stores.MaxDownload);
            HttpWebRequest req = Http.Request(url);
            req.Method = "GET";
            if (ifNoneMatch != null) req.Headers[HttpRequestHeader.IfNoneMatch] = ifNoneMatch;
            try
            {
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                using (Stream s = resp.GetResponseStream())
                {
                    if (ifNoneMatch != null && (int)resp.StatusCode == 304) { same = true; return null; }
                    // Azure Storage answers a read itself. An answer that sends the link elsewhere is not followed.
                    if ((int)resp.StatusCode != 200) throw new StoreException("The storage account answered HTTP " + (int)resp.StatusCode + ".");
                    string tooLarge = Stores.TooLarge("The answer of the storage account", max);
                    if (resp.ContentLength > max) throw new StoreException(tooLarge);
                    byte[] data = Stores.ReadCapped(s, max, tooLarge);
                    etag = StoreVersion.Clean(resp.Headers[HttpResponseHeader.ETag]);
                    return data;
                }
            }
            catch (WebException ex)
            {
                HttpWebResponse r = ex.Response as HttpWebResponse;
                if (ifNoneMatch != null && r != null && (int)r.StatusCode == 304)
                {
                    try { r.Close(); } catch (Exception) { }
                    same = true;
                    return null;
                }
                throw Explain(ex, what);
            }
            catch (IOException ex) { throw new StoreException("Could not reach " + new Uri(container).Host + ": " + ex.Message); }
        }

        // The answer of List Blobs, with the metadata of every blob.
        public static List<StoreEntry> ParseList(string xml, out string marker)
        {
            List<StoreEntry> l = new List<StoreEntry>();
            marker = null;
            XmlDocument doc = new XmlDocument();
            doc.XmlResolver = null;
            // The answer of List Blobs has no document type. One that has is refused, so entities are never expanded or fetched.
            XmlReaderSettings set = new XmlReaderSettings();
            set.DtdProcessing = DtdProcessing.Prohibit;
            set.XmlResolver = null;
            // The answer starts with a byte order mark.
            using (StringReader text = new StringReader(xml.TrimStart('﻿')))
            using (XmlReader reader = XmlReader.Create(text, set))
                doc.Load(reader);
            foreach (XmlNode b in doc.SelectNodes("/EnumerationResults/Blobs/Blob"))
            {
                StoreEntry e = new StoreEntry();
                XmlNode n = b.SelectSingleNode("Name");
                if (n == null) continue;
                e.Name = n.InnerText;
                XmlNode m = b.SelectSingleNode("Properties/Last-Modified");
                DateTime t;
                if (m != null && DateTime.TryParse(m.InnerText, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out t)) e.ModifiedUtc = t;
                XmlNode len = b.SelectSingleNode("Properties/Content-Length");
                long size;
                if (len != null && long.TryParse(len.InnerText, NumberStyles.Integer, CultureInfo.InvariantCulture, out size)) e.Size = size;
                XmlNode tag = b.SelectSingleNode("Properties/Etag");
                if (tag != null) e.ETag = StoreVersion.Clean(tag.InnerText);
                XmlNode md5 = b.SelectSingleNode("Properties/Content-MD5");
                if (md5 != null) e.ContentMd5 = StoreVersion.Clean(md5.InnerText);
                XmlNode meta = b.SelectSingleNode("Metadata");
                if (meta != null)
                    foreach (XmlNode k in meta.ChildNodes)
                        if (k.NodeType == XmlNodeType.Element)
                        {
                            try { e.Meta[k.Name] = Uri.UnescapeDataString(k.InnerText); }
                            catch (UriFormatException) { e.Meta[k.Name] = k.InnerText; }
                        }
                l.Add(e);
            }
            XmlNode next = doc.SelectSingleNode("/EnumerationResults/NextMarker");
            if (next != null && next.InnerText.Length > 0) marker = next.InnerText;
            return l;
        }

        StoreException Explain(WebException ex, string what)
        {
            HttpWebResponse resp = ex.Response as HttpWebResponse;
            if (resp == null) return new StoreException("Could not reach " + new Uri(container).Host + ": " + ex.Message);
            int status = (int)resp.StatusCode;
            string code = resp.Headers["x-ms-error-code"] ?? "";
            try { resp.Close(); } catch (Exception) { }
            if (status == 403 && code == "AuthorizationPermissionMismatch")
                return new StoreException("The link does not allow TrackVice to " + what + ". The viewer needs a SAS with Read and List, a device one with Create and Write.");
            if (status == 403)
                return new StoreException("The storage account refused the link (" + (code.Length > 0 ? code : "HTTP 403") + "). It may have expired, be mistyped, or the storage firewall may block this network.");
            if (status == 404 && what == "read") return new StoreMissingException("That session is no longer in the container.");
            if (status == 404) return new StoreException("The container was not found. Check the link.");
            return new StoreException("The storage account answered HTTP " + status + (code.Length > 0 ? " (" + code + ")" : "") + ".");
        }
    }

    // ---------- the session, packed and summarised ----------

    public static class AgentData
    {
        public const string Prefix = "sessions/";
        // A session is a few megabytes of JSON. A small upload that unpacks to far more is not a session.
        public const long MaxSessionBytes = 128L * 1024 * 1024;
        // The longest value of the summary the list shows.
        public const int MaxSummaryText = 300;

        public static string BlobName(string id)
        {
            return Prefix + id + ".json.gz";
        }

        public static byte[] Pack(Session s)
        {
            byte[] json = Encoding.UTF8.GetBytes(s.ToJson());
            using (MemoryStream ms = new MemoryStream())
            {
                using (GZipStream gz = new GZipStream(ms, CompressionMode.Compress, true)) gz.Write(json, 0, json.Length);
                return ms.ToArray();
            }
        }

        public static Session Unpack(byte[] data)
        {
            try
            {
                return Session.FromGzip(data);
            }
            catch (Exception ex)
            {
                if (ex is StoreException) throw;
                throw new StoreException("That file is not a TrackVice session: " + ex.Message);
            }
        }

        static string Iso(DateTime t)
        {
            return t.ToUniversalTime().ToString("yyyy'-'MM'-'dd'T'HH':'mm':'ss'Z'", CultureInfo.InvariantCulture);
        }

        static DateTime? Time(StoreEntry e, string key)
        {
            string v;
            DateTime t;
            if (e.Meta.TryGetValue(key, out v) && DateTime.TryParse(v, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out t)) return t;
            return null;
        }

        // Counts are never below zero, whatever the upload says.
        static int Int(StoreEntry e, string key)
        {
            string v;
            int n;
            return e.Meta.TryGetValue(key, out v) && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out n) && n > 0 ? n : 0;
        }

        static string Str(StoreEntry e, string key)
        {
            string v;
            if (!e.Meta.TryGetValue(key, out v) || v == null) return null;
            v = ListText(v);
            return v.Length > 0 ? v : null;
        }

        // A value of the summary as the list shows it. Anyone who has the upload link can write the summary, so it is
        // one line of plain text of a sensible length: no control characters, and none that turn the reading direction
        // or hide text.
        public static string ListText(string v)
        {
            if (v == null) return null;
            StringBuilder b = new StringBuilder(Math.Min(v.Length, MaxSummaryText));
            foreach (char c in v)
            {
                if (b.Length >= MaxSummaryText) break;
                bool odd = c < ' ' || (c >= 127 && c < 160) || c == '\u2028' || c == '\u2029' || (c >= '\u200B' && c <= '\u200F') || (c >= '\u202A' && c <= '\u202E') || (c >= '\u2066' && c <= '\u2069') || c == '\uFEFF';
                b.Append(odd ? ' ' : c);
            }
            return b.ToString().Trim();
        }

        // The summary as it leaves the device: with the secrets hidden like the session itself.
        public static Dictionary<string, string> MaskedSummary(Dictionary<string, string> m)
        {
            Dictionary<string, string> r = new Dictionary<string, string>();
            foreach (KeyValuePair<string, string> kv in m) r[kv.Key] = Secrets.Mask(kv.Value);
            return r;
        }

        // What changes when the session changes, to upload only then.
        public static string Signature(Session s)
        {
            long pct = 0;
            int states = 0;
            foreach (Item i in s.Items) { pct += i.Percent ?? 0; states = states * 31 + (int)i.State; }
            return s.Items.Count + "|" + s.Events.Count + "|" + s.Findings.Count + "|" + (s.Outages == null ? 0 : s.Outages.Count) + "|" + pct + "|" + states + "|" + s.Computer + "|" + (s.Assigned == null ? 0 : s.Assigned.Count);
        }

        // The few values the list shows, saved with the session so the list needs no download.
        // The live view blob of the device: d/<liveid>.json. Agents before 2.8 do not write it.
        public const string LiveIdMeta = "liveid";
        // "1" when the total number of items is not known (DevicePercent.Known), written by agents from 3.1.6 on.
        public const string NoTotalMeta = "nototal";

        public static Dictionary<string, string> Summary(Session s, DateTime nowUtc, bool idle)
        {
            Dictionary<string, string> m = new Dictionary<string, string>();
            m["computer"] = s.Computer;
            m["kind"] = s.Kind;
            m["profile"] = s.GetInfo("Task sequence") ?? s.GetInfo("Autopilot profile");
            m["tenant"] = s.GetInfo("Tenant");
            // Counted as the head card of the viewer counts them. A step the task sequence went past is settled: viewers call a
            // device done when done reaches items, and failed when failed is above 0.
            ItemCounts n = ItemCounts.Of(s);
            m["items"] = n.Total.ToString(CultureInfo.InvariantCulture);
            m["done"] = (n.Done + TsOutcome.Passed(s)).ToString(CultureInfo.InvariantCulture);
            // A task sequence that says it failed counts as one failure when no step of it says so.
            m["failed"] = Math.Max(TsOutcome.Failed(s) ? 1 : 0, TsOutcome.Failing(s)).ToString(CultureInfo.InvariantCulture);
            // Between two steps of a task sequence nothing runs, and it has not ended: counted as one thing in progress, so
            // every viewer, an older one too, lists the device as deploying and not as done.
            bool between = TsOutcome.Between(s, nowUtc);
            m["active"] = (s.CountActive + (between ? 1 : 0)).ToString(CultureInfo.InvariantCulture);
            // A task sequence of which only the steps that started are known: "4 of 5" would read as nearly done. Lists
            // and the wall then say what is done, and no total. An older viewer does not read this value.
            if (!DevicePercent.Known(s, null)) m[NoTotalMeta] = "1";
            Item cur = null;
            foreach (Item i in s.Items)
                if (States.IsActive(i.State) && i.Key != SccmFeed.RunKey && (cur == null || i.LastUtc > cur.LastUtc)) cur = i;
            if (cur != null) m["current"] = Txt.Short(WallModel.Doing(cur), 120);
            else if (between) m["current"] = TsOutcome.BetweenText;
            DateTime? first = s.FirstUtc;
            if (first.HasValue) m["started"] = Iso(first.Value);
            DateTime? ended = between ? null : WallModel.Ended(s);
            if (ended.HasValue) m["ended"] = Iso(ended.Value);
            m["updated"] = Iso(nowUtc);
            m["idle"] = idle ? "1" : "0";
            m["version"] = s.AppVersion;
            AgentVersions.AddMeta(s, m);
            if (s.GetInfo("Earlier names") != null) m["names"] = s.GetInfo("Earlier names");
            m["user"] = Who.Upn(s);
            m["username"] = Who.Name(s);
            DateTime? off = OffTime.OffSince(s);
            if (off.HasValue) m[OffTime.MetaKey] = Iso(off.Value);
            if (s.GetInfo(AgentRemoval.Info) != null) m[AgentRemoval.Meta] = s.GetInfo(AgentRemoval.Info);
            string live = s.GetInfo(Agent.LiveIdInfo);
            if (live != null && LiveViewContract.Did.IsMatch(live)) m[LiveIdMeta] = live;
            return m;
        }

        // When the device last uploaded. The summary has the device's own time; the store has its own (Last-Modified of
        // the blob, or the time the share wrote the file). A device whose clock is off would look silent, or alive when it
        // is not, so when the two differ by more than DeviceClock.MaxOffset the store's time is taken.
        public static DateTime LastUpload(DateTime? deviceUtc, DateTime storeUtc)
        {
            if (!deviceUtc.HasValue) return storeUtc;
            if (storeUtc.Year <= 2000) return deviceUtc.Value;
            TimeSpan off = deviceUtc.Value - storeUtc;
            return off.Duration() > DeviceClock.MaxOffset ? storeUtc : deviceUtc.Value;
        }

        public const string RemovedText = "Agent removed";

        public static RemoteDeployment ToDeployment(StoreEntry e, DateTime nowUtc)
        {
            RemoteDeployment d = new RemoteDeployment();
            d.Key = e.Name;
            // The name comes from the store: it is cut at the last / by hand, as Path.GetFileName refuses some characters.
            d.Device = Str(e, "computer") ?? ListText(e.Name.Substring(e.Name.LastIndexOf('/') + 1));
            d.Profile = Str(e, "profile");
            d.User = Str(e, "kind");
            d.Detail = Str(e, "tenant");
            // The agent has no serial number to show. Earlier computer names go there, so searching for one finds the device.
            d.Serial = Str(e, "names");
            d.EnrollUser = Who.Join(Str(e, "username"), Str(e, "user"));
            d.Version = Str(e, "version");
            d.StartUtc = Time(e, "started");
            d.LastUtc = LastUpload(Time(e, "updated"), e.ModifiedUtc);
            d.Stamp = StoreVersion.Content(e);
            d.Size = e.Size;
            int items = Int(e, "items"), done = Int(e, "done"), failed = Int(e, "failed"), active = Int(e, "active");
            bool idle = Str(e, "idle") == "1";
            bool silent = !idle && nowUtc - d.LastUtc > TimeSpan.FromMinutes(5);
            // Only once the device is quiet: one that shut down has stopped uploading, one whose restart was cancelled has not.
            string off = nowUtc - d.LastUtc > TimeSpan.FromMinutes(2) ? OffTime.ListText(Time(e, OffTime.MetaKey), nowUtc) : null;
            // Removed with /agent-remove: its last upload said so. It is not a device that stopped sending.
            bool removed = Time(e, AgentRemoval.Meta).HasValue;
            if (removed) off = null;
            string progress = Str(e, NoTotalMeta) == "1" ? done + " done" : done + " of " + items + " done";
            if (items == 0)
            {
                d.State = State.Pending;
                d.StateText = "Nothing has started yet";
            }
            else if (active > 0)
            {
                d.State = failed > 0 ? State.Failed : State.Installing;
                d.StateText = progress + (failed > 0 ? ", " + failed + " failed" : "") + (Str(e, "current") != null ? " · " + Str(e, "current") : "");
            }
            else if (failed > 0)
            {
                d.State = State.Failed;
                d.StateText = failed + " failed, " + progress;
            }
            else
            {
                d.State = done >= items ? State.Succeeded : State.Pending;
                d.StateText = done >= items ? "Done, " + items + " item" + (items == 1 ? "" : "s") : progress + ", the rest is waiting";
            }
            if (off != null)
            {
                // Shut down cleanly: the device is off, like a resealed device, not stalled.
                if (States.IsActive(d.State)) d.State = State.Pending;
                d.StateText = off + " · " + d.StateText;
                silent = false;
            }
            if (removed)
            {
                if (States.IsActive(d.State)) d.State = State.Pending;
                d.StateText = RemovedText + " · " + d.StateText;
                silent = false;
            }
            if (silent)
            {
                if (d.State == State.Installing) d.State = State.Unknown;
                d.StateText = "No upload for " + Txt.DurationShort(nowUtc - d.LastUtc) + " · " + d.StateText;
            }
            if (!States.IsActive(d.State) && d.State != State.Unknown) d.EndUtc = d.LastUtc;
            return d.Clean();
        }
    }

    // ---------- the viewer side ----------

    // Lists the sessions devices have uploaded.
    public sealed class AgentCatalog : IRemoteCatalog
    {
        readonly ISessionStore store;

        public AgentCatalog(ISessionStore s)
        {
            store = s;
        }

        public string Title
        {
            get { return "the uploaded sessions"; }
        }

        public string Source
        {
            get { return store.Title; }
        }

        public int RefreshSeconds
        {
            get { return 15; }
        }

        public List<RemoteDeployment> List(DateTime sinceUtc)
        {
            DateTime now = DateTime.UtcNow;
            List<RemoteDeployment> l = new List<RemoteDeployment>();
            foreach (StoreEntry e in store.List(AgentData.Prefix))
            {
                // A blob with a name TrackVice never writes, put there by anyone with the upload link, is not listed.
                if (e.Name == null || !Stores.SafeName(e.Name) || !e.Name.EndsWith(".json.gz", StringComparison.OrdinalIgnoreCase)) continue;
                RemoteDeployment d = AgentData.ToDeployment(e, now);
                // A folder's version is the size and time of the file, which whoever writes the file can set.
                if (!(store is FolderStore)) d.StoreTag = e.ETag;
                if (d.LastUtc >= sinceUtc) l.Add(d);
            }
            l.Sort(delegate (RemoteDeployment a, RemoteDeployment b) { return b.LastUtc.CompareTo(a.LastUtc); });
            return l;
        }

        public IRemoteFeed Open(RemoteDeployment d)
        {
            return new AgentFeed(store, d.Key);
        }

        public ISessionStore Store
        {
            get { return store; }
        }

        // The history records of finished deployments since a time (2.9.2 agents write them), newest first. Empty when
        // there are none or the store cannot list them.
        // The records are listed once and kept HistoryCache.Keep (Statistics, reports and their refreshes read them
        // again and again; a large customer has tens of thousands). Kept per store, in memory only.
        public List<DeploymentRecord> History(DateTime sinceUtc, string customer)
        {
            try { return HistoryCache.Get(store, sinceUtc, customer, DateTime.UtcNow); }
            catch (Exception) { return new List<DeploymentRecord>(); }
        }

        // One uploaded session, whole.
        public Session Load(string key)
        {
            return WithNames(AgentData.Unpack(store.Get(key)));
        }

        // Names read from Intune in this window, for sessions read outside a watched device: Statistics, Compare and reports.
        public static Dictionary<string, string> KnownNames;

        // Told of each session read here, so the window notes the items it names by ID (the live view names file).
        public static Action<Session> Seen;

        public static Session WithNames(Session s)
        {
            Action<Session> seen = Seen;
            if (s != null && seen != null) { try { seen(s); } catch (Exception) { } }
            Dictionary<string, string> names = KnownNames;
            if (s != null && names != null && names.Count > 0) new Tracker(s).AddNames(names);
            return s;
        }

        // The zip of logs the device uploaded beside a session, or null when it has not uploaded one.
        public StoreEntry FindLogs(string key)
        {
            string name = LogBundle.NameFor(key);
            foreach (StoreEntry e in store.List(LogBundle.Prefix))
                if (string.Equals(e.Name, name, StringComparison.OrdinalIgnoreCase)) return e;
            return null;
        }

        public bool HasLogs(string key)
        {
            return FindLogs(key) != null;
        }

        // The zip itself, or null when there is none.
        public byte[] GetLogs(string key)
        {
            StoreEntry e = FindLogs(key);
            return e == null ? null : store.Get(e.Name);
        }

        // Every session uploaded since a time, newest first, at most max of them. A session that cannot be read is skipped.
        public List<Session> LoadAll(DateTime sinceUtc, int max, Action<int, int> progress)
        {
            List<RemoteDeployment> list = List(sinceUtc);
            if (list.Count > max) list.RemoveRange(max, list.Count - max);
            List<Session> sessions = new List<Session>();
            for (int i = 0; i < list.Count; i++)
            {
                if (progress != null) progress(i, list.Count);
                try { sessions.Add(Load(list[i].Key)); }
                catch (Exception) { }
            }
            if (progress != null) progress(list.Count, list.Count);
            return sessions;
        }
    }

    // Follows one uploaded session. Each read that finds a newer upload replaces the whole session.
    public sealed class AgentFeed : IRemoteFeed
    {
        readonly ISessionStore store;
        readonly string name;
        int lastLength = -1;
        int lastHash;
        string version;
        // Reads the store answered with "unchanged", and reads that brought the whole file.
        public int NotModified, Downloads;

        public AgentFeed(ISessionStore s, string blob)
        {
            store = s;
            name = blob;
        }

        public ISessionStore Store
        {
            get { return store; }
        }

        // The session blob this feed follows, such as "sessions/<id>.json.gz".
        public string Blob
        {
            get { return name; }
        }

        public string Mode
        {
            get { return Modes.Agent; }
        }

        public int PollMs
        {
            get { return 5000; }
        }

        public Batch Read(DateTime nowUtc)
        {
            byte[] data;
            IConditionalStore cs = store as IConditionalStore;
            if (cs != null)
            {
                string v = version;
                data = cs.GetIfChanged(name, Stores.MaxDownload, ref v);
                if (data == null) { NotModified++; return new Batch(); }
                version = v;
            }
            else data = store.Get(name);
            Downloads++;
            int hash = 17;
            foreach (byte b in data) hash = unchecked(hash * 31 + b);
            Batch batch = new Batch();
            if (data.Length == lastLength && hash == lastHash) return batch;
            lastLength = data.Length;
            lastHash = hash;
            batch.Replace = AgentData.Unpack(data);
            batch.Sources.Add(name);
            return batch;
        }
    }

    // ---------- the device side ----------

    public sealed class AgentOptions
    {
        public string Upload;
        public int KeepHours = 48;
        public int MaxDays = AgentLifetime.DefaultMaxDays;
        public int IdleMinutes = 30;
        public bool Once;
        public string Alert;
        public bool AlertTest;
        public bool Mask = true;
        // /raw-logs: the log files in the log zip go up as they are on the device. The session and the alerts stay masked.
        public bool RawLogs;
        // Set by /agent-start for the agent in a task sequence: the session ID from /id or the device, and the end with the task sequence.
        public string Id;
        public bool TaskSequence;
        // Self-update: the administrator's public key and where the signed release is read from.
        public string UpdateKey;
        public string UpdateLink;
        // The customer name from /customer, saved with the installed agent.
        public string CustomerName;
        // /auto-timezone, or the customer code: turn on automatic time zone at install.
        public bool AutoTimeZone;
        // /no-mdm-pack: no MDM pack when MDM errors appear, and no MDM event logs or PolicyVice snapshot in Collect diagnostics.
        public bool MdmPack = true;
        // /policyvice-download (3.1.6): the agent may download PolicyVice.exe from its GitHub release for the snapshot in
        // the MDM pack, when no PolicyVice is installed on the device. Off without it: the agent then asks GitHub for nothing.
        public bool PolicyViceDownload;
        public const string PolicyViceDownloadValue = "PolicyViceDownload";

        // A switch of the command line without a value, as /no-mask. False when it is not one of these.
        public bool Flag(string name)
        {
            switch ((name ?? "").TrimStart('/', '-').ToLowerInvariant())
            {
                case "no-mask": Mask = false; return true;
                case "raw-logs": RawLogs = true; return true;
                case "no-mdm-pack": MdmPack = false; return true;
                case "policyvice-download": PolicyViceDownload = true; return true;
                default: return false;
            }
        }

        // The switches /agent-install keeps under the agent's registry key: a value to write, or null to delete it.
        public Dictionary<string, string> Saved()
        {
            Dictionary<string, string> d = new Dictionary<string, string>();
            d["Mask"] = Mask ? null : "0";
            d["RawLogs"] = RawLogs ? "1" : null;
            d[TrackVice.MdmPack.RegValue] = MdmPack ? null : "0";
            d[PolicyViceDownloadValue] = PolicyViceDownload && MdmPack ? "1" : null;
            return d;
        }

        // The switches the installed agent reads back at its start.
        public void ReadSaved(Func<string, string> reg)
        {
            if (reg("Mask") == "0") Mask = false;
            if (reg("RawLogs") == "1") RawLogs = true;
            if (reg(TrackVice.MdmPack.RegValue) == "0") MdmPack = false;
            if (reg(PolicyViceDownloadValue) == "1") PolicyViceDownload = true;
        }
    }

    // Runs on the device while it deploys: reads it like the window does, and uploads the session as it changes.
    public sealed class Agent
    {
        public const string Key = @"SOFTWARE\TrackVice\Agent";
        public const string TaskName = "TrackVice Agent";

        readonly ISessionStore store;
        readonly string id;
        string lastSignature;
        DateTime lastChange;
        public int Uploads;
        // Of the uploads: those that built the session anew, and the heartbeats that only put in the time.
        public int Builds, Beats;
        public long Bytes;
        public string LastError;
        // The times uploads failed because of the network, sent with the session.
        public readonly OutageRecorder Outages = new OutageRecorder();
        // While a resealed device waits for its user: upload only when something changed.
        public bool Paused;
        // When to upload, and the session as it was built last.
        public readonly UploadCadence Cadence = new UploadCadence();
        UploadBody body;
        // Since when a change waits for storage, and how many uploads had to be raised to normal priority.
        DateTime pendingSince = DateTime.MinValue;
        public int StarvedUploads;
        // The content hash of the last session that is in storage.
        string stored;
        // When the last uploads were made, for the live view's heartbeat chart.
        public readonly List<DateTime> UploadTimes = new List<DateTime>();

        public Agent(ISessionStore s, string sessionId, DateTime nowUtc)
        {
            store = s;
            id = sessionId;
            lastChange = nowUtc;
        }

        // The clock was set by this much (ClockJump): what the agent remembers by the clock moves with it, so a
        // corrected clock neither makes the device idle at once nor keeps it busy for days.
        public void ClockMoved(TimeSpan by)
        {
            lastChange = Shift(lastChange, by);
            if (pendingSince != DateTime.MinValue) pendingSince = Shift(pendingSince, by);
        }

        public static DateTime Shift(DateTime t, TimeSpan by)
        {
            long ticks = t.Ticks + by.Ticks;
            if (ticks < DateTime.MinValue.Ticks) ticks = DateTime.MinValue.Ticks;
            if (ticks > DateTime.MaxValue.Ticks) ticks = DateTime.MaxValue.Ticks;
            return new DateTime(ticks, t.Kind);
        }

        // The proxies uploads may go through, when the agent runs on a device. Null: the system's, as before 2.9.
        public ProxyChoice Proxies;

        public bool Idle(Session s, DateTime nowUtc, int idleMinutes)
        {
            // Between two steps of a task sequence the device is not idle, however short the idle time is set: "deployment
            // done", its message and the count to the agent's removal must not start there.
            if (TsOutcome.Between(s, nowUtc)) return false;
            return s.Items.Count > 0 && s.CountActive == 0 && nowUtc - lastChange >= TimeSpan.FromMinutes(idleMinutes);
        }

        // Uploads a change within seconds, and a heartbeat when nothing changed, so the list shows the agent is alive.
        // See UploadCadence. force: now, whatever the cadence says (the last upload, a shutdown, an update).
        public bool Cycle(Session s, DateTime nowUtc, AgentOptions o, bool force)
        {
            string sig = AgentData.Signature(s);
            if (sig != lastSignature)
            {
                lastSignature = sig;
                lastChange = nowUtc;
            }
            s.Outages = Outages.Snapshot();
            string content = AgentCadence.ContentSignature(s);
            bool idle = Idle(s, nowUtc, o.IdleMinutes);
            bool pending = body == null || content != body.Signature || body.Content != stored || body.Masked != o.Mask;
            if (!pending) pendingSince = DateTime.MinValue;
            else if (pendingSince == DateTime.MinValue) pendingSince = nowUtc;
            UploadStep step = Cadence.Next(pending, idle, Paused, force, nowUtc);
            if (step == UploadStep.None) return false;
            double built = -1;
            // A change that waited long: this upload runs at normal priority, so below normal cannot hold it back for good.
            bool raised = false;
            ThreadPriority before = ThreadPriority.Normal;
            if (pending && UploadCadence.Starved(pendingSince, nowUtc))
            {
                try { before = Thread.CurrentThread.Priority; Thread.CurrentThread.Priority = ThreadPriority.AboveNormal; raised = true; StarvedUploads++; }
                catch (Exception) { }
            }
            try
            {
                // Built again when the session changed, when the body is old, and when it was made with another choice of
                // masking: a body kept for heartbeats never goes up less masked than this upload asks.
                bool rebuild = body == null || !body.CanBeat || content != body.Signature || body.Masked != o.Mask || nowUtc - body.BuiltUtc >= TimeSpan.FromSeconds(UploadCadence.RebuildSeconds) || nowUtc < body.BuiltUtc;
                if (rebuild)
                {
                    body = UploadBody.Build(s, o.Mask, content, nowUtc);
                    built = body.BuildSeconds;
                }
                byte[] data;
                if (body.CanBeat) data = body.Pack(nowUtc);
                else
                {
                    // The time could not be put in afterwards: built again with it.
                    s.SavedUtc = nowUtc;
                    data = AgentData.Pack(o.Mask ? Secrets.MaskedCopy(s) : s);
                }
                s.SavedUtc = nowUtc;
                Dictionary<string, string> summary = AgentData.Summary(s, nowUtc, idle);
                summary = o.Mask ? AgentData.MaskedSummary(summary) : summary;
                summary[AgentCadence.MetaContent] = body.Content;
                summary[AgentCadence.MetaBeat] = UploadCadence.BeatSeconds(idle).ToString(CultureInfo.InvariantCulture);
                store.Put(AgentData.BlobName(id), data, summary);
                NoteOtherWriter(store, s);
                stored = body.Content;
                pendingSince = DateTime.MinValue;
                Cadence.Done(nowUtc, true, built);
                Uploads++;
                if (rebuild) Builds++;
                else Beats++;
                Bytes += data.Length;
                UploadTimes.Add(nowUtc);
                if (UploadTimes.Count > LiveViewContract.MaxUploads) UploadTimes.RemoveAt(0);
                LastError = null;
                Outages.Success(nowUtc);
                if (Proxies != null) Proxies.Worked();
                return true;
            }
            catch (Exception ex)
            {
                UploadFault kind = UploadFaults.Of(ex);
                Cadence.Failed(nowUtc, kind, UploadFaults.RetryAfterOf(ex), idle, built);
                LastError = ex.Message;
                if (kind == UploadFault.Refused && LastError.IndexOf("stops retrying", StringComparison.Ordinal) < 0) LastError += " The agent stops retrying and checks once an hour.";
                // Only a missing network is an outage: a refused link, a throttled storage or a full share is not.
                if (!(ex is UploadException) || kind == UploadFault.Network) Outages.Failure(nowUtc, ex.Message);
                if (Proxies != null)
                {
                    if (kind == UploadFault.Network || kind == UploadFault.Proxy) Proxies.Failed();
                }
                return false;
            }
            finally
            {
                if (raised) { try { Thread.CurrentThread.Priority = before; } catch (Exception) { } }
            }
        }

        // Sets up what keeps uploads going on a device: jitter on the waits, the proxies to try, and the queue for logs.
        public static void PrepareNet(Agent a, LogUploads logs, string upload, Action<string> log)
        {
            a.Cadence.Jitter = new Random();
            try
            {
                ProxyChoice p = ProxyChoice.ForDevice(upload, log);
                ProxyChoice.Active = p;
                a.Proxies = p;
                if (log != null && Stores.IsUrl(upload)) log(p.Describe());
            }
            catch (Exception ex) { if (log != null) log("Proxy settings could not be read: " + ex.Message); }
            if (logs != null)
            {
                logs.Queue = new UploadQueue(log);
                logs.Online = delegate { return a.LastError == null; };
            }
        }

        // 3.1.6: the session's file in the storage was changed or removed by another writer since this agent wrote it
        // (AzureStore.OtherWriter). The session says so from its next upload, where the viewer shows it with the device.
        public const string OtherWriterInfo = "Storage warning";

        public static string OtherWriterText(int times, string name, DateTime lastUtc)
        {
            return "Something other than this agent changed or removed a file of this session in the storage (" + Txt.Short(name ?? "", 120) + "), " + (times == 1 ? "once" : times + " times") + ", last noticed at "
                + lastUtc.ToUniversalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) + " UTC. The agent wrote it again. Everyone who holds a customer code or the upload link of this customer can write there.";
        }

        public static void NoteOtherWriter(ISessionStore store, Session s)
        {
            AzureStore z = store as AzureStore;
            if (z == null || s == null || z.OtherWriter == 0) return;
            string text = OtherWriterText(z.OtherWriter, z.OtherWriterName, z.OtherWriterUtc);
            if (s.GetInfo(OtherWriterInfo) == text) return;
            s.SetInfo(OtherWriterInfo, text);
            try { Log(text); } catch (Exception) { }
        }

        // The device clock as the last upload measured it, for the text of a TLS failure.
        public static void NoteClock(ISessionStore store, Session s)
        {
            AzureStore z = store as AzureStore;
            if (z != null && s != null) z.ClockOffset = DeviceClock.OffsetOf(s);
        }

        // ---- running as the scheduled task ----

        // Where the agent is: in Program Files, or in Program Files (x86) for an agent of 2.8 or older that ran as a
        // 32-bit process and is not moved yet (AgentFiles.Legacy).
        public static string InstallDir
        {
            get { return InstallDirFor(AgentFiles.Legacy, AgentFiles.ProgramFiles, AgentFiles.LegacyProgramFiles); }
        }

        // The agent, its update helper and the helper's start check all use this folder, so an update of an agent that
        // is not moved yet is put back in the folder it runs from.
        public static string InstallDirFor(bool legacy, string programFiles, string legacyProgramFiles)
        {
            if (legacy && !string.IsNullOrEmpty(legacyProgramFiles)) return Path.Combine(legacyProgramFiles, AgentFiles.FolderName);
            return Path.Combine(programFiles, AgentFiles.FolderName);
        }

        public static string NewInstallDir
        {
            get { return Path.Combine(AgentFiles.ProgramFiles, AgentFiles.FolderName); }
        }

        // The folder in Program Files (x86), or null on a Windows without one.
        public static string LegacyInstallDir
        {
            get
            {
                string x86 = AgentFiles.LegacyProgramFiles;
                return x86 == null ? null : Path.Combine(x86, AgentFiles.FolderName);
            }
        }

        // Moves an agent of 2.8 or older from Program Files (x86) and WOW6432Node to the 64-bit place (AgentMove).
        static void MoveLegacy()
        {
            if (!AgentFiles.Legacy) return;
            // Logged once the move is over, so nothing is written to the old folder after it was deleted.
            List<string> lines = new List<string>();
            Action<string> later = delegate (string t) { lines.Add(t); };
            if (AgentMove.Run(new WinMoveOps(later), true, LegacyInstallDir, NewInstallDir, later) == AgentMove.Result.Moved)
            {
                AgentFiles.Legacy = false;
                lines.Add("Agent " + Program.Version + " runs from " + InstallDir + " from now on.");
            }
            foreach (string t in lines) Log(t);
        }

        // The exe of this process, or the installed one when this one was moved away (renamed for deletion at restart).
        static string SelfPath()
        {
            string self = System.Reflection.Assembly.GetExecutingAssembly().Location;
            if (!string.IsNullOrEmpty(self) && File.Exists(self)) return self;
            return Path.Combine(InstallDir, FileSys.ExeName);
        }

        sealed class WinMoveOps : IAgentMoveOps
        {
            readonly Action<string> log;
            bool madeLive;

            public WinMoveOps(Action<string> log)
            {
                this.log = log;
            }

            public bool HelperRuns(string dir)
            {
                string helper = Path.Combine(dir, AgentUpdate.HelperName);
                // The helper ends within a few seconds once it saw this version start.
                for (int i = 0; i < 15; i++)
                {
                    try
                    {
                        if (!File.Exists(helper)) return false;
                        File.Delete(helper);
                        if (!File.Exists(helper)) return false;
                    }
                    catch (Exception) { }
                    Thread.Sleep(1000);
                }
                return true;
            }

            public string CopyKeys()
            {
                try
                {
                    using (RegistryKey from = AgentFiles.Machine32())
                    using (RegistryKey to = AgentFiles.Machine64())
                    {
                        if (from == null) return "WOW6432Node cannot be read";
                        using (RegistryKey src = from.OpenSubKey(Key, false))
                        {
                            if (src == null) return "the key under WOW6432Node is gone";
                            using (RegistryKey dst = to.CreateSubKey(Key))
                            {
                                Restrict(dst);
                                CopyValues(src, dst);
                            }
                        }
                        using (RegistryKey live = from.OpenSubKey(LiveViewWriter.OwnerKey, false))
                        using (RegistryKey there = to.OpenSubKey(LiveViewWriter.OwnerKey, false))
                        {
                            if (live != null && there == null)
                            {
                                using (RegistryKey dst = to.CreateSubKey(LiveViewWriter.OwnerKey)) CopyValues(live, dst);
                                madeLive = true;
                            }
                        }
                    }
                    return null;
                }
                catch (Exception ex) { return ex.Message; }
            }

            static void CopyValues(RegistryKey from, RegistryKey to)
            {
                foreach (string n in from.GetValueNames())
                {
                    object v = from.GetValue(n, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                    if (v != null) to.SetValue(n, v, from.GetValueKind(n));
                }
            }

            public void DeleteNewKeys()
            {
                try
                {
                    using (RegistryKey to = AgentFiles.Machine64())
                    {
                        to.DeleteSubKeyTree(Key, false);
                        if (madeLive) to.DeleteSubKeyTree(LiveViewWriter.OwnerKey, false);
                        DeleteIfEmpty(to, @"SOFTWARE\TrackVice");
                    }
                }
                catch (Exception ex) { log("Could not remove the new registry key: " + ex.Message); }
            }

            public void DeleteOldKeys()
            {
                try
                {
                    using (RegistryKey from = AgentFiles.Machine32())
                    {
                        if (from == null) return;
                        from.DeleteSubKeyTree(Key, false);
                        from.DeleteSubKeyTree(LiveViewWriter.OwnerKey, false);
                        DeleteIfEmpty(from, @"SOFTWARE\TrackVice");
                    }
                }
                catch (Exception ex) { log("Could not remove the registry key under WOW6432Node: " + ex.Message); }
            }

            public string CopyFiles(string fromDir, string toDir)
            {
                try
                {
                    Directory.CreateDirectory(toDir);
                    string locked = AgentFiles.Lock(toDir);
                    if (locked != null) return "its permissions could not be set: " + locked;
                    string exe = Path.Combine(fromDir, FileSys.ExeName);
                    if (!File.Exists(exe)) exe = SelfPath();
                    File.Copy(exe, Path.Combine(toDir, FileSys.ExeName), true);
                    foreach (string n in AgentMove.Carried)
                    {
                        string f = Path.Combine(fromDir, n);
                        if (File.Exists(f) && (File.GetAttributes(f) & FileAttributes.ReparsePoint) == 0) File.Copy(f, Path.Combine(toDir, n), true);
                    }
                    return null;
                }
                catch (Exception ex) { return ex.Message; }
            }

            public string CreateTask(string exe)
            {
                string xml = Path.Combine(Path.GetDirectoryName(exe), "task.xml");
                try
                {
                    int rc = Agent.CreateTask(xml, exe, delegate (string x) { File.WriteAllText(xml, x, Encoding.Unicode); }, Schtasks, log);
                    return rc == 0 ? null : "schtasks returned " + rc;
                }
                catch (Exception ex) { return ex.Message; }
                finally
                {
                    try { File.Delete(xml); } catch (Exception) { }
                }
            }

            public void RemoveDir(string dir)
            {
                AgentFiles.Remove(new WinAgentFileOps(), dir);
            }
        }

        // Only administrators and SYSTEM may read and change the key: it holds the upload link.
        static void Restrict(RegistryKey k)
        {
            System.Security.AccessControl.RegistrySecurity sec = new System.Security.AccessControl.RegistrySecurity();
            sec.SetAccessRuleProtection(true, false);
            foreach (System.Security.Principal.WellKnownSidType w in new System.Security.Principal.WellKnownSidType[] { System.Security.Principal.WellKnownSidType.LocalSystemSid, System.Security.Principal.WellKnownSidType.BuiltinAdministratorsSid })
                sec.AddAccessRule(new System.Security.AccessControl.RegistryAccessRule(new System.Security.Principal.SecurityIdentifier(w, null),
                    System.Security.AccessControl.RegistryRights.FullControl,
                    System.Security.AccessControl.InheritanceFlags.ContainerInherit, System.Security.AccessControl.PropagationFlags.None,
                    System.Security.AccessControl.AccessControlType.Allow));
            k.SetAccessControl(sec);
        }

        static string LogPath
        {
            get { return Path.Combine(InstallDir, "agent.log"); }
        }

        // Set once the agent removed its files: nothing is written to its folder after that.
        static bool removed;

        // A line of agent.log: one line, with secrets hidden as in the uploads (Secrets.Mask).
        public static string LogText(string text)
        {
            string t = (text ?? "").Replace("\r\n", " ").Replace('\r', ' ').Replace('\n', ' ');
            try { return Secrets.Mask(t); }
            catch (Exception) { return Secrets.Unchecked; }
        }

        public static void Log(string text)
        {
            if (removed) return;
            try
            {
                string path = LogPath;
                if (!Directory.Exists(Path.GetDirectoryName(path))) return;
                if (File.Exists(path) && new FileInfo(path).Length > 256 * 1024) File.Delete(path);
                // Standard users can read the agent's folder: a link or a password that came with the text of an error is hidden.
                File.AppendAllText(path, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + " " + LogText(text) + Environment.NewLine);
            }
            catch (Exception) { }
        }

        internal static string RegValue(string name)
        {
            return Reg(name);
        }

        internal static void SetRegValue(string name, string value)
        {
            SetReg(name, value);
        }

        internal static bool RemovalIsAsked()
        {
            return RemovalAsked();
        }

        internal static bool InstalledRuns()
        {
            try
            {
                string exe = Path.Combine(InstallDir, FileSys.ExeName);
                return AgentProcesses.Matching(new WinProcessSource().Find("TrackVice"), exe, Process.GetCurrentProcess().Id).Count > 0;
            }
            catch (Exception) { return false; }
        }

        // Before the loop of an installed agent: the start mark for the update helper, the permissions, the move of an
        // old agent, and the repetition of the task for an agent that updated itself from a version without it.
        internal static void StartInstalled()
        {
            string earlier = AgentEnd.Earlier(AgentEnd.LastLine(LogPath), new AgentRunHost().BootLocal);
            if (earlier != null) Log(earlier);
            // Tells the update helper that this version starts (see AgentUpdate.StartedFile).
            AgentUpdate.MarkStarted(InstallDir, Program.Version);
            LockFolder(InstallDir, false);
            WinTaskAccess task = new WinTaskAccess();
            AgentTaskAccess.Narrow(task, Log);
            // After the mark: an update helper that waits in the old folder sees this version start first.
            MoveLegacy();
            string exe = Path.Combine(InstallDir, FileSys.ExeName);
            AgentTaskRepeat.Ensure(task.ReadXml, exe, delegate { return RegisterTask(InstallDir, exe); }, Log);
        }

        // Writes the task definition to the agent's folder, registers it and deletes the file.
        static int RegisterTask(string dir, string exe)
        {
            string xml = Path.Combine(dir, "task.xml");
            try { return CreateTask(xml, exe, delegate (string x) { File.WriteAllText(xml, x, Encoding.Unicode); }, Schtasks, Log); }
            finally
            {
                try { File.Delete(xml); } catch (Exception) { }
            }
        }

        static string Reg(string name)
        {
            try
            {
                using (RegistryKey m = AgentFiles.Machine())
                using (RegistryKey k = m.OpenSubKey(Key))
                    return k == null ? null : k.GetValue(name) as string;
            }
            catch (Exception) { return null; }
        }

        static void SetReg(string name, string value)
        {
            using (RegistryKey m = AgentFiles.Machine())
            using (RegistryKey k = m.CreateSubKey(Key)) k.SetValue(name, value);
        }

        public static int Run(AgentOptions o)
        {
            return Run(o, new AgentRunHost());
        }

        // Whatever ends the agent is written to agent.log first: nobody sees the console of a task that runs as SYSTEM.
        public static int Run(AgentOptions o, AgentRunHost h)
        {
            try { return RunLoop(o, h); }
            catch (Exception ex)
            {
                h.Log(AgentEnd.Mark + "it failed. " + AgentEnd.Describe(ex) + (o.Upload == null ? " The scheduled task starts it again within 15 minutes." : ""));
                throw;
            }
        }

        // The other agent on a device: the one a task sequence started with /agent-start holds the same mutex.
        public const string OtherRunsText = "Another TrackVice agent runs on this device (the one a task sequence started, or one started by hand), so this one ends. The scheduled task starts it again within 15 minutes, and it goes on once the other has ended.";

        static int RunLoop(AgentOptions o, AgentRunHost h)
        {
            Func<string, string> Reg = h.Reg;
            Action<string, string> SetReg = h.SetReg;
            Action<string> Log = h.Log;
            string InstallDir = o.Upload == null ? h.InstallDir : null;
            string upload = o.Upload ?? Reg("Upload");
            if (string.IsNullOrWhiteSpace(upload))
            {
                Console.Error.WriteLine("TrackVice: no upload location. Use /agent /upload <SAS link or folder>, or install the agent with /agent-install.");
                if (o.Upload == null) Log(AgentEnd.Mark + "there is no upload location in its registry key. Install the agent again.");
                return 1;
            }
            bool created;
            using (Mutex one = h.Single(out created))
            {
                if (!created)
                {
                    Console.WriteLine("The TrackVice agent is already running.");
                    // The task's repetition finds the installed agent running every 15 minutes: that is no news. An
                    // agent of another kind that holds the name is, as nothing follows the device once it has ended.
                    if (o.Upload == null && !h.InstalledAgentRuns()) Log(OtherRunsText);
                    return 0;
                }
                if (one == null)
                {
                    // The name is held by a program that is not the agent, so it cannot say whether an agent runs. The
                    // installed agent that runs already can: the task's repetition must not start a second one beside it.
                    if (o.Upload == null && h.InstalledAgentRuns()) return 0;
                    Log("Another program holds the name of the agent's mutex. It is not the agent's: going on without it.");
                }
                if (o.Upload == null) h.Starting();
                ISessionStore store = h.Open(upload);
                bool installed = o.Upload == null;
                string sid = installed ? Reg("SessionId") : null;
                // A session an older agent started: it had no live view marker. This agent writes both live blobs for it.
                bool oldSession = !string.IsNullOrEmpty(sid) && Reg(LiveViewWriter.RegSession) != sid;
                if (string.IsNullOrEmpty(sid))
                {
                    sid = Guid.NewGuid().ToString("N");
                    if (installed) SetReg("SessionId", sid);
                }
                DateTime started = h.UtcNow;
                DateTime t;
                if (installed && DateTime.TryParse(Reg("StartedUtc"), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out t)) started = t;
                else if (installed) SetReg("StartedUtc", started.ToString("o", CultureInfo.InvariantCulture));
                // The clock was set while the agent did not run (a restart during setup): see AgentLifetime.RestartJump.
                TimeSpan startJump = installed ? AgentLifetime.RestartJump(started, AgentVersions.Time(Reg(AgentLifetime.SeenValue)), AgentVersions.Time(Reg("DoneUtc")), h.UtcNow, Reg("MaxDays")) : TimeSpan.Zero;
                if (startJump != TimeSpan.Zero)
                {
                    started = Shift(started, startJump);
                    SetReg("StartedUtc", started.ToString("o", CultureInfo.InvariantCulture));
                    DateTime? done0 = AgentVersions.Time(Reg("DoneUtc"));
                    if (done0.HasValue) SetReg("DoneUtc", Shift(done0.Value, startJump).ToString("o", CultureInfo.InvariantCulture));
                    SetReg(AgentLifetime.SeenValue, h.UtcNow.ToString("o", CultureInfo.InvariantCulture));
                }
                if (installed && o.Alert == null) o.Alert = Reg("Alert");
                if (installed) o.ReadSaved(Reg);
                if (installed && !string.IsNullOrEmpty(Reg("Version")) && Reg("Version") != Program.Version) SetReg("UpdatedUtc", h.UtcNow.ToString("o", CultureInfo.InvariantCulture));
                if (installed && Reg("Version") != Program.Version) SetReg("Version", Program.Version);
                AgentLifetime life = installed ? AgentLifetime.FromSettings(Reg, started) : new AgentLifetime(started, o.KeepHours, o.MaxDays);
                o.KeepHours = life.KeepHours;
                life.Log = Log;
                if (installed) life.Save = delegate
                {
                    SetReg("DoneUtc", life.DoneUtc.HasValue ? life.DoneUtc.Value.ToString("o", CultureInfo.InvariantCulture) : "");
                    SetReg("DoneItems", life.DoneItems.ToString(CultureInfo.InvariantCulture));
                };
                Log("Agent " + Program.Version + " started, session " + sid + ", uploading to " + store.Title + " until " + life.KeepHours + " hours after the deployment is done, at the latest " + AgentLifetime.U(life.LimitUtc));
                if (startJump != TimeSpan.Zero) Log(ClockJump.Text(startJump) + " That happened while the agent was not running. Its times moved with the clock: it stays until " + AgentLifetime.U(life.LimitUtc) + " at the latest.");

                AgentCadence.LowerPriority(Log);
                Agent a = new Agent(store, sid, h.UtcNow);
                ClockJump clock = new ClockJump();
                CycleGuard guard = new CycleGuard(Log);
                LastUploadWait lastWait = new LastUploadWait();
                long seenMs = long.MinValue;
                AgentAlerts alerts = null;
                if (!string.IsNullOrWhiteSpace(o.Alert))
                {
                    string problem = AlertSender.Problem(o.Alert);
                    if (problem != null) Log("Alerts are off: " + problem);
                    else
                    {
                        string url = o.Alert.Trim();
                        alerts = new AgentAlerts(installed ? AgentAlerts.StatePath(InstallDir) : null, sid, started.AddHours(-2), delegate (Alert x) { AlertSender.Send(url, x); }, Log);
                        alerts.Mask = o.Mask;
                    }
                }
                bool mask = o.Mask, maskLogs = o.Mask && !o.RawLogs;
                LogUploads logs = new LogUploads(store, AgentData.BlobName(sid), delegate (Session x) { return LogBundle.Make(mask ? Secrets.MaskedCopy(x) : x, maskLogs); }, Log);
                string shownError = null;
                string ending = null;
                bool updating = false;
                DateTime? offTold = null;
                AgentSelfUpdate self = installed && !o.Once ? AgentSelfUpdate.For(Reg("UpdateKey"), Reg("UpdateLink"), Program.Version, InstallDir, new WinUpdateLauncher(SelfPath()), Log) : null;
                DateTime? updatedAt = installed ? AgentVersions.Time(Reg("UpdatedUtc")) : null;
                string offState = installed && self == null && !o.Once ? AgentVersions.OffState(Reg("UpdateKey"), Reg("UpdateLink")) : null;
                // Collect diagnostics: requests the viewer signed with the update key are read from the place updates come from.
                AgentDiagnostics diag = installed && !o.Once ? AgentDiagnostics.For(Reg("UpdateKey"), Reg("UpdateLink"), store, sid, delegate (Session x) { return LogBundle.Make(mask ? Secrets.MaskedCopy(x) : x, maskLogs); }, mask, InstallDir, Log) : null;
                // The MDM pack: the MDM event logs and a PolicyVice snapshot, sent by itself when MDM errors appear.
                // It also follows agent/settings.json, signed with the update key, where the administrator can turn it off for every device.
                AgentMdmPack pack = installed && !o.Once ? AgentMdmPack.For(o.MdmPack, o.PolicyViceDownload, store, sid, InstallDir, Reg("UpdateKey"), Reg("UpdateLink"), Log) : null;
                if (pack != null && pack.Maker == null) Log("The MDM pack is turned off on this device.");
                if (diag != null && pack != null && pack.Maker != null)
                {
                    diag.Pack = pack.Maker;
                    diag.PackAllowed = delegate { return !pack.IsOff; };
                    diag.PackSent = pack.Record;
                    pack.Hold = delegate { return diag.Busy; };
                }
                PrepareNet(a, logs, upload, Log);
                // 2.9.2: one small record of the finished deployment in history/, kept 13 months, with the same upload link.
                // Only once agent/history.json, signed with the update key, says the storage has a rule that deletes them.
                HistoryWriter history = installed && !o.Once ? new HistoryWriter(store, sid, Log) : null;
                if (history != null) history.Allowed = HistoryGate.For(Reg("UpdateKey"), Reg("UpdateLink"), upload, Log).Allowed;
                AgentCostLog cost = new AgentCostLog(Log);
                // The live view: agent/live.json, signed with the update key, in the place updates come from.
                LiveViewWriter live = installed && !o.Once ? LiveFor(new RegistryLiveViewStore(), new RegistryLiveViewStore(LiveViewWriter.OwnerKey), started, sid, oldSession, Reg("UpdateKey"), Reg("UpdateLink"), upload, Log) : null;
                // Everything since Windows was installed: after a restart the session is read again in full.
                using (Engine e = h.NewEngine(true, true))
                {
                    while (true)
                    {
                        // One cycle. What it throws is logged and the next cycle goes on (CycleGuard): the agent ends
                        // only when its time is up, when it is asked to, or to hand over to an update.
                        bool idleNow = false;
                        try
                        {
                        DateTime now = h.UtcNow;
                        long tick = h.TickMs;
                        TimeSpan jump = clock.Note(now, tick);
                        if (jump != TimeSpan.Zero)
                        {
                            // The clock was set, as on a device from the shelf during setup. No time passed: what the
                            // agent counts from moves with the clock, so it is not removed in the middle of the deployment.
                            started = Shift(started, jump);
                            life.Moved(jump);
                            a.ClockMoved(jump);
                            if (installed)
                            {
                                SetReg("StartedUtc", started.ToString("o", CultureInfo.InvariantCulture));
                                if (life.Save != null) life.Save();
                            }
                            Log(ClockJump.Text(jump) + " The agent's times moved with it: it stays until " + AgentLifetime.U(life.LimitUtc) + " at the latest.");
                        }
                        if (installed && (seenMs == long.MinValue || tick < seenMs || tick - seenMs >= AgentLifetime.SeenEveryMs))
                        {
                            seenMs = tick;
                            SetReg(AgentLifetime.SeenValue, now.ToString("o", CultureInfo.InvariantCulture));
                        }
                        try { h.Read(e); }
                        catch (Exception ex) { Log("Reading failed: " + ex.Message); }
                        cost.Cycle(e, a, now, false);
                        if (installed) AgentVersions.Stamp(e.S, started, updatedAt, self != null ? self.State : offState, self != null ? self.CheckedUtc : null);
                        if (diag != null) diag.Stamp(e.S);
                        if (pack != null) pack.Stamp(e.S);
                        LifetimeDecision decision = life.Check(e.S, a.Idle(e.S, now, o.IdleMinutes), now);
                        a.Paused = life.Waiting;
                        // /agent-remove asked for the end: the last upload says the agent is removed.
                        bool asked = installed && !o.Once && h.RemovalAsked();
                        if (asked) AgentRemoval.Mark(e.S, now);
                        // Time is up, but the upload that says so does not get through: the removal waits for the
                        // network, at most 30 minutes (LastUploadWait).
                        bool hold = false;
                        if (decision.Remove && !asked && !o.Once)
                        {
                            hold = lastWait.Hold(tick, delegate { a.Cycle(e.S, now, o, true); return a.LastError == null; });
                            if (hold && !lastWait.Told)
                            {
                                lastWait.Told = true;
                                Log(LastUploadWait.Text);
                            }
                        }
                        else lastWait.Reset();
                        bool last = o.Once || (decision.Remove && !hold) || asked;
                        if (decision.Remove) ending = decision.Reason;
                        if (asked) ending = AgentRemoval.Reason;
                        DeviceClock.FromStore(store, e.S);
                        NoteClock(store, e.S);
                        if (live != null) LiveStamp(live, e.S);
                        bool shutting = OffTime.ShuttingDown(e.S, ref offTold);
                        if (shutting) a.Cycle(e.S, now, o, true);
                        if (a.Cycle(e.S, now, o, last) && a.Uploads == 1) Log("First upload done, " + e.S.Items.Count + " items.");
                        if (a.LastError != shownError)
                        {
                            shownError = a.LastError;
                            Log(shownError != null ? "Upload failed: " + shownError : "Upload works again.");
                        }
                        bool idle = a.Idle(e.S, now, o.IdleMinutes);
                        if (live != null)
                        {
                            // After the session upload, never before it. The last one says how it ended.
                            try
                            {
                                if (last) live.Final(e.S, now, idle, a.UploadTimes, delegate { return h.UtcNow; });
                                else live.Tick(e.S, now, idle, a.LastError != null, a.UploadTimes);
                            }
                            catch (Exception ex) { Log("Live view: " + ex.Message); }
                        }
                        if (self != null && self.Warning != null)
                        {
                            Alert w = self.Warning;
                            self.Warning = null;
                            w.Facts.Insert(0, new Pair("Device", e.S.Computer ?? Environment.MachineName));
                            if (alerts != null) alerts.Raise(w, now);
                        }
                        if (alerts != null) alerts.Cycle(e.S, idle, now);
                        logs.Cycle(e.S, idle, last, now);
                        if (history != null) history.Cycle(e.S, life.DoneUtc.HasValue, last, now);
                        if (diag != null && !last && diag.Cycle(e.S, !life.DoneUtc.HasValue, now))
                        {
                            diag.Stamp(e.S);
                            if (pack != null) pack.Stamp(e.S);
                            a.Cycle(e.S, now, o, true);
                        }
                        if (pack != null && !last && pack.Cycle(e.S, now))
                        {
                            pack.Stamp(e.S);
                            a.Cycle(e.S, now, o, true);
                        }
                        if (last)
                        {
                            cost.Cycle(e, a, now, true);
                            break;
                        }
                        if (self != null && (diag == null || !diag.Busy) && (pack == null || !pack.Busy) && self.Cycle(now, !life.DoneUtc.HasValue))
                        {
                            a.Cycle(e.S, now, o, true);
                            updating = true;
                            Log(AgentEnd.Mark + "the update takes over and starts the new version.");
                            break;
                        }
                        idleNow = a.Idle(e.S, now, o.IdleMinutes);
                        guard.Worked();
                        }
                        catch (Exception ex)
                        {
                            guard.Fail(ex);
                            // /agent /once has one cycle, and it failed.
                            if (o.Once) throw;
                            // Cycles that fail for good do not keep the agent on the device past its longest stay.
                            if (installed && h.UtcNow >= life.LimitUtc)
                            {
                                ending = "Installed " + life.MaxDays + " days ago, the longest the agent stays, and its cycles fail. Removing the agent.";
                                break;
                            }
                            idleNow = true;
                        }
                        h.Sleep(idleNow ? 15000 : 2000);
                    }
                }
                if (installed && !o.Once && !updating)
                {
                    Log(ending ?? "Removing the agent.");
                    h.Remove();
                }
                else if (!installed && !o.Once) Log(AgentEnd.Mark + (ending ?? "its time is up."));
                return a.LastError == null ? 0 : 1;
            }
        }

        // The live view writer of an agent with an update key and link, or null: without them there is no signed
        // agent/live.json to follow, and the agent behaves as before 2.8.
        public static LiveViewWriter LiveFor(ILiveViewStore state, string sid, bool oldSession, string updateKey, string updateLink, string upload, Action<string> log)
        {
            return LiveFor(state, null, DateTime.UtcNow, sid, oldSession, updateKey, updateLink, upload, log);
        }

        public static LiveViewWriter LiveFor(ILiveViewStore state, ILiveViewStore owner, DateTime startedUtc, string sid, bool oldSession, string updateKey, string updateLink, string upload, Action<string> log)
        {
            if (string.IsNullOrWhiteSpace(updateKey) || UpdateKeys.Problem(updateKey) != null || string.IsNullOrWhiteSpace(updateLink) || !Stores.IsUrl(updateLink)) return null;
            try
            {
                ISessionStore place = Stores.Open(updateLink);
                HttpWeb web = new HttpWeb();
                web.TimeoutMs = LiveViewContract.TimeoutSeconds * 1000;
                LiveViewWriter w = new LiveViewWriter(web, state, owner, sid, startedUtc, new WmiDeviceId(), oldSession, log);
                w.UpdateKey = updateKey;
                w.AgentRead = updateLink;
                w.SessionUpload = upload;
                w.AgentVersion = Program.Version;
                w.ReadSettings = delegate
                {
                    try { return UpdateSource.Read(place, LiveViewSettings.Name, LiveViewContract.MaxSettings); }
                    catch (StoreMissingException) { return null; }
                };
                w.LoadKept(DateTime.UtcNow);
                return w;
            }
            catch (Exception ex)
            {
                if (log != null) log("Live view is off: " + ex.Message);
                return null;
            }
        }

        // The session says which live blob is this device's, so TrackVice can make a link to it.
        public static void LiveStamp(LiveViewWriter live, Session s)
        {
            if (live.On && live.Did != null && s.GetInfo(LiveIdInfo) != live.Did) s.SetInfo(LiveIdInfo, live.Did);
        }

        public const string LiveIdInfo = "Live ID";

        // ---- installing ----

        // The values of the agent's registry key that hold a link, a key or the customer's name.
        public static readonly string[] SecretValues = { "Upload", "Alert", "UpdateKey", "UpdateLink", "CustomerName" };

        // Copies TrackVice to Program Files, saves where to upload, and registers a task that runs the agent
        // as SYSTEM at every start. Returns at once, so it does not hold up the Enrollment Status Page.
        public static int Install(AgentOptions o, string exePath)
        {
            if (string.IsNullOrWhiteSpace(o.Upload)) throw new ArgumentException("Give the upload location: /agent-install /upload <SAS link or folder>");
            if (o.Alert != null && AlertSender.Problem(o.Alert) != null) throw new ArgumentException(AlertSender.Problem(o.Alert));
            if (!string.IsNullOrWhiteSpace(o.UpdateKey) && UpdateKeys.Problem(o.UpdateKey) != null) throw new ArgumentException(UpdateKeys.Problem(o.UpdateKey));
            if (!string.IsNullOrWhiteSpace(o.UpdateLink)) Stores.Open(o.UpdateLink);
            if (!Program.IsAdmin) throw new UnauthorizedAccessException("Installing the agent needs administrator rights.");
            if (TsAgent.InWinPE) throw new InvalidOperationException(WinPeText);
            Stores.Open(o.Upload);
            if (AgentFiles.Legacy)
            {
                // An agent of 2.8 or older in Program Files (x86): stopped, so it writes nothing while it is moved.
                Schtasks("/End /TN \"" + TaskName + "\"");
                StopRunning(Path.Combine(LegacyInstallDir ?? InstallDir, FileSys.ExeName));
                MoveLegacy();
            }
            string dir = InstallDir;
            Directory.CreateDirectory(dir);
            LockFolder(dir, true);
            string target = Path.Combine(dir, "TrackVice.exe");
            bool newer = File.Exists(target) && SemVer.Compare(SemVer.OfFile(target), SemVer.OfFile(exePath)) > 0;
            if (newer) Log("The installed agent " + SemVer.OfFile(target) + " is newer than " + SemVer.OfFile(exePath) + " and is kept.");
            if (!newer && !string.Equals(Path.GetFullPath(exePath), target, StringComparison.OrdinalIgnoreCase) && !SameFile(exePath, target))
                Replace(exePath, target);
            bool keyWasThere;
            using (RegistryKey hklm = AgentFiles.Machine())
            {
            using (RegistryKey before = hklm.OpenSubKey(Key)) keyWasThere = before != null;
            using (RegistryKey k = hklm.CreateSubKey(Key))
            {
                // The upload link is only for administrators and SYSTEM to read. When the key cannot be made so, no link
                // or key is left in it for users to read, and the install stops.
                try { Restrict(k); }
                catch (Exception ex)
                {
                    Log("Could not restrict the registry key: " + ex.Message);
                    foreach (string secret in SecretValues)
                    {
                        try { k.DeleteValue(secret, false); }
                        catch (Exception) { }
                    }
                    k.Close();
                    if (!keyWasThere)
                    {
                        try { hklm.DeleteSubKeyTree(Key, false); }
                        catch (Exception) { }
                    }
                    throw new InvalidOperationException("The agent was not installed: its registry key HKLM\\" + Key + " could not be made readable for administrators and SYSTEM only ("
                        + ex.Message + "), and it would hold the upload link. Nothing secret was left in it. Check the permissions of the key and install again.");
                }
                k.SetValue("Upload", o.Upload.Trim());
                k.SetValue("KeepHours", o.KeepHours.ToString(CultureInfo.InvariantCulture));
                k.SetValue("MaxDays", o.MaxDays.ToString(CultureInfo.InvariantCulture));
                k.SetValue("Version", Program.Version);
                // Installed again while it runs, as when the platform script is changed in Intune: the same session goes on.
                if (!string.IsNullOrWhiteSpace(o.Alert)) k.SetValue("Alert", o.Alert.Trim());
                else k.DeleteValue("Alert", false);
                foreach (KeyValuePair<string, string> v in o.Saved())
                {
                    if (v.Value != null) k.SetValue(v.Key, v.Value);
                    else k.DeleteValue(v.Key, false);
                }
                if (!string.IsNullOrWhiteSpace(o.UpdateKey)) k.SetValue("UpdateKey", o.UpdateKey.Trim());
                else k.DeleteValue("UpdateKey", false);
                if (!string.IsNullOrWhiteSpace(o.UpdateLink)) k.SetValue("UpdateLink", o.UpdateLink.Trim());
                else k.DeleteValue("UpdateLink", false);
                if (!string.IsNullOrWhiteSpace(o.CustomerName)) k.SetValue("CustomerName", o.CustomerName.Trim());
                else k.DeleteValue("CustomerName", false);
            }
            }
            if (o.AutoTimeZone) AutoTimeZone.Apply(new WinTimeHost(), Log);
            int rc = RegisterTask(dir, target);
            if (rc != 0) throw new InvalidOperationException("The scheduled task could not be created (schtasks returned " + rc + ").");
            Schtasks("/Run /TN \"" + TaskName + "\"");
            Log("Agent " + Program.Version + " installed.");
            Console.WriteLine("The TrackVice agent is installed and running. It removes itself " + o.KeepHours + " hours after the deployment is done, and at most " + o.MaxDays + " days after it was installed.");
            return 0;
        }

        // True when both files have the same content, so a running agent need not be stopped to install it again.
        public static bool SameFile(string a, string b)
        {
            try
            {
                if (!File.Exists(a) || !File.Exists(b) || new FileInfo(a).Length != new FileInfo(b).Length) return false;
                using (System.Security.Cryptography.SHA256 h = System.Security.Cryptography.SHA256.Create())
                using (FileStream fa = File.OpenRead(a))
                using (FileStream fb = new FileStream(b, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    return Convert.ToBase64String(h.ComputeHash(fa)) == Convert.ToBase64String(h.ComputeHash(fb));
            }
            catch (Exception) { return false; }
        }

        // Stops the running agent and puts the new exe in its place. A running exe cannot be overwritten on Windows.
        static void Replace(string source, string target)
        {
            Schtasks("/End /TN \"" + TaskName + "\"");
            Exception last = null;
            for (int i = 0; i < 20; i++)
            {
                if (i == 4) StopRunning(target);
                try
                {
                    File.Copy(source, target, true);
                    return;
                }
                catch (IOException ex) { last = ex; }
                catch (UnauthorizedAccessException ex) { last = ex; }
                Thread.Sleep(500);
            }
            throw new IOException(AgentProcesses.ReplaceFailed(target, last != null ? last.Message : "the file is in use.", AgentProcesses.Describe(AgentProcesses.Matching(new WinProcessSource().Find("TrackVice"), target, Process.GetCurrentProcess().Id))));
        }

        static void StopRunning(string target)
        {
            try { AgentProcesses.Stop(new WinProcessSource(), target, Process.GetCurrentProcess().Id); }
            catch (Exception ex) { Log("Could not stop the running agent: " + ex.Message); }
        }

        // /agent-update-apply: run by the copy the agent made of itself, after it downloaded and checked a new version.
        public static int ApplyUpdate(string newExe, string sha256)
        {
            if (!Program.IsAdmin) throw new UnauthorizedAccessException("Updating the agent needs administrator rights.");
            return UpdateApply.Run(new WinUpdateOps(Schtasks, InstallDir, delegate { return !AgentFiles.KeyThere(); }), newExe, Path.Combine(InstallDir, "TrackVice.exe"), sha256, Log);
        }

        public const string WinPeText = "The agent is not installed in Windows PE: what is installed there is gone after the restart. In a task sequence, run TrackVice.exe /agent /ts instead (see docs/AGENT.md), or install the agent after Windows is set up.";

        // Registers the task with permissions of its own (AgentFiles.TaskSddl). When Windows refuses that definition, it
        // is registered as before 2.9, without them: the task then has the permissions of its folder, and the agent works.
        // Both are tried with the repetition first (AgentTaskRepeat), and without it when Windows refuses that: the task
        // then starts the agent with Windows only, as before 3.1.6.
        public static int CreateTask(string xml, string exe, Action<string> write, Func<string, int> schtasks, Action<string> log)
        {
            string args = "/Create /TN \"" + TaskName + "\" /XML \"" + xml + "\" /F";
            write(TaskXml(exe, true, true));
            int rc = schtasks(args);
            if (rc == 0) return 0;
            if (log != null) log("The scheduled task with its own permissions could not be created (schtasks returned " + rc + "). It is created with the permissions of its folder.");
            write(TaskXml(exe, false, true));
            rc = schtasks(args);
            if (rc == 0) return 0;
            if (log != null) log("The scheduled task that starts the agent again every 15 minutes could not be created (schtasks returned " + rc + "). It is created to start with Windows only.");
            write(TaskXml(exe, true, false));
            rc = schtasks(args);
            if (rc == 0) return 0;
            write(TaskXml(exe, false, false));
            return schtasks(args);
        }

        // Makes the agent's folder SYSTEM's and the administrators' to change (AgentFiles.FolderSddl). always: at
        // install; otherwise only when someone else may change it now, as on agents installed before 2.9.
        static void LockFolder(string dir, bool always)
        {
            try
            {
                if (!always)
                {
                    List<AceFact> aces = AclFacts.OfPath(dir, true);
                    if (aces != null && AclFacts.OthersWhoWrite(aces, null).Count == 0) return;
                }
                string problem = AgentFiles.Lock(dir);
                if (problem != null) Log("Could not set the permissions of " + dir + ": " + problem);
                else if (!always) Log("Others could change " + dir + ". Its permissions are set again: SYSTEM and administrators only.");
            }
            catch (Exception ex) { Log("Could not check the permissions of " + dir + ": " + ex.Message); }
        }

        public static string TaskXml(string exe)
        {
            return TaskXml(exe, true);
        }

        // secured: with AgentFiles.TaskSddl, so only SYSTEM and administrators can change or delete the task.
        public static string TaskXml(string exe, bool secured)
        {
            return TaskXml(exe, secured, true);
        }

        // repeat: the task also starts the agent every 15 minutes for as long as the task exists. While the agent runs
        // that does nothing (IgnoreNew, and the agent's mutex); after it ended unexpectedly it is back within 15 minutes
        // instead of at the next restart. The agent deletes the task when it removes itself.
        public static string TaskXml(string exe, bool secured, bool repeat)
        {
            return "<?xml version=\"1.0\" encoding=\"UTF-16\"?>\r\n"
                + "<Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\">\r\n"
                + "  <RegistrationInfo><Description>Uploads the deployment progress of this device for TrackVice. Removes itself when its time is up.</Description>"
                + (secured ? "<SecurityDescriptor>" + AgentFiles.TaskSddl + "</SecurityDescriptor>" : "") + "</RegistrationInfo>\r\n"
                + "  <Triggers><BootTrigger>" + (repeat ? "<Repetition><Interval>" + AgentTaskRepeat.Interval + "</Interval><StopAtDurationEnd>false</StopAtDurationEnd></Repetition>" : "") + "<Enabled>true</Enabled></BootTrigger></Triggers>\r\n"
                + "  <Principals><Principal id=\"Author\"><UserId>S-1-5-18</UserId><RunLevel>HighestAvailable</RunLevel></Principal></Principals>\r\n"
                + "  <Settings>\r\n"
                + "    <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>\r\n"
                + "    <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>\r\n"
                + "    <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>\r\n"
                + "    <StartWhenAvailable>true</StartWhenAvailable>\r\n"
                + "    <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>\r\n"
                + "    <Enabled>true</Enabled>\r\n"
                + "  </Settings>\r\n"
                + "  <Actions Context=\"Author\"><Exec><Command>" + System.Security.SecurityElement.Escape(exe) + "</Command><Arguments>/agent</Arguments></Exec></Actions>\r\n"
                + "</Task>\r\n";
        }

        // Removes the task, the agent's registry key and its files. What is in use (TrackVice.exe that runs this) is
        // deleted at the next restart.
        public static int Remove()
        {
            return Remove(false);
        }

        // stopOthers: /agent-remove, run while the agent may run in another process. That process is stopped first,
        // or it would go on uploading until the next restart.
        public static int Remove(bool stopOthers)
        {
            string sid = Reg("SessionId");
            if (stopOthers) AskToRemove(Reg("Version"));
            // Both places: an agent of 2.8 or older that ran as a 32-bit process is in Program Files (x86) and WOW6432Node.
            List<string> dirs = AgentFiles.InstallDirs(AgentFiles.ProgramFiles, AgentFiles.LegacyProgramFiles);
            if (stopOthers)
            {
                Schtasks("/End /TN \"" + TaskName + "\"");
                foreach (string d in dirs) StopRunning(Path.Combine(d, FileSys.ExeName));
            }
            Schtasks("/Delete /TN \"" + TaskName + "\" /F");
            foreach (RegistryKey view in AgentFiles.Views())
                using (RegistryKey hklm = view)
                {
                    try { hklm.DeleteSubKeyTree(Key, false); }
                    catch (Exception ex) { Log("Could not remove the registry key: " + ex.Message); }
                    RegistryKey m = hklm;
                    RemoveOwner(new RegistryLiveViewStore(LiveViewWriter.OwnerKey, delegate { return m; }), sid);
                    DeleteIfEmpty(hklm, LiveViewWriter.OwnerKey);
                    DeleteIfEmpty(hklm, @"SOFTWARE\TrackVice");
                }
            Log("Agent removed.");
            removed = true;
            foreach (string d in dirs) AgentFiles.Remove(new WinAgentFileOps(), d);
            return 0;
        }

        static bool RemovalAsked()
        {
            try { return File.Exists(Path.Combine(InstallDir, AgentRemoval.AskFile)); }
            catch (Exception) { return false; }
        }

        // Asks the running agent to make its last upload and remove itself (AgentRemoval), and waits for it to end.
        static void AskToRemove(string runningVersion)
        {
            try
            {
                WinAgentHost host = new WinAgentHost(Path.Combine(InstallDir, FileSys.ExeName));
                if (!AgentRemoval.ShouldAsk(host.Running(), runningVersion)) return;
                string dir = InstallDir;
                if (!Directory.Exists(dir)) return;
                File.WriteAllText(Path.Combine(dir, AgentRemoval.AskFile), "remove");
                DateTime end = DateTime.UtcNow.AddMilliseconds(AgentRemoval.WaitMs);
                while (host.Running() && DateTime.UtcNow < end) Thread.Sleep(1000);
            }
            catch (Exception ex) { Log("Could not ask the running agent to remove itself: " + ex.Message); }
        }

        // The device's live summary is owned by this session: that is forgotten with it. Another session's is kept.
        public static void RemoveOwner(ILiveViewStore owner, string sid)
        {
            if (owner == null || string.IsNullOrEmpty(sid)) return;
            string v = owner.Get(LiveViewWriter.RegOwner);
            if (v != null && (v == sid || v.StartsWith(sid + " ", StringComparison.Ordinal))) owner.Set(LiveViewWriter.RegOwner, null);
        }

        static void DeleteIfEmpty(RegistryKey hklm, string sub)
        {
            try
            {
                bool empty;
                using (RegistryKey k = hklm.OpenSubKey(sub))
                {
                    if (k == null) return;
                    empty = k.ValueCount == 0 && k.SubKeyCount == 0;
                }
                if (empty) hklm.DeleteSubKey(sub, false);
            }
            catch (Exception) { }
        }

        static int Schtasks(string args)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "schtasks.exe"), args);
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                using (Process p = Process.Start(psi))
                {
                    if (!p.WaitForExit(30000)) return -1;
                    return p.ExitCode;
                }
            }
            catch (Exception ex)
            {
                Log("schtasks failed: " + ex.Message);
                return -1;
            }
        }
    }

    // ---------- demo ----------

    // Made-up devices whose sessions move on while you watch, played through the real parsers.
    // The live view values under the agent's registry key. Removed with the agent.
    public sealed class RegistryLiveViewStore : ILiveViewStore
    {
        readonly string key;
        // The HKLM view to use, kept open by the caller. Null: AgentFiles.Machine(), opened and closed each time.
        readonly Func<RegistryKey> view;

        public RegistryLiveViewStore() : this(Agent.Key) { }

        public RegistryLiveViewStore(string key) : this(key, null) { }

        public RegistryLiveViewStore(string key, Func<RegistryKey> view)
        {
            this.key = key;
            this.view = view;
        }

        public string Get(string name)
        {
            try
            {
                RegistryKey m = view != null ? view() : AgentFiles.Machine();
                try
                {
                    using (RegistryKey k = m.OpenSubKey(key))
                        return k == null ? null : k.GetValue(name) as string;
                }
                finally { if (view == null) m.Dispose(); }
            }
            catch (Exception) { return null; }
        }

        public void Set(string name, string value)
        {
            try
            {
                RegistryKey m = view != null ? view() : AgentFiles.Machine();
                try
                {
                    using (RegistryKey k = m.CreateSubKey(key))
                    {
                        if (value == null) k.DeleteValue(name, false);
                        else k.SetValue(name, value);
                    }
                }
                finally { if (view == null) m.Dispose(); }
            }
            catch (Exception) { }
        }
    }

    public sealed class DemoAgentStore : ISessionStore
    {
        sealed class Device
        {
            public string Id;
            public Engine Engine;
            public string Scenario;
            public DateTime StartUtc;
        }

        readonly List<Device> devices = new List<Device>();
        readonly object gate = new object();

        public DemoAgentStore()
        {
            Add("autopilot", "CONTOSO-LT0417", 14 * 60);
            Add("osd", "CONTOSO-PC117", 22 * 60);
            Add("autopilot", "CONTOSO-LT0433", 30 * 60);
            Add("osd", "CONTOSO-PC204", 6 * 60);
            Add("autopilot", "CONTOSO-LT0398", 4 * 60);
        }

        void Add(string scenario, string computer, double seconds)
        {
            Device d = new Device();
            d.Id = computer.ToLowerInvariant();
            d.Scenario = scenario;
            d.StartUtc = DateTime.UtcNow;
            d.Engine = Engine.ForDemo(scenario);
            d.Engine.DemoSpeed = 6;
            d.Engine.Apply(d.Engine.DemoTo(seconds));
            d.Engine.S.Computer = computer;
            DemoFacts.Vary(d.Engine.S, computer);
            AgentVersions.Demo(d.Engine.S, computer, DateTime.UtcNow);
            NetworkOutages.Demo(d.Engine.S, computer, DateTime.UtcNow);
            MdmPackDemo.Apply(d.Engine.S, computer, DateTime.UtcNow);
            devices.Add(d);
        }

        public string Title
        {
            get { return "Demo data"; }
        }

        public void Put(string name, byte[] data, Dictionary<string, string> meta)
        {
        }

        void Advance(Device d)
        {
            string computer = d.Engine.S.Computer;
            d.Engine.Apply(d.Engine.Poll());
            d.Engine.S.Computer = computer;
            d.Engine.S.SavedUtc = DateTime.UtcNow;
        }

        public List<StoreEntry> List(string prefix)
        {
            if (prefix != null && prefix.StartsWith(LogBundle.Prefix, StringComparison.OrdinalIgnoreCase)) return LogEntries();
            List<StoreEntry> l = new List<StoreEntry>();
            lock (gate)
                foreach (Device d in devices)
                {
                    Advance(d);
                    StoreEntry e = new StoreEntry();
                    e.Name = AgentData.BlobName(d.Id);
                    e.ModifiedUtc = DateTime.UtcNow;
                    foreach (KeyValuePair<string, string> kv in AgentData.Summary(d.Engine.S, DateTime.UtcNow, false)) if (kv.Value != null) e.Meta[kv.Key] = kv.Value;
                    l.Add(e);
                }
            return l;
        }

        // Every demo device has uploaded its logs, except the one that started a few minutes ago.
        static bool HasLogs(Device d)
        {
            return d.Id != "contoso-lt0398";
        }

        List<StoreEntry> LogEntries()
        {
            List<StoreEntry> l = new List<StoreEntry>();
            lock (gate)
                foreach (Device d in devices)
                {
                    if (!HasLogs(d)) continue;
                    StoreEntry e = new StoreEntry();
                    e.Name = LogBundle.NameFor(AgentData.BlobName(d.Id));
                    e.ModifiedUtc = DateTime.UtcNow;
                    l.Add(e);
                }
            return l;
        }

        public byte[] Get(string name)
        {
            if (name != null && name.StartsWith(LogBundle.Prefix, StringComparison.OrdinalIgnoreCase))
                lock (gate)
                    foreach (Device d in devices)
                        if (HasLogs(d) && LogBundle.NameFor(AgentData.BlobName(d.Id)) == name)
                            return DeviceLogs.DemoBundle(d.Scenario, d.Engine.S, d.StartUtc);
            lock (gate)
                foreach (Device d in devices)
                    if (AgentData.BlobName(d.Id) == name)
                    {
                        Advance(d);
                        return AgentData.Pack(d.Engine.S);
                    }
            throw new StoreMissingException("That session is no longer there.");
        }
    }
}
