namespace TrackVice
{
    using System;
    using System.Threading;

    // A value that takes a while to make and does not change: made once, away from the window's thread, and kept.
    // Get gives null until it is there. A make that fails is tried again at the next Get.
    public sealed class MadeOnce<T> where T : class
    {
        readonly Func<T> make;
        readonly object gate = new object();
        T value;
        bool making;
        public int Made;

        public MadeOnce(Func<T> make)
        {
            this.make = make;
        }

        public T Value
        {
            get { lock (gate) return value; }
        }

        // The value, or null while it is made on a pool thread; done runs there once it is there.
        public T Get(Action done)
        {
            lock (gate)
            {
                if (value != null || making) return value;
                making = true;
            }
            ThreadPool.QueueUserWorkItem(delegate { Make(done); });
            return null;
        }

        // The value, made here and now when it is not there yet: for screenshots, which must not wait for a later refresh.
        public T Now()
        {
            lock (gate) if (value != null) return value;
            Make(null);
            lock (gate) return value;
        }

        void Make(Action done)
        {
            T v = null;
            try { v = make(); }
            catch (Exception) { v = null; }
            lock (gate)
            {
                if (v != null && value == null) { value = v; Made++; }
                making = false;
            }
            if (v != null && done != null)
            {
                try { done(); }
                catch (Exception) { }
            }
        }
    }
}
