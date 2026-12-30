namespace TrackVice
{
    using System;
    using System.Collections.Generic;

    // A customer's file share or SMS Provider that Overview leaves alone because the customer was not opened yet.
    public sealed class NotOpenedException : InvalidOperationException
    {
        public NotOpenedException(string message) : base(message) { }
    }

    // What Overview reads by itself. Storage behind an https link is read for every customer: the link carries its own
    // token. A file share, a folder and an SMS Provider are read with the Windows account, and on another network than
    // the customer's a machine that answers for the server's name would be offered that account. So those are read for
    // the customer in use, and for a customer that was in use since TrackVice started, and for no other. The same rule
    // as the bar after an update (AgentBehind.TakeUnasked).
    public static class OverviewUnasked
    {
        static readonly HashSet<string> opened = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public const string ReadNow = "Read now";
        public const string ShareText = "Its file share is read with your Windows sign-in, so TrackVice does not read it by itself for a customer you have not opened since it started. Choose " + ReadNow + ", or take this customer into use.";
        public const string SccmText = "Its SMS Provider is read with your Windows sign-in, so TrackVice does not read it by itself for a customer you have not opened since it started. Choose " + ReadNow + ", or take this customer into use.";

        // True when the reason of a source that was not read is one of the two above.
        public static bool IsReason(string reason)
        {
            return reason == ShareText || reason == SccmText;
        }

        // The customer in use: called by the window whenever it gathers the sources.
        public static void Opened(string customer)
        {
            if (string.IsNullOrEmpty(customer)) return;
            lock (opened) opened.Add(customer);
        }

        public static bool IsOpened(string customer)
        {
            // Without a name there are no customers on this PC: the one place of the settings is the one in use.
            if (string.IsNullOrEmpty(customer)) return true;
            lock (opened) return opened.Contains(customer);
        }

        // Set by the tests.
        internal static void Forget()
        {
            lock (opened) opened.Clear();
        }

        // True when the place is read with a link that carries its own token, and no Windows sign-in is offered.
        public static bool ByLink(string location)
        {
            string s = (location ?? "").Trim();
            return s.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
        }

        // Whether Overview may read this customer's uploads now.
        public static bool MayReadUploads(string customer, string location)
        {
            return ByLink(location) || IsOpened(customer);
        }

        public static bool MayReadSccm(string customer)
        {
            return IsOpened(customer);
        }

        // Called just before the place is opened. Throws NotOpenedException, which Overview shows as "Not read".
        public static void CheckUploads(string customer, string location)
        {
            if (!MayReadUploads(customer, location)) throw new NotOpenedException(ShareText);
        }

        public static void CheckSccm(string customer)
        {
            if (!MayReadSccm(customer)) throw new NotOpenedException(SccmText);
        }
    }
}
