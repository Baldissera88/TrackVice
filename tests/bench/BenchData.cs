namespace TrackVice.Bench
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.IO;
    using System.Runtime.Serialization.Json;

    // Synthetic data sized like a big customer, for the speed benches.
    public static class BenchData
    {
        static readonly string[] Phs = { Phases.DevicePreparation, Phases.DeviceSetup, Phases.IntuneApps, Phases.Scripts, Phases.AccountSetup, Phases.Policies };

        // One device with items items and events events. Every 40th item runs, every 97th failed.
        public static Session BigSession(int items, int events, DateTime now)
        {
            Session s = new Session();
            s.Computer = "BENCH-PC-0001";
            s.Mode = "File";
            DateTime t0 = now.AddHours(-3);
            for (int p = 0; p < Phs.Length; p++)
            {
                Phase ph = new Phase();
                ph.Key = Phs[p];
                ph.Name = Phases.Name(Phs[p]);
                ph.Order = p;
                s.Phases.Add(ph);
            }
            for (int k = 0; k < items; k++)
            {
                Item i = new Item();
                i.Key = "app-" + k.ToString("00000", CultureInfo.InvariantCulture);
                i.Name = "Contoso Line of Business App " + k + (k % 3 == 0 ? " with a rather long name for the list" : "");
                i.Kind = k % 5 == 0 ? Kinds.MsiApp : Kinds.Win32App;
                i.PhaseKey = Phs[k % Phs.Length];
                i.Order = k;
                i.FirstUtc = t0.AddSeconds(k * 5);
                i.StartUtc = i.FirstUtc;
                if (k % 40 == 0) { i.State = State.Installing; i.Percent = k % 80 == 0 ? (int?)null : 40; }
                else if (k % 97 == 0) { i.State = State.Failed; i.ExitCode = 1603; i.EndUtc = i.FirstUtc.AddMinutes(2); }
                else if (k % 7 == 0) i.State = State.Pending;
                else { i.State = State.Succeeded; i.EndUtc = i.FirstUtc.AddMinutes(1); }
                i.LastUtc = i.EndUtc ?? now;
                i.Attempts.Add(new Attempt { Index = 1, StartUtc = i.FirstUtc, StateName = i.StateName });
                i.Info.Add(new Pair("ID", Guid.NewGuid().ToString()));
                i.Info.Add(new Pair("Command line", "msiexec /i app" + k + ".msi /qn"));
                s.Items.Add(i);
            }
            for (int e = 0; e < events; e++)
            {
                TEvent ev = new TEvent();
                int k = e % Math.Max(1, items);
                ev.ItemKey = s.Items.Count > 0 ? s.Items[k].Key : null;
                ev.TimeUtc = t0.AddMilliseconds(e * 200.0);
                ev.Source = e % 2 == 0 ? "IntuneManagementExtension.log" : "AppWorkload.log";
                ev.Severity = e % 50 == 0 ? 2 : e % 17 == 0 ? 1 : 0;
                ev.Text = "[Win32App][ActionProcessor] Event number " + e + " for app " + k + ": detection, download and install progress line";
                ev.StateName = e % 9 == 0 ? "Installing" : null;
                ev.Seq = e;
                ev.Evidence = new Evidence(EvidenceKinds.LogLine, @"C:\ProgramData\Microsoft\IntuneManagementExtension\Logs\AppWorkload.log", e, ev.Text);
                s.Events.Add(ev);
            }
            for (int f = 0; f < 60; f++)
            {
                Finding x = new Finding();
                x.Kind = FindingKinds.Failed;
                x.Severity = f % 3;
                x.Title = "Finding " + f;
                x.TimeUtc = t0.AddMinutes(f);
                s.Findings.Add(x);
            }
            s.Rebuild();
            return s;
        }

        public static string HistoryJson(int bytes)
        {
            HistoryDoc d = new HistoryDoc();
            int n = 0;
            Random r = new Random(1);
            for (int key = 0; key < DeploymentHistory.MaxKeys; key++)
            {
                HistoryKeyDoc kd = new HistoryKeyDoc();
                string cust = "Customer " + (key % 50).ToString("00", CultureInfo.InvariantCulture);
                string prof = "Profile " + key;
                kd.Key = DeploymentHistory.KeyOf(cust, "Autopilot", prof);
                for (int run = 0; run < DeploymentHistory.MaxPerKey; run++)
                {
                    HistoryRun hr = new HistoryRun();
                    hr.Id = "run-" + (n++);
                    hr.Customer = cust;
                    hr.Kind = "Autopilot";
                    hr.Profile = prof;
                    hr.EndUtc = DateTime.UtcNow.AddDays(-run);
                    hr.Total = 1800 + r.Next(1200);
                    for (int v = 0; v < 6; v++) hr.Phases.Add(new HistoryValue { Key = "phase" + v, Seconds = r.Next(600) });
                    for (int v = 0; v < 20; v++) hr.Items.Add(new HistoryValue { Key = "app-" + v.ToString("00000", CultureInfo.InvariantCulture), Seconds = r.Next(300) });
                    kd.Runs.Add(hr);
                }
                d.Keys.Add(kd);
                if (key % 20 == 19)
                {
                    using (MemoryStream ms = new MemoryStream())
                    {
                        new DataContractJsonSerializer(typeof(HistoryDoc)).WriteObject(ms, d);
                        if (ms.Length >= bytes) break;
                    }
                }
            }
            using (MemoryStream ms = new MemoryStream())
            {
                new DataContractJsonSerializer(typeof(HistoryDoc)).WriteObject(ms, d);
                return System.Text.Encoding.UTF8.GetString(ms.ToArray());
            }
        }
    }
}
