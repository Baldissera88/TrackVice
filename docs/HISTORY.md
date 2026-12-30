# What was new in each version

The highlights of each version, as the front page of TrackVice showed them when the version came out. The newest version is on the [front page](../README.md). Every change, version by version, is in the [changelog](../CHANGELOG.md).

Names are those of their time: a window that was renamed later keeps its old name here.

## What's new in 3.1

**3.1.0 "Mobile".** A new page, **Mobile** (Ctrl+7, or Devices > Phones and tablets in Intune in the classic layout), shows the Android and iOS/iPadOS devices of a customer, read from Intune. Nothing is installed on a phone, it only reads, and nothing about phones is saved or uploaded. No agent update is needed.

<img src="images/trackvice-new-mobile.png" width="760" alt="The Mobile page: phones and tablets grouped as Needs attention, Waiting, Not checked in and Healthy">

- **Phones and tablets, grouped.** Needs attention, Waiting, Not checked in and Healthy, each with a count and one line that says why. Choose a phone to see its enrollment, check-in, compliance, apps, configuration profiles and compliance policies. A failed profile names the setting to blame.
- **Set up a customer** with **No agent: Intune only** has a switch, **Phones and tablets**, off by default. It makes the Intune sign-in ask for two more read permissions. With an agent, Mobile asks for them itself the first time it is opened. A customer that signed in before sees one new consent the first time Mobile is opened, and a tenant that needs an administrator can approve it with **Copy message to admin**.
- **Updates.** The update waits while Windows Installer is busy, and the update check says why it failed and uses far fewer calls to GitHub.
- **Nothing is guessed.** A part that cannot be read shows as "not read", and the phone as "Partly read". See the [changelog](../CHANGELOG.md).
- **3.1.6: Security.** The agent downloads PolicyVice from GitHub only when you turn it on, more secrets are masked, and **Copy message to admin** says what an approval covers. LogVice and PolicyVice are checked with the release key too, once there is one.
- **3.1.6: Results you can trust.** A task sequence that succeeded is Done, also when a step with Continue on error failed. One percent, one count and one success rate everywhere, no made-up total, and findings for a device that does not get into Autopilot or Intune.
- **3.1.6: Sign-in and Intune.** Microsoft's errors come with the next step, Autopilot in Intune uses the kept sign-in after a restart, and long lists and waits of Microsoft Graph are handled as Graph asks.
- **3.1.6: Setting up.** The first page has two quick looks, **Sign in again** asks which account to use, and Manage customers keeps the rest under **More**.
- **3.1.6: Staying running.** The agent comes back within 15 minutes, a clock set during setup does not remove it, and Overview goes on when one customer does not answer.
- **3.1.6** needs **Update the agents** before a new install script. See [Actions after an update](#actions-after-an-update-from-an-old-version).
- **3.1.5: Easier to start.** **Set up a customer** says what you need before you need it, **Copy request to the customer** puts it in one message, and the last page shows how long it has waited for the first device.
- **3.1.5: Customers.** A customer read from Intune only is no longer shown as a problem, and two customers that are probably one can be merged with **Merge…**. After an update a bar offers **Update…** for customers whose devices still get the older agent.
- **3.1.5: Task sequences.** The Compact window and the classic list of Watch show the step that runs, and the classic list hides skipped steps behind **Show skipped**.
- **3.1.5: New names.** Publish agent update is now **Update the agents** (**Update…** on the bar and in Check my setup), the update key is the **Update signature**, Another link or folder is **Another place**, the task sequence window is **Agent in a task sequence…** everywhere, and Add by hand is **Add without the guide**. Ctrl+K still finds them by the old words.
- **3.1.5** needs no agent update.
- **3.1.4: A task sequence in its own order.** In the new layout Watch shows one list, a group per task sequence group, with the step that runs marked and skipped steps behind **Show skipped**. Through the site the step says **Probably now**, and finished steps show how long they took, in both layouts.
- **3.1.4: Only the phone you open.** Mobile reads nothing ahead. The phone you open shows part by part, and phones that have not checked in for more than 30 days are in **Not checked in**, also when Intune lists them as not compliant.
- **3.1.4: The task sequence package where you look.** In the new layout, **More** on a customer card has **Task sequence agent…**, and a card says when the package holds an older TrackVice. The new Overview has **Back to classic**.
- **3.1.4** needs no agent update.

## What's new in 3.0

TrackVice 3.0 has a second layout to try, beside the classic one. The classic layout stays the default and works as before. **Try the new UI** on Overview, **Settings > Appearance** or the policy **Layout** switch it, with nothing read again. No agent update is needed.

<img src="images/trackvice-new-overview.png" width="760" alt="The new Overview: cards for the time range, a ring for each device that deploys, what needs attention and the customers">

- **A sidebar and one time range.** Overview, Watch, Devices, Customers and Reports, with Back and Forward, search, a customer filter and one range (Today to Last 12 months) for every page. Ctrl+1 to Ctrl+6 go to the pages (3.1 adds Mobile, Ctrl+7) and Ctrl+B folds the sidebar.
- **Overview** shows what deploys now, what finished, the success rate and the median time against the period before, and what needs attention.
- **Devices** lists every device seen in the range in one table, with chips for Deploying, Failed and Older agent.
- **Customers** has a card for each customer with its storage, agents, live view, how long data is kept and the first thing to fix.
- **Reports** and **Settings** are pages in the window, with the exports of Reports and the same search, Changed list and Reset as the Settings window.
- **Lost connection.** TrackVice keeps what it last read and says "No connection - showing what was read at 10:42", with Retry. It reads again when the network is back.
- **Policy and command line.** The policy Layout (Classic or New) fixes the layout for everyone. `--layout new|classic` is for one run. See [The new layout](REFERENCE.md#the-new-layout).
- **3.0.1: Installed but still waiting.** An app that is installed but still reported as installing by Intune, such as Microsoft 365 Apps waiting for a channel switch, shows as "Installed · Intune waiting" with the reason, not "Installing 100 %" for hours.
- **3.0.1: Scripts that ran again.** A platform script or remediation that succeeded and was later reported as failed with exit code 0 shows as Done with a note, not as failed.
- **3.0.1: Storage links are never replaced without asking.** Set up a customer and the Hosted storage windows sign the links in use again. Only **Make new links** replaces them, after a warning. If another PC did, Check my setup says so and **Get the new links** fixes it.
- **3.0.1: Intune names and Collect diagnostics.** A Graph wait (HTTP 429) no longer makes other reads fail, and skipped names are read again by themselves. Collect diagnostics adds `apps-registry.txt`.
- **3.0.1** needs the agent update to send the new details: **Customers > Publish agent update**.
- **3.0.2: Easier to start.** Get started has three rows with one count, Help and the Devices menu open the same page, and Hosted storage and the older ways to add a customer show only on a PC that uses them.
- **3.0.2: One Office item.** Microsoft 365 Apps from Intune and the Office install on the device are one item, named as Intune names it. An expected app that never shows no longer holds a deployment open.
- **3.0.2: Clean up and hide.** **Clean up devices** deletes what TrackVice made for old test devices in a customer's storage, after a plan with counts. **Hide from the dashboard** leaves devices out without deleting anything.
- **3.0.2: Clearer words.** Settings has the section Agents and updates, the buttons say Make new links and Get the new links, and a place without a link on Publish agent update is one line.
- **3.0.2** needs no agent update.
- **3.0.3: Version and updates on Overview.** A card at the top shows the installed version and whether an update is ready, in both layouts. TrackVice checks for updates every time it opens, with Check now, Update and What's new on the card.
- **3.0.3** needs no agent update.
- **3.0.4: An easier Watch page.** The head says which phase runs and what it waits for. Items that have not finished are first, finished phases fold to one line, and every group opens and folds, with Expand all and Collapse all. Compact rows fit about twice as many items, the top and the details panel can fold, and the details show started, ended, took, type, source and ID. Both layouts, and the choices are remembered.

![Watch in the new layout with compact rows](images/trackvice-new-watch-compact.png)

- **3.0.4** needs no agent update.
- **3.0.5: Apps where they belong, read from the device.** Apps assigned to the device are listed under Device setup, apps assigned to the user under Account setup, with a small "after setup" tag for apps that came later. Apps that are only available in Company Portal are in a folded "Available" group and never count as missing. The expected apps now come from the device's own app list, and Graph is only used before the device knows its apps. A finished deployment never shows "Still running": a required app that was not seen goes to "Not on the device", with the likely reasons and Open in Intune. Both layouts.

![A finished deployment with an app that is not on the device](images/trackvice-new-watch-apps.png)

- **3.0.5 has a new agent: publish the agent once** (Publish in the status bar, or Settings > Agents and updates) so devices send their app list. Older agents keep working.
- **3.0.6: Easier admin approval.** When a customer's tenant wants an administrator to approve the sign-in app, **Copy message to admin** puts a ready message on the clipboard, with the link and the permissions, and the sign-in step says what happened instead of only timing out.

![The sign-in step with Copy message to admin](images/trackvice-admin-consent.png)

- **3.0.6** needs no agent update.

## Earlier versions

### What's new in 2.9

- **Set up a customer** handles cancelled sign-ins, the wrong tenant, Azure conflicts and a run that stopped half-way: Retry goes on where it stopped and makes nothing twice. See [Troubleshooting](TROUBLESHOOTING.md).
- **Check my setup** is right on more lines and faster, with new lines for the sign-in tenant, devices that stopped sending mid-deployment and clocks that are off, and **Fix all** for the fixes that need no choice.
- **Settings**: **Changed** lists what is not at its default, each setting has **Reset**, policy-set values show **Locked**, and **Settings file** exports and imports your settings. The Refresh policy is now in the ADMX.
- **Agents cope with bad networks**: throttling, expired links, proxies, TLS inspection and offline time are told apart and waited out, and a failed self-update is rolled back. Folder and task are locked to SYSTEM and administrators.
- **Reading deployments**: summer and winter time, cut-off and rolled-over logs, superseded and Store apps, Continue on error steps, and Danish and German dates.
- **Faster** with large deployments, **better in dark themes and narrow windows**, and **keyboard and screen reader** support across the app.
- **Safer removal**: resource groups that Set up a customer makes are tagged, and Remove deletes a group with a chosen name only when it has that tag.
- **2.9.1**: devices with the agent and TrackVice Live show the names of platform scripts, remediations and apps from Intune instead of their ID. Update every PC that publishes for a customer.
- **2.9.2**: choose how long each customer's data is kept (30 days to 1 year, Live 7 or 30 days), and history records of every deployment for 13 months, for Statistics and reports over 90 days and 12 months. Publish the agent update to start the history.

### What's new in 2.8

- **TrackVice Live.** Share a web page that follows a device while it deploys: **Share live view…** on a device with the agent makes a link for the user at the PC, a colleague or the service desk. It opens in any browser, with no TrackVice and no sign-in, and updates by itself: progress, the app installing now, time left, and what to do when something fails, in plain words or with every item and code. See [LIVE.md](LIVE.md).
- **All devices of a customer** on one page, for a wall screen or the service desk: Customers > **Live view…** > Share all devices.
- **The customer's storage only.** The page and the summaries stay in the customer's own storage account. User names are hidden by default, and log lines and command lines are never shared. For Hosted storage live view is coming later.
- **Links end on their own and can be stopped**: device links after 8 hours to 7 days, links to all devices after 1 to 30 days. Customers > Live view lists the links made on your PC, with Copy again and Stop.
- Agents from 2.8 write the live view; older agents start once they update themselves. Agents without live view turned on send nothing extra.

#### TrackVice Live

<img src="images/trackvice-live-device.png" width="620" alt="TrackVice Live: a device link in Simple, as the user at the PC sees it">

<img src="images/trackvice-live-share.png" width="620" alt="Share live view: a link ready to copy for one device">

### What's new in 2.7

- **Customer storage is the default.** Set up a customer makes a storage account in the customer's own Azure, for that customer only. The devices' sessions, logs, MDM packs and diagnostics, and the TrackVice versions for its agents, stay there. The customer owns the data and pays for it: usually less than 1 USD or EUR a month.
- **Hosted storage**, one storage account in your Azure that holds all your customers, is coming later for new setups: the Storage step shows it greyed out. A PC that has it set up keeps using it, and its customers keep working. It was called Your storage before 2.7.1.
- **Your own organization.** When the customer is your own organization, the first choice reads **Your organization's storage** and the Storage step names no customer.
- **Get started** and the welcome checklist start with customer storage.
- **Check my setup** says until when the customer code of such a customer works, and **New links** renews its links in the customer's own account.

### What's new in 2.6

- **The MDM pack.** When MDM errors appear on a device with the agent, it sends its MDM event logs and a PolicyVice snapshot by itself. The finding then opens the events in LogVice at the first error, and the device's policies in PolicyVice. Collect diagnostics brings the same files. See [The MDM pack](AGENT.md#the-mdm-pack).
- **One switch for all agents**: Publish agent update > Agent settings > Send the MDM pack, signed with the update key. Agents that update to 2.6 start sending the pack, so turn it off there first if a customer should not have it.
- **License**: TrackVice is now free to use under the Vice Tools License. Versions up to 2.5.0 keep the MIT license.

### What's new in 2.5

- **Usage data** (called anonymous in the app), off until you turn it on. TrackVice asks once. It never sends the name of a customer, device, user, tenant or storage account, an address, a serial number or a line of a log, and the agent sends nothing. **Settings > Data and privacy > What is sent** shows the exact message, and the policy `DisableUsageData` turns it off for an organization. See [Privacy](PRIVACY.md#usage-data-optional).
- **A Customers menu** at the top, next to Devices: Set up a customer, Manage customers, Check my setup, Add the agent to a task sequence, Publish agent update, Hosted storage, Add customer and New customer with links. The Devices menu only follows devices.
- **Vice tools** at the top, for LogVice and PolicyVice, each with the version on this PC. A finding offers the tool that helps with it.
- **Set up a customer asks how your devices are installed**: Intune / Autopilot, SCCM task sequence or both, and adds the task sequence steps inside the guide.
- **Sign in with the browser** in place of a code, often with one click on a PC joined to Entra ID.

The full list, also for 2.2, 2.3 and 2.4, is in [CHANGELOG.md](../CHANGELOG.md).

### What's new in 2.1

- **Collect diagnostics** from a device with the agent: its logs, the MDM diagnostics of Windows, `dsregcmd /status` and the Intune Management Extension registry keys, with one click and without remote access to the device.
- **Pre-flight check**: paste serial numbers and see, before the devices deploy, whether Intune is ready for them.
- **Customer report**: a printable report per device or for all devices in a period, as HTML and PDF.
- **Search, jump or act** with Ctrl+K: devices, actions, pages and settings in one box.
- **A new look** with the same information: a progress ring with the time left, calmer cards, state pills, details that say what happened, why and what to do, and an Overview that starts with the answer.

The full list is in [CHANGELOG.md](../CHANGELOG.md).

### What's new in 2.0

TrackVice 2.0.0 brings together everything since 1.10.0. The full list is in [CHANGELOG.md](../CHANGELOG.md).

- **Hosted storage in one step.** Sign in to Azure, pick the subscription, make or choose the storage account and set it up. The subscription box, the ID line and the account list always belong to the same subscription, also in New customer and Add customer.
- **The same setup on every PC.** Customers, Hosted storage and the update key are saved to your own Key Vault and fetched on another PC after an Entra ID sign-in.
- **Names from Intune** for platform scripts, apps, remediations and configuration profiles.
- **Expected apps** from Intune or earlier deployments, listed as waiting from the start, so the count and the percentage do not grow while the user apps arrive. An option.
- **Downloads** of a deployment's scripts and apps, by permission.
- **A narrow overview.** Tiles shrink and wrap instead of disappearing, down to about 700 pixels.
- **Clearer errors.** Errors wrap in the footer, and subscriptions show the start of their ID.

## Actions after an update from an old version

What an administrator does once, when a setup was made with one of these versions. The trust model of today is in [SECURITY.md](../SECURITY.md).

### From 3.1.5 or older, to 3.1.6 or later

- **Update the agents, then the script.** An install script made by TrackVice 3.1.6 installs no agent older than 3.1.6. Run **Update the agents** for the customer before you replace its script in Intune. The scripts that are there go on working.
- **PolicyVice snapshots.** Devices without PolicyVice send the MDM pack without a snapshot after the update. Install PolicyVice on the devices, or turn on **Let the agents download PolicyVice from GitHub** in Update the agents, if you want it.
- **File shares.** **Check my setup** counts the uploads older than 30 days on a customer's share and deletes nothing. **Delete old uploads…** on that line deletes them after you confirm. Copy what you want to keep first.
- **Key Vault.** A vault sign-in that was kept with a customer's own app registration cannot be renewed: sign in to the vault once.

### From 2.1.1 or older, to 2.2 or later

- **Scripts with a byte order mark.** Scripts that TrackVice uploads or saves now start with a UTF-8 byte order mark, so Windows PowerShell 5.1 reads every character as written. Update the script in Intune of each customer once (**Customer code… > Update the script in Intune**), and save scripts again that you keep as files.
- **Agent links that can be stopped.** Hosted storage set up before has agent links without an access policy. Press **Make new agent links** in Settings > Agents and updates once, then update the script in Intune of each customer and the task sequence package; Check my setup names the customers whose script still has the old link.
- **The tenant is confirmed.** Add customer, Customer code, Status through Intune and Your own web server check that the Intune sign-in is to the customer's tenant by its ID, and ask you to confirm the tenant by name and ID for a customer that has none yet.
- **Log files are masked** in every bundle and diagnostics upload, wherever the agent uploads to. `/raw-logs` on the agent's command line turns it off.

### From 2.1.0 or older, to 2.1.1 or later

- **Share permissions.** A share set up with an earlier version had rights that let a device read or change files of other devices and of the `agent` folder. Run the lines of **Copy icacls commands** again on the file server, as administrator. They are shown in [Alternative: a folder instead of a storage account](AGENT.md#alternative-a-folder-instead-of-a-storage-account).
- **SCCM server.** The first time TrackVice connects to an SMS Provider from your Windows account, it asks you to confirm the server, also when you type it in Settings. A server that came with a customer file from someone else is not connected to on its own until you confirm it once.
- **Customer codes from the vault.** A customer code in Key Vault is only used when it holds the update signature of this PC. A PC with another update signature does not pick the code up: set up the same update signature on that PC, see [Same setup on every PC](REFERENCE.md#same-setup-on-every-pc).
- **App registration.** **Make** no longer picks up an existing app registration of the same name that has client secrets, certificates, other redirect URIs or lets other tenants sign in. TrackVice says what it found and does not use it: check who made it, or remove it and press **Make** again.
- **Links and redirects.** Requests that carry a sign-in token, a storage link or an alert link no longer follow redirects, and the browser only opens links to GitHub and to the Microsoft sign-in and portal pages. An alert address that redirects must be replaced with the address it redirects to.
