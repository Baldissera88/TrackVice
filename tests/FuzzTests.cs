namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.IO.Compression;
    using System.Runtime.Serialization;
    using System.Text;
    using System.Xml;

    // Hostile input, by the thousand: everything the viewer reads from storage, from Intune, from a file someone sent
    // or from its own folder is fed text and bytes made to break it. A reader may refuse with the error it is known
    // to give; it may not fail in another way, take seconds, grow without limit, or let the text through to HTML, CSV
    // or a command line as more than text. The inputs are the same on every run.
    public static partial class FuzzTests
    {
        static readonly DateTime Now = new DateTime(2026, 11, 28, 12, 0, 0, DateTimeKind.Utc);

        public static void Run()
        {
            Sessions();
            Stores();
            Customers();
            Updates();
            Logs();
            Graph();
            Links();
            CommandLines();
            Local();
            // The parsers of branches n3/n4 (status line, receiver, wizard state) and n1 (log masking).
            NewN3();
            NewN1();
            // The readers of the speed round (q-v1, q-v2, q-a1) and its review.
            NewQ();
        }

        // "fuzz [seed] [scale]": only these tests, with other inputs or more of them.
        public static int Only(string[] args)
        {
            ulong seed;
            int scale;
            if (args.Length > 1 && ulong.TryParse(args[1], out seed)) Fuzz.Seed = seed;
            if (args.Length > 2 && int.TryParse(args[2], out scale) && scale > 0) Fuzz.Scale = scale;
            Fuzz.Verbose = true;
            System.Diagnostics.Stopwatch w = System.Diagnostics.Stopwatch.StartNew();
            SecondPassTests.Run();
            Run();
            Console.WriteLine(T.Passed + " passed, " + T.Failed + " failed, " + (w.ElapsedMilliseconds / 1000.0).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " s");
            return T.Failed == 0 ? 0 : 1;
        }

        static readonly Type[] SessionErrors = { typeof(SerializationException), typeof(InvalidDataException), typeof(XmlException) };

        static string[] seeds;

        // Real sessions to start from: the two demo deployments, part of the way and at their end.
        static string[] SessionSeeds()
        {
            if (seeds != null) return seeds;
            List<string> l = new List<string>();
            foreach (string name in new string[] { "autopilot", "osd" })
                foreach (double at in new double[] { 200, 100000 })
                {
                    using (Engine e = Engine.ForDemo(name))
                    {
                        e.DemoTo(at);
                        l.Add(e.S.ToJson());
                    }
                }
            l.Add("{}");
            l.Add("{\"Computer\":\"PC1\",\"Items\":[{\"Key\":\"a\",\"Name\":\"A\",\"PhaseKey\":\"p\",\"StateName\":\"Failed\",\"Attempts\":[{}],\"Info\":[{\"Key\":\"k\",\"Value\":\"v\"}]}],\"Phases\":[{\"Key\":\"p\",\"Name\":\"P\"}],"
                + "\"Events\":[{\"ItemKey\":\"a\",\"Text\":\"t\",\"Evidence\":{\"Kind\":\"Log\",\"Path\":\"C:\\\\x.log\",\"Line\":3,\"Text\":\"e\"}}],\"Findings\":[{\"Kind\":\"Failed\",\"ItemKey\":\"a\",\"Severity\":2}],\"Notes\":[\"n\"],\"Outages\":[{}]}");
            seeds = l.ToArray();
            return seeds;
        }

        static void Sessions()
        {
            string[] from = SessionSeeds();

            // The JSON of a session with changes anywhere in it.
            Fuzz.Run("session json", 1500, SessionErrors, delegate (FuzzRng r, int i)
            {
                string json = Fuzz.Mutate(r, r.Pick(from));
                Session s = Read(json);
                return s == null ? null : Use(s, r, i % 10 == 0);
            });

            // A session that is valid JSON, with every field set to what a hostile device could send.
            Fuzz.Run("session fields", 150, SessionErrors, delegate (FuzzRng r, int i)
            {
                Session made = (Session)Fuzz.Fill(r, typeof(Session), 0);
                string json;
                try { json = Plain(made); }
                catch (Exception) { return null; }
                Session s = Read(json);
                return s == null ? null : Use(s, r, true);
            });

            // The upload itself: gzip with changed bytes. Unpack turns every failure into a StoreException.
            byte[][] packed = new byte[from.Length][];
            for (int k = 0; k < from.Length; k++) packed[k] = Gzip(Encoding.UTF8.GetBytes(from[k]));
            Fuzz.Run("session gzip", 1500, new Type[] { typeof(StoreException) }, delegate (FuzzRng r, int i)
            {
                byte[] b = Fuzz.Mutate(r, r.Pick(packed));
                Session s = AgentData.Unpack(b);
                return s == null ? "no session and no error" : null;
            });
        }

        // The session, or null when the reader of the JSON refused the text. What TrackVice does with a session after
        // that (limits, clean-up, the lookups) may not fail.
        static Session Read(string json)
        {
            try { return Session.FromJson(json); }
            catch (Exception ex)
            {
                if (Fuzz.Is(ex, SessionErrors)) return null;
                // The reader of the runtime names bad JSON in its own ways. Only a failure in TrackVice's own code counts.
                string st = ex.ToString();
                foreach (string own in new string[] { "TrackVice.Session.Fix", "TrackVice.Session.Sanitize", "TrackVice.Session.Rebuild", "TrackVice.Txt.", "TrackVice.EnrollmentAnchor", "TrackVice.OffTime", "TrackVice.AppGroups" })
                    if (st.IndexOf(own, StringComparison.Ordinal) >= 0) throw;
                if (ex is OutOfMemoryException) throw;
                return null;
            }
        }

        static byte[] Gzip(byte[] raw)
        {
            using (MemoryStream ms = new MemoryStream())
            {
                using (GZipStream gz = new GZipStream(ms, CompressionMode.Compress, true)) gz.Write(raw, 0, raw.Length);
                return ms.ToArray();
            }
        }

        // The JSON of a session as a device that is not TrackVice could write it: no clean-up on the way out.
        static string Plain(Session s)
        {
            DataContractJsonSerializerSettingsHolder.Ensure();
            using (MemoryStream ms = new MemoryStream())
            {
                DataContractJsonSerializerSettingsHolder.Session.WriteObject(ms, s);
                return Encoding.UTF8.GetString(ms.ToArray());
            }
        }

        static class DataContractJsonSerializerSettingsHolder
        {
            public static System.Runtime.Serialization.Json.DataContractJsonSerializer Session;

            public static void Ensure()
            {
                if (Session != null) return;
                System.Runtime.Serialization.Json.DataContractJsonSerializerSettings s = new System.Runtime.Serialization.Json.DataContractJsonSerializerSettings();
                s.DateTimeFormat = new DateTimeFormat("yyyy'-'MM'-'dd'T'HH':'mm':'ss'.'fffK");
                s.UseSimpleDictionaryFormat = true;
                Session = new System.Runtime.Serialization.Json.DataContractJsonSerializer(typeof(Session), s);
            }
        }

        const int MaxHtml = 60 * 1024 * 1024, MaxCsv = 60 * 1024 * 1024;

        // Everything the viewer does with a session it has read. Returns what went wrong, or null.
        static string Use(Session s, FuzzRng r, bool all)
        {
            string why = Limits(s);
            if (why != null) return why;
            if (!all) { Report.Html(s, Now); return null; }

            why = Fuzz.HtmlProblem(Report.Html(s, Now), MaxHtml);
            if (why != null) return "report: " + why;
            CustomerReportOptions o = new CustomerReportOptions();
            o.Customer = Fuzz.NastyText(r);
            o.PreparedBy = Fuzz.NastyText(r);
            why = Fuzz.HtmlProblem(CustomerReport.Html(s, Now, o), MaxHtml);
            if (why != null) return "customer report: " + why;
            BatchRow row = new BatchRow();
            row.Device = s.Computer ?? Fuzz.NastyText(r);
            row.User = Fuzz.NastyText(r);
            row.Profile = Fuzz.NastyText(r);
            row.Result = r.Pick(new string[] { ReportResult.Done, ReportResult.Failed, ReportResult.DoneWithFailures, ReportResult.Running, Fuzz.NastyText(r) ?? "" });
            row.StartUtc = s.FirstUtc;
            row.EndUtc = Now;
            row.Seconds = r.Chance(80) ? 1800 : r.Pick(new double[] { -1, double.NaN, double.MaxValue, 1e12 });
            row.S = s;
            BatchOptions bo = new BatchOptions();
            bo.Customer = Fuzz.NastyText(r);
            bo.PreparedBy = Fuzz.NastyText(r);
            bo.PeriodText = Fuzz.NastyText(r);
            bo.FilterText = Fuzz.NastyText(r);
            bo.FromDay = Now.Date.AddDays(-7);
            bo.ToDay = Now.Date;
            bo.PerDevice = true;
            List<BatchRow> rows = new List<BatchRow>();
            rows.Add(row);
            why = Fuzz.HtmlProblem(CustomerReportBatch.Html(rows, bo, Now), MaxHtml);
            if (why != null) return "batch report: " + why;

            List<Session> one = new List<Session>();
            one.Add(s);
            List<string> keys = new List<string>();
            keys.Add(Fuzz.NastyText(r));
            why = Fuzz.CsvProblem(DataExport.EnrollmentsCsv(one, keys, Now), MaxCsv);
            if (why != null) return "enrollments.csv: " + why;
            why = Fuzz.CsvProblem(DataExport.ItemsCsv(one, keys, Now), MaxCsv);
            if (why != null) return "items.csv: " + why;
            why = Fuzz.CsvProblem(DataExport.FindingsCsv(one, keys), MaxCsv);
            if (why != null) return "findings.csv: " + why;
            foreach (TEvent e in s.Events)
            {
                // Report.Q guards the same starts as DataExport, wide forms included.
                why = Fuzz.CsvProblem("a\r\n" + Report.Q(e.Text) + "\r\n", MaxCsv);
                if (why != null) return "events.csv: " + why;
                if (s.Events.IndexOf(e) > 20) break;
            }

            FleetStats st = FleetStats.Build(one, Now);
            why = Fuzz.HtmlProblem(Report.FleetHtml(st, Fuzz.NastyText(r), Now), MaxHtml);
            if (why != null) return "fleet report: " + why;

            string ticket = Ticket.Text(s, Now, TimeSpan.Zero, Fuzz.NastyText(r), Fuzz.NastyText(r));
            if (ticket == null || ticket.Length > 4 * 1024 * 1024) return "ticket text of " + (ticket == null ? 0 : ticket.Length) + " characters";

            Dictionary<string, string> meta = AgentData.Summary(s, Now, r.Chance(50));
            foreach (KeyValuePair<string, string> p in meta)
                if (p.Value != null && p.Value.Length > 8192) return "metadata " + p.Key + " of " + p.Value.Length + " characters";

            Session masked = Secrets.MaskedCopy(s);
            why = Unmasked(masked);
            if (why != null) return why;

            new AlertWatch(null).Check(s, r.Chance(50), Now);
            SessionDiff.Compare(s, Now, s, Now);
            TimeLeft.Estimate(s, Now, TimeSpan.Zero, null, null);
            DeploymentEstimate.Make(s, Now, TimeSpan.Zero, null);
            State state;
            string stateText;
            RecentStore.StateOf(s, out state, out stateText);
            WallModel.Ended(s);
            NetworkOutages.Summary(s);
            foreach (Item it in s.Items)
            {
                NetworkOutages.NearItem(s, it);
                it.Duration(Now);
                Explain.Hint(it);
                Explain.ScriptError(it);
            }
            foreach (Phase p in s.Phases) p.Duration(Now);
            DiagnosticsStatus.Of(s);
            DeviceFacts.Card(s);
            Who.Label(s);

            // Read again from what TrackVice writes: a session it saved must be one it can open.
            Session again = Session.FromJson(s.ToJson());
            if (again.Items.Count != s.Items.Count) return "saved and read again: " + again.Items.Count + " items, was " + s.Items.Count;
            return null;
        }

        static readonly System.Text.RegularExpressions.Regex Leak = new System.Text.RegularExpressions.Regex(
            @"(?<![\w-])(?:sig=|password=|AccountKey=|Bearer\s+eyJ)" + Fuzz.Mark + "SECRET", System.Text.RegularExpressions.RegexOptions.None, TimeSpan.FromSeconds(5));

        static string Leaks(string what, string text)
        {
            if (text == null || text.IndexOf("SECRET", StringComparison.Ordinal) < 0) return null;
            System.Text.RegularExpressions.Match m = Leak.Match(text);
            return m.Success ? "a masked " + what + " still holds a secret: " + Fuzz.Show(text.Substring(Math.Max(0, m.Index - 30), Math.Min(text.Length - Math.Max(0, m.Index - 30), 110))) : null;
        }

        // The texts a masked session promises to have masked.
        static string Unmasked(Session s)
        {
            string why;
            foreach (Pair p in s.Info) if ((why = Leaks("info", p.Value)) != null) return why;
            foreach (string n in s.Notes) if ((why = Leaks("note", n)) != null) return why;
            foreach (Item i in s.Items)
            {
                foreach (Pair p in i.Info) if ((why = Leaks("item info", p.Value)) != null) return why;
                foreach (Attempt a in i.Attempts) if ((why = Leaks("command", a.Command)) != null) return why;
            }
            foreach (TEvent e in s.Events)
            {
                if ((why = Leaks("event", e.Text)) != null) return why;
                if (e.Evidence != null && (why = Leaks("evidence", e.Evidence.Text)) != null) return why;
            }
            foreach (Finding f in s.Findings)
                if ((why = Leaks("finding", f.Message) ?? Leaks("finding title", f.Title) ?? Leaks("hint", f.Hint)) != null) return why;
            return null;
        }

        // The limits a session keeps after it is read, whatever was in the file.
        static string Limits(Session s)
        {
            if (s.Items.Count > Session.MaxItems) return s.Items.Count + " items";
            if (s.Events.Count > Session.MaxEvents) return s.Events.Count + " events";
            string why = Text("Computer", s.Computer, Session.MaxName, false) ?? Text("User", s.User, Session.MaxName, false) ?? Text("OsVersion", s.OsVersion, Session.MaxName, false);
            if (why != null) return why;
            foreach (Item i in s.Items)
            {
                why = Text("item name", i.Name, Session.MaxName, false) ?? Text("item key", i.Key, Session.MaxKey, false) ?? Text("item kind", i.Kind, Session.MaxName, false);
                if (why != null) return why;
                if (i.Percent.HasValue && (i.Percent.Value < 0 || i.Percent.Value > 100)) return "percent " + i.Percent.Value;
                foreach (Pair p in i.Info)
                {
                    why = Text("item info key", p.Key, Session.MaxName, false) ?? Text("item info", p.Value, Session.MaxText, true);
                    if (why != null) return why;
                }
            }
            foreach (Pair p in s.Info)
            {
                why = Text("info key", p.Key, Session.MaxName, false) ?? Text("info", p.Value, Session.MaxText, true);
                if (why != null) return why;
            }
            foreach (TEvent e in s.Events)
            {
                why = Text("event", e.Text, Session.MaxText, true) ?? Text("event source", e.Source, Session.MaxName, false);
                if (why != null) return why;
                if (e.Evidence != null)
                {
                    why = Text("evidence", e.Evidence.Text, Session.MaxText, true) ?? Text("evidence path", e.Evidence.Path, Session.MaxKey, false);
                    if (why != null) return why;
                }
            }
            foreach (Finding f in s.Findings)
            {
                why = Text("finding title", f.Title, Session.MaxName, false) ?? Text("finding", f.Message, Session.MaxText, true) ?? Text("hint", f.Hint, Session.MaxText, true);
                if (why != null) return why;
            }
            return null;
        }

        // Text that is shown: no longer than max, and nothing in it that is not seen but changes what is seen.
        public static string Text(string what, string s, int max, bool lines)
        {
            if (s == null) return null;
            if (s.Length > max) return what + " of " + s.Length + " characters";
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c < ' ' && !(lines && (c == '\t' || c == '\r' || c == '\n'))) return what + " with the control character U+" + ((int)c).ToString("X4");
                if (c == '\u007f' || (c >= '\u0080' && c <= '\u009f') || c == '\u2028' || c == '\u2029') return what + " with the control character U+" + ((int)c).ToString("X4");
                if ((c >= '\u202A' && c <= '\u202E') || (c >= '\u2066' && c <= '\u2069') || c == '\u200E' || c == '\u200F' || c == '\u061C') return what + " with the direction mark U+" + ((int)c).ToString("X4");
                if (c == '\u200B' || c == '\u2060' || c == '\uFEFF' || c == '\u00AD' || c == '\u180E' || (c >= '\u2061' && c <= '\u2064') || (c >= '\u206A' && c <= '\u206F') || (c >= '\uFFF9' && c <= '\uFFFB'))
                    return what + " with the unseen character U+" + ((int)c).ToString("X4");
                if (c == '\u3164' || c == '\u115F' || c == '\u1160' || c == '\uFFA0') return what + " with the blank letter U+" + ((int)c).ToString("X4");
                if (char.IsHighSurrogate(c))
                {
                    if (i + 1 >= s.Length || !char.IsLowSurrogate(s[i + 1])) return what + " with half a character at " + i;
                    int cp = char.ConvertToUtf32(c, s[i + 1]);
                    if (cp >= 0xE0000 && cp <= 0xE007F) return what + " with the tag character U+" + cp.ToString("X");
                    i++;
                }
                else if (char.IsLowSurrogate(c)) return what + " with half a character at " + i;
            }
            return null;
        }
    }
}
