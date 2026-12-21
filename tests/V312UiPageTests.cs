namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;

    // 3.1.2: the marks and the spoken text of the Mobile page, what gives way in a short window, and rules on the painted lists.
    public static class V312UiPageTests
    {
        public static void Run()
        {
            Marks();
            Spoken();
            Short();
            Source();
        }

        static MobileRow Row(MobileGroup g, MobileMark m)
        {
            MobileRow r = new MobileRow();
            r.Verdict = new MobileVerdict();
            r.Verdict.Group = r.Group = g;
            r.Verdict.Mark = m;
            r.Verdict.Partial = m == MobileMark.Partial;
            r.Id = "1"; r.Name = "CON-IPH-0142"; r.Facts = "iPhone 15"; r.User = "Anna Hansen"; r.Age = "2 h ago"; r.Reason = "Microsoft Outlook failed.";
            return r;
        }

        static void Marks()
        {
            HashSet<string> looks = new HashSet<string>();
            foreach (MobileMark m in new MobileMark[] { MobileMark.Fine, MobileMark.ListOnly, MobileMark.Partial, MobileMark.NoResult })
            {
                MobileVerdict v = Row(MobileGroup.Healthy, m).Verdict;
                looks.Add(MobileMarks.Symbol(v) + (MobileMarks.Ring(v) ? " ring" : " disc"));
                T.Eq(m != MobileMark.Fine, MobileMarks.Neutral(v), m + ": only a phone that was read and is fine is green");
            }
            T.Eq(4, looks.Count, "the four marks differ without their colour");
            T.Eq("!", MobileMarks.Symbol(Row(MobileGroup.Attention, MobileMark.ListOnly).Verdict), "the other groups keep their sign");
            T.Check(!MobileMarks.Neutral(Row(MobileGroup.Attention, MobileMark.ListOnly).Verdict), "and their colour");
            T.Check(!MobileMarks.Ring(Row(MobileGroup.Waiting, MobileMark.ListOnly).Verdict), "and have no ring");
        }

        static void Spoken()
        {
            string s = MobileMarks.Say(Row(MobileGroup.Attention, MobileMark.Fine));
            T.Check(s.StartsWith("CON-IPH-0142, Needs attention, Microsoft Outlook failed, iPhone 15"), "a row says its name, group and reason: " + s);
            T.Check(MobileMarks.Say(Row(MobileGroup.Healthy, MobileMark.ListOnly)).Contains("apps and profiles not read"), "a ring is spoken");
            MobileDetailView v = new MobileDetailView();
            v.Title = "CON-IPH-0142";
            v.Facts.Add(new KeyValuePair<string, string>("Serial", "F2LX"));
            MobileSection a = new MobileSection();
            a.Key = "apps"; a.Title = "Apps (required)"; a.Summary = "1 failed"; a.Open = true;
            MobileItem i = new MobileItem();
            i.Name = "Microsoft Outlook"; i.Status = "Failed"; i.Code = "0x87D11388"; i.Note = "";
            a.Items.Add(i);
            v.Sections.Add(a);
            string t = MobileMarks.SayDetails(v, null);
            T.Check(t.Contains("Serial: F2LX") && t.Contains("Apps (required), 1 failed, open") && t.Contains("Microsoft Outlook: Failed, 0x87D11388"), "the details have their text");
            t = MobileMarks.SayDetails(v, delegate { return false; });
            T.Check(t.Contains(", folded") && !t.Contains("Outlook"), "a folded section keeps its items back");
            T.Eq("", MobileMarks.SayDetails(null, null), "no phone, no text");
        }

        static void Short()
        {
            T.Eq(0, MobileFit.Level(600, 40, false), "room enough: everything shows");
            T.Eq(1, MobileFit.Level(400, 40, false), "a little short: the explaining line goes");
            T.Eq(2, MobileFit.Level(200, 40, false), "short: the row size goes too");
            T.Eq(0, MobileFit.Level(320, 40, true), "side by side needs less height");
        }

        static string Src(string f) { return File.ReadAllText(Path.Combine("src", f)); }

        static void Source()
        {
            string list = Src("Ui.RowList.cs"), mobile = Src("Ui.V3Mobile.cs"), parts = Src("Ui.V3WatchParts.cs"), detail = Src("Ui.MobileDetail.cs");
            T.Check(mobile.Contains("class MobileListView : RowListPanel") && parts.Contains("class V3ItemList : RowListPanel"), "both long lists paint only what is in sight");
            T.Check(!mobile.Contains("canvas.Height"), "no control is as high as all of its rows");
            T.Check(list.Contains("new PaintedAccessible(") && detail.Contains("new PaintedAccessible("), "the list and the details speak to a screen reader");
            T.Check(!mobile.Contains("Theme.Readable(T.ErrFg, T.Card)"), "text is readable on the colour of its row");
            T.Check(mobile.Contains("bRefresh.Enabled = !busy;"), "Refresh is grey while the phones are read");
            T.Check(Src("Ui.V3Watch.cs").Contains("int off = AutoScrollPosition.Y;") && Src("Ui.V3Customers.cs").Contains("int off = scroll.AutoScrollPosition.Y;"), "a refresh keeps the scroll position");
            T.Eq("Apps and profiles are read when you open a phone", MobileViewModel.NoDetailText, "the text under the title says when apps are read");
        }
    }
}
