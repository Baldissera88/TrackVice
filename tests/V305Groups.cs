namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.Reflection;

    // The 3.0.5 tests. Every class TrackVice.Tests.V305<Name>Tests with a public static Run() is run.
    // "tests/run.sh v305" runs all of them; "v305seam" runs V305SeamTests only.
    public static class V305Groups
    {
        static List<MethodInfo> Runners(string only)
        {
            List<MethodInfo> list = new List<MethodInfo>();
            foreach (Type t in typeof(V305Groups).Assembly.GetTypes())
            {
                if (!t.IsClass || t.Namespace != "TrackVice.Tests") continue;
                if (!t.Name.StartsWith("V305", StringComparison.Ordinal) || !t.Name.EndsWith("Tests", StringComparison.Ordinal)) continue;
                if (only != null && !string.Equals(t.Name, "V305" + only + "Tests", StringComparison.OrdinalIgnoreCase)) continue;
                MethodInfo m = t.GetMethod("Run", BindingFlags.Public | BindingFlags.Static, null, Type.EmptyTypes, null);
                if (m != null) list.Add(m);
            }
            list.Sort(delegate (MethodInfo a, MethodInfo b) { return string.CompareOrdinal(a.DeclaringType.Name, b.DeclaringType.Name); });
            return list;
        }

        public static int Run(string group)
        {
            string only = group.Length > 4 ? group.Substring(4) : null;
            List<MethodInfo> list = Runners(only);
            if (only != null && list.Count == 0) { Console.WriteLine("Unknown group " + group); return 2; }
            foreach (MethodInfo m in list) m.Invoke(null, null);
            Console.WriteLine(T.Passed + " passed, " + T.Failed + " failed");
            return T.Failed == 0 ? 0 : 1;
        }

        // Added to the full suite.
        public static void RunAll()
        {
            foreach (MethodInfo m in Runners(null)) m.Invoke(null, null);
        }
    }
}
