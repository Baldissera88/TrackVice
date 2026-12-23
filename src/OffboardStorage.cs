namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Security.Cryptography;
    using System.Text.RegularExpressions;
    using System.Xml;

    // One container of a storage account, with what is in it when that could be read.
    public sealed class ContainerFact
    {
        public string Name = "";
        public bool Ours;
        // -1: not read.
        public int Blobs = -1;
        public long Bytes;
        public bool More;

        public string SizeText
        {
            get
            {
                if (Blobs < 0) return "size not read";
                if (Blobs == 0) return "empty";
                return (More ? "more than " : "") + Blobs.ToString(CultureInfo.InvariantCulture) + (Blobs == 1 && !More ? " blob, " : " blobs, ") + LocalData.Size(Bytes);
            }
        }

        public override string ToString()
        {
            return Name + " (" + SizeText + ")";
        }
    }

    // What a storage account and its resource group hold, read through Azure Resource Manager.
    public sealed class StorageFacts
    {
        public AzureAccount Account;
        public string Subscription = "", Group = "";
        public bool Tagged;
        // The resource group carries the tag createdBy TrackVice (read only for a group with a recorded name).
        public bool GroupTagged;
        // Null when they could not be listed.
        public List<ContainerFact> Containers;
        // -1 when they could not be read.
        public int Shares = -1, Queues = -1, Tables = -1;
        // The other resources in the resource group, as "name (type)"; null when they could not be listed.
        public List<string> GroupOthers;

        public List<ContainerFact> Foreign
        {
            get
            {
                List<ContainerFact> l = new List<ContainerFact>();
                if (Containers != null) foreach (ContainerFact c in Containers) if (!c.Ours && c.Name != "$logs") l.Add(c);
                return l;
            }
        }

        public string ContainersText
        {
            get
            {
                if (Containers == null) return "the containers could not be listed";
                if (Containers.Count == 0) return "no containers";
                List<string> l = new List<string>();
                foreach (ContainerFact c in Containers) l.Add(c.ToString());
                return string.Join(", ", l.ToArray());
            }
        }
    }

    // The storage part of Remove everything: stop every link first, then delete data only when ticked, and an account or
    // resource group only when it holds nothing but TrackVice's.
    public static class OffboardStorage
    {
        public const string TrackViceGroup = StoragePlan.DefaultGroup;

        // A resource group TrackVice makes: rg-trackvice, or rg-trackvice-<customer>-<region> of the CAF names. It is
        // still deleted only when it holds nothing but TrackVice's account.
        // The group is the one recorded for the customer.
        public static bool Recorded(string group, string recorded)
        {
            return !string.IsNullOrEmpty(recorded) && recorded.Trim().Length > 0 && string.Equals((group ?? "").Trim(), recorded.Trim(), StringComparison.OrdinalIgnoreCase);
        }

        public static bool OurGroup(string group)
        {
            string g = (group ?? "").Trim();
            if (string.Equals(g, TrackViceGroup, StringComparison.OrdinalIgnoreCase)) return true;
            string p = TrackViceGroup + "-";
            return g.Length > p.Length && g.StartsWith(p, StringComparison.OrdinalIgnoreCase) && Regex.IsMatch(g, "^[A-Za-z0-9._()-]+$");
        }
        public static readonly string[] CustomerContainers = { Arm.Sessions, Arm.AgentFiles, LiveViewContract.LiveContainer, LiveViewContract.WebContainer };
        public const int MaxListPages = 20;

        public static bool OursCustomer(string container)
        {
            return Array.IndexOf(CustomerContainers, container) >= 0;
        }

        public static bool OursHosted(string container)
        {
            return container == Arm.AgentFiles || (container != null && container.StartsWith(StorageSecurity.Prefix, StringComparison.Ordinal) && BlobContainers.Problem(container) == null);
        }

        static readonly Regex RxId = new Regex("^/subscriptions/([^/]+)/resourceGroups/([^/]+)/", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        public static string SubOf(string id)
        {
            Match m = RxId.Match(id ?? "");
            return m.Success ? m.Groups[1].Value : "";
        }

        public static string GroupOf(string id)
        {
            Match m = RxId.Match(id ?? "");
            return m.Success ? m.Groups[2].Value : "";
        }

        // ---------- reading ----------

        // The account in the subscriptions the sign-in sees, or null.
        public static AzureAccount Find(Arm arm, string name)
        {
            foreach (AzureSubscription s in arm.Subscriptions())
            {
                List<AzureAccount> l;
                try { l = arm.StorageAccounts(s.Id); }
                catch (SetupException) { continue; }
                foreach (AzureAccount a in l) if (string.Equals(a.Name, name, StringComparison.OrdinalIgnoreCase)) return a;
            }
            return null;
        }

        static string Api
        {
            get { return "?api-version=" + Arm.StorageApi; }
        }

        // Every item of a list, or null when it could not be read. A service the account does not have counts as empty.
        static List<Dictionary<string, object>> List(Arm arm, string path, bool missingIsEmpty)
        {
            List<Dictionary<string, object>> l = new List<Dictionary<string, object>>();
            string url = path;
            for (int page = 0; page < MaxListPages && !string.IsNullOrEmpty(url); page++)
            {
                WebReply r;
                try { r = arm.Send("GET", url, null); }
                catch (SetupException) { return null; }
                if (r.Status == 404 || (missingIsEmpty && (r.Status == 400 || r.Status == 409))) return l;
                if (r.Status != 200) return null;
                List<object> v = ImeJson.Get(r.Json, "value") as List<object>;
                if (v != null) foreach (object o in v) { Dictionary<string, object> d = o as Dictionary<string, object>; if (d != null) l.Add(d); }
                url = Http.Str(r.Json, "nextLink");
            }
            return l;
        }

        static int Count(Arm arm, string path)
        {
            List<Dictionary<string, object>> l = List(arm, path, true);
            return l == null ? -1 : l.Count;
        }

        // Reads the account: its tag, containers (with sizes when key is given), file shares, queues and tables, and the
        // other resources of its resource group.
        public static StorageFacts Read(Arm arm, IWeb web, AzureAccount a, string key, Predicate<string> ours, DateTime nowUtc)
        {
            StorageTrust.RequireId(a);
            StorageFacts f = new StorageFacts();
            f.Account = a;
            f.Subscription = SubOf(a.Id);
            f.Group = GroupOf(a.Id);
            WebReply r = arm.Send("GET", a.Id + Api, null);
            if (r.Status == 200)
            {
                Dictionary<string, object> tags = ImeJson.Get(r.Json, "tags") as Dictionary<string, object>;
                f.Tagged = string.Equals(Http.Str(tags, "createdBy"), "TrackVice", StringComparison.OrdinalIgnoreCase);
            }
            List<Dictionary<string, object>> cs = List(arm, a.Id + "/blobServices/default/containers" + Api, false);
            if (cs != null)
            {
                f.Containers = new List<ContainerFact>();
                foreach (Dictionary<string, object> d in cs)
                {
                    ContainerFact c = new ContainerFact();
                    c.Name = Http.Str(d, "name") ?? "";
                    if (c.Name.Length == 0) continue;
                    c.Ours = ours(c.Name);
                    if (!string.IsNullOrEmpty(key)) Size(web, AgentAccess.Account(a, key), c, nowUtc);
                    f.Containers.Add(c);
                }
            }
            f.Shares = Count(arm, a.Id + "/fileServices/default/shares" + Api);
            f.Queues = Count(arm, a.Id + "/queueServices/default/queues" + Api);
            f.Tables = Count(arm, a.Id + "/tableServices/default/tables" + Api);
            List<Dictionary<string, object>> res = List(arm, "/subscriptions/" + Uri.EscapeDataString(f.Subscription) + "/resourceGroups/" + Uri.EscapeDataString(f.Group) + "/resources?api-version=" + Arm.GroupApi, false);
            if (res != null)
            {
                f.GroupOthers = new List<string>();
                foreach (Dictionary<string, object> d in res)
                    if (!string.Equals(Http.Str(d, "id"), a.Id, StringComparison.OrdinalIgnoreCase))
                        f.GroupOthers.Add((Http.Str(d, "name") ?? "?") + " (" + (Http.Str(d, "type") ?? "?") + ")");
            }
            return f;
        }

        // The number and size of the blobs in a container, listed with the account key. Left unread when it fails.
        public static void Size(IWeb web, OwnStorage withKey, ContainerFact c, DateTime nowUtc)
        {
            if (BlobContainers.Problem(c.Name) != null) return;
            try
            {
                StorageTrust.RequireEndpoint(withKey);
                string marker = null;
                int n = 0;
                long bytes = 0;
                for (int page = 0; ; page++)
                {
                    if (page >= MaxListPages) { c.More = true; break; }
                    WebCall w = new WebCall();
                    w.Url = withKey.BlobEndpoint.TrimEnd('/') + "/" + c.Name + "?restype=container&comp=list&maxresults=5000" + (marker != null ? "&marker=" + Uri.EscapeDataString(marker) : "");
                    SharedKey.Sign(w, withKey.Account, withKey.Key, nowUtc);
                    WebReply r = web.Send(w);
                    if (r.Status != 200) return;
                    XmlDocument d = new XmlDocument();
                    d.XmlResolver = null;
                    XmlReaderSettings set = new XmlReaderSettings();
                    set.DtdProcessing = DtdProcessing.Prohibit;
                    set.XmlResolver = null;
                    using (XmlReader x = XmlReader.Create(new System.IO.StringReader(r.Text.TrimStart('﻿')), set)) d.Load(x);
                    foreach (XmlNode b in d.SelectNodes("/EnumerationResults/Blobs/Blob"))
                    {
                        n++;
                        XmlNode len = b.SelectSingleNode("Properties/Content-Length");
                        long l;
                        if (len != null && long.TryParse(len.InnerText.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out l)) bytes += l;
                    }
                    XmlNode next = d.SelectSingleNode("/EnumerationResults/NextMarker");
                    marker = next == null ? null : next.InnerText.Trim();
                    if (string.IsNullOrEmpty(marker)) break;
                }
                c.Blobs = n;
                c.Bytes = bytes;
            }
            catch (Exception) { c.Blobs = -1; }
        }

        // ---------- the rules ----------

        // Null when the account may be deleted: everything in it is TrackVice's. Otherwise why it is kept.
        public static string AccountRefusal(StorageFacts f)
        {
            List<string> why = new List<string>();
            if (!f.Tagged) why.Add("it does not carry the tag createdBy TrackVice, so TrackVice cannot tell that it made it");
            if (f.Containers == null) why.Add("its containers could not be listed");
            else
            {
                List<string> foreign = new List<string>();
                foreach (ContainerFact c in f.Foreign) foreign.Add(c.ToString());
                if (foreign.Count > 0) why.Add("it also holds the container" + (foreign.Count == 1 ? " " : "s ") + string.Join(", ", foreign.ToArray()) + ", which TrackVice did not make");
            }
            Other(why, f.Shares, "file share");
            Other(why, f.Queues, "queue");
            Other(why, f.Tables, "table");
            if (why.Count == 0) return null;
            return "Not deleted: " + string.Join("; ", why.ToArray()) + ". TrackVice never deletes an account that holds anything that is not TrackVice's";
        }

        static void Other(List<string> why, int n, string what)
        {
            if (n < 0) why.Add("its " + what + "s could not be read");
            else if (n > 0) why.Add("it has " + n + " " + what + (n == 1 ? "" : "s"));
        }

        // Null when the resource group may be deleted: it is rg-trackvice, holds only this account, and the account may go.
        public static string GroupRefusal(StorageFacts f)
        {
            return GroupRefusal(f, null);
        }

        // recorded: the resource group Set up a customer chose for the customer (Customer.Names), which may have any name.
        // The same rules hold for it: only this account in it, and the account may go.
        public static string GroupRefusal(StorageFacts f, string recorded)
        {
            if (!OurGroup(f.Group) && !Recorded(f.Group, recorded)) return "Not deleted: TrackVice only deletes the resource groups it makes (" + TrackViceGroup + " or " + TrackViceGroup + "-...), and this is " + f.Group;
            if (!OurGroup(f.Group) && !f.GroupTagged) return NotTagged(f.Group);
            if (f.GroupOthers == null) return "Not deleted: its resources could not be listed";
            if (f.GroupOthers.Count > 0) return "Not deleted: it also holds " + string.Join(", ", f.GroupOthers.ToArray());
            if (AccountRefusal(f) != null) return "Not deleted: the storage account in it holds more than TrackVice's data";
            return null;
        }

        // A group with a name of its own may have been there before Set up a customer put the account in it.
        static string NotTagged(string group)
        {
            return "Not deleted: " + group + " does not carry the tag createdBy TrackVice, so TrackVice cannot tell that it made it. It may have been there before. Delete it in Azure when you know it is only TrackVice's";
        }

        static bool HasTag(Dictionary<string, object> json)
        {
            Dictionary<string, object> tags = ImeJson.Get(json, "tags") as Dictionary<string, object>;
            return string.Equals(Http.Str(tags, "createdBy"), "TrackVice", StringComparison.OrdinalIgnoreCase);
        }

        // Whether the resource group carries the tag createdBy TrackVice; false when it cannot be read.
        public static bool GroupTag(Arm arm, string sub, string group)
        {
            try
            {
                WebReply r = arm.Send("GET", "/subscriptions/" + Uri.EscapeDataString(sub ?? "") + "/resourceGroups/" + Uri.EscapeDataString(group ?? "") + "?api-version=" + Arm.GroupApi, null);
                return r.Status == 200 && HasTag(r.Json);
            }
            catch (Exception) { return false; }
        }

        // ---------- changes ----------

        // Deletes the account after reading it again: it must still hold only TrackVice's.
        public static string DeleteAccount(Arm arm, IWeb web, AzureAccount a, Predicate<string> ours, DateTime nowUtc)
        {
            WebReply r = arm.Send("GET", a.Id + Api, null);
            if (r.Status == 404) return "The storage account " + a.Name + " was deleted already";
            StorageFacts f = Read(arm, web, a, null, ours, nowUtc);
            string no = AccountRefusal(f);
            if (no != null) throw new SetupException(no + ". It changed since it was read.");
            r = arm.Send("DELETE", a.Id + Api, null);
            if (r.Status == 404) return "The storage account " + a.Name + " was deleted already";
            if (r.Status != 200 && r.Status != 202 && r.Status != 204) throw ArmFail(r, "delete the storage account " + a.Name);
            return "Deleted the storage account " + a.Name + " with all its data";
        }

        // Deletes rg-trackvice after listing it again. It must be empty: the account in it is deleted first by its own
        // step, with its own rules, so ticking only the group never deletes an account those rules keep.
        public static string DeleteGroup(Arm arm, string sub, string group, string accountId)
        {
            return DeleteGroup(arm, sub, group, accountId, null);
        }

        public static string DeleteGroup(Arm arm, string sub, string group, string accountId, string recorded)
        {
            if (!OurGroup(group) && !Recorded(group, recorded)) throw new SetupException("TrackVice only deletes the resource groups it makes (" + TrackViceGroup + " or " + TrackViceGroup + "-...).");
            string path = "/subscriptions/" + Uri.EscapeDataString(sub) + "/resourceGroups/" + Uri.EscapeDataString(group);
            WebReply r = arm.Send("GET", path + "?api-version=" + Arm.GroupApi, null);
            if (r.Status == 404) return "The resource group " + group + " was deleted already";
            if (!OurGroup(group) && (r.Status != 200 || !HasTag(r.Json))) throw new SetupException(NotTagged(group) + ".");
            List<Dictionary<string, object>> res = List(arm, path + "/resources?api-version=" + Arm.GroupApi, false);
            if (res == null) throw new SetupException("The resources of " + group + " could not be listed, so it was not deleted.");
            List<string> left = new List<string>();
            bool account = false;
            foreach (Dictionary<string, object> d in res)
            {
                if (string.Equals(Http.Str(d, "id"), accountId, StringComparison.OrdinalIgnoreCase)) account = true;
                left.Add(Http.Str(d, "name") ?? "?");
            }
            if (account) throw new SetupException("The storage account in " + group + " is still there, so the group was not deleted. Tick the storage account too: it is deleted first, only when it holds nothing but TrackVice's.");
            if (left.Count > 0) throw new SetupException("The resource group " + group + " now holds " + string.Join(", ", left.ToArray()) + ", so it was not deleted.");
            r = arm.Send("DELETE", path + "?api-version=" + Arm.GroupApi, null);
            if (r.Status == 404) return "The resource group " + group + " was deleted already";
            if (r.Status != 200 && r.Status != 202 && r.Status != 204) throw ArmFail(r, "delete the resource group " + group);
            return "Deleted the resource group " + group + (r.Status == 202 ? ". Azure finishes it within a few minutes" : "");
        }

        static SetupException ArmFail(WebReply r, string doing)
        {
            Dictionary<string, object> e = ImeJson.Get(r.Json, "error") as Dictionary<string, object>;
            string msg = Http.Str(e, "message");
            string text = r.Status == 401 ? "The Azure sign-in has expired. Sign in again." : r.Status == 403 ? "Your account may not " + doing + ". It needs Contributor on it." : "Azure could not " + doing + ".";
            if (!string.IsNullOrEmpty(msg)) text += " " + Txt.Short(msg.Trim(), 300);
            else if (r.Status >= 400) text += " (HTTP " + r.Status + ")";
            return new SetupException(text, r.Status, Http.Str(e, "code") ?? "");
        }

        // The policy names of TrackVice on a container, or null when the container is not there.
        static List<string> OurPolicies(IWeb web, OwnStorage withKey, string container, DateTime nowUtc, out List<AccessPolicy> all)
        {
            all = null;
            try { all = ContainerAcl.Get(web, withKey, container, nowUtc); }
            catch (SetupException ex) { if (ex.Status == 404) return null; throw; }
            List<string> l = new List<string>();
            foreach (AccessPolicy p in all) if (CustomerAccess.Generation(p.Id) > 0 || AgentAccess.Generation(p.Id) > 0) l.Add(p.Id);
            return l;
        }

        // Removes TrackVice's policies from the containers, keeping the others. Their links stop within 30 seconds.
        public static string StopLinks(IWeb web, OwnStorage withKey, string[] containers, DateTime nowUtc)
        {
            List<string> done = new List<string>();
            foreach (string c in containers)
            {
                List<AccessPolicy> all;
                List<string> ours = OurPolicies(web, withKey, c, nowUtc, out all);
                if (ours == null || ours.Count == 0) continue;
                List<AccessPolicy> keep = all.FindAll(delegate (AccessPolicy p) { return !ours.Contains(p.Id); });
                ContainerAcl.Set(web, withKey, c, keep, nowUtc);
                done.Add(string.Join(" and ", ours.ToArray()) + " of " + c);
            }
            if (done.Count == 0) return "No access policies of TrackVice were left in " + withKey.Account + ": its links had stopped already";
            return "Removed the access policies " + string.Join("; ", done.ToArray()) + ". Every link signed with them stops within 30 seconds";
        }

        // Live view off as Turn off does it: no live or page policy, live.json says off (when this PC has the update key),
        // and the page is deleted. The containers and their cleanup rule stay until the account is deleted.
        public static string LiveOff(IWeb web, AzureAccount a, string key, LiveViewConfig cfg, RSACryptoServiceProvider updateKey, DateTime nowUtc)
        {
            LiveViewAccount acct = new LiveViewAccount();
            acct.Name = a.Name;
            acct.BlobEndpoint = a.BlobEndpoint;
            acct.Key = key;
            acct.Id = a.Id ?? "";
            LiveViewPolicies now = null;
            try { now = LiveViewAccess.Policies(web, acct.Own(), nowUtc); }
            catch (SetupException ex) { if (ex.Status != 404) throw; }
            if (now == null || (!now.LiveContainer && !now.WebContainer)) return "Live view is not in " + a.Name + " any more";
            if (now.Up == null && now.Dev == null && now.CustA == null && now.CustB == null && now.Page == null) return "Live view was off already: no live view access policies are left";
            if (updateKey != null)
                return string.Join(". ", LiveViewService.TurnOff(web, acct, cfg != null ? cfg.Copy() : LiveViewConfig.New(""), updateKey, nowUtc).ToArray());
            OwnStorage own = acct.Own();
            List<string> gone = LiveViewAccess.TurnOff(web, own, nowUtc);
            LiveViewPage.Delete(web, own, nowUtc);
            return (gone.Count > 0 ? "Removed the access policies " + string.Join(", ", gone.ToArray()) + ": every live link stops within 30 seconds" : "There were no live view access policies") + ". Deleted the live view page";
        }

        // ---------- the plans ----------

        // A customer in Hosted storage: its container tv-..., the links on it, and the container only when ticked.
        public static List<OffboardItem> PlanHosted(IWeb web, OwnStorage own, OwnStorage withKey, string container, bool oldLinks, string customer, Func<OwnStorage> keyed, Func<DateTime> now)
        {
            List<OffboardItem> l = new List<OffboardItem>();
            ContainerFact c = new ContainerFact();
            c.Name = container;
            c.Ours = true;
            List<string> ours = null;
            bool there = true;
            if (withKey != null)
            {
                List<AccessPolicy> all;
                ours = OurPolicies(web, withKey, container, now(), out all);
                there = ours != null;
                if (there) Size(web, withKey, c, now());
            }
            if (!there)
            {
                l.Add(OffboardItem.Gone(OffboardArea.Storage, 10, "storage-links", "Links of " + customer, "The container " + container + " is not in " + own.Account + ", so no link can reach it"));
                return l;
            }
            string policies = ours == null ? "the access policies " + CustomerAccess.Upload + " and " + CustomerAccess.Viewer : ours.Count == 0 ? "no access policies of TrackVice (they are gone)" : "the access policies " + string.Join(", ", ours.ToArray());
            OffboardItem stop = OffboardItem.Do(OffboardArea.Storage, 10, "storage-links", "Stop every link of " + customer,
                "Removes " + policies + " from the container " + container + " in " + own.Account + ". Devices can no longer upload, the viewer link stops reading, within 30 seconds." + (oldLinks ? " Links made before 2.6 have no policy and keep working until they expire: delete the container to stop them." : ""), true,
                delegate { return StopLinks(web, keyed(), new string[] { container }, now()); });
            l.Add(stop);
            OffboardItem del = OffboardItem.Do(OffboardArea.Storage, 50, "storage-container", "Delete the container " + container + " with its data",
                "Now " + c.SizeText + ". Every session, log zip and history record of " + customer + ". Only this container; Hosted storage and other customers' containers stay.", false,
                delegate
                {
                    bool gone = ContainerAcl.Delete(web, keyed(), container, now());
                    return gone ? "Deleted the container " + container + " with all its data" : "The container " + container + " was deleted already";
                });
            del.Deletes = true;
            l.Add(del);
            return l;
        }

        // Deletes the history records in the sessions container with a link of a few minutes signed with the account key.
        public static string DeleteHistory(IWeb web, OwnStorage withKey, DateTime nowUtc)
        {
            string link = SasLinks.Container(withKey.BlobEndpoint, withKey.Account, Arm.Sessions, "dl", nowUtc.AddMinutes(-5), nowUtc.AddMinutes(30), withKey.Key);
            int n = DeploymentRecords.DeleteAll(web, link);
            return n == 0 ? "No history records were left" : "Deleted " + n + (n == 1 ? " history record" : " history records");
        }

        // A customer whose data is in its own Azure: the links, live view, then the account or rg-trackvice when ticked.
        public static List<OffboardItem> PlanCustomer(Arm arm, IWeb web, string accountName, string customer, LiveViewConfig cfg, bool oldLinks, Func<RSACryptoServiceProvider> updateKey, Func<DateTime> now)
        {
            return PlanCustomer(arm, web, accountName, customer, cfg, oldLinks, updateKey, now, null);
        }

        // recordedGroup: the resource group recorded for the customer, deleted under the same rules as rg-trackvice.
        public static List<OffboardItem> PlanCustomer(Arm arm, IWeb web, string accountName, string customer, LiveViewConfig cfg, bool oldLinks, Func<RSACryptoServiceProvider> updateKey, Func<DateTime> now, string recordedGroup)
        {
            List<OffboardItem> l = new List<OffboardItem>();
            AzureAccount a = Find(arm, accountName);
            if (a == null)
            {
                l.Add(OffboardItem.Gone(OffboardArea.Storage, 10, "storage-account", "Storage account " + accountName, "Not in the subscriptions this sign-in sees. It may be deleted already; otherwise sign in to the customer's tenant with an account that can see it"));
                return l;
            }
            string key = null;
            string keyProblem = null;
            if (a.SharedKeyOff) keyProblem = "Account key access is off, so no link signed with the key works any more";
            else
            {
                try { key = arm.Key(a); }
                catch (SetupException ex) { keyProblem = ex.Message; }
            }
            StorageFacts f = Read(arm, web, a, key, OursCustomer, now());
            Func<OwnStorage> keyed = delegate { return AgentAccess.Account(a, key ?? arm.Key(a)); };
            if (key != null)
            {
                OwnStorage o = AgentAccess.Account(a, key);
                List<string> found = new List<string>();
                foreach (string cn in new string[] { Arm.Sessions, Arm.AgentFiles })
                {
                    List<AccessPolicy> all;
                    List<string> p = OurPolicies(web, o, cn, now(), out all);
                    if (p != null && p.Count > 0) found.Add(string.Join(", ", p.ToArray()) + " on " + cn);
                }
                if (found.Count == 0) l.Add(OffboardItem.Gone(OffboardArea.Storage, 10, "storage-links", "Links of " + customer, "No access policies of TrackVice are left in " + a.Name + "."));
                else l.Add(OffboardItem.Do(OffboardArea.Storage, 10, "storage-links", "Stop every link of " + customer,
                    "Removes the access policies " + string.Join("; ", found.ToArray()) + " in " + a.Name + ": uploads, the viewer link and the read and write links of the agent files stop within 30 seconds." + (oldLinks ? " Links made without a policy keep working until they expire or the account is deleted." : ""), true,
                    delegate { return StopLinks(web, keyed(), new string[] { Arm.Sessions, Arm.AgentFiles }, now()); }));
                // The history records are kept 13 months, longer than the sessions: they go with the customer (2.9.2).
                OffboardItem hist = OffboardItem.Do(OffboardArea.Storage, 49, "storage-history", "Delete the history records of " + customer,
                    "The small records of finished deployments in " + Arm.Sessions + "/" + Retention.HistoryPrefix + " in " + a.Name + ", kept 13 months for Statistics and reports: device name, profile, times and result. Deleting the storage account below deletes them too.", true,
                    delegate { return DeleteHistory(web, keyed(), now()); });
                hist.Deletes = true;
                l.Add(hist);
                LiveViewPolicies lp = null;
                try { lp = LiveViewAccess.Policies(web, o, now()); }
                catch (Exception) { lp = null; }
                bool live = lp != null && (lp.Up != null || lp.Dev != null || lp.CustA != null || lp.CustB != null || lp.Page != null);
                if (live || (cfg != null && cfg.On))
                    l.Add(OffboardItem.Do(OffboardArea.Storage, 11, "storage-live", "Turn off live view of " + customer,
                        "As Turn off in Live view does it: every device and customer link stops, agents stop writing, and the page is deleted.", true,
                        delegate { return LiveOff(web, a, keyed().Key, cfg, updateKey != null ? updateKey() : null, now()); }));
            }
            else l.Add(OffboardItem.Hand(OffboardArea.Storage, 10, "storage-links", "Stop the links of " + customer, (keyProblem ?? "The account key could not be read") + ". Deleting the account below stops them too"));
            string accountNo = AccountRefusal(f);
            string detail = (f.Tagged ? "Tagged createdBy TrackVice. " : "") + "In " + f.Group + ". Holds " + f.ContainersText + ".";
            if (accountNo != null) l.Add(OffboardItem.No(OffboardArea.Storage, 50, "storage-account", "Storage account " + a.Name, accountNo));
            else
            {
                OffboardItem d = OffboardItem.Do(OffboardArea.Storage, 50, "storage-account", "Delete the storage account " + a.Name, detail + " Everything in it is TrackVice's: all sessions, logs and live view data of " + customer + " are deleted.", false,
                    delegate { return DeleteAccount(arm, web, a, OursCustomer, now()); });
                d.Deletes = true;
                l.Add(d);
            }
            if (!OurGroup(f.Group) && Recorded(f.Group, recordedGroup)) f.GroupTagged = GroupTag(arm, f.Subscription, f.Group);
            string groupNo = GroupRefusal(f, recordedGroup);
            if (groupNo != null) l.Add(OffboardItem.No(OffboardArea.Storage, 51, "storage-group", "Resource group " + f.Group, groupNo));
            else
            {
                string sub = f.Subscription, grp = f.Group, id = a.Id;
                OffboardItem d = OffboardItem.Do(OffboardArea.Storage, 51, "storage-group", "Delete the resource group " + f.Group, "TrackVice made it, and it holds only " + a.Name + ". Runs only after the storage account above is deleted, so tick both.", false,
                    delegate { return DeleteGroup(arm, sub, grp, id, recordedGroup); });
                d.Deletes = true;
                d.Requires = "storage-account";
                l.Add(d);
            }
            return l;
        }

        // Hosted storage itself, for Remove TrackVice from this PC: the links of every customer container, each container
        // when ticked, and the account and rg-trackvice only when nothing else is in them.
        public static List<OffboardItem> PlanHostedAccount(Arm arm, IWeb web, OwnStorage own, Func<OwnStorage> keyed, Func<DateTime> now, bool vaultSet)
        {
            List<OffboardItem> l = new List<OffboardItem>();
            AzureAccount a = StorageFinder.Locate(arm, own);
            OwnStorage withKey = keyed();
            StorageFacts f = Read(arm, web, a, withKey.Key, OursHosted, now());
            List<string> names = new List<string>();
            if (f.Containers != null) foreach (ContainerFact c in f.Containers) if (c.Ours) names.Add(c.Name);
            l.Add(OffboardItem.Do(OffboardArea.Hosted, 12, "hosted-links", "Stop every link of Hosted storage",
                "Removes TrackVice's access policies from " + (names.Count > 0 ? string.Join(", ", names.ToArray()) : "its containers") + " in " + own.Account + ": every upload and viewer link and every link to the agent files stops within 30 seconds, also those of customers you keep, of other PCs" + (vaultSet ? ", and of every PC that gets this setup from the Key Vault" : "") + ". Their devices can no longer upload or update. Not ticked: remove the customers you leave above instead.", false,
                delegate { return StopLinks(web, keyed(), names.ToArray(), now()); }));
            if (f.Containers != null)
                foreach (ContainerFact c in f.Containers)
                {
                    if (!c.Ours) continue;
                    string cn = c.Name;
                    OffboardItem d = OffboardItem.Do(OffboardArea.Hosted, 52, "hosted-container-" + cn, "Delete the container " + cn, "Now " + c.SizeText + ".", false,
                        delegate { return ContainerAcl.Delete(web, keyed(), cn, now()) ? "Deleted the container " + cn : "The container " + cn + " was deleted already"; });
                    d.Deletes = true;
                    l.Add(d);
                }
            string no = AccountRefusal(f);
            if (no != null) l.Add(OffboardItem.No(OffboardArea.Hosted, 53, "hosted-account", "Storage account " + a.Name, no));
            else
            {
                OffboardItem d = OffboardItem.Do(OffboardArea.Hosted, 53, "hosted-account", "Delete the storage account " + a.Name, (f.Tagged ? "Tagged createdBy TrackVice. " : "") + "In " + f.Group + ". Holds only TrackVice's: " + f.ContainersText + ".", false,
                    delegate { return DeleteAccount(arm, web, a, OursHosted, now()); });
                d.Deletes = true;
                l.Add(d);
            }
            string gno = GroupRefusal(f);
            if (gno != null) l.Add(OffboardItem.No(OffboardArea.Hosted, 54, "hosted-group", "Resource group " + f.Group, gno));
            else
            {
                string sub = f.Subscription, grp = f.Group, id = a.Id;
                OffboardItem d = OffboardItem.Do(OffboardArea.Hosted, 54, "hosted-group", "Delete the resource group " + f.Group, "TrackVice made it, and it holds only " + a.Name + ". Runs only after the storage account above is deleted, so tick both.", false,
                    delegate { return DeleteGroup(arm, sub, grp, id); });
                d.Deletes = true;
                d.Requires = "hosted-account";
                l.Add(d);
            }
            return l;
        }
    }
}
