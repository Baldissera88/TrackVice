namespace TrackVice
{
    using System;

    // The newest state one family of sources gave an item.
    public sealed class SourceState
    {
        public State State;
        public DateTime TimeUtc;
        public string Text;
    }

    // Source families of an item's events. Stub.
    public static class SourceStates
    {
        public const string Esp = "ESP";
        public const string ImeReg = "IME registry";
        public const string ImeLog = "IME log";
        public const string OfficeCsp = "Office CSP";
        public const string MdmCsp = "MDM";

        public static SourceState Latest(Item i, string family)
        {
            return null;
        }

        // The newest state of the family when it is later than t, else null.
        public static SourceState After(Item i, string family, DateTime t)
        {
            return null;
        }
    }
}
