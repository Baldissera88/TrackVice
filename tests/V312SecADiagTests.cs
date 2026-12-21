namespace TrackVice.Tests
{
    using System;

    // 3.1.2: Copy diagnostics holds no name, user or serial number of the phone, also when Graph writes one in its answer.
    public static class V312SecADiagTests
    {
        static MobileDetail Phone()
        {
            MobileDetail d = new MobileDetail();
            d.Device = new MobileDevice();
            d.Device.Name = "Annas-iPhone";
            d.Device.UserName = "Anna Berg";
            d.Device.Upn = "anna.berg@contoso.com";
            d.Device.Serial = "F2LX9ABC1234";
            return d;
        }

        static string Copy(MobileDetail d, string message)
        {
            d.Diag.Clear();
            d.Diag.Add(MobileDiag.Make("Apps", "GET", "/users/x1/mobileAppIntentAndStates", 400, "BadRequest", message, null, ""));
            string t = MobileDiag.Copy(d.Diag), page = string.Join("\n", MobileDiag.PlainFailed(d.Diag).ToArray());
            foreach (string s in new string[] { "Annas", "Anna Berg", "berg", "contoso", "F2LX9ABC1234" })
                T.Check(t.IndexOf(s, StringComparison.OrdinalIgnoreCase) < 0 && page.IndexOf(s, StringComparison.OrdinalIgnoreCase) < 0, "diagnostics: " + s + " is not in: " + t);
            return t;
        }

        public static void Run()
        {
            string t = Copy(Phone(), "User 'Anna Berg' (anna.berg@contoso) has no device Annas-iPhone, serial F2LX9ABC1234.");
            T.Check(t.Contains("{user}") && t.Contains("{device}") && t.Contains("{serial}") && t.Contains("BadRequest") && t.Contains("has no device"), "diagnostics: the rest of the words stays: " + t);
            Copy(Phone(), "Not found: anna.berg%40contoso.com and ANNA%2EBERG%40CONTOSO.COM, name Anna%20Berg, Berg, Anna");
            // The cut at 200 characters does not leave half a name.
            Copy(Phone(), new string('x', 190) + " Annas-iPhone of Anna Berg");
            T.Check(!MobileDiag.SafeText("ben%40fabrikam.com, ben@fabrikam").Contains("fabrikam"), "diagnostics: an address is masked without a known user too");
            T.Check(MobileDiag.SafeText("Could not find property 'apps@odata.count'").Contains("apps@odata.count"), "diagnostics: Graph's own marks stay");
            MobileDetail none = new MobileDetail();
            none.Diag.Add(MobileDiag.Make("Apps", "GET", "/x", 400, "BadRequest", "The user of the device", null, ""));
            T.Check(MobileDiag.Copy(none.Diag).Contains("The user of the device"), "diagnostics: without a phone nothing else changes");
            MobileDetail odd = Phone();
            odd.Device.Name = "User";
            odd.Device.UserName = "X";
            odd.Device.Upn = "";
            odd.Device.Serial = null;
            odd.Diag.Add(MobileDiag.Make("Apps", "GET", "/x", 400, "BadRequest", "The user is X", null, ""));
            T.Check(MobileDiag.Copy(odd.Diag).Contains("The user is X"), "diagnostics: a name that is a common word or one letter leaves the text readable");
        }
    }
}
