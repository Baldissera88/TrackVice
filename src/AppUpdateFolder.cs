namespace TrackVice
{
    using System;
    using System.IO;
    using System.Security.AccessControl;
    using System.Security.Principal;
    using System.Text.RegularExpressions;

    // The access list of a folder that TrackVice, running as administrator, starts programs from.
    public sealed class AdminFolderAcl : IFolderAcl
    {
        // Owned by the administrators, not by the person: an owner may change the access list. For the same reason the
        // owner of anything in it (S-1-3-4) may only read the access list, also when Windows makes the person the owner.
        public const string Sddl = "O:BAG:BAD:P(A;OICI;FA;;;SY)(A;OICI;FA;;;BA)(A;OICI;RC;;;S-1-3-4)";
        const string OwnerRights = "S-1-3-4";

        public bool Trusted(string path)
        {
            return new WinFolderAcl().Trusted(path);
        }

        public bool Restricted(string folder)
        {
            return OnlyAdmins(Directory.GetAccessControl(folder, AccessControlSections.Access));
        }

        public static bool OnlyAdmins(DirectorySecurity sec)
        {
            if (!sec.AreAccessRulesProtected) return false;
            foreach (FileSystemAccessRule r in sec.GetAccessRules(true, true, typeof(SecurityIdentifier)))
            {
                if (r.AccessControlType != AccessControlType.Allow || AgentGuard.TrustedOwner(r.IdentityReference)) continue;
                if (r.IdentityReference.Value != OwnerRights) return false;
                if ((r.FileSystemRights & ~(FileSystemRights.ReadPermissions | FileSystemRights.Synchronize)) != 0) return false;
            }
            return true;
        }

        public static DirectorySecurity Only()
        {
            DirectorySecurity sec = new DirectorySecurity();
            sec.SetSecurityDescriptorSddlForm(Sddl);
            // Said once more by itself, so that nothing of the folder above is added to the list.
            sec.SetAccessRuleProtection(true, false);
            return sec;
        }

        public void Create(string folder)
        {
            Directory.CreateDirectory(folder, Only());
        }
    }

    // Where an update is downloaded to and its helper starts from. Without administrator rights that is a folder of the
    // person (AppUpdate.UpdatesRoot). As administrator the helper has administrator rights too, so what it starts from
    // must be out of reach of programs of the same person that do not have them: a new folder under Windows\Temp with a
    // name that cannot be guessed, which only SYSTEM and the administrators can open.
    public static class UpdateFolder
    {
        public static Func<bool> Elevated = delegate { return Environment.OSVersion.Platform == PlatformID.Win32NT && Program.IsAdmin; };
        public static IFolderAcl Acl = new AdminFolderAcl();
        public static Func<string> AdminRoot = delegate { return WindowsTemp(); };

        // Windows\Temp by the path Windows itself gives. TEMP and windir can be set by the person, so they are not used.
        static string WindowsTemp()
        {
            string system = Environment.SystemDirectory;
            return string.IsNullOrEmpty(system) ? null : Path.Combine(Path.GetDirectoryName(system.TrimEnd('\\')), "Temp");
        }

        // The work folder for an update to this version.
        public static string New(string version)
        {
            if (!Elevated()) return AppUpdate.NewWorkFolder(AppUpdate.UpdatesRoot, version);
            return NewAdmin(AppUpdate.FolderPrefix + Regex.Replace(version ?? "", "[^0-9A-Za-z.\\-]", ""));
        }

        // A new folder for administrators only. Throws when it cannot be made or is not as it should be: then nothing is
        // downloaded or started.
        public static string NewAdmin(string name)
        {
            string root = AdminRoot();
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root) || AgentFolder.IsLink(root)) throw new InvalidOperationException(NotSafe);
            string dir = Path.Combine(root, name + "-" + Guid.NewGuid().ToString("N"));
            if (Directory.Exists(dir) || File.Exists(dir) || AgentFolder.IsLink(dir)) throw new InvalidOperationException(NotSafe);
            Acl.Create(dir);
            // A folder that someone made in between keeps the access it had, so it is read back.
            if (!Safe(dir) || Directory.GetFileSystemEntries(dir).Length > 0) throw new InvalidOperationException(NotSafe);
            return dir;
        }

        public const string NotSafe = "TrackVice runs as administrator, and a folder that only administrators can write to could not be made for the download, so nothing was installed. Start TrackVice without administrator rights and try again.";

        // A real folder, owned by SYSTEM or the administrators, that nobody else can open.
        public static bool Safe(string dir)
        {
            try { return Directory.Exists(dir) && !AgentFolder.IsLink(dir) && Acl.Trusted(dir) && Acl.Restricted(dir); }
            catch (Exception) { return false; }
        }

        // The helper starts from this folder. As administrator only a safe one will do.
        public static void Require(string dir)
        {
            if (Elevated() && !Safe(dir)) throw new InvalidOperationException(NotSafe);
        }

        // A work folder is left alone this long: the helper still runs from it.
        public static readonly TimeSpan KeepFor = TimeSpan.FromMinutes(10);

        // Removes the administrator's work folders of earlier updates. Everyone can make a folder under Windows\Temp, so
        // one that is not safe is not TrackVice's and is not touched.
        public static void CleanUpAdmin(string mine, DateTime nowUtc)
        {
            string root = AdminRoot();
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root) || AgentFolder.IsLink(root)) return;
            foreach (string d in Directory.GetDirectories(root, AppUpdate.FolderPrefix + "*"))
            {
                if ((mine ?? "").StartsWith(d, StringComparison.OrdinalIgnoreCase)) continue;
                if (nowUtc - Directory.GetLastWriteTimeUtc(d) < KeepFor || !Safe(d)) continue;
                try { Directory.Delete(d, true); } catch (Exception) { }
            }
        }

        static System.Threading.Timer later;

        // The TrackVice that the helper started finds the folder still in use. As administrator it looks once more after
        // KeepFor, since a later start may be without administrator rights and could not remove it.
        public static void CleanUpLater()
        {
            if (!Elevated() || later != null) return;
            later = new System.Threading.Timer(delegate { AppUpdate.CleanUp(); }, null, KeepFor + TimeSpan.FromMinutes(1), TimeSpan.FromMilliseconds(-1));
        }
    }
}
