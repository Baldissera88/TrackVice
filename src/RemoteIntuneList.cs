namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;

    // The Autopilot deployments of one sign-in, page by page. It keeps what it read:
    //   - A list of one page is read each time.
    //   - A longer list is read whole at most every ten minutes, or when the person asks. In between only its first page is read,
    //     and only when the last whole read came newest first, so that page holds what is new. In another order nothing is read
    //     in between: the kept list is shown, with the time of its read.
    //   - When a page fails, the pages before it and the older rows stay, and the next read goes on at that page.
    //   - After MaxPages pages it stops and says so. More() reads on from there.
    public sealed class RemoteIntuneList
    {
        public static readonly TimeSpan WholeEvery = TimeSpan.FromMinutes(10);
        public const int PagesAtOnce = 50;

        public int MaxPages = PagesAtOnce;
        public Func<DateTime> Clock = delegate { return DateTime.UtcNow; };

        readonly IGraph graph;
        readonly object sync = new object();
        Dictionary<string, Dictionary<string, object>> rows = new Dictionary<string, Dictionary<string, object>>(StringComparer.OrdinalIgnoreCase);
        // The IDs of the running whole read, to drop what is gone when it ends. Null when none is running.
        HashSet<string> seen;
        List<Dictionary<string, object>> inOrder;
        // The page to go on with, and how many were read.
        string next;
        int pages, allowed;
        bool newestFirst, whole, fresh, sent;
        DateTime wholeUtc = DateTime.MinValue, startedUtc = DateTime.MinValue;
        // Why the last page did not come, or null.
        GraphException failed;

        public RemoteIntuneList(IGraph g)
        {
            graph = g;
        }

        // The person pressed Refresh: the next Read reads the whole list.
        public void Ask()
        {
            lock (sync) fresh = true;
        }

        // The next Read goes on where the list was cut.
        public void More()
        {
            lock (sync) if (Cut) allowed = pages + MaxPages;
        }

        // The list has more pages than were read, and no page failed.
        public bool Cut
        {
            get { return next != null && failed == null && pages > 0; }
        }

        public GraphException Failed
        {
            get { return failed; }
        }

        public int Count
        {
            get { lock (sync) return rows.Count; }
        }

        // Reads what is due and returns every row that is kept. Throws only when the first page does not come: the caller then
        // still has the rows of the last read.
        public List<Dictionary<string, object>> Read()
        {
            lock (sync)
            {
                DateTime now = Clock();
                bool asked = fresh;
                fresh = false;
                sent = false;
                bool recent = startedUtc != DateTime.MinValue && now >= startedUtc && now - startedUtc < WholeEvery;
                // A page that was refused, not only late, gets the same refusal again: Refresh then starts anew.
                bool refused = failed != null && !(failed is GraphWaitException) && failed.Status >= 400 && failed.Status < 500;
                if (next != null && recent && (failed != null || pages < allowed) && !(asked && (failed == null || refused))) GoOn();
                else if (!asked && whole && pages > 1 && recent) { if (newestFirst) FirstOnly(); }
                else Whole(now);
                return new List<Dictionary<string, object>>(rows.Values);
            }
        }

        void Whole(DateTime now)
        {
            sent = true;
            Dictionary<string, object> r = IntuneCatalog.FirstPage(graph);
            startedUtc = now;
            seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            inOrder = new List<Dictionary<string, object>>();
            failed = null;
            whole = false;
            pages = 0;
            // What the person loaded with More stays loaded.
            allowed = Math.Max(allowed, MaxPages);
            Take(r);
            GoOn();
        }

        void GoOn()
        {
            sent = true;
            failed = null;
            try
            {
                while (next != null && pages < allowed) Take(graph.Get(next));
            }
            catch (GraphException ex) { failed = ex; return; }
            // To the end, or to where it is cut: a row the read did not meet is gone from Intune, or is behind the cut.
            whole = true;
            wholeUtc = Clock();
            newestFirst = IsNewestFirst(inOrder);
            List<string> gone = new List<string>();
            foreach (string id in rows.Keys) if (!seen.Contains(id)) gone.Add(id);
            foreach (string id in gone) rows.Remove(id);
        }

        void Take(Dictionary<string, object> r)
        {
            // The link first: one that does not lead to Microsoft Graph stops the read.
            string link = GraphLinks.Next(r);
            foreach (Dictionary<string, object> e in Entries(r))
            {
                string id = Http.Str(e, "id");
                if (string.IsNullOrEmpty(id)) continue;
                rows[id] = e;
                seen.Add(id);
                inOrder.Add(e);
            }
            next = link;
            pages++;
        }

        // The first page alone: new deployments and those that changed. When none of it is known, more than a page is new.
        void FirstOnly()
        {
            sent = true;
            List<Dictionary<string, object>> page = Entries(IntuneCatalog.FirstPage(graph));
            bool known = page.Count == 0;
            foreach (Dictionary<string, object> e in page) if (rows.ContainsKey(Http.Str(e, "id") ?? "")) known = true;
            if (!known) { Whole(Clock()); return; }
            foreach (Dictionary<string, object> e in page) { string id = Http.Str(e, "id"); if (!string.IsNullOrEmpty(id)) rows[id] = e; }
        }

        static List<Dictionary<string, object>> Entries(Dictionary<string, object> r)
        {
            List<Dictionary<string, object>> l = new List<Dictionary<string, object>>();
            List<object> value = ImeJson.Get(r, "value") as List<object>;
            if (value != null) foreach (object o in value) { Dictionary<string, object> e = o as Dictionary<string, object>; if (e != null) l.Add(e); }
            return l;
        }

        // True when the records came newest first, by the time of the event or by the start of the deployment. Microsoft does not
        // document the order, so it is looked at after every whole read. A record without the time proves nothing.
        public static bool IsNewestFirst(List<Dictionary<string, object>> list)
        {
            foreach (string key in new string[] { "eventDateTime", "deploymentStartDateTime" })
            {
                DateTime last = DateTime.MaxValue;
                bool ok = list.Count > 1;
                foreach (Dictionary<string, object> e in list)
                {
                    DateTime? t = IntuneCatalog.Time(e, key);
                    if (!t.HasValue || t.Value > last) { ok = false; break; }
                    last = t.Value;
                }
                if (ok) return true;
            }
            return false;
        }

        // What the person must know about the list that is shown, or null when it is all there and was read now.
        public string Note
        {
            get
            {
                lock (sync)
                {
                    string n = rows.Count.ToString("N0", CultureInfo.InvariantCulture);
                    if (failed != null)
                        return "page " + (pages + 1).ToString(CultureInfo.InvariantCulture) + " of the list could not be read, so older rows may be out of date or missing. " + Why(failed);
                    if (Cut) return "showing the first " + n + " deployments Intune gave. Load more reads on";
                    if (whole && pages > 1)
                        return "the whole list (" + pages.ToString(CultureInfo.InvariantCulture) + " pages) was read at " + wholeUtc.ToLocalTime().ToString("HH:mm", CultureInfo.InvariantCulture)
                            + " and is read again every " + ((int)WholeEvery.TotalMinutes).ToString(CultureInfo.InvariantCulture) + " min" + (newestFirst ? ", the newest page each time" : "") + ". Refresh reads it now";
                    return null;
                }
            }
        }

        static string Why(GraphException ex)
        {
            GraphWaitException w = ex as GraphWaitException;
            if (w != null) return GraphClientErrors.WaitWords(w.Status) + ". Read on at " + w.RetryAfterUtc.ToLocalTime().ToString("HH:mm", CultureInfo.InvariantCulture);
            return (ex.Message ?? "").Trim().TrimEnd('.') + ". The next read goes on there";
        }

        // Whether the last Read sent anything.
        public bool Sent
        {
            get { return sent; }
        }
    }
}
