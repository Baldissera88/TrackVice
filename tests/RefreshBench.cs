namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.Globalization;
    using System.IO;
    using System.Net;
    using System.Security.Cryptography;
    using System.Text;
    using System.Threading;

    // A container of Azure Blob storage on 127.0.0.1, as far as the viewer reads it: List Blobs with metadata, and
    // Get Blob with ETag and If-None-Match. It counts requests and bytes, and can wait before it answers.
    public sealed class FakeAzure : IDisposable
    {
        sealed class Blob
        {
            public byte[] Data;
            public string ETag;
            public string Md5;
            public DateTime Modified;
            public Dictionary<string, string> Meta = new Dictionary<string, string>();
        }

        readonly HttpListener listener;
        readonly Dictionary<string, Blob> blobs = new Dictionary<string, Blob>(StringComparer.Ordinal);
        readonly object gate = new object();
        public readonly string Base;
        public int Requests, Lists, Gets, NotModified, Throttled;
        public long BytesOut;
        public int DelayMs;
        public int Concurrent, MaxConcurrent;
        // Answers this many requests with 503 and Retry-After before it serves them.
        public int ThrottleNext;
        // Sends this ETag instead of the real one, to see that a hostile one is not sent back.
        public string OddETag;
        public string LastIfNoneMatch;
        long etagCounter = 1;

        public FakeAzure()
        {
            Random r = new Random();
            for (int k = 0; k < 30 && listener == null; k++)
            {
                string prefix = "http://127.0.0.1:" + r.Next(20000, 60000) + "/";
                HttpListener x = new HttpListener();
                x.Prefixes.Add(prefix);
                try { x.Start(); listener = x; Base = prefix; }
                catch (Exception) { try { x.Close(); } catch (Exception) { } }
            }
            if (listener == null) throw new InvalidOperationException("No listener on 127.0.0.1.");
            for (int i = 0; i < 16; i++)
            {
                Thread th = new Thread(Serve);
                th.IsBackground = true;
                th.Start();
            }
        }

        // The container link the viewer is given.
        public string Link
        {
            get { return Base + "c?sv=2024-01-01&sp=rl&sig=abc"; }
        }

        public void Put(string name, byte[] data, Dictionary<string, string> meta)
        {
            lock (gate)
            {
                Blob b = new Blob();
                b.Data = data;
                b.ETag = "\"0x8DC" + (etagCounter++).ToString("X10", CultureInfo.InvariantCulture) + "\"";
                using (MD5 m = MD5.Create()) b.Md5 = Convert.ToBase64String(m.ComputeHash(data));
                b.Modified = DateTime.UtcNow;
                if (meta != null) foreach (KeyValuePair<string, string> kv in meta) if (kv.Value != null) b.Meta[kv.Key] = kv.Value;
                blobs[name] = b;
            }
        }

        // Only the metadata changes, as Set Blob Metadata does: a new ETag and time, the same Content-MD5.
        public void Touch(string name, string key, string value)
        {
            lock (gate)
            {
                Blob b = blobs[name];
                b.Meta[key] = value;
                b.ETag = "\"0x8DC" + (etagCounter++).ToString("X10", CultureInfo.InvariantCulture) + "\"";
                b.Modified = DateTime.UtcNow;
            }
        }

        public void Reset()
        {
            lock (gate) { Requests = Lists = Gets = NotModified = Throttled = 0; BytesOut = 0; MaxConcurrent = 0; }
        }

        void Serve()
        {
            while (true)
            {
                HttpListenerContext c;
                try { c = listener.GetContext(); }
                catch (Exception) { return; }
                try { Answer(c); }
                catch (Exception) { try { c.Response.Abort(); } catch (Exception) { } }
            }
        }

        void Answer(HttpListenerContext c)
        {
            int now;
            lock (gate) { Requests++; Concurrent++; now = Concurrent; if (now > MaxConcurrent) MaxConcurrent = now; }
            try
            {
                if (DelayMs > 0) Thread.Sleep(DelayMs);
                bool throttle = false;
                lock (gate) if (ThrottleNext > 0) { ThrottleNext--; Throttled++; throttle = true; }
                if (throttle)
                {
                    c.Response.StatusCode = 503;
                    c.Response.Headers["Retry-After"] = "1";
                    c.Response.Close();
                    return;
                }
                string path = c.Request.Url.AbsolutePath;
                string q = c.Request.Url.Query;
                byte[] body;
                if (q.Contains("comp=list"))
                {
                    lock (gate) Lists++;
                    string prefix = Uri.UnescapeDataString(Param(q, "prefix") ?? "");
                    body = Encoding.UTF8.GetBytes(ListXml(prefix));
                    c.Response.ContentType = "application/xml";
                }
                else
                {
                    string name = Uri.UnescapeDataString(path.Substring("/c/".Length));
                    Blob b;
                    lock (gate) { blobs.TryGetValue(name, out b); Gets++; }
                    if (b == null) { c.Response.StatusCode = 404; c.Response.Close(); return; }
                    string inm = c.Request.Headers["If-None-Match"];
                    lock (gate) LastIfNoneMatch = inm;
                    c.Response.Headers["ETag"] = OddETag ?? b.ETag;
                    c.Response.Headers["Content-MD5"] = b.Md5;
                    if (inm != null && inm == b.ETag)
                    {
                        lock (gate) NotModified++;
                        c.Response.StatusCode = 304;
                        c.Response.Close();
                        return;
                    }
                    body = b.Data;
                }
                c.Response.StatusCode = 200;
                c.Response.ContentLength64 = body.Length;
                c.Response.OutputStream.Write(body, 0, body.Length);
                lock (gate) BytesOut += body.Length;
                c.Response.Close();
            }
            finally { lock (gate) Concurrent--; }
        }

        static string Param(string query, string key)
        {
            foreach (string p in query.TrimStart('?').Split('&'))
                if (p.StartsWith(key + "=", StringComparison.Ordinal)) return p.Substring(key.Length + 1);
            return null;
        }

        string ListXml(string prefix)
        {
            StringBuilder b = new StringBuilder("﻿<?xml version=\"1.0\" encoding=\"utf-8\"?><EnumerationResults ContainerName=\"c\"><Blobs>");
            lock (gate)
            {
                List<string> names = new List<string>(blobs.Keys);
                names.Sort(StringComparer.Ordinal);
                foreach (string n in names)
                {
                    if (!n.StartsWith(prefix, StringComparison.Ordinal)) continue;
                    Blob x = blobs[n];
                    b.Append("<Blob><Name>").Append(SecurityElement(n)).Append("</Name><Properties>");
                    b.Append("<Creation-Time>").Append(x.Modified.ToString("r", CultureInfo.InvariantCulture)).Append("</Creation-Time>");
                    b.Append("<Last-Modified>").Append(x.Modified.ToString("r", CultureInfo.InvariantCulture)).Append("</Last-Modified>");
                    b.Append("<Etag>").Append(x.ETag).Append("</Etag><Content-Length>").Append(x.Data.Length).Append("</Content-Length>");
                    b.Append("<Content-Type>application/octet-stream</Content-Type><Content-Encoding /><Content-Language /><Content-CRC64 />");
                    b.Append("<Content-MD5>").Append(x.Md5).Append("</Content-MD5><Cache-Control /><Content-Disposition />");
                    b.Append("<BlobType>BlockBlob</BlobType><AccessTier>Hot</AccessTier><AccessTierInferred>true</AccessTierInferred>");
                    b.Append("<LeaseStatus>unlocked</LeaseStatus><LeaseState>available</LeaseState><ServerEncrypted>true</ServerEncrypted></Properties><Metadata>");
                    foreach (KeyValuePair<string, string> kv in x.Meta) b.Append('<').Append(kv.Key).Append('>').Append(SecurityElement(Uri.EscapeDataString(kv.Value))).Append("</").Append(kv.Key).Append('>');
                    b.Append("</Metadata><OrMetadata /></Blob>");
                }
            }
            return b.Append("</Blobs><NextMarker /></EnumerationResults>").ToString();
        }

        static string SecurityElement(string s)
        {
            return System.Security.SecurityElement.Escape(s);
        }

        public void Dispose()
        {
            try { listener.Stop(); listener.Close(); } catch (Exception) { }
        }
    }

    // Numbers for the report: what a refresh costs with 1, 50 and 2,000 devices. Run with: tests/run.sh refresh
    public static class RefreshBench
    {
        // A session like a big customer's: the demo deployment with extra items, 200 in all.
        public static Session BigSession(string computer, int items)
        {
            return BigSession(computer, items, 0);
        }

        public static Session BigSession(string computer, int items, int events)
        {
            Engine device = Engine.ForDemo("autopilot");
            device.Apply(device.DemoTo(30 * 60));
            Session s = device.S;
            s.Computer = computer;
            Random r = new Random(computer.GetHashCode());
            for (int i = s.Items.Count; i < items; i++)
            {
                Item it = new Item();
                it.Key = "app:" + i.ToString(CultureInfo.InvariantCulture);
                it.Name = "Contoso line-of-business app " + i.ToString(CultureInfo.InvariantCulture);
                it.Kind = Kinds.Win32App;
                it.State = i % 7 == 0 ? State.Installing : State.Succeeded;
                it.FirstUtc = DateTime.UtcNow.AddMinutes(-r.Next(5, 40));
                it.LastUtc = DateTime.UtcNow.AddMinutes(-r.Next(0, 5));
                s.Items.Add(it);
                // Each item has the log lines behind it, as a real session has.
                for (int k = 0; k < events; k++)
                {
                    TEvent e = new TEvent();
                    e.TimeUtc = it.FirstUtc.AddSeconds(k);
                    e.Source = "IntuneManagementExtension.log";
                    e.ItemKey = it.Key;
                    e.Text = "[Win32App] Downloading app " + it.Key + " content " + r.Next() + " bytes " + k;
                    e.Evidence = new Evidence(EvidenceKinds.LogLine, @"C:\ProgramData\Microsoft\IntuneManagementExtension\Logs\IntuneManagementExtension.log", r.Next(1, 900000), "<![LOG[[Win32App][ReportingManager] Execution state " + r.Next() + " for app " + it.Key + " with policy " + Guid.NewGuid() + "]LOG]!><time=\"10:12:13.1234567\" date=\"11-30-2026\" component=\"AppWorkload\" context=\"0\" type=\"1\" thread=\"12\" file=\"\">");
                    s.Events.Add(e);
                }
            }
            return s;
        }

        public static void Run()
        {
            Console.WriteLine("Refresh bench (Mono, 127.0.0.1; relative numbers)");
            byte[] one = AgentData.Pack(BigSession("CONTOSO-0001", 200, 25));
            Console.WriteLine("  one session with 200 items, packed: " + one.Length + " bytes");
            foreach (int devices in new int[] { 1, 50, 2000 })
            {
                using (FakeAzure az = new FakeAzure())
                {
                    Session s = BigSession("CONTOSO-0000", 200);
                    for (int i = 0; i < devices; i++)
                    {
                        string id = "dev" + i.ToString("0000", CultureInfo.InvariantCulture);
                        s.Computer = "CONTOSO-" + i.ToString("0000", CultureInfo.InvariantCulture);
                        az.Put(AgentData.BlobName(id), one, AgentData.Summary(s, DateTime.UtcNow, false));
                    }
                    AzureStore st = new AzureStore(az.Link);
                    AgentCatalog cat = new AgentCatalog(st);
                    az.Reset();
                    Stopwatch w = Stopwatch.StartNew();
                    List<RemoteDeployment> l = cat.List(DateTime.UtcNow.AddDays(-7));
                    w.Stop();
                    Console.WriteLine("  " + devices + " devices: list " + az.Requests + " request(s), " + az.BytesOut + " bytes, " + w.ElapsedMilliseconds + " ms, " + l.Count + " rows");

                    // Watching one device for a minute that does not change: 12 reads at the old 5 s.
                    RemoteDeployment d = null;
                    foreach (RemoteDeployment x in l) if (x.Key == AgentData.BlobName("dev0000")) d = x;
                    IRemoteFeed f = cat.Open(d);
                    az.Reset();
                    for (int k = 0; k < 12; k++) f.Read(DateTime.UtcNow);
                    Console.WriteLine("  " + devices + " devices: watch one unchanged device, 12 reads: " + az.Requests + " requests, " + az.BytesOut + " bytes, " + az.NotModified + " not modified");
                }
            }
            OverviewBench(150, 40);
            WatchHour(false);
            WatchHour(true);
        }

        // A store with only the plain reads, as the viewer read before: every read downloads the whole session.
        sealed class PlainStore : ISessionStore
        {
            readonly ISessionStore inner;
            public PlainStore(ISessionStore s) { inner = s; }
            public string Title { get { return inner.Title; } }
            public void Put(string name, byte[] data, Dictionary<string, string> meta) { inner.Put(name, data, meta); }
            public List<StoreEntry> List(string prefix) { return inner.List(prefix); }
            public byte[] Get(string name) { return inner.Get(name); }
        }

        // One hour of watching one device, on a clock of its own: it changes every 20 s for 10 minutes, then only sends
        // its heartbeat (the whole session again with a new upload time) every 60 s. Before: a full read every 5 s.
        public static void WatchHour(bool after)
        {
            using (FakeAzure az = new FakeAzure())
            {
                Session s = BigSession("CONTOSO-0001", 200, 25);
                string blob = AgentData.BlobName("dev1");
                DateTime t0 = DateTime.UtcNow;
                az.Put(blob, AgentData.Pack(s), AgentData.Summary(s, t0, false));
                ISessionStore st = new AzureStore(az.Link);
                AgentFeed f = new AgentFeed(after ? st : new PlainStore(st), blob);
                RefreshCadence c = new RefreshCadence(RefreshKind.Watch, Modes.Agent, RefreshMode.Automatic);
                az.Reset();
                double nextUpload = 20, now = 0;
                int reads = 0;
                while (now < 3600)
                {
                    while (nextUpload <= now)
                    {
                        if (nextUpload <= 600) s.Items[(int)nextUpload % s.Items.Count].Percent = (int)nextUpload % 100;
                        s.SavedUtc = t0.AddSeconds(nextUpload);
                        az.Put(blob, AgentData.Pack(s), AgentData.Summary(s, s.SavedUtc, false));
                        nextUpload += nextUpload < 600 ? 20 : 60;
                    }
                    Batch b = f.Read(t0.AddSeconds(now));
                    reads++;
                    c.Read(b, t0.AddSeconds(now));
                    now += after ? c.Next(t0.AddSeconds(now), true, false, null).Value.TotalSeconds : 5;
                }
                Console.WriteLine("  Watch one device for an hour (" + (after ? "now" : "before") + "): " + reads + " reads, " + az.Requests + " requests, " + az.NotModified + " not modified, " + (az.BytesOut / 1024) + " KB");
            }
        }

        // Overview with 150 sessions to read and a store that takes delayMs per request.
        public static void OverviewBench(int devices, int delayMs)
        {
            using (FakeAzure az = new FakeAzure())
            {
                for (int i = 0; i < devices; i++)
                {
                    Session s = BigSession("CONTOSO-" + i.ToString("0000", CultureInfo.InvariantCulture), 20);
                    az.Put(AgentData.BlobName("dev" + i.ToString("0000", CultureInfo.InvariantCulture)), AgentData.Pack(s), AgentData.Summary(s, DateTime.UtcNow, false));
                }
                az.DelayMs = delayMs;
                OverviewLoader ol = new OverviewLoader(new IOverviewSource[] { new CatalogSource("Contoso", OverviewKinds.Agents, delegate { return new AgentCatalog(new AzureStore(az.Link)); }) });
                az.Reset();
                Stopwatch w = Stopwatch.StartNew();
                OverviewSnapshot snap = ol.Read(DateTime.UtcNow, true);
                w.Stop();
                Console.WriteLine("  Overview, " + devices + " sessions, " + delayMs + " ms per request: first read " + w.ElapsedMilliseconds + " ms, " + az.Requests + " requests, at most " + az.MaxConcurrent + " at once, " + snap.Devices.Count + " devices");
                az.Reset();
                w = Stopwatch.StartNew();
                ol.Read(DateTime.UtcNow, true);
                w.Stop();
                Console.WriteLine("  Overview again, nothing changed: " + w.ElapsedMilliseconds + " ms, " + az.Requests + " requests, " + az.BytesOut + " bytes");
                for (int i = 0; i < devices; i++) az.Touch(AgentData.BlobName("dev" + i.ToString("0000", CultureInfo.InvariantCulture)), "updated", DateTime.UtcNow.AddSeconds(30).ToString("yyyy'-'MM'-'dd'T'HH':'mm':'ss'Z'", CultureInfo.InvariantCulture));
                az.Reset();
                w = Stopwatch.StartNew();
                ol.Read(DateTime.UtcNow, true);
                w.Stop();
                Console.WriteLine("  Overview again, only the metadata of every device changed (heartbeat): " + w.ElapsedMilliseconds + " ms, " + az.Requests + " requests, " + az.BytesOut + " bytes");
            }
        }
    }
}
