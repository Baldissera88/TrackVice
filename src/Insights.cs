namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.IO;
    using System.IO.Compression;
    using System.Net;
    using System.Text;
    using System.Text.RegularExpressions;

    // ---------- secrets ----------

    // Hides passwords, keys and tokens in command lines, script output and log lines before a session leaves the device.
    public static class Secrets
    {
        const string Names = @"\w*passw(?:or)?d\w*|\w*passwd|\w*pwd|\w*secret\w*|\w*token|\w*api[_-]?key|access_?key|account_?key|shared_?access_?key|license_?key|product_?key|pidkey|serial_?key|client_?secret|sig|\w*passphrase|auth_?key|\w*secret_access_key";
        // Every pattern gives up after this. The text comes from logs and uploads, so it can be shaped to be slow.
        static readonly TimeSpan Limit = TimeSpan.FromSeconds(2);
        const RegexOptions Ci = RegexOptions.Compiled | RegexOptions.IgnoreCase;
        // A quoted value whose closing quote was cut off, as in a shortened command line: the rest of the line.
        const string Unclosed = @"|""[^""\r\n]{1,8192}(?=[\r\n]|$)|'[^'\r\n]{1,8192}(?=[\r\n]|$)";
        // name=value, name: value, "name": "value", with the value bare or quoted.
        static readonly Regex RxPair = new Regex(@"(?<n>\b(?:" + Names + @"))(?<s>""?\s*[=:]\s*)(?<v>""[^""]{0,8192}""|'[^']{0,8192}'" + Unclosed + @"|[^\s""'&;,]+)", Ci, Limit);
        // -Password value, --token value, /password value.
        static readonly Regex RxSwitch = new Regex(@"(?<n>(?:(?<![\w-])--?|(?<![\w/])/)(?:" + Names + @"))(?<s>\s+)(?<v>""[^""]{0,8192}""|'[^']{0,8192}'" + Unclosed + @"|[^\s""'\-/][^\s]*)", Ci, Limit);
        // Authorization: Bearer eyJ..., Basic dXNlcjpwYXNz.
        static readonly Regex RxBearer = new Regex(@"(?<n>\b(?i:Bearer|Basic))(?<s>\s+)(?<v>(?=[A-Za-z0-9\-._~+/]*[0-9+/.])[A-Za-z0-9\-._~+/]{12,}=*)", RegexOptions.Compiled, Limit);
        // https://user:password@host. The parts have a length limit: without one, a long line of "a.a.a." took minutes.
        static readonly Regex RxUserInfo = new Regex(@"(?<n>\b[a-z][a-z0-9+.\-]{0,31}://[^\s/:@]{1,256})(?<s>:)(?<v>[^\s/@]{1,256})(?=@)", Ci, Limit);
        // ConvertTo-SecureString "text" -AsPlainText, also with -AsPlainText -Force before the text, and net user name password.
        static readonly Regex RxSecure = new Regex(@"(?<n>ConvertTo-SecureString(?:\s+-(?:AsPlainText|Force)(?::\$?true)?)*(?:\s+-String)?)(?<s>\s+)(?<v>""[^""]{0,8192}""|'[^']{0,8192}'|[^\s""'\-$][^\s]*)", Ci, Limit);
        // "text" | ConvertTo-SecureString -AsPlainText.
        static readonly Regex RxSecurePipe = new Regex(@"(?<v>""[^""\r\n]{1,1024}""|'[^'\r\n]{1,1024}')(?<s>\s*\|\s*)(?<n>ConvertTo-SecureString\b)", Ci, Limit);
        static readonly Regex RxNetUser = new Regex(@"(?<n>\bnet(?:1|\.exe)?\s+user\s+(?:""[^""]{1,1024}""|\S+))(?<s>\s+)(?<v>""[^""]{0,8192}""|[^\s/""*][^\s]*)", Ci, Limit);
        // net use [drive:] \\server\share password /user:name. The password is the bare word after the share.
        static readonly Regex RxNetUse = new Regex(@"(?<n>\bnet(?:1|\.exe)?\s+use\s+(?:[A-Za-z]:\s+|\*\s+)?(?:""\\\\[^""]{1,1024}""|\\\\\S+)(?:\s+/\S+)*)(?<s>\s+)(?<v>""[^""]{0,8192}""|[^\s/""*][^\s]*)", Ci, Limit);
        // schtasks /RP password, psexec -p password, cmdkey /pass:password.
        static readonly Regex RxTaskPass = new Regex(@"(?<n>(?<=\bschtasks(?:\.exe)?""?\s[^\r\n]{0,4096})(?<=\s)/R?P)(?<s>\s+)(?<v>""[^""]{0,8192}""|[^\s/""*][^\s]*)", Ci, Limit);
        static readonly Regex RxPsexecPass = new Regex(@"(?<n>(?<=\bpsexec(?:64)?(?:\.exe)?""?\s[^\r\n]{0,4096})(?<=\s)-p)(?<s>\s+)(?<v>""[^""]{0,8192}""|[^\s\-""][^\s]*)", Ci, Limit);
        static readonly Regex RxCmdkeyPass = new Regex(@"(?<n>(?<=\bcmdkey(?:\.exe)?""?\s[^\r\n]{0,4096})(?<=\s)/pass)(?<s>:)(?<v>""[^""]{0,8192}""|[^\s""]+)", Ci, Limit);
        // powershell -EncodedCommand <Base64>, and every short form PowerShell takes for it.
        static readonly Regex RxEncoded = new Regex(@"(?<n>(?<=\s)[-/](?:e|ec|en|enc|enco|encod|encode|encoded|encodedc|encodedco|encodedcom|encodedcomm|encodedcomma|encodedcomman|encodedcommand))(?<s>\s+)(?<v>[A-Za-z0-9+/]{16,}={0,2})(?![\w+/=])", Ci, Limit);
        // <Password>text</Password>, and <AdministratorPassword><Value>text</Value> or <ProductKey><Key>text</Key> as an unattend file has it.
        // A customer code, tv1: and base64url: it holds the upload link of a customer, as in TrackVice.exe /agent-install
        // /customer "tv1:...". The prefix stays, so it is still clear what was there. ShareMask uses the same pattern.
        public const string CodePattern = @"(?<![A-Za-z0-9])(?<n>tv1:)(?<s>)(?<v>[A-Za-z0-9_\-]{16,})";
        static readonly Regex RxCode = new Regex(CodePattern, Ci, Limit);
        // AccountData (3.1.6): the offline domain join blob of an unattend file, which holds the password of the computer account.
        const string XmlNames = @"[\w.:-]{0,40}(?:passw(?:or)?d|pwd|secret|token|api_?key|access_?key|account_?key|license_?key|product_?key|pidkey|keyMaterial|passphrase|AccountData)[\w.-]{0,40}";
        static readonly Regex RxXml = new Regex(@"(?<n><(?<t>" + XmlNames + @")>(?:\s*<(?:Value|Key)>)?)(?<s>)(?<v>[^<]{1,4096})(?=<)", Ci, Limit);
        // The same inside another XML value, as a policy in a SyncML <Data> has it: &lt;Password&gt;text&lt;/Password&gt;.
        static readonly Regex RxXmlEscaped = new Regex(@"(?<n>&lt;(?<t>" + XmlNames + @")&gt;)(?<s>)(?<v>[^&<]{1,4096})(?=&lt;)", Ci, Limit);

        // ---- what a name does not give away: the value itself, or the tool it is given to ----

        // A JSON object in Base64 ("eyJ..."), which a JWT, an Entra token and many site and enrollment tokens are, with its other parts.
        static readonly Regex RxJson64 = new Regex(@"(?<![A-Za-z0-9+/_\-])(?<n>eyJ)(?<s>)(?<v>[A-Za-z0-9+/_\-]{17,}={0,2}(?:\.[A-Za-z0-9+/_\-=]{1,8192}){0,4})", RegexOptions.Compiled, Limit);
        // Tokens with a fixed start: GitHub, GitLab, Slack, Tailscale.
        static readonly Regex RxKnownToken = new Regex(@"(?<![A-Za-z0-9])(?<n>gh[pousr]_|github_pat_|glpat-|xox[abprs]-|tskey-)(?<s>)(?<v>[A-Za-z0-9_\-]{10,})", RegexOptions.Compiled, Limit);
        // A client secret of an Entra app registration (xxx8Q~ and 31 to 34 more) and a storage account key (86 Base64 and ==).
        static readonly Regex RxAzureSecret = new Regex(@"(?<![A-Za-z0-9_~.\-])(?<n>)(?<s>)(?<v>[A-Za-z0-9_~.\-]{3}8Q~[A-Za-z0-9_~.\-]{31,40})", RegexOptions.Compiled, Limit);
        static readonly Regex RxAccountKey = new Regex(@"(?<![A-Za-z0-9+/])(?<n>)(?<s>)(?<v>[A-Za-z0-9+/]{86}==)", RegexOptions.Compiled, Limit);
        // A Windows or Office product key: the last five characters stay, as Windows itself shows them.
        static readonly Regex RxProductKey = new Regex(@"(?<![A-Za-z0-9\-])[A-Z0-9]{5}(?:-[A-Z0-9]{5}){3}(?=-[A-Z0-9]{5}(?![A-Za-z0-9\-]))", RegexOptions.Compiled, Limit);
        // A BitLocker recovery password: eight groups of six digits.
        static readonly Regex RxRecovery = new Regex(@"(?<!\d)\d{6}(?:-\d{6}){7}(?!\d)", RegexOptions.Compiled, Limit);
        // A private key in PEM form, to its end or to the end of the text.
        static readonly Regex RxPem = new Regex(@"(?<n>-----BEGIN (?:[A-Z0-9]{1,12} ){0,3}PRIVATE KEY-----)(?<v>(?:(?!-----)[\s\S]){0,8192})(?<e>-----END (?:[A-Z0-9]{1,12} ){0,3}PRIVATE KEY-----|)", RegexOptions.Compiled, Limit);
        // A webhook address: what follows the fixed part is the secret.
        static readonly Regex RxWebhook = new Regex(@"(?<n>https://(?:hooks\.slack\.com/services|[\w.\-]{1,100}\.webhook\.office\.com/webhookb2|discord(?:app)?\.com/api/webhooks))(?<s>/)(?<v>[^\s""'<>\]]{1,2048})", Ci, Limit);
        // The signature of a SAS link inside another, %-encoded link: ...%3Fsv%3D...%26sig%3D<signature>%26se%3D...
        static readonly Regex RxSigEncoded = new Regex(@"(?<n>(?:(?<![A-Za-z0-9])|(?<=%26|%3F))sig%3D)(?<s>)(?<v>(?:(?!%26)[^&\s""'<>]){1,8192})", Ci, Limit);
        // Cookie: and Set-Cookie: headers hold sessions.
        static readonly Regex RxCookie = new Regex(@"(?<n>\b(?:Set-)?Cookie)(?<s>:\s*)(?<v>[^\r\n]{1,8192})", Ci, Limit);
        // Passphrase: three words here, and "Key Content : text" of netsh wlan show profile key=clear: to the end of the line.
        static readonly Regex RxToEnd = new Regex(@"(?<n>\b(?:\w*passphrase|Key Content))(?<s>\s*[=:]\s*)(?<v>[^\r\n""']{1,512})", Ci, Limit);
        // Any other name that ends with "key": only a value that looks like a key is hidden, see HideKey.
        static readonly Regex RxKey = new Regex(@"(?<n>(?<![A-Za-z0-9])[\w\-]{0,40}key)(?<s>""?\s*[=:]\s*)(?<v>""[^""]{0,8192}""|'[^']{0,8192}'|[^\s""'&;,]+)", Ci, Limit);
        // pass=text, --sftp-pass=text. "pass" is also a plain word (pass=3 fail=0), so the value must look like a password.
        static readonly Regex RxPass = new Regex(@"(?<n>(?<![A-Za-z])pass)(?<s>\s*[=:]\s*)(?<v>""[^""]{0,8192}""|'[^']{0,8192}'|[^\s""'&;,]+)", Ci, Limit);
        static readonly Regex RxKeyNot = new Regex(@"(?:registry|reg|sub|root|parent|hot|primary|foreign|partition|row|sort|cache|public|policy)_?key$", Ci, Limit);
        static readonly Regex RxGuid = new Regex(@"^\{?[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}\}?$", Ci, Limit);
        // CID=<32 hex>-<2 hex>: the customer ID a CrowdStrike sensor is registered with.
        static readonly Regex RxCid = new Regex(@"(?<n>\bCID)(?<s>\s*=\s*)(?<v>[0-9A-F]{32}(?:-[0-9A-F]{2})?)(?![0-9A-Za-z])", Ci, Limit);
        // _SMSTSReserved1 and 2 hold the network access account of a task sequence.
        static readonly Regex RxReserved = new Regex(@"(?<n>_SMSTSReserved\d[\w\-]{0,20})(?<s>\s*=\s*)(?<v>[^\s""']+)", Ci, Limit);
        // "variable OSDJoinPassword to value text", "Setting variable X to text".
        static readonly Regex RxVariable = new Regex(@"(?<n>\bvariable\s+(?<t>" + Names + @"))(?<s>\s+(?:to(?:\s+value)?|with\s+value|is)\s+)(?<v>""[^""]{0,8192}""|'[^']{0,8192}'|[^\s""']+)", Ci, Limit);
        // "password for account 'x' is 'text'": only a quoted text, so "password is required" stays.
        static readonly Regex RxIs = new Regex(@"(?<n>\bpassw(?:or)?d\b[^\r\n=:]{0,80}?\bis)(?<s>\s+)(?<v>'[^'\r\n]{1,256}'|""[^""\r\n]{1,256}"")", Ci, Limit);
        // aws configure set aws_secret_access_key text.
        static readonly Regex RxSpaced = new Regex(@"(?<n>\b(?:aws_secret_access_key|aws_session_token))(?<s>\s+)(?<v>[^\s=:]\S*)", Ci, Limit);
        // reg add ... /v DefaultPassword ... /d text, and the line reg query prints: DefaultPassword    REG_SZ    text.
        static readonly Regex RxRegAdd = new Regex(@"(?<n>/v\s+""?(?<t>" + Names + @")""?\s(?:[^\r\n]{0,512}?\s)?/d)(?<s>\s+)(?<v>""[^""]{0,8192}""|[^\s""]+)", Ci, Limit);
        static readonly Regex RxRegLine = new Regex(@"(?<n>(?:^|(?<=\[))[ \t]+(?<t>" + Names + @")[ \t]+REG_(?:SZ|EXPAND_SZ|MULTI_SZ|BINARY))(?<s>[ \t]+)(?<v>[^\r\n]{1,8192})", Ci | RegexOptions.Multiline, Limit);
        // ---- 3.1.6: four forms a review found in real logs, and the offline domain join blob ----

        // "Account CONTOSO\svc-join Password Sommer2026": the name, a space and the value, with no = or :. "password" is
        // also a plain word, so only a value with letters and digits is hidden, see HideSpaced. "The password is Sommer2026"
        // is the same with one word in between.
        static readonly Regex RxSpacedPass = new Regex(@"(?<n>(?<![\w\-])passw(?:or)?d)(?<s>[ \t]+(?:is[ \t]+)?)(?<v>""[^""\r\n]{6,256}""|'[^'\r\n]{6,256}'|[^\s""'=:,;()\[\]{}<>]{6,256})(?![^\s""',;.)\]}<])", Ci, Limit);
        static readonly Regex RxHexNumber = new Regex(@"^(?:0x[0-9a-f]+|\d+(?:\.\d+)*[a-z]{0,2})$", Ci, Limit);
        // "credentials: CONTOSO\svc-join:Sommer2026": DOMAIN\user:password outside a link. Exactly one backslash before the
        // colon and none after, so a path, a registry key and a file stream stay.
        static readonly Regex RxDomainUser = new Regex(@"(?<n>(?<![\w\\:.\-/])[A-Za-z][\w.\-]{0,63}\\[\w.$\-]{1,104})(?<s>:)(?<v>[^\s""'\\/:,;]{6,256})(?![\\\w])", RegexOptions.Compiled, Limit);
        // The challenge password of a SCEP request (mscep.dll?operation=PKIOperation&challenge=...) and a one-time password.
        static readonly Regex RxChallenge = new Regex(@"(?<n>(?<![A-Za-z0-9])(?:[A-Za-z0-9_\-]{0,40}challenge|otp))(?<s>""?\s*[=:]\s*)(?<v>""[^""\r\n]{6,1024}""|'[^'\r\n]{6,1024}'|[^\s""'&;,<>]{6,1024})", Ci, Limit);
        // <PolicySecret Version="1"><![CDATA[0601...]]>: the encrypted value of a ConfigMgr policy, such as the network
        // access account. The whole value goes, not only its first word.
        static readonly Regex RxPolicySecret = new Regex(@"(?<n><PolicySecret\b[^<>\r\n]{0,128}>\s*(?:<!\[CDATA\[)?)(?<s>)(?<v>[0-9A-Fa-f]{8,})", Ci, Limit);
        // An offline domain join blob (djoin /provision, /requestODJ /loadfile): Base64 that always starts the same way.
        static readonly Regex RxDjoin = new Regex(@"(?<![A-Za-z0-9+/])(?<n>)(?<s>)(?<v>ARAIAMzMzM[A-Za-z0-9+/]{64,}={0,2})", RegexOptions.Compiled, Limit);

        // A value after "password " with no = or :. Hidden when it has letters and digits and is not a number, an error
        // code, a path, a variable or a GUID: "password 0x8007052E" and "password policy" stay as they are.
        static string HideSpaced(Match m)
        {
            string bare = m.Groups["v"].Value.Trim('"', '\'');
            if (RxHexNumber.IsMatch(bare) || bare.IndexOf('/') >= 0) return m.Value;
            return HideMixed(m, 6);
        }

        // A value after challenge= or otp=: hidden when it has a digit, so "challenge: failed" stays.
        static string HideWithDigit(Match m)
        {
            string v = m.Groups["v"].Value, bare = v.Trim('"', '\'');
            if (bare == Hidden || bare.IndexOf(Hidden, StringComparison.Ordinal) >= 0 || RxPlain.IsMatch(bare)) return m.Value;
            bool digit = false;
            foreach (char c in bare) if (c >= '0' && c <= '9') digit = true;
            if (!digit) return m.Value;
            string q = v.Length > 1 && (v[0] == '"' || v[0] == '\'') && v[v.Length - 1] == v[0] ? v.Substring(0, 1) : "";
            return m.Groups["n"].Value + m.Groups["s"].Value + q + Hidden + q;
        }

        // Switches that only mean a password after a certain tool. -P of sqlcmd and bcp is the capital letter, also as -Ptext.
        // The tool, then at most 1024 characters of the same line, then the switch.
        const string Then = @"(?:\.exe)?""?\s(?:[^\r\n]{0,1024}?\s)?";
        const string Word = @"(?<v>""[^""]{0,8192}""|'[^']{0,8192}'|[^\s""'\-][^\s]*)";
        static readonly Regex RxCurlUser = new Regex(@"(?<n>\b(?i:curl)" + Then + @"(?:-u|--user|--proxy-user|-U))(?<s>\s+)" + Word, RegexOptions.Compiled, Limit);
        static readonly Regex RxSqlPass = new Regex(@"(?<n>\b(?i:sqlcmd|osql|isql|bcp)" + Then + @"-P)(?<s>\s*)" + Word, RegexOptions.Compiled, Limit);
        static readonly Regex RxZipPass = new Regex(@"(?<n>\b7z[ar]?" + Then + @"-p)(?<s>)(?<v>""[^""]{0,8192}""|[^\s""]+)", Ci, Limit);
        static readonly Regex RxCertPass = new Regex(@"(?<n>\bcertutil" + Then + @"-p)(?<s>\s+)" + Word, Ci, Limit);
        static readonly Regex RxPw = new Regex(@"(?<n>(?<=\s)-pw)(?<s>\s+)" + Word, Ci, Limit);
        // ldifde -b user domain password.
        static readonly Regex RxLdifde = new Regex(@"(?<n>\b(?:ldifde|csvde)" + Then + @"-b\s+\S{1,256}\s+\S{1,256})(?<s>\s+)" + Word, Ci, Limit);
        // A CMTrace line: <![LOG[message]LOG]!><time="..." date="..." component="..." context="..." type="1" thread="1" file="...">.
        // Only the message is checked, so a hidden value at the end of it never takes the rest of the line with it.
        const string CmEndMark = "]LOG]!>";
        const string CmStartMark = "<![LOG[";
        static readonly Regex RxCmEnd = new Regex(@"\G\]LOG\]!><time=""[^""<>]{0,40}""\s+date=""[^""<>]{0,40}""\s+component=""[^""<>]{0,256}""\s+context=""[^""<>]{0,256}""\s+type=""\d{0,3}""\s+thread=""\d{0,12}""(?:\s+file=""[^""<>]{0,512}"")?>", RegexOptions.Compiled, Limit);
        // Settings about passwords and keys, such as PasswordExpirationDays, are not secrets themselves.
        static readonly Regex RxSetting = new Regex(@"(?:Enabled|Disabled|Length|Complexity|History|Age|Expiration|Expiry|Expires|ExpirationDays|Required|Policy|Count|Type|Mode|Changed|Prompt|Hint|Lifetime|Url|Uri|Path|File|Name|Id)$", Ci, Limit);
        static readonly Regex RxPlain = new Regex(@"^(?:\$\w[\w:]*|%\w+%|\$\{[^}]+\}|true|false|\$true|\$false|\$null|null|none|yes|no|\*+|<[^>]*>)$", Ci, Limit);
        static readonly Regex RxExpression = new Regex(@"^\((?:\$|\[|(?:ConvertTo-SecureString|Read-Host|New-Object|Get-[A-Za-z]+)\b)", Ci, Limit);
        public const string Hidden = "***";
        // What a text too complex to check in time becomes: it may hold a secret, so none of it is kept.
        public const string Unchecked = "*** (hidden: too long or complex to check for passwords)";

        static string Hide(Match m)
        {
            return Hide(m, true);
        }

        // After a tool's own switch (curl -u, sqlcmd -P): the words before it say nothing about the value.
        static string HideValue(Match m)
        {
            return Hide(m, false);
        }

        static string Hide(Match m, bool settings)
        {
            string n = m.Groups["n"].Value, v = m.Groups["v"].Value;
            string bare = v.Trim('"', '\'');
            // Only white space, such as between an element and the one inside it, is nothing to hide.
            if (bare.Trim().Length == 0 || bare == Hidden || RxPlain.IsMatch(bare)) return m.Value;
            // -Password (ConvertTo-SecureString ...), -Password (Get-Secret x): an expression, not the password itself.
            if (bare.Length > 2 && bare[0] == '(' && RxExpression.IsMatch(bare)) return m.Value;
            string word = m.Groups["t"].Success ? m.Groups["t"].Value : n.TrimStart('-', '/');
            if (settings && RxSetting.IsMatch(word)) return m.Value;
            string q = v.Length > 1 && (v[0] == '"' || v[0] == '\'') && v[v.Length - 1] == v[0] ? v.Substring(0, 1) : "";
            return n + m.Groups["s"].Value + q + Hidden + q;
        }

        // The same for "text" | ConvertTo-SecureString, where the text comes first.
        static string HideBefore(Match m)
        {
            string v = m.Groups["v"].Value;
            string bare = v.Substring(1, v.Length - 2);
            if (bare.Length == 0 || bare == Hidden || RxPlain.IsMatch(bare)) return m.Value;
            return v.Substring(0, 1) + Hidden + v.Substring(0, 1) + m.Groups["s"].Value + m.Groups["n"].Value;
        }

        // A name that ends with "key" says little: RegistryKey=HKLM\..., SortKey=Name. The value is hidden when it looks
        // like a key: eight characters or more, with letters and digits, and not a path, a GUID or a setting.
        static string HideKey(Match m)
        {
            return HideMixed(m, 8);
        }

        static string HidePass(Match m)
        {
            return HideMixed(m, 6);
        }

        // DOMAIN\user:value. HideMixed leaves a value with a backslash alone, and the name here always has one, so the
        // value alone is looked at: six characters or more with letters and digits.
        static string HideKey6(Match m)
        {
            string v = m.Groups["v"].Value;
            if (v.IndexOf(Hidden, StringComparison.Ordinal) >= 0 || RxGuid.IsMatch(v) || RxHexNumber.IsMatch(v)) return m.Value;
            bool letter = false, digit = false;
            foreach (char c in v)
            {
                if (c >= '0' && c <= '9') digit = true;
                else if ((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z')) letter = true;
            }
            if (!letter || !digit) return m.Value;
            return m.Groups["n"].Value + m.Groups["s"].Value + Hidden;
        }

        static string HideMixed(Match m, int min)
        {
            string n = m.Groups["n"].Value, v = m.Groups["v"].Value;
            string bare = v.Trim('"', '\'');
            if (bare.Length < min || bare == Hidden || bare.IndexOf(Hidden, StringComparison.Ordinal) >= 0 || RxPlain.IsMatch(bare)) return m.Value;
            if (RxKeyNot.IsMatch(n) || RxGuid.IsMatch(bare)) return m.Value;
            if (bare.IndexOf('\\') >= 0 || bare.StartsWith("HK", StringComparison.OrdinalIgnoreCase)) return m.Value;
            bool letter = false, digit = false;
            foreach (char c in bare)
            {
                if (c >= '0' && c <= '9') digit = true;
                else if ((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z')) letter = true;
            }
            if (!letter || !digit) return m.Value;
            string q = v.Length > 1 && (v[0] == '"' || v[0] == '\'') && v[v.Length - 1] == v[0] ? v.Substring(0, 1) : "";
            return n + m.Groups["s"].Value + q + Hidden + q;
        }

        static string HideAlways(Match m)
        {
            return m.Groups["n"].Value + m.Groups["s"].Value + Hidden;
        }

        static string HideProductKey(Match m)
        {
            return Hidden;
        }

        static string HidePem(Match m)
        {
            if (m.Groups["v"].Value.Trim().Length == 0) return m.Value;
            return m.Groups["n"].Value + " " + Hidden + " " + m.Groups["e"].Value;
        }

        // A line that ends with the name of a secret and = or :, as pretty-printed JSON puts "password": on one line and its
        // value on the next. Settings such as PasswordExpirationDays: are not.
        static readonly Regex RxNameAtEnd = new Regex(@"(?<![A-Za-z0-9])[""']?(?<t>" + Names + @")[""']?\s*[=:]\s*$", Ci, Limit);
        static readonly Regex RxLeadValue = new Regex(@"^(?<n>\s*)(?<s>)(?<v>""[^""]{0,8192}""|'[^']{0,8192}'|[^\s,;}\]]+)", RegexOptions.Compiled, Limit);

        public static bool EndsWithName(string line)
        {
            if (string.IsNullOrEmpty(line) || line.Length > 1024 * 1024) return false;
            string low = line.ToLowerInvariant();
            if (!(Has(low, "pass") || Has(low, "pwd") || Has(low, "secret") || Has(low, "token") || Has(low, "key") || Has(low, "sig"))) return false;
            try
            {
                Match m = RxNameAtEnd.Match(line);
                return m.Success && !RxSetting.IsMatch(m.Groups["t"].Value);
            }
            catch (RegexMatchTimeoutException) { return false; }
        }

        // The line after one that ended with a secret's name: its first value is hidden, the rest is masked as any line.
        // A line that opens an object or a list, or starts a new CMTrace record, holds no such value.
        public static string MaskLeadingValue(string line)
        {
            if (string.IsNullOrEmpty(line)) return line;
            string t = line.TrimStart();
            if (t.Length == 0 || t[0] == '{' || t[0] == '[' || t.StartsWith(CmStartMark, StringComparison.Ordinal)) return Mask(line);
            Match m;
            try { m = RxLeadValue.Match(line); }
            catch (RegexMatchTimeoutException) { return Unchecked; }
            if (!m.Success) return Mask(line);
            string v = m.Groups["v"].Value, bare = v.Trim('"', '\'');
            string rest = line.Substring(m.Length);
            if (bare.Length == 0 || bare == Hidden || RxPlain.IsMatch(bare)) return Mask(line);
            string q = v.Length > 1 && (v[0] == '"' || v[0] == '\'') && v[v.Length - 1] == v[0] ? v.Substring(0, 1) : "";
            return m.Groups["n"].Value + q + Hidden + q + Mask(rest);
        }

        // The first and the last line of a private key in PEM form, for a log that is read line by line.
        public static bool PemBegins(string line)
        {
            return line != null && line.IndexOf("-----BEGIN ", StringComparison.Ordinal) >= 0 && line.IndexOf("PRIVATE KEY-----", StringComparison.Ordinal) >= 0
                && line.IndexOf("-----END ", StringComparison.Ordinal) < 0;
        }

        public static bool PemEnds(string line)
        {
            return line != null && line.IndexOf("-----END ", StringComparison.Ordinal) >= 0;
        }

        // Hides the secrets in a text. A CMTrace line keeps its shape: only its message is changed. A text that is too
        // complex to check in time is replaced as a whole, a message of a CMTrace line as that message.
        public static string Mask(string s)
        {
            if (string.IsNullOrEmpty(s) || s.Length < 6) return s;
            int end = s.IndexOf(CmEndMark, StringComparison.Ordinal);
            if (end < 0) return MaskPart(s);
            // message, end of line, message, end of line... Each end that is a real one is kept as it is.
            StringBuilder b = new StringBuilder(s.Length);
            int from = 0, ends = 0;
            bool changed = false;
            while (end >= 0)
            {
                Match m;
                // Each try reads at most the length of one end of a line; a text with very many of them is not a log line.
                try { m = ++ends > 4096 ? null : RxCmEnd.Match(s, end); }
                catch (RegexMatchTimeoutException) { m = null; }
                if (m == null) return Unchecked;
                if (m.Success)
                {
                    string part = s.Substring(from, end - from);
                    string masked = MaskPart(part);
                    if (masked != part) changed = true;
                    // The attributes are checked too (a context="..." can carry anything); a clean end stays as it was.
                    string endPart = MaskPart(m.Value);
                    if (endPart != m.Value) changed = true;
                    b.Append(masked).Append(endPart);
                    from = end + m.Length;
                    end = s.IndexOf(CmEndMark, from, StringComparison.Ordinal);
                }
                else end = s.IndexOf(CmEndMark, end + CmEndMark.Length, StringComparison.Ordinal);
            }
            if (from < s.Length)
            {
                string rest = s.Substring(from);
                string masked = MaskPart(rest);
                if (masked != rest) changed = true;
                b.Append(masked);
            }
            return changed ? b.ToString() : s;
        }

        static string MaskPart(string s)
        {
            try { return MaskText(s); }
            catch (RegexMatchTimeoutException)
            {
                // The start of a CMTrace line stays, so the line is still one.
                return s.StartsWith(CmStartMark, StringComparison.Ordinal) ? CmStartMark + Unchecked : Unchecked;
            }
        }

        // Whether the text has two groups of n letters or digits (digits only) joined by a hyphen, as a product key and a
        // BitLocker recovery password have: a quick look before the patterns run.
        static bool DashGroups(string s, int n, bool digits)
        {
            for (int i = n; i + n < s.Length; i++)
            {
                if (s[i] != '-') continue;
                bool ok = true;
                for (int k = 1; k <= n && ok; k++) ok = Unit(s[i - k], digits) && Unit(s[i + k], digits);
                if (ok) return true;
            }
            return false;
        }

        static bool Unit(char c, bool digits)
        {
            if (c >= '0' && c <= '9') return true;
            return !digits && c >= 'A' && c <= 'Z';
        }

        // Whether a lower-case word is in the lower-case text. Without such a text (it is not plain ASCII), always.
        static bool Has(string low, string word)
        {
            return low == null || low.IndexOf(word, StringComparison.Ordinal) >= 0;
        }

        static string MaskText(string s)
        {
            if (string.IsNullOrEmpty(s) || s.Length < 6) return s;
            MatchEvaluator h = Hide;
            // Most log lines hold none of the words a pattern needs: looking for the words first is many times faster than
            // running every pattern. ToLowerInvariant folds the same letters to ASCII as the case-blind patterns do (the
            // Kelvin sign to k, for example), also in a line with other letters.
            string low = s.ToLowerInvariant();
            bool names = Has(low, "pass") || Has(low, "pwd") || Has(low, "secret") || Has(low, "token") || Has(low, "key") || Has(low, "sig");
            string r = s;
            // ConvertTo-SecureString first: -Password (ConvertTo-SecureString 'text' ...) is otherwise taken as -Password
            // with the value "(ConvertTo-SecureString", and the text stays.
            if (Has(low, "securestring"))
            {
                r = RxSecure.Replace(r, h);
                r = RxSecurePipe.Replace(r, HideBefore);
            }
            if (Has(low, "-----begin ")) r = RxPem.Replace(r, HidePem);
            if (Has(low, "passphrase") || Has(low, "key content")) r = RxToEnd.Replace(r, h);
            // Before the pairs: NetworkAccessPassword=<![CDATA[<PolicySecret ...> would else lose only its first word.
            if (Has(low, "<policysecret")) r = RxPolicySecret.Replace(r, HideAlways);
            if (Has(low, "araiamzmzm")) r = RxDjoin.Replace(r, HideAlways);
            if (names)
            {
                r = RxPair.Replace(r, h);
                r = RxSwitch.Replace(r, h);
            }
            if (Has(low, "bearer") || Has(low, "basic")) r = RxBearer.Replace(r, h);
            if (Has(low, "://") && Has(low, "@")) r = RxUserInfo.Replace(r, h);
            if (Has(low, "net"))
            {
                r = RxNetUser.Replace(r, h);
                r = RxNetUse.Replace(r, h);
            }
            if (Has(low, "schtasks")) r = RxTaskPass.Replace(r, h);
            if (Has(low, "psexec")) r = RxPsexecPass.Replace(r, h);
            if (Has(low, "cmdkey")) r = RxCmdkeyPass.Replace(r, h);
            if (Has(low, "-e") || Has(low, "/e")) r = RxEncoded.Replace(r, h);
            if ((names || Has(low, "accountdata")) && Has(low, "<")) r = RxXml.Replace(r, h);
            if (names && Has(low, "&lt;")) r = RxXmlEscaped.Replace(r, h);
            if (Has(low, "tv1:")) r = RxCode.Replace(r, h);
            if (Has(low, "eyj")) r = RxJson64.Replace(r, h);
            if (Has(low, "ghp_") || Has(low, "gho_") || Has(low, "ghu_") || Has(low, "ghs_") || Has(low, "ghr_") || Has(low, "github_pat_") || Has(low, "glpat-") || Has(low, "xox") || Has(low, "tskey-")) r = RxKnownToken.Replace(r, h);
            if (Has(low, "8q~")) r = RxAzureSecret.Replace(r, h);
            if (Has(low, "==")) r = RxAccountKey.Replace(r, h);
            if (DashGroups(s, 5, false)) r = RxProductKey.Replace(r, HideProductKey);
            if (DashGroups(s, 6, true)) r = RxRecovery.Replace(r, HideProductKey);
            if (Has(low, "https://")) r = RxWebhook.Replace(r, h);
            if (Has(low, "cookie")) r = RxCookie.Replace(r, h);
            if (Has(low, "sig%3d")) r = RxSigEncoded.Replace(r, h);
            if (Has(low, "key")) r = RxKey.Replace(r, HideKey);
            if (Has(low, "pass")) r = RxPass.Replace(r, HidePass);
            if (Has(low, "passw")) r = RxSpacedPass.Replace(r, HideSpaced);
            if (Has(low, "\\") && Has(low, ":")) r = RxDomainUser.Replace(r, HideKey6);
            if (Has(low, "challenge") || Has(low, "otp")) r = RxChallenge.Replace(r, HideWithDigit);
            if (Has(low, "cid")) r = RxCid.Replace(r, HideAlways);
            if (Has(low, "_smstsreserved")) r = RxReserved.Replace(r, h);
            if (names && Has(low, "variable")) r = RxVariable.Replace(r, h);
            if (Has(low, "passw") && Has(low, "is")) r = RxIs.Replace(r, h);
            if (Has(low, "aws_")) r = RxSpaced.Replace(r, h);
            if (names && Has(low, "/d")) r = RxRegAdd.Replace(r, h);
            if (names && Has(low, "reg_")) r = RxRegLine.Replace(r, h);
            if (Has(low, "curl")) r = RxCurlUser.Replace(r, HideValue);
            if (Has(low, "-p") && (Has(low, "sqlcmd") || Has(low, "osql") || Has(low, "isql") || Has(low, "bcp"))) r = RxSqlPass.Replace(r, HideValue);
            if (Has(low, "7z")) r = RxZipPass.Replace(r, HideValue);
            if (Has(low, "certutil")) r = RxCertPass.Replace(r, HideValue);
            if (Has(low, "-pw")) r = RxPw.Replace(r, HideValue);
            if (Has(low, "ldifde") || Has(low, "csvde")) r = RxLdifde.Replace(r, HideValue);
            return r == s ? s : r;
        }

        static int MaskPairs(List<Pair> list)
        {
            int n = 0;
            if (list == null) return 0;
            foreach (Pair p in list)
            {
                string m = Mask(p.Value);
                if (m != p.Value) { p.Value = m; n++; }
            }
            return n;
        }

        static int MaskEvidence(Evidence e)
        {
            if (e == null) return 0;
            string x = Mask(e.Text);
            if (x == e.Text) return 0;
            e.Text = x;
            return 1;
        }

        // Masks every text of a session in place. Returns how many texts changed.
        public static int MaskSession(Session s)
        {
            int n = MaskPairs(s.Info);
            for (int k = 0; k < s.Notes.Count; k++)
            {
                string m = Mask(s.Notes[k]);
                if (m != s.Notes[k]) { s.Notes[k] = m; n++; }
            }
            n += MaskPairs(s.Names);
            foreach (Item i in s.Items)
            {
                // The name of a step or an app can be made from its command line ("Run: tool.exe /password=x"). The key,
                // which links events to the item, stays.
                string name = Mask(i.Name);
                if (name != i.Name) { i.Name = name; n++; }
                n += MaskPairs(i.Info);
                foreach (Attempt a in i.Attempts)
                {
                    string c = Mask(a.Command);
                    if (c != a.Command) { a.Command = c; n++; }
                }
            }
            // Names of the apps the device lists as assigned come from the logs and the registry.
            if (s.Assigned != null)
                foreach (AssignedApp a in s.Assigned)
                {
                    if (a == null) continue;
                    string an = Mask(a.Name);
                    if (an != a.Name) { a.Name = an; n++; }
                }
            foreach (TEvent e in s.Events)
            {
                string t = Mask(e.Text);
                if (t != e.Text) { e.Text = t; n++; }
                n += MaskEvidence(e.Evidence);
            }
            foreach (Finding f in s.Findings)
            {
                string m = Mask(f.Message);
                if (m != f.Message) { f.Message = m; n++; }
                // Titles carry the names of items, which come from the logs.
                string t = Mask(f.Title);
                if (t != f.Title) { f.Title = t; n++; }
                string h = Mask(f.Hint);
                if (h != f.Hint) { f.Hint = h; n++; }
                n += MaskEvidence(f.Evidence);
            }
            // The reason of a network outage is the error of the upload, which can name the link.
            if (s.Outages != null)
                foreach (NetOutage o in s.Outages)
                {
                    if (o == null) continue;
                    string r = Mask(o.Reason);
                    if (r != o.Reason) { o.Reason = r; n++; }
                }
            return n;
        }

        // A masked copy, so the session the agent keeps reading stays as it is.
        public static Session MaskedCopy(Session s)
        {
            Session c = Session.FromJson(s.ToJson());
            MaskSession(c);
            return c;
        }
    }

    // ---------- statistics over many enrollments ----------

    // One app, script or step, over every enrollment it was part of.
    public sealed class FleetItem
    {
        public string Name, Kind;
        public int Devices, Done, Failed, Running;
        public double TotalSeconds, MaxSeconds;
        public int Timed;
        public string SlowestOn, FailedOn;
        // Win32 app downloads: their time, and the speed where it is known.
        public int Downloads, Speeds;
        public double DownloadSeconds, DownloadMbit;

        public double AvgDownloadSeconds
        {
            get { return Downloads == 0 ? 0 : DownloadSeconds / Downloads; }
        }

        public double AvgDownloadMbit
        {
            get { return Speeds == 0 ? 0 : DownloadMbit / Speeds; }
        }

        public double AvgSeconds
        {
            get { return Timed == 0 ? 0 : TotalSeconds / Timed; }
        }

        // Out of the devices where it has finished, so devices still working on it do not lower the rate.
        public double FailRate
        {
            get { return Done + Failed == 0 ? 0 : Failed * 100.0 / (Done + Failed); }
        }
    }

    // One enrollment.
    public sealed class FleetRun
    {
        public string Computer, Kind, Profile, Slowest, Key;
        public DateTime? StartUtc, EndUtc;
        public int Items, Done, Failed, Running, Waiting;
        public double Seconds, SlowestSeconds;
        // From a history record (DeploymentRecord): its session is no longer kept, so it has no items to count.
        public bool FromHistory;

        // Nothing runs and nothing waits any more.
        public bool Finished
        {
            get { return Items > 0 && Running == 0 && Waiting == 0 && Seconds > 0; }
        }
    }

    public sealed class FleetStats
    {
        public readonly List<FleetItem> Items = new List<FleetItem>();
        public readonly List<FleetRun> Runs = new List<FleetRun>();
        public double AvgSeconds, MedianSeconds, LongestSeconds;
        public int Finished, WithFailures;

        // Policies and profiles arrive in an instant and say nothing about time, so they are left out.
        static bool Timed(Item i)
        {
            if (i.PhaseKey == Phases.Restarts) return false;
            return i.PhaseKey != Phases.Policies && i.Kind != Kinds.Policy && i.Kind != Kinds.Profile && i.Key != SccmFeed.RunKey;
        }

        // Only items that ran to an end count towards the times. Skipped and not applicable ones did not run.
        static bool Ran(Item i)
        {
            State st = i.State;
            return st == State.Succeeded || st == State.Failed || (st == State.WaitingReboot && i.EndUtc.HasValue);
        }

        public static FleetRun RunOf(Session s, DateTime nowUtc)
        {
            FleetRun r = new FleetRun();
            r.Computer = s.Computer;
            r.Kind = s.Kind;
            r.Profile = s.GetInfo("Task sequence") ?? s.GetInfo("Autopilot profile");
            DateTime? first = null, last = null;
            foreach (Item i in s.Items)
            {
                if (!Timed(i)) continue;
                r.Items++;
                if (States.IsComplete(i.State)) r.Done++;
                if (i.State == State.Failed && !TsOutcome.WentOn(s, i)) r.Failed++;
                if (States.IsActive(i.State)) r.Running++;
                if (i.State == State.Pending) r.Waiting++;
                DateTime a = i.StartUtc ?? i.FirstUtc;
                DateTime b = i.EndUtc ?? (States.IsFinal(i.State) ? i.LastUtc : (s.ClockUtc.Year > 2000 ? s.ClockUtc : nowUtc));
                if (a.Year < 2001) continue;
                if (first == null || a < first.Value) first = a;
                if (last == null || b > last.Value) last = b;
                TimeSpan? d = i.Duration(b);
                if (d.HasValue && d.Value.TotalSeconds > r.SlowestSeconds)
                {
                    r.SlowestSeconds = d.Value.TotalSeconds;
                    r.Slowest = i.DisplayName;
                }
            }
            r.StartUtc = first;
            r.EndUtc = last;
            if (first.HasValue && last.HasValue && last.Value > first.Value) r.Seconds = OffTime.Active(s, first.Value, last.Value).TotalSeconds;
            return r;
        }

        public static FleetStats Build(IEnumerable<Session> sessions, DateTime nowUtc)
        {
            return Build(sessions, null, nowUtc);
        }

        // keys, when given, holds the upload name of each session in the same order, kept on its run.
        public static FleetStats Build(IEnumerable<Session> sessions, IList<string> keys, DateTime nowUtc)
        {
            FleetStats st = new FleetStats();
            Dictionary<string, FleetItem> byName = new Dictionary<string, FleetItem>(StringComparer.OrdinalIgnoreCase);
            List<double> totals = new List<double>();
            int n = 0;
            foreach (Session s in sessions)
            {
                if (s == null) { n++; continue; }
                FleetRun run = RunOf(s, nowUtc);
                if (keys != null && n < keys.Count) run.Key = keys[n];
                n++;
                st.Runs.Add(run);
                if (run.Failed > 0) st.WithFailures++;
                if (run.Finished)
                {
                    st.Finished++;
                    totals.Add(run.Seconds);
                }
                HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (Item i in s.Items)
                {
                    if (!Timed(i)) continue;
                    string key = i.Kind + "|" + i.DisplayName;
                    if (!seen.Add(key)) continue;
                    FleetItem f;
                    if (!byName.TryGetValue(key, out f))
                    {
                        f = new FleetItem();
                        f.Name = i.DisplayName;
                        f.Kind = i.Kind;
                        byName[key] = f;
                        st.Items.Add(f);
                    }
                    f.Devices++;
                    if (i.State == State.Failed)
                    {
                        f.Failed++;
                        if (f.FailedOn == null) f.FailedOn = s.Computer;
                    }
                    else if (States.IsComplete(i.State)) f.Done++;
                    else if (States.IsActive(i.State)) f.Running++;
                    TrackVice.Downloads.Count(f, i);
                    if (!Ran(i)) continue;
                    TimeSpan? d = i.Duration(nowUtc);
                    if (!d.HasValue) continue;
                    f.Timed++;
                    f.TotalSeconds += d.Value.TotalSeconds;
                    if (f.SlowestOn == null || d.Value.TotalSeconds > f.MaxSeconds)
                    {
                        f.MaxSeconds = d.Value.TotalSeconds;
                        f.SlowestOn = s.Computer;
                    }
                }
            }
            st.Items.Sort(delegate (FleetItem a, FleetItem b)
            {
                int c = b.AvgSeconds.CompareTo(a.AvgSeconds);
                return c != 0 ? c : string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
            });
            st.Runs.Sort(delegate (FleetRun a, FleetRun b) { return (b.StartUtc ?? DateTime.MinValue).CompareTo(a.StartUtc ?? DateTime.MinValue); });
            if (totals.Count > 0)
            {
                totals.Sort();
                double sum = 0;
                foreach (double t in totals) sum += t;
                st.AvgSeconds = sum / totals.Count;
                st.MedianSeconds = totals.Count % 2 == 1 ? totals[totals.Count / 2] : (totals[totals.Count / 2 - 1] + totals[totals.Count / 2]) / 2;
                st.LongestSeconds = totals[totals.Count - 1];
            }
            return st;
        }

        // Adds the runs of history records whose sessions were not read (DeploymentRecords.Without), and counts the
        // finished ones, failures and times again over all runs. The items table stays the sessions' own.
        public int AddHistory(IEnumerable<DeploymentRecord> records)
        {
            int n = 0;
            if (records != null)
                foreach (DeploymentRecord r in records)
                {
                    if (r == null) continue;
                    Runs.Add(DeploymentRecords.RunOf(r));
                    n++;
                }
            if (n == 0) return 0;
            Runs.Sort(delegate (FleetRun a, FleetRun b) { return (b.StartUtc ?? DateTime.MinValue).CompareTo(a.StartUtc ?? DateTime.MinValue); });
            Finished = 0;
            WithFailures = 0;
            List<double> totals = new List<double>();
            foreach (FleetRun run in Runs)
            {
                if (run.Failed > 0) WithFailures++;
                if (run.Finished) { Finished++; totals.Add(run.Seconds); }
            }
            AvgSeconds = MedianSeconds = LongestSeconds = 0;
            if (totals.Count > 0)
            {
                totals.Sort();
                double sum = 0;
                foreach (double t in totals) sum += t;
                AvgSeconds = sum / totals.Count;
                MedianSeconds = totals.Count % 2 == 1 ? totals[totals.Count / 2] : (totals[totals.Count / 2 - 1] + totals[totals.Count / 2]) / 2;
                LongestSeconds = totals[totals.Count - 1];
            }
            return n;
        }

        // The apps, scripts and steps, one per line.
        public string ToCsv()
        {
            StringBuilder b = new StringBuilder("Name,Kind,Devices,Done,Failed,Fail rate %,Average s,Longest s,Slowest on\r\n");
            foreach (FleetItem f in Items)
                b.Append(Q(f.Name)).Append(',').Append(Q(f.Kind)).Append(',').Append(f.Devices).Append(',').Append(f.Done).Append(',').Append(f.Failed).Append(',')
                    .Append(N(f.FailRate, "0.#")).Append(',').Append(N(f.AvgSeconds, "0")).Append(',')
                    .Append(N(f.MaxSeconds, "0")).Append(',').Append(Q(f.SlowestOn)).Append("\r\n");
            return b.ToString();
        }

        // The enrollments, one per line. Times are UTC.
        public string RunsToCsv()
        {
            StringBuilder b = new StringBuilder("Device,Deployment,Profile,Started (UTC),Ended (UTC),Duration s,Finished,Items,Done,Failed,Slowest part,Slowest part s\r\n");
            foreach (FleetRun r in Runs)
                b.Append(Q(r.Computer)).Append(',').Append(Q(r.Kind)).Append(',').Append(Q(r.Profile)).Append(',')
                    .Append(Q(r.StartUtc.HasValue ? r.StartUtc.Value.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) : "")).Append(',')
                    .Append(Q(r.EndUtc.HasValue ? r.EndUtc.Value.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) : "")).Append(',')
                    .Append(N(r.Seconds, "0")).Append(',').Append(r.Finished ? "Yes" : "No").Append(',')
                    .Append(r.Items).Append(',').Append(r.Done).Append(',').Append(r.Failed).Append(',')
                    .Append(Q(r.Slowest)).Append(',').Append(N(r.SlowestSeconds, "0")).Append("\r\n");
            return b.ToString();
        }

        static string N(double v, string format)
        {
            return v.ToString(format, CultureInfo.InvariantCulture);
        }

        static string Q(string s)
        {
            s = s ?? "";
            // Keep spreadsheets from running a value as a formula.
            if (s.Length > 0 && "=+-@\t\r".IndexOf(s[0]) >= 0) s = "'" + s;
            return "\"" + s.Replace("\"", "\"\"").Replace("\r", " ").Replace("\n", " ") + "\"";
        }
    }

    // ---------- alerts ----------

    public sealed class Alert
    {
        public string Key, Title, Text, Level;
        public List<Pair> Facts = new List<Pair>();
    }

    // Decides what is worth telling someone about, each thing once.
    public sealed class AlertWatch
    {
        readonly HashSet<string> sent = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        bool sawActive;

        // Failures that ended before this time are history, not news: a device enrolled long ago has plenty.
        public DateTime OlderIgnoredUtc = DateTime.MinValue;

        public AlertWatch(IEnumerable<string> alreadySent)
        {
            if (alreadySent != null) foreach (string k in alreadySent) sent.Add(k);
        }

        public IEnumerable<string> Sent
        {
            get { return sent; }
        }

        static Alert Make(Session s, string key, string level, string title, string text)
        {
            Alert a = new Alert();
            a.Key = key;
            a.Level = level;
            a.Title = title;
            a.Text = text;
            a.Facts.Add(new Pair("Device", s.Computer));
            string profile = s.GetInfo("Task sequence") ?? s.GetInfo("Autopilot profile");
            if (profile != null) a.Facts.Add(new Pair("Deployment", profile));
            a.Facts.Add(new Pair("Progress", CountsText(s)));
            return a;
        }

        static string CountsText(Session s)
        {
            ItemCounts c = ItemCounts.Of(s);
            return c.Done + " of " + c.Total + " done, " + c.Failed + " failed";
        }

        // Titles such as "tried 3 times" or "no progress for 12 min" change as time passes, so an item's finding is known by its kind and item.
        public static string KeyOf(Finding f)
        {
            return f.Kind + "|" + (string.IsNullOrEmpty(f.ItemKey) ? f.Title ?? "" : f.ItemKey);
        }

        // Only errors are sent: failed items, items not detected after install, a failed task sequence, the ESP time limit.
        public static bool Worthy(Finding f)
        {
            return f.Severity >= 2 && f.Kind != FindingKinds.MdmErrors && f.Kind != FindingKinds.NoUploads;
        }

        DateTime When(Session s, Finding f)
        {
            Item i = string.IsNullOrEmpty(f.ItemKey) ? null : s.Find(f.ItemKey);
            if (i != null)
            {
                DateTime t = i.EndUtc ?? i.LastUtc;
                return t > f.TimeUtc ? t : f.TimeUtc;
            }
            return f.TimeUtc;
        }

        public List<Alert> Check(Session s, bool idle)
        {
            return Check(s, idle, DateTime.UtcNow);
        }

        // The alerts that are new since the last call.
        public List<Alert> Check(Session s, bool idle, DateTime nowUtc)
        {
            List<Alert> list = new List<Alert>();
            foreach (Finding f in s.Findings)
            {
                if (!Worthy(f)) continue;
                string key = KeyOf(f);
                if (sent.Contains(key)) continue;
                // Not remembered, so an old item that fails again later is still reported.
                DateTime when = When(s, f);
                if (when.Year > 2000 && when < OlderIgnoredUtc) continue;
                sent.Add(key);
                Alert a = Make(s, key, "error", s.Computer + ": " + f.Title, f.Message);
                if (!string.IsNullOrEmpty(f.Hint)) a.Facts.Add(new Pair("What to do", f.Hint));
                list.Add(a);
            }
            if (s.CountActive > 0) sawActive = true;
            // Finished: something ran while this agent watched, and now nothing does.
            if (idle && sawActive && s.Items.Count > 0 && s.CountActive == 0)
            {
                sawActive = false;
                DateTime? first = s.FirstUtc;
                // Account setup after pre-provisioning adds items, and is a second finish worth a message.
                string key = "finished|" + (first.HasValue ? first.Value.ToString("yyyyMMddHH", CultureInfo.InvariantCulture) : "") + "|" + s.Items.Count;
                if (sent.Add(key))
                {
                    int failed = s.Count(State.Failed);
                    FleetRun run = FleetStats.RunOf(s, nowUtc);
                    Alert a = Make(s, key, failed > 0 ? "error" : "good", s.Computer + (failed > 0 ? ": finished with " + failed + " failed" : ": deployment finished"),
                        "Nothing has been running for a while." + (run.Seconds > 0 ? " It took " + Txt.DurationShort(TimeSpan.FromSeconds(run.Seconds)) + "." : "")
                        + (run.Slowest != null ? " The slowest part was " + run.Slowest + " (" + Txt.DurationShort(TimeSpan.FromSeconds(run.SlowestSeconds)) + ")." : ""));
                    list.Add(a);
                }
            }
            return list;
        }
    }

    // Posts an alert to a webhook: a Teams workflow ("When a Teams webhook request is received"), or anything that takes JSON with a text.
    public static class AlertSender
    {
        public const int TimeoutMs = 15000;
        // Teams refuses cards above about 28 KB, so long texts are cut.
        const int MaxText = 2000, MaxFact = 500;

        public static string Json(string s)
        {
            StringBuilder b = new StringBuilder("\"");
            foreach (char c in s ?? "")
            {
                if (c == '"' || c == '\\') b.Append('\\').Append(c);
                else if (c == '\n') b.Append("\\n");
                else if (c == '\r') { }
                else if (c == '\t') b.Append("\\t");
                else if (c < ' ' || c == '\u2028' || c == '\u2029') b.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                else b.Append(c);
            }
            return b.Append('"').ToString();
        }

        static string Cut(string s, int max)
        {
            if (s == null || s.Length <= max) return s ?? "";
            return s.Substring(0, max - 3) + "...";
        }

        // Teams shows a Markdown link in a card's text as a link: [Sign in again](https://...) from the name of an app or a
        // line of a log on the device would be a link with words of the sender's choice in the administrator's channel.
        // A zero-width space between ] and ( leaves the text as it reads and makes it no link. An address written out is
        // still shown as the address it is.
        public static string CardText(string s)
        {
            if (string.IsNullOrEmpty(s) || s.IndexOf("](", StringComparison.Ordinal) < 0) return s ?? "";
            return s.Replace("](", "]\u200B(");
        }

        // An adaptive card for Teams, with the same words as plain text for everything else.
        public static string Payload(Alert a)
        {
            string color = a.Level == "error" ? "Attention" : a.Level == "warning" ? "Warning" : "Good";
            string title = Cut(a.Title, MaxFact), text = Cut(a.Text, MaxText);
            StringBuilder plain = new StringBuilder(title).Append("\n").Append(text);
            StringBuilder facts = new StringBuilder();
            foreach (Pair p in a.Facts)
            {
                if (facts.Length > 0) facts.Append(',');
                string v = Cut(p.Value, MaxFact);
                facts.Append("{\"title\":").Append(Json(CardText(p.Key))).Append(",\"value\":").Append(Json(CardText(v))).Append('}');
                plain.Append("\n").Append(p.Key).Append(": ").Append(v);
            }
            return "{\"type\":\"message\",\"text\":" + Json(plain.ToString()) + ",\"attachments\":[{\"contentType\":\"application/vnd.microsoft.card.adaptive\",\"contentUrl\":null,\"content\":{"
                + "\"$schema\":\"http://adaptivecards.io/schemas/adaptive-card.json\",\"type\":\"AdaptiveCard\",\"version\":\"1.4\",\"body\":["
                + "{\"type\":\"TextBlock\",\"size\":\"Medium\",\"weight\":\"Bolder\",\"wrap\":true,\"color\":\"" + color + "\",\"text\":" + Json(CardText(title)) + "},"
                + "{\"type\":\"TextBlock\",\"wrap\":true,\"text\":" + Json(CardText(text)) + "},"
                + "{\"type\":\"FactSet\",\"facts\":[" + facts + "]},"
                + "{\"type\":\"TextBlock\",\"isSubtle\":true,\"size\":\"Small\",\"wrap\":true,\"text\":" + Json("TrackVice " + Program.Version) + "}]}}]}";
        }

        static bool IsLoopback(Uri u)
        {
            return u.IsLoopback;
        }

        // Null when the address can be used. Alerts go over https; plain http only to this computer, for testing.
        public static string Problem(string url)
        {
            Uri u;
            if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url.Trim(), UriKind.Absolute, out u)) return "The alert address is not a web address.";
            if (u.Scheme == Uri.UriSchemeHttps) return null;
            if (u.Scheme == Uri.UriSchemeHttp && IsLoopback(u)) return null;
            return "The alert address must start with https://";
        }

        public static void Send(string url, Alert a)
        {
            string problem = Problem(url);
            if (problem != null) throw new StoreException(problem);
            url = url.Trim();
            HttpWebRequest req = Http.Request(url);
            if (IsLoopback(new Uri(url))) req.Proxy = null;
            req.Timeout = TimeoutMs;
            req.ReadWriteTimeout = TimeoutMs;
            req.Method = "POST";
            req.ContentType = "application/json; charset=utf-8";
            req.KeepAlive = false;
            byte[] body = Encoding.UTF8.GetBytes(Payload(a));
            req.ContentLength = body.Length;
            try
            {
                using (Stream s = req.GetRequestStream()) s.Write(body, 0, body.Length);
                // The alert link is a secret: a redirect is not followed with it, and is not taken as accepted.
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                {
                    int status = (int)resp.StatusCode;
                    if (status < 200 || status > 299) throw new StoreException("The alert was not accepted (HTTP " + status + "). TrackVice does not follow a redirect with the alert address.");
                }
            }
            catch (WebException ex)
            {
                HttpWebResponse resp = ex.Response as HttpWebResponse;
                if (resp != null) resp.Close();
                // No answer at all: the network, which the agent waits for (AgentAlerts).
                if (resp == null && UploadFaults.OfWebStatus(ex.Status) == UploadFault.Network)
                    throw new UploadException(UploadFault.Network, "Could not reach " + req.RequestUri.Host + ": " + ex.Message);
                throw new StoreException("The alert was not accepted" + (resp != null ? " (HTTP " + (int)resp.StatusCode + ")" : "") + ": " + ex.Message);
            }
        }
    }

    // ---------- the device's logs ----------

    public static class LogBundle
    {
        public const string Prefix = "logs/";
        public const long MaxBytes = 60L * 1024 * 1024;

        public static string NameFor(string sessionBlob)
        {
            string id = Path.GetFileName(sessionBlob ?? "");
            int dot = id.IndexOf('.');
            if (dot > 0) id = id.Substring(0, dot);
            return Prefix + id + ".zip";
        }

        // The session and every log it read, as one zip. Null when there is nothing to send or it is too large.
        public static byte[] Make(Session s)
        {
            return Make(s, true);
        }

        // maskLogs: see Report.Bundle.
        public static byte[] Make(Session s, bool maskLogs)
        {
            string zip = Path.Combine(Path.GetTempPath(), "TrackVice-logs-" + Guid.NewGuid().ToString("N") + ".zip");
            try
            {
                Report.Bundle(s, zip, Report.ExtraLogs, maskLogs, true);
                FileInfo f = new FileInfo(zip);
                if (!f.Exists || f.Length > MaxBytes) return null;
                return File.ReadAllBytes(zip);
            }
            finally
            {
                try { File.Delete(zip); } catch (Exception) { }
            }
        }

        // Lists which file in the bundle is which log on the device: one "name<TAB>device path" per line.
        public const string IndexName = "trackvice-paths.txt";
        public const long MaxUnpackedBytes = 1024L * 1024 * 1024;

        // Unpacks a bundle into a folder and returns how many files it held.
        public static int Unpack(byte[] zip, string folder)
        {
            return Unpack(zip, folder, null);
        }

        // Same, and fills written with each entry's name in the zip and the file it was written to.
        // The zip comes from the storage, where anyone with the upload link can write, so nothing in it is trusted:
        // not its names, not its sizes and not how many files it says it holds.
        public static int Unpack(byte[] zip, string folder, Dictionary<string, string> written)
        {
            if (zip == null || zip.Length == 0) throw new InvalidDataException("The log bundle is empty.");
            Directory.CreateDirectory(folder);
            int n = 0;
            long total = 0;
            string root = Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            using (MemoryStream ms = new MemoryStream(zip))
            using (ZipArchive a = new ZipArchive(ms, ZipArchiveMode.Read))
            {
                // Checked before anything is written: a bundle of the agent holds some tens of files.
                if (a.Entries.Count > MaxEntries) throw new InvalidDataException("The log bundle holds more than " + MaxEntries + " files. It was not unpacked.");
                long claimed = 0;
                foreach (ZipArchiveEntry e in a.Entries)
                {
                    if (e.Length < 0 || e.Length > MaxUnpackedBytes) throw new InvalidDataException(TooLarge);
                    claimed += e.Length;
                    if (claimed > MaxUnpackedBytes) throw new InvalidDataException(TooLarge);
                }
                // How many files took each name, so the next free "name (k)" is found without trying them all again.
                Dictionary<string, int> taken = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                foreach (ZipArchiveEntry e in a.Entries)
                {
                    // Only the last part of the name is used, so an entry cannot write outside the folder.
                    string name = SafeName(e.FullName);
                    if (name == null) continue;
                    string dest = Path.GetFullPath(Path.Combine(root, name));
                    if (!dest.StartsWith(root, StringComparison.OrdinalIgnoreCase)) continue;
                    // Two entries with the same name both stay, the second as "name (2)".
                    int k;
                    if (!taken.TryGetValue(name, out k)) k = 1;
                    string stem = Path.GetFileNameWithoutExtension(name), ext = Path.GetExtension(name);
                    while (true)
                    {
                        dest = Path.Combine(root, k == 1 ? name : stem + " (" + k + ")" + ext);
                        k++;
                        if (!File.Exists(dest)) break;
                    }
                    taken[name] = k;
                    using (Stream src = e.Open())
                    using (FileStream dst = new FileStream(dest, FileMode.CreateNew, FileAccess.Write))
                    {
                        byte[] buf = new byte[81920];
                        int r;
                        while ((r = src.Read(buf, 0, buf.Length)) > 0)
                        {
                            total += r;
                            if (total > MaxUnpackedBytes) throw new InvalidDataException(TooLarge);
                            dst.Write(buf, 0, r);
                        }
                    }
                    if (written != null && !written.ContainsKey(e.FullName)) written[e.FullName] = dest;
                    n++;
                }
            }
            return n;
        }

        const string TooLarge = "The log bundle is larger than 1 GB when unpacked. It was not unpacked.";
        // More files than this in one bundle and it is not unpacked.
        public const int MaxEntries = 2000;
        // The longest file name that is written. A longer one is cut, and keeps its extension.
        public const int MaxNameChars = 120;
        // What a bundle holds: logs, text, the session and the cab. A file of any other type, such as a program, a script
        // or a shortcut, is written with ".txt" after its name, so nothing in the folder runs when it is opened there.
        static readonly string[] KnownTypes = new string[] { ".log", ".lo_", ".txt", ".json", ".cab", ".csv", ".evtx", ".etl" };

        // CON, NUL, COM1 and the like are devices in every folder, with or without an extension.
        static bool IsDevice(string name)
        {
            int dot = name.IndexOf('.');
            string stem = (dot >= 0 ? name.Substring(0, dot) : name).Trim().ToUpperInvariant();
            if (stem == "CON" || stem == "PRN" || stem == "AUX" || stem == "NUL" || stem == "CONIN$" || stem == "CONOUT$" || stem == "CLOCK$") return true;
            if (stem.Length == 4 && (stem.StartsWith("COM", StringComparison.Ordinal) || stem.StartsWith("LPT", StringComparison.Ordinal)))
                return (stem[3] >= '0' && stem[3] <= '9') || stem[3] == '\u00b9' || stem[3] == '\u00b2' || stem[3] == '\u00b3';
            return false;
        }

        // The file name part of a zip entry, cut at both kinds of slash, without a drive or characters Windows does not allow.
        // It is never the name of a device, never longer than MaxNameChars, and never of a type that Windows runs.
        public static string SafeName(string entry)
        {
            if (string.IsNullOrEmpty(entry)) return null;
            string name = entry;
            int cut = Math.Max(name.LastIndexOf('/'), name.LastIndexOf('\\'));
            if (cut >= 0) name = name.Substring(cut + 1);
            cut = name.LastIndexOf(':');
            if (cut >= 0) name = name.Substring(cut + 1);
            StringBuilder b = new StringBuilder();
            // Format characters, such as the one that writes right to left, would show a name other than the real one.
            foreach (char c in name) b.Append(c < 32 || c == 127 || "<>\"|?*".IndexOf(c) >= 0 || char.GetUnicodeCategory(c) == UnicodeCategory.Format ? '_' : c);
            name = b.ToString().Trim().TrimEnd('.', ' ');
            if (name.Length == 0) return null;
            if (IsDevice(name)) name = "_" + name;
            int dot = name.LastIndexOf('.');
            string ext = dot > 0 ? name.Substring(dot) : "";
            if (dot == 0 || (ext.Length > 0 && Array.IndexOf(KnownTypes, ext.ToLowerInvariant()) < 0))
            {
                name += ".txt";
                ext = ".txt";
            }
            if (name.Length > MaxNameChars)
            {
                string stem = name.Substring(0, MaxNameChars - ext.Length).TrimEnd('.', ' ');
                name = (stem.Length > 0 ? stem : "_") + ext;
            }
            return name;
        }
    }

    // ---------- plain words for why something failed ----------

    public static class Explain
    {
        // What a failed platform script said, for its finding.
        // Of the newest attempt only: an error an earlier run wrote is not blamed on the later one.
        public static string ScriptError(Item i)
        {
            return ScriptVerdict.AttemptError(i, i.Current);
        }

        // A hint for a failure that the exit code alone does not explain.
        public static string Hint(Item i)
        {
            if (i.Kind == Kinds.Script)
                return "Run the script as SYSTEM on a test device to see the same error, for example with PsExec -s. The script's own output is in the events of this item.";
            if (i.Kind == Kinds.Office)
                return "Look in %windir%\\Temp and %temp% for the Office Click-to-Run setup logs, and check that the device reaches the Office CDN.";
            if (i.Kind == Kinds.MsiApp)
                return "The MSI ran in the device context without a user interface. Install it by hand with msiexec /i <file> /qn /l*v log.txt to see where it stops.";
            return null;
        }
    }
}
