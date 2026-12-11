namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Management;
    using System.Xml;

    // Deletes a package on the site. A separate interface, so the sites that only add things stay as they are.
    public interface ISmsPackageDelete
    {
        void DeletePackage(string packageId);
    }

    // The package delete of the SMS Provider: SMS_Package.Delete over WMI, with the signed-in Windows account.
    public sealed class SmsPackageDeleteWmi : ISmsPackageDelete
    {
        readonly SccmWmi w;

        public SmsPackageDeleteWmi(SccmWmi wmi)
        {
            w = wmi;
        }

        public void DeletePackage(string packageId)
        {
            if (!TsReader.SafeId(packageId)) throw new ArgumentException("The ID is not one of the site.");
            try
            {
                using (ManagementObject o = new ManagementObject(w.Scope(), new ManagementPath("SMS_Package.PackageID='" + packageId + "'"), null))
                {
                    o.Get();
                    o.Delete();
                }
            }
            catch (ManagementException ex)
            {
                if (ex.ErrorCode == ManagementStatus.NotFound) return;
                throw SccmWmi.Failure(ex, "SMS_Package.Delete " + packageId);
            }
        }
    }

    // The same for a site in memory.
    public sealed class MemoryPackageDelete : ISmsPackageDelete
    {
        readonly MemorySmsSite site;

        public MemoryPackageDelete(MemorySmsSite site)
        {
            this.site = site;
        }

        public void DeletePackage(string packageId)
        {
            if (site.FailWith != null) throw new InvalidOperationException(site.FailWith);
            site.Packages.RemoveAll(delegate (SmsPackage p) { return p.PackageId == packageId; });
            site.Writes.Add("delete package " + packageId);
        }
    }

    // What TrackVice put on the Configuration Manager site: the package TrackVice agent and the two steps TrackVice adds
    // to task sequences. Steps someone made by hand stay; the package is kept while any step still uses it.
    public static class OffboardSccm
    {
        public const string CopyTag = "before-remove";

        static bool Ours(XmlElement e)
        {
            string name = e.GetAttribute("name");
            string type = e.GetAttribute("type");
            return type.IndexOf("RunCommandLine", StringComparison.OrdinalIgnoreCase) >= 0
                && (string.Equals(name, TsAgentPackage.StepWinPE, StringComparison.OrdinalIgnoreCase) || string.Equals(name, TsAgentPackage.StepWindows, StringComparison.OrdinalIgnoreCase));
        }

        static XmlDocument Load(string xml)
        {
            if (string.IsNullOrEmpty(xml) || xml.Length > TsSequence.MaxChars) throw new FormatException("The task sequence could not be read.");
            XmlReaderSettings rs = new XmlReaderSettings();
            rs.DtdProcessing = DtdProcessing.Prohibit;
            rs.XmlResolver = null;
            rs.MaxCharactersInDocument = TsSequence.MaxChars;
            XmlDocument d = new XmlDocument();
            d.XmlResolver = null;
            d.PreserveWhitespace = true;
            using (XmlReader r = XmlReader.Create(new StringReader(xml), rs)) d.Load(r);
            return d;
        }

        // The names of the steps TrackVice added to the task sequence.
        public static List<string> OurSteps(string xml)
        {
            List<string> l = new List<string>();
            foreach (XmlNode n in Load(xml).GetElementsByTagName("step"))
            {
                XmlElement e = n as XmlElement;
                if (e != null && Ours(e)) l.Add(e.GetAttribute("name"));
            }
            return l;
        }

        // The task sequence without the steps TrackVice added. Everything else is kept as it was.
        public static string WithoutOurSteps(string xml, out List<string> removed)
        {
            XmlDocument d = Load(xml);
            removed = new List<string>();
            List<XmlElement> drop = new List<XmlElement>();
            foreach (XmlNode n in d.GetElementsByTagName("step"))
            {
                XmlElement e = n as XmlElement;
                if (e != null && Ours(e)) drop.Add(e);
            }
            foreach (XmlElement e in drop)
            {
                removed.Add(e.GetAttribute("name"));
                e.ParentNode.RemoveChild(e);
            }
            return d.DocumentElement.OuterXml;
        }

        // Steps that are not TrackVice's and still run the package, as "step in task sequence".
        public static List<string> OtherUses(string xml, string packageId, string sequenceName)
        {
            List<string> l = new List<string>();
            if (string.IsNullOrEmpty(packageId)) return l;
            foreach (XmlNode n in Load(xml).GetElementsByTagName("step"))
            {
                XmlElement e = n as XmlElement;
                if (e == null || Ours(e)) continue;
                if (e.InnerText.IndexOf(packageId, StringComparison.OrdinalIgnoreCase) >= 0 || e.OuterXml.IndexOf("\"" + packageId + "\"", StringComparison.OrdinalIgnoreCase) >= 0)
                    l.Add(e.GetAttribute("name") + " in " + sequenceName);
            }
            return l;
        }

        // Keeps a copy of the task sequence (as Undo does), then writes it back without TrackVice's steps.
        public static string RemoveSteps(ISmsSite site, ITsCopies copies, string id, string name, DateTime now)
        {
            string xml = site.SequenceXml(id);
            List<string> removed;
            string without = WithoutOurSteps(xml, out removed);
            if (removed.Count == 0) return "The task sequence " + name + " has no steps of TrackVice any more";
            string path = copies.Save(id, name, xml, CopyTag, now);
            site.RestoreSequence(id, without);
            return "Removed the steps " + string.Join(" and ", removed.ToArray()) + " from " + name + ". A copy from before is in " + (path ?? copies.Folder) + ", for Undo in the task sequence window";
        }

        // Reads the site again first: a step that still runs the package keeps it.
        public static string DeletePackage(ISmsSite site, ISmsPackageDelete del, SmsPackage p)
        {
            bool there = false;
            foreach (SmsPackage x in site.FindPackages(TsAgentPackage.Name)) if (x.PackageId == p.PackageId) there = true;
            if (!there) return "The package " + p.PackageId + " was deleted already";
            List<string> uses = new List<string>();
            foreach (SmsTaskSequence t in site.TaskSequences())
            {
                string xml;
                try { xml = site.SequenceXml(t.PackageId); }
                catch (Exception) { throw new SetupException("The task sequence " + t.Name + " could not be read, and it may run the package " + p.PackageId + ". It was not deleted."); }
                uses.AddRange(OtherUses(xml, p.PackageId, t.Name));
                foreach (string s in OurSteps(xml)) if (xml.IndexOf(p.PackageId, StringComparison.OrdinalIgnoreCase) >= 0) uses.Add(s + " in " + t.Name);
            }
            if (uses.Count > 0) throw new SetupException("The package " + p.PackageId + " is still used by " + string.Join(", ", uses.ToArray()) + ". It was not deleted.");
            del.DeletePackage(p.PackageId);
            return "Deleted the package " + p.Name + " (" + p.PackageId + ") from the site and its distribution points";
        }

        // The items for the site, read live.
        public static List<OffboardItem> Plan(ISmsSite site, ISmsPackageDelete del, ITsCopies copies, Func<DateTime> now)
        {
            List<OffboardItem> l = new List<OffboardItem>();
            List<SmsPackage> pkgs = site.FindPackages(TsAgentPackage.Name);
            List<string> handMade = new List<string>();
            Dictionary<string, List<string>> otherUses = new Dictionary<string, List<string>>();
            foreach (SmsPackage p in pkgs) otherUses[p.PackageId] = new List<string>();
            bool anySteps = false;
            List<string> unread = new List<string>();
            foreach (SmsTaskSequence t in site.TaskSequences())
            {
                string xml;
                try { xml = site.SequenceXml(t.PackageId); }
                catch (Exception ex)
                {
                    unread.Add(t.Name);
                    l.Add(OffboardItem.Hand(OffboardArea.Sccm, 30, "sccm-ts-" + t.PackageId, "Task sequence " + t.Name, "TrackVice could not read it (" + ex.Message.Trim() + "). Look for the steps " + TsAgentPackage.StepWinPE + " and " + TsAgentPackage.StepWindows + " and delete them in the console"));
                    continue;
                }
                List<string> ours = OurSteps(xml);
                foreach (SmsPackage p in pkgs) otherUses[p.PackageId].AddRange(OtherUses(xml, p.PackageId, t.Name));
                TsSequence seq = TsSequence.Parse(xml);
                foreach (TsNode n in seq.All)
                    if (TsAgentPlan.IsAgentStep(n) && !string.Equals(n.Name, TsAgentPackage.StepWinPE, StringComparison.OrdinalIgnoreCase) && !string.Equals(n.Name, TsAgentPackage.StepWindows, StringComparison.OrdinalIgnoreCase))
                        handMade.Add(n.Name + " in " + t.Name);
                if (ours.Count == 0) continue;
                anySteps = true;
                string id = t.PackageId, name = t.Name;
                l.Add(OffboardItem.Do(OffboardArea.Sccm, 30, "sccm-ts-" + id, "Remove " + string.Join(" and ", ours.ToArray()) + " from " + name,
                    "Steps TrackVice added. A copy of the task sequence is kept first, as for Undo. Nothing else in it changes.", true,
                    delegate { return RemoveSteps(site, copies, id, name, now()); }));
            }
            if (!anySteps) l.Add(OffboardItem.Gone(OffboardArea.Sccm, 30, "sccm-ts", "Steps of TrackVice in task sequences", "No task sequence on " + site.Name + " has them"));
            foreach (string h in handMade)
                l.Add(OffboardItem.Hand(OffboardArea.Sccm, 31, "sccm-hand-" + h, "The step " + h, "It starts the agent but was made by hand, so TrackVice leaves it. Delete it in the console"));
            if (pkgs.Count == 0) l.Add(OffboardItem.Gone(OffboardArea.Sccm, 32, "sccm-pkg", "Package " + TsAgentPackage.Name, "Not on " + site.Name));
            foreach (SmsPackage p in pkgs)
            {
                SmsPackage one = p;
                string title = "Delete the package " + p.Name + " (" + p.PackageId + ")";
                List<string> others = otherUses[p.PackageId];
                if (unread.Count > 0)
                {
                    l.Add(OffboardItem.No(OffboardArea.Sccm, 32, "sccm-pkg-" + p.PackageId, "Package " + p.Name + " (" + p.PackageId + ")", "The task sequence" + (unread.Count == 1 ? " " : "s ") + string.Join(", ", unread.ToArray()) + " could not be read and may run it. Delete it in the console when nothing uses it"));
                    continue;
                }
                if (others.Count > 0)
                {
                    l.Add(OffboardItem.No(OffboardArea.Sccm, 32, "sccm-pkg-" + p.PackageId, "Package " + p.Name + " (" + p.PackageId + ")", "Steps that are not TrackVice's still run it: " + string.Join(", ", others.ToArray())));
                    continue;
                }
                string src = string.IsNullOrEmpty(p.SourcePath) ? "" : " Its source folder " + p.SourcePath + " stays; delete it yourself when it is not needed.";
                OffboardItem d = OffboardItem.Do(OffboardArea.Sccm, 32, "sccm-pkg-" + p.PackageId, title, "Removed from the site and its distribution points after the steps." + src, true, delegate { return DeletePackage(site, del, one); });
                d.Deletes = true;
                l.Add(d);
            }
            return l;
        }

        // The site cannot be reached: what to do in the console.
        public static List<OffboardItem> Manual(string server, string site, string why, string packageId, string sequence)
        {
            List<OffboardItem> l = new List<OffboardItem>();
            string where = (string.IsNullOrEmpty(site) ? "" : "site " + site + " on ") + server;
            l.Add(OffboardItem.Hand(OffboardArea.Sccm, 30, "sccm-hand-steps", "Remove the steps " + TsAgentPackage.StepWinPE + " and " + TsAgentPackage.StepWindows,
                "TrackVice could not reach " + where + (string.IsNullOrEmpty(why) ? "" : " (" + why.Trim().TrimEnd('.') + ")") + ". In the console, open " + (string.IsNullOrEmpty(sequence) ? "each task sequence that has them" : "the task sequence " + sequence) + " and delete the two steps"));
            l.Add(OffboardItem.Hand(OffboardArea.Sccm, 32, "sccm-hand-pkg", "Delete the package " + TsAgentPackage.Name + (string.IsNullOrEmpty(packageId) ? "" : " (" + packageId + ")"),
                "In the console under Software Library > Packages, after the steps are gone"));
            return l;
        }
    }
}
