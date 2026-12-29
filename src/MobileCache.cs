namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;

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
        // The last read of the list failed: what is kept is not given out as fresh.
        bool listFailed;
        readonly Dictionary<string, MobileDetail> details = new Dictionary<string, MobileDetail>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string, DateTime> detailAt = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string, TimeSpan> detailTtl = new Dictionary<string, TimeSpan>(StringComparer.OrdinalIgnoreCase);

        public MobileCache(IMobileSource source)
        {
            inner = source;
        }

        // What this keeps the answers of: the page reads one phone in steps from it (MobileReader).
        public IMobileSource Inner { get { return inner; } }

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
                    if (!listFailed && (age < MinReread || (!refresh && age < listTtl))) return list;
                }
            }
            MobileList l = inner.ReadList();
            lock (sync)
            {
                // A refusal or a throttle is not kept: the next ask tries again. What was kept before stays.
                bool failed = Failed(l);
                if (failed && !l.Throttled && l.WaitUntilUtc == DateTime.MinValue) l.WaitUntilUtc = Clock() + GraphMobileSource.ListRetry;
                listFailed = failed && !l.Throttled;
                if (failed && kept != null)
                {
                    if (l.Devices.Count == 0) return l.Throttled ? KeptWhileWaiting(kept, l) : KeptAfterFailure(kept, l);
                    // A later page failed: what was read replaces its old part, the older rest stays.
                    list = WithOlderRest(kept, l);
                    return l.Throttled ? KeptWhileWaiting(list, l) : KeptAfterFailure(list, l);
                }
                if (l != null && !l.NoRole && !l.NeedsScope && !l.Throttled && (l.Devices.Count > 0 || l.Problems.Count == 0))
                {
                    list = l;
                    listAt = Clock();
                    listTtl = l.Partial ? MinReread : ListAge;
                }
            }
            return l;
        }

        // The list did not come, or only a part of it, for a reason that may be over soon. Not a refusal (it has a card of its
        // own), and not a list that is cut at the page cap.
        static bool Failed(MobileList l)
        {
            if (l == null || l.NoRole || l.NeedsScope || l.NotForTenant) return false;
            return l.Throttled || (l.Problems.Count > 0 && (l.Devices.Count == 0 || l.WaitUntilUtc > DateTime.MinValue));
        }

        static MobileList WithOlderRest(MobileList kept, MobileList part)
        {
            MobileList r = new MobileList();
            HashSet<string> ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (MobileDevice d in part.Devices) if (d != null && ids.Add(d.Id ?? "")) r.Devices.Add(d);
            foreach (MobileDevice d in kept.Devices) if (d != null && ids.Add(d.Id ?? "")) r.Devices.Add(d);
            r.Problems.AddRange(kept.Problems);
            r.Partial = kept.Partial;
            r.ReadUtc = kept.ReadUtc;
            return r;
        }

        // The phones kept from before with one line over them, to be read again at WaitUntilUtc.
        static MobileList KeptAfterFailure(MobileList kept, MobileList failed)
        {
            MobileList r = new MobileList();
            r.Devices = kept.Devices;
            string why = failed.Problems[0];
            if (why.StartsWith(GraphMobileSource.ListFailedText, StringComparison.Ordinal)) why = why.Substring(GraphMobileSource.ListFailedText.Length);
            DateTime at = failed.WaitUntilUtc - GraphMobileSource.ListRetry;
            r.Problems.Add((failed.Devices.Count > 0 ? "Only a part could" : "Could not") + " be read again at " + at.ToLocalTime().ToString("HH:mm", CultureInfo.InvariantCulture) + ": " + why);
            r.Problems.AddRange(kept.Problems);
            r.Partial = kept.Partial;
            r.ReadUtc = kept.ReadUtc;
            r.WaitUntilUtc = failed.WaitUntilUtc;
            return r;
        }

        // The phones kept from before, said to be what Graph's wait left: the page then keeps them, shows the wait and reads
        // again when it is over. The kept list itself is not changed.
        static MobileList KeptWhileWaiting(MobileList kept, MobileList throttled)
        {
            MobileList r = new MobileList();
            r.Devices = kept.Devices;
            r.Problems = new List<string>(kept.Problems);
            foreach (string p in throttled.Problems) if (!r.Problems.Contains(p)) r.Problems.Add(p);
            r.Throttled = true;
            r.WaitStatus = throttled.WaitStatus;
            r.WaitUntilUtc = throttled.WaitUntilUtc;
            r.Partial = kept.Partial;
            r.ReadUtc = kept.ReadUtc;
            return r;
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
                    // A phone read while Graph asked to wait may be read again as soon as the person asks (the automatic second read).
                    bool again = refresh && MobileLoader.SaysWait(have);
                    if ((age < MinReread && !again) || (!refresh && age < detailTtl[device.Id])) return have;
                }
            }
            MobileDetail d = inner.ReadDetail(device);
            if (d != null)
                lock (sync)
                {
                    // Graph asked to wait and nothing came back: what was read before stays, and is not replaced by a phone
                    // with every part "not read".
                    // The answer says until when, so nobody asks for it again before that.
                    MobileDetail before;
                    if (OnlyWait(d) && details.TryGetValue(device.Id, out before)) return BeforeWait(before, d);
                    details[device.Id] = d;
                    detailAt[device.Id] = Clock();
                    // A phone with a part that could not be read is read again at the next ask after the minimum.
                    detailTtl[device.Id] = d.Partial ? MinReread : DetailAge;
                }
            return d;
        }

        // A phone read that brought nothing but the request of Microsoft Graph to wait.
        static bool OnlyWait(MobileDetail d)
        {
            return d.Apps.Count == 0 && d.Profiles.Count == 0 && d.Compliance.Count == 0 && MobileLoader.SaysWait(d);
        }

        static MobileDetail BeforeWait(MobileDetail before, MobileDetail waits)
        {
            MobileDetail r = new MobileDetail();
            r.Device = before.Device;
            r.Apps.AddRange(before.Apps);
            r.Profiles.AddRange(before.Profiles);
            r.Compliance.AddRange(before.Compliance);
            r.Problems.AddRange(before.Problems);
            r.Diag.AddRange(waits.Diag);
            r.EnrollmentProfile = before.EnrollmentProfile;
            r.ReadUtc = before.ReadUtc;
            r.WaitUntilUtc = waits.WaitUntilUtc;
            return r;
        }

        // True when a detail of the phone is kept and still young enough that a read would not go to Graph.
        public bool IsFresh(string deviceId)
        {
            lock (sync)
            {
                DateTime at;
                TimeSpan ttl;
                if (deviceId == null || !detailAt.TryGetValue(deviceId, out at) || !detailTtl.TryGetValue(deviceId, out ttl)) return false;
                return Clock() - at < ttl;
            }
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
                listFailed = false;
                details.Clear();
                detailAt.Clear();
                detailTtl.Clear();
            }
            GraphMobileSource g = inner as GraphMobileSource;
            if (g != null) g.ForgetNames();
        }
    }
}
