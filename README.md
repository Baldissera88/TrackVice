<p align="center">
  <img src="docs/images/logo.png" alt="TrackVice logo" width="112">
</p>

<h1 align="center">TrackVice</h1>

<p align="center">
  Follow SCCM task sequences and Intune Autopilot deployments while they happen, on the device or from your own PC.
</p>

<p align="center">
  <img alt="Version 3.0.1" src="https://img.shields.io/badge/version-3.0.1-005fb8">
  <a href="../../actions/workflows/build.yml"><img alt="Build" src="../../actions/workflows/build.yml/badge.svg"></a>
  <img alt="Windows 10, 11 and Server 2016 or later" src="https://img.shields.io/badge/Windows-10%20%7C%2011%20%7C%20Server%202016%2B-0078d4">
  <img alt=".NET Framework 4.5 or later, included in Windows" src="https://img.shields.io/badge/.NET%20Framework-4.5%2B%20(in%20Windows)-512bd4">
  <img alt="No dependencies" src="https://img.shields.io/badge/dependencies-none-0f7b0f">
  <a href="LICENSE"><img alt="Vice Tools License" src="https://img.shields.io/badge/license-Vice%20Tools%20License-6b4fbb"></a>
</p>

TrackVice follows a Windows deployment while it happens: an SCCM task sequence, SCCM applications and updates, Windows Autopilot with the Enrollment Status Page, and Intune Win32 apps. It shows every phase and every step, app, update and policy, what each one is doing now, and the log line behind it.

It can also follow **other devices** from your own PC: Autopilot deployments as Intune reports them, task sequences from your SCCM site, and, with the small [TrackVice agent](docs/AGENT.md) on the devices, everything each device sees while it deploys. It is one portable exe with no install. The log behind any step opens in [LogVice](https://github.com/Baldissera88/LogVice) with one click, and LogVice 2.0 or later opens it at the line, in the same theme.

![TrackVice following an Autopilot deployment](docs/images/trackvice-autopilot.png)

**[Download the latest release](https://github.com/Baldissera88/TrackVice/releases/latest)**: `TrackVice.msi` or the portable `TrackVice.exe`. It needs .NET Framework 4.5 or later, which Windows 10 and 11 have. The files are not code signed, so SmartScreen warns on the first start. Each release has `SHA256SUMS.txt` with the hash of every file. TrackVice updates itself after that, see [Updates](docs/REFERENCE.md#updates). **Settings > Updates** has Check now, the release page and What's new.

**On this page:** [What's new in 3.0](#whats-new-in-30) · [What's new in 2.9](#whats-new-in-29) · [Quick start](#quick-start) · [Features](#features) · [Same setup on every PC](#same-setup-on-every-pc) · [Permissions](#permissions) · [Troubleshooting](#troubleshooting) · [Privacy](#privacy-and-data) · [More documentation](#more-documentation) · [Build from source](#build-from-source) · [License](#license)

## What's new in 3.0

TrackVice 3.0 has a second layout to try, beside the classic one. The classic layout stays the default and works as before. **Try the new UI** on Overview, **Settings > Appearance** or the policy **Layout** switch it, with nothing read again. No agent update is needed.

<img src="docs/images/trackvice-new-overview.png" width="760" alt="The new Overview: cards for the time range, a ring for each device that deploys, what needs attention and the customers">

- **A sidebar and one time range.** Overview, Watch, Devices, Customers and Reports, with Back and Forward, search, a customer filter and one range (Today to Last 12 months) for every page. Ctrl+1 to Ctrl+6 go to the pages and Ctrl+B folds the sidebar.
- **Overview** shows what deploys now, what finished, the success rate and the median time against the period before, and what needs attention.
- **Devices** lists every device seen in the range in one table, with chips for Deploying, Failed and Older agent.
- **Customers** has a card for each customer with its storage, agents, live view, how long data is kept and the first thing to fix.
- **Reports** and **Settings** are pages in the window, with the exports of Reports and the same search, Changed list and Reset as the Settings window.
- **Lost connection.** TrackVice keeps what it last read and says "No connection - showing what was read at 10:42", with Retry. It reads again when the network is back.
- **Policy and command line.** The policy Layout (Classic or New) fixes the layout for everyone. `--layout new|classic` is for one run. See [The new layout](docs/REFERENCE.md#the-new-layout).
- **3.0.1: Installed but still waiting.** An app that is installed but still reported as installing by Intune, such as Microsoft 365 Apps waiting for a channel switch, shows as "Installed · Intune waiting" with the reason, not "Installing 100 %" for hours.
- **3.0.1: Scripts that ran again.** A platform script or remediation that succeeded and was later reported as failed with exit code 0 shows as Done with a note, not as failed.
- **3.0.1: Storage links are never replaced without asking.** Set up a customer, Add customer and Hosted storage sign the links in use again. Only **Make new links** replaces them, after a warning. If another PC did, Check my setup says so and **Get the new links** fixes it.
- **3.0.1: Intune names and Collect diagnostics.** A Graph wait (HTTP 429) no longer makes other reads fail, and skipped names are read again by themselves. Collect diagnostics adds `apps-registry.txt`.
- **3.0.1** needs the agent update to send the new details: **Customers > Publish agent update**.

## What's new in 2.9

- **Set up a customer** handles cancelled sign-ins, the wrong tenant, Azure conflicts and a run that stopped half-way: Retry goes on where it stopped and makes nothing twice. See [Troubleshooting](docs/TROUBLESHOOTING.md).
- **Check my setup** is right on more lines and faster, with new lines for the sign-in tenant, devices that stopped sending mid-deployment and clocks that are off, and **Fix all** for the fixes that need no choice.
- **Settings**: **Changed** lists what is not at its default, each setting has **Reset**, policy-set values show **Locked**, and **Settings file** exports and imports your settings. The Refresh policy is now in the ADMX.
- **Agents cope with bad networks**: throttling, expired links, proxies, TLS inspection and offline time are told apart and waited out, and a failed self-update is rolled back. Folder and task are locked to SYSTEM and administrators.
- **Reading deployments**: summer and winter time, cut-off and rolled-over logs, superseded and Store apps, Continue on error steps, and Danish and German dates.
- **Faster** with large deployments, **better in dark themes and narrow windows**, and **keyboard and screen reader** support across the app.
- **Safer removal**: resource groups that Set up a customer makes are tagged, and Remove deletes a group with a chosen name only when it has that tag.
- **2.9.1**: devices with the agent and TrackVice Live show the names of platform scripts, remediations and apps from Intune instead of their ID. Update every PC that publishes for a customer.
- **2.9.2**: choose how long each customer's data is kept (30 days to 1 year, Live 7 or 30 days), and history records of every deployment for 13 months, for Statistics and reports over 90 days and 12 months. Publish the agent update to start the history.

## What's new in 2.8

- **TrackVice Live.** Share a web page that follows a device while it deploys: **Share live view…** on a device with the agent makes a link for the user at the PC, a colleague or the service desk. It opens in any browser, with no TrackVice and no sign-in, and updates by itself: progress, the app installing now, time left, and what to do when something fails, in plain words or with every item and code. See [docs/LIVE.md](docs/LIVE.md).
- **All devices of a customer** on one page, for a wall screen or the service desk: Customers > **Live view…** > Share all devices.
- **The customer's storage only.** The page and the summaries stay in the customer's own storage account. User names are hidden by default, and log lines and command lines are never shared. For Hosted storage live view is coming later.
- **Links end on their own and can be stopped**: device links after 8 hours to 7 days, links to all devices after 1 to 30 days. Customers > Live view lists the links made on your PC, with Copy again and Stop.
- Agents from 2.8 write the live view; older agents start once they update themselves. Agents without live view turned on send nothing extra.

### TrackVice Live

<img src="docs/images/trackvice-live-device.png" width="620" alt="TrackVice Live: a device link in Simple, as the user at the PC sees it">

<img src="docs/images/trackvice-live-share.png" width="620" alt="Share live view: a link ready to copy for one device">

## What's new in 2.7

- **Customer storage is the default.** Set up a customer makes a storage account in the customer's own Azure, for that customer only. The devices' sessions, logs, MDM packs and diagnostics, and the TrackVice versions for its agents, stay there. The customer owns the data and pays for it: usually less than 1 USD or EUR a month.
- **Hosted storage**, one storage account in your Azure that holds all your customers, is coming later for new setups: the Storage step shows it greyed out. A PC that has it set up keeps using it, and its customers keep working. It was called Your storage before 2.7.1.
- **Your own organization.** When the customer is your own organization, the first choice reads **Your organization's storage** and the Storage step names no customer.
- **Get started** and the welcome checklist start with customer storage.
- **Check my setup** says until when the customer code of such a customer works, and **New links** renews its links in the customer's own account.

## What's new in 2.6

- **The MDM pack.** When MDM errors appear on a device with the agent, it sends its MDM event logs and a PolicyVice snapshot by itself. The finding then opens the events in LogVice at the first error, and the device's policies in PolicyVice. Collect diagnostics brings the same files. See [The MDM pack](docs/AGENT.md#the-mdm-pack).
- **One switch for all agents**: Publish agent update > Agent settings > Send the MDM pack, signed with the update key. Agents that update to 2.6 start sending the pack, so turn it off there first if a customer should not have it.
- **License**: TrackVice is now free to use under the Vice Tools License. Versions up to 2.5.0 keep the MIT license.

## What's new in 2.5

- **Anonymous usage data**, off until you turn it on. TrackVice asks once. It never sends the name of a customer, device, user, tenant or storage account, an address, a serial number or a line of a log, and the agent sends nothing. **Settings > Data and privacy > What is sent** shows the exact message, and the policy `DisableUsageData` turns it off for an organisation. See [Privacy](docs/PRIVACY.md#anonymous-usage-data).
- **A Customers menu** at the top, next to Devices: Set up a customer, Manage customers, Check my setup, Add the agent to a task sequence, Publish agent update, Hosted storage, Add customer and New customer with links. The Devices menu only follows devices.
- **Vice tools** at the top, for LogVice and PolicyVice, each with the version on this PC. A finding offers the tool that helps with it.
- **Set up a customer asks how your devices are installed**: Intune / Autopilot, SCCM task sequence or both, and adds the task sequence steps inside the guide.
- **Sign in with the browser** in place of a code, often with one click on a PC joined to Entra ID.

The full list, also for 2.2, 2.3 and 2.4, is in [CHANGELOG.md](CHANGELOG.md).

## What's new in 2.1

- **Collect diagnostics** from a device with the agent: its logs, the MDM diagnostics of Windows, `dsregcmd /status` and the Intune Management Extension registry keys, with one click and without remote access to the device.
- **Pre-flight check**: paste serial numbers and see, before the devices deploy, whether Intune is ready for them.
- **Customer report**: a printable report per device or for all devices in a period, as HTML and PDF.
- **Search, jump or act** with Ctrl+K: devices, actions, pages and settings in one box.
- **A new look** with the same information: a progress ring with the time left, calmer cards, state pills, details that say what happened, why and what to do, and an Overview that starts with the answer.

The full list is in [CHANGELOG.md](CHANGELOG.md).

## What's new in 2.0

TrackVice 2.0.0 brings together everything since 1.10.0. The full list is in [CHANGELOG.md](CHANGELOG.md).

- **Hosted storage in one step.** Sign in to Azure, pick the subscription, make or choose the storage account and set it up. The subscription box, the ID line and the account list always belong to the same subscription, also in New customer and Add customer.
- **The same setup on every PC.** Customers, Hosted storage and the update key are saved to your own Key Vault and fetched on another PC after an Entra ID sign-in.
- **Names from Intune** for platform scripts, apps, remediations and configuration profiles.
- **Expected apps** from Intune or earlier deployments, listed as waiting from the start, so the count and the percentage do not grow while the user apps arrive. An option.
- **Downloads** of a deployment's scripts and apps, by permission.
- **A narrow overview.** Tiles shrink and wrap instead of disappearing, down to about 700 pixels.
- **Clearer errors.** Errors wrap in the footer, and subscriptions show the start of their ID.

## Quick start

**New: Set up a customer.** One window takes you from download to the first device in about 10 minutes: where devices send their progress, sign in, storage, customer and devices.
It checks what your account may do first, continues where you stopped, and every step is safe to run twice.
It keeps each customer's data in customer storage, a storage account in the customer's own Azure, so the customer holds it and nothing of its devices goes to your Azure. **Hosted storage**, one storage account in your Azure that holds all your customers, is coming later for new setups; a PC that has it set up already keeps using it.
Read [docs/QUICKSTART.md](docs/QUICKSTART.md); the paths below are the same setup one window at a time, with Hosted storage, for a PC that has it set up. On a new PC, use **Set up a customer**.

Pick the path that fits. Each one stands on its own.

| I want to | Setup | Go to |
|---|---|---|
| See what deploys on this PC now | None | [A](#a-follow-this-pc-now-no-setup) |
| Follow SCCM task sequences on other devices | An SMS Provider connection, or Set up a customer and two steps in the task sequence | [B](#b-follow-sccm-task-sequences) |
| Follow Intune Autopilot devices at customers | Set up a customer: storage, the customer and a platform script | [docs/QUICKSTART.md](docs/QUICKSTART.md#the-short-way), or [C](#c-follow-intune-autopilot-devices-at-customers) with Hosted storage |

### A. Follow this PC now (no setup)

1. Download `TrackVice.exe` and start it **as administrator**. Without that, logs and registry keys that need administrator rights are left out.
2. On the welcome page, choose **Follow this device**. TrackVice reads the PC and keeps watching it.
3. Open the tabs to see what happens: **Progress**, **Timeline**, **Gantt**, **Findings** and **Session**.
4. To watch an Autopilot device in OOBE or the ESP, press Shift+F10 and run `TrackVice.exe` from a USB stick or a share. In a task sequence, press F8 and run it there. On a device that deploys, TrackVice follows it at once and shows no welcome page.
5. Want to look around first? Choose **Look around** on the welcome page. It plays a made-up Autopilot deployment, and `TrackVice.exe --demo osd` plays a task sequence. Nothing on your PC or in Intune is used.

<img src="docs/images/trackvice-osd-vice.png" width="900" alt="A task sequence demo in the Vice theme">

### B. Follow SCCM task sequences

You can follow a task sequence in two ways. Both show up in **Devices > SCCM / on-premises**.

- **Without the agent (read only).** Choose **Devices > SCCM / on-premises > SMS Provider connection** and enter the server, usually the site server. TrackVice connects with your Windows account and reads the status message each step sends to the site. You need a role that can read task sequence deployment status, such as Read-only Analyst. Then open **Task sequences in SCCM**. A step shows only after it has reported.
- **With the agent (every log line, also in Windows PE).** The agent runs in the task sequence and uploads the whole session to Azure storage or a share. On a new PC, use **Customers > Set up a customer** and choose **SCCM task sequence** on its Devices step: it makes the storage, the customer, the package and the two steps in one window ([docs/QUICKSTART.md](docs/QUICKSTART.md#3-the-steps)). The steps below use the separate windows, for a PC that has Hosted storage set up:

1. **Hosted storage.** It is set up on this PC (**Settings > Hosted storage and agents**). It is coming later for new setups, so on a PC without it use Set up a customer instead.
2. **Add your organization as a customer.** Choose **Customers > Add customer**. In step 2 you can choose **Skip**, since SCCM needs no Intune script. Create makes a private container and a customer code.
3. **Connect to the SMS Provider.** Choose **Devices > SCCM / on-premises > SMS Provider connection**.
4. **Add the agent to a task sequence.** Choose **Customers > Add the agent to a task sequence**. TrackVice makes the package **TrackVice agent**, and adds a step after Partition Disk and one after Setup Windows and ConfigMgr. It shows what it will change, asks first and keeps a copy of the task sequence so that **Undo** works. To do it by hand, put the customer code in a file such as `Contoso.customer` next to TrackVice.exe in the package and use a Run Command Line step with `TrackVice.exe /agent-start /customer-file Contoso.customer`.
5. **Check the boot image.** The Windows PE part needs the **WinPE-NetFx** component on the boot image.
6. **Run the task sequence on a test device**, and open **Devices > SCCM / on-premises > Devices with the agent in a task sequence**. The device shows up while it runs.

<img src="docs/images/trackvice-ts-agent.png" width="620" alt="The agent in a task sequence: the command and where the steps go">

The details are in [docs/AGENT.md, SCCM task sequences](docs/AGENT.md#sccm-task-sequences).

### C. Follow Intune Autopilot devices at customers

This is the full setup with the separate windows and Hosted storage, for a PC that has Hosted storage set up: once for Hosted storage, and then once for each customer. **Set up a customer** does the same in one window, and puts each customer's data in customer storage instead (see [docs/QUICKSTART.md](docs/QUICKSTART.md#3-the-steps)). Hosted storage is coming later for new setups.

The **Get started** page (Devices > Get started) walks through the same steps and ticks each one when TrackVice sees it is done. Its first step is the storage for the devices' data: customer storage, a storage account in each customer's own Azure made by **Set up a customer**. Hosted storage is under it, greyed out as coming later.

<img src="docs/images/trackvice-get-started.png" width="620" alt="The Get started page">

1. **Hosted storage.** On a PC that has it, **Settings > Hosted storage and agents** shows it, with **Set up again**. It is one storage account in your own Azure for all customers. You need Contributor on the subscription for a new account, or Storage Account Contributor on an existing one. See [Permissions](#permissions).

   <img src="docs/images/trackvice-your-storage.png" width="620" alt="Hosted storage: what you need, then sign in to Azure">

2. **Add the customer.** Choose **Customers > Add customer**. Step 1 asks for the customer name. Step 2 signs in to the customer's tenant. Step 3 shows exactly what **Create** will make, and nothing is made before you press it.

   <img src="docs/images/trackvice-add-customer.png" width="620" alt="Add customer, step 1">

3. **Choose who gets the script (step 3).** The default creates the group **TrackVice - Autopilot devices**, which holds every Autopilot device. In a production tenant, start with **a group I choose** that holds a few test devices, then change the assignment later.

   <img src="docs/images/trackvice-add-customer-create.png" width="620" alt="Add customer, step 3: what Create makes and who gets the script">

4. **Press Create.** TrackVice makes a private container `tv-<customer>`, two links, the **customer code**, and the script `Install-TrackViceAgent-<customer>.ps1` to copy, or to save with **Save the script** (the file holds the code: delete it after use). If you signed in to Intune, it also adds the platform script **TrackVice agent**. If you skipped that, add the script to Intune yourself: system context, no signature check, 64-bit PowerShell, assigned to a device group.
5. **Test on one device.** On a test PC, in PowerShell as administrator, run `.\TrackVice.exe /agent-install /customer "<customer code>"`. Check that it appears in the list (next step), then run `TrackVice.exe /agent-remove` to take it off again.
6. **Follow the devices.** Choose **Devices > Intune / cloud > Devices with the TrackVice agent**, with the customer chosen at the top. A device shows up during device setup. Select it and choose **Watch this device** to see it as if you sat at it.

**A share instead of Azure storage.** For domain-joined devices on the company network (SCCM task sequences and Hybrid Autopilot), **Customers > New customer with links** also offers **Share (UNC)** in step 2, such as `\\server\TrackVice\Contoso`. TrackVice checks the share from your PC, shows the permissions the devices need and copies the icacls commands. The Links step is skipped, TrackVice.exe and the signed agent update are put in an `agent` folder on the share, and the script and the task sequence command use the share. It does not fit cloud-only Autopilot devices on the internet. See [docs/AGENT.md](docs/AGENT.md#alternative-a-folder-instead-of-a-storage-account).

**Without Azure storage.** **Customers > Manage customers… > Own web server…** sets up a web server of the customer's own, such as nginx, that the agents upload to (it needs Hosted storage on this PC, for TrackVice and its updates); **Intune status…** on a customer's row adds the remediation **TrackVice status**, which reports each device's apps and setup steps about once an hour with no agent and nothing secret on the devices. Both are in [docs/WITHOUT-AZURE.md](docs/WITHOUT-AZURE.md), with what each gives and leaves out.

<img src="docs/images/trackvice-agent-list.png" width="900" alt="Devices with the TrackVice agent">

The guide has every step, the customer code, the storage layout and what to do when something fails: [docs/AGENT.md](docs/AGENT.md). What the agent collects about devices and users, where it is kept, for how long, and how to delete it: [docs/PRIVACY.md](docs/PRIVACY.md).

## Features

### Overview and progress

**Overview** (Alt+Home) is the home page on a PC that is not deploying. It shows the devices deploying now, today and the last 7 days, what needs attention (failed devices, agents that stopped sending, findings, a newer version to publish), and which version each customer's agents run and what the place they update from has, recent and pinned devices, and setup. Choose all customers or one, and Intune, SCCM or both. It fits a narrow window.

<img src="docs/images/trackvice-overview.png" width="900" alt="The overview">

<img src="docs/images/trackvice-overview-narrow.png" width="450" alt="The overview in a narrow window, 700 pixels wide">

When you follow a deployment, the header shows how far it has come as a ring, the time left with the clock it should be done, its state and how long it has run. The cards count items, in progress, waiting, failed and findings, and click to filter. The phases are connected steps with their state and progress. **Progress** lists every item under its phase, with its state, tries, duration and its last event. The details pane says what happened, the likely why and what to do, shows every attempt on a small timeline, the command line, IDs and the raw log line, with Open in LogVice at that line.

**Ctrl+K** opens one box to search, jump or act: a device, an action on the device in the window, a page or a setting.

### Timeline, Gantt and Findings

- **Timeline** lists every event from every source, newest first. Select one to see the raw log line behind it.
- **Gantt** shows one bar per item across time, grouped by phase, with a line for each restart.
- **Findings** says what needs attention: what happened, what it means and what to do next, with the evidence.

![The timeline with the raw line behind an event](docs/images/trackvice-timeline.png)

![The Gantt tab](docs/images/trackvice-gantt.png)

![Findings for a failed Win32 app](docs/images/trackvice-findings-dark.png)

The finding types, and what each deployment type reads from, are in [docs/REFERENCE.md](docs/REFERENCE.md#findings).

### Other devices

**Devices** (Ctrl+D) lists deployments on other devices and follows the one you pick, in the same window. A switch at the top chooses **Intune / cloud** or **SCCM / on-premises**.

- **Autopilot in Intune** reads the deployment events through Microsoft Graph, read only. It lags behind the device and has no log lines.
- **Task sequences in SCCM** reads the status messages from your site.
- **Devices with the TrackVice agent** shows everything the device itself sees, with the log lines.
- **Wall view** shows every device with the agent on one screen, for the room where devices are set up.

![Autopilot deployments from Intune](docs/images/trackvice-intune-list.png)

![One device with the agent](docs/images/trackvice-agent-device.png)

### Pre-flight check

**Devices > Intune / cloud > Pre-flight check** asks Intune, before a device deploys, whether it will: is the serial number registered in Autopilot with a profile, which groups the device is in, which Enrollment Status Page applies and whether its time limit is enough compared with your earlier deployments, and whether the required apps and their dependencies are assigned. Each device gets **Ready**, **Check** or **Will fail**, with what to fix. It only reads. The permissions are in [docs/REFERENCE.md](docs/REFERENCE.md#pre-flight-check).

<img src="docs/images/trackvice-preflight.png" width="900" alt="Pre-flight check for six serial numbers">

### TrackVice Live

**Share live view…** on a device with the agent makes a link to a web page that follows the device while it deploys, for someone without TrackVice. Customers > **Live view…** turns it on for a customer, shares every device of the customer, and lists and stops the links. The page, the summaries and the settings stay in the customer's own storage account. See [docs/LIVE.md](docs/LIVE.md).

### Collect diagnostics

On a device with the TrackVice agent, **Collect diagnostics** asks the agent for its logs, the MDM diagnostics of Windows (Autopilot, enrollment, provisioning and TPM), the MDM event logs, a PolicyVice snapshot, `dsregcmd /status` and the Intune Management Extension registry keys. The request is signed with your update key, is for that one device, is valid for 2 hours and is used once, and the agent only runs its own fixed list of tools. The result opens in LogVice and PolicyVice or is saved as a zip. See [docs/AGENT.md](docs/AGENT.md#collect-diagnostics).

### MDM errors on a device with the agent

When the agent sees MDM errors, it sends an MDM pack by itself: the device's MDM event logs and a PolicyVice snapshot of its policies. Under the finding, **MDM events in LogVice** opens the device's MDM event log at the first error, and **Policies in PolicyVice** opens every setting the device got, the same two buttons as for the PC TrackVice runs on. `/no-mdm-pack` turns it off. See [docs/AGENT.md](docs/AGENT.md#the-mdm-pack).

<img src="docs/images/trackvice-diagnostics.png" width="620" alt="Collect diagnostics, uploaded">

### Customer report

**Export > Customer report (PDF)** makes a clean report of one deployment to hand to the customer: the result, the phases, every app, policy and step, what TrackVice found, network outages and restarts, with secrets masked. **Report...** on Overview makes one for all devices in a period, with the key figures, a chart per day and a page per device. It is saved as HTML and, with Microsoft Edge on the PC, as PDF.

<img src="docs/images/trackvice-customer-report.png" width="620" alt="A customer report for one device">

### Compare, Statistics and Reference

- **Compare** puts two enrollments side by side and shows what differs.
- **Statistics** goes over every session the agents uploaded in the last 24 hours, 7, 30 or 90 days, and exports to CSV and Power BI.
- **Reference** keeps one good enrollment, compares every other one with it and writes a ready to ship report.

![Two enrollments compared](docs/images/trackvice-compare.png)

![Statistics for devices with the agent](docs/images/trackvice-stats.png)

### Names from Intune

A device knows platform scripts, remediations and some apps by ID only. **Devices > Names from Intune** reads the names from Intune, so a script that shows as "Platform script" with the start of its ID gets its real name. Each lookup is its own switch, with its own read permission, and the sign-in asks only for the ones you tick. The names are kept for each customer, and read again once a day.

<img src="docs/images/trackvice-names.png" width="620" alt="Names from Intune: scripts, apps, remediations and configuration profiles">

### Downloads of scripts and app details

In a deployment you follow for a customer, right-click an Intune script or remediation, an app, an SCCM task sequence step or an SCCM application and choose **Download…**. You get the script text, command lines or, for an app, its install and uninstall command, detection rule, requirements, return codes and assignments. Installer files are not downloaded.

It is off until you turn on **Allow downloading scripts and app details** for the customer in Settings > Customers. **Ask before each download** and **Hide secrets in downloads** are on at first, and every download is written to `downloads.log` (time, Windows user, customer, item and file name, never the content).

<img src="docs/images/trackvice-downloads-settings.png" width="620" alt="The download settings">

<img src="docs/images/trackvice-download-dialog.png" width="480" alt="The question before a download">

### Compact view and themes

**Compact** (Ctrl+M) opens a small window that stays on top: the phase, what is installing now, overall progress and the counts. It is made for OOBE screens and for watching over someone's shoulder.

<p align="center"><img src="docs/images/trackvice-compact.png" width="480" alt="The compact view"></p>

Pick a theme in Settings, with the Theme button, or with `--theme <name>`: **Vice** (the default), **Dark**, **Light**, **Terminal**, **Amber** or **Synthwave**.

![The findings in the Light theme](docs/images/trackvice-findings-light.png)

### LogVice

Every item and event has **Open in LogVice**, which opens the log behind it (Ctrl+L). When you watch a device with the agent, **Vice tools > Logs from the device** downloads the zip of logs the device uploaded and opens it. If LogVice is not on the PC, its button asks first, then downloads it from GitHub and checks it against the release's `SHA256SUMS.txt`.

### Signing in

TrackVice signs in to Microsoft Entra ID for Intune, Azure and Azure Key Vault. By default it signs in **in your browser**: it opens your default browser on the Microsoft sign-in page, and the browser comes back to this PC only (`http://localhost`, a port Windows picks) with the answer. On a PC joined to Entra ID, with Microsoft Edge, the browser signs in with the PC's own sign-in, so it is often one click and no password or code. TrackVice uses the authorization code flow with PKCE, listens on the loopback address only, and closes the listener when the sign-in has ended, is cancelled or runs out after 3 minutes.

- **A code instead.** **Sign in with a code instead** is in every sign-in window. TrackVice also changes to a code by itself when the browser cannot be started, when it cannot listen on this PC, or when Microsoft says the redirect address is not allowed. Clouds other than the public one (Azure Government, China) keep the code.
- **Another account.** **Use another account** asks which account to use, even when the browser could sign in by itself.
- **Your own app registration.** For the browser sign-in it needs the redirect URI `http://localhost` under **Authentication > Add a platform > Mobile and desktop applications**. Without it Microsoft shows `AADSTS50011` in the browser and TrackVice offers the code. The sign-in with a code needs **Allow public client flows** set to Yes, as before. The button that makes the app registration adds both.
- **Settings.** **Settings > Intune / cloud > Sign in with**: Browser (the default) or A code, kept for your Windows user.
- **Policy.** Administrators can fix the choice for every user with the string value `SignInMethod` (`Browser` or `DeviceCode`) under `HKLM\SOFTWARE\Policies\TrackVice`. The files for Group Policy and Intune are in [policy/](policy/): `TrackVice.admx` and `en-US/TrackVice.adml`. Use `DeviceCode` for a PC without a browser, and `Browser` for a tenant that blocks the device code flow.
- The app names are as before: Microsoft Graph Command Line Tools for Intune and Key Vault, Microsoft Azure PowerShell for Azure. Same permissions, same consent. Tokens and codes go only to `login.microsoftonline.com` and the Microsoft services TrackVice already uses, and are never written to a log.

### More

Save and share the session, export an HTML report or CSV, run reports from the command line, and use the keyboard shortcuts. The whole list is in [docs/REFERENCE.md](docs/REFERENCE.md#command-line).

## Same setup on every PC

Your customers, Hosted storage and the update key live on one PC and one Windows user. With an **Azure Key Vault** in your own subscription, a second PC gets the same setup after one Entra ID sign-in.

1. **Make the vault.** It must use **Azure RBAC** as its permission model. Give people the role **Key Vault Secrets User** to read, and **Key Vault Secrets Officer** to add and change.
2. **On the first PC,** choose **Settings > Customers > Key Vault**, enter the vault name or its address, and press **Sign in**. Then press **Save customers to the vault** and pick the customers. Press **Save my setup to the vault** to save Hosted storage and the update key too.
3. **On another PC,** enter the vault, press **Sign in**, then **Get customers from the vault** and **Get my setup from the vault**. That PC can now publish and add customers like the first one.

<img src="docs/images/trackvice-key-vault.png" width="620" alt="Customers in the Key Vault: sign in, get customers, save customers">

<img src="docs/images/trackvice-vault-setup.png" width="620" alt="My setup in the vault: save, get and check">

What to know:

- Customers are one secret each. **My setup** is two secrets whose names start with `trackvice-`: one for Hosted storage (the account, the links and the account key) and one for the update key.
- **Save** only adds and updates. TrackVice never deletes anything in the vault, asks before it overwrites a secret that changed after your last sync, and never replaces a key on the PC without asking.
- The update key is the one secret that lets someone sign updates for every device. Give the role on that one secret only to the people who may publish. Azure RBAC can be set per secret. An account that can read the customers but not the update key gets the rest, and TrackVice says so.
- Key Vault encrypts the secrets and logs who read them. Conditional Access and MFA apply to the sign-in. Each PC keeps its own copy, so it works offline.
- **Get my setup from the vault** is also in **Publish** (when it finds another update key) and on **Get started**.

## Permissions

TrackVice only reads, except where you press a button that creates something. This table says what each feature needs. Graph permissions are **delegated** (they work as the signed-in account) and need consent in the tenant. [Who gives consent, and how](docs/AGENT.md#what-you-need).

| Feature | Azure role | Microsoft Graph permission | Other |
|---|---|---|---|
| Follow this PC | None | None | Run as administrator to see everything |
| Autopilot in Intune (the list) | None | `DeviceManagementManagedDevices.Read.All` | An Intune role that can read devices |
| Names from Intune: scripts and remediations | None | `DeviceManagementScripts.Read.All` | Each lookup is its own switch |
| Names from Intune: apps | None | `DeviceManagementApps.Read.All` | |
| Names from Intune: configuration profiles | None | `DeviceManagementConfiguration.Read.All` | |
| Download scripts, remediations | None | `DeviceManagementScripts.Read.All` | Turn on **Allow downloading** for the customer |
| Download app details | None | `DeviceManagementApps.Read.All` | The same switch |
| Download SCCM steps and applications | None | None | The SMS Provider connection |
| Check devices before enrollment | None | `DeviceManagementServiceConfig.Read.All`; optional `DeviceManagementApps.Read.All` (names of blocking apps) and `Device.Read.All` (groups of a device) | |
| Task sequences in SCCM | None | None | Remote WMI to the SMS Provider, and a role that reads deployment status, such as Read-only Analyst |
| Add the agent to a task sequence | None | None | A security role in the console that can modify packages and task sequences |
| Hosted storage, list subscriptions and accounts | **Reader** (or Contributor or Owner) on the subscription | None | See [Troubleshooting](#troubleshooting) |
| Hosted storage, a new account | **Contributor** or **Owner** on the subscription | None | Makes the resource group and the account |
| Hosted storage, an existing account | **Storage Account Contributor** on the account | None | TrackVice reads its key and makes the container |
| Add customer, in Hosted storage | **Storage Account Contributor** on the Hosted storage account, only when the key is not kept on this PC | None | |
| Set up a customer, customer storage (the default) | **Contributor** on a subscription of the customer, or on the resource group `rg-trackvice`, for a new account; **Storage Account Contributor** on an existing one | None | Signs in to Azure in the tenant of the Intune sign-in. A guest account there works when it has the role |
| Add customer, customer storage | **Contributor** on a subscription or resource group for a new account, or **Storage Account Contributor** on an existing one | None | Sign in with an account of the customer's tenant |
| Add customer, the Intune part | None | `DeviceManagementScripts.ReadWrite.All` and `Group.ReadWrite.All` | Intune Administrator role, or an Intune role that can add and assign platform scripts. A dynamic group needs Entra ID P1 |
| Customer code…, Update the script in Intune | None | `DeviceManagementScripts.ReadWrite.All` | The same Intune role |
| Status through Intune, set up | None | `DeviceManagementScripts.ReadWrite.All` and `Group.ReadWrite.All` | An Intune role that can add remediations, and a Remediations licence (Windows Enterprise E3/E5, Education A3/A5 or VDA) |
| Status through Intune, the list | None | `DeviceManagementScripts.Read.All` | Turned on in Names from Intune > Remediations by the setup |
| Own web server | None | As Add customer, the Intune part | A server with https that you or the customer runs |
| New customer with links, the Intune part | As Hosted storage | `DeviceManagementScripts.ReadWrite.All` and `GroupMember.Read.All` | The same Intune role |
| Make the app registration | None | `Application.ReadWrite.All` | Application Developer, Application Administrator or Cloud Application Administrator |
| Key Vault: read customers and setup | None (Azure RBAC on the vault) | None | **Key Vault Secrets User** on the vault. Sign-in is Entra ID, with Azure Key Vault `user_impersonation` |
| Key Vault: save customers and setup | None (Azure RBAC on the vault) | None | **Key Vault Secrets Officer** on the vault |

Notes:

- **Azure roles.** Contributor cannot give roles to others, so an Owner of the subscription gives them: in the Azure portal, open the subscription, then **Access control (IAM)** and **Add role assignment**. A role given a minute ago can take a few minutes to work.
- **Consent.** A Global Administrator, Privileged Role Administrator, Cloud Application Administrator or Application Administrator can give it. In the Microsoft Entra admin center, open **Enterprise apps**, the app, **Permissions** and **Grant admin consent**.
- **The app.** TrackVice signs in as Microsoft Graph Command Line Tools, or as your own app registration set in Settings. See [App registration](docs/AGENT.md#app-registration), which lists each permission and its ID.
- **The Reader row.** Listing subscriptions, resource groups and storage accounts is a read on the subscription. The code does not name the role; Reader, Contributor and Owner all allow it.

## Troubleshooting

[docs/TROUBLESHOOTING.md](docs/TROUBLESHOOTING.md) lists the common problems with their cause and fix in one table: an empty device list, an agent on an old version, 403 on a link, Hosted storage greyed out, and more. The ones below have more detail.

**The Existing account list in Hosted storage is empty.**
It says "This subscription has no storage accounts" and, under it, what Azure answered: the subscription, how many resource groups and storage accounts it found, and the account you are signed in as. Check two things. First, the subscription in the **Subscription** box and the **ID** line under it: it must be the one that holds the account. Pick another subscription if not. Second, your account needs **Reader** (or more) on that subscription, or Azure returns an empty list. If the subscription is in another tenant, enter that tenant in **Azure tenant** and sign in again.

**"Your account may not create the resource group …" or "not authorized … resourcegroups/write".**
You chose **New account**, and your account cannot make the resource group. Either the box shows the wrong subscription (check the ID line), or you lack **Contributor** or **Owner** on it. Ask an Owner of the subscription to give the role, or choose **Existing account** instead: that makes no resource group, and needs only **Storage Account Contributor** on the account.

**Publish says "Not published: latest.json … is signed with another update key than the one on this PC".**
The version in Hosted storage was signed with a different update key, often from the first PC, so devices would refuse what this PC makes. Do not make a new key: that would break every customer code. Press **Get my setup from the vault** in Publish (see [Same setup on every PC](#same-setup-on-every-pc)), or publish from the first PC.

**Agents never update, and Overview says "publish here".**
A customer made with its own storage account or a share checks that place for updates, not Hosted storage. Open **Customers > Publish agent update**: it lists every place the agents check, what is published there and whether this PC can write there. For a place without write access, press **Add a link** and paste a link with Read, Create and Write for that container, then press **Publish**. See [Update locations](docs/AGENT.md#update-locations).

**No names from Intune.**
Names come from the customer in use, so choose that customer and run **Devices > Names from Intune** for its tenant. Sign in with an account of that tenant and give consent when it asks. Each switch needs its own permission, and a lookup without it fails alone while the others still work. If the sign-in is stale, use **Settings > Intune / cloud > Intune sign-in > Sign out** and try again.

**The update is refused while you follow a deployment.**
TrackVice says "It is not installed while TrackVice follows a deployment on this device, because the update restarts TrackVice." Update when the deployment is done, or download it and install it on another PC.

**The browser sign-in never finishes, or Microsoft shows `AADSTS50011` in the browser.**
Microsoft shows this error in the browser and does not send it back to TrackVice, so TrackVice only sees a timeout after 3 minutes. It means the app registration you set as Client ID has no redirect URI `http://localhost`. Add it under Authentication > Mobile and desktop applications, or choose **Sign in with a code instead**, or set **Settings > Intune / cloud > Sign in with** to A code.

**Something else.** Look in [docs/AGENT.md, Troubleshooting](docs/AGENT.md#troubleshooting). It lists the messages of the platform script, the agent and Add customer, and what each one means.

## Privacy and data

TrackVice only reads. It never starts, retries or cancels a deployment, and writes nothing to the device except its own settings in `HKCU\Software\TrackVice` and the files you save.

- **Network.** At every start and every 6 hours while it is open, it asks `api.github.com` for the latest release, unless you turn that off in Settings > Updates (or the policy value `DisableUpdateCheck`). It sends nothing about you or your devices. Otherwise it connects to what you set up and follow: Overview and the device lists read the customers' upload places, Intune and SCCM on their own (more often while something deploys, not while the window is minimised; Settings > General > Refresh), and **Devices**, **Hosted storage** and **Publish agent update** talk to Microsoft Graph, the SMS Provider you name, the upload location you enter, Azure and your Key Vault.
- **What is kept, and how.** Upload links, the Intune sign-in, the account key of Hosted storage and customer codes are encrypted for your Windows account. The update key is in `%LOCALAPPDATA%\TrackVice\agent-update-key.bin`, encrypted the same way.
- **The agent** is the one exception, and only where you install it: it adds a scheduled task, a folder in Program Files and a registry key, uploads the device's session to the location you gave it (a change within seconds, and every minute while nothing changes, every 10 minutes when idle), and removes itself when its time is up. Passwords, keys and tokens are masked before anything leaves the device.
- **Checks.** **Security check of this PC** (Settings > Data and privacy, or Ctrl+K) checks the TrackVice folders, the update key and the kept sign-ins; `TrackVice.exe /agent-check`, as administrator on a device, checks the installed agent and changes nothing. What is collected and how to delete it is in [docs/PRIVACY.md](docs/PRIVACY.md).
- **Nothing is sent by TrackVice itself**, unless you turn on anonymous usage data (Settings > Data and privacy, off until you do). The Help menu can open a pre-filled GitHub issue or e-mail, and you send it.

The full list of what changes where, and what the agent sends, is in [docs/REFERENCE.md](docs/REFERENCE.md#privacy-and-safety) and [docs/AGENT.md](docs/AGENT.md#what-is-uploaded-and-security).

## More documentation

| Guide | Contents |
|---|---|
| [docs/QUICKSTART.md](docs/QUICKSTART.md) | The short way to the first device, Set up a customer step by step, Check my setup, and the words used |
| [docs/TROUBLESHOOTING.md](docs/TROUBLESHOOTING.md) | What you see, the usual cause and the fix, in one table |
| [docs/AGENT.md](docs/AGENT.md) | The agent: Hosted storage, Add customer, the customer code, task sequences, updates, Key Vault, troubleshooting |
| [docs/LIVE.md](docs/LIVE.md) | TrackVice Live: turn it on for a customer, share a device or all devices, stop links, what viewers see, cost |
| [docs/WITHOUT-AZURE.md](docs/WITHOUT-AZURE.md) | Status through Intune and Your own web server: what they give, set up, test and limits |
| [docs/REFERENCE.md](docs/REFERENCE.md) | What TrackVice shows and follows, every finding, settings, the command line, keys, privacy and limits |
| [docs/TESTING.md](docs/TESTING.md) | The checklist for checking TrackVice against the logs during real deployments |
| [docs/RELEASE.md](docs/RELEASE.md) | How a release is made |
| [CHANGELOG.md](CHANGELOG.md) | Every change, version by version |
| [ROADMAP.md](ROADMAP.md) | What is planned |

## Build from source

TrackVice is plain C# 5 and Windows Forms on .NET Framework 4.5, with no NuGet packages, like LogVice and PolicyVice.

**On Windows**, with the compiler that ships with .NET Framework:

```powershell
.\build.ps1          # TrackVice.exe
.\build.ps1 -Msi     # also TrackVice.msi, needs WiX Toolset 3
```

**On Linux or macOS**, with Mono and msitools:

```sh
./build.sh           # TrackVice.exe
./package.sh         # TrackVice.exe and TrackVice.msi
./tests/run.sh       # the tests
```

The source layout is in [docs/REFERENCE.md](docs/REFERENCE.md#build-from-source). Releases are described in [docs/RELEASE.md](docs/RELEASE.md).

## Using TrackVice? Tell me

TrackVice sends nothing to its author unless you turn on **anonymous usage data** (Settings > Data and privacy, off until you do; see [Privacy](docs/PRIVACY.md#anonymous-usage-data)). Otherwise the author only knows you use it when you say so.

- **Help > Tell the author you use TrackVice**: name, company, e-mail and what you use it for, all optional. It opens an e-mail to [dbal.itx@gmail.com](mailto:dbal.itx@gmail.com) or a [GitHub discussion](https://github.com/Baldissera88/TrackVice/discussions) with the text, and you send it.
- **Help > Report a problem**: what happened, what you expected and the steps to repeat it. TrackVice fills in its version, the Windows version, what was open and the last errors it showed, and lists them on the page before anything leaves. Customer names, tenants, device names and links in those errors are replaced. It opens a [bug report](https://github.com/Baldissera88/TrackVice/issues/new?template=bug_report.yml) or an e-mail. A log bundle, with secrets masked, is saved for you to look through and attach yourself.
- **Help > Suggest a feature**: what you would like, why, and how you would use it, as a [feature request](https://github.com/Baldissera88/TrackVice/issues/new?template=feature_request.yml), a discussion or an e-mail.
- **Help > Downloads** shows how often each release was downloaded from GitHub.

None of these is offered on the command line, as the agent, in Windows PE, during Windows setup or the ESP, while a task sequence runs or TrackVice follows a deployment on the device, or as SYSTEM.

## License

TrackVice is free to use, also at work and for customers, under the [Vice Tools License](LICENSE). The source code is public so you can see what TrackVice does, but it may not be copied, changed or shared without permission. Versions up to 2.5.0 keep the MIT license they were released with.

For other uses or questions, write to [dbal.itx@gmail.com](mailto:dbal.itx@gmail.com).

## Credits

Developed by **Daniel L. Baldissera**.
