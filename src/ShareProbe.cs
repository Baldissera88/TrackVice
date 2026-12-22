namespace TrackVice
{
    using System;
    using System.Globalization;
    using System.IO;
    using System.Text;

    // What Check now on the File share step found: whether THIS PC, as the account that runs TrackVice, can write a file in
    // the folder and delete it again. Nothing here says what the devices may do.
    public sealed class ShareProbeResult
    {
        public const int Ok = 0, NoFolder = 1, Failed = 2, BadPath = 3;
        public int State;
        public string Path = "";
        // One line for the title of the row, and what was done, in words.
        public string Title = "", Text = "";
        // The test file could not be deleted and is still there.
        public bool LeftFile;
    }

    public static class ShareProbe
    {
        public const string Button = "Check now";
        public const string AskTitle = "Can this PC write there?";
        public const string AskText = "Check now writes a small test file in the folder and deletes it again. It says what this PC may do, as your Windows account, not what the devices may do: they write as their computer account, with the rights of the commands under Permissions.";

        // Said under every result: what was not checked, who the devices write as, and what that needs.
        public const string DevicesText = "Not checked: the devices. They write as their computer account (the agent runs as SYSTEM), and in Windows PE as the network access account of the site. "
            + "Both need the rights that the commands under Permissions give, on the share itself and on the folder. Only a first device shows that they have them.";

        public const string FilePrefix = "trackvice-check-";

        // Writes a test file in the folder, reads it back and deletes it. Makes no folder: a folder that is not there is
        // said, and Use this share makes it. account is who TrackVice runs as, for the words; nowLocal the time shown.
        public static ShareProbeResult Run(string path, string account, DateTime nowLocal)
        {
            ShareProbeResult r = new ShareProbeResult();
            string s = ShareStorage.Normalize(path);
            r.Path = s;
            string problem = ShareStorage.PathProblem(s);
            if (problem != null)
            {
                r.State = ShareProbeResult.BadPath;
                r.Title = "Not checked";
                r.Text = problem;
                return r;
            }
            string who = string.IsNullOrEmpty(account) ? "" : " as " + account;
            string at = nowLocal.ToString("HH:mm", CultureInfo.InvariantCulture);
            string step = "reach the folder";
            string file = null;
            bool wrote = false;
            try
            {
                if (!Directory.Exists(s))
                {
                    r.State = ShareProbeResult.NoFolder;
                    r.Title = "This PC does not find the folder";
                    r.Text = "Checked at " + at + who + ": " + s + " is not there, or this PC may not see it. Nothing was written. Use this share makes the folder when this PC may; else an administrator of the file server makes it first.";
                    return r;
                }
                string name = FilePrefix + Guid.NewGuid().ToString("N").Substring(0, 12) + ".txt";
                file = System.IO.Path.Combine(s, name);
                byte[] data = Encoding.UTF8.GetBytes("TrackVice share check. This file can be deleted.");
                step = "write a test file";
                File.WriteAllBytes(file, data);
                wrote = true;
                step = "read the test file back";
                byte[] back = File.ReadAllBytes(file);
                if (back.Length != data.Length) throw new IOException("the test file read back is not what was written");
                step = "delete the test file";
                File.Delete(file);
                wrote = false;
                r.State = ShareProbeResult.Ok;
                r.Title = "This PC can write there";
                r.Text = "Checked at " + at + who + ": wrote a test file in " + s + ", read it back and deleted it.";
                return r;
            }
            catch (Exception ex)
            {
                r.State = ShareProbeResult.Failed;
                r.LeftFile = wrote;
                r.Title = "This PC cannot write there";
                string why = ex is UnauthorizedAccessException ? "Access is denied. Your account needs Modify on the share and on the folder." : Txt.Short(ex.Message, 200);
                r.Text = "Checked at " + at + who + ": this PC could not " + step + " in " + s + ". " + why
                    + (wrote && file != null ? " The test file " + System.IO.Path.GetFileName(file) + " is still there: delete it by hand." : "");
                return r;
            }
        }

        // A made-up result for the demos and the pictures: no file is written.
        public static ShareProbeResult Sample(string path)
        {
            ShareProbeResult r = new ShareProbeResult();
            r.Path = ShareStorage.Normalize(path);
            r.State = ShareProbeResult.Ok;
            r.Title = "This PC can write there";
            r.Text = "Checked at 14:02 as CONTOSO\\ada: wrote a test file in " + r.Path + ", read it back and deleted it.";
            return r;
        }

        // The words of the row: the result first, then always what was not checked.
        public static string RowText(ShareProbeResult r)
        {
            if (r == null) return AskText;
            return r.Text + "\n" + DevicesText;
        }

        // A result is of the path it was made for: another path in the box has not been checked.
        public static bool IsFor(ShareProbeResult r, string path)
        {
            return r != null && string.Equals(r.Path, ShareStorage.Normalize(path), StringComparison.OrdinalIgnoreCase);
        }
    }
}
