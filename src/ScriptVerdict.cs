namespace TrackVice
{
    using System;

    // Platform script and remediation rules (S1-S7, R1-R2). Stub.
    public static class ScriptVerdict
    {
        public static Verdict Of(Session s, Item i, DateTime nowUtc)
        {
            return null;
        }

        // The error text of one attempt only. Stub.
        public static string AttemptError(Item i, Attempt a)
        {
            return null;
        }
    }

    // The compact details of "[PowerShell] Fail, the details are {...}". Stub.
    public static class ImeFailDetails
    {
        public static string Parse(string json)
        {
            return null;
        }
    }
}
