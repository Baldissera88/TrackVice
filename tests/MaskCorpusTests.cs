namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;

    // Realistic lines from Intune, ConfigMgr and Windows logs and command lines that hold a secret. Each must come out
    // of Secrets.Mask without the secret; the lines in Keep hold none and must stay as they are.
    public static class MaskCorpusTests
    {
        // { line, secret that must be gone }
        public static readonly string[][] Corpus = new string[][]
        {
            // --- installers and command lines, as AppWorkload.log, AppEnforce.log and smsts.log show them ---
            new string[] { "msiexec /i \"agent.msi\" /qn CUSTOMER_PASSWORD=Sup3rS3cret! REBOOT=ReallySuppress", "Sup3rS3cret!" },
            new string[] { "msiexec.exe /i app.msi /qn PIDKEY=ABCDE-FGHIJ-KLMNO-PQRST-UVWXY", "ABCDE-FGHIJ" },
            new string[] { "setup.exe /s /v\"/qn DBPASSWORD=Pa55w0rd#1 INSTALLDIR=C:\\App\"", "Pa55w0rd#1" },
            new string[] { "setup.exe /configure config.xml /ProductKey W269N-WFGWX-YVC9B-4J6C9-T83GX", "W269N-WFGWX" },
            new string[] { "cscript.exe //B slmgr.vbs /ipk W269N-WFGWX-YVC9B-4J6C9-T83GX", "W269N-WFGWX" },
            new string[] { "changepk.exe /ProductKey NPPR9-FWDCX-D2C8J-H872K-2YT43", "NPPR9-FWDCX" },
            new string[] { "CrowdStrike\\WindowsSensor.exe /install /quiet /norestart CID=1234567890ABCDEF1234567890ABCDEF-12 ProvToken=0A1B2C3D", "0A1B2C3D" },
            new string[] { "FalconSensor.exe /install /quiet CID=1234567890ABCDEF1234567890ABCDEF-12", "1234567890ABCDEF1234567890ABCDEF" },
            new string[] { "SentinelInstaller.exe -q -t eyJ1cmwiOiAiaHR0cHM6Ly91c2VhMS5zZW50aW5lbG9uZS5uZXQiLCAic2l0ZV9rZXkiOiAiYWJjIn0=", "eyJ1cmwiOiAiaHR0cHM6" },
            new string[] { "msiexec /i SentinelOne.msi /q SITE_TOKEN=eyJ1cmwiOiAiaHR0cHM6Ly91c2VhMS5zZW50aW5lbG9uZS5uZXQifQ==", "eyJ1cmwiOiAiaHR0cHM6" },
            new string[] { "msiexec /i GlobalProtect64.msi /qn PORTAL=vpn.contoso.com PREGATEKEY=9f8e7d6c5b4a", "9f8e7d6c5b4a" },
            new string[] { "msiexec /i Nessus.msi NESSUS_KEY=5f4dcc3b5aa765d61d8327deb882cf99aabbccdd /qn", "5f4dcc3b5aa765d6" },
            new string[] { "TeamViewer_Host.msi /qn APITOKEN=1234567-AbCdEfGhIjKlMnOpQrSt CUSTOMCONFIGID=abc123", "AbCdEfGhIjKlMnOpQrSt" },
            new string[] { "msiexec /i zscaler.msi /qn CLOUDNAME=zscaler USERDOMAIN=contoso.com POLICYTOKEN=323232323A3A3A31", "323232323A3A3A31" },
            new string[] { "msiexec /i forticlient.msi /qn REGISTRATIONKEY=A1B2C3D4E5F6 ", "A1B2C3D4E5F6" },
            new string[] { "msiexec /i WindowsAgent.msi /qn ACTIVATIONKEY=a1b2-c3d4-e5f6-a7b8-c9d0", "a1b2-c3d4-e5f6" },
            new string[] { "install.cmd --enrollment-key=tskey-auth-kABCDEF1CNTRL-abcdefghij1234567890", "kABCDEF1CNTRL" },
            new string[] { "tailscale up --authkey tskey-auth-kABCDEF1CNTRL-abcdefghij1234567890 --unattended", "kABCDEF1CNTRL" },
            new string[] { "cmd /c net use Z: \\\\fs01\\deploy P@ssw0rd123 /user:CONTOSO\\svc-deploy", "P@ssw0rd123" },
            new string[] { "net use \\\\fs01\\deploy /user:CONTOSO\\svc-deploy \"My Pass 1\"", "My Pass 1" },
            new string[] { "net user localadmin N3wP@ss! /add", "N3wP@ss!" },
            new string[] { "net.exe user Administrator \"Winter 2026!\" /active:yes", "Winter 2026!" },
            new string[] { "schtasks /create /tn Backup /tr c:\\b.cmd /ru CONTOSO\\svc /rp Hunter2Hunter2 /sc daily", "Hunter2Hunter2" },
            new string[] { "psexec \\\\pc01 -u CONTOSO\\admin -p Tr0ub4dor&3 cmd /c whoami", "Tr0ub4dor" },
            new string[] { "cmdkey /add:fs01 /user:CONTOSO\\svc /pass:S3cr3tP@ss", "S3cr3tP@ss" },
            new string[] { "runas /user:admin cmd & echo pass | sqlcmd -S db01 -U sa -P Str0ngSaPwd! -Q \"select 1\"", "Str0ngSaPwd!" },
            new string[] { "bcp db.dbo.t out t.csv -S db01 -U loader -PLoad3rPw -c", "Load3rPw" },
            new string[] { "curl -u deploy:Dep10yPw! https://repo.contoso.com/pkg.zip -o pkg.zip", "Dep10yPw!" },
            new string[] { "curl.exe --user \"svc:Dep10y Pw\" https://repo.contoso.com/pkg.zip", "Dep10y Pw" },
            new string[] { "curl -H \"X-Api-Key: 7c9e6679f4a14a2b8d5e\" https://api.contoso.com/v1/enroll", "7c9e6679f4a14a2b8d5e" },
            new string[] { "curl -H \"Authorization: Bearer eyJhbGciOiJSUzI1NiIsInR5cCI6IkpXVCJ9.eyJhdWQiOiJodHRwcyJ9.c2lnbmF0dXJl\" https://graph.microsoft.com/v1.0/me", "eyJhbGciOiJSUzI1NiIs" },
            new string[] { "Invoke-WebRequest -Headers @{Authorization='Basic c3ZjOlBAc3N3MHJk'} -Uri https://x", "c3ZjOlBAc3N3MHJk" },
            new string[] { "wget https://deploy:Dep10yPw@repo.contoso.com/a.zip", "Dep10yPw" },
            new string[] { "git clone https://oauth2:glpat-AbCdEfGhIjKlMnOpQrSt@gitlab.contoso.com/it/scripts.git", "glpat-AbCdEfGhIjKlMnOpQrSt" },
            new string[] { "choco install pkg --params \"'/Password:Ch0c0Pw /Port:81'\"", "Ch0c0Pw" },
            new string[] { "winget install --id X --custom \"LICENSEKEY=AAAA1-BBBB2-CCCC3\"", "AAAA1-BBBB2" },
            new string[] { "wmic /node:pc01 /user:CONTOSO\\admin /password:Adm1nPw! process call create cmd", "Adm1nPw!" },
            new string[] { "djoin /provision ... & netdom join %computername% /domain:contoso.com /userd:CONTOSO\\join /passwordd:J01nPw!x", "J01nPw!x" },
            new string[] { "netdom join PC01 /Domain:contoso.com /UserD:join /PasswordD:\"J01n Pw\"", "J01n Pw" },
            new string[] { "manage-bde -protectors -add C: -RecoveryPassword 111111-222222-333333-444444-555555-666666-777777-888888", "222222-333333" },
            new string[] { "manage-bde -unlock D: -rp 111111-222222-333333-444444-555555-666666-777777-888888", "222222-333333" },
            new string[] { "Numerical Password: ID: {6A5B...}  Password: 111111-222222-333333-444444-555555-666666-777777-888888", "222222-333333" },
            new string[] { "7z.exe x payload.7z -pZ1pP@ss -oC:\\Temp\\x -y", "Z1pP@ss" },
            new string[] { "certutil -f -p Pfx!Pass1 -importpfx C:\\Temp\\wifi.pfx", "Pfx!Pass1" },
            new string[] { "certutil -importpfx -p \"Pfx Pass 1\" wifi.pfx", "Pfx Pass 1" },
            // --- PowerShell ---
            new string[] { "powershell.exe -ExecutionPolicy Bypass -File install.ps1 -AdminPassword 'L0calAdm!n' -Verbose", "L0calAdm!n" },
            new string[] { "powershell -NoProfile -EncodedCommand JABwAD0AJwBzAGUAYwByAGUAdAAnAA==", "JABwAD0AJwBzAGUAYwBy" },
            new string[] { "powershell -nop -w hidden -e JABwAD0AJwBzAGUAYwByAGUAdAAnAA==", "JABwAD0AJwBzAGUAYwBy" },
            new string[] { "$cred = New-Object PSCredential('svc', (ConvertTo-SecureString 'Pl@inT3xt' -AsPlainText -Force))", "Pl@inT3xt" },
            new string[] { "$p = \"Pl@inT3xt\" | ConvertTo-SecureString -AsPlainText -Force", "Pl@inT3xt" },
            new string[] { "$Password = \"Winter2026!\"", "Winter2026!" },
            new string[] { "$env:ARM_CLIENT_SECRET = 'q~8Q~abcdefghijklmnopqrstuvwxyz012345'", "q~8Q~abcdefghij" },
            new string[] { "Connect-MgGraph -ClientId 11111111-2222-3333-4444-555555555555 -TenantId contoso -ClientSecret q~8Q~abcdefghijklmnopqrstuvwxyz012345", "q~8Q~abcdefghij" },
            new string[] { "Add-Computer -DomainName contoso.com -Credential (New-Object pscredential 'join',(ConvertTo-SecureString -String 'J01nPw!' -AsPlainText -Force))", "J01nPw!" },
            new string[] { "Set-LocalUser -Name admin -Password (ConvertTo-SecureString -AsPlainText -Force 'L0calAdm!n')", "L0calAdm!n" },
            new string[] { "Import-PfxCertificate -FilePath c.pfx -Password (ConvertTo-SecureString -String \"Pfx Pass\" -Force -AsPlainText)", "Pfx Pass" },
            new string[] { "[IME] cmd line for running powershell is -NoProfile -executionPolicy bypass -file \"C:\\x.ps1\" -ApiKey 7c9e6679f4a14a2b8d5e", "7c9e6679f4a14a2b8d5e" },
            // --- links ---
            new string[] { "Downloading from https://acct.blob.core.windows.net/pkg/app.zip?sv=2022-11-02&ss=b&srt=o&sp=r&se=2027-01-01T00:00:00Z&sig=AbCdEfGhIjKlMnOpQrStUvWxYz0123456789%2BAbCd%3D", "AbCdEfGhIjKlMnOpQrSt" },
            new string[] { "TrackVice.exe /agent-install /customer \"tv1:eyJ1IjoiaHR0cHM6Ly9hY2N0LmJsb2IuY29yZS53aW5kb3dzLm5ldC9jIn0\"", "eyJ1IjoiaHR0cHM6Ly9h" },
            new string[] { "POST https://login.microsoftonline.com/contoso/oauth2/v2.0/token client_id=abc&client_secret=q~8Q~abcdefghijklmnop&grant_type=client_credentials", "q~8Q~abcdefghij" },
            new string[] { "GET https://api.contoso.com/enroll?device=PC01&access_token=ya29.a0AfH6SMBx-abcdefghijklmnop&v=2", "ya29.a0AfH6SMBx" },
            new string[] { "https://hooks.slack.com/" + "services/T00000000/B00000000/XXXXXXXXXXXXXXXXXXXXXXXX", "XXXXXXXXXXXXXXXXXXXXXXXX" },
            new string[] { "Posting alert to https://contoso.webhook.office.com/webhookb2/11111111-2222-3333-4444-555555555555@66666666-7777-8888-9999-000000000000/IncomingWebhook/abcdef0123456789abcdef0123456789/11111111-2222-3333-4444-555555555555", "abcdef0123456789abcdef0123456789" },
            new string[] { "https://prod-12.westeurope.logic.azure.com:443/workflows/abc/triggers/manual/paths/invoke?api-version=2016-06-01&sp=%2Ftriggers%2Fmanual%2Frun&sv=1.0&sig=AbCdEfGhIjKlMnOpQrStUvWxYz0123456789_-Ab", "AbCdEfGhIjKlMnOpQrSt" },
            new string[] { "Server=tcp:sql.contoso.com;Database=inv;User ID=app;Password=Sql!Pw123;Encrypt=true", "Sql!Pw123" },
            new string[] { "DefaultEndpointsProtocol=https;AccountName=acct;AccountKey=AbCdEfGhIjKlMnOpQrStUvWxYz0123456789+/AbCdEfGhIjKlMnOpQrStUvWxYz0123456789+/AbCdEfGhIjKlMn==;EndpointSuffix=core.windows.net", "AbCdEfGhIjKlMnOpQrSt" },
            new string[] { "Endpoint=sb://ns.servicebus.windows.net/;SharedAccessKeyName=Root;SharedAccessKey=AbCdEfGhIjKlMnOpQrStUvWxYz0123456789abcdefg=", "AbCdEfGhIjKlMnOpQrSt" },
            // --- XML, JSON, registry, policy ---
            new string[] { "<AdministratorPassword><Value>UABhAHMAcwB3AG8AcgBkAA==</Value><PlainText>false</PlainText></AdministratorPassword>", "UABhAHMAcwB3AG8AcgBk" },
            new string[] { "<Credentials><Domain>contoso</Domain><Username>join</Username><Password>J01nPw!</Password></Credentials>", "J01nPw!" },
            new string[] { "<ProductKey><Key>W269N-WFGWX-YVC9B-4J6C9-T83GX</Key></ProductKey>", "W269N-WFGWX" },
            new string[] { "<sharedKey><keyType>passPhrase</keyType><protected>false</protected><keyMaterial>MyWifiPassphrase</keyMaterial></sharedKey>", "MyWifiPassphrase" },
            new string[] { "{\"clientId\":\"abc\",\"clientSecret\":\"q~8Q~abcdefghijklmnop\",\"tenant\":\"contoso\"}", "q~8Q~abcdefghij" },
            new string[] { "{\"access_token\":\"eyJ0eXAiOiJKV1QiLCJhbGciOiJSUzI1NiJ9.eyJhdWQiOiJodHRwcyJ9.sig\",\"expires_in\":3599}", "eyJ0eXAiOiJKV1QiLCJh" },
            new string[] { "{\"refresh_token\": \"0.AXoA-abcdefghijklmnopqrstuvwxyz\"}", "0.AXoA-abcdefghij" },
            new string[] { "reg add HKLM\\SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\Winlogon /v DefaultPassword /t REG_SZ /d K10skPw! /f", "K10skPw!" },
            new string[] { "    DefaultPassword    REG_SZ    K10skPw!", "K10skPw!" },
            new string[] { "OSDLocalAdminPassword=L0calAdm!n", "L0calAdm!n" },
            new string[] { "Set a global environment variable _SMSTSReserved1-000=CONTOSO\\naa-account", "naa-account" },
            new string[] { "Set a global environment variable _SMSTSReserved2-000=N@aP4ssw0rd", "N@aP4ssw0rd" },
            new string[] { "Setting variable OSDJoinPassword to value J01nPw!", "J01nPw!" },
            new string[] { "Action command line: smsswd.exe /run: cmd /c bitsadmin /transfer j /download /priority high http://u:Pw12345@srv/f c:\\f", "Pw12345" },
            new string[] { "OMADM: ./Device/Vendor/MSFT/Policy/Config/... <Data>&lt;Password&gt;P0licyPw&lt;/Password&gt;</Data>", "P0licyPw" },
            new string[] { "LAPS: new password for account 'ladmin' is 'x7#Kp2!mQz9$' (expires 2027-01-01)", "x7#Kp2!mQz9$" },
            new string[] { "Wi-Fi profile key=clear output: Key Content            : MyWifiPassphrase", "MyWifiPassphrase" },
            new string[] { "-----BEGIN RSA PRIVATE KEY----- MIIEpAIBAAKCAQEA7bq3vVqC1abcdefghijklmnop -----END RSA PRIVATE KEY-----", "MIIEpAIBAAKCAQEA7bq3" },
            new string[] { "aws configure set aws_secret_access_key wJalrXUtnFEMI/K7MDENG/bPxRfiCYEXAMPLEKEY", "wJalrXUtnFEMI" },
            new string[] { "AWS_ACCESS_KEY_ID=AKIAIOSFODNN7EXAMPLE AWS_SECRET_ACCESS_KEY=wJalrXUtnFEMI/K7MDENG/bPxRfiCYEXAMPLEKEY", "wJalrXUtnFEMI" },
            new string[] { "gh auth login --with-token ghp_AbCdEfGhIjKlMnOpQrStUvWxYz0123456789", "ghp_AbCdEfGhIjKl" },
            new string[] { "X-ZUMO-AUTH: eyJ0eXAiOiJKV1QiLCJhbGciOiJIUzI1NiJ9.eyJzdWIiOiJ4In0.c2lnbmF0dXJl", "eyJ0eXAiOiJKV1QiLCJh" },
            new string[] { "Cookie: ESTSAUTH=0.AXoA-abcdefghijklmnopqrstuvwxyz0123456789; x-ms-gateway-slice=prod", "0.AXoA-abcdefghij" },
            new string[] { "Passphrase: correct horse battery", "correct horse" },
            new string[] { "/password:\"Two Words\" /quiet", "Two Words" },
            new string[] { "mount.exe -o user=svc,pass=Nf5Pw!1 \\\\nas\\share Z:", "Nf5Pw!1" },
            new string[] { "plink.exe -ssh root@host -pw R00tPw!x -batch uptime", "R00tPw!x" },
            new string[] { "pscp -pw R00tPw!x file root@host:/tmp", "R00tPw!x" },
            new string[] { "sc.exe config MySvc obj= CONTOSO\\svc password= Svc!Pw123", "Svc!Pw123" },
            new string[] { "rclone copy x remote: --sftp-pass=Rcl0nePw", "Rcl0nePw" },
            new string[] { "ldifde -i -f x.ldf -b admin contoso Ld1fPw!x", "Ld1fPw!x" },
        };

        // Lines without a secret: masking must not eat what a supporter needs.
        public static readonly string[] Keep = new string[]
        {
            "PasswordExpirationDays=42",
            "MinimumPasswordLength: 14",
            "msiexec /i app.msi /qn /l*v C:\\Windows\\Temp\\app.log REBOOT=ReallySuppress",
            "powershell.exe -ExecutionPolicy Bypass -File install.ps1 -Verbose",
            "Successfully completed the action (Install Application) with the exit win32 code 0",
            "[Win32App] ExitCode is defined as success 0, app id 11111111-2222-3333-4444-555555555555",
            "Token broker returned status 0x0 for account S-1-12-1-1-2-3-4",
            "Password policy: complexity enabled",
            "<![LOG[Start executing the command line: OSDSetupHook.exe /execute]LOG]!><time=\"10:00:00.000+000\" date=\"11-28-2026\" component=\"TSManager\" context=\"\" type=\"1\" thread=\"1\" file=\"x.cpp:1\">",
            "Device key ID: {6A5B0000-0000-0000-0000-000000000000}",
            "Processing policy with id = 11111111-2222-3333-4444-555555555555 for user 00000000-0000-0000-0000-000000000000",
            "setup.exe /s /v/qn",
            "-pe 4 cores, -p switch documented",
            "Tests: pass=12 fail=0",
            "RegistryKey=HKLM\\SOFTWARE\\Microsoft\\Windows",
            "[Win32App] Detection rule: Key path HKEY_LOCAL_MACHINE\\SOFTWARE\\Contoso\\App1, value name Version",
            "\"DetectionType\":0,\"Operator\":8,\"KeyPath\":\"HKEY_LOCAL_MACHINE\\SOFTWARE\\Contoso\\App12\",\"ValueName\":\"Version\"",
            "PartitionKey: 0a1b2c3d4e5f",
            "PolicyKey=11111111-2222-3333-4444-555555555555",
            "The password is required to be 14 characters",
            "TokenType: Bearer",
            "Hash: 9F86D081884C7D659A2FEAA0C55AD015A3BF4F1B2B0B822CD15D6C15B0F00A08",
            "Product code {11111111-2222-3333-4444-555555555555} version 1.2.3-45678-90123",
            "Get-ChildItem -Path C:\\Windows -Recurse -ErrorAction SilentlyContinue",
            "GET https://graph.microsoft.com/v1.0/deviceManagement/managedDevices?$filter=serialNumber eq 'ABC123'",
            "Skipping set-cookie handling for request 12",
            "sqlcmd -S db01 -E -Q \"select 1\"",
            "curl -L -o out.zip https://example.com/a.zip",
            "7z.exe x payload.7z -oC:\\Temp\\x -y",
            "certutil -hashfile C:\\Temp\\x.exe SHA256",
            "MSI (s) (D4:5C) [10:00:00:000]: PROPERTY CHANGE: Adding INSTALLLEVEL property. Its value is '1'.",
            "<![LOG[Set a global environment variable _SMSTSLogPath=C:\\WINDOWS\\CCM\\Logs\\SMSTSLog]LOG]!><time=\"10:00:00.000+000\" date=\"11-28-2026\" component=\"TSManager\" context=\"\" type=\"0\" thread=\"1\" file=\"executionenv.cxx:668\">",
        };

        public static void Run()
        {
            T.Check(Corpus.Length >= 60, "the corpus holds 60 lines or more (" + Corpus.Length + ")");
            foreach (string[] c in Corpus)
            {
                string m = Secrets.Mask(c[0]);
                T.Check(m.IndexOf(c[1], StringComparison.Ordinal) < 0, "corpus: secret gone from: " + c[0] + " -> " + m);
                // The same line inside a CMTrace log line.
                string cm = "<![LOG[" + c[0] + "]LOG]!><time=\"10:00:00.000+000\" date=\"11-28-2026\" component=\"X\" context=\"\" type=\"1\" thread=\"1\" file=\"x.cpp:1\">";
                string mm = Secrets.Mask(cm);
                T.Check(mm.IndexOf(c[1], StringComparison.Ordinal) < 0, "corpus (CMTrace): secret gone from: " + c[0] + " -> " + mm);
                T.Check(mm.StartsWith("<![LOG[", StringComparison.Ordinal) && mm.EndsWith("thread=\"1\" file=\"x.cpp:1\">", StringComparison.Ordinal) && mm.Contains("]LOG]!><time=\"10:00:00.000+000\""), "corpus (CMTrace): the line keeps its shape: " + mm);
            }
            foreach (string k in Keep) T.Eq(k, Secrets.Mask(k), "corpus: kept as it is");
            SessionNames();
        }

        // The name of an item can be made from its command line; the key that links events to it stays.
        static void SessionNames()
        {
            Session s = new Session();
            Item i = new Item();
            i.Key = "ts:Run password=Sup3rS3cret!";
            i.Name = "Run: tool.exe /password=Sup3rS3cret!";
            s.Items.Add(i);
            s.Names.Add(new Pair("x", "setup.exe PASSWORD=Sup3rS3cret!"));
            NetOutage o = new NetOutage();
            o.Reason = "Upload failed: https://a.blob.core.windows.net/c/x?sv=1&sig=AbCdEfGhIjKlMnOpQrSt0123";
            s.Outages.Add(o);
            Session m = Secrets.MaskedCopy(s);
            T.Check(m.Items[0].Name.IndexOf("Sup3rS3cret!", StringComparison.Ordinal) < 0, "mask session: item name masked: " + m.Items[0].Name);
            T.Eq(i.Key, m.Items[0].Key, "mask session: item key kept");
            T.Check(m.Names[0].Value.IndexOf("Sup3rS3cret!", StringComparison.Ordinal) < 0, "mask session: names masked");
            T.Check(m.Outages[0].Reason.IndexOf("AbCdEfGhIjKl", StringComparison.Ordinal) < 0, "mask session: outage reason masked");
            T.Eq("Run: tool.exe /password=Sup3rS3cret!", s.Items[0].Name, "mask session: the original stays");
        }
    }
}
