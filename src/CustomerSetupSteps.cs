namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.IO;
    using System.Security.Cryptography;
    using System.Text;
    using System.Text.RegularExpressions;

    // The values the guided setup writes into Install-TrackViceAgent.ps1.
    public sealed class ScriptValues
    {
        public string Download = "", Sha256 = "", Upload = "", Alert = "", UpdateKey = "", UpdateLink = "";
        public int KeepHours = 48, MaxDays = 30, MaxAgeHours = 24;
    }

    public static class AgentScript
    {
        // PowerShell also ends a single-quoted string at the typographic quotes U+2018 to U+201B, so each is doubled
        // like the apostrophe; a doubled one stands for itself.
        public static string Quote(string s)
        {
            return CustomerScript.Literal(s);
        }

        // How a filled script is written: UTF-8 with a byte order mark. Windows PowerShell 5.1, which runs platform scripts,
        // reads a script without one in the ANSI code page of the device. A character such as U+0102 or U+2011 is then read
        // as two or three characters, one of which can be a typographic quote that ends a single-quoted string: the
        // doubling in Quote would not help, and the rest of the value would run as SYSTEM. With the mark it is read as written.
        public static readonly Encoding FileEncoding = new UTF8Encoding(true);

        public static byte[] FileBytes(string script)
        {
            byte[] pre = FileEncoding.GetPreamble();
            byte[] body = FileEncoding.GetBytes(Bare(script));
            byte[] all = new byte[pre.Length + body.Length];
            Buffer.BlockCopy(pre, 0, all, 0, pre.Length);
            Buffer.BlockCopy(body, 0, all, pre.Length, body.Length);
            return all;
        }

        // The text without a byte order mark of its own at the start, so the file never gets two.
        public static string Bare(string script)
        {
            string t = script ?? "";
            while (t.Length > 0 && t[0] == '\uFEFF') t = t.Substring(1);
            return t;
        }

        // Writes a filled script to a file, with one byte order mark.
        public static void Save(string path, string script)
        {
            File.WriteAllBytes(path, FileBytes(script));
        }

        // A value that goes into a script that runs as SYSTEM: printable ASCII only. Links and keys are ASCII; a share path
        // with other letters never worked, since a script read in the ANSI code page turns them into other characters,
        // and some of those end a string. With the byte order mark that cannot happen; this check holds also when
        // a script loses the mark on its way (copied, edited and saved again). Null when the value is fine.
        public static string ValueProblem(string name, string value)
        {
            foreach (char c in value ?? "")
                if (c < 0x20 || c > 0x7E)
                    return "The " + name + " has the character U+" + ((int)c).ToString("X4", CultureInfo.InvariantCulture) + ", which is not allowed in the install script. Use only plain letters, digits and punctuation"
                        + (name.IndexOf("link", StringComparison.Ordinal) >= 0 ? ", and %-encode the rest of a link." : ", and rename the folder if it has other letters.");
            return null;
        }

        static string Checked(string name, string value)
        {
            string p = ValueProblem(name, value);
            if (p != null) throw new SetupException(p);
            return value;
        }

        public static bool IsSingleQuote(char c)
        {
            return c == '\'' || c == '\u2018' || c == '\u2019' || c == '\u201A' || c == '\u201B';
        }

        // Replaces the value on the line that sets $name, and keeps the comment after it.
        public static string Set(string script, string name, string literal)
        {
            Regex rx = new Regex(@"^(\$" + Regex.Escape(name) + @"\s*=\s*)('(?:[^']|'')*'|-?\d+)", RegexOptions.Multiline);
            MatchCollection m = rx.Matches(script);
            if (m.Count != 1) throw new SetupException("The script has no line that sets $" + name + ". Use the Install-TrackViceAgent.ps1 of this version of TrackVice.");
            Match x = m[0];
            Group v = x.Groups[2];
            return script.Substring(0, v.Index) + literal + script.Substring(v.Index + v.Length);
        }

        public static string Fill(string template, ScriptValues v)
        {
            string s = template;
            s = Set(s, "Download", Quote(Checked("download link or path", v.Download)));
            s = Set(s, "Sha256", Quote(Checked("SHA-256", v.Sha256)));
            s = Set(s, "Upload", Quote(Checked("upload link or share path", v.Upload)));
            s = Set(s, "KeepHours", v.KeepHours.ToString(CultureInfo.InvariantCulture));
            s = Set(s, "MaxDays", v.MaxDays.ToString(CultureInfo.InvariantCulture));
            s = Set(s, "MaxAgeHours", v.MaxAgeHours.ToString(CultureInfo.InvariantCulture));
            s = Set(s, "Alert", Quote(Checked("alert link", v.Alert)));
            s = Set(s, "UpdateKey", Quote(Checked("update signature", v.UpdateKey)));
            s = Set(s, "UpdateLink", Quote(Checked("update link or path", v.UpdateLink)));
            return s;
        }

        public static string FileName(string customer)
        {
            StringBuilder b = new StringBuilder();
            foreach (char c in customer ?? "") if (char.IsLetterOrDigit(c) || c == '-' || c == '_') b.Append(c);
            return "Install-TrackViceAgent" + (b.Length > 0 ? "-" + b : "") + ".ps1";
        }
    }

    public sealed class DirectoryGroup
    {
        public string Id, Name;

        public override string ToString() { return Name; }
    }

    // Adds the filled script to Intune as a platform script and assigns it to a device group. The only step of the setup that changes Intune.
    public sealed class IntuneScripts
    {
        public const string ScriptScope = "https://graph.microsoft.com/DeviceManagementScripts.ReadWrite.All";
        public const string GroupScope = "https://graph.microsoft.com/GroupMember.Read.All";
        public const string ScriptsUrl = "https://graph.microsoft.com/beta/deviceManagement/deviceManagementScripts";
        public const string Description = "Installs the TrackVice agent during enrollment. It uploads the device's deployment progress to the trackvice storage container until 48 hours after the deployment is done, then removes itself.";

        readonly IWeb web;
        readonly Func<string> token;

        public IntuneScripts(IWeb web, Func<string> token)
        {
            this.web = web;
            this.token = token;
        }

        static SetupException Fail(WebReply r, string doing)
        {
            Dictionary<string, object> e = ImeJson.Get(r.Json, "error") as Dictionary<string, object>;
            string msg = GraphClient.Clean(Http.Str(e, "message"));
            string text;
            string known = r.Status == 401 ? null : SetupErrors.Graph(r.Status, Http.Str(e, "code"), msg, doing, doing.IndexOf("group", StringComparison.OrdinalIgnoreCase) >= 0 ? SetupErrors.GraphUse.Groups : SetupErrors.GraphUse.Scripts);
            if (known != null) return new SetupException(known, r.Status, Http.Str(e, "code"));
            if (r.Status == 401) text = "The Intune sign-in has expired. Sign in again.";
            else text = "Microsoft Graph could not " + doing + ".";
            if (!string.IsNullOrEmpty(msg)) text += " (" + msg + ")";
            else if (r.Status >= 400 && r.Status != 401 && r.Status != 403) text += " (HTTP " + r.Status + ")";
            return new SetupException(text, r.Status, Http.Str(e, "code"));
        }

        public static string SearchUrl(string text)
        {
            string t = (text ?? "").Replace("\"", "").Trim();
            return "https://graph.microsoft.com/v1.0/groups?$search=" + Uri.EscapeDataString("\"displayName:" + t + "\"") + "&$select=id,displayName&$orderby=displayName&$count=true&$top=25";
        }

        public List<DirectoryGroup> FindGroups(string text)
        {
            if ((text ?? "").Trim().Length == 0) throw new SetupException("Enter a part of the group's name.");
            WebCall c = WebCall.Json("GET", SearchUrl(text), token(), null);
            // $search needs this header.
            c.Headers["ConsistencyLevel"] = "eventual";
            WebReply r = web.Send(c);
            if (r.Status != 200) throw Fail(r, "search the groups");
            List<DirectoryGroup> l = new List<DirectoryGroup>();
            List<object> v = ImeJson.Get(r.Json, "value") as List<object>;
            if (v != null)
                foreach (object o in v)
                {
                    Dictionary<string, object> d = o as Dictionary<string, object>;
                    DirectoryGroup g = new DirectoryGroup();
                    g.Id = Http.Str(d, "id");
                    g.Name = Http.Str(d, "displayName") ?? g.Id;
                    if (!string.IsNullOrEmpty(g.Id)) l.Add(g);
                }
            return l;
        }

        public static Dictionary<string, object> ScriptBody(string displayName, string fileName, string content)
        {
            return ScriptBody(displayName, fileName, content, Description);
        }

        // description: ScriptNames.Description for the customer.
        public static Dictionary<string, object> ScriptBody(string displayName, string fileName, string content, string description)
        {
            return SetupJson.Obj(
                "@odata.type", "#microsoft.graph.deviceManagementScript",
                "displayName", displayName,
                "description", string.IsNullOrEmpty(description) ? Description : description,
                "scriptContent", Convert.ToBase64String(AgentScript.FileBytes(content)),
                "runAsAccount", "system",
                "enforceSignatureCheck", false,
                "runAs32Bit", false,
                "fileName", fileName);
        }

        // Returns the ID of the new platform script.
        public string Create(string displayName, string fileName, string content)
        {
            return Create(displayName, fileName, content, Description);
        }

        public string Create(string displayName, string fileName, string content, string description)
        {
            WebReply r = web.Send(WebCall.Json("POST", ScriptsUrl, token(), SetupJson.Write(ScriptBody(displayName, fileName, content, description))));
            if (r.Status != 201 && r.Status != 200) throw Fail(r, "add the platform script");
            string id = Http.Str(r.Json, "id");
            if (string.IsNullOrEmpty(id)) throw new SetupException("Intune did not return the ID of the new script.");
            return id;
        }

        public static Dictionary<string, object> AssignBody(string groupId)
        {
            return SetupJson.Obj("deviceManagementScriptAssignments", SetupJson.List(
                SetupJson.Obj("target", SetupJson.Obj("@odata.type", "#microsoft.graph.groupAssignmentTarget", "groupId", groupId))));
        }

        // One ID as one segment of a Graph address. EscapeDataString leaves "." and ".." as they are, which would move the
        // request up the path, and throws on half a surrogate pair: such a value is not an ID, so the call is refused.
        public static string Segment(string id)
        {
            // One rule for every Graph ID in a path (GraphLinks.Segment); a write stops instead of sending the placeholder.
            string s = GraphLinks.Segment(id);
            if (s == GraphLinks.NotAnId) throw new SetupException("Intune gave an ID TrackVice does not use in a link, so nothing was changed.");
            return s;
        }

        public void Assign(string scriptId, string groupId)
        {
            WebReply r = web.Send(WebCall.Json("POST", ScriptsUrl + "/" + Segment(scriptId) + "/assign", token(), SetupJson.Write(AssignBody(groupId))));
            if (r.Status != 204 && r.Status != 200) throw Fail(r, "assign the platform script");
        }
    }

    // What the guided setup chose and made, step by step. The window shows it; nothing in it is the account key.
    public sealed class NewCustomerRun
    {
        public string Customer = "", Tenant = "";
        public AzureSubscription Subscription;
        public string ResourceGroup = "", Region = Arm.DefaultRegion, AccountName = "";
        public bool NewGroup, NewAccount = true;
        public int RetentionDays = Retention.DefaultSessionDays;
        // The container trackvice-agent, for TrackVice versions. Add customer has no use for it in the customer's Azure.
        public bool AgentContainer = true;
        public AzureAccount Account;
        public bool StorageDone;
        // trackvice-history is in the account (false: no room for it, see Warnings), so agent/history.json may say on.
        public bool HistoryRule;
        public readonly List<string> Warnings = new List<string>();
        public AgentLinks Links;
        public int LinkDays = 365;
        public string ExePath = "", ExeSha256 = "";
        public long ExeSize;
        public bool DownloadChecked;
        public string Alert = "";
        public bool AlertTested;
        public int MaxAgeHours = 24;
        public string UpdateKey = "";
        public string ScriptPath = "";
        public string IntuneScriptId = "";
        public DirectoryGroup Group;
        // A share (UNC path) instead of Azure storage: no account and no links.
        public bool UseShare;
        public string Share = "";
        public bool ShareChecked;
        public string PublishedVersion = "";
        public readonly List<string> Done = new List<string>();

        public bool StorageReady
        {
            get { return StorageDone && Account != null; }
        }

        // Where the devices upload and the viewer reads: the share, or the viewer link of the account.
        public string UploadLocation
        {
            get { return UseShare ? Share : Links != null ? Links.Viewer : ""; }
        }

        // Where Publish agent update puts new versions.
        public string PublishLocation
        {
            get { return UseShare ? Share : Links != null ? Links.Publish : ""; }
        }

        public ShareCheck CheckShare(string path)
        {
            Share = ShareStorage.Normalize(path);
            ShareCheck r = ShareStorage.Check(Share);
            ShareChecked = r.Ok;
            if (r.Ok) Done.Add("Share " + Share + ": a test file was written, read back and deleted");
            return r;
        }

        // Copies TrackVice.exe and the signed version into the agent folder of the share. The key is the one of this PC and is made when there is none.
        public void UploadToShare(byte[] exe, string version, IUpdateKeyStore keys, DateTime nowUtc)
        {
            if (!ShareChecked) throw new SetupException("Check the share first.");
            if (string.IsNullOrEmpty(version)) throw new SetupException("The version of TrackVice.exe could not be read.");
            ExeSha256 = AgentUpdate.Sha256Hex(exe).ToUpperInvariant();
            ExeSize = exe.Length;
            bool created;
            using (RSACryptoServiceProvider key = UpdateKeys.LoadOrCreate(keys, out created))
            {
                UpdateKey = UpdateKeys.PublicKey(key);
                UpdateManifest m = ShareStorage.Publish(Share, exe, version, key, nowUtc);
                PublishedVersion = m.Version;
                if (created) Done.Add("A new update signature was made for this PC");
            }
            DownloadChecked = File.Exists(Path.Combine(Path.Combine(Share, ShareStorage.AgentFolder), ShareStorage.ExeName));
            Done.Add("TrackVice.exe and TrackVice " + PublishedVersion + " (signed) in " + ShareStorage.AgentDir(Share) + ", SHA-256 " + ExeSha256);
        }

        // Creates what is missing: the resource group, the account, both containers and the lifecycle rule.
        public void SetUpStorage(Arm arm, Action<string> progress)
        {
            if (Subscription == null) throw new SetupException("Pick a subscription.");
            if (NewAccount)
            {
                if (ResourceGroup.Trim().Length == 0) throw new SetupException("Pick or enter a resource group.");
                if (NewGroup)
                {
                    progress("Creating the resource group " + ResourceGroup + "...");
                    bool madeGroup = arm.CreateResourceGroup(Subscription.Id, ResourceGroup, Region);
                    Done.Add("Resource group " + ResourceGroup + (madeGroup ? " in " + Region : ", there already"));
                    NewGroup = false;
                }
            }
            if (NewAccount && Account == null)
            {
                progress("Creating the storage account " + AccountName + ". This takes up to a minute...");
                string problem = arm.NameProblemBeforeCreate(Subscription.Id, AccountName);
                if (problem != null) throw new SetupException(problem);
                Account = arm.CreateAccount(Subscription.Id, ResourceGroup, AccountName, Region);
                Done.Add("Storage account " + Account.Name + ": StorageV2, Standard_LRS, HTTPS only, TLS 1.2, no anonymous access");
            }
            else if (Account == null) throw new SetupException("Pick a storage account.");
            foreach (string c in AgentContainer ? new string[] { Arm.Sessions, Arm.AgentFiles } : new string[] { Arm.Sessions })
            {
                progress("Creating the container " + c + "...");
                bool made = arm.CreateContainer(Account, c);
                Done.Add("Container " + c + (made ? "" : ", there already"));
            }
            progress("Adding the lifecycle rule...");
            HistoryRule = arm.SetCleanup(Account, RetentionDays);
            StorageDone = true;
            Done.Add("Lifecycle rule " + Arm.RuleName + ": deletes " + Arm.Sessions + "/sessions/ and " + Arm.Sessions + "/logs/ after " + RetentionDays + " days");
            if (HistoryRule) Done.Add("Lifecycle rule " + Retention.HistoryRule + ": deletes " + Arm.Sessions + "/" + Retention.HistoryPrefix + " after " + Retention.HistoryDays + " days");
            else { Warnings.Add(Retention.FullText); Done.Add(Retention.FullText); }
        }

        // The account holds TrackVice's links already: they are signed again from its policies, and nothing is written to it.
        public bool LinksReused;
        public DateTime LinksMadeUtc;

        public void UseExisting(ExistingLinks found)
        {
            Links = found.Links;
            LinksReused = true;
            LinksMadeUtc = found.MadeUtc;
            Done.Add("Links valid until " + Links.ExpiresUtc.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + ", signed again from the access policies that were there. Nothing in Azure was changed");
        }

        public void MakeLinks(Arm arm, DateTime nowUtc)
        {
            if (Account == null) throw new SetupException("Set up the storage first.");
            string key = arm.Key(Account);
            string why = null;
            // Signed with stored access policies, so the links can be stopped later. Without them (the policies could not be
            // set) the links are signed as before and work until they expire.
            try { Links = arm.Web == null ? null : AgentLinks.MakeWithPolicies(arm.Web, Account, key, nowUtc, LinkDays, AgentContainer); }
            catch (SetupException ex) { Links = null; why = ex.Message; }
            if (Links == null) Links = AgentLinks.Make(Account, key, nowUtc, LinkDays);
            key = null;
            Done.Add("Links valid until " + Links.ExpiresUtc.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
                + (Links.Revocable ? ", signed with access policies, so they can be stopped" : ", signed without an access policy, so they cannot be stopped before then" + (why != null ? " (" + why + ")" : "")));
        }

        public void Upload(IWeb web, byte[] exe)
        {
            if (Links == null) throw new SetupException("Make the links first.");
            ExeSha256 = AgentUpdate.Sha256Hex(exe).ToUpperInvariant();
            ExeSize = exe.Length;
            BlobUpload.Put(web, Links.Publish, "TrackVice.exe", exe);
            DownloadChecked = BlobUpload.CanRead(web, Links.Download);
            Done.Add("TrackVice.exe in " + Arm.AgentFiles + ", SHA-256 " + ExeSha256);
        }

        public ScriptValues Values()
        {
            ScriptValues v = new ScriptValues();
            if (UseShare)
            {
                v.Download = ShareStorage.ExePath(Share);
                v.Upload = ShareStorage.Normalize(Share);
                if (UpdateKey.Trim().Length > 0) v.UpdateLink = v.Upload;
            }
            else if (Links != null)
            {
                v.Download = Links.Download;
                v.Upload = Links.Upload;
                if (UpdateKey.Trim().Length > 0) v.UpdateLink = Links.UpdateRead;
            }
            v.Sha256 = ExeSha256;
            v.Alert = Alert.Trim();
            v.MaxAgeHours = MaxAgeHours;
            v.UpdateKey = UpdateKey.Trim();
            return v;
        }

        public string Script()
        {
            return AgentScript.Fill(UseShare ? AgentScriptTemplate.Share : AgentScriptTemplate.Links, Values());
        }

        public void AddToIntune(IntuneScripts intune)
        {
            if (Group == null) throw new SetupException("Search for the device group and pick it.");
            string content = Script();
            if (IntuneScriptId.Length == 0)
            {
                IntuneScriptId = intune.Create(ScriptNames.Name(Customer), "Install-TrackViceAgent.ps1", content);
                Done.Add("Intune platform script " + ScriptNames.Name(Customer));
            }
            intune.Assign(IntuneScriptId, Group.Id);
            Done.Add("Assigned to the device group " + Group.Name);
        }
    }

    // Answers every request of the guided setup with made-up data, for the demo and for screenshots.
    public sealed class DemoSetupWeb : IWeb
    {
        public const string Sub = "4f6c2e1a-9b3d-4c7e-8a51-2d9f0b6e3c71";
        public readonly List<WebCall> Calls = new List<WebCall>();

        static string Jwt()
        {
            string p = Convert.ToBase64String(Encoding.UTF8.GetBytes("{\"upn\":\"admin@northwind.onmicrosoft.com\"}")).TrimEnd('=').Replace('+', '-').Replace('/', '_');
            return "eyJhbGciOiJub25lIn0." + p + ".demo";
        }

        static string Account(string name, string group)
        {
            return "{\"id\":\"/subscriptions/" + Sub + "/resourceGroups/" + group + "/providers/Microsoft.Storage/storageAccounts/" + name + "\",\"name\":\"" + name
                + "\",\"location\":\"westeurope\",\"kind\":\"StorageV2\",\"properties\":{\"provisioningState\":\"Succeeded\",\"primaryEndpoints\":{\"blob\":\"https://" + name + ".blob.core.windows.net/\"}}}";
        }

        public WebReply Send(WebCall c)
        {
            Calls.Add(c);
            string u = c.Url;
            if (u.Contains("/oauth2/v2.0/devicecode"))
                return new WebReply(200, "{\"device_code\":\"demo\",\"user_code\":\"CQ7D-4KPM\",\"verification_uri\":\"https://microsoft.com/devicelogin\",\"interval\":0,\"expires_in\":900}");
            if (u.Contains("/oauth2/v2.0/token"))
                return new WebReply(200, "{\"access_token\":\"" + Jwt() + "\",\"refresh_token\":\"demo\",\"expires_in\":3600}");
            if (u.StartsWith(Arm.Base + "/subscriptions?"))
                return new WebReply(200, "{\"value\":[{\"subscriptionId\":\"" + Sub + "\",\"displayName\":\"Northwind Production\",\"state\":\"Enabled\"},{\"subscriptionId\":\"8a2e5c19-3f7b-4d60-b1e4-7c9a0d2f5b38\",\"displayName\":\"Northwind Test\",\"state\":\"Enabled\"}]}");
            if (u.Contains("/resourcegroups?"))
                return new WebReply(200, "{\"value\":[{\"name\":\"rg-intune\",\"location\":\"westeurope\"},{\"name\":\"rg-monitoring\",\"location\":\"northeurope\"}]}");
            if (u.Contains("/resourcegroups/") && c.Method == "PUT") return new WebReply(201, "{}");
            if (u.Contains("/checkNameAvailability")) return new WebReply(200, "{\"nameAvailable\":true}");
            if (u.Contains("/providers/Microsoft.Storage/storageAccounts?"))
                return new WebReply(200, "{\"value\":[" + Account("northwindlogs", "rg-monitoring") + "]}");
            if (u.Contains("/blobServices/default/containers/")) return new WebReply(201, "{}");
            if (u.Contains("/managementPolicies/default")) return c.Method == "GET" ? new WebReply(404, "{}") : new WebReply(200, "{}");
            if (u.Contains("/listKeys"))
                return new WebReply(200, "{\"keys\":[{\"keyName\":\"key1\",\"permissions\":\"FULL\",\"value\":\"" + Convert.ToBase64String(Encoding.UTF8.GetBytes("made-up key for the TrackVice demo, not a real one")) + "\"}]}");
            Match m = Regex.Match(u, "/storageAccounts/([a-z0-9]+)\\?", RegexOptions.IgnoreCase);
            if (m.Success && (c.Method == "PUT" || c.Method == "GET")) return new WebReply(200, Account(m.Groups[1].Value, Regex.Match(u, "/resourceGroups/([^/]+)/").Groups[1].Value));
            if (u.Contains(".blob.core.windows.net/")) return new WebReply(c.Method == "PUT" ? 201 : 200, "");
            if (u.Contains("graph.microsoft.com/v1.0/groups"))
                return new WebReply(200, "{\"value\":[{\"id\":\"b3d1f6a2-5c8e-4e09-9a7b-1f2c3d4e5f60\",\"displayName\":\"Autopilot devices\"},{\"id\":\"c7e2a9b4-1d3f-4a68-8b5c-6e0f1a2b3c4d\",\"displayName\":\"Autopilot test devices\"}]}");
            if (u.EndsWith("/assign")) return new WebReply(204, "");
            if (u.StartsWith(IntuneScripts.ScriptsUrl)) return new WebReply(201, "{\"id\":\"5e9b1c3d-7a2f-4b86-9d0e-3f4a5b6c7d8e\"}");
            return new WebReply(404, "{\"error\":{\"code\":\"NotFound\",\"message\":\"The demo has no answer for this.\"}}");
        }
    }
}
