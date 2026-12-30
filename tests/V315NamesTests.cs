// 3.1.5, the new names: Update the agents (was Publish agent update), Update signature (was Update key), Another place
// (was Another link or folder), Agent in a task sequence (was Add the agent to a task sequence and Task sequence agent)
// and Add without the guide (was Add by hand). No old name is left in a text a person reads, Ctrl+K still finds the
// renamed entries by the old words, and the docs use the new names outside their history sections.
namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Text;

    public static class V315NamesTests
    {
        public static void Run()
        {
            Scanner();
            SourceTexts();
            NewTexts();
            Palette();
            Docs();
            History();
        }

        // ---------- the texts in src/ ----------

        // The string literals of a C# file, without its comments. A verbatim string may run over several lines; each line
        // of it is one text. Escapes stay as they are written (\u2026 is not turned into the character).
        public static List<string> Literals(string source)
        {
            List<string> found = new List<string>();
            StringBuilder cur = new StringBuilder();
            int i = 0, n = source.Length;
            // 0 code, 1 string, 2 verbatim string, 3 line comment, 4 block comment, 5 char
            int state = 0;
            while (i < n)
            {
                char c = source[i];
                char next = i + 1 < n ? source[i + 1] : '\0';
                if (state == 0)
                {
                    if (c == '/' && next == '/') { state = 3; i += 2; continue; }
                    if (c == '/' && next == '*') { state = 4; i += 2; continue; }
                    if (c == '@' && next == '"') { state = 2; cur.Length = 0; i += 2; continue; }
                    if (c == '"') { state = 1; cur.Length = 0; i++; continue; }
                    if (c == '\'') { state = 5; i++; continue; }
                    i++;
                }
                else if (state == 1)
                {
                    if (c == '\\' && i + 1 < n) { cur.Append(c).Append(next); i += 2; continue; }
                    if (c == '"' || c == '\n') { found.Add(cur.ToString()); state = 0; i++; continue; }
                    cur.Append(c);
                    i++;
                }
                else if (state == 2)
                {
                    if (c == '"' && next == '"') { cur.Append('"'); i += 2; continue; }
                    if (c == '"') { found.Add(cur.ToString()); state = 0; i++; continue; }
                    if (c == '\n') { found.Add(cur.ToString()); cur.Length = 0; i++; continue; }
                    if (c != '\r') cur.Append(c);
                    i++;
                }
                else if (state == 3)
                {
                    if (c == '\n') state = 0;
                    i++;
                }
                else if (state == 4)
                {
                    if (c == '*' && next == '/') { state = 0; i += 2; continue; }
                    i++;
                }
                else
                {
                    if (c == '\\' && i + 1 < n) { i += 2; continue; }
                    if (c == '\'' || c == '\n') state = 0;
                    i++;
                }
            }
            return found;
        }

        static void Scanner()
        {
            List<string> l = Literals("a = \"one\"; // \"not this\"\nb = @\"two \"\"x\"\"\nthree\"; /* \"nor this\" */ c = '\"'; d = \"fo\\\"ur\";");
            T.Eq(4, l.Count, "scanner: four texts, none from a comment");
            T.Eq("one", l[0], "scanner: a string");
            T.Eq("two \"x\"", l[1], "scanner: the first line of a verbatim string");
            T.Eq("three", l[2], "scanner: its second line");
            T.Eq("fo\\\"ur", l[3], "scanner: an escaped quote stays inside");
        }

        // The names a person saw before 3.1.5. None of them is left in a text of src/.
        static readonly string[] OldNames =
        {
            "Publish agent update", "Publish\u2026", "Publish\\u2026", "Publish...", "What does Publish do",
            "Update key", "update key", "Signing key", "signing key", "Create key",
            "Another link or folder", "Task sequence agent", "task sequence agent", "Add the agent to a task sequence", "Add to a task sequence",
            "Add by hand",
        };

        // The hidden search words of Ctrl+K: the old words stay there on purpose, so habits keep working.
        static bool IsSearchWords(string text)
        {
            return text == TsAgentWords.Keywords
                || text == "publish agent update update key signing key signature links"
                || text == "publish version agent update the agents"
                || text == " hosted storage your storage publish agent update update key"
                || text == "import export json list tenant connection manage customers add without the guide add by hand"
                || text == "check health status setup verify expire links script assigned version published";
        }

        // A value a program reads, not a person: one word such as "publish", "publish-banner", "agent-publish" or
        // "published", a field of a signed file, a command-line flag, a policy name in a link.
        static bool IsValue(string text)
        {
            if (text.IndexOf(' ') < 0 && text.IndexOf('\\') < 0) return true;
            return text.IndexOf("published=", StringComparison.Ordinal) >= 0
                || text.IndexOf("/publish-agent", StringComparison.Ordinal) >= 0 && text.IndexOf("publish", StringComparison.OrdinalIgnoreCase) == text.LastIndexOf("publish", StringComparison.OrdinalIgnoreCase)
                || text == "TrackVice agent update key";
        }

        // "publish" where it is not Update the agents: the live view page and its settings file, a release on GitHub, the
        // publisher of a file, the description a script got in Intune, the words the advice of a finding may start with.
        static bool OtherPublish(string file, string text)
        {
            if (file.IndexOf("LiveView", StringComparison.Ordinal) >= 0) return true;
            if (file == "ScriptNames.cs" || file == "DetailText.cs" || file == "ReceiverStore.cs") return true;
            string low = text.ToLowerInvariant();
            if (low.IndexOf("publisher", StringComparison.Ordinal) >= 0 && low.Replace("publisher", "").IndexOf("publish", StringComparison.Ordinal) < 0) return true;
            if (low.IndexOf("release", StringComparison.Ordinal) >= 0) return true;
            if (low.IndexOf("live view", StringComparison.Ordinal) >= 0 || low.IndexOf("the page", StringComparison.Ordinal) >= 0 || low.IndexOf("settings published", StringComparison.Ordinal) >= 0) return true;
            // In the install scripts: the field "published" of agent/latest.json.
            if (file == "AgentScriptTemplate.cs" && (low.IndexOf("$published", StringComparison.Ordinal) >= 0 || low.IndexOf("published time", StringComparison.Ordinal) >= 0 || low.IndexOf("\"published\"", StringComparison.Ordinal) >= 0)) return true;
            return false;
        }

        // What is wrong with one text of one file, or null.
        public static string Problem(string file, string text)
        {
            if (IsSearchWords(text)) return null;
            if (text == "Publish") return "the button Publish";
            if (IsValue(text)) return null;
            foreach (string old in OldNames)
                if (text.IndexOf(old, StringComparison.Ordinal) >= 0) return "\"" + old + "\"";
            if (text.IndexOf("publish", StringComparison.OrdinalIgnoreCase) >= 0 && !OtherPublish(file, text)) return "the word publish";
            return null;
        }

        static void SourceTexts()
        {
            // The check itself: it finds each old name, and lets pass what it should.
            T.Eq("\"Publish agent update\"", Problem("X.cs", "Open Publish agent update and get access."), "check: Publish agent update is found");
            T.Eq("the button Publish", Problem("X.cs", "Publish"), "check: a button Publish is found");
            T.Eq("\"Publish\\u2026\"", Problem("X.cs", "Publish\\u2026"), "check: Publish with an ellipsis is found");
            T.Eq("the word publish", Problem("X.cs", "Nothing is published yet."), "check: published for the action is found");
            T.Eq("the word publish", Problem("X.cs", "TrackVice never publishes an older version."), "check: publishes is found");
            T.Eq("\"update key\"", Problem("X.cs", "This PC has no update key."), "check: update key is found");
            T.Eq("\"Update key\"", Problem("X.cs", "Update key"), "check: Update key is found");
            T.Eq("\"Another link or folder\"", Problem("X.cs", "Another link or folder"), "check: Another link or folder is found");
            T.Eq("\"Task sequence agent\"", Problem("X.cs", "Task sequence agent\\u2026"), "check: Task sequence agent is found");
            T.Eq("\"Add the agent to a task sequence\"", Problem("X.cs", "Add the agent to a task sequence"), "check: Add the agent to a task sequence is found");
            T.Eq("\"Add by hand\"", Problem("X.cs", "Add by hand only saves the details."), "check: Add by hand is found");
            T.Check(Problem("X.cs", "publish-banner") == null && Problem("X.cs", "agent-publish") == null && Problem("X.cs", "published") == null, "check: a value a program reads passes");
            T.Check(Problem("X.cs", "/publish-agent /to <location> [/exe <path>]") == null, "check: the command-line flag passes");
            T.Check(Problem("X.cs", "Give where to publish: /publish-agent /to <link>") != null, "check: a sentence with the flag does not pass by the flag");
            T.Check(Problem("X.cs", "No release has been published yet.") == null, "check: a release on GitHub passes");
            T.Check(Problem("X.cs", "allow TrackVice.exe by its publisher or file hash") == null, "check: the publisher of a file passes");
            T.Check(Problem("Ui.LiveViewCustomer.cs", "Publishing the page...") == null && Problem("SetupCheck.cs", "Replace publishes the page with a new page link") == null, "check: the live view page passes");
            T.Check(Problem("X.cs", "I add the steps by hand") == null && Problem("X.cs", "Or make the link by hand") == null, "check: by hand in a sentence is not the old button");
            T.Check(Problem("X.cs", TsAgentWords.Keywords) == null, "check: hidden search words pass");

            List<string> bad = new List<string>();
            int files = 0, texts = 0;
            foreach (string path in Directory.GetFiles("src", "*.cs"))
            {
                files++;
                string file = Path.GetFileName(path);
                foreach (string text in Literals(File.ReadAllText(path)))
                {
                    texts++;
                    string p = Problem(file, text);
                    if (p != null) bad.Add(file + ": " + p + " in \"" + (text.Length > 90 ? text.Substring(0, 90) : text) + "\"");
                }
            }
            T.Check(files > 200 && texts > 20000, "src: the files were read (" + files + " files, " + texts + " texts)");
            T.Check(bad.Count == 0, "src: no old name in a text a person reads" + (bad.Count == 0 ? "" : " (" + bad.Count + "): " + string.Join(" | ", bad.GetRange(0, Math.Min(bad.Count, 6)).ToArray())));

            // The install scripts are read by a person too.
            foreach (string script in new string[] { "Install-TrackViceAgent.ps1", "Install-TrackViceAgent-Links.ps1", "Install-TrackViceAgent-Share.ps1", "New-TrackViceCustomer.ps1" })
            {
                string s = File.ReadAllText(Path.Combine("agent", script));
                T.Check(s.IndexOf("Publish agent update", StringComparison.Ordinal) < 0 && s.IndexOf("update key", StringComparison.OrdinalIgnoreCase) < 0 && s.IndexOf("Publish TrackVice", StringComparison.Ordinal) < 0, script + ": the new names");
                if (script != "Install-TrackViceAgent.ps1") T.Check(s.IndexOf("$UpdateKey", StringComparison.Ordinal) >= 0, script + ": the variable $UpdateKey keeps its name");
            }
        }

        static string Src(string file)
        {
            return File.ReadAllText(Path.Combine("src", file));
        }

        // The new names, where they are.
        static void NewTexts()
        {
            // 1. Update the agents.
            string window = Src("Ui.Publish.cs");
            T.Check(window.Contains(": base(\"Update the agents\", t)"), "window: its title is Update the agents");
            T.Check(window.Contains("SmallButton(\"Update the agents\", delegate { Run(true); })"), "window: its button");
            T.Check(Src("Ui.V3Customers.cs").Contains("Menus.Add(menu, \"Update the agents\\u2026\""), "card: More has Update the agents…");
            T.Check(Src("DeviceSides.cs").Contains("new DeviceMenuEntry(Publish, \"Update the agents\u2026\")"), "classic: the Customers menu has Update the agents…");
            T.Check(Src("Ui.AgentBehind.cs").Contains("PublishButton.Text = \"Update\\u2026\";"), "bar: the short button Update…");
            T.Check(Src("SetupCheck.cs").Contains("\"Update\\u2026\", DoPublish)"), "Check my setup: the short button Update…");
            T.Eq("TrackVice 3.1.5 is there for the devices. New devices get it now; installed agents update within 30 minutes during a deployment, otherwise within 6 hours.", PublishBanner.Done("3.1.5"), "bar: after it ran");
            T.Eq("TrackVice 3.1.5 is there for the devices in 2 places: contoso/trackvice-agent, \\\\fs01\\TrackVice. Installed agents update within 30 minutes during a deployment, otherwise within 6 hours.",
                UpdateLocations.Done("3.1.5", new string[] { "contoso/trackvice-agent", "\\\\fs01\\TrackVice" }), "bar: after it ran, with the places");
            T.Eq("What does Update the agents do?", PublishBanner.ExplainTitle, "explanation: its title");
            SettingDef agents = Setting("agentupdate");
            T.Eq("Update the agents", agents != null ? agents.Title : null, "settings: the row is Update the agents");

            // 2. Update signature.
            T.Check(window.Contains("new SettingRow(Glyphs.Shield, \"Update signature\", \"\", bKey)"), "window: the row Update signature");
            T.Check(window.Contains("\"Made on this PC; it signs the TrackVice versions the devices accept."), "window: what the update signature is");
            T.Check(Src("SetupWizard.cs").Contains("\"Update signature\", \"Made on this PC. It signs the TrackVice versions the devices accept.\""), "guide: the note Update signature");
            T.Check(Src("Ui.SetupCheck.cs").Contains(", signed by this PC.\""), "Check my setup: signed by this PC stays plain");
            T.Check(Src("AgentUpdate.cs").Contains("Encoding.UTF8.GetBytes(\"TrackVice agent update key\")"), "kept: the value the key file is encrypted with");
            T.Check(Src("LocalData.cs").Contains("\"agent-update-key.bin\""), "kept: the file name");

            // 3. Another place.
            T.Check(window.Contains("new SettingRow(Glyphs2.Folder, \"Another place\","), "window: the row Another place");
            T.Check(window.Contains("or turn Another place off."), "window: the sentence names it");

            // 4. Agent in a task sequence, one name.
            T.Eq("Agent in a task sequence", TsAgentWords.Title, "task sequence: the name");
            T.Eq("Agent in a task sequence\u2026", TsAgentWords.Menu, "task sequence: in a menu");
            string ts = Src("Ui.TsAgentSetup.cs");
            T.Check(ts.Contains(": base(\"Agent in a task sequence\", t, null, isDemo)") && ts.Contains("new SectionTitle(\"Agent in a task sequence\")"), "task sequence: the window title and its heading");
            T.Check(ts.Contains("\"Update the package\""), "task sequence: Update the package keeps its name");
            T.Check(Src("DeviceSides.cs").Contains("new DeviceMenuEntry(TsAgent, \"Agent in a task sequence\u2026\")"), "task sequence: the classic menu");
            T.Check(Src("Ui.SetupWizard.cs").Contains("Menus.Add(m, \"Agent in a task sequence\u2026\""), "task sequence: Advanced in the guide");

            // 5. Add without the guide.
            string manage = Src("Ui.Customers.cs");
            T.Check(manage.Contains("SmallButton(\"Add without the guide\", delegate { Edit(null); })"), "Manage customers: the button");
            T.Check(manage.Contains("Add without the guide only saves the details."), "Manage customers: the sentence names it");

            // 6. Customer code keeps its name.
            T.Check(Src("Ui.V3Customers.cs").Contains("\"Customer code\\u2026\""), "kept: Customer code");

            // Two other things said Update where Update the agents is: each says what it updates.
            T.Eq("Update the package", TsPackageCheck.CardLink, "card: the link of an older package says what it updates");
            T.Check(Src("SetupCheck.cs").Contains("\"Update the page\", DoPage)"), "live view check: the page button says what it updates");
            T.Check(Src("SetupCheck.cs").Contains("\"Update the agents\u2026\", SetupCheck.DoPublish)"), "live view check: the agents button says what it updates");

            // What a program reads did not change.
            T.Eq("agent-publish", AgentAccess.Publish, "kept: the name of the access policy");
            T.Check(Src("Program.cs").Contains("case \"publish-agent\": publish = true; break;"), "kept: the flag /publish-agent");
            T.Check(Src("Ui.MainForm.cs").Contains("start.Page == \"publish\" || start.Page == \"publish-none\" || start.Page == \"publish-link\""), "kept: the picture pages");
            T.Check(window.Contains("public const string MdmPref = \"AgentMdmPack\";"), "kept: the name of a setting");
        }

        static SettingDef Setting(string id)
        {
            foreach (SettingDef d in SettingsCatalog.All) if (d.Id == id) return d;
            return null;
        }

        // ---------- Ctrl+K ----------

        static bool Finds(string query, string id)
        {
            foreach (SettingDef d in SettingsCatalog.Search(query)) if (d.Id == id) return true;
            return false;
        }

        static void Palette()
        {
            // The settings rows, which Ctrl+K searches by name, description and hidden words.
            foreach (string q in new string[] { "publish", "publish agent update", "update key", "signing key", "Publish Agent Update" })
                T.Check(Finds(q, "agentupdate"), "Ctrl+K: \"" + q + "\" still finds Update the agents");
            foreach (string q in new string[] { "update the agents", "update agents", "update signature", "signature" })
                T.Check(Finds(q, "agentupdate"), "Ctrl+K: \"" + q + "\" finds Update the agents");
            List<SettingDef> first = SettingsCatalog.Search("update the agents");
            T.Check(first.Count > 0 && first[0].Id == "agentupdate", "Ctrl+K: Update the agents is first for its name");
            T.Check(Finds("add by hand", "customers"), "Ctrl+K: \"add by hand\" still finds the customers");
            T.Check(Finds("add without the guide", "customers"), "Ctrl+K: \"add without the guide\" finds the customers");
            T.Check(Finds("publish", "publish"), "Ctrl+K: \"publish\" still finds TrackVice for the devices in Hosted storage");
            SettingDef agents = Setting("agentupdate");
            T.Check(agents != null && agents.Title.IndexOf("ublish", StringComparison.Ordinal) < 0 && (agents.Summary ?? "").IndexOf("ublish", StringComparison.Ordinal) < 0 && (agents.More ?? "").IndexOf("ublish", StringComparison.Ordinal) < 0,
                "Ctrl+K: the old word is only a hidden search word of the row");

            // The task sequence window: one entry, found by both names it had.
            CommandEntry e = new CommandEntry();
            e.Group = CommandGroups.Pages;
            e.Title = TsAgentWords.Title;
            e.Keywords = TsAgentWords.Keywords;
            foreach (string q in new string[] { "task sequence agent", "add the agent to a task sequence", "update the sccm package", "agent in a task sequence", "agent" })
                T.Check(CommandSearch.Score(q, e) >= 0, "Ctrl+K: \"" + q + "\" finds Agent in a task sequence");
            T.Check(CommandSearch.Score("publish", e) < 0, "Ctrl+K: publish does not find the task sequence window");

            // The page Agents and updates of Settings, as the palette lists it.
            string palette = Src("Ui.CommandPalette.cs");
            T.Check(palette.Contains("(id == SettingsCatalog.Storage ? \" hosted storage your storage publish agent update update key\" : \"\")"), "Ctrl+K: the page Agents and updates is found by the old words");
            CommandEntry page = new CommandEntry();
            page.Group = CommandGroups.Pages;
            SettingPage sp = SettingsCatalog.Page(SettingsCatalog.Storage);
            page.Title = sp.Title;
            page.Keywords = "settings " + sp.Summary + " hosted storage your storage publish agent update update key";
            foreach (string q in new string[] { "publish", "update key", "update the agents" })
                T.Check(CommandSearch.Score(q, page) >= 0, "Ctrl+K: \"" + q + "\" finds the page Agents and updates");
            T.Check(palette.Contains("Entry(CommandGroups.Pages, TsAgentWords.Title, \"For \" + tsFor, TsAgentWords.Keywords,"), "Ctrl+K: the task sequence entry has the hidden words");
        }

        // ---------- the docs ----------

        static readonly string[] OldInDocs =
        {
            "Publish agent update", "**Publish**", "**Publish\u2026**", "**Publish...**", "What does Publish do", "pdate key", "igning key", "Create key",
            "Another link or folder", "Task sequence agent\u2026", "Task sequence agent...", "Add the agent to a task sequence", "Add by hand",
            "Publish banner", "Publish button", "(publish here)", "Not published", "Cannot publish from this PC",
        };

        static string Between(string text, string from, string to)
        {
            int a = text.IndexOf(from, StringComparison.Ordinal);
            if (a < 0) return "";
            int b = to == null ? -1 : text.IndexOf(to, a + from.Length, StringComparison.Ordinal);
            return b < 0 ? text.Substring(a) : text.Substring(a, b - a);
        }

        static void NoOld(string name, string text)
        {
            List<string> bad = new List<string>();
            foreach (string old in OldInDocs) if (text.IndexOf(old, StringComparison.Ordinal) >= 0) bad.Add(old);
            T.Check(text.Length > 200, name + ": read");
            T.Check(bad.Count == 0, name + ": no old name" + (bad.Count == 0 ? "" : ": " + string.Join(", ", bad.ToArray())));
        }

        static void Docs()
        {
            foreach (string doc in new string[] { "AGENT.md", "AGENT-START.md", "FEATURES.md", "README.md", "LIVE.md", "PRIVACY.md", "QUICKSTART.md", "REFERENCE.md", "RELEASE.md", "TESTING.md", "TROUBLESHOOTING.md", "WITHOUT-AZURE.md" })
                NoOld("docs/" + doc, File.ReadAllText(Path.Combine("docs", doc)));
            NoOld("SECURITY.md", File.ReadAllText("SECURITY.md"));
            NoOld("ROADMAP.md", File.ReadAllText("ROADMAP.md"));

            // The README is the front page since 3.1.5: no old name anywhere in it. What it held is in docs/FEATURES.md (checked
            // above) and, for What's new, in docs/HISTORY.md: there the lines of 3.1.5 use the new names (New names tells the old ones).
            NoOld("README.md", File.ReadAllText("README.md"));
            string history = File.ReadAllText(Path.Combine("docs", "HISTORY.md")).Replace("\r\n", "\n");
            string news = Between(history, "## What's new in 3.1", "## What's new in 3.0");
            StringBuilder mine = new StringBuilder();
            string names = "";
            foreach (string line in news.Split('\n'))
            {
                if (line.StartsWith("- **3.1.5: New names.**", StringComparison.Ordinal)) names = line;
                else if (line.StartsWith("- **3.1.5", StringComparison.Ordinal)) mine.Append(line).Append('\n');
            }
            T.Check(mine.Length > 200 && mine.ToString().IndexOf("ublish", StringComparison.Ordinal) < 0, "HISTORY.md: the 3.1.5 lines use the new names");
            T.Check(mine.ToString().Contains("**Update\u2026**"), "HISTORY.md: the bar offers Update…");
            foreach (string s in new string[] { "Publish agent update", "**Update the agents**", "**Update signature**", "**Another place**", "**Agent in a task sequence\u2026**", "**Add without the guide**" })
                T.Check(names.Contains(s), "HISTORY.md: New names has " + s);

            // The changelog of 3.1.5: the group New names lists old and new, the other lines use the new names.
            string log = File.ReadAllText("CHANGELOG.md");
            string section = Between(log, "## TrackVice 3.1.5", "## TrackVice 3.1.4");
            string group = Between(section, "**New names**", "**Task sequences (Watch)**");
            T.Check(group.Length > 300, "changelog: 3.1.5 has the group New names");
            foreach (string s in new string[] { "**Publish agent update**", "**Update the agents**", "**Update\u2026**", "**Update key**", "**Update signature**", "**Another link or folder**", "**Another place**",
                "**Add the agent to a task sequence**", "**Task sequence agent\u2026**", "**Agent in a task sequence\u2026**", "**Update the package**", "**Add by hand**", "**Add without the guide**", "is there for the devices" })
                T.Check(group.Contains(s), "changelog: New names has " + s);
            string rest = section.Replace(group, "");
            NoOld("changelog 3.1.5 outside New names", rest);
            T.Check(rest.IndexOf("ublish", StringComparison.Ordinal) < 0, "changelog: the other 3.1.5 lines do not say publish");
            T.Check(rest.Contains("with **Update\u2026** and **Later**"), "changelog: the bar has Update…");

            // The new names are where a reader looks for them.
            string agent = File.ReadAllText(Path.Combine("docs", "AGENT.md"));
            foreach (string s in new string[] { "**Update the agents**", "### What does Update the agents do?", "update signature", "**Another place**", "**Agent in a task sequence**", "**More > Agent in a task sequence\u2026**", "**Create signature**",
                "Update the agents puts the new TrackVice in the customer's storage or share; the devices fetch it from there." })
                T.Check(agent.Contains(s), "AGENT.md has " + s);
            string quick = File.ReadAllText(Path.Combine("docs", "QUICKSTART.md"));
            T.Check(quick.Contains("**Update\u2026** opens Update the agents"), "QUICKSTART.md: the bar");
            T.Check(File.ReadAllText(Path.Combine("docs", "REFERENCE.md")).Contains("**Add without the guide**"), "REFERENCE.md: Add without the guide");
            T.Check(File.ReadAllText(Path.Combine("docs", "TROUBLESHOOTING.md")).Contains("**More > Agent in a task sequence\u2026**"), "TROUBLESHOOTING.md: the task sequence window");

            // A renamed heading keeps the anchor it had, and the lists of contents use the new one.
            T.Check(agent.Contains("<a id=\"what-does-publish-do\"></a>") && agent.Contains("(#what-does-update-the-agents-do)"), "AGENT.md: the old anchor of What does Publish do? still works");
            string liveDoc = File.ReadAllText(Path.Combine("docs", "LIVE.md"));
            T.Check(liveDoc.Contains("<a id=\"publish-agent-update\"></a>") && liveDoc.Contains("(#update-the-agents)") && liveDoc.Contains("\n## Update the agents\n"), "LIVE.md: the old anchor of Publish agent update still works");

            // What a person types or sees as a file keeps its name.
            T.Check(agent.Contains("/publish-agent /to") && agent.Contains("`agent-publish`") && agent.Contains("agent-update-key.bin") && agent.Contains("images/trackvice-publish.png"), "AGENT.md: the flag, the policy, the file and the picture keep their names");
            T.Check(File.ReadAllText(Path.Combine("docs", "RELEASE.md")).Contains("--page publish --shot"), "RELEASE.md: the picture page keeps its name");
        }

        // History keeps the names of its time.
        static void History()
        {
            string log = File.ReadAllText("CHANGELOG.md");
            string older = Between(log, "## TrackVice 3.1.4", null);
            T.Check(older.Contains("**Task sequence agent\u2026**") && older.Contains("**Publish agent update\u2026**") && older.Contains("Publish agent update"), "changelog: the sections before 3.1.5 keep the old names");
            // The What's new of each version moved from the README to docs/HISTORY.md in 3.1.5.
            string history = File.ReadAllText(Path.Combine("docs", "HISTORY.md")).Replace("\r\n", "\n");
            string news = Between(history, "## What's new in 3.1", "## What's new in 3.0");
            T.Check(news.Contains("**3.1.4: The task sequence package where you look.** In the new layout, **More** on a customer card has **Task sequence agent\u2026**"), "HISTORY.md: the 3.1.4 line keeps its name");
            T.Check(Between(history, "## What's new in 3.0", "## Earlier versions").Contains("Publish agent update"), "HISTORY.md: What's new in 3.0 keeps its names");
            T.Check(Between(history, "## Earlier versions", "## Actions after an update").Length > 2000 && Between(history, "## Earlier versions", "## Actions after an update").IndexOf("Update the agents", StringComparison.Ordinal) < 0, "HISTORY.md: the earlier versions do not get the new name");
        }
    }
}
