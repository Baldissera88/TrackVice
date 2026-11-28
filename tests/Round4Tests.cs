namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Text;

    // Review of the night's new code: names and values on two lines, UTF-16 without a mark, the customer file's checks,
    // the choice of where the code goes in a task sequence, policy numbers and the Key Vault copies.
    public static class Round4Tests
    {
        static string Copy(string text, Encoding enc, LogMask.Text kind)
        {
            using (MemoryStream src = new MemoryStream(enc.GetBytes(text)))
            using (MemoryStream dst = new MemoryStream())
            {
                LogMask.Copy(src, dst, kind, null);
                return enc.GetString(dst.ToArray());
            }
        }

        public static void Run()
        {
            TwoLines();
            Wide();
            CodeFile();
            Choice();
            Policies();
        }

        static void TwoLines()
        {
            Encoding l1 = Encoding.GetEncoding(28591);
            string o = Copy("{\"password\":\n  \"Hunter2Secret\"}\n", l1, LogMask.Text.Bytes);
            T.Eq("{\"password\":\n  \"***\"}\n", o, "two lines: a JSON value on the line after its name is hidden");
            o = Copy("clientSecret =\r\n\r\n   q~8Q~abcdefghij\r\nnext line\r\n", l1, LogMask.Text.Bytes);
            T.Eq("clientSecret =\r\n\r\n   ***\r\nnext line\r\n", o, "two lines: across an empty line, with CRLF kept");
            o = Copy("<![LOG[Setting \"AdminPassword\":\nL0calAdm!n, done]LOG]!><time=\"10:00:00.000+000\" date=\"11-28-2026\" component=\"x\" context=\"\" type=\"1\" thread=\"1\" file=\"\">\n", l1, LogMask.Text.Bytes);
            T.Check(o.IndexOf("L0calAdm!n", StringComparison.Ordinal) < 0 && o.Contains("***, done]LOG]!>"), "two lines: a CMTrace record over two lines: " + o);
            string keep = "PasswordExpirationDays:\n42\nEnter the token:\n<![LOG[Next record]LOG]!>\n\"password\":\n{\n  \"type\": \"text\"\n}\nkey=\n\n\n\n\nlater\n";
            T.Eq(keep, Copy(keep, l1, LogMask.Text.Bytes), "two lines: settings, a new record, an object and a far line stay");
            T.Eq(5, Copy("a\npassword=\nb\nc\nd\n", l1, LogMask.Text.Bytes).Split('\n').Length - 1, "two lines: the number of lines stays");
        }

        static void Wide()
        {
            // Mostly text in another script, as a log of an Asian Windows: few zero bytes, all on one side.
            StringBuilder b = new StringBuilder();
            for (int i = 0; i < 300; i++) b.Append('中');
            b.Append("\r\npassword=Abc12345\r\n");
            for (int i = 0; i < 300; i++) b.Append('文');
            byte[] le = Encoding.Unicode.GetBytes(b.ToString());
            T.Eq(LogMask.Text.WideLittle, LogMask.Detect(le, le.Length), "UTF-16: little endian without a mark, mostly other scripts");
            byte[] be = Encoding.BigEndianUnicode.GetBytes(b.ToString());
            T.Eq(LogMask.Text.WideBig, LogMask.Detect(be, be.Length), "UTF-16: big endian without a mark, mostly other scripts");
            string o = Copy(b.ToString(), Encoding.Unicode, LogMask.Text.WideLittle);
            T.Check(o.IndexOf("Abc12345", StringComparison.Ordinal) < 0 && o.Contains("password=***"), "UTF-16: masked in UTF-16");
            // UTF-8 with a run of zeros, as a log after a crash: not UTF-16.
            byte[] z = new byte[2000];
            byte[] t = Encoding.UTF8.GetBytes("2026-11-28 password=Abc12345 æøå line\r\n");
            Buffer.BlockCopy(t, 0, z, 0, t.Length);
            T.Eq(LogMask.Text.Bytes, LogMask.Detect(z, z.Length), "UTF-16: zeros on both sides are not UTF-16");
            byte[] u8 = Encoding.UTF8.GetBytes("中文 password=Abc12345\r\n");
            T.Eq(LogMask.Text.Bytes, LogMask.Detect(u8, u8.Length), "UTF-16: UTF-8 is bytes");
        }

        static void CodeFile()
        {
            CustomerCode cc = new CustomerCode();
            cc.Name = "Contoso";
            cc.Upload = "https://contosostore.blob.core.windows.net/tv-contoso?sp=cw&sig=abc";
            cc.Agent = "https://contosostore.blob.core.windows.net/trackvice-agent?sp=r&sig=def";
            using (System.Security.Cryptography.RSACryptoServiceProvider rsa = UpdateKeys.Create()) cc.Key = UpdateKeys.PublicKey(rsa);
            string code = cc.ToString();
            string dir = Path.Combine(Path.GetTempPath(), "tv-r4-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                File.WriteAllText(Path.Combine(dir, "C.customer"), code);
                T.Eq(code, CustomerInstall.FromFile(dir, "C.customer"), "customer file: a plain file is read");
                FileIdentity.Test = delegate (FileStream f, string p) { return false; };
                bool refused = false;
                try { CustomerInstall.FromFile(dir, "C.customer"); }
                catch (ArgumentException) { refused = true; }
                T.Check(refused, "customer file: a file reached through a link is not read");
            }
            finally
            {
                FileIdentity.Test = null;
                Directory.Delete(dir, true);
            }
        }

        static void Choice()
        {
            const string Share = "\\\\cm01.contoso.com\\Sources\\TrackVice", Code = "tv1:made-up-code-for-contoso", Ts = "P0100231";
            MemorySmsSite site = MemorySmsSite.Demo(false, null);
            MemoryFiles files = new MemoryFiles();
            files.Folders[Share] = new List<string>();
            TsAgentSetup setup = new TsAgentSetup(site, files, new MemoryCopies(), "1.5.1", delegate (string q) { return true; });
            T.Check(setup.UseCodeFile, "choice: the code file is the default");
            TsResult r = setup.MakePackage(setup.Read(null), Share, new List<SmsDpGroup>(), Code);
            string pkg = r.PackageId;
            setup.AddSteps(Ts, "x", pkg, Code);
            T.Check(site.Xml[Ts].Contains("/customer-file "), "choice: steps read the file by default");
            setup.UseCodeFile = false;
            T.Check(!setup.PackageText(setup.Read(null), Share, new List<SmsDpGroup>(), Code).Contains(".customer"), "choice: off, the package text names no code file");
            r = setup.AddSteps(Ts, "x", pkg, Code);
            T.Check(site.Xml[Ts].Contains("/customer \"" + Code + "\"") && !site.Xml[Ts].Contains("/customer-file") && r.Text.Contains(TsAgentPlan.CodeInCommandLineChosen), "choice: off, the steps are set to the command line, as chosen");
            MemoryFiles f2 = new MemoryFiles();
            f2.Folders[Share] = new List<string>();
            TsAgentSetup s2 = new TsAgentSetup(MemorySmsSite.Demo(false, null), f2, new MemoryCopies(), "1.5.1", delegate (string q) { return true; });
            s2.UseCodeFile = false;
            s2.MakePackage(s2.Read(null), Share, new List<SmsDpGroup>(), Code);
            T.Eq(0, f2.Texts.Count, "choice: off, no code is written to the package");
            T.Check(TsAgentPackage.ExposureText.Contains("anonymous") && TsAgentPackage.ExposureText.Contains("smsts.log"), "choice: the page says where the code can be read either way");
        }

        static void Policies()
        {
            T.Eq(CustomerAccess.MaxGeneration, CustomerAccess.Generation("upload-99999999999"), "policies: a huge number is TrackVice's, capped");
            T.Eq(CustomerAccess.MaxGeneration, AgentAccess.Generation("agent-read-2147483647"), "policies: int.MaxValue is capped");
            T.Eq(0, CustomerAccess.Generation("upload-" + new string('9', 40)), "policies: a name far too long is not TrackVice's");
            AccessPolicy p = new AccessPolicy();
            p.Id = "agent-read-2147483647";
            bool refused = false;
            string a, b;
            try { AgentAccess.Replace(new List<AccessPolicy> { p }, DateTime.UtcNow, 30, out a, out b); }
            catch (SetupException) { refused = true; }
            T.Check(refused, "policies: no overflow, new links are refused at the limit");
            AccessPolicy q = new AccessPolicy();
            q.Id = "upload-7";
            CustomerAccess.Replace(new List<AccessPolicy> { q }, DateTime.UtcNow, 30, out a, out b);
            T.Eq("upload-8", a, "policies: the next number as before");
            AgentLinksRenewal r = new AgentLinksRenewal();
            r.Changed.Add("Contoso");
            T.Check(r.VaultText().Contains("Contoso") && r.VaultText().Contains("Save my setup to the vault"), "renewal: says which vault copies to save again");
        }
    }
}
