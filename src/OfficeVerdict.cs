namespace TrackVice
{
    using System;
    using System.Globalization;

    // Microsoft 365 Apps (Office CSP) rules O0-O8. Returns a verdict as data; it never changes the item.
    // O0 and O1 (installed, failed) are in the reader: Status 0 or FinalStatus 70 give Succeeded, FinalStatus 60 or a known setup error give Failed.
    public static class OfficeVerdict
    {
        public const string StillWaiting = "997";

        // After this long the wait counts in "need attention".
        public static readonly TimeSpan AttentionAfter = TimeSpan.FromHours(24);
        public static readonly TimeSpan RetryAttentionAfter = TimeSpan.FromHours(2);

        // The agent is older than 3.0.1: it sends neither the Office CSP retries nor the Click-to-Run values (O8).
        public static bool OldAgent(Item i)
        {
            return i != null && i.Kind == Kinds.Office && !C2RFacts.From(i).Known;
        }

        static bool Open(State s)
        {
            return s == State.Installing || s == State.Pending || s == State.Downloading || s == State.Detecting;
        }

        public static Verdict Of(Session s, Item i, DateTime nowUtc)
        {
            if (i == null || i.Kind != Kinds.Office || !Open(i.State)) return null;
            C2RFacts f = C2RFacts.From(i);
            // O8: nothing new from the device.
            if (!f.Known) return null;
            if (!f.Status.HasValue || f.Status.Value != 997) return null;

            DateTime since = SourceStates.First(i, SourceStates.OfficeCsp) ?? i.StartUtc ?? i.FirstUtc;
            if (!f.Installed)
            {
                // O7: a first install has just begun.
                if (!f.Tries.HasValue || f.Tries.Value < 2) return null;
                return Retrying(i, f, since, nowUtc);
            }

            string version = "Microsoft 365 Apps " + f.Version;
            string status = "status 997" + (f.Tries.HasValue ? ", tried " + f.Tries.Value.ToString(CultureInfo.InvariantCulture) + " " + (f.Tries.Value == 1 ? "time" : "times") : "")
                + (f.LastTryUtc.HasValue ? ", last at " + Clock(f.LastTryUtc.Value) : "");
            string what = version + " is installed. Intune still waits for it (" + status + ").";
            string sub = "status 997" + (f.Tries.HasValue ? " \u00b7 tried " + f.Tries.Value.ToString(CultureInfo.InvariantCulture) + "\u00d7" : "");

            OfficeChannel wanted = OfficeChannels.ByValue(f.WantedChannel);

            // O4: another edition (64-bit or 32-bit) than the policy wants.
            string have = Edition(f.Platform);
            if (f.WantedEdition != null && have != null && !string.Equals(f.WantedEdition, have, StringComparison.OrdinalIgnoreCase))
            {
                string why = "The policy wants " + f.WantedEdition + "-bit, the device has " + have + "-bit Office."
                    + (f.MigrateArch ? " It moves at the next run." : " Set MigrateArch to True or remove Office first.");
                string todo = f.MigrateArch ? "Wait for the next Office run, or restart the device and sync it." : "Set MigrateArch to True in the Microsoft 365 Apps policy, or remove Office first and let Intune install it again.";
                return AppVerdict.Waiting(s, i, nowUtc, since, true, what, why, todo, sub);
            }

            // O3: Office is set to another channel than the policy wants.
            string conf = f.ConfiguredValue;
            if (wanted != null && conf != null)
            {
                OfficeChannel set = OfficeChannels.ByValue(conf);
                bool same = set != null && set.Id == wanted.Id;
                if (!same)
                {
                    bool byPolicy = !string.IsNullOrEmpty(f.PolicyChannel);
                    string why = "The policy wants " + wanted.Name + ", but Office is set to " + OfficeChannels.Name(conf)
                        + (byPolicy ? ", by the policy updatebranch = " + f.PolicyChannel : "") + ".";
                    return AppVerdict.Waiting(s, i, nowUtc, since, true, what, why,
                        "Remove the other channel setting (Office update policy, Group Policy or another Microsoft 365 Apps policy), or make them the same.", sub);
                }

                // O2: the channel is right, the installed build is still from another one.
                OfficeChannel build = OfficeChannels.ByAudience(f.Audience);
                if (build != null && build.Id != wanted.Id)
                {
                    string why = "The policy wants " + wanted.Name + ". Office is set to it, but the installed build is from " + OfficeChannels.AudienceName(f.Audience) + "."
                        + " The switch happens with the next Office update, and until then the Office CSP tries again" + (f.RetryMinutes.HasValue ? " every " + f.RetryMinutes.Value.ToString(CultureInfo.InvariantCulture) + " min" : "") + ".";
                    string todo = "Wait for the next " + wanted.Name + " update, or run \"C:\\Program Files\\Common Files\\microsoft shared\\ClickToRun\\OfficeC2RClient.exe\" /update user to move now."
                        + " If Office should stay on " + build.Name + ", change the channel in the Microsoft 365 Apps policy.";
                    return AppVerdict.Waiting(s, i, nowUtc, since, false, what, why, todo, sub);
                }
            }

            // O5: it looks complete.
            return AppVerdict.Waiting(s, i, nowUtc, since, false, what, "Office looks complete, but the Office CSP has not reported back.",
                "Sync the device in Company Portal or Settings > Accounts > Access work or school > Info > Sync. If it stays, collect diagnostics: apps-registry.txt has the OfficeCSP and ClickToRun values.", sub);
        }

        // O6: not installed, and the CSP has tried more than once.
        static Verdict Retrying(Item i, C2RFacts f, DateTime since, DateTime nowUtc)
        {
            int tries = f.Tries.Value;
            Verdict v = new Verdict();
            v.Code = VerdictCodes.CspRetrying;
            v.State = State.Pending;
            v.Chip = "Waiting \u00b7 tried " + tries.ToString(CultureInfo.InvariantCulture) + "\u00d7";
            v.Sub = "status 997";
            v.What = "Microsoft 365 Apps is not installed yet. The Office CSP has tried " + tries.ToString(CultureInfo.InvariantCulture) + " times"
                + (f.LastTryUtc.HasValue ? ", last at " + Clock(f.LastTryUtc.Value) : "")
                + (f.RetryMinutes.HasValue ? ", and tries every " + f.RetryMinutes.Value.ToString(CultureInfo.InvariantCulture) + " min" : "") + ".";
            v.Todo = Explain.Hint(i);
            v.Level = WatchHead.Warn;
            v.WaitingSinceUtc = since;
            v.Tries = tries;
            v.LastTryUtc = f.LastTryUtc;
            v.Attention = nowUtc - since >= RetryAttentionAfter;
            return v;
        }

        // 09:22
        internal static string Clock(DateTime utc)
        {
            string t = Txt.LocalTime(utc);
            return t.Length >= 5 ? t.Substring(0, 5) : t;
        }

        // "x64" gives "64", "x86" gives "32".
        static string Edition(string platform)
        {
            string p = (platform ?? "").Trim().ToLowerInvariant();
            if (p == "x64" || p == "64" || p == "amd64") return "64";
            if (p == "x86" || p == "32") return "32";
            return null;
        }
    }
}
