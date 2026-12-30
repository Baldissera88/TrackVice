namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.IO;

    // What a clean-up of a file share did.
    public sealed class ShareCleanResult
    {
        // Uploads deleted (a session or a zip of logs, each with its .meta file), and their size.
        public int Deleted;
        public long Bytes;
        // Files that are old enough but could not be deleted, and why the first of them could not.
        public int Failed;
        public string Problem;
        public int Days;

        // "Deleted 12 uploads older than 30 days (4 MB) from the share."
        public string Text()
        {
            if (Deleted == 0 && Failed == 0) return "";
            string t = Deleted > 0 ? "Deleted " + Deleted + (Deleted == 1 ? " upload" : " uploads") + " older than " + Days + " days (" + Size(Bytes) + ") from the share." : "";
            if (Failed > 0) t += (t.Length > 0 ? " " : "") + Failed + (Failed == 1 ? " old upload" : " old uploads") + " could not be deleted: " + (Problem ?? "access denied") + ".";
            return t;
        }

        static string Size(long bytes)
        {
            if (bytes >= 1024 * 1024) return (bytes / (1024 * 1024)).ToString(CultureInfo.InvariantCulture) + " MB";
            return Math.Max(1, bytes / 1024).ToString(CultureInfo.InvariantCulture) + " KB";
        }
    }

    // Azure deletes old uploads with a lifecycle rule. A file share has no such rule, so its uploads only grew, and each
    // list of them took longer. TrackVice deletes them from the administrator's PC, with the administrator's rights,
    // when Check my setup runs for the customer: uploads that were last written more than the customer's days kept
    // ago. Never from a device: the agent's account can add and change files there, and is given no more.
    public static class ShareCleanUp
    {
        // The folders with uploads of devices. history (one small record per deployment, kept 13 months) and agent
        // (the exe and the signed settings) are never touched.
        public static readonly string[] Folders = { "sessions", "logs" };
        // What TrackVice writes there, and nothing else is deleted: an upload with its .meta file, and their .tmp files.
        static readonly string[] Ends = { ".json.gz", ".zip", ".meta", ".tmp" };
        public const int MinDays = 1;

        public static bool Ours(string fileName)
        {
            if (string.IsNullOrEmpty(fileName)) return false;
            foreach (string e in Ends)
                if (fileName.EndsWith(e, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        // An upload and the files that belong to it have one name: sessions/<id>.json.gz with .meta, .tmp, .meta.tmp.
        static string UploadOf(string fileName)
        {
            string n = fileName;
            foreach (string tail in new string[] { ".tmp", ".meta" })
                if (n.EndsWith(tail, StringComparison.OrdinalIgnoreCase)) n = n.Substring(0, n.Length - tail.Length);
            return n;
        }

        // The name of an upload itself: a session or a zip of logs.
        static bool IsUpload(string name)
        {
            return name.EndsWith(".json.gz", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase);
        }

        public static ShareCleanResult Run(string share, int days, DateTime nowUtc)
        {
            ShareCleanResult r = new ShareCleanResult();
            r.Days = days;
            if (string.IsNullOrWhiteSpace(share) || days < MinDays) return r;
            DateTime before = nowUtc.AddDays(-days);
            foreach (string sub in Folders)
            {
                DirectoryInfo dir;
                FileInfo[] files;
                try
                {
                    dir = new DirectoryInfo(Path.Combine(share, sub));
                    if (!dir.Exists || (dir.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                    files = dir.GetFiles();
                }
                catch (Exception ex)
                {
                    if (r.Problem == null) r.Problem = ex.Message;
                    continue;
                }
                // The newest write of each upload: one whose .meta was written lately (a heartbeat) is not old.
                Dictionary<string, DateTime> newest = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
                foreach (FileInfo f in files)
                {
                    if (!Ours(f.Name)) continue;
                    string u = UploadOf(f.Name);
                    DateTime t;
                    DateTime w = f.LastWriteTimeUtc;
                    if (!newest.TryGetValue(u, out t) || w > t) newest[u] = w;
                }
                HashSet<string> counted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                // Every upload TrackVice writes to a share has its .meta file beside it (FolderStore.Put). A .zip or a
                // .tmp without one is somebody else's file, such as an archive in a "logs" folder that was there
                // before, when the customer's location is the root of a share that is used for more.
                HashSet<string> withMeta = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (FileInfo f in files)
                    if (f.Name.EndsWith(".meta", StringComparison.OrdinalIgnoreCase)) withMeta.Add(f.Name.Substring(0, f.Name.Length - ".meta".Length));
                foreach (FileInfo f in files)
                {
                    if (!Ours(f.Name)) continue;
                    string u = UploadOf(f.Name);
                    if (!IsUpload(u) || !withMeta.Contains(u)) continue;
                    // A time in the future is a clock that was wrong: not old.
                    if (newest[u] >= before || newest[u] > nowUtc) continue;
                    try
                    {
                        if ((f.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                        long size = f.Length;
                        f.Delete();
                        r.Bytes += size;
                        if (counted.Add(u)) r.Deleted++;
                    }
                    catch (Exception ex)
                    {
                        if (counted.Add(u + "|failed")) r.Failed++;
                        if (r.Problem == null) r.Problem = ex.Message.TrimEnd('.');
                    }
                }
            }
            if (r.Deleted > 0) FolderStore.ForgetMeta(share);
            return r;
        }
    }
}
