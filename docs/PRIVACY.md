# Privacy and data

What TrackVice collects about devices and people, where it keeps it, for how long, who can read it, and how to delete it or turn parts off. Written for administrators and consultants who have to answer for it, for example in a record of processing under the GDPR.

Every address TrackVice and the agent talk to, who owns it and how to turn it off, is on one page: [Runs inside your own environment](YOUR-ENVIRONMENT.md).

This is the full list. The short sheet to file, with the roles and what to fill in, is [DATA-PROTECTION.md](DATA-PROTECTION.md).

TrackVice has no server of its own. The one thing it can send to its author is usage data, with a random install ID and no names, and only after you turn it on (see [Usage data](#usage-data-optional)). Everything below is stored in places you or your customer own: the customer's devices, your PC, Hosted storage or customer storage, a file share or web server you run, Intune, a Teams channel you choose, and your Key Vault if you use one. You (and your customer) decide what is kept there and for how long.

[SECURITY.md](../SECURITY.md) has the trust model. [AGENT.md](AGENT.md#what-is-uploaded-and-security) has the details of the links and tokens.

## In short

| | |
|---|---|
| Why | To follow a Windows deployment (Autopilot, Intune, an SCCM task sequence) while it runs and to find what failed. |
| Whose data | The device, and the user it is set up for: user name (UPN), display name, computer name, serial number. Log lines can hold more, see [Log files](#log-files). |
| Where | On the device while the agent runs; in customer storage, a storage account in the customer's own Azure (the default of Set up a customer), or the customer's container in Hosted storage, a share or your own web server; on the PCs of the administrators who follow the devices. See [Who holds the data](#who-holds-the-data). |
| How long | Uploads: 30 days after they last changed, when the lifecycle rule or clean-up is in place (Check my setup says so). In a customer's own storage you can choose 90, 180 or 365 days instead (Keep data). The agent: 48 hours after the deployment is done, at most 30 days. Your PC: see [On your PC](#on-your-pc). |
| Who can read | Whoever has the customer's viewer link, the account key of the storage, or access to the share or web server folder; administrators of the PC that follows the devices; Intune administrators for the script. |
| Delete | [One device](#one-device), [one customer](#one-customer), [everything on a PC](#everything-on-a-pc). |

## What the agent collects on a device

The agent is TrackVice.exe running as SYSTEM during the deployment. It reads the device and changes nothing in Windows, with one exception that is off by default: with **Turn on automatic time zone on new devices** it allows the Windows location service for the device, sets the automatic time zone service to start when needed, and syncs the clock. These settings stay after the agent has removed itself (see [SECURITY.md](../SECURITY.md#what-the-agent-does-on-a-device)).

| Data | Why | In the session | In the list metadata | In alerts |
|---|---|---|---|---|
| Computer name, and earlier names of this deployment | To show which device it is | Yes | Yes (`computer`, `names`) | Yes |
| User name (UPN) and display name: from the Entra join, the MDM enrollment, the Autopilot assignment or the last sign-in that is not a setup account | To show whose device it is | Yes | Yes (`user`, `username`) | No |
| Serial number, maker, model, TPM, Secure Boot, BIOS mode, free disk space | To find hardware causes | Yes | No | No |
| Kind of network: wired, Wi-Fi, mobile or none | To explain download failures | Yes | No | No |
| Time zone and clock changes | To show times right | Yes | No | No |
| Entra device ID, Intune device ID, tenant, Autopilot profile or task sequence name | To match Intune and SCCM | Yes | Tenant and profile | Profile |
| Apps, policies, scripts and task sequence steps: names, states, exit codes, install command lines, the output and error text of platform scripts, the MDM policy settings, the registry values and Windows events behind them, and the log lines about them. From 3.0.5 also the list of apps assigned to the device and its user, as the Intune Management Extension and the MDM registry keep it: app ID, name, type, device or user, required or available, the MSI product code or the package family name. No download links, user IDs or SIDs are saved with it | What TrackVice is for: what ran, what failed and why | Yes | Counts and the item running now | Failed items with their text |
| Upload outages and restarts | To tell a network problem from a failure | Yes | Off since | No |

IP addresses, Wi-Fi names (SSIDs) and e-mail addresses are not collected as fields of their own. They can be in log lines and in the log files, because Windows and Intune write them there.

**Secrets are masked** before anything leaves the device: passwords, keys and tokens that the agent recognises are replaced with `***` in the session, the list metadata, alerts and the log files in the zip ([Masking of secrets](AGENT.md#masking-of-secrets)). Masking is for secrets, not for personal data: user names, computer names and e-mail addresses are not masked.

### Log files

Besides the session, the agent uploads a zip of the device's logs when something fails, when it goes idle and at the end: every log file the session has a line from, every Intune Management Extension log and the task sequence logs (a log over 20 MB goes in as its last 20 MB; a zip over 60 MB is not uploaded). These are the logs as Windows, Intune and SCCM wrote them, masked line by line. They can hold user names, e-mail addresses, IP addresses, server names and paths.

**The MDM pack** (agents from 2.6.0) is sent by itself when the device has MDM errors: the two DeviceManagement event channels (Admin and Operational) from an hour before the deployment started, as `.evtx` files, and, when PolicyVice 2.1.0 or later is on the device or its download is turned on (it is off by default), a PolicyVice snapshot of the device's policies. At most every 30 minutes and 12 times per session, at most 16 MB. Agents that update themselves to 2.6.0 start sending it too. They hold policy names and values, enrollment IDs and the device's settings, and can hold user names and server addresses where a policy names them. They are uploaded as Windows and PolicyVice wrote them, without masking. **Update the agents > Send the MDM pack** turns it off for all devices of a place, and `/no-mdm-pack`, or `$MdmPack = $false` in the platform script, on the devices that enroll. [The MDM pack](AGENT.md#the-mdm-pack).

**Collect diagnostics** adds, only when an administrator asks for one device: the MDM diagnostics cab (Autopilot, enrollment, provisioning, TPM), the same event logs and snapshot as the MDM pack (unless it is turned off), `dsregcmd /status` and two Intune Management Extension registry keys. The cab, the event logs and the snapshot are uploaded as Windows and PolicyVice made them, without masking. [Collect diagnostics](AGENT.md#collect-diagnostics).

### On the device itself

| What | Where | How long |
|---|---|---|
| The upload link or token, the alert link, the update signature and link, the customer name, the session ID and times | `HKLM\SOFTWARE\TrackVice\Agent`, readable by SYSTEM and administrators only | Removed when the agent ends |
| The scheduled task **TrackVice Agent** | Task Scheduler | Removed when the agent ends |
| TrackVice.exe and `agent.log` (starts, uploads, errors; at most 256 KB, then started again), `alerts.txt`, `diagnostics.txt`, `mdm-pack.txt`, `update-seen.txt` | `C:\Program Files\TrackVice Agent` | Removed when the agent ends. TrackVice.exe itself, and then the folder, go at the next restart. A file that someone else put in the folder is left there, and the folder with it |
| `TrackVice.exe.old` (the version before an update) and the folder `update` while an update is fetched | The same folder | As above |
| Which deployment on the device writes the live view: its session ID and start time | `HKLM\SOFTWARE\TrackVice\Live` | Removed when the agent that wrote it ends |
| PolicyVice.exe for the MDM pack, when its download is on, and the files of a pack or of Collect diagnostics while they are made | `C:\Program Files\TrackVice Agent\diagnostics-tmp`, for SYSTEM and administrators only | The files of a pack are deleted when it is made; PolicyVice.exe at the next start of the agent |
| The same, for a task sequence | `%WINDIR%\Temp\TrackVice` | Until Windows cleans its temp folder; in Windows PE gone at the restart |

The agent ends 48 hours after the deployment is done (`keep` in the customer code), and at the latest 30 days after it was installed (`d`). It then deletes its task, its registry key, its files and `C:\Program Files\TrackVice Agent`, as the table says. To remove it at once, run `TrackVice.exe /agent-remove` ([Maintenance](AGENT.md#maintenance)).

## The live summary (2.8)

With [TrackVice Live](LIVE.md) turned on for a customer, agents from 2.8 also write a short summary of their deployment to the container `trackvice-live` in the customer's storage account, for the web page you share. It is made on the device, from the session, and holds only:

- the device name, or a code such as `Device 7F3A9C1B` when the customer chose to replace names; the Autopilot profile or task sequence name; the Windows version;
- the state, how far it is, the time left, restarts, the phases and the items with their names, kinds, states, percent, start and end, tries and error codes, and what was done last;
- the findings: title, what to do and plain-language advice, and with **Finding details** on, the longer text, cleaned;
- the times of the last uploads and upload outages, and how many items finished in each 2 minutes;
- the organization name and "shared by" text you set, and a reference such as `7KQM · 5V6W`;
- the user's first name or display name only when the customer chose to show them.

**Never in it**, for any setting: the user's sign-in name or e-mail, the serial number, the SMBIOS UUID, MAC or IP addresses, Wi-Fi names, the tenant, Entra and Intune device IDs, install command lines, script output, log lines, event text, registry values, file paths, links and notes. E-mail addresses, links, paths, IDs and addresses inside a name or finding are replaced with `…`, values of the session that must stay on the device are taken out wherever they appear, and secrets are masked as in the session.

| | |
|---|---|
| Where | `trackvice-live/d/<code>.json` in the customer's storage account, one per device. `<code>` is made from the device's hardware ID and a value per customer: it does not show the hardware ID |
| Who can read | Whoever has a live view link of that customer: a device link reads that one device, a link to all devices lists every summary. The account's administrators |
| Who can write | The agents, with the link in `agent/live.json`. Like the upload link of the customer code, anyone who has a customer code can read `agent/live.json` and write summaries; the page treats every summary as untrusted text |
| Kept | 7 days after the last change, by the lifecycle rule `trackvice-live-cleanup` (Azure runs it about once a day), or 30 days when chosen for the customer in Keep data |
| The page | `trackvice-web/live/index.html`: no data, no cookies, no storage in the browser, no analytics; it talks only to the customer's storage account. The link's access is after `#`, which browsers do not send to any server |
| On your PC | The links you made, with your notes, encrypted for your Windows account, and forgotten 30 days after they ended |

**Turn off live view** (Customers > Live view) stops every link at once, tells the agents to stop and deletes the page; the summaries are deleted within 7 days. To delete them at once, delete the container `trackvice-live` in the Azure portal.

### The names file (2.9.1)

A device knows platform scripts, remediations and some apps by ID only. When TrackVice on your PC has read their names from Intune for a customer ([Names from Intune](REFERENCE.md#names-from-intune)), it writes them in a file next to the page, so viewers see the names instead of `Platform script bd9d626e`. The agents do not read Intune for this.

| | |
|---|---|
| What | `trackvice-web/live/names.json`: names of platform scripts, remediations and apps of the customer's Intune that its agent uploads of the last 7 days named by ID (as TrackVice on your PC read those uploads), each with the item ID the summaries use (12 characters of a hash of the Intune ID, not the ID itself) or the label a device shows (`Platform script bd9d626e`). No user, device, tenant or storage data. Names are cleaned like the summaries (mail addresses, links and paths taken out), at most 2,000 names and 128 KB |
| Written | By TrackVice with the account key, when you turn on live view, make or renew a link, publish the page (Replace, or before Update the agents), or make a new live upload link; and with its own write link for this one file kept on your PC (write only, 30 days), without a sign-in, when it reads names or new items for a device with the agent, at most every 3 hours. Only when TrackVice has names for the customer |
| Who can read | Whoever has a live view link of that customer made from 2.9.1: the link carries a second signature for this one file, read only, under the same access policy, start and end, so Stop and the link's end stop it too. Links made before 2.9.1 do not read it. The page reads it only while something shows an ID |
| Who can write | Only TrackVice: with the account key, or its own write link on your PC. The agents' upload link and the customer code cannot write in `trackvice-web`. The page still treats it as untrusted text and falls back to the ID when it is missing or not valid |
| Kept | Until Stop all live links or Turn off deletes it, or TrackVice writes it again |

## Phones and tablets (3.1)

The Mobile page reads the Android and iOS/iPadOS devices of the customer you sign in to. Nothing is installed on a phone, and no agent is involved.

| | |
|---|---|
| What | Device name, model, OS version, serial number, user name (UPN) and display name, enrollment type and profile, last check-in, compliance, and the assigned apps and profiles with their states and error codes |
| From | Microsoft Graph, with the signed-in administrator's own Intune rights. Read only |
| Where | The memory of the TrackVice window only. Nothing is written to disk and nothing is uploaded |
| How long | Until you sign out (also with **Sign out everywhere**), switch customer or close TrackVice. The list is read again after 5 minutes and one phone after 10 minutes |
| Who sees it | The person at that PC. **Copy details** puts the facts of one phone on the clipboard, with its user and serial number, only when you press it. **Copy diagnostics** holds the reads of one phone with Microsoft Graph's own words; the phone's name, user and serial number, IDs, e-mail addresses and tokens are taken out |
| Personal devices | Only what Intune already shows for them: the assigned apps and policies, no list of personal apps |

Phones are not in TrackVice Live, the customer report, Reports, the exports or the usage data. TrackVice keeps only layout choices for the page (row size, open groups, folded top), never a name or an ID.

## History records

From 2.9.2 the agent writes one small record of each finished deployment next to the uploads, so Statistics and reports reach back a year after the sessions and logs are deleted.

| | |
|---|---|
| What | One small record for each finished deployment, about 1 KB: device name, customer (the tenant the device knows), kind, profile or task sequence name, start, end, duration, result, number of items, the failed item's name, ID and error code, and the agent version |
| The file | `history/<session>.json`, with the same values as the blob's metadata. For a task sequence `history/<session>~<start>.json`, one per run |
| Not in it | Log lines, command lines, script output, user names and sign-in names (a name of a profile or item that holds the user's name has it taken out), serial numbers, findings |
| Written | By the agent with the upload link it has, when the deployment is done and again if it changes; the task sequence agent when it ends (a failed write is tried again three times). Only when `agent/history.json`, signed by your PC, says on for the storage account it uploads to: TrackVice writes it only once a lifecycle rule there deletes the records (Set up a customer, Keep data, Update the agents after Get access, Check my setup > Turn on history; Hosted storage once Check security has seen `trackvice-customers`). Without it, or with an account that already has Azure's 100 lifecycle rules, agents write none. Agents before 2.9.2 write none |
| Who can write | Anyone with the customer code: the upload link has Create and Write on the whole container, as for the sessions. A device that knows another device's session ID could overwrite that device's record, and a made-up record would show in Statistics and reports. It cannot read, list or delete records |
| Kept | 400 days (13 months) by the lifecycle rule `trackvice-history` in customer storage. In Hosted storage the rule `trackvice-customers` deletes them like the uploads (30 days unless set otherwise), so Statistics and reports of 90 days or 12 months reach back only that far there. A share or a receiver (your own web server) has no lifecycle rule and no `agent/history.json`, so no records are written there |
| Who can read | As the uploads: whoever has the viewer link or the account key |
| Deleted | With the customer: **Remove…** deletes them (**Delete the history records**, ticked), and deleting the storage account or Hosted storage container deletes them too. One device: delete `history/<session>.json` as in [One device](#one-device) |

## Where the uploads are, who can read them, and for how long

| Destination | Where | Who can read | Kept |
|---|---|---|---|
| **Hosted storage** (Azure, yours) | Container `tv-<customer>`: `sessions/<id>.json.gz`, `logs/<id>.zip`, `logs/<id>-mdm.zip`, `logs/<id>-diagnostics-<request>.zip`. The list metadata (see above) is on the session blob | Whoever has the customer's viewer link (Read, List) or the account key, and Azure accounts with a data role on the account. The upload link in the customer code can add and overwrite files but not read or list. Upload and viewer links work for 2 years, unless **Make new links** stops them earlier | The lifecycle rule `trackvice-customers` deletes blobs in `tv-...` containers 30 days after they last changed (Settings > Agents and updates > Check security, 7 to 90 days). Set up Hosted storage adds it; Check my setup says when old uploads are kept |
| **Customer storage** | Container `trackvice` in the customer's account, with the same files. Its `trackvice-agent` holds the TrackVice versions, `agent/settings.json` and Collect diagnostics requests (`agent/requests/<session>.json`, the session ID and what to collect) | As above, for the customer's account | The rule `trackvice-cleanup` deletes `sessions/` and `logs/` after 30 days, or after 90, 180 or 365 days when chosen in Set up a customer or Keep data. Sessions and logs can hold user names: keep them no longer than you need |
| **A file share** | `<share>\sessions`, `<share>\logs` | The accounts the share and folder permissions allow ([the icacls lines](AGENT.md#alternative-a-folder-instead-of-a-storage-account)) | A share has no rule that deletes. **Check my setup** counts the uploads older than 30 days for that customer and says how many and how large (from 3.1.6); checking deletes nothing. **Delete old uploads…** on that line deletes them from your PC after you confirm: the question names the customer, the share, how many uploads and how old the oldest is, and it cannot be undone. It deletes only what TrackVice wrote: an upload with its `.meta` file beside it, never history or the agent's files. Your account needs the right to delete there. Devices never delete. To have old files deleted without anybody pressing the button, schedule it on the file server |
| **Your own web server** | `<root>/<folder>/sessions`, `/logs` | Whoever has the viewer token, and the server's administrators | Until deleted: `find <root>/<folder> -type f -mtime +30 -delete` once a day ([WITHOUT-AZURE.md](WITHOUT-AZURE.md)) |
| **Teams alerts** | The channel of the workflow you chose | The members of that channel | As long as Teams keeps messages there |
| **Status through Intune** (no agent) | The output of a remediation in the customer's Intune | Intune administrators of the tenant | As Intune keeps remediation results. The line holds IDs of apps and scripts, states and error codes: no names, no user, no serial number |
| **SCCM task sequences** | The upload as above. A customer code in the command line is also in `smsts.log` | See [SCCM task sequences](AGENT.md#sccm-task-sequences) | As above |

### Who holds the data

| Where the uploads go | Who holds them | What that means |
|---|---|---|
| **Customer storage** (the default in Set up a customer) | The customer. The storage account is in its subscription: it decides the region, who has a role on the account, and how long uploads are kept, and it can remove your access at any time | The devices' data stays with the customer. Their TrackVice versions, agent settings and Collect diagnostics requests are in the same account, so nothing of its devices is in your Azure. You still read the uploads on your PC with the viewer link, to follow the devices: see the note under this table |
| **Hosted storage** | You. One storage account in your subscription holds the uploads of every customer that uses it, each in its own container, and the Collect diagnostics requests for their devices | You keep the customer's personal data for it, so you are its data processor. You need a data processing agreement with each customer, and you answer for the account: its region, who can read it and how long uploads are kept |
| **A file share or your own web server** | Whoever runs the server | As Hosted storage when the server is yours, as customer storage when it is the customer's |

**Who is who under the GDPR.** The customer decides why and how the data is used, so it is normally the controller. A consultant who reads the uploads for the customer acts for the customer and is normally its processor, also when the storage is the customer's own, because the consultant's PC reads them and keeps copies: that needs a data processing agreement. The author of TrackVice gets none of this data. See the [data protection sheet](DATA-PROTECTION.md#roles).

Set up a customer uses **Customer storage**. **Hosted storage**, one storage account in your Azure that holds all your customers, is coming later for new setups, so a new customer's data is not kept in your Azure. A PC that has Hosted storage set up keeps using it, and the table above still applies to its customers.

The agent overwrites its session while it runs, so a device has one session file per deployment, not a history of copies (do not turn on blob soft delete for this account: it would keep every copy).

## On your PC

The viewer keeps settings and data for your Windows account only. Secrets are encrypted for your Windows account with DPAPI.

**In the registry**, `HKEY_CURRENT_USER\Software\TrackVice`:

| What | Encrypted |
|---|---|
| Settings, window size, theme, the SCCM server and site, the name for "Prepared by" in reports | No |
| Customers: name, tenant, app (client) ID, SCCM server, notes | No |
| The viewer link of each customer, the customer codes, Hosted storage (account, key, agent links), the agent links of other places | Yes |
| Copies of the list of customers as it was before a merge of two customers (`Customers.backup` and `Customers.backup.2`, the last two). Removed when a customer is removed | As in the list |
| The Intune sign-in of each customer: a refresh token (encrypted), and beside it the account name (UPN), app, tenant, tenant ID and permissions. Until you sign out of that customer, remove it or give it another tenant | The token, yes |
| The Key Vault sign-in, when you use a vault: a refresh token (encrypted), and beside it the account name and the login host. Until you sign out of the vault or use **Sign out everywhere** | The token, yes |

**In `%LOCALAPPDATA%\TrackVice`**:

| File or folder | What | Kept |
|---|---|---|
| `history.json` | Times of finished deployments per customer and profile, for the time left. From 2.2.1 it holds no device names: each deployment is kept as a hash | The newest 20 per profile |
| `recent.txt` | Recent devices: name, serial number, user, profile and state | Up to 100 that are not pinned. A device that is not pinned leaves the list 90 days after it was last opened |
| `hidden-devices.json` | Names of the devices you hid from the dashboard, per customer | Until you show them again, or **Clean up** removes them |
| `OverviewLists` | The last good device list of each customer for Overview, up to 5,000 rows: device name, user, serial number, profile, state and times. No links or keys. Not encrypted | 7 days after it was last read: a list that is older is not used, and is deleted at the next start of TrackVice. Deleted with the customer, and a device's rows with **Forget a device** |
| `notes.txt` | Your notes per device name | Until you clear the note |
| `Logs\<device>-<id>` | Log files downloaded with **Logs from the device** or Collect diagnostics, and the MDM pack (`<device>-<id>-mdm`) opened from a finding | 30 days after the download; removed at the next start or download |
| `Names` | Names of apps, scripts, remediations and profiles read from Intune, per customer, also those read for sessions from the agent (2.9.1, a file of their own per customer), and which of them the agent uploads of the last 7 days named by ID, for the live view names file | Until you sign out of that customer or use **Sign out everywhere**, remove the customer, change its tenant, or Settings > Data and privacy > Kept names and logs > Delete |
| `References` | The reference deployment of each customer, with the name of the device it came from | Until you remove it or the customer |
| `task-sequence-copies` | Task sequences as they were before TrackVice changed them, for Undo | Until you delete them |
| `receiver` | The nginx configuration and Docker files of Your own web server, when you save them there: they hold the upload and viewer tokens | Until you delete them; delete your copy once they are on the server |
| `downloads.log` | A line per download: time, Windows user, customer, item and file name | 365 days, at most 5,000 lines |
| `errors.log`, `errors.offered` | Errors of the TrackVice window, with links, IDs, e-mail addresses and the names TrackVice knows taken out, and which unexpected end was offered to you. Not sent by itself: after an unexpected end the next start offers it once | At most 256 KB, until you delete it |
| `agent-update-key.bin` | The private update signature, encrypted for your Windows account | Until you delete it |

A customer that gets another name keeps all of this under the new name, and nothing stays under the old one. A new customer starts with nothing, also when an earlier one had its name.

**On the clipboard**, a link that gives access, a customer code or a token that you copy is marked so that Windows keeps it out of the clipboard history (Win+V) and does not send it to your other devices. It stays on the clipboard until you copy something else.

**Files you save** (a session, a customer report, a CSV of Export data, a log zip, a script with a customer code) are where you save them. Copy for ticket, reports and bug reports mask secrets; they keep device and user names. Export data writes the user of each enrollment in `Enrollments.csv`. Export CSV in Statistics also lists the enrollments that come from history records, with no user. A customers file (Export in Settings > Customers) holds the days each customer's data is kept, not the data.

**In your Key Vault**, when you use one: one secret per customer (the customer, its links and its customer code), and your setup (Hosted storage with its key, and the update signature). See [Same setup on every PC](AGENT.md#same-setup-on-every-pc-key-vault).

The **Security check of this PC** (Settings > Data and privacy, Check my setup, or Ctrl+K) lists these files with their sizes and checks that only you can open the folder.

<img src="images/trackvice-security-check.png" width="620" alt="Security check of this PC, with the line that says whether this build has a release key">

## What TrackVice sends, and where

| To | What | When |
|---|---|---|
| GitHub (`api.github.com`, `github.com`, and `*.githubusercontent.com` for the files and the changelog) | A request for the newest release; the download of an update, of LogVice or of PolicyVice; the download counts of **Help > Downloads** | At start and every 6 hours while TrackVice is open, unless turned off; downloads and Help > Downloads when you choose them. None of them with `DisableUpdateCheck` |
| Microsoft sign-in and Graph | Your sign-in; what you read from or write to Intune | When you use Intune features. Also one request to `login.microsoftonline.com` without a sign-in, when the name of a saved storage account cannot be found, to tell a missing account from a missing network |
| Azure Resource Manager, Azure Storage, Key Vault | Your sign-in; reads of the uploads; setup and Update the agents | When you use those features |
| Your file share or web server | Reads of the uploads. On a share, **Delete old uploads…** in Check my setup deletes uploads older than 30 days | When you follow those devices, or check that customer. The deletion only when you press the button and confirm |
| The storage or share of each customer | A read of `agent/latest.json`, to say which devices still get an older agent. Storage in Azure is read with the kept link, without a sign-in; a share with your Windows sign-in | Once for each new version of TrackVice: storage at start, a share only when its customer is in use |
| The storage, share or SMS Provider of your customers | The reads of Overview | While TrackVice is open. A share or an SMS Provider only for the customer in use, or one you opened since TrackVice started |
| A file share you type in Set up a customer | A small test file, `trackvice-check-….txt`, written, read back and deleted | Only when you press **Check now** |
| Your SCCM server | WMI queries with your Windows sign-in | When you follow task sequences |
| The author (Azure Application Insights, `northeurope-2.in.applicationinsights.azure.com`) | [Usage data](#usage-data-optional), with a random install ID and no names | Once a day, only after you turn it on |
| The alert link, from your PC | One test card | Only when you press **Send a test** beside the alert link |
| The alert link, from the agent on a device | A post to the Teams channel, or other webhook, of the link: the computer name, the profile or task sequence, how many items are done and failed, and what failed ([Alerts in Teams](AGENT.md#alerts-in-teams)) | Only when you gave an alert link: when something fails and when the deployment is done |
| GitHub, from the agent on a device | **Nothing by default.** When the download of PolicyVice is turned on: a request for the newest PolicyVice release, and the download of `PolicyVice.exe` and its `SHA256SUMS.txt`. Nothing about the device is sent | When it is on: for the MDM pack, when the device has MDM errors, or for Collect diagnostics when you ask for it, and no PolicyVice 2.1.0 or later is installed: at most once per start of the agent (a restart of the device starts it again), and after a failed download again after 25 minutes at the earliest, for at most 3 more packs. Not when the pack is turned off or with `DisableUpdateCheck` |

Feedback and bug reports open a pre-filled GitHub issue or e-mail in your browser or mail program; nothing is sent until you send it there.

## Deleting

### One device

1. **On your PC**: Security check of this PC > **Forget a device on this PC**. It removes the device from the recent devices and the device lists of Overview, its note and the copies of its logs. While its uploads are still in the storage, or its status messages in SCCM, the next read of Overview lists it again: do step 2 first. `history.json` holds no device name. A device you hid stays in `hidden-devices.json` until you show it again. A reference made from the device stays until you remove the reference.
2. **In the storage**: the uploads are deleted by the lifecycle rule 30 days after they last changed. To delete them now in Hosted storage, with the Azure CLI signed in (`az login`) as someone with **Storage Blob Data Contributor** on the account:

   ```powershell
   $account = '<your storage account>'; $container = 'tv-<customer>'; $device = 'CONTOSO-LT0417'
   $names = az storage blob list --account-name $account --container-name $container --prefix sessions/ --include m --auth-mode login `
       --query "[?metadata.computer=='$device'].name" -o tsv
   foreach ($n in $names) {
       $id = $n.Substring(9) -replace '\.json\.gz$', ''
       az storage blob delete-batch --account-name $account --source $container --pattern "sessions/$id*" --auth-mode login
       az storage blob delete-batch --account-name $account --source $container --pattern "logs/$id*" --auth-mode login
       az storage blob delete-batch --account-name $account --source $container --pattern "history/$id*" --auth-mode login
   }
   ```

   With customer storage the container is `trackvice`. On a share or your own web server, delete `sessions\<id>.json.gz`, `logs\<id>*` and `history\<id>.json` (the session's `computer` is inside the file).
3. **On the device**: `TrackVice.exe /agent-remove`. It deletes `C:\Program Files\TrackVice Agent` too, TrackVice.exe at the next restart.

### One customer

**Settings > Customers > Remove…** on the customer's row (or **Remove customer** in its Customer code window) removes the customer in one guided window. It first reads, live, what TrackVice made for it and shows each item with a switch; reading changes nothing.

- **Storage**: the access policies are removed first, so every link of the customer stops within 30 seconds (uploads, the viewer link, the read and write links of the agent files, and TrackVice Live: device and customer links, live view off as **Turn off** does it). Then, only when ticked: in Hosted storage the customer's container `tv-<customer>` with its data and history records, never the account; in customer storage the history records (**Delete the history records**, ticked at first), the storage account TrackVice made, and `rg-trackvice`. An account is offered only when it holds nothing but TrackVice's containers (`trackvice`, `trackvice-agent`, `trackvice-live`, `trackvice-web`) and no file shares, queues or tables; the page lists its containers with their sizes. `rg-trackvice` is offered only when it holds nothing but that account. When one holds something else, the page says what and keeps it.
- **Intune**: the platform script **TrackVice agent** (found by its name and the ID this PC saved) and its assignments, the remediation **TrackVice status** when its script is TrackVice's, and the group **TrackVice - Autopilot devices** only when TrackVice made it (its description, mail nickname and rule) and it is empty or nothing else is assigned to it, with its member count. A group someone else made is never deleted, nor anything in a tenant that another customer on this PC also uses.
- **Configuration Manager**: the steps **TrackVice agent (WinPE)** and **(Windows)** in the task sequences (a copy of each task sequence is kept first, as for Undo) and then the package **TrackVice agent**, when no other step uses it. When the site cannot be reached, the window lists what to do in the console.
- **This PC**: the customer, its customer code, links, live view links, the write link of the agent files, kept Intune sign-in, names, device lists of Overview and reference. Its secret in the Key Vault only when you tick it, because other PCs get their customers from the vault.

Before anything runs you type the customer's name, and a summary lists what is deleted in Azure and Intune. Each step then runs on its own: one that fails does not stop the others, **Retry** runs it again, and forgetting the customer on this PC waits until every step before it worked. **Copy** puts a report of every step on the clipboard, with links hidden. Running it again is safe: what is gone is reported as gone.

Installed agents can no longer upload once the links stop, and remove themselves when their time is up. To remove them at once, the window copies a script for an Intune platform script or remediation that runs `TrackVice.exe /agent-remove`.

On a share or your own web server, delete the customer's folder yourself: TrackVice did not make it.

### Everything on a PC

**Settings > Data and privacy > Remove TrackVice from this PC** does the above for the customers you choose (or none), then, after a read and with a switch per item: stops every link of Hosted storage, deletes its customer containers when ticked, and its account and `rg-trackvice` only when they hold nothing but TrackVice's data; forgets the customers left on this PC; deletes `HKCU\Software\TrackVice` and `%LOCALAPPDATA%\TrackVice`. You type `TrackVice` to confirm. The Key Vault keeps its secrets. Last, it says how to uninstall: installed with the MSI, **Uninstall after closing** starts Windows Installer's removal once TrackVice has closed; otherwise delete `TrackVice.exe`.

By hand: Security check of this PC > **Sign out everywhere**, Settings > Agents and updates > **Remove**, then close TrackVice, delete `%LOCALAPPDATA%\TrackVice` and, in PowerShell, `Remove-Item HKCU:\Software\TrackVice -Recurse`.

## Turning parts off

| To | Do this |
|---|---|
| Collect nothing on devices | Use Intune and SCCM without the agent: TrackVice then only reads what you can read there |
| Collect less than the full agent | **Status through Intune**: one status line of IDs and states, no names, no user |
| Keep uploads shorter | Settings > Agents and updates > Check security: 7, 14, 30, 60 or 90 days |
| Not send alerts | Leave the alert link empty, or clear it in Customer code… |
| Not collect diagnostics | Do not press Collect diagnostics. Nothing is collected without a request signed with your update signature |
| Not send the MDM pack, for all devices of a place | **Update the agents** > **Send the MDM pack** off > **Save to the places**. Agents from 2.6.0 that read their updates there follow it within 10 minutes, also the ones that run already. Collect diagnostics then also leaves out the event logs and the snapshot |
| Let the agents download PolicyVice (off by default) | **Update the agents** > **Let the agents download PolicyVice from GitHub** > **Save to the places**, or `$PolicyViceDownload = $true` in the platform script for the devices that enroll. Turn it off the same way |
| Not send the MDM pack, on the devices that enroll | `$MdmPack = $false` at the top of the platform script, or `/no-mdm-pack` with `/agent-install` (saved as `MdmPack = 0` under `HKLM\SOFTWARE\TrackVice\Agent`) |
| Not keep the account key on your PC | Settings > Agents and updates: **Ask for Azure sign-in when adding a customer** |
| Not keep an Intune sign-in | Settings > Intune / cloud > Sign out, for the customer in use: the sign-in and the names read with it are deleted, and a read that still runs is ended. **Sign out everywhere** (Security check of this PC) does it for every customer, and signs out of the Key Vault |
| No update check | Settings > Updates, or for everyone the DWORD `DisableUpdateCheck = 1` under `HKLM\SOFTWARE\Policies\TrackVice` |

The agent has no switch to leave out the user, the sign-in name or the serial number, and the log zip cannot be turned off. `/no-mask` and `/raw-logs` upload more, not less; `/no-mdm-pack` uploads less.

## Checking it

- **Check my setup** (per customer): whether old uploads are deleted, the settings of Hosted storage (public access, HTTPS only, TLS 1.2 minimum, lifecycle rule), and how many more days the customer code works.
- **Security check of this PC**: the permissions of the TrackVice folders, the update signature, the kept sign-ins and what is kept on the PC.
- **`TrackVice.exe /agent-check`**, as administrator on a device: the permissions of the agent's folder and registry key, its task, its exe against the signed version, its links and its last upload. It changes nothing and exits with 1 when a check fails.

<a id="anonymous-usage-data"></a>

## Usage data (optional)

Off until you turn it on. TrackVice asks once, in a window of its own; closing it is the same as No thanks. You can change the answer at any time under **Settings > Data and privacy**. The app calls it anonymous, because it names nobody. Under the GDPR it is **pseudonymous**: a random install ID ties the messages of one PC together.

**What is sent**, once a day, for each day TrackVice was used:

- the TrackVice version, and whether it is the MSI or the exe;
- the Windows build and version, the .NET release, the theme and the language of Windows;
- which features were used and how often, such as Overview, the wall, a device watched through the agent or Intune, LogVice or PolicyVice opened, Set up a customer started and finished;
- how many customers are saved, as a range (0, 1, 2-5, 6-20, 21+), the kinds of place they send to (azure, share, web, intune) and the ways devices were set up (intune, ts);
- after a crash, the type of the error and the names of the TrackVice functions it went through, not its message.

**What is never sent:** the name of a customer, device, user, tenant or storage account, an address, a link, a serial number, a path or a line of a log. A message can only hold names from a fixed list, and every value is cut down to letters, digits and a few signs before it is sent.

| | |
|---|---|
| The install ID | A random number made when you turn usage data on, and sent with each message. It is not made from anything on the PC and is deleted when you turn usage data off; turning it on again makes a new one |
| Who is responsible | The author, Daniel L. Baldissera, receives usage data and is the controller for it. Questions, also about data that was sent: [dbal.itx@gmail.com](mailto:dbal.itx@gmail.com). The author can find your messages only by the install ID: copy it from **What is sent** before you turn usage data off |
| Where it goes | Azure Application Insights of the author, in the EU, over HTTPS. Every message asks the service not to keep the address of the PC. Data is kept for 90 days |
| What sends | Only the TrackVice window. The command line and the agent on a device never count and never send, and nothing is sent as SYSTEM, in Windows PE, during Windows setup or the ESP, while a task sequence runs, or from a screenshot run |
| See it yourself | Settings > Data and privacy > What is sent shows the next message exactly as it is sent, with Copy the text |
| Turn it off for an organization | The policy **Turn off usage data** in the ADMX templates (`policy/`), which is the DWORD `DisableUsageData = 1` under `HKLM\SOFTWARE\Policies\TrackVice`. TrackVice then counts nothing, sends nothing, does not ask, and the user cannot turn it on |
