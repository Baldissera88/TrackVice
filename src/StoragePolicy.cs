namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Security;
    using System.Security.Cryptography;
    using System.Text;
    using System.Xml;

    // Blob service requests signed with the account key, as described in "Authorize with Shared Key". Set Container ACL
    // takes no SAS, so the stored access policies of a customer's container are set this way.
    public static class SharedKey
    {
        static Dictionary<string, string> Query(string url)
        {
            Dictionary<string, string> d = new Dictionary<string, string>(StringComparer.Ordinal);
            int q = url.IndexOf('?');
            if (q < 0) return d;
            foreach (string p in url.Substring(q + 1).Split('&'))
            {
                if (p.Length == 0) continue;
                int e = p.IndexOf('=');
                string name = Uri.UnescapeDataString(e < 0 ? p : p.Substring(0, e)).ToLowerInvariant();
                string value = e < 0 ? "" : Uri.UnescapeDataString(p.Substring(e + 1));
                string have;
                d[name] = d.TryGetValue(name, out have) ? have + "," + value : value;
            }
            return d;
        }

        // The fields in the documented order for the Blob service, version 2015-02-21 and later: an empty Content-Length
        // when there is no body, and an empty Date because x-ms-date is sent.
        public static string StringToSign(WebCall c, string account)
        {
            int length = c.Body == null ? 0 : c.Body.Length;
            string type = c.Body != null ? (c.ContentType ?? "application/octet-stream") : "";
            StringBuilder b = new StringBuilder();
            b.Append(c.Method).Append('\n');
            b.Append('\n').Append('\n');
            b.Append(length > 0 ? length.ToString(CultureInfo.InvariantCulture) : "").Append('\n');
            b.Append('\n');
            b.Append(type).Append('\n');
            // Date (empty: x-ms-date is sent), then the conditional headers when the request has them, and Range.
            b.Append('\n');
            foreach (string h in new string[] { "If-Modified-Since", "If-Match", "If-None-Match", "If-Unmodified-Since", "Range" })
            {
                string v;
                b.Append(c.Headers.TryGetValue(h, out v) ? v : "").Append('\n');
            }
            List<string> names = new List<string>();
            foreach (string k in c.Headers.Keys) if (k.StartsWith("x-ms-", StringComparison.OrdinalIgnoreCase)) names.Add(k.ToLowerInvariant());
            names.Sort(StringComparer.Ordinal);
            foreach (string n in names) b.Append(n).Append(':').Append(c.Headers[n].Trim()).Append('\n');
            b.Append('/').Append(account).Append(new Uri(c.Url).AbsolutePath);
            Dictionary<string, string> q = Query(c.Url);
            List<string> keys = new List<string>(q.Keys);
            keys.Sort(StringComparer.Ordinal);
            foreach (string k in keys) b.Append('\n').Append(k).Append(':').Append(q[k]);
            return b.ToString();
        }

        public static void Sign(WebCall c, string account, string key, DateTime nowUtc)
        {
            c.Headers["x-ms-date"] = nowUtc.ToUniversalTime().ToString("R", CultureInfo.InvariantCulture);
            c.Headers["x-ms-version"] = SasLinks.Version;
            c.Headers["Authorization"] = "SharedKey " + account + ":" + SasLinks.Sign(StringToSign(c, account), key);
        }
    }

    // One stored access policy. Start and Expiry are kept as the service wrote them, so policies TrackVice did not make
    // are written back unchanged.
    public sealed class AccessPolicy
    {
        public string Id = "", Start = "", Expiry = "", Permission = "";
    }

    // Get and Set Container ACL. Set replaces every policy of the container, and leaves it private.
    public static class ContainerAcl
    {
        // At most five policies on a container.
        public const int Max = 5;
        public const int MaxXml = 65536;

        // A request signed with the account key goes only to the blob address of the account, for a container name.
        static string Base(OwnStorage own, string container)
        {
            StorageTrust.RequireEndpoint(own);
            string problem = BlobContainers.Problem(container);
            if (problem != null) throw new SetupException(problem);
            return own.BlobEndpoint.TrimEnd('/') + "/" + container;
        }

        static string Url(OwnStorage own, string container)
        {
            return Base(own, container) + "?restype=container&comp=acl";
        }

        public static string Xml(List<AccessPolicy> list)
        {
            StringBuilder b = new StringBuilder("<?xml version=\"1.0\" encoding=\"utf-8\"?><SignedIdentifiers>");
            foreach (AccessPolicy p in list)
            {
                b.Append("<SignedIdentifier><Id>").Append(SecurityElement.Escape(p.Id)).Append("</Id><AccessPolicy>");
                if (p.Start.Length > 0) b.Append("<Start>").Append(SecurityElement.Escape(p.Start)).Append("</Start>");
                if (p.Expiry.Length > 0) b.Append("<Expiry>").Append(SecurityElement.Escape(p.Expiry)).Append("</Expiry>");
                if (p.Permission.Length > 0) b.Append("<Permission>").Append(SecurityElement.Escape(p.Permission)).Append("</Permission>");
                b.Append("</AccessPolicy></SignedIdentifier>");
            }
            return b.Append("</SignedIdentifiers>").ToString();
        }

        public static List<AccessPolicy> Parse(string xml)
        {
            List<AccessPolicy> l = new List<AccessPolicy>();
            string t = (xml ?? "").Trim().TrimStart('﻿');
            if (t.Length == 0) return l;
            // A container has at most five policies, so a long answer is not one. A document type is refused, so no
            // entity is expanded or fetched.
            if (t.Length > MaxXml) throw new XmlException("The access policies are too long.");
            XmlDocument d = new XmlDocument();
            d.XmlResolver = null;
            XmlReaderSettings set = new XmlReaderSettings();
            set.DtdProcessing = DtdProcessing.Prohibit;
            set.XmlResolver = null;
            using (XmlReader r = XmlReader.Create(new System.IO.StringReader(t), set)) d.Load(r);
            foreach (XmlNode n in d.SelectNodes("/SignedIdentifiers/SignedIdentifier"))
            {
                AccessPolicy p = new AccessPolicy();
                p.Id = Text(n, "Id");
                p.Start = Text(n, "AccessPolicy/Start");
                p.Expiry = Text(n, "AccessPolicy/Expiry");
                p.Permission = Text(n, "AccessPolicy/Permission");
                if (p.Id.Length > 0) l.Add(p);
            }
            return l;
        }

        static string Text(XmlNode n, string path)
        {
            XmlNode x = n.SelectSingleNode(path);
            return x == null ? "" : x.InnerText.Trim();
        }

        static SetupException Fail(WebReply r, OwnStorage own, string container, string doing)
        {
            string code = r.Header("x-ms-error-code") ?? "";
            string tail = " (HTTP " + r.Status + (code.Length > 0 ? ", " + code : "") + ").";
            if (r.Status == 404) return new SetupException("The container " + container + " is not in " + own.Account + tail, r.Status, code);
            if (r.Status == 403) return new SetupException("The storage account " + own.Account + " refused the account key" + tail + " If the key was rotated, set up Hosted storage again.", r.Status, code);
            return new SetupException("Could not " + doing + " of the container " + container + tail, r.Status, code);
        }

        public static List<AccessPolicy> Get(IWeb web, OwnStorage own, string container, DateTime nowUtc)
        {
            WebCall c = new WebCall();
            c.Url = Url(own, container);
            SharedKey.Sign(c, own.Account, own.Key, nowUtc);
            WebReply r = web.Send(c);
            if (r.Status != 200) throw Fail(r, own, container, "read the access policies");
            try { return Parse(r.Text); }
            catch (XmlException) { throw new SetupException("The access policies of the container " + container + " could not be read."); }
        }

        public static void Set(IWeb web, OwnStorage own, string container, List<AccessPolicy> list, DateTime nowUtc)
        {
            if (list.Count > Max) throw new SetupException("The container " + container + " would have " + list.Count + " access policies. Azure allows " + Max + ".");
            WebCall c = new WebCall();
            c.Method = "PUT";
            c.Url = Url(own, container);
            // No body removes every policy.
            if (list.Count > 0)
            {
                c.ContentType = "application/xml";
                c.Body = new UTF8Encoding(false).GetBytes(Xml(list));
            }
            SharedKey.Sign(c, own.Account, own.Key, nowUtc);
            WebReply r = web.Send(c);
            if (r.Status < 200 || r.Status > 299) throw Fail(r, own, container, "set the access policies");
        }

        // Deletes the container and everything in it. False when it was not there.
        public static bool Delete(IWeb web, OwnStorage own, string container, DateTime nowUtc)
        {
            WebCall c = new WebCall();
            c.Method = "DELETE";
            c.Url = Base(own, container) + "?restype=container";
            SharedKey.Sign(c, own.Account, own.Key, nowUtc);
            WebReply r = web.Send(c);
            if (r.Status == 202 || r.Status == 200) return true;
            if (r.Status == 404) return false;
            throw Fail(r, own, container, "delete everything");
        }
    }

    // A service SAS that takes its permissions, start and expiry from a stored access policy: the link carries si= and
    // leaves those out, so removing the policy stops every link signed with it at once.
    public static class PolicySas
    {
        public static string StringToSign(string resource, string identifier, string protocol, string version, string kind)
        {
            return string.Join("\n", new string[] {
                "", "", "", resource, identifier, "", protocol ?? "", version, kind, "", "", "", "", "", "", "" });
        }

        public static string Container(string blobEndpoint, string account, string container, string identifier, string key)
        {
            string sig = SasLinks.Sign(StringToSign("/blob/" + account + "/" + container, identifier, "https", SasLinks.Version, "c"), key);
            return blobEndpoint.TrimEnd('/') + "/" + container + "?si=" + Uri.EscapeDataString(identifier) + "&spr=https&sv=" + SasLinks.Version + "&sr=c&sig=" + Uri.EscapeDataString(sig);
        }

        // One blob, such as TrackVice.exe for the install script, signed with a policy of its container.
        public static string Blob(string blobEndpoint, string account, string container, string blob, string identifier, string key)
        {
            string sig = SasLinks.Sign(StringToSign("/blob/" + account + "/" + container + "/" + blob, identifier, "https", SasLinks.Version, "b"), key);
            return blobEndpoint.TrimEnd('/') + "/" + container + "/" + Uri.EscapeDataString(blob) + "?si=" + Uri.EscapeDataString(identifier) + "&spr=https&sv=" + SasLinks.Version + "&sr=b&sig=" + Uri.EscapeDataString(sig);
        }
    }

    // The two stored access policies on trackvice-agent: agent-read (Read) for the agents' updates and diagnostics
    // requests, which goes into every customer code, and agent-publish (Create, Write) for Publish agent update on this
    // PC. As with the customers' containers, new links get new names (agent-read-2 ...), and the old names are removed,
    // so the old links stop. Links made before, without a policy, keep working until they expire: a policy cannot stop them.
    public sealed class AgentAccessLinks
    {
        public string Read = "", Write = "", Download = "", ReadPolicy = "", WritePolicy = "";
        public DateTime ExpiresUtc;
    }

    public static class AgentAccess
    {
        const int MaxGeneration = CustomerAccess.MaxGeneration;
        public const string Read = "agent-read", Publish = "agent-publish";
        public const string ReadPerms = "r", PublishPerms = "cw";

        public static int Generation(string id)
        {
            foreach (string b in new string[] { Read, Publish })
            {
                if (id == b) return 1;
                long n;
                // A number above MaxGeneration (put there by hand) still counts as TrackVice's, so it is removed, and gen++ cannot overflow.
                if (id.StartsWith(b + "-", StringComparison.Ordinal) && id.Length - b.Length - 1 <= 12 && long.TryParse(id.Substring(b.Length + 1), NumberStyles.None, CultureInfo.InvariantCulture, out n) && n > 1) return (int)Math.Min(n, MaxGeneration);
            }
            return 0;
        }

        // The policies with TrackVice's agent policies replaced by a new pair. Others are kept as they are.
        public static List<AccessPolicy> Replace(List<AccessPolicy> have, DateTime nowUtc, int days, out string read, out string publish)
        {
            return Replace(have, nowUtc, days, 0, out read, out publish);
        }

        // As CustomerAccess.Replace: graceDays above 0 keeps the last pair for that many days.
        public static List<AccessPolicy> Replace(List<AccessPolicy> have, DateTime nowUtc, int days, int graceDays, out string read, out string publish)
        {
            List<AccessPolicy> l = new List<AccessPolicy>();
            int gen = 0;
            foreach (AccessPolicy p in have)
            {
                int g = Generation(p.Id);
                if (g > 0) gen = Math.Max(gen, g);
                else l.Add(p);
            }
            if (graceDays > 0)
                foreach (AccessPolicy p in have)
                    if (Generation(p.Id) == gen && gen > 0) l.Add(CustomerAccess.Limited(p, nowUtc.AddDays(graceDays)));
            gen = CustomerAccess.Next(gen);
            read = CustomerAccess.Name(Read, gen);
            publish = CustomerAccess.Name(Publish, gen);
            string st = SasLinks.Time(nowUtc.AddMinutes(-15)), se = SasLinks.Time(nowUtc.AddDays(days));
            AccessPolicy r = new AccessPolicy();
            r.Id = read; r.Start = st; r.Expiry = se; r.Permission = ReadPerms;
            AccessPolicy w = new AccessPolicy();
            w.Id = publish; w.Start = st; w.Expiry = se; w.Permission = PublishPerms;
            l.Add(r);
            l.Add(w);
            return l;
        }

        // Sets a new pair of policies on the agent container and signs the links with them. The links signed with the
        // earlier pair stop within 30 seconds.
        public static AgentAccessLinks Grant(IWeb web, OwnStorage own, string container, DateTime nowUtc, int days)
        {
            return Grant(web, own, container, nowUtc, days, 0);
        }

        public static AgentAccessLinks Grant(IWeb web, OwnStorage own, string container, DateTime nowUtc, int days, int graceDays)
        {
            if (string.IsNullOrEmpty(own.Key)) throw new SetupException("The account key of the storage is needed to sign the links.");
            List<AccessPolicy> have = ContainerAcl.Get(web, own, container, nowUtc);
            string read, publish;
            List<AccessPolicy> next = Replace(have, nowUtc, days, graceDays, out read, out publish);
            if (next.Count > ContainerAcl.Max)
                throw new SetupException("The container " + container + " has " + (next.Count - (graceDays > 0 ? 4 : 2)) + " access policies that TrackVice did not make. Azure allows " + ContainerAcl.Max + " in all, and TrackVice needs " + (graceDays > 0 ? 4 : 2) + (graceDays > 0 ? " to keep the old links for a while" : "") + ". Remove some in the Azure portal.");
            ContainerAcl.Set(web, own, container, next, nowUtc);
            AgentAccessLinks l = new AgentAccessLinks();
            l.ReadPolicy = read;
            l.WritePolicy = publish;
            l.Read = PolicySas.Container(own.BlobEndpoint, own.Account, container, read, own.Key);
            l.Write = PolicySas.Container(own.BlobEndpoint, own.Account, container, publish, own.Key);
            l.Download = PolicySas.Blob(own.BlobEndpoint, own.Account, container, FileSys.ExeName, read, own.Key);
            l.ExpiresUtc = nowUtc.AddDays(days);
            return l;
        }

        // The links of the agent policies that are on the container, signed again: nothing is written. Null when the container
        // has no valid agent policies (then Grant stops nothing).
        public static AgentAccessLinks SignExisting(IWeb web, OwnStorage own, string container, DateTime nowUtc)
        {
            if (string.IsNullOrEmpty(own.Key)) throw new SetupException("The account key of the storage is needed to sign the links.");
            AccessPolicy[] pair = ExistingLinks.ValidPair(ContainerAcl.Get(web, own, container, nowUtc), Read, Publish, container, nowUtc);
            if (pair == null) return null;
            AgentAccessLinks l = new AgentAccessLinks();
            l.ReadPolicy = pair[0].Id;
            l.WritePolicy = pair[1].Id;
            l.Read = PolicySas.Container(own.BlobEndpoint, own.Account, container, l.ReadPolicy, own.Key);
            l.Write = PolicySas.Container(own.BlobEndpoint, own.Account, container, l.WritePolicy, own.Key);
            l.Download = PolicySas.Blob(own.BlobEndpoint, own.Account, container, FileSys.ExeName, l.ReadPolicy, own.Key);
            DateTime? e = ExistingLinks.Time(pair[0].Expiry);
            l.ExpiresUtc = e ?? nowUtc.AddDays(365);
            return l;
        }

        // The account and key of a storage account as the access policy calls need them.
        public static OwnStorage Account(AzureAccount a, string key)
        {
            OwnStorage o = new OwnStorage();
            o.Account = a.Name;
            o.BlobEndpoint = string.IsNullOrEmpty(a.BlobEndpoint) ? "https://" + a.Name + ".blob.core.windows.net/" : a.BlobEndpoint;
            o.Key = key;
            return o;
        }
    }

    // New agent links for Hosted storage: new policies on trackvice-agent, so the read and publish links signed before stop,
    // and every saved customer code that held the old read link gets the new one. Devices keep uploading with their old
    // code; they only stop finding updates and diagnostics requests until they get the new code (Update the script in
    // Intune, or the task sequence package).
    // The customers whose script in Intune still holds the agent read link from before New agent links: the saved code
    // was changed on this PC, the script in Intune was not. Kept as one line of names; Check my setup shows a line to fix
    // until the script is put in Intune again from this PC (Customer code, Add customer, Set up a customer).
    public static class StaleScripts
    {
        public const string Pref = "AgentLinks.ScriptsToUpdate";
        const int MaxNames = 500;

        public static List<string> Parse(string value)
        {
            List<string> l = new List<string>();
            foreach (string n in (value ?? "").Split('\n'))
            {
                string t = n.Trim();
                if (t.Length > 0 && t.Length <= 200 && l.Count < MaxNames && !Has(l, t)) l.Add(t);
            }
            return l;
        }

        static bool Has(List<string> l, string name)
        {
            foreach (string x in l) if (string.Equals(x, name, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        public static bool Has(string value, string customer)
        {
            return Has(Parse(value), (customer ?? "").Trim());
        }

        public static string Add(string value, IEnumerable<string> customers)
        {
            List<string> l = Parse(value);
            foreach (string c in customers ?? new string[0])
            {
                string t = (c ?? "").Trim();
                if (t.Length > 0 && t.Length <= 200 && l.Count < MaxNames && !Has(l, t)) l.Add(t);
            }
            return string.Join("\n", l.ToArray());
        }

        public static string Remove(string value, string customer)
        {
            List<string> l = Parse(value);
            l.RemoveAll(delegate (string x) { return string.Equals(x, (customer ?? "").Trim(), StringComparison.OrdinalIgnoreCase); });
            return string.Join("\n", l.ToArray());
        }
    }

    public sealed class AgentLinksRenewal
    {
        public AgentAccessLinks Links;
        // The customers whose saved code was changed: their script must be given to the devices again.
        public readonly List<string> Changed = new List<string>();
        // The read link before had no policy, so it keeps working until it expires.
        public bool OldWithoutPolicy;

        // The copies in a Key Vault still hold the old read link: other PCs that get them would hand out codes that
        // cannot find updates. Says what to save again.
        public string VaultText()
        {
            return "If you keep your setup and customers in a Key Vault, save them again so other PCs get the new links: Settings > Customers > Save customers… for "
                + (Changed.Count > 0 ? string.Join(", ", Changed.ToArray()) : "the customers") + ", and Save my setup to the vault.";
        }

        public const string Explain = "Makes new access policies on " + Arm.AgentFiles + " and signs a new read link and publish link with them. The old ones stop within 30 seconds, also on devices: "
            + "until a device gets the new customer code it uploads as before but does not find new versions or Collect diagnostics requests. TrackVice puts the new read link in the customer codes it keeps; then update the script in Intune of each customer, and the task sequence package.";

        public static AgentLinksRenewal Make(IWeb web, OwnStorage own, ISecretStore secrets, IEnumerable<string> customers, DateTime nowUtc)
        {
            AgentLinksRenewal r = new AgentLinksRenewal();
            string oldRead = own.AgentRead;
            r.OldWithoutPolicy = !CustomerAccess.UsesPolicy(oldRead);
            r.Links = own.UsePolicies(web, nowUtc, true);
            own.Save(secrets);
            foreach (string name in customers ?? new string[0])
            {
                string code = CustomerCodes.Load(secrets, name);
                if (string.IsNullOrEmpty(code)) continue;
                CustomerCode c;
                try { c = CustomerCode.Parse(code); }
                catch (ArgumentException) { continue; }
                if (!string.Equals(c.Agent, oldRead, StringComparison.Ordinal)) continue;
                c.Agent = r.Links.Read;
                if (c.Problem() != null) continue;
                CustomerCodes.Save(secrets, name, c.ToString());
                r.Changed.Add(name);
            }
            return r;
        }
    }

    // The upload and viewer links of one customer of Hosted storage.
    public sealed class CustomerLinks
    {
        public string Container = "", Upload = "", Viewer = "", UploadPolicy = "", ViewerPolicy = "";
        public DateTime ExpiresUtc;
    }

    // The two stored access policies TrackVice keeps on each customer's container: upload (Create, Write) for the devices
    // and viewer (Read, List) for this PC. New links get new names, upload-2 and viewer-2 and so on, because a link
    // follows the name of its policy: the old names are removed, so the old links stop.
    public static class CustomerAccess
    {
        // The highest number in a policy name. New links after that are refused: the names would come back, and a name
        // that comes back would make links signed with it long ago work again.
        public const int MaxGeneration = 1000000;

        public static int Next(int gen)
        {
            if (gen >= MaxGeneration) throw new SetupException("The access policies have been renewed " + MaxGeneration + " times. Remove TrackVice's policies of the container in the Azure portal, then make new links.");
            return gen + 1;
        }

        public const string Upload = "upload", Viewer = "viewer";
        public const string UploadPerms = "cw", ViewerPerms = "rl";
        // Azure takes up to 30 seconds to put a new policy in force.
        public const int PolicyDelaySeconds = 30;

        // 1 for upload or viewer, n for upload-n or viewer-n, 0 for a policy TrackVice did not make.
        public static int Generation(string id)
        {
            foreach (string b in new string[] { Upload, Viewer })
            {
                if (id == b) return 1;
                long n;
                // A number above MaxGeneration (put there by hand) still counts as TrackVice's, so it is removed, and gen++ cannot overflow.
                if (id.StartsWith(b + "-", StringComparison.Ordinal) && id.Length - b.Length - 1 <= 12 && long.TryParse(id.Substring(b.Length + 1), NumberStyles.None, CultureInfo.InvariantCulture, out n) && n > 1) return (int)Math.Min(n, MaxGeneration);
            }
            return 0;
        }

        public static string Name(string baseName, int generation)
        {
            return generation <= 1 ? baseName : baseName + "-" + generation.ToString(CultureInfo.InvariantCulture);
        }

        // The policies of the container with TrackVice's replaced by a new pair. Others are kept as they are.
        public static List<AccessPolicy> Replace(List<AccessPolicy> have, DateTime nowUtc, int days, out string upload, out string viewer)
        {
            return Replace(have, nowUtc, days, 0, out upload, out viewer);
        }

        // With graceDays above 0 the pair of the highest generation is kept too, ending at the first of its own end and
        // nowUtc + graceDays, so devices with the old code have that long to get the new one. Older generations go.
        public static List<AccessPolicy> Replace(List<AccessPolicy> have, DateTime nowUtc, int days, int graceDays, out string upload, out string viewer)
        {
            List<AccessPolicy> l = new List<AccessPolicy>();
            int gen = 0;
            foreach (AccessPolicy p in have)
            {
                int g = Generation(p.Id);
                if (g > 0) gen = Math.Max(gen, g);
                else l.Add(p);
            }
            if (graceDays > 0)
                foreach (AccessPolicy p in have)
                    if (Generation(p.Id) == gen && gen > 0) l.Add(Limited(p, nowUtc.AddDays(graceDays)));
            gen = CustomerAccess.Next(gen);
            upload = Name(Upload, gen);
            viewer = Name(Viewer, gen);
            string st = SasLinks.Time(nowUtc.AddMinutes(-15)), se = SasLinks.Time(nowUtc.AddDays(days));
            l.Add(Policy(upload, st, se, UploadPerms));
            l.Add(Policy(viewer, st, se, ViewerPerms));
            return l;
        }

        // A copy of a policy that ends no later than the given time.
        public static AccessPolicy Limited(AccessPolicy p, DateTime endUtc)
        {
            AccessPolicy c = new AccessPolicy();
            c.Id = p.Id; c.Start = p.Start; c.Expiry = p.Expiry; c.Permission = p.Permission;
            DateTime? e = ExistingLinks.Time(p.Expiry);
            if (e == null || e.Value > endUtc) c.Expiry = SasLinks.Time(endUtc);
            return c;
        }

        static AccessPolicy Policy(string id, string start, string expiry, string perms)
        {
            AccessPolicy p = new AccessPolicy();
            p.Id = id;
            p.Start = start;
            p.Expiry = expiry;
            p.Permission = perms;
            return p;
        }

        // Sets a new pair of policies on the container and signs the two links with them. A container made a moment ago
        // has no policies, so they are not read first.
        public static CustomerLinks Grant(IWeb web, OwnStorage own, string container, bool justMade, DateTime nowUtc, int days)
        {
            return Grant(web, own, container, justMade, nowUtc, days, 0);
        }

        public static CustomerLinks Grant(IWeb web, OwnStorage own, string container, bool justMade, DateTime nowUtc, int days, int graceDays)
        {
            if (string.IsNullOrEmpty(own.Key)) throw new SetupException("The account key of Hosted storage is needed to sign the links.");
            List<AccessPolicy> have = justMade ? new List<AccessPolicy>() : ContainerAcl.Get(web, own, container, nowUtc);
            string up, view;
            List<AccessPolicy> next = Replace(have, nowUtc, days, graceDays, out up, out view);
            if (next.Count > ContainerAcl.Max)
                throw new SetupException("The container " + container + " has " + (next.Count - (graceDays > 0 ? 4 : 2)) + " access policies that TrackVice did not make. Azure allows " + ContainerAcl.Max + " in all, and TrackVice needs " + (graceDays > 0 ? 4 : 2) + (graceDays > 0 ? " to keep the old links for a while" : "") + ". Remove some in the Azure portal.");
            ContainerAcl.Set(web, own, container, next, nowUtc);
            CustomerLinks l = new CustomerLinks();
            l.Container = container;
            l.UploadPolicy = up;
            l.ViewerPolicy = view;
            l.Upload = PolicySas.Container(own.BlobEndpoint, own.Account, container, up, own.Key);
            l.Viewer = PolicySas.Container(own.BlobEndpoint, own.Account, container, view, own.Key);
            l.ExpiresUtc = nowUtc.AddDays(days);
            return l;
        }

        // The upload and viewer links of the policies that are on the container, signed again: nothing is written. Null when
        // the container has no valid TrackVice policies (then Grant stops nothing).
        public static CustomerLinks SignExisting(IWeb web, OwnStorage own, string container, DateTime nowUtc)
        {
            if (string.IsNullOrEmpty(own.Key)) throw new SetupException("The account key of Hosted storage is needed to sign the links.");
            AccessPolicy[] pair = ExistingLinks.ValidPair(ContainerAcl.Get(web, own, container, nowUtc), Upload, Viewer, container, nowUtc);
            if (pair == null) return null;
            CustomerLinks l = new CustomerLinks();
            l.Container = container;
            l.UploadPolicy = pair[0].Id;
            l.ViewerPolicy = pair[1].Id;
            l.Upload = PolicySas.Container(own.BlobEndpoint, own.Account, container, l.UploadPolicy, own.Key);
            l.Viewer = PolicySas.Container(own.BlobEndpoint, own.Account, container, l.ViewerPolicy, own.Key);
            DateTime? e = ExistingLinks.Time(pair[0].Expiry);
            l.ExpiresUtc = e ?? nowUtc.AddDays(AddCustomerRun.LinkDays);
            return l;
        }

        // Removes TrackVice's policies, so every link of the customer stops, and deletes the container only when asked.
        public static List<string> Remove(IWeb web, OwnStorage own, string container, bool deleteContainer, DateTime nowUtc)
        {
            if (string.IsNullOrEmpty(own.Key)) throw new SetupException("The account key of Hosted storage is needed to remove the links.");
            List<string> done = new List<string>();
            List<AccessPolicy> have = null;
            try { have = ContainerAcl.Get(web, own, container, nowUtc); }
            catch (SetupException ex) { if (ex.Status != 404) throw; }
            if (have == null) done.Add("The container " + container + " is not in " + own.Account + ", so no link can reach it");
            else
            {
                List<AccessPolicy> keep = new List<AccessPolicy>();
                List<string> gone = new List<string>();
                foreach (AccessPolicy p in have)
                {
                    if (Generation(p.Id) > 0) gone.Add(p.Id);
                    else keep.Add(p);
                }
                if (gone.Count > 0)
                {
                    ContainerAcl.Set(web, own, container, keep, nowUtc);
                    done.Add("Removed the access policies " + string.Join(" and ", gone.ToArray()) + " of " + container + ". Its links stop within 30 seconds");
                }
                else done.Add("The container " + container + " had no access policies of TrackVice");
            }
            if (deleteContainer && have != null)
            {
                bool deleted = ContainerDelete(web, own, container, nowUtc);
                done.Add(deleted ? "Deleted the container " + container + " with all its data" : "The container " + container + " was deleted already");
            }
            return done;
        }

        static bool ContainerDelete(IWeb web, OwnStorage own, string container, DateTime nowUtc)
        {
            return ContainerAcl.Delete(web, own, container, nowUtc);
        }

        // The tv- container in Hosted storage that a link points at, or null for a link elsewhere, such as the customer's own Azure.
        public static string ContainerOf(OwnStorage own, string link)
        {
            if (own == null || string.IsNullOrEmpty(link)) return null;
            Uri u, ep;
            if (!Uri.TryCreate(link, UriKind.Absolute, out u) || !Uri.TryCreate(own.BlobEndpoint, UriKind.Absolute, out ep)) return null;
            if (!string.Equals(u.Host, ep.Host, StringComparison.OrdinalIgnoreCase)) return null;
            string path = u.AbsolutePath.Trim('/');
            if (path.IndexOf('/') >= 0 || !path.StartsWith(StorageSecurity.Prefix, StringComparison.Ordinal)) return null;
            return BlobContainers.Problem(path) == null ? path : null;
        }

        // True when the link names a stored access policy.
        public static bool UsesPolicy(string link)
        {
            int q = (link ?? "").IndexOf('?');
            if (q < 0) return false;
            foreach (string p in link.Substring(q + 1).Split('&')) if (p.StartsWith("si=", StringComparison.Ordinal)) return true;
            return false;
        }
    }

    // New links for a customer whose data is in its own Azure, as Set up a customer makes it: signed in to Azure in the
    // customer's tenant, new policies on trackvice (upload, viewer) and on trackvice-agent (agent-read, agent-publish) of
    // its storage account, as the Storage step signs them, and a new customer code. Nothing goes to Hosted storage.
    public sealed class CustomerStorageRenewal
    {
        public CustomerCode Code;
        public CustomerLinks Links;
        // The new publish link of trackvice-agent, for Publish agent update, or empty when the code reads updates elsewhere.
        public string Publish = "";
        public string Account = "";
        public bool OldLinksWithoutPolicy;
        // Days the links before keep working, or 0 to stop them at once (the default).
        public int GraceDays;
        // For GetExisting: when the links were made.
        public DateTime MadeUtc;
        // What was found in trackvice-agent, and done there (AgentPlace): the running TrackVice is published over an
        // older one. Null when it was not looked at. PlaceProblem is why it could not be, or empty.
        public PlaceLook Place;
        public string PlaceProblem = "";

        // The one line for the window about the version there, or empty.
        public string PlaceLine
        {
            get { return Place != null ? Place.Line : PlaceProblem.Length > 0 ? "The TrackVice version in " + Account + "/" + Arm.AgentFiles + " could not be checked: " + PlaceProblem : ""; }
        }

        // The storage account in the customer's Azure that the code uploads to, or null when it is not one of those:
        // a link to the container trackvice of an account that is not Hosted storage.
        public static string AccountOf(string code, OwnStorage own)
        {
            CustomerCode c;
            try { c = CustomerCode.Parse(code); }
            catch (Exception) { return null; }
            string a = StorageFinder.AccountOf(c.Upload);
            if (a == null || (own != null && string.Equals(a, own.Account, StringComparison.OrdinalIgnoreCase))) return null;
            Uri u;
            if (!Uri.TryCreate(c.Upload, UriKind.Absolute, out u) || u.AbsolutePath.Trim('/') != Arm.Sessions) return null;
            return a;
        }

        static AzureAccount FindAccount(Arm arm, string name)
        {
            AzureAccount acct = null;
            foreach (AzureSubscription s in arm.Subscriptions())
            {
                List<AzureAccount> l;
                try { l = arm.StorageAccounts(s.Id); }
                catch (SetupException) { continue; }
                foreach (AzureAccount a in l) if (string.Equals(a.Name, name, StringComparison.OrdinalIgnoreCase)) acct = a;
                if (acct != null) break;
            }
            if (acct == null) throw new SetupException("The storage account " + name + " is not in the subscriptions your account sees in this tenant. Sign in to the customer's tenant with an account that has Storage Account Contributor on it.");
            return acct;
        }

        // The links of the policies that are on the account now, signed again, with nothing written to it: for a PC whose
        // customer code is older than a renewal done elsewhere. The new code holds the newest links.
        public static CustomerStorageRenewal GetExisting(Arm arm, IWeb web, OwnStorage own, string code, DateTime nowUtc)
        {
            string name = AccountOf(code, own);
            if (name == null) throw new SetupException("This customer's data is not in a storage account of its own, so these are not its links.");
            AzureAccount acct = FindAccount(arm, name);
            OwnStorage o = AgentAccess.Account(acct, arm.Key(acct));
            CustomerCode c = CustomerCode.Parse(code);
            bool agentHere = string.Equals(StorageFinder.AccountOf(c.Agent), acct.Name, StringComparison.OrdinalIgnoreCase);
            ExistingLinks found = ExistingLinks.Find(web, o, agentHere, nowUtc);
            if (found == null) throw new SetupException("The storage account " + acct.Name + " has no TrackVice links to use. Make new links instead.");
            CustomerStorageRenewal r = new CustomerStorageRenewal();
            r.Account = acct.Name;
            r.Links = found.AsCustomerLinks(Arm.Sessions);
            c.Upload = r.Links.Upload;
            if (agentHere) { c.Agent = found.Links.UpdateRead; r.Publish = found.Links.Publish; }
            string p = c.Problem();
            if (p != null) throw new SetupException(p);
            r.Code = c;
            r.MadeUtc = found.MadeUtc;
            return r;
        }

        public static CustomerStorageRenewal Make(Arm arm, IWeb web, OwnStorage own, string code, DateTime nowUtc)
        {
            return Make(arm, web, own, code, nowUtc, null, null, null);
        }

        // With exe, its version and the update keys of this PC, trackvice-agent is brought up to the running TrackVice
        // too, when it holds an older version (or this one without its exe). A newer one, or latest.json signed with
        // another key, is kept; Check my setup has Publish for that. A failure there does not undo the new links.
        public static CustomerStorageRenewal Make(Arm arm, IWeb web, OwnStorage own, string code, DateTime nowUtc, byte[] exe, string version, IUpdateKeyStore keys)
        {
            return Make(arm, web, own, code, nowUtc, exe, version, keys, 0);
        }

        // graceDays above 0 keeps the links before working for that many days (at most), as the owner asked.
        public static CustomerStorageRenewal Make(Arm arm, IWeb web, OwnStorage own, string code, DateTime nowUtc, byte[] exe, string version, IUpdateKeyStore keys, int graceDays)
        {
            string name = AccountOf(code, own);
            if (name == null) throw new SetupException("This customer's data is not in a storage account of its own, so these are not its links.");
            AzureAccount acct = FindAccount(arm, name);
            OwnStorage o = AgentAccess.Account(acct, arm.Key(acct));
            CustomerCode c = CustomerCode.Parse(code);
            CustomerStorageRenewal r = new CustomerStorageRenewal();
            r.Account = acct.Name;
            r.OldLinksWithoutPolicy = !CustomerAccess.UsesPolicy(c.Upload);
            r.GraceDays = graceDays;
            r.Links = CustomerAccess.Grant(web, o, Arm.Sessions, false, nowUtc, AddCustomerRun.LinkDays, graceDays);
            c.Upload = r.Links.Upload;
            if (string.Equals(StorageFinder.AccountOf(c.Agent), acct.Name, StringComparison.OrdinalIgnoreCase))
            {
                AgentAccessLinks g = AgentAccess.Grant(web, o, Arm.AgentFiles, nowUtc, AddCustomerRun.LinkDays, graceDays);
                c.Agent = g.Read;
                r.Publish = g.Write;
            }
            string p = c.Problem();
            if (p != null) throw new SetupException(p);
            r.Code = c;
            if (r.Publish.Length > 0 && exe != null && SemVer.IsValid(version) && keys != null)
            {
                try
                {
                    using (RSACryptoServiceProvider k = UpdateKeys.Load(keys))
                    {
                        if (k != null)
                        {
                            // Signed with the key for this only: the new access policies take up to 30 seconds to work.
                            string box = SasLinks.Container(acct.BlobEndpoint, acct.Name, Arm.AgentFiles, "rcw", nowUtc.AddMinutes(-15), nowUtc.AddHours(2), o.Key);
                            r.Place = AgentPlace.Ensure(new WebContainer(web, box), exe, version, k, nowUtc, false, acct.Name);
                        }
                    }
                }
                catch (Exception ex) { r.Place = null; r.PlaceProblem = ex.Message; }
            }
            return r;
        }

        // Keeps the new code, the viewer link, the publish link and the end of the links on this PC. The book is saved by the caller.
        public void Keep(ISecretStore secrets, CustomerBook book, string customer)
        {
            CustomerCodes.Save(secrets, customer, Code.ToString());
            if (Publish.Length > 0) secrets.Save(UpdateLocations.PublishSecret(customer), Publish);
            SetupCheck.LinkEnds.Save(secrets, customer, Links.ExpiresUtc);
            // This PC made them: no renewal elsewhere is waiting.
            LinkRotation.Seen.Forget(secrets, customer);
            Customer have = book != null ? book.Find(customer) : null;
            if (have == null) return;
            Customer c = have.Copy();
            c.AgentLocation = Links.Viewer;
            book.Update(have.Name, c);
        }
    }

    // New links for a customer of Hosted storage: new policies, and a new customer code with the new upload link.
    public sealed class CustomerRenewal
    {
        public CustomerCode Code;
        public CustomerLinks Links;
        // True when the links before were signed without a policy, so they keep working until they expire.
        public bool OldLinksWithoutPolicy;

        // New code with the links of the policies that are on the container now, signed again. Nothing is written.
        public static CustomerRenewal GetExisting(IWeb web, OwnStorage own, string code, DateTime nowUtc)
        {
            CustomerCode c = CustomerCode.Parse(code);
            string container = CustomerAccess.ContainerOf(own, c.Upload);
            if (container == null) throw new SetupException("This customer's data is not in Hosted storage " + own.Account + ", so TrackVice cannot get links for it.");
            List<AccessPolicy> have = ContainerAcl.Get(web, own, container, nowUtc);
            AccessPolicy up = ExistingLinks.Highest(have, CustomerAccess.Upload), view = ExistingLinks.Highest(have, CustomerAccess.Viewer);
            if (up == null || view == null) throw new SetupException("The container " + container + " has no TrackVice links to use. Make new links instead.");
            CustomerRenewal r = new CustomerRenewal();
            CustomerLinks l = new CustomerLinks();
            l.Container = container;
            l.UploadPolicy = up.Id;
            l.ViewerPolicy = view.Id;
            l.Upload = PolicySas.Container(own.BlobEndpoint, own.Account, container, up.Id, own.Key);
            l.Viewer = PolicySas.Container(own.BlobEndpoint, own.Account, container, view.Id, own.Key);
            DateTime? e = ExistingLinks.Time(up.Expiry);
            l.ExpiresUtc = e ?? nowUtc.AddDays(AddCustomerRun.LinkDays);
            r.Links = l;
            c.Upload = l.Upload;
            string p = c.Problem();
            if (p != null) throw new SetupException(p);
            r.Code = c;
            return r;
        }

        public static CustomerRenewal Make(IWeb web, OwnStorage own, string code, DateTime nowUtc)
        {
            CustomerCode c = CustomerCode.Parse(code);
            string container = CustomerAccess.ContainerOf(own, c.Upload);
            if (container == null) throw new SetupException("This customer's data is not in Hosted storage " + own.Account + ", so TrackVice cannot make new links for it.");
            CustomerRenewal r = new CustomerRenewal();
            r.OldLinksWithoutPolicy = !CustomerAccess.UsesPolicy(c.Upload);
            r.Links = CustomerAccess.Grant(web, own, container, false, nowUtc, AddCustomerRun.LinkDays);
            c.Upload = r.Links.Upload;
            string p = c.Problem();
            if (p != null) throw new SetupException(p);
            r.Code = c;
            return r;
        }
    }

    // The links TrackVice made before, signed again from the policies that are on the containers. Nothing is written to
    // the account: no policy is added, changed or removed, so every link and customer code made before keeps working.
    public sealed class ExistingLinks
    {
        public AgentLinks Links;
        // When the links were made (the start of their policies plus the 15 minutes they start early).
        public DateTime MadeUtc;

        public static DateTime? Time(string s)
        {
            DateTime t;
            if (string.IsNullOrEmpty(s)) return null;
            return DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out t) ? DateTime.SpecifyKind(t, DateTimeKind.Utc) : (DateTime?)null;
        }

        // The newest pair of TrackVice's policies (first and second base name) when both are there and still valid, to sign
        // the links again with. Null when none of TrackVice's policies is valid any more, so new ones stop nothing. Throws
        // when only part of a valid pair is there: replacing it would stop links in use, so only a confirmed New links may.
        public static AccessPolicy[] ValidPair(List<AccessPolicy> have, string first, string second, string container, DateTime nowUtc)
        {
            AccessPolicy a = Highest(have, first), b = Highest(have, second);
            bool va = Valid(a, nowUtc), vb = Valid(b, nowUtc);
            if (va && vb) return new AccessPolicy[] { a, b };
            if (!va && !vb) return null;
            throw new SetupException("The container " + container + " has links of TrackVice that are in use, but not both of " + first + " and " + second + ". Nothing was changed. To replace them, use New links; the links in use stop then.");
        }

        static bool Valid(AccessPolicy p, DateTime nowUtc)
        {
            if (p == null) return false;
            DateTime? e = Time(p.Expiry);
            return !e.HasValue || e.Value > nowUtc;
        }

        // The TrackVice policy of the highest generation of one kind (upload, viewer, agent-read, agent-publish), or null.
        public static AccessPolicy Highest(List<AccessPolicy> have, string baseName)
        {
            AccessPolicy best = null;
            int bestGen = 0;
            foreach (AccessPolicy p in have)
            {
                int g = baseName == CustomerAccess.Upload || baseName == CustomerAccess.Viewer ? CustomerAccess.Generation(p.Id) : AgentAccess.Generation(p.Id);
                if (g == 0 || !(p.Id == baseName || p.Id.StartsWith(baseName + "-", StringComparison.Ordinal))) continue;
                if (g > bestGen) { best = p; bestGen = g; }
            }
            return best;
        }

        public CustomerLinks AsCustomerLinks(string container)
        {
            CustomerLinks c = new CustomerLinks();
            c.Container = container;
            c.Upload = Links.Upload;
            c.Viewer = Links.Viewer;
            c.UploadPolicy = LinkRotation.PolicyOf(Links.Upload) ?? "";
            c.ViewerPolicy = LinkRotation.PolicyOf(Links.Viewer) ?? "";
            c.ExpiresUtc = Links.ExpiresUtc;
            return c;
        }

        // True when the list holds any policy TrackVice made on a customer's container.
        public static bool HasAny(List<AccessPolicy> have)
        {
            foreach (AccessPolicy p in have) if (CustomerAccess.Generation(p.Id) > 0 || AgentAccess.Generation(p.Id) > 0) return true;
            return false;
        }

        static AccessPolicy Need(List<AccessPolicy> have, string name, string container, DateTime nowUtc)
        {
            AccessPolicy p = Highest(have, name);
            if (p == null) throw new SetupException("The container " + container + " has TrackVice policies, but no " + name + " policy. TrackVice cannot sign its links without changing the account. Make new links in Customer code, which asks first.");
            DateTime? end = Time(p.Expiry);
            if (end != null && end.Value <= nowUtc) throw new SetupException("The access policy " + p.Id + " of " + container + " ended on " + end.Value.ToString("d MMMM yyyy", CultureInfo.InvariantCulture) + ". Make new links in Customer code, which asks first.");
            return p;
        }

        // Signs the links from the policies of the two containers (agent may be empty for an account with only trackvice).
        public static ExistingLinks Sign(OwnStorage o, List<AccessPolicy> sessions, List<AccessPolicy> agent, DateTime nowUtc)
        {
            AccessPolicy up = Need(sessions, CustomerAccess.Upload, Arm.Sessions, nowUtc), view = Need(sessions, CustomerAccess.Viewer, Arm.Sessions, nowUtc);
            ExistingLinks r = new ExistingLinks();
            AgentLinks l = new AgentLinks();
            l.Upload = PolicySas.Container(o.BlobEndpoint, o.Account, Arm.Sessions, up.Id, o.Key);
            l.Viewer = PolicySas.Container(o.BlobEndpoint, o.Account, Arm.Sessions, view.Id, o.Key);
            DateTime? e = Time(up.Expiry), e2 = Time(view.Expiry);
            DateTime end = e ?? DateTime.MaxValue;
            if (e2 != null && e2.Value < end) end = e2.Value;
            DateTime? start = Time(up.Start);
            if (agent != null)
            {
                AccessPolicy read = Need(agent, AgentAccess.Read, Arm.AgentFiles, nowUtc), pub = Need(agent, AgentAccess.Publish, Arm.AgentFiles, nowUtc);
                l.UpdateRead = PolicySas.Container(o.BlobEndpoint, o.Account, Arm.AgentFiles, read.Id, o.Key);
                l.Publish = PolicySas.Container(o.BlobEndpoint, o.Account, Arm.AgentFiles, pub.Id, o.Key);
                l.Download = PolicySas.Blob(o.BlobEndpoint, o.Account, Arm.AgentFiles, FileSys.ExeName, read.Id, o.Key);
                DateTime? e3 = Time(read.Expiry), e4 = Time(pub.Expiry);
                if (e3 != null && e3.Value < end) end = e3.Value;
                if (e4 != null && e4.Value < end) end = e4.Value;
            }
            else
            {
                l.UpdateRead = ""; l.Publish = ""; l.Download = "";
            }
            if (end == DateTime.MaxValue) end = nowUtc.AddDays(AddCustomerRun.LinkDays);
            l.ExpiresUtc = end;
            l.Revocable = true;
            r.Links = l;
            r.MadeUtc = start != null ? start.Value.AddMinutes(15) : nowUtc;
            return r;
        }

        // Reads both containers (no write) and signs the links. Null when the account has no TrackVice policy on trackvice:
        // nothing was made there before. Throws when it has some but not a whole set.
        public static ExistingLinks Find(IWeb web, OwnStorage o, bool agentContainer, DateTime nowUtc)
        {
            List<AccessPolicy> sessions;
            try { sessions = ContainerAcl.Get(web, o, Arm.Sessions, nowUtc); }
            catch (SetupException ex) { if (ex.Status == 404) return null; throw; }
            List<AccessPolicy> agent = null;
            if (agentContainer)
            {
                try { agent = ContainerAcl.Get(web, o, Arm.AgentFiles, nowUtc); }
                catch (SetupException ex) { if (ex.Status != 404) throw; agent = new List<AccessPolicy>(); }
            }
            if (!HasAny(sessions) && (agent == null || !HasAny(agent))) return null;
            return Sign(o, sessions, agent, nowUtc);
        }
    }

    // A renewal done on another PC: the link in the customer code names a policy that is not on the container any more,
    // and a newer one is.
    public sealed class RotationLook
    {
        public bool Renewed;
        public DateTime MadeUtc;
        public string Line = "";
    }

    public static class LinkRotation
    {
        public static string PolicyOf(string link)
        {
            int q = (link ?? "").IndexOf('?');
            if (q < 0) return null;
            foreach (string p in link.Substring(q + 1).Split('&'))
                if (p.StartsWith("si=", StringComparison.Ordinal)) return Uri.UnescapeDataString(p.Substring(3));
            return null;
        }

        // The line for Check my setup, Overview and Watch. madeUtc is when the new links were made.
        public static string Line(DateTime? madeUtc)
        {
            string at = madeUtc != null && madeUtc.Value > DateTime.MinValue ? " at " + madeUtc.Value.ToLocalTime().ToString("HH:mm", CultureInfo.InvariantCulture) : "";
            return "The links were renewed on another PC" + at + ". This PC and devices with the old customer code use the old ones.";
        }

        // Azure refuses a link whose policy is gone with 403 and AuthenticationFailed.
        public static bool Refused(int status, string errorCode)
        {
            return status == 403 || string.Equals(errorCode, "AuthenticationFailed", StringComparison.OrdinalIgnoreCase);
        }

        // For a read that failed with this message (a store or Azure error): the line when it looks like a refused link,
        // else null. customer is used to show the time of the renewal when Check my setup or Get the new links saw it.
        public static string ForFailure(string message, ISecretStore secrets, string customer)
        {
            string m = message ?? "";
            if (m.IndexOf("AuthenticationFailed", StringComparison.OrdinalIgnoreCase) < 0 && !Rx403.IsMatch(m) && m.IndexOf("Server failed to authenticate", StringComparison.OrdinalIgnoreCase) < 0) return null;
            return Line(secrets != null && !string.IsNullOrEmpty(customer) ? Seen.Load(secrets, customer) : null);
        }

        // 403 as a status, not as part of another number or a time.
        static readonly System.Text.RegularExpressions.Regex Rx403 = new System.Text.RegularExpressions.Regex(@"(?<![\d:.])403(?![\d:])");

        public const string GetNewLinksTodo = "Open Customer code of the customer and choose Get the new links.";

        // The look at a list of policies: the link's policy is not there, and a newer generation of TrackVice's is.
        public static RotationLook Look(List<AccessPolicy> have, string link)
        {
            RotationLook r = new RotationLook();
            string id = PolicyOf(link);
            if (id == null || have == null) return r;
            foreach (AccessPolicy p in have) if (p.Id == id) return r;
            int mine = CustomerAccess.Generation(id);
            if (mine == 0) mine = AgentAccess.Generation(id);
            if (mine == 0) return r;
            string baseName = id;
            int dash = id.LastIndexOf('-');
            if (dash > 0 && mine > 1) baseName = id.Substring(0, dash);
            AccessPolicy best = ExistingLinks.Highest(have, baseName);
            if (best == null) return r;
            int theirs = CustomerAccess.Generation(best.Id);
            if (theirs == 0) theirs = AgentAccess.Generation(best.Id);
            if (theirs <= mine) return r;
            r.Renewed = true;
            DateTime? st = ExistingLinks.Time(best.Start);
            r.MadeUtc = st != null ? st.Value.AddMinutes(15) : DateTime.MinValue;
            r.Line = Line(st != null ? r.MadeUtc : (DateTime?)null);
            return r;
        }

        // Reads the policies of the container the link names with the account key. Null when they cannot be read.
        public static RotationLook Check(IWeb web, OwnStorage own, string container, string link, DateTime nowUtc)
        {
            try { return Look(ContainerAcl.Get(web, own, container, nowUtc), link); }
            catch (SetupException) { return null; }
        }

        // The time of a renewal on another PC, kept on this PC when it was seen, so Overview and Watch can say it.
        public static class Seen
        {
            static string Name(string customer) { return "CustomerLinksRenewed." + (customer ?? "").Trim(); }

            public static void Save(ISecretStore s, string customer, DateTime madeUtc)
            {
                s.Save(Name(customer), madeUtc.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture));
            }

            public static void Forget(ISecretStore s, string customer)
            {
                try { if (!string.IsNullOrEmpty(s.Load(Name(customer)))) s.Save(Name(customer), ""); }
                catch (Exception) { }
            }

            public static DateTime? Load(ISecretStore s, string customer)
            {
                string v = null;
                try { v = s.Load(Name(customer)); }
                catch (Exception) { v = null; }
                return ExistingLinks.Time(v);
            }
        }
    }

    // What every new set of links says first, and what is done with the new links on this PC.
    public static class RotationWords
    {
        public const string Warning = "Other PCs with this customer and every device with the current customer code stop at once, until they get the new code. Save customers to the Key Vault afterwards.";
        public const string GraceAsk = "Keep the old links working for 30 days, so devices have time to get the new script? Yes keeps them 30 days. No stops them at once.";
        public const int GraceDays = 30;
        public const string UseTitle = "This storage account is in use already";

        public static string InUse(DateTime madeUtc)
        {
            return UseTitle + " (links made " + madeUtc.ToLocalTime().ToString("d MMMM yyyy", CultureInfo.InvariantCulture) + "). Its links are used and nothing in Azure is changed, so devices and other PCs keep working. Make new links in Customer code if you want to replace them.";
        }

        public static string Ask(string customer, string account)
        {
            return "Make new links for " + customer + " in " + account + "? " + Warning;
        }

        public const string VaultOffer = "Save customers to the Key Vault now, so other PCs get the new code? Settings > Customers > Save customers.";
    }
}
