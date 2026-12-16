namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Text.RegularExpressions;

    // One Microsoft 365 Apps update channel.
    public sealed class OfficeChannel
    {
        public string Id;
        public string Name;
        // What the installed build reports in ClickToRun\Configuration\AudienceData.
        public string Audience;
        // The AudienceData text is seen on a real device. When it is not, the name is only given with "probably".
        public bool AudienceConfirmed;
        // The values of the Office CSP "Channel" attribute and of the update policy, old and new names.
        public string[] Aliases;
    }

    // The channels of Microsoft 365 Apps: names the CSP and policies use, the channel ID and the AudienceData of a build.
    // A value that is not in the table is shown as it is, never guessed.
    public static class OfficeChannels
    {
        public static readonly OfficeChannel[] All = new OfficeChannel[]
        {
            Row("492350f6-3a01-4f97-b9c0-c7c6ddf67d60", "Current Channel", "Production::CC", false, "Current"),
            Row("55336b82-a18d-4dd6-b5f6-9e5095c314a6", "Monthly Enterprise Channel", "Production::MEC", true, "MonthlyEnterprise"),
            Row("7ffbc6bf-bc32-4f92-8982-f9dd17fd3114", "Semi-Annual Enterprise Channel", "Production::DC", false, "SemiAnnual", "Deferred", "Broad"),
            Row("b8f9b850-328d-4355-9145-c59439a0c4cf", "Semi-Annual Enterprise Channel (Preview)", "Production::FRDC", false, "SemiAnnualPreview", "FirstReleaseDeferred", "Targeted"),
            Row("64256afe-f5d9-4f86-8936-8840a6a4f5be", "Current Channel (Preview)", "Insiders::CC", false, "CurrentPreview", "FirstReleaseCurrent", "Insiders"),
            Row("5440fd1f-7ecb-4221-8110-145efaa6372f", "Beta Channel", "Insiders::DevMain", false, "BetaChannel", "InsiderFast"),
        };

        static readonly Regex RxGuid = new Regex(@"[0-9A-Fa-f]{8}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{12}", RegexOptions.Compiled);

        static OfficeChannel Row(string id, string name, string audience, bool confirmed, params string[] aliases)
        {
            OfficeChannel c = new OfficeChannel();
            c.Id = id;
            c.Name = name;
            c.Audience = audience;
            c.AudienceConfirmed = confirmed;
            c.Aliases = aliases;
            return c;
        }

        // By the CSP's Channel value, a policy's updatebranch (a name, or 1 for Current and 2 for Monthly Enterprise) or a channel ID.
        public static OfficeChannel ByValue(string v)
        {
            v = (v ?? "").Trim();
            if (v.Length == 0) return null;
            if (v == "1") return All[0];
            if (v == "2") return All[1];
            foreach (OfficeChannel c in All)
            {
                if (string.Equals(c.Id, v.Trim('{', '}'), StringComparison.OrdinalIgnoreCase)) return c;
                foreach (string a in c.Aliases) if (string.Equals(a, v, StringComparison.OrdinalIgnoreCase)) return c;
            }
            return null;
        }

        public static OfficeChannel ById(string id)
        {
            return ByValue(Guid(id));
        }

        public static OfficeChannel ByAudience(string audienceData)
        {
            string v = (audienceData ?? "").Trim();
            if (v.Length == 0) return null;
            foreach (OfficeChannel c in All) if (string.Equals(c.Audience, v, StringComparison.OrdinalIgnoreCase)) return c;
            return null;
        }

        // The GUID in a channel ID or in an Office CDN address (http://officecdn.microsoft.com/pr/<guid>); null when there is none.
        public static string Guid(string v)
        {
            if (string.IsNullOrEmpty(v)) return null;
            Match m = RxGuid.Match(v);
            return m.Success ? m.Value.ToLowerInvariant() : null;
        }

        // A name for the screen. A value that is not in the table comes back as it is ("channel 1a2b...").
        public static string Name(string v)
        {
            if (string.IsNullOrEmpty(v)) return null;
            OfficeChannel c = ByValue(v);
            if (c != null) return c.Name;
            string g = Guid(v);
            return "channel " + (g ?? v.Trim());
        }

        // The name of a build's audience. Audiences that are not confirmed on a device are named with "probably".
        public static string AudienceName(string audienceData)
        {
            if (string.IsNullOrEmpty(audienceData)) return null;
            OfficeChannel c = ByAudience(audienceData);
            if (c == null) return "audience " + audienceData.Trim();
            return c.AudienceConfirmed ? c.Name : "probably " + c.Name;
        }
    }

    // What the Office CSP asked for and what Click-to-Run has on the device, read from an office item's Info.
    public sealed class C2RFacts
    {
        // From the CSP.
        public string WantedChannel;
        public string WantedEdition;
        public bool MigrateArch;
        public List<string> WantedProducts = new List<string>();
        public long? Status;
        public int? Tries;
        public DateTime? LastTryUtc;
        public int? RetryMinutes;
        // From Click-to-Run.
        public string Version;
        public List<string> Products = new List<string>();
        public string Audience;
        public string ChannelId;
        public string Platform;
        public string PolicyChannel;

        // Click-to-Run values or CSP retries were read: false for an agent before 3.0.1.
        public bool Known;

        public static C2RFacts From(Item i)
        {
            C2RFacts f = new C2RFacts();
            if (i == null) return f;
            f.WantedChannel = i.Get("Update channel");
            string arch = i.Get("Architecture");
            if (arch != null) f.WantedEdition = arch.Replace("-bit", "").Trim();
            f.MigrateArch = string.Equals(i.Get(InfoKeys.MigrateArchitecture), "TRUE", StringComparison.OrdinalIgnoreCase);
            f.WantedProducts = List(i.Get(InfoKeys.WantedProducts));
            long n;
            if (long.TryParse(i.Get(InfoKeys.OfficeCspStatus), NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) f.Status = n;
            int t;
            if (int.TryParse(i.Get(InfoKeys.OfficeCspTries), NumberStyles.Integer, CultureInfo.InvariantCulture, out t)) f.Tries = t;
            f.LastTryUtc = Stamp(i.Get(InfoKeys.OfficeCspLastTry));
            if (int.TryParse(i.Get(InfoKeys.OfficeCspRetryMinutes), NumberStyles.Integer, CultureInfo.InvariantCulture, out t)) f.RetryMinutes = t;
            f.Version = i.Get(InfoKeys.C2RVersion);
            f.Products = List(i.Get(InfoKeys.C2RProducts));
            f.Audience = i.Get(InfoKeys.C2RAudience);
            f.ChannelId = Guid(i.Get(InfoKeys.C2RChannelId)) ?? Guid(i.Get(InfoKeys.C2RUpdateChannel));
            f.Platform = i.Get(InfoKeys.C2RPlatform);
            f.PolicyChannel = i.Get(InfoKeys.OfficeUpdatePolicyChannel);
            f.Known = f.Version != null || f.Tries.HasValue;
            return f;
        }

        static string Guid(string v)
        {
            return OfficeChannels.Guid(v);
        }

        static List<string> List(string v)
        {
            List<string> l = new List<string>();
            if (string.IsNullOrEmpty(v)) return l;
            foreach (string p in v.Split(new char[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string s = p.Trim();
                if (s.Length > 0 && !l.Contains(s)) l.Add(s);
            }
            return l;
        }

        // ISO time in UTC, as the reader writes it.
        public static DateTime? Stamp(string v)
        {
            DateTime t;
            if (!string.IsNullOrEmpty(v) && DateTime.TryParse(v, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out t))
                return DateTime.SpecifyKind(t, DateTimeKind.Utc);
            return null;
        }

        // Click-to-Run lists every wanted product and has a version.
        public bool Installed
        {
            get
            {
                if (string.IsNullOrEmpty(Version) || Products.Count == 0) return false;
                if (WantedProducts.Count == 0) return true;
                foreach (string w in WantedProducts)
                {
                    bool found = false;
                    foreach (string p in Products) if (string.Equals(p, w, StringComparison.OrdinalIgnoreCase)) found = true;
                    if (!found) return false;
                }
                return true;
            }
        }

        // The channel Office is set to: the update policy when there is one, else the channel ID of Click-to-Run. Null when neither is known.
        public string ConfiguredValue
        {
            get { return !string.IsNullOrEmpty(PolicyChannel) ? PolicyChannel : ChannelId; }
        }
    }
}
