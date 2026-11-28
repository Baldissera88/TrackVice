namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.Text;

    // Items from the viewer-side review: a cut CMTrace record, two masking gaps and Graph addresses built from IDs.
    public static class Round3Tests
    {
        sealed class Web : IWeb
        {
            public readonly List<WebCall> Calls = new List<WebCall>();
            public WebReply Send(WebCall c)
            {
                Calls.Add(c);
                return new WebReply(204, "");
            }
        }

        public static void Run()
        {
            CutRecord();
            Masking();
            GraphIds();
        }

        // A record whose "]LOG]!>" has no closing '>' after it, with a line end before it: no exception, whatever the cut.
        static void CutRecord()
        {
            string rec = "<![LOG[Installed app]LOG]!><time=\"10:00:00.000+000\" date=\"11-28-2026\" component=\"AppEnforce\" context=\"\" type=\"1\" thread=\"1\" file=\"x.cpp:1\">";
            string[] samples = {
                "<![LOG[a\r\nb]LOG]!><time=\"1",
                "<![LOG[\n]LOG]!>",
                "<![LOG[x]LOG]!>",
                "x\n<![LOG[y\n]LOG]!><time=\"10:00:00.000+000\" date=\"11-28-2026\"",
                rec + "\r\n<![LOG[next\r\n]LOG]!><time=",
            };
            List<string> all = new List<string>(samples);
            for (int i = 1; i < rec.Length; i++) all.Add(rec.Substring(0, i) + "\n" + rec.Substring(i));
            for (int i = 1; i < rec.Length; i++) all.Add(rec.Substring(0, i));
            int failed = 0;
            foreach (string t in all)
                foreach (bool final in new bool[] { true, false })
                {
                    try
                    {
                        int line = 1, used;
                        List<LogLine> l = CmLog.Parse(t, "x.log", ref line, final, TimeZoneInfo.Utc, out used);
                        if (used < 0 || used > t.Length || l == null) failed++;
                    }
                    catch (Exception) { failed++; }
                }
            T.Eq(0, failed, "cut record: every cut CMTrace record is read without an exception");
            int ln = 1, u;
            T.Eq(1, CmLog.Parse(rec + "\r\n", "x.log", ref ln, true, TimeZoneInfo.Utc, out u).Count, "cut record: a whole record is still read");
        }

        static void Masking()
        {
            string enc = "Opening https://contoso.example/open?next=https%3A%2F%2Facct.blob.core.windows.net%2Fc%3Fsv%3D2022-11-02%26sig%3DAbCdEfGhIjKlMnOpQrSt%252B0123%26se%3D2027";
            string m = Secrets.Mask(enc);
            T.Check(m.IndexOf("AbCdEfGhIjKl", StringComparison.Ordinal) < 0 && m.Contains("sig%3D***%26se%3D2027"), "mask: the signature of an encoded SAS link: " + m);
            T.Check(Secrets.Mask("x sig%3Dabcdefghijklmnop0123").IndexOf("abcdefghij", StringComparison.Ordinal) < 0, "mask: an encoded sig at the start");
            string jwt = "token eyJhbGciOiJSUzI1NiJ9.eyJhdWQiOiJodHRwcyJ9.c2lnbmF0dXJlX2hlcmU done";
            string mj = Secrets.Mask(jwt);
            T.Check(mj.IndexOf("eyJhdWQi", StringComparison.Ordinal) < 0 && mj.IndexOf("c2lnbmF0", StringComparison.Ordinal) < 0 && mj.EndsWith(" done", StringComparison.Ordinal), "mask: a bare Entra token: " + mj);
            Session s = new Session();
            s.Notes.Add(enc);
            s.Notes.Add(jwt);
            Session c = Secrets.MaskedCopy(s);
            T.Check(c.Notes[0].IndexOf("AbCdEfGhIjKl", StringComparison.Ordinal) < 0 && c.Notes[1].IndexOf("eyJhdWQi", StringComparison.Ordinal) < 0, "mask: uploads get both");
            T.Eq("sigma%3Dx", Secrets.Mask("sigma%3Dx"), "mask: another word that starts with sig stays");
        }

        static void GraphIds()
        {
            T.Eq("abc-123", IntuneScripts.Segment("abc-123"), "graph id: a plain ID");
            T.Eq("a%2Fb", IntuneScripts.Segment("a/b"), "graph id: a slash is escaped");
            foreach (string bad in new string[] { "..", ".", " .. ", "", null, "\uD800", new string('a', 2000) })
            {
                bool refused = false;
                try { IntuneScripts.Segment(bad); }
                catch (SetupException) { refused = true; }
                T.Check(refused, "graph id: refused: " + (bad == null ? "null" : bad.Length > 10 ? bad.Substring(0, 10) : bad));
            }
            Web w = new Web();
            IntuneScripts i = new IntuneScripts(w, delegate { return "t"; });
            bool threw = false;
            try { i.Assign("..", "g1"); }
            catch (SetupException) { threw = true; }
            T.Check(threw && w.Calls.Count == 0, "graph id: Assign with .. sends nothing");
            i.Assign("11111111-2222-3333-4444-555555555555", "g1");
            T.Check(w.Calls.Count == 1 && w.Calls[0].Url == IntuneScripts.ScriptsUrl + "/11111111-2222-3333-4444-555555555555/assign", "graph id: a real ID is posted as before");
        }
    }
}
