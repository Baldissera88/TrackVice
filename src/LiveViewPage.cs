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
        // The SHA-256 of the page as it was read, or null when only the metadata was read.
        public string Actual;
        public int Status;
    }

    // The live view page: one self-contained HTML file built into TrackVice.exe, published to trackvice-web/live/index.html
    // with the account key. TrackVice reads the page and compares its SHA-256 with the page built in and with those of the
    // released versions. The metadata beside the page says its version, but whoever can write the page can write that too.
    public static class LiveViewPage
    {
        // The page of a build without the real one, so a build never fails for want of it. It says what it is.
        public const string PlaceholderMark = "tv-page-placeholder";

        // Version and SHA-256 of the live view page of each earlier version, as built from live/. A version that is not here is not known,
        // and its page is a warning until it is published again, so add the page of a version when the next one is made.
        static readonly string[] Released =
        {
            "2.8.0", "38d2f945a5a2beb279d8733caff461999704c32282693faf045e814f35c0524e",
            "2.8.1", "f1c2de674c3098455dc8967c4c128c304ee837dbdf2837f7c7e2a07d4ae86d21",
            "2.8.2", "9051f2aa5f4a537854c4ffc2f11d84fd6366e7056a240868648e41a439ff5ffb",
            "2.9.0", "756f47b02d1059d88aad30d8415f94c06853427f13f6d958cc25eb8b4021ebaf",
            "2.9.0", "dbbdea2505c6ad148a693595b6ec83914b3e383b0429886fc783e0a17426bb80",
            "2.9.0", "deac247610fd412d56b04395f55f438271b76f278d9abe4fbb9b9a76b819d128",
            "2.9.1", "16e21194186c01f74d4418f9a06c103276ca0f806fbfb5c2330db208cb12c5c1",
            "2.9.1", "862a9d8b2bfdb3c9b81b0c7ab58ddfb699eae826dc3e7dfb7b9e3655a56827bf",
            "2.9.2", "ad8f5539ab962b74491dea213c2fd0da1ea166bdf6828f726ac053565446e00d",
            "3.0.0", "194f8188bdc90789a93899a3618754f0cd38c58ba618f61921ec50863bfb4cc9",
            "3.0.0", "e34db8fc838c16da6b224a4226766a7918d6d1236cab2c1423f6cd7f13dba302",
            "3.0.1", "24055146fb4ab2ec192428685ae418bd2a5c4820ccb8cc9a795441491ab0b684",
            "3.0.2", "3bdfebe7ad3b2ae915173cfdc378bf4ab524d13be157df7d81122d2f09b26c6a",
            "3.0.3", "0ac5dcd3c19181fe0ffc3820e38a2922803eefb96fa62b0b1bd4ee45bea336f0",
            "3.0.4", "349762b782286cf8ca2c2fae946aea341d7482186c753fa2192f39a685fc2774",
            "3.0.5", "5cf881047d13da1e955a580f0ec525a68fb7698da219d8dea90824b1ffb534b1",
            "3.0.6", "29896f4fb583a110b79831095b3456e8d9b728cb8a811bda220f2d2b73eb1419",
            "3.1.0", "54661f38b5dac0e02cb5556948e64722a583ee422ce0393984e1182b7384c802",
            "3.1.1", "f1464e5ddbb1533bc664398d7954be413d55a782c40ca9d581b1733c4ece59f3",
            "3.1.2", "0fc02833ecfda18bcc16310b8e4563bde578fac119f72aac7474963f28f0d2f2",
            "3.1.3", "614860192aea4fe877a284beaf5db79917edfeebfe9aa2435f2f1dd12abbfdfb",
            "3.1.4", "1f2a5fbaf89d359cef0449c6b0bdf403fa3f98d0ae7c35c493136b43ebaba052",
            "3.1.5", "6637eeaefc4de3148ec4cd80a4b7febcfd03e5d6b7ca4d2f2ee264532cb534f8"
        };

        // True when sha is the page that version was made with.
        public static bool IsReleased(string version, string sha)
        {
            for (int i = 0; i + 1 < Released.Length; i += 2)
                if (Released[i] == version && string.Equals(Released[i + 1], sha, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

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

        // Publishes the page built into this TrackVice. The page policy is renewed by the caller. False when the page in
        // storage is from a newer TrackVice (another PC): it is kept, as an older page could refuse that PC's links.
        public static bool Publish(IWeb web, OwnStorage own, byte[] page, DateTime nowUtc)
        {
            if (page == null || page.Length == 0) throw new SetupException("This TrackVice has no live view page built in.");
            LivePageState now = null;
            try { now = Check(web, own, nowUtc); }
            catch (SetupException) { now = null; }
            if (StorageNewer(now, page)) return false;
            WebCall c = PublishCall(own, page);
            SharedKey.Sign(c, own.Account, own.Key, nowUtc);
            WebReply r = web.Send(c);
            if (r.Status != 201 && r.Status != 200)
                throw new SetupException("The live view page could not be published (HTTP " + r.Status + (r.Header("x-ms-error-code") != null ? ", " + r.Header("x-ms-error-code") : "") + ").", r.Status, r.Header("x-ms-error-code"));
            return true;
        }

        // True when the page in storage says a newer version than this page.
        public static bool StorageNewer(LivePageState s, byte[] page)
        {
            return s != null && s.There && CompareVersions(s.Version, VersionOf(page) ?? LiveViewContract.PageVersion) > 0;
        }

        // Dotted numbers compared as numbers (2.10.0 after 2.9.1). A version that is not one sorts first.
        public static int CompareVersions(string a, string b)
        {
            int[] x = Parts(a), y = Parts(b);
            if (x == null || y == null) return x == null ? (y == null ? 0 : -1) : 1;
            for (int i = 0; i < Math.Max(x.Length, y.Length); i++)
            {
                int p = i < x.Length ? x[i] : 0, q = i < y.Length ? y[i] : 0;
                if (p != q) return p < q ? -1 : 1;
            }
            return 0;
        }

        static int[] Parts(string v)
        {
            if (string.IsNullOrEmpty(v) || !Regex.IsMatch(v, "^[0-9]{1,6}(\\.[0-9]{1,6}){0,3}$")) return null;
            string[] p = v.Split('.');
            int[] r = new int[p.Length];
            for (int i = 0; i < p.Length; i++) r[i] = int.Parse(p[i], System.Globalization.CultureInfo.InvariantCulture);
            return r;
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

        // The page itself, read with the account key.
        public static LivePageState Read(IWeb web, OwnStorage own, DateTime nowUtc)
        {
            WebCall c = new WebCall();
            c.Url = BlobUrl(own);
            SharedKey.Sign(c, own.Account, own.Key, nowUtc);
            WebReply r = web.Send(c);
            LivePageState s = State(r);
            if (s.There) s.Actual = Sha256(new UTF8Encoding(false).GetBytes(r.Text));
            return s;
        }

        // Whether the page there is not this TrackVice's and may be replaced. A newer one never is.
        public static bool NeedsUpdate(LivePageState s, byte[] page)
        {
            if (StorageNewer(s, page)) return false;
            return s == null || !s.There || (s.Actual ?? s.Sha256) != Sha256(page);
        }

        public const string OffAndOn = "If no other PC of yours has that version, turn live view off and on again: that deletes the page and stops every link.";

        // What to say about a page that says it is newer than this TrackVice, and so is kept: this version cannot know it.
        public static string NewerNote(LivePageState s, byte[] page)
        {
            if (!StorageNewer(s, page)) return null;
            return "The live view page in storage says it is version " + Txt.Short(Txt.Clean(s.Version, 40, false), 20) + ", newer than this TrackVice, so it was kept and could not be checked. Update TrackVice on this PC. " + OffAndOn;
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
