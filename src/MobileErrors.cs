namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;

    public enum MobileErrorSource { AppHex, AppDetail, SettingCode, Compliance }

    public enum MobileErrorPlatform { Any, Android, Apple }

    // What the person reads for one code. Explained is false for a code that is not confirmed: then Plain says only the raw code
    // and "see Intune", and Advice is empty.
    public sealed class MobileErrorText
    {
        public string Code, Plain, Advice;
        public bool Explained;

        // One line for a list or a detail row.
        public string Line
        {
            get { return string.IsNullOrEmpty(Advice) ? Plain : Plain + " " + Advice; }
        }
    }

    // What the codes of an app, a profile setting or a compliance state mean on a phone. Only confident entries are explained;
    // every other code shows as itself with "see Intune". Codes the table does not hold are counted in memory, so Copy details can
    // list them for the table later. Nothing is written to disk.
    public static class MobileErrors
    {
        sealed class Entry
        {
            public MobileErrorSource Source;
            public MobileErrorPlatform Platform;
            public uint Code;
            public string Text;
            public string Plain, Advice;
            public bool Verified;
        }

        static readonly List<Entry> Table = new List<Entry>();
        static readonly Dictionary<string, int> Unknown = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        static readonly object Gate = new object();

        static void Add(MobileErrorSource source, MobileErrorPlatform platform, uint code, string plain, string advice, bool verified)
        {
            Entry e = new Entry();
            e.Source = source; e.Platform = platform; e.Code = code; e.Plain = plain; e.Advice = advice; e.Verified = verified;
            Table.Add(e);
        }

        static void AddText(MobileErrorSource source, MobileErrorPlatform platform, string text, string plain, string advice, bool verified)
        {
            Entry e = new Entry();
            e.Source = source; e.Platform = platform; e.Text = text; e.Plain = plain; e.Advice = advice; e.Verified = verified;
            Table.Add(e);
        }

        static MobileErrors()
        {
            // Confident.
            Add(MobileErrorSource.AppHex, MobileErrorPlatform.Apple, 0x87D11388, "The device was busy and could not install the app.", "Intune tries again at the next check-in. If it repeats, restart the device.", true);
            Add(MobileErrorSource.AppHex, MobileErrorPlatform.Apple, 0x87D12906, "The Apple MDM agent said the install command failed, without a reason.", "Sync the device and try again. If it repeats, check the app's licence and the storage on the device.", true);
            Add(MobileErrorSource.AppHex, MobileErrorPlatform.Apple, 0x87D1313C, "The network connection was lost while the app downloaded.", "Try again on a better network.", true);
            Add(MobileErrorSource.AppHex, MobileErrorPlatform.Any, 0x87D1041C, "The app installed, but Intune did not find it afterwards.", "Check that the app is still on the device and that the user did not remove it.", true);
            Add(MobileErrorSource.SettingCode, MobileErrorPlatform.Any, 0x87D1FDE8, "Intune could not apply the setting (remediation failed).", "Check that the setting fits this OS version and this kind of enrolment.", true);
            AddText(MobileErrorSource.AppDetail, MobileErrorPlatform.Apple, "iosAppStoreUpdateFailToInstall", "The app installed, but the iOS App Store update failed.", "Nothing to fix now. The update is tried again later.", true);

            AddText(MobileErrorSource.Compliance, MobileErrorPlatform.Any, "noncompliant", "The device does not meet a compliance rule.", "Open the failing setting and fix it on the device.", true);
            AddText(MobileErrorSource.Compliance, MobileErrorPlatform.Any, "conflict", "Two policies disagree about a setting on this device.", "Find the two policies in Intune and remove the overlap.", true);
            AddText(MobileErrorSource.Compliance, MobileErrorPlatform.Any, "error", "Intune could not judge compliance on this device.", "Check the device in Intune. A sync often clears it.", true);
            AddText(MobileErrorSource.Compliance, MobileErrorPlatform.Any, "ingraceperiod", "The device is not compliant yet, but still has time to fix it.", "Fix it before the grace period ends.", true);
            AddText(MobileErrorSource.Compliance, MobileErrorPlatform.Any, "compliant", "The device meets every compliance rule.", "", true);

            // Believed, but not confirmed on a tenant. They show as the raw code with "see Intune".
            Add(MobileErrorSource.AppHex, MobileErrorPlatform.Apple, 0x87D13B64, "Install failed.", "", false);
            Add(MobileErrorSource.AppHex, MobileErrorPlatform.Apple, 0x87D13B66, "The user declined the install.", "", false);
            Add(MobileErrorSource.AppHex, MobileErrorPlatform.Apple, 0x87D13B67, "The user declined the update.", "", false);
        }

        public static string Hex(uint code)
        {
            return "0x" + code.ToString("X8", CultureInfo.InvariantCulture);
        }

        public static MobileErrorPlatform PlatformOf(MobilePlatform p)
        {
            return p == MobilePlatform.Android ? MobileErrorPlatform.Android : MobileErrorPlatform.Apple;
        }

        // Exact platform first, then any platform, then the shared HRESULTs of ErrorBase, then the raw code.
        public static MobileErrorText Explain(MobileErrorSource source, MobilePlatform platform, uint code)
        {
            MobileErrorPlatform want = PlatformOf(platform);
            Entry e = Find(source, want, code, null);
            if (e == null) e = Find(source, MobileErrorPlatform.Any, code, null);
            if (e != null && e.Verified) return Make(Hex(code), e.Plain, e.Advice, true);
            string shared = e == null && SharedWithPhones(code) ? ErrorBase.Meaning(code) : null;
            if (shared != null) return Make(Hex(code), shared, "Open the device in Intune for more.", true);
            return Raw(Hex(code), source, platform);
        }

        // The codes of ErrorBase that mean the same on a phone: Win32 errors as HRESULT (0x8007xxxx) and HTTP answers
        // (0x8019xxxx). Not the codes of the Windows agents (0x87Dxxxxx of the Intune Management Extension and Configuration
        // Manager, about detection rules, .intunewin content and distribution points) nor the exit codes of Windows Installer:
        // on a phone they are not confirmed, so they show as the raw code with "see Intune".
        public static bool SharedWithPhones(uint code)
        {
            uint high = code & 0xFFFF0000;
            return high == 0x80070000 || high == 0x80190000;
        }

        // For text codes: InstallStateDetail, compliance states.
        public static MobileErrorText Explain(MobileErrorSource source, MobilePlatform platform, string text)
        {
            string t = Txt.Clean(text, 120, false);
            if (string.IsNullOrEmpty(t)) return Make("", "No reason was given.", "Open the device in Intune.", false);
            t = t.Trim();
            MobileErrorPlatform want = PlatformOf(platform);
            Entry e = Find(source, want, 0, t);
            if (e == null) e = Find(source, MobileErrorPlatform.Any, 0, t);
            if (e != null && e.Verified) return Make(t, e.Plain, e.Advice, true);
            return Raw(t, source, platform);
        }

        // For an app row: the hex code when there is one, else the detail text.
        public static MobileErrorText ForApp(MobileApp app, MobilePlatform platform)
        {
            if (app == null) return Make("", "No reason was given.", "Open the device in Intune.", false);
            if (app.Code.HasValue) return Explain(MobileErrorSource.AppHex, platform, app.Code.Value);
            return Explain(MobileErrorSource.AppDetail, platform, app.Detail);
        }

        // For a profile setting: a hex code as text ("0x87D1FDE8" or a number) or a word.
        public static MobileErrorText ForSetting(MobileSetting s, MobilePlatform platform)
        {
            if (s == null || string.IsNullOrEmpty(s.Code)) return Make("", "No reason was given.", "Open the device in Intune.", false);
            uint v;
            string c = s.Code.Trim();
            if (c.StartsWith("0x", StringComparison.OrdinalIgnoreCase) && uint.TryParse(c.Substring(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out v))
                return Explain(MobileErrorSource.SettingCode, platform, v);
            return Explain(MobileErrorSource.SettingCode, platform, c);
        }

        static Entry Find(MobileErrorSource source, MobileErrorPlatform platform, uint code, string text)
        {
            foreach (Entry e in Table)
            {
                if (e.Source != source || e.Platform != platform) continue;
                if (text != null) { if (e.Text != null && string.Equals(e.Text, text, StringComparison.OrdinalIgnoreCase)) return e; }
                else if (e.Text == null && e.Code == code) return e;
            }
            return null;
        }

        static MobileErrorText Make(string code, string plain, string advice, bool explained)
        {
            MobileErrorText t = new MobileErrorText();
            t.Code = code; t.Plain = plain; t.Advice = advice; t.Explained = explained;
            return t;
        }

        static MobileErrorText Raw(string code, MobileErrorSource source, MobilePlatform platform)
        {
            lock (Gate)
            {
                string key = source + ":" + PlatformOf(platform) + ":" + code;
                int n;
                Unknown.TryGetValue(key, out n);
                Unknown[key] = n + 1;
            }
            return Make(code, "Intune code " + code + ", see Intune.", "", false);
        }

        // Codes the table could not explain in this run, one line each, with how often they were seen. For Copy details.
        public static List<string> UnknownLines()
        {
            List<string> l = new List<string>();
            lock (Gate)
            {
                List<string> keys = new List<string>(Unknown.Keys);
                keys.Sort(StringComparer.Ordinal);
                foreach (string k in keys) l.Add(k + " x" + Unknown[k].ToString(CultureInfo.InvariantCulture));
            }
            return l;
        }

        public static void ForgetUnknown()
        {
            lock (Gate) Unknown.Clear();
        }
    }
}
