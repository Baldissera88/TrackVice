namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.IO;
    using System.Threading;

    // 3.1.2: what the window does while a source connects, when a list is read again, and with the hint of a search box.
    public static class V312StabViewTests
    {
        public static void Run()
        {
            Connecting();
            Selection();
            Order();
            Cue();
            Renewal();
            History();
        }

        // S-14: a sign-in service that is busy is no expired sign-in.
        static void Renewal()
        {
            int posts = 0, status = 503;
            string retry = "17", error = null;
            GraphClient g = GraphClient.Resume(null, null, null, "refresh", "ada@contoso.com");
            g.ExpiredRetryMs = 0;
            g.Send = delegate (string url, string token, out int st, out string ra)
            {
                st = 200; ra = null;
                Dictionary<string, object> d = new Dictionary<string, object>();
                d["token"] = token;
                return d;
            };
            g.SendForm = delegate (string url, string form, out int st, out string ra)
            {
                posts++;
                st = status; ra = retry;
                Dictionary<string, object> d = new Dictionary<string, object>();
                if (error != null) d["error"] = error;
                if (status == 200) d["access_token"] = "new";
                return d;
            };
            GraphException ex = Fails(g);
            T.Check(ex is GraphWaitException && ex.Status == 503 && ex.RetryAfter == TimeSpan.FromSeconds(17), "renewal: HTTP 503 asks to wait as long as the service says");
            T.Check(!ex.Message.Contains("Sign in again") && g.SignedIn && g.RefreshToken == "refresh", "renewal: and the sign-in is kept");
            status = 500; retry = null; error = "server_error";
            ex = Fails(g);
            T.Check(ex is GraphWaitException && ex.RetryAfter == TimeSpan.FromSeconds(60), "renewal: an error of the service itself is one to wait for too");
            status = 429; error = null;
            T.Check(Fails(g) is GraphWaitException, "renewal: so is HTTP 429");
            status = 400; error = "invalid_grant";
            ex = Fails(g);
            T.Check(!(ex is GraphWaitException) && ex.Message == "The sign-in has expired. Sign in again. (invalid_grant)", "renewal: an expired sign-in still says so");
            error = "interaction_required";
            T.Check(Fails(g).Message.Contains("Sign in again"), "renewal: also when Microsoft wants the user");
            status = 200; error = null;
            T.Check((string)g.Get("https://graph.microsoft.com/v1.0/me")["token"] == "new" && posts == 6, "renewal: the next read works without a new sign-in");
        }

        static GraphException Fails(GraphClient g)
        {
            try { g.Get("https://graph.microsoft.com/v1.0/me"); }
            catch (GraphException ex) { return ex; }
            return new GraphException("no error");
        }

        // S-17: Back and Forward do not keep the devices that were opened before.
        static void History()
        {
            NavHistory nav = new NavHistory();
            object current = null;
            List<WeakReference> all = new List<WeakReference>();
            for (int i = 0; i < 10; i++) current = Visit(nav, all, i);
            GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
            int alive = all.FindAll(delegate (WeakReference w) { return w.IsAlive; }).Count;
            // The collector of Mono may keep the last one or two that are still on the stack.
            T.Check(nav.Count == 10 && alive <= 3, "back: 10 devices were opened, and their sessions are let go (" + alive + " left)");
            T.Check(nav.Current.IsShowing(current) && !nav.Current.IsShowing(new object()) && !nav.Current.IsShowing(null), "back: the one that is shown is known");
            T.Check(!nav.Back().IsShowing(current) && nav.Current.Target.Device == "PC8", "back: an earlier one is opened again from what is kept of it");
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        static object Visit(NavHistory nav, List<WeakReference> all, int i)
        {
            object engine = new byte[1024 * 1024];
            all.Add(new WeakReference(engine));
            RecentDevice r = new RecentDevice();
            r.Source = RecentSources.Agent; r.Device = "PC" + i; r.Id = "sessions/" + i;
            NavEntry n = NavEntry.ForDevice(r, r.Device);
            n.Shows(engine);
            nav.Visit(n);
            return engine;
        }

        // S-07: the selected row is found by its key; when it is gone, none is selected.
        static void Selection()
        {
            string[] a = { "PC1", "PC2", "PC3" }, b = { "PC0", "PC1", "PC2", "PC3" }, c = { "PC0", "PC1" };
            KeptRow k = new KeptRow();
            T.Check(k.Find(null, 3, delegate (int i) { return a[i]; }) == -1 && !k.Gone, "selection: nothing selected before, nothing now");
            T.Eq(2, k.Find("PC2", 4, delegate (int i) { return b[i]; }), "selection: the same device, one row lower");
            T.Check(k.Find("PC2", 2, delegate (int i) { return c[i]; }) == -1 && k.Gone, "selection: a device that is gone leaves nothing selected");
            T.Check(k.Find(null, 2, delegate (int i) { return c[i]; }) == -1 && k.Gone, "selection: also at the reads after it");
            T.Check(k.Find(null, 3, delegate (int i) { return a[i]; }) == 1 && !k.Gone, "selection: it is selected again when it comes back");
            k.Find("PC2", 2, delegate (int i) { return c[i]; });
            k.Forget();
            T.Check(k.Find(null, 3, delegate (int i) { return a[i]; }) == -1 && !k.Gone, "selection: not after another one was chosen");
            Finding f = new Finding(), g = new Finding();
            f.Kind = g.Kind = "Failed"; f.ItemKey = "app|1"; g.ItemKey = "app|2"; f.Title = g.Title = "Not installed";
            T.Check(KeptRow.FindingKey(f) != KeptRow.FindingKey(g), "selection: findings of two items are not the same");
            string dev = File.ReadAllText(Path.Combine("src", "Ui.V3Devices.cs")), list = File.ReadAllText(Path.Combine("src", "Ui.Overview.cs")), main = File.ReadAllText(Path.Combine("src", "Ui.MainForm.cs"));
            T.Check(dev.Contains("table.KeyOf = ") && list.Contains("table.KeyOf = ") && main.Contains("findings.KeyOf = "), "selection: Devices, the device list and Findings go by the key");
        }

        static void Order()
        {
            string[] v = { "1A", "10", "9", "", "2E3", "x" };
            foreach (string a in v)
                foreach (string b in v)
                {
                    T.Check(Math.Sign(CellOrder.Compare(a, b)) == -Math.Sign(CellOrder.Compare(b, a)), "order: " + a + " and " + b + " both ways");
                    foreach (string c in v)
                        if (CellOrder.Compare(a, b) < 0 && CellOrder.Compare(b, c) < 0) T.Check(CellOrder.Compare(a, c) < 0, "order: " + a + " < " + b + " < " + c);
                }
            T.Check(CellOrder.Compare("9", "10") < 0 && CellOrder.Compare("PC2", "pc10") > 0, "order: numbers by value, texts as before");
        }

        // S-08: the hint is set when the box gets its window, and again when Windows makes the window anew.
        static void Cue()
        {
            CueHint h = new CueHint();
            List<string> sent = new List<string>();
            List<Action> made = new List<Action>();
            Action<string> send = delegate (string t) { sent.Add(t); };
            Action<Action> watch = delegate (Action a) { made.Add(a); };
            h.Set("Search", false, send, watch);
            T.Eq(0, sent.Count, "hint: nothing to send to before the box has a window");
            made[0]();
            T.Check(sent.Count == 1 && sent[0] == "Search", "hint: set once the window is there");
            for (int i = 0; i < 5; i++) h.Set("Search " + i, false, send, watch);
            made[0]();
            T.Check(sent.Count == 2 && sent[1] == "Search 4" && made.Count == 1, "hint: set again for a new window with the last text, and the box is watched once");
            h.Set("Search 5", true, send, watch);
            T.Check(sent.Count == 3 && sent[2] == "Search 5" && made.Count == 1, "hint: sent at once when the window is there");
            T.Check(File.ReadAllText(Path.Combine("src", "Ui.Pages.cs")).Contains("CueText.Set(box, text,"), "hint: Draw.Cue uses it");
        }

        sealed class NoCatalog : IRemoteCatalog
        {
            public string Source { get { return "x"; } }
            public string Title { get { return "x"; } }
            public int RefreshSeconds { get { return 60; } }
            public List<RemoteDeployment> List(DateTime sinceUtc) { return new List<RemoteDeployment>(); }
            public IRemoteFeed Open(RemoteDeployment d) { return null; }
        }

        // S-10: the window can ask whether a source is connected while another thread connects.
        static void Connecting()
        {
            using (ManualResetEvent go = new ManualResetEvent(false))
            using (ManualResetEvent started = new ManualResetEvent(false))
            {
                CatalogSource s = new CatalogSource("Contoso", OverviewKinds.Sccm, delegate { started.Set(); go.WaitOne(10000); return new NoCatalog(); });
                T.Check(s.MustConnect, "connecting: a source nobody asked yet has to connect");
                Thread t = new Thread(delegate () { IRemoteCatalog c = s.Catalog; });
                t.Start();
                started.WaitOne(5000);
                Stopwatch w = Stopwatch.StartNew();
                T.Check(s.MustConnect && w.ElapsedMilliseconds < 1000, "connecting: the answer does not wait for the connection");
                go.Set();
                t.Join();
                T.Check(!s.MustConnect && s.Catalog != null, "connecting: once connected it opens at once");
            }
            T.Check(!new CatalogSource("Contoso", OverviewKinds.Agents, new NoCatalog()).MustConnect, "connecting: a source with its catalogue is ready");
            CatalogSource bad = new CatalogSource("Contoso", OverviewKinds.Sccm, delegate { throw new TimeoutException("CM01 did not answer"); });
            try { IRemoteCatalog c = bad.Catalog; } catch (TimeoutException) { }
            T.Check(bad.MustConnect, "connecting: a failed connection is tried again away from the window");
            string ui = File.ReadAllText(Path.Combine("src", "Ui.OverviewHost.cs"));
            T.Check(ui.Contains("if (cs != null && cs.MustConnect) { ConnectAndOpen(o, cs); return; }"), "connecting: opening a device asks first");
        }
    }
}
