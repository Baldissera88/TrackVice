namespace TrackVice.Tests
{
    using System;
    using System.Diagnostics;
    using System.Text;

    // 3.1.6, the security pass: the masking rules against lines as real logs have them, lines that must stay readable,
    // and long lines made to cost time.
    public static class V316RevSecMaskTests
    {
        public static void Run()
        {
            Hidden();
            Readable();
            Long();
        }

        static void Hide(string line, string secret, string what)
        {
            string m = Secrets.Mask(line);
            T.Check(m.IndexOf(secret, StringComparison.Ordinal) < 0, "mask: " + what + " is hidden: " + (m.Length > 120 ? m.Substring(0, 120) : m));
        }

        static void Hidden()
        {
            string blob = "ARAIAMzMzM" + new string('A', 200) + "==";
            Hide(@"Account CONTOSO\svc-join Password Sommer2026!", "Sommer2026", "a password after a space");
            Hide("The password is Sommer2026", "Sommer2026", "a password after 'password is'");
            Hide("password \"Sommer 2026 med mellemrum\"", "Sommer 2026", "a quoted password with spaces");
            Hide(@"net use \\srv01\deploy /user:CONTOSO\svc-join Sommer2026", "Sommer2026", "the password of net use after /user");
            Hide(@"net use Z: \\srv01\deploy Sommer2026 /user:CONTOSO\svc-join", "Sommer2026", "the password of net use before /user");
            Hide(@"credentials: CONTOSO\svc-join:Sommer2026", "Sommer2026", "DOMAIN\\user:password");
            Hide("https://ndes.contoso.com/certsrv/mscep/mscep.dll?operation=PKIOperation&challenge=A1B2C3D4E5F6A7B8", "A1B2C3D4E5F6A7B8", "a SCEP challenge in a link");
            Hide("ChallengePassword: 3F2A9C7711AB", "3F2A9C7711AB", "a challenge password");
            Hide("otp=483920", "483920", "a one-time password");
            Hide("<PolicySecret Version=\"1\"><![CDATA[0601000001000000D08C9DDF0115D1118C7A00C04FC297EB]]></PolicySecret>", "D08C9DDF0115D1118C7A00C04FC297EB", "the whole value of a PolicySecret");
            Hide("djoin blob " + blob, "AAAAAAAAAAAA", "an offline domain join blob");
            Hide("<AccountData>" + blob + "</AccountData>", "AAAAAAAAAAAA", "AccountData of an unattend file");
            Hide("-Password (ConvertTo-SecureString 'Sommer2026' -AsPlainText -Force)", "Sommer2026", "a password made into a secure string");
            Hide("cmd /c net user Administrator Sommer2026 /add", "Sommer2026", "the password of net user");
            Hide(@"psexec -u CONTOSO\svc -p Sommer2026 cmd", "Sommer2026", "a password after -p");
        }

        static void Readable()
        {
            foreach (string line in new string[]
            {
                "Enter password 0x8007052E",
                "The password policy requires 14 characters",
                "password expired for user anna",
                "The password is incorrect",
                "The password is required for this step",
                @"HKLM\SOFTWARE\Microsoft\Windows:Value123",
                @"Opening C:\Windows\System32\drivers\etc\hosts:stream1",
                @"CONTOSO\PC01: 12:30:05 started",
                "challenge: failed",
                "laptop=Latitude5540",
                "Password last set 2026-11-02",
                "Password never expires: True",
                "password changed successfully",
                @"Step CONTOSO\PC-0042:Install Office365 failed",
                "Installing Microsoft 365 Apps for enterprise 16.0.17328.20162 (exit code 0x80070643)"
            })
                T.Eq(line, Secrets.Mask(line), "mask: a line without a secret stays as it is");
        }

        // Lines made to cost time: every rule has a time limit, and a line that reaches it is replaced whole, never shown.
        static void Long()
        {
            StringBuilder many = new StringBuilder();
            for (int i = 0; i < 4000; i++) many.Append("password ").Append(new string('a', 40)).Append(' ');
            StringBuilder slashes = new StringBuilder();
            for (int i = 0; i < 20000; i++) slashes.Append("a\\b:");
            string[] lines =
            {
                "password " + new string('a', 200000),
                many.ToString(),
                new string('_', 200000) + "challenge",
                slashes.ToString(),
                "<PolicySecret " + new string('x', 200000),
                "ARAIAMzMzM" + new string('A', 200000) + "!",
                "otp=" + new string('1', 200000),
                @"CONTOSO\" + new string('u', 200000) + ":x"
            };
            Stopwatch w = Stopwatch.StartNew();
            foreach (string l in lines)
            {
                string m = Secrets.Mask(l);
                T.Check(m != null, "mask: a long line is answered");
            }
            w.Stop();
            T.Check(w.Elapsed.TotalSeconds < 30, "mask: eight long hostile lines take seconds, not minutes (" + (int)w.Elapsed.TotalSeconds + " s)");
        }
    }
}
