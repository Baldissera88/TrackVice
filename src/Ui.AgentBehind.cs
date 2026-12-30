namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Threading;
    using System.Windows.Forms;

    // The banner after an update of TrackVice for customers with storage of their own (AgentBehind). It uses the bar of
    // the Publish banner; its button opens Publish agent update for those customers and publishes nothing by itself.
    public sealed partial class MainForm
    {
        bool customersBanner;

        bool customersWatch;

        // At start. Not in the demo or a picture, and not where the Help pages that go online are off (FeedbackGate).
        void CheckCustomerStorages()
        {
            if (start.Shot != null || start.Demo != null || FeedbackBlocked() != null) return;
            if (!SemVer.IsValid(YourStorageUi.RunningVersion)) return;
            if (!customersWatch)
            {
                customersWatch = true;
                UpdateLocations.AfterPublish += PublishedForCustomers;
                // Another customer is taken into use: its share may be read now, and only its share.
                EventHandler<CustomerSwitch> switched = delegate
                {
                    try
                    {
                        if (IsDisposed || Disposing || !IsHandleCreated) return;
                        BeginInvoke((MethodInvoker)delegate { Safe.Run(delegate { if (!IsDisposed && !Disposing) ReadCustomerStorages(); }); });
                    }
                    catch (Exception) { }
                };
                CustomerUi.Switched += switched;
                FormClosed += delegate { UpdateLocations.AfterPublish -= PublishedForCustomers; CustomerUi.Switched -= switched; };
            }
            ReadCustomerStorages();
        }

        // Reads what was not read for this version: storage behind an https link, and the share of the customer in use.
        // The shares of the other customers are not touched (AgentBehind.TakeUnasked). The reading is done away from the window.
        void ReadCustomerStorages()
        {
            string running = YourStorageUi.RunningVersion;
            List<UpdateLocation> places;
            try { places = UpdatePlacesUi.Build(); }
            catch (Exception) { return; }
            AgentBehind kept = AgentBehind.Parse(Prefs.Get(AgentBehind.Pref, ""));
            kept.For(running);
            List<UpdateLocation> ask = kept.TakeUnasked(places, CustomerUi.CurrentName);
            Prefs.Set(AgentBehind.Pref, kept.Text());
            if (ask.Count == 0) { SayCustomersBehind(places, kept); return; }
            string key = UpdatePlacesUi.PublicKeyOrNull();
            HttpWeb web = new HttpWeb();
            web.TimeoutMs = AgentBehind.TimeoutMs;
            Func<string, ISessionStore> open = UpdateLocations.OpenWith(web);
            Thread th = new Thread(delegate ()
            {
                List<UpdateLocation> got;
                try { got = AgentBehind.Read(ask, open, key, AgentBehind.TimeoutMs); }
                catch (Exception) { return; }
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        Safe.Run(delegate
                        {
                            if (IsDisposed || Disposing) return;
                            AgentBehind now = AgentBehind.Parse(Prefs.Get(AgentBehind.Pref, ""));
                            now.Record(got);
                            Prefs.Set(AgentBehind.Pref, now.Text());
                            // The customers as they are now: one that was removed or renamed while the storages were
                            // read is not named.
                            SayCustomersBehind(UpdatePlacesUi.Build(), now);
                        });
                    });
                }
                catch (Exception) { }
            });
            th.IsBackground = true;
            th.Start();
        }

        // After a publish from any window: what the places hold now.
        void PublishedForCustomers(string summary)
        {
            Safe.Run(delegate
            {
                List<UpdateLocation> places = UpdatePlacesUi.Build();
                AgentBehind kept = AgentBehind.Parse(Prefs.Get(AgentBehind.Pref, ""));
                kept.Record(places);
                Prefs.Set(AgentBehind.Pref, kept.Text());
                if (!customersBanner) return;
                if (kept.Shown(places)) SayCustomersBehind(places, kept);
                else publishBanner.Say(summary, false, "Close");
            });
        }

        void SayCustomersBehind(List<UpdateLocation> places, AgentBehind kept)
        {
            if (!kept.Shown(places)) return;
            customersBanner = true;
            MakePublishBanner();
            publishBanner.PublishButton.Text = "Update\u2026";
            publishBanner.PublishButton.AutoWidth();
            publishBanner.Say(kept.Banner(places), true, "Later");
            // The explanation of this bar is the one of Hosted storage; the Publish window has its own.
            publishBanner.HideExplain();
            publishBanner.Visible = true;
        }

        void PublishForCustomers()
        {
            AgentBehind kept = AgentBehind.Parse(Prefs.Get(AgentBehind.Pref, ""));
            using (PublishDialog d = PublishDialog.ForCustomers(theme, kept.Customers(UpdatePlacesUi.Build()))) d.ShowDialog(this);
        }

        void LaterForCustomers()
        {
            AgentBehind kept = AgentBehind.Parse(Prefs.Get(AgentBehind.Pref, ""));
            kept.Later = kept.Running;
            Prefs.Set(AgentBehind.Pref, kept.Text());
        }

        // For the picture: three made-up customers, two of them behind.
        void ShotCustomersBehind()
        {
            List<UpdateLocation> places = new List<UpdateLocation>();
            AgentBehind kept = new AgentBehind();
            kept.For(YourStorageUi.RunningVersion);
            foreach (string name in new string[] { "Contoso", "Fabrikam", "Northwind Traders" })
            {
                UpdateLocation p = new UpdateLocation();
                p.Key = name;
                p.Confirmed = true;
                p.ReadLink = "demo";
                p.Customers.Add(name);
                places.Add(p);
            }
            kept.Take(places);
            foreach (UpdateLocation p in places)
            {
                p.State = UpdateState.Published;
                p.Version = "3.1.0";
            }
            kept.Record(places);
            SayCustomersBehind(places, kept);
        }
    }
}
