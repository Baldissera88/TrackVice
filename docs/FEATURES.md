# What TrackVice does

TrackVice shows every phase and every step, app, update and policy of a deployment, what each one is doing now, and the log line behind it. From your own PC it follows other devices: Autopilot deployments as Intune reports them, task sequences from your SCCM site and, with the small [TrackVice agent](AGENT.md) on the devices, everything each device sees while it deploys. The Mobile page shows the status of the phones and tablets enrolled in Intune. TrackVice also follows the PC it runs on. The log behind any step opens in [LogVice](https://github.com/Baldissera88/LogVice) with one click. TrackVice updates itself after the first install, see [Updates](REFERENCE.md#updates), and each release has `SHA256SUMS.txt` with the hash of every file.

New here? The [front page](../README.md) has the fastest first look, and the [quick start](QUICKSTART.md) has each click. This page goes through what TrackVice can do, Autopilot first. The details behind each part are in the [reference](REFERENCE.md).

**On this page:** [Ways to follow a deployment](#ways-to-follow-a-deployment) · [Features](#features) · [Help menu: tell the author, report a problem, suggest a feature](#help-menu-tell-the-author-report-a-problem-suggest-a-feature)

## Ways to follow a deployment

**The fastest first look: sign in and read from Intune, nothing installed, about 3 minutes** ([A](#a-follow-intune-autopilot-devices-at-customers)). It shows the Autopilot devices Intune is setting up, as Intune reports them. For every step and log line of each device, live, you add the agent, a small program on each new device:

Most people then use **Set up a customer**: one window from download to the first device, in about 10 minutes. It checks what your account may do first, continues where you stopped, and every step is safe to run twice. Each customer's data is kept in customer storage, a storage account in the customer's own Azure, so the customer holds it and nothing of its devices goes to your Azure. Read [QUICKSTART.md](QUICKSTART.md).

Pick the path that fits. Each one stands on its own.

| I want to | Setup | Go to |
|---|---|---|
| See the Autopilot devices Intune is setting up, in about 3 minutes | None: sign in, nothing installed | [A](#a-follow-intune-autopilot-devices-at-customers) |
| Follow Intune Autopilot devices at customers, every step and log line | Set up a customer: storage, the customer and a script in Intune | [QUICKSTART.md](QUICKSTART.md#the-short-way) |
| Follow SCCM task sequences on other devices | An SMS Provider connection, or Set up a customer with the SCCM task sequence way | [B](#b-follow-sccm-task-sequences) |
| See what deploys on this PC now | None | [C](#c-follow-this-pc-now-no-setup) |

### A. Follow Intune Autopilot devices at customers

**First look, nothing installed (about 3 minutes).** Open **Devices > Intune / cloud > Autopilot in Intune** (in the new layout: the **Devices** page, then **Intune list…**) and sign in with an account that can read devices in the customer's Intune. TrackVice lists the Autopilot devices Intune is setting up, as Intune reports them: a few minutes behind the device, and without log lines. Nothing is installed and nothing is changed. The first sign-in in a tenant may need an administrator to approve Microsoft's sign-in app once. To keep the tenant as a customer in your list, choose **Set up a customer** and, on its first page, **No agent: Intune only**.

**With the agent (every step and log line, live).** Choose **Set up a customer** and follow the window: where devices send their progress (**Azure** is the default: a storage account in the customer's own Azure, with no TrackVice service in between: [Runs inside your own environment](YOUR-ENVIRONMENT.md)), sign in to the customer's Intune, storage, the customer, and which devices get the agent. Then enroll a test device and choose **Open the device list**. Every step is in [QUICKSTART.md](QUICKSTART.md#3-the-steps). **Help > Get started** lists the steps and ticks each one when TrackVice sees it is done.

**A share instead of Azure storage.** For domain-joined devices on the company network (Hybrid Autopilot and SCCM task sequences), choose **A file share in your network** on the first page of Set up a customer and give a path such as `\\server\TrackVice\Contoso`. **Check now** tells whether your PC can write there, before anything is copied; what the devices may do is not checked from your PC, so the page copies the icacls commands that give them their rights. TrackVice.exe and the signed agent update are put in an `agent` folder on the share, and the script and the task sequence command use the share. It does not fit cloud-only Autopilot devices on the internet. See [AGENT.md](AGENT.md#alternative-a-folder-instead-of-a-storage-account).

**Without storage.** **Status through Intune**, on the same first page, adds the remediation **TrackVice status**, which reports each device's apps and setup steps about once an hour with no agent and nothing secret on the devices. It is in [WITHOUT-AZURE.md](WITHOUT-AZURE.md), with what it gives and leaves out, and with the web server of the customer's own that a PC with Hosted storage can set up.

**Windows from earlier versions.** A PC that set up Hosted storage before also has the separate windows, such as **New customer with links** and **Own web server**. A new PC does not show them: [REFERENCE.md](REFERENCE.md#hosted-storage-and-the-separate-windows).

<img src="images/trackvice-agent-list.png" width="900" alt="Devices with the TrackVice agent">

The guide has every step, the customer code, the storage layout and what to do when something fails: [AGENT.md](AGENT.md). What the agent collects about devices and users, where it is kept, for how long, and how to delete it: [PRIVACY.md](PRIVACY.md).

### B. Follow SCCM task sequences

You can follow a task sequence in two ways. Both show up in **Devices > SCCM / on-premises**.

- **Without the agent (read only).** Choose **Devices > SCCM / on-premises > SMS Provider connection** and enter the server, usually the site server. TrackVice connects with your Windows account and reads the status message each step sends to the site. You need a role that can read task sequence deployment status, such as Read-only Analyst. Then open **Task sequences in SCCM**. A step shows only after it has reported.
- **With the agent (every log line, also in Windows PE).** The agent runs in the task sequence and uploads the whole session to Azure storage or a share. Choose **Set up a customer**, and **SCCM task sequence** on its Devices step: it makes the storage, the customer, the package and the two steps in one window ([QUICKSTART.md](QUICKSTART.md#3-the-steps)). For a customer that is set up already, choose **Customers > Agent in a task sequence** (in the new layout, **More > Agent in a task sequence…** on the customer's card). TrackVice makes the package **TrackVice agent**, adds a step after Partition Disk and one after Setup Windows and ConfigMgr, shows what it will change, asks first and keeps a copy of the task sequence so that **Undo** works.

The Windows PE part needs the **WinPE-NetFx** component on the boot image. Run the task sequence on a test device, and open **Devices > SCCM / on-premises > Devices with the agent in a task sequence**: the device shows up while it runs.

<img src="images/trackvice-ts-agent.png" width="620" alt="The agent in a task sequence: the command and where the steps go">

The details, and doing it by hand, are in [AGENT.md, SCCM task sequences](AGENT.md#sccm-task-sequences). A PC that has Hosted storage set up can also use the separate windows: [REFERENCE.md](REFERENCE.md#hosted-storage-and-the-separate-windows).

### C. Follow this PC now (no setup)

1. Download `TrackVice.exe` and start it **as administrator**. Without that, logs and registry keys that need administrator rights are left out.
2. On the welcome page, choose **Follow this PC**. TrackVice reads the PC and keeps watching it.
3. Open the tabs to see what happens: **Progress**, **Timeline**, **Gantt**, **Findings** and **Session**.
4. To watch an Autopilot device in OOBE or the ESP, press Shift+F10 and run `TrackVice.exe` from a USB stick or a share. In a task sequence, press F8 and run it there. On a device that deploys, TrackVice follows it at once and shows no welcome page.
5. Want to look around first? Choose **Look around** on the welcome page. It plays a made-up Autopilot deployment, and `TrackVice.exe --demo osd` plays a task sequence. Nothing on your PC or in Intune is used.

<img src="images/trackvice-osd-vice.png" width="900" alt="A task sequence demo in the Vice theme">

## Features

### Overview and progress

**Overview** (Alt+Home) is the home page on a PC that is not deploying. It shows the devices deploying now, today and the last 7 days, what needs attention (failed devices, agents that stopped sending, findings, a newer version for the agents), and which version each customer's agents run and what the place they update from has, recent and pinned devices, and setup. Choose all customers or one, and Intune, SCCM or both. It fits a narrow window.

<img src="images/trackvice-overview.png" width="900" alt="The overview">

<img src="images/trackvice-overview-narrow.png" width="450" alt="The overview in a narrow window, 700 pixels wide">

When you follow a deployment, the header shows how far it has come as a ring, the time left with the clock it should be done, its state and how long it has run. The cards count items, in progress, waiting, failed and findings, and click to filter. The phases are connected steps with their state and progress. **Progress** lists every item under its phase, with its state, tries, duration and its last event. The details pane says what happened, the likely why and what to do, shows every attempt on a small timeline, the command line, IDs and the raw log line, with Open in LogVice at that line.

**Ctrl+K** opens one box to search, jump or act: a device, an action on the device in the window, a page or a setting.

### Timeline, Gantt and Findings

- **Timeline** lists every event from every source, newest first. Select one to see the raw log line behind it.
- **Gantt** shows one bar per item across time, grouped by phase, with a line for each restart.
- **Findings** says what needs attention: what happened, what it means and what to do next, with the evidence.

![The timeline with the raw line behind an event](images/trackvice-timeline.png)

![The Gantt tab](images/trackvice-gantt.png)

![Findings for a failed Win32 app](images/trackvice-findings-dark.png)

The finding types, and what each deployment type reads from, are in [REFERENCE.md](REFERENCE.md#findings).

### Other devices

**Devices** (Ctrl+D) lists deployments on other devices and follows the one you pick, in the same window. A switch at the top chooses **Intune / cloud** or **SCCM / on-premises**.

- **Autopilot in Intune** reads the deployment events through Microsoft Graph, read only. It lags behind the device and has no log lines.
- **Task sequences in SCCM** reads the status messages from your site.
- **Devices with the TrackVice agent** shows everything the device itself sees, with the log lines.
- **Wall view** shows every device with the agent on one screen, for the room where devices are set up.

![Autopilot deployments from Intune](images/trackvice-intune-list.png)

![One device with the agent](images/trackvice-agent-device.png)

### Pre-flight check

**Devices > Intune / cloud > Pre-flight check** asks Intune, before a device deploys, whether it will: is the serial number registered in Autopilot with a profile, which groups the device is in, which Enrollment Status Page applies and whether its time limit is enough compared with your earlier deployments, and whether the required apps and their dependencies are assigned. Each device gets **Ready**, **Check** or **Will fail**, with what to fix. It only reads. The permissions are in [REFERENCE.md](REFERENCE.md#pre-flight-check).

<img src="images/trackvice-preflight.png" width="900" alt="Pre-flight check for six serial numbers">

### TrackVice Live

**Share live view…** on a device with the agent makes a link to a web page that follows the device while it deploys, for someone without TrackVice. Customers > **Live view…** turns it on for a customer, shares every device of the customer, and lists and stops the links. The page, the summaries and the settings stay in the customer's own storage account. See [LIVE.md](LIVE.md).

### Collect diagnostics

On a device with the TrackVice agent, **Collect diagnostics** asks the agent for its logs, the MDM diagnostics of Windows (Autopilot, enrollment, provisioning and TPM), the MDM event logs, a PolicyVice snapshot, `dsregcmd /status` and the Intune Management Extension registry keys. The request is signed with your update signature, is for that one device, is valid for 2 hours and is used once, and the agent only runs its own fixed list of tools. The result opens in LogVice and PolicyVice or is saved as a zip. See [AGENT.md](AGENT.md#collect-diagnostics).

### MDM errors on a device with the agent

When the agent sees MDM errors, it sends an MDM pack by itself: the device's MDM event logs and a PolicyVice snapshot of its policies. Under the finding, **MDM events in LogVice** opens the device's MDM event log at the first error, and **Policies in PolicyVice** opens every setting the device got, the same two buttons as for the PC TrackVice runs on. `/no-mdm-pack` turns it off. See [AGENT.md](AGENT.md#the-mdm-pack).

<img src="images/trackvice-diagnostics.png" width="620" alt="Collect diagnostics, uploaded">

### Customer report

**Export > Customer report (PDF)** makes a clean report of one deployment to hand to the customer: the result, the phases, every app, policy and step, what TrackVice found, network outages and restarts, with secrets masked. **Report...** on Overview makes one for all devices in a period, with the key figures, a chart per day and a page per device. It is saved as HTML and, with Microsoft Edge on the PC, as PDF.

<img src="images/trackvice-customer-report.png" width="620" alt="A customer report for one device">

### Compare, Statistics and Reference

- **Compare** puts two enrollments side by side and shows what differs.
- **Statistics** goes over every session the agents uploaded in the last 24 hours, 7, 30 or 90 days, and exports to CSV and Power BI.
- **Reference** keeps one good enrollment, compares every other one with it and writes a ready to ship report.

![Two enrollments compared](images/trackvice-compare.png)

![Statistics for devices with the agent](images/trackvice-stats.png)

### Phones and tablets (Mobile)

**Mobile** (Ctrl+7) shows the Android and iOS/iPadOS devices that are enrolled in Intune, read from Microsoft Graph with your own sign-in. It follows the customer filter. Phones are grouped as Needs attention, Waiting, Not checked in and Healthy; choose one to see its apps, profiles and compliance. It is status, not live progress: a phone reports to Intune every few hours. Read only, kept in memory only. See [REFERENCE.md](REFERENCE.md#phones-and-tablets-mobile) and [PRIVACY.md](PRIVACY.md#phones-and-tablets-31).

<img src="images/trackvice-new-mobile-detail.png" width="760" alt="A phone selected on the Mobile page, with its enrolment, apps and profiles">

### Names from Intune

A device knows platform scripts, remediations and some apps by ID only. **Devices > Names from Intune** reads the names from Intune, so a script that shows as "Platform script" with the start of its ID gets its real name. Each lookup is its own switch, with its own read permission, and the sign-in asks only for the ones you tick. The names are kept for each customer, and read again once a day.

<img src="images/trackvice-names.png" width="620" alt="Names from Intune: scripts, apps, remediations and configuration profiles">

### Downloads of scripts and app details

In a deployment you follow for a customer, right-click an Intune script or remediation, an app, an SCCM task sequence step or an SCCM application and choose **Download…**. You get the script text, command lines or, for an app, its install and uninstall command, detection rule, requirements, return codes and assignments. Installer files are not downloaded.

It is off until you turn on **Allow downloading scripts and app details** for the customer in Settings > Customers. **Ask before each download** and **Hide secrets in downloads** are on at first, and every download is written to `downloads.log` (time, Windows user, customer, item and file name, never the content).

<img src="images/trackvice-downloads-settings.png" width="620" alt="The download settings">

<img src="images/trackvice-download-dialog.png" width="480" alt="The question before a download">

### Compact view and themes

**Compact** (Ctrl+M) opens a small window that stays on top: the phase, what is installing now, overall progress and the counts. It is made for OOBE screens and for watching over someone's shoulder.

<p align="center"><img src="images/trackvice-compact.png" width="480" alt="The compact view"></p>

Pick a theme in Settings, with the Theme button, or with `--theme <name>`: **Vice** (the default), **Dark**, **Light**, **Terminal**, **Amber** or **Synthwave**.

![The findings in the Light theme](images/trackvice-findings-light.png)

### LogVice

Every item and event has **Open in LogVice**, which opens the log behind it (Ctrl+L). When you watch a device with the agent, **Vice tools > Logs from the device** downloads the zip of logs the device uploaded and opens it. If LogVice is not on the PC, its button asks first, then downloads it from GitHub and checks it against the release's `SHA256SUMS.txt`.

### Signing in

TrackVice signs in to Microsoft Entra ID for Intune, Azure and Azure Key Vault. By default it signs in **in your browser**: it opens your default browser on the Microsoft sign-in page, and the browser comes back to this PC only (`http://localhost`, a port Windows picks) with the answer. On a PC joined to Entra ID, with Microsoft Edge, the browser signs in with the PC's own sign-in, so it is often one click and no password or code. TrackVice uses the authorization code flow with PKCE, listens on the loopback address only, and closes the listener when the sign-in has ended, is cancelled or runs out after 3 minutes.

- **A code instead.** **Sign in with a code instead** is in every sign-in window. TrackVice also changes to a code by itself when the browser cannot be started, when it cannot listen on this PC, or when Microsoft says the redirect address is not allowed. Clouds other than the public one (Azure Government, China) keep the code.
- **Another account.** **Use another account** asks which account to use, even when the browser could sign in by itself.
- **Your own app registration.** For the browser sign-in it needs the redirect URI `http://localhost` under **Authentication > Add a platform > Mobile and desktop applications**. Without it Microsoft shows `AADSTS50011` in the browser and TrackVice offers the code. The sign-in with a code needs **Allow public client flows** set to Yes, as before. The button that makes the app registration adds both.
- **Settings.** **Settings > Intune / cloud > Sign in with**: Browser (the default) or A code, kept for your Windows user.
- **Policy.** Administrators can fix the choice for every user with the string value `SignInMethod` (`Browser` or `DeviceCode`) under `HKLM\SOFTWARE\Policies\TrackVice`. The files for Group Policy and Intune are in [policy/](../policy/): `TrackVice.admx` and `en-US/TrackVice.adml`. Use `DeviceCode` for a PC without a browser, and `Browser` for a tenant that blocks the device code flow.
- The app names are as before: Microsoft Graph Command Line Tools for Intune and Key Vault, Microsoft Azure PowerShell for Azure. Same permissions, same consent. Tokens and codes go only to `login.microsoftonline.com` and the Microsoft services TrackVice already uses, and are never written to a log.

### More

Save and share the session, export an HTML report or CSV, run reports from the command line, and use the keyboard shortcuts. The whole list is in [REFERENCE.md](REFERENCE.md#command-line).

## Help menu: tell the author, report a problem, suggest a feature

TrackVice sends nothing to its author unless you turn on **anonymous usage data** (Settings > Data and privacy, off until you do; see [Privacy](PRIVACY.md#anonymous-usage-data)). Otherwise the author only knows you use it when you say so.

- **Help > Tell the author you use TrackVice**: name, company, e-mail and what you use it for, all optional. It opens an e-mail to [dbal.itx@gmail.com](mailto:dbal.itx@gmail.com) or a [GitHub discussion](https://github.com/Baldissera88/TrackVice/discussions) with the text, and you send it.
- **Help > Report a problem**: what happened, what you expected and the steps to repeat it. TrackVice fills in its version, the Windows version, what was open and the last errors it showed, and lists them on the page before anything leaves. Customer names, tenants, device names and links in those errors are replaced. It opens a [bug report](https://github.com/Baldissera88/TrackVice/issues/new?template=bug_report.yml) or an e-mail. A log bundle, with secrets masked, is saved for you to look through and attach yourself.
- **Help > Suggest a feature**: what you would like, why, and how you would use it, as a [feature request](https://github.com/Baldissera88/TrackVice/issues/new?template=feature_request.yml), a discussion or an e-mail.
- **Help > Downloads** shows how often each release was downloaded from GitHub.

None of these is offered on the command line, as the agent, in Windows PE, during Windows setup or the ESP, while a task sequence runs or TrackVice follows a deployment on the device, or as SYSTEM.
