namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.IO;
    using System.Text;

    // One kind of data TrackVice keeps in %LOCALAPPDATA%\TrackVice, for the list on the Security check page.
    public sealed class LocalDataItem
    {
        public string Name = "", Path = "", What = "", Kept = "";
        public long Bytes;
        public int Files;
        public bool There;
    }

    // What Forget this device found for one device name on this PC, and then removed.
    public sealed class ForgetPlan
    {
        public string Device = "";
        public int Recent;
        // Rows in the device lists kept for Overview.
        public int ListRows;
        public bool Note;
        public readonly List<string> LogFolders = new List<string>();

        public bool Any
        {
            get { return Recent > 0 || ListRows > 0 || Note || LogFolders.Count > 0; }
        }

        public string Text()
        {
            List<string> l = new List<string>();
            if (Recent > 0) l.Add(Recent + (Recent == 1 ? " entry" : " entries") + " in the recent devices");
            if (ListRows > 0) l.Add(ListRows + (ListRows == 1 ? " row" : " rows") + " in the device lists of Overview");
            if (Note) l.Add("its note");
            if (LogFolders.Count > 0) l.Add(LogFolders.Count + (LogFolders.Count == 1 ? " copy" : " copies") + " of its logs");
            return l.Count == 0 ? "Nothing about " + Device + " is kept on this PC." : string.Join(", ", l.ToArray());
        }
    }

    // The data TrackVice keeps for this Windows user: tidied at start, listed on the Security check page, and a device
    // forgotten on request.
    public static class LocalData
    {
        public const string DownloadLog = "downloads.log";
        // downloads.log keeps a line per download for a year, and at most this many lines.
        public const int DownloadLogDays = 365, DownloadLogLines = 5000;

        public static string Root
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TrackVice"); }
        }

        // What is in the folder: name, file or folder, what it holds and how long it is kept. Reads sizes only.
        public static List<LocalDataItem> Inventory(string root)
        {
            List<LocalDataItem> l = new List<LocalDataItem>();
            l.Add(Item(root, "history.json", false, "Times of finished deployments per customer and profile, for the time left. No device names", "The newest " + DeploymentHistory.MaxPerKey + " per profile"));
            l.Add(Item(root, "recent.txt", false, "Recent devices: name, serial number, user, profile and state", "Up to " + RecentStore.MaxUnpinned + "; not pinned ones for " + RecentStore.MaxAgeDays + " days"));
            l.Add(Item(root, "hidden-devices.json", false, "Device names you hid from the dashboard, per customer. Nothing is deleted by hiding", "Until you show them again"));
            l.Add(Item(root, "notes.txt", false, "Your notes per device name", "Until you clear the note"));
            l.Add(Item(root, "Logs", true, "Log files downloaded from devices, unmasked where the agent ran with /raw-logs, and MDM packs, whose event logs and snapshot are never masked", DeviceLogs.KeepDays + " days"));
            l.Add(Item(root, "Names", true, "Names of apps, scripts and profiles read from Intune, per customer", "Until you sign out of that customer"));
            l.Add(Item(root, "OverviewLists", true, "The last good device list of each customer for Overview: device names, users, serial numbers and states, no links or keys", OverviewListCache.MaxAge.Days + " days after it was last read; removed at the next start. Removed with the customer"));
            l.Add(Item(root, "References", true, "The reference deployment of each customer", "Until you remove it"));
            l.Add(Item(root, "task-sequence-copies", true, "Copies of task sequences before TrackVice changed them, for Undo", "Until you delete them"));
            l.Add(Item(root, "receiver", true, "Your own web server: the nginx configuration and Docker files you saved, with the upload and viewer tokens", "Until you delete them"));
            l.Add(Item(root, DownloadLog, false, "A line per download: time, Windows user, customer, item and file name", DownloadLogDays + " days"));
            l.Add(Item(root, "agent-update-key.bin", false, "The update signature (its private key), encrypted for your Windows account", "Until you delete it"));
            return l;
        }

        static LocalDataItem Item(string root, string name, bool folder, string what, string kept)
        {
            LocalDataItem i = new LocalDataItem();
            i.Name = name;
            i.Path = Path.Combine(root ?? "", name);
            i.What = what;
            i.Kept = kept;
            try
            {
                if (folder && Directory.Exists(i.Path))
                {
                    i.There = true;
                    foreach (string f in Directory.GetFiles(i.Path, "*", SearchOption.AllDirectories))
                    {
                        i.Files++;
                        try { i.Bytes += new FileInfo(f).Length; } catch (Exception) { }
                    }
                }
                else if (!folder && File.Exists(i.Path))
                {
                    i.There = true;
                    i.Files = 1;
                    i.Bytes = new FileInfo(i.Path).Length;
                }
            }
            catch (Exception) { }
            return i;
        }

        public static string Size(long bytes)
        {
            if (bytes < 1024) return bytes + " bytes";
            if (bytes < 1024 * 1024) return Math.Round(bytes / 1024.0).ToString("0", CultureInfo.InvariantCulture) + " KB";
            return (bytes / 1048576.0).ToString("0.0", CultureInfo.InvariantCulture) + " MB";
        }

        public static int Tidy(string root, DateTime nowUtc)
        {
            return Tidy(root, null, nowUtc);
        }

        // At start, in the background: log copies older than their days, downloads.log beyond its year, and device lists that
        // are too old or of a customer that is not here any more (customers: the names now, null when not known). Never throws.
        public static int Tidy(string root, ICollection<string> customers, DateTime nowUtc)
        {
            int n = new OverviewListCache(Path.Combine(root, "OverviewLists")).Tidy(customers, nowUtc);
            try { n += DeviceLogs.Remove(Path.Combine(root, "Logs"), nowUtc); }
            catch (Exception) { }
            try { if (TrimDownloadLog(Path.Combine(root, DownloadLog), nowUtc.ToLocalTime())) n++; }
            catch (Exception) { }
            return n;
        }

        // The lines of downloads.log to keep: those of the last year, at most DownloadLogLines, the newest. A line whose
        // time cannot be read is kept, so nothing is lost to a format this version does not know.
        public static List<string> KeepLines(IList<string> lines, DateTime nowLocal)
        {
            List<string> keep = new List<string>();
            DateTime from = nowLocal.AddDays(-DownloadLogDays);
            foreach (string line in lines)
            {
                if (string.IsNullOrEmpty(line)) continue;
                DateTime t;
                if (line.Length >= 19 && DateTime.TryParseExact(line.Substring(0, 19), "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out t) && t < from) continue;
                keep.Add(line);
            }
            if (keep.Count > DownloadLogLines) keep.RemoveRange(0, keep.Count - DownloadLogLines);
            return keep;
        }

        // True when lines were taken out.
        public static bool TrimDownloadLog(string path, DateTime nowLocal)
        {
            if (!File.Exists(path)) return false;
            // A log of a few lines a day is small; one far larger is not read into memory.
            if (new FileInfo(path).Length > 64L * 1024 * 1024) { File.Delete(path); return true; }
            string[] lines = File.ReadAllLines(path, Encoding.UTF8);
            List<string> keep = KeepLines(lines, nowLocal);
            int had = 0;
            foreach (string x in lines) if (!string.IsNullOrEmpty(x)) had++;
            if (keep.Count == had) return false;
            StringBuilder b = new StringBuilder();
            foreach (string x in keep) b.Append(x).Append("\r\n");
            LocalFiles.Write(path, b.ToString(), new UTF8Encoding(false));
            return true;
        }

        // With the device lists kept for Overview.
        public static ForgetPlan Plan(string device, RecentStore recent, DeviceNotes notes, string logsRoot, OverviewListCache lists)
        {
            ForgetPlan p = Plan(device, recent, notes, logsRoot);
            if (lists != null) p.ListRows = lists.RemoveEverywhere(p.Device, true);
            return p;
        }

        public static List<string> Forget(ForgetPlan p, RecentStore recent, DeviceNotes notes, string logsRoot, OverviewListCache lists)
        {
            if (p != null && lists != null) lists.RemoveEverywhere(p.Device, false);
            return Forget(p, recent, notes, logsRoot);
        }

        // What Forget would remove for this device name. Reads only.
        public static ForgetPlan Plan(string device, RecentStore recent, DeviceNotes notes, string logsRoot)
        {
            ForgetPlan p = new ForgetPlan();
            p.Device = (device ?? "").Trim();
            if (p.Device.Length == 0) return p;
            if (recent != null)
                foreach (RecentDevice d in recent.All)
                    if (string.Equals(d.Device, p.Device, StringComparison.OrdinalIgnoreCase)) p.Recent++;
            p.Note = notes != null && notes.Get(p.Device).Length > 0;
            string prefix = DeviceLogs.FolderPrefix(p.Device);
            try
            {
                if (prefix != null && !string.IsNullOrEmpty(logsRoot) && Directory.Exists(logsRoot))
                    foreach (string d in Directory.GetDirectories(logsRoot))
                        if (Path.GetFileName(d).StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) p.LogFolders.Add(d);
            }
            catch (Exception) { }
            p.LogFolders.Sort(StringComparer.OrdinalIgnoreCase);
            return p;
        }

        // Removes what the plan found. Returns what could not be removed, or an empty list.
        public static List<string> Forget(ForgetPlan p, RecentStore recent, DeviceNotes notes, string logsRoot)
        {
            List<string> left = new List<string>();
            if (p == null || p.Device.Length == 0) return left;
            if (recent != null) recent.Forget(p.Device);
            if (notes != null && p.Note) notes.Set(p.Device, "");
            string root = string.IsNullOrEmpty(logsRoot) ? null : Path.GetFullPath(logsRoot).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            foreach (string d in p.LogFolders)
            {
                try
                {
                    // Only a folder right under the logs folder, as Plan found it.
                    string full = Path.GetFullPath(d);
                    if (root == null || !full.StartsWith(root, StringComparison.OrdinalIgnoreCase) || full.Substring(root.Length).IndexOf(Path.DirectorySeparatorChar) >= 0) { left.Add(d); continue; }
                    if (Directory.Exists(full)) Directory.Delete(full, true);
                }
                catch (Exception) { left.Add(d); }
            }
            return left;
        }
    }
}
