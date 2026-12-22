namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Windows.Forms;

    // The File share step of Set up a customer: Check now, which says whether this PC can write to the path in the box
    // before anything is copied there, and what that does not say about the devices.
    sealed partial class SetupWizardDialog
    {
        // What Check now found, for the path it was asked for. Null: not asked, or the path in the box is another one.
        ShareProbeResult shareProbe;

        void ShareCheckRow(List<Control> l)
        {
            // A new button for each build of the page: the page disposes the rows it replaces.
            FlatButton bShareCheck = SmallButton(ShareProbe.Button, delegate { CheckShareNow(); });
            ShareProbeResult r = ShareProbe.IsFor(shareProbe, tShare.Text) ? shareProbe : null;
            if (r == null) { l.Add(Row(Glyphs.Shield, ShareProbe.AskTitle, ShareProbe.RowText(null), bShareCheck)); return; }
            StatusCard.Kinds kind = r.State == ShareProbeResult.Ok ? StatusCard.Kinds.Good : r.State == ShareProbeResult.NoFolder ? StatusCard.Kinds.Note : StatusCard.Kinds.Problem;
            l.Add(new StatusCard(kind, r.Title, ShareProbe.RowText(r), bShareCheck));
        }

        void CheckShareNow()
        {
            string path = tShare.Text.Trim();
            // The demos and the pictures write nothing: a made-up answer.
            if (demo) { shareProbe = ShareProbe.Sample(path); Rebuild(); Nav(); return; }
            string account = "";
            try { account = Environment.UserDomainName + "\\" + Environment.UserName; }
            catch (Exception) { account = ""; }
            ShareProbeResult found = null;
            Work("Checking the share from this PC...", delegate { found = ShareProbe.Run(path, account, DateTime.Now); }, delegate
            {
                shareProbe = found;
                note.Say(found != null ? found.Title + "." : "", false);
                Rebuild();
                Nav();
            }, delegate { Rebuild(); Nav(); });
        }
    }
}
