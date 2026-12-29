namespace TrackVice
{
    using System;
    using System.Globalization;

    // How eagerly the viewer reads storage, Intune and SCCM: Settings > Intune / cloud > Refresh, or the policy value
    // Refresh under HKLM\SOFTWARE\Policies\TrackVice (Automatic, Fast or BatterySaver).
    public enum RefreshMode
    {
        Automatic = 0,
        Fast = 1,
        Battery = 2,
    }

    // What is read: the device being watched, a device list (and the wall), or Overview.
    public enum RefreshKind
    {
        Watch,
        List,
        Overview,
    }

    public static class RefreshModes
    {
        public const string PrefName = "Refresh";
        public const string PolicyKey = UpdateGate.PolicyKey;
        public const string PolicyValue = "Refresh";
        public static readonly string[] Names = { "Automatic", "Fast", "Battery saver" };

        // A value as the setting or the policy writes it. Null when it is not one of them.
        public static RefreshMode? Parse(string v)
        {
            string s = (v ?? "").Trim().Replace(" ", "").ToLowerInvariant();
            switch (s)
            {
                case "automatic": case "auto": case "0": return RefreshMode.Automatic;
                case "fast": case "1": return RefreshMode.Fast;
                case "battery": case "batterysaver": case "saver": case "2": return RefreshMode.Battery;
                default: return null;
            }
        }

        public static string Text(RefreshMode m)
        {
            return m == RefreshMode.Fast ? "fast" : m == RefreshMode.Battery ? "battery saver" : "automatic";
        }

        // The policy wins over the user's own choice; with neither it is Automatic.
        public static RefreshMode Effective(IRegSource policy, string userValue, out bool byPolicy)
        {
            byPolicy = false;
            if (policy != null)
            {
                RegValue v = null;
                try { v = policy.Get(PolicyKey, PolicyValue); }
                catch (Exception) { v = null; }
                RefreshMode? p = ParsePolicy(v);
                if (p.HasValue) { byPolicy = true; return p.Value; }
            }
            return Parse(userValue) ?? RefreshMode.Automatic;
        }

        // The policy value, strictly: REG_SZ Automatic, Fast or BatterySaver (any case, no other words), or a DWORD
        // 0, 1 or 2. Anything else is no policy, so a stray value cannot pin the app to a mode nobody chose.
        public static RefreshMode? ParsePolicy(RegValue v)
        {
            if (v == null || v.Data == null || v.Data.Length > 32) return null;
            string d = v.Data.Trim();
            if (v.Kind == "REG_DWORD")
            {
                switch (d)
                {
                    case "0": return RefreshMode.Automatic;
                    case "1": return RefreshMode.Fast;
                    case "2": return RefreshMode.Battery;
                    default: return null;
                }
            }
            if (v.Kind != "REG_SZ") return null;
            if (string.Equals(d, "Automatic", StringComparison.OrdinalIgnoreCase)) return RefreshMode.Automatic;
            if (string.Equals(d, "Fast", StringComparison.OrdinalIgnoreCase)) return RefreshMode.Fast;
            if (string.Equals(d, "BatterySaver", StringComparison.OrdinalIgnoreCase)) return RefreshMode.Battery;
            return null;
        }

        // What the app uses: set at start and when the setting changes (Settings, its Reset, the policy read again).
        static RefreshMode current = RefreshMode.Automatic;

        public static RefreshMode Current
        {
            get { return current; }
            set
            {
                bool other = value != current;
                current = value;
                EventHandler h = Changed;
                if (other && h != null) h(null, EventArgs.Empty);
            }
        }

        // Raised on the thread that set Current when the mode changed: the timers in use take the new mode at once.
        public static event EventHandler Changed;
    }

    // When to read a source again. One per timer: it learns from what each read found (changed or not, failed,
    // throttled) and says how long to wait. It reads no clock of its own and takes its randomness from outside, so
    // the tests can follow it exactly.
    public sealed class RefreshCadence
    {
        public RefreshKind Kind;
        // Modes.Agent, Modes.Intune or Modes.Sccm. Another mode (this device, the demo) keeps its own interval.
        public string Source;
        public RefreshMode Mode;

        DateTime lastChangeUtc = DateTime.MinValue;
        DateTime throttledUntilUtc = DateTime.MinValue;
        int failures;
        string why;

        // Waits are kept within these, whatever the mode and the answers say.
        public static readonly TimeSpan Shortest = TimeSpan.FromSeconds(3);
        public static readonly TimeSpan Longest = TimeSpan.FromMinutes(10);
        // How long storage and SCCM are believed when they ask to wait: Retry-After of a day is not taken. Microsoft Graph is
        // believed for as long as it says, up to a day (RetryAfter.MaxGraph): asking sooner only makes its wait longer.
        public static readonly TimeSpan MaxRetryAfter = TimeSpan.FromMinutes(5);

        public RefreshCadence(RefreshKind kind, string source, RefreshMode mode)
        {
            Kind = kind;
            Source = source;
            Mode = mode;
        }

        // True when a batch from a feed brought something new.
        public static bool Changed(Batch b)
        {
            return b != null && (b.Replace != null || b.Obs.Count > 0);
        }

        string lastSession;

        // A read of the watched device. A whole new session that only differs in its upload time (a heartbeat of the
        // agent) is no change: the device is quiet.
        public void Read(Batch b, DateTime nowUtc)
        {
            bool changed = Changed(b);
            if (b != null && b.Replace != null)
            {
                string sig = AgentData.Signature(b.Replace);
                if (lastSession != null && sig == lastSession && b.Obs.Count == 0) changed = false;
                lastSession = sig;
            }
            Read(changed, nowUtc);
        }

        // A read that worked. changed: it found something new.
        public void Read(bool changed, DateTime nowUtc)
        {
            failures = 0;
            if (changed || lastChangeUtc == DateTime.MinValue) lastChangeUtc = nowUtc;
        }

        // A read that failed: the next waits grow, up to a few minutes.
        public void Failed(DateTime nowUtc)
        {
            if (failures < 10) failures++;
        }

        // The source asked to wait (HTTP 429 or 503 with Retry-After). A missing or odd value waits 30 seconds.
        public void Throttled(TimeSpan? retryAfter, DateTime nowUtc)
        {
            TimeSpan w = retryAfter.HasValue && retryAfter.Value > TimeSpan.Zero ? retryAfter.Value : TimeSpan.FromSeconds(30);
            TimeSpan most = Source == Modes.Intune ? RetryAfter.MaxGraph : MaxRetryAfter;
            if (w > most) w = most;
            DateTime until = nowUtc + w;
            if (until > throttledUntilUtc) throttledUntilUtc = until;
        }

        // The person asked to read now: a wait that was asked for does not hold the next reads back any more.
        public void Lift()
        {
            throttledUntilUtc = DateTime.MinValue;
        }

        public DateTime LastChangeUtc
        {
            get { return lastChangeUtc; }
        }

        // The wait before the next read, or null to pause: the window is hidden or minimised.
        // deploying: for a list or Overview, something in it is running.
        public TimeSpan? Next(DateTime nowUtc, bool visible, bool deploying, Random jitter)
        {
            if (!visible) { why = "paused while the window is hidden"; return null; }
            TimeSpan quiet = lastChangeUtc == DateTime.MinValue ? TimeSpan.Zero : nowUtc - lastChangeUtc;
            if (quiet < TimeSpan.Zero) quiet = TimeSpan.Zero;
            TimeSpan b = Base(Kind, Source, Mode, quiet, deploying, out why);
            if (failures > 0)
            {
                // 2, 4, 8 … times the usual wait after reads that failed in a row.
                double f = Math.Pow(2, Math.Min(failures, 6));
                b = TimeSpan.FromSeconds(Math.Min(b.TotalSeconds * f, TimeSpan.FromMinutes(5).TotalSeconds));
                why = "the last read failed";
            }
            // Up to a tenth either way, so many windows and PCs do not read at the same moment.
            if (jitter != null) b = TimeSpan.FromMilliseconds(b.TotalMilliseconds * (0.9 + 0.2 * jitter.NextDouble()));
            if (b < Shortest) b = Shortest;
            if (b > Longest) b = Longest;
            // A wait the source asked for may be longer than Longest: nothing is read before its end.
            if (throttledUntilUtc > nowUtc && throttledUntilUtc - nowUtc > b)
            {
                b = throttledUntilUtc - nowUtc;
                why = "the source asked TrackVice to wait";
            }
            return b;
        }

        // Why the last wait is what it is, for the status bar: "quiet for 3 min".
        public string Why
        {
            get { return why; }
        }

        // "every 5 s", "every 1 min", for the status bar.
        public static string Every(TimeSpan? t)
        {
            if (!t.HasValue) return "paused";
            int s = (int)Math.Round(t.Value.TotalSeconds);
            if (s < 90) return "every " + s.ToString(CultureInfo.InvariantCulture) + " s";
            return "every " + ((int)Math.Round(s / 60.0)).ToString(CultureInfo.InvariantCulture) + " min";
        }

        // The usual wait, before failures, throttling and jitter.
        public static TimeSpan Base(RefreshKind kind, string source, RefreshMode mode, TimeSpan quiet, bool deploying, out string why)
        {
            why = null;
            int s;
            if (kind == RefreshKind.Watch)
            {
                if (source == Modes.Intune)
                {
                    // Intune hears from the device every few minutes at best, and autopilotEvents changes slowly.
                    s = mode == RefreshMode.Battery ? 120 : 30;
                    if (mode == RefreshMode.Automatic && quiet >= TimeSpan.FromMinutes(10)) { s = 60; why = "no news from Intune for " + Txt.DurationShort(quiet); }
                }
                else if (source == Modes.Sccm)
                {
                    s = mode == RefreshMode.Fast ? 10 : mode == RefreshMode.Battery ? 60 : 15;
                    if (mode != RefreshMode.Fast) s = Step(s, quiet, mode == RefreshMode.Battery ? 120 : 60, ref why);
                }
                else
                {
                    // The agent uploads within seconds of a change: read every 5 s while it changes, less when it is quiet.
                    s = mode == RefreshMode.Battery ? 15 : 5;
                    if (mode != RefreshMode.Fast) s = Step(s, quiet, mode == RefreshMode.Battery ? 120 : 60, ref why);
                }
                return TimeSpan.FromSeconds(s);
            }
            int busy, idle;
            if (kind == RefreshKind.Overview)
            {
                busy = mode == RefreshMode.Fast ? 15 : mode == RefreshMode.Battery ? 60 : 30;
                idle = mode == RefreshMode.Fast ? 30 : mode == RefreshMode.Battery ? 300 : 120;
            }
            else if (source == Modes.Intune)
            {
                busy = mode == RefreshMode.Battery ? 120 : 60;
                idle = mode == RefreshMode.Fast ? 60 : mode == RefreshMode.Battery ? 300 : 120;
            }
            else if (source == Modes.Sccm)
            {
                busy = mode == RefreshMode.Battery ? 60 : 30;
                idle = mode == RefreshMode.Fast ? 30 : mode == RefreshMode.Battery ? 300 : 120;
            }
            else
            {
                busy = mode == RefreshMode.Battery ? 30 : 15;
                idle = mode == RefreshMode.Fast ? 15 : mode == RefreshMode.Battery ? 300 : 60;
            }
            if (!deploying && idle != busy) why = "nothing is deploying";
            return TimeSpan.FromSeconds(deploying ? busy : idle);
        }

        // Longer waits the longer nothing changed: the first wait for a minute, then 15, 30 and at most max seconds.
        static int Step(int first, TimeSpan quiet, int max, ref string why)
        {
            int s = first;
            if (quiet >= TimeSpan.FromMinutes(1)) s = Math.Max(s, 15);
            if (quiet >= TimeSpan.FromMinutes(3)) s = Math.Max(s, 30);
            if (quiet >= TimeSpan.FromMinutes(10)) s = Math.Max(s, max);
            if (s > first) why = "nothing changed for " + Txt.DurationShort(quiet);
            return s;
        }
    }

    // Says when a reply asks to wait: Retry-After in seconds or as an HTTP date, for HTTP 429 and 503.
    public static class RetryAfter
    {
        // The longest wait taken from Microsoft Graph and its sign-in service. The person can ask sooner with Refresh.
        public static readonly TimeSpan MaxGraph = TimeSpan.FromHours(24);

        // Null when the reply does not ask to wait. A value above MaxRetryAfter is cut to it.
        public static TimeSpan? Of(int status, string header, DateTime nowUtc)
        {
            return Of(status, header, nowUtc, RefreshCadence.MaxRetryAfter, 0);
        }

        // For Microsoft Graph: the time it names is kept. Without one the wait doubles with each such answer in a row (before:
        // how many came just before this one), up to 5 minutes.
        public static TimeSpan? ForGraph(int status, string header, DateTime nowUtc, int before)
        {
            return Of(status, header, nowUtc, MaxGraph, before);
        }

        static TimeSpan? Of(int status, string header, DateTime nowUtc, TimeSpan most, int before)
        {
            if (status != 429 && status != 503 && status != 504) return null;
            double usual = (status == 429 ? 30 : 10) * Math.Pow(2, Math.Max(0, Math.Min(before, 6)));
            TimeSpan w = TimeSpan.FromSeconds(Math.Min(usual, RefreshCadence.MaxRetryAfter.TotalSeconds));
            string h = (header ?? "").Trim();
            int secs;
            DateTime at;
            if (h.Length > 0 && h.Length <= 64)
            {
                if (int.TryParse(h, NumberStyles.None, CultureInfo.InvariantCulture, out secs)) w = TimeSpan.FromSeconds(secs);
                else if (DateTime.TryParseExact(h, "r", CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out at))
                    w = at > nowUtc ? at - nowUtc : TimeSpan.Zero;
            }
            if (w < TimeSpan.Zero) w = TimeSpan.Zero;
            if (w > most) w = most;
            return w;
        }
    }
}

namespace TrackVice
{
    using System;
    using System.Threading;

    // Runs work for items 0..count-1 on at most max threads, and returns when all are done. The first exception of a
    // work item is thrown after the others have finished.
    public static class Bounded
    {
        public static void Run(int count, int max, Action<int> work)
        {
            if (count <= 0) return;
            int workers = Math.Max(1, Math.Min(max, count));
            if (workers == 1)
            {
                for (int i = 0; i < count; i++) work(i);
                return;
            }
            int next = -1;
            Exception first = null;
            object gate = new object();
            Thread[] threads = new Thread[workers];
            for (int t = 0; t < workers; t++)
            {
                threads[t] = new Thread(delegate ()
                {
                    while (true)
                    {
                        int i = Interlocked.Increment(ref next);
                        if (i >= count) return;
                        try { work(i); }
                        catch (Exception ex) { lock (gate) if (first == null) first = ex; }
                    }
                });
                threads[t].IsBackground = true;
                threads[t].Start();
            }
            foreach (Thread th in threads) th.Join();
            if (first != null) throw new AggregateException(first);
        }
    }
}
