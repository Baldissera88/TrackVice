namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;

    // 3.0.1, package B: the Microsoft 365 Apps rules O0-O8 and the channel table. The sample is the one of the plan.
    public static class V301OfficeTests
    {
        static readonly DateTime Read = new DateTime(2026, 12, 16, 9, 0, 0, DateTimeKind.Utc);
        const string Dc = "7ffbc6bf-bc32-4f92-8982-f9dd17fd3114", Mec = "55336b82-a18d-4dd6-b5f6-9e5095c314a6";

        public static void Run()
        {
            OfficeChannelSwitch();
            OfficeOtherConfig();
            OfficeEdition();
            OfficeLooksDone();
            OfficeNotInstalled();
            OfficeOldAgent();
            OfficeNotWaiting();
            OfficeNeverChanges();
            ChannelTable();
        }

        static Item Item(MemoryRegistry r)
        {
            Session s = new Session();
            new Tracker(s).ApplyAll(new MdmWatch().Read(r, Read));
            Item o = s.Find("office:" + V301Data.PolicyId);
            if (o == null) throw new InvalidOperationException("no Office item");
            o.Verdict = null;
            sessions[o] = s;
            return o;
        }

        static readonly Dictionary<Item, Session> sessions = new Dictionary<Item, Session>();

        static Verdict Of(Item o, double hours)
        {
            return OfficeVerdict.Of(sessions[o], o, Read.AddHours(hours));
        }

        // The sample without the Click-to-Run key.
        static MemoryRegistry NoC2R()
        {
            int cut = V301Data.OfficeReg.IndexOf("[HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Office\\ClickToRun", StringComparison.Ordinal);
            return V301Data.Reg(V301Data.OfficeReg.Substring(0, cut));
        }

        static string Cfg(int tries)
        {
            return "<Configuration><Add Channel=\"Deferred\" OfficeClientEdition=\"64\" MigrateArch=\"TRUE\"><Product ID=\"O365ProPlusRetail\"><Language ID=\"da-dk\"/></Product></Add><ExecCount xmlns=\"http://schemas.microsoft.com/intune\">" + tries + "</ExecCount><LastExecuteTime xmlns=\"http://schemas.microsoft.com/intune\">12/16/2026 8:22:54 AM</LastExecuteTime></Configuration>";
        }

        static void OfficeChannelSwitch()
        {
            Item o = Item(V301Data.Office());
            Verdict v = Of(o, 3);
            T.Check(v != null, "OfficeChannelSwitch: a verdict");
            if (v == null) return;
            T.Eq(VerdictCodes.InstalledWaiting, v.Code, "OfficeChannelSwitch: code");
            T.Eq(State.Pending, v.State, "OfficeChannelSwitch: state is Pending");
            T.Eq("Installed · Intune waiting", v.Chip, "OfficeChannelSwitch: chip");
            T.Check(v.What.Contains("status 997") && v.What.Contains("tried 12 times") && v.What.Contains("16.0.20625.20232"), "OfficeChannelSwitch: what happened: " + v.What);
            T.Check(v.What.Contains("last at " + OfficeVerdict.Clock(new DateTime(2026, 12, 16, 8, 22, 54, DateTimeKind.Utc))), "OfficeChannelSwitch: the last try time: " + v.What);
            T.Check(v.Why.Contains("Semi-Annual Enterprise Channel") && v.Why.Contains("Monthly Enterprise Channel") && v.Why.Contains("every 16 min"), "OfficeChannelSwitch: why: " + v.Why);
            T.Check(v.Todo.Contains("OfficeC2RClient.exe") && v.Todo.Contains("/update user"), "OfficeChannelSwitch: what to do");
            T.Check(!v.KeepPercent, "OfficeChannelSwitch: no percent");
            T.Check(!v.Attention, "OfficeChannelSwitch: no attention within a day");
            T.Check(Of(o, 25).Attention, "OfficeChannelSwitch: attention after 24 h");
            T.Check(o.State == State.Installing && o.Verdict == null, "OfficeChannelSwitch: the item itself is not changed");
            Verdict again = Of(o, 3);
            T.Check(again.Code == v.Code && again.What == v.What && again.Why == v.Why, "OfficeChannelSwitch: the same data gives the same verdict");
            T.Eq(Read, v.WaitingSinceUtc ?? DateTime.MinValue, "OfficeChannelSwitch: waiting since the first Office CSP event");
        }

        static void OfficeOtherConfig()
        {
            MemoryRegistry r = V301Data.Office();
            r.Sz(MdmWatch.ClickToRun, "AudienceId", Mec);
            r.Sz(MdmWatch.OfficeUpdatePolicy, "updatebranch", "MonthlyEnterprise");
            Item o = Item(r);
            Verdict v = Of(o, 1);
            T.Check(v != null && v.Code == VerdictCodes.InstalledWaiting, "OfficeOtherConfig: InstalledWaiting");
            if (v == null) return;
            T.Check(v.Why.Contains("updatebranch = MonthlyEnterprise") && v.Why.Contains("wants Semi-Annual Enterprise Channel") && v.Why.Contains("set to Monthly Enterprise Channel"), "OfficeOtherConfig: why names the policy: " + v.Why);
            T.Check(v.Attention, "OfficeOtherConfig: attention at once");
            T.Check(v.Todo.Contains("Remove the other channel setting"), "OfficeOtherConfig: what to do");

            // Only the policy differs: Office is set to the wanted channel, the update policy says another.
            MemoryRegistry p = V301Data.Office();
            p.Sz(MdmWatch.OfficeUpdatePolicy, "updatebranch", "Current");
            Verdict pv = Of(Item(p), 1);
            T.Check(pv != null && pv.Attention && pv.Why.Contains("set to Current Channel"), "OfficeOtherConfig: a policy for another channel counts");

            // A channel that is not in the table is shown as it is.
            MemoryRegistry u = V301Data.Office();
            u.Sz(MdmWatch.ClickToRun, "AudienceId", "1a2b3c4d-0000-4000-8000-000000000001");
            Verdict uv = Of(Item(u), 1);
            T.Check(uv != null && uv.Why.Contains("channel 1a2b3c4d-0000-4000-8000-000000000001"), "OfficeOtherConfig: an unknown channel is shown raw");
        }

        static void OfficeEdition()
        {
            MemoryRegistry r = V301Data.Office();
            r.Sz(MdmWatch.ClickToRun, "Platform", "x86");
            Verdict v = Of(Item(r), 1);
            T.Check(v != null && v.Why.Contains("The policy wants 64-bit, the device has 32-bit Office") && v.Why.Contains("moves at the next run"), "OfficeEdition: with MigrateArch");
            T.Check(v != null && v.Attention, "OfficeEdition: attention at once");
            r.Sz(MdmWatch.Office + "\\" + V301Data.PolicyId, "", Cfg(12).Replace(" MigrateArch=\"TRUE\"", ""));
            Verdict n = Of(Item(r), 1);
            T.Check(n != null && n.Why.Contains("Set MigrateArch to True or remove Office first"), "OfficeEdition: without MigrateArch");
        }

        static void OfficeLooksDone()
        {
            MemoryRegistry r = V301Data.Office();
            r.Sz(MdmWatch.ClickToRun, "AudienceData", "Production::DC");
            Verdict v = Of(Item(r), 3);
            T.Check(v != null && v.Code == VerdictCodes.InstalledWaiting, "OfficeLooksDone: InstalledWaiting");
            if (v == null) return;
            T.Check(v.Why.Contains("looks complete") && v.Todo.Contains("Sync the device") && v.Todo.Contains("apps-registry.txt"), "OfficeLooksDone: sync todo");
            T.Check(!v.Attention && Of(Item(r), 30).Attention, "OfficeLooksDone: attention after 24 h only");
        }

        static void OfficeNotInstalled()
        {
            MemoryRegistry r = NoC2R();
            Item o = Item(r);
            Verdict v = Of(o, 1);
            T.Check(v != null && v.Code == VerdictCodes.CspRetrying, "OfficeNotInstalled: CspRetrying");
            if (v == null) return;
            T.Eq(State.Pending, v.State, "OfficeNotInstalled: never Succeeded");
            T.Check(v.What.Contains("not installed yet") && v.What.Contains("tried 12 times") && v.What.Contains("every 16 min"), "OfficeNotInstalled: what: " + v.What);
            T.Eq(12, v.Tries ?? 0, "OfficeNotInstalled: tries");
            T.Check(v.Chip.Contains("12"), "OfficeNotInstalled: chip names the tries");
            T.Check(!v.Attention && Of(o, 3).Attention, "OfficeNotInstalled: attention after 2 h");
            T.Check(!string.IsNullOrEmpty(v.Todo), "OfficeNotInstalled: a hint");

            // The product list lacks a wanted product: not installed either.
            MemoryRegistry part = V301Data.Office();
            part.Sz(MdmWatch.ClickToRun, "ProductReleaseIds", "VisioProRetail");
            Verdict pv = Of(Item(part), 1);
            T.Check(pv != null && pv.Code == VerdictCodes.CspRetrying, "OfficeNotInstalled: a missing wanted product");

            // O7: the first try.
            MemoryRegistry first = NoC2R();
            first.Sz(MdmWatch.Office + "\\" + V301Data.PolicyId, "", Cfg(1));
            T.Check(Of(Item(first), 1) == null, "OfficeNotInstalled: ExecCount 1 is a real first install, no verdict");
        }

        static void OfficeOldAgent()
        {
            MemoryRegistry r = new MemoryRegistry();
            r.Sz(MdmWatch.Office + "\\" + V301Data.PolicyId, "", "<Configuration><Add Channel=\"Deferred\" OfficeClientEdition=\"64\"><Product ID=\"O365ProPlusRetail\" /></Add></Configuration>");
            r.Dword(MdmWatch.Office + "\\" + V301Data.PolicyId, "Status", 997);
            Item o = Item(r);
            // An older agent sent no tries and no Click-to-Run values: only Status is in Info once this reader runs, so take it out.
            o.Info.RemoveAll(delegate (Pair p) { return p.Key == InfoKeys.OfficeCspStatus; });
            T.Check(OfficeVerdict.OldAgent(o), "OfficeOldAgent: seen as an old agent");
            T.Check(Of(o, 11) == null, "OfficeOldAgent: no verdict");
            T.Eq(State.Installing, o.State, "OfficeOldAgent: the state stays as it was");
            T.Check(!OfficeVerdict.OldAgent(Item(V301Data.Office())), "OfficeOldAgent: the sample is not old");
        }

        static void OfficeNotWaiting()
        {
            MemoryRegistry r = V301Data.Office();
            r.Dword(MdmWatch.Office + "\\" + V301Data.PolicyId, "Status", 0);
            Item done = Item(r);
            T.Eq(State.Succeeded, done.State, "OfficeNotWaiting: O0, status 0 is installed");
            T.Check(Of(done, 3) == null, "OfficeNotWaiting: nothing to say about a finished item");
            MemoryRegistry f = V301Data.Office();
            f.Dword(MdmWatch.Office + "\\" + V301Data.PolicyId, "Status", 17002);
            Item failed = Item(f);
            T.Check(failed.State == State.Failed && Of(failed, 3) == null, "OfficeNotWaiting: O1, a failed item gets no waiting verdict");
            MemoryRegistry other = V301Data.Office();
            other.Dword(MdmWatch.Office + "\\" + V301Data.PolicyId, "Status", 1618);
            T.Check(Of(Item(other), 3) == null, "OfficeNotWaiting: another status than 997 gets no verdict");
        }

        static void OfficeNeverChanges()
        {
            Item o = Item(V301Data.Office());
            string state = o.StateName;
            int pairs = o.Info.Count;
            Of(o, 3);
            T.Check(o.StateName == state && o.Info.Count == pairs && o.Verdict == null, "OfficeNeverChanges: the rules return data and set nothing");
            T.Check(OfficeVerdict.Of(null, null, Read) == null, "OfficeNeverChanges: null item");
        }

        static void ChannelTable()
        {
            string[][] rows = new string[][]
            {
                new string[] { "Current", "492350f6-3a01-4f97-b9c0-c7c6ddf67d60", "Current Channel", "Production::CC" },
                new string[] { "MonthlyEnterprise", Mec, "Monthly Enterprise Channel", "Production::MEC" },
                new string[] { "SemiAnnual", Dc, "Semi-Annual Enterprise Channel", "Production::DC" },
                new string[] { "Deferred", Dc, "Semi-Annual Enterprise Channel", "Production::DC" },
                new string[] { "Broad", Dc, "Semi-Annual Enterprise Channel", "Production::DC" },
                new string[] { "SemiAnnualPreview", "b8f9b850-328d-4355-9145-c59439a0c4cf", "Semi-Annual Enterprise Channel (Preview)", "Production::FRDC" },
                new string[] { "FirstReleaseDeferred", "b8f9b850-328d-4355-9145-c59439a0c4cf", "Semi-Annual Enterprise Channel (Preview)", "Production::FRDC" },
                new string[] { "Targeted", "b8f9b850-328d-4355-9145-c59439a0c4cf", "Semi-Annual Enterprise Channel (Preview)", "Production::FRDC" },
                new string[] { "CurrentPreview", "64256afe-f5d9-4f86-8936-8840a6a4f5be", "Current Channel (Preview)", "Insiders::CC" },
                new string[] { "FirstReleaseCurrent", "64256afe-f5d9-4f86-8936-8840a6a4f5be", "Current Channel (Preview)", "Insiders::CC" },
                new string[] { "Insiders", "64256afe-f5d9-4f86-8936-8840a6a4f5be", "Current Channel (Preview)", "Insiders::CC" },
                new string[] { "BetaChannel", "5440fd1f-7ecb-4221-8110-145efaa6372f", "Beta Channel", "Insiders::DevMain" },
                new string[] { "InsiderFast", "5440fd1f-7ecb-4221-8110-145efaa6372f", "Beta Channel", "Insiders::DevMain" },
            };
            foreach (string[] row in rows)
            {
                OfficeChannel c = OfficeChannels.ByValue(row[0]);
                T.Check(c != null && c.Id == row[1] && c.Name == row[2] && c.Audience == row[3], "ChannelTable: " + row[0]);
                T.Check(OfficeChannels.ById(row[1]) != null && OfficeChannels.ById(row[1]).Name == row[2], "ChannelTable: by id " + row[0]);
                T.Check(OfficeChannels.ByAudience(row[3]) != null && OfficeChannels.ByAudience(row[3]).Id == row[1], "ChannelTable: by audience " + row[3]);
                T.Eq(row[2], OfficeChannels.Name(row[0]), "ChannelTable: name of " + row[0]);
            }
            T.Eq("Semi-Annual Enterprise Channel", OfficeChannels.Name("deferred"), "ChannelTable: case does not matter");
            T.Eq("Current Channel", OfficeChannels.Name("1"), "ChannelTable: policy value 1");
            T.Eq("Monthly Enterprise Channel", OfficeChannels.Name("2"), "ChannelTable: policy value 2");
            T.Eq("channel 1a2b3c4d-0000-4000-8000-000000000001", OfficeChannels.Name("http://officecdn.microsoft.com/pr/1A2B3C4D-0000-4000-8000-000000000001"), "ChannelTable: an unknown GUID is shown raw");
            T.Eq("channel Banana", OfficeChannels.Name("Banana"), "ChannelTable: an unknown name is shown raw");
            T.Check(OfficeChannels.ByValue("Banana") == null && OfficeChannels.ByAudience("Production::XX") == null, "ChannelTable: unknown values are not guessed");
            T.Eq("Monthly Enterprise Channel", OfficeChannels.AudienceName("Production::MEC"), "ChannelTable: a confirmed audience has its name");
            T.Eq("probably Current Channel", OfficeChannels.AudienceName("Production::CC"), "ChannelTable: an audience not confirmed on a device says probably");
            T.Eq(Dc, OfficeChannels.Guid("http://officecdn.microsoft.com/pr/" + Dc.ToUpperInvariant()), "ChannelTable: the GUID of a CDN address");
        }
    }
}
