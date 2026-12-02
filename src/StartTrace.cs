namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.Globalization;
    using System.IO;
    using System.Text;

    // Times from the start of the process to named points of the start-up, for measuring only. Off unless the
    // environment variable TRACKVICE_TIMING names a file; then the marks and counters are written there when the
    // window is usable. Nothing is read from or sent anywhere else, and a mark costs one check while it is off.
    public static class StartTrace
    {
        public const string Variable = "TRACKVICE_TIMING";
        // At most this many marks, so a mark in a loop cannot grow the list without end.
        public const int MaxMarks = 200;
        static readonly object gate = new object();
        static readonly List<KeyValuePair<string, double>> marks = new List<KeyValuePair<string, double>>();
        static readonly Dictionary<string, int> counters = new Dictionary<string, int>(StringComparer.Ordinal);
        static Stopwatch clock;
        static double offsetMs;
        static string path;

        public static bool On
        {
            get { return clock != null; }
        }

        // Starts the trace when the variable names a file. The marks count from the start of the process when Windows
        // can tell it, else from this call.
        public static void Begin()
        {
            string p = null;
            try { p = Environment.GetEnvironmentVariable(Variable); }
            catch (Exception) { }
            if (string.IsNullOrEmpty(p)) return;
            double off = 0;
            try { off = Math.Max(0, (DateTime.Now - Process.GetCurrentProcess().StartTime).TotalMilliseconds); }
            catch (Exception) { }
            Start(p, off);
        }

        // For tests: a trace that writes to path, with offset milliseconds already gone.
        public static void Start(string file, double offset)
        {
            lock (gate)
            {
                marks.Clear();
                counters.Clear();
                path = file;
                offsetMs = offset;
                clock = Stopwatch.StartNew();
            }
        }

        public static void Stop()
        {
            lock (gate) { clock = null; path = null; }
        }

        public static double Now
        {
            get { Stopwatch c = clock; return c == null ? 0 : offsetMs + c.Elapsed.TotalMilliseconds; }
        }

        public static void Mark(string what)
        {
            if (clock == null) return;
            lock (gate)
            {
                if (clock == null || marks.Count >= MaxMarks) return;
                marks.Add(new KeyValuePair<string, double>(what, Now));
            }
        }

        // The first time only: for points such as the first paint that come again and again.
        public static void Once(string what)
        {
            if (clock == null || Has(what)) return;
            Mark(what);
        }

        public static bool Has(string what)
        {
            if (clock == null) return false;
            lock (gate)
            {
                foreach (KeyValuePair<string, double> kv in marks) if (kv.Key == what) return true;
            }
            return false;
        }

        public static void Count(string what)
        {
            if (clock == null) return;
            lock (gate)
            {
                int n;
                counters.TryGetValue(what, out n);
                counters[what] = n + 1;
            }
        }

        public static string Text()
        {
            StringBuilder b = new StringBuilder();
            lock (gate)
            {
                foreach (KeyValuePair<string, double> kv in marks)
                    b.Append(kv.Value.ToString("0.0", CultureInfo.InvariantCulture).PadLeft(9)).Append(" ms  ").Append(kv.Key).Append("\r\n");
                List<string> keys = new List<string>(counters.Keys);
                keys.Sort(StringComparer.Ordinal);
                foreach (string k in keys) b.Append("count ").Append(k).Append(" = ").Append(counters[k].ToString(CultureInfo.InvariantCulture)).Append("\r\n");
            }
            return b.ToString();
        }

        // Writes the trace, again with what came since when called again. Never throws.
        public static void Write()
        {
            string p;
            lock (gate)
            {
                if (clock == null) return;
                p = path;
            }
            try { File.WriteAllText(p, Text(), new UTF8Encoding(false)); }
            catch (Exception) { }
        }
    }
}
