namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.IO;
    using System.Text;

    // Putting the agent in a task sequence through the SMS Provider: a package with TrackVice.exe, and two Run Command Line steps.
    // The site is behind ISmsSite, the files behind ITsFiles and ITsCopies, so tests can fake them.

    public sealed class SmsPackage
    {
        public string PackageId, Name, SourcePath, Version;
    }

    public sealed class SmsTaskSequence
    {
        public string PackageId, Name;
    }

    public sealed class SmsDpGroup
    {
        public string Id, Name;
        public int Members;
    }

    public sealed class SmsBootImage
    {
        public string PackageId, Name;
        // The identifiers of SMS_BootImagePackage.OptionalComponents.
        public List<long> Components = new List<long>();
    }

    // A Run Command Line step TrackVice makes or sets again.
    public sealed class TsStepSpec
    {
        public string Name, Description, CommandLine, PackageId, Environment;
        public bool ContinueOnError = true;
    }

    // One change to a task sequence. An update changes the step at Path. An insert puts a step in the list of the group at
    // Path (an empty path is the top), at Index.
    public sealed class TsEdit
    {
        public bool Insert;
        public int[] Path = new int[0];
        public int Index;
        public TsStepSpec Spec;
    }

    public interface ISmsSite
    {
        string Name { get; }
        List<SmsPackage> FindPackages(string name);
        List<SmsDpGroup> DistributionPointGroups();
        List<SmsTaskSequence> TaskSequences();
        // The Sequence XML of a task sequence package.
        string SequenceXml(string taskSequenceId);
        // The ID of the boot image the task sequence refers to, or null.
        string BootImageId(string taskSequenceId);
        SmsBootImage BootImage(string bootImageId);
        // Makes a package with a source folder and no program. Returns its package ID.
        string CreatePackage(string name, string description, string sourcePath);
        void AddToGroups(string packageId, List<string> groupIds);
        // Copies the latest source files to every distribution point of the package.
        void RefreshPackage(string packageId);
        // Sets the source folder of the package (SMS_Package.PkgSourcePath). The package ID stays.
        void SetPackageSource(string packageId, string sourcePath);
        void EditSequence(string taskSequenceId, List<TsEdit> edits);
        void RestoreSequence(string taskSequenceId, string xml);
    }

    public interface ITsFiles
    {
        // TrackVice.exe that is running.
        string RunningExe { get; }
        bool FolderExists(string folder);
        // The names of the files in a folder.
        List<string> FilesIn(string folder);
        void CopyExe(string exe, string folder);
        // Writes a small text file into the folder, over one that is there.
        void WriteText(string folder, string name, string text);
        // The version a TrackVice.exe says it is, or null.
        string VersionOf(string exe);
    }

    public sealed class TsCopy
    {
        public string Path, Xml;
        public DateTime Time;
    }

    public interface ITsCopies
    {
        // Keeps the XML and returns where. tag is "" for the copy made before a change.
        string Save(string taskSequenceId, string name, string xml, string tag, DateTime when);
        // The newest copy made before a change, or null.
        TsCopy Latest(string taskSequenceId);
        string Folder { get; }
    }

    public sealed class FileSys : ITsFiles
    {
        public const string ExeName = "TrackVice.exe";
        readonly string exe;

        // TrackVice.exe in a folder of the site's side, always written with backslashes.
        public static string ExeIn(string folder)
        {
            return folder.TrimEnd('\\', '/') + "\\" + ExeName;
        }

        public FileSys(string runningExe)
        {
            exe = runningExe;
        }

        public string RunningExe
        {
            get { return exe; }
        }

        public bool FolderExists(string folder)
        {
            try { return Directory.Exists(folder); }
            catch (Exception) { return false; }
        }

        public List<string> FilesIn(string folder)
        {
            List<string> l = new List<string>();
            foreach (string f in Directory.GetFileSystemEntries(folder)) l.Add(Path.GetFileName(f));
            return l;
        }

        public void CopyExe(string from, string folder)
        {
            File.Copy(from, Path.Combine(folder, ExeName), true);
        }

        public void WriteText(string folder, string name, string text)
        {
            File.WriteAllText(Path.Combine(folder, name), text, new UTF8Encoding(false));
        }

        public string VersionOf(string path)
        {
            try { return File.Exists(path) ? SemVer.OfFile(path) : null; }
            catch (Exception) { return null; }
        }
    }

    // The copies of task sequences, as files on this PC.
    public sealed class FolderCopies : ITsCopies
    {
        readonly string folder;
        public const string UndoTag = "before-undo";

        public FolderCopies(string path)
        {
            folder = path;
        }

        public string Folder
        {
            get { return folder; }
        }

        public static string DefaultFolder()
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TrackVice", "task-sequence-copies");
        }

        public string Save(string id, string name, string xml, string tag, DateTime when)
        {
            if (!TsReader.SafeId(id)) throw new ArgumentException("The ID is not one of the site.");
            Directory.CreateDirectory(folder);
            string file = id + "-" + when.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + (string.IsNullOrEmpty(tag) ? "" : "-" + tag) + ".xml";
            string path = Path.Combine(folder, file);
            File.WriteAllText(path, xml ?? "", new UTF8Encoding(false));
            return path;
        }

        public TsCopy Latest(string id)
        {
            if (!TsReader.SafeId(id) || !Directory.Exists(folder)) return null;
            string best = null;
            foreach (string f in Directory.GetFiles(folder, id + "-*.xml"))
            {
                string n = Path.GetFileNameWithoutExtension(f);
                if (n.EndsWith("-" + UndoTag, StringComparison.Ordinal)) continue;
                if (best == null || string.CompareOrdinal(n, Path.GetFileNameWithoutExtension(best)) > 0) best = f;
            }
            if (best == null) return null;
            TsCopy c = new TsCopy();
            c.Path = best;
            c.Xml = File.ReadAllText(best, Encoding.UTF8);
            string stamp = Path.GetFileNameWithoutExtension(best).Substring(id.Length + 1);
            DateTime t;
            c.Time = DateTime.TryParseExact(stamp, "yyyyMMdd-HHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out t) ? t : File.GetLastWriteTime(best);
            return c;
        }
    }

    // What the page shows when it has read the site.
    public sealed class TsAgentState
    {
        public SmsPackage Package;
        // The version of TrackVice.exe in the source folder of the package, or null.
        public string PackageVersion;
        public string RunningVersion;
        public List<SmsDpGroup> Groups = new List<SmsDpGroup>();
        public List<SmsTaskSequence> Sequences = new List<SmsTaskSequence>();

        public bool Older
        {
            get { return TsAgentPackage.IsOlder(PackageVersion, RunningVersion); }
        }
    }

    public sealed class TsResult
    {
        public bool Done;
        public string Text, PackageId, CopyPath;

        public TsResult(bool done, string text)
        {
            Done = done;
            Text = text;
        }
    }

    // Who the steps are for, and where their agent uploads: a customer code (Hosted storage, the customer's Azure or web
    // server) or a file share, which has no customer code and is named in the steps instead.
    public sealed class TsAgentTarget
    {
        public string Customer, Code, Share, Alert;
        // The site of a customer that is not in use. null: the SMS Provider saved on this PC, which is that of the
        // customer in use.
        public string SmsServer, SiteCode;

        // A customer can have a task sequence agent: its agents upload to a file share, or this PC has its customer code.
        public static bool CanHave(TrackVice.Customer c, bool hasCode)
        {
            if (c == null) return false;
            return hasCode || (!TrackVice.Customer.Blank(c.AgentLocation) && ShareStorage.KindOf(c.AgentLocation) == SharePathKind.Unc);
        }

        // The window opened for a customer: when it is not the one in use, its own SMS Provider, else the one its steps
        // were put on (recorded). Never the server of another customer: with neither, none.
        public void UseSiteOf(TrackVice.Customer c, bool inUse, string recorded)
        {
            SmsServer = null;
            SiteCode = null;
            if (c == null || inUse) return;
            bool own = !TrackVice.Customer.Blank(c.SccmServer);
            SmsServer = own ? c.SccmServer.Trim() : (recorded ?? "").Trim();
            SiteCode = own ? (c.SccmSite ?? "").Trim() : "";
        }

        // True when the window was opened for a customer that is not the one in use.
        public bool OtherCustomer
        {
            get { return SmsServer != null; }
        }

        // The source folder the window starts with. The folder saved on this PC is the one of the site of the customer in
        // use: it is never offered for the site of another customer, whose package would then be made in, and its
        // customer code written to, a folder of the customer in use. That customer's own folder (its record) is.
        public string StartSource(string savedOnThisPc, string recordedForCustomer)
        {
            string own = (recordedForCustomer ?? "").Trim();
            if (own.Length > 0) return own;
            return OtherCustomer ? "" : (savedOnThisPc ?? "").Trim();
        }

        // Whether a source folder that was used is saved as the folder of this PC: only that of the customer in use.
        public bool SavesSource
        {
            get { return !OtherCustomer; }
        }

        public string NoServerText
        {
            get { return "No SMS Provider is saved for " + Customer + ". Make it the customer in use, then set the server in Settings > SCCM / on-premises."; }
        }

        public static TsAgentTarget ForCode(string customer, string code)
        {
            TsAgentTarget t = new TsAgentTarget();
            t.Customer = customer;
            t.Code = code;
            return t;
        }

        public static TsAgentTarget ForShare(string customer, string share, string alert)
        {
            TsAgentTarget t = new TsAgentTarget();
            t.Customer = customer;
            t.Share = ShareStorage.Normalize(share);
            t.Alert = alert;
            return t;
        }

        // The target of a kept customer: its share when it uploads to one (it has no customer code), else its code.
        public static TsAgentTarget For(TrackVice.Customer c, string code)
        {
            if (c == null) return null;
            if (!TrackVice.Customer.Blank(c.AgentLocation) && ShareStorage.KindOf(c.AgentLocation) == SharePathKind.Unc) return ForShare(c.Name, c.AgentLocation, null);
            return ForCode(c.Name, code);
        }

        public bool IsShare
        {
            get { return !string.IsNullOrEmpty(Share); }
        }

        // For the top of the window: which customer, and where its devices upload.
        public string Destination
        {
            get
            {
                string who = string.IsNullOrEmpty(Customer) ? "No customer" : Customer;
                if (IsShare) return who + ", file share " + Share;
                return who + (string.IsNullOrEmpty(Code) ? ", no customer code yet" : ", with its customer code");
            }
        }

        // Why the steps cannot be made for this target, or null.
        public string Problem
        {
            get
            {
                if (IsShare)
                {
                    if (ShareStorage.KindOf(Share) != SharePathKind.Unc) return "The share of " + (Customer ?? "this customer") + " is not a \\\\server\\share path, so devices cannot reach it: " + Share;
                    foreach (char c in Share) if (c < 0x20 || c > 0x7E || c == '"') return "The share path has a character a command line cannot hold safely: " + Share;
                    return null;
                }
                if (string.IsNullOrEmpty(Code)) return "Set up a customer makes the customer code the steps need. A customer that uploads to a file share needs none: choose it in Settings > Customers.";
                return TsAgentPackage.SafeCode(Code) ? null : TsAgentPackage.BadCode;
            }
        }

        // The command line of the steps. codeFile: the code is in a file in the package.
        public string Command(bool codeFile)
        {
            if (IsShare) return ShareStorage.TaskSequenceCommand(Share, Alert);
            return codeFile ? TsAgentPackage.CommandLineFromFile(Code) : TsAgentPackage.CommandLine(Code);
        }
    }

    // What the command palette and the window say about the task sequence agent.
    public static class TsAgentWords
    {
        // One name for the window everywhere: its title, the menus (with an ellipsis) and Ctrl+K.
        public const string Title = "Agent in a task sequence";
        // Hidden search words for Ctrl+K: the names the window had before 3.1.5 still find it.
        public const string Keywords = "sccm package task sequence agent update osd add the agent to a task sequence update the sccm package";
        public const string Menu = "Agent in a task sequence\u2026";
        public const string OlderNote = "Devices started by a task sequence use the older one until the package is updated.";
        public const string Next = "Devices get it at their next task sequence. The steps in the task sequence stay as they are.";

        public static string Older(string inPackage, string running)
        {
            return "The package has TrackVice " + inPackage + ". This PC runs " + running + ".";
        }
    }

    public static class TsAgentPackage
    {
        public const string Name = "TrackVice agent";
        public const string StepWinPE = "TrackVice agent (WinPE)", StepWindows = "TrackVice agent (Windows)";
        public const string Description = "TrackVice.exe for the agent in task sequences. It has no program. Made by TrackVice.";
        public const long NetFx = 14;

        public static string CommandLine(string code)
        {
            return FileSys.ExeName + " /agent-start /customer \"" + code + "\"";
        }

        // The command line with the code in the package: smsts.log, which every user of the device can read, shows only the
        // name of the file. Needs a TrackVice.exe in the package that knows /customer-file; older ones only take /customer.
        // Where the code can be read in each place, for the page, the question and the docs.
        public const string ExposureText = "Devices read the code from their task sequence cache, which only SYSTEM and administrators can open, so it is not in smsts.log. "
            + "Anyone who may download package content from a distribution point can read it too: the network access account, and anyone on the network when anonymous connections are allowed. "
            + "Keep it in the package when the distribution points use HTTPS or Enhanced HTTP without anonymous access. Otherwise the command line may be the smaller risk: every user of a device can read it in smsts.log.";

        public static string CommandLineFromFile(string code)
        {
            return FileSys.ExeName + " /agent-start /customer-file " + CodeFileName(code);
        }

        // The file of a customer code in the package: one per code, so task sequences of two customers can share the package.
        public static string CodeFileName(string code)
        {
            using (System.Security.Cryptography.SHA256 h = System.Security.Cryptography.SHA256.Create())
            {
                byte[] d = h.ComputeHash(Encoding.UTF8.GetBytes(code ?? ""));
                StringBuilder b = new StringBuilder("TrackVice-");
                for (int i = 0; i < 4; i++) b.Append(d[i].ToString("x2", CultureInfo.InvariantCulture));
                return b.Append(".customer").ToString();
            }
        }

        // The command line runs as SYSTEM on every device of the task sequence, so only the characters of a customer code
        // go into it: a quote or a space would end the value and start another argument.
        public static bool SafeCode(string code)
        {
            if (code == null || code.Length <= CustomerCode.Prefix.Length || code.Length > 16384 || !code.StartsWith(CustomerCode.Prefix, StringComparison.Ordinal)) return false;
            for (int i = CustomerCode.Prefix.Length; i < code.Length; i++)
            {
                char c = code[i];
                bool ok = (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '-' || c == '_' || c == '+' || c == '/' || c == '=';
                if (!ok) return false;
            }
            return true;
        }

        public const string BadCode = "This customer code has characters a customer code never has, so it is not put in a command line. Copy it again from TrackVice > Settings > Customers > Customer code.";

        // The package holds an older TrackVice.exe than the one that runs.
        public static bool IsOlder(string inPackage, string running)
        {
            return SemVer.IsValid(inPackage) && SemVer.IsValid(running) && SemVer.Compare(inPackage, running) < 0;
        }

        // The version in the package when it is older than the running one, else null. Reads only the file in its source folder.
        public static string OlderVersion(string sourceFolder, ITsFiles files, string running)
        {
            if (string.IsNullOrEmpty(sourceFolder) || files == null) return null;
            string v = files.VersionOf(FileSys.ExeIn(sourceFolder));
            return IsOlder(v, running) ? v : null;
        }

        // A short, plain reason for a failed step, naming what is missing when that can be told.
        public static string Why(Exception ex, string doing)
        {
            string m = ex.Message.Trim();
            if (ex is UnauthorizedAccessException) return "TrackVice could not " + doing + ": no write access to the source folder. The account that runs TrackVice needs write access to the share. (" + m + ")";
            if (ex is IOException) return "TrackVice could not " + doing + ": " + m;
            string low = m.ToLowerInvariant();
            if (low.Contains("denied") || low.Contains("0x80041003"))
                return "TrackVice could not " + doing + ": the account that runs TrackVice lacks a right on the site. It needs a role that can edit task sequences and packages and distribute content, such as Operating System Deployment Manager or Full Administrator. (" + m + ")";
            return "TrackVice could not " + doing + ": " + m;
        }
    }

    // What to change in a task sequence, worked out from its XML.
    public sealed class TsAgentPlan
    {
        public readonly List<string> Lines = new List<string>();
        public readonly List<string> Problems = new List<string>();
        public readonly List<TsEdit> Edits = new List<TsEdit>();
        // Steps made by hand that start the agent.
        public int HandMade;

        // A Run Command Line step that starts the agent.
        public static bool IsAgentStep(TsNode n)
        {
            if (n == null || n.IsGroup || n.Type.IndexOf("RunCommandLine", StringComparison.OrdinalIgnoreCase) < 0) return false;
            return n.Name.StartsWith(TsAgentPackage.Name, StringComparison.OrdinalIgnoreCase)
                || (n.Action.IndexOf("/agent-start", StringComparison.OrdinalIgnoreCase) >= 0 && n.Action.IndexOf(FileSys.ExeName, StringComparison.OrdinalIgnoreCase) >= 0);
        }

        static bool IsPartition(TsNode n)
        {
            return !n.IsGroup && (n.Type.EndsWith("PartitionDiskAction", StringComparison.OrdinalIgnoreCase)
                || n.Name.IndexOf("Partition Disk", StringComparison.OrdinalIgnoreCase) >= 0);
        }

        static bool IsSetup(TsNode n)
        {
            return !n.IsGroup && (n.Type.EndsWith("SetupWindowsAndSMSAction", StringComparison.OrdinalIgnoreCase)
                || n.Name.IndexOf("Setup Windows and Configuration Manager", StringComparison.OrdinalIgnoreCase) >= 0
                || n.Name.IndexOf("Setup Windows and ConfigMgr", StringComparison.OrdinalIgnoreCase) >= 0);
        }

        static TsNode Last(TsSequence s, Predicate<TsNode> p)
        {
            TsNode hit = null;
            foreach (TsNode n in s.All) if (p(n)) hit = n;
            return hit;
        }

        public const string CodeInCommandLine = "The customer code is in the command line of the steps, and so in smsts.log, which users of the device can read. Update the package to keep it out: the steps then name the file with the code in the package.";

        public static TsAgentPlan Make(TsSequence seq, string packageId, string code)
        {
            return Make(seq, packageId, code, false);
        }

        public const string CodeInCommandLineChosen = "The customer code is in the command line of the steps, as chosen: smsts.log shows it to users of the devices.";

        // codeInPackage: the package holds the customer code file and a TrackVice.exe that reads it.
        public static TsAgentPlan Make(TsSequence seq, string packageId, string code, bool codeInPackage)
        {
            return Make(seq, packageId, code, codeInPackage, true);
        }

        // useFile false: the administrator chose the code in the command line (the package content can be read on the
        // network, see TsAgentPackage.ExposureText): steps that read the file are set back to the command line.
        public static TsAgentPlan Make(TsSequence seq, string packageId, string code, bool codeInPackage, bool useFile)
        {
            return Make(seq, packageId, code, codeInPackage, useFile, false);
        }

        public static TsAgentPlan Make(TsSequence seq, string packageId, string code, bool codeInPackage, bool useFile, bool replaceHandMade)
        {
            codeInPackage = codeInPackage && useFile;
            string fromFile = TsAgentPackage.CommandLineFromFile(code);
            string cmd = codeInPackage ? fromFile : TsAgentPackage.CommandLine(code);
            // While the file is the choice, a step that already reads it is never put back to the code in the command line.
            string alsoCurrent = useFile ? fromFile : null;
            return Make(seq, packageId, cmd, alsoCurrent, replaceHandMade, !useFile ? CodeInCommandLineChosen : !codeInPackage ? CodeInCommandLine : null);
        }

        public const string ShareLine = "The steps name the file share. Nothing secret goes into the package or the command line.";

        // For a customer that uploads to a file share: the steps start the agent with /upload and the share.
        public static TsAgentPlan ForTarget(TsSequence seq, string packageId, TsAgentTarget target, bool codeInPackage, bool useFile, bool replaceHandMade)
        {
            if (target != null && target.IsShare) return Make(seq, packageId, target.Command(false), null, replaceHandMade, ShareLine);
            return Make(seq, packageId, target != null ? target.Code : null, codeInPackage, useFile, replaceHandMade);
        }

        // The plan for a command line. A step someone made by hand that starts the agent where one of the two steps would
        // go is never joined by a second one (the agent would start twice): it is left, or with replaceHandMade it is set
        // to the step TrackVice makes.
        public static TsAgentPlan Make(TsSequence seq, string packageId, string cmd, string alsoCurrent, bool replaceHandMade, string note)
        {
            TsAgentPlan p = new TsAgentPlan();
            TsNode setup = Last(seq, IsSetup);
            List<TsNode> handMade = new List<TsNode>();
            foreach (TsNode n in seq.All)
                if (IsAgentStep(n) && !string.Equals(n.Name, TsAgentPackage.StepWinPE, StringComparison.OrdinalIgnoreCase) && !string.Equals(n.Name, TsAgentPackage.StepWindows, StringComparison.OrdinalIgnoreCase)) handMade.Add(n);
            List<TsNode> used = new List<TsNode>();
            TsNode pe = null, os = null;
            foreach (TsNode n in handMade)
            {
                bool before = setup == null || n.Index < setup.Index;
                if (before && pe == null) pe = n;
                else if (!before && os == null) os = n;
            }
            Role(p, seq, packageId, cmd, alsoCurrent, TsAgentPackage.StepWinPE, "WinPE", "Starts the agent in Windows PE.", Last(seq, IsPartition), "Partition Disk", pe, replaceHandMade, used);
            Role(p, seq, packageId, cmd, alsoCurrent, TsAgentPackage.StepWindows, "FullOS", "Starts the agent again in Windows, after the restart that ended it in Windows PE.", setup, "Setup Windows and ConfigMgr", os, replaceHandMade, used);
            if (note != null) p.Lines.Add(note);
            foreach (TsNode n in handMade)
            {
                if (used.Contains(n)) continue;
                p.Lines.Add("The step " + n.Name + " also starts the agent. It is left as it is.");
            }
            p.HandMade = handMade.Count;
            // Updates first, then inserts from the last place to the first, so a place does not move before it is used.
            p.Edits.Sort(delegate (TsEdit a, TsEdit b)
            {
                if (a.Insert != b.Insert) return a.Insert ? 1 : -1;
                if (!a.Insert) return 0;
                return -ComparePlace(a, b);
            });
            return p;
        }

        static int ComparePlace(TsEdit a, TsEdit b)
        {
            List<int> x = new List<int>(a.Path), y = new List<int>(b.Path);
            x.Add(a.Index);
            y.Add(b.Index);
            for (int i = 0; i < Math.Min(x.Count, y.Count); i++) if (x[i] != y[i]) return x[i].CompareTo(y[i]);
            return x.Count.CompareTo(y.Count);
        }

        static void Role(TsAgentPlan p, TsSequence seq, string pkg, string cmd, string alsoCurrent, string name, string env, string why, TsNode anchor, string anchorName, TsNode handMade, bool replace, List<TsNode> used)
        {
            TsStepSpec spec = new TsStepSpec();
            spec.Name = name;
            spec.Description = why + " Added by TrackVice.";
            spec.CommandLine = cmd;
            spec.PackageId = pkg;
            spec.Environment = env;
            TsNode have = null;
            foreach (TsNode n in seq.All) if (!n.IsGroup && string.Equals(n.Name, name, StringComparison.OrdinalIgnoreCase)) { have = n; break; }
            if (have != null)
            {
                bool same = have.Action.IndexOf(cmd, StringComparison.Ordinal) >= 0 || (alsoCurrent != null && have.Action.IndexOf(alsoCurrent, StringComparison.Ordinal) >= 0);
                bool current = same && have.Action.IndexOf(pkg, StringComparison.OrdinalIgnoreCase) >= 0 && have.ContinueOnError && !have.Disabled;
                if (current) { p.Lines.Add("The step " + name + " is there with this package and command line. Nothing to change."); return; }
                TsEdit u = new TsEdit();
                u.Path = have.Path();
                u.Spec = spec;
                p.Edits.Add(u);
                p.Lines.Add("Set the step " + name + " again: the package " + pkg + ", the command line, Continue on error on, and enabled.");
                return;
            }
            if (handMade != null)
            {
                used.Add(handMade);
                if (!replace)
                {
                    p.Lines.Add("The step " + handMade.Name + " was made by hand and already starts the agent here, so no second step " + name + " is added. Replace hand-made steps sets it to the step TrackVice makes.");
                    return;
                }
                TsEdit r = new TsEdit();
                r.Path = handMade.Path();
                r.Spec = spec;
                p.Edits.Add(r);
                p.Lines.Add("Replace the hand-made step " + handMade.Name + " with the step " + name + ": the package " + pkg + ", the command line, Continue on error on, and enabled.");
                return;
            }
            if (anchor == null)
            {
                p.Problems.Add("The step " + name + " is not added: the task sequence has no " + anchorName + " step to put it after. Add it by hand where it should run.");
                return;
            }
            int[] path = anchor.Path();
            TsEdit e = new TsEdit();
            e.Insert = true;
            e.Path = new int[path.Length - 1];
            Array.Copy(path, e.Path, e.Path.Length);
            e.Index = path[path.Length - 1] + 1;
            e.Spec = spec;
            p.Edits.Add(e);
            p.Lines.Add("Add the step " + name + " after " + anchor.Name + (anchor.GroupName != null ? " in the group " + anchor.GroupName : "") + ", with the package " + pkg + ", Continue on error on.");
        }

        public string Text()
        {
            StringBuilder b = new StringBuilder();
            foreach (string l in Lines) b.Append(l).Append("\n");
            foreach (string l in Problems) b.Append(l).Append("\n");
            return b.ToString().TrimEnd('\n');
        }
    }

    // The steps of the page. Nothing is changed on the site before the confirm function says yes.
    public sealed class TsAgentSetup
    {
        readonly ISmsSite site;
        readonly ITsFiles files;
        readonly ITsCopies copies;
        readonly string running;
        readonly Func<string, bool> confirm;
        public Func<DateTime> Now = delegate { return DateTime.Now; };
        // The customer code in a file in the package (the default) or in the command line of the steps: ExposureText.
        public bool UseCodeFile = true;
        // A step made by hand that starts the agent is set to the step TrackVice makes, instead of left alone.
        public bool ReplaceHandMade;

        public TsAgentSetup(ISmsSite site, ITsFiles files, ITsCopies copies, string runningVersion, Func<string, bool> confirm)
        {
            this.site = site;
            this.files = files;
            this.copies = copies;
            running = runningVersion;
            this.confirm = confirm;
        }

        public ISmsSite Site
        {
            get { return site; }
        }

        public ITsCopies Copies
        {
            get { return copies; }
        }

        // Connects to the SMS Provider of a server and makes the setup for it: the one way both the task sequence window
        // and Set up a customer connect. The server must have been confirmed before (SccmTrust): SccmWmi refuses another.
        // exe is the TrackVice.exe that runs, which goes into the package.
        public static TsAgentSetup ConnectWmi(string server, string siteCode, string exe, string version, Func<string, bool> confirm, bool useCodeFile)
        {
            string p = SccmServerName.Problem(server);
            if (p != null) throw new SetupException(p);
            SccmWmi w = new SccmWmi(server, siteCode ?? "");
            Exception err;
            if (!Guard.Run(delegate { w.Connect(); }, TimeSpan.FromSeconds(45), out err)) throw new TimeoutException(SccmServerName.Normalize(server) + " did not answer within 45 seconds.");
            if (err != null) throw err;
            TsAgentSetup s = new TsAgentSetup(new SmsSiteWmi(w), new FileSys(exe), new FolderCopies(FolderCopies.DefaultFolder()), version, confirm);
            s.UseCodeFile = useCodeFile;
            return s;
        }

        public TsAgentState Read(string rememberedSource)
        {
            TsAgentState s = new TsAgentState();
            s.RunningVersion = running;
            List<SmsPackage> found = site.FindPackages(TsAgentPackage.Name);
            if (found.Count > 0) s.Package = found[0];
            string src = s.Package != null && !string.IsNullOrEmpty(s.Package.SourcePath) ? s.Package.SourcePath : rememberedSource;
            if (s.Package != null && !string.IsNullOrEmpty(src)) s.PackageVersion = files.VersionOf(FileSys.ExeIn(src));
            s.Groups = site.DistributionPointGroups();
            s.Sequences = site.TaskSequences();
            s.Sequences.Sort(delegate (SmsTaskSequence a, SmsTaskSequence b) { return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase); });
            return s;
        }

        // The part of the page about the boot image: whether it has WinPE-NetFx, and how to add it. TrackVice does not change boot images.
        public string BootImageText(string taskSequenceId)
        {
            string id = site.BootImageId(taskSequenceId);
            if (string.IsNullOrEmpty(id)) return "This task sequence does not name a boot image, so TrackVice cannot say whether Windows PE has WinPE-NetFx. Look at the boot image the devices start from.";
            SmsBootImage bi = site.BootImage(id);
            if (bi == null) return "The boot image " + id + " could not be read.";
            if (bi.Components.Contains(TsAgentPackage.NetFx)) return "The boot image " + bi.Name + " has WinPE-NetFx. The agent runs in Windows PE and in Windows.";
            return "The boot image " + bi.Name + " does not have WinPE-NetFx. Add it in the console: Software Library > Operating Systems > Boot Images, the properties of the image, Optional Components. Then update its distribution points. Until then the agent runs only in Windows. TrackVice does not change boot images.";
        }

        public static string CheckSource(string folder)
        {
            string f = (folder ?? "").Trim();
            if (f.Length == 0) return "Enter the source folder first: a share the site server can read, such as \\\\cm01.contoso.com\\Sources\\TrackVice.";
            if (!f.StartsWith("\\\\", StringComparison.Ordinal)) return "The source folder must be a network share that starts with \\\\, so the site server can reach it.";
            // \\?\ and \\.\ name a path on this PC, not a share: a package on the site must not point the copy at a local folder.
            if (f.StartsWith("\\\\?", StringComparison.Ordinal) || f.StartsWith("\\\\.\\", StringComparison.Ordinal) || f.IndexOf('"') >= 0)
                return "The source folder must be a network share, \\\\server\\share\\folder. " + f + " is not one.";
            return null;
        }

        // The text of what making or updating the package does, for the question and for the page.
        public string PackageText(TsAgentState st, string source, List<SmsDpGroup> groups)
        {
            return PackageText(st, source, groups, (string)null);
        }

        // With code: also the file of the customer code that goes next to TrackVice.exe.
        public string PackageText(TsAgentState st, string source, List<SmsDpGroup> groups, string code)
        {
            return PackageText(st, source, groups, TsAgentTarget.ForCode(null, code));
        }

        // What making or updating the package does for this target, including whether a customer code file is written
        // and, when it is not, why.
        public string PackageText(TsAgentState st, string source, List<SmsDpGroup> groups, TsAgentTarget target)
        {
            string t = PackageTextCore(st, source, groups);
            string folder = st.Package != null && !string.IsNullOrEmpty(st.Package.SourcePath) ? st.Package.SourcePath : (source ?? "").Trim();
            string warn = target != null && target.IsShare ? UploadsInSource(folder, null, target.Share) : null;
            if (warn != null) t += "\n" + warn;
            return t + "\n" + CodeFileLine(target);
        }

        // Whether the package gets a customer code file, in one plain sentence.
        public string CodeFileLine(TsAgentTarget target)
        {
            string code = target != null ? target.Code : null;
            if (target != null && target.IsShare) return "Nothing secret is written to the package: the steps name the file share.";
            if (code == null) return "No customer code file is written: this customer has no customer code yet.";
            if (!TsAgentPackage.SafeCode(code)) return "No customer code file is written: the customer code has characters a customer code never has.";
            if (!UseCodeFile) return "No customer code file is written: the code is in the command line of the steps, as chosen.";
            return "Write the customer code to " + TsAgentPackage.CodeFileName(code) + " next to it, so the steps name that file instead of showing the code in smsts.log.";
        }

        // A source folder in the upload share, or one that holds its sessions or logs folders, would put the devices'
        // uploads in the package and send them to every distribution point; and devices may add files anywhere in the
        // upload share, so they could add files to the package. Null when the folder is apart from it.
        public static string UploadsInSource(string folder, List<string> entries, string uploadShare)
        {
            string f = ShareStorage.Normalize(folder);
            if (f.Length == 0) return null;
            string share = ShareStorage.Normalize(uploadShare);
            bool inShare = share.Length > 0 && (string.Equals(f, share, StringComparison.OrdinalIgnoreCase) || f.StartsWith(share + "\\", StringComparison.OrdinalIgnoreCase));
            bool holds = false;
            if (entries != null)
                foreach (string n in entries)
                    if (string.Equals(n, ShareStorage.SessionsFolder, StringComparison.OrdinalIgnoreCase) || string.Equals(n, ShareStorage.LogsFolder, StringComparison.OrdinalIgnoreCase)) holds = true;
            if (!inShare && !holds) return null;
            return "Warning: " + f + (inShare ? " is in the upload share " + share : " holds a sessions or logs folder") + ". The devices' uploads would be in the package and sent to every distribution point, and devices may add files there. Use a folder of its own outside the upload share, such as \\\\server\\Sources\\TrackVice.";
        }

        string PackageTextCore(TsAgentState st, string source, List<SmsDpGroup> groups)
        {
            StringBuilder b = new StringBuilder();
            string exe = files.RunningExe;
            if (st.Package == null)
            {
                b.Append("Copy TrackVice ").Append(running).Append(" from this PC to ").Append(source).Append(" as ").Append(FileSys.ExeName).Append(".\n");
                b.Append("Make the package ").Append(TsAgentPackage.Name).Append(" on ").Append(site.Name).Append(" with that folder as its source. It has no program.\n");
            }
            else
            {
                b.Append("Copy TrackVice ").Append(running).Append(" to ").Append(st.Package.SourcePath).Append(" as ").Append(FileSys.ExeName).Append(st.PackageVersion != null ? ", over " + st.PackageVersion : "").Append(".\n");
                b.Append("Update the content of the package ").Append(st.Package.PackageId).Append(" on every distribution point it is on.\n");
            }
            if (groups.Count > 0)
            {
                List<string> names = new List<string>();
                foreach (SmsDpGroup g in groups) names.Add(g.Name);
                b.Append("Add the package to the distribution point groups: ").Append(string.Join(", ", names.ToArray())).Append(".\n");
            }
            else if (st.Package == null) b.Append("It is not distributed: no distribution point group is ticked.\n");
            return b.ToString().TrimEnd('\n');
        }

        // Makes the package, or updates its content when it is there. Asks first, and changes nothing when the answer is no.
        public TsResult MakePackage(TsAgentState st, string source, List<SmsDpGroup> groups)
        {
            return MakePackage(st, source, groups, (string)null);
        }

        // code: the customer code of the steps, written next to TrackVice.exe so the steps can name the file instead of the code.
        public TsResult MakePackage(TsAgentState st, string source, List<SmsDpGroup> groups, string code)
        {
            return MakePackage(st, source, groups, TsAgentTarget.ForCode(null, code));
        }

        public TsResult MakePackage(TsAgentState st, string source, List<SmsDpGroup> groups, TsAgentTarget target)
        {
            if (target == null) target = new TsAgentTarget();
            string code = target.IsShare ? null : target.Code;
            if (!UseCodeFile || (code != null && !TsAgentPackage.SafeCode(code))) code = null;
            string folder = st.Package != null && !string.IsNullOrEmpty(st.Package.SourcePath) ? st.Package.SourcePath : (source ?? "").Trim();
            string bad = CheckSource(folder);
            if (bad != null) return new TsResult(false, bad);
            if (!files.FolderExists(folder)) return new TsResult(false, "TrackVice cannot open " + folder + " from this PC.");
            string exe = files.RunningExe;
            if (string.IsNullOrEmpty(exe)) return new TsResult(false, "TrackVice cannot find its own file to copy.");
            StringBuilder q = new StringBuilder(PackageText(st, folder, groups, target));
            q.Append(OthersText(folder, code, target));
            q.Append("\n\nNothing else is changed.");
            if (!confirm(q.ToString())) return new TsResult(false, "Nothing was changed.");
            string step = "copy TrackVice.exe to " + folder;
            try
            {
                files.CopyExe(exe, folder);
                if (code != null)
                {
                    step = "write the customer code to " + folder;
                    files.WriteText(folder, TsAgentPackage.CodeFileName(code), code + "\r\n");
                }
                string id;
                if (st.Package == null)
                {
                    step = "make the package";
                    id = site.CreatePackage(TsAgentPackage.Name, TsAgentPackage.Description, folder);
                }
                else
                {
                    step = "update the content of the package " + st.Package.PackageId;
                    id = st.Package.PackageId;
                    site.RefreshPackage(id);
                }
                if (groups.Count > 0)
                {
                    step = "add the package to the distribution point groups";
                    List<string> ids = new List<string>();
                    foreach (SmsDpGroup g in groups) ids.Add(g.Id);
                    site.AddToGroups(id, ids);
                }
                TsResult r = new TsResult(true, st.Package == null ? "The package " + TsAgentPackage.Name + " (" + id + ") is made with TrackVice " + running + "." : "The package " + id + " has TrackVice " + running + " and is being sent to its distribution points.");
                r.PackageId = id;
                return r;
            }
            catch (Exception ex) { return new TsResult(false, TsAgentPackage.Why(ex, step)); }
        }

        // The other files and folders in the source folder, which go into the package too; and a warning when the
        // devices' uploads are there.
        string OthersText(string folder, string code, TsAgentTarget target)
        {
            StringBuilder q = new StringBuilder();
            try
            {
                List<string> all = files.FilesIn(folder);
                string warn = UploadsInSource(folder, all, target != null ? target.Share : null);
                if (warn != null && (target == null || !target.IsShare || UploadsInSource(folder, null, target.Share) == null)) q.Append("\n").Append(warn);
                List<string> others = new List<string>(all);
                others.RemoveAll(delegate (string n) { return string.Equals(n, FileSys.ExeName, StringComparison.OrdinalIgnoreCase) || (code != null && string.Equals(n, TsAgentPackage.CodeFileName(code), StringComparison.OrdinalIgnoreCase)); });
                if (others.Count > 0)
                {
                    List<string> names = others.GetRange(0, Math.Min(5, others.Count));
                    q.Append("\n\nThe folder also holds ").Append(OthersCount(others.Count)).Append(": ").Append(string.Join(", ", names.ToArray())).Append(others.Count > names.Count ? " and " + (others.Count - names.Count) + " more" : "")
                        .Append(others.Count == 1 ? ". It is in the package too." : ". They are in the package too.");
                }
            }
            catch (Exception) { }
            return q.ToString();
        }

        public static string OthersCount(int n)
        {
            return n == 1 ? "1 other file or folder" : n.ToString(CultureInfo.InvariantCulture) + " other files or folders";
        }

        // Sets another source folder for the package that is there, after a confirm: TrackVice.exe (and the customer code
        // file) are copied there first, then the site gets the new folder and sends the content again. The package ID
        // stays, so the steps that name it keep working. The old folder is left as it is.
        public TsResult ChangeSource(TsAgentState st, string newFolder, TsAgentTarget target)
        {
            if (st == null || st.Package == null) return new TsResult(false, "There is no package yet: making it sets its source folder.");
            if (target == null) target = new TsAgentTarget();
            string folder = ShareStorage.Normalize(newFolder);
            string bad = CheckSource(folder);
            if (bad != null) return new TsResult(false, bad);
            if (string.Equals(folder, ShareStorage.Normalize(st.Package.SourcePath), StringComparison.OrdinalIgnoreCase)) return new TsResult(false, "That is the source folder the package has. Nothing was changed.");
            if (!files.FolderExists(folder)) return new TsResult(false, "TrackVice cannot open " + folder + " from this PC.");
            string exe = files.RunningExe;
            if (string.IsNullOrEmpty(exe)) return new TsResult(false, "TrackVice cannot find its own file to copy.");
            string code = target.IsShare ? null : target.Code;
            if (!UseCodeFile || (code != null && !TsAgentPackage.SafeCode(code))) code = null;
            StringBuilder q = new StringBuilder();
            q.Append("Set the source folder of the package ").Append(st.Package.PackageId).Append(" on ").Append(site.Name).Append(" from ").Append(st.Package.SourcePath).Append(" to ").Append(folder).Append(".\n");
            q.Append("Copy TrackVice ").Append(running).Append(" there as ").Append(FileSys.ExeName).Append(".\n");
            q.Append(CodeFileLine(target)).Append("\n");
            q.Append("Update the content of the package on every distribution point it is on. The package ID ").Append(st.Package.PackageId).Append(" stays, so the steps that use it keep working. The files in ").Append(st.Package.SourcePath).Append(" are left as they are.");
            q.Append(OthersText(folder, code, target));
            q.Append("\n\nNothing else is changed.");
            if (!confirm(q.ToString())) return new TsResult(false, "Nothing was changed.");
            string step = "copy TrackVice.exe to " + folder;
            try
            {
                files.CopyExe(exe, folder);
                if (code != null)
                {
                    step = "write the customer code to " + folder;
                    files.WriteText(folder, TsAgentPackage.CodeFileName(code), code + "\r\n");
                }
                step = "set the source folder of the package " + st.Package.PackageId;
                site.SetPackageSource(st.Package.PackageId, folder);
                step = "update the content of the package " + st.Package.PackageId;
                site.RefreshPackage(st.Package.PackageId);
            }
            catch (Exception ex) { return new TsResult(false, TsAgentPackage.Why(ex, step)); }
            TsResult r = new TsResult(true, "The package " + st.Package.PackageId + " now has its files in " + folder + " and is being sent to its distribution points.");
            r.PackageId = st.Package.PackageId;
            return r;
        }

        // The steps that will be added or set, for the page and the question.
        public TsAgentPlan PlanSteps(string taskSequenceId, string packageId, TsAgentTarget target)
        {
            string code = target != null && !target.IsShare ? target.Code : null;
            return TsAgentPlan.ForTarget(TsSequence.Parse(site.SequenceXml(taskSequenceId)), packageId, target, code != null && CodeInPackage(packageId, code), UseCodeFile, ReplaceHandMade);
        }

        public TsAgentPlan PlanSteps(string taskSequenceId, string packageId, string code)
        {
            return TsAgentPlan.Make(TsSequence.Parse(site.SequenceXml(taskSequenceId)), packageId, code, CodeInPackage(packageId, code), UseCodeFile, ReplaceHandMade);
        }

        // Whether the package holds the file with this customer code and a TrackVice.exe that reads it: this version or later.
        public bool CodeInPackage(string packageId, string code)
        {
            if (string.IsNullOrEmpty(packageId) || !TsAgentPackage.SafeCode(code)) return false;
            try
            {
                foreach (SmsPackage pk in site.FindPackages(TsAgentPackage.Name))
                {
                    if (!string.Equals(pk.PackageId, packageId, StringComparison.OrdinalIgnoreCase) || string.IsNullOrEmpty(pk.SourcePath)) continue;
                    string v = files.VersionOf(FileSys.ExeIn(pk.SourcePath));
                    if (!SemVer.IsValid(v) || !SemVer.IsValid(running) || SemVer.Compare(v, running) < 0) return false;
                    string want = TsAgentPackage.CodeFileName(code);
                    foreach (string n in files.FilesIn(pk.SourcePath)) if (string.Equals(n, want, StringComparison.OrdinalIgnoreCase)) return true;
                    return false;
                }
            }
            catch (Exception) { }
            return false;
        }

        // Adds the two steps, or sets them again when they are there. Keeps a copy of the task sequence first.
        public TsResult AddSteps(string taskSequenceId, string taskSequenceName, string packageId, string code)
        {
            return AddSteps(taskSequenceId, taskSequenceName, packageId, TsAgentTarget.ForCode(null, code));
        }

        // For a customer code or a file share (TsAgentTarget): the same plan, confirm, copy and undo.
        public TsResult AddSteps(string taskSequenceId, string taskSequenceName, string packageId, TsAgentTarget target)
        {
            if (target == null) target = new TsAgentTarget();
            string problem = target.Problem;
            if (problem != null) return new TsResult(false, problem);
            string code = target.IsShare ? null : target.Code;
            if (string.IsNullOrEmpty(packageId)) return new TsResult(false, "Make the package first: the steps run TrackVice.exe from it.");
            string xml, step = "read the task sequence";
            TsAgentPlan plan;
            try
            {
                xml = site.SequenceXml(taskSequenceId);
                plan = TsAgentPlan.ForTarget(TsSequence.Parse(xml), packageId, target, code != null && CodeInPackage(packageId, code), UseCodeFile, ReplaceHandMade);
            }
            catch (FormatException ex) { return new TsResult(false, "TrackVice could not " + step + ": " + ex.Message); }
            catch (Exception ex) { return new TsResult(false, TsAgentPackage.Why(ex, step)); }
            if (plan.Edits.Count == 0) return new TsResult(true, plan.Lines.Count > 0 ? plan.Text() : "There is nothing to change.");
            string q = "In the task sequence " + taskSequenceName + " on " + site.Name + ":\n\n" + plan.Text()
                + "\n\nTrackVice first keeps a copy of the task sequence in " + copies.Folder + ". Undo puts it back.\nNothing else is changed.";
            if (!confirm(q)) return new TsResult(false, "Nothing was changed.");
            string path;
            try { path = copies.Save(taskSequenceId, taskSequenceName, xml, "", Now()); }
            catch (Exception ex) { return new TsResult(false, "Nothing was changed. TrackVice could not keep a copy of the task sequence first: " + ex.Message.Trim()); }
            try { site.EditSequence(taskSequenceId, plan.Edits); }
            catch (Exception ex) { return new TsResult(false, TsAgentPackage.Why(ex, "change the task sequence")); }
            TsResult r = new TsResult(true, "Done. " + plan.Text());
            r.CopyPath = path;
            return r;
        }

        public TsCopy LastCopy(string taskSequenceId)
        {
            try { return copies.Latest(taskSequenceId); }
            catch (Exception) { return null; }
        }

        // Writes the last copy back. Keeps the task sequence as it is now first, so this can be undone too.
        public TsResult Undo(string taskSequenceId, string taskSequenceName)
        {
            TsCopy c = LastCopy(taskSequenceId);
            if (c == null) return new TsResult(false, "No copy of this task sequence is kept on this PC.");
            string q = "Put back " + taskSequenceName + " as it was on " + c.Time.ToString("d MMMM yyyy HH:mm", CultureInfo.CurrentCulture) + " on " + site.Name
                + "?\n\nChanges made to it since then are lost. TrackVice first keeps the task sequence as it is now in " + copies.Folder + ".\nNothing else is changed.";
            if (!confirm(q)) return new TsResult(false, "Nothing was changed.");
            try
            {
                copies.Save(taskSequenceId, taskSequenceName, site.SequenceXml(taskSequenceId), FolderCopies.UndoTag, Now());
                site.RestoreSequence(taskSequenceId, c.Xml);
            }
            catch (Exception ex) { return new TsResult(false, TsAgentPackage.Why(ex, "put the task sequence back")); }
            return new TsResult(true, "The task sequence is put back as it was on " + c.Time.ToString("d MMMM yyyy HH:mm", CultureInfo.CurrentCulture) + ".");
        }
    }
}
