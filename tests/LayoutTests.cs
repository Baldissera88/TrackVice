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
