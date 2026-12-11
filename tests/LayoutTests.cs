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
