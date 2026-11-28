namespace TrackVice
{
    using System;
    using System.IO;
    using System.Runtime.InteropServices;
    using System.Text;
    using Microsoft.Win32.SafeHandles;

    // Whether an open file is the file at the path that was asked for. The agent reads logs as SYSTEM, some of them in
    // folders a standard user can make (C:\_SMSTaskSequence, Windows\Temp\SMSTSLog). A user can point a folder on the way
    // there at another place with a junction, or give a file a second name with a hard link, and so make SYSTEM read, and
    // upload in a log zip, a file the user may not read. Checked on the open handle, so nothing can change after the check.
    public static class FileIdentity
    {
        // Set by tests. Null: the check of Windows, or true where there is none (Mono on Linux).
        public static Func<FileStream, string, bool> Test;

        public static bool IsPlain(FileStream fs, string path)
        {
            if (Test != null) return Test(fs, path);
            if (Environment.OSVersion.Platform != PlatformID.Win32NT) return true;
            try
            {
                SafeFileHandle h = fs.SafeFileHandle;
                ByHandleInfo info;
                if (!GetFileInformationByHandle(h, out info)) return false;
                // A second name of the file (a hard link): which one was meant cannot be told.
                if (info.Links != 1) return false;
                StringBuilder b = new StringBuilder(1024);
                uint n = GetFinalPathNameByHandleW(h, b, (uint)b.Capacity, 0);
                if (n == 0 || n >= b.Capacity) return false;
                return SamePath(b.ToString(), Path.GetFullPath(path));
            }
            catch (Exception) { return false; }
        }

        // The final path Windows gives (\\?\C:\x or \\?\UNC\server\share\x) against the full path that was opened.
        public static bool SamePath(string final, string wanted)
        {
            if (string.IsNullOrEmpty(final) || string.IsNullOrEmpty(wanted)) return false;
            string f = final;
            if (f.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase)) f = @"\\" + f.Substring(8);
            else if (f.StartsWith(@"\\?\", StringComparison.Ordinal)) f = f.Substring(4);
            return string.Equals(f.TrimEnd('\\'), wanted.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
        }

        [StructLayout(LayoutKind.Sequential)]
        struct ByHandleInfo
        {
            // BY_HANDLE_FILE_INFORMATION: FILETIME is two DWORDs, so no 8-byte fields here (they would add padding).
            public uint Attributes;
            public uint CreatedLow, CreatedHigh, AccessedLow, AccessedHigh, WrittenLow, WrittenHigh;
            public uint Volume, SizeHigh, SizeLow, Links, IndexHigh, IndexLow;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool GetFileInformationByHandle(SafeFileHandle h, out ByHandleInfo info);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern uint GetFinalPathNameByHandleW(SafeFileHandle h, StringBuilder path, uint size, uint flags);
    }
}
