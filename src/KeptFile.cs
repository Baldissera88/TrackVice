namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Text;
    using System.Threading;

    // What a read of a kept file gave. Failed is never the same as Missing: the file is there, or may be, and what it
    // holds is not known, so nothing may be written over it.
    public enum KeptRead { Missing, Read, Failed, Unusable }

    // One TrackVice window at a time reads, changes and writes a kept file or the customers of this Windows user.
    public sealed class DataLock : IDisposable
    {
        readonly Mutex mutex;

        DataLock(Mutex m)
        {
            mutex = m;
        }

        // Null when another window held it for longer than ms. Where Windows gives no such lock (a window that runs as
        // administrator made it first), the caller goes on without one: it still reads right before it writes.
        public static DataLock Enter(string name, int ms)
        {
            Mutex m;
            try { m = new Mutex(false, @"Local\TrackVice.Data." + name.ToLowerInvariant()); }
            catch (Exception) { return new DataLock(null); }
            bool have;
            try { have = m.WaitOne(ms); }
            catch (AbandonedMutexException) { have = true; }
            catch (Exception) { m.Dispose(); return new DataLock(null); }
            if (have) return new DataLock(m);
            m.Dispose();
            return null;
        }

        public void Dispose()
        {
            if (mutex == null) return;
            try { mutex.ReleaseMutex(); }
            catch (Exception) { }
            mutex.Dispose();
        }
    }

    // A small file of this Windows user that is read once and written at every change (notes, recent and hidden devices).
    // A file that could not be read is read again later and never written over; until then the changes wait here. Before
    // each write the file is read again, so what another TrackVice window saved in the meantime stays. With no path it
    // lives in memory. Not safe for several threads by itself: its owner holds a lock.
    public sealed class KeptFile<TState> where TState : class
    {
        public const int LockMs = 2000;
        // Changes that wait for a file that cannot be written. The oldest go first; they are in the state all the same.
        const int MaxWaiting = 1000;
        // While the file cannot be read, a plain look tries again after this long. A change always tries.
        public static int RetryMs = 1000;
        readonly string path;
        readonly long maxBytes;
        readonly Encoding encoding;
        readonly Func<TState> empty;
        readonly Func<string, TState> parse;
        readonly Func<TState, string> format;
        readonly List<Func<TState, bool>> waiting = new List<Func<TState, bool>>();
        TState state;
        // The text the file held when it was last read or written here.
        string known;
        bool loaded, unusable, tried;
        int lastTry;

        // parse: null for a text that is not such a file. maxBytes: 0 for no limit.
        public KeptFile(string path, long maxBytes, Encoding encoding, Func<TState> empty, Func<string, TState> parse, Func<TState, string> format)
        {
            this.path = path;
            this.maxBytes = maxBytes;
            this.encoding = encoding;
            this.empty = empty;
            this.parse = parse;
            this.format = format;
        }

        // The state to look at. Empty while the file could not be read, with the changes made since.
        public TState State
        {
            get
            {
                if (state == null) state = empty();
                if (string.IsNullOrEmpty(path)) return state;
                bool first = !loaded && !tried;
                if ((!loaded || waiting.Count > 0) && (first || unchecked(Environment.TickCount - lastTry) >= RetryMs)) Sync(first);
                return state;
            }
        }

        // Runs change on the state and saves it. change says whether it changed anything; it runs again on what the file
        // holds when that was not known yet, so it must find what it works on in the state it is given.
        public bool Change(Func<TState, bool> change)
        {
            if (state == null) state = empty();
            if (string.IsNullOrEmpty(path)) return change(state);
            using (DataLock l = DataLock.Enter(Path.GetFileName(path), LockMs))
            {
                bool fresh = l != null && Fresh(true);
                bool did = change(state);
                if (did || !loaded)
                {
                    waiting.Add(change);
                    if (waiting.Count > MaxWaiting) waiting.RemoveAt(0);
                }
                if (fresh && waiting.Count > 0) Write();
                return did;
            }
        }

        void Sync(bool patient)
        {
            using (DataLock l = DataLock.Enter(Path.GetFileName(path), patient ? LockMs : 0))
            {
                lastTry = Environment.TickCount; tried = true;
                if (l != null && Fresh(patient) && waiting.Count > 0) Write();
            }
        }

        // Takes what the file holds now. False when that could not be read: then nothing is written.
        bool Fresh(bool patient)
        {
            lastTry = Environment.TickCount; tried = true;
            string text;
            TState read = null;
            KeptRead r = LocalFiles.TryRead(path, maxBytes, delegate (string t) { return Parse(t) != null; }, patient ? 4 : 1, out text);
            if (r == KeptRead.Failed) return false;
            if (r == KeptRead.Read && !(loaded && text == known))
            {
                read = Parse(text);
                if (read == null) r = KeptRead.Unusable;
            }
            unusable = r == KeptRead.Unusable;
            if (read == null && !loaded) read = empty();
            if (read != null)
            {
                state = read;
                foreach (Func<TState, bool> c in waiting) c(state);
            }
            if (r == KeptRead.Read) known = text;
            loaded = true;
            return true;
        }

        TState Parse(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return empty();
            try { return parse(text); }
            catch (Exception) { return null; }
        }

        void Write()
        {
            try
            {
                // A file that is broken or far too large is kept under another name. When that fails it stays, and so do the changes.
                if (unusable && LocalFiles.SetAside(path, DateTime.UtcNow) == null && !LocalFiles.Missing(path)) return;
                unusable = false;
                string text = format(state);
                LocalFiles.Write(path, text, encoding);
                known = text;
                waiting.Clear();
                KeptFileProblems.Worked(path);
            }
            // The change stays in memory and is written with the next one. The person is told once (a full disk, a
            // folder that is read-only): closing TrackVice before it can be written loses it.
            catch (Exception ex) { KeptFileProblems.Failed(path, ex); }
        }
    }

    // Says once per file that it could not be saved, and no more until a write of it has worked again.
    public static class KeptFileProblems
    {
        // Where the text goes: the status line of the window. May be called from any thread.
        public static Action<string> Say;
        static readonly HashSet<string> told = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public static string Text(string path, Exception ex)
        {
            string reason = ex == null ? "" : (ex.Message ?? "").Replace("\r", " ").Replace("\n", " ").Trim().TrimEnd('.');
            if (ex is IOException && UploadFaults.IsDiskFull((IOException)ex)) reason = "the disk is full";
            return Path.GetFileName(path) + " could not be saved" + (reason.Length > 0 ? ": " + reason : "") + ". The change is kept while TrackVice is open and saved as soon as the file can be written; it is lost if TrackVice is closed before that.";
        }

        public static void Failed(string path, Exception ex)
        {
            try
            {
                lock (told) { if (!told.Add(path ?? "")) return; }
                Action<string> say = Say;
                if (say != null) say(Text(path, ex));
            }
            catch (Exception) { }
        }

        public static void Worked(string path)
        {
            lock (told) told.Remove(path ?? "");
        }
    }
}
