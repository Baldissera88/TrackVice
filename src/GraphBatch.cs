namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Text;

    // One call inside a $batch. Url is relative to the version root, such as "/deviceManagement/managedDevices/{id}/deviceCompliancePolicyStates".
    public sealed class BatchRequest
    {
        public string Id, Method = "GET", Url;
        public string Body;
    }

    // What came back for one call of a batch.
    public sealed class BatchAnswer
    {
        public string Id;
        public int Status;
        // Set when this call was throttled (HTTP 429, 503 or 504): how long Graph asked to wait.
        public TimeSpan? RetryAfter;
        public Dictionary<string, object> Json;

        public bool Ok
        {
            get { return Status >= 200 && Status < 300; }
        }

        public bool Throttled
        {
            get { return RetryAfter.HasValue; }
        }
    }

    // Reads of up to 20 calls in one request (POST /beta/$batch). A batch only carries reads. Every call has its own status,
    // and a throttled call has its own Retry-After: it is sent again alone, later, and the rest of the batch is kept.
    public static class GraphBatch
    {
        public const int MaxItems = 20;
        public const string BetaUrl = "https://graph.microsoft.com/beta/$batch";
        public const string V1Url = "https://graph.microsoft.com/v1.0/$batch";

        // The calls in groups of at most MaxItems, in order.
        public static List<List<BatchRequest>> Split(List<BatchRequest> items)
        {
            List<List<BatchRequest>> parts = new List<List<BatchRequest>>();
            if (items == null) return parts;
            List<BatchRequest> cur = null;
            foreach (BatchRequest r in items)
            {
                if (r == null) continue;
                if (cur == null || cur.Count >= MaxItems) { cur = new List<BatchRequest>(); parts.Add(cur); }
                cur.Add(r);
            }
            return parts;
        }

        // The JSON body of one batch. A call without an id gets its number.
        public static string BuildRequest(List<BatchRequest> items)
        {
            List<object> l = new List<object>();
            int n = 0;
            foreach (BatchRequest r in items ?? new List<BatchRequest>())
            {
                if (r == null) continue;
                n++;
                string id = string.IsNullOrEmpty(r.Id) ? n.ToString(CultureInfo.InvariantCulture) : r.Id;
                Dictionary<string, object> o = SetupJson.Obj("id", id, "method", string.IsNullOrEmpty(r.Method) ? "GET" : r.Method, "url", r.Url ?? "");
                if (!string.IsNullOrEmpty(r.Body))
                {
                    o["body"] = ImeJson.Parse(r.Body);
                    o["headers"] = SetupJson.Obj("Content-Type", "application/json");
                }
                l.Add(o);
            }
            return SetupJson.Write(SetupJson.Obj("requests", l));
        }

        // The answers of one batch, one per call that came back. A shape that is not understood gives no answers.
        public static List<BatchAnswer> ParseAnswer(Dictionary<string, object> reply, DateTime nowUtc)
        {
            List<BatchAnswer> list = new List<BatchAnswer>();
            List<object> v = ImeJson.Get(reply, "responses") as List<object>;
            if (v == null) return list;
            foreach (object o in v)
            {
                Dictionary<string, object> d = o as Dictionary<string, object>;
                if (d == null) continue;
                string id = Http.Str(d, "id");
                if (string.IsNullOrEmpty(id)) continue;
                BatchAnswer a = new BatchAnswer();
                a.Id = id;
                long? st = ImeJson.Long(ImeJson.Get(d, "status"));
                a.Status = st.HasValue && st.Value > 0 && st.Value < 1000 ? (int)st.Value : 0;
                object body = ImeJson.Get(d, "body");
                a.Json = body as Dictionary<string, object> ?? Unpack(body as string);
                a.RetryAfter = RetryAfter.ForGraph(a.Status, HeaderOf(d, "Retry-After"), nowUtc, 0);
                list.Add(a);
            }
            return list;
        }

        // An answer that came as text: a report inside a batch can be JSON as text or its base64. Null when it is neither.
        public static Dictionary<string, object> Unpack(string text)
        {
            if (string.IsNullOrEmpty(text)) return null;
            string t = text.Trim();
            if (!t.StartsWith("{", StringComparison.Ordinal))
            {
                try { t = Encoding.UTF8.GetString(Convert.FromBase64String(t)).TrimStart('\uFEFF'); }
                catch (FormatException) { return null; }
            }
            bool complete;
            Dictionary<string, object> d = ImeJson.Parse(t, out complete) as Dictionary<string, object>;
            return complete ? d : null;
        }

        static string HeaderOf(Dictionary<string, object> d, string name)
        {
            Dictionary<string, object> h = ImeJson.Get(d, "headers") as Dictionary<string, object>;
            if (h == null) return null;
            foreach (KeyValuePair<string, object> kv in h)
                if (string.Equals(kv.Key, name, StringComparison.OrdinalIgnoreCase)) return Convert.ToString(kv.Value, CultureInfo.InvariantCulture);
            return null;
        }

        // Sends the calls in groups of MaxItems and returns every answer, in the order of the calls. A call that got no answer
        // is given status 0. When a call was throttled, the gate of the sign-in is blocked for the longest wait asked, so the
        // other readers of the sign-in hold back too. Nothing is sent again here: Again lists what to send alone later.
        public static List<BatchAnswer> Run(IGraph g, List<BatchRequest> items, bool beta)
        {
            return Run(g, items, beta, true);
        }

        // blockGate false: a throttled call does not make the other readers of the sign-in wait. The caller then holds back
        // that one endpoint itself until the time Graph gave (the Mobile page does: Graph judges each call of a batch by itself).
        public static List<BatchAnswer> Run(IGraph g, List<BatchRequest> items, bool beta, bool blockGate)
        {
            List<BatchAnswer> all = new List<BatchAnswer>();
            DateTime now = DateTime.UtcNow;
            TimeSpan longest = TimeSpan.Zero;
            foreach (List<BatchRequest> part in Split(items))
            {
                Dictionary<string, object> reply = g.Post(beta ? BetaUrl : V1Url, BuildRequest(part));
                List<BatchAnswer> got = ParseAnswer(reply, now);
                foreach (BatchRequest r in part)
                {
                    BatchAnswer a = null;
                    foreach (BatchAnswer x in got) if (x.Id == r.Id) { a = x; break; }
                    if (a == null) { a = new BatchAnswer(); a.Id = r.Id; }
                    if (a.RetryAfter.HasValue && a.RetryAfter.Value > longest) longest = a.RetryAfter.Value;
                    all.Add(a);
                }
            }
            GraphClient c = g as GraphClient;
            if (blockGate && c != null && longest > TimeSpan.Zero) c.Gate.Block(longest);
            return all;
        }

        // The calls whose answer was throttled, to send alone after the wait.
        public static List<BatchRequest> Again(List<BatchRequest> items, List<BatchAnswer> answers)
        {
            List<BatchRequest> l = new List<BatchRequest>();
            foreach (BatchRequest r in items ?? new List<BatchRequest>())
                foreach (BatchAnswer a in answers ?? new List<BatchAnswer>())
                    if (a.Id == r.Id && a.Throttled) { l.Add(r); break; }
            return l;
        }
    }
}
