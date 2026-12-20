namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;

    // The phone error table: confident entries are explained, everything else is the raw code with "see Intune".
    public static class V310ErrorTests
    {
        public static void Run()
        {
            Explained();
            PlatformAware();
            Unverified();
            Unknown();
            Shared();
            TextCodes();
            Rows();
        }

        static void Explained()
        {
            MobileErrors.ForgetUnknown();
            MobileErrorText e = MobileErrors.Explain(MobileErrorSource.AppHex, MobilePlatform.IOS, 0x87D11388u);
            T.Check(e.Explained, "errors: 0x87D11388 on iOS is explained");
            T.Check(e.Plain.IndexOf("busy", StringComparison.Ordinal) >= 0, "errors: the busy device is named");
            T.Check(e.Advice.Length > 0 && e.Line.StartsWith(e.Plain, StringComparison.Ordinal), "errors: the line is meaning then advice");
            T.Eq("0x87D11388", e.Code, "errors: the code is shown in hex");
            T.Check(MobileErrors.Explain(MobileErrorSource.AppHex, MobilePlatform.IPadOS, 0x87D1313Cu).Explained, "errors: an iPad counts as Apple");
            T.Check(MobileErrors.Explain(MobileErrorSource.AppHex, MobilePlatform.IOS, 0x87D12906u).Explained, "errors: 0x87D12906 is explained");
            T.Eq(0, MobileErrors.UnknownLines().Count, "errors: explained codes are not counted as unknown");
        }

        static void PlatformAware()
        {
            MobileErrorText a = MobileErrors.Explain(MobileErrorSource.AppHex, MobilePlatform.Android, 0x87D11388u);
            T.Check(!a.Explained, "errors: an Apple code on Android is not explained");
            T.Eq("Intune code 0x87D11388, see Intune.", a.Line, "errors: the raw line for an Apple code on Android");
            T.Check(MobileErrors.Explain(MobileErrorSource.AppHex, MobilePlatform.Android, 0x87D1041Cu).Explained, "errors: an any-platform code works on Android");
            T.Check(MobileErrors.Explain(MobileErrorSource.AppHex, MobilePlatform.IOS, 0x87D1041Cu).Explained, "errors: an any-platform code works on iOS");
            T.Check(MobileErrors.Explain(MobileErrorSource.AppHex, MobilePlatform.IOS, 0x87D1FDE8u).Explained == false, "errors: a setting code is not an app code");
            T.Check(MobileErrors.Explain(MobileErrorSource.SettingCode, MobilePlatform.Android, 0x87D1FDE8u).Explained, "errors: the setting code is explained for settings");
        }

        static void Unverified()
        {
            MobileErrorText e = MobileErrors.Explain(MobileErrorSource.AppHex, MobilePlatform.IOS, 0x87D13B64u);
            T.Check(!e.Explained, "errors: an unconfirmed code is not explained");
            T.Eq("Intune code 0x87D13B64, see Intune.", e.Line, "errors: an unconfirmed code is the raw code and see Intune");
            T.Check(e.Advice.Length == 0, "errors: an unconfirmed code gives no advice");
        }

        static void Unknown()
        {
            MobileErrors.ForgetUnknown();
            for (int i = 0; i < 3; i++) MobileErrors.Explain(MobileErrorSource.AppHex, MobilePlatform.Android, 0x87D1AAAAu);
            MobileErrors.Explain(MobileErrorSource.AppDetail, MobilePlatform.IOS, "someNewDetail");
            List<string> l = MobileErrors.UnknownLines();
            T.Eq(2, l.Count, "errors: two unknown codes are counted");
            T.Check(l.Contains("AppHex:Android:0x87D1AAAA x3"), "errors: the count of one code");
            MobileErrors.ForgetUnknown();
            T.Eq(0, MobileErrors.UnknownLines().Count, "errors: the count can be cleared");
        }

        static void Shared()
        {
            MobileErrorText e = MobileErrors.Explain(MobileErrorSource.AppHex, MobilePlatform.Android, 0x80070070u);
            T.Check(e.Explained && e.Plain.IndexOf("space", StringComparison.OrdinalIgnoreCase) >= 0, "errors: a shared HRESULT comes from ErrorBase");
        }

        static void TextCodes()
        {
            T.Check(MobileErrors.Explain(MobileErrorSource.AppDetail, MobilePlatform.IOS, "iosAppStoreUpdateFailToInstall").Explained, "errors: the App Store update detail is explained on iOS");
            T.Check(!MobileErrors.Explain(MobileErrorSource.AppDetail, MobilePlatform.Android, "iosAppStoreUpdateFailToInstall").Explained, "errors: and not on Android");
            T.Check(MobileErrors.Explain(MobileErrorSource.Compliance, MobilePlatform.Android, "noncompliant").Explained, "errors: noncompliant is explained");
            T.Check(MobileErrors.Explain(MobileErrorSource.Compliance, MobilePlatform.IOS, "inGracePeriod").Explained, "errors: the grace period is explained, any case");
            T.Check(!MobileErrors.Explain(MobileErrorSource.Compliance, MobilePlatform.IOS, "somethingNew").Explained, "errors: a new compliance word is raw");
            T.Eq("", MobileErrors.Explain(MobileErrorSource.AppDetail, MobilePlatform.IOS, "").Code, "errors: an empty detail is safe");
            MobileErrorText c = MobileErrors.Explain(MobileErrorSource.AppDetail, MobilePlatform.IOS, "bad\u0001text");
            T.Check(c.Code.IndexOf('\u0001') < 0, "errors: control characters are cleaned from a detail");
            MobileErrors.ForgetUnknown();
        }

        static void Rows()
        {
            MobileApp a = new MobileApp();
            a.Code = 0x87D1313Cu;
            T.Check(MobileErrors.ForApp(a, MobilePlatform.IOS).Explained, "errors: an app row uses its hex code");
            a.Code = null;
            a.Detail = "iosAppStoreUpdateFailToInstall";
            T.Check(MobileErrors.ForApp(a, MobilePlatform.IOS).Explained, "errors: an app row without a code uses its detail");
            T.Check(!MobileErrors.ForApp(null, MobilePlatform.IOS).Explained, "errors: no app is safe");
            MobileSetting s = new MobileSetting();
            s.Code = "0x87D1FDE8";
            T.Check(MobileErrors.ForSetting(s, MobilePlatform.IOS).Explained, "errors: a setting row reads a hex code in text");
            s.Code = null;
            T.Check(!MobileErrors.ForSetting(s, MobilePlatform.IOS).Explained, "errors: a setting without a code is safe");
            MobileErrors.ForgetUnknown();
        }
    }
}
