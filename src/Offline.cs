namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.IO;
    using System.Net;
    using System.Net.Sockets;
    using System.Runtime.InteropServices;
    using System.Threading;

    // Whether a failed read failed because there is no connection (and not because of a sign-in, a permission, a missing
    // container or a storage account that is gone).
    public static class ConnectionLoss
    {
        const int MaxDepth = 8;
        static readonly string[] NotNetwork = { "trust relationship", "certificate", "ssl", "secure channel" };

        public static bool Is(Exception ex)
        {
            for (int depth = 0; ex != null && depth < MaxDepth; depth++, ex = ex.InnerException)
            {
                if (ex is System.Security.Authentication.AuthenticationException || ex is UnauthorizedAccessException) return false;
                if (ex is SocketException || ex is TimeoutException) return true;
                WebException w = ex as WebException;
                if (w != null)
                {
                    if (w.Status == WebExceptionStatus.ProtocolError) return false;
                    if (LostStatus(w.Status)) return !Gone(w.Message);
                    continue;
                }
                GraphException g = ex as GraphException;
                if (g != null && g.Status != 0) return false;
                UploadException u = ex as UploadException;
                if (u != null)
                {
                    if (u.Status != 0) return false;
                    if (u.Kind == UploadFault.Network) return !Gone(u.Message);
                }
                SetupException s = ex as SetupException;
                if (s != null && s.Status != 0) return false;
                COMException c = ex as COMException;
                if (c != null && (c.ErrorCode == unchecked((int)0x800706BA) || c.ErrorCode == unchecked((int)0x800706BF))) return true;
                if (ex is System.Management.ManagementException && Has(ex.Message, "RPC server is unavailable")) return true;
                // The stores and Graph keep only the text of a failed request: "Could not reach host: ...", made when no answer came.
                if (ex.Message != null && ex.Message.StartsWith("Could not reach ", StringComparison.OrdinalIgnoreCase))
                {
                    foreach (string n in NotNetwork) if (Has(ex.Message, n)) return false;
                    return !Gone(ex.Message);
                }
            }
            return false;
        }

        // True for a storage check that could not get an answer (StorageHealth.Unreachable). Gone is not a lost connection.
        public static bool IsUnreachable(StorageCheck c)
        {
            return c != null && c.Health == StorageHealth.Unreachable;
        }

        static bool LostStatus(WebExceptionStatus s)
        {
            switch (s)
            {
                case WebExceptionStatus.NameResolutionFailure:
                case WebExceptionStatus.ConnectFailure:
                case WebExceptionStatus.Timeout:
                case WebExceptionStatus.ProxyNameResolutionFailure:
                case WebExceptionStatus.ConnectionClosed:
                case WebExceptionStatus.ReceiveFailure:
                case WebExceptionStatus.SendFailure:
                case WebExceptionStatus.KeepAliveFailure:
                case WebExceptionStatus.Pending:
                    return true;
            }
            return false;
        }

        // A storage host DNS cannot find while the network works: the account is gone, which keeps its own message.
        static bool Gone(string message)
        {
            return StorageReach.Explain(message) != null;
        }

        static bool Has(string text, string part)
        {
            return text != null && text.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0;
        }
    }

    // The state of reading one place (or several, combined): when it last worked, whether the last try lost the connection.
    public sealed class ReadStatus
    {
        public readonly string Name;
        public DateTime LastGoodUtc = DateTime.MinValue, LastFailUtc = DateTime.MinValue;
        public bool Reading;
        bool offline;
        readonly List<ReadStatus> parts;
        public event EventHandler Changed;

        public ReadStatus(string name) { Name = name ?? ""; }

        ReadStatus(string name, List<ReadStatus> parts) { Name = name ?? ""; this.parts = parts; }

        public bool Offline
        {
            get
            {
                if (parts != null) { foreach (ReadStatus p in parts) if (p.Offline) return true; return false; }
                return offline;
            }
        }

        void Raise()
        {
            EventHandler h = Changed;
            if (h != null) h(this, EventArgs.Empty);
        }

        public void Begin()
        {
            if (Reading) return;
            Reading = true;
            Raise();
        }

        public void Good(DateTime nowUtc)
        {
            bool change = offline || Reading;
            LastGoodUtc = nowUtc;
            offline = false;
            Reading = false;
            if (change) Raise();
        }

        public void Failed(Exception ex, DateTime nowUtc)
        {
            bool now = ConnectionLoss.Is(ex);
            bool change = now != offline || Reading;
            LastFailUtc = nowUtc;
            offline = now;
            Reading = false;
            if (change) Raise();
        }

        // A live view over several sources. Offline when any part is.
        public static ReadStatus Combine(string name, IEnumerable<ReadStatus> parts)
        {
            List<ReadStatus> l = new List<ReadStatus>();
            if (parts != null) foreach (ReadStatus p in parts) if (p != null) l.Add(p);
            ReadStatus c = new ReadStatus(name, l);
            foreach (ReadStatus p in l) p.Changed += delegate { c.Raise(); };
            return c;
        }

        // The oldest last good read among the parts that are offline (or this one), MinValue when none.
        public DateTime OldestGoodUtc
        {
            get
            {
                if (parts == null) return LastGoodUtc;
                DateTime oldest = DateTime.MaxValue;
                foreach (ReadStatus p in parts) if (p.Offline && p.LastGoodUtc < oldest) oldest = p.LastGoodUtc;
                return oldest == DateTime.MaxValue ? DateTime.MinValue : oldest;
            }
        }

        // The names of the offline sources, each once.
        public List<string> OfflineNames()
        {
            List<string> l = new List<string>();
            if (parts == null) { if (offline) l.Add(Name); return l; }
            foreach (ReadStatus p in parts) if (p.Offline && !l.Contains(p.Name)) l.Add(p.Name);
            return l;
        }

        // How many sources this stands for (1 for a single one).
        public int PartCount
        {
            get { return parts == null ? 1 : parts.Count; }
        }
    }

    public static class OfflineText
    {
        public const string Retry = "Retry", Trying = "Trying again…";

        // "No connection – showing what was read at 10:42", or null when online.
        public static string Line(ReadStatus s, DateTime nowUtc, TimeZoneInfo tz)
        {
            if (s == null || !s.Offline) return null;
            if (tz == null) tz = TimeZoneInfo.Local;
            List<string> names = s.OfflineNames();
            string who = "No connection";
            // Named only when some sources are still reachable: with everything down, the line says it for all.
            if (s.PartCount > 1 && names.Count < s.PartCount)
            {
                if (names.Count == 1 && names[0].Length > 0) who += " to " + names[0];
                else if (names.Count > 1) who += " to " + names.Count + " customers";
            }
            DateTime good = s.OldestGoodUtc;
            if (good <= DateTime.MinValue) return who + " – nothing has been read yet.";
            DateTime local = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(good, DateTimeKind.Utc), tz);
            DateTime today = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc), tz);
            string hm = local.ToString("HH:mm", CultureInfo.InvariantCulture);
            if (local.Date == today.Date) return who + " – showing what was read at " + hm;
            return who + " – showing what was read on " + local.ToString("d MMM", CultureInfo.InvariantCulture) + " at " + hm;
        }
    }

    // At most one automatic retry per key in a time (the network watch asks before it reads again).
    public sealed class RetryGate
    {
        readonly TimeSpan every;
        readonly Dictionary<string, DateTime> last = new Dictionary<string, DateTime>();

        public RetryGate(TimeSpan every) { this.every = every; }

        public bool Allow(string key, DateTime nowUtc)
        {
            lock (last)
            {
                DateTime t;
                if (last.TryGetValue(key ?? "", out t) && nowUtc >= t && nowUtc - t < every) return false;
                last[key ?? ""] = nowUtc;
                return true;
            }
        }
    }

    public interface INetworkEvents { event EventHandler Up; }

    // Raises Back once, a little after the network comes back.
    public sealed class NetworkWatch : IDisposable
    {
        public static NetworkWatch Shared;
        public event EventHandler Back;
        readonly INetworkEvents events;
        readonly TimeSpan debounce;
        Timer timer;
        readonly object gate = new object();
        bool disposed;

        public NetworkWatch(INetworkEvents events, TimeSpan debounce)
        {
            this.events = events;
            this.debounce = debounce;
            if (events != null) events.Up += OnUp;
        }

        void OnUp(object sender, EventArgs e)
        {
            lock (gate)
            {
                if (disposed) return;
                if (timer != null) timer.Dispose();
                timer = new Timer(Fire, null, debounce, TimeSpan.FromMilliseconds(-1));
            }
        }

        void Fire(object state)
        {
            EventHandler h;
            lock (gate) { if (disposed) return; h = Back; }
            if (h != null) { try { h(this, EventArgs.Empty); } catch (Exception) { } }
        }

        public void Dispose()
        {
            lock (gate)
            {
                disposed = true;
                if (timer != null) timer.Dispose();
                timer = null;
            }
            if (events != null) events.Up -= OnUp;
        }

        sealed class Never : INetworkEvents { public event EventHandler Up { add { } remove { } } }

        // The system's own events: the network became available, or an address changed while a network is there.
        sealed class Real : INetworkEvents
        {
            public event EventHandler Up;
            readonly global::System.Net.NetworkInformation.NetworkAvailabilityChangedEventHandler avail;
            readonly global::System.Net.NetworkInformation.NetworkAddressChangedEventHandler addr;

            public Real()
            {
                avail = delegate (object s, global::System.Net.NetworkInformation.NetworkAvailabilityEventArgs e) { if (e.IsAvailable) Raise(); };
                addr = delegate (object s, EventArgs e)
                {
                    bool on = false;
                    try { on = global::System.Net.NetworkInformation.NetworkInterface.GetIsNetworkAvailable(); } catch (Exception) { }
                    if (on) Raise();
                };
                global::System.Net.NetworkInformation.NetworkChange.NetworkAvailabilityChanged += avail;
                global::System.Net.NetworkInformation.NetworkChange.NetworkAddressChanged += addr;
            }

            void Raise()
            {
                EventHandler h = Up;
                if (h != null) { try { h(this, EventArgs.Empty); } catch (Exception) { } }
            }
        }

        public static INetworkEvents System()
        {
            try { return new Real(); }
            catch (Exception) { return new Never(); }
        }
    }
}
