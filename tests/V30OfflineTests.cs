namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Net;
    using System.Net.Sockets;
    using System.Runtime.InteropServices;
    using System.Threading;

    public static class V30OfflineTests
    {
        sealed class Down : IWeb
        {
            public WebReply Send(WebCall c) { throw new WebException("down", WebExceptionStatus.ConnectFailure); }
        }

        sealed class Up : IWeb
        {
            public WebReply Send(WebCall c) { return new WebReply(); }
        }

        public static void Run()
        {
            Loss();
            Status();
            Text();
            Watch();
            Loader();
            Gate();
            Source();
        }

        sealed class Src : IOverviewSource
        {
            readonly string customer;
            public Src(string customer) { this.customer = customer; }
            public string Customer { get { return customer; } }
            public string Kind { get { return OverviewKinds.Agents; } }
            public int RefreshSeconds { get { return 60; } }
            public IRemoteCatalog Catalog { get { return null; } }
            public List<RemoteDeployment> Rows = new List<RemoteDeployment>();
            public Exception ListFault, LoadFault;
            public List<RemoteDeployment> List(DateTime sinceUtc)
            {
                if (ListFault != null) throw ListFault;
                return new List<RemoteDeployment>(Rows);
            }
            public Session Load(RemoteDeployment d)
            {
                if (LoadFault != null) throw LoadFault;
                Session s = new Session();
                s.Computer = d.Device;
                return s;
            }
        }

        static RemoteDeployment Row(string device, DateTime last)
        {
            RemoteDeployment d = new RemoteDeployment();
            d.Key = "sessions/" + device.ToLowerInvariant() + ".json.gz";
            d.Device = device;
            d.LastUtc = last;
            d.State = State.Installing;
            return d;
        }

        static void Loader()
        {
            DateTime now = new DateTime(2026, 12, 15, 10, 0, 0, DateTimeKind.Utc);
            Src a = new Src("Fabrikam"), b = new Src("Contoso");
            a.Rows.Add(Row("FAB-PC01", now.AddMinutes(-5)));
            b.Rows.Add(Row("CON-PC01", now.AddMinutes(-4)));
            OverviewLoader l = new OverviewLoader(new IOverviewSource[] { a, b });
            T.Check(l.StatusOf(a) != null && l.StatusOf(null) == null, "loader: status per source");
            OverviewSnapshot s1 = l.Read(now, true);
            T.Eq(2, s1.Devices.Count, "loader: two devices");
            T.Check(s1.Devices[0].S != null && s1.Devices[1].S != null, "loader: sessions read");
            T.Check(!l.All.Offline && s1.Offline.Count == 0, "loader: online after a good read");
            T.Eq(now, l.StatusOf(a).LastGoodUtc, "loader: good time");

            // One source loses the connection: its rows and session stay, the other updates.
            DateTime t2 = now.AddMinutes(2);
            a.ListFault = new StoreException("Could not reach fabrikam.blob.core.windows.net: Unable to connect");
            b.Rows[0] = Row("CON-PC01", t2);
            OverviewSnapshot s2 = l.Read(t2, true);
            T.Eq(2, s2.Devices.Count, "loader offline: rows kept");
            T.Check(l.StatusOf(a).Offline && !l.StatusOf(b).Offline, "loader offline: only Fabrikam");
            T.Eq(1, s2.Offline.Count, "loader offline: snapshot names it");
            T.Eq("Fabrikam", s2.Offline[0], "loader offline: name");
            T.Eq(now, s2.OldestGoodUtc, "loader offline: oldest good read");
            T.Eq(0, s2.Problems.Count, "loader offline: no extra problem text for a lost connection");
            T.Check(l.All.Offline, "loader offline: All is offline");
            T.Eq("No connection to Fabrikam – showing what was read at 10:00", OfflineText.Line(l.All, t2, TimeZoneInfo.Utc), "loader offline: line");

            // Other errors keep today's message and are not offline.
            a.ListFault = new StoreException("The link has expired.");
            OverviewSnapshot s3 = l.Read(now.AddMinutes(3), true);
            T.Check(!l.StatusOf(a).Offline, "loader: expired link is not offline");
            T.Eq(1, s3.Problems.Count, "loader: expired link keeps its message");
            T.Check(s3.Problems[0].Contains("The link has expired."), "loader: message text");
            T.Eq(2, s3.Devices.Count, "loader: rows kept on any list error");

            // Recovery.
            a.ListFault = null;
            OverviewSnapshot s4 = l.Read(now.AddMinutes(4), true);
            T.Check(!l.All.Offline && s4.Offline.Count == 0, "loader: good again");
            T.Eq(now.AddMinutes(4), l.StatusOf(a).LastGoodUtc, "loader: good time after recovery");

            // A session that cannot be loaded because of the connection keeps the old one; for another error it goes.
            Src c = new Src("Woodgrove");
            c.Rows.Add(Row("WG-PC01", now.AddMinutes(-5)));
            OverviewLoader l2 = new OverviewLoader(new IOverviewSource[] { c });
            OverviewSnapshot r1 = l2.Read(now, true);
            Session first = r1.Devices[0].S;
            T.Check(first != null, "session: read first");
            c.Rows[0] = Row("WG-PC01", now.AddMinutes(1));
            c.LoadFault = new WebException("x", WebExceptionStatus.Timeout);
            OverviewSnapshot r2 = l2.Read(now.AddMinutes(1), true);
            T.Check(ReferenceEquals(first, r2.Devices[0].S), "session: kept when the connection is lost");
            T.Check(l2.StatusOf(c).Offline, "session: source offline");
            c.Rows[0] = Row("WG-PC01", now.AddMinutes(2));
            c.LoadFault = new StoreException("The container does not exist.");
            OverviewSnapshot r3 = l2.Read(now.AddMinutes(2), true);
            T.Check(r3.Devices[0].S == null, "session: dropped for another error");
            T.Check(!l2.StatusOf(c).Offline, "session: not offline for another error");
            c.LoadFault = null;
            c.Rows[0] = Row("WG-PC01", now.AddMinutes(3));
            OverviewSnapshot r4 = l2.Read(now.AddMinutes(3), true);
            T.Check(r4.Devices[0].S != null && !l2.All.Offline, "session: back after recovery");

            // Never read, offline from the start.
            Src d = new Src("Adatum");
            d.ListFault = new SocketException();
            OverviewLoader l3 = new OverviewLoader(new IOverviewSource[] { d });
            OverviewSnapshot n1 = l3.Read(now, true);
            T.Eq(0, n1.Devices.Count, "never read: no rows");
            T.Eq("No connection – nothing has been read yet.", OfflineText.Line(l3.All, now, TimeZoneInfo.Utc), "never read: line");

            // Not due: no read, no change of status.
            Src e = new Src("Northwind");
            e.Rows.Add(Row("NW-PC01", now));
            OverviewLoader l4 = new OverviewLoader(new IOverviewSource[] { e });
            l4.Read(now, true);
            e.ListFault = new SocketException();
            l4.Read(now.AddSeconds(5), false);
            T.Check(!l4.All.Offline, "not due: the list is not read, so nothing fails");

            // Reading shows while a read runs.
            ReadStatus st = l4.StatusOf(e);
            bool sawReading = false;
            st.Changed += delegate { if (st.Reading) sawReading = true; };
            l4.Read(now.AddSeconds(10), true);
            T.Check(sawReading && !st.Reading && st.Offline, "reading: Begin then the result");
        }

        static string Text(string name)
        {
            return File.ReadAllText(Path.Combine("src", name));
        }

        static int Count(string text, string part)
        {
            int n = 0, i = 0;
            while ((i = text.IndexOf(part, i, StringComparison.Ordinal)) >= 0) { n++; i += part.Length; }
            return n;
        }

        // The window code is not run here (no WinForms): these read the source for the rules of the plan.
        static void Source()
        {
            string ui = Text("Ui.Offline.cs"), refresh = Text("Ui.Refresh.cs"), wall = Text("Ui.Wall.cs"), compact = Text("Ui.Compact.cs"), ov = Text("Overview.cs"), off = Text("Offline.cs");
            T.Check(ui.Contains("NetworkWatch.Shared.Back += Back") && ui.Contains("NetworkWatch.Shared.Back -= Back"), "source: Back is subscribed and unsubscribed");
            T.Check(ui.Contains("status.Changed += Changed") && ui.Contains("status.Changed -= Changed"), "source: status Changed is unsubscribed");
            T.Check(ui.Contains("bar.RetryClicked -= Clicked"), "source: Retry handler removed");
            T.Check(ui.Contains("offlineBinding.Dispose()"), "source: the window disposes its binding");
            T.Check(wall.Contains("offlineBinding.Dispose()") && Count(wall, "new OfflineBinding(") == 1, "source: wall binds once and disposes");
            T.Check(compact.Contains("offlineBinding.Dispose()") && Count(compact, "new OfflineBinding(") == 1, "source: compact binds once and disposes");
            T.Check(wall.Contains("ConnectionLoss.Is(err)"), "source: wall keeps its tiles and says a lost connection by the line");
            T.Check(Count(ui, "RunPoll(engine, false)") == 1 && ui.Contains("watchStatus.Offline && !busy"), "source: retry of the watched device only when offline and not busy");
            T.Check(refresh.Contains("NoteWatchRead(e, err)"), "source: a watch read sets the status");
            T.Check(refresh.Contains("snap.Offline.Count > 0)) overviewCadence.Failed"), "source: offline Overview keeps the failed backoff");
            T.Check(!refresh.Contains("Interval = 1000") && !ui.Contains("offlineTick.Interval = 100)"), "source: nothing polls faster while offline");
            T.Check(ov.Contains("ConnectionLoss.Is(w.Err)") && ov.Contains("w.O.S = old.S"), "source: a session lost to the connection keeps the old one");
            T.Check(ov.Contains("if (!ConnectionLoss.Is(f.ListErr)) AddProblem(snap, src, f.ListErr, false);") && ov.Contains("if (!ConnectionLoss.Is(f.RunsErr)) AddProblem(snap, src, f.RunsErr, true);"), "source: other errors keep their message");
            T.Check(off.Contains("\" – showing what was read at \""), "source: the line uses an en dash");
            T.Check(ui.Contains("AccessibleEvents.NameChange") && ui.Contains("\"Connection\""), "source: the bar is announced");
            T.Check(ui.Contains("Controls.GetChildIndex(chips) + 1"), "source: the bar sits above chips");
            T.Check(!ui.Contains("CustomerUi.Book.Current ="), "source: offline code never changes the customer in use");
        }

        static void Gate()
        {
            RetryGate g = new RetryGate(TimeSpan.FromSeconds(10));
            DateTime t = new DateTime(2026, 12, 15, 10, 0, 0, DateTimeKind.Utc);
            T.Check(g.Allow("a", t), "gate: first");
            T.Check(!g.Allow("a", t.AddSeconds(9)), "gate: too soon");
            T.Check(g.Allow("b", t.AddSeconds(9)), "gate: other key");
            T.Check(g.Allow("a", t.AddSeconds(10)), "gate: after the time");
        }

        static void Loss()
        {
            WebExceptionStatus[] lost = { WebExceptionStatus.NameResolutionFailure, WebExceptionStatus.ConnectFailure, WebExceptionStatus.Timeout,
                WebExceptionStatus.ProxyNameResolutionFailure, WebExceptionStatus.ConnectionClosed, WebExceptionStatus.ReceiveFailure,
                WebExceptionStatus.SendFailure, WebExceptionStatus.KeepAliveFailure, WebExceptionStatus.Pending };
            foreach (WebExceptionStatus s in lost) T.Check(ConnectionLoss.Is(new WebException("x", s)), "loss: " + s);
            T.Check(!ConnectionLoss.Is(new WebException("x", WebExceptionStatus.ProtocolError)), "loss: protocol error is an answer");
            T.Check(!ConnectionLoss.Is(new WebException("x", WebExceptionStatus.TrustFailure)), "loss: trust failure is not a lost connection");
            T.Check(!ConnectionLoss.Is(null), "loss: null");
            T.Check(ConnectionLoss.Is(new SocketException()), "loss: socket");
            T.Check(ConnectionLoss.Is(new IOException("x", new SocketException())), "loss: IO over socket");
            T.Check(!ConnectionLoss.Is(new IOException("disk full")), "loss: plain IO");
            T.Check(ConnectionLoss.Is(new Exception("a", new Exception("b", new IOException("c", new WebException("d", WebExceptionStatus.Timeout))))), "loss: three deep");
            Exception deep = new SocketException();
            for (int i = 0; i < 12; i++) deep = new Exception("w" + i, deep);
            T.Check(!ConnectionLoss.Is(deep), "loss: deeper than 8 is not followed");
            T.Check(ConnectionLoss.Is(new TimeoutException("SCCM")), "loss: timeout");
            T.Check(!ConnectionLoss.Is(new System.Security.Authentication.AuthenticationException("x")), "loss: authentication");
            T.Check(!ConnectionLoss.Is(new UnauthorizedAccessException()), "loss: unauthorized");
            T.Check(!ConnectionLoss.Is(new Exception("w", new UnauthorizedAccessException())), "loss: unauthorized inside");
            foreach (int st in new int[] { 401, 403, 404, 409, 429, 500, 503 })
                T.Check(!ConnectionLoss.Is(new GraphException("Graph said " + st, st)), "loss: Graph " + st);
            T.Check(!ConnectionLoss.Is(new GraphException("The sign-in has expired. Sign in again.")), "loss: Graph expired sign-in");
            T.Check(!ConnectionLoss.Is(new GraphException("Not signed in.")), "loss: Graph not signed in");
            T.Check(ConnectionLoss.Is(new GraphException("Could not reach graph.microsoft.com: The remote server could not be reached")), "loss: Graph could not reach");
            T.Check(!ConnectionLoss.Is(new GraphException("Could not reach graph.microsoft.com: The remote certificate is invalid (trust relationship)")), "loss: certificate is not a lost connection");
            T.Check(ConnectionLoss.Is(new IOException("w", new WebException("x", WebExceptionStatus.ConnectFailure))), "loss: wrapped web");
            T.Check(ConnectionLoss.Is(new StoreException("Could not reach contoso1.blob.core.windows.net: Unable to connect")), "loss: store could not reach");
            T.Check(!ConnectionLoss.Is(new StoreException("The container does not exist.")), "loss: store missing container");
            T.Check(!ConnectionLoss.Is(new StoreMissingException("not there")), "loss: store missing file");
            T.Check(ConnectionLoss.Is(new UploadException(UploadFault.Network, "Could not reach h: x")), "loss: upload network");
            T.Check(!ConnectionLoss.Is(new UploadException(UploadFault.Other, "Server said no", 403, "AuthorizationFailure", null)), "loss: upload 403");
            T.Check(!ConnectionLoss.Is(new UploadException(UploadFault.Throttled, "slow down", 429, null, null)), "loss: upload throttled");
            T.Check(ConnectionLoss.Is(new COMException("RPC", unchecked((int)0x800706BA))), "loss: COM rpc unavailable");
            T.Check(ConnectionLoss.Is(new COMException("RPC", unchecked((int)0x800706BF))), "loss: COM rpc failed");
            T.Check(!ConnectionLoss.Is(new COMException("Access", unchecked((int)0x80070005))), "loss: COM access denied");
            T.Check(ConnectionLoss.Is(new System.Management.ManagementException("The RPC server is unavailable.")), "loss: WMI rpc unavailable");
            T.Check(!ConnectionLoss.Is(new System.Management.ManagementException("Access denied")), "loss: WMI access denied");

            StorageCheck c = new StorageCheck();
            T.Check(!ConnectionLoss.IsUnreachable(c), "loss: storage not checked");
            c.Health = StorageHealth.Unreachable;
            T.Check(ConnectionLoss.IsUnreachable(c), "loss: storage unreachable");
            c.Health = StorageHealth.Gone;
            T.Check(!ConnectionLoss.IsUnreachable(c), "loss: storage gone");
            T.Check(!ConnectionLoss.IsUnreachable(null), "loss: storage null");

            // A storage name DNS cannot find: gone when the network works, a lost connection when it does not.
            IWeb before = StorageReach.ControlWeb;
            try
            {
                string msg = "Could not reach adatum2026.blob.core.windows.net: The remote name could not be resolved: 'adatum2026.blob.core.windows.net'";
                StorageReach.ControlWeb = new Up();
                StorageReach.Reset();
                T.Check(!ConnectionLoss.Is(new StoreException(msg)), "loss: gone storage account is not a lost connection");
                StorageReach.ControlWeb = new Down();
                StorageReach.Reset();
                T.Check(ConnectionLoss.Is(new StoreException(msg)), "loss: same name while the network is down is a lost connection");
            }
            finally { StorageReach.ControlWeb = before; StorageReach.Reset(); }
        }

        static void Status()
        {
            DateTime t = new DateTime(2026, 12, 15, 10, 42, 0, DateTimeKind.Utc);
            ReadStatus s = new ReadStatus("Contoso storage");
            int n = 0;
            s.Changed += delegate { n++; };
            T.Check(!s.Offline, "status: starts online");
            s.Good(t);
            T.Eq(0, n, "status: good from online raises nothing");
            s.Begin(); s.Begin();
            T.Eq(1, n, "status: begin raises once");
            T.Check(s.Reading, "status: reading");
            s.Failed(new WebException("x", WebExceptionStatus.ConnectFailure), t.AddMinutes(1));
            T.Check(s.Offline && !s.Reading, "status: offline after a lost connection");
            T.Eq(2, n, "status: failed raises once");
            T.Eq(t, s.LastGoodUtc, "status: last good kept");
            s.Failed(new WebException("x", WebExceptionStatus.Timeout), t.AddMinutes(2));
            T.Eq(2, n, "status: failing again while offline raises nothing");
            s.Failed(new GraphException("403", 403), t.AddMinutes(3));
            T.Check(!s.Offline, "status: a 403 is not offline");
            T.Eq(3, n, "status: change to online raises once");
            s.Failed(new TimeoutException(), t.AddMinutes(4));
            s.Good(t.AddMinutes(5));
            T.Check(!s.Offline, "status: good clears offline");
            T.Eq(t.AddMinutes(5), s.LastGoodUtc, "status: good time");

            ReadStatus a = new ReadStatus("Fabrikam"), b = new ReadStatus("Contoso");
            a.Good(t); b.Good(t.AddMinutes(10));
            ReadStatus all = ReadStatus.Combine("All", new ReadStatus[] { a, b, null });
            int m = 0;
            all.Changed += delegate { m++; };
            T.Check(!all.Offline, "combine: online");
            b.Failed(new SocketException(), t.AddMinutes(11));
            T.Check(all.Offline, "combine: any offline");
            T.Eq(1, m, "combine: raises when a part changes");
            T.Eq(t.AddMinutes(10), all.OldestGoodUtc, "combine: good time of the failed one");
            a.Failed(new SocketException(), t.AddMinutes(12));
            T.Eq(t, all.OldestGoodUtc, "combine: oldest good among the failed");
            T.Eq(2, all.OfflineNames().Count, "combine: names");
        }

        static void Text()
        {
            TimeZoneInfo tz = TimeZoneInfo.Utc;
            DateTime now = new DateTime(2026, 12, 15, 12, 0, 0, DateTimeKind.Utc);
            DateTime good = new DateTime(2026, 12, 15, 10, 42, 0, DateTimeKind.Utc);
            ReadStatus s = new ReadStatus("");
            T.Check(OfflineText.Line(s, now, tz) == null, "text: online is null");
            T.Check(OfflineText.Line(null, now, tz) == null, "text: null status");
            s.Failed(new SocketException(), now);
            T.Eq("No connection – nothing has been read yet.", OfflineText.Line(s, now, tz), "text: never read");
            s.Good(good);
            s.Failed(new SocketException(), now);
            T.Eq("No connection – showing what was read at 10:42", OfflineText.Line(s, now, tz), "text: today");
            T.Eq("No connection – showing what was read on 15 Dec at 10:42", OfflineText.Line(s, now.AddDays(1), tz), "text: other day");

            ReadStatus a = new ReadStatus("Fabrikam"), b = new ReadStatus("Contoso");
            a.Good(good); b.Good(good.AddMinutes(5));
            ReadStatus c = new ReadStatus("Adatum");
            c.Good(good.AddMinutes(9));
            ReadStatus all = ReadStatus.Combine("Overview", new ReadStatus[] { a, b, c });
            a.Failed(new SocketException(), now);
            T.Eq("No connection to Fabrikam – showing what was read at 10:42", OfflineText.Line(all, now, tz), "text: one source");
            b.Failed(new SocketException(), now);
            T.Eq("No connection to 2 customers – showing what was read at 10:42", OfflineText.Line(all, now, tz), "text: two sources");
            c.Failed(new SocketException(), now);
            T.Eq("No connection – showing what was read at 10:42", OfflineText.Line(all, now, tz), "text: every source");
            T.Eq("Retry", OfflineText.Retry, "text: retry");
        }

        sealed class Net : INetworkEvents
        {
            public event EventHandler Up;
            public void Raise() { EventHandler h = Up; if (h != null) h(this, EventArgs.Empty); }
        }

        static void Watch()
        {
            Net net = new Net();
            int backs = 0;
            using (NetworkWatch w = new NetworkWatch(net, TimeSpan.FromMilliseconds(150)))
            {
                w.Back += delegate { Interlocked.Increment(ref backs); };
                net.Raise(); Thread.Sleep(30); net.Raise(); Thread.Sleep(30); net.Raise();
                Thread.Sleep(600);
                T.Eq(1, backs, "watch: three ups in a burst give one Back");
                net.Raise();
                Thread.Sleep(600);
                T.Eq(2, backs, "watch: a later up gives another");
            }
            net.Raise();
            Thread.Sleep(300);
            T.Eq(2, backs, "watch: nothing after Dispose");
            INetworkEvents sys = null;
            try { sys = NetworkWatch.System(); } catch (Exception) { }
            T.Check(sys != null, "watch: System() never throws");
        }
    }
}
