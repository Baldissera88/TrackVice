namespace TrackVice
{
    using System;
    using System.Runtime.CompilerServices;
    using System.Windows.Forms;

    // The hint in an empty text box is a message to the window of the box, so it can only be sent once that window is
    // there, and it is gone when Windows makes the window again. A form or page gets its own window before its boxes get
    // theirs, so the box is watched here, once, however often its hint is set.
    public sealed class CueHint
    {
        string text = "";
        Action<string> send;
        bool watched;

        // watch: called the first time only, with what to run each time the box has a new window.
        public void Set(string value, bool ready, Action<string> sender, Action<Action> watch)
        {
            text = value ?? "";
            send = sender;
            if (!watched)
            {
                watched = true;
                watch(Send);
            }
            if (ready) Send();
        }

        void Send()
        {
            try { send(text); }
            catch (Exception) { }
        }
    }

    public static class CueText
    {
        // Holds the hint for as long as its box lives.
        static readonly ConditionalWeakTable<TextBox, CueHint> hints = new ConditionalWeakTable<TextBox, CueHint>();

        public static void Set(TextBox box, string text, Action<TextBox, string> send)
        {
            hints.GetOrCreateValue(box).Set(text, box.IsHandleCreated, delegate (string t) { send(box, t); },
                delegate (Action made) { box.HandleCreated += delegate { made(); }; });
        }
    }
}
