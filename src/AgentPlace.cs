namespace TrackVice
{
    using System;
    using System.Globalization;
    using System.Security.Cryptography;

    // What is in a customer's update place (trackvice-agent of a storage account) against the TrackVice running here.
    public enum PlaceFound
    {
        // agent/latest.json is not there.
        Nothing,
        // An older version, signed with the update key of this PC.
        Older,
        // This version, with its exe.
        Same,
        // This version, but its exe is not there (or not whole): devices cannot install it.
        NoExe,
        // A newer version: kept, TrackVice never publishes an older one over it.
        Newer,
        // latest.json is signed with another update key.
        OtherKey,
        // latest.json cannot be used by any agent: it cannot be read, has no signature, or is signed with this PC's key
        // but its fields are wrong. Republished without a question: no agent can follow it as it is.
        Damaged
    }

    // What was found in one place, and what was done there. Line is the one sentence the guide, Check my setup and
    // New links show.
    public sealed class PlaceLook
    {
        public PlaceFound Found;
        // The version in latest.json, when it is one TrackVice writes. Empty otherwise.
        public string Version = "";
        public string Running = "";
        public string Where = "";
        // The place is Hosted storage: it holds the agents of every customer, so another key there is never replaced.
        public bool Hosted;
        // The running version was published there now.
        public bool Published;
        public string Line = "";

        // Publishing the running version there needs no question: nothing, older, or this version without its exe.
        public bool Behind
        {
            get { return Found == PlaceFound.Nothing || Found == PlaceFound.Older || Found == PlaceFound.NoExe || Found == PlaceFound.Damaged; }
        }

        // The version the devices get from there now, or empty.
        public string DevicesGet
        {
            get { return Published ? Running : Found == PlaceFound.Nothing || Found == PlaceFound.Damaged ? "" : Version; }
        }

        // Signed with another key, with a version newer than the running one: replacing it is a downgrade.
        public bool OtherIsNewer
        {
            get { return Found == PlaceFound.OtherKey && SemVer.IsValid(Version) && SemVer.IsValid(Running) && SemVer.Compare(Version, Running) > 0; }
        }
    }

    // Brings a customer's update place up to the running TrackVice: the guide (Set up a customer, Storage), New links
    // and the Publish button of Check my setup use it, so a place made by an older TrackVice never keeps giving new
    // devices an old agent. A newer version is never replaced. latest.json signed with another key is replaced only
    // when the person said so: the agents installed with that key then stop updating from there, while new devices
    // with a customer code made on this PC need this PC's key.
    public static class AgentPlace
    {
        public const string AskTitle = "Another update signature";
        // The Code of the SetupException Ensure throws for latest.json signed with another update key: the guide asks
        // AskReplace and runs again with replaceOtherKey.
        public const string OtherKeyCode = "TrackViceOtherUpdateKey";

        public static SetupException OtherKeyError(PlaceLook p)
        {
            return new SetupException(OtherKeyText(p.Where, p.Version), 0, OtherKeyCode);
        }

        public static bool IsOtherKey(Exception ex)
        {
            SetupException s = ex as SetupException;
            return s != null && s.Code == OtherKeyCode;
        }

        // Reads latest.json and, when it is this version, whether its exe is there. Throws StoreException when the place
        // cannot be read.
        public static PlaceLook Look(WebContainer box, string publicKey, string running, string where)
        {
            byte[] have = box.Find(UpdateManifest.Name, UpdateManifest.MaxJson);
            return Judge(have, delegate (string blob, long size) { return box.Exists(blob, size); }, publicKey, running, where);
        }

        // What latest.json says against running. exeThere is asked only for this version: whether the blob is there with
        // that size.
        public static PlaceLook Judge(byte[] manifest, Func<string, long, bool> exeThere, string publicKey, string running, string where)
        {
            PlaceLook p = new PlaceLook();
            p.Running = running ?? "";
            p.Where = where ?? "";
            if (manifest == null) { p.Found = PlaceFound.Nothing; return p; }
            UpdateManifest m;
            try { m = UpdateManifest.Parse(manifest); }
            catch (Exception) { p.Found = PlaceFound.Damaged; return p; }
            p.Version = SemVer.IsValid(m.Version) ? m.Version : "";
            byte[] sig = null;
            try { if (!string.IsNullOrEmpty(m.Signature)) sig = Convert.FromBase64String(m.Signature); }
            catch (FormatException) { sig = null; }
            if (sig == null || sig.Length == 0) { p.Found = PlaceFound.Damaged; return p; }
            bool signed;
            try { signed = !string.IsNullOrEmpty(publicKey) && m.Verify(publicKey); }
            catch (Exception) { signed = false; }
            if (!signed) { p.Found = PlaceFound.OtherKey; return p; }
            // Signed here, but not something an agent can install.
            if (m.Problem() != null || p.Version.Length == 0) { p.Found = PlaceFound.Damaged; return p; }
            int c = SemVer.IsValid(running) ? SemVer.Compare(p.Version, running) : 0;
            if (c > 0) p.Found = PlaceFound.Newer;
            else if (c < 0) p.Found = PlaceFound.Older;
            else
            {
                bool there;
                try { there = exeThere == null || exeThere(m.Blob, m.Size); }
                catch (StoreException) { there = true; }
                p.Found = there ? PlaceFound.Same : PlaceFound.NoExe;
            }
            return p;
        }

        // Looks at the place and publishes the running version there when it is behind, or signed with another key and
        // replaceOtherKey is set; otherwise such a place is left as it is (Found OtherKey, not Published) and the caller
        // asks (OtherKeyError). Throws StoreException when the place cannot be read or written. exe null or no version: only looks.
        public static PlaceLook Ensure(WebContainer box, byte[] exe, string running, RSACryptoServiceProvider key, DateTime nowUtc, bool replaceOtherKey, string where)
        {
            return Ensure(box, box, exe, running, key, nowUtc, replaceOtherKey, where);
        }

        // The same with a link that reads (Read) and one that publishes (Create and Write), as the saved links are.
        public static PlaceLook Ensure(WebContainer read, ISessionStore box, byte[] exe, string running, RSACryptoServiceProvider key, DateTime nowUtc, bool replaceOtherKey, string where)
        {
            PlaceLook p = Look(read, UpdateKeys.PublicKey(key), running, where);
            bool go = p.Behind || (p.Found == PlaceFound.OtherKey && replaceOtherKey);
            if (go && exe != null && SemVer.IsValid(running))
            {
                UpdatePublisher.Publish(box, exe, running, key, nowUtc);
                p.Published = true;
            }
            p.Line = LineFor(p);
            return p;
        }

        // The one sentence for what was found and done.
        public static string LineFor(PlaceLook p)
        {
            string at = p.Where.Length > 0 ? " in " + p.Where : "";
            if (p.Published)
            {
                switch (p.Found)
                {
                    case PlaceFound.Older: return "TrackVice " + p.Running + " replaced " + p.Version + at + ", so new devices install " + p.Running + " and the agents there update to it.";
                    case PlaceFound.Damaged: return "TrackVice " + p.Running + " is there for the devices" + at + " again: " + UpdateManifest.Name + " there was damaged, so no device could install from it.";
                    case PlaceFound.NoExe: return "TrackVice " + p.Running + " is there for the devices" + at + " again: its exe was missing, so devices could not install it.";
                    case PlaceFound.OtherKey: return "TrackVice " + p.Running + " is there for the devices" + at + ", signed by this PC, in place of " + (p.Version.Length > 0 ? p.Version : "a version") + " signed with another signature.";
                    default: return "TrackVice " + p.Running + " is there for the devices" + at + ".";
                }
            }
            switch (p.Found)
            {
                case PlaceFound.Same: return "TrackVice " + p.Running + " is there for the devices" + at + " already.";
                case PlaceFound.Newer: return "TrackVice " + p.Version + " is there for the devices" + at + ", newer than " + p.Running + " on this PC. It is kept: TrackVice never puts an older version there.";
                case PlaceFound.OtherKey: return OtherKeyText(p.Where, p.Version) + (p.Hosted ? " Hosted storage holds the agents of every customer, so TrackVice does not replace it: run Update the agents on the PC that has that signature." : "");
                case PlaceFound.Damaged: return UpdateManifest.Name + at + " is damaged, so no device can install from it.";
                case PlaceFound.Nothing: return "Nothing is there for the devices" + at + ".";
                default: return "TrackVice " + p.Version + " is there for the devices" + at + "; this PC runs " + p.Running + ".";
            }
        }

        public static string OtherKeyText(string where, string version)
        {
            return UpdateManifest.Name + (string.IsNullOrEmpty(where) ? "" : " in " + where) + (string.IsNullOrEmpty(version) ? "" : " (TrackVice " + version + ")")
                + " " + UpdateLocations.OtherKeyMarker + ", so devices with a customer code made here would refuse it.";
        }

        // The question before latest.json signed with another key is replaced. found is OtherKeyText. otherVersion is the
        // version there: when it is newer than running, the question says plainly that this is a downgrade.
        public static string AskReplace(string found, string running, string otherVersion)
        {
            bool down = SemVer.IsValid(otherVersion) && SemVer.IsValid(running) && SemVer.Compare(otherVersion, running) > 0;
            return found + "\n\n" + (down ? "This is a downgrade: " + otherVersion + " there is newer than TrackVice " + running + " on this PC. New devices would install the older " + running + ".\n\n" : "")
                + "Put TrackVice " + running + " there, signed by this PC?\n\n"
                + "New devices then install " + running + ". Agents that were installed with the other signature stop updating from there until they get a script made on this PC. "
                + "If another PC updates the agents of this customer, choose No and set up the customer on that PC.";
        }

        // Whether Publish may replace what was found, after the question: never in Hosted storage.
        public static bool MayReplace(PlaceLook p)
        {
            return p != null && p.Found == PlaceFound.OtherKey && !p.Hosted;
        }
    }
}
