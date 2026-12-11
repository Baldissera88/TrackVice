namespace TrackVice
{
    using System;
    using System.IO;
    using System.Security.Cryptography;
    using System.Text;
    using System.Text.RegularExpressions;

    // What is published as the live view page now, as its metadata says.
    public sealed class LivePageState
    {
        // False when there is no page.
        public bool There;
        public string Sha256 = "", Version = "";
        public int Status;
    }

    // The live view page: one self-contained HTML file built into TrackVice.exe, published to trackvice-web/live/index.html
    // with the account key. Its SHA-256 goes with it as metadata, so TrackVice sees a page that is not its own.
    public static class LiveViewPage
    {
        // The page of a build without the real one, so a build never fails for want of it. It says what it is.
        public const string PlaceholderMark = "tv-page-placeholder";

        static byte[] embedded;

        public static byte[] Embedded()
        {
            if (embedded != null) return embedded;
            try
            {
                using (Stream s = typeof(LiveViewPage).Assembly.GetManifestResourceStream(LiveViewContract.PageResource))
                {
                    if (s == null) return null;
                    using (MemoryStream ms = new MemoryStream())
                    {
                        s.CopyTo(ms);
                        embedded = ms.ToArray();
                        return embedded;
                    }
                }
            }
            catch (Exception) { return null; }
        }

        public static bool IsPlaceholder(byte[] page)
        {
            return page != null && Encoding.UTF8.GetString(page).Contains(PlaceholderMark);
        }

        public static string Sha256(byte[] data)
        {
            using (SHA256 h = SHA256.Create())
            {
                byte[] d = h.ComputeHash(data ?? new byte[0]);
                StringBuilder b = new StringBuilder(64);
                foreach (byte x in d) b.Append(x.ToString("x2"));
                return b.ToString();
            }
        }

        // The version in <meta name="tv-page" content="...">, or null.
        public static string VersionOf(byte[] page)
        {
            if (page == null) return null;
            Match m = Regex.Match(Encoding.UTF8.GetString(page), "<meta name=\"tv-page\" content=\"([0-9A-Za-z.\\-]{1,20})\">");
            return m.Success ? m.Groups[1].Value : null;
        }

        static string BlobUrl(OwnStorage own)
        {
            LiveViewAccess.RequireEndpoint(own);
            return own.BlobEndpoint.TrimEnd('/') + "/" + LiveViewContract.WebContainer + "/" + LiveViewContract.PageBlob;
        }

        public static WebCall PublishCall(OwnStorage own, byte[] page)
        {
            WebCall c = new WebCall();
            c.Method = "PUT";
            c.Url = BlobUrl(own);
            c.ContentType = "text/html; charset=utf-8";
            c.Body = page;
            c.Headers["x-ms-blob-type"] = "BlockBlob";
            c.Headers["x-ms-blob-content-type"] = "text/html; charset=utf-8";
            c.Headers["x-ms-blob-cache-control"] = "no-cache";
            c.Headers["x-ms-meta-tvpage"] = VersionOf(page) ?? LiveViewContract.PageVersion;
            c.Headers["x-ms-meta-tvsha256"] = Sha256(page);
            return c;
        }

        // Publishes the page built into this TrackVice. The page policy is renewed by the caller.
        public static void Publish(IWeb web, OwnStorage own, byte[] page, DateTime nowUtc)
        {
            if (page == null || page.Length == 0) throw new SetupException("This TrackVice has no live view page built in.");
            WebCall c = PublishCall(own, page);
            SharedKey.Sign(c, own.Account, own.Key, nowUtc);
            WebReply r = web.Send(c);
            if (r.Status != 201 && r.Status != 200)
                throw new SetupException("The live view page could not be published (HTTP " + r.Status + (r.Header("x-ms-error-code") != null ? ", " + r.Header("x-ms-error-code") : "") + ").", r.Status, r.Header("x-ms-error-code"));
        }

        // Reads the page's metadata with the account key, or with the page link when no key is at hand.
        public static LivePageState Check(IWeb web, OwnStorage own, DateTime nowUtc)
        {
            WebCall c = new WebCall();
            c.Method = "HEAD";
            c.Url = BlobUrl(own);
            SharedKey.Sign(c, own.Account, own.Key, nowUtc);
            return State(web.Send(c));
        }

        public static LivePageState CheckLink(IWeb web, string pageUrl)
        {
            WebCall c = new WebCall();
            c.Method = "HEAD";
            c.Url = pageUrl;
            return State(web.Send(c));
        }

        static LivePageState State(WebReply r)
        {
            LivePageState s = new LivePageState();
            s.Status = r.Status;
            if (r.Status == 404) return s;
            if (r.Status != 200) throw new SetupException("The live view page could not be read (HTTP " + r.Status + (r.Header("x-ms-error-code") != null ? ", " + r.Header("x-ms-error-code") : "") + ").", r.Status, r.Header("x-ms-error-code"));
            s.There = true;
            s.Sha256 = (r.Header("x-ms-meta-tvsha256") ?? "").Trim().ToLowerInvariant();
            s.Version = (r.Header("x-ms-meta-tvpage") ?? "").Trim();
            return s;
        }

        // Publishes the page when the one there is not this TrackVice's. True when it published.
        public static bool NeedsUpdate(LivePageState s, byte[] page)
        {
            return s == null || !s.There || s.Sha256 != Sha256(page);
        }

        public static void Delete(IWeb web, OwnStorage own, DateTime nowUtc)
        {
            WebCall c = new WebCall();
            c.Method = "DELETE";
            c.Url = BlobUrl(own);
            SharedKey.Sign(c, own.Account, own.Key, nowUtc);
            WebReply r = web.Send(c);
            if (r.Status != 202 && r.Status != 200 && r.Status != 404)
                throw new SetupException("The live view page could not be deleted (HTTP " + r.Status + ").", r.Status, r.Header("x-ms-error-code"));
        }

        // A blob read with a container link, such as agent/live.json with the agent-read link. Null when it is not there.
        public static byte[] ReadWithLink(IWeb web, string containerLink, string name, int max)
        {
            int q = (containerLink ?? "").IndexOf('?');
            if (q < 0) throw new SetupException("The link has no access token.");
            WebCall c = new WebCall();
            StringBuilder u = new StringBuilder(containerLink.Substring(0, q).TrimEnd('/'));
            foreach (string part in name.Split('/')) u.Append('/').Append(Uri.EscapeDataString(part));
            c.Url = u.Append(containerLink.Substring(q)).ToString();
            WebReply r = web.Send(c);
            if (r.Status == 404) return null;
            if (r.Status != 200) throw new SetupException(name + " could not be read (HTTP " + r.Status + (r.Header("x-ms-error-code") != null ? ", " + r.Header("x-ms-error-code") : "") + ").", r.Status, r.Header("x-ms-error-code"));
            byte[] b = new UTF8Encoding(false).GetBytes(r.Text);
            if (b.Length > max) throw new SetupException(name + " is larger than it may be.");
            return b;
        }

        // The page as published, read with the page link: its SHA-256 and its metadata.
        public static LivePageState Fetch(IWeb web, string pageUrl, out string actualSha)
        {
            actualSha = null;
            WebCall c = new WebCall();
            c.Url = pageUrl;
            WebReply r = web.Send(c);
            LivePageState s = State(r);
            if (s.There) actualSha = Sha256(new UTF8Encoding(false).GetBytes(r.Text));
            return s;
        }

        // A blob put with the account key, such as agent/live.json in trackvice-agent.
        public static void PutWithKey(IWeb web, OwnStorage own, string container, string name, byte[] data, string type, DateTime nowUtc)
        {
            LiveViewAccess.RequireEndpoint(own);
            WebCall c = new WebCall();
            c.Method = "PUT";
            c.Url = own.BlobEndpoint.TrimEnd('/') + "/" + container + "/" + name;
            c.ContentType = type;
            c.Body = data;
            c.Headers["x-ms-blob-type"] = "BlockBlob";
            c.Headers["x-ms-blob-content-type"] = type;
            SharedKey.Sign(c, own.Account, own.Key, nowUtc);
            WebReply r = web.Send(c);
            if (r.Status != 201 && r.Status != 200)
                throw new SetupException("Could not write " + name + " to " + container + " (HTTP " + r.Status + (r.Header("x-ms-error-code") != null ? ", " + r.Header("x-ms-error-code") : "") + ").", r.Status, r.Header("x-ms-error-code"));
        }

        // A private container. True when it was made, false when it was there.
        public static bool CreateContainer(IWeb web, OwnStorage own, string container, DateTime nowUtc)
        {
            LiveViewAccess.RequireEndpoint(own);
            WebCall c = new WebCall();
            c.Method = "PUT";
            c.Url = own.BlobEndpoint.TrimEnd('/') + "/" + container + "?restype=container";
            SharedKey.Sign(c, own.Account, own.Key, nowUtc);
            WebReply r = web.Send(c);
            if (r.Status == 201) return true;
            if (r.Status == 409) return false;
            throw new SetupException("Could not create the container " + container + " (HTTP " + r.Status + (r.Header("x-ms-error-code") != null ? ", " + r.Header("x-ms-error-code") : "") + ").", r.Status, r.Header("x-ms-error-code"));
        }
    }
}
