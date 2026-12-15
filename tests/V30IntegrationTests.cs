namespace TrackVice.Tests
{
    using System;
    using System.Text.RegularExpressions;

    // The pages of 3.0 wired into the window: what the shell does with them, and that classic stays as 2.9.2.
    public static class V30IntegrationTests
    {
        public static void Run()
        {
            Classic();
        }

        static string Src(string f) { return System.IO.File.ReadAllText("src/" + f).Replace("\r\n", "\n"); }

        // Classic pictures differ from 2.9.2 only by the Try button, the Appearance subject and the palette entries.
        static void Classic()
        {
            string ov = Src("Ui.Overview.cs");
            T.Check(ov.Contains("Control[] items = { bCustomer, side, searchField, bSearch, bRefresh, bThisPc, bReport };"), "the classic Overview toolbar has the 2.9.2 items");
            T.Check(ov.Contains("col.Controls.Add(bTryNew);"), "Try the new UI sits at the top right of the page");
            T.Check(Regex.IsMatch(ov, @"int tw = bTryNew\.Visible \? bTryNew\.Width \+ Dpi\.S\(16\) : 0;\s*int hh = headline\.Measure\(w - tw\);"), "the headline leaves room for the Try button");
            string pages = Src("Ui.Pages.cs");
            int keys = pages.IndexOf("if (LayoutKeys)", StringComparison.Ordinal);
            T.Check(keys > 0 && pages.IndexOf("Ctrl+1 to Ctrl+6", StringComparison.Ordinal) > keys, "the new layout keys are listed only in the new layout");
            T.Check(Src("Ui.ShellHost.cs").Contains("AboutDialog.LayoutKeys = toNew;"), "the layout sets which keys the shortcuts list");
        }
    }
}
