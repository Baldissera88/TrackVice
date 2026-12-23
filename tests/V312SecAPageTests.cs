namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Text;

    // 3.1.2: the live view page is judged by what it is, not by what its metadata says.
    public static class V312SecAPageTests
    {
        static readonly DateTime Now = new DateTime(2026, 12, 21, 12, 0, 0, DateTimeKind.Utc);

        static byte[] Page(string version, string extra)
        {
            return Encoding.UTF8.GetBytes("<!DOCTYPE html><html><head><meta name=\"tv-page\" content=\"" + version + "\"></head>" + extra + "</html>");
        }

        static LiveViewAccount Acct()
        {
            LiveViewAccount a = new LiveViewAccount();
            a.Name = DemoLiveWeb.Account;
            a.BlobEndpoint = DemoLiveWeb.Endpoint;
            a.Key = DemoLiveWeb.Key;
            a.Id = DemoLiveWeb.AccountId;
            return a;
        }

        // Puts a page there with the metadata of another one, as someone with the account key could.
        static void Put(DemoLiveWeb w, byte[] body, string version, string sha)
        {
            WebCall c = LiveViewPage.PublishCall(Acct().Own(), body);
            c.Headers["x-ms-meta-tvpage"] = version;
            c.Headers["x-ms-meta-tvsha256"] = sha;
            SharedKey.Sign(c, DemoLiveWeb.Account, DemoLiveWeb.Key, Now);
            w.Send(c);
        }

        public static void Run()
        {
            Lines();
            WhenALinkIsMade();
        }

        static void Lines()
        {
            string mine = new string('a', 64), other = new string('b', 64);
            const string old = "ad8f5539ab962b74491dea213c2fd0da1ea166bdf6828f726ac053565446e00d";
            T.Check(LiveViewPage.IsReleased("2.9.2", old) && !LiveViewPage.IsReleased("99.0.0", old) && !LiveViewPage.IsReleased("2.9.2", other), "page: a released page is known by version and content");
            CheckLine l = LiveViewCheck.PageLine(true, old, old, "2.9.2", mine, "3.1.2", null);
            T.Check(l.Level == CheckLevel.Warn && l.Detail.StartsWith("A newer page is available") && l.Action == "Update the page", "page: the page of an older version can be updated");
            l = LiveViewCheck.PageLine(true, other, other, "99.0.0", mine, "3.1.2", null);
            T.Check(l.Level == CheckLevel.Warn && l.ActionId != LiveViewCheck.DoPage && l.Detail.Contains("cannot be checked"), "page: one that says it is newer is a warning, never good, and is not replaced from here");
            foreach (string v in new string[] { "3.1.2", "3.0.0", "", null })
            {
                l = LiveViewCheck.PageLine(true, other, other, v, mine, "3.1.2", null);
                T.Check(l.Level == CheckLevel.Warn && l.ActionId == LiveViewCheck.DoPage, "page: one that is not the page of its version is a warning: " + v);
            }
            T.Eq(CheckLevel.Bad, LiveViewCheck.PageLine(true, other, mine, "3.1.2", mine, "3.1.2", null).Level, "page: one that differs from its metadata was changed");
            T.Eq(CheckLevel.Bad, LiveViewCheck.PageLine(true, other, mine, "99.0.0", mine, "3.1.2", null).Level, "page: also when it says it is newer");
            T.Eq(CheckLevel.Good, LiveViewCheck.PageLine(true, mine, other, "99.0.0", mine, "3.1.2", null).Level, "page: the page of this TrackVice is good whatever its metadata says");
        }

        static void WhenALinkIsMade()
        {
            byte[] mine = Page("3.1.2", ""), changed = Page("3.1.2", "<b>changed</b>");
            DemoLiveWeb w = new DemoLiveWeb();
            OwnStorage own = Acct().Own();
            LiveViewPage.CreateContainer(w, own, LiveViewContract.WebContainer, Now);
            string warning;
            T.Check(LiveViewService.EnsurePage(w, own, mine, Now, out warning) && warning == null, "link: the page is published");
            T.Check(!LiveViewService.EnsurePage(w, own, mine, Now, out warning) && warning == null, "link: and left when it is there");
            Put(w, changed, "3.1.2", LiveViewPage.Sha256(mine));
            T.Check(LiveViewService.EnsurePage(w, own, mine, Now, out warning), "link: a changed page is replaced, though its metadata is that of the right one");
            T.Eq(LiveViewPage.Sha256(mine), LiveViewPage.Read(w, own, Now).Actual, "link: the right page is there again");
            byte[] next = Page("99.0.0", "");
            Put(w, next, "99.0.0", LiveViewPage.Sha256(next));
            T.Check(!LiveViewService.EnsurePage(w, own, mine, Now, out warning) && warning != null && warning.Contains("99.0.0"), "link: a newer page is kept, and it is said");
            T.Eq(LiveViewPage.Sha256(next), LiveViewPage.Read(w, own, Now).Actual, "link: it is still there");
            Put(w, changed, "99.0.0", LiveViewPage.Sha256(next));
            string said = null;
            try { LiveViewService.EnsurePage(w, own, mine, Now, out warning); } catch (SetupException ex) { said = ex.Message; }
            T.Check(said != null && said.Contains("changed outside TrackVice"), "link: none is made to a newer page that was changed");
            T.Check(LiveViewPage.Read(w, own, Now).Actual == LiveViewPage.Sha256(changed), "link: and it is not written over");
        }
    }
}
