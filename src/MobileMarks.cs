namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Text;

    // The mark in front of a phone, and what a screen reader says of a phone, a group and the details. Each mark has its own
    // shape, so it never depends on its colour alone.
    public static class MobileMarks
    {
        // Which mark a phone has. Only Healthy has more than one; Partial counts in every group.
        public static MobileMark Of(MobileVerdict v)
        {
            if (v.Group == MobileGroup.Healthy) return v.Partial && v.Mark == MobileMark.Fine ? MobileMark.Partial : v.Mark;
            return v.Partial ? MobileMark.Partial : MobileMark.Fine;
        }

        public static string Symbol(MobileVerdict v)
        {
            MobileMark m = Of(v);
            if (m == MobileMark.Partial) return "?";
            if (v.Group == MobileGroup.Attention) return "!";
            if (v.Group == MobileGroup.Waiting) return "\u2026";
            if (v.Group == MobileGroup.Quiet || m == MobileMark.NoResult) return "\u2013";
            return "\u2713";
        }

        // Grey, not the colour of the group: something was not read, or there is no result.
        public static bool Neutral(MobileVerdict v)
        {
            return Of(v) != MobileMark.Fine;
        }

        // A ring in place of a filled circle: judged on the list alone.
        public static bool Ring(MobileVerdict v)
        {
            return v.Group == MobileGroup.Healthy && Of(v) == MobileMark.ListOnly;
        }

        // "CON-IPH-0142, Needs attention, Microsoft Outlook failed."
        public static string Say(MobileRow r)
        {
            StringBuilder b = new StringBuilder();
            b.Append(r.Name).Append(", ").Append(MobilePageText.GroupName(r.Group));
            if (Ring(r.Verdict)) b.Append(", apps and profiles not read");
            foreach (string s in new string[] { (r.Reason ?? "").TrimEnd('.'), r.Facts, r.User, r.Age }) if (!string.IsNullOrEmpty(s)) b.Append(", ").Append(s);
            return b.ToString();
        }

        // "Healthy (134), open".
        public static string SayHead(MobileLine l)
        {
            return l.Title + " (" + l.Count + ")" + (l.Open ? ", open" : ", folded") + (string.IsNullOrEmpty(l.Line) ? "" : ", " + l.Line);
        }

        // A section head of the details: "Apps (required), 1 failed, open".
        public static string SaySection(MobileSection s, bool open)
        {
            return s.Title + (string.IsNullOrEmpty(s.Summary) ? "" : ", " + s.Summary) + (open ? ", open" : ", folded");
        }

        // The details as plain lines, with the items of the open sections, as they are painted.
        public static string SayDetails(MobileDetailView v, Func<MobileSection, bool> open)
        {
            if (v == null) return "";
            List<string> l = new List<string>();
            Add(l, v.Title);
            Add(l, v.Sub);
            foreach (KeyValuePair<string, string> f in v.Facts) Add(l, f.Key + ": " + f.Value);
            if (v.Loading) { Add(l, v.Note); return string.Join("\r\n", l.ToArray()); }
            foreach (MobileSection s in v.Sections)
            {
                bool on = open == null ? s.Open : open(s);
                Add(l, SaySection(s, on));
                if (!on) continue;
                if (s.Items.Count == 0) Add(l, s.Empty);
                foreach (MobileItem i in s.Items) Add(l, i.Name + ": " + i.Status + (string.IsNullOrEmpty(i.Code) ? "" : ", " + i.Code) + (string.IsNullOrEmpty(i.Note) ? "" : ". " + i.Note));
            }
            foreach (string p in v.Problems) Add(l, p);
            foreach (string d in v.Diagnostics) Add(l, d);
            Add(l, v.Note);
            return string.Join("\r\n", l.ToArray());
        }

        static void Add(List<string> l, string s)
        {
            if (!string.IsNullOrEmpty(s)) l.Add(s);
        }
    }

    // How the Mobile page shares its height. The numbers are pixels at 100 %.
    public static class MobileFit
    {
        // Below this the list and the details have too little room.
        const int StackedNeeds = 430, BesideNeeds = 300;

        // What gives way in a short window: 0 nothing, 1 the line that explains the numbers, 2 the bar with the row size too.
        // body: the height for the list and the details with everything shown; explain: what the explaining line takes.
        public static int Level(int body, int explain, bool beside)
        {
            int needs = beside ? BesideNeeds : StackedNeeds;
            if (body >= needs) return 0;
            return body + explain >= needs ? 1 : 2;
        }
    }
}
