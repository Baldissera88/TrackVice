namespace TrackVice
{
    using System;
    using System.Collections.Generic;

    public sealed class LiveViewPut
    {
        // 0 when no answer came (network, timeout).
        public int Status;
        public string ETag, ErrorCode, Error;
        // How long the storage asked to wait (429, 503), read against its own Date header. Null when it did not ask.
        public TimeSpan? RetryAfter;

        public bool Ok
        {
            get { return Status == 201 || Status == 200; }
        }
    }

    // Puts one live summary: gzip body, JSON content type, no-cache, the index row as metadata, and If-Match with the ETag
    // of this agent's last write, so an agent of a newer deployment on the same device is never overwritten.
    public static class LiveViewUploader
    {
        public static string BlobUrl(string uploadLink, string did)
        {
            int q = (uploadLink ?? "").IndexOf('?');
            if (q < 0) throw new ArgumentException("The live upload link has no access token.");
            if (!LiveViewContract.Did.IsMatch(did ?? "")) throw new ArgumentException("That is not a live view device ID.");
            return uploadLink.Substring(0, q).TrimEnd('/') + "/d/" + did + ".json" + uploadLink.Substring(q);
        }

        public static WebCall Call(string uploadLink, string did, byte[] gzip, Dictionary<string, string> meta, string ifMatch)
        {
            WebCall c = new WebCall();
            c.Method = "PUT";
            c.Url = BlobUrl(uploadLink, did);
            c.ContentType = "application/json; charset=utf-8";
            c.Body = gzip;
            c.Headers["x-ms-blob-type"] = "BlockBlob";
            c.Headers["x-ms-version"] = SasLinks.Version;
            c.Headers["x-ms-blob-content-type"] = "application/json; charset=utf-8";
            c.Headers["x-ms-blob-content-encoding"] = "gzip";
            c.Headers["x-ms-blob-cache-control"] = "no-cache";
            if (!string.IsNullOrEmpty(ifMatch)) c.Headers["If-Match"] = Quoted(ifMatch);
            if (meta != null)
                foreach (KeyValuePair<string, string> kv in meta)
                    if (!string.IsNullOrEmpty(kv.Value)) c.Headers["x-ms-meta-" + kv.Key] = LiveViewText.Escape(kv.Value);
            return c;
        }

        static string Quoted(string etag)
        {
            string e = etag.Trim();
            return e.StartsWith("\"") ? e : "\"" + e + "\"";
        }

        public static LiveViewPut Put(IWeb web, string uploadLink, string did, byte[] gzip, Dictionary<string, string> meta, string ifMatch)
        {
            LiveViewPut r = new LiveViewPut();
            WebReply a;
            try { a = web.Send(Call(uploadLink, did, gzip, meta, ifMatch)); }
            catch (Exception ex)
            {
                r.Status = 0;
                r.Error = LaunchGuard.Hide(ex.Message) ?? "no answer";
                return r;
            }
            r.Status = a.Status;
            r.ETag = a.Header("ETag");
            r.ErrorCode = a.Header("x-ms-error-code");
            if (!r.Ok) r.Error = "HTTP " + a.Status + (string.IsNullOrEmpty(r.ErrorCode) ? "" : " " + r.ErrorCode);
            if (!r.Ok) r.RetryAfter = UploadFaults.Wait(a.Status, a.Header("Retry-After"), a.Header("Date"), DateTime.UtcNow);
            return r;
        }
    }
}
