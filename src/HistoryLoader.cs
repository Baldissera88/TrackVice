namespace TrackVice
{
    using System;
    using System.Text;
    using System.Threading;

    // Reads and writes the deployment history (history.json, up to 32 MB) away from the window's thread, so a large
    // history never holds up the start or a refresh. One read at start; writes are made one at a time, and changes that
    // come in while one is written are written again after it.
    public sealed class HistoryLoader
    {
        readonly Func<DeploymentHistory> read;
        readonly Func<string, bool> write;
        readonly object gate = new object();
        DeploymentHistory loaded;
        bool loading, ready, saving, again;
        DeploymentHistory againFrom;
        readonly ManualResetEvent idle = new ManualResetEvent(true);

        public HistoryLoader(Func<DeploymentHistory> read, Func<string, bool> write)
        {
            this.read = read;
            this.write = write;
        }

        // The history of this PC from its usual place. A write replaces the file in one step (LocalFiles.Write).
        public static HistoryLoader ForThisPc()
        {
            string path = DeploymentHistory.DefaultPath;
            return new HistoryLoader(
                delegate { return DeploymentHistory.Load(path); },
                delegate (string json)
                {
                    try { LocalFiles.Write(path, json, new UTF8Encoding(false)); return true; }
                    catch (Exception) { return false; }
                });
        }

        public bool Ready
        {
            get { lock (gate) return ready; }
        }

        // The history once it is read, else null.
        public DeploymentHistory Loaded
        {
            get { lock (gate) return ready ? loaded : null; }
        }

        // Reads the history on a pool thread; done runs there afterwards. A second call does nothing.
        public void Start(Action done)
        {
            lock (gate)
            {
                if (loading || ready) return;
                loading = true;
            }
            ThreadPool.QueueUserWorkItem(delegate { Read(done); });
        }

        // The read itself, also for tests that want it on their own thread. Never throws.
        public void Read(Action done)
        {
            DeploymentHistory h = null;
            try { h = read(); }
            catch (Exception) { }
            lock (gate)
            {
                loaded = h ?? new DeploymentHistory();
                ready = true;
                loading = false;
            }
            if (done != null)
            {
                try { done(); }
                catch (Exception) { }
            }
        }

        // Writes the history when it has changes. Dirty is taken back at once, so changes made during the write mark it
        // again; failed runs on the pool thread with the history marked dirty again when the write did not work.
        public void Save(DeploymentHistory h, Action failed)
        {
            if (h == null || !h.Dirty) return;
            h.Dirty = false;
            lock (gate)
            {
                if (saving) { again = true; againFrom = h; return; }
                saving = true;
                idle.Reset();
            }
            ThreadPool.QueueUserWorkItem(delegate { Write(h, failed); });
        }

        void Write(DeploymentHistory h, Action failed)
        {
            while (true)
            {
                bool ok = false;
                try { ok = write(h.ToJson()); }
                catch (Exception) { }
                if (!ok && failed != null)
                {
                    try { failed(); }
                    catch (Exception) { }
                }
                lock (gate)
                {
                    if (!again)
                    {
                        saving = false;
                        idle.Set();
                        return;
                    }
                    again = false;
                    h = againFrom;
                    againFrom = null;
                }
            }
        }

        // Waits at most ms for a write in progress, so closing the window does not cut it off. True when none is left.
        public bool WaitSaved(int ms)
        {
            return idle.WaitOne(Math.Max(0, ms));
        }
    }
}
