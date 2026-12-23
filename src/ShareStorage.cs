namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Security.Cryptography;
    using System.Text;
    using System.Text.RegularExpressions;

    public enum SharePathKind { Invalid, Unc, Local }

    // What the check of a share found. Ok means this PC can use it; Warning is shown beside an ok.
    public sealed class ShareCheck
    {
        public bool Ok;
        public SharePathKind Kind;
        public string Message = "", Warning = "";
    }

    // A share or folder instead of Azure storage: the checks, the permissions the devices need, and the agent command.
    // The agent already uploads to a folder (FolderStore); this adds nothing to what the device does.
    public static class ShareStorage
    {
        public const string AgentFolder = "agent";
        // The folders the devices upload to: AgentData.Prefix and LogBundle.Prefix without the slash.
        public const string SessionsFolder = "sessions", LogsFolder = "logs";
        public const string ExeName = "TrackVice.exe";
        public const string Example = @"\\server\TrackVice\Contoso";

        static readonly Regex Unc = new Regex(@"^\\\\[^\\/:*?""<>|]+\\[^\\/:*?""<>|]+(\\[^\\/:*?""<>|]+)*$");
        static readonly Regex Drive = new Regex(@"^[A-Za-z]:\\([^\\/:*?""<>|]+\\?)*$");

        public static string Normalize(string path)
        {
            string s = (path ?? "").Trim().Trim('"').Trim();
            while (s.Length > 3 && (s.EndsWith("\\") || s.EndsWith("/"))) s = s.Substring(0, s.Length - 1);
            return s;
        }

        public static SharePathKind KindOf(string path)
        {
            string s = Normalize(path);
            if (Unc.IsMatch(s)) return SharePathKind.Unc;
            if (Drive.IsMatch(s)) return SharePathKind.Local;
            // A rooted path of another system, such as /srv/trackvice, is a local folder as well.
            if (s.Length > 0 && s.IndexOf('\\') < 0 && Path.IsPathRooted(s) && Path.DirectorySeparatorChar == '/') return SharePathKind.Local;
            return SharePathKind.Invalid;
        }

        // What is wrong with the path, or null. A local or mapped path is not wrong here: Check warns about it.
        public static string PathProblem(string path)
        {
            string s = Normalize(path);
            if (s.Length == 0) return "Enter the path of the share, such as " + Example + ".";
            if (s.StartsWith("http", StringComparison.OrdinalIgnoreCase)) return "A share path starts with \\\\ and the server name. Links to Azure storage belong to the Azure storage choice.";
            // The path goes into the install script, which takes printable ASCII only (AgentScript.ValueProblem).
            foreach (char c in s) if (c < 0x20 || c > 0x7E) return "The path has a character other than plain letters, digits and punctuation (" + c + "). The install script cannot hold it safely: use a share and folder names without it.";
            if (KindOf(s) != SharePathKind.Invalid) return null;
            if (s.StartsWith("\\\\", StringComparison.Ordinal)) return "The path needs a server and a share name after \\\\, such as " + Example + ". The characters / : * ? \" < > | are not allowed in a name.";
            return "Enter a UNC path: \\\\server\\share\\folder, such as " + Example + ".";
        }

        // The server of a UNC path when it is a name without a domain, such as FS01 in \\FS01\TrackVice; null otherwise
        // (a full name, an IP address or not a UNC path). Where DNS cannot find such a name, as on a home or hotel network,
        // Windows asks the local network for it (LLMNR, NetBIOS), and whoever answers gets the Windows sign-in of this PC,
        // or the computer account of a device, as the share is opened.
        public static string ShortServer(string path)
        {
            string s = Normalize(path);
            if (KindOf(s) != SharePathKind.Unc) return null;
            int end = s.IndexOf('\\', 2);
            string server = end > 2 ? s.Substring(2, end - 2) : s.Substring(2);
            System.Net.IPAddress ip;
            if (server.Length == 0 || server.IndexOf('.') >= 0 || System.Net.IPAddress.TryParse(server.Trim('[', ']'), out ip)) return null;
            if (string.Equals(server, "localhost", StringComparison.OrdinalIgnoreCase)) return null;
            return server;
        }

        public static string ShortServerWarning(string server)
        {
            return "\\\\" + server + " is a server name without its domain. Where DNS cannot find it, as on a home or hotel network, Windows asks the local network for it, and whoever answers gets the Windows sign-in of this PC or of the devices. Use the full name, such as \\\\" + server.ToLowerInvariant() + ".contoso.local\\..., in the customer and the script.";
        }

        public static string LocalWarning(string path)
        {
            return "This is not a UNC path. Devices cannot reach " + Normalize(path) + ": a drive letter or local folder does not exist on them, and SYSTEM has no mapped drives. Use \\\\server\\share\\folder for the devices.";
        }

        public static string AgentDir(string share)
        {
            return Normalize(share) + "\\" + AgentFolder;
        }

        // The file the script copies. Agents update from the share itself, which has agent\latest.json and agent\TrackVice-<version>.exe.
        public static string ExePath(string share)
        {
            return AgentDir(share) + "\\" + ExeName;
        }

        // Tests from this PC that the folder exists or can be made, and that a file can be written, read back and deleted.
        // It cannot tell what the devices may do: they write as their computer accounts, see Permissions.
        public static ShareCheck Check(string path)
        {
            ShareCheck r = new ShareCheck();
            string s = Normalize(path);
            string problem = PathProblem(s);
            if (problem != null) { r.Message = problem; return r; }
            r.Kind = KindOf(s);
            string step = "reach or make the folder " + s;
            bool made = false;
            try
            {
                if (!Directory.Exists(s)) { Directory.CreateDirectory(s); made = true; }
                step = "write a test file in " + s;
                FolderStore store = new FolderStore(s);
                string name = "sessions/trackvice-check-" + Guid.NewGuid().ToString("N") + ".txt";
                byte[] data = Encoding.UTF8.GetBytes("TrackVice share check " + DateTime.UtcNow.ToString("o"));
                store.Put(name, data, null);
                string file = Path.Combine(s, name.Replace('/', Path.DirectorySeparatorChar));
                step = "read the test file back from " + s;
                byte[] back = store.Get(name);
                if (back.Length != data.Length || Convert.ToBase64String(back) != Convert.ToBase64String(data))
                    throw new IOException("the test file read back is not what was written");
                step = "delete the test file in " + s;
                File.Delete(file);
                if (File.Exists(file + ".meta")) File.Delete(file + ".meta");
            }
            catch (Exception ex)
            {
                if (ex is UnauthorizedAccessException) r.Message = "Access is denied: this PC could not " + step + ". " + ex.Message + " Your account needs Modify on the share and the folder.";
                else if (ex is DirectoryNotFoundException || ex is FileNotFoundException) r.Message = "The path was not found: this PC could not " + step + ". " + ex.Message;
                else r.Message = "This PC could not " + step + ": " + ex.Message;
                return r;
            }
            r.Ok = true;
            r.Message = (made ? "Made the folder " : "Found the folder ") + s + ", wrote a test file, read it back and deleted it. This PC can use it.";
            if (r.Kind == SharePathKind.Local) r.Warning = LocalWarning(s);
            return r;
        }

        // Why this PC's update key cannot publish to the share: agent\latest.json there is signed with another key. Null when it can.
        public static string KeyProblem(string share, string publicKey)
        {
            if (string.IsNullOrEmpty(publicKey)) return "This PC has no update signature.";
            string file = Path.Combine(Normalize(share), AgentFolder, "latest.json");
            if (!File.Exists(file)) return null;
            bool signed;
            // Whoever can write to the share may have put a huge file there: no more than a manifest can be is read.
            try
            {
                byte[] json;
                using (FileStream f = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    json = Stores.ReadCapped(f, UpdateManifest.MaxJson, Stores.TooLarge(UpdateManifest.Name, UpdateManifest.MaxJson));
                signed = UpdateManifest.Parse(json).Verify(publicKey);
            }
            catch (Exception) { signed = false; }
            if (signed) return null;
            return UpdateManifest.Name + " in " + Normalize(share) + " is signed with another update signature than the one on this PC, so devices would refuse what this PC puts there. Run Update the agents on the PC that has that signature.";
        }

        // The icacls lines for the share folder. Run them on the file server, in a prompt as administrator.
        public static List<string> Icacls(string path)
        {
            string p = Normalize(path);
            // The lines are pasted into a prompt as administrator: a path that is not a share or folder path is not written into them.
            if (KindOf(p) == SharePathKind.Invalid || p.IndexOf('"') >= 0 || p.IndexOf('%') >= 0 || p.IndexOf('\r') >= 0 || p.IndexOf('\n') >= 0)
                throw new ArgumentException("This is not the path of a share or folder: " + p);
            string agent = AgentDir(p);
            List<string> l = new List<string>();
            // The folders every device uses are made here, by an administrator. A folder the first device made would be owned by
            // that device, and an owner can give itself the right to read and change what the other devices sent.
            foreach (string made in new string[] { agent, p + "\\" + SessionsFolder, p + "\\" + LogsFolder })
                l.Add("if not exist \"" + made + "\" mkdir \"" + made + "\"");
            l.Add("icacls \"" + p + "\" /inheritance:r /grant \"NT AUTHORITY\\SYSTEM:(OI)(CI)F\" /grant \"BUILTIN\\Administrators:(OI)(CI)F\"");
            // Create files and folders: the devices add sessions and logs, and cannot list or read what others sent. The right is on
            // the folders only, not on the files in them, so a device cannot write over the file of another device.
            // CREATOR OWNER lets a device replace its own files.
            l.Add("icacls \"" + p + "\" /grant:r \"Domain Computers:(CI)(X,RA,WD,AD)\" /grant:r \"CREATOR OWNER:(OI)(CI)(IO)M\"");
            // Owned by administrators and with only the rights of the share folder, also when a device made the folder before.
            foreach (string shared in new string[] { p + "\\" + SessionsFolder, p + "\\" + LogsFolder })
            {
                l.Add("icacls \"" + shared + "\" /setowner \"BUILTIN\\Administrators\"");
                l.Add("icacls \"" + shared + "\" /reset");
            }
            // The agent folder is where devices read TrackVice.exe and the signed update from: read only. Its owner and rights are
            // set from nothing, so a folder or file a device put there before these lines ran gives that device no right to change it.
            l.Add("icacls \"" + agent + "\" /setowner \"BUILTIN\\Administrators\" /T /C");
            l.Add("icacls \"" + agent + "\" /reset /T /C");
            l.Add("icacls \"" + agent + "\" /inheritance:r /grant:r \"NT AUTHORITY\\SYSTEM:(OI)(CI)F\" /grant:r \"BUILTIN\\Administrators:(OI)(CI)F\" /grant:r \"Domain Computers:(OI)(CI)RX\"");
            return l;
        }

        public static string IcaclsText(string path)
        {
            return string.Join("\r\n", Icacls(path).ToArray());
        }

        // In Windows PE a device has no computer account on the network: the task sequence reaches shares as the site's
        // network access account, and so does the agent's upload. That account needs the same right as Domain Computers.
        public const string NetworkAccessText = "In Windows PE the agent uploads as the network access account of the site, not as the device. Give that account the same right as Domain Computers on the share (replace DOMAIN\\NetworkAccessAccount):";

        public static List<string> NetworkAccessLines(string path, string account)
        {
            string p = Normalize(path);
            if (KindOf(p) == SharePathKind.Invalid || p.IndexOf('"') >= 0 || p.IndexOf('%') >= 0) throw new ArgumentException("This is not the path of a share or folder: " + p);
            string a = string.IsNullOrEmpty(account) ? "DOMAIN\\NetworkAccessAccount" : account.Trim();
            foreach (char c in a) if (!(char.IsLetterOrDigit(c) || c == '\\' || c == '.' || c == '-' || c == '_' || c == '$')) throw new ArgumentException("This is not an account name: " + a);
            List<string> l = new List<string>();
            l.Add("icacls \"" + p + "\" /grant:r \"" + a + ":(CI)(X,RA,WD,AD)\"");
            return l;
        }

        public const string PermissionsText = "The agent writes as the device's computer account: give Domain Computers Create files / Write data on the share folder (and Change on the share itself). "
            + "Only administrators read and change the rest, and the agent folder is read only for devices.";

        public const string LimitsText = "Fits SCCM task sequences in full Windows, and Hybrid Autopilot devices that can reach the share. It does not fit cloud-only Autopilot devices on the internet. "
            + "Windows PE only when the share accepts the account it has there.";

        // The step of an SCCM task sequence: starts the agent in the background and returns at once.
        public static string TaskSequenceCommand(string share, string alert)
        {
            // The step runs as SYSTEM on every device. A quote in a value would end it and start another argument, so none gets in:
            // a path has none, and in a link it is written as %22, which is the same address.
            StringBuilder b = new StringBuilder(ExeName + " /agent-start /upload \"" + Normalize(share).Replace("\"", "") + "\"");
            if (!string.IsNullOrWhiteSpace(alert)) b.Append(" /alert \"").Append(alert.Trim().Replace("\"", "%22")).Append("\"");
            return b.ToString();
        }

        // Puts TrackVice.exe and the signed version in the agent folder of the share. The first is what the script copies,
        // the second is what agents update from, signed with the key of this PC (made now when there is none).
        public static UpdateManifest Publish(string share, byte[] exe, string version, RSACryptoServiceProvider key, DateTime nowUtc)
        {
            string s = Normalize(share);
            string problem = KeyProblem(s, UpdateKeys.PublicKey(key));
            if (problem != null) throw new SetupException(problem);
            string dir = Path.Combine(s, AgentFolder);
            Directory.CreateDirectory(dir);
            File.WriteAllBytes(Path.Combine(dir, ExeName), exe);
            return UpdatePublisher.Publish(new FolderStore(s), exe, version, key, nowUtc);
        }
    }
}
