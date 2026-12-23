namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.Security.Cryptography;
    using System.Text;

    // The agent's live view: no live.json no request, the cadence, heartbeats, the last write, giving way to a newer
    // deployment, refusals, backoff, the legacy copy, and that it never touches the session upload.
    public static class LiveViewAgentTests
    {
        static readonly DateTime T0 = new DateTime(2026, 12, 10, 9, 0, 0, DateTimeKind.Utc);
        const string Ep = "https://contosotrackvice.blob.core.windows.net/";
        const string Read = "https://contosotrackvice.blob.core.windows.net/trackvice-agent?si=agent-read-2&spr=https&sv=2022-11-02&sr=c&sig=x";
        const string Upload = "https://contosotrackvice.blob.core.windows.net/trackvice?si=upload-2&spr=https&sv=2022-11-02&sr=c&sig=x";

        // Answers the agent's PUTs with what the test says, and keeps them.
        sealed class Web : IWeb
        {
            public readonly List<WebCall> Puts = new List<WebCall>();
            public Func<WebCall, int> Status = delegate { return 201; };
            public string Code;
            public readonly Dictionary<string, string> Extra = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            int n;
            public WebReply Send(WebCall c)
            {
                Puts.Add(c);
                int st = Status(c);
                if (st == 0) throw new SetupException("Could not reach contosotrackvice.blob.core.windows.net: timed out");
                WebReply r = new WebReply(st, "");
                if (st == 201) r.Headers["ETag"] = "\"0x8DD" + (++n) + "\"";
                if (Code != null && st != 201) r.Headers["x-ms-error-code"] = Code;
                if (st != 201) foreach (KeyValuePair<string, string> kv in Extra) r.Headers[kv.Key] = kv.Value;
                return r;
            }
        }

        sealed class Src : IDeviceIdSource
        {
            public string SmbiosUuid() { return "4C4C4544-0051-3510-8052-B7C04F4B3732"; }
            public List<string> WiredMacs() { return new List<string>(); }
        }

        static byte[] Settings(RSACryptoServiceProvider key, string live, DateTime published)
        {
            LiveViewSettings s = new LiveViewSettings();
            s.Live = live;
            s.Upload = live == "on" ? LiveViewSas.Upload(Ep, "contosotrackvice", "live-up-1", published.AddMinutes(-15), published.AddYears(2), published, DemoLiveWeb.Key) : "";
            s.Salt = LiveViewFixtures.Salt;
            s.PublishedUtc = published;
            s.Org = "Contoso";
            s.Sign(key);
            return s.ToJson();
        }

        static LiveViewWriter Writer(Web w, ILiveViewStore st, RSACryptoServiceProvider key, Func<byte[]> read, bool old, List<string> log)
        {
            LiveViewWriter x = new LiveViewWriter(w, st, LiveViewFixtures.Sid, new Src(), old, delegate (string s) { log.Add(s); });
            x.UpdateKey = UpdateKeys.PublicKey(key);
            x.AgentRead = Read;
            x.SessionUpload = Upload;
            x.AgentVersion = "2.8.0";
            x.ReadSettings = read;
            x.Jitter = new Random(1);
            return x;
        }

        public static void Run()
        {
            using (RSACryptoServiceProvider key = UpdateKeys.Create())
            {
                NoSettings(key);
                Cadence(key);
                Yield(key);
                Refused(key);
                Backoff(key);
                Throttled(key);
                Legacy(key);
                Off(key);
                Restart(key);
                Final(key);
                Check(key);
            }
        }

        static void NoSettings(RSACryptoServiceProvider key)
        {
            Web w = new Web();
            List<string> log = new List<string>();
            LiveViewWriter x = Writer(w, new MemoryLiveViewStore(), key, delegate { return null; }, false, log);
            Session s = LiveViewFixtures.AutopilotRunning();
            for (int i = 0; i < 100; i++) x.Tick(s, T0.AddSeconds(i * 10), false, false, null);
            T.Eq(0, w.Puts.Count, "agent: no live.json, no live request (2.7 behaviour)");
            T.Check(!x.On, "agent: live view off");
            // No update key or link: no writer at all.
            T.Check(Agent.LiveFor(new MemoryLiveViewStore(), "x", false, null, Read, Upload, null) == null, "agent: no update key, no live view");
            T.Check(Agent.LiveFor(new MemoryLiveViewStore(), "x", false, UpdateKeys.PublicKey(key), "\\\\fs01\\agent", Upload, null) == null, "agent: a share has no live view");
            // A file signed with another key is not followed.
            using (RSACryptoServiceProvider other = UpdateKeys.Create())
            {
                byte[] f = Settings(other, "on", T0);
                x = Writer(w, new MemoryLiveViewStore(), key, delegate { return f; }, false, log);
                x.Tick(s, T0, false, false, null);
                T.Check(!x.On && w.Puts.Count == 0, "agent: live.json of another key is ignored");
                T.Check(log.Exists(delegate (string l) { return l.Contains("not signed with the update signature"); }), "agent: and says why once");
            }
        }

        static void Cadence(RSACryptoServiceProvider key)
        {
            Web w = new Web();
            List<string> log = new List<string>();
            byte[] f = Settings(key, "on", T0);
            int reads = 0;
            LiveViewWriter x = Writer(w, new MemoryLiveViewStore(), key, delegate { reads++; return f; }, false, log);
            Session s = LiveViewFixtures.AutopilotRunning();
            T.Check(x.Tick(s, T0, false, false, null), "cadence: the first tick writes");
            T.Eq(1, w.Puts.Count, "cadence: one PUT");
            T.Check(!w.Puts[0].Headers.ContainsKey("If-Match"), "cadence: the first write of a session is unconditional");
            T.Check(w.Puts[0].Url.Contains("/trackvice-live/d/" + x.Did + ".json?"), "cadence: to d/<did>.json");
            T.Eq("3b34c9fa3546c0fb44a45f68139a516a", x.Did, "cadence: the did from the SMBIOS UUID");
            T.Eq("uuid", x.Source, "cadence: source uuid");
            // No change: nothing until the 60 s heartbeat.
            for (int i = 1; i < 60; i++) x.Tick(s, T0.AddSeconds(i), false, false, null);
            T.Eq(1, w.Puts.Count, "cadence: nothing changed, no write within 60 s");
            x.Tick(s, T0.AddSeconds(60), false, false, null);
            T.Eq(2, w.Puts.Count, "cadence: the heartbeat at 60 s while running");
            T.Eq("\"0x8DD1\"", w.Puts[1].Headers["If-Match"], "cadence: later writes carry If-Match with the last ETag");
            // A change: at most one write per 15 s.
            int before = w.Puts.Count;
            for (int i = 0; i < 30; i++)
            {
                s.Items[0].Percent = i;
                s.Items.Add(new Item { Key = "n" + i, Name = "New " + i, State = State.Pending, FirstUtc = T0, LastUtc = T0 });
                x.Tick(s, T0.AddSeconds(61 + i), false, false, null);
            }
            int changes = w.Puts.Count - before;
            T.Check(changes >= 1 && changes <= 2, "cadence: changes every second for 30 s give at most 2 writes: " + changes);
            // Idle: a heartbeat every 10 minutes only.
            Session done = LiveViewFixtures.SccmUpdates();
            foreach (Item i in done.Items) { i.State = State.Succeeded; i.EndUtc = T0; }
            done.Phases.Clear();
            Phase ph = new Phase(); ph.Key = Phases.IntuneApps; ph.Name = "Apps"; done.Phases.Add(ph);
            foreach (Item i in done.Items) i.PhaseKey = Phases.IntuneApps;
            done.Rebuild();
            Web wi = new Web();
            LiveViewWriter xi = Writer(wi, new MemoryLiveViewStore(), key, delegate { return f; }, false, log);
            for (int i = 0; i <= 1200; i += 5) xi.Tick(done, T0.AddSeconds(i), true, false, null);
            T.Eq(3, wi.Puts.Count, "cadence: idle writes at 0, 10 and 20 minutes");
            T.Check(reads >= 1, "cadence: live.json was read");
            // Not while the session upload fails on the network.
            Web wf = new Web();
            LiveViewWriter xf = Writer(wf, new MemoryLiveViewStore(), key, delegate { return f; }, false, log);
            for (int i = 0; i < 300; i += 5) xf.Tick(s, T0.AddSeconds(i), false, true, null);
            T.Eq(0, wf.Puts.Count, "cadence: no live write while the session upload fails");
            // The settings are read at the start and every 10 minutes.
            int r0 = 0;
            Web wr = new Web();
            LiveViewWriter xr = Writer(wr, new MemoryLiveViewStore(), key, delegate { r0++; return f; }, false, log);
            for (int i = 0; i <= 1800; i += 5) xr.Tick(s, T0.AddSeconds(i), false, false, null);
            T.Eq(4, r0, "cadence: live.json read at 0, 10, 20 and 30 minutes");
        }

        // A 412 is someone else writing the device's summary (S1): noted, and taken back after a wait, never given up.
        // Only a newer session on the device itself makes an agent stop writing it.
        static void Yield(RSACryptoServiceProvider key)
        {
            Web w = new Web();
            List<string> log = new List<string>();
            byte[] f = Settings(key, "on", T0);
            MemoryLiveViewStore st = new MemoryLiveViewStore();
            LiveViewWriter x = Writer(w, st, key, delegate { return f; }, false, log);
            Session s = LiveViewFixtures.AutopilotRunning();
            x.Tick(s, T0, false, false, null);
            w.Status = delegate { return 412; };
            x.Tick(s, T0.AddSeconds(60), false, false, null);
            T.Check(!x.Yielded, "412: not given up");
            T.Eq(1, x.Tampered, "412: counted");
            T.Check(log.Exists(delegate (string l) { return l.Contains("written by someone else"); }), "412: logged");
            w.Status = delegate { return 201; };
            int n = w.Puts.Count;
            for (int i = 1; i < 30; i++) x.Tick(s, T0.AddSeconds(60 + i * 5), false, false, null);
            T.Eq(n, w.Puts.Count, "412: waits before taking it back");
            for (int i = 0; i < 100 && w.Puts.Count == n; i++) x.Tick(s, T0.AddSeconds(240 + i * 5), false, false, null);
            T.Eq(n + 1, w.Puts.Count, "412: takes the summary back");
            T.Check(!w.Puts[w.Puts.Count - 1].Headers.ContainsKey("If-Match"), "412: the take-back write is unconditional");
            x.Tick(s, T0.AddSeconds(800), false, false, null);
            T.Check(w.Puts[w.Puts.Count - 1].Headers.ContainsKey("If-Match"), "412: then conditional again");
            // Many 412s: it keeps taking it back.
            w.Status = delegate { return 412; };
            for (int i = 0; i < 400; i++) x.Tick(s, T0.AddSeconds(900 + i * 10), false, false, null);
            T.Check(!x.Yielded && x.Tampered > 5, "412: never gives up: " + x.Tampered);

            // A newer session on the device owns the summary: decided on the device.
            MemoryLiveViewStore owner = new MemoryLiveViewStore();
            Web w2 = new Web();
            LiveViewWriter ts = new LiveViewWriter(w2, new MemoryLiveViewStore(), owner, "ts-0123456789abcdef0123", T0, new Src(), false, null);
            ts.UpdateKey = UpdateKeys.PublicKey(key); ts.AgentRead = Read; ts.SessionUpload = Upload; ts.ReadSettings = delegate { return f; };
            ts.Tick(s, T0, false, false, null);
            T.Eq(1, w2.Puts.Count, "owner: the task sequence agent writes");
            LiveViewWriter intune = new LiveViewWriter(w2, new MemoryLiveViewStore(), owner, LiveViewFixtures.Sid, T0.AddHours(1), new Src(), false, null);
            intune.UpdateKey = UpdateKeys.PublicKey(key); intune.AgentRead = Read; intune.SessionUpload = Upload; intune.ReadSettings = delegate { return f; };
            intune.Tick(s, T0.AddHours(1), false, false, null);
            T.Eq(2, w2.Puts.Count, "owner: the newer Intune agent writes");
            ts.Tick(s, T0.AddHours(1).AddMinutes(1), false, false, null);
            T.Check(ts.Yielded && w2.Puts.Count == 2, "owner: the older session stops for good");
            LiveViewWriter older = new LiveViewWriter(w2, new MemoryLiveViewStore(), owner, "4c2d8e1f0a9b7c6d5e4f3a2b1c0d9e8f", T0.AddMinutes(30), new Src(), false, null);
            older.UpdateKey = UpdateKeys.PublicKey(key); older.AgentRead = Read; older.SessionUpload = Upload; older.ReadSettings = delegate { return f; };
            older.Tick(s, T0.AddHours(2), false, false, null);
            T.Check(older.Yielded && w2.Puts.Count == 2, "owner: a session that started earlier never takes over");
            T.Check(owner.Get(LiveViewWriter.RegOwner).StartsWith(LiveViewFixtures.Sid + " "), "owner: kept as session and start");
        }

        static void Refused(RSACryptoServiceProvider key)
        {
            Web w = new Web();
            List<string> log = new List<string>();
            byte[] f = Settings(key, "on", T0);
            LiveViewWriter x = Writer(w, new MemoryLiveViewStore(), key, delegate { return f; }, false, log);
            Session s = LiveViewFixtures.AutopilotRunning();
            w.Status = delegate { return 403; };
            w.Code = "AuthenticationFailed";
            x.Tick(s, T0, false, false, null);
            T.Check(x.Stopped, "403: stopped");
            for (int i = 1; i < 590; i += 5) x.Tick(s, T0.AddSeconds(i), false, false, null);
            T.Eq(1, w.Puts.Count, "403: no try until live.json is read again");
            x.Tick(s, T0.AddSeconds(600), false, false, null);
            T.Eq(2, w.Puts.Count, "403: one try after the next read");
            x.Tick(s, T0.AddSeconds(660), false, false, null);
            T.Eq(2, w.Puts.Count, "403: then stopped again");
            w.Status = delegate { return 201; };
            x.Tick(s, T0.AddSeconds(1200), false, false, null);
            T.Eq(3, w.Puts.Count, "403: works again after the next read");
            T.Check(!x.Stopped, "403: not stopped any more");
            // The container is gone: the same.
            Web g = new Web();
            g.Status = delegate { return 404; };
            g.Code = "ContainerNotFound";
            LiveViewWriter y = Writer(g, new MemoryLiveViewStore(), key, delegate { return f; }, false, log);
            for (int i = 0; i < 590; i += 5) y.Tick(s, T0.AddSeconds(i), false, false, null);
            T.Eq(1, g.Puts.Count, "404 ContainerNotFound: stop until the next read");
        }

        // 429 and 503 with Retry-After: never sooner than asked, read against the storage's own Date header.
        static void Throttled(RSACryptoServiceProvider key)
        {
            byte[] f = Settings(key, "on", T0);
            Session s = LiveViewFixtures.AutopilotRunning();
            foreach (int status in new int[] { 429, 503 })
            {
                Web w = new Web();
                List<string> log = new List<string>();
                LiveViewWriter x = Writer(w, new MemoryLiveViewStore(), key, delegate { return f; }, false, log);
                w.Status = delegate { return status; };
                w.Extra["Retry-After"] = "600";
                x.Tick(s, T0, false, false, null);
                T.Check(x.NextTry >= T0.AddSeconds(300) && x.NextTry <= T0.AddSeconds(361), "throttled " + status + ": waits the 600 s asked, cut to 5 minutes, at most 20 % more: " + x.NextTry.ToString("HH:mm:ss"));
                T.Check(!x.Stopped, "throttled " + status + ": not stopped");
                T.Check(log.Exists(delegate (string m) { return m.Contains("asks to wait"); }), "throttled " + status + ": logged");
            }
            Web d = new Web();
            LiveViewWriter y = Writer(d, new MemoryLiveViewStore(), key, delegate { return f; }, false, new List<string>());
            d.Status = delegate { return 429; };
            DateTime server = DateTime.UtcNow.AddHours(-3);
            d.Extra["Date"] = server.ToString("r");
            d.Extra["Retry-After"] = server.AddSeconds(400).ToString("r");
            y.Tick(s, T0, false, false, null);
            T.Check(y.NextTry >= T0.AddSeconds(299) && y.NextTry <= T0.AddSeconds(400), "throttled: a Retry-After date from a storage 3 hours behind waits its 5 minutes at most, not 3 hours: " + y.NextTry.ToString("HH:mm:ss"));
        }

        static void Backoff(RSACryptoServiceProvider key)
        {
            Web w = new Web();
            List<string> log = new List<string>();
            byte[] f = Settings(key, "on", T0);
            LiveViewWriter x = Writer(w, new MemoryLiveViewStore(), key, delegate { return f; }, false, log);
            Session s = LiveViewFixtures.AutopilotRunning();
            w.Status = delegate { return 503; };
            List<double> gaps = new List<double>();
            DateTime t = T0;
            DateTime last = T0;
            x.Tick(s, t, false, false, null);
            while (gaps.Count < 5 && t < T0.AddHours(1))
            {
                t = t.AddSeconds(1);
                int n = w.Puts.Count;
                x.Tick(s, t, false, false, null);
                if (w.Puts.Count > n) { gaps.Add((t - last).TotalSeconds); last = t; }
            }
            T.Eq(5, gaps.Count, "backoff: tries go on");
            T.Check(gaps[0] >= 24 && gaps[0] <= 37, "backoff: 30 s first: " + gaps[0]);
            T.Check(gaps[1] >= 96 && gaps[1] <= 145, "backoff: 2 min next: " + gaps[1]);
            T.Check(gaps[2] >= 240 && gaps[2] <= 361, "backoff: 5 min cap: " + gaps[2]);
            T.Check(gaps[3] >= 240 && gaps[3] <= 361, "backoff: stays at 5 min: " + gaps[3]);
            // A network failure (no answer) backs off the same way, and never throws into the agent's loop.
            Web n0 = new Web();
            n0.Status = delegate { return 0; };
            LiveViewWriter y = Writer(n0, new MemoryLiveViewStore(), key, delegate { return f; }, false, log);
            y.Tick(s, T0, false, false, null);
            y.Tick(s, T0.AddSeconds(10), false, false, null);
            T.Eq(1, n0.Puts.Count, "backoff: a timeout waits too");
            T.Check(y.LastResult.Contains("timed out"), "backoff: the reason is kept for /agent-check");
            // 400 and others: 5 minutes, said once with the code.
            Web b = new Web();
            b.Status = delegate { return 400; };
            b.Code = "InvalidHeaderValue";
            List<string> blog = new List<string>();
            LiveViewWriter z = Writer(b, new MemoryLiveViewStore(), key, delegate { return f; }, false, blog);
            for (int i = 0; i < 590; i += 5) z.Tick(s, T0.AddSeconds(i), false, false, null);
            T.Check(b.Puts.Count == 2 || b.Puts.Count == 3, "backoff: 400 waits about 5 minutes: " + b.Puts.Count);
            T.Eq(1, blog.FindAll(delegate (string l) { return l.Contains("InvalidHeaderValue"); }).Count, "backoff: the code is logged once");
        }

        static void Legacy(RSACryptoServiceProvider key)
        {
            Web w = new Web();
            List<string> log = new List<string>();
            byte[] f = Settings(key, "on", T0);
            LiveViewWriter x = Writer(w, new MemoryLiveViewStore(), key, delegate { return f; }, true, log);
            Session s = LiveViewFixtures.AutopilotRunning();
            x.Tick(s, T0, false, false, null);
            T.Eq(2, w.Puts.Count, "legacy: two blobs for a session an older agent started");
            string sidDid = LiveViewId.ForSession(LiveViewId.Salt(LiveViewFixtures.Salt), LiveViewFixtures.Sid);
            WebCall hw = w.Puts[0], sw = w.Puts[1];
            T.Check(hw.Url.Contains("/d/" + x.Did + ".json") && !hw.Headers.ContainsKey("x-ms-meta-al"), "legacy: the device blob without al");
            T.Check(sw.Url.Contains("/d/" + sidDid + ".json") && sw.Headers["x-ms-meta-al"] == "1", "legacy: the session-form blob with al=1");
            T.Check(!sw.Headers.ContainsKey("If-Match"), "legacy: the session-form blob is written unconditionally");
            string body = LiveViewFixtures.Gunzip(sw.Body);
            T.Check(body.Contains("\"did\":\"" + sidDid + "\""), "legacy: its did is its own name");
            x.Tick(s, T0.AddSeconds(60), false, false, null);
            T.Eq(4, w.Puts.Count, "legacy: both on every write");
            T.Check(!w.Puts[3].Headers.ContainsKey("If-Match"), "legacy: still unconditional");
            Web n = new Web();
            LiveViewWriter y = Writer(n, new MemoryLiveViewStore(), key, delegate { return f; }, false, log);
            y.Tick(s, T0, false, false, null);
            T.Eq(1, n.Puts.Count, "legacy: a session this agent started writes one blob");
        }

        static void Off(RSACryptoServiceProvider key)
        {
            Web w = new Web();
            List<string> log = new List<string>();
            byte[] f = Settings(key, "on", T0);
            LiveViewWriter x = Writer(w, new MemoryLiveViewStore(), key, delegate { return f; }, false, log);
            Session s = LiveViewFixtures.AutopilotRunning();
            x.Tick(s, T0, false, false, null);
            f = Settings(key, "off", T0.AddMinutes(5));
            for (int i = 1; i <= 120; i++) x.Tick(s, T0.AddSeconds(i * 10), false, false, null);
            int at = w.Puts.Count;
            T.Check(!x.On, "off: live=off is followed");
            T.Check(at <= 11, "off: stops within one check (10 minutes): " + at);
            for (int i = 0; i < 100; i++) x.Tick(s, T0.AddMinutes(30 + i), false, false, null);
            T.Eq(at, w.Puts.Count, "off: no more writes");
            // An older on, put back, is refused.
            f = Settings(key, "on", T0.AddMinutes(1));
            x.CheckSettings(T0.AddHours(3), true);
            T.Check(!x.On, "off: an older live.json put back is refused");
        }

        static void Restart(RSACryptoServiceProvider key)
        {
            Web w = new Web();
            List<string> log = new List<string>();
            byte[] f = Settings(key, "on", T0);
            MemoryLiveViewStore st = new MemoryLiveViewStore();
            LiveViewWriter x = Writer(w, st, key, delegate { return f; }, false, log);
            Session s = LiveViewFixtures.AutopilotRunning();
            x.Tick(s, T0, false, false, null);
            x.Tick(s, T0.AddSeconds(60), false, false, null);
            T.Eq("2", st.Get(LiveViewWriter.RegSeq), "restart: seq kept");
            T.Eq("\"0x8DD2\"", st.Get(LiveViewWriter.RegETag), "restart: ETag kept");
            T.Eq(LiveViewFixtures.Sid, st.Get(LiveViewWriter.RegSession), "restart: session kept");
            T.Check(st.Get(LiveViewWriter.RegJson) != null, "restart: the verified live.json kept");
            // The agent starts again (a restart of the device): no network needed for the settings, the ETag goes on.
            LiveViewWriter y = Writer(w, st, key, delegate { throw new StoreException("offline"); }, false, log);
            y.LoadKept(T0.AddMinutes(5));
            T.Check(y.On, "restart: the kept live.json is used");
            y.Tick(s, T0.AddMinutes(5), false, false, null);
            WebCall last = w.Puts[w.Puts.Count - 1];
            T.Eq("\"0x8DD2\"", last.Headers["If-Match"], "restart: If-Match with the ETag from before");
            T.Check(LiveViewFixtures.Gunzip(last.Body).Contains("\"seq\":3"), "restart: seq goes on");
            // A new session on the same device: the first write takes over.
            LiveViewWriter z = new LiveViewWriter(w, st, "4c2d8e1f0a9b7c6d5e4f3a2b1c0d9e8f", new Src(), false, null);
            z.UpdateKey = UpdateKeys.PublicKey(key); z.AgentRead = Read; z.SessionUpload = Upload; z.ReadSettings = delegate { return f; };
            z.Tick(s, T0.AddHours(1), false, false, null);
            T.Check(!w.Puts[w.Puts.Count - 1].Headers.ContainsKey("If-Match"), "reinstall: the first write of a new session is unconditional");
            T.Eq(x.Did, z.Did, "reinstall: the same device blob");
            // The task sequence state keeps the values over WinPE to Windows.
            TsState ts = new TsState();
            ts.Id = "ts-0123456789abcdef0123";
            ts.Set(LiveViewWriter.RegETag, "\"0x8DD9\"");
            ts.Set(LiveViewWriter.RegSeq, "7");
            ts.Set(LiveViewWriter.RegJson, "{ignored}");
            ts.Set("bad=name", "x");
            TsState back = TsState.Parse(ts.ToText());
            T.Eq("\"0x8DD9\"", back.Get(LiveViewWriter.RegETag), "ts state: ETag over WinPE");
            T.Eq("7", back.Get(LiveViewWriter.RegSeq), "ts state: seq");
            T.Check(back.Get(LiveViewWriter.RegJson) == null && back.Get("bad=name") == null, "ts state: no document and no odd names in the file");
            T.Eq("ts-0123456789abcdef0123", back.Id, "ts state: the ID as before");
            T.Eq(0, TsState.Parse("live.Other=1\nlive.LiveETag=" + new string('x', 300)).Live.Count, "ts state: unknown names and long values are dropped");
        }

        static void Final(RSACryptoServiceProvider key)
        {
            Web w = new Web();
            List<string> log = new List<string>();
            byte[] f = Settings(key, "on", T0);
            LiveViewWriter x = Writer(w, new MemoryLiveViewStore(), key, delegate { return f; }, false, log);
            Session s = LiveViewFixtures.AutopilotFailed();
            x.Tick(s, T0, false, false, null);
            T.Check(x.Final(s, T0.AddSeconds(5), false, null, null), "final: written right away, not waiting for the cadence");
            string body = LiveViewFixtures.Gunzip(w.Puts[w.Puts.Count - 1].Body);
            T.Check(body.Contains("\"ended\":\"") && body.Contains("\"result\":{"), "final: with ended and result");
            w.Status = delegate { return 503; };
            int n = w.Puts.Count;
            DateTime clock = T0.AddMinutes(1);
            T.Check(!x.Final(s, clock, false, null, delegate { clock = clock.AddSeconds(15); return clock; }), "final: fails");
            T.Eq(n + 3, w.Puts.Count, "final: at most 3 tries");
            n = w.Puts.Count;
            clock = T0.AddMinutes(2);
            x.Final(s, clock, false, null, delegate { clock = clock.AddSeconds(70); return clock; });
            T.Check(w.Puts.Count - n <= 2, "final: never longer than 2 minutes");
        }

        // /agent-check says on or off, the published date, the source, the last write and whether it gave way.
        static void Check(RSACryptoServiceProvider key)
        {
            AgentFacts f = new AgentFacts();
            T.Check(AgentCheck.LiveLine(f, T0).Text.StartsWith("Live view: off. The agent has no update signature"), "agent-check: no key");
            f.UpdateKey = UpdateKeys.PublicKey(key);
            f.UpdateLink = Read;
            f.Upload = Upload;
            f.LiveFileRead = true;
            T.Check(AgentCheck.LiveLine(f, T0).Text.Contains("There is no agent/live.json"), "agent-check: no file");
            f.LiveFile = Settings(key, "on", T0);
            f.LiveSource = "uuid";
            f.LiveLast = "written 2026-12-10T09:00:00Z";
            AgentCheckLine l = AgentCheck.LiveLine(f, T0);
            T.Eq(AgentCheckLine.Ok, l.Level, "agent-check: on");
            T.Check(l.Text.Contains("settings published 2026-12-10T09:00:00Z") && l.Text.Contains("device ID from uuid") && l.Text.Contains("yielded no"), "agent-check: the facts: " + l.Text);
            T.Check(l.Text.IndexOf("sig=", StringComparison.Ordinal) < 0, "agent-check: no link secret");
            f.LiveYielded = "1";
            f.LiveLast = "HTTP 412";
            l = AgentCheck.LiveLine(f, T0);
            T.Check(l.Level == AgentCheckLine.Warn && l.Text.Contains("yielded yes"), "agent-check: yielded and a failed write");
            f.LiveFile = Settings(key, "off", T0);
            T.Check(AgentCheck.LiveLine(f, T0).Text.Contains("turned off"), "agent-check: off");
            using (RSACryptoServiceProvider other = UpdateKeys.Create()) f.LiveFile = Settings(other, "on", T0);
            T.Eq(AgentCheckLine.Warn, AgentCheck.LiveLine(f, T0).Level, "agent-check: another key warns");
        }
    }
}
