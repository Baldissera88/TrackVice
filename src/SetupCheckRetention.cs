namespace TrackVice
{
    using System;
    using System.Collections.Generic;

    // Check my setup: how long the customer's storage keeps its data, against the lifecycle rules there.
    public static partial class SetupCheck
    {
        public const string KeptRules = "keptrules";
        public const string DoKeepData = "keepdata";

        // The days chosen for a customer with storage in its own Azure, against TrackVice's lifecycle rules there.
        // rules: what Azure has, or null when it was not read (error, or no sign-in to the customer's Azure).
        public static CheckLine KeptRulesLine(Customer c, string place, RetentionRules rules, Exception error)
        {
            if (c == null || place != PlaceAzure) return null;
            int days = TrackVice.Retention.SessionDays(c), live = TrackVice.Retention.LiveDays(c);
            string chosen = TrackVice.Retention.Text(days, live);
            if (error != null)
                return CheckLine.Make(KeptRules, CheckLevel.Unknown, "How long data is kept", chosen + " The lifecycle rules could not be read: " + Plain(error.Message) + " Keep data reads them with a sign-in to the customer's Azure.", "Keep data", DoKeepData);
            if (rules == null)
                return CheckLine.Make(KeptRules, CheckLevel.Unknown, "How long data is kept", chosen + " Sign in to the customer's Azure in Keep data to compare the lifecycle rules with this.", "Keep data", DoKeepData);
            List<string> diff = TrackVice.Retention.Differences(rules, days, live, c.LiveOn);
            if (diff.Count > 0)
                return CheckLine.Make(KeptRules, CheckLevel.Warn, diff.Count == 1 ? "A lifecycle rule differs from the choice" : "Lifecycle rules differ from the choice",
                    chosen + " " + string.Join(" ", diff.ToArray()) + " Keep data sets TrackVice's rules to the choice; other rules stay as they are.", "Fix in Keep data", DoKeepData);
            return CheckLine.Make(KeptRules, CheckLevel.Good, "Data is kept as chosen", chosen + " The lifecycle rules in the customer's storage do this.", "", "");
        }
    }
}
