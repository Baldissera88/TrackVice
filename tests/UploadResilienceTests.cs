namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Net;
    using System.Text;

    // The agent's uploads when the network and the storage misbehave: offline then online, throttling with Retry-After,
    // an expired or stopped link, a proxy or firewall that blocks, a proxy that wants a sign-in, TLS inspection, a clock
    // that is off, a full share, and the queue for what could not go up. Most of it runs against FaultBlobServer.
    public static class UploadResilienceTests
    {
        static readonly DateTime T0 = new DateTime(2026, 12, 12, 9, 0, 0, DateTimeKind.Utc);

        public static void Run()
        {
            Kinds();
            Waits();
            CadenceKinds();
            OldStores();
            using (FaultBlobServer srv = new FaultBlobServer())
            {
                OfflineThenOnline(srv);
                Throttled(srv);
                SkewedRetryAfter(srv);
                Refused(srv);
                BlockPage(srv);
                OtherAnswers(srv);
                ClockSkew(srv);
                Proxy(srv);
            }
            WinHttp();
            Receiver();
            DiskFull();
            Queue();
            LogsWhileOffline();
            AlertsWhileOffline();
            ViewerClock();
            Scripts();
        }

        static Session Demo(double seconds)
        {
            Engine e = Engine.ForDemo("autopilot");
            e.Apply(e.DemoTo(seconds));
            return e.S;
        }

        static UploadException Put(ISessionStore st)
        {
            try { st.Put("sessions/x.json.gz", new byte[] { 1, 2, 3 }, null); return null; }
            catch (UploadException ex) { return ex; }
        }

        // ---- pure parts ----

        static void Kinds()
        {
            T.Eq(UploadFault.Throttled, UploadFaults.OfStatus(503, "ServerBusy"), "kind: 503 is throttled");
            T.Eq(UploadFault.Throttled, UploadFaults.OfStatus(429, null), "kind: 429 is throttled");
            T.Eq(UploadFault.Server, UploadFaults.OfStatus(500, "InternalError"), "kind: 500 is the server");
            T.Eq(UploadFault.Server, UploadFaults.OfStatus(504, null), "kind: 504 is the server");
            T.Eq(UploadFault.Refused, UploadFaults.OfStatus(403, "AuthenticationFailed"), "kind: an expired or stopped SAS is refused");
            T.Eq(UploadFault.Refused, UploadFaults.OfStatus(403, "AuthorizationPermissionMismatch"), "kind: a SAS without Write is refused");
            T.Eq(UploadFault.Refused, UploadFaults.OfStatus(404, "ContainerNotFound"), "kind: a container that is gone is refused");
            T.Eq(UploadFault.Blocked, UploadFaults.OfStatus(403, "AuthorizationFailure"), "kind: the storage firewall is blocked, not refused");
            T.Eq(UploadFault.Blocked, UploadFaults.OfStatus(403, null), "kind: a 403 without an Azure code came from a proxy or firewall");
            T.Eq(UploadFault.Proxy, UploadFaults.OfStatus(407, null), "kind: 407 is the proxy");
            T.Eq(UploadFault.Other, UploadFaults.OfStatus(400, "InvalidHeaderValue"), "kind: 400 is other");
            T.Eq(UploadFault.Tls, UploadFaults.OfWebStatus(WebExceptionStatus.TrustFailure), "kind: an untrusted certificate is TLS");
            T.Eq(UploadFault.Tls, UploadFaults.OfWebStatus(WebExceptionStatus.SecureChannelFailure), "kind: a broken TLS channel is TLS");
            T.Eq(UploadFault.Network, UploadFaults.OfWebStatus(WebExceptionStatus.NameResolutionFailure), "kind: no name is the network");
            T.Eq(UploadFault.Network, UploadFaults.OfWebStatus(WebExceptionStatus.ConnectFailure), "kind: no connection is the network");
            T.Eq(UploadFault.Network, UploadFaults.OfWebStatus(WebExceptionStatus.Timeout), "kind: a timeout is the network");
            T.Check(UploadFaults.IsDiskFull(new IOException("There is not enough space on the disk.", unchecked((int)0x80070070))), "kind: ERROR_DISK_FULL is a full disk");
            T.Check(UploadFaults.IsDiskFull(new IOException("x", unchecked((int)0x80070027))), "kind: ERROR_HANDLE_DISK_FULL is a full disk");
            T.Check(UploadFaults.IsDiskFull(new Exception("outer", new IOException("Disk quota exceeded"))), "kind: a quota inside another exception is a full disk");
            T.Check(!UploadFaults.IsDiskFull(new IOException("The file is in use.")), "kind: another IO error is not a full disk");
            string tls = UploadFaults.TlsText("acct.blob.core.windows.net", "trust", null, T0);
            T.Check(tls.Contains("root certificate") && !tls.Contains("clock"), "TLS text: points at TLS inspection when the clock is right");
            T.Check(UploadFaults.TlsText("a", "trust", TimeSpan.FromHours(-5), T0).Contains("clock of this device is far off"), "TLS text: points at the clock when it is far off");
            T.Check(UploadFaults.TlsText("a", "trust", null, new DateTime(2019, 1, 1)).Contains("clock"), "TLS text: a device in 2019 has a wrong clock");
        }

        static void Waits()
        {
            T.Eq(TimeSpan.FromSeconds(20), UploadFaults.Wait(503, "20", null, T0), "wait: seconds");
            string date = T0.AddHours(-2).ToString("r");
            string at = T0.AddHours(-2).AddSeconds(45).ToString("r");
            T.Eq(TimeSpan.FromSeconds(45), UploadFaults.Wait(429, at, date, T0), "wait: an HTTP date is read against the storage's clock, not the device's");
            T.Eq(TimeSpan.Zero, UploadFaults.Wait(429, at, null, T0), "wait: without a Date header the device's clock is all there is");
            T.Eq(RefreshCadence.MaxRetryAfter, UploadFaults.Wait(503, "86400", null, T0), "wait: a day is cut to the most");
            T.Eq(TimeSpan.FromSeconds(30), UploadFaults.Wait(429, "soon", null, T0), "wait: an odd value waits 30 s");
            T.Check(!UploadFaults.Wait(403, "20", null, T0).HasValue, "wait: a 403 asks for no wait");
            T.Eq(UploadRetry.RefusedProbeSeconds * 1.0, UploadRetry.Seconds(UploadFault.Refused, 1, false, null), "retry: a refused link is checked once an hour");
            T.Eq(120.0, UploadRetry.Seconds(UploadFault.Throttled, 1, false, TimeSpan.FromSeconds(120)), "retry: throttled waits as asked");
            T.Eq(10.0, UploadRetry.Seconds(UploadFault.Throttled, 1, false, null), "retry: throttled without a wait backs off");
            T.Eq(300.0, UploadRetry.Seconds(UploadFault.Tls, 9, false, null), "retry: TLS backs off up to 5 minutes");
            T.Eq(30.0, UploadRetry.Seconds(UploadFault.Network, 9, false, null), "retry: the network as before");
            Random r = new Random(7);
            bool ok = true;
            for (int i = 0; i < 2000; i++)
            {
                double a = UploadRetry.Jittered(100, true, r), b = UploadRetry.Jittered(100, false, r);
                if (a < 100 || a > 120 || b < 80 || b > 100) ok = false;
            }
            T.Check(ok, "jitter: a wait that was asked for is never shorter, others never longer");
            T.Eq(100.0, UploadRetry.Jittered(100, true, null), "jitter: none without a Random");
        }

        // Next() of the cadence for every second until it says upload; returns the seconds.
        static int UntilTry(UploadCadence c, DateTime from, int max)
        {
            for (int s = 1; s <= max; s++) if (c.Next(true, false, false, false, from.AddSeconds(s)) != UploadStep.None) return s;
            return -1;
        }

        static void CadenceKinds()
        {
            UploadCadence c = new UploadCadence();
            c.Failed(T0, UploadFault.Throttled, TimeSpan.FromSeconds(120), false, -1);
            T.Eq(120, UntilTry(c, T0, 4000), "cadence: throttled waits the 120 s asked");
            c.Jitter = new Random(3);
            c.Failed(T0, UploadFault.Throttled, TimeSpan.FromSeconds(120), false, -1);
            int j = UntilTry(c, T0, 4000);
            T.Check(j >= 120 && j <= 144, "cadence: with jitter it waits 120 to 144 s: " + j);
            c.Done(T0, true, -1);
            T.Check(!c.Stopped && c.Fault == UploadFault.Other, "cadence: an upload that works clears the failure");

            UploadCadence r = new UploadCadence();
            r.Failed(T0, UploadFault.Refused, null, false, -1);
            T.Check(r.Stopped, "cadence: a refused link stops the retries");
            T.Eq(3600, UntilTry(r, T0, 4000), "cadence: and checks once an hour");
            T.Check(r.Next(true, false, false, true, T0.AddSeconds(5)) != UploadStep.None, "cadence: a forced upload (the last one) still goes");
            T.Check(r.Next(true, false, false, false, T0.AddSeconds(-30)) != UploadStep.None, "cadence: a clock that went back does not hold the check for an hour more");
            r.Failed(T0, UploadFault.Refused, null, false, -1);
            r.Done(T0.AddHours(1), true, -1);
            T.Check(!r.Stopped, "cadence: a link that works again ends the stop");

            UploadCadence n = new UploadCadence();
            n.Jitter = new Random(5);
            n.Failed(T0, UploadFault.Network, null, false, -1);
            T.Eq(10, UntilTry(n, T0, 100), "cadence: the network is retried after 10 s as before, without jitter");
            n.Failed(T0, UploadFault.Network, null, false, -1);
            T.Eq(20, UntilTry(n, T0, 100), "cadence: then 20 s");

            UploadCadence t = new UploadCadence();
            for (int i = 0; i < 8; i++) t.Failed(T0, UploadFault.Tls, null, false, -1);
            T.Eq(300, UntilTry(t, T0, 4000), "cadence: TLS failures settle at 5 minutes");
        }

        sealed class PlainFail : ISessionStore
        {
            public Exception Fail;
            public int Puts;
            public string Title { get { return "plain"; } }
            public void Put(string name, byte[] data, Dictionary<string, string> meta) { Puts++; if (Fail != null) throw Fail; }
            public List<StoreEntry> List(string prefix) { return new List<StoreEntry>(); }
            public byte[] Get(string name) { throw new StoreMissingException("no"); }
        }

        // Stores and messages from before 2.9 go on as they did.
        static void OldStores()
        {
            T.Eq(UploadFault.Network, UploadFaults.Of(new StoreException("Could not reach x: The remote name could not be resolved")), "old: a could-not-reach text is the network");
            T.Eq(UploadFault.Other, UploadFaults.Of(new StoreException("The link does not allow TrackVice to write.")), "old: other texts are other");
            T.Eq(UploadFault.Full, UploadFaults.Of(new IOException("x", unchecked((int)0x80070070))), "old: a full disk from any store");
            PlainFail st = new PlainFail();
            st.Fail = new StoreException("The link does not allow TrackVice to write.");
            Agent a = new Agent(st, "old", T0);
            Session s = Demo(600);
            AgentOptions o = new AgentOptions();
            a.Cycle(s, T0, o, false);
            T.Check(!a.Cadence.Stopped, "old: a plain refusal text does not stop the uploads (no new behaviour without the kind)");
            T.Eq(10.0, a.Cadence.WaitSeconds(false), "old: retried after 10 s as before");
        }

        // ---- against the fake blob server ----

        static AzureStore Store(FaultBlobServer srv)
        {
            return new AzureStore(srv.Link);
        }

        static void OfflineThenOnline(FaultBlobServer srv)
        {
            AzureStore st = Store(srv);
            Agent a = new Agent(st, "off-on", T0);
            Session s = Demo(600);
            AgentOptions o = new AgentOptions();
            T.Check(a.Cycle(s, T0, o, false), "offline: the first upload works");
            srv.Offline();
            bool any = false;
            for (int i = 1; i <= 30; i++) { s.Items[0].Percent = i; any |= a.Cycle(s, T0.AddSeconds(2 * i), o, false); }
            T.Check(!any, "offline: nothing goes up while the port is closed");
            T.Eq(UploadFault.Network, a.Cadence.Fault, "offline: the failure is the network");
            T.Check(a.Outages.Open, "offline: an outage is open");
            T.Check(a.LastError != null && a.LastError.StartsWith("Could not reach 127.0.0.1", StringComparison.Ordinal), "offline: the error names the host: " + a.LastError);
            srv.Online();
            DateTime back = T0.AddSeconds(60);
            bool up = false;
            for (int i = 1; i <= 16 && !up; i++) up = a.Cycle(s, back.AddSeconds(2 * i), o, false);
            T.Check(up, "online: uploads work again within 30 s");
            T.Eq(1, a.Outages.List.Count, "online: the outage is recorded");
            T.Check(srv.Data(AgentData.BlobName("off-on")) != null, "online: the session is in the container");

            // A connection that breaks while the body is sent is the network too (ConnectionClosed, ReceiveFailure, SendFailure).
            T.Eq(UploadFault.Network, UploadFaults.OfWebStatus(WebExceptionStatus.ConnectionClosed), "broken connection: the network");
            T.Eq(UploadFault.Network, UploadFaults.OfWebStatus(WebExceptionStatus.ReceiveFailure), "no answer: the network");
        }

        static void Throttled(FaultBlobServer srv)
        {
            AzureStore st = Store(srv);
            srv.Plan(Fault.Answer(503, "ServerBusy", "20"));
            UploadException ex = Put(st);
            T.Check(ex != null && ex.Kind == UploadFault.Throttled, "throttled: 503 ServerBusy is throttled");
            T.Check(ex != null && ex.RetryAfter == TimeSpan.FromSeconds(20), "throttled: Retry-After is read");
            T.Check(ex != null && ex.Message.Contains("asks to wait") && !NetworkOutages.IsNetworkError(ex.Message), "throttled: told plainly, and not an outage: " + (ex == null ? null : ex.Message));

            Agent a = new Agent(st, "throttle", T0);
            Session s = Demo(600);
            AgentOptions o = new AgentOptions();
            srv.Plan(Fault.Answer(429, null, "40"), Fault.Answer(429, null, "40"));
            int before = srv.Requests;
            a.Cycle(s, T0, o, false);
            int first = -1;
            for (int i = 1; i <= 60; i++) { s.Items[0].Percent = i; if (a.Cycle(s, T0.AddSeconds(2 * i), o, false) || srv.Requests > before + 1) { first = 2 * i; break; } }
            T.Check(first >= 40, "throttled: the next request waits the 40 s asked: " + first);
            T.Check(a.Outages.List.Count == 0 && !a.Outages.Open, "throttled: no outage is recorded");
            for (int i = 0; i < 200 && a.LastError != null; i++) a.Cycle(s, T0.AddSeconds(200 + 2 * i), o, false);
            T.Check(a.LastError == null, "throttled: uploads go on when the storage stops asking");
        }

        static void SkewedRetryAfter(FaultBlobServer srv)
        {
            srv.ClockOffset = TimeSpan.FromHours(-2);
            try
            {
                DateTime serverNow = DateTime.UtcNow.AddHours(-2);
                srv.Plan(Fault.Answer(429, null, serverNow.AddSeconds(30).ToString("r")));
                UploadException ex = Put(Store(srv));
                T.Check(ex != null && ex.RetryAfter.HasValue && ex.RetryAfter.Value >= TimeSpan.FromSeconds(25) && ex.RetryAfter.Value <= TimeSpan.FromSeconds(31),
                    "clock: a Retry-After date from a storage 2 hours behind the device still waits 30 s: " + (ex == null ? null : ex.RetryAfter.ToString()));
            }
            finally { srv.ClockOffset = TimeSpan.Zero; }
        }

        static void Refused(FaultBlobServer srv)
        {
            AzureStore st = Store(srv);
            Agent a = new Agent(st, "refused", T0);
            Session s = Demo(600);
            AgentOptions o = new AgentOptions();
            srv.Always = Fault.Answer(403, "AuthenticationFailed", null);
            try
            {
                int before = srv.Requests;
                a.Cycle(s, T0, o, false);
                T.Check(a.Cadence.Stopped, "refused: an expired or stopped SAS stops the retries");
                T.Check(a.LastError != null && a.LastError.Contains("refused the link") && a.LastError.Contains("AuthenticationFailed") && a.LastError.Contains("stops retrying"), "refused: logged plainly: " + a.LastError);
                T.Check(!a.Outages.Open, "refused: not an outage");
                for (int i = 1; i <= 1700; i++) { s.Items[0].Percent = i % 100; a.Cycle(s, T0.AddSeconds(2 * i), o, false); }
                T.Eq(before + 1, srv.Requests, "refused: no request for the next hour");
                a.Cycle(s, T0.AddSeconds(3601), o, false);
                T.Eq(before + 2, srv.Requests, "refused: one check after an hour");
                srv.Always = null;
                T.Check(a.Cycle(s, T0.AddSeconds(7202), o, false), "refused: a link that works again is used again at the next check");
                T.Check(!a.Cadence.Stopped && a.LastError == null, "refused: uploads go on");
            }
            finally { srv.Always = null; }
            srv.Plan(Fault.Answer(404, "ContainerNotFound", null));
            UploadException gone = Put(st);
            T.Check(gone != null && gone.Kind == UploadFault.Refused && gone.Message.Contains("container was not found"), "refused: a deleted container stops too");
            srv.Plan(Fault.Answer(403, "AuthorizationPermissionMismatch", null));
            UploadException perms = Put(st);
            T.Check(perms != null && perms.Kind == UploadFault.Refused, "refused: a link without Write stops too");
        }

        // A proxy that inspects TLS and blocks the host answers with a page of its own.
        static void BlockPage(FaultBlobServer srv)
        {
            AzureStore st = Store(srv);
            srv.Plan(Fault.BlockPage());
            UploadException ex = Put(st);
            T.Check(ex != null && ex.Kind == UploadFault.Blocked, "block page: a 403 without an Azure code is blocked, not refused");
            T.Check(ex != null && ex.Message.Contains("proxy or firewall") && ex.Message.Contains("*.blob.core.windows.net"), "block page: says what to allow");
            Agent a = new Agent(st, "blocked", T0);
            AgentOptions o = new AgentOptions();
            Session s = Demo(600);
            srv.Plan(Fault.BlockPage());
            a.Cycle(s, T0, o, false);
            T.Check(!a.Cadence.Stopped, "block page: uploads are not stopped");
            T.Check(a.Cadence.WaitSeconds(false) <= 300, "block page: tried again within 5 minutes");
            srv.Plan(Fault.Answer(403, "AuthorizationFailure", null));
            UploadException fw = Put(st);
            T.Check(fw != null && fw.Kind == UploadFault.Blocked && fw.Message.Contains("storage firewall"), "storage firewall: blocked, retried when the device moves");
        }

        static void OtherAnswers(FaultBlobServer srv)
        {
            AzureStore st = Store(srv);
            srv.Plan(Fault.Answer(407, null, null));
            UploadException p = Put(st);
            T.Check(p != null && p.Kind == UploadFault.Proxy && p.Message.Contains("computer account"), "407: the proxy wants a sign-in, told plainly");
            srv.Plan(Fault.Answer(500, "InternalError", null));
            UploadException s5 = Put(st);
            T.Check(s5 != null && s5.Kind == UploadFault.Server && s5.Message.Contains("HTTP 500 (InternalError)"), "500: the server");
            srv.Plan(Fault.Answer(400, "InvalidHeaderValue", null));
            UploadException bad = Put(st);
            T.Check(bad != null && bad.Kind == UploadFault.Other, "400: other, retried as before");
            T.Check(Put(st) == null, "after the faults the upload works");
        }

        static void ClockSkew(FaultBlobServer srv)
        {
            srv.ClockOffset = TimeSpan.FromMinutes(-30);
            try
            {
                AzureStore st = Store(srv);
                Session s = Demo(600);
                st.Put("sessions/clock.json.gz", new byte[] { 1 }, null);
                DeviceClock.FromStore(st, s);
                TimeSpan? off = DeviceClock.OffsetOf(s);
                T.Check(off.HasValue && Math.Abs(off.Value.TotalMinutes - 30) < 1, "clock: an upload measures the device 30 minutes ahead of the storage");
                Agent.NoteClock(st, s);
                T.Check(st.ClockOffset.HasValue && Math.Abs(st.ClockOffset.Value.TotalMinutes - 30) < 1, "clock: the store knows it for the text of a TLS failure");
            }
            finally { srv.ClockOffset = TimeSpan.Zero; }
        }

        // The system's proxy cannot reach the host; the WinHTTP proxy of the device can.
        static void Proxy(FaultBlobServer srv)
        {
            if (!srv.AnyHost) { T.Check(true, "proxy: the listener cannot answer for other hosts here"); return; }
            ListedProxy win = new ListedProxy("127.0.0.1:" + srv.Port, "<local>");
            Uri host = new Uri("http://contoso-blob.invalid/");
            List<string> log = new List<string>();
            ProxyChoice choice = new ProxyChoice(win, null, host, delegate (string m) { log.Add(m); });
            T.Eq(2, choice.Count, "proxy: the system's and the WinHTTP proxy");
            T.Check(choice.Describe().Contains("WinHTTP proxy of the device (127.0.0.1:" + srv.Port + ")"), "proxy: the start line names both: " + choice.Describe());
            ProxyChoice was = ProxyChoice.Active;
            ProxyChoice.Active = choice;
            try
            {
                AzureStore st = new AzureStore("http://contoso-blob.invalid/c?sv=2024-01-01&sp=cw&sig=abc");
                Agent a = new Agent(st, "proxied", T0);
                a.Proxies = choice;
                Session s = Demo(600);
                AgentOptions o = new AgentOptions();
                bool up = false;
                for (int i = 0; i < 40 && !up; i++) { s.Items[0].Percent = i; up = a.Cycle(s, T0.AddSeconds(20 * i), o, false); }
                T.Check(up, "proxy: the upload goes through the WinHTTP proxy after the system's way failed");
                T.Check(srv.Hosts.Contains("contoso-blob.invalid"), "proxy: the request reached the proxy for the storage host");
                T.Check(choice.Current == win, "proxy: the way that works is kept");
                T.Check(log.Exists(delegate (string m) { return m.Contains("trying the WinHTTP proxy"); }) && log.Exists(delegate (string m) { return m.Contains("Uploads work through the WinHTTP proxy"); }), "proxy: the switch is logged");
                srv.Plan(Fault.Answer(407, null, null));
                s.Items[0].Percent = 77;
                a.Cycle(s, T0.AddSeconds(2000), o, true);
                T.Eq(UploadFault.Proxy, a.Cadence.Fault, "proxy: a 407 through it is a proxy failure");
            }
            finally { ProxyChoice.Active = was; }

            ProxyChoice same = new ProxyChoice(win, new Uri("http://127.0.0.1:" + srv.Port + "/"), host, null);
            T.Eq(1, same.Count, "proxy: the WinHTTP proxy is not tried twice when the system's is the same");
            ProxyChoice none = new ProxyChoice(null, null, host, null);
            none.Failed(); none.Failed(); none.Failed();
            T.Check(none.Current == null, "proxy: without a WinHTTP proxy the system's stays");
        }

        static byte[] WinHttpBlob(int flags, string proxy, string bypass)
        {
            List<byte> b = new List<byte>();
            b.AddRange(BitConverter.GetBytes(0x28));
            b.AddRange(BitConverter.GetBytes(0));
            b.AddRange(BitConverter.GetBytes(flags));
            b.AddRange(BitConverter.GetBytes(proxy.Length));
            b.AddRange(Encoding.ASCII.GetBytes(proxy));
            b.AddRange(BitConverter.GetBytes(bypass.Length));
            b.AddRange(Encoding.ASCII.GetBytes(bypass));
            return b.ToArray();
        }

        static void WinHttp()
        {
            string by;
            T.Eq("proxy.contoso.com:8080", AgentProxy.ParseWinHttp(WinHttpBlob(3, "proxy.contoso.com:8080", "<local>;*.contoso.com"), out by), "WinHTTP: the proxy is read");
            T.Eq("<local>;*.contoso.com", by, "WinHTTP: and the bypass list");
            T.Check(AgentProxy.ParseWinHttp(new byte[] { 0x18, 0, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 }, out by) == null, "WinHTTP: direct access is no proxy");
            T.Check(AgentProxy.ParseWinHttp(null, out by) == null && AgentProxy.ParseWinHttp(new byte[5], out by) == null, "WinHTTP: nothing or too little is no proxy");
            byte[] bad = WinHttpBlob(3, "proxy:8080", "");
            bad[12] = 0xFF; bad[13] = 0xFF; bad[14] = 0xFF; bad[15] = 0x7F;
            T.Check(AgentProxy.ParseWinHttp(bad, out by) == null, "WinHTTP: a length past the end is refused");
            T.Eq("http://b:8443/", AgentProxy.ServerFor("http=a:80;https=b:8443", "https").ToString(), "WinHTTP: the https entry for https");
            T.Eq("http://a/", AgentProxy.ServerFor("http=a:80;https=b:8443", "http").ToString(), "WinHTTP: the http entry for http");
            T.Eq("http://p:3128/", AgentProxy.ServerFor("p:3128", "https").ToString(), "WinHTTP: one proxy for all");
            T.Check(AgentProxy.ServerFor("http://user:pw@p:3128", "https") == null, "WinHTTP: a proxy with a password in it is refused");
            T.Check(AgentProxy.ServerFor("http=a:80", "https") == null, "WinHTTP: no entry for https");
            ListedProxy l = new ListedProxy("p:3128", "<local>;*.contoso.com;10.*");
            T.Check(l.IsBypassed(new Uri("https://intranet/")), "bypass: <local> is a name without a dot");
            T.Check(l.IsBypassed(new Uri("https://files.contoso.com/")), "bypass: a wildcard");
            T.Check(l.IsBypassed(new Uri("https://10.1.2.3/")), "bypass: an address range");
            T.Check(!l.IsBypassed(new Uri("https://contosotrackvice.blob.core.windows.net/")), "bypass: the storage goes through the proxy");
            T.Eq("http://p:3128/", l.GetProxy(new Uri("https://contosotrackvice.blob.core.windows.net/c")).ToString(), "bypass: the proxy for the storage");
            T.Check(AgentProxy.Wildcard("*.Blob.Core.Windows.Net", "acct.blob.core.windows.net") && !AgentProxy.Wildcard("*.contoso.com", "contoso.com.evil"), "wildcard: case and ends");
        }

        sealed class StatusReceiver : IReceiverHttp
        {
            public int Status;
            public ReceiverReply Send(string method, string url, byte[] body, long maxBytes) { ReceiverReply r = new ReceiverReply(); r.Status = Status; return r; }
        }

        // The customer's own receiver: a refused token stops, a busy receiver is waited for, the texts are as before.
        static void Receiver()
        {
            StatusReceiver h = new StatusReceiver();
            ReceiverStore st = new ReceiverStore("https://tv.contoso.example/tv-contoso?tvr=1&sig=" + new string('U', 43), h);
            h.Status = 403;
            UploadException ex = Put(st);
            T.Check(ex != null && ex.Kind == UploadFault.Refused && ex.Message.Contains("refused the link (HTTP 403)"), "receiver: a refused token is refused");
            h.Status = 429;
            ex = Put(st);
            T.Check(ex != null && ex.Kind == UploadFault.Throttled && ex.RetryAfter == TimeSpan.FromSeconds(30) && ex.Message.Contains("is busy"), "receiver: busy is throttled, 30 s");
            h.Status = 502;
            ex = Put(st);
            T.Check(ex != null && ex.Kind == UploadFault.Server, "receiver: 502 is the server");
            Agent a = new Agent(st, "recv", T0);
            h.Status = 401;
            a.Cycle(Demo(600), T0, new AgentOptions(), false);
            T.Check(a.Cadence.Stopped && a.LastError.Contains("stops retrying"), "receiver: the agent stops and says so: " + a.LastError);
        }

        static void DiskFull()
        {
            string dir = Path.Combine(Path.GetTempPath(), "trackvice-full-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            Action<string, byte[]> was = FolderStore.WriteBytes;
            bool real = File.Exists("/dev/full");
            FolderStore.WriteBytes = delegate (string path, byte[] data)
            {
                File.WriteAllBytes(path, new byte[] { 1, 2 });
                if (real) { using (FileStream f = new FileStream("/dev/full", FileMode.Open, FileAccess.Write)) { f.Write(data, 0, data.Length); f.Write(new byte[70000], 0, 70000); f.Flush(); } }
                throw new IOException("There is not enough space on the disk.", unchecked((int)0x80070070));
            };
            try
            {
                FolderStore st = new FolderStore(dir);
                UploadException ex = Put(st);
                T.Check(ex != null && ex.Kind == UploadFault.Full && ex.Message.Contains("is full"), "disk full: the share is full, told plainly" + (real ? " (a real ENOSPC)" : ""));
                T.Check(Directory.GetFiles(dir, "*.tmp", SearchOption.AllDirectories).Length == 0, "disk full: no half file is left behind");
                Agent a = new Agent(st, "full", T0);
                Session s = Demo(600);
                a.Cycle(s, T0, new AgentOptions(), false);
                T.Eq(UploadFault.Full, a.Cadence.Fault, "disk full: the agent knows the kind");
                T.Check(!a.Outages.Open, "disk full: not a network outage");
                FolderStore.WriteBytes = was;
                bool up = false;
                for (int i = 1; i <= 200 && !up; i++) up = a.Cycle(s, T0.AddSeconds(2 * i), new AgentOptions(), false);
                T.Check(up, "disk full: uploads go on once there is space");
            }
            finally
            {
                FolderStore.WriteBytes = was;
                try { Directory.Delete(dir, true); } catch (Exception) { }
            }
        }

        static void Queue()
        {
            List<string> log = new List<string>();
            UploadQueue q = new UploadQueue(3, 100, delegate (string m) { log.Add(m); });
            q.Keep("a", new byte[10], null, T0);
            q.Keep("b", new byte[10], null, T0.AddSeconds(1));
            q.Keep("c", new byte[10], null, T0.AddSeconds(2));
            q.Keep("d", new byte[10], null, T0.AddSeconds(3));
            T.Eq("b,c,d", string.Join(",", q.Names.ToArray()), "queue: full by count, the oldest goes");
            T.Eq(1, q.Dropped, "queue: one dropped");
            T.Check(log.Exists(delegate (string m) { return m.Contains("a from 2026-12-12 09:00:00 UTC is dropped"); }), "queue: the drop is logged");
            q.Keep("b", new byte[20], null, T0.AddSeconds(4));
            T.Eq("c,d,b", string.Join(",", q.Names.ToArray()), "queue: a newer upload of a name takes the place of the older one");
            T.Eq(40L, q.Bytes, "queue: the bytes are counted");
            q.Keep("e", new byte[70], null, T0.AddSeconds(5));
            T.Check(q.Bytes <= 100 && q.Names.Contains("e") && !q.Names.Contains("c"), "queue: full by bytes, the oldest go");
            T.Check(!q.Keep("huge", new byte[101], null, T0), "queue: one larger than the queue is not kept");

            PlainFail st = new PlainFail();
            UploadQueue f = new UploadQueue(delegate (string m) { log.Add(m); });
            f.Keep("logs/1.zip", new byte[] { 1 }, null, T0);
            f.Keep("logs/2.zip", new byte[] { 2 }, null, T0);
            st.Fail = new UploadException(UploadFault.Network, "Could not reach x: no");
            T.Eq(0, f.Flush(st, 5), "queue: nothing goes while offline");
            T.Eq(2, f.Count, "queue: and nothing is lost");
            st.Fail = new UploadException(UploadFault.Refused, "refused");
            f.Flush(st, 5);
            T.Eq(1, f.Count, "queue: a refused one is dropped, the next waits");
            st.Fail = null;
            T.Eq(1, f.Flush(st, 5), "queue: the rest goes when the storage takes it");
            T.Eq(0, f.Count, "queue: empty");
            T.Check(UploadQueue.Worth(new UploadException(UploadFault.Throttled, "x")) && !UploadQueue.Worth(new UploadException(UploadFault.Refused, "x")) && !UploadQueue.Worth(new StoreException("The link does not allow TrackVice to write.")), "queue: kept only for failures that mend by themselves");
        }

        static void LogsWhileOffline()
        {
            PlainFail st = new PlainFail();
            List<string> log = new List<string>();
            bool online = false;
            LogUploads l = new LogUploads(st, AgentData.BlobName("q1"), delegate (Session x) { return new byte[] { 1, 2, 3 }; }, delegate (string m) { log.Add(m); });
            l.Queue = new UploadQueue(null);
            l.Online = delegate { return online; };
            Session s = Demo(600);
            st.Fail = new UploadException(UploadFault.Network, "Could not reach x: no network");
            l.Cycle(s, false, true, T0);
            T.Eq(1, l.Queue.Count, "logs: kept while offline");
            T.Check(log.Exists(delegate (string m) { return m.Contains("kept and sent when the storage can be reached again"); }), "logs: logged as kept");
            st.Fail = null;
            int puts = st.Puts;
            l.Cycle(s, false, false, T0.AddSeconds(40));
            T.Eq(puts, st.Puts, "logs: not sent before the session upload works again");
            online = true;
            l.Cycle(s, false, false, T0.AddSeconds(80));
            T.Eq(puts + 1, st.Puts, "logs: sent once online");
            T.Eq(0, l.Queue.Count, "logs: the queue is empty");

            LogUploads old = new LogUploads(st, AgentData.BlobName("q2"), delegate (Session x) { return new byte[] { 1 }; }, null);
            st.Fail = new UploadException(UploadFault.Network, "Could not reach x");
            T.Check(!old.Cycle(s, false, true, T0), "logs: without a queue a failure is dropped as before");
        }

        static void AlertsWhileOffline()
        {
            int tries = 0;
            bool down = true;
            AgentAlerts a = new AgentAlerts(null, "s1", DateTime.MinValue, delegate (Alert x)
            {
                tries++;
                if (down) throw new UploadException(UploadFault.Network, "Could not reach hooks.contoso.com: no network");
            }, null);
            Alert al = new Alert();
            al.Key = "k1";
            al.Title = "CONTOSO-PC01: Contoso App failed";
            a.Raise(al, T0);
            for (int m = 0; m < 60; m++) a.Cycle(new Session(), false, T0.AddMinutes(m));
            T.Check(tries >= 20, "alerts: tried on while offline: " + tries);
            T.Eq(1, a.PendingCount, "alerts: an hour offline does not use up the tries");
            down = false;
            a.Cycle(new Session(), false, T0.AddMinutes(62));
            T.Eq(1, a.SentCount, "alerts: sent when the network is back");

            AgentAlerts b = new AgentAlerts(null, "s2", DateTime.MinValue, delegate (Alert x) { throw new UploadException(UploadFault.Network, "Could not reach x"); }, null);
            for (int i = 0; i < AgentAlerts.MaxQueued + 5; i++)
            {
                Alert x = new Alert();
                x.Key = "k" + i;
                x.Title = "t" + i;
                b.Raise(x, T0);
            }
            T.Eq(AgentAlerts.MaxQueued, b.PendingCount, "alerts: the queue is bounded");
            T.Eq(5, b.Dropped, "alerts: the oldest are dropped");
            b.Cycle(new Session(), false, T0.AddHours(7));
            T.Eq(0, b.PendingCount, "alerts: after 6 hours offline they are given up");
        }

        static void ViewerClock()
        {
            DateTime store = T0;
            T.Eq(store.AddSeconds(-40), AgentData.LastUpload(store.AddSeconds(-40), store), "viewer: a device clock within 2 minutes is used as before");
            T.Eq(store, AgentData.LastUpload(store.AddMinutes(-20), store), "viewer: a device 20 minutes behind does not look silent");
            T.Eq(store, AgentData.LastUpload(store.AddHours(3), store), "viewer: a device ahead does not look alive after it stopped");
            T.Eq(store, AgentData.LastUpload(null, store), "viewer: no device time");
            T.Eq(store.AddHours(3), AgentData.LastUpload(store.AddHours(3), DateTime.MinValue), "viewer: no store time");
            StoreEntry e = new StoreEntry();
            e.Name = "sessions/skew.json.gz";
            e.ModifiedUtc = T0;
            e.Meta["computer"] = "CONTOSO-PC07";
            e.Meta["items"] = "5";
            e.Meta["active"] = "1";
            e.Meta["updated"] = T0.AddMinutes(-25).ToString("yyyy-MM-dd'T'HH:mm:ss'Z'");
            RemoteDeployment d = AgentData.ToDeployment(e, T0.AddMinutes(1));
            T.Check(d.StateText.IndexOf("No upload", StringComparison.Ordinal) < 0, "viewer: a device whose clock is 25 minutes behind is not silent: " + d.StateText);
        }

        static void Scripts()
        {
            string[] names = { "customer", "links", "share" };
            string[] scripts = { AgentScriptTemplate.Text, AgentScriptTemplate.Links, AgentScriptTemplate.Share };
            for (int i = 0; i < scripts.Length; i++)
            {
                string s = scripts[i].Replace("\r\n", "\n");
                int at = s.IndexOf("function Invoke-WithRetry");
                int end = s.IndexOf("\n}\n", at);
                string f = at >= 0 && end > at ? s.Substring(at, end - at) : "";
                string n = "Script " + names[i] + ": ";
                int nf = f.IndexOf("if ($status -eq 404) {"), refused = f.IndexOf("if ($status -eq 401 -or $status -eq 403) {"), last = f.IndexOf("if ($attempt -eq 5)");
                T.Check(nf > 0 && refused > nf && last > refused && f.IndexOf("It is not tried again", nf) < refused && f.IndexOf("It is not tried again", refused) < last, n + "a refused link (401, 403) or a missing file (404) is not tried again");
                T.Check(f.Contains("'Retry-After'") && f.Contains("if ($asked -gt 300)") && f.Contains("if ($asked -gt $delay)"), n + "a wait the storage asks for is kept, up to 5 minutes");
                T.Check(f.Contains("Get-Random -Minimum 0 -Maximum 5"), n + "the waits have jitter");
                // Constrained Language Mode: no new objects, no static .NET methods and no Add-Type in the retry.
                T.Check(f.Length > 0 && !f.Contains("New-Object") && !f.Contains("]::") && !f.Contains("Add-Type") && !f.Contains(".Invoke("), n + "the retry uses only cmdlets and properties");
                T.Check(f.Contains("try {\n                $status = [int]$_.Exception.Response.StatusCode"), n + "reading the answer is guarded, so a failure there only means the default wait");
            }
        }
    }
}
