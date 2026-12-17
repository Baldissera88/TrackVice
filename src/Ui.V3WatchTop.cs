namespace TrackVice
{
    using System;
    using System.Drawing;
    using System.Windows.Forms;

    // The top of Watch: the head card and the phase cards. Stub for now: it holds the two as they were.
    public sealed class V3WatchTop : Panel, IThemed
    {
        readonly V3WatchCard card = new V3WatchCard();
        readonly V3PhaseCards phases = new V3PhaseCards();
        public readonly FlatButton bTicket, bShare, bLogs, bDiag;
        public event Action<string> PhaseClicked;
        public event Action FoldToggled;
        bool folded;
        int cardH, phasesH;

        public V3WatchTop()
        {
            bTicket = card.bTicket;
            bShare = card.bShare;
            bLogs = card.bLogs;
            bDiag = card.bDiag;
            Controls.Add(card);
            Controls.Add(phases);
            phases.Clicked += delegate (string key) { if (PhaseClicked != null) PhaseClicked(key); };
        }

        // Tells the page that the user folded or showed the top. Used by the real top bar.
        void RaiseFoldToggled() { if (FoldToggled != null) FoldToggled(); }

        public bool Folded
        {
            get { return folded; }
            set { folded = value; }
        }

        public string SelectedPhase
        {
            get { return phases.Selected; }
            set { phases.Selected = value; phases.Invalidate(); }
        }

        public void Set(V3WatchState w)
        {
            card.Set(w);
            phases.SetItems(w == null || w.S == null ? null : WatchHead.Phases(w.S, w.NowUtc));
        }

        public int Measure(int width)
        {
            int gap = Dpi.S(16);
            cardH = card.Measure(width);
            phasesH = phases.Measure(width);
            card.SetBounds(0, 0, width, cardH);
            phases.Visible = phasesH > 0;
            int h = cardH;
            if (phasesH > 0)
            {
                phases.SetBounds(0, cardH + gap, width, phasesH);
                h += gap + phasesH;
            }
            return h;
        }

        public void ApplyTheme(Theme t)
        {
            BackColor = t.Bg;
            card.ApplyTheme(t);
            phases.ApplyTheme(t);
        }
    }
}
