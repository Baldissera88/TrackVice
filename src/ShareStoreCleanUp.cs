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

        // "4 MB", "1.4 GB".
        public static string Size(long bytes)
        {
            const long mb = 1024 * 1024, gb = 1024 * mb;
            if (bytes >= gb) return (bytes / (double)gb).ToString("0.0", CultureInfo.InvariantCulture) + " GB";
            if (bytes >= mb) return (bytes / mb).ToString(CultureInfo.InvariantCulture) + " MB";
            return Math.Max(1, bytes / 1024).ToString(CultureInfo.InvariantCulture) + " KB";
        }
    }

    // What is on a file share that is older than the days kept. Counting reads the folders and deletes nothing.
    public sealed class ShareOldCount
    {
        // Uploads (a session or a zip of logs, each with its .meta file), the size of their files, and the newest write
        // of the oldest of them.
        public int Uploads;
        public long Bytes;
        public DateTime OldestUtc = DateTime.MaxValue;
        public int Days;
        // Written before this is old.
        public DateTime BeforeUtc;
        // Why a folder could not be read, or null.
        public string Problem;
        // The files of the old uploads, for the deletion that follows a confirmation.
        internal readonly List<KeyValuePair<string, FileInfo>> Files = new List<KeyValuePair<string, FileInfo>>();

        public int OldestDays(DateTime nowUtc)
        {
            return Uploads == 0 ? 0 : Math.Max(0, (int)Math.Floor((nowUtc - OldestUtc).TotalDays));
        }

        // "312 uploads on the share are older than 30 days (1.4 GB)."
        public string Text()
        {
            return Uploads + (Uploads == 1 ? " upload on the share is" : " uploads on the share are") + " older than " + Days + " days (" + ShareCleanResult.Size(Bytes) + ").";
        }
    }

    // Azure deletes old uploads with a lifecycle rule. A file share has no such rule, so its uploads only grow, and each
    // list of them takes longer. Check my setup counts the uploads that were last written more than the customer's
    // days kept ago (Count: reads only), and offers Delete old uploads. Only after the administrator has confirmed are
    // they deleted (Delete), from the administrator's PC, with the administrator's rights. Never from a device: the
    // agent's account can add and change files there, and is given no more.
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

        public const string Button = "Delete old uploads";

        // What is older than the days kept. Reads the two folders; nothing is changed.
        public static ShareOldCount Count(string share, int days, DateTime nowUtc)
        {
            ShareOldCount r = new ShareOldCount();
            r.Days = days;
            if (string.IsNullOrWhiteSpace(share) || days < MinDays) return r;
            DateTime before = nowUtc.AddDays(-days);
            r.BeforeUtc = before;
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
                        r.Bytes += f.Length;
                    }
                    catch (Exception ex)
                    {
                        if (r.Problem == null) r.Problem = ex.Message.TrimEnd('.');
                        continue;
                    }
                    r.Files.Add(new KeyValuePair<string, FileInfo>(sub + "/" + u, f));
                    if (counted.Add(u))
                    {
                        r.Uploads++;
                        if (newest[u] < r.OldestUtc) r.OldestUtc = newest[u];
                    }
                }
            }
            return r;
        }

        // The question before anything is deleted. The default answer is Cancel.
        public static string Question(string customer, string share, ShareOldCount old, DateTime nowUtc)
        {
            int age = old.OldestDays(nowUtc);
            return "Delete " + old.Uploads + (old.Uploads == 1 ? " upload" : " uploads") + " of " + customer + " that " + (old.Uploads == 1 ? "is" : "are") + " older than " + old.Days + " days (" + ShareCleanResult.Size(old.Bytes) + ")?\n\n"
                + "Share: " + share + "\n"
                + "The oldest was last written " + age + (age == 1 ? " day" : " days") + " ago.\n\n"
                + "Sessions and zips of logs in the folders sessions and logs are deleted, each with its .meta file. History records, the agent's files and files that are not TrackVice's stay.\n\n"
                + "This cannot be undone.";
        }

        // Counts again, asks, and deletes only when the answer is yes. Null when there was nothing old or the answer was
        // no: then no file was touched. confirm gets what was counted; progress gets uploads done and uploads in all.
        public static ShareCleanResult DeleteAfterConfirm(string share, int days, DateTime nowUtc, Func<ShareOldCount, bool> confirm, Action<int, int> progress)
        {
            ShareOldCount old = Count(share, days, nowUtc);
            if (old.Uploads == 0) return null;
            if (confirm == null || !confirm(old)) return null;
            return Delete(share, old, progress);
        }

        // Deletes what was counted, and nothing else: each file is one that Count found old, in sessions or logs, with
        // its .meta file beside it. Call it only after the administrator has confirmed.
        public static ShareCleanResult Delete(string share, ShareOldCount old, Action<int, int> progress)
        {
            ShareCleanResult r = new ShareCleanResult();
            if (old == null) return r;
            r.Days = old.Days;
            HashSet<string> done = new HashSet<string>(StringComparer.OrdinalIgnoreCase), failed = new HashSet<string>(StringComparer.OrdinalIgnoreCase), seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            // An upload that was written again while the question was open (a device sent a heartbeat) is not old now.
            HashSet<string> fresh = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (KeyValuePair<string, FileInfo> p in old.Files)
            {
                try { p.Value.Refresh(); if (p.Value.Exists && p.Value.LastWriteTimeUtc >= old.BeforeUtc) fresh.Add(p.Key); }
                catch (Exception) { }
            }
            foreach (KeyValuePair<string, FileInfo> p in old.Files)
            {
                FileInfo f = p.Value;
                if (fresh.Contains(p.Key)) continue;
                try
                {
                    if (f.Exists)
                    {
                        if ((f.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                        long size = f.Length;
                        f.Delete();
                        r.Bytes += size;
                    }
                    done.Add(p.Key);
                }
                catch (Exception ex)
                {
                    failed.Add(p.Key);
                    if (r.Problem == null) r.Problem = ex.Message.TrimEnd('.');
                }
                if (seen.Add(p.Key) && progress != null && (seen.Count % 25 == 0 || seen.Count == old.Uploads - fresh.Count)) progress(seen.Count, old.Uploads - fresh.Count);
            }
            r.Failed = failed.Count;
            foreach (string u in done) if (!failed.Contains(u)) r.Deleted++;
            if (r.Deleted > 0 || r.Bytes > 0) FolderStore.ForgetMeta(share);
            return r;
        }

        // Count and delete in one call, for a caller that has the administrator's confirmation already.
        public static ShareCleanResult Run(string share, int days, DateTime nowUtc)
        {
            ShareOldCount old = Count(share, days, nowUtc);
            ShareCleanResult r = Delete(share, old, null);
            r.Days = days;
            if (r.Problem == null && old.Problem != null && r.Failed > 0) r.Problem = old.Problem;
            return r;
        }
    }
}
