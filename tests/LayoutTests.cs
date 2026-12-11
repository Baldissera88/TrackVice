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
        }

        // Every settings row decides with NarrowFit.AccessoryUnder whether its control goes under the text.
        static void SettingRows()
        {
            string pages = Src("src/Ui.Pages.cs");
            T.Check(pages.Contains("NarrowFit.AccessoryUnder(width - TextX(), Accessory.Width + Dpi.S(32), WrapAccessory, Dpi.S(MinTextWidth))"), "settings rows put a wide control under the text when the text would be too narrow");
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
