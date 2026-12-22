namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;

    // 3.1.2: the enrolment type of Android phones, the mark of a partly read phone, and the hint of the search field.
    public static class V312MobileTests
    {
        static readonly DateTime Now = new DateTime(2026, 12, 21, 12, 0, 0, DateTimeKind.Utc);

        public static int RunGroup()
        {
            Run();
            Console.WriteLine(T.Passed + " passed, " + T.Failed + " failed");
            return T.Failed == 0 ? 0 : 1;
        }

        public static void Run()
        {
            Modes();
            Partly();
            V312UiRowTests.Run();
            V313ExpiredTests.Run();
            V312UiPageTests.Run();
            V312SecBTests.Run();
            V312SecBScriptTests.Run();
            V312StabFilesTests.Run();
            V312StabCustomersTests.Run();
            V312StabLiveTests.Run();
            V312StabViewTests.Run();
            V312SecASignOutTests.Run();
            V312SecACustomerTests.Run();
            V312SecAConsentTests.Run();
            V312SecAListsTests.Run();
            V312SecANetTests.Run();
            V312SecADiagTests.Run();
            V312SecAPageTests.Run();
            V312SecAClipTests.Run();
            V312SecADocsTests.Run();
            V312SecAFileTests.Run();
            V312MobReadTests.Run();
            V312MobStateTests.Run();
            V312RevTests.Run();
            string ui = File.ReadAllText(Path.Combine("src", "Ui.V3Mobile.cs"));
            T.Check(ui.Contains("search.HandleCreated += delegate { Draw.Cue(search, MobilePageText.SearchCue); };"), "the search hint is set when the box has its handle");
            T.Check(!ui.Contains("Symbol(row.Group), Fonts") && !ui.Contains("Color tone = Tone(T, row.Group)"), "rows use the mark of the row, not of the group");
        }

        static MobileMode Of(string type, string agent, string deviceType, string name)
        {
            return MobileModes.Of(MobilePlatform.Android, type, agent, MobileOwner.Personal, deviceType, name);
        }

        static void Modes()
        {
            T.Eq(MobileMode.AeWorkProfilePersonal, Of("userEnrollment", "mdm", "androidForWork", "Phone"), "androidForWork is a personal work profile");
            T.Eq(MobileMode.AeWorkProfilePersonal, Of("userEnrollment", "mdm", "", "ada_AndroidForWork_9/1/2026_10:31 AM"), "without deviceType the name Intune gave tells it");
            T.Eq(MobileMode.AndroidDeviceAdmin, Of("userEnrollment", "mdm", "android", "Phone"), "android with mdm is device administrator");
            T.Eq(MobileMode.Unknown, Of("userEnrollment", "mdm", "", "Phone"), "nothing is guessed without deviceType");
            T.Eq(MobileMode.AeFullyManaged, Of("androidEnterpriseFullyManaged", "mdm", "androidEnterprise", "ada_AndroidEnterprise_1"), "fully managed stays");
            T.Eq(MobileMode.AeWorkProfileCorporate, Of("androidEnterpriseCorporateWorkProfile", "", "androidEnterprise", ""), "corporate work profile stays");
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["id"] = "c0ffee00-0000-0000-0000-000000000001"; d["operatingSystem"] = "Android"; d["deviceName"] = "Phone";
            d["deviceEnrollmentType"] = "userEnrollment"; d["managementAgent"] = "mdm"; d["deviceType"] = "androidForWork"; d["managedDeviceOwnerType"] = "personal";
            T.Eq(MobileMode.AeWorkProfilePersonal, MobileDevices.Parse(d, Now).Mode, "the list entry's deviceType is used");
        }

        static MobileDevice Phone(string id, string compliance)
        {
            MobileDevice d = new MobileDevice();
            d.Id = id; d.Name = id; d.Platform = MobilePlatform.Android; d.Compliance = compliance;
            d.EnrolledUtc = Now.AddDays(-40); d.LastSyncUtc = Now.AddHours(-2);
            return d;
        }

        static void Partly()
        {
            MobileDetail part = new MobileDetail();
            part.Problems.Add("App status not read.");
            MobileVerdict v = MobileJudge.Judge(Phone("a", "compliant"), part, Now);
            T.Check(v.Partial && v.Group == MobileGroup.Healthy, "a part not read: partial");
            T.Eq("Partly read. Nothing wrong in what was read.", v.Reason, "the reason says partly read");
            T.Eq("Partly read. No compliance result yet.", MobileJudge.Judge(Phone("a", "unknown"), part, Now).Reason, "partly read without a compliance result");
            T.Check(!MobileJudge.Judge(Phone("a", "compliant"), new MobileDetail(), Now).Partial, "all read: not partial");
            T.Check(!MobileJudge.Judge(Phone("a", "compliant"), null, Now).Partial, "list only: not partial");
            T.Check(!MobileJudge.Judge(Phone("a", "noncompliant"), part, Now).Partial, "a real problem keeps its own mark");
        }
    }
}
