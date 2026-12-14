namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;

    // How long a customer's storage keeps its data (2.9.2): the choice, TrackVice's own lifecycle rules, Check my setup.
    public static class RetentionTests
    {
        sealed class Web : IWeb
        {
            public readonly List<WebCall> Calls = new List<WebCall>();
            public string Rules = null;
            public int PutStatus = 200;

            public WebReply Send(WebCall c)
            {
                Calls.Add(c);
                if (c.Url.Contains("/managementPolicies/default"))
                {
                    if (c.Method == "GET") return Rules == null ? new WebReply(404, "{}") : new WebReply(200, Rules);
                    if (c.Method == "PUT") { if (PutStatus == 200) Rules = c.Text; return new WebReply(PutStatus, "{}"); }
                }
                return new WebReply(404, "{}");
            }

            public WebCall LastPut()
            {
                return Calls.FindLast(delegate (WebCall c) { return c.Method == "PUT"; });
            }
        }

        sealed class Plain : ICustomerProtector
        {
            public string Protect(string plain) { return "p:" + plain; }
            public string Unprotect(string stored) { return stored.Substring(2); }
        }

        const string Account = "/subscriptions/4f6c2e1a-9b3d-4c7e-8a51-2d9f0b6e3c71/resourceGroups/rg-trackvice/providers/Microsoft.Storage/storageAccounts/contosotrackvice";
        const string Other = "{\"enabled\":true,\"name\":\"keep-other\",\"type\":\"Lifecycle\",\"definition\":{\"actions\":{\"baseBlob\":{\"tierToCool\":{\"daysAfterModificationGreaterThan\":7}}},\"filters\":{\"blobTypes\":[\"blockBlob\"]}}}";

        static int Count(string s, string part)
        {
            int n = 0, i = 0;
            while ((i = s.IndexOf(part, i, StringComparison.Ordinal)) >= 0) { n++; i += part.Length; }
            return n;
        }

        static string Flat(string s)
        {
            return System.Text.RegularExpressions.Regex.Replace(s ?? "", "\\r?\\n\\s*", "").Replace("\": ", "\":");
        }

        static string Policy(params string[] rules)
        {
            return "{\"properties\":{\"policy\":{\"rules\":[" + string.Join(",", rules) + "]}}}";
        }

        public static void Run()
        {
            Choices();
            Rules();
            Apply();
            Customers();
            Check();
            Wizard();
        }

        static void Choices()
        {
            T.Eq("30,90,180,365", string.Join(",", Array.ConvertAll(Retention.SessionChoices, delegate (int d) { return d.ToString(); })), "retention: session choices");
            T.Eq("7,30", string.Join(",", Array.ConvertAll(Retention.LiveChoices, delegate (int d) { return d.ToString(); })), "retention: live choices");
            T.Eq(400, Retention.HistoryDays, "retention: history kept 400 days");
            Customer c = new Customer();
            T.Eq(30, Retention.SessionDays(c), "retention: a customer of 2.9.1 keeps 30 days");
            T.Eq(7, Retention.LiveDays(c), "retention: and 7 days of live summaries");
            c.KeepDays = 180; c.LiveKeepDays = 30;
            T.Eq(180, Retention.SessionDays(c), "retention: the choice is used");
            T.Eq(30, Retention.LiveDays(c), "retention: the live choice is used");
            c.KeepDays = 45; c.LiveKeepDays = 14;
            T.Eq(30, Retention.SessionDays(c), "retention: a value that is not a choice falls back to 30");
            T.Eq(7, Retention.LiveDays(c), "retention: a live value that is not a choice falls back to 7");
            T.Eq(0, Retention.CleanSession(-5), "retention: a negative value is not a choice");
            T.Eq("1 year", Retention.Days(365), "retention: a year reads as a year");
            T.Check(Retention.Text(90, 7).Contains("90 days") && Retention.Text(90, 7).Contains("13 months"), "retention: the text names the days and the history");
            T.Check(Retention.UserNote.Contains("user names"), "retention: the note says logs can hold user names");
        }

        static List<object> Parse(string policy)
        {
            Dictionary<string, object> d = ImeJson.Parse(policy) as Dictionary<string, object>;
            return ImeJson.Get(ImeJson.Get(ImeJson.Get(d, "properties") as Dictionary<string, object>, "policy") as Dictionary<string, object>, "rules") as List<object>;
        }

        static void Rules()
        {
            List<object> have = Parse(Policy(Other, SetupJson.Write(Arm.CleanupRule(30))));
            List<object> m = Retention.Merge(have, 90, 0, false);
            string t = SetupJson.Write(m);
            T.Eq(1, Count(t, "\"name\":\"keep-other\""), "merge: another rule is kept");
            T.Check(t.IndexOf("keep-other", StringComparison.Ordinal) < t.IndexOf("trackvice-cleanup", StringComparison.Ordinal), "merge: in its place");
            T.Eq(1, Count(t, "\"name\":\"trackvice-cleanup\""), "merge: the cleanup rule is replaced, not doubled");
            T.Check(t.Contains("\"daysAfterModificationGreaterThan\":90"), "merge: sessions and logs after 90 days");
            T.Eq(1, Count(t, "\"name\":\"trackvice-history\""), "merge: the history rule is added");
            T.Check(t.Contains("\"prefixMatch\":[\"trackvice/history/\"]") && t.Contains("\"daysAfterModificationGreaterThan\":400"), "merge: history after 400 days in its own prefix");
            T.Eq(0, Count(t, "trackvice-live-cleanup"), "merge: no live rule without live view");
            T.Eq(1, Count(SetupJson.Write(Retention.Merge(have, 90, 30, true)), "trackvice-live-cleanup"), "merge: live view on adds the live rule");
            List<object> withLive = Parse(Policy(Other, SetupJson.Write(LiveViewAccess.CleanupRule())));
            string lt = SetupJson.Write(Retention.Merge(withLive, 30, 30, false));
            T.Eq(1, Count(lt, "trackvice-live-cleanup"), "merge: a live rule that is there is replaced");
            T.Check(lt.Contains("\"prefixMatch\":[\"trackvice-live/\"]") && lt.Contains("\"daysAfterModificationGreaterThan\":30"), "merge: live summaries after 30 days");
            T.Check(SetupJson.Write(Retention.Merge(withLive, 30, 0, false)).Contains("\"daysAfterModificationGreaterThan\":7"), "merge: live days 0 leaves the live rule as it is");
            T.Eq(2, Retention.Merge(null, 30, 0, false).Count, "merge: an account without rules gets the two");
            T.Eq(1, Count(SetupJson.Write(Retention.Merge(Retention.Merge(have, 90, 30, true), 90, 30, true)), "trackvice-history"), "merge: twice is the same");

            RetentionRules r = Retention.Read(Retention.Merge(have, 180, 30, true));
            T.Eq(180, r.Sessions, "read: sessions days");
            T.Eq(400, r.History, "read: history days");
            T.Eq(30, r.Live, "read: live days");
            T.Eq(1, r.Others, "read: the other rule is counted");
            T.Eq(0, Retention.Differences(r, 180, 30, true).Count, "read: nothing differs");
            List<string> diff = Retention.Differences(Retention.Read(have), 90, 7, false);
            T.Eq(2, diff.Count, "differ: days and the missing history rule");
            T.Check(diff[0].Contains("after 30 days, not after the 90 days chosen"), "differ: says the days");
            T.Check(diff[1].Contains("trackvice-history is missing"), "differ: says the history rule is missing");
            string off = "{\"enabled\":false,\"name\":\"trackvice-cleanup\",\"type\":\"Lifecycle\",\"definition\":{\"actions\":{\"baseBlob\":{\"delete\":{\"daysAfterModificationGreaterThan\":30}}},\"filters\":{\"blobTypes\":[\"blockBlob\"],\"prefixMatch\":[\"trackvice/sessions/\",\"trackvice/logs/\"]}}}";
            T.Eq(-1, Retention.Read(Parse(Policy(off))).Sessions, "read: a rule turned off is not as TrackVice makes it");
            string narrow = "{\"enabled\":true,\"name\":\"trackvice-cleanup\",\"type\":\"Lifecycle\",\"definition\":{\"actions\":{\"baseBlob\":{\"delete\":{\"daysAfterModificationGreaterThan\":30}}},\"filters\":{\"blobTypes\":[\"blockBlob\"],\"prefixMatch\":[\"trackvice/sessions/\"]}}}";
            T.Eq(-1, Retention.Read(Parse(Policy(narrow))).Sessions, "read: a rule that leaves the logs out is not as TrackVice makes it");
            T.Check(Retention.Differences(Retention.Read(Parse(Policy(narrow))), 30, 7, false)[0].Contains("not as TrackVice makes it"), "differ: a changed rule is named");
            T.Eq(0, Retention.Read(null).Sessions, "read: no rules, nothing found");
            T.Check(Retention.Differences(Retention.Read(have), 30, 7, true).Exists(delegate (string s) { return s.Contains("trackvice-live-cleanup is missing"); }), "differ: live view on without its rule");
            T.Check(SetupJson.Write(LiveViewAccess.CleanupRule(30)).Contains("\"daysAfterModificationGreaterThan\":30"), "live rule: 30 days can be made");
            T.Check(SetupJson.Write(LiveViewAccess.CleanupRule()).Contains("\"daysAfterModificationGreaterThan\":7"), "live rule: 7 days as before");
        }

        static void Apply()
        {
            Web w = new Web();
            w.Rules = Policy(Other, SetupJson.Write(Arm.CleanupRule(30)));
            Arm arm = new Arm(w, delegate { return "t"; });
            Retention.Apply(arm, Account, 365, 30, true);
            string p = w.LastPut().Text;
            T.Check(p.Contains("keep-other") && p.Contains("\"daysAfterModificationGreaterThan\":365") && p.Contains("trackvice-history") && p.Contains("trackvice-live-cleanup"), "apply: other rule kept, three rules set");
            T.Check(w.LastPut().Url.StartsWith(Arm.Base + Account + "/managementPolicies/default?api-version=", StringComparison.Ordinal), "apply: the account's policy");
            int calls = w.Calls.Count;
            bool threw = false;
            try { Retention.Apply(arm, Account, 45, 7, false); } catch (SetupException) { threw = true; }
            T.Check(threw && w.Calls.Count == calls, "apply: days that are not a choice are refused before anything is sent");
            threw = false;
            try { Retention.Apply(arm, Account, 30, 14, false); } catch (SetupException) { threw = true; }
            T.Check(threw, "apply: live days that are not a choice are refused");
            w.PutStatus = 403;
            threw = false;
            try { Retention.Apply(arm, Account, 30, 7, false); } catch (SetupException ex) { threw = ex.Message.Contains("Storage Account Contributor"); }
            T.Check(threw, "apply: a refusal says the role");

            // The setup's rule: sessions and logs, and from 2.9.2 the history rule too.
            Web s = new Web();
            s.Rules = Policy(Other);
            new Arm(s, delegate { return "t"; }).SetCleanup(new AzureAccount { Id = Account, Name = "contosotrackvice" }, 90);
            string sp = s.LastPut().Text;
            T.Check(sp.Contains("keep-other") && sp.Contains("\"daysAfterModificationGreaterThan\":90") && sp.Contains("trackvice-history") && !sp.Contains("trackvice-live-cleanup"), "setup: cleanup and history rules, others kept");
            NewCustomerRun run = new NewCustomerRun();
            T.Eq(30, run.RetentionDays, "setup: 30 days unless chosen");
        }

        static void Customers()
        {
            MemoryCustomerStorage st = new MemoryCustomerStorage();
            CustomerBook b = new CustomerBook(st, new Plain());
            Customer c = new Customer();
            c.Name = "Contoso";
            c.KeepDays = 180;
            c.LiveKeepDays = 30;
            b.Add(c);
            Customer d = new Customer();
            d.Name = "Fabrikam";
            b.Add(d);
            b.Save();
            st.Document = Flat(st.Document);
            T.Check(st.Document.Contains("\"KeepDays\":180") && st.Document.Contains("\"LiveKeepDays\":30"), "customers: the days are saved");
            T.Eq(1, Count(st.Document, "\"KeepDays\":"), "customers: a customer without a choice saves nothing new");
            CustomerBook again = new CustomerBook(st, new Plain());
            again.Load();
            T.Eq(180, again.Find("Contoso").KeepDays, "customers: read back");
            T.Eq(0, again.Find("Fabrikam").KeepDays, "customers: none chosen stays 0");
            // A document of 2.9.1 has no days: 30 and 7.
            string old = st.Document.Replace(",\"KeepDays\":180,\"LiveKeepDays\":30", "");
            MemoryCustomerStorage st2 = new MemoryCustomerStorage();
            st2.Document = old;
            CustomerBook b2 = new CustomerBook(st2, new Plain());
            b2.Load();
            T.Eq(30, Retention.SessionDays(b2.Find("Contoso")), "customers: a file of 2.9.1 keeps 30 days");
            // A value that is not a choice, put in by hand.
            st2.Document = st.Document.Replace("\"KeepDays\":180", "\"KeepDays\":4000");
            b2.Load();
            T.Eq(0, b2.Find("Contoso").KeepDays, "customers: a value that is not a choice is not kept");
            // Update keeps the days given; an edit that starts from the customer keeps them.
            Customer e = again.Find("Contoso").Copy();
            e.Notes = "x";
            again.Update("Contoso", e);
            T.Eq(180, again.Find("Contoso").KeepDays, "customers: an edit keeps the days");
            // Export carries them; import fills them in only where this PC has none.
            string file = Flat(again.Export(false));
            T.Check(file.Contains("\"KeepDays\":180"), "customers: export has the days");
            CustomerBook other = new CustomerBook(new MemoryCustomerStorage(), new Plain());
            Customer o = new Customer(); o.Name = "Contoso"; o.KeepDays = 90; other.Add(o);
            other.Import(file);
            T.Eq(90, other.Find("Contoso").KeepDays, "customers: import does not change days chosen here");
            CustomerBook none = new CustomerBook(new MemoryCustomerStorage(), new Plain());
            Customer n = new Customer(); n.Name = "Contoso"; none.Add(n);
            none.Import(file);
            T.Eq(180, none.Find("Contoso").KeepDays, "customers: import fills in days where there were none");
            T.Eq(30, none.Find("Contoso").LiveKeepDays, "customers: and live days");
            CustomerBook fresh = new CustomerBook(new MemoryCustomerStorage(), new Plain());
            fresh.Import(file.Replace("\"KeepDays\":180", "\"KeepDays\":-3"));
            T.Eq(0, fresh.Find("Contoso").KeepDays, "customers: an imported value that is not a choice is left out");
        }

        static void Check()
        {
            Customer c = new Customer();
            c.Name = "Contoso";
            c.KeepDays = 90;
            T.Check(SetupCheck.KeptRulesLine(c, SetupCheck.PlaceOwn, null, null) == null, "check: no line for Hosted storage");
            T.Check(SetupCheck.KeptRulesLine(c, SetupCheck.PlaceShare, null, null) == null, "check: no line for a share");
            CheckLine u = SetupCheck.KeptRulesLine(c, SetupCheck.PlaceAzure, null, null);
            T.Check(u.Level == CheckLevel.Unknown && u.Detail.Contains("90 days") && u.ActionId == SetupCheck.DoKeepData, "check: without a sign-in the days are shown, with Keep data");
            CheckLine er = SetupCheck.KeptRulesLine(c, SetupCheck.PlaceAzure, null, new SetupException("refused"));
            T.Check(er.Level == CheckLevel.Unknown && er.Detail.Contains("refused"), "check: an error is said");
            CheckLine bad = SetupCheck.KeptRulesLine(c, SetupCheck.PlaceAzure, Retention.Read(Retention.Merge(null, 30, 0, false)), null);
            T.Check(bad.Level == CheckLevel.Warn && bad.Detail.Contains("not after the 90 days chosen") && bad.ActionId == SetupCheck.DoKeepData, "check: a rule that differs is flagged, with the fix");
            CheckLine good = SetupCheck.KeptRulesLine(c, SetupCheck.PlaceAzure, Retention.Read(Retention.Merge(null, 90, 0, false)), null);
            T.Check(good.Level == CheckLevel.Good && good.Detail.Contains("90 days"), "check: rules as chosen are good");
            CheckLine missing = SetupCheck.KeptRulesLine(c, SetupCheck.PlaceAzure, Retention.Read(Parse(Policy(SetupJson.Write(Arm.CleanupRule(90))))), null);
            T.Check(missing.Level == CheckLevel.Warn && missing.Detail.Contains("trackvice-history is missing"), "check: a customer of 2.9.1 is told the history rule is missing");

            // Old uploads against the days chosen: 60 days old is fine with 90 days, not with 30.
            DateTime now = new DateTime(2026, 12, 14, 12, 0, 0, DateTimeKind.Utc);
            List<StoreEntry> l = new List<StoreEntry>();
            StoreEntry e = new StoreEntry();
            e.Name = AgentData.Prefix + "a.json.gz";
            e.ModifiedUtc = now.AddDays(-60);
            l.Add(e);
            T.Eq(CheckLevel.Good, SetupCheck.RetentionLine(SetupCheck.PlaceAzure, l, 90, now).Level, "check: 60 days old with 90 kept");
            CheckLine kept = SetupCheck.RetentionLine(SetupCheck.PlaceAzure, l, 30, now);
            T.Check(kept.Level == CheckLevel.Warn && kept.ActionId == SetupCheck.DoKeepData, "check: old uploads in the customer's Azure point to Keep data");
            T.Check(!SetupCheck.RetentionLine(SetupCheck.PlaceShare, l, 30, now).Detail.Contains("history"), "check: a share writes no history records, so nothing to delete there");
        }

        static void Wizard()
        {
            SetupWizardState s = new SetupWizardState();
            s.Destination = SetupDestinations.Azure;
            T.Eq(30, s.SessionDays, "wizard: 30 days unless chosen");
            T.Eq(7, s.LiveDays, "wizard: 7 days unless chosen");
            s.KeepDays = 365;
            s.LiveKeepDays = 30;
            SetupWizardState r = SetupWizardState.Parse(s.Text());
            T.Eq(365, r.SessionDays, "wizard: the days are kept with the guide");
            T.Eq(30, r.LiveDays, "wizard: the live days too");
            T.Check(!new SetupWizardState().Text().Contains("KeepDays"), "wizard: a guide without a choice writes nothing new");
            r.KeepDays = 12;
            T.Eq(30, r.SessionDays, "wizard: a value that is not a choice is 30");

            CustomerBook b = new CustomerBook(new MemoryCustomerStorage(), new Plain());
            Customer c = new Customer(); c.Name = "Contoso"; c.KeepDays = 180; b.Add(c);
            SetupWizardState st = new SetupWizardState();
            st.Customer = "Contoso";
            SetupWizardRun run = new SetupWizardRun(st, new Web(), new MemorySecrets(), new MemoryKeyStore(), b);
            run.TakeKeptDays();
            T.Eq(180, st.SessionDays, "wizard: a customer that is there keeps its days");
            st.KeepDays = 90;
            run.TakeKeptDays();
            T.Eq(90, st.SessionDays, "wizard: a choice made in the guide wins");

            StoragePlan p = new StoragePlan();
            p.ForCustomer = true;
            p.RetentionDays = 90;
            p.Subscription = new AzureSubscription();
            p.Subscription.Name = "Contoso";
            T.Check(string.Join(" ", p.Lines().ToArray()).Contains("after 90 days, the small history records after 13 months"), "wizard: the plan says the days");
        }
    }
}
