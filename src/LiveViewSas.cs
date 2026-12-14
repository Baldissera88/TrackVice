namespace TrackVice
{
    using System;

    // Service SAS for the live view, signed with the account key that TrackVice reads for the moment of signing. The live
    // policies hold only the permission, so every link carries its own start and end; the page policy holds the
    // permission and the end, so the page link carries neither.
    public static class LiveViewSas
    {
        public const string Version = SasLinks.Version;

        // The 16 fields of a service SAS string-to-sign for version 2020-12-06 and later: sp, st, se, resource, si, sip,
        // spr, sv, sr, snapshot time, encryption scope, rscc, rscd, rsce, rscl, rsct.
        public static string StringToSign(string sp, string st, string se, string resource, string si, string spr, string sv, string sr)
        {
            return StringToSign(sp, st, se, resource, si, spr, sv, sr, null, null);
        }

        public static string StringToSign(string sp, string st, string se, string resource, string si, string spr, string sv, string sr, string rscd, string rsct)
        {
            return string.Join("\n", new string[] { sp ?? "", st ?? "", se ?? "", resource, si ?? "", "", spr ?? "", sv, sr, "", "", "", rscd ?? "", "", "", rsct ?? "" });
        }

        // sv, st, se, sr, si, spr, sig in this order, each value URL-escaped: the query of live.json's upload link.
        public static string Query(string st, string se, string sr, string si, string sig)
        {
            return "sv=" + Version + "&st=" + Uri.EscapeDataString(st) + "&se=" + Uri.EscapeDataString(se) + "&sr=" + sr + "&si=" + Uri.EscapeDataString(si)
                + "&spr=https&sig=" + Uri.EscapeDataString(sig);
        }

        // The q of a read link: as Query, with rscd=attachment and rsct=application/json before sig. Azure then answers
        // every read as JSON to download, so a summary opened by itself in a browser is never shown as a page.
        public static string ReadQuery(string st, string se, string sr, string si, string sig)
        {
            return "sv=" + Version + "&st=" + Uri.EscapeDataString(st) + "&se=" + Uri.EscapeDataString(se) + "&sr=" + sr + "&si=" + Uri.EscapeDataString(si)
                + "&spr=https&rscd=" + Uri.EscapeDataString(LiveViewContract.ReadDisposition) + "&rsct=" + Uri.EscapeDataString(LiveViewContract.ReadType) + "&sig=" + Uri.EscapeDataString(sig);
        }

        static void Window(DateTime startUtc, DateTime expiryUtc, DateTime nowUtc, TimeSpan longest)
        {
            if (expiryUtc <= nowUtc) throw new ArgumentException("The link would have expired already.");
            if (expiryUtc - nowUtc > longest + TimeSpan.FromMinutes(1)) throw new ArgumentException("The link would last longer than " + (int)longest.TotalDays + " days.");
            if (startUtc > nowUtc) throw new ArgumentException("The link would start in the future.");
        }

        public static DateTime Start(DateTime nowUtc)
        {
            return LiveViewSettings.Whole(nowUtc).AddMinutes(-LiveViewContract.StartBackMinutes);
        }

        // One device's summary: read only, and only that blob (sr=b).
        public static string Device(string account, string did, string policy, DateTime startUtc, DateTime expiryUtc, DateTime nowUtc, string key)
        {
            if (!LiveViewContract.Did.IsMatch(did ?? "")) throw new ArgumentException("That is not a live view device ID.");
            if (!policy.StartsWith(LiveViewContract.Dev + "-", StringComparison.Ordinal)) throw new ArgumentException("A device link is signed with a live-dev policy.");
            Window(startUtc, expiryUtc, nowUtc, TimeSpan.FromDays(7));
            string st = SasLinks.Time(startUtc), se = SasLinks.Time(expiryUtc);
            string sig = SasLinks.Sign(StringToSign("", st, se, "/blob/" + account + "/" + LiveViewContract.LiveContainer + "/" + LiveViewContract.BlobOf(did), policy, "https", Version, "b", LiveViewContract.ReadDisposition, LiveViewContract.ReadType), key);
            return ReadQuery(st, se, "b", policy, sig);
        }

        // The signature that lets a device or customer link read names.json too: the same policy, start and end as its
        // query, for that one blob in trackvice-web (sr=b), where the reader policies are mirrored (LiveViewAccess
        // .SyncReaders). The page puts it in place of the query's sig, and sr=b in place of sr=c. Null when the query is
        // not a link's.
        public static string Names(string account, string query, string key)
        {
            bool device = LiveViewLink.QueryProblem(query, true) == null;
            if (!device && LiveViewLink.QueryProblem(query, false) != null) return null;
            System.Collections.Generic.Dictionary<string, string> q = LiveViewLink.ParseQuery(query);
            return SasLinks.Sign(StringToSign("", q["st"], q["se"], NamesResource(account), q["si"], "https", q["sv"], "b", LiveViewContract.ReadDisposition, LiveViewContract.ReadType), key);
        }

        public static string NamesResource(string account)
        {
            return "/blob/" + account + "/" + LiveViewContract.WebContainer + "/" + LiveViewContract.NamesBlob;
        }

        // TrackVice's own link to write names.json, kept on this PC for the refresh in the background: write only, that
        // one blob, no policy, for NamesWriteDays. Agents never get it.
        public const int NamesWriteDays = 30;

        public static string NamesWrite(string blobEndpoint, string account, DateTime nowUtc, string key)
        {
            string st = SasLinks.Time(Start(nowUtc)), se = SasLinks.Time(LiveViewSettings.Whole(nowUtc).AddDays(NamesWriteDays));
            string sig = SasLinks.Sign(StringToSign("w", st, se, NamesResource(account), "", "https", Version, "b"), key);
            return blobEndpoint.TrimEnd('/') + "/" + LiveViewContract.WebContainer + "/" + LiveViewContract.NamesBlob + "?sv=" + Version + "&sp=w&st=" + Uri.EscapeDataString(st)
                + "&se=" + Uri.EscapeDataString(se) + "&sr=b&spr=https&sig=" + Uri.EscapeDataString(sig);
        }

        // Every device of the customer: read and list on the container (sr=c).
        public static string Customer(string account, string policy, DateTime startUtc, DateTime expiryUtc, DateTime nowUtc, string key)
        {
            if (!policy.StartsWith(LiveViewContract.CustA + "-", StringComparison.Ordinal) && !policy.StartsWith(LiveViewContract.CustB + "-", StringComparison.Ordinal))
                throw new ArgumentException("A customer link is signed with a live-cust policy.");
            Window(startUtc, expiryUtc, nowUtc, TimeSpan.FromDays(30));
            string st = SasLinks.Time(startUtc), se = SasLinks.Time(expiryUtc);
            string sig = SasLinks.Sign(StringToSign("", st, se, "/blob/" + account + "/" + LiveViewContract.LiveContainer, policy, "https", Version, "c", LiveViewContract.ReadDisposition, LiveViewContract.ReadType), key);
            return ReadQuery(st, se, "c", policy, sig);
        }

        // The agents' link for agent/live.json: create and write on trackvice-live.
        public static string Upload(string blobEndpoint, string account, string policy, DateTime startUtc, DateTime expiryUtc, DateTime nowUtc, string key)
        {
            if (!LiveViewContract.UpPolicy.IsMatch(policy ?? "")) throw new ArgumentException("An upload link is signed with a live-up policy.");
            Window(startUtc, expiryUtc, nowUtc, TimeSpan.FromDays(366 * LiveViewContract.UploadYears));
            string st = SasLinks.Time(startUtc), se = SasLinks.Time(expiryUtc);
            string sig = SasLinks.Sign(StringToSign("", st, se, "/blob/" + account + "/" + LiveViewContract.LiveContainer, policy, "https", Version, "c"), key);
            return blobEndpoint.TrimEnd('/') + "/" + LiveViewContract.LiveContainer + "?" + Query(st, se, "c", policy, sig);
        }

        // The page: its policy holds the permission and the end.
        public static string PageQuery(string account, string policy, string key)
        {
            string sig = SasLinks.Sign(StringToSign("", "", "", "/blob/" + account + "/" + LiveViewContract.WebContainer + "/" + LiveViewContract.PageBlob, policy, "https", Version, "b"), key);
            return "sv=" + Version + "&si=" + Uri.EscapeDataString(policy) + "&sr=b&spr=https&sig=" + Uri.EscapeDataString(sig);
        }

        public static string PageUrl(string blobEndpoint, string account, string policy, string key)
        {
            return blobEndpoint.TrimEnd('/') + "/" + LiveViewContract.WebContainer + "/" + LiveViewContract.PageBlob + "?" + PageQuery(account, policy, key);
        }
    }
}
