namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.Security.Cryptography;
    using System.Text;

    // agent/live.json: signed text, every rule of the agent, and that no other signed file is ever one.
    public static class LiveViewSettingsTests
    {
        static readonly DateTime Now = new DateTime(2026, 12, 10, 8, 45, 0, DateTimeKind.Utc);
        const string Key = "VHJhY2tWaWNlIExpdmUgdGVzdCBrZXkgLSBub3QgYSByZWFsIGtleSEh";
        const string Ep = "https://contosotrackvice.blob.core.windows.net/";
        const string Read = "https://contosotrackvice.blob.core.windows.net/trackvice-agent?si=agent-read-2&spr=https&sv=2022-11-02&sr=c&sig=x";
        const string Upload = "https://contosotrackvice.blob.core.windows.net/trackvice?si=upload-2&spr=https&sv=2022-11-02&sr=c&sig=x";

        public static void Run()
        {
            using (RSACryptoServiceProvider key = UpdateKeys.Create())
            using (RSACryptoServiceProvider other = UpdateKeys.Create())
            {
                Payload();
                Signed(key, other);
                Uploads();
            }
        }

        static LiveViewSettings Make()
        {
            LiveViewSettings s = new LiveViewSettings();
            s.Upload = LiveViewSas.Upload(Ep, "contosotrackvice", "live-up-1", Now.AddMinutes(-15), Now.AddYears(2), Now, Key);
            s.Salt = "q83vEjRWeJCrze8SNFZ4kA";
            s.Org = "Contoso & Søn";
            s.SharedBy = "Contoso IT Service Desk";
            s.PublishedUtc = Now;
            return s;
        }

        static void Payload()
        {
            LiveViewSettings s = Make();
            string p = Encoding.UTF8.GetString(s.Payload());
            string[] lines = p.Split('\n');
            T.Eq("TrackVice live view settings", lines[0], "live.json: the title line");
            T.Eq(13, lines.Length, "live.json: 12 lines and a trailing newline");
            T.Eq("", lines[12], "live.json: ends with a newline");
            T.Eq("live=on", lines[1], "live.json: live");
            T.Eq("upload=" + s.Upload, lines[2], "live.json: the exact link");
            T.Eq("salt=q83vEjRWeJCrze8SNFZ4kA", lines[3], "live.json: salt");
            T.Eq("user=hide", lines[4], "live.json: user hidden by default");
            T.Eq("device=show", lines[5], "live.json: device shown by default");
            T.Eq("details=off", lines[6], "live.json: details off by default");
            T.Eq("interval=15", lines[7], "live.json: interval 15");
            T.Eq("org=Contoso%20%26%20S%C3%B8n", lines[8], "live.json: org escaped");
            T.Eq("sharedby=Contoso%20IT%20Service%20Desk", lines[9], "live.json: sharedby escaped");
            T.Eq("history=" + LiveViewPage.Sha256(new byte[0]), lines[10], "live.json: the SHA-256 of the history");
            T.Eq("published=2026-12-10T08:45:00Z", lines[11], "live.json: published");
            T.Check(p.IndexOf('\r') < 0, "live.json: \\n line ends only");
        }

        static void Signed(RSACryptoServiceProvider key, RSACryptoServiceProvider other)
        {
            string pub = UpdateKeys.PublicKey(key);
            LiveViewSettings s = Make();
            s.Sign(key);
            byte[] json = s.ToJson();
            T.Check(json.Length <= LiveViewContract.MaxSettings, "live.json: at most 8 KiB");
            LiveViewSettings got;
            T.Eq(null, LiveViewSettings.Refuse(json, pub, DateTime.MinValue, Read, Upload, Now, out got), "live.json: a signed file is followed");
            T.Check(got != null && got.On && got.Org == "Contoso & Søn" && got.Interval == 15, "live.json: values read back");
            T.Check(LiveViewSettings.Refuse(json, UpdateKeys.PublicKey(other), DateTime.MinValue, Read, Upload, Now, out got) != null, "live.json: another key is refused");
            T.Check(LiveViewSettings.Refuse(json, pub, Now.AddSeconds(1), Read, Upload, Now, out got).Contains("older"), "live.json: an older file put back is refused");
            T.Eq(null, LiveViewSettings.Refuse(json, pub, Now, Read, Upload, Now, out got), "live.json: the same file again is fine");
            // Any changed value fails the signature.
            string text = Encoding.UTF8.GetString(json);
            string[][] changes = {
                new string[] { "\"live\":\"on\"", "\"live\":\"off\"" }, new string[] { "\"user\":\"hide\"", "\"user\":\"full\"" }, new string[] { "\"device\":\"show\"", "\"device\":\"hash\"" },
                new string[] { "\"details\":\"off\"", "\"details\":\"on\"" }, new string[] { "\"interval\":15", "\"interval\":10" }, new string[] { "\"org\":\"Contoso", "\"org\":\"Kontoso" },
                new string[] { "\"sharedby\":\"Contoso", "\"sharedby\":\"Xontoso" }, new string[] { "\"salt\":\"q83v", "\"salt\":\"r83v" }, new string[] { "2026-12-10T08:45:00Z\",\"signature", "2026-12-10T08:46:00Z\",\"signature" },
                new string[] { "live-up-1", "live-up-2" } };
            foreach (string[] c in changes)
            {
                T.Check(text.Contains(c[0]), "live.json: the text has " + c[0]);
                T.Check(LiveViewSettings.Refuse(Encoding.UTF8.GetBytes(text.Replace(c[0], c[1])), pub, DateTime.MinValue, Read, Upload, Now, out got) != null, "live.json: a changed line fails: " + c[1]);
            }
            T.Check(LiveViewSettings.Refuse(Encoding.UTF8.GetBytes(text.Replace("{\"live\"", "{\"extra\":1,\"live\"")), pub, DateTime.MinValue, Read, Upload, Now, out got) != null, "live.json: an unknown field is refused");
            LiveViewSettings h = Make();
            h.History = "[{\"k\":\"Autopilot\",\"p\":\"\",\"u\":\"\",\"n\":5,\"t\":2400,\"lo\":2000,\"hi\":3000,\"r\":1,\"rs\":120,\"ph\":{},\"it\":{}}]";
            h.Sign(key);
            string ht = Encoding.UTF8.GetString(h.ToJson());
            T.Eq(null, LiveViewSettings.Refuse(h.ToJson(), pub, DateTime.MinValue, Read, Upload, Now, out got), "live.json: with a history");
            T.Eq(1, LiveViewHistory.Parse(got.History).Count, "live.json: the history reads back");
            T.Check(LiveViewSettings.Refuse(Encoding.UTF8.GetBytes(ht.Replace("2400", "9999")), pub, DateTime.MinValue, Read, Upload, Now, out got) != null, "live.json: a changed history fails the signature");
            T.Check(LiveViewSettings.Refuse(new byte[9000], pub, DateTime.MinValue, Read, Upload, Now, out got) != null, "live.json: too large");
            T.Check(LiveViewSettings.Refuse(Encoding.UTF8.GetBytes("not json"), pub, DateTime.MinValue, Read, Upload, Now, out got) != null, "live.json: not JSON");
            // Values outside the lists are refused even when signed.
            foreach (Action<LiveViewSettings> bad in new Action<LiveViewSettings>[] {
                delegate (LiveViewSettings x) { x.User = "upn"; }, delegate (LiveViewSettings x) { x.Device = "x"; }, delegate (LiveViewSettings x) { x.Details = "yes"; },
                delegate (LiveViewSettings x) { x.Interval = 5; }, delegate (LiveViewSettings x) { x.Interval = 121; }, delegate (LiveViewSettings x) { x.Salt = "short"; },
                delegate (LiveViewSettings x) { x.Org = new string('o', 61); }, delegate (LiveViewSettings x) { x.Live = "maybe"; } })
            {
                LiveViewSettings b = Make();
                bad(b);
                b.Sign(key);
                T.Check(LiveViewSettings.Refuse(b.ToJson(), pub, DateTime.MinValue, Read, Upload, Now, out got) != null, "live.json: a signed but bad value is refused");
            }
            // Off: no upload link is needed.
            LiveViewSettings off = Make();
            off.Live = "off";
            off.Upload = "";
            off.Sign(key);
            T.Eq(null, LiveViewSettings.Refuse(off.ToJson(), pub, DateTime.MinValue, Read, Upload, Now, out got), "live.json: off is followed");
            T.Check(!got.On, "live.json: and is off");
            // Other signed files of TrackVice are never live.json, and live.json is never one of them.
            AgentSettings st = AgentSettings.Make(true, Now);
            st.Sign(key);
            T.Check(LiveViewSettings.Refuse(st.ToJson(), pub, DateTime.MinValue, Read, Upload, Now, out got) != null, "live.json: a signed settings.json is not live.json");
            LiveViewSettings forged = Make();
            forged.Signature = st.Signature;
            T.Check(LiveViewSettings.Refuse(forged.ToJson(), pub, DateTime.MinValue, Read, Upload, Now, out got) != null, "live.json: the signature of settings.json does not fit");
            AgentSettings asSettings;
            T.Check(AgentSettings.Refuse(json, pub, DateTime.MinValue, out asSettings) != null, "settings.json: a signed live.json is not settings.json");
            UpdateManifest m;
            try { m = UpdateManifest.Parse(json); }
            catch (Exception) { m = null; }
            bool manifest = false;
            try { manifest = m != null && m.Problem() == null && m.Verify(pub); } catch (Exception) { manifest = false; }
            T.Check(!manifest, "latest.json: a signed live.json is not latest.json");
            T.Eq(0, LiveViewSettings.Whole(new DateTime(2026, 1, 1, 0, 0, 0, 640, DateTimeKind.Utc)).Millisecond, "live.json: whole seconds");
        }

        static void Uploads()
        {
            string up = LiveViewSas.Upload(Ep, "contosotrackvice", "live-up-1", Now.AddMinutes(-15), Now.AddYears(2), Now, Key);
            T.Eq(null, LiveViewSettings.CheckUpload(up, Read, Upload, Now), "upload: good");
            T.Check(LiveViewSettings.CheckUpload(up.Replace("https://", "http://"), Read, Upload, Now) != null, "upload: https only");
            T.Check(LiveViewSettings.CheckUpload(up.Replace("contosotrackvice.blob", "evil.blob"), Read, Upload, Now) != null, "upload: another account is refused");
            T.Check(LiveViewSettings.CheckUpload(up, Read.Replace("contosotrackvice.blob", "other.blob"), Upload, Now) != null, "upload: must match the agent-read account");
            T.Check(LiveViewSettings.CheckUpload(up, Read, Upload.Replace("contosotrackvice.blob", "other.blob"), Now) != null, "upload: must match the session upload account");
            T.Check(LiveViewSettings.CheckUpload(up, Read, "\\\\fs01\\share", Now) != null, "upload: a share upload has no live view");
            T.Check(LiveViewSettings.CheckUpload(up.Replace("/trackvice-live?", "/trackvice?"), Read, Upload, Now) != null, "upload: the container trackvice-live only");
            T.Check(LiveViewSettings.CheckUpload(up.Replace("/trackvice-live?", "/trackvice-live/d/x.json?"), Read, Upload, Now) != null, "upload: not a blob");
            T.Check(LiveViewSettings.CheckUpload(up + "&sp=rwdl", Read, Upload, Now) != null, "upload: no other field");
            T.Check(LiveViewSettings.CheckUpload(up.Replace("&sr=c", "&sr=b"), Read, Upload, Now) != null, "upload: sr=c");
            T.Check(LiveViewSettings.CheckUpload(up.Replace("live-up-1", "live-dev-1"), Read, Upload, Now) != null, "upload: a live-up policy");
            T.Check(LiveViewSettings.CheckUpload(up.Replace("spr=https", "spr=https%2Chttp"), Read, Upload, Now) != null, "upload: https only in the SAS");
            T.Check(LiveViewSettings.CheckUpload(up, Read, Upload, Now.AddYears(3)) != null, "upload: an expired link");
            T.Check(LiveViewSettings.CheckUpload(up.Replace("?sv=", "?sv=x&sv="), Read, Upload, Now) != null, "upload: a field twice");
            T.Check(LiveViewSettings.CheckUpload("https://user@contosotrackvice.blob.core.windows.net/trackvice-live?" + up.Split('?')[1], Read, Upload, Now) != null, "upload: no user info");
        }
    }
}
