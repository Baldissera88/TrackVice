namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;

    // What the main button of a customer card does. Every one opens a dialog that exists already.
    public enum CardAction { None, Publish, NewLinks, OpenLive, OpenShare, Edit, SetUpLive, AddAgent, AddIntune, AddTs }

    // One customer on the Customers page of the new layout: only text and numbers, no controls.
    public sealed class CustomerCard
    {
        public string Name = "", Initial = "", Store = "";
        // "All good", "1 to fix", "2 to fix".
        public string State = "All good";
        public int ToFix;
        // "Devices, last 7 days" and its number ("-" when it is not known).
        public string DevicesLabel = "Devices", Devices = "–";
        // The same label for a narrow tile: "Devices, 7 d".
        public string DevicesLabelShort = "Devices";
        public string Agents = "–", Keep = "", Live = "Off";
        public string Note = "";
        // "Not reached, last seen 10:42. Asked again at 10:50." when the customer's storage, share or site did not answer
        // at the last read, else "". It is the note when there is nothing to fix.
        public string NotReached = "";
        // The note is the first thing to fix, not just a remark.
        public bool NoteIsProblem;
        public CardAction Action = CardAction.None;
        public string ActionText = "";
        // The agents upload to a folder or share: no live view and no history records.
        public bool IsShare;
        public bool HasStorage;
        // "Task sequence package has 3.1.2" when the package on the customer's site is older than this TrackVice, else "".
        // The page sets it after it looked, away from the window.
        public string TsNote = "";
        // No storage and no SCCM server: its devices are read from Intune, and nothing is installed on them.
        public bool IntuneOnly;
        // It has storage, but this PC has recorded no way its devices get the agent, and none has been seen (3.1.6).
        public bool Unfinished;
        // The same, but which devices there are has not been read yet, so nothing is claimed.
        public bool NotChecked;
    }

    // Builds the cards from the customers and what was read. No network and no storage reads here.
    public static class CustomerCards
    {
        // A live view link that ends within this time is a thing to fix.
        public static readonly TimeSpan LinksSoon = TimeSpan.FromDays(7);

        // customers: the book, in any order. snap: may be null. deviceCounts: devices per customer in the range (see
        // DeviceRows.PerCustomer), or null when not known. places: where the agents read their updates, or null.
        // linkEnds: for each customer the soonest end of an active live view link, or no entry.
        public static List<CustomerCard> Build(IList<Customer> customers, OverviewSnapshot snap, IDictionary<string, int> deviceCounts,
            TimeRange range, string published, IList<UpdateLocation> places, IDictionary<string, DateTime> linkEnds, DateTime nowUtc)
        {
            List<CustomerCard> l = new List<CustomerCard>();
            if (customers == null) return l;
            Dictionary<string, int> counts = Fold(deviceCounts);
            Dictionary<string, DateTime> ends = FoldTimes(linkEnds);
            foreach (Customer c in customers)
            {
                if (c == null || string.IsNullOrEmpty(c.Name)) continue;
                l.Add(One(c, snap, counts, range, published, places, ends, nowUtc));
            }
            Sort(l);
            return l;
        }

        public const string UnfinishedState = "Not finished", NotCheckedState = "Not checked";
        public const string UnfinishedNote = "Not set up yet: this PC has added no script in Intune and no task sequence steps for it, and none of its devices has been seen lately.";
        public const string NotCheckedNote = "This PC has no record of how its devices get the agent, and its devices are not read yet.";
        public const string NoCodeNote = " Its customer code is not on this PC: Set up a customer makes it.";
        public const string AddIntuneText = "Add Intune", AddTsText = "Add a task sequence";

        // How the devices of each customer get the agent, as this PC recorded it (CustomerWays). A customer with storage and
        // nothing recorded is not "All good": it is not finished, unless its devices are seen, because then another PC or a
        // person set it up. wayOf gives the record of a customer or null; canAdd whether Add Intune and Add a task sequence
        // work for it on this PC. The cards are sorted again.
        public static void TakeWays(List<CustomerCard> cards, IList<Customer> customers, OverviewSnapshot snap, Func<Customer, CustomerWay> wayOf, Func<Customer, bool> canAdd)
        {
            if (cards == null || customers == null || wayOf == null) return;
            foreach (CustomerCard k in cards)
            {
                if (!k.HasStorage) continue;
                Customer c = null;
                foreach (Customer x in customers) if (x != null && x.Name == k.Name) { c = x; break; }
                if (c == null) continue;
                CustomerWay way = wayOf(c);
                if (CustomerWays.HasIntune(way) || CustomerWays.HasTs(way) || Seen(k, snap)) continue;
                int n;
                bool known = int.TryParse(k.Devices, NumberStyles.Integer, CultureInfo.InvariantCulture, out n);
                k.Unfinished = known;
                k.NotChecked = !known;
                // What is to fix comes first, as its note and its button.
                if (k.ToFix > 0) continue;
                k.State = known ? UnfinishedState : NotCheckedState;
                k.Note = known ? UnfinishedNote : NotCheckedNote;
                if (!known) continue;
                if (canAdd == null || !canAdd(c)) { if (canAdd != null && !k.IsShare) k.Note += NoCodeNote; continue; }
                // The way a destination starts with: a share is for task sequences, storage for Intune.
                k.Action = k.IsShare ? CardAction.AddTs : CardAction.AddIntune;
                k.ActionText = k.IsShare ? AddTsText : AddIntuneText;
            }
            Sort(cards);
        }

        static bool Seen(CustomerCard k, OverviewSnapshot snap)
        {
            int n;
            if (int.TryParse(k.Devices, NumberStyles.Integer, CultureInfo.InvariantCulture, out n) && n > 0) return true;
            if (snap != null) foreach (OverviewDevice o in snap.Devices) if (o != null && string.Equals(o.Customer, k.Name, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        static Dictionary<string, int> Fold(IDictionary<string, int> d)
        {
            if (d == null) return null;
            Dictionary<string, int> r = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (KeyValuePair<string, int> kv in d) if (kv.Key != null) r[kv.Key] = kv.Value;
            return r;
        }

        static Dictionary<string, DateTime> FoldTimes(IDictionary<string, DateTime> d)
        {
            Dictionary<string, DateTime> r = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
            if (d != null) foreach (KeyValuePair<string, DateTime> kv in d) if (kv.Key != null) r[kv.Key] = kv.Value;
            return r;
        }

        static CustomerCard One(Customer c, OverviewSnapshot snap, Dictionary<string, int> counts, TimeRange range, string published,
            IList<UpdateLocation> places, Dictionary<string, DateTime> ends, DateTime nowUtc)
        {
            CustomerCard k = new CustomerCard();
            k.Name = c.Name;
            k.Initial = InitialOf(c.Name);
            k.Store = StoreText(c);
            k.IsShare = IsShare(c);
            k.HasStorage = !Customer.Blank(c.AgentLocation);
            k.DevicesLabel = DevicesLabel(range);
            k.DevicesLabelShort = DevicesLabelShort(range);
            int n = 0;
            bool known = counts != null;
            if (known) counts.TryGetValue(c.Name, out n);
            k.Devices = known ? n.ToString(CultureInfo.InvariantCulture) : "–";
            k.Keep = KeepText(Retention.SessionDays(c));
            k.Live = c.LiveOn && !k.IsShare ? "On" : "Off";
            // Without storage nothing is kept and there is no live view to turn on: the two tiles say nothing, as the
            // Agents tile does, and not "30 d" and "Off" of a storage that is not there.
            if (!k.HasStorage && c.UnreadLink == null) k.Keep = k.Live = Nothing;

            int agents, older, behind;
            string newest, oldVersion, pub;
            AgentsOf(c.Name, snap, published, places, nowUtc, out agents, out older, out behind, out newest, out oldVersion, out pub);
            k.Agents = older > 0 ? older.ToString(CultureInfo.InvariantCulture) + " older" : newest ?? "–";

            // The things to fix, in the order of their priority. The first one is the note and decides the button.
            List<string> fix = new List<string>();
            CardAction action = CardAction.None;
            string actionText = "";
            // To fix: only agents that are older and did not update in their 6 hours (AgentVersions.Behind), so a card does
            // not flag agents that are about to update. The Agents number still counts every older one.
            if (behind > 0)
            {
                fix.Add(oldVersion == null
                    ? Plural(behind, "device runs", "devices run") + " an agent older than " + pub + ". Run Update the agents."
                    : Plural(behind, "device runs", "devices run") + " agent " + oldVersion + ", older than " + pub + ". Run Update the agents.");
                action = CardAction.Publish;
                actionText = "Update the agents";
            }
            DateTime end;
            if (ends.TryGetValue(c.Name, out end) && end > nowUtc && end - nowUtc <= LinksSoon)
            {
                fix.Add(LinksText(end, nowUtc));
                if (action == CardAction.None) { action = CardAction.NewLinks; actionText = "Live view link\u2026"; }
            }
            // A storage link that Windows cannot read now is a thing to fix. A customer without storage is not: TrackVice
            // reads its devices from Intune, and nothing is installed on them (3.1.5).
            if (!k.HasStorage && c.UnreadLink != null)
            {
                fix.Add("Windows could not decrypt the saved storage link. It is kept: start TrackVice again, or enter the link again.");
                if (action == CardAction.None) { action = CardAction.Edit; actionText = "Edit customer"; }
            }
            k.IntuneOnly = IntuneOnly(c);
            k.ToFix = fix.Count;
            k.State = fix.Count == 0 ? "All good" : fix.Count.ToString(CultureInfo.InvariantCulture) + " to fix";
            if (fix.Count > 0)
            {
                k.Note = fix[0];
                k.NoteIsProblem = true;
            }
            else if (k.IntuneOnly) k.Note = IntuneNote(c);
            else if (k.IsShare) k.Note = "File share: no live view or history records.";
            else if (known && n == 0) k.Note = "No devices seen " + SeenIn(range) + ".";
            else if (older > 0) k.Note = Plural(older, "device runs", "devices run") + " an older agent. None has missed its update yet.";
            else if (agents > 0) k.Note = Plural(agents, "device is", "devices are") + " on the newest agent.";
            else k.Note = "Nothing to fix.";

            // Its storage, share or site did not answer: the card says so, with the time of the last good read, and
            // what is shown is from then. Nothing to fix in TrackVice, so it is no problem of the card.
            SourceReach nr = snap != null ? snap.NotReachedOf(c.Name) : null;
            if (nr != null)
            {
                k.NotReached = nr.Text(nowUtc);
                if (fix.Count == 0) k.Note = k.NotReached;
            }

            if (action == CardAction.None)
            {
                // Without storage there is no agent yet: the one thing to offer is to add it.
                if (!k.HasStorage) { action = CardAction.AddAgent; actionText = AddAgentText; }
                else if (k.IsShare) { action = CardAction.OpenShare; actionText = "Open share"; }
                else if (c.LiveOn) { action = CardAction.OpenLive; actionText = "Open live view"; }
                else { action = CardAction.SetUpLive; actionText = "Live view…"; }
            }
            k.Action = action;
            k.ActionText = actionText;
            return k;
        }

        // To fix first, then what is not finished, then by name.
        public static void Sort(List<CustomerCard> l)
        {
            l.Sort(delegate (CustomerCard a, CustomerCard b)
            {
                bool fa = a.ToFix > 0, fb = b.ToFix > 0;
                if (fa != fb) return fa ? -1 : 1;
                if (a.Unfinished != b.Unfinished) return a.Unfinished ? -1 : 1;
                return string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase);
            });
        }

        static string Plural(int n, string one, string many)
        {
            return n.ToString(CultureInfo.InvariantCulture) + " " + (n == 1 ? one : many);
        }

        public static string InitialOf(string name)
        {
            string s = (name ?? "").Trim();
            return s.Length == 0 ? "?" : s.Substring(0, 1).ToUpperInvariant();
        }

        // The agents upload to a folder: a task sequence share.
        public static bool IsShare(Customer c)
        {
            string s = c == null ? "" : (c.AgentLocation ?? "").Trim();
            return s.Length > 0 && !s.StartsWith("http", StringComparison.OrdinalIgnoreCase);
        }

        public const string IntuneOnlyNote = "Read from Intune. Nothing is installed.";
        public const string AddAgentText = "Add the agent";
        // A tile that has nothing to say.
        public const string Nothing = "\u2013";

        // Status through Intune was set up for the customer from this PC: Intune runs the remediation TrackVice status on
        // its devices. No program is installed there, but "nothing is installed" would not be the whole truth.
        public const string StatusNote = "Read from Intune, with the remediation TrackVice status. No program is installed.";

        // Told by the window, from what this PC keeps: whether Status through Intune was set up for a customer here.
        // Null: not known, as in the tests.
        public static Func<string, bool> HasStatus;

        // The one sentence of a customer without storage and without an SCCM server.
        public static string IntuneNote(Customer c)
        {
            bool status = false;
            Func<string, bool> has = HasStatus;
            if (has != null && c != null && !Customer.Blank(c.Name))
            {
                try { status = has(c.Name); }
                catch (Exception) { status = false; }
            }
            return status ? StatusNote : IntuneOnlyNote;
        }

        // A customer whose devices TrackVice only reads from Intune: no storage (and no link that cannot be read now)
        // and no SCCM server.
        public static bool IntuneOnly(Customer c)
        {
            return c != null && Customer.Blank(c.AgentLocation) && c.UnreadLink == null && Customer.Blank(c.SccmServer);
        }

        // "Customer storage . stcontosotv01", "Task sequence . file share", "SCCM . server", "Read from Intune".
        public static string StoreText(Customer c)
        {
            if (c == null) return "";
            if (IsShare(c)) return "Task sequence · file share";
            if (!Customer.Blank(c.AgentLocation))
            {
                string account = HistorySettings.AccountOf(c.AgentLocation);
                return account.Length > 0 ? "Customer storage · " + account : "Customer storage";
            }
            if (!Customer.Blank(c.SccmServer)) return "SCCM · " + c.SccmServer.Trim();
            return c.UnreadLink != null ? "No storage set" : "Read from Intune";
        }

        // "30 d", "90 d", "180 d", "1 year".
        public static string KeepText(int days)
        {
            return days == 365 ? "1 year" : days.ToString(CultureInfo.InvariantCulture) + " d";
        }

        // "Devices, last 7 days".
        public static string DevicesLabel(TimeRange r)
        {
            return "Devices, " + RangeWords(r);
        }

        // "Devices, 7 d", "Devices, today": for a tile too narrow for the long label.
        public static string DevicesLabelShort(TimeRange r)
        {
            TimeRange x = r ?? TimeRange.Default;
            return "Devices, " + (x.Id == TimeRange.Today.Id ? "today" : x.Short);
        }

        // "last 7 days", "today".
        public static string RangeWords(TimeRange r)
        {
            string s = (r ?? TimeRange.Default).Label ?? "";
            return s.Length == 0 ? s : char.ToLowerInvariant(s[0]) + s.Substring(1);
        }

        // "in the last 7 days", "today".
        public static string SeenIn(TimeRange r)
        {
            string w = RangeWords(r);
            return w.StartsWith("last ", StringComparison.Ordinal) ? "in the " + w : w;
        }

        // "Live view links end in 2 days." Whole days are rounded up.
        public static string LinksText(DateTime endUtc, DateTime nowUtc)
        {
            TimeSpan left = endUtc - nowUtc;
            if (left < TimeSpan.FromDays(1)) return "Live view links end in less than a day.";
            int days = (int)Math.Ceiling(left.TotalDays);
            return "Live view links end in " + days.ToString(CultureInfo.InvariantCulture) + (days == 1 ? " day." : " days.");
        }

        // The soonest end of a link that is active now, or null when there is none.
        public static DateTime? SoonestEnd(LiveViewLinks links, DateTime nowUtc)
        {
            if (links == null) return null;
            DateTime? best = null;
            foreach (LiveLink l in links.Links)
            {
                if (l.StateAt(nowUtc, null) != LiveLinkState.Active) continue;
                if (!best.HasValue || l.ExpiresUtc < best.Value) best = l.ExpiresUtc;
            }
            return best;
        }

        // The agents of one customer that uploaded in the last 2 days (as the Agents tile counts them).
        static void AgentsOf(string customer, OverviewSnapshot snap, string published, IList<UpdateLocation> places, DateTime nowUtc,
            out int agents, out int older, out int behind, out string newest, out string oldVersion, out string pub)
        {
            agents = 0;
            older = 0;
            behind = 0;
            newest = null;
            oldVersion = null;
            pub = null;
            if (snap == null) return;
            UpdateLocation place = places == null || places.Count == 0 ? null : UpdateLocations.For(places, customer);
            pub = place != null ? place.PublishedVersion : (places == null || places.Count == 0 ? published : null);
            bool mixed = false;
            foreach (OverviewDevice o in snap.Devices)
            {
                if (!string.Equals(o.Customer, customer, StringComparison.OrdinalIgnoreCase)) continue;
                string v = AgentVersions.VersionOf(o);
                if (v == null || o.Superseded || o.D == null || nowUtc - o.D.LastUtc > AgentVersions.Recent) continue;
                agents++;
                if (newest == null || (SemVer.IsValid(v) && (!SemVer.IsValid(newest) || SemVer.Compare(v, newest) > 0))) newest = v;
                if (AgentVersions.Older(v, pub))
                {
                    older++;
                    if (AgentVersions.Behind(o, pub, nowUtc)) behind++;
                    if (oldVersion == null) oldVersion = v;
                    else if (oldVersion != v) mixed = true;
                }
            }
            if (mixed) oldVersion = null;
        }

        // The device rows behind the Devices number: the devices of the snapshot seen in the range, each device once. Only
        // complete when the range is inside the snapshot (7 days).
        public static List<FoundDevice> RowsFromSnapshot(OverviewSnapshot snap, TimeRange range, DateTime nowUtc)
        {
            List<FoundDevice> rows = new List<FoundDevice>();
            if (snap == null) return rows;
            DateTime from = (range ?? TimeRange.Default).FromUtc(nowUtc);
            Dictionary<string, bool> seen = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            foreach (OverviewDevice o in snap.Devices)
            {
                if (o == null || o.D == null || string.IsNullOrEmpty(o.Customer) || o.D.LastUtc < from) continue;
                string key = o.Customer + "|" + (o.Kind ?? "") + "|" + (o.D.Device ?? "");
                if (seen.ContainsKey(key)) continue;
                seen[key] = true;
                rows.Add(FoundDevice.Of(o));
            }
            return rows;
        }

        // The line on a card after Check my setup: "Checked 10:42: all good."
        public static string CheckedText(CheckLevel l, DateTime localTime)
        {
            string at = "Checked " + localTime.ToString("HH:mm", CultureInfo.InvariantCulture);
            switch (l)
            {
                case CheckLevel.Good: return at + ": all good.";
                case CheckLevel.Warn: return at + ": something ends soon.";
                case CheckLevel.Bad: return at + ": something to fix.";
                default: return at + ".";
            }
        }

        // After Check all: "Checked 3 customers: 2 all good, 1 to fix."
        public static string CheckSummary(IList<CheckLevel> levels)
        {
            int good = 0, warn = 0, bad = 0, unknown = 0;
            foreach (CheckLevel l in levels)
            {
                if (l == CheckLevel.Good) good++;
                else if (l == CheckLevel.Warn) warn++;
                else if (l == CheckLevel.Bad) bad++;
                else unknown++;
            }
            List<string> parts = new List<string>();
            if (good > 0) parts.Add(good.ToString(CultureInfo.InvariantCulture) + " all good");
            if (warn > 0) parts.Add(warn.ToString(CultureInfo.InvariantCulture) + " with something that ends soon");
            if (bad > 0) parts.Add(bad.ToString(CultureInfo.InvariantCulture) + " to fix");
            if (unknown > 0) parts.Add(unknown.ToString(CultureInfo.InvariantCulture) + " not checked");
            string head = "Checked " + Plural(levels.Count, "customer", "customers");
            return parts.Count == 0 ? head + "." : head + ": " + string.Join(", ", parts.ToArray()) + ".";
        }

        // Devices per customer in the range, as the Devices page counts them: beyond the snapshot window with the range
        // lists the Devices page reads too (one shared cache), so the numbers add up to the Devices page.
        public static Dictionary<string, int> CountForRange(OverviewSnapshot snap, List<OverviewDevice> rangeRows, TimeRange range, DateTime nowUtc)
        {
            return DeviceRows.PerCustomer(DeviceRows.Build(snap, rangeRows, null, range, nowUtc));
        }

        // Devices per customer in the range, counted by DeviceRows.PerCustomer like the Devices page.
        public static Dictionary<string, int> CountFromSnapshot(OverviewSnapshot snap, TimeRange range, DateTime nowUtc)
        {
            return DeviceRows.PerCustomer(RowsFromSnapshot(snap, range, nowUtc));
        }
    }
}
