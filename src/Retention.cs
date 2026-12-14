namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;

    // How long the data of a customer with storage in its own Azure is kept: sessions and logs, Live view summaries and
    // the small history records. Each is a lifecycle rule of TrackVice's own in the customer's storage account; other
    // rules there are never changed. A customer saved before 2.9.2 has no choice saved and keeps 30 and 7 days.
    public static class Retention
    {
        public static readonly int[] SessionChoices = { 30, 90, 180, 365 };
        public static readonly int[] LiveChoices = { 7, 30 };
        public const int DefaultSessionDays = StorageSecurity.DefaultDays;
        public const int DefaultLiveDays = LiveViewContract.KeepDays;
        // The history records: about 13 months, so a year can be compared with the one before.
        public const int HistoryDays = 400;
        public const string HistoryRule = "trackvice-history";
        public const string HistoryPrefix = "history/";

        public const string UserNote = "Sessions and logs can hold user names, sign-in names and device names. Keep them no longer than you need. The history records hold no user names.";

        // The days of a choice, or 0 when it is not one of the choices (then the default is used).
        public static int CleanSession(int days)
        {
            return Array.IndexOf(SessionChoices, days) >= 0 ? days : 0;
        }

        public static int CleanLive(int days)
        {
            return Array.IndexOf(LiveChoices, days) >= 0 ? days : 0;
        }

        public static int SessionDays(Customer c)
        {
            int d = c == null ? 0 : CleanSession(c.KeepDays);
            return d > 0 ? d : DefaultSessionDays;
        }

        public static int LiveDays(Customer c)
        {
            int d = c == null ? 0 : CleanLive(c.LiveKeepDays);
            return d > 0 ? d : DefaultLiveDays;
        }

        // "30 days", "1 year".
        public static string Days(int days)
        {
            if (days == 365) return "1 year";
            return days.ToString(CultureInfo.InvariantCulture) + (days == 1 ? " day" : " days");
        }

        public static string Text(int sessionDays, int liveDays)
        {
            return "Sessions and logs: " + Days(sessionDays) + ". Live view summaries: " + Days(liveDays) + ". History records: 13 months.";
        }

        public static string SessionLabel(int days)
        {
            return days == 365 ? "1 year" : days.ToString(CultureInfo.InvariantCulture) + " days";
        }

        // True when a link or address is in Hosted storage (the account of own).
        public static bool InHosted(string location, OwnStorage own)
        {
            if (own == null || string.IsNullOrEmpty(own.Account)) return false;
            string a = HistorySettings.AccountOf(location);
            return a.Length > 0 && string.Equals(a, own.Account, StringComparison.OrdinalIgnoreCase);
        }

        // Hosted storage has one rule for everything in the tv- containers, so the history records go with the uploads.
        public static string HostedNote(OwnStorage own)
        {
            int days = own == null ? StorageSecurity.DefaultDays : own.RuleDays > 0 ? own.RuleDays : own.RetentionDays;
            return "In Hosted storage the history records follow the rule " + StorageSecurity.RuleName + ": they are deleted with the uploads after " + Days(days) + ", so a longer period reaches back only that far.";
        }

        public static string HostedShort(OwnStorage own)
        {
            int days = own == null ? StorageSecurity.DefaultDays : own.RuleDays > 0 ? own.RuleDays : own.RetentionDays;
            return "Hosted storage keeps history " + Days(days);
        }

        // ---------- the rules ----------

        public static Dictionary<string, object> SessionsRule(int days)
        {
            return Arm.CleanupRule(days);
        }

        public static Dictionary<string, object> HistoryRuleBody()
        {
            return SetupJson.Obj(
                "enabled", true,
                "name", HistoryRule,
                "type", "Lifecycle",
                "definition", SetupJson.Obj(
                    "actions", SetupJson.Obj("baseBlob", SetupJson.Obj("delete", SetupJson.Obj("daysAfterModificationGreaterThan", HistoryDays))),
                    "filters", SetupJson.Obj(
                        "blobTypes", SetupJson.List("blockBlob"),
                        "prefixMatch", SetupJson.List(Arm.Sessions + "/" + HistoryPrefix))));
        }

        static string NameOf(object o)
        {
            return Http.Str(o as Dictionary<string, object>, "name") ?? "";
        }

        static bool Is(object o, string name)
        {
            return string.Equals(NameOf(o), name, StringComparison.OrdinalIgnoreCase);
        }

        // Every rule the account has, in its place, with TrackVice's replaced or added at the end. liveDays 0 leaves the
        // live view rule as it is; above 0 it is set when it is there or when live is true.
        public static List<object> Merge(List<object> have, int sessionDays, int liveDays, bool live)
        {
            bool skipped;
            return Merge(have, sessionDays, liveDays, live, out skipped);
        }

        // Azure takes at most 100 rules in one account's lifecycle policy.
        public const int MaxRules = 100;

        public const string FullText = "The storage account has " + "the most lifecycle rules Azure allows (100), so the rule " + HistoryRule + " was not added. The agents write no history records there until one rule is removed and Keep data is saved again.";

        // historySkipped: the account had no room for trackvice-history, so it was left out (and the agents are not told
        // to write history records). The other rules are as without it.
        public static List<object> Merge(List<object> have, int sessionDays, int liveDays, bool live, out bool historySkipped)
        {
            historySkipped = false;
            List<object> l = new List<object>();
            bool sessions = false, history = false, livePut = false;
            bool liveThere = false;
            if (have != null) foreach (object o in have) if (Is(o, LiveViewContract.RuleName)) liveThere = true;
            bool setLive = liveDays > 0 && (live || liveThere);
            if (have != null)
                foreach (object o in have)
                {
                    if (Is(o, Arm.RuleName)) { if (!sessions) l.Add(SessionsRule(sessionDays)); sessions = true; }
                    else if (Is(o, HistoryRule)) { if (!history) l.Add(HistoryRuleBody()); history = true; }
                    else if (Is(o, LiveViewContract.RuleName) && setLive) { if (!livePut) l.Add(LiveViewAccess.CleanupRule(liveDays)); livePut = true; }
                    else l.Add(o);
                }
            if (!sessions) l.Add(SessionsRule(sessionDays));
            if (setLive && !livePut) l.Add(LiveViewAccess.CleanupRule(liveDays));
            if (!history)
            {
                if (l.Count < MaxRules) l.Add(HistoryRuleBody());
                else historySkipped = true;
            }
            return l;
        }

        // Only trackvice-history set or added; every other rule, TrackVice's too, as it is. Null when it is there as
        // TrackVice makes it (nothing to change), or when there is no room for it (full).
        public static List<object> MergeHistory(List<object> have, out bool full)
        {
            full = false;
            List<object> l = new List<object>();
            bool put = false;
            if (have != null)
                foreach (object o in have)
                {
                    if (Is(o, HistoryRule))
                    {
                        if (put) continue;
                        Dictionary<string, object> d = o as Dictionary<string, object>;
                        if (d != null && DaysOf(d, new string[] { Arm.Sessions + "/" + HistoryPrefix }) == HistoryDays && OnlyPrefix(d, Arm.Sessions + "/" + HistoryPrefix)) return null;
                        l.Add(HistoryRuleBody());
                        put = true;
                    }
                    else l.Add(o);
                }
            if (!put)
            {
                if (l.Count >= MaxRules) { full = true; return null; }
                l.Add(HistoryRuleBody());
            }
            return l;
        }

        static bool OnlyPrefix(Dictionary<string, object> rule, string prefix)
        {
            Dictionary<string, object> def = ImeJson.Get(rule, "definition") as Dictionary<string, object>;
            List<object> have = ImeJson.Get(ImeJson.Get(def, "filters") as Dictionary<string, object>, "prefixMatch") as List<object>;
            return have != null && have.Count == 1 && string.Equals(have[0] as string, prefix, StringComparison.Ordinal);
        }

        // What the rules of an account say, as TrackVice makes them.
        public static RetentionRules Read(List<object> rules)
        {
            RetentionRules r = new RetentionRules();
            if (rules == null) return r;
            foreach (object o in rules)
            {
                Dictionary<string, object> d = o as Dictionary<string, object>;
                if (d == null) continue;
                if (Is(d, Arm.RuleName)) r.Sessions = DaysOf(d, new string[] { Arm.Sessions + "/sessions/", Arm.Sessions + "/logs/" });
                else if (Is(d, HistoryRule)) r.History = DaysOf(d, new string[] { Arm.Sessions + "/" + HistoryPrefix });
                else if (Is(d, LiveViewContract.RuleName)) r.Live = DaysOf(d, new string[] { LiveViewContract.LiveContainer + "/" });
                else r.Others++;
            }
            return r;
        }

        // The days of a rule that is on, deletes block blobs and covers every prefix given; -1 for one that is there but
        // not like that (off, another action, other prefixes).
        static int DaysOf(Dictionary<string, object> rule, string[] prefixes)
        {
            object en = ImeJson.Get(rule, "enabled");
            if (!(en is bool) || !(bool)en) return -1;
            Dictionary<string, object> def = ImeJson.Get(rule, "definition") as Dictionary<string, object>;
            Dictionary<string, object> f = ImeJson.Get(def, "filters") as Dictionary<string, object>;
            List<object> have = ImeJson.Get(f, "prefixMatch") as List<object>;
            if (have == null) return -1;
            foreach (string p in prefixes)
            {
                bool found = false;
                foreach (object x in have) if (string.Equals(x as string, p, StringComparison.Ordinal)) found = true;
                if (!found) return -1;
            }
            Dictionary<string, object> act = ImeJson.Get(ImeJson.Get(def, "actions") as Dictionary<string, object>, "baseBlob") as Dictionary<string, object>;
            Dictionary<string, object> del = ImeJson.Get(act, "delete") as Dictionary<string, object>;
            object d = ImeJson.Get(del, "daysAfterModificationGreaterThan");
            if (d == null) return -1;
            try
            {
                double v = Convert.ToDouble(d, CultureInfo.InvariantCulture);
                return v >= 1 && v <= 100000 ? (int)v : -1;
            }
            catch (Exception) { return -1; }
        }

        // What differs from the choice, one sentence each. Empty when the rules do what was chosen.
        public static List<string> Differences(RetentionRules r, int sessionDays, int liveDays, bool live)
        {
            List<string> l = new List<string>();
            if (r == null) return l;
            l.AddRange(One(Arm.RuleName, "sessions and logs", r.Sessions, sessionDays));
            l.AddRange(One(HistoryRule, "history records", r.History, HistoryDays));
            if (live || r.Live != 0) l.AddRange(One(LiveViewContract.RuleName, "Live view summaries", r.Live, liveDays));
            return l;
        }

        static List<string> One(string rule, string what, int have, int want)
        {
            List<string> l = new List<string>();
            if (have == 0) l.Add("The rule " + rule + " is missing, so " + what + " are not deleted after " + Days(want) + ".");
            else if (have < 0) l.Add("The rule " + rule + " is not as TrackVice makes it (turned off or changed), so " + what + " may not be deleted after " + Days(want) + ".");
            else if (have != want) l.Add("The rule " + rule + " deletes " + what + " after " + Days(have) + ", not after the " + Days(want) + " chosen.");
            return l;
        }

        // ---------- in Azure ----------

        public static List<object> ReadRules(Arm arm, string accountId)
        {
            WebReply r = arm.Send("GET", accountId + "/managementPolicies/default?api-version=" + Arm.StorageApi, null);
            if (r.Status == 404) return new List<object>();
            if (r.Status != 200) throw new SetupException("Azure could not read the lifecycle rules (HTTP " + r.Status + ").", r.Status, null);
            Dictionary<string, object> p = ImeJson.Get(r.Json, "properties") as Dictionary<string, object>;
            Dictionary<string, object> pol = ImeJson.Get(p, "policy") as Dictionary<string, object>;
            return ImeJson.Get(pol, "rules") as List<object> ?? new List<object>();
        }

        // Sets TrackVice's rules to the choice. Other rules stay as they are. Returns true when trackvice-history is
        // there afterwards, false when the account had no room for it (FullText).
        public static bool Apply(Arm arm, string accountId, int sessionDays, int liveDays, bool live)
        {
            if (CleanSession(sessionDays) == 0) throw new SetupException("Sessions and logs are kept 30, 90, 180 or 365 days.");
            if (liveDays != 0 && CleanLive(liveDays) == 0) throw new SetupException("Live view summaries are kept 7 or 30 days.");
            bool skipped;
            List<object> rules = Merge(ReadRules(arm, accountId), sessionDays, liveDays, live, out skipped);
            Put(arm, accountId, rules);
            return !skipped;
        }

        // Adds trackvice-history where it is missing (customers set up before 2.9.2) and changes nothing else. True when
        // the rule is there afterwards.
        public static bool EnsureHistory(Arm arm, string accountId)
        {
            bool full;
            List<object> rules = MergeHistory(ReadRules(arm, accountId), out full);
            if (full) return false;
            if (rules != null) Put(arm, accountId, rules);
            return true;
        }

        static void Put(Arm arm, string accountId, List<object> rules)
        {
            WebReply r = arm.Send("PUT", accountId + "/managementPolicies/default?api-version=" + Arm.StorageApi, SetupJson.Obj("properties", SetupJson.Obj("policy", SetupJson.Obj("rules", rules))));
            if (r.Status != 200 && r.Status != 201) throw new SetupException("Azure could not set the lifecycle rules (HTTP " + r.Status + "). Your account needs Storage Account Contributor on the storage account.", r.Status, null);
        }
    }

    // TrackVice's lifecycle rules as an account has them: the days of each, 0 when it is missing, -1 when it is there but
    // not as TrackVice makes it.
    public sealed class RetentionRules
    {
        public int Sessions, History, Live;
        public int Others;
    }
}
