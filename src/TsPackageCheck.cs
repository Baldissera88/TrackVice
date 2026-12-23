namespace TrackVice
{
    using System;

    // The second line under the Publish banner: the TrackVice package in the task sequence site is older than this TrackVice.
    public static class TsPackageCheck
    {
        public const string Button = "Update the TrackVice package";

        // The version in the package when it is older than the running one, or null. lookup finds the source folder of the package
        // on the site when none is remembered; it may be null.
        public static string Older(string remembered, Func<string> lookup, ITsFiles files, string running)
        {
            string src = (remembered ?? "").Trim();
            if (src.Length == 0 && lookup != null)
            {
                try { src = (lookup() ?? "").Trim(); }
                catch (Exception) { src = ""; }
            }
            try { return TsAgentPackage.OlderVersion(src, files, running); }
            catch (Exception) { return null; }
        }

        // The quiet line on a customer's card, and its link.
        public const string CardLink = "Update the package";

        public static string CardText(string inPackage)
        {
            return "Task sequence package has " + inPackage;
        }

        // The folder to look in for the card of a customer, or "" when nothing says which folder is that customer's. The
        // folder recorded for the customer comes first. The folder saved on this PC is taken only for the customer in use,
        // and only when the steps recorded for it are on the SMS Provider that is saved now: it was saved for that site.
        // No site is asked: a card never connects to an SMS Provider.
        public static string CardSource(CustomerWay way, bool inUse, string savedServer, string savedSource)
        {
            if (way == null) return "";
            string own = CustomerWays.CleanSource(way.TsSource);
            if (own != null) return own;
            if (!inUse || !way.Ts) return "";
            string server = SetupWays.CleanServer(savedServer), mine = SetupWays.CleanServer(way.TsServer);
            if (server.Length == 0 || !string.Equals(server, mine, StringComparison.OrdinalIgnoreCase)) return "";
            return CustomerWays.CleanSource(savedSource) ?? "";
        }

        public static string Text(string inPackage, string running)
        {
            return "The TrackVice package for task sequences has TrackVice " + inPackage + ". This PC runs " + running + ". Devices started by a task sequence use the older one until the package is updated.";
        }
    }
}
