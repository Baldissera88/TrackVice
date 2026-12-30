namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.IO;
    using System.Net.Sockets;
    using System.Threading;

    // 3.1.6: one customer that does not answer never delays the others, and an unchanged upload is not read again.
    public static class V316StabOverviewTests
    {
        static readonly DateTime Now = new DateTime(2026, 12, 28, 10, 0, 0, DateTimeKind.Utc);

        public static void Run()
        {
            DeadSources();
            SlowSource();
            UnchangedSessions();
            KeptLists();
            Card();
            RangeLists();
            StoreTag();
            Wiring();
        }

        sealed class Src : IOverviewSource, IOverviewRuns
        {
            readonly string customer, kind;
            public List<RemoteDeployment> Rows = new List<RemoteDeployment>();
            public int Lists, RunsAsked, Loads, SleepMs, LoadSleepMs;
            public bool Dead, LoadDead;
            public int Refresh = 60;

            public Src(string customer, string kind)
            {
                this.customer = customer;
                this.kind = kind;
            }

            public string Customer { get { return customer; } }
            public string Kind { get { return kind; } }
            public int RefreshSeconds { get { return Refresh; } }
            public IRemoteCatalog Catalog { get { return null; } }

            public List<RemoteDeployment> List(DateTime sinceUtc)
            {
                Interlocked.Increment(ref Lists);
                if (SleepMs > 0) Thread.Sleep(SleepMs);
                if (Dead) throw new SocketException(10060);
                return new List<RemoteDeployment>(Rows);
            }

            public List<RemoteDeployment> Runs(DateTime sinceUtc)
            {
                Interlocked.Increment(ref RunsAsked);
                if (Dead) throw new SocketException(10060);
                return new List<RemoteDeployment>(Rows);
            }

            public Session Load(RemoteDeployment d)
            {
                Interlocked.Increment(ref Loads);
                if (LoadSleepMs > 0) Thread.Sleep(LoadSleepMs);
                if (LoadDead) throw new SocketException(10060);
                Session s = new Session();
                s.Computer = d.Device;
                return s;
            }
        }

        static RemoteDeployment Row(string device, DateTime last, string tag)
        {
            RemoteDeployment d = new RemoteDeployment();
            d.Key = "sessions/" + device.ToLowerInvariant() + ".json.gz";
            d.Device = device;
            d.LastUtc = last;
            d.State = State.Succeeded;
            d.StoreTag = tag;
            d.Size = 4000;
            return d;
        }

        static OverviewLoader Loader(IEnumerable<IOverviewSource> sources)
        {
            OverviewLoader l = new OverviewLoader(sources);
            l.Hidden = null;
            return l;
        }

        // R4-02: four customers that cannot be reached and one that can.
        static void DeadSources()
        {
            List<IOverviewSource> all = new List<IOverviewSource>();
            List<Src> dead = new List<Src>();
            foreach (string n in new string[] { "Northwind", "Fabrikam", "Adatum", "Woodgrove" })
            {
                Src d = new Src(n, n == "Adatum" ? OverviewKinds.Sccm : OverviewKinds.Agents);
                d.Dead = true;
                d.SleepMs = 500;
                dead.Add(d);
                all.Add(d);
            }
            Src good = new Src("Contoso", OverviewKinds.Agents);
            good.Rows.Add(Row("CONTOSO-PC01", Now.AddMinutes(-3), null));
            all.Add(good);
            OverviewLoader l = Loader(all);

            Stopwatch w = Stopwatch.StartNew();
            OverviewSnapshot snap = l.Read(Now, false);
            long took = w.ElapsedMilliseconds;
            T.Check(took < 1500, "dead sources: the round takes about as long as one of them, not all four (" + took + " ms)");
            T.Eq(1, snap.Devices.Count, "dead sources: the customer that answers is shown");
            T.Eq(4, snap.Offline.Count, "dead sources: four are offline");
            T.Eq(4, snap.NotReached.Count, "dead sources: and each says so");
            foreach (Src d in dead)
            {
                T.Eq(1, d.Lists, "dead sources: " + d.Customer + " was asked once");
                T.Eq(0, d.RunsAsked, "dead sources: " + d.Customer + " was not asked a second time in the same round");
            }
            SourceReach r = snap.NotReachedOf("Northwind");
            T.Check(r != null && !r.LastGoodUtc.HasValue && r.NextTryUtc == Now.AddMinutes(2), "dead sources: asked again after 2 minutes");
            T.Eq("Not reached yet. Asked again at " + Now.AddMinutes(2).ToLocalTime().ToString("HH:mm") + ".", r.Text(Now), "dead sources: the text for one never reached");

            // The next rounds, a minute apart: the dead ones are left alone until their time, the good one is read.
            w = Stopwatch.StartNew();
            snap = l.Read(Now.AddSeconds(61), false);
            T.Check(w.ElapsedMilliseconds < 300, "back-off: a round that asks no dead source takes no time (" + w.ElapsedMilliseconds + " ms)");
            T.Eq(2, good.Lists, "back-off: the good customer is read every minute");
            foreach (Src d in dead) T.Eq(1, d.Lists, "back-off: " + d.Customer + " is not asked again after a minute");
            T.Eq(4, snap.Offline.Count, "back-off: they still count as offline");
            T.Eq(4, snap.NotReached.Count, "back-off: and still say when they are asked again");

            l.Read(Now.AddSeconds(125), false);
            foreach (Src d in dead) T.Eq(2, d.Lists, "back-off: asked again after 2 minutes");
            T.Check(l.Read(Now.AddSeconds(126), false).NotReachedOf("Fabrikam").NextTryUtc == Now.AddSeconds(125).AddMinutes(4), "back-off: then after 4 minutes");
            l.Read(Now.AddSeconds(300), false);
            foreach (Src d in dead) T.Eq(2, d.Lists, "back-off: not before the 4 minutes are over");

            // Refresh asks at once.
            l.Read(Now.AddSeconds(310), true);
            foreach (Src d in dead) T.Eq(3, d.Lists, "back-off: Refresh asks at once");
            T.Eq(TimeSpan.FromMinutes(2), OverviewLoader.BackOff(1), "back-off: 2 minutes");
            T.Eq(TimeSpan.FromMinutes(8), OverviewLoader.BackOff(3), "back-off: 8 minutes");
            T.Eq(TimeSpan.FromMinutes(15), OverviewLoader.BackOff(4), "back-off: 15 minutes at most");
            T.Eq(TimeSpan.FromMinutes(15), OverviewLoader.BackOff(40), "back-off: and it stays there");

            // It answers again: read at the usual pace from then on, with what it read before in between.
            Src back = dead[0];
            back.Dead = false;
            back.SleepMs = 0;
            back.Rows.Add(Row("NORTHWIND-PC07", Now, null));
            snap = l.Read(Now.AddSeconds(320), true);
            T.Check(snap.NotReachedOf("Northwind") == null && snap.Devices.Count == 2, "back again: its devices are shown and it is reached");
            l.Read(Now.AddSeconds(320 + 61), false);
            T.Eq(5, back.Lists, "back again: read every minute again");

            // A refused link is no lost connection: it answers at once and is asked at the usual pace.
            Src refused = new Src("Tailspin", OverviewKinds.Agents);
            OverviewLoader l2 = Loader(new IOverviewSource[] { new Refused(refused) });
            snap = l2.Read(Now, false);
            T.Check(snap.Failed.Count == 1 && snap.NotReached.Count == 0, "refused: a problem with its reason, not a customer that is not reached");
            l2.Read(Now.AddSeconds(61), false);
            T.Eq(2, refused.Lists, "refused: asked again after a minute");
        }

        sealed class Refused : IOverviewSource
        {
            readonly Src inner;
            public Refused(Src s) { inner = s; }
            public string Customer { get { return inner.Customer; } }
            public string Kind { get { return inner.Kind; } }
            public int RefreshSeconds { get { return 60; } }
            public IRemoteCatalog Catalog { get { return null; } }
            public List<RemoteDeployment> List(DateTime sinceUtc) { inner.Lists++; throw new StoreException("The link has expired."); }
            public Session Load(RemoteDeployment d) { return null; }
        }

        // A source that answers after its time: nobody waits for it, and its answer is not thrown away.
        static void SlowSource()
        {
            Src slow = new Src("Fabrikam", OverviewKinds.Sccm);
            slow.SleepMs = 1500;
            slow.Rows.Add(Row("FABRIKAM-PC01", Now.AddMinutes(-2), null));
            Src good = new Src("Contoso", OverviewKinds.Agents);
            good.Rows.Add(Row("CONTOSO-PC01", Now.AddMinutes(-3), null));
            OverviewLoader l = Loader(new IOverviewSource[] { slow, good });
            l.ListTimeout = TimeSpan.FromMilliseconds(300);
            Stopwatch w = Stopwatch.StartNew();
            OverviewSnapshot snap = l.Read(Now, false);
            T.Check(w.ElapsedMilliseconds < 1200, "slow source: the round ends at the time limit (" + w.ElapsedMilliseconds + " ms)");
            T.Check(snap.Devices.Count == 1 && snap.Devices[0].Customer == "Contoso", "slow source: the other customer is shown");
            T.Check(snap.NotReachedOf("Fabrikam") != null && snap.Failed.Count == 0, "slow source: it counts as not reached, with no error text of its own");
            // Asked again at once, by Refresh: its read is still out, so no second one is started.
            snap = l.Read(Now.AddSeconds(1), true);
            T.Eq(1, slow.Lists, "slow source: no second read while the first is out");
            Thread.Sleep(1600);
            snap = l.Read(Now.AddSeconds(3), false);
            T.Eq(1, slow.Lists, "slow source: its late answer is used, it is not asked again for it");
            T.Check(snap.Devices.Count == 2 && snap.NotReached.Count == 0 && snap.Offline.Count == 0, "slow source: its devices are shown once it has answered");

            // A source whose sessions lose the connection is not asked for the rest of them.
            Src half = new Src("Adatum", OverviewKinds.Agents);
            for (int i = 0; i < 40; i++) half.Rows.Add(Row("ADATUM-PC" + i.ToString("00"), Now.AddMinutes(-i), null));
            half.LoadDead = true;
            half.LoadSleepMs = 100;
            OverviewLoader l2 = Loader(new IOverviewSource[] { half });
            w = Stopwatch.StartNew();
            snap = l2.Read(Now, false);
            T.Check(half.Loads <= OverviewLoader.Parallel * 2 && w.ElapsedMilliseconds < 1500, "lost while reading sessions: the rest are not waited for (" + half.Loads + " reads, " + w.ElapsedMilliseconds + " ms)");
            T.Check(snap.Devices.Count == 40 && snap.Offline.Count == 1, "lost while reading sessions: the list stays and the customer is offline");
        }

        // R4-05: finished sessions that never change are downloaded once.
        static void UnchangedSessions()
        {
            Src azure = new Src("Contoso", OverviewKinds.Agents);
            for (int i = 0; i < 150; i++) azure.Rows.Add(Row("CONTOSO-PC" + i.ToString("000"), Now.AddHours(-2).AddMinutes(-i), "\"0x8DD" + i.ToString("X4") + "\""));
            OverviewLoader l = Loader(new IOverviewSource[] { azure });
            for (int minute = 0; minute <= 60; minute++) l.Read(Now.AddMinutes(minute), false);
            T.Eq(150, azure.Loads, "unchanged: 150 finished sessions are downloaded once in an hour, not every 10 minutes");
            T.Check(azure.Lists >= 60, "unchanged: the list itself is still read every minute");
            T.Check(l.SessionsKept >= 150 * 5, "unchanged: the loader counts what it did not read again");

            // One device uploads again: Azure gives the upload a new version, and only that one is read.
            azure.Rows[7] = Row("CONTOSO-PC007", Now.AddMinutes(61), "\"0x8DDFFFF\"");
            l.Read(Now.AddMinutes(62), false);
            T.Eq(151, azure.Loads, "changed: an upload with a new version is read");

            // The same version with another size is not the same upload.
            RemoteDeployment odd = Row("CONTOSO-PC009", azure.Rows[9].LastUtc, azure.Rows[9].StoreTag);
            odd.Size = 9000;
            azure.Rows[9] = odd;
            l.Read(Now.AddMinutes(80), false);
            T.Eq(152, azure.Loads, "changed: another size is read again");

            // A folder has no version of its own: its uploads are read again after 10 minutes, as before.
            Src share = new Src("Northwind", OverviewKinds.Agents);
            for (int i = 0; i < 5; i++) share.Rows.Add(Row("NORTHWIND-PC" + i, Now.AddHours(-2), null));
            OverviewLoader l2 = Loader(new IOverviewSource[] { share });
            l2.Read(Now, false);
            l2.Read(Now.AddMinutes(5), false);
            T.Eq(5, share.Loads, "folder: trusted for 10 minutes");
            l2.Read(Now.AddMinutes(11), false);
            T.Eq(10, share.Loads, "folder: read again after that");
            T.Check(!OverviewLoader.SameInStore(null, 10, share.Rows[0]) && !OverviewLoader.SameInStore("a", 10, share.Rows[0]) && OverviewLoader.SameInStore("\"0x8DD0000\"", 4000, azure.Rows[0]), "the rule: only a version of the store itself counts");
        }

        // The lists of the last time are shown before the first read has finished.
        static void KeptLists()
        {
            string dir = Path.Combine(Path.GetTempPath(), "tv316-stab-kept-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                Src a = new Src("Contoso", OverviewKinds.Agents);
                a.Rows.Add(Row("CONTOSO-PC01", Now.AddMinutes(-3), null));
                a.Rows.Add(Row("CONTOSO-PC02", Now.AddMinutes(-9), null));
                OverviewLoader first = Loader(new IOverviewSource[] { a });
                first.Cache = new OverviewListCache(dir);
                T.Check(first.Kept(Now) == null, "kept: nothing before the first read ever");
                first.Read(Now, false);

                // TrackVice is started again an hour later, and the customer does not answer.
                Src again = new Src("Contoso", OverviewKinds.Agents);
                again.Dead = true;
                OverviewLoader l = Loader(new IOverviewSource[] { again });
                l.Cache = new OverviewListCache(dir);
                OverviewSnapshot kept = l.Kept(Now.AddHours(1));
                T.Check(kept != null && kept.KeptOnly && kept.Devices.Count == 2, "kept: the lists of the last time, with no read");
                T.Eq(0, again.Lists, "kept: the source is not asked for it");
                T.Check(kept.Devices[0].AsOfUtc == Now && kept.ReadUtc == Now, "kept: every device says when it was read");
                T.Eq("Showing what was read at " + SourceReach.When(Now, Now.AddHours(1)) + ". Reading\u2026", kept.KeptStatus(Now.AddHours(1)), "kept: the status line says what is shown");
                OverviewSnapshot snap = l.Read(Now.AddHours(1), false);
                T.Check(!snap.KeptOnly && snap.Devices.Count == 2 && snap.NotReachedOf("Contoso").LastGoodUtc == Now, "kept: after the read the kept list stands in, with its time");
                T.Eq("Not reached, last seen " + SourceReach.When(Now, Now.AddHours(1)) + ". Asked again at " + Now.AddHours(1).AddMinutes(2).ToLocalTime().ToString("HH:mm") + ".", snap.NotReachedOf("Contoso").Text(Now.AddHours(1)), "kept: the text of the card");
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch (Exception) { }
            }
        }

        static void Card()
        {
            Customer c = new Customer();
            c.Name = "Contoso";
            c.AgentLocation = "https://contoso.blob.core.windows.net/trackvice?sv=1";
            List<Customer> book = new List<Customer>();
            book.Add(c);
            OverviewSnapshot snap = new OverviewSnapshot();
            CustomerCard k = CustomerCards.Build(book, snap, null, TimeRange.Week, "3.1.6", null, null, Now)[0];
            T.Eq("", k.NotReached, "card: a customer that answers says nothing about it");
            SourceReach r = new SourceReach();
            r.Customer = "contoso";
            r.Kind = OverviewKinds.Agents;
            r.LastGoodUtc = Now.AddMinutes(-18);
            r.NextTryUtc = Now.AddMinutes(4);
            snap.NotReached.Add(r);
            k = CustomerCards.Build(book, snap, null, TimeRange.Week, "3.1.6", null, null, Now)[0];
            string want = "Not reached, last seen " + Now.AddMinutes(-18).ToLocalTime().ToString("HH:mm") + ". Asked again at " + Now.AddMinutes(4).ToLocalTime().ToString("HH:mm") + ".";
            T.Eq(want, k.Note, "card: the note says it was not reached, when it was last seen and when it is asked again");
            T.Check(!k.NoteIsProblem && k.ToFix == 0 && k.State == "All good", "card: it is not a thing to fix in TrackVice");
            T.Check(SourceReach.When(Now.AddDays(-2), Now).Contains("Dec"), "card: another day is named");
            r.NextTryUtc = Now.AddMinutes(-1);
            T.Check(!r.Text(Now).Contains("Asked again"), "card: no time that has passed");
        }

        // The Devices page over a longer range reads its lists the same way.
        static void RangeLists()
        {
            Src dead1 = new Src("Northwind", OverviewKinds.Agents), dead2 = new Src("Fabrikam", OverviewKinds.Sccm), dead3 = new Src("Adatum", OverviewKinds.Agents);
            foreach (Src d in new Src[] { dead1, dead2, dead3 }) { d.Dead = true; d.SleepMs = 500; }
            Src slow = new Src("Woodgrove", OverviewKinds.Agents);
            slow.SleepMs = 1500;
            slow.Rows.Add(Row("WOODGROVE-PC01", Now.AddDays(-20), null));
            Src good = new Src("Contoso", OverviewKinds.Agents);
            good.Rows.Add(Row("CONTOSO-PC01", Now.AddDays(-12), null));
            RangeListCache cache = new RangeListCache();
            cache.Hidden = null;
            cache.ListTimeout = TimeSpan.FromMilliseconds(900);
            List<IOverviewSource> all = new List<IOverviewSource>(new IOverviewSource[] { dead1, dead2, slow, dead3, good });
            Stopwatch w = Stopwatch.StartNew();
            RangeListCache.Result res = cache.Read(all, TimeRange.Month, Now, false);
            T.Check(w.ElapsedMilliseconds < 1400, "range lists: read side by side, and no longer than the time limit (" + w.ElapsedMilliseconds + " ms)");
            T.Check(res.Read == 1 && res.Failed.Count == 4 && res.Rows.Count == 1, "range lists: the good one is shown, four are named as failed");
            res = cache.Read(all, TimeRange.Month, Now.AddSeconds(1), true);
            T.Eq(1, slow.Lists, "range lists: no second read of a source whose first is still out");
            Thread.Sleep(1000);
            res = cache.Read(all, TimeRange.Month, Now.AddSeconds(2), false);
            T.Check(slow.Lists == 1 && res.Rows.Count == 2, "range lists: the late answer is kept and shown at the next read");
        }

        sealed class OneStore : ISessionStore
        {
            public string Title { get { return "contoso.blob.core.windows.net"; } }
            public void Put(string name, byte[] data, Dictionary<string, string> meta) { }
            public byte[] Get(string name) { return null; }

            public List<StoreEntry> List(string prefix)
            {
                StoreEntry e = new StoreEntry();
                e.Name = "sessions/0123456789abcdef0123456789abcdef.json.gz";
                e.ModifiedUtc = DateTime.UtcNow.AddMinutes(-5);
                e.Size = 5120;
                e.ETag = "\"0x8DD1234\"";
                e.Meta[StoreVersion.ContentKey] = "0123456789abcdef0123456789abcdef";
                List<StoreEntry> l = new List<StoreEntry>();
                l.Add(e);
                return l;
            }
        }

        static void StoreTag()
        {
            List<RemoteDeployment> l = new AgentCatalog(new OneStore()).List(DateTime.MinValue);
            T.Check(l.Count == 1 && l[0].StoreTag == "\"0x8DD1234\"" && l[0].Stamp.StartsWith("c:"), "store tag: the ETag of the listing is kept beside what the device says of its content");
            string dir = Path.Combine(Path.GetTempPath(), "tv316-stab-tag-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                FolderStore f = new FolderStore(dir);
                f.Put("sessions/0123456789abcdef0123456789abcdef.json.gz", new byte[] { 1, 2, 3 }, new Dictionary<string, string>());
                l = new AgentCatalog(f).List(DateTime.MinValue);
                T.Check(l.Count == 1 && l[0].StoreTag == null && l[0].Stamp != null, "store tag: a folder has none, as whoever writes the file sets its size and time");
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch (Exception) { }
            }
        }

        static void Wiring()
        {
            string ui = File.ReadAllText(Path.Combine("src", "Ui.OverviewHost.cs"));
            T.Check(ui.Contains("ThreadPool.QueueUserWorkItem(delegate") && ui.Contains("try { kept = l.Kept(DateTime.UtcNow); }") && ui.Contains("try { snap = l.Read(DateTime.UtcNow, force); }"), "window: the kept lists and the read are both made away from the window's thread");
            T.Check(ui.IndexOf("l.Kept(DateTime.UtcNow)", StringComparison.Ordinal) < ui.IndexOf("l.Read(DateTime.UtcNow, force)", StringComparison.Ordinal), "window: the kept lists are shown before the read");
            T.Check(ui.Contains("overviewSnap.KeptOnly && !overviewDemo) return overviewSnap.KeptStatus(DateTime.UtcNow);"), "window: the status line says that kept lists are shown");
        }
    }
}
