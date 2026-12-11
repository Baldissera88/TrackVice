namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Security.Cryptography;
    using System.Text;

    // A made-up customer storage account in memory for the demo and screenshots of live view: Azure Resource Manager
    // (subscriptions, the account, its key, lifecycle rules) and the blob service (containers, access policies, blobs).
    // Nothing leaves this PC.
    public sealed class DemoLiveWeb : IWeb
    {
        public const string Account = "contosotrackvice";
        public const string Endpoint = "https://contosotrackvice.blob.core.windows.net/";
        public const string AccountId = "/subscriptions/0b2f7c1e-4d5a-4e6b-9c8d-7a6b5c4d3e2f/resourceGroups/rg-trackvice/providers/Microsoft.Storage/storageAccounts/" + Account;
        // The test key of the live view's test vectors: made up, not a real key.
        public const string Key = "VHJhY2tWaWNlIExpdmUgdGVzdCBrZXkgLSBub3QgYSByZWFsIGtleSEh";

        sealed class Container
        {
            public List<AccessPolicy> Acl = new List<AccessPolicy>();
            public DateTime Changed = new DateTime(2026, 12, 1, 8, 0, 0, DateTimeKind.Utc);
            public readonly Dictionary<string, Blob> Blobs = new Dictionary<string, Blob>(StringComparer.Ordinal);
            public readonly Dictionary<string, string> Meta = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }

        sealed class Blob
        {
            public byte[] Data;
            public string ETag;
            public readonly Dictionary<string, string> Meta = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }

        readonly Dictionary<string, Container> containers = new Dictionary<string, Container>(StringComparer.Ordinal);
        string rules = "{\"properties\":{\"policy\":{\"rules\":[" + "{\"enabled\":true,\"name\":\"trackvice-cleanup\",\"type\":\"Lifecycle\",\"definition\":{\"actions\":{\"baseBlob\":{\"delete\":{\"daysAfterModificationGreaterThan\":30}}},\"filters\":{\"blobTypes\":[\"blockBlob\"],\"prefixMatch\":[\"trackvice/sessions/\",\"trackvice/logs/\"]}}}]}}}";
        int etags = 1;
        public bool Firewall;
        public readonly List<WebCall> Calls = new List<WebCall>();

        public DemoLiveWeb()
        {
            containers["trackvice"] = new Container();
            containers[Arm.AgentFiles] = new Container();
        }

        public bool Has(string container, string blob)
        {
            Container c;
            return containers.TryGetValue(container, out c) && c.Blobs.ContainsKey(blob);
        }

        public byte[] Get(string container, string blob)
        {
            Container c;
            Blob b;
            return containers.TryGetValue(container, out c) && c.Blobs.TryGetValue(blob, out b) ? b.Data : null;
        }

        public List<string> Policies(string container)
        {
            List<string> l = new List<string>();
            Container c;
            if (containers.TryGetValue(container, out c)) foreach (AccessPolicy p in c.Acl) l.Add(p.Id);
            return l;
        }

        static WebReply Json(int status, string json)
        {
            return new WebReply(status, json);
        }

        static WebReply Error(int status, string code)
        {
            WebReply r = new WebReply(status, "<?xml version=\"1.0\" encoding=\"utf-8\"?><Error><Code>" + code + "</Code></Error>");
            r.Headers["x-ms-error-code"] = code;
            return r;
        }

        public WebReply Send(WebCall c)
        {
            Calls.Add(c);
            Uri u = new Uri(c.Url);
            if (u.Host == "management.azure.com") return ArmReply(c, u);
            if (u.Host == Account + ".blob.core.windows.net") return Blobs(c, u);
            return new WebReply(404, "");
        }

        WebReply ArmReply(WebCall c, Uri u)
        {
            string p = u.AbsolutePath;
            if (p == "/subscriptions") return Json(200, "{\"value\":[{\"subscriptionId\":\"0b2f7c1e-4d5a-4e6b-9c8d-7a6b5c4d3e2f\",\"displayName\":\"Contoso Production\",\"state\":\"Enabled\",\"tenantId\":\"7d1e2f3a-4b5c-4d6e-8f70-1a2b3c4d5e6f\"}]}");
            if (p.EndsWith("/providers/Microsoft.Storage/storageAccounts", StringComparison.Ordinal))
                return Json(200, "{\"value\":[" + AccountJson() + "]}");
            if (p.EndsWith("/listKeys", StringComparison.Ordinal)) return Json(200, "{\"keys\":[{\"keyName\":\"key1\",\"value\":\"" + Key + "\",\"permissions\":\"FULL\"}]}");
            if (p.EndsWith("/managementPolicies/default", StringComparison.Ordinal))
            {
                if (c.Method == "PUT") { rules = c.Text; return Json(200, rules); }
                return Json(200, rules);
            }
            if (p == AccountId) return Json(200, AccountJson());
            return Json(404, "{\"error\":{\"code\":\"NotFound\",\"message\":\"Not found.\"}}");
        }

        string AccountJson()
        {
            return "{\"id\":\"" + AccountId + "\",\"name\":\"" + Account + "\",\"location\":\"westeurope\",\"kind\":\"StorageV2\",\"properties\":{\"primaryEndpoints\":{\"blob\":\"" + Endpoint + "\"},\"allowSharedKeyAccess\":true,"
                + "\"publicNetworkAccess\":\"Enabled\",\"networkAcls\":{\"defaultAction\":\"" + (Firewall ? "Deny" : "Allow") + "\"}}}";
        }

        WebReply Blobs(WebCall c, Uri u)
        {
            string path = Uri.UnescapeDataString(u.AbsolutePath.TrimStart('/'));
            int slash = path.IndexOf('/');
            string container = slash < 0 ? path : path.Substring(0, slash);
            string blob = slash < 0 ? null : path.Substring(slash + 1);
            string q = u.Query;
            Container ct;
            containers.TryGetValue(container, out ct);
            if (blob == null && q.Contains("restype=container") && q.Contains("comp=metadata"))
            {
                if (ct == null) return Error(404, "ContainerNotFound");
                if (c.Method == "PUT")
                {
                    ct.Meta.Clear();
                    foreach (KeyValuePair<string, string> h in c.Headers)
                        if (h.Key.StartsWith("x-ms-meta-", StringComparison.OrdinalIgnoreCase)) ct.Meta[h.Key.Substring(10)] = h.Value;
                    return new WebReply(200, "");
                }
                WebReply mr = new WebReply(200, "");
                foreach (KeyValuePair<string, string> m in ct.Meta) mr.Headers["x-ms-meta-" + m.Key] = m.Value;
                return mr;
            }
            if (blob == null && q.Contains("restype=container") && q.Contains("comp=acl"))
            {
                if (ct == null) return Error(404, "ContainerNotFound");
                string ius;
                if (c.Method == "PUT")
                {
                    if (c.Headers.TryGetValue("If-Unmodified-Since", out ius) && ius != ct.Changed.ToString("R", CultureInfo.InvariantCulture)) return Error(412, "ConditionNotMet");
                    ct.Acl = ContainerAcl.Parse(c.Text);
                    ct.Changed = ct.Changed.AddSeconds(1);
                    return new WebReply(200, "");
                }
                WebReply r = new WebReply(200, ContainerAcl.Xml(ct.Acl));
                r.Headers["Last-Modified"] = ct.Changed.ToString("R", CultureInfo.InvariantCulture);
                return r;
            }
            if (blob == null && q.Contains("restype=container"))
            {
                if (c.Method == "PUT")
                {
                    if (ct != null) return Error(409, "ContainerAlreadyExists");
                    containers[container] = new Container();
                    return new WebReply(201, "");
                }
            }
            if (ct == null) return Error(404, "ContainerNotFound");
            Blob b;
            ct.Blobs.TryGetValue(blob ?? "", out b);
            if (c.Method == "PUT")
            {
                b = new Blob();
                b.Data = c.Body ?? new byte[0];
                b.ETag = "\"0x8DD" + (etags++).ToString("X8", CultureInfo.InvariantCulture) + "\"";
                foreach (KeyValuePair<string, string> h in c.Headers)
                    if (h.Key.StartsWith("x-ms-meta-", StringComparison.OrdinalIgnoreCase)) b.Meta[h.Key.Substring(10)] = h.Value;
                ct.Blobs[blob] = b;
                WebReply r = new WebReply(201, "");
                r.Headers["ETag"] = b.ETag;
                return r;
            }
            if (b == null) return Error(404, "BlobNotFound");
            if (c.Method == "DELETE") { ct.Blobs.Remove(blob); return new WebReply(202, ""); }
            WebReply ok = new WebReply(200, c.Method == "HEAD" ? "" : Encoding.UTF8.GetString(b.Data));
            ok.Headers["ETag"] = b.ETag;
            foreach (KeyValuePair<string, string> m in b.Meta) ok.Headers["x-ms-meta-" + m.Key] = m.Value;
            return ok;
        }
    }

    // The made-up customer of the live view demo: Contoso with customer storage, live view on, and a few links.
    public static class LiveViewDemo
    {
        public const string Customer = "Contoso";

        public static string Code(RSACryptoServiceProvider key)
        {
            DateTime now = DateTime.UtcNow;
            CustomerCode c = new CustomerCode();
            c.Name = Customer;
            c.Upload = PolicySas.Container(DemoLiveWeb.Endpoint, DemoLiveWeb.Account, Arm.Sessions, "upload-2", DemoLiveWeb.Key);
            c.Agent = PolicySas.Container(DemoLiveWeb.Endpoint, DemoLiveWeb.Account, Arm.AgentFiles, "agent-read-2", DemoLiveWeb.Key);
            c.Key = UpdateKeys.PublicKey(key);
            return c.ToString();
        }

        public static LiveViewConfig Config(bool on)
        {
            LiveViewConfig c = LiveViewConfig.New("Contoso");
            c.Salt = "q83vEjRWeJCrze8SNFZ4kA";
            c.SharedBy = "Contoso IT Service Desk";
            c.On = on;
            c.Account = DemoLiveWeb.Account;
            return c;
        }

        // Live view turned on in the demo storage, with two device links and a customer link made on this PC.
        public static LiveViewLinks TurnedOn(DemoLiveWeb web, LiveViewConfig cfg, RSACryptoServiceProvider key, string code, DateTime nowUtc)
        {
            LiveViewLinks links = new LiveViewLinks();
            LiveViewAccount a = new LiveViewAccount();
            a.Name = DemoLiveWeb.Account;
            a.BlobEndpoint = DemoLiveWeb.Endpoint;
            a.Key = DemoLiveWeb.Key;
            a.Id = DemoLiveWeb.AccountId;
            Arm arm = new Arm(web, delegate { return "demo"; });
            LiveViewService.TurnOn(arm, web, a, LiveViewPlace.Of(code, null), cfg, key, links, LiveViewPage.Embedded() ?? Encoding.UTF8.GetBytes("<!DOCTYPE html><title>TrackVice Live</title>"), Customer, nowUtc.AddDays(-3), null);
            LiveShareTarget t = new LiveShareTarget();
            t.Sid = "9b1f6a2c3d4e5f60718293a4b5c6d7e8";
            t.Device = "CONTOSO-LT0433";
            t.LiveId = "3b34c9fa3546c0fb44a45f68139a516a";
            LiveLink l1 = LiveViewService.DeviceLink(web, a, cfg, t, 72, "s", "Sent to Anna in Teams", links, null, nowUtc.AddHours(-20));
            LiveShareTarget t2 = new LiveShareTarget();
            t2.Sid = "4c2d8e1f0a9b7c6d5e4f3a2b1c0d9e8f";
            t2.Device = "CONTOSO-LT0399";
            t2.LiveId = "a71c0e5d9b2f4a6c8e1d3b5f7a9c2e4d";
            LiveViewService.DeviceLink(web, a, cfg, t2, 24, "t", "Field engineer, Oslo office", links, null, nowUtc.AddHours(-30));
            LiveViewService.CustomerLink(web, a, "a", 7, "Service desk wall", links, null, nowUtc.AddDays(-2));
            l1.Note = "Sent to Anna in Teams";
            return links;
        }
    }
}
