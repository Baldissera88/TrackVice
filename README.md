<p align="center">
  <img src="docs/images/logo.png" alt="TrackVice logo" width="112">
</p>

<h1 align="center">TrackVice</h1>

<p align="center">
  Watch a Windows deployment while it happens: Intune Autopilot and SCCM task sequences, on the device or from your own PC. Also see the status of the phones and tablets enrolled in Intune. TrackVice has no server of its own: a deployment's data is kept in places you or your customer own.
</p>

![TrackVice following an Autopilot deployment](docs/images/trackvice-autopilot.png)

**[Download the latest release](https://github.com/Baldissera88/TrackVice/releases/latest)**: `TrackVice.msi` installs it, `TrackVice.exe` runs without an install. It needs .NET Framework 4.5 or later, which Windows 10 and 11 have.

## Start here: three steps

**The fastest first look takes about 3 minutes and installs nothing:** start TrackVice, open **Devices > Intune / cloud > Autopilot in Intune** and sign in. You see the devices Intune is setting up, as Intune reports them. To follow every step and log line of each device, live, add the agent:

1. **Download and start TrackVice** on your own PC. SmartScreen warns on the first start, because the files are not code signed.
2. **Choose Set up a customer.** One window makes the storage, the customer and the script in Intune. About 10 minutes.
3. **Enroll a test device.** It shows up in the device list during setup, and you watch every step.

Next: **[Quick start](docs/QUICKSTART.md)** has each click. Something wrong? **[Troubleshooting](docs/TROUBLESHOOTING.md)**. Only want to watch the PC you are on? Start TrackVice and choose **Follow this PC**: it needs no setup.

<p>
  <img alt="Version 3.1.5" src="https://img.shields.io/badge/version-3.1.5-005fb8">
  <a href="../../actions/workflows/build.yml"><img alt="Build" src="../../actions/workflows/build.yml/badge.svg"></a>
  <img alt="Windows 10, 11 and Server 2016 or later" src="https://img.shields.io/badge/Windows-10%20%7C%2011%20%7C%20Server%202016%2B-0078d4">
  <img alt=".NET Framework 4.5 or later, included in Windows" src="https://img.shields.io/badge/.NET%20Framework-4.5%2B%20(in%20Windows)-512bd4">
  <img alt="No dependencies" src="https://img.shields.io/badge/dependencies-none-0f7b0f">
  <a href="LICENSE"><img alt="Vice Tools License" src="https://img.shields.io/badge/license-Vice%20Tools%20License-6b4fbb"></a>
</p>

TrackVice shows every phase and every step, app, update and policy of a deployment, what each one is doing now, and the log line behind it. From your own PC it follows other devices: Autopilot deployments as Intune reports them, task sequences from your SCCM site and, with the small [TrackVice agent](docs/AGENT.md) on the devices, everything each device sees while it deploys. The Mobile page shows the status of the phones and tablets enrolled in Intune. TrackVice also follows the PC it runs on. The log behind any step opens in [LogVice](https://github.com/Baldissera88/LogVice) with one click. TrackVice updates itself after the first install, see [Updates](docs/REFERENCE.md#updates), and each release has `SHA256SUMS.txt` with the hash of every file.

**On this page:** [What's new in 3.0](#whats-new-in-30) · [Quick start](#quick-start) · [Features](#features) · [Same setup on every PC](#same-setup-on-every-pc) · [Permissions](#permissions) · [Troubleshooting](#troubleshooting) · [Privacy](#privacy-and-data) · [More documentation](#more-documentation) · [Build from source](#build-from-source) · [Earlier versions](#earlier-versions) · [License](#license)

## What's new in 3.1

**3.1.0 "Mobile".** A new page, **Mobile** (Ctrl+7, or Devices > Phones and tablets in Intune in the classic layout), shows the Android and iOS/iPadOS devices of a customer, read from Intune. Nothing is installed on a phone, it only reads, and nothing about phones is saved or uploaded. No agent update is needed.

<img src="docs/images/trackvice-new-mobile.png" width="760" alt="The Mobile page: phones and tablets grouped as Needs attention, Waiting, Not checked in and Healthy">

- **Phones and tablets, grouped.** Needs attention, Waiting, Not checked in and Healthy, each with a count and one line that says why. Choose a phone to see its enrolment, check-in, compliance, apps, configuration profiles and compliance policies. A failed profile names the setting to blame.
- **Set up a customer** with **No agent: Intune only** has a switch, **Phones and tablets**, off by default. It makes the Intune sign-in ask for two more read permissions. With an agent, Mobile asks for them itself the first time it is opened. A customer that signed in before sees one new consent the first time Mobile is opened, and a tenant that needs an administrator can approve it with **Copy message to admin**.
- **Updates.** The update waits while Windows Installer is busy, and the update check says why it failed and uses far fewer calls to GitHub.
- **Nothing is guessed.** A part that cannot be read shows as "not read", and the phone as "Partly read". See the [changelog](CHANGELOG.md).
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

<img src="docs/images/trackvice-new-overview.png" width="760" alt="The new Overview: cards for the time range, a ring for each device that deploys, what needs attention and the customers">

- **A sidebar and one time range.** Overview, Watch, Devices, Customers and Reports, with Back and Forward, search, a customer filter and one range (Today to Last 12 months) for every page. Ctrl+1 to Ctrl+6 go to the pages (3.1 adds Mobile, Ctrl+7) and Ctrl+B folds the sidebar.
- **Overview** shows what deploys now, what finished, the success rate and the median time against the period before, and what needs attention.
- **Devices** lists every device seen in the range in one table, with chips for Deploying, Failed and Older agent.
- **Customers** has a card for each customer with its storage, agents, live view, how long data is kept and the first thing to fix.
- **Reports** and **Settings** are pages in the window, with the exports of Reports and the same search, Changed list and Reset as the Settings window.
- **Lost connection.** TrackVice keeps what it last read and says "No connection - showing what was read at 10:42", with Retry. It reads again when the network is back.
- **Policy and command line.** The policy Layout (Classic or New) fixes the layout for everyone. `--layout new|classic` is for one run. See [The new layout](docs/REFERENCE.md#the-new-layout).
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

![Watch in the new layout with compact rows](docs/images/trackvice-new-watch-compact.png)

- **3.0.4** needs no agent update.
- **3.0.5: Apps where they belong, read from the device.** Apps assigned to the device are listed under Device setup, apps assigned to the user under Account setup, with a small "after setup" tag for apps that came later. Apps that are only available in Company Portal are in a folded "Available" group and never count as missing. The expected apps now come from the device's own app list, and Graph is only used before the device knows its apps. A finished deployment never shows "Still running": a required app that was not seen goes to "Not on the device", with the likely reasons and Open in Intune. Both layouts.

![A finished deployment with an app that is not on the device](docs/images/trackvice-new-watch-apps.png)

- **3.0.5 has a new agent: publish the agent once** (Publish in the status bar, or Settings > Agents and updates) so devices send their app list. Older agents keep working.
- **3.0.6: Easier admin approval.** When a customer's tenant wants an administrator to approve the sign-in app, **Copy message to admin** puts a ready message on the clipboard, with the link and the permissions, and the sign-in step says what happened instead of only timing out.

![The sign-in step with Copy message to admin](docs/images/trackvice-admin-consent.png)

- **3.0.6** needs no agent update.

## Quick start

**The fastest first look: sign in and read from Intune, nothing installed, about 3 minutes** ([A](#a-follow-intune-autopilot-devices-at-customers)). It shows the Autopilot devices Intune is setting up, as Intune reports them. For every step and log line of each device, live, you add the agent, a small program on each new device:

Most people then use **Set up a customer**: one window from download to the first device, in about 10 minutes. It checks what your account may do first, continues where you stopped, and every step is safe to run twice. Each customer's data is kept in customer storage, a storage account in the customer's own Azure, so the customer holds it and nothing of its devices goes to your Azure. Read [docs/QUICKSTART.md](docs/QUICKSTART.md).

Pick the path that fits. Each one stands on its own.

| I want to | Setup | Go to |
|---|---|---|
| See the Autopilot devices Intune is setting up, in about 3 minutes | None: sign in, nothing installed | [A](#a-follow-intune-autopilot-devices-at-customers) |
| Follow Intune Autopilot devices at customers, every step and log line | Set up a customer: storage, the customer and a script in Intune | [docs/QUICKSTART.md](docs/QUICKSTART.md#the-short-way) |
| Follow SCCM task sequences on other devices | An SMS Provider connection, or Set up a customer with the SCCM task sequence way | [B](#b-follow-sccm-task-sequences) |
| See what deploys on this PC now | None | [C](#c-follow-this-pc-now-no-setup) |

### A. Follow Intune Autopilot devices at customers

**First look, nothing installed (about 3 minutes).** Open **Devices > Intune / cloud > Autopilot in Intune** (in the new layout: the **Devices** page, then **Intune list…**) and sign in with an account that can read devices in the customer's Intune. TrackVice lists the Autopilot devices Intune is setting up, as Intune reports them: a few minutes behind the device, and without log lines. Nothing is installed and nothing is changed. The first sign-in in a tenant may need an administrator to approve Microsoft's sign-in app once. To keep the tenant as a customer in your list, choose **Set up a customer** and, on its first page, **No agent: Intune only**.

**With the agent (every step and log line, live).** Choose **Set up a customer** and follow the window: where devices send their progress (**Azure** is the default: a storage account in the customer's own Azure), sign in to the customer's Intune, storage, the customer, and which devices get the agent. Then enroll a test device and choose **Open the device list**. Every step is in [docs/QUICKSTART.md](docs/QUICKSTART.md#3-the-steps). **Help > Get started** lists the steps and ticks each one when TrackVice sees it is done.

**A share instead of Azure storage.** For domain-joined devices on the company network (Hybrid Autopilot and SCCM task sequences), choose **A file share in your network** on the first page of Set up a customer and give a path such as `\\server\TrackVice\Contoso`. **Check now** tells whether your PC can write there, before anything is copied; what the devices may do is not checked from your PC, so the page copies the icacls commands that give them their rights. TrackVice.exe and the signed agent update are put in an `agent` folder on the share, and the script and the task sequence command use the share. It does not fit cloud-only Autopilot devices on the internet. See [docs/AGENT.md](docs/AGENT.md#alternative-a-folder-instead-of-a-storage-account).

**Without storage.** **Status through Intune**, on the same first page, adds the remediation **TrackVice status**, which reports each device's apps and setup steps about once an hour with no agent and nothing secret on the devices. It is in [docs/WITHOUT-AZURE.md](docs/WITHOUT-AZURE.md), with what it gives and leaves out, and with the web server of the customer's own that a PC with Hosted storage can set up.

**Windows from earlier versions.** A PC that set up Hosted storage before also has the separate windows, such as **New customer with links** and **Own web server**. A new PC does not show them: [docs/REFERENCE.md](docs/REFERENCE.md#hosted-storage-and-the-separate-windows).

<img src="docs/images/trackvice-agent-list.png" width="900" alt="Devices with the TrackVice agent">

The guide has every step, the customer code, the storage layout and what to do when something fails: [docs/AGENT.md](docs/AGENT.md). What the agent collects about devices and users, where it is kept, for how long, and how to delete it: [docs/PRIVACY.md](docs/PRIVACY.md).

### B. Follow SCCM task sequences

You can follow a task sequence in two ways. Both show up in **Devices > SCCM / on-premises**.

- **Without the agent (read only).** Choose **Devices > SCCM / on-premises > SMS Provider connection** and enter the server, usually the site server. TrackVice connects with your Windows account and reads the status message each step sends to the site. You need a role that can read task sequence deployment status, such as Read-only Analyst. Then open **Task sequences in SCCM**. A step shows only after it has reported.
- **With the agent (every log line, also in Windows PE).** The agent runs in the task sequence and uploads the whole session to Azure storage or a share. Choose **Set up a customer**, and **SCCM task sequence** on its Devices step: it makes the storage, the customer, the package and the two steps in one window ([docs/QUICKSTART.md](docs/QUICKSTART.md#3-the-steps)). For a customer that is set up already, choose **Customers > Agent in a task sequence** (in the new layout, **More > Agent in a task sequence…** on the customer's card). TrackVice makes the package **TrackVice agent**, adds a step after Partition Disk and one after Setup Windows and ConfigMgr, shows what it will change, asks first and keeps a copy of the task sequence so that **Undo** works.

The Windows PE part needs the **WinPE-NetFx** component on the boot image. Run the task sequence on a test device, and open **Devices > SCCM / on-premises > Devices with the agent in a task sequence**: the device shows up while it runs.

<img src="docs/images/trackvice-ts-agent.png" width="620" alt="The agent in a task sequence: the command and where the steps go">

The details, and doing it by hand, are in [docs/AGENT.md, SCCM task sequences](docs/AGENT.md#sccm-task-sequences). A PC that has Hosted storage set up can also use the separate windows: [docs/REFERENCE.md](docs/REFERENCE.md#hosted-storage-and-the-separate-windows).

### C. Follow this PC now (no setup)

1. Download `TrackVice.exe` and start it **as administrator**. Without that, logs and registry keys that need administrator rights are left out.
2. On the welcome page, choose **Follow this PC**. TrackVice reads the PC and keeps watching it.
3. Open the tabs to see what happens: **Progress**, **Timeline**, **Gantt**, **Findings** and **Session**.
4. To watch an Autopilot device in OOBE or the ESP, press Shift+F10 and run `TrackVice.exe` from a USB stick or a share. In a task sequence, press F8 and run it there. On a device that deploys, TrackVice follows it at once and shows no welcome page.
5. Want to look around first? Choose **Look around** on the welcome page. It plays a made-up Autopilot deployment, and `TrackVice.exe --demo osd` plays a task sequence. Nothing on your PC or in Intune is used.

<img src="docs/images/trackvice-osd-vice.png" width="900" alt="A task sequence demo in the Vice theme">

## Features

### Overview and progress

**Overview** (Alt+Home) is the home page on a PC that is not deploying. It shows the devices deploying now, today and the last 7 days, what needs attention (failed devices, agents that stopped sending, findings, a newer version for the agents), and which version each customer's agents run and what the place they update from has, recent and pinned devices, and setup. Choose all customers or one, and Intune, SCCM or both. It fits a narrow window.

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

On a device with the TrackVice agent, **Collect diagnostics** asks the agent for its logs, the MDM diagnostics of Windows (Autopilot, enrollment, provisioning and TPM), the MDM event logs, a PolicyVice snapshot, `dsregcmd /status` and the Intune Management Extension registry keys. The request is signed with your update signature, is for that one device, is valid for 2 hours and is used once, and the agent only runs its own fixed list of tools. The result opens in LogVice and PolicyVice or is saved as a zip. See [docs/AGENT.md](docs/AGENT.md#collect-diagnostics).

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

### Phones and tablets (Mobile)

**Mobile** (Ctrl+7) shows the Android and iOS/iPadOS devices that are enrolled in Intune, read from Microsoft Graph with your own sign-in. It follows the customer filter. Phones are grouped as Needs attention, Waiting, Not checked in and Healthy; choose one to see its apps, profiles and compliance. It is status, not live progress: a phone reports to Intune every few hours. Read only, kept in memory only. See [REFERENCE.md](docs/REFERENCE.md#phones-and-tablets-mobile) and [PRIVACY.md](docs/PRIVACY.md#phones-and-tablets-31).

<img src="docs/images/trackvice-new-mobile-detail.png" width="760" alt="A phone selected on the Mobile page, with its enrolment, apps and profiles">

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

Your customers, Hosted storage and the update signature live on one PC and one Windows user. With an **Azure Key Vault** in your own subscription, a second PC gets the same setup after one Entra ID sign-in.

1. **Make the vault.** It must use **Azure RBAC** as its permission model. Give people the role **Key Vault Secrets User** to read, and **Key Vault Secrets Officer** to add and change.
2. **On the first PC,** choose **Settings > Customers > Key Vault**, enter the vault name or its address, and press **Sign in**. Then press **Save customers to the vault** and pick the customers. Press **Save my setup to the vault** to save Hosted storage and the update signature too.
3. **On another PC,** enter the vault, press **Sign in**, then **Get customers from the vault** and **Get my setup from the vault**. That PC can now update the agents and add customers like the first one.

<img src="docs/images/trackvice-key-vault.png" width="620" alt="Customers in the Key Vault: sign in, get customers, save customers">

<img src="docs/images/trackvice-vault-setup.png" width="620" alt="My setup in the vault: save, get and check">

What to know:

- Customers are one secret each. **My setup** is two secrets whose names start with `trackvice-`: one for Hosted storage (the account, the links and the account key) and one for the update signature.
- **Save** only adds and updates. TrackVice never deletes anything in the vault, asks before it overwrites a secret that changed after your last sync, and never replaces a key on the PC without asking.
- The update signature is the one secret that lets someone sign updates for every device. Give the role on that one secret only to the people who may update the agents. Azure RBAC can be set per secret. An account that can read the customers but not the update signature gets the rest, and TrackVice says so.
- Key Vault encrypts the secrets and logs who read them. Conditional Access and MFA apply to the sign-in. Each PC keeps its own copy, so it works offline.
- **Get my setup from the vault** is also in **Update the agents** (when it finds another update signature) and on **Get started**.

## Permissions

TrackVice only reads, except where you press a button that creates something. This table says what each feature needs. Graph permissions are **delegated** (they work as the signed-in account) and need consent in the tenant. [Who gives consent, and how](docs/AGENT.md#what-you-need).

| Feature | Azure role | Microsoft Graph permission | Other |
|---|---|---|---|
| Autopilot in Intune (the list) | None | `DeviceManagementManagedDevices.Read.All` | An Intune role that can read devices |
| Check devices before enrollment | None | `DeviceManagementServiceConfig.Read.All`; optional `DeviceManagementApps.Read.All` (names of blocking apps) and `Device.Read.All` (groups of a device) | |
| Names from Intune: scripts and remediations | None | `DeviceManagementScripts.Read.All` | Each lookup is its own switch |
| Names from Intune: apps | None | `DeviceManagementApps.Read.All` | |
| Names from Intune: configuration profiles | None | `DeviceManagementConfiguration.Read.All` | |
| Download scripts, remediations | None | `DeviceManagementScripts.Read.All` | Turn on **Allow downloading** for the customer |
| Download app details | None | `DeviceManagementApps.Read.All` | The same switch |
| Set up a customer, the Intune part | None | `DeviceManagementScripts.ReadWrite.All` and `Group.ReadWrite.All` | Intune Administrator role, or an Intune role that can add and assign platform scripts. A dynamic group needs Entra ID P1 |
| Customer code…, Update the script in Intune | None | `DeviceManagementScripts.ReadWrite.All` | The same Intune role |
| Status through Intune, set up | None | `DeviceManagementScripts.ReadWrite.All` and `Group.ReadWrite.All` | An Intune role that can add remediations, and a Remediations licence (Windows Enterprise E3/E5, Education A3/A5 or VDA) |
| Status through Intune, the list | None | `DeviceManagementScripts.Read.All` | Turned on in Names from Intune > Remediations by the setup |
| Own web server | None | As Set up a customer, the Intune part | A server with https that you or the customer runs |
| New customer with links, the Intune part | As Hosted storage | `DeviceManagementScripts.ReadWrite.All` and `GroupMember.Read.All` | The same Intune role |
| Make the app registration | None | `Application.ReadWrite.All` | Application Developer, Application Administrator or Cloud Application Administrator |
| Phones and tablets (Mobile) | None | `DeviceManagementManagedDevices.Read.All`, `DeviceManagementApps.Read.All`, `DeviceManagementConfiguration.Read.All` | An Intune role that can read devices, apps and configuration, such as Read Only Operator |
| Hosted storage, list subscriptions and accounts | **Reader** (or Contributor or Owner) on the subscription | None | See [Troubleshooting](#troubleshooting) |
| Hosted storage, a new account | **Contributor** or **Owner** on the subscription | None | Makes the resource group and the account |
| Hosted storage, an existing account | **Storage Account Contributor** on the account | None | TrackVice reads its key and makes the container |
| Set up a customer in Hosted storage | **Storage Account Contributor** on the Hosted storage account, only when the key is not kept on this PC | None | |
| Set up a customer, customer storage (the default) | **Contributor** on a subscription of the customer, or on the resource group `rg-trackvice`, for a new account; **Storage Account Contributor** on an existing one | None | Signs in to Azure in the tenant of the Intune sign-in. A guest account there works when it has the role |
| Set up a customer in Hosted storage, with the customer's own Azure | **Contributor** on a subscription or resource group for a new account, or **Storage Account Contributor** on an existing one | None | Sign in with an account of the customer's tenant |
| Key Vault: read customers and setup | None (Azure RBAC on the vault) | None | **Key Vault Secrets User** on the vault. Sign-in is Entra ID, with Azure Key Vault `user_impersonation` |
| Key Vault: save customers and setup | None (Azure RBAC on the vault) | None | **Key Vault Secrets Officer** on the vault |
| Download SCCM steps and applications | None | None | The SMS Provider connection |
| Task sequences in SCCM | None | None | Remote WMI to the SMS Provider, and a role that reads deployment status, such as Read-only Analyst |
| Agent in a task sequence | None | None | A security role in the console that can modify packages and task sequences |
| Follow this PC | None | None | Run as administrator to see everything |

Notes:

- **Consent.** A Global Administrator, Privileged Role Administrator, Cloud Application Administrator or Application Administrator can give it. In the Microsoft Entra admin center, open **Enterprise apps**, the app, **Permissions** and **Grant admin consent**.
- **The app.** TrackVice signs in as Microsoft Graph Command Line Tools, or as your own app registration set in Settings. See [App registration](docs/AGENT.md#app-registration), which lists each permission and its ID.
- **Azure roles.** Contributor cannot give roles to others, so an Owner of the subscription gives them: in the Azure portal, open the subscription, then **Access control (IAM)** and **Add role assignment**. A role given a minute ago can take a few minutes to work.
- **The Reader row.** Listing subscriptions, resource groups and storage accounts is a read on the subscription. The code does not name the role; Reader, Contributor and Owner all allow it.

## Troubleshooting

[docs/TROUBLESHOOTING.md](docs/TROUBLESHOOTING.md) lists the common problems with their cause and fix in one table: an empty device list, an agent on an old version, 403 on a link, Hosted storage greyed out, and more. The ones below have more detail.

**The Existing account list in Hosted storage is empty.**
It says "This subscription has no storage accounts" and, under it, what Azure answered: the subscription, how many resource groups and storage accounts it found, and the account you are signed in as. Check two things. First, the subscription in the **Subscription** box and the **ID** line under it: it must be the one that holds the account. Pick another subscription if not. Second, your account needs **Reader** (or more) on that subscription, or Azure returns an empty list. If the subscription is in another tenant, enter that tenant in **Azure tenant** and sign in again.

**"Your account may not create the resource group …" or "not authorized … resourcegroups/write".**
You chose **New account**, and your account cannot make the resource group. Either the box shows the wrong subscription (check the ID line), or you lack **Contributor** or **Owner** on it. Ask an Owner of the subscription to give the role, or choose **Existing account** instead: that makes no resource group, and needs only **Storage Account Contributor** on the account.

**Update the agents says "The devices did not get it: latest.json … is signed with another update signature than the one on this PC".**
The version in Hosted storage was signed with a different update signature, often from the first PC, so devices would refuse what this PC makes. Do not make a new update signature: that would break every customer code. Press **Get my setup from the vault** in Update the agents (see [Same setup on every PC](#same-setup-on-every-pc)), or run Update the agents on the first PC.

**Agents never update, and Overview says "update here".**
A customer made with its own storage account or a share checks that place for updates, not Hosted storage. Open **Customers > Update the agents…** (in the new layout **More > Update the agents…** on a customer's card): it lists every place the agents check, what is there now and whether this PC can write there. For a place without write access, press **Add a link** and paste a link with Read, Create and Write for that container, then press **Update the agents**. See [Update locations](docs/AGENT.md#update-locations).

**No names from Intune.**
Names come from the customer in use, so choose that customer and run **Devices > Names from Intune** for its tenant. Sign in with an account of that tenant and give consent when it asks. Each switch needs its own permission, and a lookup without it fails alone while the others still work. If the sign-in is stale, use **Settings > Intune / cloud > Intune sign-in > Sign out** and try again.

**The update is refused while you follow a deployment.**
TrackVice says "It is not installed while TrackVice follows a deployment on this device, because the update restarts TrackVice." Update when the deployment is done, or download it and install it on another PC.

**The browser sign-in never finishes, or Microsoft shows `AADSTS50011` in the browser.**
Microsoft shows this error in the browser and does not send it back to TrackVice, so TrackVice only sees a timeout after 3 minutes. It means the app registration you set as Client ID has no redirect URI `http://localhost`. Add it under Authentication > Mobile and desktop applications, or choose **Sign in with a code instead**, or set **Settings > Intune / cloud > Sign in with** to A code.

**Something else.** Look in [docs/AGENT.md, Troubleshooting](docs/AGENT.md#troubleshooting). It lists the messages of the platform script, the agent and Set up a customer, and what each one means.

## Privacy and data

TrackVice only reads. It never starts, retries or cancels a deployment, and writes nothing to the device except its own settings in `HKCU\Software\TrackVice` and the files you save.

- **Network.** At every start and every 6 hours while it is open, it asks `api.github.com` for the latest release, unless you turn that off in Settings > Updates (or the policy value `DisableUpdateCheck`). It sends nothing about you or your devices. Otherwise it connects to what you set up and follow: Overview and the device lists read the customers' upload places, Intune and SCCM on their own (more often while something deploys, not while the window is minimised; Settings > General > Refresh), and **Devices**, **Hosted storage** and **Update the agents** talk to Microsoft Graph, the SMS Provider you name, the upload location you enter, Azure and your Key Vault.
- **What is kept, and how.** Upload links, the Intune sign-in, the account key of Hosted storage and customer codes are encrypted for your Windows account. The update signature is in `%LOCALAPPDATA%\TrackVice\agent-update-key.bin`, encrypted the same way.
- **The agent** is the one exception, and only where you install it: it adds a scheduled task, a folder in Program Files and a registry key, uploads the device's session to the location you gave it (a change within seconds, and every minute while nothing changes, every 10 minutes when idle), and removes itself when its time is up. Passwords, keys and tokens are masked before anything leaves the device.
- **Checks.** **Security check of this PC** (Settings > Data and privacy, or Ctrl+K) checks the TrackVice folders, the update signature and the kept sign-ins; `TrackVice.exe /agent-check`, as administrator on a device, checks the installed agent and changes nothing. What is collected and how to delete it is in [docs/PRIVACY.md](docs/PRIVACY.md).
- **Nothing is sent by TrackVice itself**, unless you turn on anonymous usage data (Settings > Data and privacy, off until you do). The Help menu can open a pre-filled GitHub issue or e-mail, and you send it.

The full list of what changes where, and what the agent sends, is in [docs/REFERENCE.md](docs/REFERENCE.md#privacy-and-safety) and [docs/AGENT.md](docs/AGENT.md#what-is-uploaded-and-security).

## More documentation

| Guide | Contents |
|---|---|
| [docs/QUICKSTART.md](docs/QUICKSTART.md) | The short way to the first device, Set up a customer step by step, Check my setup, and the words used |
| [docs/TROUBLESHOOTING.md](docs/TROUBLESHOOTING.md) | What you see, the usual cause and the fix, in one table |
| [docs/AGENT.md](docs/AGENT.md) | The agent: customer storage, Hosted storage, the customer code, task sequences, updates, Key Vault, troubleshooting |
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

## Earlier versions

### What's new in 2.9

- **Set up a customer** handles cancelled sign-ins, the wrong tenant, Azure conflicts and a run that stopped half-way: Retry goes on where it stopped and makes nothing twice. See [Troubleshooting](docs/TROUBLESHOOTING.md).
- **Check my setup** is right on more lines and faster, with new lines for the sign-in tenant, devices that stopped sending mid-deployment and clocks that are off, and **Fix all** for the fixes that need no choice.
- **Settings**: **Changed** lists what is not at its default, each setting has **Reset**, policy-set values show **Locked**, and **Settings file** exports and imports your settings. The Refresh policy is now in the ADMX.
- **Agents cope with bad networks**: throttling, expired links, proxies, TLS inspection and offline time are told apart and waited out, and a failed self-update is rolled back. Folder and task are locked to SYSTEM and administrators.
- **Reading deployments**: summer and winter time, cut-off and rolled-over logs, superseded and Store apps, Continue on error steps, and Danish and German dates.
- **Faster** with large deployments, **better in dark themes and narrow windows**, and **keyboard and screen reader** support across the app.
- **Safer removal**: resource groups that Set up a customer makes are tagged, and Remove deletes a group with a chosen name only when it has that tag.
- **2.9.1**: devices with the agent and TrackVice Live show the names of platform scripts, remediations and apps from Intune instead of their ID. Update every PC that publishes for a customer.
- **2.9.2**: choose how long each customer's data is kept (30 days to 1 year, Live 7 or 30 days), and history records of every deployment for 13 months, for Statistics and reports over 90 days and 12 months. Publish the agent update to start the history.

### What's new in 2.8

- **TrackVice Live.** Share a web page that follows a device while it deploys: **Share live view…** on a device with the agent makes a link for the user at the PC, a colleague or the service desk. It opens in any browser, with no TrackVice and no sign-in, and updates by itself: progress, the app installing now, time left, and what to do when something fails, in plain words or with every item and code. See [docs/LIVE.md](docs/LIVE.md).
- **All devices of a customer** on one page, for a wall screen or the service desk: Customers > **Live view…** > Share all devices.
- **The customer's storage only.** The page and the summaries stay in the customer's own storage account. User names are hidden by default, and log lines and command lines are never shared. For Hosted storage live view is coming later.
- **Links end on their own and can be stopped**: device links after 8 hours to 7 days, links to all devices after 1 to 30 days. Customers > Live view lists the links made on your PC, with Copy again and Stop.
- Agents from 2.8 write the live view; older agents start once they update themselves. Agents without live view turned on send nothing extra.

#### TrackVice Live

<img src="docs/images/trackvice-live-device.png" width="620" alt="TrackVice Live: a device link in Simple, as the user at the PC sees it">

<img src="docs/images/trackvice-live-share.png" width="620" alt="Share live view: a link ready to copy for one device">

### What's new in 2.7

- **Customer storage is the default.** Set up a customer makes a storage account in the customer's own Azure, for that customer only. The devices' sessions, logs, MDM packs and diagnostics, and the TrackVice versions for its agents, stay there. The customer owns the data and pays for it: usually less than 1 USD or EUR a month.
- **Hosted storage**, one storage account in your Azure that holds all your customers, is coming later for new setups: the Storage step shows it greyed out. A PC that has it set up keeps using it, and its customers keep working. It was called Your storage before 2.7.1.
- **Your own organization.** When the customer is your own organization, the first choice reads **Your organization's storage** and the Storage step names no customer.
- **Get started** and the welcome checklist start with customer storage.
- **Check my setup** says until when the customer code of such a customer works, and **New links** renews its links in the customer's own account.

### What's new in 2.6

- **The MDM pack.** When MDM errors appear on a device with the agent, it sends its MDM event logs and a PolicyVice snapshot by itself. The finding then opens the events in LogVice at the first error, and the device's policies in PolicyVice. Collect diagnostics brings the same files. See [The MDM pack](docs/AGENT.md#the-mdm-pack).
- **One switch for all agents**: Publish agent update > Agent settings > Send the MDM pack, signed with the update key. Agents that update to 2.6 start sending the pack, so turn it off there first if a customer should not have it.
- **License**: TrackVice is now free to use under the Vice Tools License. Versions up to 2.5.0 keep the MIT license.

### What's new in 2.5

- **Anonymous usage data**, off until you turn it on. TrackVice asks once. It never sends the name of a customer, device, user, tenant or storage account, an address, a serial number or a line of a log, and the agent sends nothing. **Settings > Data and privacy > What is sent** shows the exact message, and the policy `DisableUsageData` turns it off for an organisation. See [Privacy](docs/PRIVACY.md#anonymous-usage-data).
- **A Customers menu** at the top, next to Devices: Set up a customer, Manage customers, Check my setup, Add the agent to a task sequence, Publish agent update, Hosted storage, Add customer and New customer with links. The Devices menu only follows devices.
- **Vice tools** at the top, for LogVice and PolicyVice, each with the version on this PC. A finding offers the tool that helps with it.
- **Set up a customer asks how your devices are installed**: Intune / Autopilot, SCCM task sequence or both, and adds the task sequence steps inside the guide.
- **Sign in with the browser** in place of a code, often with one click on a PC joined to Entra ID.

The full list, also for 2.2, 2.3 and 2.4, is in [CHANGELOG.md](CHANGELOG.md).

### What's new in 2.1

- **Collect diagnostics** from a device with the agent: its logs, the MDM diagnostics of Windows, `dsregcmd /status` and the Intune Management Extension registry keys, with one click and without remote access to the device.
- **Pre-flight check**: paste serial numbers and see, before the devices deploy, whether Intune is ready for them.
- **Customer report**: a printable report per device or for all devices in a period, as HTML and PDF.
- **Search, jump or act** with Ctrl+K: devices, actions, pages and settings in one box.
- **A new look** with the same information: a progress ring with the time left, calmer cards, state pills, details that say what happened, why and what to do, and an Overview that starts with the answer.

The full list is in [CHANGELOG.md](CHANGELOG.md).

### What's new in 2.0

TrackVice 2.0.0 brings together everything since 1.10.0. The full list is in [CHANGELOG.md](CHANGELOG.md).

- **Hosted storage in one step.** Sign in to Azure, pick the subscription, make or choose the storage account and set it up. The subscription box, the ID line and the account list always belong to the same subscription, also in New customer and Add customer.
- **The same setup on every PC.** Customers, Hosted storage and the update key are saved to your own Key Vault and fetched on another PC after an Entra ID sign-in.
- **Names from Intune** for platform scripts, apps, remediations and configuration profiles.
- **Expected apps** from Intune or earlier deployments, listed as waiting from the start, so the count and the percentage do not grow while the user apps arrive. An option.
- **Downloads** of a deployment's scripts and apps, by permission.
- **A narrow overview.** Tiles shrink and wrap instead of disappearing, down to about 700 pixels.
- **Clearer errors.** Errors wrap in the footer, and subscriptions show the start of their ID.

## License

TrackVice is free to use, also at work and for customers, under the [Vice Tools License](LICENSE). The source code is public so you can see what TrackVice does, but it may not be copied, changed or shared without permission. Versions up to 2.5.0 keep the MIT license they were released with.

For other uses or questions, write to [dbal.itx@gmail.com](mailto:dbal.itx@gmail.com).

## Credits

Developed by **Daniel L. Baldissera**.
