namespace TrackVice.Tests
{
    using System;
    using System.IO;
    using System.Text.RegularExpressions;

    public static class V30SettingsTests
    {
        public static void Run()
        {
            State();
            Embedded();
            Classic();
            Counts();
        }

        static string Src(string name)
        {
            return File.ReadAllText("src/" + name);
        }

        static void State()
        {
            string page, setting;
            SettingsPageState.Parse("page=appearance;setting=timerange", out page, out setting);
            T.Eq("appearance", page, "state page");
            T.Eq("timerange", setting, "state setting");
            T.Eq("page=appearance;setting=timerange", SettingsPageState.Make(page, setting), "state round trip");
            T.Eq("page=appearance", SettingsPageState.Make("appearance", null), "page only");
            T.Eq("page=appearance;setting=layout", SettingsPageState.Make(null, "layout"), "setting only gives its page");
            foreach (SettingPage p in SettingsCatalog.Pages)
            {
                SettingsPageState.Parse(SettingsPageState.Make(p.Id, null), out page, out setting);
                T.Eq(p.Id, page, "round trip of " + p.Id);
                T.Check(setting == null, "no setting for " + p.Id);
            }
            foreach (SettingDef d in SettingsCatalog.All)
            {
                SettingsPageState.Parse(SettingsPageState.Make(d.Page, d.Id), out page, out setting);
                T.Check(page == d.Page && setting == d.Id, "round trip of setting " + d.Id);
            }
            string[] bad = { null, "", "x", "page", "page=", "page=nope", ";;;", "setting=nope", "page=nope;setting=nope", "=appearance" };
            foreach (string b in bad)
            {
                SettingsPageState.Parse(b, out page, out setting);
                T.Eq(SettingsCatalog.General, page, "bad state '" + b + "' is General");
                T.Check(setting == null, "bad state '" + b + "' has no setting");
            }
            SettingsPageState.Parse("PAGE=Appearance;Setting=Layout", out page, out setting);
            T.Check(page == "appearance" && setting == "layout", "state ignores case");
            SettingsPageState.Parse("page=general;setting=layout", out page, out setting);
            T.Check(page == "appearance" && setting == "layout", "a setting wins over a page that does not hold it");
            SettingsPageState.Parse("page=appearance;setting=nope", out page, out setting);
            T.Check(page == "appearance" && setting == null, "unknown setting keeps the page");
            T.Eq(null, SettingsPageState.Make("nope", null), "unknown page has no state");
            T.Eq("page=appearance", SettingsPageState.FromSelect("appearance"), "--select a subject");
            T.Eq("page=appearance;setting=timerange", SettingsPageState.FromSelect("timerange"), "--select a setting");
            T.Eq(null, SettingsPageState.FromSelect("zzz"), "--select nothing known");
            T.Eq(null, SettingsPageState.FromSelect(null), "--select null");
        }

        static void Embedded()
        {
            string page = Src("Ui.V3Settings.cs");
            string dlg = Src("Ui.Settings.cs");
            string pages = Src("Ui.Pages.cs");
            T.Check(page.Contains("class V3SettingsPage : ShellPage"), "the page is a ShellPage");
            T.Check(page.Contains("Id { get { return ShellPages.Settings; } }"), "the page id is settings");
            T.Check(Regex.IsMatch(page, @"public override void Activate\(.*?new SettingsDialog\(", RegexOptions.Singleline), "Activate makes a new SettingsDialog");
            T.Eq(1, Regex.Matches(page, @"new SettingsDialog\(").Count, "one place makes the dialog");
            T.Check(page.Contains("d.EmbedIn(this)"), "the dialog is embedded in the page");
            T.Check(page.Contains("d.EndEmbedded()"), "leaving ends the embedded dialog");
            int end = page.IndexOf("d.EndEmbedded()", StringComparison.Ordinal);
            int aft = page.IndexOf("after(d)", end, StringComparison.Ordinal);
            int disp = page.IndexOf("d.Dispose()", end, StringComparison.Ordinal);
            T.Check(end > 0 && aft > end && disp > aft, "EndEmbedded, then AfterSettings, then Dispose");
            T.Check(Regex.IsMatch(page, @"public override void Deactivate\(\)\s*\{\s*Safe\.Run\(delegate \{ EndDialog\(\); \}\);"), "Deactivate ends the dialog");
            T.Check(page.Contains("dialog = null;") && page.Contains("SettingsDialog d = dialog;\n            if (d == null) return;"), "ending twice is safe");
            T.Check(!page.Contains(".Close()"), "the page never calls Close on the dialog");
            T.Check(!Regex.IsMatch(page, @"\bClose\(\)") || page.Contains("Close(); return;"), "Close is only the window's, after a restart");
            T.Check(page.Contains("d.LeaveRequested += OnLeaveRequested") && page.Contains("d.LeaveRequested -= OnLeaveRequested"), "LeaveRequested is joined and left");
            T.Check(page.Contains("d.PageShown += OnPageShown") && page.Contains("d.PageShown -= OnPageShown"), "PageShown is joined and left");
            T.Check(page.Contains("RestartRequested") && page.Contains("if (after != null) after(d);"), "Restart as administrator goes through AfterSettings");
            T.Check(page.Contains("d.ClearSearch()"), "Esc clears the search");
            T.Check(page.Contains("Shot(ShotRequest r)") && page.Contains("RememberPage = false"), "Shot does not save the subject");
            T.Check(!page.Contains("Stores.Open") && !page.Contains(".List(") && !page.Contains("WebRequest") && !page.Contains("HttpClient"), "the page reads nothing remote");
            T.Check(!page.Contains("CustomerUi.Book.Current ="), "the page never changes the customer in use");
            T.Check(!page.Contains("SetLayout("), "the page never switches the layout");
            T.Check(page.Contains("UsesTimeRange") == false && page.Contains("UsesSnapshot") == false && page.Contains("UsesCustomerFilter") == false, "no range, customer or snapshot");
            T.Check(page.Contains("SettingsPageState.Make(") && page.Contains("SettingsPageState.Parse("), "state goes through SettingsPageState");
            // Esc in the form: embedded it asks the page, it does not close.
            T.Check(Regex.IsMatch(pages, @"if \(embedded\) RaiseLeaveRequested\(\);\s*else Close\(\);"), "Esc while embedded raises LeaveRequested");
            // The new dialog code that changes the look is behind Embedded.
            T.Check(dlg.Contains("if (Embedded) Draw.Text(e.Graphics, \"Settings\", Fonts.Title"), "the page title is drawn only when embedded");
            T.Check(Regex.IsMatch(dlg, @"public void ApplyEmbeddedLook\(\)\s*\{\s*if \(!Embedded\) return;"), "ApplyEmbeddedLook does nothing when not embedded");
            T.Check(Regex.IsMatch(dlg, @"if \(Embedded\)\s*\{\s*// The search and Changed sit at the right edge"), "the head layout is behind Embedded");
            T.Check(dlg.Contains("if (!Embedded || !r.Locked || chips.ContainsKey(r)) return;"), "the Locked chip is behind Embedded");
            T.Check(dlg.Contains("(Embedded ? \"Changed \" + n : \"Changed (\" + n + \")\")"), "the Changed count text is behind Embedded");
            T.Eq("Locked by policy", ChipWords(dlg), "the chip says Locked by policy");
            // The locked wording is the policy's own.
            T.Check(dlg.Contains("r.Desc = SettingsPolicy.Text(k)"), "the locked text comes from SettingsPolicy.Text");
            PolicyLock l = new PolicyLock();
            l.Policy = SettingsPolicy.Named("Layout");
            l.Value = "New";
            T.Check(SettingsPolicy.Text(l).StartsWith("Locked: your organization"), "SettingsPolicy.Text wording");
            // Theme stays in General and the sections keep their names (owner decisions 1 and 3).
            T.Eq(SettingsCatalog.General, SettingsCatalog.Find("theme").Page, "Theme stays in General");
            T.Eq(SettingsCatalog.Appearance, SettingsCatalog.Find("timerange").Page, "the time range is on Appearance");
            T.Eq("Appearance", SettingsCatalog.Page(SettingsCatalog.Appearance).Title, "Appearance title");
            T.Check(!dlg.Contains("Watching and alerts") && !dlg.Contains("Vice tools"), "no mockup section names");
        }

        static string ChipWords(string dlg)
        {
            Match m = Regex.Match(dlg, "public const string Words = \"([^\"]+)\"");
            return m.Success ? m.Groups[1].Value : null;
        }

        static void Classic()
        {
            string main = Src("Ui.MainForm.cs");
            int at = main.IndexOf("void OpenSettings(string page, string setting)", StringComparison.Ordinal);
            T.Check(at > 0, "OpenSettings is there");
            string body = main.Substring(at, Math.Min(main.Length - at, 3000));
            T.Check(body.Contains("d.ShowDialog(this)"), "classic Settings still uses ShowDialog");
            T.Check(!body.Contains("EmbedIn") && !body.Contains("V3SettingsPage"), "classic Settings does not embed");
            // The constructor keeps the classic look: Search label, Close button.
            string dlg = Src("Ui.Settings.cs");
            T.Check(dlg.Contains("else Draw.Text(e.Graphics, SearchLabel, Fonts.Ui"), "classic head still shows the Search label");
            T.Check(dlg.Contains("\"Changed (\" + n + \")\""), "classic Changed text is kept");
            T.Check(dlg.Contains("subjects.Width = narrow ? Dpi.S(60) : Dpi.S(224);"), "classic subject width is kept");
            T.Check(dlg.Contains("ShowPage(first, null);"), "the dialog still opens on the remembered or given subject");
            string pages = Src("Ui.Pages.cs");
            T.Check(Regex.IsMatch(pages, @"bClose\.Click \+= delegate \{ Close\(\); \};"), "the Close button still closes a classic dialog");
        }

        static void Counts()
        {
            MemorySettingStore st = new MemorySettingStore();
            T.Eq(0, SettingsCatalog.ChangedAll(st).Count, "a fresh store has no changed setting");
            st.Set("TimeRange", "30d");
            st.Set("SidebarFolded", "1");
            T.Eq(2, SettingsCatalog.ChangedAll(st).Count, "the Changed count follows the store");
            int n = 0;
            foreach (SettingPage p in SettingsCatalog.Pages) n += SettingsCatalog.ChangedOn(p.Id, st).Count;
            T.Eq(SettingsCatalog.ChangedAll(st).Count, n, "the counts on subjects add up to the total");
            T.Check(Src("Ui.Settings.cs").Contains("int n = SettingsCatalog.ChangedAll(store).Count;"), "the dialog counts with ChangedAll");
        }
    }
}
