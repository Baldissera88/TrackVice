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
            ReadStatus all = ReadStatus.Combine("Overview", new ReadStatus[] { a, b });
            a.Failed(new SocketException(), now);
            T.Eq("No connection to Fabrikam – showing what was read at 10:42", OfflineText.Line(all, now, tz), "text: one source");
            b.Failed(new SocketException(), now);
            T.Eq("No connection to 2 customers – showing what was read at 10:42", OfflineText.Line(all, now, tz), "text: two sources");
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
