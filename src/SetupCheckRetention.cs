namespace TrackVice
{
    using System;
    using System.Collections.Generic;

    // Check my setup: how long the customer's storage keeps its data, against the lifecycle rules there.
    public static partial class SetupCheck
    {
        public const string KeptRules = "keptrules";
        public const string DoKeepData = "keepdata";
        // Keep data opened to set the rules and publish agent/history.json at once (still asked first).
        public const string DoHistoryFix = "historyfix";
        public const string HistoryOn = "historyon";

        // Whether the agents write history records: agent/history.json where they read their updates. raw: the file, or
        // null when there is none; error: it could not be read. rules: the lifecycle rules when they were read, else null.
        public static CheckLine HistoryLine(string place, bool hosted, byte[] raw, Exception error, string publicKey, string upload, RetentionRules rules)
        {
            if (place != PlaceAzure && place != PlaceOwn) return null;
            string fixText = hosted ? "Check security" : "Turn on history";
            string fixId = hosted ? DoSecurity : DoHistoryFix;
            string how = hosted
                ? "In Hosted storage the rule " + StorageSecurity.RuleName + " deletes them with the uploads; Check security sets it and the next Publish agent update turns them on."
                : "Turn on history adds the lifecycle rule " + TrackVice.Retention.HistoryRule + " in the customer's storage (other rules stay) and publishes " + HistorySettings.Name + ".";
            if (error != null)
                return CheckLine.Make(HistoryOn, CheckLevel.Unknown, "History records", HistorySettings.Name + " could not be read: " + Plain(error.Message), "", "");
            bool ruleMissing = rules != null && !hosted && rules.History != TrackVice.Retention.HistoryDays;
            if (raw == null)
                return CheckLine.Make(HistoryOn, CheckLevel.Warn, "History records are off",
                    "There is no " + HistorySettings.Name + ", so the agents write no history records and Statistics and reports reach back only as far as the sessions are kept. " + how, fixText, fixId);
            HistorySettings s;
            string why = HistorySettings.Refuse(raw, publicKey ?? "", upload, out s);
            if (why != null)
                return CheckLine.Make(HistoryOn, CheckLevel.Warn, "History records are off", why + " " + how, fixText, fixId);
            if (!s.On)
                return CheckLine.Make(HistoryOn, CheckLevel.Warn, "History records are off", HistorySettings.Name + " says off: the storage had no lifecycle rule that deletes them. " + how, fixText, fixId);
            if (ruleMissing)
                return CheckLine.Make(HistoryOn, CheckLevel.Bad, "The history rule is missing", "The agents write history records, but the lifecycle rule " + TrackVice.Retention.HistoryRule + " that deletes them after 13 months is missing or changed, so they are kept. " + how, fixText, fixId);
            return CheckLine.Make(HistoryOn, CheckLevel.Good, "History records are on", "Agents of 2.9.2 and newer write one small record per finished deployment, deleted after " + TrackVice.Retention.Days(s.Days) + (hosted ? " by " + StorageSecurity.RuleName : " by " + TrackVice.Retention.HistoryRule) + ".", "", "");
        }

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
