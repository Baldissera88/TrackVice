namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;

    // 3.1.5: sentences that must be true for what the code does.
    public static class V315RevWordsTests
    {
        static Customer C(string name, string tenant, string location, string server)
        {
            Customer c = new Customer();
            c.Name = name; c.Tenant = tenant ?? ""; c.AgentLocation = location ?? ""; c.SccmServer = server ?? "";
            return c;
        }

        public static void Run()
        {
            IntuneNote();
            Tiles();
            CheckLines();
            Makes();
            AdminOnce();
            Requests();
        }

        // "Nothing is installed" is not said of a customer whose devices run the status remediation.
        static void IntuneNote()
        {
            Customer t = C("Tailspin Toys", "tailspintoys.onmicrosoft.com", "", "");
            Func<string, bool> before = CustomerCards.HasStatus;
            try
            {
                CustomerCards.HasStatus = null;
                T.Eq(CustomerCards.IntuneOnlyNote, CustomerCards.IntuneNote(t), "rev words: read from Intune, nothing installed");
                CustomerCards.HasStatus = delegate (string name) { return name == "Tailspin Toys"; };
                T.Eq(CustomerCards.StatusNote, CustomerCards.IntuneNote(t), "rev words: with Status through Intune the remediation is named");
                T.Check(!CustomerCards.StatusNote.Contains("Nothing is installed") && CustomerCards.StatusNote.Contains("No program is installed"), "rev words: and nothing more is claimed than that no program is installed");
                T.Eq(CustomerCards.IntuneOnlyNote, CustomerCards.IntuneNote(C("Woodgrove", "", "", "")), "rev words: another customer keeps its sentence");
                T.Eq(CustomerCards.StatusNote, SetupCheck.StorageLine(t, null, null).Title, "rev words: Check my setup says the same as the card");
                CustomerCards.HasStatus = delegate (string name) { throw new InvalidOperationException("registry"); };
                T.Eq(CustomerCards.IntuneOnlyNote, CustomerCards.IntuneNote(t), "rev words: a setting that cannot be read changes nothing");
            }
            finally { CustomerCards.HasStatus = before; }
        }

        static CustomerCard Card(Customer c)
        {
            List<Customer> l = new List<Customer>();
            l.Add(c);
            return CustomerCards.Build(l, new OverviewSnapshot(), null, TimeRange.Week, "3.1.5", null, null, new DateTime(2026, 3, 1, 8, 0, 0, DateTimeKind.Utc))[0];
        }

        // A customer without storage keeps no data and has no live view: its tiles do not say "30 d" and "Off".
        static void Tiles()
        {
            CustomerCard k = Card(C("Tailspin Toys", "tailspintoys.onmicrosoft.com", "", ""));
            T.Check(k.IntuneOnly && k.Keep == CustomerCards.Nothing && k.Live == CustomerCards.Nothing, "rev tiles: read from Intune: no days kept and no live view state");
            k = Card(C("Default", "", "", "NW-CM01"));
            T.Check(!k.IntuneOnly && k.Keep == CustomerCards.Nothing && k.Live == CustomerCards.Nothing && k.Action == CardAction.AddAgent, "rev tiles: only an SCCM server: the same");
            Customer n = C("Northwind", "", "https://stnorthwindtv01.blob.core.windows.net/trackvice?sv=2024-11-04&sp=rl&sig=made-up", "");
            n.KeepDays = 90;
            k = Card(n);
            T.Check(k.Keep == "90 d" && k.Live == "Off", "rev tiles: a customer with storage says both as before");
            Customer unread = C("Fabrikam", "", "", "");
            unread.UnreadLink = "1:xxxx";
            k = Card(unread);
            T.Check(k.Keep == "30 d" && k.Live == "Off" && k.ToFix == 1, "rev tiles: a link that cannot be read now is still a storage");
        }

        static void CheckLines()
        {
            // An SCCM server and no storage is not read from Intune.
            CheckLine l = SetupCheck.StorageLine(C("Default", "", "", "NW-CM01"), null, null);
            T.Check(l.Title == SetupCheck.SccmOnlyTitle && l.Level == CheckLevel.Good && !l.Detail.Contains("Intune") && l.Detail.Contains("NW-CM01"), "rev words: a customer with only an SCCM server is not said to be read from Intune");
            T.Eq(SetupCheck.DoAddAgent, l.ActionId, "rev words: it still offers the agent");
            l = SetupCheck.StorageLine(C("Northwind", "northwind.onmicrosoft.com", "", "NW-CM01"), null, null);
            T.Check(l.Title == SetupCheck.SccmOnlyTitle && l.Detail.Contains("from Intune"), "rev words: with a tenant, both are named");
            l = SetupCheck.StorageLine(C("Tailspin Toys", "tailspintoys.onmicrosoft.com", "", ""), null, null);
            T.Eq(CustomerCards.IntuneOnlyNote, l.Title, "rev words: Intune only reads as before");
            Customer unread = C("Fabrikam", "", "", "");
            unread.UnreadLink = "1:xxxx";
            T.Eq(CheckLevel.Bad, SetupCheck.StorageLine(unread, null, null).Level, "rev words: a link that cannot be read is still a thing to fix");
            T.Check(!AddAgent.Offered(unread) && !CustomerCards.IntuneOnly(unread), "rev words: and no agent is offered over it");
        }

        static void Makes()
        {
            string a = SetupMakes.InCustomerAzure("stnorthwindtv01"), h = SetupMakes.InHosted("");
            T.Check(a.Contains("stnorthwindtv01") && a.Contains("customer code") && a.Contains("kept on this PC, encrypted"), "rev words: what the Customer step makes names the account and the customer code");
            T.Check(!a.Contains("one line that tells") && !h.Contains("one line that tells"), "rev words: in plain words");
            T.Check(SetupMakes.InCustomerAzure("").Contains("its storage account") && h.Contains("Hosted storage"), "rev words: without a name yet");
        }

        // One button for one app: the card of a failed sign-in has it, so the row beside Sign in does not.
        static void AdminOnce()
        {
            string intune = AdminConsent.Message("contoso.onmicrosoft.com", GraphClient.DefaultClientId, GraphClient.Scope);
            string azure = AdminConsent.Message("contoso.onmicrosoft.com", Arm.ClientId, Arm.Scope);
            T.Check(AdminConsent.IsFor(intune, null) && AdminConsent.IsFor(intune, GraphClient.DefaultClientId) && !AdminConsent.IsFor(intune, Arm.ClientId), "rev words: the message of a failed Intune sign-in is the Intune row's");
            T.Check(AdminConsent.IsFor(azure, Arm.ClientId) && !AdminConsent.IsFor(azure, null), "rev words: the message of a failed Azure sign-in is the Azure row's");
            T.Check(!AdminConsent.IsFor("", null) && !AdminConsent.IsFor(null, Arm.ClientId), "rev words: no message, no card button");
        }

        // The request to the customer: exact roles and scopes, and PowerShell lines that parse.
        static void Requests()
        {
            string r = SetupAsk.Request(SetupDestinations.Azure, "anna@contoso.com", "contoso.onmicrosoft.com", null);
            string[] lines = r.Replace("\r", "").Split('\n');
            List<string> ps = new List<string>();
            foreach (string l in lines) { string t = l.Trim(); if (t.StartsWith("New-Az", StringComparison.Ordinal)) ps.Add(t); }
            T.Eq(2, ps.Count, "rev words: two PowerShell lines for the role on a group");
            T.Eq("New-AzResourceGroup -Name rg-trackvice -Location westeurope", ps[0], "rev words: the line that makes the group");
            T.Eq("New-AzRoleAssignment -SignInName anna@contoso.com -RoleDefinitionName Contributor -ResourceGroupName rg-trackvice", ps[1], "rev words: the line that gives the role, on the group only");
            T.Check(r.Contains("Register-AzResourceProvider -ProviderNamespace Microsoft.Storage"), "rev words: the provider line");
            T.Check(r.Contains("DeviceManagementScripts.ReadWrite.All, Group.ReadWrite.All") && r.Contains("Intune Administrator") && r.Contains("Contributor on the subscription"), "rev words: the roles and permissions by their names");
            foreach (string l in lines)
                if (l.Contains("https://login.microsoftonline.com/")) T.Check(l.Trim().StartsWith("https://login.microsoftonline.com/contoso.onmicrosoft.com/v2.0/adminconsent?client_id=", StringComparison.Ordinal) && l.IndexOf(' ', l.IndexOf("https", StringComparison.Ordinal)) < 0, "rev words: each link is one unbroken line to the customer's tenant");
            // Intune only asks for nothing that writes.
            string read = SetupAsk.Request(SetupDestinations.Intune, "anna@contoso.com", "contoso.onmicrosoft.com", null);
            T.Check(!read.Contains("ReadWrite") && !read.Contains("Contributor") && read.Contains("DeviceManagementManagedDevices.Read.All"), "rev words: the request for Intune only asks to read");
            string none = SetupAsk.Request(SetupDestinations.Azure, "", "", null);
            T.Check(none.Contains("-SignInName <my account> "), "rev words: without an account the line shows where it goes");
            // An account that PowerShell would not read as one word is quoted.
            T.Eq("anna.smith+test@contoso.com", SetupPreflight.PsArg("anna.smith+test@contoso.com"), "rev words: a plain account is written as it is");
            T.Eq("'o''neil@contoso.com'", SetupPreflight.PsArg("o'neil@contoso.com"), "rev words: a quote in the account is doubled inside quotes");
            string guest = SetupAsk.Request(SetupDestinations.Azure, "anna_fabrikam.com#EXT#@contoso.onmicrosoft.com", "", null);
            T.Check(guest.Contains("-SignInName 'anna_fabrikam.com#EXT#@contoso.onmicrosoft.com' -RoleDefinitionName"), "rev words: a guest's sign-in name is one argument");
            T.Check(SetupAsk.Request(SetupDestinations.Azure, "x; Remove-AzResourceGroup -Name prod", "", null).Contains("-SignInName 'x; Remove-AzResourceGroup -Name prod' "), "rev words: nothing typed as an account becomes a second command");
        }
    }
}
