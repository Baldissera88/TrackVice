namespace TrackVice.Tests
{
    using System;
    using System.IO;
    using System.Windows.Forms;

    // 3.1.2: what gives access is marked on the clipboard, and the usage data uses the same TLS as the rest.
    public static class V312SecAClipTests
    {
        public static void Run()
        {
            string sas = "https://contosoagents.blob.core.windows.net/trackvice?sv=2024-11-04&sp=rl&sig=demo";
            LiveViewLinks links = LiveViewDemo.TurnedOn(new DemoLiveWeb(), LiveViewDemo.Config(true), Key(), LiveViewDemo.Code(Key()), DateTime.UtcNow);
            T.Check(links.Links.Count > 0, "clip: there are demo links");
            foreach (LiveLink l in links.Links) T.Check(SecretClip.Holds(l.Link) && SecretClip.Holds(LiveViewService.Message(l, "Contoso")), "clip: a live view link and its message");
            T.Check(SecretClip.Holds(sas), "clip: a viewer link");
            T.Check(SecretClip.Holds(LiveViewDemo.Code(Key())) && SecretClip.Holds("TrackVice.exe /agent-install " + LiveViewDemo.Code(Key())), "clip: a customer code, also in a command");
            foreach (string s in new string[] { "", null, "CONTOSO-LT0417", "Microsoft Teams\tInstalled", "https://github.com/Baldissera88/TrackVice", "ABCD1234", AdminConsent.Message("contoso.com", GraphClient.DefaultClientId, GraphClient.Scope) })
                T.Check(!SecretClip.Holds(s), "clip: ordinary text stays in the history: " + s);
            DataObject d = SecretClip.Data(sas);
            T.Eq(sas, d.GetText(), "clip: the text is there to paste");
            foreach (string f in new string[] { SecretClip.Exclude, SecretClip.History, SecretClip.Cloud })
            {
                MemoryStream m = d.GetData(f) as MemoryStream;
                T.Check(m != null && m.Length == 4 && BitConverter.ToInt32(m.ToArray(), 0) == 0, "clip: " + f + " is 0");
            }
            string ui = File.ReadAllText(Path.Combine("src", "Ui.Usage.cs"));
            T.Check(ui.Contains("NetSafety.UseStrongTls();") && !ui.Contains("SecurityProtocol |="), "usage data: old TLS versions are not offered");
        }

        static System.Security.Cryptography.RSACryptoServiceProvider key;

        static System.Security.Cryptography.RSACryptoServiceProvider Key()
        {
            return key ?? (key = UpdateKeys.Create());
        }
    }
}
