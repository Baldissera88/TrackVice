namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Threading;

    // A source that reads one phone in steps: one request a step, so each part shows as soon as its answer is there and the
    // phone the person opened last does not wait behind a whole read of another.
    public interface IMobileSteps
    {
        // Sends the next request the detail still needs (its parts that are Reading) and puts the answer in. False when nothing
        // was left to send.
        bool Step(MobileDetail detail);
    }

    // What a source keeps about a read in steps between two requests (MobileDetail.Job). A new round, the person asking
    // again or the read after a wait, starts without what ended the round before (a lost connection, an unexpected error).
    internal interface IMobileRound
    {
        void NewRound();
    }

    // Which parts of a phone a read asks for.
    public static class MobileSteps
    {
        static void NewRound(MobileDetail d)
        {
            IMobileRound r = d.Job as IMobileRound;
            if (r != null) r.NewRound();
        }

        // all: every part (a first read, Refresh, or a detail that is old). Else only the parts that are not read: those that
        // waited for Microsoft Graph or failed. What was read stays in the detail until its new answer is there. False when
        // nothing is to ask.
        public static bool Begin(MobileDetail d, bool all, DateTime nowUtc)
        {
            if (d == null) return false;
            MobileParts ps = d.Parts;
            if (all)
            {
                d.ReadUtc = nowUtc;
                d.Diag.Clear();
                d.Problems.Clear();
                d.WaitUntilUtc = null;
                d.Job = null;
            }
            bool any = false;
            foreach (MobilePart p in ps.All)
            {
                if (!all && p.State == MobilePartState.Read) continue;
                any = true;
                if (!all && p.State == MobilePartState.Reading) continue;
                p.State = MobilePartState.Reading;
                p.WaitUntilUtc = null;
                p.Why = null;
                p.Retried = false;
            }
            // A policy that is read now may need its settings read.
            if (!all && any && ps.Settings.State == MobilePartState.Read) ps.Settings.State = MobilePartState.Reading;
            if (any) NewRound(d);
            return any;
        }

        // The one automatic read after Microsoft Graph's wait: only the parts that waited, and each of them once. False when no
        // part is left that may be read by itself.
        public static bool Again(MobileDetail d)
        {
            if (d == null) return false;
            bool any = false;
            foreach (MobilePart p in d.Parts.All)
            {
                if (p.State != MobilePartState.Waiting || p.Retried) continue;
                p.State = MobilePartState.Reading;
                p.Retried = true;
                any = true;
            }
            if (any && d.Parts.Settings.State == MobilePartState.Read)
            {
                d.Parts.Settings.State = MobilePartState.Reading;
                d.Parts.Settings.Retried = true;
            }
            if (any) NewRound(d);
            return any;
        }

        // The time the parts that may still be read by themselves wait until, or null when there is none.
        public static DateTime? AutoWait(MobileDetail d)
        {
            DateTime? t = null;
            if (d == null) return t;
            foreach (MobilePart p in d.Parts.All)
                if (p.State == MobilePartState.Waiting && !p.Retried && p.WaitUntilUtc.HasValue && (!t.HasValue || p.WaitUntilUtc.Value > t.Value)) t = p.WaitUntilUtc;
            return t;
        }

        // No part will be read by itself any more: the next read is the person's.
        public static void NoAuto(MobileDetail d)
        {
            foreach (MobilePart p in d.Parts.All) if (p.State == MobilePartState.Waiting) p.Retried = true;
        }

        // A part is still asked for (a read was begun and not ended, for example because the person opened another phone).
        public static bool Unfinished(MobileDetail d)
        {
            return d != null && d.Parts.Any(MobilePartState.Reading);
        }
    }

    // Reads the phones the person opens, for one sign-in, one request at a time. There is no read ahead: a phone is read
    // when it is opened or refreshed.
    //   - Each step is one request. After every step the detail so far is given out (a copy), so a part shows when it came.
    //   - The phone asked for last goes first. A phone whose read has not sent anything yet is dropped when a newer one is
    //     asked for; one that is half read goes on after the newest, one request at a time.
    //   - When Microsoft Graph asks to wait, the phone sleeps until the time Graph gave and then only its waiting parts are
    //     asked for again, once. A part told to wait a second time stays as it is until the person asks.
    //   - It keeps what it read (in memory only), so a later read asks only for what is missing or old.
    public sealed class MobileReader
    {
        // A wait of this long or longer is not waited for here: the part says until when and the person reads again.
        public static readonly TimeSpan MaxAutoWait = TimeSpan.FromMinutes(5);
        // What a request may take between Graph's answer and the look at its wait.
        static readonly TimeSpan WaitSlack = TimeSpan.FromSeconds(10);
        // At most this many phones sleep for a read after a wait: when Graph's wait ends they are not all read at once.
        public const int MaxSleeping = 3;
        // At most this many phones the person moved past are read on when they are half read. An older one stops where it is and
        // goes on when it is opened again.
        public const int MaxHalfRead = 1;

        // For tests.
        public Func<DateTime> Clock = delegate { return DateTime.UtcNow; };
        // True: no thread is started; the caller runs Step or Drain itself (tests, and the demo on the window thread).
        public bool Manual;
        // Held during every request. The read of the list takes it too, so one sign-in sends one request at a time.
        public readonly object Stream = new object();

        readonly IMobileSource source;
        readonly IMobileSteps steps;
        readonly object sync = new object();
        readonly Dictionary<string, MobileDetail> kept = new Dictionary<string, MobileDetail>(StringComparer.OrdinalIgnoreCase);
        readonly List<Job> jobs = new List<Job>();
        long seq;
        Thread thread;
        // The phone whose request is on its way.
        Job running;

        sealed class Job
        {
            public MobileDevice Device;
            public string Id;
            public long Seq;
            public MobileDetail Work, Last;
            public bool Begun, Sleeping, Cancelled;
            public DateTime DueUtc;
            public readonly List<Action<MobileDetail>> Progress = new List<Action<MobileDetail>>();
            public readonly List<Action<bool>> Done = new List<Action<bool>>();
        }

        public MobileReader(IMobileSource source)
        {
            this.source = source;
            MobileCache cache = source as MobileCache;
            steps = (cache != null ? cache.Inner : source) as IMobileSteps;
        }

        public IMobileSource Source { get { return source; } }

        // Reads a phone, or what is missing of it. progress gets the detail so far after every request (the first time at
        // once, before anything is sent); done gets true when the read ended and false when it was dropped for a newer phone.
        // Both are called on the reading thread (or, for a phone that needs nothing, on the calling one).
        public void Ask(MobileDevice device, bool refresh, Action<MobileDetail> progress, Action<bool> done)
        {
            if (device == null || string.IsNullOrEmpty(device.Id)) { if (done != null) done(false); return; }
            MobileDetail first = null;
            bool nothing = false;
            List<Action<bool>> dropped = new List<Action<bool>>();
            lock (sync)
            {
                DateTime now = Clock();
                Job job = jobs.Find(delegate (Job x) { return string.Equals(x.Id, device.Id, StringComparison.OrdinalIgnoreCase); });
                // The page was left while a request for this phone was on its way, and the phone is opened again before the
                // answer came: that read goes on, so two reads never work on the same phone.
                if (job == null && running != null && running.Cancelled && string.Equals(running.Id, device.Id, StringComparison.OrdinalIgnoreCase))
                {
                    job = running;
                    job.Cancelled = false;
                    jobs.Add(job);
                }
                if (job != null)
                {
                    // Already asked for: it goes first again, and this caller hears of it too.
                    job.Seq = ++seq;
                    first = job.Last;
                }
                else
                {
                    MobileDetail have;
                    kept.TryGetValue(device.Id, out have);
                    bool old = have == null || now - have.ReadUtc >= MobileCache.DetailAge;
                    // Never the same phone anew sooner than MinReread, so a held key cannot hammer Intune; what is missing is asked for.
                    bool all = old || (refresh && now - have.ReadUtc >= MobileCache.MinReread);
                    MobileDetail work = have ?? new MobileDetail();
                    // A source that reads a phone in one go gives its own object: it is never changed here.
                    if (steps == null && have != null) work = have.Copy();
                    work.Device = device;
                    // A part that failed a moment ago is not asked for again at once (a part that waits is: it sleeps for its time).
                    bool soon = !all && !MobileSteps.Unfinished(work) && !work.Parts.Any(MobilePartState.Waiting) && now - work.TriedUtc < MobileCache.MinReread;
                    if (soon || !MobileSteps.Begin(work, all, now))
                    {
                        nothing = true;
                        first = work.Copy();
                    }
                    else
                    {
                        kept[device.Id] = work;
                        job = new Job();
                        job.Device = device;
                        job.Id = device.Id;
                        job.Seq = ++seq;
                        job.Work = work;
                        job.Last = first = work.Copy();
                        // The person moved on: a phone whose read has sent nothing yet is not read behind their back.
                        jobs.Sort(delegate (Job a, Job b) { return a.Seq.CompareTo(b.Seq); });
                        int half = 0;
                        for (int i = jobs.Count - 1; i >= 0; i--)
                        {
                            if (jobs[i].Sleeping || (jobs[i].Begun && half++ < MaxHalfRead)) continue;
                            dropped.AddRange(jobs[i].Done);
                            jobs[i].Cancelled = true;
                            // Taken up again while its request is on its way, it must not tell those that were told already.
                            jobs[i].Done.Clear();
                            jobs[i].Progress.Clear();
                            jobs.RemoveAt(i);
                        }
                        jobs.Add(job);
                    }
                }
                if (!nothing)
                {
                    if (progress != null) job.Progress.Add(progress);
                    if (done != null) job.Done.Add(done);
                    Monitor.PulseAll(sync);
                }
            }
            foreach (Action<bool> a in dropped) a(false);
            if (progress != null && first != null) progress(first);
            if (nothing) { if (done != null) done(true); return; }
            EnsureThread();
        }

        // The person pressed Refresh this during a wait: a phone that sleeps for it is read at the next step. False when it does
        // not sleep.
        public bool TryNow(string id)
        {
            lock (sync)
            {
                Job job = jobs.Find(delegate (Job x) { return x.Sleeping && string.Equals(x.Id, id, StringComparison.OrdinalIgnoreCase); });
                if (job == null) return false;
                job.DueUtc = Clock();
                Monitor.PulseAll(sync);
                return true;
            }
        }

        // What is kept of a phone (a copy), or null.
        public MobileDetail Kept(string id)
        {
            lock (sync)
            {
                if (id == null) return null;
                Job job = jobs.Find(delegate (Job x) { return string.Equals(x.Id, id, StringComparison.OrdinalIgnoreCase); });
                if (job != null) return job.Last;
                MobileDetail d;
                if (!kept.TryGetValue(id, out d)) return null;
                try { return d.Copy(); }
                catch (Exception) { return null; }
            }
        }

        public int Waiting
        {
            get { lock (sync) return jobs.Count; }
        }

        // When the next phone that sleeps for Graph's wait is read again, or null.
        public DateTime? NextDueUtc
        {
            get
            {
                lock (sync)
                {
                    DateTime? t = null;
                    foreach (Job j in jobs) if (j.Sleeping && (!t.HasValue || j.DueUtc < t.Value)) t = j.DueUtc;
                    return t;
                }
            }
        }

        // The page is left: nothing is read on. What was read is kept; a phone that was half read is read on when it is opened.
        public void CancelAll()
        {
            lock (sync)
            {
                foreach (Job j in jobs) { j.Cancelled = true; j.Progress.Clear(); j.Done.Clear(); }
                jobs.Clear();
                Monitor.PulseAll(sync);
            }
        }

        // Sign-out and customer switch: everything goes.
        public void Clear()
        {
            lock (sync)
            {
                foreach (Job j in jobs) { j.Cancelled = true; j.Progress.Clear(); j.Done.Clear(); }
                jobs.Clear();
                kept.Clear();
                // A request that is on its way is not taken up again: its answer belongs to what was cleared.
                if (running != null) { running.Cancelled = true; running.Progress.Clear(); running.Done.Clear(); running = null; }
                Monitor.PulseAll(sync);
            }
        }

        // One request for the phone asked for last that is not asleep. False when there was nothing to do now.
        public bool Step()
        {
            Job j = null;
            List<Action<MobileDetail>> tell = new List<Action<MobileDetail>>();
            List<Action<bool>> ended = new List<Action<bool>>();
            MobileDetail shot = null;
            lock (sync)
            {
                DateTime now = Clock();
                // A phone whose wait is over is read again: only the parts that waited, once.
                for (int i = jobs.Count - 1; i >= 0; i--)
                {
                    Job s = jobs[i];
                    if (!s.Sleeping || s.DueUtc > now) continue;
                    s.Sleeping = false;
                    if (MobileSteps.Again(s.Work)) continue;
                    ended.AddRange(s.Done);
                    jobs.RemoveAt(i);
                }
                foreach (Job x in jobs) if (!x.Sleeping && (j == null || x.Seq > j.Seq)) j = x;
                if (j != null) j.Begun = true;
                running = j;
            }
            if (j == null)
            {
                foreach (Action<bool> a in ended) a(true);
                return ended.Count > 0;
            }
            bool more;
            lock (Stream) more = StepOf(j);
            lock (sync)
            {
                running = null;
                if (!j.Cancelled)
                {
                    if (!more)
                    {
                        DateTime now = Clock();
                        // Nothing more can be sent: a part that is still asked for would be asked for without end.
                        foreach (MobilePart p in j.Work.Parts.All) if (p.State == MobilePartState.Reading) p.State = MobilePartState.Failed;
                        DateTime? until = MobileSteps.AutoWait(j.Work);
                        if (until.HasValue && until.Value - now < MaxAutoWait - WaitSlack)
                        {
                            j.Sleeping = true;
                            j.DueUtc = until.Value < now ? now : until.Value;
                            TrimSleepers(j, ended);
                        }
                        else
                        {
                            MobileSteps.NoAuto(j.Work);
                            j.Work.TriedUtc = now;
                            ended.AddRange(j.Done);
                            jobs.Remove(j);
                        }
                    }
                    shot = j.Last = j.Work.Copy();
                    tell.AddRange(j.Progress);
                }
            }
            if (shot != null) foreach (Action<MobileDetail> a in tell) a(shot);
            foreach (Action<bool> a in ended) a(true);
            return true;
        }

        // Only the newest few phones sleep for a read after the wait. An older one ends as it is: its waiting parts say until
        // when, and it is read when the person opens it again.
        void TrimSleepers(Job newest, List<Action<bool>> ended)
        {
            List<Job> sleeping = jobs.FindAll(delegate (Job x) { return x.Sleeping; });
            sleeping.Sort(delegate (Job a, Job b) { return b.Seq.CompareTo(a.Seq); });
            for (int i = MaxSleeping; i < sleeping.Count; i++)
            {
                Job old = sleeping[i];
                if (old == newest) continue;
                MobileSteps.NoAuto(old.Work);
                old.Last = old.Work.Copy();
                MobileDetail last = old.Last;
                foreach (Action<MobileDetail> a in old.Progress) { Action<MobileDetail> call = a; ended.Add(delegate (bool ok) { call(last); }); }
                ended.AddRange(old.Done);
                jobs.Remove(old);
            }
        }

        bool StepOf(Job j)
        {
            try
            {
                // A step that left nothing to ask for ends the read at once, without a step that sends nothing.
                if (steps != null) return steps.Step(j.Work) && MobileSteps.Unfinished(j.Work);
                MobileDetail got = source.ReadDetail(j.Device);
                if (got == null) throw new InvalidOperationException("No answer.");
                MobileDetail mine = got.Copy();
                lock (sync)
                {
                    j.Work = mine;
                    if (!j.Cancelled) kept[j.Id] = mine;
                }
                return false;
            }
            catch (Exception ex)
            {
                foreach (MobilePart p in j.Work.Parts.All) if (p.State == MobilePartState.Reading) p.State = MobilePartState.Failed;
                j.Work.Problems.Add("The phone could not be read: " + (Txt.Clean(ex.Message, 200, false) ?? "an unexpected error."));
                return false;
            }
        }

        // Every step that can be done now, on the calling thread (tests and the demo).
        public void Drain()
        {
            for (int i = 0; i < 10000 && Step(); i++) { }
        }

        void EnsureThread()
        {
            if (Manual) return;
            lock (sync)
            {
                if (thread != null) { Monitor.PulseAll(sync); return; }
                thread = new Thread(Loop);
                thread.IsBackground = true;
                thread.Name = "TrackVice phone";
                thread.Start();
            }
        }

        void Loop()
        {
            while (true)
            {
                bool did;
                try { did = Step(); }
                catch (Exception) { did = false; }
                if (did) continue;
                lock (sync)
                {
                    if (jobs.Count == 0) { thread = null; return; }
                    DateTime now = Clock();
                    DateTime next = DateTime.MaxValue;
                    bool ready = false;
                    foreach (Job j in jobs)
                    {
                        if (!j.Sleeping || j.DueUtc <= now) { ready = true; break; }
                        if (j.DueUtc < next) next = j.DueUtc;
                    }
                    if (ready) continue;
                    double ms = Math.Max(50, Math.Min(1000, (next - now).TotalMilliseconds));
                    Monitor.Wait(sync, (int)ms);
                }
            }
        }
    }
}
