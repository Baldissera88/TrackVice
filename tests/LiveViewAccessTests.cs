namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.Security.Cryptography;
    using System.Text;

    // Access policies, the local list of links, turning live view on and off, links, and what stays as it was.
    public static class LiveViewAccessTests
    {
        static readonly DateTime Now = new DateTime(2026, 12, 10, 8, 45, 0, DateTimeKind.Utc);

        static OwnStorage Own()
        {
            OwnStorage o = new OwnStorage();
            o.Account = DemoLiveWeb.Account;
            o.BlobEndpoint = DemoLiveWeb.Endpoint;
            o.Key = DemoLiveWeb.Key;
            return o;
        }

        static LiveViewAccount Acct()
        {
            LiveViewAccount a = new LiveViewAccount();
            a.Name = DemoLiveWeb.Account;
            a.BlobEndpoint = DemoLiveWeb.Endpoint;
            a.Key = DemoLiveWeb.Key;
            a.Id = DemoLiveWeb.AccountId;
            return a;
        }

        static AccessPolicy P(string id, string perm)
        {
            AccessPolicy p = new AccessPolicy();
            p.Id = id;
            p.Permission = perm;
            p.Start = "2026-01-01T00:00:00Z";
            p.Expiry = "2027-01-01T00:00:00Z";
            return p;
        }

        // The demo storage with containers and some policies there before.
        static DemoLiveWeb Web(params AccessPolicy[] onLive)
        {
            DemoLiveWeb w = new DemoLiveWeb();
            LiveViewPage.CreateContainer(w, Own(), LiveViewContract.LiveContainer, Now);
            LiveViewPage.CreateContainer(w, Own(), LiveViewContract.WebContainer, Now);
            if (onLive.Length > 0)
            {
                AclRead a = LiveViewAccess.Read(w, Own(), LiveViewContract.LiveContainer, Now);
                LiveViewAccess.Write(w, Own(), LiveViewContract.LiveContainer, new List<AccessPolicy>(onLive), a.LastModified, a.Policies, Now);
            }
            w.Calls.Clear();
            return w;
        }

        static bool Throws(Action a, string contains)
        {
            try { a(); return false; }
            catch (Exception ex) { return contains == null || ex.Message.Contains(contains); }
        }

        public static void Run()
        {
            Families();
            Policies();
            Generations();
            Signing();
            Links();
            Service();
            Compat();
        }

        static void Families()
        {
            PolicyFamily f = LiveViewAccess.Dev;
            T.Eq(3, f.Generation("live-dev-3"), "family: generation");
            T.Eq(0, f.Generation("live-dev"), "family: the base alone is not one");
            T.Eq(0, f.Generation("live-dev-03"), "family: no leading zero");
            T.Eq(0, f.Generation("live-dev-12345678"), "family: at most 7 digits");
            T.Eq(0, f.Generation("live-devx-1"), "family: another name");
            T.Eq(0, LiveViewAccess.CustA.Generation("live-cust-b-1"), "family: slot A is not slot B");
            List<AccessPolicy> have = new List<AccessPolicy> { P("live-dev-3", "r"), P("viewer", "rl") };
            string n;
            List<AccessPolicy> next = f.Next(have, Now, 0, out n);
            T.Eq("live-dev-4", n, "family: next generation");
            T.Eq(2, next.Count, "family: the old one replaced, the foreign kept");
            T.Eq("viewer", next[0].Id, "family: foreign first, unchanged");
            T.Eq("", next[1].Start + next[1].Expiry, "family: a live policy has no start and no end");
            T.Eq("r", next[1].Permission, "family: the permission");
            f.Next(have, Now, 9, out n);
            T.Eq("live-dev-10", n, "family: a name this PC used before is never used again");
            T.Check(LiveViewAccess.Page.Make(1, Now).Expiry == "2028-12-10T08:45:00Z", "family: the page policy ends after 2 years");
        }

        static void Policies()
        {
            // Setup on an empty container: four live policies and the page policy.
            DemoLiveWeb w = Web();
            LiveViewPolicies p = LiveViewAccess.Setup(w, Own(), Now, null, true);
            T.Eq("live-up-1", p.Up, "setup: live-up-1");
            T.Eq("live-dev-1", p.Dev, "setup: live-dev-1");
            T.Eq("live-cust-a-1", p.CustA, "setup: live-cust-a-1");
            T.Eq("live-cust-b-1", p.CustB, "setup: live-cust-b-1");
            T.Eq("page-1", p.Page, "setup: page-1");
            T.Eq(4, w.Policies(LiveViewContract.LiveContainer).Count, "setup: 4 policies on trackvice-live");
            // The page policy, and the device and customer readers mirrored read only for names.json (2.9.1).
            T.Eq("live-dev-1,live-cust-a-1,live-cust-b-1,page-1", string.Join(",", w.Policies(LiveViewContract.WebContainer).ToArray()), "setup: the page policy and 3 readers on trackvice-web");
            bool ius = false;
            foreach (WebCall c in w.Calls) if (c.Method == "PUT" && c.Url.Contains("comp=acl") && c.Headers.ContainsKey("If-Unmodified-Since")) ius = true;
            T.Check(ius, "setup: the ACL write is conditional (If-Unmodified-Since)");
            WebCall put = w.Calls.Find(delegate (WebCall c) { return c.Method == "PUT" && c.Url.Contains("comp=acl"); });
            T.Check(SharedKey.StringToSign(put, DemoLiveWeb.Account).Contains("\n" + put.Headers["If-Unmodified-Since"] + "\n"), "setup: If-Unmodified-Since is in the signed text");
            // Again: nothing changes, no link stops.
            w.Calls.Clear();
            LiveViewPolicies again = LiveViewAccess.Setup(w, Own(), Now, null, true);
            T.Eq("live-dev-1", again.Dev, "setup again: the same names");
            int writes = 0;
            foreach (WebCall c in w.Calls) if (c.Method == "PUT" && c.Url.Contains(LiveViewContract.LiveContainer + "?") && c.Url.Contains("comp=acl")) writes++;
            T.Eq(0, writes, "setup again: trackvice-live is not written");

            // One foreign policy: 5 in all, fine.
            w = Web(P("customer-own", "r"));
            LiveViewAccess.Setup(w, Own(), Now, null, true);
            List<string> names = w.Policies(LiveViewContract.LiveContainer);
            T.Eq(5, names.Count, "setup: 1 foreign + 4 = 5");
            T.Eq("customer-own", names[0], "setup: the foreign policy is kept");
            // Two foreign: refused, nothing written.
            w = Web(P("own-a", "r"), P("own-b", "rl"));
            T.Check(Throws(delegate { LiveViewAccess.Setup(w, Own(), Now, null); }, "own-a, own-b"), "setup: 2 foreign policies are refused, named");
            T.Eq(2, w.Policies(LiveViewContract.LiveContainer).Count, "setup: nothing written when refused");

            // Stop device links: live-dev-3 -> 4, the others byte-identical, foreign kept.
            w = Web(P("own-a", "r"), P("live-up-2", "cw"), P("live-dev-3", "r"), P("live-cust-a-1", "rl"), P("live-cust-b-5", "rl"));
            string before = Acl(w);
            string n = LiveViewAccess.StopDeviceLinks(w, Own(), Now, 0);
            T.Eq("live-dev-4", n, "stop devices: live-dev-4");
            string after = Acl(w);
            T.Check(after.Contains("<Id>own-a</Id><AccessPolicy><Start>2026-01-01T00:00:00Z</Start><Expiry>2027-01-01T00:00:00Z</Expiry><Permission>r</Permission></AccessPolicy>"), "stop devices: the foreign policy is byte-identical");
            foreach (string keep in new string[] { "live-up-2", "live-cust-a-1", "live-cust-b-5" }) T.Check(Part(before, keep) == Part(after, keep), "stop devices: " + keep + " unchanged");
            T.Check(!after.Contains("live-dev-3") && after.Contains("live-dev-4"), "stop devices: the old name is gone");
            // Slot A leaves slot B.
            n = LiveViewAccess.StopCustomerSlot(w, Own(), 'a', Now, 0);
            T.Eq("live-cust-a-2", n, "stop slot A: live-cust-a-2");
            T.Check(Acl(w).Contains("live-cust-b-5"), "stop slot A: slot B stays");
            LiveViewPolicies all = LiveViewAccess.StopAll(w, Own(), Now, null);
            T.Check(all.Dev == "live-dev-5" && all.CustA == "live-cust-a-3" && all.CustB == "live-cust-b-6" && all.Up == "live-up-2", "stop all: three new names, upload kept");
            n = LiveViewAccess.RenewUpload(w, Own(), Now, 0);
            T.Eq("live-up-3", n, "new upload link: live-up-3");
            // Turn off removes only live-* and page-*.
            AclRead wr = LiveViewAccess.Read(w, Own(), LiveViewContract.WebContainer, Now);
            LiveViewAccess.Write(w, Own(), LiveViewContract.WebContainer, new List<AccessPolicy> { P("page-1", "r"), P("web-own", "r") }, wr.LastModified, wr.Policies, Now);
            List<string> gone = LiveViewAccess.TurnOff(w, Own(), Now);
            T.Check(gone.Contains("page-1") && gone.Contains("live-up-3") && !gone.Contains("own-a") && !gone.Contains("web-own"), "turn off: only TrackVice's live policies");
            T.Check(w.Policies(LiveViewContract.LiveContainer).Count == 1 && w.Policies(LiveViewContract.LiveContainer)[0] == "own-a", "turn off: own-a stays");
            T.Check(w.Policies(LiveViewContract.WebContainer).Count == 1 && w.Policies(LiveViewContract.WebContainer)[0] == "web-own", "turn off: web-own stays");

            // Someone changed the policies in between: 412, nothing half-done.
            w = Web(P("live-dev-1", "r"));
            AclRead r = LiveViewAccess.Read(w, Own(), LiveViewContract.LiveContainer, Now);
            LiveViewAccess.Write(w, Own(), LiveViewContract.LiveContainer, new List<AccessPolicy> { P("live-dev-1", "r"), P("x", "r") }, r.LastModified, r.Policies, Now);
            T.Check(Throws(delegate { LiveViewAccess.Write(w, Own(), LiveViewContract.LiveContainer, new List<AccessPolicy>(), r.LastModified, r.Policies, Now); }, LiveViewAccess.Changed), "412: \"" + LiveViewAccess.Changed + "\"");
            T.Eq(2, w.Policies(LiveViewContract.LiveContainer).Count, "412: the policies stay as the other PC wrote them");
            T.Check(Throws(delegate { LiveViewAccess.Read(new DemoLiveWeb(), Own(), LiveViewContract.LiveContainer, Now); }, "Turn on live view again"), "read: a missing container says what to do");

            // The lifecycle rule joins the others.
            DemoLiveWeb arm = new DemoLiveWeb();
            LiveViewAccess.SetCleanup(new Arm(arm, delegate { return "t"; }), DemoLiveWeb.AccountId);
            WebCall rules = arm.Calls.FindLast(delegate (WebCall c) { return c.Method == "PUT" && c.Url.Contains("managementPolicies"); });
            T.Check(rules.Text.Contains("\"trackvice-cleanup\"") && rules.Text.Contains("\"trackvice-live-cleanup\"") && rules.Text.Contains("\"trackvice-live/\"") && !rules.Text.Contains("trackvice-live/d/") && rules.Text.Contains("\"daysAfterModificationGreaterThan\":7"), "cleanup: merged with trackvice-cleanup, 7 days, the whole trackvice-live container");
            LiveViewAccess.SetCleanup(new Arm(arm, delegate { return "t"; }), DemoLiveWeb.AccountId);
            rules = arm.Calls.FindLast(delegate (WebCall c) { return c.Method == "PUT" && c.Url.Contains("managementPolicies"); });
            T.Eq(1, Count(rules.Text, "trackvice-live-cleanup"), "cleanup: set twice, there once");
            T.Eq(true, LiveViewAccess.HasCleanup(new Arm(arm, delegate { return "t"; }), DemoLiveWeb.AccountId), "cleanup: found");
            T.Eq(null, LiveViewAccess.FirewallText(ImeJson.Parse("{\"properties\":{\"publicNetworkAccess\":\"Enabled\",\"networkAcls\":{\"defaultAction\":\"Allow\"}}}") as Dictionary<string, object>), "firewall: open");
            T.Check(LiveViewAccess.FirewallText(ImeJson.Parse("{\"properties\":{\"networkAcls\":{\"defaultAction\":\"Deny\"}}}") as Dictionary<string, object>) != null, "firewall: deny");
            T.Check(LiveViewAccess.FirewallText(ImeJson.Parse("{\"properties\":{\"publicNetworkAccess\":\"Disabled\"}}") as Dictionary<string, object>) != null, "firewall: public access off");
        }

        // A name is never used twice on an account, also after Turn off and from another PC (S3), and a write that
        // someone else changed in the same second is caught (S6).
        static void Generations()
        {
            DemoLiveWeb w = Web();
            LiveViewAccess.Setup(w, Own(), Now, null, true);
            LiveViewAccess.StopDeviceLinks(w, Own(), Now, 0);
            Dictionary<string, string> meta = LiveViewAccess.Metadata(w, Own(), Now);
            T.Eq("2", meta["tvgen_live_dev"], "generations: kept in the container's metadata");
            T.Eq("1", meta["tvgen_page"], "generations: the page too");
            LiveViewAccess.TurnOff(w, Own(), Now);
            LiveViewPolicies again = LiveViewAccess.Setup(w, Own(), Now, null);
            T.Eq("live-dev-3", again.Dev, "generations: after Turn off the old names never come back (another PC, no local list)");
            T.Eq("live-up-2", again.Up, "generations: upload");
            T.Eq("page-2", again.Page, "generations: page");
            // A container with no record and no policies, not made a moment ago: numbers start far away.
            DemoLiveWeb old = Web();
            LiveViewPolicies r = LiveViewAccess.Setup(old, Own(), Now, null, false);
            T.Check(LiveViewAccess.Dev.Generation(r.Dev) >= 1000 && LiveViewAccess.Up.Generation(r.Up) >= 1000, "generations: no record: a random start " + r.Dev);
            // Read back after the write.
            RacyWeb racy = new RacyWeb(Web());
            T.Check(Throws(delegate { LiveViewAccess.Setup(racy, Own(), Now, null, true); }, LiveViewAccess.Changed), "read back: a change in the same second is caught");
        }

        // Another PC writes the policies right after this one, within the same second.
        sealed class RacyWeb : IWeb
        {
            readonly DemoLiveWeb inner;
            bool done;
            public RacyWeb(DemoLiveWeb w) { inner = w; }
            public WebReply Send(WebCall c)
            {
                WebReply r = inner.Send(c);
                if (!done && c.Method == "PUT" && c.Url.Contains("comp=acl"))
                {
                    done = true;
                    AclRead a = LiveViewAccess.Read(inner, Own(), LiveViewContract.LiveContainer, Now);
                    List<AccessPolicy> l = new List<AccessPolicy>(a.Policies);
                    l.Add(P("other-pc", "r"));
                    WebCall x = new WebCall();
                    x.Method = "PUT";
                    x.Url = Own().BlobEndpoint + LiveViewContract.LiveContainer + "?restype=container&comp=acl";
                    x.ContentType = "application/xml";
                    x.Body = Encoding.UTF8.GetBytes(ContainerAcl.Xml(l));
                    inner.Send(x);
                }
                return r;
            }
        }

        static int Count(string s, string what)
        {
            int n = 0, i = 0;
            while ((i = s.IndexOf(what, i, StringComparison.Ordinal)) >= 0) { n++; i += what.Length; }
            return n;
        }

        static string Acl(DemoLiveWeb w)
        {
            return ContainerAcl.Xml(LiveViewAccess.Read(w, Own(), LiveViewContract.LiveContainer, Now).Policies);
        }

        static string Part(string xml, string id)
        {
            int i = xml.IndexOf("<Id>" + id + "</Id>", StringComparison.Ordinal);
            if (i < 0) return null;
            int e = xml.IndexOf("</SignedIdentifier>", i, StringComparison.Ordinal);
            return xml.Substring(i, e - i);
        }

        static void Signing()
        {
            // The page publish carries the headers the page needs.
            WebCall c = LiveViewPage.PublishCall(Own(), Encoding.UTF8.GetBytes("<!DOCTYPE html><meta name=\"tv-page\" content=\"2.8.0\">"));
            T.Eq("text/html; charset=utf-8", c.Headers["x-ms-blob-content-type"], "page: content type");
            T.Eq("no-cache", c.Headers["x-ms-blob-cache-control"], "page: no-cache");
            T.Eq("2.8.0", c.Headers["x-ms-meta-tvpage"], "page: tvpage");
            T.Eq(64, c.Headers["x-ms-meta-tvsha256"].Length, "page: tvsha256");
            T.Eq("https://contosotrackvice.blob.core.windows.net/trackvice-web/live/index.html", c.Url, "page: its place");
            // The agent's write.
            WebCall u = LiveViewUploader.Call("https://contosotrackvice.blob.core.windows.net/trackvice-live?sv=2022-11-02&st=a&se=b&sr=c&si=live-up-1&spr=https&sig=x", LiveViewFixtures.Did, new byte[] { 31, 139 }, new Dictionary<string, string> { { "n", "PC 1" } }, "0x8DD1");
            T.Eq("BlockBlob", u.Headers["x-ms-blob-type"], "put: block blob");
            T.Eq("application/json; charset=utf-8", u.Headers["x-ms-blob-content-type"], "put: JSON");
            T.Eq("gzip", u.Headers["x-ms-blob-content-encoding"], "put: gzip");
            T.Eq("no-cache", u.Headers["x-ms-blob-cache-control"], "put: no-cache");
            T.Eq("\"0x8DD1\"", u.Headers["If-Match"], "put: If-Match quoted");
            T.Eq("PC%201", u.Headers["x-ms-meta-n"], "put: metadata escaped");
            T.Eq("2022-11-02", u.Headers["x-ms-version"], "put: x-ms-version");
            T.Check(!LiveViewUploader.Call(u.Url.Substring(0, u.Url.IndexOf("/d/")) + "?sv=1&sig=x", LiveViewFixtures.Did, new byte[0], null, null).Headers.ContainsKey("If-Match"), "put: no If-Match on the first write");
        }

        static void Links()
        {
            LiveViewLinks l = new LiveViewLinks();
            LiveLink a = new LiveLink();
            a.Id = "ABCDEF"; a.Scope = "device"; a.Did = LiveViewFixtures.Did; a.Device = "PC1"; a.Policy = "live-dev-3"; a.CreatedUtc = Now.AddHours(-1); a.ExpiresUtc = Now.AddHours(23); a.Note = "Anna"; a.Link = "https://x/#tvl1.AAA";
            LiveLink b = new LiveLink();
            b.Id = "GHIJKL"; b.Scope = "device"; b.Did = "a71c0e5d9b2f4a6c8e1d3b5f7a9c2e4d"; b.Device = "PC2"; b.Policy = "live-dev-3"; b.CreatedUtc = Now.AddDays(-2); b.ExpiresUtc = Now.AddHours(-1);
            LiveLink c = new LiveLink();
            c.Id = "MNOPQR"; c.Scope = "customer"; c.Slot = "a"; c.Policy = "live-cust-a-1"; c.CreatedUtc = Now.AddDays(-1); c.ExpiresUtc = Now.AddDays(6);
            l.Add(b); l.Add(c); l.Add(a);
            List<string> pol = new List<string> { "live-dev-3", "live-cust-a-2" };
            T.Eq(LiveLinkState.Active, a.StateAt(Now, pol), "links: active");
            T.Eq(LiveLinkState.Expired, b.StateAt(Now, pol), "links: expired");
            T.Eq(LiveLinkState.Stopped, c.StateAt(Now, pol), "links: stopped when its policy is gone");
            T.Eq(LiveLinkState.Active, c.StateAt(Now, null), "links: policies not known: only time counts");
            T.Eq(1, l.ForDevice(LiveViewFixtures.Did, Now, pol).Count, "links: this device's active links");
            T.Check(l.Slot("a", Now, pol) == null && l.Slot("a", Now, null) == c, "links: slot");
            T.Eq(2, l.Generations.Count, "links: generations seen");
            T.Eq(3, l.Generations["live-dev"], "links: live-dev 3 seen");
            LiveViewLinks back = LiveViewLinks.Parse(l.ToJson());
            T.Eq(3, back.Links.Count, "links: round trip");
            T.Eq("Anna", back.Links[0].Note, "links: note back");
            T.Eq(a.ExpiresUtc, back.Links[0].ExpiresUtc, "links: expiry back");
            T.Eq(3, back.Generations["live-dev"], "links: generations back");
            T.Eq(0, LiveViewLinks.Parse("{\"links\":[{\"id\":\"bad id\"}]}").Links.Count, "links: a bad ID is dropped");
            T.Eq(0, LiveViewLinks.Parse("garbage").Links.Count, "links: garbage reads as nothing");
            MemorySecrets sec = new MemorySecrets();
            l.Save(sec, "Contoso");
            T.Eq(3, LiveViewLinks.Load(sec, "Contoso").Links.Count, "links: kept with the secrets");
            T.Check(sec.Values.ContainsKey("LiveLinks.Contoso"), "links: under LiveLinks.<customer>");
            // Clean: the expired one notes its end, and goes 30 days later.
            T.Eq(0, l.Clean(Now, pol), "links: nothing forgotten yet");
            T.Eq(b.ExpiresUtc, b.EndedUtc.Value, "links: ended at its expiry");
            T.Eq(Now, c.EndedUtc.Value, "links: a stopped link ended when seen stopped");
            T.Eq(2, l.Clean(Now.AddDays(30).AddHours(12), pol), "links: forgotten 30 days after they ended");
            T.Eq(1, l.Links.Count, "links: the one that ended later is kept");
            // Re-issue after a group stop: same IDs, same ends, new policy.
            l = new LiveViewLinks();
            a.EndedUtc = null;
            LiveViewFragment f = new LiveViewFragment();
            f.Scope = "d"; f.Id = a.Id; f.Blob = LiveViewContract.BlobOf(a.Did); f.View = "t";
            f.Query = LiveViewSas.Device("contosotrackvice", a.Did, "live-dev-3", Now.AddMinutes(-15), a.ExpiresUtc, Now, DemoLiveWeb.Key);
            a.Link = LiveViewLink.Compose("https://p/x.html?sig=1", LiveViewLink.Encode(f));
            l.Add(a);
            LiveLink d = new LiveLink();
            d.Id = "STUVWX"; d.Scope = "device"; d.Did = "a71c0e5d9b2f4a6c8e1d3b5f7a9c2e4d"; d.Policy = "live-dev-3"; d.CreatedUtc = Now; d.ExpiresUtc = Now.AddDays(2);
            l.Add(d);
            List<LiveLink> re = l.Reissue(new string[] { "ABCDEF" }, "live-dev-4", "https://p/x.html?sig=2", delegate (string did, DateTime exp)
            {
                return LiveViewSas.Device("contosotrackvice", did, "live-dev-4", Now.AddMinutes(-15), exp, Now, DemoLiveWeb.Key);
            }, Now);
            T.Eq(1, re.Count, "reissue: the ticked link only");
            string why;
            LiveViewFragment nf = LiveViewLink.Decode(re[0].Link, out why);
            T.Check(nf != null, "reissue: a valid link " + why);
            T.Eq("ABCDEF", nf.Id, "reissue: same ID");
            T.Eq(a.ExpiresUtc, nf.ExpiresUtc.Value, "reissue: same end");
            T.Eq("live-dev-4", nf.Policy, "reissue: the new policy");
            T.Eq("t", nf.View, "reissue: the same view");
            T.Check(re[0].Link.StartsWith("https://p/x.html?sig=2#"), "reissue: the current page link");
            T.Eq("live-dev-3", d.Policy, "reissue: an unticked link keeps its old (stopped) policy");
        }

        static void Service()
        {
            using (RSACryptoServiceProvider key = UpdateKeys.Create())
            {
                DemoLiveWeb w = new DemoLiveWeb();
                string code = LiveViewDemo.Code(key);
                LiveViewPlace place = LiveViewPlace.Of(code, null);
                T.Eq(LiveViewPlace.Customer, place.Kind, "service: customer storage");
                LiveViewConfig cfg = LiveViewConfig.New("Contoso");
                LiveViewLinks links = new LiveViewLinks();
                byte[] page = Encoding.UTF8.GetBytes("<!DOCTYPE html><html><head><meta name=\"tv-page\" content=\"2.8.0\"></head></html>");
                Arm arm = new Arm(w, delegate { return "t"; });
                using (RSACryptoServiceProvider other = UpdateKeys.Create())
                    T.Check(Throws(delegate { LiveViewService.TurnOn(arm, w, Acct(), place, cfg.Copy(), other, links, page, "Contoso", Now, null); }, "another update signature"), "service: another update key is refused");
                List<string> steps = new List<string>();
                LiveViewTurnOn on = LiveViewService.TurnOn(arm, w, Acct(), place, cfg, key, links, page, "Contoso", Now, delegate (string step) { steps.Add(step); });
                T.Check(cfg.On && cfg.Salt != null && cfg.Account == DemoLiveWeb.Account, "service: on, with a salt");
                T.Check(steps.Count >= 5, "service: says each step");
                T.Check(w.Has(LiveViewContract.WebContainer, LiveViewContract.PageBlob), "service: the page is published");
                T.Check(w.Has(Arm.AgentFiles, LiveViewSettings.Name), "service: live.json is published");
                int pageAt = w.Calls.FindIndex(delegate (WebCall c) { return c.Method == "PUT" && c.Url.Contains("/live/index.html"); });
                int jsonAt = w.Calls.FindIndex(delegate (WebCall c) { return c.Method == "PUT" && c.Url.Contains("/agent/live.json"); });
                int ruleAt = w.Calls.FindIndex(delegate (WebCall c) { return c.Method == "PUT" && c.Url.Contains("managementPolicies"); });
                T.Check(ruleAt >= 0 && ruleAt < pageAt && pageAt < jsonAt, "service: the cleanup rule, then the page, then live.json");
                CustomerCode cc = CustomerCode.Parse(code);
                LiveViewSettings s;
                T.Eq(null, LiveViewSettings.Refuse(w.Get(Arm.AgentFiles, LiveViewSettings.Name), cc.Key, DateTime.MinValue, cc.Agent, cc.Upload, Now, out s), "service: the agents follow the published live.json");
                T.Eq(on.Upload, s.Upload, "service: with the upload link");
                T.Check(on.PageUrl.Contains("si=page-1"), "service: page link");
                // A device link of a 2.8 agent, and of an older one.
                LiveShareTarget t = new LiveShareTarget();
                t.Sid = LiveViewFixtures.Sid; t.Device = "CONTOSO-LT0417"; t.LiveId = LiveViewFixtures.Did; t.AgentVersion = "2.8.0";
                LiveLink dl = LiveViewService.DeviceLink(w, Acct(), cfg, t, 24, "s", "Anna", links, page, Now);
                string why;
                LiveViewFragment f = LiveViewLink.Decode(dl.Link, out why);
                T.Check(f != null && f.Blob == "d/" + LiveViewFixtures.Did + ".json" && !f.Old && f.Policy == "live-dev-1", "service: device link to the device's blob " + why);
                T.Eq(Now.AddHours(24), dl.ExpiresUtc, "service: ends in 24 h");
                T.Check(dl.Link.StartsWith(DemoLiveWeb.Endpoint + "trackvice-web/live/index.html?sv="), "service: on the page");
                T.Check(Throws(delegate { LiveViewService.DeviceLink(w, Acct(), cfg, t, 25, "s", "", links, page, Now); }, null), "service: only the hours offered");
                t.LiveId = null; t.AgentVersion = "2.7.2";
                LiveLink old = LiveViewService.DeviceLink(w, Acct(), cfg, t, 8, "s", "", links, page, Now);
                LiveViewFragment of = LiveViewLink.Decode(old.Link, out why);
                T.Check(of != null && of.Old && of.Blob == "d/" + LiveViewId.ForSession(LiveViewId.Salt(cfg.Salt), LiveViewFixtures.Sid) + ".json", "service: an older agent: session-form blob and o:1");
                // Customer links: slot A, then replace it.
                LiveLink ca = LiveViewService.CustomerLink(w, Acct(), "a", 7, "Wall", links, page, Now);
                T.Check(LiveViewLink.Decode(ca.Link, out why).Policy == "live-cust-a-1", "service: slot A");
                LiveLink ca2 = LiveViewService.CustomerLink(w, Acct(), "a", 30, "Wall 2", links, page, Now);
                T.Eq("live-cust-a-2", LiveViewLink.Decode(ca2.Link, out why).Policy, "service: replacing slot A stops the old one first");
                T.Check(w.Policies(LiveViewContract.LiveContainer).Contains("live-cust-b-1"), "service: slot B untouched");
                T.Check(Throws(delegate { LiveViewService.CustomerLink(w, Acct(), "b", 14, "", links, page, Now); }, null), "service: only 1, 7 or 30 days");
                // Stop device links, sign one again.
                List<LiveLink> re = LiveViewService.StopDeviceLinks(w, Acct(), links, new string[] { dl.Id }, Now);
                T.Eq(1, re.Count, "service: one signed again");
                T.Eq("live-dev-2", LiveViewLink.Decode(re[0].Link, out why).Policy, "service: with live-dev-2");
                // A changed page is replaced at the next link.
                w.Calls.Clear();
                LiveViewService.DeviceLink(w, Acct(), cfg, t, 8, "s", "", links, Encoding.UTF8.GetBytes("<!DOCTYPE html><meta name=\"tv-page\" content=\"2.8.1\">"), Now);
                T.Check(w.Calls.Exists(delegate (WebCall c) { return c.Method == "PUT" && c.Url.Contains("/live/index.html"); }), "service: a different page is published with the link");
                w.Calls.Clear();
                LiveViewService.DeviceLink(w, Acct(), cfg, t, 8, "s", "", links, Encoding.UTF8.GetBytes("<!DOCTYPE html><meta name=\"tv-page\" content=\"2.8.1\">"), Now);
                T.Check(!w.Calls.Exists(delegate (WebCall c) { return c.Method == "PUT" && c.Url.Contains("/live/index.html"); }), "service: the same page is not published again");
                // New upload link.
                string up2 = LiveViewService.NewUpload(w, Acct(), cfg, key, links, Now.AddMinutes(1));
                T.Check(up2.Contains("si=live-up-2"), "service: new upload link live-up-2");
                T.Eq(null, LiveViewSettings.Refuse(w.Get(Arm.AgentFiles, LiveViewSettings.Name), cc.Key, Now, cc.Agent, cc.Upload, Now.AddMinutes(1), out s), "service: live.json has the new link");
                T.Eq(up2, s.Upload, "service: the agents get the new upload link");
                // Turn off.
                List<string> done = LiveViewService.TurnOff(w, Acct(), cfg, key, Now.AddMinutes(2));
                T.Check(!cfg.On && done.Count == 4, "service: off");
                T.Check(!w.Has(LiveViewContract.WebContainer, LiveViewContract.PageBlob), "service: the page is deleted");
                T.Eq(0, w.Policies(LiveViewContract.LiveContainer).Count, "service: no live policy left");
                T.Eq(null, LiveViewSettings.Refuse(w.Get(Arm.AgentFiles, LiveViewSettings.Name), cc.Key, Now, cc.Agent, cc.Upload, Now.AddMinutes(2), out s), "service: live.json off is followed");
                T.Check(!s.On, "service: and says off");
                T.Check(LiveViewService.Message(dl, "Contoso").Contains(dl.Link) && LiveViewService.Notice("Contoso", Now, true).Contains("all device links of Contoso"), "service: message and notice");
                // Publish agent update: the page first, for customers with live view on in the places.
                UpdateLocation loc = new UpdateLocation();
                loc.Key = "x";
                loc.Customers.Add("Contoso");
                Customer cu = new Customer();
                cu.Name = "Contoso";
                cu.Live = LiveViewConfig.New("Contoso");
                cu.Live.On = true;
                Customer offc = new Customer();
                offc.Name = "Fabrikam";
                List<string> lines = LiveViewPublish.PagesFirst(new List<UpdateLocation> { loc }, new Customer[] { cu, offc }, delegate (Customer c) { return c.Name == "Contoso" ? Acct() : null; }, w, page, Now);
                T.Eq(1, lines.Count, "publish: one line for the live customer");
                T.Check(lines[0].Contains("published") && w.Has(LiveViewContract.WebContainer, LiveViewContract.PageBlob), "publish: the page is published: " + lines[0]);
                lines = LiveViewPublish.PagesFirst(new List<UpdateLocation> { loc }, new Customer[] { cu }, delegate (Customer c) { return null; }, w, page, Now);
                T.Check(lines[0].Contains("needs a sign-in"), "publish: no sign-in at hand: says when it follows");
            }
        }

        // Customers and storage set up before 2.8 stay as they were.
        static void Compat()
        {
            using (RSACryptoServiceProvider key = UpdateKeys.Create())
            {
                // Hosted storage: coming later.
                MemorySecrets sec = YourStorageTests_Hosted();
                OwnStorage own = OwnStorage.Load(sec);
                CustomerCode hc = new CustomerCode();
                hc.Upload = PolicySas.Container(own.BlobEndpoint, own.Account, "tv-contoso-1a2b", "upload-2", DemoLiveWeb.Key);
                hc.Agent = PolicySas.Container(own.BlobEndpoint, own.Account, Arm.AgentFiles, "agent-read-2", DemoLiveWeb.Key);
                hc.Key = UpdateKeys.PublicKey(key);
                LiveViewPlace hp = LiveViewPlace.Of(hc.ToString(), own);
                T.Eq(LiveViewPlace.Hosted, hp.Kind, "compat: Hosted storage");
                T.Check(hp.Later && hp.Problem("Contoso") == Features.LiveHostedLater, "compat: Hosted storage says coming later");
                // Advanced: uploads in the customer's Azure, updates from Hosted storage.
                CustomerCode adv = CustomerCode.Parse(LiveViewDemo.Code(key));
                adv.Agent = hc.Agent;
                T.Eq(LiveViewPlace.Hosted, LiveViewPlace.Of(adv.ToString(), own).Kind, "compat: agent-read in Hosted storage is coming later too");
                T.Eq(LiveViewPlace.NoCode, LiveViewPlace.Of(null, own).Kind, "compat: no customer code");
                T.Check(LiveViewPlace.Of(null, own).Problem("Contoso").Contains("no customer code"), "compat: says so");
                CustomerCode share = new CustomerCode();
                share.Upload = "https://files.contoso.example/trackvice?token=x";
                share.Agent = "https://files.contoso.example/agent?token=x";
                share.Key = hc.Key;
                T.Eq(LiveViewPlace.Other, LiveViewPlace.Of(share.ToString(), null).Kind, "compat: an upload elsewhere has no live view");
                // The Customers menu: Live view... after Publish agent update, greyed out for Hosted storage.
                List<DeviceMenuEntry> m = DeviceMenu.ForCustomers("Contoso", true, true);
                int pub = m.FindIndex(delegate (DeviceMenuEntry e) { return e.Id == DeviceMenu.Publish; });
                T.Check(pub >= 0 && m[pub + 1].Id == DeviceMenu.LiveView && m[pub + 1].Later && m[pub + 1].LiveLater, "compat: Live view... after Publish, coming later for Hosted storage");
                T.Check(!DeviceMenu.ForCustomers("Contoso", true, false).Find(delegate (DeviceMenuEntry e) { return e.Id == DeviceMenu.LiveView; }).Later, "compat: offered for customer storage");
                T.Check(DeviceMenu.ForCustomers(null, true).Find(delegate (DeviceMenuEntry e) { return e.Id == DeviceMenu.LiveView; }) == null, "compat: not without a customer in use");
                // A customer book from 2.7 has no Live, and reads as before; one with Live keeps it.
                MemoryCustomerStorage store = new MemoryCustomerStorage();
                CustomerBook b = new CustomerBook(store, new DpapiFree());
                Customer c = new Customer();
                c.Name = "Contoso";
                b.Add(c);
                b.Save();
                T.Check(store.Document.IndexOf("Live", StringComparison.Ordinal) < 0, "compat: a customer without live view writes no Live field");
                CustomerBook b2 = new CustomerBook(store, new DpapiFree());
                b2.Load();
                T.Check(b2.Find("Contoso").Live == null && !b2.Find("Contoso").LiveOn, "compat: an old book reads with live view off");
                Customer withLive = b2.Find("Contoso").Copy();
                withLive.Live = LiveViewConfig.New("Contoso");
                withLive.Live.On = true;
                b2.Update("Contoso", withLive);
                b2.Save();
                CustomerBook b3 = new CustomerBook(store, new DpapiFree());
                b3.Load();
                T.Check(b3.Find("Contoso").LiveOn && b3.Find("Contoso").Live.Salt == withLive.Live.Salt, "compat: the live settings are kept");
                Customer copy = b3.Find("Contoso").Copy();
                copy.Live.User = "full";
                T.Eq("hide", b3.Find("Contoso").Live.User, "compat: a copy does not change the book");
                string bad = store.Document.Replace("\"User\":\"hide\"", "\"User\":\"upn\"");
                store.Document = bad;
                CustomerBook b4 = new CustomerBook(store, new DpapiFree());
                b4.Load();
                T.Eq("hide", b4.Find("Contoso").Live.User, "compat: a value that is not allowed reads as the default");
                // An agent from before 2.8 has no liveid; a 2.8 agent's session list has it.
                Session s = LiveViewFixtures.AutopilotRunning();
                T.Check(!AgentData.Summary(s, LiveViewFixtures.Now, false).ContainsKey(AgentData.LiveIdMeta), "compat: no liveid without the live view");
                s.SetInfo(Agent.LiveIdInfo, LiveViewFixtures.Did);
                T.Eq(LiveViewFixtures.Did, AgentData.Summary(s, LiveViewFixtures.Now, false)[AgentData.LiveIdMeta], "compat: liveid in the session list");
                s.SetInfo(Agent.LiveIdInfo, "not a did");
                T.Check(!AgentData.Summary(s, LiveViewFixtures.Now, false).ContainsKey(AgentData.LiveIdMeta), "compat: only a did is written");
                StoreEntry e2 = new StoreEntry();
                e2.Name = "sessions/x.json.gz";
                e2.Meta[AgentData.LiveIdMeta] = LiveViewFixtures.Did;
                e2.Meta["computer"] = "PC1";
                T.Eq("PC1", AgentData.ToDeployment(e2, LiveViewFixtures.Now).Device, "compat: a viewer reads a session list with liveid as before");
                T.Check(Features.LiveView, "compat: the release switch is on");
            }
        }

        sealed class DpapiFree : ICustomerProtector
        {
            public string Protect(string plain) { return plain; }
            public string Unprotect(string stored) { return stored; }
        }

        static MemorySecrets YourStorageTests_Hosted()
        {
            MemorySecrets s = new MemorySecrets();
            AzureAccount a = new AzureAccount();
            a.Name = "fabrikamhosted";
            a.BlobEndpoint = "https://fabrikamhosted.blob.core.windows.net/";
            a.Location = "westeurope";
            OwnStorage o = OwnStorage.Make(a, DemoLiveWeb.Key, "Fabrikam", LiveViewFixtures.Now);
            o.Save(s);
            return s;
        }
    }
}
