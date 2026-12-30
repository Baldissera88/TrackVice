namespace TrackVice
{
    using System;
    using System.Globalization;

    public sealed class LifetimeDecision
    {
        public bool Remove;
        public string Reason;

        public LifetimeDecision(bool remove, string reason)
        {
            Remove = remove;
            Reason = reason;
        }
    }

    // Decides when the installed agent removes itself: KeepHours after the deployment is done, not while a
    // pre-provisioned device waits for its user, and in any case MaxDays after it was installed.
    public sealed class AgentLifetime
    {
        public const int DefaultKeepHours = 48;
        public const int DefaultMaxDays = 30;

        public int KeepHours = DefaultKeepHours;
        public int MaxDays = DefaultMaxDays;
        public DateTime InstalledUtc;
        // When the deployment was found done, and how many items it had then. Saved, so a new start of the agent keeps them.
        public DateTime? DoneUtc;
        public int DoneItems;
        public bool Waiting;
        public Action<string> Log;
        public Action Save;

        public AgentLifetime(DateTime installedUtc, int keepHours, int maxDays)
        {
            InstalledUtc = installedUtc;
            // The values come from the command line or the registry: a huge one would overflow the date it is added to.
            KeepHours = keepHours > 0 ? Math.Min(keepHours, CustomerCode.MaxHours) : DefaultKeepHours;
            MaxDays = maxDays > 0 ? Math.Min(maxDays, CustomerCode.MaxDaysLimit) : DefaultMaxDays;
        }

        // Reads the saved values. An agent installed by an older version has no MaxDays and gets the default.
        public static AgentLifetime FromSettings(Func<string, string> reg, DateTime installedUtc)
        {
            AgentLifetime l = new AgentLifetime(installedUtc, Int(reg("KeepHours")), Int(reg("MaxDays")));
            DateTime t;
            if (DateTime.TryParse(reg("DoneUtc"), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out t))
            {
                l.DoneUtc = t;
                l.DoneItems = Int(reg("DoneItems"));
            }
            return l;
        }

        static int Int(string s)
        {
            int n;
            return int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out n) && n > 0 ? n : 0;
        }

        // The agent's registry value with the time of its last cycle, written every few minutes.
        public const string SeenValue = "SeenUtc";
        public const long SeenEveryMs = 5 * 60000L;
        // An agent that ran for less than this before the clock was set has seen no real time pass.
        public static readonly TimeSpan NewAgent = TimeSpan.FromHours(24);

        // The clock was set by this much (ClockJump): no time passed, so the times the agent counts from move with it.
        public void Moved(TimeSpan by)
        {
            InstalledUtc = Agent.Shift(InstalledUtc, by);
            if (DoneUtc.HasValue) DoneUtc = Agent.Shift(DoneUtc.Value, by);
        }

        // How far the clock was set while the agent did not run, as far as that can be known. Back: the last cycle is in
        // the future by more than a day. Forward: an agent that had run for less than a day and has no finished
        // deployment finds its longest stay over at the next start: a device from the shelf whose clock was set during a
        // restart of the setup, not one that was followed for 30 days. Zero for everything else, and for agents before
        // 3.1.6, which did not write the time of their last cycle.
        public static TimeSpan RestartJump(DateTime startedUtc, DateTime? seenUtc, DateTime? doneUtc, DateTime nowUtc, string maxDays)
        {
            if (!seenUtc.HasValue) return TimeSpan.Zero;
            if (seenUtc.Value - nowUtc > TimeSpan.FromDays(1)) return nowUtc - seenUtc.Value;
            int days = Int(maxDays);
            days = days > 0 ? Math.Min(days, CustomerCode.MaxDaysLimit) : DefaultMaxDays;
            bool fresh = seenUtc.Value >= startedUtc && seenUtc.Value - startedUtc < NewAgent;
            if (!doneUtc.HasValue && fresh && nowUtc >= startedUtc.AddDays(days)) return nowUtc - seenUtc.Value;
            return TimeSpan.Zero;
        }

        public DateTime LimitUtc
        {
            get { return InstalledUtc.AddDays(MaxDays); }
        }

        // When the agent removes itself if nothing new starts.
        public DateTime UntilUtc
        {
            get
            {
                if (!DoneUtc.HasValue) return LimitUtc;
                DateTime u = DoneUtc.Value.AddHours(KeepHours);
                return u < LimitUtc ? u : LimitUtc;
            }
        }

        // idle is the agent's own idle: nothing running and nothing new for a while.
        public LifetimeDecision Check(Session s, bool idle, DateTime nowUtc)
        {
            if (nowUtc >= LimitUtc)
                return new LifetimeDecision(true, "Installed " + MaxDays + " days ago, the longest the agent stays. Removing the agent.");

            DateTime from;
            DateTime? to;
            bool boxed = AutopilotFlow.Boxed(s, nowUtc, out from, out to);
            bool waiting = boxed && !to.HasValue;
            if (waiting != Waiting)
            {
                Waiting = waiting;
                Write(waiting ? "The technician phase is finished and the device was resealed. Waiting for the user phase." : "The wait for the user phase is over.");
            }

            if (DoneUtc.HasValue)
            {
                string why = null;
                if (s.CountActive > 0) why = "something is running";
                else if (s.Items.Count > DoneItems) why = (s.Items.Count - DoneItems) + " new items";
                else if (boxed && to.HasValue && to.Value > DoneUtc.Value) why = "the user phase started";
                if (why != null)
                {
                    DoneUtc = null;
                    DoneItems = 0;
                    Write("Something new started after the deployment was done: " + why + ". Counting again when it is done.");
                    Saved();
                }
            }

            if (waiting) return new LifetimeDecision(false, "Waiting for the user phase.");

            if (!DoneUtc.HasValue && idle && s.Items.Count > 0 && s.CountActive == 0)
            {
                DoneUtc = nowUtc;
                DoneItems = s.Items.Count;
                Write("Deployment done, " + s.Items.Count + " items, " + s.Count(State.Failed) + " failed.");
                Write("Counting " + KeepHours + " hours from " + U(nowUtc) + ". The agent removes itself at " + U(UntilUtc) + " unless something new starts.");
                Saved();
            }

            if (!DoneUtc.HasValue) return new LifetimeDecision(false, "The deployment is not done.");
            // Only when nothing has changed for a while, so a device that just started has time to show what it does next.
            if (nowUtc >= DoneUtc.Value.AddHours(KeepHours) && idle)
                return new LifetimeDecision(true, "The deployment was done " + KeepHours + " hours ago. Removing the agent.");
            return new LifetimeDecision(false, "Done, the agent removes itself at " + U(UntilUtc) + ".");
        }

        public static string U(DateTime t)
        {
            return t.ToString("u", CultureInfo.InvariantCulture);
        }

        void Write(string text)
        {
            if (Log != null) Log(text);
        }

        void Saved()
        {
            if (Save != null) Save();
        }
    }

    // /agent-remove asks the running agent to make its last upload and remove itself, so the device list and Check my
    // setup show the device as removed instead of as one that stopped sending. Agents before 2.9 do not know the
    // request: they are stopped as before, and their devices look as before.
    public static class AgentRemoval
    {
        // In the agent's folder, which only SYSTEM and administrators can write to.
        public const string AskFile = "remove-asked.txt";
        // The session info and the upload's summary value with the time of the removal. Viewers before 2.9 do not read it.
        public const string Info = "Agent removed";
        public const string Meta = "removed";
        public const string Since = "2.9.0";
        // The idle agent looks every 15 seconds, then makes its last upload.
        public const int WaitMs = 90000;

        // Ask only an agent that runs and knows the request; any other is stopped at once.
        public static bool ShouldAsk(bool running, string runningVersion)
        {
            return running && SemVer.IsValid(runningVersion) && SemVer.Compare(runningVersion, Since) >= 0;
        }

        public const string Reason = "Removal was asked for with /agent-remove. The last upload says the agent is removed.";

        // Marks the session before the last upload.
        public static void Mark(Session s, DateTime nowUtc)
        {
            if (s != null && s.GetInfo(Info) == null) s.SetInfo(Info, nowUtc.ToString("o", System.Globalization.CultureInfo.InvariantCulture));
        }
    }
}
