namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Text.RegularExpressions;

    // Checks over the window code, which the tests do not build: every row, dialog and control keeps to the rules
    // that make it fit, follow the theme and work with the keyboard and a screen reader.
    public static class LayoutTests
    {
        public static void Run()
        {
            SettingRows();
            NativeScrollBars();
            SelectedRowContrast();
            Keys();
            ScreenReader();
            Tables();
            MenuHosts();
            CueNames();
        }

        // Every settings row decides with NarrowFit.AccessoryUnder whether its control goes under the text.
        static void SettingRows()
        {
            string pages = Src("src/Ui.Pages.cs");
            T.Check(pages.Contains("NarrowFit.AccessoryUnder(width - TextX(), Accessory.Width + Dpi.S(32), WrapAccessory, Dpi.S(MinTextWidth))"), "settings rows put a wide control under the text when the text would be too narrow");
        }

        // Every window follows the theme with Draw.Follow: its title bar and every native scroll bar and drop-down in
        // it, so no multi-line text box, list or drop-down shows the light Windows scroll bar on a dark theme.
        static void NativeScrollBars()
        {
            int forms = 0;
            foreach (KeyValuePair<string, KeyValuePair<string, string>> c in Classes())
            {
                string name = c.Key.TrimEnd('+'), bas = c.Value.Key, body = c.Value.Value;
                if (bas == "Form")
                {
                    forms++;
                    T.Check(body.Contains("Draw.Follow(this, delegate { return "), name + " follows the theme with Draw.Follow");
                }
                if (Regex.IsMatch(body, @"if \(IsHandleCreated\) Draw\.TitleBar")) T.Check(false, name + " sets its title bar after a change of theme with Draw.Restyle, which also does its scroll bars");
            }
            T.Check(forms >= 12, "the windows that are not settings pages are found: " + forms);
            string pages = Src("src/Ui.Pages.cs");
            T.Check(Regex.IsMatch(pages, @"class PageForm : Form[\s\S]*?Draw\.Follow\(this, delegate \{ return theme; \}\);"), "PageForm, and so every settings page and dialog built on it, follows the theme");
            T.Check(Regex.IsMatch(pages, @"public void Retheme\(Theme t\)[\s\S]*?Draw\.Restyle\(this, t\);"), "PageForm restyles its scroll bars when the theme changes");
            // What counts as native: multi-line text boxes and rich text, lists, trees, grids, drop-downs, scrolling panels.
            Match m = Regex.Match(pages, @"public static bool NativeScroller\(Control c\)[\s\S]*?\n        \}");
            T.Check(m.Success, "NativeScroller is there");
            foreach (string kind in new string[] { "TextBoxBase", "ListBox", "TreeView", "ListView", "DataGridView", "ComboBox", "AutoScroll" })
                T.Check(m.Value.Contains(kind), "NativeScroller covers " + kind);
        }

        // A row in its state colour (failed, running, waiting) stays readable when it is selected or under the pointer:
        // the colour moves towards white or black only as far as it takes to reach 4.5:1.
        static void SelectedRowContrast()
        {
            foreach (Palette p in Palettes.All())
            {
                foreach (int back in new int[] { p.AccentSoft, p.Hover, p.Card, p.Pressed })
                    foreach (int fore in new int[] { p.ErrFg, p.OkFg, p.WarnFg, p.Accent, p.Text3, p.Text2, p.Text })
                    {
                        int r = Palettes.Readable(fore, back, 4.5);
                        T.Check(Palettes.Contrast(r, back) >= 4.5, p.Name + ": " + fore.ToString("X6") + " on " + back.ToString("X6") + " reads at " + Palettes.Contrast(r, back).ToString("0.00"));
                        if (Palettes.Contrast(fore, back) >= 4.5) T.Eq(fore, r, p.Name + ": a colour that reads already is kept");
                        else T.Check(Palettes.Contrast(r, fore) < 2.0, p.Name + ": " + fore.ToString("X6") + " keeps near its own colour");
                    }
            }
            // The cases that did not read before: Vice's red and pink on a selected row, Dark's grey.
            T.Check(Palettes.Contrast(Palettes.Vice().ErrFg, Palettes.Vice().AccentSoft) < 4.5, "Vice: failed on a selected row needed help");
            T.Check(Palettes.Contrast(Palettes.Dark().Text3, Palettes.Dark().AccentSoft) < 4.5, "Dark: waiting on a selected row needed help");
            T.Check(Palettes.Contrast(Palettes.Readable(0x777777, 0x777777, 4.5), 0x777777) >= 4.5, "grey on the same grey becomes black or white");
            string table = Src("src/Ui.Controls.cs");
            T.Check(table.Contains("e.CellStyle.SelectionForeColor = Theme.Readable(c, theme.AccentSoft);"), "tables keep the state colour of a selected row readable");
            T.Check(Src("src/Ui.CommandPalette.cs").Contains("if (on) hc = Theme.Readable(hc, T.AccentSoft);"), "Ctrl+K keeps the state of the selected line readable");
        }

        // The arrow keys, Home and End in a row of tabs or choices; Ctrl+Tab goes round.
        static void Keys()
        {
            T.Eq(1, KeyNav.Step(5, 0, NavKey.Next, false), "Right goes to the next tab");
            T.Eq(4, KeyNav.Step(5, 4, NavKey.Next, false), "Right stays on the last tab");
            T.Eq(0, KeyNav.Step(5, 4, NavKey.Next, true), "Ctrl+Tab on the last goes to the first");
            T.Eq(4, KeyNav.Step(5, 0, NavKey.Previous, true), "Ctrl+Shift+Tab on the first goes to the last");
            T.Eq(0, KeyNav.Step(5, 0, NavKey.Previous, false), "Left stays on the first tab");
            T.Eq(0, KeyNav.Step(5, 3, NavKey.First, false), "Home");
            T.Eq(4, KeyNav.Step(5, 1, NavKey.Last, false), "End");
            T.Eq(-1, KeyNav.Step(0, 0, NavKey.Next, true), "no tabs, nothing to go to");
            T.Eq(1, KeyNav.Step(3, 9, NavKey.Next, false), "a selection past the end counts as the first");
            string main = Src("src/Ui.MainForm.cs");
            T.Check(main.Contains("case Keys.Control | Keys.Tab: case Keys.Control | Keys.PageDown: if (tabs.Visible) { tabs.Cycle(true); return true; } break;"), "Ctrl+Tab goes to the next view of a device");
            T.Check(main.Contains("case Keys.Control | Keys.Shift | Keys.Tab: case Keys.Control | Keys.PageUp: if (tabs.Visible) { tabs.Cycle(false); return true; } break;"), "Ctrl+Shift+Tab goes back");
            T.Check(Src("src/Ui.Stats.cs").Contains("tabs.Cycle(true)"), "Ctrl+Tab in Statistics");
            T.Check(Src("src/Ui.Pages.cs").Contains("\"Ctrl+Tab\", \"Next view"), "Help > Keyboard shortcuts lists Ctrl+Tab");
            T.Check(Src("docs/REFERENCE.md").Contains("| Ctrl+Tab, Ctrl+Shift+Tab |"), "the reference lists Ctrl+Tab");
        }

        // What a screen reader says for controls TrackVice paints itself.
        static void ScreenReader()
        {
            T.Eq("Settings", AccessText.FromTip("Settings: history to read, how often to read, sources, LogVice (Ctrl+,)"), "the name of the Settings button");
            T.Eq("Help", AccessText.FromTip("Help: getting started, the welcome page (F1)"), "the name of the Help button");
            T.Eq("Back", AccessText.FromTip("Back (Alt+Left, or the mouse back button)"), "the name of the Back button");
            T.Eq("Change the theme", AccessText.FromTip("Change the theme"), "a tooltip without a colon is the whole name");
            T.Eq("", AccessText.FromTip(null), "no tooltip, no name");
            T.Check(AccessText.OnlyIcon("\uE713") && AccessText.OnlyIcon("\uE72B "), "an icon character is not a name");
            T.Check(!AccessText.OnlyIcon("Close") && !AccessText.OnlyIcon("") && !AccessText.OnlyIcon("\uE713 Close"), "words are a name");
            T.Eq("Timeline (164), 2 of 5", AccessText.Item("Timeline (164)", 1, 5), "a tab says where it is");

            // Every control TrackVice paints that takes the focus says what it is, shows the focus and works with keys.
            foreach (KeyValuePair<string, KeyValuePair<string, string>> c in Classes())
            {
                string name = c.Key.TrimEnd('+'), bas = c.Value.Key, body = c.Value.Value;
                if (bas != "FlatControl" && bas != "Control") continue;
                if (!Regex.IsMatch(body, @"(?<![\w\.])TabStop = true")) continue;
                bool says = body.Contains("AccessibleRole = AccessibleRole.") || body.Contains("CreateAccessibilityInstance()") || body.Contains("AccessibleName = ");
                T.Check(says, name + " tells a screen reader what it is");
                T.Check(body.Contains("Focused") || body.Contains("ContainsFocus"), name + " shows when it has the focus");
                T.Check(body.Contains("OnKeyDown") || body.Contains("IsInputKey") || body.Contains("ProcessCmdKey"), name + " works with the keyboard");
            }
            string ctl = Src("src/Ui.Controls.cs");
            T.Check(!ctl.Contains("AccessibleName = string.IsNullOrEmpty(Text) ? Glyph : Text;"), "a button with only an icon is not named by the icon character");
            T.Check(Regex.IsMatch(Src("src/Ui.MainForm.cs"), @"void Tip\(Control c, string text\)[\s\S]*?c\.AccessibleName = AccessText\.FromTip\(text\);"), "icon buttons are named by their tooltip");
            T.Check(Src("src/Ui.Pages.cs").Contains("NameAccessory(right, title, desc);"), "a switch or field in a settings row is named by its row");
            foreach (string f in new string[] { "src/Ui.Controls.cs", "src/Ui.Pages.cs", "src/Ui.Settings.cs", "src/Ui.ThemePicker.cs" })
                T.Check(Src(f).Contains("new PaintedAccessible(this, AccessibleRole."), f + " gives its choices to a screen reader");
            T.Check(Src("build.sh").Contains("-r:$API/Accessibility.dll") && Src("build.ps1").Contains("'/reference:Accessibility.dll'"), "both builds reference Accessibility.dll");
        }

        // A table keeps its main column readable in a narrow window, and Statistics wraps its buttons instead of
        // pushing them past the edge.
        static void Tables()
        {
            T.Eq(140, ColumnFit.FillFloor(300), "a wide name column keeps 140 px");
            T.Eq(100, ColumnFit.FillFloor(100), "a narrower column keeps its own width");
            T.Eq(40, ColumnFit.FillFloor(10), "never under the 40 px of every column");
            string ctl = Src("src/Ui.Controls.cs");
            T.Check(ctl.Contains("col.MinimumWidth = Dpi.S(ColumnFit.FillFloor(c.Width));") && ctl.Contains("GridColumn.MinimumWidth = Dpi.S(value ? ColumnFit.FillFloor(Width) : 40);"), "fill columns keep their floor, also when set after the column was added");
            // Statistics at its smallest (900 px): Name, Kind and the fixed columns do not fit, so the table scrolls
            // sideways and Name keeps 140 px instead of the few letters it had.
            int fixedCols = 110 + 76 + 70 + 80 + 100 + 100 + 150 + 150, room = 900 - 48 - 2 - 17;
            T.Check(room - fixedCols < ColumnFit.FillFloor(300), "the table at 900 px is narrower than its columns, which is why Name needs the floor");
            string stats = Src("src/Ui.Stats.cs");
            T.Check(stats.Contains("bar.WrapContents = true;") && stats.Contains("bar.AutoSize = true;"), "Statistics: the buttons and the search wrap to a second row");
            T.Check(stats.Contains("chips.WrapContents = true;") && stats.Contains("chips.AutoSize = true;"), "Statistics: the numbers wrap to a second row");
        }

        // A control put in a menu takes the menu's colour, not the light grey of Windows controls.
        static void MenuHosts()
        {
            foreach (string f in Directory.GetFiles("src", "Ui.*.cs"))
            {
                string s = File.ReadAllText(f);
                foreach (Match m in Regex.Matches(s, @"ToolStripControlHost (\w+) = new ToolStripControlHost\((\w+)\);"))
                {
                    string host = m.Groups[1].Value;
                    T.Check(Regex.IsMatch(s.Substring(m.Index, Math.Min(400, s.Length - m.Index)), host + @"\.BackColor = \w+\.BackColor = theme\.Card;"), Path.GetFileName(f) + ": the menu host " + host + " takes the menu's colour");
                }
            }
        }

        // The grey words of an empty search box go through Draw.Cue, which also gives the box its name for a screen reader.
        static void CueNames()
        {
            int cues = 0;
            foreach (string f in Directory.GetFiles("src", "Ui.*.cs"))
            {
                string s = File.ReadAllText(f);
                cues += Regex.Matches(s, @"Draw\.Cue\(").Count;
                if (Path.GetFileName(f) == "Ui.Pages.cs") continue;
                T.Check(!s.Contains("0x1501"), Path.GetFileName(f) + " sets the grey words of a box through Draw.Cue");
            }
            T.Check(cues >= 10, "the search boxes use Draw.Cue: " + cues);
            T.Check(Src("src/Ui.Pages.cs").Contains("box.AccessibleName = text.TrimEnd("), "Draw.Cue names the box");
        }

        internal static string Src(string path)
        {
            return File.ReadAllText(path.Replace('/', Path.DirectorySeparatorChar));
        }

        // The source of each class in the window code, by name, with the name of the class it derives from.
        internal static Dictionary<string, KeyValuePair<string, string>> Classes()
        {
            Dictionary<string, KeyValuePair<string, string>> all = new Dictionary<string, KeyValuePair<string, string>>();
            foreach (string f in Directory.GetFiles("src", "Ui.*.cs"))
            {
                string s = File.ReadAllText(f);
                MatchCollection ms = Regex.Matches(s, @"\n\s*(?:public |internal )?(?:sealed |abstract |static )*(?:partial )?class (\w+)(?:<[^>]+>)?(?:\s*:\s*([\w\.]+))?");
                for (int i = 0; i < ms.Count; i++)
                {
                    int end = i + 1 < ms.Count ? ms[i + 1].Index : s.Length;
                    string name = ms[i].Groups[1].Value, body = s.Substring(ms[i].Index, end - ms[i].Index);
                    string key = name;
                    while (all.ContainsKey(key)) key += "+";
                    all[key] = new KeyValuePair<string, string>(ms[i].Groups[2].Value, body);
                }
            }
            return all;
        }
    }
}
