namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Security.Cryptography;
    using System.Text;

    // Values put into the install scripts and command lines that run as SYSTEM on every device.
    public static class InstallScriptSecurityTests
    {
        public static void Run()
        {
            Literals();
            CustomerScriptLine();
            FilledLinksScript();
            TaskSequenceCode();
            SourceFolder();
            InstalledCheck();
            CustomerTool();
            AnsiReading();
            CustomerFile();
        }

        // Windows PowerShell 5.1 reads a script without a byte order mark in the ANSI code page. A value with U+0102 or U+2011
        // is then read with U+201A or U+2018 in it, which ends a single-quoted string. Every filled script carries the mark.
        static void AnsiReading()
        {
            string share = "\\\\fs01\\Kunder\\Sh\u0102; Start-Process calc; #";
            System.Text.Encoding ansi = System.Text.Encoding.GetEncoding(1252);
            // Without the mark the doubling does not help: the value ends early. The reason for the mark and the ASCII rule.
            string misread = ansi.GetString(new UTF8Encoding(false).GetBytes(AgentScript.Quote(share)));
            string rest;
            string early = ReadLiteral(misread, out rest);
            T.Check(early != null && rest.IndexOf("Start-Process", StringComparison.Ordinal) >= 0, "ANSI: without a byte order mark such a value would end early");
            ScriptValues bad = new ScriptValues();
            bad.Upload = share;
            bool refused = false;
            try { AgentScript.Fill(AgentScriptTemplate.Share, bad); }
            catch (SetupException) { refused = true; }
            T.Check(refused, "ANSI: such a value does not get into a script");
            T.Check(ShareStorage.PathProblem(share) != null && ShareStorage.PathProblem("\\\\fs01\\Kunder") == null, "ANSI: New customer refuses such a share path at once");

            ScriptValues v = new ScriptValues();
            v.Download = "\\\\fs01\\Kunder\\agent\\TrackVice.exe";
            v.Upload = "\\\\fs01\\Kunder";
            v.Alert = "https://contoso.example/hook";
            string script = AgentScript.Fill(AgentScriptTemplate.Share, v);
            byte[] bytes = AgentScript.FileBytes(script);
            T.Check(bytes.Length > 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF, "ANSI: a filled script is written with the UTF-8 byte order mark");
            T.Check(!(bytes[3] == 0xEF && bytes[4] == 0xBB), "ANSI: one mark only");
            byte[] twice = AgentScript.FileBytes("\uFEFF" + script);
            T.Eq(bytes.Length, twice.Length, "ANSI: a text that has a mark already does not get a second one");
            string read = new UTF8Encoding(false).GetString(bytes, 3, bytes.Length - 3);
            T.Eq(v.Upload, ValueOf(read, "Upload"), "ANSI: $Upload stays one string");
            Dictionary<string, object> body = IntuneScripts.ScriptBody("TrackVice agent", "Install-TrackViceAgent.ps1", script);
            byte[] sent = Convert.FromBase64String((string)body["scriptContent"]);
            T.Check(sent.Length == bytes.Length && sent[0] == 0xEF && sent[1] == 0xBB && sent[2] == 0xBF, "ANSI: the Intune platform script has one mark");
            T.Eq(script, DownloadReader.Decode((string)body["scriptContent"]), "ANSI: reading the script back from Intune gives the text without the mark");
            string dir = Path.Combine(Path.GetTempPath(), "tv-ansi-" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(dir);
                string f = Path.Combine(dir, "a.ps1");
                AgentScript.Save(f, "\uFEFF" + script);
                byte[] saved = File.ReadAllBytes(f);
                T.Check(saved.Length == bytes.Length && saved[0] == 0xEF && saved[1] == 0xBB && saved[2] == 0xBF, "ANSI: a saved script has one mark");
            }
            finally { try { Directory.Delete(dir, true); } catch (Exception) { } }
            string tool = File.Exists(Path.Combine("agent", "New-TrackViceCustomer.ps1")) ? File.ReadAllText(Path.Combine("agent", "New-TrackViceCustomer.ps1")) : "";
            T.Check(tool.Contains("System.Text.UTF8Encoding -ArgumentList $true") && !tool.Contains("System.Text.UTF8Encoding -ArgumentList $false"), "ANSI: New-TrackViceCustomer.ps1 writes the script with the mark");
            T.Check(tool.Contains("$Value -cmatch '[^\\x20-\\x7E]'"), "ANSI: New-TrackViceCustomer.ps1 refuses values outside printable ASCII");
        }

        // /customer-file: the code from a file next to TrackVice.exe, so it is not in the command line of a task sequence step.
        static void CustomerFile()
        {
            CustomerCode cc = new CustomerCode();
            cc.Name = "Contoso";
            cc.Upload = "https://contosostore.blob.core.windows.net/tv-contoso?sp=cw&sig=abc%2B";
            cc.Agent = "https://contosostore.blob.core.windows.net/trackvice-agent?sp=r&sig=def";
            using (RSACryptoServiceProvider rsa = UpdateKeys.Create()) cc.Key = UpdateKeys.PublicKey(rsa);
            string code = cc.ToString();
            string dir = Path.Combine(Path.GetTempPath(), "tv-cfile-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                string name = TsAgentPackage.CodeFileName(code);
                T.Check(CustomerInstall.FileNameOk(name), "Customer file: the name TrackVice gives is taken: " + name);
                File.WriteAllText(Path.Combine(dir, name), "\uFEFF" + code + "\r\n", new UTF8Encoding(false));
                T.Eq(code, CustomerInstall.FromFile(dir, name), "Customer file: the code is read");
                AgentOptions o = new AgentOptions();
                CustomerInstall.Apply(o, CustomerInstall.FromFile(dir, name));
                T.Check(o.Upload != null && o.Upload.StartsWith("https://contosostore.blob.core.windows.net/", StringComparison.Ordinal), "Customer file: the code is applied");
                string[] badNames = { null, "", "..\\x.customer", "../x.customer", "C:\\x.customer", "x.txt", "x.customer\n", ".customer", "a b.customer", "x.customer:ads", "\\\\srv\\s\\x.customer", "x/..\\y.customer" };
                foreach (string b in badNames)
                {
                    T.Check(!CustomerInstall.FileNameOk(b), "Customer file: name refused: " + (b ?? "null").Replace("\n", "\\n"));
                    bool threw = false;
                    try { CustomerInstall.FromFile(dir, b); }
                    catch (ArgumentException) { threw = true; }
                    T.Check(threw, "Customer file: FromFile refuses the name: " + (b ?? "null").Replace("\n", "\\n"));
                }
                string[] badText = { "tv1:abc\" /update \"\\\\evil\\share", "not a code", "tv1:abc def", "" };
                for (int i = 0; i < badText.Length; i++)
                {
                    string n = "Bad" + i + ".customer";
                    File.WriteAllText(Path.Combine(dir, n), badText[i]);
                    bool threw = false;
                    try { CustomerInstall.FromFile(dir, n); }
                    catch (ArgumentException) { threw = true; }
                    T.Check(threw, "Customer file: a file without a clean code is refused: " + i);
                }
                File.WriteAllBytes(Path.Combine(dir, "Big.customer"), new byte[CustomerInstall.MaxFileBytes + 1]);
                bool big = false;
                try { CustomerInstall.FromFile(dir, "Big.customer"); }
                catch (ArgumentException) { big = true; }
                T.Check(big, "Customer file: a file above the limit is refused");
            }
            finally { Directory.Delete(dir, true); }
        }

        // Reads a single-quoted PowerShell string at the start of text, as PowerShell does: ' and the typographic quotes
        // U+2018 to U+201B end it, and two of them in a row are one quote. Returns the value, and in rest what follows the string.
        static string ReadLiteral(string text, out string rest)
        {
            rest = null;
            if (text.Length == 0 || !CustomerScript.IsQuote(text[0])) return null;
            StringBuilder b = new StringBuilder();
            int i = 1;
            while (i < text.Length)
            {
                char c = text[i];
                if (CustomerScript.IsQuote(c))
                {
                    if (i + 1 < text.Length && CustomerScript.IsQuote(text[i + 1])) { b.Append(text[i + 1]); i += 2; continue; }
                    rest = text.Substring(i + 1);
                    return b.ToString();
                }
                b.Append(c);
                i++;
            }
            return null;
        }

        static readonly string[] Hostile =
        {
            "it's",
            "x' ; Start-Process calc ; '",
            "x\u2019; Start-Process calc; \u2018",
            "x\u2018\u2019\u201A\u201B; iex $env:X; '",
            "x''' + (calc) + '''",
            "\u2019",
            "a\nb\r\n$Sha256 = 'x'",
        };

        static void Literals()
        {
            foreach (string v in Hostile)
            {
                string lit = CustomerScript.Literal(v);
                string rest;
                string back = ReadLiteral(lit, out rest);
                T.Eq(v, back, "Script literal: the value comes back whole: " + v.Replace("\n", "\\n").Replace("\r", "\\r"));
                T.Eq("", rest, "Script literal: nothing follows the string: " + v.Replace("\n", "\\n").Replace("\r", "\\r"));
                T.Eq(lit, AgentScript.Quote(v), "Script literal: the setup quotes the same way: " + v.Replace("\n", "\\n"));
            }
            T.Eq("'ab'", CustomerScript.Literal("a\0b"), "Script literal: a NUL is left out");
            T.Eq("''", CustomerScript.Literal(null), "Script literal: null is empty");
        }

        static string ValueOf(string script, string name)
        {
            foreach (string line in script.Split('\n'))
            {
                if (!line.StartsWith("$" + name + " ", StringComparison.Ordinal) && !line.StartsWith("$" + name + "=", StringComparison.Ordinal)) continue;
                int eq = line.IndexOf('=');
                string after = line.Substring(eq + 1).TrimStart(' ');
                string rest;
                string v = ReadLiteral(after, out rest);
                if (v == null) return null;
                // After the string only the comment may follow.
                string tail = rest.Trim();
                return tail.Length == 0 || tail.StartsWith("#", StringComparison.Ordinal) ? v : null;
            }
            return null;
        }

        static void CustomerScriptLine()
        {
            // A code with a quote of any kind, or any character outside printable ASCII, does not get into a script at all.
            foreach (string code in new string[] { "tv1:abc\u2019; Start-Process calc; #", "tv1:abc'; calc; #", "tv1:abc\u0102x", "tv1:abc\nx" })
            {
                bool refused = false;
                try { CustomerScript.For(code); }
                catch (SetupException) { refused = true; }
                T.Check(refused || ValueOf(CustomerScript.For(code), "Customer") == code, "Customer script: a hostile code is refused or stays one string: " + code.Replace("\n", "\\n"));
                T.Check(refused || code.IndexOf('\'') >= 0, "Customer script: non-ASCII is refused: " + code.Replace("\n", "\\n"));
            }
            string ok = "tv1:abc'; Start-Process calc; #";
            string sc = CustomerScript.For(ok);
            T.Eq(ok, ValueOf(sc, "Customer"), "Customer script: an apostrophe stays in $Customer");
        }

        static void FilledLinksScript()
        {
            ScriptValues v = new ScriptValues();
            v.Download = "https://a.blob.core.windows.net/trackvice-agent/TrackVice.exe?sig='x";
            v.Sha256 = "ABCD";
            v.Upload = "https://a.blob.core.windows.net/trackvice?sig=y'; Start-Process calc; '";
            v.Alert = "https://contoso.example/hook' + (calc) + '";
            v.UpdateKey = "KEY'";
            v.UpdateLink = "\\\\fs01\\it's";
            string s = AgentScript.Fill(AgentScriptTemplate.Links, v);
            T.Eq(v.Download, ValueOf(s, "Download"), "Links script: $Download stays one string");
            T.Eq(v.Upload, ValueOf(s, "Upload"), "Links script: $Upload stays one string");
            T.Eq(v.Alert, ValueOf(s, "Alert"), "Links script: $Alert stays one string");
            T.Eq(v.UpdateKey, ValueOf(s, "UpdateKey"), "Links script: $UpdateKey stays one string");
            T.Eq(v.UpdateLink, ValueOf(s, "UpdateLink"), "Links script: $UpdateLink stays one string");
            string sh = AgentScript.Fill(AgentScriptTemplate.Share, v);
            T.Eq(v.Upload, ValueOf(sh, "Upload"), "Share script: $Upload stays one string");
            // Typographic quotes and every other character outside printable ASCII are refused in every value.
            string[] names = { "Download", "Sha256", "Upload", "Alert", "UpdateKey", "UpdateLink" };
            foreach (string n in names)
                foreach (string bad in new string[] { "x\u2019; calc; \u2018", "\\\\fs01\\Kunder\\Sh\u0102", "x\u200By", "x\ny", "x\u00A0y" })
                {
                    ScriptValues w = new ScriptValues();
                    typeof(ScriptValues).GetField(n).SetValue(w, bad);
                    bool refused = false;
                    try { AgentScript.Fill(AgentScriptTemplate.Links, w); }
                    catch (SetupException) { refused = true; }
                    T.Check(refused, "Script values: " + n + " refuses U+" + ((int)bad[bad.Length > 1 ? Array.FindIndex(bad.ToCharArray(), delegate (char c) { return c < 0x20 || c > 0x7E; }) : 0]).ToString("X4"));
                }
        }

        static string RealCode()
        {
            CustomerCode c = new CustomerCode();
            c.Name = "Contoso \"Ltd\" & Sons";
            c.Upload = "https://contosostore.blob.core.windows.net/tv-contoso?sp=cw&sig=abc%2B";
            c.Agent = "https://contosostore.blob.core.windows.net/trackvice-agent?sp=r&sig=def";
            using (RSACryptoServiceProvider rsa = UpdateKeys.Create()) c.Key = UpdateKeys.PublicKey(rsa);
            c.Alert = "https://contoso.example/alert?a=1&b=\"2\"";
            return c.ToString();
        }

        static void TaskSequenceCode()
        {
            string code = RealCode();
            T.Check(TsAgentPackage.SafeCode(code), "TS code: a customer code TrackVice makes goes into the command line");
            T.Check(TsAgentPackage.SafeCode("tv1:made-up-code-for-contoso"), "TS code: the made-up codes of the tests and demo");
            string[] bad = { null, "", "tv1:", "TV1:abc", "abc", "tv1:abc\" /update \"\\\\evil\\share", "tv1:abc def", "tv1:abc&calc", "tv1:abc\r\ncalc", "tv1:abc%PATH%", "tv1:" + new string('a', 20000) };
            foreach (string b in bad) T.Check(!TsAgentPackage.SafeCode(b), "TS code: refused: " + (b == null ? "null" : b.Length > 40 ? b.Substring(0, 40) : b).Replace("\r", "\\r").Replace("\n", "\\n"));

            MemorySmsSite site = MemorySmsSite.Demo(false, null);
            MemoryFiles files = new MemoryFiles();
            string share = "\\\\cm01.contoso.com\\Sources\\TrackVice";
            files.Folders[share] = new List<string>();
            int asked = 0;
            TsAgentSetup setup = new TsAgentSetup(site, files, new MemoryCopies(), "1.5.1", delegate (string q) { asked++; return true; });
            TsAgentState st = setup.Read(null);
            string pkg = setup.MakePackage(st, share, new List<SmsDpGroup>()).PackageId;
            T.Check(pkg != null, "TS code: the package is made");
            site.Writes.Clear();
            asked = 0;
            string id = "P0100231";
            string before = site.Xml[id];
            TsResult r = setup.AddSteps(id, "x", pkg, "tv1:abc\" /update \"\\\\evil\\share");
            T.Check(!r.Done && r.Text == TsAgentPackage.BadCode, "TS code: a code with a quote is not put in the task sequence");
            T.Eq(0, site.Writes.Count, "TS code: nothing is written to the site");
            T.Eq(0, asked, "TS code: nothing is asked");
            T.Eq(before, site.Xml[id], "TS code: the task sequence is unchanged");
            r = setup.AddSteps(id, "x", pkg, code);
            T.Check(r.Done, "TS code: a real code is accepted: " + r.Text);
            T.Check(site.Xml[id].Contains(code), "TS code: a real code is put in the steps");
        }

        static void SourceFolder()
        {
            T.Check(TsAgentSetup.CheckSource("\\\\cm01.contoso.com\\Sources\\TrackVice") == null, "TS source: a share is accepted");
            string[] bad = { "\\\\?\\C:\\Windows\\Temp", "\\\\.\\C:\\Temp", "\\\\?\\UNC\\cm01\\x", "\\\\cm01\\a\" b", "C:\\Sources", "" };
            foreach (string b in bad) T.Check(TsAgentSetup.CheckSource(b) != null, "TS source: refused: " + b);
        }

        // A standard user can register a task called TrackVice Agent in a folder of their own, or in the root folder running
        // as themselves. The scripts must not take that for the agent and skip the install.
        static void InstalledCheck()
        {
            string[] names = { "Install-TrackViceAgent.ps1", "Install-TrackViceAgent-Links.ps1", "Install-TrackViceAgent-Share.ps1" };
            string[] texts = { AgentScriptTemplate.Text, AgentScriptTemplate.Links, AgentScriptTemplate.Share };
            for (int i = 0; i < names.Length; i++)
            {
                string s = texts[i];
                T.Check(s.Contains("Get-ScheduledTask -TaskPath '\\' -TaskName 'TrackVice Agent'"), "Installed check " + names[i] + ": only the task in the root folder");
                T.Check(s.Contains("Where-Object { $_.Principal.UserId -in 'SYSTEM', 'S-1-5-18', 'NT AUTHORITY\\SYSTEM' }"), "Installed check " + names[i] + ": only a task that runs as SYSTEM");
                T.Check(s.IndexOf("Get-ScheduledTask -TaskName", StringComparison.Ordinal) < 0, "Installed check " + names[i] + ": no search for the name in every folder");
                string path = Path.Combine("agent", names[i]);
                T.Check(File.Exists(path) && File.ReadAllText(path).Replace("\r\n", "\n") == s.Replace("\r\n", "\n"), "Installed check: the copy in the exe is the same as agent/" + names[i]);
            }
        }

        // New-TrackViceCustomer.ps1 fills the links script itself: it must quote as TrackVice does.
        static void CustomerTool()
        {
            string path = Path.Combine("agent", "New-TrackViceCustomer.ps1");
            string s = File.Exists(path) ? File.ReadAllText(path) : "";
            T.Check(s.Contains("return \"'\" + ($Value -replace \"['\\u2018\\u2019\\u201A\\u201B]\", '$0$0') + \"'\""), "New customer tool: every kind of single quote is doubled");
        }
    }
}
