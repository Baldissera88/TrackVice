namespace TrackVice
{
    using System;
    using System.Collections.Generic;

    // Keeps what was read about phones, in memory only, for one customer and sign-in. The list is kept 5 minutes and a phone's
    // detail 10 minutes. Refresh reads again, but never the same list or phone sooner than 30 seconds after it was read, so
    // a held key cannot hammer Intune. Nothing goes to disk. Clear() forgets everything (sign-out, customer switch, exit).
    public sealed class MobileCache : IMobileSource
    {
        public static readonly TimeSpan ListAge = TimeSpan.FromMinutes(5);
        public static readonly TimeSpan DetailAge = TimeSpan.FromMinutes(10);
        public static readonly TimeSpan MinReread = TimeSpan.FromSeconds(30);

        // For tests.
        public Func<DateTime> Clock = delegate { return DateTime.UtcNow; };

        readonly IMobileSource inner;
        readonly object sync = new object();
        MobileList list;
        DateTime listAt;
        TimeSpan listTtl;
        readonly Dictionary<string, MobileDetail> details = new Dictionary<string, MobileDetail>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string, DateTime> detailAt = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string, TimeSpan> detailTtl = new Dictionary<string, TimeSpan>(StringComparer.OrdinalIgnoreCase);

        public MobileCache(IMobileSource source)
        {
            inner = source;
        }

        public MobileList ReadList()
        {
            return ReadList(false);
        }

        public MobileDetail ReadDetail(MobileDevice device)
        {
            return ReadDetail(device, false);
        }

        // refresh: the person asked to read again (F5, Refresh). The read itself is done outside the lock, so asking how old
        // something is never waits for Intune.
        public MobileList ReadList(bool refresh)
        {
            MobileList kept;
            lock (sync)
            {
                kept = list;
                if (list != null)
                {
                    TimeSpan age = Clock() - listAt;
                    if (age < MinReread || (!refresh && age < listTtl)) return list;
                }
            }
            MobileList l = inner.ReadList();
            lock (sync)
            {
                // A refusal or a throttle is not kept: the next ask tries again. What was kept before stays.
                if (l != null && !l.NoRole && !l.NeedsScope && !l.Throttled && (l.Devices.Count > 0 || l.Problems.Count == 0))
                {
                    list = l;
                    listAt = Clock();
                    listTtl = l.Partial ? MinReread : ListAge;
                }
                else if (kept != null && l != null && l.Throttled && l.Devices.Count == 0) return kept;
            }
            return l;
        }

        public MobileDetail ReadDetail(MobileDevice device, bool refresh)
        {
            if (device == null || string.IsNullOrEmpty(device.Id)) return inner.ReadDetail(device);
            lock (sync)
            {
                MobileDetail have;
                if (details.TryGetValue(device.Id, out have))
                {
                    TimeSpan age = Clock() - detailAt[device.Id];
                    if (age < MinReread || (!refresh && age < detailTtl[device.Id])) return have;
                }
            }
            MobileDetail d = inner.ReadDetail(device);
            if (d != null)
                lock (sync)
                {
                    details[device.Id] = d;
                    detailAt[device.Id] = Clock();
                    // A phone with a part that could not be read is read again at the next ask after the minimum.
                    detailTtl[device.Id] = d.Partial ? MinReread : DetailAge;
                }
            return d;
        }

        // How old the kept list is, or null when none is kept.
        public TimeSpan? AgeOfList()
        {
            lock (sync) return list == null ? (TimeSpan?)null : Clock() - listAt;
        }

        public TimeSpan? AgeOfDetail(string deviceId)
        {
            lock (sync)
            {
                DateTime at;
                return deviceId != null && detailAt.TryGetValue(deviceId, out at) ? Clock() - at : (TimeSpan?)null;
            }
        }

        public int DetailsKept
        {
            get { lock (sync) return details.Count; }
        }

        public void Clear()
        {
            lock (sync)
            {
                list = null;
                details.Clear();
                detailAt.Clear();
                detailTtl.Clear();
            }
            GraphMobileSource g = inner as GraphMobileSource;
            if (g != null) g.ForgetNames();
        }
    }
}
