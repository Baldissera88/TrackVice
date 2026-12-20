namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.Text;

    // Status through Intune: the one-line format a device writes, the detection script, the Graph reader, the list that
    // wraps the Autopilot list, and the setup of the remediation. Made-up tenant, IDs and devices.
    public static class IntuneStatusTests
    {
        const string RemId = "8a1b2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c01";
        const string DevA = "8a1b2c3d-4e5f-4a6b-8c7d-9e0f1a2b3ca1", DevB = "8a1b2c3d-4e5f-4a6b-8c7d-9e0f1a2b3cb2", DevC = "8a1b2c3d-4e5f-4a6b-8c7d-9e0f1a2b3cc3";
        const string Group = "8a1b2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c99", Excluded = "8a1b2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c98", Filter = "8a1b2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c97";
        static readonly DateTime Now = new DateTime(2026, 11, 28, 21, 40, 0, DateTimeKind.Utc);

        public static void Run()
        {
            Ids();
            RoundTrip();
            Budget();
            Rejects();
            Codes();
            Fuzz();
            FromScript();
            ScriptText();
            ScriptChecks();
            Views();
            Batches();
            Reader();
            ReaderLinks();
            Catalog();
            CatalogNoConsent();
            SetupBody();
            SetupNew();
            SetupKeeps();
            SetupRefuses();
            SetupLicence();
            Destinations();
        }

        static Guid G(int n)
        {
            return new Guid("4d1e7a20-0000-4000-8000-" + n.ToString("x12"));
        }

        static StatusItem Item(char scope, int n, State s, long? code)
        {
            StatusItem i = new StatusItem();
            i.Scope = scope;
            i.Id = G(n);
            i.State = s;
            i.Code = code;
            return i;
        }

        static DeviceStatus Sample()
        {
            DeviceStatus st = new DeviceStatus();
            st.TimeUtc = Now.AddMinutes(-10);
            st.Parts = "SRN";
            st.Items.Add(Item(StatusItem.Device, 1, State.Succeeded, null));
            st.Items.Add(Item(StatusItem.Device, 2, State.Installing, null));
            st.Items.Add(Item(StatusItem.Device, 3, State.Failed, unchecked((int)0x80070643)));
            st.Items.Add(Item(StatusItem.Device, 4, State.Pending, null));
            st.Items.Add(Item(StatusItem.Other, 5, State.Failed, 1603));
            st.Items.Add(Item(StatusItem.Script, 6, State.Succeeded, null));
            foreach (StatusItem i in st.Items)
            {
                if (i.Scope == StatusItem.Device) st.DeviceApps.Add(i.State);
                else if (i.Scope == StatusItem.Other) st.OtherApps.Add(i.State);
                else st.Scripts.Add(i.State);
            }
            return st;
        }

        static void Ids()
        {
            Guid g = G(42);
            string s = StatusFormat.Id22(g);
            T.Eq(22, s.Length, "status id: 22 characters");
            Guid back;
            T.Check(StatusFormat.TryId(s, out back) && back == g, "status id: read back as the same ID");
            T.Check(!StatusFormat.TryId(s.Substring(0, 21), out back), "status id: 21 characters refused");
            T.Check(!StatusFormat.TryId(s.Substring(0, 21) + "+", out back), "status id: a character outside base64url refused");
            // The last character carries 4 bits that are not part of the ID: only the spelling the script writes is taken.
            char last = s[21];
            char other = last == 'A' ? 'B' : 'A';
            T.Check(!StatusFormat.TryId(s.Substring(0, 21) + other, out back) || StatusFormat.Id22(back) == s.Substring(0, 21) + other, "status id: a second spelling of the same ID refused");
            T.Check(!StatusFormat.TryId(null, out back), "status id: null refused");
        }

        static void RoundTrip()
        {
            DeviceStatus st = Sample();
            string text = StatusFormat.Encode(st);
            T.Check(text.StartsWith("TV1 t=202611282130 v=1 c=SRN h=0 dn=1.1.1.1 d="), "status format: header and device counts first (" + text + ")");
            T.Check(text.EndsWith(" x=0"), "status format: ends with x");
            T.Check(text.IndexOf(StatusFormat.Id22(G(3)) + "F80070643", StringComparison.Ordinal) > 0, "status format: a failed item carries its HRESULT in hex");
            T.Check(text.IndexOf(StatusFormat.Id22(G(5)) + "F643", StringComparison.Ordinal) > 0, "status format: a failed item carries its exit code in hex");
            T.Check(text.IndexOf(" d=" + StatusFormat.Id22(G(3)) + "F", StringComparison.Ordinal) > 0, "status format: failed items first");
            T.Check(text.IndexOf(" un=0.0.0.0", StringComparison.Ordinal) > 0 && text.IndexOf(" u=", StringComparison.Ordinal) < 0, "status format: an empty list has counts and no items");
            string problem;
            DeviceStatus back = StatusFormat.Decode(text + "\r\n", out problem);
            T.Check(back != null, "status format: read back, with the line break PowerShell adds (" + problem + ")");
            if (back == null) return;
            T.Eq(st.TimeUtc, back.TimeUtc, "status format: time");
            T.Eq(DateTimeKind.Utc, back.TimeUtc.Kind, "status format: time is UTC");
            T.Eq("SRN", back.Parts, "status format: ESP parts");
            T.Eq(6, back.Items.Count, "status format: every item");
            T.Eq(4, back.DeviceApps.Total, "status format: device counts");
            T.Eq(1, back.DeviceApps.Failed, "status format: device failed count");
            T.Eq(1, back.OtherApps.Failed, "status format: other failed count");
            T.Eq(1, back.Scripts.Done, "status format: script done count");
            T.Eq(2, back.FailedTotal, "status format: failed in all");
            StatusItem f = null;
            foreach (StatusItem i in back.Items) if (i.Id == G(3)) f = i;
            T.Check(f != null && f.State == State.Failed && f.Code == unchecked((int)0x80070643), "status format: HRESULT read back as the negative number Windows shows");
            foreach (StatusItem i in back.Items) if (i.Id == G(5)) f = i;
            T.Check(f.Code == 1603, "status format: exit code read back as it is");
            T.Eq(text, StatusFormat.Encode(back), "status format: encode(decode(x)) is x");
        }

        static void Budget()
        {
            DeviceStatus st = new DeviceStatus();
            st.TimeUtc = Now;
            st.Parts = "SSR";
            st.Completed = true;
            for (int n = 0; n < 150; n++)
            {
                State s = n % 7 == 0 ? State.Failed : n % 3 == 0 ? State.Installing : State.Succeeded;
                StatusItem i = Item(n % 2 == 0 ? StatusItem.Device : StatusItem.Other, n + 100, s, s == State.Failed ? (long?)unchecked((int)0x87D1041C) : null);
                st.Items.Add(i);
                if (i.Scope == StatusItem.Device) st.DeviceApps.Add(s); else st.OtherApps.Add(s);
            }
            st.Items.Add(Item(StatusItem.Script, 999, State.Failed, 1));
            st.Scripts.Add(State.Failed);
            string text = StatusFormat.Encode(st);
            T.Check(text.Length <= StatusFormat.Budget, "status budget: the line stays inside the budget (" + text.Length + ")");
            T.Check(text.Length <= StatusFormat.MaxChars, "status budget: inside what Intune keeps");
            DeviceStatus back = StatusFormat.Decode(text);
            T.Check(back != null, "status budget: a full line is read back");
            if (back == null) return;
            T.Check(back.Omitted > 0, "status budget: items left out are counted");
            T.Eq(st.Items.Count, back.Items.Count + back.Omitted, "status budget: listed + left out = all");
            T.Eq(75, back.DeviceApps.Total, "status budget: device counts complete although the list is short");
            T.Eq(75, back.OtherApps.Total, "status budget: other counts complete");
            T.Eq(1, back.Scripts.Failed, "status budget: the script count is not pushed out by the app lists");
            T.Check(text.IndexOf(" sn=0.0.0.1", StringComparison.Ordinal) > 0, "status budget: the script counts are there");
            int failedListed = 0;
            foreach (StatusItem i in back.Of(StatusItem.Device)) if (i.State == State.Failed) failedListed++;
            T.Eq(st.DeviceApps.Failed, failedListed, "status budget: every failed device app is listed before the rest");
        }

        static void Rejects()
        {
            string good = StatusFormat.Encode(Sample());
            string id = StatusFormat.Id22(G(1));
            string[][] bad =
            {
                new string[] { "", "empty" },
                new string[] { "TV2 t=202611282130 v=1", "another magic" },
                new string[] { "Hello", "not a status" },
                new string[] { good.Replace("v=1", "v=1 v=2"), "a field twice" },
                new string[] { good + " " + new string('a', 2048), "too long" },
                new string[] { good.Replace("c=SRN", "c=SR<"), "a character outside the format" },
                new string[] { good.Replace("c=SRN", "c=SRNN"), "four ESP parts" },
                new string[] { good.Replace("c=SRN", "c=SRQ"), "an unknown ESP state" },
                new string[] { "TV1 t=201911282130 v=1", "a time before 2020" },
                new string[] { "TV1 t=20261128213 v=1", "a time with 11 digits" },
                new string[] { "TV1 t=202613282130 v=1", "month 13" },
                new string[] { "TV1 v=1", "no time" },
                new string[] { "TV1 t=202611282130", "no version" },
                new string[] { "TV1 t=202611282130 v=0", "version 0" },
                new string[] { "TV1 t=202611282130 v=1 h=2", "h is not 0 or 1" },
                new string[] { "TV1 t=202611282130 v=1 dn=1.2.3", "three counts" },
                new string[] { "TV1 t=202611282130 v=1 dn=1.2.3.99999", "a count of five digits" },
                new string[] { "TV1 t=202611282130 v=1 d=" + id + "Q", "an unknown item state" },
                new string[] { "TV1 t=202611282130 v=1 d=" + id + "S1", "a code on an item that did not fail" },
                new string[] { "TV1 t=202611282130 v=1 d=" + id + "F123456789", "a code of nine hex digits" },
                new string[] { "TV1 t=202611282130 v=1 d=" + id + "Ff", "a lower-case code" },
                new string[] { "TV1 t=202611282130 v=1 d=" + id, "an item without a state" },
                new string[] { "TV1 t=202611282130 v=1 zz=1", "a key of two letters that is not a count" + "" },
                new string[] { "TV1 t=202611282130 v=1 abc=1", "a key of three letters" },
                new string[] { "TV1 t=202611282130 v=1 =1", "no key" },
                new string[] { "TV1 t=202611282130 v=1 d=a=b", "a value with =" },
                new string[] { "TV1  t=202611282130 v=1", "two spaces" },
                new string[] { "TV1 t=202611282130 v=1\nTV1 t=202611282130 v=1", "two lines" },
                new string[] { "TV1 t=202611282130 v=1 \u0661=1", "a digit of another script" },
            };
            foreach (string[] b in bad)
            {
                // An unknown key of two letters is let through (later versions may add one); every other row is refused.
                if (b[1].StartsWith("a key of two letters", StringComparison.Ordinal)) { T.Check(StatusFormat.Decode(b[0]) != null, "status refuse: an unknown short key is ignored"); continue; }
                T.Check(StatusFormat.Decode(b[0]) == null, "status refuse: " + b[1]);
            }
            T.Check(StatusFormat.Decode(null) == null, "status refuse: null");
            // Many items, each one a valid item: more than MaxItems is refused.
            StringBuilder many = new StringBuilder("TV1 t=202611282130 v=1 d=");
            for (int n = 0; n < StatusFormat.MaxItems + 1; n++) { if (n > 0) many.Append(','); many.Append(StatusFormat.Id22(G(n)) + "S"); }
            T.Check(StatusFormat.Decode(many.ToString()) == null, "status refuse: longer than Intune keeps, whatever it holds");
            // The same ID twice: kept once, the first (most serious) state wins.
            DeviceStatus twice = StatusFormat.Decode("TV1 t=202611282130 v=1 d=" + id + "F1," + id + "S");
            T.Check(twice != null && twice.Items.Count == 1 && twice.Items[0].State == State.Failed, "status: an item twice is kept once, as the first");
            // Counts lower than the list are raised to the list.
            DeviceStatus low = StatusFormat.Decode("TV1 t=202611282130 v=1 dn=0.0.0.0 d=" + id + "S");
            T.Check(low != null && low.DeviceApps.Done == 1, "status: a list that names more than its count is believed");
            // A minimal line, as the script writes when something goes wrong.
            DeviceStatus cut = StatusFormat.Decode("TV1 t=202611282130 v=1 c=XXX h=0 k=1 x=0");
            T.Check(cut != null && cut.Short, "status: k=1 says the script stopped early");
            T.Check(StatusFormat.Decode("TV1 t=202611282130 v=1 k=2") == null, "status refuse: k is 0 or 1");
            T.Check(StatusFormat.Encode(cut).Contains(" k=1 x=0"), "status: k is written before x");
            DeviceStatus min = StatusFormat.Decode("TV1 t=202611282130 v=1 c=XXX h=0 x=0");
            T.Check(min != null && min.Items.Count == 0 && min.Parts == "XXX", "status: the line of a script that hit an error");
        }

        static void Codes()
        {
            string id = StatusFormat.Id22(G(7));
            DeviceStatus a = StatusFormat.Decode("TV1 t=202611282130 v=1 d=" + id + "FFFFF");
            T.Check(a != null && a.Items[0].Code == 0xFFFF, "status code: 0xFFFF is an exit code");
            DeviceStatus b = StatusFormat.Decode("TV1 t=202611282130 v=1 d=" + id + "F10000");
            T.Check(b != null && b.Items[0].Code == 0x10000, "status code: 0x10000 as a positive number");
            DeviceStatus c = StatusFormat.Decode("TV1 t=202611282130 v=1 d=" + id + "FFFFFFFFF");
            T.Check(c != null && c.Items[0].Code == -1, "status code: 0xFFFFFFFF is -1");
            DeviceStatus d = StatusFormat.Decode("TV1 t=202611282130 v=1 d=" + id + "F");
            T.Check(d != null && !d.Items[0].Code.HasValue, "status code: a failed item without a code");
        }

        // A line the detection script wrote under PowerShell 7.4 against a made-up registry: two device ESP apps (one
        // done, one failed with 0x80070643 in its newest revision), one account ESP app running, one other app failed
        // with 1603, one app with uninstall intent (left out), and two platform scripts. Taken as it was printed.
        const string ScriptLine = "TV1 t=202611282106 v=1 c=SSR h=1 dn=1.0.0.1 d=kn7EoTsNXk-KbCudHk96AgF80070643,HiyKP21bfkqcIX1OX2qLAQS un=0.1.0.0 u=cV8-m0wqjk228Bx6Pl2fBAR on=0.0.0.1 o=1qLoxUsfnEqNPmsPKnxOBgF643 sn=1.0.0.1 s=YF-cXoJxnk2foCs8TV5vcQF1,YF-cToJxnk2foCs8TV5vcAS x=0";

        static void FromScript()
        {
            string problem;
            DeviceStatus st = StatusFormat.Decode(ScriptLine + "\r\n", out problem);
            T.Check(st != null, "status from script: read (" + problem + ")");
            if (st == null) return;
            T.Eq("SSR", st.Parts, "status from script: ESP parts");
            T.Check(st.Completed, "status from script: provisioning complete");
            Dictionary<string, StatusItem> by = new Dictionary<string, StatusItem>();
            foreach (StatusItem i in st.Items) by[i.Scope + i.IdText] = i;
            StatusItem x;
            T.Check(by.TryGetValue("da1c47e92-0d3b-4f5e-8a6c-2b9d1e4f7a02", out x) && x.State == State.Failed && x.Code == unchecked((int)0x80070643), "status from script: the failed device app, its GUID and HRESULT");
            T.Check(by.TryGetValue("d3f8a2c1e-5b6d-4a7e-9c21-7d4e5f6a8b01", out x) && x.State == State.Succeeded, "status from script: the done device app");
            T.Check(by.TryGetValue("u9b3e5f71-2a4c-4d8e-b6f0-1c7a3e5d9f04", out x) && x.State == State.Installing, "status from script: the running account app");
            T.Check(by.TryGetValue("oc5e8a2d6-1f4b-4a9c-8d3e-6b0f2a7c4e06", out x) && x.State == State.Failed && x.Code == 1603, "status from script: the other app with exit code 1603");
            T.Check(!by.ContainsKey("oe7b1d4f8-3c6a-4e2d-a9b5-8f0c1d3e6a07"), "status from script: an app to uninstall is left out");
            T.Check(by.TryGetValue("s5e9c5f60-7182-4d9e-9fa0-2b3c4d5e6f71", out x) && x.State == State.Failed && x.Code == 1, "status from script: the failed platform script");
            T.Eq(6, st.Items.Count, "status from script: six items listed");
            T.Eq(ScriptLine, StatusFormat.Encode(st), "status from script: the encoder writes what the script writes");
        }


        // A device administrator can write anything into the output. Nothing may throw, and what is taken stays in bounds.
        static void Fuzz()
        {
            Random rnd = new Random(4242);
            string good = StatusFormat.Encode(Sample());
            string alphabet = "TV1 tvcdhuosnxk=.,-_0123456789ABCDEFSRPFNX\r\n\t\"'<>&%;:/\\{}[]()$`\u0000\u00e6\u0661\u202e\uffff";
            int taken = 0, thrown = 0, bad = 0;
            for (int n = 0; n < 40000; n++)
            {
                StringBuilder b;
                int kind = n % 4;
                if (kind == 3)
                {
                    b = new StringBuilder("TV1 ");
                    int len = rnd.Next(0, 3000);
                    for (int i = 0; i < len; i++) b.Append(alphabet[rnd.Next(alphabet.Length)]);
                }
                else
                {
                    b = new StringBuilder(good);
                    int edits = 1 + rnd.Next(6);
                    for (int e = 0; e < edits && b.Length > 0; e++)
                    {
                        int at = rnd.Next(b.Length);
                        if (kind == 0) b[at] = alphabet[rnd.Next(alphabet.Length)];
                        else if (kind == 1) b.Insert(at, alphabet[rnd.Next(alphabet.Length)]);
                        else b.Insert(at, " " + good.Substring(rnd.Next(good.Length / 2), rnd.Next(1, 40)));
                    }
                }
                DeviceStatus st = null;
                try { st = StatusFormat.Decode(b.ToString()); }
                catch (Exception) { thrown++; continue; }
                if (st == null) continue;
                taken++;
                bool ok = st.Items.Count <= StatusFormat.MaxItems && st.Parts.Length == 3 && st.TimeUtc.Year >= 2020 && st.TimeUtc.Year <= 2100
                    && st.Omitted >= 0 && st.Omitted <= StatusFormat.MaxCount && st.FailedTotal >= 0;
                foreach (char sc in new char[] { 'd', 'u', 'o', 's' })
                {
                    StatusCounts c = st.Counts(sc);
                    if (c.Done < 0 || c.Running < 0 || c.Waiting < 0 || c.Failed < 0) ok = false;
                }
                // What was taken can be written again and read back the same.
                DeviceStatus again = null;
                try { again = StatusFormat.Decode(StatusFormat.Encode(st)); } catch (Exception) { }
                if (again == null || again.Items.Count + again.Omitted < st.Items.Count) ok = false;
                if (!ok) bad++;
            }
            T.Eq(0, thrown, "status fuzz: no input throws");
            T.Eq(0, bad, "status fuzz: everything taken is in bounds and can be written again");
            T.Check(taken > 100, "status fuzz: small changes to a good line are still taken (" + taken + ")");
        }

        static void ScriptText()
        {
            string s = StatusScript.Text;
            Dictionary<string, string> seenNames = new Dictionary<string, string>();
            bool clash = false;
            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(s, @"\$(?:script:)?([A-Za-z_]\w*)"))
            {
                string n = m.Groups[1].Value, have;
                if (seenNames.TryGetValue(n.ToLowerInvariant(), out have) && have != n) clash = true;
                seenNames[n.ToLowerInvariant()] = n;
            }
            T.Check(!clash, "status script: no two variables differ only in case (PowerShell treats them as one)");
            T.Eq(null, StatusScript.Problem(s), "status script: passes its own checks");
            T.Check(s.IndexOf("@VERSION@", StringComparison.Ordinal) < 0 && s.IndexOf("@BUDGET@", StringComparison.Ordinal) < 0, "status script: every placeholder filled");
            T.Check(s.Contains("$Budget = " + StatusFormat.Budget + "\r\n"), "status script: the same budget as the format");
            T.Check(s.Contains("$Version = " + StatusScript.Version + "\r\n"), "status script: its version");
            T.Check(s.Contains("'TV1 t='"), "status script: writes the magic of the format");
            T.Check(s.IndexOf('\n') > 0 && s.Replace("\r\n", "").IndexOf('\n') < 0, "status script: Windows line ends only");
            T.Check(Encoding.UTF8.GetByteCount(s) < 20000, "status script: small");
            T.Check(s.TrimEnd().EndsWith("exit 0"), "status script: always exit 0, so no remediation runs");
            // The rank order and the separators match the encoder.
            T.Check(s.Contains("foreach ($rank in 'F', 'R', 'P', 'S')"), "status script: failed first, then running, waiting, done");
            T.Check(s.Contains("' ' + $table[0] + 'n='") && s.Contains("' ' + $table[0] + '='"), "status script: the same field names as the format");
            T.Check(s.Contains("$reserved = 12"), "status script: room for k and x at the end, as the encoder keeps");
            T.Check(s.Contains("$MaxKeys = " + StatusScript.MaxKeys + "\r\n") && s.Contains("$MaxValue = " + StatusScript.MaxValue + "\r\n") && s.Contains("$Seconds = " + StatusScript.Seconds + "\r\n"), "status script: its bounds");
            T.Check(s.IndexOf("Get-ChildItem", StringComparison.Ordinal) == s.LastIndexOf("Get-ChildItem", StringComparison.Ordinal), "status script: every key list goes through Keys, which is bounded");
            T.Check(s.Contains("Select-Object -First ($MaxKeys + 1)"), "status script: Keys stops reading at the bound");
            // PowerShell names are not case sensitive: a $cut anywhere would overwrite the flag.
            T.Eq(s.Split(new string[] { "$script:Cut" }, StringSplitOptions.None).Length - 1, System.Text.RegularExpressions.Regex.Matches(s, @"\$(script:)?cut\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase).Count, "status script: no other variable is named like the cut-short flag");
            T.Check(!s.Contains("[string]$key.GetValue") && !s.Contains("[string](Get-ItemProperty"), "status script: every value goes through Text, which is bounded");
            T.Check(s.Contains("[Math]::Min(9999"), "status script: counts capped as the reader takes them");
            T.Check(s.ToLowerInvariant().IndexOf("hkcu:", StringComparison.Ordinal) < 0, "status script: reads no user hive");
        }

        static void ScriptChecks()
        {
            string s = StatusScript.Text;
            T.Check(StatusScript.Problem(s.Replace("exit 0", "Invoke-WebRequest -Uri x\r\nexit 0")) != null, "status script check: a download is refused");
            T.Check(StatusScript.Problem(s.Replace("exit 0", "Set-ItemProperty -Path x\r\nexit 0")) != null, "status script check: a registry write is refused");
            T.Check(StatusScript.Problem(s.Replace("exit 0", "iex $x\r\nexit 0")) != null, "status script check: iex is refused");
            T.Check(StatusScript.Problem(s + "\r\nexit 1") != null, "status script check: exit 1 is refused");
            T.Check(StatusScript.Problem(s.Replace("$Budget", "\"$Budget\"")) != null, "status script check: a double quote is refused");
            T.Check(StatusScript.Problem(s.Replace("# TrackVice", "# Tr\u00e6ckVice")) != null, "status script check: a character outside ASCII is refused");
            T.Check(StatusScript.Problem(s.Replace("exit 0", "`r\r\nexit 0")) != null, "status script check: a backtick is refused");
            T.Check(StatusScript.Problem(new string('#', StatusScript.MaxBytes + 1)) != null, "status script check: larger than Intune takes");
            T.Check(StatusScript.Problem("") != null, "status script check: empty");
            string[] ps7 = { "$a = $b ?? 1", "$a = $b ? 1 : 2", "Get-Thing && Get-Other", "Get-Thing || Get-Other", "$a?.B", "1..3 | ForEach-Object -Parallel { $_ }", "ConvertFrom-Json -AsHashtable", "Get-Error" };
            foreach (string bad in ps7) T.Check(StatusScript.Problem(s.Replace("exit 0", bad + "\r\nexit 0")) != null, "status script check: PowerShell 7 only is refused (" + bad + ")");
        }

        static void Views()
        {
            DeviceStatus st = Sample();
            T.Eq("Device setup", StatusView.Phase(st), "status view: the running ESP part");
            T.Eq(State.Installing, StatusView.Overall(st), "status view: running");
            T.Eq(25, StatusView.Percent(st), "status view: 1 of 4 ESP apps done");
            string sum = StatusView.Summary(st, Now.AddMinutes(-10), Now);
            T.Check(sum.StartsWith("Device setup · 1 of 4 apps done, 1 running, 1 failed · 1 other app and 0 scripts failed · device status "), "status view: summary (" + sum + ")");
            st.Parts = "SFN";
            T.Eq(State.Failed, StatusView.Overall(st), "status view: a failed part fails the device");
            T.Eq("Device setup failed", StatusView.Phase(st), "status view: which part failed");
            st.Parts = "SSS";
            T.Eq(State.Succeeded, StatusView.Overall(st), "status view: all parts done");
            st.Parts = "SSN";
            T.Eq("Device setup done, account setup not started", StatusView.Phase(st), "status view: device setup done, account setup not yet");
            st.Parts = "XXX";
            T.Eq("Installing apps", StatusView.Phase(st), "status view: no ESP, apps running");
            DeviceStatus empty = StatusFormat.Decode("TV1 t=202611282130 v=1 c=XXX h=0 x=0");
            T.Eq(State.Unknown, StatusView.Overall(empty), "status view: nothing known");
            T.Eq(null, StatusView.Percent(empty), "status view: no percent without apps");

            StatusRecord r = new StatusRecord();
            r.Status = Sample();
            r.DeviceId = DevA;
            r.Device = "CONTOSO-LT0500";
            r.Serial = "5CG0000500";
            r.WhenUtc = Now.AddHours(-4);
            r.Raw = StatusFormat.Encode(r.Status);
            RemoteDeployment d = StatusView.ToDeployment(r, Now);
            T.Eq(StatusView.KeyPrefix + DevA, d.Key, "status row: key names the Intune device");
            T.Eq("Status from the device, hourly", d.Profile, "status row: says where it comes from");
            T.Eq(State.Unknown, d.State, "status row: a busy device with no status for 4 hours is not called busy");
            r.WhenUtc = Now.AddMinutes(-20);
            d = StatusView.ToDeployment(r, Now);
            T.Eq(State.Installing, d.State, "status row: running");
            T.Check(!d.EndUtc.HasValue, "status row: no end while running");
            r.Device = "";
            T.Eq("5CG0000500", StatusView.ToDeployment(r, Now).Device, "status row: the serial number when Intune has no name");
        }

        static void Batches()
        {
            StatusRecord r = new StatusRecord();
            r.Status = Sample();
            r.DeviceId = DevA;
            r.Device = "CONTOSO-LT0500";
            r.WhenUtc = Now.AddMinutes(-5);
            r.Raw = StatusFormat.Encode(r.Status);
            SnapshotDiff diff = new SnapshotDiff();
            Batch b = StatusView.ToBatch(r, Now, diff, true);
            int parts = 0, apps = 0, scripts = 0;
            Obs failed = null;
            foreach (Obs o in b.Obs)
            {
                if (o.PhaseKey == StatusView.PartsPhase) parts++;
                else if (o.ItemKind == Kinds.Script) scripts++;
                else apps++;
                if (o.ExitCode == unchecked((int)0x80070643)) failed = o;
                T.Check(o.Evidence != null && o.Evidence.Text == r.Raw, "status batch: every item shows the line it came from");
                T.Check(o.WeakName || o.PhaseKey == StatusView.PartsPhase, "status batch: item names are weak so Intune names win");
            }
            T.Eq(3, parts, "status batch: three ESP parts");
            T.Eq(5, apps, "status batch: five apps");
            T.Eq(1, scripts, "status batch: one script");
            T.Check(failed != null && failed.Severity == 2 && failed.State == State.Failed, "status batch: the failed app with its code");
            Batch again = StatusView.ToBatch(r, Now, diff, true);
            T.Eq(0, again.Obs.Count, "status batch: nothing again when nothing changed");
            r.Status.Items[1].State = State.Succeeded;
            Batch changed = StatusView.ToBatch(r, Now, diff, true);
            T.Eq(1, changed.Obs.Count, "status batch: only the item that changed");
            Batch noParts = StatusView.ToBatch(r, Now, new SnapshotDiff(), false);
            foreach (Obs o in noParts.Obs) T.Check(o.PhaseKey != StatusView.PartsPhase, "status batch: no ESP parts beside an Intune deployment");
            r.WhenUtc = Now.AddHours(-5);
            r.Status.Parts = "SRN";
            Batch stale = StatusView.ToBatch(r, Now, new SnapshotDiff(), true);
            bool said = false;
            foreach (string n in stale.Notes) if (n.Contains("may be off")) said = true;
            T.Check(said, "status batch: an old status says so");
        }

        // Answers by the start of the URL, as in IntuneLookupTests. A URL with no answer is refused.
        sealed class FakeGraph : IGraph
        {
            public readonly Dictionary<string, string> Answers = new Dictionary<string, string>();
            public readonly List<string> Asked = new List<string>();
            public string Refuse400;
            public bool Explode;
            public readonly List<string> Deny = new List<string>();
            public readonly List<string> Gone = new List<string>();

            public Dictionary<string, object> Post(string url, string body) { throw new GraphException("POST is not expected here."); }
            public Dictionary<string, object> Get(string url)
            {
                Asked.Add(url);
                if (Refuse400 != null && url == Refuse400) throw new GraphException("Invalid $select in $expand.", 400);
                if (Explode && url.Contains("/deviceRunStates")) throw new InvalidOperationException("odd answer");
                if (Deny.Contains(url)) throw new GraphException("Access denied.", 403);
                if (Gone.Contains(url)) throw new GraphException("Not found.", 404);
                string best = null;
                foreach (string k in Answers.Keys) if (url.StartsWith(k, StringComparison.Ordinal) && (best == null || k.Length > best.Length)) best = k;
                if (best == null) throw new GraphException("Access denied.", 403);
                return (Dictionary<string, object>)ImeJson.Parse(Answers[best]);
            }
        }

        static string Js(string s)
        {
            return s == null ? "null" : "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n").Replace("\r", "\\r") + "\"";
        }

        static string RunState(string devId, string name, string serial, string output, string when)
        {
            return "{\"id\":\"x\",\"detectionState\":\"success\",\"lastStateUpdateDateTime\":" + Js(when) + ",\"preRemediationDetectionScriptOutput\":" + Js(output)
                + ",\"managedDevice\":{\"id\":" + Js(devId) + ",\"deviceName\":" + Js(name) + ",\"serialNumber\":" + Js(serial)
                + ",\"userPrincipalName\":\"anna@contoso.com\",\"osVersion\":\"10.0.26100.7171\",\"enrolledDateTime\":\"2026-11-28T20:00:00Z\"}}";
        }

        static string ScriptJson(string id, string script)
        {
            return "{\"id\":\"" + id + "\",\"displayName\":\"TrackVice status\",\"detectionScriptContent\":\"" + Convert.ToBase64String(Encoding.UTF8.GetBytes(script)) + "\"}";
        }

        static FakeGraph Tenant(out string line)
        {
            line = StatusFormat.Encode(Sample());
            FakeGraph g = new FakeGraph();
            g.Answers[IntuneLookup.RemediationsUrl] = "{\"value\":[{\"id\":\"8a1b2c3d-4e5f-4a6b-8c7d-000000000000\",\"displayName\":\"Clear the Teams cache\"},{\"id\":\"" + RemId.ToUpperInvariant() + "\",\"displayName\":\" trackvice STATUS \"}]}";
            g.Answers[IntuneStatusReader.ScriptsUrl + "/" + RemId] = ScriptJson(RemId, StatusScript.Text);
            string states = IntuneStatusReader.StatesUrl(RemId);
            g.Answers[states] = "{\"value\":["
                + RunState(DevA, "CONTOSO-LT0500", "5CG0000500", line + "\r\n", "2026-11-28T21:30:00Z") + ","
                + RunState(DevB, "CONTOSO-LT0501", "5CG0000501", "Hello from another script", "2026-11-28T21:30:00Z") + ","
                + RunState("not-a-guid", "X", "Y", line, "2026-11-28T21:30:00Z") + ","
                + RunState(DevC, "CONTOSO-\u0007BELL", "5CG0000502", line, "2027-01-01T00:00:00Z")
                + "],\"@odata.nextLink\":\"https://graph.microsoft.com/beta/states-page-2\"}";
            // Page 2: the same serial number as DevA, older, from an earlier enrollment, and a newer one.
            g.Answers["https://graph.microsoft.com/beta/states-page-2"] = "{\"value\":["
                + RunState("8a1b2c3d-4e5f-4a6b-8c7d-9e0f1a2b3ca0", "CONTOSO-LT0500", "5CG0000500", line, "2026-11-27T09:00:00Z")
                + "]}";
            return g;
        }

        static void Reader()
        {
            string line;
            FakeGraph g = Tenant(out line);
            T.Eq(RemId, IntuneStatusReader.FindScript(g), "status reader: finds the remediation by name, any case and spaces, ID lower case");
            T.Check(IntuneStatusReader.StatesUrl(RemId).StartsWith(IntuneStatusReader.ScriptsUrl + "/" + RemId + "/deviceRunStates?$expand="), "status reader: run states of the remediation");
            StatusReadResult r = IntuneStatusReader.Read(g, Now);
            T.Eq(null, r.Problem, "status reader: no problem");
            T.Eq(RemId, r.ScriptId, "status reader: the remediation");
            T.Eq(5, r.Devices, "status reader: every run state counted");
            T.Eq(2, r.NotStatus, "status reader: another output and a device without an ID are not statuses");
            T.Eq(2, r.Records.Count, "status reader: one per serial number");
            StatusRecord a = null, c = null;
            foreach (StatusRecord x in r.Records) { if (x.DeviceId == DevA) a = x; if (x.DeviceId == DevC) c = x; }
            T.Check(a != null, "status reader: the newer of two enrollments of a device is kept");
            if (a != null)
            {
                T.Eq(new DateTime(2026, 11, 28, 21, 30, 0, DateTimeKind.Utc), a.WhenUtc, "status reader: Intune's time for the run");
                T.Eq(line, a.Raw, "status reader: the raw line, trimmed");
                T.Eq("anna@contoso.com", a.User, "status reader: user from Intune");
            }
            T.Check(c != null, "status reader: a device with a bad name still has its status");
            if (c != null)
            {
                T.Eq(Now, c.WhenUtc, "status reader: a time in the future becomes now");
                T.Check(string.IsNullOrEmpty(c.Device), "status reader: a name with a control character is dropped");
            }

            FakeGraph none = new FakeGraph();
            none.Answers[IntuneLookup.RemediationsUrl] = "{\"value\":[]}";
            StatusReadResult n = IntuneStatusReader.Read(none, Now);
            T.Check(n.ScriptId == null && n.Records.Count == 0 && n.Problem == null, "status reader: no remediation, nothing read and no error");
            T.Eq(1, none.Asked.Count, "status reader: no run states asked for without the remediation");

            FakeGraph denied = new FakeGraph();
            StatusReadResult dn = IntuneStatusReader.Read(denied, Now);
            T.Check(dn.Problem != null && dn.Problem.Contains("DeviceManagementScripts.Read.All"), "status reader: a refusal names the permission (" + dn.Problem + ")");
        }

        static void ReaderLinks()
        {
            string line;
            FakeGraph g = Tenant(out line);
            string states = IntuneStatusReader.StatesUrl(RemId);
            g.Answers[states] = g.Answers[states].Replace("https://graph.microsoft.com/beta/states-page-2", "https://graph.microsoft.com.evil.example/next");
            StatusReadResult r = IntuneStatusReader.Read(g, Now);
            T.Check(r.Problem != null, "status reader: a next link off Graph stops the read");
            foreach (string u in g.Asked) T.Check(GraphLinks.Trusted(u), "status reader: only Graph is asked (" + u + ")");
            // A Graph that refuses $select inside $expand: read again with the plain $expand, once.
            FakeGraph plain = Tenant(out line);
            string sel = IntuneStatusReader.StatesUrl(RemId);
            plain.Answers[IntuneStatusReader.PlainStatesUrl(RemId)] = plain.Answers[sel];
            plain.Answers.Remove(sel);
            plain.Refuse400 = sel;
            StatusReadResult pr = IntuneStatusReader.Read(plain, Now);
            T.Check(pr.Problem == null && pr.Records.Count == 2, "status reader: falls back to the plain $expand on 400 (" + pr.Problem + ")");
            T.Check(plain.Asked.Contains(IntuneStatusReader.PlainStatesUrl(RemId)), "status reader: asked with the plain $expand");
            // A 403 is not retried.
            FakeGraph denied = Tenant(out line);
            denied.Answers.Remove(sel);
            denied.Deny.Add(sel);
            StatusReadResult dr = IntuneStatusReader.Read(denied, Now);
            T.Check(dr.Problem != null && !denied.Asked.Contains(IntuneStatusReader.PlainStatesUrl(RemId)), "status reader: a refusal is not retried");
            FakeGraph boom = Tenant(out line);
            boom.Explode = true;
            StatusReadResult br = IntuneStatusReader.Read(boom, Now);
            T.Check(br.Problem != null && br.Records.Count == 0, "status reader: any error is a problem, not an exception that stops the list");
            // Never by the name alone: a remediation with the name and another script is not read.
            FakeGraph forged = Tenant(out line);
            forged.Answers[IntuneStatusReader.ScriptsUrl + "/" + RemId] = ScriptJson(RemId, "Write-Output 'TV1 t=202611282130 v=1 c=SSS h=1 x=0'\r\nexit 0");
            StatusReadResult fr = IntuneStatusReader.Read(forged, Now);
            T.Check(fr.ScriptId == null && fr.Records.Count == 0 && fr.Problem != null && fr.Problem.Contains("not the one of this TrackVice"), "status reader: a remediation with the name and another script is not read");
            T.Check(!forged.Asked.Exists(delegate (string u) { return u.Contains("/deviceRunStates"); }), "status reader: its output is not even asked for");
            // Not returned at all: not read either.
            FakeGraph empty = Tenant(out line);
            empty.Answers[IntuneStatusReader.ScriptsUrl + "/" + RemId] = "{\"id\":\"" + RemId + "\"}";
            T.Check(IntuneStatusReader.Read(empty, Now).ScriptId == null, "status reader: a remediation whose script Intune does not return is not read");
            // Bound at setup: that one first, even when another with the name comes first in the list.
            const string Fake = "8a1b2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c0f", Bound = "8a1b2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c0b";
            FakeGraph two = Tenant(out line);
            two.Answers[IntuneLookup.RemediationsUrl] = "{\"value\":[{\"id\":\"" + Fake + "\",\"displayName\":\"TrackVice status\"},{\"id\":\"" + RemId + "\",\"displayName\":\"TrackVice status\"}]}";
            two.Answers[IntuneStatusReader.ScriptsUrl + "/" + Fake] = ScriptJson(Fake, "Write-Output 'TV1 forged'");
            StatusReadResult tr = IntuneStatusReader.Read(two, Now);
            T.Check(tr.ScriptId == RemId && tr.Named == 2 && tr.NotOurs == 1, "status reader: of two with the name, the one with TrackVice's script is read");
            two.Answers[IntuneStatusReader.ScriptsUrl + "/" + Bound] = ScriptJson(Bound, StatusScript.Text);
            two.Answers[IntuneStatusReader.StatesUrl(Bound)] = "{\"value\":[]}";
            StatusReadResult br2 = IntuneStatusReader.Read(two, Now, Bound);
            T.Eq(Bound, br2.ScriptId, "status reader: the remediation bound at setup is read first, even renamed");
            T.Check(two.Asked.IndexOf(IntuneStatusReader.ScriptsUrl + "/" + Bound) >= 0, "status reader: and its script is checked too");
            two.Gone.Add(IntuneStatusReader.ScriptsUrl + "/8a1b2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c0e");
            StatusReadResult gone = IntuneStatusReader.Read(two, Now, "8a1b2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c0e");
            T.Eq(RemId, gone.ScriptId, "status reader: a bound one that was deleted gives way to the verified one with the name");
            IntuneStatusCatalog cat2 = new IntuneStatusCatalog(new FakeCatalog(), two);
            cat2.Clock = delegate { return Now; };
            cat2.List(Now.AddDays(-1));
            T.Check(cat2.Note != null && cat2.Note.Contains("2 remediations with that name"), "status catalog: warns when more than one has the name (" + cat2.Note + ")");
            // A remediation whose ID is not a GUID is not used in a URL.
            FakeGraph odd = new FakeGraph();
            odd.Answers[IntuneLookup.RemediationsUrl] = "{\"value\":[{\"id\":\"../../users\",\"displayName\":\"TrackVice status\"}]}";
            T.Eq(null, IntuneStatusReader.FindScript(odd), "status reader: an ID that is not a GUID is not used");
        }

        sealed class FakeCatalog : IRemoteCatalog
        {
            public List<RemoteDeployment> Rows = new List<RemoteDeployment>();
            public int Opened;
            public string Title { get { return "Autopilot in Intune"; } }
            public string Source { get { return "Intune"; } }
            public int RefreshSeconds { get { return 60; } }
            public List<RemoteDeployment> List(DateTime sinceUtc)
            {
                List<RemoteDeployment> l = new List<RemoteDeployment>();
                foreach (RemoteDeployment d in Rows)
                {
                    RemoteDeployment c = new RemoteDeployment();
                    c.Key = d.Key; c.Device = d.Device; c.Serial = d.Serial; c.State = d.State; c.StateText = d.StateText; c.StartUtc = d.StartUtc; c.LastUtc = d.LastUtc;
                    l.Add(c);
                }
                return l;
            }
            public IRemoteFeed Open(RemoteDeployment d) { Opened++; return new EmptyFeed(); }
        }

        sealed class EmptyFeed : IRemoteFeed
        {
            public string Mode { get { return Modes.Intune; } }
            public int PollMs { get { return 30000; } }
            public Batch Read(DateTime nowUtc) { return new Batch(); }
        }

        static void Catalog()
        {
            string line;
            FakeGraph g = Tenant(out line);
            FakeCatalog inner = new FakeCatalog();
            RemoteDeployment dep = new RemoteDeployment();
            dep.Key = "event-1";
            dep.Device = "CONTOSO-LT0500";
            dep.Serial = "5cg0000500";
            dep.State = State.Installing;
            dep.StateText = "Device setup";
            dep.StartUtc = Now.AddHours(-1);
            dep.LastUtc = Now.AddHours(-1);
            inner.Rows.Add(dep);
            IntuneStatusCatalog cat = new IntuneStatusCatalog(inner, g);
            cat.Clock = delegate { return Now; };
            List<RemoteDeployment> l = cat.List(Now.AddDays(-1));
            T.Eq(2, l.Count, "status catalog: the deployment and a device that only has a status");
            RemoteDeployment withStatus = null, only = null;
            foreach (RemoteDeployment d in l) { if (d.Key == "event-1") withStatus = d; if (IntuneStatusCatalog.IsStatusOnly(d)) only = d; }
            T.Check(withStatus != null && withStatus.StateText.StartsWith("Device setup · Device setup · 1 of 4 apps done"), "status catalog: the status is added to the deployment's text");
            T.Check(withStatus != null && withStatus.LastUtc == new DateTime(2026, 11, 28, 21, 30, 0, DateTimeKind.Utc), "status catalog: last seen moves to the status");
            T.Check(only != null && only.Key == StatusView.KeyPrefix + DevC, "status catalog: the other device gets a row of its own");
            T.Check(cat.Note != null && cat.Note.StartsWith("Status from 2 devices"), "status catalog: a line says what was added (" + cat.Note + ")");
            T.Check(cat.Source.EndsWith("status from 2 devices"), "status catalog: source says so too");
            int asked = g.Asked.Count;
            cat.List(Now.AddDays(-1));
            T.Eq(asked, g.Asked.Count, "status catalog: the statuses are not read again within the cache time");

            // A status older than the deployment is from an earlier enrollment: not shown on it.
            dep.StartUtc = Now.AddMinutes(-5);
            IntuneStatusCatalog cat2 = new IntuneStatusCatalog(inner, Tenant(out line));
            cat2.Clock = delegate { return Now; };
            List<RemoteDeployment> l2 = cat2.List(Now.AddDays(-1));
            foreach (RemoteDeployment d in l2) if (d.Key == "event-1") T.Eq("Device setup", d.StateText, "status catalog: a status from before the deployment started is not added");

            // Opening a row of a device with a status only does not open the inner feed.
            IRemoteFeed f = cat.Open(only);
            T.Eq(0, inner.Opened, "status catalog: a status-only row has no Intune deployment to open");
            Batch b = f.Read(Now);
            T.Check(b.Obs.Count > 0, "status catalog: the status-only feed shows the items");
            T.Check(b.Notes.Count > 0 && b.Notes[0].Contains("runs on it every hour"), "status catalog: the feed says where the data comes from");
            IRemoteFeed f2 = cat.Open(withStatus);
            T.Eq(1, inner.Opened, "status catalog: a deployment opens the Intune feed too");
            Batch b2 = f2.Read(Now);
            foreach (Obs o in b2.Obs) T.Check(o.PhaseKey != StatusView.PartsPhase, "status catalog: no ESP parts beside the Intune deployment");

            // Without the remediation the list is the inner list, untouched.
            FakeGraph none = new FakeGraph();
            none.Answers[IntuneLookup.RemediationsUrl] = "{\"value\":[]}";
            IntuneStatusCatalog plain = new IntuneStatusCatalog(inner, none);
            plain.Clock = delegate { return Now; };
            List<RemoteDeployment> pl = plain.List(Now.AddDays(-1));
            T.Check(pl.Count == 1 && pl[0].StateText == "Device setup", "status catalog: without the remediation the list is Intune's own");
            T.Check(plain.Note != null && plain.Note.StartsWith("No remediation named"), "status catalog: and says why");
        }

        static void CatalogNoConsent()
        {
            GraphClient c = new GraphClient("", "contoso.onmicrosoft.com");
            T.Check(!c.CanReadScripts, "status catalog: a default sign-in has no script permission");
            IntuneStatusCatalog cat = new IntuneStatusCatalog(new FakeCatalog(), c);
            cat.Clock = delegate { return Now; };
            List<RemoteDeployment> l = cat.List(Now.AddDays(-1));
            T.Eq(0, l.Count, "status catalog: no consent, no call and no rows");
            T.Check(cat.Note != null && cat.Note.Contains("DeviceManagementScripts.Read.All"), "status catalog: no consent names the permission (" + cat.Note + ")");
        }

        // A web that answers by method and part of the URL, as in AddCustomerGroupTests.
        sealed class FakeWeb : IWeb
        {
            public readonly List<WebCall> Calls = new List<WebCall>();
            readonly List<Func<WebCall, WebReply>> handlers = new List<Func<WebCall, WebReply>>();

            public WebReply Send(WebCall c)
            {
                Calls.Add(c);
                foreach (Func<WebCall, WebReply> h in handlers)
                {
                    WebReply r = h(c);
                    if (r != null) return r;
                }
                return new WebReply(404, "{\"error\":{\"code\":\"NotFound\",\"message\":\"no fake answer\"}}");
            }

            public void On(string method, string urlPart, int status, string body)
            {
                handlers.Add(delegate (WebCall c) { return c.Method == method && c.Url.Contains(urlPart) ? new WebReply(status, body) : null; });
            }

            public WebCall Last(string method, string urlPart)
            {
                for (int i = Calls.Count - 1; i >= 0; i--) if (Calls[i].Method == method && Calls[i].Url.Contains(urlPart)) return Calls[i];
                return null;
            }

            public int Count(string method)
            {
                int n = 0;
                foreach (WebCall c in Calls) if (c.Method == method) n++;
                return n;
            }
        }

        static string BodyText(WebCall c)
        {
            return c == null || c.Body == null ? "" : Encoding.UTF8.GetString(c.Body);
        }

        static void SetupBody()
        {
            Dictionary<string, object> b = StatusSetup.Body(StatusScript.Name, StatusScript.Text);
            T.Eq("system", (string)b["runAsAccount"], "status setup: runs as SYSTEM");
            T.Eq(false, (bool)b["enforceSignatureCheck"], "status setup: no signature check");
            T.Eq(false, (bool)b["runAs32Bit"], "status setup: 64-bit");
            T.Eq("", (string)b["remediationScriptContent"], "status setup: no remediation script");
            T.Eq(StatusScript.Text, Encoding.UTF8.GetString(Convert.FromBase64String((string)b["detectionScriptContent"])), "status setup: the detection script, base64, no BOM");
            bool refused = false;
            try { StatusSetup.Body(StatusScript.Name, StatusScript.Text.Replace("exit 0", "Invoke-RestMethod x\r\nexit 0")); }
            catch (SetupException) { refused = true; }
            T.Check(refused, "status setup: a changed script is not sent");

            HealthAssignment a = StatusSetup.Hourly(Group);
            string json = SetupJson.Write(StatusSetup.AssignBody(new List<HealthAssignment> { a }));
            T.Check(json.Contains("\"deviceHealthScriptAssignments\""), "status assign: the body Intune takes");
            T.Check(json.Contains("#microsoft.graph.deviceHealthScriptHourlySchedule") && json.Contains("\"interval\":1"), "status assign: every hour (" + json + ")");
            T.Check(json.Contains("\"runRemediationScript\":false"), "status assign: detection only");
            T.Check(json.Contains("#microsoft.graph.groupAssignmentTarget") && json.Contains(Group), "status assign: the group");
            T.Check(!json.Contains("useUtc"), "status assign: an hourly schedule has no time");
        }

        static FakeWeb Web()
        {
            FakeWeb w = new FakeWeb();
            w.On("GET", "/v1.0/groups?", 200, "{\"value\":[]}");
            w.On("POST", "/v1.0/groups", 201, "{\"id\":\"" + Group + "\",\"displayName\":\"" + AddCustomerRun.GroupName + "\"}");
            return w;
        }

        static void SetupNew()
        {
            FakeWeb w = Web();
            w.On("GET", "/deviceHealthScripts?$select", 200, "{\"value\":[{\"id\":\"" + RemId + "\",\"displayName\":\"Clear the Teams cache\"}]}");
            w.On("POST", "/assign", 204, "");
            w.On("POST", "/deviceHealthScripts", 201, "{\"id\":\"" + RemId + "\"}");
            StatusSetupRun run = new StatusSetupRun();
            List<string> plan = run.Plan();
            T.Check(plan.Count == 3 && plan[2].StartsWith("Nothing outside Intune"), "status setup plan: group, remediation, nothing else");
            bool asked = false;
            run.Run(new IntuneSetup(w, delegate { return "token"; }), new StatusSetup(w, delegate { return "token"; }), delegate { asked = true; return true; });
            T.Check(!asked, "status setup: nothing to replace, nothing asked");
            T.Check(run.Finished && !run.Existed && run.Assigned, "status setup: made and assigned");
            T.Eq(RemId, run.ScriptId, "status setup: the new remediation");
            WebCall create = w.Last("POST", "/deviceHealthScripts");
            foreach (WebCall c in w.Calls) if (c.Method == "POST" && c.Url.EndsWith("/deviceHealthScripts")) create = c;
            T.Check(BodyText(create).Contains("\"displayName\":\"TrackVice status\""), "status setup: the name");
            WebCall assign = w.Last("POST", "/assign");
            T.Check(assign != null && assign.Url == StatusSetup.Url + "/" + RemId + "/assign", "status setup: assigned on the remediation");
            T.Check(BodyText(assign).Contains(Group), "status setup: to the new group");
            foreach (WebCall c in w.Calls) T.Check(c.Url.StartsWith("https://graph.microsoft.com/"), "status setup: only Graph is called (" + c.Url + ")");
        }

        static void SetupKeeps()
        {
            FakeWeb w = Web();
            w.On("GET", "/deviceHealthScripts?$select", 200, "{\"value\":[{\"id\":\"" + RemId + "\",\"displayName\":\"TrackVice status\"}]}");
            w.On("GET", "/deviceHealthScripts/" + RemId + "/assignments", 200, "{\"value\":["
                + "{\"id\":\"a1\",\"runRemediationScript\":false,\"target\":{\"@odata.type\":\"#microsoft.graph.exclusionGroupAssignmentTarget\",\"groupId\":\"" + Excluded + "\"},\"runSchedule\":{\"@odata.type\":\"#microsoft.graph.deviceHealthScriptDailySchedule\",\"interval\":1,\"useUtc\":false,\"time\":\"09:00:00\"}},"
                + "{\"id\":\"a2\",\"runRemediationScript\":true,\"target\":{\"@odata.type\":\"#microsoft.graph.allDevicesAssignmentTarget\",\"deviceAndAppManagementAssignmentFilterId\":\"" + Filter + "\",\"deviceAndAppManagementAssignmentFilterType\":\"include\"},\"runSchedule\":{\"@odata.type\":\"#microsoft.graph.deviceHealthScriptRunOnceSchedule\",\"interval\":1,\"useUtc\":true,\"time\":\"10:00:00\",\"date\":\"2026-12-01\"}}"
                + "]}");
            w.On("PATCH", "/deviceHealthScripts/" + RemId, 204, "");
            w.On("POST", "/assign", 204, "");
            w.On("GET", "/deviceHealthScripts/" + RemId, 200, "{\"id\":\"" + RemId + "\",\"detectionScriptContent\":\"" + Convert.ToBase64String(Encoding.UTF8.GetBytes(StatusScript.Text.Replace("\r\n", "\n"))) + "\"}");
            StatusSetupRun run = new StatusSetupRun();
            bool asked = false;
            run.Run(new IntuneSetup(w, delegate { return "token"; }), new StatusSetup(w, delegate { return "token"; }), delegate { asked = true; return false; });
            T.Check(asked && run.Existed && !run.Replaced, "status setup: one that is there is asked about and kept");
            T.Eq(0, w.Calls.FindAll(delegate (WebCall c) { return c.Method == "PATCH"; }).Count, "status setup: kept means not changed");
            string body = BodyText(w.Last("POST", "/assign"));
            T.Check(body.Contains(Excluded) && body.Contains("exclusionGroupAssignmentTarget"), "status setup: the exclusion is sent back (" + body + ")");
            T.Check(body.Contains("allDevicesAssignmentTarget") && body.Contains(Filter) && body.Contains("\"include\""), "status setup: All devices with its filter is sent back");
            T.Check(body.Contains("deviceHealthScriptDailySchedule") && body.Contains("\"09:00:00\""), "status setup: the daily schedule is kept");
            T.Check(body.Contains("deviceHealthScriptRunOnceSchedule") && body.Contains("2026-12-01") && body.Contains("\"runRemediationScript\":true"), "status setup: run once and its remediation flag are kept");
            T.Check(body.Contains(Group) && body.Contains("deviceHealthScriptHourlySchedule"), "status setup: the group is added, hourly");

            // Replace: the script is sent, scope tags are not touched.
            FakeWeb w2 = Web();
            w2.On("GET", "/deviceHealthScripts?$select", 200, "{\"value\":[{\"id\":\"" + RemId + "\",\"displayName\":\"TrackVice status\"}]}");
            w2.On("GET", "/assignments", 200, "{\"value\":[{\"id\":\"a1\",\"runRemediationScript\":false,\"target\":{\"@odata.type\":\"#microsoft.graph.groupAssignmentTarget\",\"groupId\":\"" + Group + "\"}}]}");
            w2.On("PATCH", "/deviceHealthScripts/" + RemId, 204, "");
            StatusSetupRun run2 = new StatusSetupRun();
            run2.Run(new IntuneSetup(w2, delegate { return "token"; }), new StatusSetup(w2, delegate { return "token"; }), delegate { return true; });
            T.Check(run2.Replaced && !run2.Assigned, "status setup: replaced, and already assigned to the group");
            string patch = BodyText(w2.Last("PATCH", "/deviceHealthScripts/"));
            T.Check(patch.Contains("detectionScriptContent") && !patch.Contains("roleScopeTagIds"), "status setup: replace sends the script and keeps scope tags");
            T.Eq(0, w2.Calls.FindAll(delegate (WebCall c) { return c.Url.EndsWith("/assign"); }).Count, "status setup: no assign call when the group is there");
        }

        static void SetupRefuses()
        {
            // Kept, but its script is not ours: nothing is assigned.
            foreach (string other in new string[] { "Write-Output 'hello'", null })
            {
                FakeWeb wo = Web();
                wo.On("GET", "/deviceHealthScripts?$select", 200, "{\"value\":[{\"id\":\"" + RemId + "\",\"displayName\":\"TrackVice status\"}]}");
                wo.On("GET", "/assignments", 200, "{\"value\":[]}");
                wo.On("POST", "/assign", 204, "");
                wo.On("GET", "/deviceHealthScripts/" + RemId, 200, other == null ? "{\"id\":\"" + RemId + "\"}" : "{\"id\":\"" + RemId + "\",\"detectionScriptContent\":\"" + Convert.ToBase64String(Encoding.UTF8.GetBytes(other)) + "\"}");
                StatusSetupRun ro = new StatusSetupRun();
                bool threw = false;
                try { ro.Run(new IntuneSetup(wo, delegate { return "t"; }), new StatusSetup(wo, delegate { return "t"; }), delegate { return false; }); }
                catch (SetupException) { threw = true; }
                if (other != null)
                {
                    T.Check(threw && wo.Last("POST", "/assign") == null, "status setup: a kept remediation with another script is not assigned");
                }
                else
                {
                    T.Check(threw && wo.Last("POST", "/assign") == null, "status setup: without the script from Intune nothing is assigned (fail closed)");
                }
            }
            // Our detection script with a remediation script beside it, or a detection script over the size Intune takes: refused.
            string ours64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(StatusScript.Text));
            string[] bodies =
            {
                "{\"id\":\"" + RemId + "\",\"detectionScriptContent\":\"" + ours64 + "\",\"remediationScriptContent\":\"" + Convert.ToBase64String(Encoding.UTF8.GetBytes("Remove-Item C:\\x")) + "\"}",
                "{\"id\":\"" + RemId + "\",\"detectionScriptContent\":\"" + new string('A', StatusScript.MaxBytes * 2 + 4) + "\"}",
                "{\"id\":\"" + RemId + "\",\"detectionScriptContent\":\"not base64!\"}",
            };
            foreach (string body in bodies)
            {
                FakeWeb wr = Web();
                wr.On("GET", "/deviceHealthScripts?$select", 200, "{\"value\":[{\"id\":\"" + RemId + "\",\"displayName\":\"TrackVice status\"}]}");
                wr.On("GET", "/assignments", 200, "{\"value\":[]}");
                wr.On("POST", "/assign", 204, "");
                wr.On("GET", "/deviceHealthScripts/" + RemId, 200, body);
                bool threw = false;
                try { new StatusSetupRun().Run(new IntuneSetup(wr, delegate { return "t"; }), new StatusSetup(wr, delegate { return "t"; }), delegate { return false; }); }
                catch (SetupException) { threw = true; }
                T.Check(threw && wr.Last("POST", "/assign") == null, "status setup: refused and nothing assigned (" + body.Substring(0, Math.Min(90, body.Length)) + ")");
            }
            // An empty remediation script is fine.
            FakeWeb we = Web();
            we.On("GET", "/deviceHealthScripts?$select", 200, "{\"value\":[{\"id\":\"" + RemId + "\",\"displayName\":\"TrackVice status\"}]}");
            we.On("GET", "/assignments", 200, "{\"value\":[]}");
            we.On("POST", "/assign", 204, "");
            we.On("GET", "/deviceHealthScripts/" + RemId, 200, "{\"id\":\"" + RemId + "\",\"detectionScriptContent\":\"" + ours64 + "\",\"remediationScriptContent\":\"\"}");
            StatusSetupRun okRun = new StatusSetupRun();
            okRun.Run(new IntuneSetup(we, delegate { return "t"; }), new StatusSetup(we, delegate { return "t"; }), delegate { return false; });
            T.Check(okRun.Assigned, "status setup: ours, with an empty remediation script, is assigned");
            // Two of the name: the one with this script is taken.
            const string Other = "8a1b2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c02";
            FakeWeb wd = Web();
            wd.On("GET", "/deviceHealthScripts?$select", 200, "{\"value\":[{\"id\":\"" + Other + "\",\"displayName\":\"TrackVice status\"},{\"id\":\"" + RemId + "\",\"displayName\":\"TrackVice status\"}]}");
            wd.On("GET", "/assignments", 200, "{\"value\":[]}");
            wd.On("POST", "/assign", 204, "");
            wd.On("GET", "/deviceHealthScripts/" + Other, 200, "{\"id\":\"" + Other + "\",\"detectionScriptContent\":\"" + Convert.ToBase64String(Encoding.UTF8.GetBytes("Write-Output 'TV1 forged'")) + "\"}");
            wd.On("GET", "/deviceHealthScripts/" + RemId, 200, "{\"id\":\"" + RemId + "\",\"detectionScriptContent\":\"" + ours64 + "\"}");
            StatusSetupRun dup = new StatusSetupRun();
            dup.Run(new IntuneSetup(wd, delegate { return "t"; }), new StatusSetup(wd, delegate { return "t"; }), delegate { return false; });
            T.Check(dup.ScriptId == RemId && dup.Assigned && wd.Last("POST", "/assign").Url.Contains(RemId), "status setup: of two with the name, the one with this script is used");
            T.Check(dup.Done.Exists(delegate (string d) { return d.Contains("2 remediations named"); }), "status setup: and the others are named for deletion");
            T.Check(StatusSetup.IsOurs(StatusScript.Text.Replace("\r\n", "\n") + "\n"), "status setup: line ends do not matter");
            T.Check(!StatusSetup.IsOurs(StatusScript.Text.Replace("exit 0", "exit 0 ")+"x"), "status setup: any other change does");

            string[] targets =
            {
                "{\"@odata.type\":\"#microsoft.graph.someNewAssignmentTarget\"}",
                "{\"@odata.type\":\"#microsoft.graph.groupAssignmentTarget\",\"groupId\":\"not-a-guid\"}",
                "{\"@odata.type\":\"#microsoft.graph.groupAssignmentTarget\",\"groupId\":\"" + Excluded + "\",\"deviceAndAppManagementAssignmentFilterId\":\"" + Filter + "\",\"deviceAndAppManagementAssignmentFilterType\":\"sometimes\"}",
            };
            foreach (string t in targets)
            {
                FakeWeb w = Web();
                w.On("GET", "/deviceHealthScripts?$select", 200, "{\"value\":[{\"id\":\"" + RemId + "\",\"displayName\":\"TrackVice status\"}]}");
                w.On("GET", "/assignments", 200, "{\"value\":[{\"id\":\"a1\",\"target\":" + t + "}]}");
                w.On("POST", "/assign", 204, "");
                w.On("GET", "/deviceHealthScripts/" + RemId, 200, "{\"detectionScriptContent\":\"" + Convert.ToBase64String(Encoding.UTF8.GetBytes(StatusScript.Text)) + "\"}");
                StatusSetupRun run = new StatusSetupRun();
                bool threw = false;
                try { run.Run(new IntuneSetup(w, delegate { return "token"; }), new StatusSetup(w, delegate { return "token"; }), delegate { return false; }); }
                catch (SetupException) { threw = true; }
                T.Check(threw && run.Done.Count > 0 && w.Calls.Exists(delegate (WebCall c) { return c.Url.EndsWith("/assignments"); }), "status setup: an assignment it cannot send back stops it (" + t + ")");
                T.Check(w.Last("POST", "/assign") == null, "status setup: and nothing is assigned");
            }
            HealthAssignment schedule = null;
            bool bad = false;
            try { schedule = StatusSetup.Parse((Dictionary<string, object>)ImeJson.Parse("{\"target\":{\"@odata.type\":\"#microsoft.graph.groupAssignmentTarget\",\"groupId\":\"" + Group + "\"},\"runSchedule\":{\"@odata.type\":\"#microsoft.graph.deviceHealthScriptWeeklySchedule\"}}")); }
            catch (SetupException) { bad = true; }
            T.Check(bad && schedule == null, "status setup: an unknown schedule stops it");
            HealthAssignment noSchedule = StatusSetup.Parse((Dictionary<string, object>)ImeJson.Parse("{\"target\":{\"@odata.type\":\"#microsoft.graph.groupAssignmentTarget\",\"groupId\":\"" + Group + "\"},\"runSchedule\":null}"));
            T.Eq("", noSchedule.Schedule, "status setup: no schedule is kept as none");
            T.Check(!SetupJson.Write(StatusSetup.AssignBody(new List<HealthAssignment> { noSchedule })).Contains("runSchedule"), "status setup: and sent back as none");
            HealthAssignment odd = StatusSetup.Parse((Dictionary<string, object>)ImeJson.Parse("{\"target\":{\"@odata.type\":\"#microsoft.graph.groupAssignmentTarget\",\"groupId\":\"" + Group + "\"},\"runSchedule\":{\"@odata.type\":\"#microsoft.graph.deviceHealthScriptDailySchedule\",\"interval\":99999,\"time\":\"9 o'clock\"}}"));
            T.Check(odd.Interval == 365 && odd.Time == "", "status setup: an odd interval is capped and an odd time left out");

            StatusSetupRun chosen = new StatusSetupRun();
            chosen.Target = ScriptTarget.ChosenGroup;
            T.Check(chosen.Problem() != null, "status setup: a chosen group must be picked");
            StatusSetupRun none = new StatusSetupRun();
            none.Target = ScriptTarget.None;
            FakeWeb wn = Web();
            wn.On("GET", "/deviceHealthScripts?$select", 200, "{\"value\":[]}");
            wn.On("POST", "/deviceHealthScripts", 201, "{\"id\":\"" + RemId + "\"}");
            none.Run(new IntuneSetup(wn, delegate { return "token"; }), new StatusSetup(wn, delegate { return "token"; }), delegate { return false; });
            T.Check(none.Finished && !none.Assigned && none.Group == null, "status setup: not assigned when asked not to");
            T.Check(wn.Last("POST", "/v1.0/groups") == null, "status setup: and no group made");

            FakeWeb wbad = Web();
            wbad.On("GET", "/deviceHealthScripts?$select", 200, "{\"value\":[]}");
            wbad.On("POST", "/deviceHealthScripts", 201, "{\"id\":\"../../x\"}");
            bool noId = false;
            try { new StatusSetup(wbad, delegate { return "t"; }).Create(StatusScript.Name, StatusScript.Text); }
            catch (SetupException) { noId = true; }
            T.Check(noId, "status setup: an ID that is not a GUID is refused");

            FakeWeb wlink = Web();
            wlink.On("GET", "/deviceHealthScripts?$select", 200, "{\"value\":[],\"@odata.nextLink\":\"https://evil.example/next\"}");
            bool link = false;
            try { new StatusSetup(wlink, delegate { return "t"; }).Find(StatusScript.Name); }
            catch (SetupException) { link = true; }
            T.Check(link, "status setup: a next link off Graph is not followed");
            T.Eq(1, wlink.Count("GET"), "status setup: and the token goes nowhere else");
        }

        static void SetupLicence()
        {
            FakeWeb w = Web();
            w.On("GET", "/deviceHealthScripts?$select", 200, "{\"value\":[]}");
            w.On("POST", "/deviceHealthScripts", 403, "{\"error\":{\"code\":\"Forbidden\",\"message\":\"Tenant is not licensed for Proactive Remediations.\"}}");
            string msg = null;
            try { new StatusSetup(w, delegate { return "t"; }).Create(StatusScript.Name, StatusScript.Text); }
            catch (SetupException e) { msg = e.Message; }
            T.Check(msg != null && msg.Contains("Windows Enterprise E3 or E5"), "status setup: a licence refusal says which licence (" + msg + ")");
        }

        static void Destinations()
        {
            List<Destination> all = DeviceDestinations.All();
            T.Check(all.Count >= 3, "destinations: at least Azure, share and Intune");
            HashSet<string> ids = new HashSet<string>();
            foreach (Destination d in all)
            {
                T.Check(ids.Add(d.Id), "destinations: unique id " + d.Id);
                T.Check(d.Name.Length > 0 && d.Name.Length <= 40, "destinations: a short name (" + d.Name + ")");
                T.Check(d.Summary.Length > 0 && d.Summary.Length <= 160 && d.Summary.EndsWith("."), "destinations: one sentence (" + d.Id + ")");
                T.Check(d.Needs.Count > 0 && d.Gives.Count > 0, "destinations: what it needs and what you get (" + d.Id + ")");
                T.Check(d.SecretOnDevice.Length > 0, "destinations: says what secret sits on a device (" + d.Id + ")");
                if (d.Available) T.Check(d.Short.Length > 0 && d.Short.Length <= 90 && d.ShortGives.Length > 0 && d.ShortGives.Length <= 130, "destinations: one-line texts for a first page (" + d.Id + ")");
                foreach (string s in d.Needs) T.Check(s.Length > 0 && s.Length <= 120, "destinations: short need lines");
                foreach (string s in d.Gives) T.Check(s.Length > 0 && s.Length <= 120, "destinations: short give lines");
            }
            Destination intune = DeviceDestinations.Find(DeviceDestinations.IntuneStatus);
            T.Check(intune != null && intune.Available && !intune.Agent, "destinations: Intune status is built and needs no agent");
            T.Check(intune != null && intune.Missing.Count > 0, "destinations: Intune status says what you do not get");
            T.Check(DeviceDestinations.Find("sharepoint") != null && !DeviceDestinations.Find("sharepoint").Available, "destinations: SharePoint is listed as not built, with why");
            T.Check(DeviceDestinations.Find("nope") == null, "destinations: unknown id");
            foreach (Destination d in all)
            {
                T.Check(d.SelfUpdate == d.Diagnostics, "destinations: updates and diagnostics go together (" + d.Id + ")");
                T.Check(!d.SelfUpdate || (d.Agent && d.UpdatesFrom.Length > 0), "destinations: self-update needs the agent and says where from (" + d.Id + ")");
                T.Check(d.CustomerCode == (d.Agent && d.Available), "destinations: a customer code exactly for the agent ones that are built (" + d.Id + ")");
            }
            T.Check(!intune.SelfUpdate && !intune.Diagnostics && !intune.CustomerCode, "destinations: Intune status has no updates, diagnostics or code");
            Destination recv = DeviceDestinations.Find(DeviceDestinations.Receiver);
            T.Check(recv.SelfUpdate && recv.Diagnostics && recv.UpdatesFrom == "Hosted storage", "destinations: the receiver updates and collects through Hosted storage");
            List<Destination> offered = DeviceDestinations.Offered();
            foreach (Destination d in offered) T.Check(d.Available, "destinations: only built ones are offered");
            T.Eq(DeviceDestinations.Azure, offered[0].Id, "destinations: Azure first, as today");
        }
    }
}
