namespace TrackVice
{
    using System;
    using System.IO;
    using System.Text.RegularExpressions;
    using System.Windows.Forms;

    // Links with access, customer codes and tokens on the clipboard. They are marked so that Windows leaves them out of the
    // clipboard history (Win+V) and does not send them to other devices. Pasting works as always.
    public static class SecretClip
    {
        // The names and values Windows documents for this: a DWORD 0 says no, and the first one asks every clipboard program.
        public const string Exclude = "ExcludeClipboardContentFromMonitorProcessing", History = "CanIncludeInClipboardHistory", Cloud = "CanUploadToCloudClipboard";

        static readonly Regex Link = new Regex("(sig(=|%3D))|(" + Regex.Escape(CustomerCode.Prefix) + "[A-Za-z0-9_-]{20,})|(/" + Regex.Escape(LiveViewContract.PageBlob) + "\\?[^\\s#]*#)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        // True when the text gives access to something: a signed link, a live view link, a customer code, or a token or password
        // that TrackVice masks elsewhere.
        public static bool Holds(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            return Link.IsMatch(text) || Secrets.Mask(text) != text;
        }

        public static DataObject Data(string text)
        {
            DataObject d = new DataObject();
            d.SetText(text);
            foreach (string f in new string[] { Exclude, History, Cloud }) d.SetData(f, false, new MemoryStream(BitConverter.GetBytes(0)));
            return d;
        }
    }
}
