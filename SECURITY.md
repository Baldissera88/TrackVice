# Security

TrackVice has no service and no account. Every address it and the agent talk to, and how to turn each off, is in [Runs inside your own environment](docs/YOUR-ENVIRONMENT.md).

This page is for the one who reviews the design. For an approval, start with the [security summary](docs/SECURITY-SUMMARY.md), one page. What personal data there is, is in the [data protection sheet](docs/DATA-PROTECTION.md).

## Supported versions

Security fixes go into a new release of the newest version. Older versions do not get fixes of their own.

| Version | Fixes |
|---|---|
| The newest release | Yes |
| Older releases | No: update TrackVice, then run Update the agents |

TrackVice updates itself from Settings > Updates or the status bar. Installed agents update themselves within 6 hours after Update the agents, see [New TrackVice versions](docs/AGENT.md#new-trackvice-versions). Agents in an SCCM task sequence get the version of their package. How fixes are announced: [Support and versions](docs/SUPPORT.md).

## Reporting a vulnerability

Please do not open a public issue, discussion or pull request for a vulnerability.

- Report it privately on GitHub: [Report a vulnerability](https://github.com/Baldissera88/TrackVice/security/advisories/new) (the repository's Security tab, private vulnerability reporting).
- Or send an e-mail to dbal.itx@gmail.com.

Say what is affected, the version, and how to reproduce it. Leave out real upload links, viewer links, customer codes, tokens, tenant names and device names; made-up ones are enough. When it is fixed, the release notes say so.

## What the agent does on a device

The agent is TrackVice.exe itself, installed where you choose to install it, by an Intune platform script, a Win32 app or an SCCM task sequence step.

- It copies itself to `C:\Program Files\TrackVice Agent` and registers the scheduled task **TrackVice Agent**, which runs it as SYSTEM.
- It reads the device: the Intune Management Extension and ConfigMgr logs, the Enrollment Status Page registry keys, the Autopilot and MDM event logs and WMI. It does not start, retry or cancel anything.
- It uploads the session, and a zip of the logs, to the one place it was given: a customer's storage container with a link that can add and overwrite files, but not read, list or delete them, a share, or a web server of the customer's own with an upload token that can add and overwrite files. They hold the computer name, the serial number, and the user's name and sign-in name, see [PRIVACY.md](docs/PRIVACY.md#what-the-agent-collects-on-a-device). Passwords, keys and tokens it recognises are masked in the session, in alerts and in the log files in the zip, wherever it uploads to (`/raw-logs` turns the masking of log files off). The MDM diagnostics cab of Collect diagnostics, and the MDM event logs and PolicyVice snapshot of the MDM pack, are uploaded as Windows and PolicyVice made them.
- It replaces itself only with a TrackVice.exe that is named in an `agent/latest.json` signed with the update signature it was installed with, and that has the signed size and SHA-256.
- It collects extra diagnostics only for a request signed with the same key, for that one device and once. A request holds no commands: the agent runs only the fixed Windows tools that [Collect diagnostics](docs/AGENT.md#collect-diagnostics) lists.
- When it sees MDM errors it sends the [MDM pack](docs/AGENT.md#the-mdm-pack) by itself: it exports the two DeviceManagement event channels with `wevtutil`, and they are uploaded without masking. When PolicyVice is installed under Program Files, it also runs `PolicyVice.exe /snapshot` and sends the snapshot. It asks GitHub for a PolicyVice only when that is turned on; it is off by default. You turn it on in Update the agents (**Let the agents download PolicyVice from GitHub**), or with `$PolicyViceDownload = $true` in the script. When it is on, the agent downloads `PolicyVice.exe` from the latest PolicyVice release into a folder only SYSTEM and administrators can use, checks it against the release's `SHA256SUMS.txt` (and the signature of that list, when TrackVice has a release key), and checks it again and holds it open while it runs. Agents of 3.1.5 and older download it unless that is turned off: run Update the agents. `/no-mdm-pack` turns the whole pack off, and the policy value `DisableUpdateCheck` stops the download.
- It changes nothing else in Windows, with one exception that is off by default. With **Turn on automatic time zone on new devices** it allows the Windows location service for the device, sets the automatic time zone service to start when needed, and syncs the clock. These settings stay after the agent has removed itself ([Time zone and clock](docs/AGENT.md#time-zone-and-clock)).
- It removes its task, its saved links, its registry key, its files and its folder when its time is up (TrackVice.exe itself, and then the folder, at the next restart; a file that someone else put in the folder is left): by default 48 hours after the deployment is done, and at the latest 30 days after it was installed.

## The trust model

What is collected about devices and people, where it is kept and for how long, and how to delete it, is in [docs/PRIVACY.md](docs/PRIVACY.md). **Security check of this PC** (Settings > Data and privacy, or Ctrl+K) checks the TrackVice folders, the update signature and the kept sign-ins on your PC; `TrackVice.exe /agent-check`, as administrator on a device, checks the installed agent and changes nothing.

- **Your PC is trusted.** The update signature and the account key of Hosted storage stay there, encrypted for your Windows account. Whoever runs code as you on that PC can sign updates for every device that trusts that key, so keep that PC as you would keep an administrator's PC. When TrackVice runs as administrator, it downloads and starts an update from a new folder that only administrators and SYSTEM can write to. A customer code is written to a file only when you ask for it: **Save the script (holds the code)…**, after which you delete the file once it is in Intune, or **Save the package files…** for a task sequence, into a folder that only administrators should read.
- **Storage is not trusted.** Anyone with a customer code or an upload link or token can put files in that customer's container, share folder or web server folder. The viewer and the agents treat everything read from storage, from a share, from a web server, from Intune and from a log as data: sessions, zips, blob names, listings, status lines, `agent/latest.json` and requests. Names and texts are cleaned and cut before they are shown. A file in the storage that is not signed with the update signature cannot make a device run anything. The one program an agent runs without that signature does not come from the storage: PolicyVice from GitHub, for the MDM pack (see what remains open, below). Reads that are skipped for speed keep the same checks: a read that answers "not modified" keeps what is on screen, and the upload time and content value in a listing (which the device writes) let Overview keep a session for at most 10 minutes, never across customers, sources or sessions, and not when the size of the upload changed. In the Intune list, a newer deployment replaces an older one only when both have the same Intune device ID; the serial number counts only when neither has an ID.
- **The links are secrets.** The customer code, the upload link, the viewer link, the alert link, the tokens of your own web server and the account key each give access as [What is uploaded, and security](docs/AGENT.md#what-is-uploaded-and-security) describes. Keep them like passwords. Do not paste them in issues, tickets or chats. TrackVice masks them in what it shows, copies and reports.
- **A customer code can be read on the devices it is used on.** A code in a platform script can end up in the PowerShell event log of the device, and a code in the install command of a Win32 app in the Intune Management Extension log. The same goes for a test device where you run the line of **Copy test command**. The users of that device can often read both. With the code someone can add uploads for that customer, also made-up ones, post to its alert channel when it has one, and download the agent that is there for the devices. It cannot read or list sessions or logs, and it cannot make a device run anything. **Make new links** for that customer stops the upload link in the code; give the devices the new code after it. For a Win32 app, keep the code in a file in the package with `/customer-file` ([Alternative: a Win32 app](docs/AGENT.md#alternative-a-win32-app)).
- **Links can be stopped.** The links of each customer, in customer storage and in Hosted storage, are signed with stored access policies. **Customer code… > Make new links** on the customer stops its old links within 30 seconds, or lets them work for 30 more days when you choose that. **Make new agent links** (Settings > Agents and updates) does it for the links of Hosted storage that the agents read updates with. Links that could not get a policy, or that an earlier version made, work until they expire; Check my setup says so. The tokens of your own web server are stopped by changing them in the server's configuration.
- **How long links work.** The upload link and the viewer link: 2 years. The links to the agent files: 2 years in customer storage, 5 years in Hosted storage. Live view: at most 7 days for one device and 30 days for all devices. Making new links needs no new storage account key: rotate the key only when the key itself got out, or when Check my setup says the links cannot be stopped ([what a rotation stops](docs/AGENT.md#maintenance)).
- **The device's administrators are trusted.** The agent's folder, task and registry key can only be changed by administrators and SYSTEM. A standard user on the device cannot change what the agent runs. A user who makes the task sequence agent's lock object first cannot start a second agent or keep `/agent-stop` from stopping it: the agent also marks itself in its own folder, which only SYSTEM and administrators can write to, with its process ID, start time and exe. A customer code in a task sequence package can be read by whoever may read the package on a distribution point; in the command line it can be read by the users of the device in `smsts.log` ([SCCM task sequences](docs/AGENT.md#sccm-task-sequences)).
- **A sign-in belongs to one customer and one tenant.** The Intune sign-in kept for a customer is used only while the customer has the same tenant and app; when a domain and a tenant ID are compared, Microsoft's public sign-in address says whether they are one. A sign-in for a customer without a tenant asks which account to use, and TrackVice asks before it takes another tenant than before. Signing out ends the sign-ins in use first, so a renewal that is under way is not kept.
- **What an administrator approves.** The approval is for Microsoft's own app, Microsoft Graph Command Line Tools, and not for TrackVice. After it, every user of the tenant can use that app with the approved permissions, within the rights the user already has. The Intune sign-in that TrackVice keeps, encrypted for your Windows account, could be used by someone who steals it for every permission the tenant ever approved for that app, also for other tools: "read only" is what TrackVice asks for, not the most that sign-in can do. To keep it narrow, use [an app registration of the customer's own](docs/AGENT.md#app-registration) with only TrackVice's permissions and **Assignment required** on. The sign-ins that can write, for setup, removal and Azure, are kept in memory and are gone when TrackVice closes.
- **Readers of your Key Vault are trusted**, when you use one. With **Save my setup to the vault** it holds the private update signature and the account key of Hosted storage. Someone who can read those two secrets, `trackvice-setup-updatekey` and `trackvice-setup-storage`, can sign a TrackVice version that every device of your customers accepts. The role Key Vault Secrets User on the whole vault includes them: give it on the single secrets a person needs. **Save my setup to the vault** asks first and lists what it writes. To give a colleague some customers only: **Key Vault Reader** on the vault, which lists names and reads no values, and Key Vault Secrets User on each of those `tv-` secrets.
- **The sign-in in the browser** comes back to this PC only, with PKCE and a random state. An answer with another state is refused, and TrackVice goes on waiting for the right one. The link for an administrator (**Copy message to admin**) asks for consent only: the address the browser ends on holds no sign-in code. Only the two built-in client IDs are called Microsoft's app. Any other, such as one that came with a customers file, is named by its client ID, and TrackVice warns before it copies that message.
- **The Intune tenant you sign in to is checked.** Before TrackVice writes a script or remediation for a customer, the sign-in must be to the customer's tenant, compared by tenant ID; a customer without a tenant is written only after you confirm the tenant by name and ID.
- **Status through Intune puts no secret on the devices.** Its remediation only reads and prints one status line. Whoever may edit remediations in the tenant can change what it prints, or what it runs: TrackVice reads only a remediation whose script is exactly its own, and assigns one only then.
- **Your Windows sign-in is not offered to other customers' servers.** Overview and the check after an update read a file share or an SMS Provider only for the customer in use, or one you opened since TrackVice started. Storage behind an https link is read for every customer.
- **The network is not trusted.** TrackVice talks to GitHub, Microsoft Graph, Azure, Key Vault and your own web server over HTTPS, and does not follow redirects that would carry a token elsewhere: a request with a token, a signed link or a body, such as the token request of a sign-in, is never sent on. Downloads are checked before they are run: a new agent against a signed manifest; TrackVice itself, LogVice and PolicyVice against the `SHA256SUMS.txt` of their GitHub release. That list is signed once the release key is set, as the next point says.
- **GitHub is trusted for TrackVice's own updates, until the release key is set.** `SHA256SUMS.txt` comes from the same release as the files, so it shows that a download is complete and unchanged on the way, not who made the release. A TrackVice built with the author's public release key installs an update only when `SHA256SUMS.txt.sig` is a valid signature for that version ([The release key](docs/RELEASE.md#the-release-key)). Whether your version has the key: [Checking a download](#checking-a-download) shows its fingerprint once it is set. The same key covers LogVice and PolicyVice: a TrackVice built with it uses them only from a release whose `SHA256SUMS.txt` is signed and names the tool and its version. **Security check of this PC** says whether your TrackVice has a key.

What remains open, by design:

- Someone who controls the GitHub releases can hold back a newer release.
- When the download of PolicyVice is turned on, someone who controls the PolicyVice release controls a program the agent runs as SYSTEM, since its `SHA256SUMS.txt` comes from the same release, until a release key is set. It is off by default; install PolicyVice on the devices yourself instead.
- Sessions are not signed by the device. Anyone with a customer's upload link or token can write a made-up session, and can overwrite the session of another device when they know its ID. The IDs of task sequence sessions are made from the hardware. An agent of 3.1.6 or later that wrote a file to Azure notices at its next upload that something else changed or removed it, writes it again, and the session shows a **Storage warning**. A change after its last upload, or before its first upload after a restart, is not noticed.
- The upload token of your own web server cannot be told apart per device.
- The hourly reporting of Status through Intune depends on Intune.
- The files are not code signed, so Windows shows no publisher.

## Phones and tablets

Mobile reads phones and tablets from Microsoft Graph with the permissions `DeviceManagementManagedDevices.Read.All`, `DeviceManagementApps.Read.All` and `DeviceManagementConfiguration.Read.All`. They are read permissions only: TrackVice cannot change, sync, wipe or retire a phone. Nothing about phones is written to disk or uploaded, see [PRIVACY.md](docs/PRIVACY.md#phones-and-tablets-31). A later Sync now button would need its own write permission and its own opt-in.

## TrackVice Live

[TrackVice Live](docs/LIVE.md) (2.8) shares a web page that follows a device, or every device of a customer, through a link. It runs in the customer's own storage account only; there is no server of ours.

**What is protected, and how.**

| Asset | Protection |
|---|---|
| The live summaries (device name, app names, states, error codes; user names only when the customer chose them) | Made on the device from the session with the customer's settings, which come signed with your update signature. Never command lines, log lines, script output, paths, serial numbers, IDs, addresses or e-mail addresses. Kept 7 days |
| The data access in a link | A service SAS, read-only, for one blob (device link) or read and list on `trackvice-live` only (link to all devices). It is in the part after `#`, which browsers do not send; the page sends it only as the query of requests to its own storage account, and never shows, logs or copies it |
| The sessions, logs and MDM packs in `trackvice` | Not reachable with any live link: the live policies exist only on `trackvice-live` and `trackvice-web` |
| The page | Written only by TrackVice with the account key, to `trackvice-web`, where devices have no link. Its script and style are pinned by hashes in its Content-Security-Policy; it loads nothing else and talks only to its own origin. TrackVice reads the page and compares its SHA-256 with the page built in, each time you make a link and in Check my setup, and there also with the pages of earlier versions. A page that differs is replaced when a link is made. A page that is not the one of the version it names is a warning. A page that says it is newer than this TrackVice is never replaced and never called good: update TrackVice to check it |
| The account key | Read from Azure for the moment of signing or changing, never kept, never in a link or the page |

**Who gets what.**

| Who | Gets | Limits |
|---|---|---|
| Someone the link was sent or forwarded to | That device, or every device of the customer, until the link ends or is stopped | Short default ends (24 hours, 7 days for all devices); Stop; the link ID shows which link it was |
| Mail and chat link scanners | May open the page once | Same as above. The page title names no device or customer |
| Someone who edits the part after `#` | Nothing more: the signature covers the blob, the permission and the dates, and the page derives the storage address from its own address, so a crafted link cannot point the page at other storage | |
| Someone with a customer code | Can read `agent/live.json` and write made-up summaries, also for a real device whose hardware ID they know (it is in Autopilot and inventory data), as with the upload link today. Cannot read or list them | Live data is device-reported and untrusted: the page renders it as text only, with caps, fixed lists and the blob name checked; the device's agent writes its own summary again within minutes; links serve summaries with `Content-Type: application/json` and `Content-Disposition: attachment`, so a summary never renders as a page |
| A device | Writes its own summary | Which deployment writes it is decided on the device (the newest session there); a write by anyone else is noted and overwritten after 5 minutes |

**Stopping.** Device links are stopped as a group (one access policy), links to all devices one slot at a time, the agents' upload link with New live upload link, and everything with Turn off. Azure applies a changed policy within 30 seconds. Every link also ends on its own. A policy name is never used twice on an account: the highest number used is kept in the metadata of `trackvice-live`, so turning live view off and on again never brings an old link back.

What remains open, by design: a link is a bearer link, so whoever has it sees what it shows until it ends or is stopped; links made on another PC are not listed on this one (stop all device links or a slot to be sure); and a storage firewall that allows only some networks also limits who can open a link.

## Checking a download

Each release has `SHA256SUMS.txt`, with one `<hash>  <file>` line for `TrackVice.msi`, `TrackVice.exe` and the scripts in `agent/`. The hashes are also in the text of the release.

**In PowerShell, step by step**

1. Download `TrackVice.msi` (or `TrackVice.exe`) and `SHA256SUMS.txt` from the [release page](https://github.com/Baldissera88/TrackVice/releases/latest) into the same folder, such as `Downloads`.
2. Open PowerShell and go to that folder: `cd $HOME\Downloads`.
3. Paste these lines. For the exe, write `TrackVice.exe` in the first one.

   ```powershell
   $file = 'TrackVice.msi'
   $want = (Select-String -Path .\SHA256SUMS.txt -Pattern ('  ' + [regex]::Escape($file) + '$')).Line.Split(' ')[0]
   $have = (Get-FileHash -Path ".\$file" -Algorithm SHA256).Hash
   if ($want -and $have -eq $want) { 'OK' } else { 'The hash does not match. Do not run this file.' }
   ```

4. **OK** means the file is the one in the release. Anything else: delete it, download it again, and report it when it happens twice.

On Linux or macOS, in the folder with the downloads: `sha256sum --check --ignore-missing SHA256SUMS.txt`. The last line of the list, `# TrackVice <version>`, is not a hash; `sha256sum` warns about it and checks the files anyway.

**Who made the release.** The hashes show that the file is the one on the release page. The release key shows that the author made it, also if someone else got into the GitHub account. A release made with the key has a fourth file to check, `SHA256SUMS.txt.sig`.

SHA-256 fingerprint of the public release key: RELEASE-KEY-FINGERPRINT

While that line shows a word and no number, no release key is set, and there is no signature to check. When it shows a fingerprint, the public key is printed under it. Save the key as `trackvice-release.pub.pem` and run, with the `openssl` that comes with Git for Windows:

```sh
openssl pkey -pubin -in trackvice-release.pub.pem -outform DER | openssl dgst -sha256
openssl dgst -sha256 -verify trackvice-release.pub.pem -signature SHA256SUMS.txt.sig SHA256SUMS.txt
```

The first line prints the fingerprint: it must be the one above. The second prints `Verified OK`. Then compare the file with the list as in the steps. A TrackVice built with the key does this by itself before it installs an update, see [The release key](docs/RELEASE.md#the-release-key).

**Compare with the source.** The build log of the released commit, under [Actions](https://github.com/Baldissera88/TrackVice/actions/workflows/build.yml), shows the SHA-256 of the `TrackVice.exe` that GitHub built from it. The same commit and the same version of Mono give the same exe, so the two can be compared.

For an agent setup with links, the hash of `TrackVice.exe` is the `$Sha256` the platform script needs. When a release is code signed, the file properties and the UAC prompt also show the publisher.
