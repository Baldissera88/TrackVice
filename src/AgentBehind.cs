namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Text;
    using System.Threading;

    // After an update of TrackVice: which customers' devices still get an older agent from their storage. Each customer's
    // storage is read once per version of TrackVice, with the kept links and without a sign-in; what was found is kept
    // with the settings of the account. Storage behind an https link is read at start. A file share is read only for the
    // customer in use (TakeUnasked). Nothing is published from here.
    public sealed class AgentBehind
    {
        public const string Pref = "AgentBehind";
        // How long one storage may take to answer before it is left out.
        public const int TimeoutMs = 15000;

        // The version of TrackVice the reads are for, and the one Later was chosen for.
        public string Running = "", Later = "";
        // Customer to the older version its storage has, or empty: read, and nothing to say.
        readonly Dictionary<string, string> read = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public static AgentBehind Parse(string text)
        {
            AgentBehind a = new AgentBehind();
            if (string.IsNullOrEmpty(text) || text.Length > 64 * 1024) return a;
            string[] lines = text.Split('\n');
            if (lines.Length < 2) return a;
            a.Running = lines[0];
            a.Later = lines[1];
            for (int i = 2; i < lines.Length; i++)
            {
                int tab = lines[i].LastIndexOf('\t');
                if (tab <= 0) continue;
                string v = lines[i].Substring(tab + 1);
                a.read[lines[i].Substring(0, tab)] = SemVer.IsValid(v) ? v : "";
            }
            return a;
        }

        public string Text()
        {
            StringBuilder b = new StringBuilder();
            b.Append(Running).Append('\n').Append(Later);
            foreach (KeyValuePair<string, string> p in read) b.Append('\n').Append(p.Key.Replace('\n', ' ')).Append('\t').Append(p.Value);
            return b.ToString();
        }

        // What was read for another version of TrackVice no longer counts.
        public void For(string running)
        {
            if (Running == running) return;
            Running = running ?? "";
            read.Clear();
        }

        // The places to read now: the ones this PC knows the agents check and can read, with a customer whose storage
        // was not read for this version. Their customers count as read from now on, whether or not an answer comes.
        public List<UpdateLocation> Take(IList<UpdateLocation> places)
        {
            List<UpdateLocation> l = new List<UpdateLocation>();
            foreach (UpdateLocation p in places)
            {
                if (!p.Confirmed || !p.CanRead) continue;
                bool fresh = false;
                foreach (string c in p.Customers)
                {
                    if (read.ContainsKey(c)) continue;
                    read[c] = "";
                    fresh = true;
                }
                if (fresh) l.Add(p);
            }
            return l;
        }

        // True when reading the place needs no Windows sign-in to a server: an https link with its own token. A share or a
        // folder is read with the Windows account, and on another network than the customer's a machine that answers for
        // the server's name would be offered that account.
        public static bool ReadsByLink(UpdateLocation p)
        {
            return p != null && !p.IsFolder && p.ReadLink.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
        }

        // The places TrackVice reads by itself, at start and when another customer is taken into use: every place that is
        // read by an https link, and the share or folder of the customer in use only. The share of another customer is
        // left alone and stays unread, until that customer is the one in use.
        public List<UpdateLocation> TakeUnasked(IList<UpdateLocation> places, string inUse)
        {
            List<UpdateLocation> mine = new List<UpdateLocation>();
            foreach (UpdateLocation p in places)
            {
                if (ReadsByLink(p)) { mine.Add(p); continue; }
                if (string.IsNullOrEmpty(inUse)) continue;
                foreach (string c in p.Customers)
                    if (string.Equals(c, inUse, StringComparison.OrdinalIgnoreCase)) { mine.Add(p); break; }
            }
            return Take(mine);
        }

        // Takes what is known about places now: read just now, or after a publish. A place that could not be read, or
        // that another update key signs, has nothing to say.
        public void Record(IEnumerable<UpdateLocation> places)
        {
            foreach (UpdateLocation p in places)
            {
                if (p.State != UpdateState.Published && p.State != UpdateState.Nothing) continue;
                string old = p.State == UpdateState.Published && !p.OtherKey && Older(p.Version, Running) ? p.Version : "";
                foreach (string c in p.Customers) if (read.ContainsKey(c)) read[c] = old;
            }
        }

        static bool Older(string version, string running)
        {
            return SemVer.IsValid(version) && SemVer.IsValid(running) && SemVer.Compare(version, running) < 0;
        }

        // The customers in places whose devices still get an older version, by name. places are the ones of now, so a
        // customer that was removed is not named.
        public List<string> Customers(IList<UpdateLocation> places)
        {
            List<string> l = new List<string>();
            foreach (UpdateLocation p in places)
                foreach (string c in p.Customers)
                {
                    string v;
                    if (read.TryGetValue(c, out v) && Older(v, Running) && !l.Contains(c)) l.Add(c);
                }
            l.Sort(StringComparer.CurrentCultureIgnoreCase);
            return l;
        }

        // Whether the banner shows: a customer with storage of its own is behind, and Later was not chosen for this
        // version. Hosted storage alone has the Publish banner of Hosted storage.
        public bool Shown(IList<UpdateLocation> places)
        {
            if (Later == Running) return false;
            List<string> behind = Customers(places);
            foreach (UpdateLocation p in places)
            {
                if (p.IsYourStorage) continue;
                foreach (string c in p.Customers) if (behind.Contains(c)) return true;
            }
            return false;
        }

        // "TrackVice 3.1.5 is installed. The devices of 3 customers still get 3.1.4."
        public string Banner(IList<UpdateLocation> places)
        {
            List<string> behind = Customers(places);
            string version = null;
            foreach (string c in behind)
            {
                string v = read[c];
                if (version == null) version = v;
                else if (version != v) { version = "an older version"; break; }
            }
            string who = behind.Count == 1 ? behind[0] : behind.Count + " customers";
            return "TrackVice " + Running + " is installed. The devices of " + who + " still get " + version + ".";
        }

        // Reads agent/latest.json of each place, all at once. Only the places that answered in time are returned. Call
        // it away from the window.
        public static List<UpdateLocation> Read(IList<UpdateLocation> places, Func<string, ISessionStore> open, string publicKey, int timeoutMs)
        {
            List<Thread> threads = new List<Thread>();
            foreach (UpdateLocation place in places)
            {
                UpdateLocation p = place;
                Thread th = new Thread(delegate () { UpdateLocations.Refresh(p, open, publicKey); });
                th.IsBackground = true;
                th.Start();
                threads.Add(th);
            }
            List<UpdateLocation> done = new List<UpdateLocation>();
            DateTime end = DateTime.UtcNow.AddMilliseconds(timeoutMs);
            for (int i = 0; i < threads.Count; i++)
            {
                TimeSpan left = end - DateTime.UtcNow;
                if (threads[i].Join(left > TimeSpan.Zero ? left : TimeSpan.Zero)) done.Add(places[i]);
            }
            return done;
        }
    }
}
