namespace TrackVice
{
    using System;

    // What the reconciler decided about one item from all its sources. Not saved; worked out again on every Finder run.
    public sealed class Verdict
    {
        public string Code;
        public State State;
        public string Chip;
        public string Sub;
        public string What;
        public string Why;
        public string Todo;
        // A WatchHead level (Quiet, Good, Running, Bad, Warn).
        public int Level;
        // True when the item counts in "need attention".
        public bool Attention;
        public DateTime? WaitingSinceUtc;
        public int? Tries;
        public DateTime? LastTryUtc;
        public bool KeepPercent;
    }

    public static class VerdictCodes
    {
        public const string DoneWithNote = "DoneWithNote";
        public const string DoneEspLag = "DoneEspLag";
        public const string InstalledWaiting = "InstalledWaiting";
        public const string CspRetrying = "CspRetrying";
        public const string FailedClear = "FailedClear";
        public const string ReportedFailedNoError = "ReportedFailedNoError";
        // A Win32 app the IME holds until a restart, not known to be installed (W3).
        public const string WaitsForRestart = "WaitsForRestart";
        // The ESP stopped waiting for this step before everything in it was done.
        public const string StepEnded = "StepEnded";
    }
}
