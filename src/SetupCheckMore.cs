namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Text;
    using System.Threading;
    using System.Threading.Tasks;

    // More lines of Check my setup: the tenant of the Intune sign-in, devices that stopped sending, the clocks of the
    // devices and of this PC, and Fix all. Each reads only.
    public static partial class SetupCheck
    {
        public const string Tenant = "tenant", Uploads = "uploads", DeviceClocks = "deviceclocks", PcClock = "pcclock";
        public const string DoSignInAgain = "signinagain", DoClock = "clock";
        // Opened by the button of the line about this PC's clock.
        public const string ClockSettings = "ms-settings:dateandtime";

        // A device that sends during a deployment is quiet for this long at most, or four of its beats when it says them.
        public static readonly TimeSpan SilentAfter = TimeSpan.FromMinutes(30);
        // Only devices heard from in the last days count for the upload and clock lines.
        public const int UploadDays = 7;
        // A device's upload time is set just before the upload, so it can only be behind the store's by the upload itself.
        public static readonly TimeSpan DeviceAhead = TimeSpan.FromMinutes(5), DeviceBehind = TimeSpan.FromMinutes(30);
        // Links signed on this PC start 15 minutes before its time; the short ones of the setup last an hour or two.
        public static readonly TimeSpan PcWarn = TimeSpan.FromMinutes(5), PcAhead = TimeSpan.FromMinutes(15), PcBehind = TimeSpan.FromMinutes(60);

        // ---------- the tenant of the Intune sign-in ----------

        // Whether the Intune sign-in is to this customer's tenant. kept: the tenant kept with the customer (an ID or a
        // domain); authority: the tenant the sign-in was asked for; signedTid: the tenant ID in its token; keptTid: the ID
        // of a kept domain, looked up, or null; scriptTenant: the tenant this PC added the customer's script in, or "";
        // other: another customer kept with the signed-in tenant, or null. Null when there is no sign-in.
        public static CheckLine TenantLine(string customer, string kept, string authority, string signedTid, string keptTid, string scriptTenant, string other)
        {
            if (signedTid == null && authority == null) return null;
            string k = (kept ?? "").Trim(), a = (authority ?? "").Trim(), now = (signedTid ?? "").Trim(), rec = (scriptTenant ?? "").Trim();
            const string title = "The tenant of the Intune sign-in";
            // The sign-in was asked for the customer's own tenant: Entra ID gives a token of that tenant only.
            if (k.Length > 0 && string.Equals(k, a, StringComparison.OrdinalIgnoreCase))
                return CheckLine.Make(Tenant, CheckLevel.Good, "Signed in to the customer's tenant", "The Intune sign-in is to " + k + ", the tenant kept for " + customer + ".", "", "");
            if (!GraphClient.IsGuid(now))
                return CheckLine.Make(Tenant, CheckLevel.Unknown, title, "TrackVice could not read which tenant the sign-in is to, so the Intune lines may be about another tenant. Sign in again.", "Sign in again", DoSignInAgain);
            string otherText = string.IsNullOrEmpty(other) ? "" : ", the tenant of " + other;
            if (k.Length > 0)
            {
                string id = GraphClient.IsGuid(k) ? k : keptTid;
                if (!GraphClient.IsGuid(id))
                    return CheckLine.Make(Tenant, CheckLevel.Unknown, title, "TrackVice could not look up the tenant ID of " + k + ", so it could not compare it with the sign-in (" + now + ").", "", "");
                if (!string.Equals(id.Trim(), now, StringComparison.OrdinalIgnoreCase))
                    return CheckLine.Make(Tenant, CheckLevel.Bad, "Signed in to another tenant", "The Intune sign-in is to the tenant " + now + otherText + ", but " + customer + " is kept with " + k + ". The Intune lines were not checked. Sign in again with an account of " + k + ".", "Sign in again", DoSignInAgain);
                return CheckLine.Make(Tenant, CheckLevel.Good, "Signed in to the customer's tenant", "The Intune sign-in is to " + k + ", the tenant kept for " + customer + ".", "", "");
            }
            if (GraphClient.IsGuid(rec) && !string.Equals(rec, now, StringComparison.OrdinalIgnoreCase))
                return CheckLine.Make(Tenant, CheckLevel.Bad, "Signed in to another tenant", "The Intune sign-in is to the tenant " + now + otherText + ", but this PC added the script of " + customer + " in the tenant " + rec + ". The Intune lines were not checked. Sign in again with an account of that tenant.", "Sign in again", DoSignInAgain);
            if (GraphClient.IsGuid(rec))
                return CheckLine.Make(Tenant, CheckLevel.Good, "Signed in to the customer's tenant", "The Intune sign-in is to " + now + ", the tenant this PC added the script of " + customer + " in.", "", "");
            return CheckLine.Make(Tenant, CheckLevel.Unknown, title, customer + " has no tenant kept, so TrackVice cannot tell whether the sign-in (" + now + otherText + ") is to the right one. Enter the tenant of " + customer + " in Customers.", "", "");
        }

        // True when the sign-in is surely to another tenant: the Intune lines are then not read with it.
        public static bool WrongTenant(CheckLine tenant)
        {
            return tenant != null && tenant.Level == CheckLevel.Bad;
        }

        // The tenant IDs of domains, as looked up this session. A lookup that failed is not kept.
        public static class TenantIds
        {
            static readonly Dictionary<string, string> kept = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            public static string Of(string domain, Func<string, string> lookup)
            {
                string d = (domain ?? "").Trim();
                if (d.Length == 0) return null;
                if (GraphClient.IsGuid(d)) return d;
                string v;
                lock (kept) if (kept.TryGetValue(d, out v)) return v;
                try { v = lookup == null ? null : lookup(d); }
                catch (Exception) { v = null; }
                if (!GraphClient.IsGuid(v)) return null;
                lock (kept) kept[d] = v;
                return v;
            }

            public static void Clear()
            {
                lock (kept) kept.Clear();
            }
        }

        // ---------- devices that stopped sending ----------

        // Devices heard from in the last days that stopped sending in the middle of a deployment: their last upload says
        // it was not idle and not ended, they did not say they were shutting down or removed, and nothing came for longer than they
        // wait between uploads. Their uploads may fail, or they were turned off. Null when no device says enough.
        public static CheckLine UploadsLine(List<StoreEntry> sessions, DateTime nowUtc)
        {
            if (sessions == null) return null;
            int told = 0;
            List<string> stuck = new List<string>();
            DateTime newest = DateTime.MinValue;
            foreach (StoreEntry e in Sessions(sessions))
            {
                if (e.ModifiedUtc <= DateTime.MinValue || (nowUtc - e.ModifiedUtc).TotalDays > UploadDays) continue;
                string idle;
                // Agents that do not say whether they are idle tell nothing here.
                if (!e.Meta.TryGetValue("idle", out idle) || (idle != "0" && idle != "1")) continue;
                told++;
                // Removed with /agent-remove (2.9 and newer say so in their last upload).
                if (idle == "1" || Meta(e, "ended") != null || Meta(e, OffTime.MetaKey) != null || Meta(e, AgentRemoval.Meta) != null) continue;
                if (nowUtc - e.ModifiedUtc <= Quiet(e)) continue;
                stuck.Add(Meta(e, "computer") ?? "A device");
                if (e.ModifiedUtc > newest) newest = e.ModifiedUtc;
            }
            if (told == 0) return null;
            if (stuck.Count == 0)
                return CheckLine.Make(Uploads, CheckLevel.Good, "No device stopped sending during a deployment", told + (told == 1 ? " device" : " devices") + " in the last " + UploadDays + " days.", "", "");
            string names = Names(stuck);
            return CheckLine.Make(Uploads, CheckLevel.Warn, stuck.Count + (stuck.Count == 1 ? " device stopped" : " devices stopped") + " sending during a deployment",
                names + ". Their last upload says the deployment was still running, and they did not say they were shutting down" + (stuck.Count == 1 ? "" : "; the latest came " + Ago(nowUtc - newest)) + ". Their uploads may fail (network, proxy or firewall), or they were turned off. On a device, TrackVice.exe /agent-check as administrator shows its last upload.",
                "Open the device list", DoList);
        }

        static TimeSpan Quiet(StoreEntry e)
        {
            int beat;
            string b = Meta(e, AgentCadence.MetaBeat);
            if (b != null && int.TryParse(b, NumberStyles.Integer, CultureInfo.InvariantCulture, out beat) && beat > 0 && beat < 7 * 24 * 3600)
            {
                TimeSpan four = TimeSpan.FromSeconds(4.0 * beat);
                if (four > SilentAfter) return four;
            }
            return SilentAfter;
        }

        static string Names(List<string> names)
        {
            List<string> l = new List<string>();
            for (int i = 0; i < names.Count && i < 3; i++) l.Add(names[i]);
            return string.Join(", ", l.ToArray()) + (names.Count > 3 ? " and " + (names.Count - 3) + " more" : "");
        }

        // ---------- clocks ----------

        // The clocks of the devices against the store's: a device puts its own time in each upload just before it sends
        // it, and the store keeps the time it got it. Null when no device of the last days put its time in.
        public static CheckLine DeviceClockLine(List<StoreEntry> sessions, DateTime nowUtc)
        {
            if (sessions == null) return null;
            int measured = 0;
            List<string> off = new List<string>();
            foreach (StoreEntry e in Sessions(sessions))
            {
                if (e.ModifiedUtc <= DateTime.MinValue || (nowUtc - e.ModifiedUtc).TotalDays > UploadDays) continue;
                DateTime? t = Time(Meta(e, "updated"));
                if (t == null) continue;
                measured++;
                TimeSpan d = t.Value - e.ModifiedUtc;
                if (d > DeviceAhead) off.Add((Meta(e, "computer") ?? "A device") + " " + Txt.DurationShort(d) + " ahead");
                else if (-d > DeviceBehind) off.Add((Meta(e, "computer") ?? "A device") + " " + Txt.DurationShort(-d) + " behind");
            }
            if (measured == 0) return null;
            if (off.Count == 0)
                return CheckLine.Make(DeviceClocks, CheckLevel.Good, "Device clocks are right", "None of the " + measured + (measured == 1 ? " device" : " devices") + " of the last " + UploadDays + " days is more than " + Txt.DurationShort(DeviceAhead) + " ahead or " + Txt.DurationShort(DeviceBehind) + " behind the storage's clock.", "", "");
            return CheckLine.Make(DeviceClocks, CheckLevel.Warn, off.Count + (off.Count == 1 ? " device has" : " devices have") + " a clock that is off",
                Names(off) + ", against the storage's clock. Azure checks upload links with its own clock, so uploads still work, but the times these devices report are off by that much, and an agent whose clock is past the end of its live view upload link stops writing the live view. Turn on Set time automatically on these devices, or check the time source in the task sequence.",
                "", "");
        }

        // This PC's clock against the clock of the services it read, ahead when positive. Null when not measured.
        public static CheckLine PcClockLine(TimeSpan? offset)
        {
            if (!offset.HasValue) return null;
            TimeSpan o = offset.Value, d = o.Duration();
            string by = Txt.DurationShort(d) + (o > TimeSpan.Zero ? " ahead" : " behind");
            if (d <= PcWarn)
                return CheckLine.Make(PcClock, CheckLevel.Good, "This PC's clock is right", "Within " + Txt.DurationShort(PcWarn) + " of the clock of Azure and Microsoft Graph. Links signed here work at once.", "", "");
            if (o > PcAhead)
                return CheckLine.Make(PcClock, CheckLevel.Bad, "This PC's clock is " + by, "Links TrackVice signs here start 15 minutes before this PC's time, which is still in the future for Azure: it refuses them (AuthenticationFailed) until that time comes. Set the time of this PC automatically, then make the links again.", "Date and time", DoClock);
            if (-o > PcBehind)
                return CheckLine.Make(PcClock, CheckLevel.Bad, "This PC's clock is " + by, "The short links TrackVice signs here for the setup (one or two hours) have ended for Azure before they are used, and new customer codes end that much early. Set the time of this PC automatically.", "Date and time", DoClock);
            return CheckLine.Make(PcClock, CheckLevel.Warn, "This PC's clock is " + by, "Links signed here still work, with less room: they fail when it is more than " + (o > TimeSpan.Zero ? Txt.DurationShort(PcAhead) + " ahead" : Txt.DurationShort(PcBehind) + " behind") + ". Set the time of this PC automatically.", "Date and time", DoClock);
        }

        // ---------- Fix all ----------

        // The lines whose fix is safe to run with the others after one question, in their order.
        public static List<CheckLine> SafeFixes(List<CheckLine> lines)
        {
            List<CheckLine> l = new List<CheckLine>();
            if (lines == null) return l;
            foreach (CheckLine x in lines)
                if (x != null && x.Safe && x.ActionId.Length > 0 && (x.Level == CheckLevel.Bad || x.Level == CheckLevel.Warn)) l.Add(x);
            return l;
        }

        public static string FixAllQuestion(List<CheckLine> fixes)
        {
            StringBuilder b = new StringBuilder();
            b.Append(fixes.Count == 1 ? "Fix this now?" : "Fix these " + fixes.Count + " things now?").Append("\n");
            foreach (CheckLine x in fixes) b.Append("\n- ").Append(x.Title).Append(": ").Append(x.Action);
            b.Append("\n\nThe other lines open a window or need your choice, so they are left as they are.");
            return b.ToString();
        }

        // What Fix all did, one sentence per fix.
        public static string FixAllResult(List<string> done, List<string> failed)
        {
            List<string> l = new List<string>();
            if (done.Count > 0) l.Add("Fixed: " + string.Join("; ", done.ToArray()) + ".");
            if (failed.Count > 0) l.Add("Not fixed: " + string.Join("; ", failed.ToArray()) + ".");
            return l.Count == 0 ? "Nothing was changed." : string.Join(" ", l.ToArray());
        }
    }

    // Runs the reads of Check my setup together. Each job catches its own errors; one that throws anyway is given back.
    public static class CheckWork
    {
        public static Exception[] Run(bool together, params Action[] jobs)
        {
            Exception[] errors = new Exception[jobs.Length];
            if (!together || jobs.Length < 2)
            {
                for (int i = 0; i < jobs.Length; i++) errors[i] = Try(jobs[i]);
                return errors;
            }
            Task[] tasks = new Task[jobs.Length];
            for (int i = 0; i < jobs.Length; i++)
            {
                int n = i;
                tasks[i] = Task.Factory.StartNew(delegate { errors[n] = Try(jobs[n]); }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
            }
            Task.WaitAll(tasks);
            return errors;
        }

        static Exception Try(Action a)
        {
            if (a == null) return null;
            try { a(); return null; }
            catch (Exception ex) { return ex; }
        }
    }

    // Passes every call on, and keeps the Date header of the quickest answer: how far this PC's clock is off.
    public sealed class ClockWatch : IWeb
    {
        readonly IWeb inner;
        readonly object gate = new object();
        TimeSpan best = TimeSpan.MaxValue;
        TimeSpan? offset;

        public ClockWatch(IWeb inner)
        {
            this.inner = inner;
        }

        public WebReply Send(WebCall c)
        {
            DateTime sent = DateTime.UtcNow;
            WebReply r = inner.Send(c);
            Saw(sent, DateTime.UtcNow, r == null ? null : r.Header("Date"));
            return r;
        }

        public void Saw(DateTime sentUtc, DateTime receivedUtc, string date)
        {
            TimeSpan? o = DeviceClock.Measure(sentUtc, receivedUtc, date);
            if (!o.HasValue) return;
            lock (gate)
            {
                if (receivedUtc - sentUtc >= best) return;
                best = receivedUtc - sentUtc;
                offset = o;
            }
        }

        // Ahead when positive; null when no answer had a Date header.
        public TimeSpan? Offset
        {
            get { lock (gate) return offset; }
        }
    }
}
