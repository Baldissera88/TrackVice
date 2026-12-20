namespace TrackVice
{
    using System;
    using System.Threading;

    // Windows Installer runs one installation at a time. While one runs it holds the mutex Global\_MSIExecute, and msiexec
    // started meanwhile ends with 1618. The update waits for that mutex first, and tries again when 1618 still comes.
    public enum WaitResult
    {
        Free, TimedOut, Stopped
    }

    public static class InstallerWait
    {
        public const string MutexName = "Global\\_MSIExecute";
        public const int PollMs = 2000;
        public const int Retries = 3;
        public static readonly TimeSpan Limit = TimeSpan.FromMinutes(10);
        public static readonly TimeSpan RetryGap = TimeSpan.FromSeconds(30);

        public const string WaitText = "Waiting for another installation to finish\u2026";
        public const string BusyFailure = "Another installation kept Windows Installer busy for 10 minutes. The update was not installed. TrackVice starts again: select Update when the other installation has finished, or try later.";
        public const string StoppedText = "The update was not installed, because it was stopped while waiting for another installation.";

        // True while Windows Installer holds its mutex. A mutex that cannot be read is taken as busy; where there is none
        // (or no such mutex name, as on Mono) it is free.
        public static bool MutexBusy()
        {
            Mutex m = null;
            try
            {
                if (!Mutex.TryOpenExisting(MutexName, System.Security.AccessControl.MutexRights.Synchronize, out m)) return false;
                try
                {
                    if (m.WaitOne(0))
                    {
                        m.ReleaseMutex();
                        return false;
                    }
                    return true;
                }
                catch (AbandonedMutexException) { try { m.ReleaseMutex(); } catch (Exception) { } return false; }
            }
            catch (UnauthorizedAccessException) { return true; }
            catch (WaitHandleCannotBeOpenedException) { return false; }
            catch (Exception) { return false; }
            finally { if (m != null) m.Close(); }
        }

        // Polls busy every PollMs until it is free, the limit has passed or stop says so. onBusy runs once, at the first busy.
        public static WaitResult Wait(Func<bool> busy, Func<DateTime> now, Action<int> sleep, Func<bool> stop, TimeSpan limit, Action onBusy)
        {
            DateTime end = now() + limit;
            bool told = false;
            while (true)
            {
                if (stop()) return WaitResult.Stopped;
                if (!busy()) return WaitResult.Free;
                if (!told)
                {
                    told = true;
                    if (onBusy != null) onBusy();
                }
                if (now() >= end) return WaitResult.TimedOut;
                sleep(PollMs);
            }
        }

        // Sleeps for the time, in short steps. False when stop says so before it is over.
        public static bool Pause(TimeSpan time, Func<DateTime> now, Action<int> sleep, Func<bool> stop)
        {
            DateTime end = now() + time;
            while (now() < end)
            {
                if (stop()) return false;
                sleep(PollMs);
            }
            return !stop();
        }
    }
}
