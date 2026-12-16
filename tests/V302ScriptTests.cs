namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.Text;

    // 3.0.2: the customer code looks for the platform script the way Check my setup does, and no text names the
    // fixed old script name for a customer. Made-up data.
    public static class V302ScriptTests
    {
        const string Id = "a1b2c3d4-0000-4000-8000-000000000001";

        // A tenant with the given platform scripts, each: name, description, file name.
        sealed class ScriptsWeb : IWeb
        {
            readonly List<string[]> scripts = new List<string[]>();
            public ScriptsWeb Add(string name, string description, string file) { scripts.Add(new string[] { name, description, file }); return this; }
            public WebReply Send(WebCall c)
            {
                if (c.Method != "GET") return new WebReply(405, "{}");
                if (c.Url.Contains("/deviceManagementScripts?"))
                {
                    StringBuilder b = new StringBuilder("{\"value\":[");
                    for (int i = 0; i < scripts.Count; i++)
                    {
                        if (i > 0) b.Append(',');
                        b.Append("{\"id\":\"" + (i == 0 ? Id : "a1b2c3d4-0000-4000-8000-00000000000" + (i + 1)) + "\",\"displayName\":\"" + scripts[i][0] + "\",\"description\":\"" + scripts[i][1] + "\",\"fileName\":\"" + scripts[i][2] + "\"}");
                    }
                    return new WebReply(200, b.Append("]}").ToString());
                }
                if (c.Url.Contains("/assignments")) return new WebReply(200, "{\"value\":[]}");
                if (c.Url.Contains("/groupAssignments")) return new WebReply(200, "{\"value\":[]}");
                if (c.Url.Contains("/deviceManagementScripts/"))
                {
                    string name = scripts.Count > 0 ? scripts[0][0] : "";
                    foreach (string[] s in scripts) if (c.Url.Contains(Id) && s == scripts[0]) name = s[0];
                    return new WebReply(200, "{\"id\":\"" + Id + "\",\"displayName\":\"" + name + "\",\"runAsAccount\":\"system\",\"enforceSignatureCheck\":false,\"runAs32Bit\":false}");
                }
                return new WebReply(404, "{}");
            }
        }

        sealed class PlainProtector : ICustomerProtector
        {
            public string Protect(string plain) { return "p:" + plain; }
            public string Unprotect(string stored) { return stored.Substring(2); }
        }

        static ScriptCheckApi Api(IWeb w)
        {
            return new ScriptCheckApi(w, delegate { return "t"; }, delegate { return "t"; });
        }

        static string Fail(ScriptCheckApi api, CustomerBook book, string customer)
        {
            FoundScript f;
            try { api.CheckCustomerScript(book, customer, "", out f); return null; }
            catch (SetupException ex) { return ex.Message; }
        }

        public static void Run()
        {
            Lookup();
            Words();
            Source();
        }

        static void Lookup()
        {
            string desc = ScriptNames.DescriptionStart + " for Contoso. It uploads.";
            FoundScript f;

            // The script of 2.8.1 and newer: TrackVice agent · Contoso.
            ScriptCheck c = Api(new ScriptsWeb().Add("TrackVice agent · Contoso", desc, "Install-TrackViceAgent-Contoso.ps1")).CheckCustomerScript(null, "Contoso", "", out f);
            T.Check(f != null && f.Name == "TrackVice agent · Contoso" && !f.Unsure, "script: found by the customer's name");
            T.Check(c.Text.StartsWith("Script: TrackVice agent · Contoso."), "script: the result names the script it found: " + c.Text);
            T.Check(!c.Unsure, "script: not unsure");

            // A script renamed in Intune, found by the ID this PC saved.
            ScriptCheck byId = Api(new ScriptsWeb().Add("Contoso device agent", desc, "x.ps1")).CheckCustomerScript(null, "Contoso", Id, out f);
            T.Check(f != null && f.Id == Id && byId.Text.Contains("Contoso device agent"), "script: found by the saved ID");

            // A script with the title chosen in Set up a customer.
            CustomerBook book = new CustomerBook(new MemoryCustomerStorage(), new PlainProtector());
            Customer cu = new Customer();
            cu.Name = "Contoso";
            cu.Names = new CustomerNames();
            cu.Names.ScriptTitle = "Contoso agent";
            book.Add(cu);
            ScriptCheck byTitle = Api(new ScriptsWeb().Add("Contoso agent", desc, "x.ps1")).CheckCustomerScript(book, "Contoso", "", out f);
            T.Check(f != null && f.Name == "Contoso agent" && !f.Unsure, "script: found by the chosen title: " + byTitle.Text);

            // Only the old name: found, and unsure when nothing says whose it is.
            ScriptCheck old = Api(new ScriptsWeb().Add("TrackVice agent", "", "")).CheckCustomerScript(null, "Contoso", "", out f);
            T.Check(f != null && f.Unsure && old.Unsure, "script: the old name is found and unsure");
            T.Check(old.Text.Contains("old name") && old.Text.Contains("Set up a customer"), "script: the old name says so: " + old.Text);

            // None.
            string none = Fail(Api(new ScriptsWeb()), null, "Contoso");
            T.Check(none != null && none.Contains("Set up a customer adds it"), "script: none says Set up a customer adds it: " + none);
            T.Check(none != null && none.IndexOf("Add customer", StringComparison.OrdinalIgnoreCase) < 0, "script: no Add customer in it");
            string oneName = null;
            try { Api(new ScriptsWeb()).Check("TrackVice agent · Contoso"); }
            catch (SetupException ex) { oneName = ex.Message; }
            T.Check(oneName != null && oneName.Contains("Set up a customer adds it") && oneName.IndexOf("Add customer", StringComparison.OrdinalIgnoreCase) < 0, "script: Check(name) says Set up a customer: " + oneName);
        }

        static void Words()
        {
            T.Eq("TrackVice agent · Contoso", ScriptNames.Shown(null, "Contoso"), "words: the shown name without a book");
            CustomerBook book = new CustomerBook(new MemoryCustomerStorage(), new PlainProtector());
            Customer cu = new Customer();
            cu.Name = "Fabrikam";
            cu.Names = new CustomerNames();
            cu.Names.ScriptTitle = "FAB agent";
            book.Add(cu);
            T.Eq("FAB agent", ScriptNames.Shown(book, "Fabrikam"), "words: the chosen title is shown");
            string intune = SetupWays.Happens(SetupWays.Intune, "Contoso");
            T.Check(intune.Contains("TrackVice agent · Contoso"), "words: the wizard names the real script: " + intune);
            string later = SetupWays.Happens(SetupWays.Later, "Contoso");
            T.Check(later.IndexOf("Add Intune", StringComparison.Ordinal) < 0 && later.IndexOf("Add a task sequence", StringComparison.Ordinal) < 0, "words: Later names no old buttons: " + later);
        }

        // No sentence in the dialogs builds on the fixed script name.
        static void Source()
        {
            foreach (string file in new string[] { "src/Ui.AddCustomer.cs", "src/Ui.Receiver.cs", "src/SetupWays.cs" })
            {
                string s = LayoutTests.Src(file);
                T.Check(s.IndexOf("\" + AddCustomerRun.ScriptName", StringComparison.Ordinal) < 0 && s.IndexOf("AddCustomerRun.ScriptName + \"", StringComparison.Ordinal) < 0, "source: " + file + " names no script with the fixed name");
            }
            string check = LayoutTests.Src("src/Ui.AddCustomer.cs");
            T.Check(check.IndexOf(".Check(AddCustomerRun", StringComparison.Ordinal) < 0, "source: the customer code does not look up the fixed name");
        }
    }
}
