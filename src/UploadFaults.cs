namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.IO;
    using System.Net;

    // Why an upload failed, as far as the agent's retries go.
    public enum UploadFault
    {
        // Something else: retried as before.
        Other,
        // No network to the storage: no name, no connection, a reset, a timeout. Counted as an outage.
        Network,
        // The storage asks to wait: HTTP 429 or 503, often with Retry-After.
        Throttled,
        // The storage answered with an error of its own (500, 502, 504, 408).
        Server,
        // The storage refused the link: it expired, its access policy was removed, or it lacks the rights. Retrying does
        // not help until someone gives the device a new link, so the agent stops and only checks now and then.
        Refused,
        // A 403 without the error code of Azure Storage: a proxy or firewall on the way refused it, not the storage.
        Blocked,
        // The proxy wants a sign-in (HTTP 407).
        Proxy,
        // The TLS connection failed: a proxy that inspects TLS without its root on the device, or a clock far off.
        Tls,
        // The upload folder or share is full.
        Full,
    }

    // A failed upload with what the agent needs to decide when to try again. A StoreException, so every caller that
    // catches those goes on as before.
    public sealed class UploadException : StoreException
    {
        public readonly UploadFault Kind;
        public readonly int Status;
        public readonly string Code;
        // How long the storage asked to wait, already cut to a sensible length. Null when it did not ask.
        public readonly TimeSpan? RetryAfter;

        public UploadException(UploadFault kind, string message) : this(kind, message, 0, null, null) { }

        public UploadException(UploadFault kind, string message, int status, string code, TimeSpan? retryAfter) : base(message)
        {
            Kind = kind;
            Status = status;
            Code = code;
            RetryAfter = retryAfter;
        }
    }

    public static class UploadFaults
    {
        // The error codes of Azure Storage that mean the link itself is no good: expired, a removed or changed access
        // policy, a wrong signature, too few rights, a disabled account or a container that is gone.
        static readonly string[] RefusedCodes =
        {
            "AuthenticationFailed", "AuthorizationPermissionMismatch", "AuthorizationResourceTypeMismatch", "AuthorizationServiceMismatch",
            "AuthorizationProtocolMismatch", "AccountIsDisabled", "ContainerNotFound", "ContainerDisabled", "ContainerBeingDeleted", "InvalidAuthenticationInfo",
        };

        // AuthorizationFailure and AuthorizationSourceIPMismatch: the storage firewall refuses this network. That can change
        // when the device moves (home, office, VPN), so it is retried slowly, never stopped.
        static readonly string[] BlockedCodes = { "AuthorizationFailure", "AuthorizationSourceIPMismatch" };

        // The kind of an answer of Azure Storage. code: its x-ms-error-code header, or null.
        public static UploadFault OfStatus(int status, string code)
        {
            string c = (code ?? "").Trim();
            if (status == 407) return UploadFault.Proxy;
            if (status == 429 || status == 503) return UploadFault.Throttled;
            if (status == 401 || status == 403 || status == 404 || status == 409)
            {
                if (Array.IndexOf(BlockedCodes, c) >= 0) return UploadFault.Blocked;
                if (Array.IndexOf(RefusedCodes, c) >= 0) return UploadFault.Refused;
                // Azure Storage always says why. A 403 without a code came from something on the way.
                if (status == 403 && c.Length == 0) return UploadFault.Blocked;
                return UploadFault.Other;
            }
            if (status == 408 || status >= 500) return UploadFault.Server;
            return UploadFault.Other;
        }

        // The kind of a request that got no answer.
        public static UploadFault OfWebStatus(WebExceptionStatus s)
        {
            switch (s)
            {
                case WebExceptionStatus.TrustFailure:
                case WebExceptionStatus.SecureChannelFailure:
                    return UploadFault.Tls;
                case WebExceptionStatus.ProxyNameResolutionFailure:
                case WebExceptionStatus.NameResolutionFailure:
                case WebExceptionStatus.ConnectFailure:
                case WebExceptionStatus.ReceiveFailure:
                case WebExceptionStatus.SendFailure:
                case WebExceptionStatus.PipelineFailure:
                case WebExceptionStatus.ConnectionClosed:
                case WebExceptionStatus.KeepAliveFailure:
                case WebExceptionStatus.Timeout:
                    return UploadFault.Network;
                default:
                    return UploadFault.Other;
            }
        }

        // ERROR_HANDLE_DISK_FULL, ERROR_DISK_FULL and ERROR_DISK_QUOTA_EXCEEDED, as the HResult of an IOException.
        static readonly int[] FullResults = { unchecked((int)0x80070027), unchecked((int)0x80070070), unchecked((int)0x8007050F) };

        public static bool IsDiskFull(Exception ex)
        {
            for (Exception e = ex; e != null; e = e.InnerException)
            {
                if (!(e is IOException)) continue;
                if (Array.IndexOf(FullResults, e.HResult) >= 0) return true;
                string m = (e.Message ?? "").ToLowerInvariant();
                if (m.Contains("not enough space on the disk") || m.Contains("disk full") || m.Contains("no space left") || m.Contains("disk quota")) return true;
            }
            return false;
        }

        // The kind of any failure: what an UploadException says, else what the text tells. Stores from before 2.9 and
        // other code throw plain exceptions.
        public static UploadFault Of(Exception ex)
        {
            UploadException u = ex as UploadException;
            if (u != null) return u.Kind;
            if (IsDiskFull(ex)) return UploadFault.Full;
            if (ex != null && NetworkOutages.IsNetworkError(ex.Message)) return UploadFault.Network;
            return UploadFault.Other;
        }

        public static TimeSpan? RetryAfterOf(Exception ex)
        {
            UploadException u = ex as UploadException;
            return u == null ? null : u.RetryAfter;
        }

        // How long an answer asks to wait. An HTTP date in Retry-After is read against the Date header of the same
        // answer, not against this device's clock, so a device whose clock is off waits what the storage meant.
        public static TimeSpan? Wait(int status, string retryAfter, string dateHeader, DateTime nowUtc)
        {
            DateTime server;
            DateTime at = nowUtc;
            if (!string.IsNullOrEmpty(dateHeader) && dateHeader.Length <= 64
                && DateTime.TryParseExact(dateHeader.Trim(), "r", CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out server))
                at = DateTime.SpecifyKind(server, DateTimeKind.Utc);
            return TrackVice.RetryAfter.Of(status, retryAfter, at);
        }

        // The text for a refused link, with what to do.
        public static string RefusedText(string host, string code)
        {
            return "The storage account " + host + " refused the link (" + (string.IsNullOrEmpty(code) ? "HTTP 403" : code) + ") for uploads. The link has expired, its access policy was removed or changed, or it lacks Create and Write. "
                + "The agent stops retrying and checks once an hour. Give the devices a new upload link (TrackVice > Customers).";
        }

        public static string BlockedText(string host, int status, string code)
        {
            if (!string.IsNullOrEmpty(code))
                return "The storage firewall of " + host + " refuses this network (" + code + "). The agent tries again every few minutes, so it carries on when the device moves to an allowed network.";
            return "Something between this device and " + host + " refused the upload (HTTP " + status + " without an answer of Azure Storage): a proxy or firewall. Allow *.blob.core.windows.net for the device. The agent tries again every few minutes.";
        }

        public static string ThrottledText(string host, int status, string code)
        {
            return "The storage account " + host + " asks to wait (HTTP " + status + (string.IsNullOrEmpty(code) ? "" : " " + code) + "). The agent waits as long as it asks, then tries again.";
        }

        public static string ProxyText(string host)
        {
            return "The proxy asks for a sign-in (HTTP 407) for " + host + ". The agent runs as SYSTEM and signs in as the computer account. Allow the computer account on the proxy, or let *.blob.core.windows.net through without a sign-in.";
        }

        // clockOff: what the agent knows of the device clock (DeviceClock), or null.
        public static string TlsText(string host, string detail, TimeSpan? clockOff, DateTime nowUtc)
        {
            string why;
            if ((clockOff.HasValue && clockOff.Value.Duration() > TimeSpan.FromHours(1)) || nowUtc.Year < 2025)
                why = " The clock of this device is far off, so certificates cannot be checked. Check that the device can reach a time server.";
            else
                why = " If a proxy inspects TLS, its root certificate must be on the device, or *.blob.core.windows.net must pass without inspection.";
            return "The TLS connection to " + host + " failed: " + (detail ?? "no detail") + "." + why + " The agent tries again every few minutes.";
        }

        public static string FullText(string root, string detail)
        {
            return "The upload folder " + root + " is full: " + (detail ?? "no detail") + " The agent tries again every few minutes.";
        }
    }

    // What the agent does with a failed upload: when to try again. Pure: tested without a clock or a network.
    public static class UploadRetry
    {
        // A refused link is checked this often, so a link made valid again (an access policy put back) is used again.
        public const int RefusedProbeSeconds = 3600;

        // The seconds to wait after this many failures in a row, before jitter. retryAfter: what the storage asked.
        public static double Seconds(UploadFault kind, int failures, bool idle, TimeSpan? retryAfter)
        {
            switch (kind)
            {
                case UploadFault.Refused:
                    return RefusedProbeSeconds;
                case UploadFault.Throttled:
                    {
                        double asked = retryAfter.HasValue ? retryAfter.Value.TotalSeconds : 0;
                        return Math.Max(asked, UploadCadence.RetrySeconds(failures, idle));
                    }
                case UploadFault.Server:
                    {
                        double asked = retryAfter.HasValue ? retryAfter.Value.TotalSeconds : 0;
                        return Math.Max(asked, UploadCadence.RetrySeconds(failures, true));
                    }
                case UploadFault.Blocked:
                case UploadFault.Proxy:
                case UploadFault.Tls:
                case UploadFault.Full:
                    // 10, 20, 40 ... up to 5 minutes: a fix (a certificate that Intune puts on the device, a proxy rule,
                    // space freed on the share) is found within minutes, without a request every 30 seconds until then.
                    return UploadCadence.RetrySeconds(failures, true);
                default:
                    return UploadCadence.RetrySeconds(failures, idle);
            }
        }

        // The wait with jitter, so many devices that failed together do not come back at the same second. A wait the
        // storage asked for is the least: 0 to 20 % is added. Every other wait is 0 to 20 % shorter, never longer, so an
        // outage is still measured within the retry time.
        public static double Jittered(double seconds, bool asked, Random r)
        {
            if (r == null || seconds <= 0) return seconds;
            double f = r.NextDouble() * 0.2;
            return asked ? seconds * (1 + f) : seconds * (1 - f);
        }
    }

    // A small queue of uploads that could not be made, kept in memory and sent again when the storage can be reached.
    // Bounded by count and bytes: when it is full the oldest goes first, and a newer upload of the same name takes the
    // place of the older one. Only for files that are made once and are worth sending late (the logs); the session
    // itself is always sent whole and new, so it needs no queue.
    public sealed class UploadQueue
    {
        public const int DefaultMaxItems = 6;
        public const long DefaultMaxBytes = 96L * 1024 * 1024;

        sealed class Entry
        {
            public string Name;
            public byte[] Data;
            public Dictionary<string, string> Meta;
            public DateTime KeptUtc;
        }

        readonly List<Entry> items = new List<Entry>();
        readonly object gate = new object();
        public readonly int MaxItems;
        public readonly long MaxBytes;
        readonly Action<string> log;
        long bytes;
        public int Dropped, Sent;

        public UploadQueue(Action<string> log) : this(DefaultMaxItems, DefaultMaxBytes, log) { }

        public UploadQueue(int maxItems, long maxBytes, Action<string> log)
        {
            MaxItems = Math.Max(1, maxItems);
            MaxBytes = Math.Max(1, maxBytes);
            this.log = log ?? delegate (string s) { };
        }

        public int Count
        {
            get { lock (gate) return items.Count; }
        }

        public long Bytes
        {
            get { lock (gate) return bytes; }
        }

        public List<string> Names
        {
            get { lock (gate) { List<string> l = new List<string>(); foreach (Entry e in items) l.Add(e.Name); return l; } }
        }

        // Keeps a copy of an upload. False when it is larger than the whole queue may hold.
        public bool Keep(string name, byte[] data, Dictionary<string, string> meta, DateTime nowUtc)
        {
            if (string.IsNullOrEmpty(name) || data == null) return false;
            if (data.LongLength > MaxBytes)
            {
                log("Not kept for later: " + name + " is larger than the queue for uploads holds (" + (MaxBytes / (1024 * 1024)) + " MB).");
                return false;
            }
            lock (gate)
            {
                for (int i = items.Count - 1; i >= 0; i--)
                    if (items[i].Name == name) { bytes -= items[i].Data.LongLength; items.RemoveAt(i); }
                Entry e = new Entry();
                e.Name = name;
                e.Data = data;
                e.Meta = meta == null ? null : new Dictionary<string, string>(meta);
                e.KeptUtc = nowUtc;
                items.Add(e);
                bytes += data.LongLength;
                while (items.Count > MaxItems || bytes > MaxBytes)
                {
                    Entry old = items[0];
                    items.RemoveAt(0);
                    bytes -= old.Data.LongLength;
                    Dropped++;
                    log("The queue for uploads is full: " + old.Name + " from " + old.KeptUtc.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + " UTC is dropped.");
                }
            }
            return true;
        }

        // Sends the oldest first, at most max of them. Stops at the first failure and keeps that one, unless the link is
        // refused, which no retry mends: then that one is dropped. Never throws. Returns how many were sent.
        public int Flush(ISessionStore store, int max)
        {
            int sent = 0;
            for (int k = 0; k < max; k++)
            {
                Entry e;
                lock (gate)
                {
                    if (items.Count == 0) break;
                    e = items[0];
                }
                try { store.Put(e.Name, e.Data, e.Meta); }
                catch (Exception ex)
                {
                    if (UploadFaults.Of(ex) == UploadFault.Refused)
                    {
                        Remove(e);
                        Dropped++;
                        log("Dropped from the queue for uploads: " + e.Name + ". " + ex.Message);
                    }
                    break;
                }
                Remove(e);
                sent++;
                Sent++;
                log("Sent from the queue for uploads: " + e.Name + ", " + (e.Data.LongLength / 1024) + " KB, kept since " + e.KeptUtc.ToString("HH:mm:ss", CultureInfo.InvariantCulture) + " UTC.");
            }
            return sent;
        }

        // A newer upload of this name went up by itself: the older copy is not sent after it.
        public void Forget(string name)
        {
            lock (gate)
            {
                for (int i = items.Count - 1; i >= 0; i--)
                    if (items[i].Name == name) { bytes -= items[i].Data.LongLength; items.RemoveAt(i); }
            }
        }

        void Remove(Entry e)
        {
            lock (gate)
            {
                if (items.Remove(e)) bytes -= e.Data.LongLength;
            }
        }

        // Whether a failure is one to keep the upload for: one the network or the storage will mend by itself.
        public static bool Worth(Exception ex)
        {
            UploadFault k = UploadFaults.Of(ex);
            return k == UploadFault.Network || k == UploadFault.Throttled || k == UploadFault.Server || k == UploadFault.Tls || k == UploadFault.Proxy || k == UploadFault.Blocked;
        }
    }
}
