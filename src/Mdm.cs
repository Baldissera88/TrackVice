namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.IO;
    using System.Text;
    using System.Text.RegularExpressions;

    // Reads a registry export (.reg) into a MemoryRegistry, so a collected folder can be read like the device itself.
    public static class RegFile
    {
        // Exports of the keys TrackVice reads are a few MB. A file from a collected folder is not trusted to be that.
        public const long MaxBytes = 256L * 1024 * 1024;

        public static void Load(string path, MemoryRegistry reg)
        {
            if (new FileInfo(path).Length > MaxBytes) throw new IOException(Path.GetFileName(path) + " is larger than " + (MaxBytes / 1024 / 1024) + " MB, so it was not read.");
            byte[] raw = File.ReadAllBytes(path);
            string text = raw.Length >= 2 && raw[0] == 0xFF && raw[1] == 0xFE ? Encoding.Unicode.GetString(raw, 2, raw.Length - 2) : Encoding.UTF8.GetString(raw);
            Parse(text, reg);
        }

        public static void Parse(string text, MemoryRegistry reg)
        {
            string[] lines = text.Replace("\r\n", "\n").Split('\n');
            string key = null;
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                if (line.Length == 0) continue;
                if (line[0] == '[' && line.EndsWith("]"))
                {
                    key = Short(line.Substring(1, line.Length - 2));
                    reg.Touch(key);
                    continue;
                }
                if (key == null || (line[0] != '"' && line[0] != '@')) continue;
                int p = 0;
                string name = "";
                if (line[0] == '@') p = 1;
                else
                {
                    StringBuilder nb = new StringBuilder();
                    p = 1;
                    while (p < line.Length && line[p] != '"')
                    {
                        if (line[p] == '\\' && p + 1 < line.Length) p++;
                        nb.Append(line[p]);
                        p++;
                    }
                    p++;
                    name = nb.ToString();
                }
                if (p >= line.Length || line[p] != '=') continue;
                p++;
                string rest = line.Substring(p);
                if (rest.StartsWith("\""))
                {
                    // A string can run over several lines until its closing quote.
                    StringBuilder sb = new StringBuilder();
                    int q = 1;
                    string cur = rest;
                    while (true)
                    {
                        bool closed = false;
                        while (q < cur.Length)
                        {
                            char c = cur[q];
                            if (c == '\\' && q + 1 < cur.Length) { sb.Append(cur[q + 1]); q += 2; continue; }
                            if (c == '"') { closed = true; break; }
                            sb.Append(c);
                            q++;
                        }
                        if (closed || i + 1 >= lines.Length) break;
                        sb.Append('\n');
                        cur = lines[++i];
                        q = 0;
                    }
                    reg.Set(key, name, "REG_SZ", sb.ToString());
                }
                else if (rest.StartsWith("dword:", StringComparison.OrdinalIgnoreCase))
                {
                    uint n;
                    if (uint.TryParse(rest.Substring(6).Trim(), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out n))
                        reg.Set(key, name, "REG_DWORD", n.ToString(CultureInfo.InvariantCulture));
                }
                else if (rest.StartsWith("hex", StringComparison.OrdinalIgnoreCase))
                {
                    int colon = rest.IndexOf(':');
                    if (colon < 0) continue;
                    string type = rest.Substring(0, colon).ToLowerInvariant();
                    StringBuilder hex = new StringBuilder(rest.Substring(colon + 1));
                    while (hex.Length > 0 && hex[hex.Length - 1] == '\\' && i + 1 < lines.Length)
                    {
                        hex.Length--;
                        hex.Append(lines[++i].Trim());
                    }
                    List<byte> bytes = new List<byte>();
                    foreach (string b in hex.ToString().Split(','))
                    {
                        byte v;
                        if (byte.TryParse(b.Trim(), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out v)) bytes.Add(v);
                    }
                    byte[] arr = bytes.ToArray();
                    if (type == "hex(b)" && arr.Length == 8) reg.Set(key, name, "REG_QWORD", BitConverter.ToUInt64(arr, 0).ToString(CultureInfo.InvariantCulture));
                    else if (type == "hex(7)") reg.Set(key, name, "REG_MULTI_SZ", string.Join("; ", Encoding.Unicode.GetString(arr).Split(new char[] { '\0' }, StringSplitOptions.RemoveEmptyEntries)));
                    else if (type == "hex(2)") reg.Set(key, name, "REG_EXPAND_SZ", Encoding.Unicode.GetString(arr).TrimEnd('\0'));
                    else reg.Set(key, name, "REG_BINARY", LiveRegistry.Hex(arr));
                }
            }
        }

        static string Short(string key)
        {
            if (key.StartsWith("HKEY_LOCAL_MACHINE", StringComparison.OrdinalIgnoreCase)) return "HKLM" + key.Substring(18);
            if (key.StartsWith("HKEY_CURRENT_USER", StringComparison.OrdinalIgnoreCase)) return "HKCU" + key.Substring(17);
            if (key.StartsWith("HKEY_USERS", StringComparison.OrdinalIgnoreCase)) return "HKU" + key.Substring(10);
            return key;
        }
    }

    // What the MDM side of an enrollment leaves in the registry, beside the ESP's own tracking keys:
    // the policies, profiles and packages the ESP waits for, Microsoft 365 Apps, MSI apps and platform scripts.
    public sealed class MdmWatch
    {
        public const string Expected = EspWatch.Root + @"\ESPTrackingInfo\Diagnostics";
        public const string Office = @"HKLM\SOFTWARE\Microsoft\OfficeCSP";
        public const string Msi = @"HKLM\SOFTWARE\Microsoft\EnterpriseDesktopAppManagement";
        // Store and MSIX apps the MDM installs. Microsoft documents the CSP, not this key: the layout is read defensively.
        public const string Modern = @"HKLM\SOFTWARE\Microsoft\EnterpriseModernAppManagement";
        public const string AssignmentTypeKey = "Assignment type (registry)";
        // The most keys and the deepest level the walk under Modern looks at, so an unknown layout cannot make it long.
        public const int ModernMaxKeys = 500, ModernMaxDepth = 6;
        public const string Scripts = @"HKLM\SOFTWARE\Microsoft\IntuneManagementExtension\Policies";
        public const string ClickToRun = @"HKLM\SOFTWARE\Microsoft\Office\ClickToRun\Configuration";
        public const string OfficeUpdatePolicy = @"HKLM\SOFTWARE\Policies\Microsoft\office\16.0\common\officeupdate";
        public const string Uninstall = @"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";
        public const string Uninstall32 = @"HKLM\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall";

        static readonly Regex RxOffice = new Regex(@"/Office/Installation/(?<id>[0-9A-Fa-f-]{36})", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        static readonly Regex RxMsi = new Regex(@"/EnterpriseDesktopAppManagement/MSI/(?<id>[^/]+)", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        static readonly Regex RxProduct = new Regex("Product ID=\"(?<p>[^\"]+)\"", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        static readonly Regex RxAttr = new Regex("(?<n>Channel|OfficeClientEdition)=\"(?<v>[^\"]+)\"", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        static readonly Regex RxMigrate = new Regex("MigrateArch=\"(?<v>[^\"]+)\"", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        static readonly Regex RxExecCount = new Regex(@"<ExecCount[^>]*>\s*(?<n>\d+)\s*</ExecCount>", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        static readonly Regex RxLastExec = new Regex(@"<LastExecuteTime[^>]*>(?<t>[^<]+)</LastExecuteTime>", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        static readonly Regex RxLanguage = new Regex("Language ID=\"(?<l>[^\"]+)\"", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        readonly HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        // The ESP phase of the things the ESP waits for, by item key.
        readonly Dictionary<string, string> espPhase = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public List<Obs> Read(IRegSource reg, DateTime nowUtc)
        {
            List<Obs> list = new List<Obs>();
            try { ReadExpected(reg, nowUtc, list); } catch (Exception) { }
            try { ReadOffice(reg, nowUtc, list); } catch (Exception) { }
            try { ReadMsi(reg, nowUtc, list); } catch (Exception) { }
            try { ReadModern(reg, nowUtc, list); } catch (Exception) { }
            try { ReadScripts(reg, nowUtc, list); } catch (Exception) { }
            try { ReadWin32Uninstall(reg, nowUtc, list); } catch (Exception) { }
            return list;
        }

        static Obs Make(DateTime t, string source, string key, string name, string kind, string phase, State? state, string text, string path, string value)
        {
            Obs o = new Obs();
            o.TimeUtc = t;
            o.Source = source;
            o.ItemKey = key;
            o.ItemName = name;
            o.ItemKind = kind;
            o.Origin = Origins.Intune;
            o.PhaseKey = phase;
            o.State = state;
            o.Text = text;
            if (state == State.Failed) o.Severity = 2;
            o.Evidence = new Evidence(EvidenceKinds.Registry, path, 0, value);
            return o;
        }

        static DateTime When(IRegSource reg, string path, DateTime nowUtc)
        {
            DateTime? wt = reg.WriteTime(path);
            return wt.HasValue && wt.Value <= nowUtc.AddMinutes(1) ? wt.Value : nowUtc;
        }

        static long Num(IRegSource reg, string path, string name, long missing)
        {
            RegValue v = reg.Get(path, name);
            long? n = v == null ? null : ImeCodes.Parse(v.Data);
            return n ?? missing;
        }

        static string Str(IRegSource reg, string path, string name)
        {
            RegValue v = reg.Get(path, name);
            return v == null || string.IsNullOrEmpty(v.Data) ? null : v.Data;
        }

        // ---- what the ESP waits for ----

        // ESPTrackingInfo\Diagnostics\<category>\<time>: one value per thing the ESP waits for, 0 while it waits and 1 when it is there.
        // Every change is saved under a new time, which gives the history.
        void ReadExpected(IRegSource reg, DateTime nowUtc, List<Obs> list)
        {
            foreach (string cat in reg.SubKeys(Expected))
            {
                if (cat.Equals("Sidecar", StringComparison.OrdinalIgnoreCase)) continue;
                if (AccountSetup.IsSid(cat)) { ReadUserExpected(reg, cat, list); continue; }
                List<KeyValuePair<DateTime, string>> times = new List<KeyValuePair<DateTime, string>>();
                foreach (string sub in reg.SubKeys(Expected + "\\" + cat))
                {
                    DateTime t;
                    if (DateTime.TryParse(sub, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out t))
                        times.Add(new KeyValuePair<DateTime, string>(t, sub));
                }
                times.Sort(delegate (KeyValuePair<DateTime, string> a, KeyValuePair<DateTime, string> b) { return a.Key.CompareTo(b.Key); });
                foreach (KeyValuePair<DateTime, string> ts in times)
                {
                    string path = Expected + "\\" + cat + "\\" + ts.Value;
                    foreach (string uri in reg.ValueNames(path))
                    {
                        if (!uri.StartsWith("./")) continue;
                        long v = Num(reg, path, uri, -1);
                        if (!seen.Add("x|" + cat + "|" + uri + "|" + v)) continue;
                        Obs o = ExpectedItem(cat, uri, v, ts.Key, path);
                        if (o == null) continue;
                        espPhase[o.ItemKey] = o.PhaseKey;
                        list.Add(o);
                    }
                }
            }
        }

        // ESPTrackingInfo\Diagnostics\<user SID>\<category>\<time>: what account setup waits for, such as Store apps in user context.
        // https://learn.microsoft.com/troubleshoot/mem/intune/device-enrollment/understand-troubleshoot-esp
        void ReadUserExpected(IRegSource reg, string sid, List<Obs> list)
        {
            string root = Expected + "\\" + sid;
            foreach (string cat in reg.SubKeys(root))
            {
                foreach (KeyValuePair<DateTime, string> ts in AccountSetup.Times(reg.SubKeys(root + "\\" + cat)))
                {
                    string path = root + "\\" + cat + "\\" + ts.Value;
                    foreach (string uri in reg.ValueNames(path))
                    {
                        if (!uri.StartsWith("./")) continue;
                        long v = Num(reg, path, uri, -1);
                        if (!seen.Add("u|" + sid + "|" + cat + "|" + uri + "|" + v)) continue;
                        Obs o = ExpectedItem(cat, uri, v, ts.Key, path);
                        if (o == null) continue;
                        AccountSetup.MoveToAccount(o, sid);
                        // The same policy or profile is waited for again in account setup: an item of its own there.
                        if (o.ItemKey.StartsWith("esp:expected:", StringComparison.Ordinal)) o.ItemKey = "esp:user:" + o.ItemKey.Substring(13);
                        espPhase[o.ItemKey] = o.PhaseKey;
                        list.Add(o);
                    }
                }
            }
        }

        public static string UriName(string uri)
        {
            string s = uri;
            foreach (string pre in new string[] { "./Device/Vendor/MSFT/", "./User/Vendor/MSFT/", "./Vendor/MSFT/", "./Device/", "./User/", "./" })
                if (s.StartsWith(pre, StringComparison.OrdinalIgnoreCase)) { s = s.Substring(pre.Length); break; }
            try { s = Uri.UnescapeDataString(s); } catch (UriFormatException) { }
            if (s.StartsWith("Policy/Config/", StringComparison.OrdinalIgnoreCase))
            {
                string[] parts = s.Substring(14).Split('/');
                return parts.Length >= 2 ? parts[0] + ": " + string.Join("/", parts, 1, parts.Length - 1) : s.Substring(14);
            }
            return s.Replace("/", " / ");
        }

        static Obs ExpectedItem(string cat, string uri, long v, DateTime t, string path)
        {
            string phase = uri.StartsWith("./User/", StringComparison.OrdinalIgnoreCase) ? Phases.AccountSetup : Phases.DeviceSetup;
            string c = cat.ToLowerInvariant();
            string key, name, kind, what;
            bool weak = false;
            State wait = State.Pending;
            if (c.Contains("msi"))
            {
                Match om = RxOffice.Match(uri), mm = RxMsi.Match(uri);
                wait = State.Installing;
                if (om.Success)
                {
                    key = "office:" + om.Groups["id"].Value.ToLowerInvariant();
                    name = "Microsoft 365 Apps";
                    kind = Kinds.Office;
                    what = "Microsoft 365 Apps";
                }
                else if (mm.Success)
                {
                    string code = mm.Groups["id"].Value.Trim('{', '}').ToLowerInvariant();
                    key = "msi:" + code;
                    name = "MSI {" + code + "}";
                    kind = Kinds.MsiApp;
                    what = "this MSI app";
                }
                else
                {
                    key = "esp:expected:" + uri.ToLowerInvariant();
                    name = UriName(uri);
                    kind = Kinds.MsiApp;
                    what = "this package";
                }
                weak = true;
            }
            else if (c.Contains("modern"))
            {
                key = "esp:expected:" + uri.ToLowerInvariant();
                string s = UriName(uri);
                int i = s.IndexOf("AppInstallation / ", StringComparison.OrdinalIgnoreCase);
                if (i >= 0) s = s.Substring(i + 18);
                int slash = s.IndexOf(" / ", StringComparison.Ordinal);
                if (slash > 0) s = s.Substring(0, slash);
                name = s;
                kind = Kinds.StoreApp;
                what = "this Store app";
                wait = State.Installing;
            }
            else if (c.Contains("network"))
            {
                key = "esp:expected:" + uri.ToLowerInvariant();
                string s = UriName(uri);
                name = s.StartsWith("WiFi / Profile / ", StringComparison.OrdinalIgnoreCase) ? "Wi-Fi: " + s.Substring(17)
                    : s.StartsWith("VPNv2 / ", StringComparison.OrdinalIgnoreCase) ? "VPN: " + s.Substring(8) : s;
                kind = Kinds.Profile;
                what = "this network profile";
            }
            else if (c.Contains("cert"))
            {
                key = "esp:expected:" + uri.ToLowerInvariant();
                name = "Certificate: " + UriName(uri);
                kind = Kinds.Certificate;
                what = "this certificate";
            }
            else
            {
                key = "esp:expected:" + uri.ToLowerInvariant();
                name = UriName(uri);
                kind = Kinds.Policy;
                what = "this policy";
            }
            State st = v == 1 ? State.Succeeded : v == 0 ? wait : State.Unknown;
            string text = v == 1 ? "ESP: " + what + " is in place" : v == 0 ? "ESP: waiting for " + what : "ESP: state " + v;
            Obs o = Make(t, "ESP", key, name, kind, phase, st, text, path, uri + " = " + v);
            o.WeakName = weak;
            o.AddInfo("ESP phase", Phases.Name(phase)).AddInfo("The ESP waits for", uri);
            return o;
        }

        string PhaseFor(string key, string fallback)
        {
            string p;
            return espPhase.TryGetValue(key, out p) ? p : fallback;
        }

        // ---- Microsoft 365 Apps, installed by the Office CSP ----

        public static string OfficeName(string config)
        {
            List<string> names = new List<string>();
            foreach (Match m in RxProduct.Matches(config ?? ""))
            {
                string p = m.Groups["p"].Value, n;
                switch (p.ToLowerInvariant())
                {
                    case "o365proplusretail": n = "Microsoft 365 Apps for enterprise"; break;
                    case "o365businessretail": n = "Microsoft 365 Apps for business"; break;
                    case "visioproretail": n = "Visio"; break;
                    case "projectproretail": n = "Project"; break;
                    default: n = p; break;
                }
                if (!names.Contains(n)) names.Add(n);
            }
            return names.Count == 0 ? "Microsoft 365 Apps" : string.Join(" + ", names.ToArray());
        }

        // The values of Click-to-Run that tell what Office is on the device. A fixed list of names: the key also holds
        // values with e-mail addresses and tenant data, which are never read.
        public static List<Pair> ReadClickToRun(IRegSource reg)
        {
            List<Pair> l = new List<Pair>();
            AddIf(l, InfoKeys.C2RVersion, Str(reg, ClickToRun, "VersionToReport"));
            AddIf(l, InfoKeys.C2RProducts, Str(reg, ClickToRun, "ProductReleaseIds"));
            AddIf(l, InfoKeys.C2RAudience, Str(reg, ClickToRun, "AudienceData"));
            AddIf(l, InfoKeys.C2RChannelId, OfficeChannels.Guid(Str(reg, ClickToRun, "AudienceId")));
            // Only the channel ID of the address is kept.
            AddIf(l, InfoKeys.C2RUpdateChannel, OfficeChannels.Guid(Str(reg, ClickToRun, "UpdateChannel")) ?? OfficeChannels.Guid(Str(reg, ClickToRun, "CDNBaseUrl")));
            AddIf(l, InfoKeys.C2RPlatform, Str(reg, ClickToRun, "Platform"));
            AddIf(l, InfoKeys.C2RChannelChanged, Str(reg, ClickToRun, "UpdateChannelChanged"));
            AddIf(l, InfoKeys.OfficeUpdatePolicyChannel, Str(reg, OfficeUpdatePolicy, "updatebranch"));
            return l;
        }

        static void AddIf(List<Pair> l, string key, string value)
        {
            if (!string.IsNullOrEmpty(value)) l.Add(new Pair(key, value));
        }

        static string Sig(List<Pair> l)
        {
            StringBuilder b = new StringBuilder();
            foreach (Pair p in l) b.Append(p.Key).Append('=').Append(p.Value).Append('|');
            return b.ToString();
        }

        void ReadOffice(IRegSource reg, DateTime nowUtc, List<Obs> list)
        {
            string[] ids = reg.SubKeys(Office);
            if (ids.Length == 0) return;
            List<Pair> c2r = ReadClickToRun(reg);
            long retry = Num(reg, Office, "RetryInterval", -1);
            foreach (string id in ids)
            {
                string path = Office + "\\" + id;
                long final = Num(reg, path, "FinalStatus", -1), status = Num(reg, path, "Status", -1);
                string config = Str(reg, path, "") ?? "";
                int tries = -1;
                Match tm = RxExecCount.Match(config);
                if (tm.Success) int.TryParse(tm.Groups["n"].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out tries);
                Match lm = RxLastExec.Match(config);
                DateTime? lastTry = lm.Success ? LocalStamp(lm.Groups["t"].Value.Trim(), nowUtc) : null;
                string key = "office:" + id.ToLowerInvariant();

                // What the CSP and Click-to-Run say, as Info on the item.
                List<Pair> info = new List<Pair>();
                if (status >= 0) info.Add(new Pair(InfoKeys.OfficeCspStatus, status.ToString(CultureInfo.InvariantCulture)));
                if (tries >= 0) info.Add(new Pair(InfoKeys.OfficeCspTries, tries.ToString(CultureInfo.InvariantCulture)));
                if (lastTry.HasValue) info.Add(new Pair(InfoKeys.OfficeCspLastTry, lastTry.Value.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture)));
                if (retry >= 0) info.Add(new Pair(InfoKeys.OfficeCspRetryMinutes, retry.ToString(CultureInfo.InvariantCulture)));
                List<string> products = new List<string>();
                foreach (Match m in RxProduct.Matches(config)) if (!products.Contains(m.Groups["p"].Value)) products.Add(m.Groups["p"].Value);
                if (products.Count > 0) info.Add(new Pair(InfoKeys.WantedProducts, string.Join(",", products.ToArray())));
                Match mg = RxMigrate.Match(config);
                if (mg.Success) info.Add(new Pair(InfoKeys.MigrateArchitecture, mg.Groups["v"].Value));
                info.AddRange(c2r);
                string infoSig = id + "|" + Sig(info);

                bool main = seen.Add("o|" + id + "|" + final + "|" + status);
                if (!main)
                {
                    // Only the retries or Click-to-Run changed: the item learns it, the timeline gets no row.
                    if (!seen.Add("o-try|" + id + "|" + infoSig)) continue;
                    Obs q = new Obs();
                    q.TimeUtc = When(reg, path, nowUtc);
                    q.Source = "Office CSP";
                    q.ItemKey = key;
                    q.ItemKind = Kinds.Office;
                    q.Quiet = true;
                    q.OnlyIfExists = true;
                    foreach (Pair p in info) q.AddInfo(p.Key, p.Value);
                    list.Add(q);
                    continue;
                }
                seen.Add("o-try|" + id + "|" + infoSig);
                // Status 0 and FinalStatus 70 mean installed, FinalStatus 60 and a status that is a known setup error mean failed.
                // Status 997 (an operation that has not ended) is not an error: the CSP is still working or waits to try again.
                bool knownError = final < 0 && status > 0 && status != 997 && ErrorBase.OfficeMeaning(status) != null;
                State st = final == 70 || (final < 0 && status == 0) ? State.Succeeded : final == 60 || knownError ? State.Failed : State.Installing;
                string text = st == State.Succeeded ? "Office CSP: installed" : st == State.Failed ? "Office CSP: failed" + (status > 0 ? ", status " + status : "") : "Office CSP: installing" + (status > 0 && status != 997 ? ", status " + status : "");
                Obs o = Make(When(reg, path, nowUtc), "Office CSP", key, OfficeName(config), Kinds.Office, PhaseFor(key, Phases.IntuneApps), st, text, path,
                    "Status = " + (status < 0 ? "(not set)" : status.ToString(CultureInfo.InvariantCulture)) + ", FinalStatus = " + (final < 0 ? "(not set)" : final.ToString(CultureInfo.InvariantCulture)));
                if (st == State.Failed && status > 0) o.ExitCode = status;
                o.AddInfo("ID", id.ToLowerInvariant()).AddInfo(AppGroups.TargetKey, AppGroups.Device);
                foreach (Match m in RxAttr.Matches(config))
                    o.AddInfo(m.Groups["n"].Value.Equals("Channel", StringComparison.OrdinalIgnoreCase) ? "Update channel" : "Architecture", m.Groups["v"].Value + (m.Groups["n"].Value.Equals("Channel", StringComparison.OrdinalIgnoreCase) ? "" : "-bit"));
                List<string> langs = new List<string>();
                foreach (Match m in RxLanguage.Matches(config)) if (!langs.Contains(m.Groups["l"].Value)) langs.Add(m.Groups["l"].Value);
                if (langs.Count > 0) o.AddInfo("Languages", string.Join(", ", langs.ToArray()));
                foreach (Pair p in info) o.AddInfo(p.Key, p.Value);
                list.Add(o);
            }
        }

        // ---- MSI apps, installed by the MDM client itself ----

        public static State MsiState(long status, out string label)
        {
            switch (status)
            {
                case 10: label = "initialized"; return State.Pending;
                case 20: label = "downloading"; return State.Downloading;
                case 25: label = "waiting to retry the download"; return State.Downloading;
                case 30: label = "download failed"; return State.Failed;
                case 40: label = "downloaded"; return State.Installing;
                case 48: label = "waiting for a user session"; return State.Pending;
                case 50: label = "installing"; return State.Installing;
                case 55: label = "waiting to retry the install"; return State.Installing;
                case 60: label = "install failed"; return State.Failed;
                case 70: label = "installed"; return State.Succeeded;
                default: label = "status " + status; return State.Unknown;
            }
        }

        static string MsiName(IRegSource reg, string code, string url)
        {
            foreach (string root in new string[] { Uninstall, Uninstall32 })
            {
                string n = Str(reg, root + "\\{" + code + "}", "DisplayName");
                if (n != null) return n;
            }
            if (string.IsNullOrEmpty(url)) return null;
            string file = url;
            int q = file.IndexOf('?');
            if (q >= 0) file = file.Substring(0, q);
            file = file.Substring(file.LastIndexOf('/') + 1);
            if (file.Equals("IntuneWindowsAgent.msi", StringComparison.OrdinalIgnoreCase)) return "Intune Management Extension (IntuneWindowsAgent.msi)";
            return file.EndsWith(".msi", StringComparison.OrdinalIgnoreCase) ? file : null;
        }

        // The product code is in Programs and Features (the Uninstall key, 64-bit or 32-bit view). The version is its DisplayVersion.
        public static bool UninstallEntry(IRegSource reg, string code, out string version)
        {
            version = null;
            string c = (code ?? "").Trim('{', '}');
            foreach (string root in new string[] { Uninstall, Uninstall32 })
            {
                string path = root + "\\{" + c + "}";
                if (reg.ValueNames(path).Length == 0) continue;
                version = Str(reg, path, "DisplayVersion");
                return true;
            }
            return false;
        }

        void ReadMsi(IRegSource reg, DateTime nowUtc, List<Obs> list)
        {
            foreach (string sid in reg.SubKeys(Msi))
            {
                string root = Msi + "\\" + sid + "\\MSI";
                bool user = IsUserSid(sid);
                foreach (string sub in reg.SubKeys(root))
                {
                    string path = root + "\\" + sub;
                    string code = sub.Trim('{', '}').ToLowerInvariant();
                    long status = Num(reg, path, "Status", -1), err = Num(reg, path, "LastError", 0);
                    if (status < 0) continue;
                    string version;
                    bool installed = UninstallEntry(reg, code, out version);
                    // The same product can be saved under {id} and {{id}}.
                    if (!seen.Add("m|" + code + "|" + status + "|" + err + "|" + installed + "|" + version)) continue;
                    string label;
                    State st = MsiState(status, out label);
                    string key = "msi:" + code;
                    string url = Str(reg, path, "CurrentDownloadUrl");
                    string name = MsiName(reg, code, url);
                    Obs o = Make(When(reg, path, nowUtc), "MDM", key, name ?? "MSI {" + code + "}", Kinds.MsiApp, PhaseFor(key, user ? Phases.AccountSetup : Phases.IntuneApps), st,
                        "MSI: " + label + (err != 0 ? ", " + Errors.Short(err) : ""), path, "Status = " + status + ", LastError = " + err);
                    if (!espPhase.ContainsKey(key) && user) o.PhaseKey = Phases.IntuneApps;
                    o.WeakName = name == null;
                    if (err != 0) o.ExitCode = unchecked((int)(uint)err);
                    o.AddInfo(InfoKeys.InstalledProduct, installed ? "yes" : user ? null : "no").AddInfo(InfoKeys.InstalledVersion, version)
                        .AddInfo(AppVerdict.MsiStatusKey, status.ToString(CultureInfo.InvariantCulture)).AddInfo(AppVerdict.MsiLastErrorKey, err.ToString(CultureInfo.InvariantCulture));
                    o.AddInfo("Product code", "{" + code + "}").AddInfo("Version", Str(reg, path, "ProductVersion")).AddInfo("Context", user ? "User" : "Device").AddInfo(AppGroups.TargetKey, user ? AppGroups.User : AppGroups.Device);
                    string cmd = Str(reg, path, "CommandLine");
                    if (cmd != null) o.Command = cmd;
                    if (url != null)
                    {
                        int q = url.IndexOf('?');
                        o.AddInfo("Downloaded from", q > 0 ? url.Substring(0, q) : url);
                    }
                    string assignType = Str(reg, path, "AssignmentType");
                    if (assignType != null) o.AddInfo(AssignmentTypeKey, Txt.Short(assignType, 64));
                    o.Assigned = new AssignedApp
                    {
                        Id = code, Name = name, Kind = Kinds.MsiApp, Source = AssignedSources.Mdm, Context = user ? "User" : "Device",
                        Status = status.ToString(CultureInfo.InvariantCulture), Intent = IntentOfAssignmentType(assignType), SeenUtc = o.TimeUtc
                    };
                    list.Add(o);
                }
            }
        }

        // The device SID (all zeros) and the system account are the device; a real S-1-... SID is a user. Nothing else is read as a user.
        public static bool IsUserSid(string sid)
        {
            if (string.IsNullOrEmpty(sid) || !sid.StartsWith("S-1-", StringComparison.OrdinalIgnoreCase)) return false;
            return !sid.Equals("S-1-5-18", StringComparison.OrdinalIgnoreCase);
        }

        static bool IsDeviceSid(string sid)
        {
            return !string.IsNullOrEmpty(sid) && (sid.StartsWith("S-0-0-", StringComparison.OrdinalIgnoreCase) || sid.Equals("S-1-5-18", StringComparison.OrdinalIgnoreCase));
        }

        // How AssignmentType is encoded is not documented: only text that says it is trusted, a number gives nothing.
        public static string IntentOfAssignmentType(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return null;
            if (raw.IndexOf("required", StringComparison.OrdinalIgnoreCase) >= 0) return AppGroups.Required;
            if (raw.IndexOf("available", StringComparison.OrdinalIgnoreCase) >= 0) return AppGroups.Available;
            return null;
        }

        // ---- Store and MSIX apps, installed by the MDM client ----

        // A package family name: the name, "_" and the 13 characters of the publisher hash.
        static readonly Regex RxPfn = new Regex(@"^[A-Za-z0-9][A-Za-z0-9.\-]{1,100}_[a-z0-9]{13}$", RegexOptions.Compiled);

        // Only AppInstallation\<package family name> keys with a Status are read: what the MDM is installing or has failed to
        // install. The inventory of every package (AppManagement) is not an assignment list and is never read. When the key or
        // its layout is not what this expects, nothing is made.
        void ReadModern(IRegSource reg, DateTime nowUtc, List<Obs> list)
        {
            int visited = 0;
            WalkModern(reg, Modern, 0, null, false, ref visited, nowUtc, list);
        }

        void WalkModern(IRegSource reg, string path, int depth, string context, bool parentIsInstall, ref int visited, DateTime nowUtc, List<Obs> list)
        {
            string[] subs = reg.SubKeys(path);
            foreach (string sub in subs)
            {
                if (visited >= ModernMaxKeys) return;
                visited++;
                if (string.IsNullOrEmpty(sub) || sub.Length > 200 || sub.Equals("AppManagement", StringComparison.OrdinalIgnoreCase)) continue;
                string child = path + "\\" + sub;
                string ctx = context;
                if (IsDeviceSid(sub) || sub.Equals("Device", StringComparison.OrdinalIgnoreCase)) ctx = "Device";
                else if (IsUserSid(sub) || sub.Equals("User", StringComparison.OrdinalIgnoreCase)) ctx = "User";
                if (parentIsInstall && RxPfn.IsMatch(sub) && reg.Get(child, "Status") != null) AddModern(reg, child, sub, ctx, nowUtc, list);
                if (depth + 1 < ModernMaxDepth) WalkModern(reg, child, depth + 1, ctx, sub.Equals("AppInstallation", StringComparison.OrdinalIgnoreCase), ref visited, nowUtc, list);
            }
        }

        void AddModern(IRegSource reg, string path, string pfn, string context, DateTime nowUtc, List<Obs> list)
        {
            long status = Num(reg, path, "Status", -1), err = Num(reg, path, "LastError", 0), progress = Num(reg, path, "ProgressStatus", -1);
            if (status < 0 || status > 3) return;
            string id = pfn.ToLowerInvariant();
            if (!seen.Add("s|" + id + "|" + context + "|" + status + "|" + err + "|" + progress)) return;
            State st = status == 0 ? State.Pending : status == 1 ? State.Installing : status == 2 ? State.Failed : State.Succeeded;
            string word = status == 0 ? "not installed yet" : status == 1 ? "installing" : status == 2 ? "install failed" : "installed";
            string key = "store:" + id;
            string name = pfn.Substring(0, pfn.IndexOf('_'));
            Obs o = Make(When(reg, path, nowUtc), "MDM", key, name, Kinds.StoreApp, Phases.IntuneApps, st,
                "Store app: " + word + (err != 0 ? ", " + Errors.Short(err) : ""), path, "Status = " + status + ", LastError = " + err);
            o.WeakName = true;
            if (status == 1 && progress >= 0 && progress <= 100) o.Percent = (int)progress;
            if (err != 0 && status == 2) o.ExitCode = unchecked((int)(uint)err);
            o.AddInfo("ID", id).AddInfo("Package family name", pfn).AddInfo(AppGroups.TargetKey, context == "User" ? AppGroups.User : context == "Device" ? AppGroups.Device : null);
            o.Assigned = new AssignedApp
            {
                Id = id, Name = name, Kind = Kinds.StoreApp, Source = AssignedSources.Mdm, Context = context,
                Status = status.ToString(CultureInfo.InvariantCulture), SeenUtc = o.TimeUtc
            };
            list.Add(o);
        }

        // Win32 apps whose detection rule names an MSI product code: is it in Programs and Features? The apps and their codes
        // come from the IME log (AppProductCodes). An app that is not in the session yet is not made by this.
        // Only the machine's Uninstall keys are read; a per-user install is not seen, so a missing key is only "no" for the machine.
        void ReadWin32Uninstall(IRegSource reg, DateTime nowUtc, List<Obs> list)
        {
            foreach (KeyValuePair<string, string> kv in AppProductCodes.Snapshot())
            {
                string version;
                bool found = UninstallEntry(reg, kv.Value, out version);
                if (!seen.Add("u|" + kv.Key + "|" + found + "|" + version)) continue;
                Obs o = new Obs();
                string path = Uninstall + "\\" + kv.Value;
                o.TimeUtc = found ? When(reg, path, nowUtc) : nowUtc;
                o.Source = "Uninstall key";
                o.ItemKey = IntuneKeys.App(kv.Key);
                o.ItemKind = Kinds.Win32App;
                o.Quiet = true;
                o.OnlyIfExists = true;
                o.AddInfo(InfoKeys.InstalledProduct, found ? "yes" : "no").AddInfo(InfoKeys.InstalledVersion, version);
                list.Add(o);
            }
        }

        // ---- platform scripts ----

        public static string ScriptKey(string id)
        {
            return "script:" + id.ToLowerInvariant();
        }

        public static string ScriptName(string id)
        {
            return "Platform script " + (id.Length >= 8 ? id.Substring(0, 8).ToLowerInvariant() : id);
        }

        static readonly Regex RxStamp = new Regex(@"^\s*(?<a>\d{1,2})\D(?<b>\d{1,2})\D(?<y>\d{4})\D+(?<h>\d{1,2})\D(?<m>\d{2})\D(?<s>\d{2})\s*(?<ap>[AaPp][Mm])?", RegexOptions.Compiled);

        // The agent saves this time in the format of the device's language, such as "13/11/2026 11.57.09" or "11/13/2026 11:57:09 AM".
        // When day and month could be either way round, the reading that is not in the future wins, day first.
        public static DateTime? LocalStamp(string s, DateTime nowUtc)
        {
            if (s == null) return null;
            Match m = RxStamp.Match(s);
            if (!m.Success) return null;
            int a = int.Parse(m.Groups["a"].Value), b = int.Parse(m.Groups["b"].Value), y = int.Parse(m.Groups["y"].Value);
            int h = int.Parse(m.Groups["h"].Value), mi = int.Parse(m.Groups["m"].Value), se = int.Parse(m.Groups["s"].Value);
            if (m.Groups["ap"].Success)
            {
                bool pm = m.Groups["ap"].Value.ToUpperInvariant() == "PM";
                if (pm && h < 12) h += 12;
                if (!pm && h == 12) h = 0;
            }
            foreach (bool dayFirst in new bool[] { true, false })
            {
                int day = dayFirst ? a : b, month = dayFirst ? b : a;
                if (month < 1 || month > 12 || day < 1 || day > 31 || h > 23) continue;
                try
                {
                    DateTime t = new DateTime(y, month, day, h, mi, se, DateTimeKind.Utc);
                    if (t <= nowUtc.AddMinutes(5)) return t;
                }
                catch (ArgumentOutOfRangeException) { }
            }
            return null;
        }

        sealed class ScriptEntry
        {
            public string User, Id, Path, Result, Stamp;
            public long Error;
            public DateTime Time;
            public bool Device;
        }

        // "Failed, ErrorCode 0, 2026-12-15T22:05:19Z": the result of one context, as it is saved in Info.
        static string ResultText(ScriptEntry e)
        {
            return e.Result + ", ErrorCode " + e.Error.ToString(CultureInfo.InvariantCulture) + ", " + e.Time.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);
        }

        // Reads what ResultText wrote. False when the text is not in that form.
        public static bool ParseScriptResult(string text, out string result, out long errorCode, out DateTime? timeUtc)
        {
            result = null;
            errorCode = 0;
            timeUtc = null;
            if (string.IsNullOrEmpty(text)) return false;
            string[] p = text.Split(new string[] { ", " }, StringSplitOptions.None);
            if (p.Length < 2 || p[0].Length == 0 || !p[1].StartsWith("ErrorCode ", StringComparison.Ordinal)) return false;
            if (!long.TryParse(p[1].Substring(10), NumberStyles.Integer, CultureInfo.InvariantCulture, out errorCode)) return false;
            result = p[0];
            if (p.Length > 2) timeUtc = C2RFacts.Stamp(p[2]);
            return true;
        }

        // The result the Intune Management Extension saved for each platform script. The names are not on the device.
        // A script assigned to a device group and to a user group has one result for the device and one for each user:
        // the device's and the newest user's go into Info (no user ID in it).
        void ReadScripts(IRegSource reg, DateTime nowUtc, List<Obs> list)
        {
            List<ScriptEntry> all = new List<ScriptEntry>();
            foreach (string user in reg.SubKeys(Scripts))
            {
                foreach (string id in reg.SubKeys(Scripts + "\\" + user))
                {
                    string path = Scripts + "\\" + user + "\\" + id;
                    string result = Str(reg, path, "Result");
                    if (result == null || id.Length != 36) continue;
                    ScriptEntry e = new ScriptEntry();
                    e.User = user;
                    e.Id = id;
                    e.Path = path;
                    e.Result = result;
                    e.Error = Num(reg, path, "ErrorCode", 0);
                    e.Time = LocalStamp(Str(reg, path, "LastUpdatedTimeUtc"), nowUtc) ?? When(reg, path, nowUtc);
                    e.Stamp = Str(reg, path, "LastUpdatedTimeUtc");
                    e.Device = user.StartsWith("00000000", StringComparison.Ordinal);
                    all.Add(e);
                }
            }
            Dictionary<string, ScriptEntry> newestUser = new Dictionary<string, ScriptEntry>(StringComparer.OrdinalIgnoreCase);
            foreach (ScriptEntry e in all)
            {
                ScriptEntry cur;
                if (!e.Device && (!newestUser.TryGetValue(e.Id, out cur) || e.Time > cur.Time)) newestUser[e.Id] = e;
            }
            foreach (ScriptEntry e in all)
            {
                string result = e.Result, id = e.Id;
                if (!seen.Add("s|" + e.User + "|" + id + "|" + result + "|" + e.Error + "|" + e.Stamp)) continue;
                State? st = result.Equals("Success", StringComparison.OrdinalIgnoreCase) ? State.Succeeded : result.Equals("Failed", StringComparison.OrdinalIgnoreCase) ? State.Failed : (State?)null;
                Obs o = Make(e.Time, "IME registry", ScriptKey(id), ScriptName(id), Kinds.Script, Phases.Scripts, st,
                    "IME registry: script result " + result, e.Path, "Result = " + result + ", ErrorCode = " + e.Error);
                o.WeakName = true;
                o.AddInfo("ID", id.ToLowerInvariant()).AddInfo("Runs as", Str(reg, e.Path, "RunAsAccount")).AddInfo("Target", Str(reg, e.Path, "TargetType"));
                o.AddInfo("Times downloaded", Str(reg, e.Path, "DownloadCount"));
                ScriptEntry nu;
                if (e.Device) o.AddInfo(InfoKeys.ScriptResultAsDevice, ResultText(e));
                else if (newestUser.TryGetValue(id, out nu) && ReferenceEquals(nu, e)) o.AddInfo(InfoKeys.ScriptResultAsUser, ResultText(e));
                list.Add(o);
            }
        }
    }

    // Platform scripts in IntuneManagementExtension.log and AgentExecutor.log.
    // The IME log says when a run starts and its result; AgentExecutor.log has the exit code, the output and the errors of
    // each run, so a run also ends from there when the IME result line is missing or comes late.
    public sealed class ScriptLog
    {
        static readonly Regex RxStart = new Regex(@"\[PowerShell\] Processing policy with id = (?<id>[0-9A-Fa-f-]{36}) for user (?<u>[0-9A-Fa-f-]{36})", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        static readonly Regex RxResult = new Regex(@"\[PowerShell\] User Id = (?<u>[0-9A-Fa-f-]{36}), Policy id = (?<id>[0-9A-Fa-f-]{36}), policy result = (?<r>\w+)", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        static readonly Regex RxFile = new Regex(@"\\Policies\\Scripts\\(?<u>[0-9A-Fa-f-]{36})_(?<id>[0-9A-Fa-f-]{36})\.ps1", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        static readonly Regex RxExit = new Regex(@"^Powershell exit code is (?<c>-?\d+)", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        static readonly Regex RxSpace = new Regex(@"\s+", RegexOptions.Compiled);
        static readonly Regex RxFail = new Regex(@"\[PowerShell\] Fail, the details are (?<json>\{.*)", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        static readonly Regex RxSystem = new Regex(@"\[PowerShell\] The policy needs be run as System", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        static readonly Regex RxUserPath = new Regex(@"(?<=\\Users\\)[^\\\s]+", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        static readonly Regex RxMailText = new Regex(@"[\w.+-]+@[\w-]+(\.[\w-]+)+", RegexOptions.Compiled);
        // An account as DOMAIN\user, not a path: nothing before it on the same word, a short domain without a dot.
        static readonly Regex RxDomainUser = new Regex(@"(?<![\\:\w.<>-])[A-Za-z][\w-]{0,14}\\[\w.$-]+(?![\\\w])", RegexOptions.Compiled);

        string current, currentUser;
        // The policy the IME is processing, and the one that had a result last: a "Fail, the details are" line follows the result of its policy,
        // and "The policy needs be run as System" comes while the IME processes the policy named last.
        string lastProcessing, lastResult;
        string host;
        long? exit;
        string error;
        readonly Dictionary<string, DateTime> started = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);

        static Obs For(LogLine l, string source, string id)
        {
            Obs o = Obs.Log(l, source);
            o.ItemKey = MdmWatch.ScriptKey(id);
            o.ItemName = MdmWatch.ScriptName(id);
            o.WeakName = true;
            o.ItemKind = Kinds.Script;
            o.Origin = Origins.Intune;
            o.PhaseKey = Phases.Scripts;
            o.AddInfo("ID", id.ToLowerInvariant());
            return o;
        }

        static string Flat(string s, int max)
        {
            return Txt.Short(RxSpace.Replace(s ?? "", " ").Trim(), max);
        }

        // Error text with only lines that start with WARNING: is not a failure.
        public static bool OnlyWarnings(string text)
        {
            bool any = false;
            foreach (string raw in (text ?? "").Split('\n'))
            {
                string line = raw.Trim();
                if (line.Length == 0) continue;
                if (!line.StartsWith("WARNING:", StringComparison.OrdinalIgnoreCase)) return false;
                any = true;
            }
            return any;
        }

        // True when the line was about a platform script.
        public bool Read(LogLine l, string source, List<Obs> output)
        {
            string t = l.Text ?? "";
            if (source == "AgentExecutor") return Executor(l, t, source, output);
            if (t.IndexOf("[PowerShell]", StringComparison.OrdinalIgnoreCase) < 0) return false;
            Match m = RxStart.Match(t);
            if (m.Success)
            {
                lastProcessing = m.Groups["id"].Value;
                Obs o = For(l, source, m.Groups["id"].Value);
                o.State = State.Installing;
                o.NewAttempt = true;
                o.Text = "Script started";
                o.AddInfo("Context", m.Groups["u"].Value.StartsWith("00000000") ? "Device" : "User");
                output.Add(o);
                if (l.Utc.HasValue) started[m.Groups["id"].Value] = l.Utc.Value;
                return true;
            }
            m = RxResult.Match(t);
            if (m.Success)
            {
                lastResult = m.Groups["id"].Value;
                Obs o = For(l, source, m.Groups["id"].Value);
                bool ok = m.Groups["r"].Value.Equals("Success", StringComparison.OrdinalIgnoreCase);
                o.State = ok ? State.Succeeded : State.Failed;
                o.AddInfo("Context", m.Groups["u"].Value.StartsWith("00000000") ? "Device" : "User");
                if (!ok) o.Severity = 2;
                o.Text = "Script finished: " + m.Groups["r"].Value;
                // The result never comes before the start of its own run, also when the clock of the log moved in between.
                DateTime st;
                if (l.Utc.HasValue && started.TryGetValue(m.Groups["id"].Value, out st) && st > l.Utc.Value) o.TimeUtc = st;
                output.Add(o);
                return true;
            }
            m = RxFail.Match(t);
            if (m.Success)
            {
                string details = FailDetails(m.Groups["json"].Value);
                if (lastResult != null && details != null)
                {
                    Obs o = For(l, source, lastResult);
                    o.Text = ScriptVerdict.FailEvent + " (" + details.Split(',')[0] + ")";
                    o.AddInfo(InfoKeys.ImeFailDetails, details);
                    output.Add(o);
                }
                return true;
            }
            if (RxSystem.IsMatch(t))
            {
                if (lastProcessing != null)
                {
                    Obs o = For(l, source, lastProcessing);
                    o.Text = ScriptVerdict.SystemEvent;
                    o.AddInfo(InfoKeys.ImeRunAsSystem, "yes");
                    output.Add(o);
                }
                return true;
            }
            return true;
        }

        // The short form of the IME's "Fail, the details are {...}" JSON: "ErrorCode 0, signing ok". The JSON may be cut off.
        // The form of ImeFailDetails.Parse, which the reconciler reads. Nothing personal goes in: a user name in a path and an
        // e-mail address are replaced.
        public static string FailDetails(string json)
        {
            if (string.IsNullOrEmpty(json)) return null;
            if (json.Length > 4000) json = json.Substring(0, 4000);
            string d = ImeFailDetails.Parse(json);
            if (d == null) return null;
            return RxDomainUser.Replace(RxMailText.Replace(RxUserPath.Replace(d, "<user>"), "<mail>"), "<account>");
        }

        bool Executor(LogLine l, string t, string source, List<Obs> output)
        {
            Match f = RxFile.Match(t);
            if (f.Success && t.StartsWith("Adding argument", StringComparison.OrdinalIgnoreCase))
            {
                current = f.Groups["id"].Value;
                currentUser = f.Groups["u"].Value;
                host = null;
                exit = null;
                error = null;
                return true;
            }
            if (current == null) return false;
            if (t.StartsWith("PowerShell path is", StringComparison.OrdinalIgnoreCase))
            {
                host = t.IndexOf("SysWOW64", StringComparison.OrdinalIgnoreCase) >= 0 ? "32-bit" : "64-bit";
                // The same run as the one the IME log started, or a new one when that start was not seen.
                Obs o = For(l, source, current);
                o.State = State.Installing;
                o.NewAttempt = true;
                o.Text = "PowerShell started, " + host;
                if (!string.IsNullOrEmpty(currentUser)) o.AddInfo("Context", currentUser.StartsWith("00000000") ? "Device" : "User");
                output.Add(o);
                return true;
            }
            Match e = RxExit.Match(t);
            if (e.Success)
            {
                Obs o = For(l, source, current);
                o.ExitCode = Errors.Parse(e.Groups["c"].Value);
                exit = o.ExitCode;
                o.Text = "PowerShell exited with exit code " + e.Groups["c"].Value;
                o.AddInfo("PowerShell exit code", e.Groups["c"].Value).AddInfo("PowerShell host", host);
                if (o.ExitCode.HasValue && o.ExitCode.Value != 0)
                {
                    // The agent reports a run that ends with another exit code than 0 as failed.
                    o.Severity = 2;
                    o.State = State.Failed;
                }
                output.Add(o);
                return true;
            }
            if (t.StartsWith("error from script =", StringComparison.OrdinalIgnoreCase))
            {
                string raw = t.Substring(19);
                string err = Flat(raw, 600);
                if (err.Length > 0)
                {
                    bool warn = OnlyWarnings(raw);
                    if (!warn) error = err;
                    Obs o = For(l, source, current);
                    o.Severity = warn ? 1 : 2;
                    o.Text = (warn ? "Script warning: " : "Script error: ") + err;
                    output.Add(o);
                }
                return true;
            }
            if (t.StartsWith("write output done. output =", StringComparison.OrdinalIgnoreCase))
            {
                string body = t.Substring(27);
                int cut = body.LastIndexOf(", error =", StringComparison.OrdinalIgnoreCase);
                if (cut >= 0) body = body.Substring(0, cut);
                body = Flat(body, 600);
                if (body.Length > 0)
                {
                    Obs o = For(l, source, current);
                    o.Text = "Script output: " + body;
                    output.Add(o);
                }
                return true;
            }
            if (t.StartsWith("Agent executor completed", StringComparison.OrdinalIgnoreCase))
            {
                // A run that exited with 0 is done; error text other than warnings makes the agent report it as failed.
                if (exit.HasValue && exit.Value == 0)
                {
                    Obs o = For(l, source, current);
                    o.State = error == null ? State.Succeeded : State.Failed;
                    if (error != null) o.Severity = 2;
                    o.Text = error == null ? "Script ended with exit code 0" : "Script ended with exit code 0 and error text";
                    output.Add(o);
                }
                current = null;
                exit = null;
                error = null;
                return true;
            }
            return true;
        }
    }

    // The MDM event log: every policy the MDM client set, by policy area.
    public static class MdmEvents
    {
        public const int SetInt = 813, SetString = 814;

        public static string Value(object v)
        {
            if (v == null) return "";
            string s = Convert.ToString(v, CultureInfo.InvariantCulture);
            if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            {
                long? n = ImeCodes.Parse(s);
                if (n.HasValue) return n.Value.ToString(CultureInfo.InvariantCulture);
            }
            return s;
        }

        // Event 813 and 814: policy, area, enrollment, device or user, value.
        public static Obs Map(int id, IList<object> props, DateTime timeUtc, string channel, long record, string message)
        {
            if (id != SetInt && id != SetString) return null;
            if (props == null || props.Count < 5) return null;
            string policy = Convert.ToString(props[0], CultureInfo.InvariantCulture), area = Convert.ToString(props[1], CultureInfo.InvariantCulture);
            // "knobs" are the defaults of the Windows image, not something the MDM server sent.
            if (string.IsNullOrEmpty(policy) || string.IsNullOrEmpty(area) || area.Equals("knobs", StringComparison.OrdinalIgnoreCase)) return null;
            string scope = Convert.ToString(props[3], CultureInfo.InvariantCulture) ?? "";
            string value = Value(props[4]);
            Obs o = new Obs();
            o.TimeUtc = timeUtc;
            o.Source = "MDM";
            o.ItemKey = "mdm:area:" + area.ToLowerInvariant();
            o.ItemName = area;
            o.ItemKind = Kinds.Policy;
            o.Origin = Origins.Intune;
            o.PhaseKey = Phases.Policies;
            o.State = State.Succeeded;
            o.Text = policy + " = " + Txt.Short(value, 200) + (scope.Equals("device", StringComparison.OrdinalIgnoreCase) || scope.Length == 0 ? "" : " (user)");
            o.Evidence = new Evidence(EvidenceKinds.EventRecord, channel, (int)Math.Min(int.MaxValue, record), string.IsNullOrEmpty(message) ? "Event " + id + ": " + area + "/" + policy + " = " + value : message);
            return o;
        }
    }
}
