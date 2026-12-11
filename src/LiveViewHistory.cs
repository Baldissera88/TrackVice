namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Text;

    // The deployment history of a customer as live.json carries it to the agents: what TrackVice on this PC knows of the
    // finished deployments per kind and profile (DeploymentHistory.Get), so the agent's percent and time left are the
    // ones TrackVice shows, with "usually", the range and "slower than usual".
    public static class LiveViewHistory
    {
        public sealed class Entry
        {
            public string Kind = "", Profile = "";
            public HistoryStats Stats;
        }

        // For each kind and profile of the customer, and each kind without a profile, what Get gives. Capped.
        public static string Make(DeploymentHistory h, string customer)
        {
            if (h == null) return "";
            List<Entry> l = new List<Entry>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string[] kp in h.KindsOf(customer))
            {
                foreach (string profile in new string[] { kp[1], "" })
                {
                    if (l.Count >= LiveViewContract.MaxHistoryEntries) break;
                    if (!seen.Add(kp[0] + "|" + profile)) continue;
                    HistoryStats st = h.Get(customer, kp[0], profile.Length > 0 ? profile : null);
                    if (st == null) continue;
                    Entry e = new Entry();
                    e.Kind = kp[0];
                    e.Profile = profile;
                    e.Stats = st;
                    l.Add(e);
                }
            }
            return Encode(l);
        }

        static string N(double d)
        {
            return Math.Round(d, 1).ToString("R", CultureInfo.InvariantCulture);
        }

        public static string Encode(List<Entry> l)
        {
            if (l == null || l.Count == 0) return "";
            StringBuilder b = new StringBuilder("[");
            for (int i = 0; i < l.Count; i++)
            {
                HistoryStats s = l[i].Stats;
                if (i > 0) b.Append(',');
                b.Append("{\"k\":").Append(LiveJson.Str(l[i].Kind)).Append(",\"p\":").Append(LiveJson.Str(l[i].Profile)).Append(",\"u\":").Append(LiveJson.Str(s.Profile ?? ""))
                    .Append(",\"n\":").Append(s.Count.ToString(CultureInfo.InvariantCulture)).Append(",\"t\":").Append(N(s.Total)).Append(",\"lo\":").Append(N(s.Low)).Append(",\"hi\":").Append(N(s.High))
                    .Append(",\"r\":").Append(N(s.Restarts)).Append(",\"rs\":").Append(N(s.RestartSeconds));
                Dict(b, "ph", s.Phases);
                Dict(b, "it", s.Items);
                b.Append('}');
            }
            return b.Append(']').ToString();
        }

        static void Dict(StringBuilder b, string name, Dictionary<string, double> d)
        {
            b.Append(",\"").Append(name).Append("\":{");
            int n = 0;
            foreach (KeyValuePair<string, double> kv in d)
            {
                if (n >= LiveViewContract.MaxHistoryItems) break;
                if (n++ > 0) b.Append(',');
                b.Append(LiveJson.Str(kv.Key)).Append(':').Append(N(kv.Value));
            }
            b.Append('}');
        }

        static double Num(Dictionary<string, object> d, string k, double max)
        {
            object v = ImeJson.Get(d, k);
            double x = v is long ? (long)v : v is double ? (double)v : 0;
            if (double.IsNaN(x) || x < 0) return 0;
            return Math.Min(x, max);
        }

        // Null when the text is not a history list; values out of range are cut. Only from a signed live.json.
        public static List<Entry> Parse(string text)
        {
            List<Entry> l = new List<Entry>();
            if (string.IsNullOrEmpty(text)) return l;
            List<object> arr = ImeJson.Parse(text) as List<object>;
            if (arr == null) return null;
            foreach (object o in arr)
            {
                Dictionary<string, object> d = o as Dictionary<string, object>;
                if (d == null || l.Count >= LiveViewContract.MaxHistoryEntries) continue;
                Entry e = new Entry();
                e.Kind = ImeJson.Get(d, "k") as string ?? "";
                e.Profile = ImeJson.Get(d, "p") as string ?? "";
                HistoryStats s = new HistoryStats();
                string used = ImeJson.Get(d, "u") as string;
                s.Profile = string.IsNullOrEmpty(used) ? null : used;
                s.Count = (int)Num(d, "n", 1000);
                s.Total = Num(d, "t", 86400);
                s.Low = Num(d, "lo", 86400);
                s.High = Num(d, "hi", 86400);
                s.Restarts = Num(d, "r", 100);
                s.RestartSeconds = Num(d, "rs", 3600);
                foreach (string name in new string[] { "ph", "it" })
                {
                    Dictionary<string, object> m = ImeJson.Get(d, name) as Dictionary<string, object>;
                    if (m == null) continue;
                    foreach (KeyValuePair<string, object> kv in m)
                    {
                        if ((name == "ph" ? s.Phases : s.Items).Count >= LiveViewContract.MaxHistoryItems) break;
                        double x = kv.Value is long ? (long)kv.Value : kv.Value is double ? (double)kv.Value : 0;
                        if (x > 0 && x <= 86400) (name == "ph" ? s.Phases : s.Items)[kv.Key] = x;
                    }
                }
                e.Stats = s;
                l.Add(e);
            }
            return l;
        }

        // What TrackVice uses for a session: the stats of its kind and profile, else of its kind.
        public static HistoryStats For(List<Entry> l, Session s)
        {
            if (l == null || s == null) return null;
            string kind = s.Kind ?? "", profile = s.GetInfo("Task sequence") ?? s.GetInfo("Autopilot profile") ?? "";
            Entry any = null;
            foreach (Entry e in l)
            {
                if (!string.Equals(e.Kind, kind, StringComparison.OrdinalIgnoreCase)) continue;
                if (profile.Length > 0 && string.Equals(e.Profile, profile, StringComparison.OrdinalIgnoreCase)) return e.Stats;
                if (e.Profile.Length == 0) any = e;
            }
            return any == null ? null : any.Stats;
        }

        public static ExpectedTimes Expected(List<Entry> l, Session s)
        {
            HistoryStats h = For(l, s);
            if (h == null) return null;
            ExpectedTimes e = new ExpectedTimes();
            e.History = h;
            return e;
        }
    }
}
