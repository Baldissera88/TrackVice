# Runs inside your own environment

TrackVice is a program on your PC and, when you add it, an agent on your devices. There is no TrackVice service: no server of the author, no account and no licence check. A device sends what it sees only to the place you chose, by default a storage account in the customer's own Azure, or a file share in your network, and never to the author.

See also [SECURITY-SUMMARY.md](SECURITY-SUMMARY.md), [PRIVACY.md](PRIVACY.md) and [SECURITY.md](../SECURITY.md). På dansk: [da/SIKKERHED.md](da/SIKKERHED.md).

## What there is not

- **No service.** TrackVice runs on your PC and your devices.
- **No account.** No sign-up and no licence key.
- **No upload to the author.** The agent sends to the links in its customer code: see [its table](#the-agent-on-a-device).
- **No app of the author in your tenant.** You sign in with Microsoft's own public apps, Microsoft Graph Command Line Tools (Intune, Key Vault) and Microsoft Azure PowerShell (Azure), or an app registration of your own. The author holds no key of yours. [What an approval covers](../SECURITY.md#the-trust-model).

## Where the data is

| Where a deployment's data goes | Who owns it | Does it leave your network or tenant? |
|---|---|---|
| **Customer storage**, the default of Set up a customer: a storage account in Azure | Whoever owns the subscription you sign in to: the customer, or you | It goes over the internet to that account, and stays there |
| **A file share in your network** | You | No |
| **Nowhere new**: No agent: Intune only, Status through Intune, or reading the SCCM site | Intune and your site keep it | No. TrackVice reads it there |
| **Hosted storage** or **Your own web server**, only on a PC that set up Hosted storage earlier | The consultant who set it up, or whoever runs the server | Yes, to them. Never to the author |

Your PC keeps copies: [On your PC](PRIVACY.md#on-your-pc). The page of [TrackVice Live](LIVE.md) is one file in the customer's storage account. It loads nothing from another host, and reads only from that account.

## Every address TrackVice talks to

### TrackVice on your PC

| Address | Whose | What for, and when | Turn it off |
|---|---|---|---|
| `login.microsoftonline.com`, `graph.microsoft.com` | Microsoft | Sign-in, and reading or writing Intune, for customers you signed in to | **Sign out everywhere** |
| `management.azure.com` | Microsoft | Making and checking storage in Azure | Use a file share |
| `<account>.blob.core.windows.net` | You or the customer | Reading the uploads; writing the agent's files | Use a file share |
| `<vault>.vault.azure.net` | You | The same setup on every PC, only with a Key Vault | Do not set one up |
| Your SMS Provider | You | WMI queries, when you follow task sequences | Do not connect |
| Your file share | You | Reading the uploads; writing the agent's files | Do not use a share |
| `api.github.com`, `github.com`, `*.githubusercontent.com` | GitHub, with the author's public releases | The newest version, at every start and every 6 hours. Downloads you choose. Nothing about you or your devices is sent | **Settings > Updates** stops the check. `DisableUpdateCheck` = 1 stops the downloads too |
| `northeurope-2.in.applicationinsights.azure.com` | The author's Azure Application Insights | [Usage data](PRIVACY.md#usage-data-optional), with a random install ID and no names, once a day, **only after you turn it on** | Leave it off, or `DisableUsageData` = 1 |

Both policy values are DWORDs under `HKLM\SOFTWARE\Policies\TrackVice`; the ADMX files are in [policy/](../policy/). When a storage account's name cannot be found, TrackVice asks `login.microsoftonline.com`, without a sign-in, to see whether the network is there. Links you click, and the Microsoft sign-in page, open in your browser.

### The agent on a device

| Address | Whose | What for, and when | Turn it off |
|---|---|---|---|
| The place in its customer code: `<account>.blob.core.windows.net`, or `\\server\share` | You or the customer | Uploads of the session and logs; reads of its signed updates, settings and requests | Remove the agent |
| The alert link | The Teams channel, or other webhook, you chose | A post when something fails and when the deployment is done | Leave the link empty |
| `api.github.com`, `github.com`, `*.githubusercontent.com` | GitHub, with the author's public releases | **Nothing, unless you turn it on.** Then: the download of `PolicyVice.exe` for the [MDM pack](AGENT.md#the-mdm-pack), when the device has MDM errors, or you ask it for Collect diagnostics, and it has no PolicyVice 2.1.0 or later. Nothing about the device is sent | Off by default. `DisableUpdateCheck` = 1 on the device always stops it. `$MdmPack = $false` in the script (`/no-mdm-pack`) stops the whole pack |

Agents of 3.1.5 and older ask by default: run Update the agents. The agent in a task sequence asks GitHub for nothing. No agent sends usage data. With **Status through Intune** no TrackVice program is on the device. With **Turn on automatic time zone on new devices** ticked, the agent asks Windows to sync its clock, and Windows uses its own time server.

## Fully inside your network

1. Read task sequences from your SCCM site, and add the agent with **A file share in your network**, in a task sequence or with the script.
2. On the PCs with TrackVice, set `DisableUpdateCheck` = 1 and `DisableUsageData` = 1.
3. Leave the alert link empty, and the download of PolicyVice off, as it is by default.
4. Do not sign in to Intune or Azure.

Then neither TrackVice nor the agent opens a connection to an address outside your network. What Windows does by itself, such as checking certificates, is not counted here.

**What still works:** task sequences, from the site and from the devices; domain-joined devices that reach the share, with every step and log line; **Follow this PC**; Collect diagnostics; Update the agents.

**What does not:** Autopilot devices at home, which cannot reach a share; everything read from Intune; TrackVice Live, which needs customer storage; the notice of a new version.

## For the firewall

Outbound only. The hosts are asked over HTTPS, TCP 443.

| Feature | From | To |
|---|---|---|
| Intune | Your PC | `login.microsoftonline.com`, `graph.microsoft.com`. For the sign-in page in your browser, follow Microsoft's list |
| Azure storage: setup, Check my setup | Your PC | Also `management.azure.com` |
| Azure storage: uploads, reads, TrackVice Live | Devices, your PC, viewers | `<account>.blob.core.windows.net` |
| Key Vault | Your PC | `<vault>.vault.azure.net` |
| Version check, downloads | Your PC. Devices only with the PolicyVice download on | `api.github.com`, `github.com`, `*.githubusercontent.com` |
| A file share | Devices, your PC | Your file server, SMB (TCP 445) |
| SCCM | Your PC | Your SMS Provider, WMI: the ports Microsoft lists for the console |
| Alerts | Devices | The host in your alert link |

Usage data, when on, goes to the host in the first table. A storage account or Key Vault in Azure China or Azure US Government has that cloud's host names instead.

## Check it yourself

- **Read the source.** It is public. Requests to GitHub are made in `src/GitHub.cs`, usage data is sent in `src/Ui.Usage.cs`, and all other web requests go through `Http.Request` in `src/Remote.cs`. The install script downloads TrackVice.exe from the place written in it. A test compares the hosts in the source with this page.
- **Security check of this PC** shows whether the update policy is set. **Check my setup** shows, for a customer, the settings of its storage.
- **`TrackVice.exe /agent-check`**, as administrator on a device, shows the agent's links and its last upload.
- **Watch it.** In PowerShell: `Get-NetTCPConnection -OwningProcess (Get-Process TrackVice).Id`. Or read your firewall's log.
