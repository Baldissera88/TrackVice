namespace TrackVice
{
    using System;
    using System.Collections.Generic;

    // One place device progress can go, as a setup guide shows it: a name, one sentence, what the customer must have,
    // what you get, and what sits on a device. Text only; the steps of each are elsewhere.
    public sealed class Destination
    {
        public string Id = "", Name = "", Summary = "";
        public readonly List<string> Needs = new List<string>();
        public readonly List<string> Gives = new List<string>();
        // What you do not get, compared with the agent and Azure Blob storage. Empty for that one.
        public readonly List<string> Missing = new List<string>();
        // What a device holds that could be misused if it were copied off the device, in one sentence.
        public string SecretOnDevice = "";
        // True when the TrackVice agent runs on the devices. False when nothing of TrackVice is installed.
        public bool Agent;
        // The agent updates itself from a signed agent/latest.json, and Collect diagnostics works. UpdatesFrom says
        // where the new versions and the requests come from.
        public bool SelfUpdate, Diagnostics;
        public string UpdatesFrom = "";
        // A customer code goes into the platform script (Add customer). False: nothing of TrackVice is on the devices.
        public bool CustomerCode;
        // One line each for a first page: what it needs (Short) and what you get (ShortGives).
        public string Short = "", ShortGives = "";
        // False for a place that was looked at and not built. Why says why, in one sentence.
        public bool Available = true;
        public string Why = "";
    }

    // The places device progress can go. Pure: no network, no settings. A setup guide lists Offered() and starts the
    // steps of the one picked by its Id.
    public static class DeviceDestinations
    {
        public const string Azure = "azure-blob", Share = "share", IntuneStatus = "intune-status", Receiver = "receiver", SharePoint = "sharepoint", PresignedHttps = "presigned-https";

        static Destination D(string id, string name, string summary, bool agent, string secret)
        {
            Destination d = new Destination();
            d.SelfUpdate = d.Diagnostics = d.CustomerCode = agent;
            d.UpdatesFrom = agent ? "Hosted storage" : "";
            d.Id = id;
            d.Name = name;
            d.Summary = summary;
            d.Agent = agent;
            d.SecretOnDevice = secret;
            return d;
        }

        public static List<Destination> All()
        {
            List<Destination> l = new List<Destination>();

            Destination a = D(Azure, "Azure Blob storage", "The agent uploads every few seconds to a storage account in Azure, and you see each device live from anywhere.", true,
                "An upload link that can add and overwrite files in one container, and nothing else. It cannot read or list.");
            a.Needs.Add("An Azure subscription where a storage account can be made");
            a.Needs.Add("Intune, to deploy the agent as a platform script");
            a.Gives.Add("Live progress, log lines and timings, over the internet");
            a.Gives.Add("Agent updates and Collect diagnostics");
            a.Short = "An Azure subscription for a storage account.";
            a.ShortGives = "Live progress with log lines, over the internet.";
            l.Add(a);

            Destination s = D(Share, "File share", "The agent writes to a folder on a server in your network, for devices that are on the network while they install.", true,
                "Nothing: the device writes with its own computer account.");
            s.Needs.Add("A file share the computer accounts of the devices can write to");
            s.Needs.Add("Devices on the company network or VPN while they install");
            s.Gives.Add("Live progress, log lines and timings");
            s.Gives.Add("Agent updates and Collect diagnostics");
            s.Missing.Add("Nothing for devices on the internet, such as Autopilot at home");
            s.UpdatesFrom = "Hosted storage, or a share";
            s.Short = "A file share the devices reach while they install.";
            s.ShortGives = "Live progress with log lines, on the company network.";
            l.Add(s);

            Destination i = D(IntuneStatus, "Status through Intune", "A small Intune remediation reports each device's progress once an hour, and TrackVice reads it from Intune.", false,
                "Nothing: the script holds no key, no link and no customer value.");
            i.Needs.Add("Intune Remediations: Windows Enterprise E3/E5 (M365 F3, E3, E5), Education A3/A5, or VDA");
            i.Needs.Add("An Intune administrator to add the remediation once");
            i.Gives.Add("Which apps and platform scripts are done, running or failed, with error codes");
            i.Gives.Add("The parts of the Enrollment Status Page, for every device, over the internet");
            i.Missing.Add("Not live: once an hour, and nothing while the device is off");
            i.Missing.Add("No log lines, timings, downloads or restarts");
            i.Missing.Add("No agent, so no agent updates and no diagnostics requests");
            i.Short = "Intune Remediations: Windows Enterprise E3/E5, Education A3/A5 or VDA.";
            i.ShortGives = "The status of each device's apps and setup steps, about once an hour. No storage, and nothing secret on the devices.";
            l.Add(i);

            Destination r = D(Receiver, "Your own web server", "The agent uploads over https to a web server the customer runs, such as nginx with the configuration TrackVice writes.", true,
                "An upload token that can only add and overwrite files in two folders. It cannot read, list or delete.");
            r.Needs.Add("A server on the internet with https and a certificate, such as nginx");
            r.Needs.Add("Someone who runs it: updates, disk space, backups");
            r.Gives.Add("Live progress, log lines and timings, as with Azure");
            r.Gives.Add("Agent updates and Collect diagnostics, through Hosted storage as before");
            r.Missing.Add("Agents before 2.2 upload without the summary, so the list reads their sessions");
            r.Short = "A web server of the customer's own, such as nginx, with https.";
            r.ShortGives = "Live progress with log lines, over the internet, without Azure.";
            l.Add(r);

            Destination sp = D(SharePoint, "SharePoint or OneDrive", "The agent would upload to a document library through Microsoft Graph.", true,
                "An app secret or certificate that can read, change and delete every file in the site, from every device.");
            sp.Needs.Add("An app registration with Sites.Selected and write access to one site");
            sp.Gives.Add("What Azure Blob storage gives");
            sp.Missing.Add("Not built");
            sp.Available = false;
            sp.SelfUpdate = sp.Diagnostics = sp.CustomerCode = false;
            sp.UpdatesFrom = "";
            sp.Why = "Write access to a site includes reading and deleting every device's files, and the secret would be on every device, so it is not safe enough.";
            l.Add(sp);

            Destination p = D(PresignedHttps, "S3 or other pre-signed links", "The agent would upload to Amazon S3, Cloudflare R2 or similar with pre-signed links.", true,
                "Upload links that each name one file and stop working within 7 days.");
            p.Needs.Add("A bucket and a service that hands out new links");
            p.Gives.Add("Progress over the internet");
            p.Missing.Add("Not built");
            p.Available = false;
            p.SelfUpdate = p.Diagnostics = p.CustomerCode = false;
            p.UpdatesFrom = "";
            p.Why = "A pre-signed link names one file and lasts 7 days at most, so every device needs a service that hands out new links, and listing needs a key of its own.";
            l.Add(p);
            return l;
        }

        // The places a setup guide offers, in the order to show them.
        public static List<Destination> Offered()
        {
            return All().FindAll(delegate (Destination d) { return d.Available; });
        }

        public static Destination Find(string id)
        {
            foreach (Destination d in All()) if (string.Equals(d.Id, id, StringComparison.Ordinal)) return d;
            return null;
        }
    }
}
