namespace TrackVice.Tests
{
    using System;

    // Made-up data for the 3.0.1 tests. Names are Contoso; IDs are invented.
    public static class V301Data
    {
        public const string ScriptId = "4e8a1c3d-5b7f-4a9e-8c2d-1f3b5d7e9a01";
        public const string PolicyId = "1f0c2a3e-0000-4000-8000-00000000c0de";
        public static readonly DateTime T0 = new DateTime(2026, 12, 15, 22, 0, 0, DateTimeKind.Utc);

        // The OfficeCSP and ClickToRun sample of the plan (section 7), status 997 (still waiting).
        public const string OfficeReg =
            "[HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\OfficeCSP]\n" +
            "\"RetryInterval\"=\"16\"\n" +
            "[HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\OfficeCSP\\" + PolicyId + "]\n" +
            "@=\"<Configuration><Add Channel=\\\"Deferred\\\" OfficeClientEdition=\\\"64\\\" MigrateArch=\\\"TRUE\\\"><Product ID=\\\"O365ProPlusRetail\\\"><Language ID=\\\"da-dk\\\"/></Product></Add><ExecCount xmlns=\\\"http://schemas.microsoft.com/intune\\\">12</ExecCount><LastExecuteTime xmlns=\\\"http://schemas.microsoft.com/intune\\\">12/16/2026 8:22:54 AM</LastExecuteTime></Configuration>\"\n" +
            "\"Status\"=dword:000003e5\n" +
            "[HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Office\\ClickToRun\\Configuration]\n" +
            "\"VersionToReport\"=\"16.0.20625.20232\"\n" +
            "\"ProductReleaseIds\"=\"O365ProPlusRetail\"\n" +
            "\"AudienceData\"=\"Production::MEC\"\n" +
            "\"AudienceId\"=\"7ffbc6bf-bc32-4f92-8982-f9dd17fd3114\"\n" +
            "\"UpdateChannel\"=\"http://officecdn.microsoft.com/pr/7ffbc6bf-bc32-4f92-8982-f9dd17fd3114\"\n" +
            "\"Platform\"=\"x64\"\n" +
            "\"O365ProPlusRetail.EmailAddress\"=\"kim@contoso.com\"\n";

        // Loads .reg text into a MemoryRegistry.
        public static MemoryRegistry Reg(string regText)
        {
            MemoryRegistry r = new MemoryRegistry();
            RegFile.Parse(regText, r);
            return r;
        }

        // The sample above as a registry.
        public static MemoryRegistry Office()
        {
            return Reg(OfficeReg);
        }

        // A script item with attempts. Each row is: start offset in seconds from T0, length in seconds, state, exit code (null for none), context ("Device" or "User").
        public static Item Script(string name, params object[][] attempts)
        {
            Item it = new Item();
            it.Key = MdmWatch.ScriptKey(ScriptId);
            it.Name = name;
            it.Kind = Kinds.Script;
            it.PhaseKey = Phases.Scripts;
            it.FirstUtc = T0;
            it.LastUtc = T0;
            int n = 0;
            foreach (object[] a in attempts)
            {
                Attempt at = new Attempt();
                at.Index = ++n;
                at.StartUtc = T0.AddSeconds(Convert.ToDouble(a[0]));
                at.EndUtc = at.StartUtc.AddSeconds(Convert.ToDouble(a[1]));
                at.State = (State)a[2];
                at.ExitCode = a[3] == null ? (long?)null : Convert.ToInt64(a[3]);
                at.Context = (string)a[4];
                it.Attempts.Add(at);
                it.LastUtc = at.EndUtc.Value;
            }
            if (it.Attempts.Count > 0) it.State = it.Attempts[it.Attempts.Count - 1].State;
            it.StateUtc = it.LastUtc;
            return it;
        }

        public static void Info(Item it, string key, string value)
        {
            it.Info.Add(new Pair(key, value));
        }
    }
}
