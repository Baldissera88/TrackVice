namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Runtime.Serialization;
    using System.Text;
    using System.Xml;

    // Hostile input for the readers of the speed round: ETags and content values from the listing, conditional reads
    // (304 or a new body), Retry-After, the Refresh policy value, the agent's running mark, the Overview reuse rule and
    // the incremental reader of IME logs.
    public static partial class FuzzTests
    {
        sealed class FuzzConditional : ISessionStore, IConditionalStore
        {
            public byte[] Next;
            public bool Same;
            public string Etag;
            public string Title { get { return "fuzz"; } }
            public void Put(string name, byte[] data, Dictionary<string, string> meta) { }
            public List<StoreEntry> List(string prefix) { return new List<StoreEntry>(); }
            public byte[] Get(string name) { return Next; }
            public byte[] GetIfChanged(string name, long maxBytes, ref string version)
            {
                if (Same && version != null) return null;
                version = StoreVersion.Clean(Etag);
                if (Next != null && Next.Length > maxBytes) throw new StoreException("too large");
                return Next ?? new byte[0];
            }
        }

        static void NewQ()
        {
            Fuzz.Run("store version", 5000, null, delegate (FuzzRng r, int i)
            {
                string tag = r.Chance(70) ? Fuzz.Mutate(r, r.Chance(50) ? "\"0x8DC1A2B3C4D5E6F\"" : "W/\"5f-2a\"") : Fuzz.NastyText(r);
                string c = StoreVersion.Clean(tag);
                if (c != null)
                {
                    if (c.Length > StoreVersion.MaxLength) return "a long ETag kept";
                    foreach (char ch in c) if (ch <= ' ' || ch > '~') return "a character that could end a header: " + Fuzz.Show(c);
                }
                StoreEntry e = new StoreEntry();
                e.Name = "sessions/PC1.json.gz";
                e.ETag = StoreVersion.Clean(r.Chance(50) ? tag : null);
                e.ContentMd5 = StoreVersion.Clean(r.Chance(50) ? Fuzz.Mutate(r, "q1w2e3r4t5y6u7i8o9p0==") : null);
                if (r.Chance(60)) e.Meta[StoreVersion.ContentKey] = r.Chance(60) ? Fuzz.Mutate(r, "00112233445566778899aabbccddeeff") : Fuzz.NastyText(r) ?? "";
                e.Size = r.Chance(50) ? r.Int(100000) : -r.Int(5);
                e.ModifiedUtc = Fuzz.Time(r);
                string stamp = StoreVersion.Content(e);
                if (stamp == null) return null;
                if (stamp.Length > 160) return "a long stamp";
                foreach (char ch in stamp) if (char.IsControl(ch)) return "a control character in the stamp";
                string v;
                if (stamp.StartsWith("c:", StringComparison.Ordinal) && !(e.Meta.TryGetValue(StoreVersion.ContentKey, out v) && StoreVersion.IsHex32(v))) return "a content stamp from a value that is not 32 hex";
                return null;
            });

            string xml = "<?xml version=\"1.0\"?><EnumerationResults><Blobs><Blob><Name>sessions/a.json.gz</Name><Properties><Last-Modified>Sat, 28 Nov 2026 11:58:00 GMT</Last-Modified><Etag>\"0x1\"</Etag><Content-MD5>q1w2e3==</Content-MD5><Content-Length>5</Content-Length></Properties>"
                + "<Metadata><computer>PC1</computer><content>00112233445566778899aabbccddeeff</content><beat>60</beat><updated>2026-11-28T11:58:00Z</updated></Metadata></Blob></Blobs><NextMarker /></EnumerationResults>";
            Fuzz.Run("azure list stamps", 2500, new Type[] { typeof(XmlException), typeof(StoreException) }, delegate (FuzzRng r, int i)
            {
                string text = r.Chance(85) ? Fuzz.Mutate(r, xml) : Fuzz.NastyText(r) ?? "";
                string marker;
                foreach (StoreEntry e in AzureStore.ParseList(text, out marker))
                {
                    if (e.ETag != null && StoreVersion.Clean(e.ETag) != e.ETag) return "an ETag that is not clean";
                    if (e.ContentMd5 != null && StoreVersion.Clean(e.ContentMd5) != e.ContentMd5) return "an MD5 that is not clean";
                    RemoteDeployment d = AgentData.ToDeployment(e, Now);
                    string why = Shown("azure list", d);
                    if (why != null) return why;
                }
                return null;
            });

            // A watched device read with If-None-Match: a 304 keeps what is shown, a new body goes through the same
            // unpacking and caps as a full read.
            byte[] packed;
            using (Engine demo = Engine.ForDemo("autopilot"))
            {
                demo.Apply(demo.DemoTo(600));
                packed = AgentData.Pack(demo.S);
            }
            Fuzz.Run("conditional read", 600, SessionErrors, delegate (FuzzRng r, int i)
            {
                FuzzConditional st = new FuzzConditional();
                AgentFeed f = new AgentFeed(st, "sessions/PC1.json.gz");
                st.Next = packed;
                st.Etag = "\"0x1\"";
                Batch first = f.Read(Now);
                if (first.Replace == null) return "the first read shows nothing";
                st.Same = r.Chance(50);
                st.Next = r.Chance(30) ? null : r.Chance(50) ? Fuzz.Mutate(r, packed) : Encoding.UTF8.GetBytes(Fuzz.NastyText(r) ?? "");
                st.Etag = r.Chance(70) ? Fuzz.Mutate(r, "\"0x2\"") : Fuzz.NastyText(r);
                Batch b;
                try { b = f.Read(Now.AddSeconds(5)); }
                catch (Exception ex) { if (Fuzz.Is(ex, SessionErrors) || ex is StoreException || ex is IOException) return null; throw; }
                if (st.Same && b.Replace != null) return "a 304 replaced the session";
                if (b.Replace != null && b.Replace.Items.Count > 100000) return "a session past its caps";
                return null;
            });

            Fuzz.Run("retry after", 3000, null, delegate (FuzzRng r, int i)
            {
                int status = r.Pick(new int[] { 200, 404, 429, 500, 503, 504 });
                string h = r.Chance(60) ? Fuzz.Mutate(r, r.Chance(50) ? "120" : Now.AddMinutes(2).ToString("r")) : Fuzz.NastyText(r);
                TimeSpan? w = RetryAfter.Of(status, h, Now);
                if (w.HasValue && (w.Value < TimeSpan.Zero || w.Value > TimeSpan.FromMinutes(5))) return "a wait of " + w.Value;
                if (w.HasValue && status != 429 && status != 503 && status != 504) return "a wait for HTTP " + status;
                return null;
            });

            Fuzz.Run("refresh policy", 3000, null, delegate (FuzzRng r, int i)
            {
                string kind = r.Pick(new string[] { "REG_SZ", "REG_DWORD", "REG_EXPAND_SZ", "REG_MULTI_SZ", "REG_BINARY", "REG_QWORD", null });
                string data = r.Chance(60) ? Fuzz.Mutate(r, r.Pick(new string[] { "Automatic", "Fast", "BatterySaver", "0", "1", "2" })) : Fuzz.NastyText(r);
                RefreshMode? m = RefreshModes.ParsePolicy(new RegValue(kind, data));
                if (!m.HasValue) return null;
                string t = (data ?? "").Trim();
                bool ok = kind == "REG_DWORD" ? (t == "0" || t == "1" || t == "2")
                    : kind == "REG_SZ" && (t.Equals("Automatic", StringComparison.OrdinalIgnoreCase) || t.Equals("Fast", StringComparison.OrdinalIgnoreCase) || t.Equals("BatterySaver", StringComparison.OrdinalIgnoreCase));
                return ok ? null : "a policy value taken that is not one of the six: " + kind + " " + Fuzz.Show(data);
            });

            string exe = @"C:\Windows\Temp\TrackVice\TrackVice.exe";
            DateTime start = new DateTime(2026, 12, 2, 8, 0, 0, DateTimeKind.Utc);
            string mark = AgentGuard.RunMark(4242, start, exe);
            Func<int, AgentGuard.ProcessFacts> look = delegate (int pid)
            {
                AgentGuard.ProcessFacts p = new AgentGuard.ProcessFacts();
                p.StartUtc = start;
                p.Exe = exe;
                return pid == 4242 ? p : null;
            };
            Fuzz.Run("agent running mark", 4000, null, delegate (FuzzRng r, int i)
            {
                string m = r.Chance(85) ? Fuzz.Mutate(r, mark) : Fuzz.NastyText(r);
                if (!AgentGuard.MarkAlive(m, look, exe)) return null;
                string[] p = m.Trim().Split('|');
                return p.Length == 3 && p[0].TrimStart('0') == "4242" && string.Equals(p[2], exe, StringComparison.OrdinalIgnoreCase) ? null : "a mark taken for the agent: " + Fuzz.Show(m);
            });

            Fuzz.Run("overview reuse", 4000, null, delegate (FuzzRng r, int i)
            {
                DateTime read = Fuzz.Time(r), now = Fuzz.Time(r);
                if (r.Chance(50) && read > DateTime.MinValue.AddDays(1) && read < DateTime.MaxValue.AddDays(-1)) now = read.AddSeconds(r.Int(1200) - 60);
                RemoteDeployment d = new RemoteDeployment();
                d.LastUtc = r.Chance(50) ? read : Fuzz.Time(r);
                d.Stamp = r.Chance(50) ? "c:00112233445566778899aabbccddeeff" : r.Chance(50) ? null : Fuzz.NastyText(r);
                d.Size = r.Int(200000) - 10;
                long haveSize = r.Chance(50) ? d.Size + r.Int(1000) - 500 : r.Int(200000);
                bool ok = OverviewLoader.MayReuse(read, read, r.Chance(50) ? d.Stamp : "c:ffeeddccbbaa99887766554433221100", haveSize, d, now);
                if (!ok) return null;
                if (now < read || now - read >= OverviewLoader.TrustFor) return "a session trusted for " + (now - read);
                if (d.Size > 0 && haveSize > 0 && Math.Abs(d.Size - haveSize) > OverviewLoader.SizeSlack) return "a session trusted with another size";
                return null;
            });

            byte[] log = Encoding.UTF8.GetBytes("<![LOG[Processing app 1]LOG]!><time=\"08:00:00.000+000\" date=\"12-02-2026\" component=\"AppWorkload\" context=\"\" type=\"1\" thread=\"7\" file=\"\">\r\n"
                + "<![LOG[Processing app 2]LOG]!><time=\"08:00:01.000+000\" date=\"12-02-2026\" component=\"AppWorkload\" context=\"\" type=\"1\" thread=\"7\" file=\"\">\r\n");
            Fuzz.Run("ime whole records", 4000, null, delegate (FuzzRng r, int i)
            {
                byte[] buf = r.Chance(80) ? Fuzz.Mutate(r, log) : Encoding.UTF8.GetBytes(Fuzz.NastyText(r) ?? "");
                int from = buf.Length == 0 ? 0 : r.Int(buf.Length);
                int to = from + (buf.Length - from == 0 ? 0 : r.Int(buf.Length - from + 1));
                int end = ImeNames.WholeRecords(buf, from, to);
                if (end < from || end > to) return "an end outside the bytes read: " + from + ".." + to + " -> " + end;
                return null;
            });
        }
    }
}
