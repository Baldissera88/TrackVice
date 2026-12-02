namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.IO;
    using System.Threading;

    public static class RefreshTests
    {
        public static void Run()
        {
            Cadence();
            Modes_();
            Retry();
            Versions();
            Folder();
            Azure();
            Receiver();
            Overview();
            Parallel();
        }

        static readonly DateTime T0 = new DateTime(2026, 12, 2, 10, 0, 0, DateTimeKind.Utc);

        static int Secs(RefreshCadence c, DateTime now, bool deploying)
        {
            TimeSpan? t = c.Next(now, true, deploying, null);
            return t.HasValue ? (int)Math.Round(t.Value.TotalSeconds) : -1;
        }

        static void Cadence()
        {
            // The watched agent device: 5 s while it changes, then 15, 30 and 60 s.
            RefreshCadence w = new RefreshCadence(RefreshKind.Watch, Modes.Agent, RefreshMode.Automatic);
            w.Read(true, T0);
            T.Eq(5, Secs(w, T0.AddSeconds(5), false), "a watched device that changes is read every 5 s");
            w.Read(false, T0.AddSeconds(30));
            T.Eq(5, Secs(w, T0.AddSeconds(30), false), "still 5 s half a minute after a change");
            T.Eq(15, Secs(w, T0.AddMinutes(2), false), "15 s after a minute without change");
            T.Eq(30, Secs(w, T0.AddMinutes(5), false), "30 s after three minutes without change");
            T.Eq(60, Secs(w, T0.AddMinutes(15), false), "60 s after ten minutes without change");
            T.Check(w.Why != null && w.Why.Contains("nothing changed"), "the status says why it reads less often");
            w.Read(true, T0.AddMinutes(16));
            T.Eq(5, Secs(w, T0.AddMinutes(16), false), "a change brings it back to 5 s at once");

            RefreshCadence fast = new RefreshCadence(RefreshKind.Watch, Modes.Agent, RefreshMode.Fast);
            fast.Read(true, T0);
            T.Eq(5, Secs(fast, T0.AddHours(1), false), "Fast keeps 5 s when the device is quiet");
            RefreshCadence saver = new RefreshCadence(RefreshKind.Watch, Modes.Agent, RefreshMode.Battery);
            saver.Read(true, T0);
            T.Eq(15, Secs(saver, T0.AddSeconds(5), false), "Battery saver reads a changing device every 15 s");
            T.Eq(120, Secs(saver, T0.AddHours(1), false), "and a quiet one every 2 minutes");

            RefreshCadence intune = new RefreshCadence(RefreshKind.Watch, Modes.Intune, RefreshMode.Automatic);
            intune.Read(true, T0);
            T.Eq(30, Secs(intune, T0.AddSeconds(1), false), "the watched Intune record is read every 30 s");
            T.Eq(60, Secs(intune, T0.AddMinutes(20), false), "every minute when Intune has had no news for long");
            RefreshCadence sccm = new RefreshCadence(RefreshKind.Watch, Modes.Sccm, RefreshMode.Automatic);
            sccm.Read(true, T0);
            T.Eq(15, Secs(sccm, T0.AddSeconds(1), false), "a watched SCCM run is read every 15 s");
            T.Eq(60, Secs(sccm, T0.AddMinutes(30), false), "and every minute once quiet");

            // Lists and Overview: faster while something deploys.
            RefreshCadence list = new RefreshCadence(RefreshKind.List, Modes.Agent, RefreshMode.Automatic);
            T.Eq(15, Secs(list, T0, true), "the agent list is read every 15 s while a device deploys");
            T.Eq(60, Secs(list, T0, false), "every minute when nothing deploys");
            RefreshCadence ilist = new RefreshCadence(RefreshKind.List, Modes.Intune, RefreshMode.Automatic);
            T.Eq(60, Secs(ilist, T0, true), "the Intune list at most every minute");
            T.Eq(120, Secs(ilist, T0, false), "and every 2 minutes when nothing deploys");
            RefreshCadence ov = new RefreshCadence(RefreshKind.Overview, Modes.Agent, RefreshMode.Automatic);
            T.Eq(30, Secs(ov, T0, true), "Overview every 30 s while something deploys");
            T.Eq(120, Secs(ov, T0, false), "Overview every 2 minutes when idle");
            ov.Mode = RefreshMode.Fast;
            T.Eq(15, Secs(ov, T0, true), "Fast Overview every 15 s");

            // Hidden: paused.
            T.Check(!list.Next(T0, false, true, null).HasValue, "a hidden or minimised window does not read");
            T.Eq("paused", RefreshCadence.Every(null), "the status bar says paused");
            T.Eq("every 5 s", RefreshCadence.Every(TimeSpan.FromSeconds(5)), "the status bar says the cadence");
            T.Eq("every 2 min", RefreshCadence.Every(TimeSpan.FromSeconds(120)), "minutes past 90 s");

            // Throttling and failures.
            RefreshCadence th = new RefreshCadence(RefreshKind.Watch, Modes.Intune, RefreshMode.Fast);
            th.Read(true, T0);
            th.Throttled(TimeSpan.FromSeconds(90), T0);
            T.Eq(90, Secs(th, T0, false), "Retry-After is waited for");
            T.Eq(30, Secs(th, T0.AddSeconds(100), false), "then the usual cadence again");
            th.Throttled(TimeSpan.FromDays(2), T0);
            T.Eq(300, Secs(th, T0, false), "a Retry-After of days is cut to 5 minutes");
            th.Throttled(null, T0.AddHours(1));
            T.Eq(30, Secs(th, T0.AddHours(1), false), "a 429 without Retry-After waits 30 s");
            RefreshCadence f = new RefreshCadence(RefreshKind.List, Modes.Agent, RefreshMode.Automatic);
            f.Failed(T0);
            T.Eq(30, Secs(f, T0, true), "a failed read doubles the wait");
            for (int i = 0; i < 20; i++) f.Failed(T0);
            T.Eq(300, Secs(f, T0, true), "failures wait at most 5 minutes");
            f.Read(false, T0);
            T.Eq(15, Secs(f, T0, true), "a read that works brings the usual wait back");

            // Jitter stays within a tenth.
            Random r = new Random(7);
            bool inside = true, varies = false;
            double firstMs = -1;
            for (int i = 0; i < 200; i++)
            {
                double ms = list.Next(T0, true, true, r).Value.TotalMilliseconds;
                if (ms < 13500 || ms > 16500) inside = false;
                if (firstMs < 0) firstMs = ms; else if (Math.Abs(ms - firstMs) > 1) varies = true;
            }
            T.Check(inside, "jitter keeps a 15 s wait between 13.5 and 16.5 s");
            T.Check(varies, "jitter spreads the reads");
            T.Check(RefreshCadence.Changed(new Batch()) == false, "an empty batch is no change");
            Batch b = new Batch();
            b.Obs.Add(new Obs());
            T.Check(RefreshCadence.Changed(b), "a batch with observations is a change");
        }

        static void Modes_()
        {
            bool byPolicy;
            MemoryRegistry reg = new MemoryRegistry();
            T.Eq(RefreshMode.Automatic, RefreshModes.Effective(reg, null, out byPolicy), "Automatic by default");
            T.Check(!byPolicy, "not by policy");
            T.Eq(RefreshMode.Battery, RefreshModes.Effective(reg, "Battery", out byPolicy), "the user's own choice");
            reg.Sz(RefreshModes.PolicyKey, RefreshModes.PolicyValue, "Fast");
            T.Eq(RefreshMode.Fast, RefreshModes.Effective(reg, "Battery", out byPolicy), "the policy wins over the user's choice");
            T.Check(byPolicy, "and says so");
            MemoryRegistry dw = new MemoryRegistry();
            dw.Dword(RefreshModes.PolicyKey, RefreshModes.PolicyValue, 2);
            T.Eq(RefreshMode.Battery, RefreshModes.Effective(dw, null, out byPolicy), "a DWORD 2 is Battery saver");
            MemoryRegistry odd = new MemoryRegistry();
            odd.Sz(RefreshModes.PolicyKey, RefreshModes.PolicyValue, "warp speed");
            T.Eq(RefreshMode.Fast, RefreshModes.Effective(odd, "fast", out byPolicy), "an unknown policy value is ignored");
            T.Check(!byPolicy, "and is not called a policy");
            T.Eq(RefreshMode.Battery, RefreshModes.Parse("Battery saver").Value, "the words of the setting parse");
        }

        static void Retry()
        {
            T.Eq(TimeSpan.FromSeconds(7), RetryAfter.Of(429, "7", T0).Value, "Retry-After in seconds");
            T.Eq(TimeSpan.FromSeconds(120), RetryAfter.Of(503, T0.AddMinutes(2).ToString("r"), T0).Value, "Retry-After as a date");
            T.Eq(TimeSpan.FromMinutes(5), RetryAfter.Of(429, "999999", T0).Value, "a huge Retry-After is cut");
            T.Eq(TimeSpan.FromSeconds(30), RetryAfter.Of(429, "soon", T0).Value, "an odd Retry-After waits 30 s");
            T.Eq(TimeSpan.FromSeconds(30), RetryAfter.Of(429, "-5", T0).Value, "a negative one too");
            T.Check(!RetryAfter.Of(200, "5", T0).HasValue, "only 429, 503 and 504 ask to wait");
            T.Check(!RetryAfter.Of(404, null, T0).HasValue, "a 404 does not");
        }

        static void Versions()
        {
            T.Eq("\"0x8DC1\"", StoreVersion.Clean("\"0x8DC1\""), "an Azure ETag is kept");
            T.Eq("W/\"5f-2a\"", StoreVersion.Clean("W/\"5f-2a\""), "a weak nginx ETag is kept");
            T.Check(StoreVersion.Clean("\"a\"\r\nX-Evil: 1") == null, "an ETag that would add a header is dropped");
            T.Check(StoreVersion.Clean("\"a b\"") == null, "spaces are dropped");
            T.Check(StoreVersion.Clean(new string('a', 500)) == null, "a long ETag is dropped");
            T.Check(StoreVersion.Clean("\"é\"") == null, "non-ASCII is dropped");
            string xml = "<?xml version=\"1.0\"?><EnumerationResults><Blobs><Blob><Name>sessions/a.json.gz</Name><Properties><Etag>\"0x1\"</Etag><Content-MD5>q1w2e3==</Content-MD5><Content-Length>5</Content-Length></Properties></Blob>"
                + "<Blob><Name>sessions/b.json.gz</Name><Properties><Etag>bad etag</Etag><Content-MD5>" + new string('x', 400) + "</Content-MD5></Properties></Blob></Blobs></EnumerationResults>";
            string marker;
            List<StoreEntry> l = AzureStore.ParseList(xml, out marker);
            T.Eq("\"0x1\"", l[0].ETag, "the listing gives the ETag");
            T.Eq("q1w2e3==", l[0].ContentMd5, "and the content hash");
            T.Eq("md5:q1w2e3==", StoreVersion.Content(l[0]), "the content hash says the content");
            T.Check(l[1].ETag == null && l[1].ContentMd5 == null, "hostile values in the listing are dropped");
            StoreEntry e = new StoreEntry();
            e.Name = "sessions/x.json.gz";
            e.Meta["updated"] = "2026-12-02T10:00:00Z";
            e.ContentMd5 = "abc=";
            T.Eq("md5:abc=", AgentData.ToDeployment(e, T0).Stamp, "a row carries the content stamp");
        }

        static string TempDir()
        {
            string d = Path.Combine(Path.GetTempPath(), "trackvice-refresh-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(d);
            return d;
        }

        static void Folder()
        {
            string dir = TempDir();
            try
            {
                FolderStore st = new FolderStore(dir);
                Engine device = Engine.ForDemo("autopilot");
                device.Apply(device.DemoTo(10 * 60));
                st.Put(AgentData.BlobName("d1"), AgentData.Pack(device.S), AgentData.Summary(device.S, T0, false));
                string v = null;
                byte[] a = st.GetIfChanged(AgentData.BlobName("d1"), Stores.MaxDownload, ref v);
                T.Check(a != null && v != null, "the first conditional read reads the file and its version");
                string v2 = v;
                T.Check(st.GetIfChanged(AgentData.BlobName("d1"), Stores.MaxDownload, ref v2) == null, "an unchanged file is not read again");
                File.SetLastWriteTimeUtc(Path.Combine(Path.Combine(dir, "sessions"), "d1.json.gz"), DateTime.UtcNow.AddMinutes(1));
                T.Check(st.GetIfChanged(AgentData.BlobName("d1"), Stores.MaxDownload, ref v2) != null, "a file written again is read");
                bool capped = false;
                string v3 = null;
                try { st.GetIfChanged(AgentData.BlobName("d1"), 100, ref v3); } catch (StoreException) { capped = true; }
                T.Check(capped, "the conditional read keeps the size cap");
                bool refused = false;
                string v4 = null;
                try { st.GetIfChanged("sessions/../../x", Stores.MaxDownload, ref v4); } catch (StoreException) { refused = true; }
                T.Check(refused, "the conditional read keeps the name check");
                bool missing = false;
                try { st.GetIfChanged(AgentData.BlobName("gone"), Stores.MaxDownload, ref v4); } catch (StoreMissingException) { missing = true; }
                T.Check(missing, "a file that is gone is said to be gone");

                AgentCatalog cat = new AgentCatalog(st);
                List<RemoteDeployment> l = cat.List(DateTime.UtcNow.AddYears(-5));
                T.Check(l[0].Stamp != null, "a folder row has a stamp");
                AgentFeed f = (AgentFeed)cat.Open(l[0]);
                Engine viewer = Engine.ForRemote(f, l[0]);
                viewer.Apply(viewer.Poll());
                int items = viewer.S.Items.Count;
                Batch again = f.Read(DateTime.UtcNow);
                T.Check(!RefreshCadence.Changed(again), "an unchanged upload gives an empty batch");
                T.Eq(1, f.NotModified, "and was not read again");
                T.Eq(1, f.Downloads, "the session was read once");
                T.Check(items > 0, "the viewer has the session");
            }
            finally { try { Directory.Delete(dir, true); } catch (Exception) { } }
        }

        static void Azure()
        {
            using (FakeAzure az = new FakeAzure())
            {
                Engine device = Engine.ForDemo("autopilot");
                device.Apply(device.DemoTo(10 * 60));
                string blob = AgentData.BlobName("d1");
                az.Put(blob, AgentData.Pack(device.S), AgentData.Summary(device.S, DateTime.UtcNow, false));
                AzureStore st = new AzureStore(az.Link);
                AgentCatalog cat = new AgentCatalog(st);
                List<RemoteDeployment> l = cat.List(DateTime.UtcNow.AddDays(-1));
                T.Eq(1, l.Count, "the fake container lists the session");
                T.Check(l[0].Stamp != null && l[0].Stamp.StartsWith("md5:"), "the row has the content hash of the listing");
                AgentFeed f = (AgentFeed)cat.Open(l[0]);
                T.Check(RefreshCadence.Changed(f.Read(DateTime.UtcNow)), "the first read brings the session");
                az.Reset();
                for (int i = 0; i < 5; i++) T.Check(!RefreshCadence.Changed(f.Read(DateTime.UtcNow)), "an unchanged blob brings nothing");
                T.Eq(5, az.NotModified, "Azure answered 304 to every read of an unchanged blob");
                T.Eq(0L, az.BytesOut, "and sent no bytes");
                az.Put(blob, AgentData.Pack(device.S), AgentData.Summary(device.S, DateTime.UtcNow, false));
                Batch b = f.Read(DateTime.UtcNow);
                T.Check(b.Replace == null, "a new upload with the same content is not applied again");
                T.Eq(2, f.Downloads, "but it was read");
                device.Apply(device.DemoTo(20 * 60));
                az.Put(blob, AgentData.Pack(device.S), AgentData.Summary(device.S, DateTime.UtcNow, false));
                T.Check(f.Read(DateTime.UtcNow).Replace != null, "a changed upload is applied");

                // An ETag the store made up is not sent back; the read then is a plain one.
                az.OddETag = "\"x\"\tInjected";
                string v = null;
                T.Check(st.GetIfChanged(blob, Stores.MaxDownload, ref v) != null, "a read with an odd ETag works");
                T.Check(v == null, "the odd ETag is not kept");
                T.Check(st.GetIfChanged(blob, Stores.MaxDownload, ref v) != null, "so the next read reads the blob");
                T.Check(az.LastIfNoneMatch == null, "and sends no If-None-Match");
                az.OddETag = null;
                bool capped = false;
                string v2 = null;
                try { st.GetIfChanged(blob, 50, ref v2); } catch (StoreException) { capped = true; }
                T.Check(capped, "the conditional read keeps the size cap");
                bool gone = false;
                try { string v3 = null; st.GetIfChanged(AgentData.BlobName("nobody"), Stores.MaxDownload, ref v3); } catch (StoreMissingException) { gone = true; }
                T.Check(gone, "a blob that is gone is said to be gone");
            }
        }

        sealed class PlainHttp : IReceiverHttp
        {
            public int Gets;
            public byte[] Body = new byte[] { 1, 2, 3 };

            public ReceiverReply Send(string method, string url, byte[] body, long maxBytes)
            {
                Gets++;
                ReceiverReply r = new ReceiverReply();
                r.Status = 200;
                r.Body = Body;
                return r;
            }
        }

        sealed class EtagHttp : IReceiverHttp, IReceiverConditional
        {
            public string Sent;

            public ReceiverReply Send(string method, string url, byte[] body, long maxBytes)
            {
                return GetIfNoneMatch(url, null, maxBytes);
            }

            public ReceiverReply GetIfNoneMatch(string url, string etag, long maxBytes)
            {
                Sent = etag;
                ReceiverReply r = new ReceiverReply();
                r.ETag = "\"5f-2a\"";
                r.Status = etag == r.ETag ? 304 : 200;
                if (r.Status == 200) r.Body = new byte[] { 9 };
                return r;
            }
        }

        static void Receiver()
        {
            string link = "https://tv.contoso.com/contoso?tvr=1&sig=" + ReceiverLinks.NewToken();
            PlainHttp p = new PlainHttp();
            ReceiverStore st = new ReceiverStore(link, p);
            string v = null;
            T.Check(st.GetIfChanged(AgentData.BlobName("d1"), 1000, ref v) != null, "a receiver without conditional reads reads the file");
            T.Check(st.GetIfChanged(AgentData.BlobName("d1"), 1000, ref v) != null, "every time; the feed compares it");
            EtagHttp e = new EtagHttp();
            ReceiverStore st2 = new ReceiverStore(link, e);
            string v2 = null;
            T.Check(st2.GetIfChanged(AgentData.BlobName("d1"), 1000, ref v2) != null, "the first read of a receiver reads the file");
            T.Eq("\"5f-2a\"", v2, "and keeps its ETag");
            T.Check(st2.GetIfChanged(AgentData.BlobName("d1"), 1000, ref v2) == null, "a 304 of the receiver is unchanged");
            T.Eq("\"5f-2a\"", e.Sent, "the ETag was sent back");
        }

        static void Overview()
        {
            using (FakeAzure az = new FakeAzure())
            {
                Session s = RefreshBench.BigSession("CONTOSO-0001", 30);
                byte[] packed = AgentData.Pack(s);
                for (int i = 0; i < 12; i++)
                {
                    s.Computer = "CONTOSO-" + i.ToString("00");
                    az.Put(AgentData.BlobName("d" + i), packed, AgentData.Summary(s, DateTime.UtcNow, false));
                }
                az.DelayMs = 50;
                OverviewLoader ol = new OverviewLoader(new IOverviewSource[] { new CatalogSource("Contoso", OverviewKinds.Agents, delegate { return new AgentCatalog(new AzureStore(az.Link)); }) });
                Stopwatch w = Stopwatch.StartNew();
                OverviewSnapshot snap = ol.Read(DateTime.UtcNow, true);
                w.Stop();
                int withSession = 0;
                foreach (OverviewDevice o in snap.Devices) if (o.S != null) withSession++;
                T.Eq(12, withSession, "Overview read every session");
                T.Check(az.MaxConcurrent <= OverviewLoader.Parallel + 1, "at most a few reads at once (" + az.MaxConcurrent + ")");
                T.Check(az.MaxConcurrent >= 2, "and more than one at once");
                T.Check(w.ElapsedMilliseconds < 12 * 50 + 3000, "and in less time than one after the other (" + w.ElapsedMilliseconds + " ms)");
                int reads = ol.SessionReads;
                for (int i = 0; i < 12; i++) az.Touch(AgentData.BlobName("d" + i), "updated", DateTime.UtcNow.AddMinutes(1).ToString("yyyy'-'MM'-'dd'T'HH':'mm':'ss'Z'"));
                snap = ol.Read(DateTime.UtcNow, true);
                T.Eq(reads, ol.SessionReads, "a heartbeat that only changed the summary reads no session again");
                withSession = 0;
                foreach (OverviewDevice o in snap.Devices) if (o.S != null) withSession++;
                T.Eq(12, withSession, "and every device keeps its session");
                s.Computer = "CONTOSO-03";
                s.Items.RemoveAt(s.Items.Count - 1);
                az.Put(AgentData.BlobName("d3"), AgentData.Pack(s), AgentData.Summary(s, DateTime.UtcNow.AddMinutes(2), false));
                ol.Read(DateTime.UtcNow, true);
                T.Eq(reads + 1, ol.SessionReads, "a changed session is read again, alone");
            }
        }

        static void Parallel()
        {
            int[] hits = new int[50];
            int now = 0, most = 0;
            object gate = new object();
            Bounded.Run(50, 4, delegate (int i)
            {
                lock (gate) { now++; if (now > most) most = now; }
                Thread.Sleep(2);
                Interlocked.Increment(ref hits[i]);
                lock (gate) now--;
            });
            bool once = true;
            foreach (int h in hits) if (h != 1) once = false;
            T.Check(once, "every item runs once");
            T.Check(most <= 4, "on at most 4 threads (" + most + ")");
            bool threw = false;
            int done = 0;
            try { Bounded.Run(10, 3, delegate (int i) { Interlocked.Increment(ref done); if (i == 2) throw new InvalidOperationException("x"); }); }
            catch (AggregateException) { threw = true; }
            T.Check(threw && done == 10, "an item that fails is reported after all have run");
            int seq = 0;
            Bounded.Run(3, 1, delegate (int i) { T.Eq(seq++, i, "one thread runs the items in order"); });
        }
    }
}
