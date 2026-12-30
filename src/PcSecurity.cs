namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.IO;
    using System.Security.AccessControl;
    using System.Security.Principal;

    // One access rule of a folder, file or registry key, as the checks need it: who, and whether it lets them read or change.
    public sealed class AceFact
    {
        public string Sid = "", Name = "";
        public bool Allow = true, Read, Write;

        public static AceFact Make(string sid, string name, bool allow, bool read, bool write)
        {
            AceFact a = new AceFact();
            a.Sid = sid ?? "";
            a.Name = string.IsNullOrEmpty(name) ? a.Sid : name;
            a.Allow = allow;
            a.Read = read;
            a.Write = write;
            return a;
        }
    }

    // Which accounts an access list lets in, apart from the ones that may: SYSTEM, the administrators, TrustedInstaller,
    // the owner of a file, and the Windows user it belongs to.
    public static class AclFacts
    {
        public const string SystemSid = "S-1-5-18", AdminsSid = "S-1-5-32-544", CreatorOwnerSid = "S-1-3-0", OwnerRightsSid = "S-1-3-4";
        public const string TrustedInstallerSid = "S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464";

        // A file or folder: write data or add a file, append or add a folder, write extended attributes, delete children,
        // write attributes, delete, change permissions, take ownership, and the generic write and all.
        public const int FileWriteMask = 0x2 | 0x4 | 0x10 | 0x40 | 0x100 | 0x10000 | 0x40000 | 0x80000 | 0x40000000 | 0x10000000;
        // Read data or list the folder, and the generic read and all.
        public const int FileReadMask = 0x1 | unchecked((int)0x80000000) | 0x10000000;
        // A registry key: set a value, make a subkey, delete, change permissions, take ownership, and the generic write and all.
        public const int KeyWriteMask = 0x2 | 0x4 | 0x10000 | 0x40000 | 0x80000 | 0x40000000 | 0x10000000;
        // Query a value, and the generic read and all.
        public const int KeyReadMask = 0x1 | unchecked((int)0x80000000) | 0x10000000;

        public static bool Any(int rights, int mask)
        {
            return (rights & mask) != 0;
        }

        public static bool Expected(string sid, string me)
        {
            return sid == SystemSid || sid == AdminsSid || sid == TrustedInstallerSid || sid == CreatorOwnerSid || sid == OwnerRightsSid
                || (!string.IsNullOrEmpty(me) && string.Equals(sid, me, StringComparison.OrdinalIgnoreCase));
        }

        // The names of the other accounts that may change it. me is the SID of the Windows user, or null when only SYSTEM
        // and the administrators may.
        public static List<string> OthersWhoWrite(List<AceFact> aces, string me)
        {
            return Others(aces, me, true);
        }

        public static List<string> OthersWhoRead(List<AceFact> aces, string me)
        {
            return Others(aces, me, false);
        }

        static List<string> Others(List<AceFact> aces, string me, bool write)
        {
            List<string> l = new List<string>();
            if (aces == null) return l;
            foreach (AceFact a in aces)
            {
                if (a == null || !a.Allow || Expected(a.Sid, me)) continue;
                if (write ? !a.Write : !(a.Read || a.Write)) continue;
                string n = Txt.Short(Txt.Clean(a.Name, 200, false) ?? a.Sid, 80);
                if (!l.Contains(n)) l.Add(n);
            }
            return l;
        }

        public static string Names(List<string> names)
        {
            if (names.Count <= 3) return string.Join(", ", names.ToArray());
            return string.Join(", ", names.GetRange(0, 3).ToArray()) + " and " + (names.Count - 3) + " more";
        }

        // The rules of a file or folder, from Windows. Null when they cannot be read.
        public static List<AceFact> OfPath(string path, bool folder)
        {
            try
            {
                FileSystemSecurity sec = folder ? (FileSystemSecurity)Directory.GetAccessControl(path, AccessControlSections.Access) : File.GetAccessControl(path, AccessControlSections.Access);
                List<AceFact> l = new List<AceFact>();
                foreach (FileSystemAccessRule r in sec.GetAccessRules(true, true, typeof(SecurityIdentifier)))
                {
                    // A rule only for what is made inside the folder later does not apply to the folder itself.
                    if ((r.PropagationFlags & PropagationFlags.InheritOnly) != 0) continue;
                    int m = (int)r.FileSystemRights;
                    l.Add(AceFact.Make(r.IdentityReference.Value, NameOf(r.IdentityReference), r.AccessControlType == AccessControlType.Allow, Any(m, FileReadMask), Any(m, FileWriteMask)));
                }
                return l;
            }
            catch (Exception) { return null; }
        }

        // The rules of a key under HKEY_LOCAL_MACHINE, and whether it takes rules from its parent. Null when it is not there
        // or cannot be read.
        public static List<AceFact> OfMachineKey(string subKey, out bool inherits)
        {
            inherits = false;
            try
            {
                using (Microsoft.Win32.RegistryKey hklm = AgentFiles.Machine())
                using (Microsoft.Win32.RegistryKey k = hklm.OpenSubKey(subKey, false))
                {
                    if (k == null) return null;
                    RegistrySecurity sec = k.GetAccessControl(AccessControlSections.Access);
                    inherits = !sec.AreAccessRulesProtected;
                    List<AceFact> l = new List<AceFact>();
                    foreach (RegistryAccessRule r in sec.GetAccessRules(true, true, typeof(SecurityIdentifier)))
                    {
                        if ((r.PropagationFlags & PropagationFlags.InheritOnly) != 0) continue;
                        int m = (int)r.RegistryRights;
                        l.Add(AceFact.Make(r.IdentityReference.Value, NameOf(r.IdentityReference), r.AccessControlType == AccessControlType.Allow, Any(m, KeyReadMask), Any(m, KeyWriteMask)));
                    }
                    return l;
                }
            }
            catch (Exception) { return null; }
        }

        static string NameOf(IdentityReference id)
        {
            try { return id.Translate(typeof(NTAccount)).Value; }
            catch (Exception) { return id.Value; }
        }

        public static string CurrentUserSid()
        {
            try
            {
                using (WindowsIdentity w = WindowsIdentity.GetCurrent()) return w.User != null ? w.User.Value : "";
            }
            catch (Exception) { return ""; }
        }
    }

    // What the Security check reads on the administrator's PC. The window fills it (PcProbe.Read); the tests fill it by hand.
    public sealed class PcFacts
    {
        // The SID of the Windows user TrackVice runs as.
        public string Me = "";
        public string ExePath = "";
        // The rules of the folder of TrackVice.exe and of the exe itself; null when they could not be read.
        public List<AceFact> ExeFolder, ExeFile;
        public string DataFolder = "";
        public bool DataThere;
        public List<AceFact> DataAces;
        public string KeyPath = "";
        // The first bytes of agent-update-key.bin; null when there is no such file.
        public byte[] KeyHead;
        // DisableUpdateCheck under HKLM\SOFTWARE\Policies\TrackVice: true, false, or null when not set.
        public bool? UpdatePolicy;
        public bool Elevated;
        public bool ReleaseKey;
        // The customers with an Intune sign-in kept on this PC.
        public List<string> SignedIn = new List<string>();
        public bool VaultSignedIn;
        public bool StorageSetUp, StorageKeyKept;
    }

    // The Security check of this PC: each line reads, and says the one thing to do. Nothing is changed until a line's
    // button is pressed.
    public static class PcSecurity
    {
        public const string Exe = "exe", Data = "data", Key = "key", Policy = "policy", Elevated = "elevated", Release = "release", SignedIn = "signins", StorageKey = "storagekey";
        public const string DoSignOutAll = "signout", DoLockData = "lockdata", DoStorage = "storage";
        // Check my setup asks the main window to open the Security check.
        public const string DoPc = "pccheck";
        public const string DataName = "TrackVice";

        // A file that DPAPI made starts with version 1 and the GUID of its provider, df9d8cd0-1501-11d1-8c7a-00c04fc297eb.
        static readonly byte[] DpapiHead = { 1, 0, 0, 0, 0xD0, 0x8C, 0x9D, 0xDF, 0x01, 0x15, 0xD1, 0x11, 0x8C, 0x7A, 0x00, 0xC0, 0x4F, 0xC2, 0x97, 0xEB };
        public const int HeadBytes = 20;

        public static bool IsDpapi(byte[] head)
        {
            if (head == null || head.Length < DpapiHead.Length) return false;
            for (int i = 0; i < DpapiHead.Length; i++) if (head[i] != DpapiHead[i]) return false;
            return true;
        }

        public static string LevelText(CheckLevel l)
        {
            return l == CheckLevel.Good ? "OK" : l == CheckLevel.Warn ? "Check" : l == CheckLevel.Bad ? "Fix" : "Info";
        }

        public static List<CheckLine> Check(PcFacts f)
        {
            List<CheckLine> l = new List<CheckLine>();
            l.Add(ExeLine(f));
            l.Add(DataLine(f));
            l.Add(KeyLine(f));
            l.Add(StorageKeyLine(f));
            l.Add(SignInLine(f));
            l.Add(ElevatedLine(f));
            l.Add(PolicyLine(f));
            l.Add(ReleaseLine(f));
            return l;
        }

        public static CheckLine ExeLine(PcFacts f)
        {
            string exe = f.ExePath ?? "";
            int cut = exe.LastIndexOfAny(new char[] { '\\', '/' });
            string where = cut > 0 ? exe.Substring(0, cut) : exe;
            if (f.ExeFolder == null)
                return CheckLine.Make(Exe, CheckLevel.Unknown, "Where TrackVice.exe is", "The permissions of " + where + " could not be read.", "", "");
            List<string> w = AclFacts.OthersWhoWrite(f.ExeFolder, f.Me);
            foreach (string n in AclFacts.OthersWhoWrite(f.ExeFile, f.Me)) if (!w.Contains(n)) w.Add(n);
            if (w.Count > 0)
                return CheckLine.Make(Exe, CheckLevel.Bad, "Other accounts can change TrackVice.exe",
                    AclFacts.Names(w) + " may write to " + where + ". Someone who can replace TrackVice.exe or put a file next to it runs code as you the next time you start it, with your sign-ins and the update signature. Install TrackVice with the MSI, or move TrackVice.exe to a folder only you and administrators can change.", "", "");
            return CheckLine.Make(Exe, CheckLevel.Good, "Only you and administrators can change TrackVice.exe", where + ".", "", "");
        }

        public static CheckLine DataLine(PcFacts f)
        {
            if (!f.DataThere)
                return CheckLine.Make(Data, CheckLevel.Good, "TrackVice keeps nothing in your profile yet", f.DataFolder + " is not there.", "", "");
            if (f.DataAces == null)
                return CheckLine.Make(Data, CheckLevel.Unknown, "Your TrackVice folder", "The permissions of " + f.DataFolder + " could not be read.", "", "");
            List<string> r = AclFacts.OthersWhoRead(f.DataAces, f.Me);
            if (r.Count > 0)
                return CheckLine.Make(Data, CheckLevel.Bad, "Other accounts can open your TrackVice folder",
                    AclFacts.Names(r) + " may read or change " + f.DataFolder + ": the device names, users and logs TrackVice keeps, and the update signature file. Lock it to you, SYSTEM and administrators.", "Lock the folder", DoLockData);
            return CheckLine.Make(Data, CheckLevel.Good, "Only you can open your TrackVice folder", f.DataFolder + ", with SYSTEM and administrators.", "", "");
        }

        public static CheckLine KeyLine(PcFacts f)
        {
            if (f.KeyHead == null)
                return CheckLine.Make(Key, CheckLevel.Unknown, "No update signature on this PC", "It is made when you set up Hosted storage or run Update the agents. Only a PC that updates the agents needs it.", "", "");
            if (f.KeyHead.Length == 0)
                return CheckLine.Make(Key, CheckLevel.Unknown, "The update signature could not be read", f.KeyPath + " is there but could not be opened. Check again when no other program has it open.", "", "");
            if (!IsDpapi(f.KeyHead))
                return CheckLine.Make(Key, CheckLevel.Bad, "The update signature is not encrypted",
                    f.KeyPath + " is not a file Windows encrypted for your account. Whoever can read it can sign updates for every device that trusts it. Delete it and get the update signature again from your Key Vault (Get my setup from the vault), or set up Hosted storage again.", "", "");
            return CheckLine.Make(Key, CheckLevel.Good, "The update signature is encrypted for your Windows account", "With DPAPI, in " + f.KeyPath + ". Another Windows user, or this file copied to another PC, cannot use it.", "", "");
        }

        public static CheckLine StorageKeyLine(PcFacts f)
        {
            if (!f.StorageSetUp)
                return CheckLine.Make(StorageKey, CheckLevel.Unknown, "Hosted storage is not set up on this PC", "No account key or agent link is kept.", "", "");
            if (f.StorageKeyKept)
                return CheckLine.Make(StorageKey, CheckLevel.Warn, "The account key of Hosted storage is kept on this PC",
                    "Encrypted for your Windows account. It can read every customer's uploads. Turn on Ask for Azure sign-in when adding a customer to keep it in Azure only.", "Open Hosted storage", DoStorage);
            return CheckLine.Make(StorageKey, CheckLevel.Good, "The account key of Hosted storage is not kept", "TrackVice asks for an Azure sign-in when it needs the key.", "", "");
        }

        public static CheckLine SignInLine(PcFacts f)
        {
            int n = f.SignedIn == null ? 0 : f.SignedIn.Count;
            if (n == 0 && f.VaultSignedIn)
                return CheckLine.Make(SignedIn, CheckLevel.Good, "A Key Vault sign-in is kept", "Encrypted for your Windows account; it reads your customers from the vault without a new sign-in. No Intune sign-in is kept.", "Sign out everywhere", DoSignOutAll);
            if (n == 0)
                return CheckLine.Make(SignedIn, CheckLevel.Good, "No Intune sign-in is kept", "TrackVice asks for a sign-in when it needs one.", "", "");
            List<string> names = new List<string>();
            foreach (string c in f.SignedIn) names.Add(Txt.Short(Txt.Clean(c, 200, false) ?? "", 60));
            return CheckLine.Make(SignedIn, CheckLevel.Good, "Intune sign-ins kept for " + n + (n == 1 ? " customer" : " customers"),
                AclFacts.Names(names) + ". Encrypted for your Windows account; they read Intune without a new sign-in. Sign out everywhere deletes them all on this PC.", "Sign out everywhere", DoSignOutAll);
        }

        // The question before Sign out everywhere: what goes.
        public static string SignOutAllQuestion(PcFacts f)
        {
            int n = f.SignedIn == null ? 0 : f.SignedIn.Count;
            string what = n > 0 ? "the kept Intune sign-ins of " + n + (n == 1 ? " customer" : " customers") + ", the names read from Intune" + (f.VaultSignedIn ? " and the Key Vault sign-in" : "") : "the Key Vault sign-in and the names read from Intune";
            return "Delete " + what + " on this PC? The next read asks for a new sign-in. Nothing changes in the tenants.";
        }

        public static CheckLine ElevatedLine(PcFacts f)
        {
            if (f.Elevated)
                return CheckLine.Make(Elevated, CheckLevel.Warn, "TrackVice runs as administrator",
                    "It does not need to. Code that gets into TrackVice through a log, an upload or a reply would run with full rights. Close it and start it again normally.", "", "");
            return CheckLine.Make(Elevated, CheckLevel.Good, "TrackVice runs without administrator rights", "", "", "");
        }

        public static CheckLine PolicyLine(PcFacts f)
        {
            if (f.UpdatePolicy == true)
                return CheckLine.Make(Policy, CheckLevel.Good, "Update check: turned off by your organization", "DisableUpdateCheck = 1 under " + UpdateGate.PolicyKey + ". Get new versions another way.", "", "");
            return CheckLine.Make(Policy, CheckLevel.Unknown, "Update check: no policy", "TrackVice asks GitHub for the newest version. Administrators can turn that off with DisableUpdateCheck = 1 under " + UpdateGate.PolicyKey + ".", "", "");
        }

        public static CheckLine ReleaseLine(PcFacts f)
        {
            if (f.ReleaseKey)
                return CheckLine.Make(Release, CheckLevel.Good, "Updates of TrackVice, LogVice and PolicyVice are checked with the release key", "An update or download is used only with a valid signature on SHA256SUMS.txt. Fingerprint of the key in this build: " + (ReleaseSignature.Fingerprint() ?? "") + ". Compare it with the one in README.md and SECURITY.md.", "", "");
            return CheckLine.Make(Release, CheckLevel.Unknown, "This build has no release key",
                "Updates of TrackVice, and downloads of LogVice and PolicyVice, are verified by checksum only: with SHA256SUMS.txt from the same GitHub release. That shows a download is complete, not who made the release.", "", "");
        }

        public static string Headline(List<CheckLine> lines)
        {
            int fix = 0, check = 0;
            foreach (CheckLine l in lines) { if (l.Level == CheckLevel.Bad) fix++; if (l.Level == CheckLevel.Warn) check++; }
            if (fix == 0 && check == 0) return "This PC is set up safely for TrackVice.";
            if (fix > 0) return fix + (fix == 1 ? " thing needs" : " things need") + " fixing" + (check > 0 ? ", and " + check + " to check." : ".");
            return check + (check == 1 ? " thing" : " things") + " to check.";
        }

        // The lines as plain text, for Copy.
        public static string Text(List<CheckLine> lines)
        {
            System.Text.StringBuilder b = new System.Text.StringBuilder("TrackVice " + Program.Version + " security check of this PC\r\n");
            foreach (CheckLine l in lines) b.Append(LevelText(l.Level).PadRight(6)).Append(l.Title).Append(l.Detail.Length > 0 ? ": " + l.Detail : "").Append("\r\n");
            return Secrets.Mask(b.ToString());
        }
    }

    // The Intune sign-ins kept per customer in the settings of this Windows user: GraphToken|<customer> (encrypted) with
    // GraphScopes|, GraphAccount|, GraphClient|, GraphTenantOf| (the tenant it was asked for) and GraphTid| (the ID of the
    // tenant it is in, 3.1.2) beside it.
    public static class SavedSignIns
    {
        public const string Token = "GraphToken|";
        public static readonly string[] Parts = { "GraphToken|", "GraphScopes|", "GraphAccount|", "GraphClient|", "GraphTenantOf|", "GraphTid|" };

        // The customers with a kept sign-in, from the names of the values.
        public static List<string> Customers(IEnumerable<string> valueNames)
        {
            List<string> l = new List<string>();
            if (valueNames == null) return l;
            foreach (string n in valueNames)
                if (n != null && n.StartsWith(Token, StringComparison.Ordinal) && n.Length > Token.Length && !l.Contains(n.Substring(Token.Length))) l.Add(n.Substring(Token.Length));
            l.Sort(StringComparer.OrdinalIgnoreCase);
            return l;
        }

        // Every value that belongs to a kept sign-in, to delete for Sign out everywhere.
        public static List<string> Values(IEnumerable<string> valueNames)
        {
            List<string> l = new List<string>();
            if (valueNames == null) return l;
            foreach (string n in valueNames)
            {
                if (n == null) continue;
                foreach (string p in Parts)
                    if (n.StartsWith(p, StringComparison.Ordinal)) { l.Add(n); break; }
            }
            return l;
        }
    }

    // Reads the facts of this PC for the Security check. Each part that cannot be read is left empty, so its line says so.
    public static class PcProbe
    {
        public static PcFacts Read(string exePath, string dataFolder, string keyPath, IRegSource reg, IEnumerable<string> prefNames, bool storageSetUp, bool storageKeyKept, bool elevated)
        {
            PcFacts f = new PcFacts();
            f.Me = AclFacts.CurrentUserSid();
            f.ExePath = exePath ?? "";
            string dir = Path.GetDirectoryName(f.ExePath);
            if (!string.IsNullOrEmpty(dir)) f.ExeFolder = AclFacts.OfPath(dir, true);
            if (File.Exists(f.ExePath)) f.ExeFile = AclFacts.OfPath(f.ExePath, false);
            f.DataFolder = dataFolder ?? "";
            f.DataThere = Directory.Exists(f.DataFolder);
            if (f.DataThere) f.DataAces = AclFacts.OfPath(f.DataFolder, true);
            f.KeyPath = keyPath ?? "";
            f.KeyHead = Head(f.KeyPath);
            if (reg != null)
            {
                RegValue v = reg.Get(UpdateGate.PolicyKey, UpdateGate.PolicyValue);
                long? n = v == null ? null : ImeCodes.Parse(v.Data);
                if (n.HasValue) f.UpdatePolicy = n.Value == 1;
            }
            f.Elevated = elevated;
            f.ReleaseKey = ReleaseSignature.Configured;
            f.SignedIn = SavedSignIns.Customers(prefNames);
            if (prefNames != null) foreach (string p in prefNames) if (p == SignInKeeper.VaultToken) f.VaultSignedIn = true;
            f.StorageSetUp = storageSetUp;
            f.StorageKeyKept = storageKeyKept;
            return f;
        }

        static byte[] Head(string path)
        {
            try
            {
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
                using (FileStream s = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    byte[] b = new byte[PcSecurity.HeadBytes];
                    int n = 0, got;
                    while (n < b.Length && (got = s.Read(b, n, b.Length - n)) > 0) n += got;
                    if (n < b.Length) Array.Resize(ref b, n);
                    return b;
                }
            }
            catch (Exception) { return new byte[0]; }
        }

        // Lock to this Windows user, SYSTEM and the administrators, for the folder and what is in it. Rules from the
        // profile folder are no longer taken over.
        public static void LockFolder(string folder, string meSid)
        {
            if (string.IsNullOrEmpty(meSid)) throw new InvalidOperationException("Your Windows account could not be read, so the folder was not changed.");
            DirectorySecurity sec = new DirectorySecurity();
            sec.SetAccessRuleProtection(true, false);
            foreach (string sid in new string[] { meSid, AclFacts.SystemSid, AclFacts.AdminsSid })
                sec.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(sid), FileSystemRights.FullControl,
                    InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
            Directory.SetAccessControl(folder, sec);
        }
    }
}
