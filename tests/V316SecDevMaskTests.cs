namespace TrackVice.Tests
{
    using System;
    using System.Diagnostics;
    using System.Text;

    // 3.1.6: four forms of a secret that were not masked, and the offline domain join blob, with lines as logs have them.
    public static class V316SecDevMaskTests
    {
        public static void Run()
        {
            Spaced();
            DomainUser();
            Challenge();
            PolicySecret();
            Djoin();
            Stays();
            Speed();
        }

        static void Gone(string line, string secret, string what)
        {
            string m = Secrets.Mask(line);
            T.Check(m.IndexOf(secret, StringComparison.Ordinal) < 0 && m.Contains(Secrets.Hidden), what + ": " + m);
        }

        static void Same(string line, string what)
        {
            T.Eq(line, Secrets.Mask(line), what);
        }

        static string Cm(string message, string component)
        {
            return "<![LOG[" + message + "]LOG]!><time=\"09:14:07.512-60\" date=\"12-29-2026\" component=\"" + component + "\" context=\"\" type=\"1\" thread=\"3184\" file=\"" + component.ToLowerInvariant() + ".cpp:412\">";
        }

        static void Spaced()
        {
            Gone("Account CONTOSO\\svc-join Password Sommer2026", "Sommer2026", "spaced: name, a space and the value");
            Gone(Cm("Joining domain contoso.com with Account CONTOSO\\svc-join Password Sommer2026 in OU=Clients,DC=contoso,DC=com", "OSDNetSettings"), "Sommer2026", "spaced: inside a CMTrace line of smsts.log");
            string cm = Secrets.Mask(Cm("Account CONTOSO\\svc-join Password Sommer2026", "OSDNetSettings"));
            T.Check(cm.StartsWith("<![LOG[Account CONTOSO\\svc-join Password ***]LOG]!><time=", StringComparison.Ordinal) && cm.EndsWith("file=\"osdnetsettings.cpp:412\">", StringComparison.Ordinal), "spaced: the CMTrace line keeps its shape: " + cm);
            Gone("2026-12-29 09:14:07 setup: user fabrikam\\install password \"Vinter 2027!\" accepted", "Vinter 2027!", "spaced: a quoted value with a space");
            Gone("runas /user:NORTHWIND\\deploy  PASSWORD   Tr0ub4dor&3x", "Tr0ub4dor", "spaced: capitals and more spaces");
            Gone("Local administrator created, passwd was not set; password Adatum#2026.", "Adatum#2026", "spaced: at the end of a sentence");
        }

        static void DomainUser()
        {
            Gone("credentials: CONTOSO\\svc-join:Sommer2026", "Sommer2026", "domain user: DOMAIN\\user:password");
            Gone(Cm("Connecting to \\\\cm01.contoso.com\\SMSPKGD$ with credentials: CONTOSO\\svc-naa:Sommer2026", "InstallSoftware"), "Sommer2026", "domain user: in a task sequence line");
            Gone("curl --ntlm https://cm01.contoso.com/ccm -o out.txt  (as woodgrove\\svc.deploy$:P4ssw0rdForDeploy)", "P4ssw0rdForDeploy", "domain user: a service account with a dot and $");
            string kept = Secrets.Mask("credentials: CONTOSO\\svc-join:Sommer2026");
            T.Eq("credentials: CONTOSO\\svc-join:***", kept, "domain user: the account name stays, so the line still says whose it was");
        }

        static void Challenge()
        {
            Gone("GET /certsrv/mscep/mscep.dll?operation=PKIOperation&challenge=3F9A27C41B0E55D2A9C07E11F4B63D08&message=MIIC HTTP/1.1", "3F9A27C41B0E55D2", "challenge: the SCEP challenge in a request line");
            string url = Secrets.Mask("SCEP: sending https://ndes.contoso.com/certsrv/mscep/mscep.dll?operation=PKIOperation&challenge=3F9A27C41B0E55D2A9C07E11F4B63D08");
            T.Check(url.Contains("operation=PKIOperation&challenge=***") && url.Contains("ndes.contoso.com"), "challenge: only the value goes: " + url);
            Gone("Enrollment: otp=492817 accepted for device CONTOSO-LT0417", "492817", "challenge: a one-time password");
            Gone("{\"deviceId\":\"7c1f\",\"otp\":\"83kd92ma\",\"ttl\":300}", "83kd92ma", "challenge: in JSON");
            Gone("ScepChallenge: 9B2E4410AC7F03D5", "9B2E4410AC7F03D5", "challenge: after a colon");
        }

        static void PolicySecret()
        {
            string blob = "0601000001000000D08C9DDF0115D1118C7A00C04FC297EB01000000A3F1C2B4E5D6978801020304";
            string line = "NetworkAccessPassword=<![CDATA[<PolicySecret Version=\"1\"><![CDATA[" + blob + "]]></PolicySecret>]]>";
            Gone(line, blob, "policy secret: the whole encrypted value goes");
            Gone(line, "D08C9DDF0115D111", "policy secret: no part of it stays");
            string prop = "\t<property name=\"NetworkAccessUsername\" type=\"8\" secret=\"1\"><value><![CDATA[<PolicySecret Version=\"1\"><![CDATA[" + blob + "]]></PolicySecret>]]></value></property>";
            string m = Secrets.Mask(prop);
            T.Check(m.IndexOf(blob.Substring(0, 24), StringComparison.Ordinal) < 0 && m.Contains("<property name=\"NetworkAccessUsername\"") && m.Contains("</PolicySecret>]]></value></property>"), "policy secret: a policy line keeps its shape: " + m);
            Gone(Cm("Policy body: <PolicySecret Version=\"1\">" + blob + "</PolicySecret>", "PolicyAgent"), blob, "policy secret: without CDATA, in a CMTrace line");
        }

        static void Djoin()
        {
            StringBuilder b = new StringBuilder("ARAIAMzMzMzoAwAAAAAAAAAAAgABAAAAAQAAAAQAAgABAAAAAQAAAMADAAAIAAIAwAMAAAEQCADMzMzMsAMAAAAAAAAAAAIABAACAAgAAgAMAAIAEAACABQAAgA");
            while (b.Length < 400) b.Append("QUJDREVGR0hJSktMTU5PUA");
            string blob = b.ToString();
            Gone("djoin.exe /requestODJ /loadfile blob.txt: " + blob, blob.Substring(20, 40), "djoin: an offline domain join blob in a line");
            string xml = "<component name=\"Microsoft-Windows-UnattendedJoin\"><Identification><Provisioning><AccountData>" + blob + "</AccountData></Provisioning></Identification></component>";
            string m = Secrets.Mask(xml);
            T.Check(m.IndexOf(blob.Substring(0, 30), StringComparison.Ordinal) < 0 && m.Contains("<AccountData>***</AccountData>"), "djoin: AccountData of an unattend file: " + m);
            Gone("<AccountData>c2hvcnRlci1ibG9iLW9mLWFub3RoZXItZm9ybQ==</AccountData>", "c2hvcnRlci1ibG9i", "djoin: AccountData whatever its form");
        }

        // What must not change: plain words, numbers, paths and codes around the same names.
        static void Stays()
        {
            Same("The password policy requires 12 characters and password history of 24.", "stays: words about passwords");
            Same("LogonUser failed for CONTOSO\\svc-join: wrong password 0x8007052E", "stays: an error code after password");
            Same("NetUserChangePassword returned password 86 (ERROR_INVALID_PASSWORD)", "stays: a number after password");
            Same("Password expires 2026-12-31 for CONTOSO\\kim", "stays: a date after a setting");
            Same("Enter the password for CONTOSO\\kim: ", "stays: a prompt");
            Same("Copying C:\\Windows\\CCM\\Logs\\smsts.log to \\\\cm01\\logs$\\CONTOSO-LT0417\\smsts.log", "stays: paths");
            Same("Opened C:\\Users\\Public\\Downloads\\setup.exe:Zone.Identifier", "stays: a file stream");
            Same("HKLM\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion: ProgramFilesDir", "stays: a registry key and a colon");
            Same("At C:\\Deploy\\Scripts\\Install-App.ps1:42 char:17", "stays: a script position");
            Same("NTLM challenge: received, responding", "stays: challenge as a word");
            Same("User CONTOSO\\kim: signed in at 09:14:07", "stays: a name, a colon and a sentence");
            Same("The laptop and the desktop got the same optional update.", "stays: otp inside other words");
            Same("TLS challenge=none", "stays: a value without a digit");
        }

        // The new patterns give up in time on a text made to be slow, like the others.
        static void Speed()
        {
            StringBuilder b = new StringBuilder();
            for (int k = 0; k < 4000; k++) b.Append("password a\\b:c challenge otp <PolicySecret ARAIAMzMzM ");
            string text = b.ToString();
            Stopwatch w = Stopwatch.StartNew();
            string m = Secrets.Mask(text);
            w.Stop();
            T.Check(m != null && w.ElapsedMilliseconds < 20000, "speed: 220 KB of the new names without a secret is masked in " + w.ElapsedMilliseconds + " ms");
            string longLine = "credentials: " + new string('a', 100000) + "\\" + new string('b', 100000) + ":" + new string('c', 100000);
            w = Stopwatch.StartNew();
            Secrets.Mask(longLine);
            w.Stop();
            T.Check(w.ElapsedMilliseconds < 20000, "speed: a very long name is no problem: " + w.ElapsedMilliseconds + " ms");
        }
    }
}
