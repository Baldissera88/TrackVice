namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.Net;
    using System.Text;

    // TrackVice Live against the storage emulator Azurite over HTTPS. Runs only with TV_AZURITE set to the blob endpoint of
    // the emulator, such as https://127.0.0.1:10000/devstoreaccount1. Each check prints FACT lines for verify-azure.md.
    public static class LiveViewAzuriteTests
    {
        // The emulator's documented well-known account and key.
        const string Account = "devstoreaccount1";
        const string Key = "Eby8vdM02xNOcqFlqUwJPLlmEtlCDXJ1OUzFT50uSRZ6IFsuFq2UVErCz4I6tq/K1SZFPTOtr/KBHBeksoGMGw==";

        static void Fact(string id, bool ok, string text)
        {
            Console.WriteLine("FACT " + id + " " + (ok ? "CONFIRMED" : "DIFFERS") + ": " + text);
        }

        static WebReply Get(IWeb web, string url, Dictionary<string, string> headers)
        {
            WebCall c = new WebCall();
            c.Url = url;
            if (headers != null) foreach (KeyValuePair<string, string> h in headers) c.Headers[h.Key] = h.Value;
            return web.Send(c);
        }

        public static void Run()
        {
            string ep = Environment.GetEnvironmentVariable("TV_AZURITE");
            if (string.IsNullOrEmpty(ep)) return;
            ServicePointManager.ServerCertificateValidationCallback = delegate (object s, System.Security.Cryptography.X509Certificates.X509Certificate cert, System.Security.Cryptography.X509Certificates.X509Chain chain, System.Net.Security.SslPolicyErrors e)
            {
                HttpWebRequest r = s as HttpWebRequest;
                return r != null && r.RequestUri.Host == "127.0.0.1";
            };
            LiveViewAccess.AllowLocalEndpoint = true;
            ep = ep.TrimEnd('/') + "/";
            HttpWeb web = new HttpWeb();
            web.TimeoutMs = 15000;
            OwnStorage own = new OwnStorage();
            own.Account = Account;
            own.BlobEndpoint = ep;
            own.Key = Key;
            DateTime now = DateTime.UtcNow;

            // Containers and policies, as Turn on live view sets them.
            LiveViewPage.CreateContainer(web, own, LiveViewContract.LiveContainer, now);
            LiveViewPage.CreateContainer(web, own, LiveViewContract.WebContainer, now);
            T.Check(!LiveViewPage.CreateContainer(web, own, LiveViewContract.LiveContainer, now), "azurite: a container that is there is kept (409)");
            LiveViewPolicies p = LiveViewAccess.Setup(web, own, now, null);
            T.Check(p.Complete, "azurite: setup made every policy");
            LiveViewPolicies read = LiveViewAccess.Policies(web, own, now);
            T.Eq(p.Dev, read.Dev, "azurite: policies read back");
            Fact("V15a", read.Complete, "Set/Get Container ACL with live-up/dev/cust-a/cust-b (permission only) and page-N (permission + Expiry) round-trips.");

            // V3: a stale If-Unmodified-Since is refused.
            AclRead before = LiveViewAccess.Read(web, own, LiveViewContract.LiveContainer, now);
            System.Threading.Thread.Sleep(1100);
            LiveViewAccess.StopCustomerSlot(web, own, 'b', DateTime.UtcNow, 0);
            bool refused = false;
            try { LiveViewAccess.Write(web, own, LiveViewContract.LiveContainer, before.Policies, before.LastModified, before.Policies, DateTime.UtcNow); }
            catch (SetupException ex) { refused = ex.Status == 412; }
            Fact("V3", refused, "Set Container ACL with If-Unmodified-Since older than the last change answers 412 (Last-Modified of Get ACL: " + before.LastModified + ").");
            T.Check(refused, "azurite: a stale ACL write is refused with 412");

            // V4: Put Blob with If-Match and a cw link.
            string up = LiveViewSas.Upload(ep, Account, read.Up, LiveViewSas.Start(DateTime.UtcNow), DateTime.UtcNow.AddDays(1), DateTime.UtcNow, Key);
            string did = "3b34c9fa3546c0fb44a45f68139a516a";
            LiveViewDoc doc = LiveViewSummary.Build(LiveViewFixtures.AutopilotRunning(), LiveViewFixtures.Options("hide", "show", false), did, LiveViewFixtures.Sid, 1, DateTime.UtcNow);
            LiveViewPut first = LiveViewUploader.Put(web, up, did, doc.Gzip, doc.Meta, null);
            T.Check(first.Ok && !string.IsNullOrEmpty(first.ETag), "azurite: the first write is unconditional and has an ETag: " + first.Error);
            LiveViewPut second = LiveViewUploader.Put(web, up, did, doc.Gzip, doc.Meta, first.ETag);
            T.Check(second.Ok, "azurite: If-Match with the last ETag works with a cw SAS: " + second.Error);
            LiveViewPut stale = LiveViewUploader.Put(web, up, did, doc.Gzip, doc.Meta, first.ETag);
            T.Eq(412, stale.Status, "azurite: If-Match with an old ETag is 412");
            Fact("V4", first.Ok && second.Ok && stale.Status == 412 && !string.IsNullOrEmpty(first.ETag), "Put Blob with If-Match works with a cw service SAS, a mismatch gives 412 (" + stale.ErrorCode + "), the answer has ETag.");

            // V1, V5, V6: a device link reads with st/se in the SAS and only the permission in the policy.
            string q = LiveViewSas.Device(Account, did, read.Dev, LiveViewSas.Start(DateTime.UtcNow), DateTime.UtcNow.AddHours(8), DateTime.UtcNow, Key);
            string blob = ep + LiveViewContract.LiveContainer + "/d/" + did + ".json?" + q;
            WebReply g = Get(web, blob, null);
            T.Eq(200, g.Status, "azurite: a device link reads its blob");
            Fact("V1a", g.Status == 200, "A policy with only Permission and a SAS with st/se reads the blob (HTTP " + g.Status + ").");
            string enc = g.Header("Content-Encoding"), type = g.Header("Content-Type"), len = g.Header("Content-Length"), cache = g.Header("Cache-Control");
            Fact("V5", enc == "gzip" && type != null && type.StartsWith("application/json") && len == doc.Gzip.Length.ToString(), "Content-Encoding: " + enc + ", Content-Type: " + type + ", Content-Length " + len + " = gzip size " + doc.Gzip.Length + ", Cache-Control: " + cache + ".");
            T.Check(enc == "gzip" && len == doc.Gzip.Length.ToString(), "azurite: gzip stored and returned as written");
            string disp = g.Header("Content-Disposition");
            Fact("S2-DEVICE", q.Contains("rscd=attachment&rsct=application%2Fjson") && type == "application/json" && disp == "attachment" && enc == "gzip",
                "A device link signed with rsct=application/json and rscd=attachment reads: Content-Type " + type + ", Content-Disposition " + disp + ", Content-Encoding " + enc + ".");
            T.Check(type == "application/json" && disp == "attachment", "azurite: rsct and rscd set the answer's headers");
            Dictionary<string, string> inm = new Dictionary<string, string>();
            inm["If-None-Match"] = g.Header("ETag");
            WebReply nm = Get(web, blob, inm);
            Fact("V6", nm.Status == 304, "GET with a SAS and If-None-Match of the current ETag answers " + nm.Status + ".");
            string metaN = g.Header("x-ms-meta-n");
            Fact("V5b", metaN == "CONTOSO-LT0417", "The index metadata comes back on GET: x-ms-meta-n = " + metaN + ".");
            // The blob link cannot read another blob.
            WebReply other = Get(web, ep + LiveViewContract.LiveContainer + "/d/a71c0e5d9b2f4a6c8e1d3b5f7a9c2e4d.json?" + q, null);
            Fact("SR-B", other.Status == 403, "A device link (sr=b) for one blob is refused for another blob: HTTP " + other.Status + " " + other.Header("x-ms-error-code") + ".");
            T.Eq(403, other.Status, "azurite: a device link reads only its own blob");

            // V1b: the same field in the policy and the SAS.
            string pageQ = LiveViewSas.PageQuery(Account, read.Page, Key);
            DateTime st = LiveViewSas.Start(DateTime.UtcNow), se = DateTime.UtcNow.AddHours(1);
            string both = "sv=2022-11-02&st=" + Uri.EscapeDataString(SasLinks.Time(st)) + "&se=" + Uri.EscapeDataString(SasLinks.Time(se)) + "&sr=b&si=" + read.Page + "&spr=https&sig="
                + Uri.EscapeDataString(SasLinks.Sign(LiveViewSas.StringToSign("", SasLinks.Time(st), SasLinks.Time(se), "/blob/" + Account + "/" + LiveViewContract.WebContainer + "/" + LiveViewContract.PageBlob, read.Page, "https", "2022-11-02", "b"), Key));
            LiveViewPage.Publish(web, own, Encoding.UTF8.GetBytes("<!DOCTYPE html><title>TrackVice Live</title>"), DateTime.UtcNow);
            WebReply pg = Get(web, ep + LiveViewContract.WebContainer + "/" + LiveViewContract.PageBlob + "?" + pageQ, null);
            WebReply bothR = Get(web, ep + LiveViewContract.WebContainer + "/" + LiveViewContract.PageBlob + "?" + both, null);
            Fact("V1b", pg.Status == 200 && bothR.Status != 200, "The page link (si only, Expiry in the policy) reads: HTTP " + pg.Status + ". se in both the policy and the SAS: HTTP " + bothR.Status + " " + bothR.Header("x-ms-error-code") + ".");
            T.Eq(200, pg.Status, "azurite: the page link reads the page");
            T.Check(pg.Header("Content-Type") != null && pg.Header("Content-Type").StartsWith("text/html"), "azurite: the page is text/html");
            Fact("PAGE", pg.Header("x-ms-meta-tvsha256") != null && pg.Header("Cache-Control") == "no-cache", "The page is served with Content-Type " + pg.Header("Content-Type") + ", Cache-Control " + pg.Header("Cache-Control") + ", x-ms-meta-tvsha256 present: " + (pg.Header("x-ms-meta-tvsha256") != null) + ".");

            // The page built into TrackVice, published and read back with the page link: the same bytes.
            byte[] real = LiveViewPage.Embedded();
            LiveViewPage.Publish(web, own, real, DateTime.UtcNow);
            string actual;
            LivePageState ps = LiveViewPage.Fetch(web, ep + LiveViewContract.WebContainer + "/" + LiveViewContract.PageBlob + "?" + pageQ, out actual);
            Fact("PAGE-BYTES", ps.There && actual == LiveViewPage.Sha256(real) && ps.Sha256 == actual, "The embedded page (" + real.Length + " bytes, " + (LiveViewPage.IsPlaceholder(real) ? "placeholder" : "real page " + LiveViewPage.VersionOf(real)) + ") is served byte for byte; tvsha256 matches.");
            T.Check(ps.There && actual == LiveViewPage.Sha256(real), "azurite: the page is served as published");

            // V7: error codes.
            string expired = LiveViewSas.Query(SasLinks.Time(DateTime.UtcNow.AddHours(-3)), SasLinks.Time(DateTime.UtcNow.AddHours(-1)), "b", read.Dev,
                SasLinks.Sign(LiveViewSas.StringToSign("", SasLinks.Time(DateTime.UtcNow.AddHours(-3)), SasLinks.Time(DateTime.UtcNow.AddHours(-1)), "/blob/" + Account + "/" + LiveViewContract.LiveContainer + "/d/" + did + ".json", read.Dev, "https", "2022-11-02", "b"), Key));
            WebReply ex1 = Get(web, ep + LiveViewContract.LiveContainer + "/d/" + did + ".json?" + expired, null);
            Fact("V7a", ex1.Status == 403 && ex1.Header("x-ms-error-code") == "AuthenticationFailed", "An expired SAS: HTTP " + ex1.Status + " " + ex1.Header("x-ms-error-code") + ".");
            WebReply perm = Get(web, ep + LiveViewContract.LiveContainer + "/d/" + did + ".json?" + up.Substring(up.IndexOf('?') + 1), null);
            Fact("V7c", perm.Status == 403 && perm.Header("x-ms-error-code") == "AuthorizationPermissionMismatch", "Reading with the cw upload link: HTTP " + perm.Status + " " + perm.Header("x-ms-error-code") + ".");
            // V2: stopping the device links.
            string stopped = LiveViewAccess.StopDeviceLinks(web, own, DateTime.UtcNow, 0);
            WebReply afterStop = Get(web, blob, null);
            Fact("V7b/V2", afterStop.Status == 403, "After the policy " + read.Dev + " was replaced by " + stopped + ", the old link answers HTTP " + afterStop.Status + " " + afterStop.Header("x-ms-error-code") + " at once (Azurite; Azure allows up to 30 s).");
            T.Eq(403, afterStop.Status, "azurite: a stopped device link is refused");

            // V8: the customer link lists with metadata.
            string cq = LiveViewSas.Customer(Account, read.CustA, LiveViewSas.Start(DateTime.UtcNow), DateTime.UtcNow.AddDays(1), DateTime.UtcNow, Key);
            WebReply list = Get(web, ep + LiveViewContract.LiveContainer + "?restype=container&comp=list&prefix=d/&include=metadata&maxresults=1000&" + cq, null);
            bool hasMeta = list.Text.Contains("<Metadata>") && list.Text.Contains("<n>CONTOSO-LT0417</n>");
            Fact("V8", list.Status == 200 && hasMeta, "List Blobs with an rl container SAS and include=metadata: HTTP " + list.Status + ", metadata in the XML: " + hasMeta + ", Content-Encoding: " + (list.Header("Content-Encoding") ?? "none") + ".");
            T.Check(list.Status == 200 && hasMeta, "azurite: a customer link lists the devices with metadata");
            Fact("S2-CUSTOMER", cq.Contains("rscd=attachment&rsct=application%2Fjson") && list.Status == 200 && hasMeta,
                "List Blobs with a customer link signed with rsct and rscd: HTTP " + list.Status + ", Content-Type of the list: " + list.Header("Content-Type") + ".");
            WebReply cblob = Get(web, ep + LiveViewContract.LiveContainer + "/d/" + did + ".json?" + cq, null);
            Fact("S2-CUSTOMER-GET", cblob.Status == 200 && cblob.Header("Content-Type") == "application/json" && cblob.Header("Content-Disposition") == "attachment",
                "Get Blob with the same customer link: HTTP " + cblob.Status + ", Content-Type " + cblob.Header("Content-Type") + ", Content-Disposition " + cblob.Header("Content-Disposition") + ".");
            WebReply listDev = Get(web, ep + LiveViewContract.LiveContainer + "?restype=container&comp=list&" + LiveViewSas.Device(Account, did, stopped, LiveViewSas.Start(DateTime.UtcNow), DateTime.UtcNow.AddHours(8), DateTime.UtcNow, Key), null);
            Fact("LIST-B", listDev.Status == 403, "A device link cannot list the container: HTTP " + listDev.Status + " " + listDev.Header("x-ms-error-code") + ".");
            WebReply listOther = Get(web, ep + "trackvice?restype=container&comp=list&" + cq, null);
            Fact("OTHER-CONTAINER", listOther.Status == 403 || listOther.Status == 404, "A customer link of trackvice-live used on another container: HTTP " + listOther.Status + " " + listOther.Header("x-ms-error-code") + ".");

            // Turn off leaves no live policy, and the names used so far stay recorded in the container's metadata.
            LiveViewAccess.TurnOff(web, own, DateTime.UtcNow);
            LiveViewPolicies gone = LiveViewAccess.Policies(web, own, DateTime.UtcNow);
            T.Check(gone.Up == null && gone.Dev == null && gone.Page == null, "azurite: turn off removes every live policy");
            Dictionary<string, string> gen = LiveViewAccess.Metadata(web, own, DateTime.UtcNow);
            string gd;
            gen.TryGetValue("tvgen_live_dev", out gd);
            Fact("S3", gd == LiveViewAccess.Dev.Generation(stopped).ToString(), "Container metadata keeps the highest generations after Turn off: tvgen_live_dev = " + gd + " (last device policy " + stopped + "; the first was " + read.Dev + ", a random start).");
            WebReply offList = Get(web, ep + LiveViewContract.LiveContainer + "?restype=container&comp=list&prefix=d/&include=metadata&" + cq, null);
            LiveViewPolicies back = LiveViewAccess.Setup(web, own, DateTime.UtcNow, null);
            Fact("S3-AGAIN", LiveViewAccess.Dev.Generation(back.Dev) > LiveViewAccess.Dev.Generation(stopped), "Turning on again continues after the recorded names: " + back.Dev + " after " + stopped + "; each ACL write was read back (S6).");
            T.Check(LiveViewAccess.Dev.Generation(back.Dev) > LiveViewAccess.Dev.Generation(stopped), "azurite: names are never used twice");
            LiveViewAccess.TurnOff(web, own, DateTime.UtcNow);
            Fact("OFF", offList.Status == 403, "After Turn off a customer link answers HTTP " + offList.Status + " " + offList.Header("x-ms-error-code") + ".");
            LiveViewAccess.AllowLocalEndpoint = false;
        }
    }
}
