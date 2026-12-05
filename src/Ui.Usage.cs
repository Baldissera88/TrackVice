namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Drawing;
    using System.IO;
    using System.Net;
    using System.Text;
    using System.Windows.Forms;

    // The usage data of this run: starts it, counts, sends the days that wait 20 seconds after the start, and writes at exit.
    // Only the TrackVice window does this. The command line and the agent on a device never count and never send.
    public static class Telemetry
    {
        // The Application Insights connection string of this build. It can only send data, not read it. Empty: the feature does not exist in this build.
        public const string ConnectionString = "InstrumentationKey=79bde6ec-049e-459f-9f16-d927278deb8e;IngestionEndpoint=https://northeurope-2.in.applicationinsights.azure.com/;LiveEndpoint=https://northeurope.livediagnostics.monitor.azure.com/;ApplicationId=3fe6b4a6-4d56-4f7b-b8e4-a7082e3e8829";
        // The same Application Insights resource as LogVice: one workbook shows all the Vice tools side by side.
        const string DemoString = "InstrumentationKey=00000000-0000-0000-0000-000000000000;IngestionEndpoint=https://example.invalid/";

        // Screenshots of the usage pages pretend that the build has a connection string.
        public static bool ShotDemo;

        // Says why nothing may be sent now, or null. Set by the main window.
        public static Func<string> Gate = delegate { return UpdateGate.NoWindow; };

        static UsageData data;
        static bool started, suppressed;
        static System.Threading.Timer sendTimer;
        static readonly object sync = new object();

        public static ConnectionInfo Info
        {
            get { return ConnectionInfo.Parse(ConnectionString) ?? (ShotDemo ? ConnectionInfo.Parse(DemoString) : null); }
        }

        public static UsageData Data
        {
            get
            {
                lock (sync)
                {
                    if (data == null)
                    {
                        data = new UsageData(new PrefsSettingStore(), new LiveRegistry(), Info, null);
                        data.Env = ReadEnvironment;
                        data.Post = HttpPost;
                    }
                    return data;
                }
            }
        }

        static UsageEnvironment ReadEnvironment()
        {
            UsageEnvironment e;
            using (LiveRegistry reg = new LiveRegistry()) e = UsageEnvironment.Read(reg, Theme.SavedName(), AppUpdate.IsInstalled ? "msi" : "exe");
            try
            {
                List<Customer> all = CustomerUi.Book.All;
                e.Customers = UsageNames.Range(all.Count);
                List<string> dest = new List<string>(), ways = new List<string>();
                foreach (Customer c in all)
                {
                    dest.Add(UsageFacts.Destination(c.AgentLocation));
                    CustomerWay w = CustomerWaysUi.Find(c.Name);
                    if (CustomerWays.HasIntune(w)) ways.Add("intune");
                    if (CustomerWays.HasTs(w)) ways.Add("ts");
                }
                e.Destinations = UsageNames.Words(UsageNames.DestinationWords, dest);
                e.Ways = UsageNames.Words(UsageNames.WayWords, ways);
            }
            catch (Exception) { }
            return e;
        }

        public static string Blocked
        {
            get
            {
                try
                {
                    Func<string> g = Gate;
                    return g == null ? UpdateGate.NoWindow : g();
                }
                catch (Exception) { return UpdateGate.NoWindow; }
            }
        }

        public static void Count(string name)
        {
            try
            {
                if (started && !suppressed) Data.Count(name);
            }
            catch (Exception) { }
        }

        // Not in a screenshot run, and not where the update gate says no: SYSTEM, Windows PE, setup, a task sequence.
        public static void Start(bool screenshot)
        {
            try
            {
                if (screenshot || !Data.Available) return;
                if (Blocked != null) { suppressed = true; return; }
                started = true;
                if (!Data.IsOn) return;
                Data.Load();
                Data.Count("starts");
                sendTimer = new System.Threading.Timer(delegate
                {
                    try
                    {
                        if (Blocked != null) return;
                        Data.SendPending(DateTime.UtcNow);
                    }
                    catch (Exception) { }
                }, null, 20000, System.Threading.Timeout.Infinite);
            }
            catch (Exception) { }
        }

        public static void Exit()
        {
            try
            {
                if (sendTimer != null) { sendTimer.Dispose(); sendTimer = null; }
                if (started && !suppressed) Data.Flush();
            }
            catch (Exception) { }
        }

        public static void Crash(Exception ex)
        {
            try
            {
                if (started && !suppressed) Data.RecordCrash(ex);
            }
            catch (Exception) { }
        }

        // The window asks once, when the build has usage data, nobody has decided and this device may send.
        public static bool CanAsk
        {
            get
            {
                try { return (ShotDemo || (started && !suppressed)) && Data.NeedsQuestion; }
                catch (Exception) { return false; }
            }
        }

        static bool HttpPost(string url, string body)
        {
            try
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
                req.Method = "POST";
                req.ContentType = "application/json; charset=utf-8";
                req.UserAgent = "TrackVice/" + Program.Version;
                req.Timeout = 10000;
                req.ReadWriteTimeout = 10000;
                req.AllowAutoRedirect = false;
                IWebProxy proxy = WebRequest.GetSystemWebProxy();
                if (proxy != null) proxy.Credentials = CredentialCache.DefaultNetworkCredentials;
                req.Proxy = proxy;
                byte[] bytes = new UTF8Encoding(false).GetBytes(body);
                req.ContentLength = bytes.Length;
                using (Stream s = req.GetRequestStream()) s.Write(bytes, 0, bytes.Length);
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                {
                    int code = (int)resp.StatusCode;
                    return code == 200 || code == 206;
                }
            }
            catch (WebException ex)
            {
                // Data the service refuses would be refused again: drop it.
                HttpWebResponse hr = ex.Response as HttpWebResponse;
                return hr != null && hr.StatusCode == HttpStatusCode.BadRequest;
            }
            catch (Exception) { return false; }
        }
    }

    // The question, asked once: send anonymous usage data, or not. Closing the window is No thanks.
    public sealed class UsageAskForm : PageForm
    {
        public bool TurnOn;

        public UsageAskForm(Theme t) : base(UsageText.Title, t)
        {
            Size = new Size(Dpi.S(760), Dpi.S(470));
            Add(new SectionTitle("Send anonymous usage data?"));
            Add(new SettingRow(Glyphs.Info, "Why TrackVice asks", UsageText.Why, null));
            Add(new SettingRow(Glyphs.Shield, "What is sent, and what never is", UsageText.What, null));
            Add(new SettingRow(Glyphs2.Settings, "Off until you say yes", "This question comes once. " + UsageText.Off, null));
            bClose.Text = "No thanks";
            bClose.Primary = false;
            AddFooterButton("Turn on", true, delegate { TurnOn = true; DialogResult = DialogResult.OK; Close(); });
            AddFooterButton("What is sent", false, delegate { using (UsageForm f = new UsageForm(CurrentTheme, Telemetry.Data, Telemetry.ShotDemo ? UsageData.SampleId : null)) f.ShowDialog(this); });
        }
    }

    // Settings > What is sent: the exact text of the next message, and the install ID.
    public sealed class UsageForm : PageForm
    {
        readonly string json;
        FlatButton copyButton;

        public UsageForm(Theme t, UsageData data, string sampleId) : base("What usage data holds", t)
        {
            Size = new Size(Dpi.S(1000), Dpi.S(760));
            string id;
            bool today;
            json = data.Preview(DateTime.UtcNow, out id, out today);
            if (sampleId != null) id = sampleId;
            bool on = data.IsOn || sampleId != null;
            Add(new SectionTitle("What is sent"));
            Add(new SettingRow(Glyphs.Info, "Why TrackVice asks", UsageText.Why, null));
            SettingRow idRow = new SettingRow(Glyphs.Shield, "Your anonymous install ID", on
                ? "A random number made when you turned usage data on. It is not made from anything on this PC, and it is deleted when you turn usage data off."
                : "Usage data is off, so there is no ID. A random one is made when you turn it on. The text below uses an empty one as an example.", null);
            idRow.Value = on ? id : "none";
            Add(idRow);
            Add(new SectionTitle(today ? "The message for today, as it would be sent tomorrow" : "The next message, exactly as it is sent"));
            SettingRow msg = new SettingRow(Glyphs.Log, "The message", json, null);
            msg.MonoDesc = true;
            Add(msg);
            Add(new SectionTitle("Details"));
            Add(new SettingRow(Glyphs.Shield, "What is sent, and what never is", UsageText.What + " Nothing is sent from a screenshot run, on the command line, as the agent, as SYSTEM, in Windows PE, during Windows setup or the ESP, or while a task sequence runs.", null));
            Add(new SettingRow(Glyphs.Info, "To the author of TrackVice, over HTTPS", on
                ? "Sent once a day, 20 seconds after TrackVice starts, for each earlier day that has not been sent. A crash is sent at the next start. If sending fails, TrackVice tries again at the next start and drops days older than " + UsageData.KeepDays + " days. The address of your PC is not stored: every message says so to the service that receives it."
                : "Nothing is sent while usage data is off. The counts above are empty because nothing is counted.", null));
            copyButton = AddFooterButton("Copy the text", false, delegate { copyButton.Text = Menus.Copy(json) ? "Copied" : "Clipboard busy"; });
        }
    }
}
