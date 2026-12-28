# TrackVice reference

The details behind the [front page](../README.md) and [What TrackVice does](FEATURES.md): what TrackVice shows and follows, the findings, every device list and what it needs, settings, the command line, keys, the same setup on every PC, permissions, privacy and limits. Every page of the documentation is listed on the [documentation start page](README.md).

Looking for setup? Start with the [Quick start](QUICKSTART.md). Something does not work? See [Troubleshooting](TROUBLESHOOTING.md). The agent has its own guide: [AGENT.md](AGENT.md).

## Contents

- [Requirements](#requirements)
- [What it shows](#what-it-shows)
- [What it follows](#what-it-follows)
- [Findings](#findings)
- [Gantt](#gantt)
- [Where to run it](#where-to-run-it)
- [Percentage and time left](#percentage-and-time-left): [Expected apps](#expected-apps)
- [Other devices](#other-devices): [Autopilot in Intune](#autopilot-in-intune), [Devices with the TrackVice agent](#devices-with-the-trackvice-agent), [Wall view](#wall-view), [Check devices before enrollment](#check-devices-before-enrollment), [Pre-flight check](#pre-flight-check), [Task sequences in SCCM](#task-sequences-in-sccm), [Customers](#customers), [Customers that are probably one](#customers-that-are-probably-one), [Statistics](#statistics), [Compare](#compare), [Reference enrollment](#reference-enrollment), [Names from Intune](#names-from-intune), [Logs from the device](#logs-from-the-device)
- [Watch, save and share](#watch-save-and-share)
- [Settings](#settings) and [Updates](#updates)
- [The new layout](#the-new-layout)
- [Phones and tablets (Mobile)](#phones-and-tablets-mobile)
- [Command line](#command-line)
- [Keyboard](#keyboard)
- [Privacy and safety](#privacy-and-safety): [Privacy and data](#privacy-and-data)
- [Hosted storage and the separate windows](#hosted-storage-and-the-separate-windows)
- [Names of storage accounts](#names-of-storage-accounts)
- [Limitations](#limitations)
- [Same setup on every PC](#same-setup-on-every-pc)
- [Permissions](#permissions)
- [Build from source](#build-from-source)

## Requirements

| For | What is needed |
|---|---|
| Running TrackVice | Windows 10 or 11, or Windows Server, with .NET Framework 4.5 or later. No install needed: the exe runs from a USB stick or a share |
| Seeing everything on the device | Run as administrator. Without it, logs and registry keys that need administrator rights are left out |
| Autopilot OOBE and the ESP | Shift+F10 must be allowed on the device |
| Autopilot in Intune | A sign-in to the customer's tenant with `DeviceManagementManagedDevices.Read.All`, delegated. [Names from Intune](#names-from-intune) and [Check devices before enrollment](#check-devices-before-enrollment) need more read permissions, listed there |
| Task sequence | Command support (F8) on the boot image. The Windows PE part also needs WinPE-NetFx, and shows smsts.log only |
| Task sequences in SCCM | Network access and remote WMI to the SMS Provider, and a role that can read deployment status, such as Read-only Analyst |
| The agent | A storage account: customer storage in each customer's own Azure (the default), or Hosted storage, one storage account in your Azure for all customers. And outbound HTTPS (port 443) from the devices to `<account>.blob.core.windows.net`. See [AGENT.md](AGENT.md#what-you-need) |
| Hosted storage | Only on a PC that set it up already. Contributor on the subscription for a new storage account, or Storage Account Contributor on an existing one |
| Add customer | No Azure role. For the Intune part: in the customer's tenant, a role that can add and assign platform scripts and one that can make groups, and consent to `DeviceManagementScripts.ReadWrite.All` and `Group.ReadWrite.All`, which also lists the groups to choose from. See [AGENT.md](AGENT.md#who-signs-in-and-what-they-need) |
| Setup with links | For existing setups: the roles above in the customer's subscription, and `GroupMember.Read.All` instead of `Group.ReadWrite.All`. `New-TrackViceCustomer.ps1` needs PowerShell 5.1 with Az.Accounts and Az.Storage |
| Updates | Outbound HTTPS to `api.github.com` at every start and every 6 hours while TrackVice is open, and to `github.com` to download an update (GitHub sends downloads on to `*.githubusercontent.com`). Turned off in Settings > Updates, or for everyone with the policy value `DisableUpdateCheck`, see [Updates](#updates) |
| LogVice | Optional. When it is not on the PC, its button asks first, then downloads it from GitHub and checks it against the release's `SHA256SUMS.txt`. Nothing else needs it |

TrackVice reads only. The exceptions are the agent's own folder, task and registry key on the devices, and what Hosted storage, Add customer and New customer with links create in Azure and Intune when you confirm it.

## What it shows

| Part | Contents |
|---|---|
| Overall | How far the deployment has come, its state, how long it has run and how long it still takes. See [Percentage and time left](#percentage-and-time-left) |
| Counts | Items, in progress, waiting, failed and findings. Click one to filter the list |
| Phase rail | Each phase as a small bar with its name and count, in one row. Click one to go to its group and open it |
| Progress | Every item in a group that opens and folds, with a live spinner, download progress, tries, duration and its last event. See [The Progress list](#the-progress-list) |
| Details | For the selected item: the facts (started, ended, took, type, phase, source, ID, exit code, tries), findings, the result with the error decoded, every attempt, the command line, its events and the raw log line. It folds to the side |
| Timeline | Every event from every source, newest first, with a filter for errors and warnings or the selected item |
| Gantt | One bar per item across time, grouped by phase. See [Gantt](#gantt) |
| Findings | What needs attention, with what happened, what it means, what to do next and the evidence |
| Session | The device, the deployment (Autopilot profile, tenant, join type, ESP time limit, task sequence), and every log and key that was read |

### The Progress list

In the new layout the head says what runs now: the phase, how many of its items are done, "N failed: ..." when items failed and "waiting for: ..." for what is still open. It agrees with the phase bars below it. For a task sequence the head names the step, "Step 19 of 43 · Dynamically Apply Drivers", and the phase bars are the top groups of the task sequence.

![The classic layout with every group folded](images/trackvice-watch-groups.png)

![A running task sequence in the new layout: the finished groups folded, and the step that is probably running](images/trackvice-new-watch-ts.png)

- **Which layout.** The bullets about Still running, the task sequence as one list, the chosen step and hidden or unreported steps describe the new layout. The classic list groups by phase, without Still running, and lists the skipped steps of a task sequence as rows; it says **Probably now**, in the list and in the details, and shows how long each step took too. Its tiles, tab, phase strip and group headers count the steps the status bar counts ("Steps 38", "1 of 6 done, 1 skipped"), the step that probably runs is counted as In progress, and a phase that has not started shows no time.
- **Still running** is the first group. It holds the items that have not finished, failed ones on top. Finished phases fold to one line, for example "Device preparation, 2 of 2 done, 2 min".
- **Apps sit where they were assigned.** Apps assigned to the device are listed under **Device setup**, apps assigned to the user under **Account setup**, in both layouts. An app that installed after the Enrollment Status Page ended stays in its group with a small "after setup" tag. Apps that are only offered in Company Portal (Available) are in their own group **Available**, folded and not counted. A required app the finished deployment did not show is in the group **Not on the device**: a calm group, not a failure, and the phase says "1 not seen". The step of the ESP that waits for apps is called **Apps (ESP)**. Apps whose target is not known, for example on a device without ESP phases, are in **Apps**, or in **Other apps** when the ESP has its own Apps step. In the classic layout the same groups are phase rows, and the Apps section holds the rest.
- **A task sequence is one list in its own order**, without Still running. Each group of the task sequence is one group of the list and holds all of its steps: the finished ones, the one that runs and the ones to come. The steps of a nested group sit in their top group, drawn in under the name of the nested group ("Modern BIOS Management", then "Update BIOS"). A finished group is folded and says what it did ("4 done, 3 skipped · 12 s"), the group with the step that runs is open, and the groups whose turn has not come are folded and quiet ("3 to go"). A group with a failed step is open. Groups you open or fold yourself stay that way.
- **The step that runs now is marked and chosen**, and the list follows it from step to step until you choose a row yourself. On the device and with the agent, `smsts.log` says which step runs: the row says **Now** with its running time. Through the site only a step that has ended is known, so the next step in the task sequence after the last one that ended says **Probably now**, with the time since that step ended; a step that has installed applications from a variable list is known to run and says **Now**. The head says the same: "Step 19 of 43 · Dynamically Apply Drivers", with "probably" before the name when the step is worked out. Steps are counted without the skipped ones, and the tab ("Steps 38"), the phase strip, the group headers and the status bar ("Task sequence: 14 of 38 steps done, 7 skipped.") count the same steps. When the task sequence itself could not be read, the head says how many steps are done and which was the last. The choice follows the step that runs only from the row that was chosen for you and while that row is in the window: after you pick a row, move the keys to a header, or scroll the row out of sight, the choice and the list stay where you put them.
- **A step that runs another task sequence.** The steps of the child task sequence report under their own names and are not in the task sequence TrackVice read, so they show in a group of their own, in the order they ended. While they report, the step that runs the child is the one that says **Probably now**. A step of the child with the name of a later step of the parent does not take that step's place.
- **Skipped steps are hidden** behind one quiet line at the end of their group, "3 skipped steps hidden · Show skipped". Only a step that is known not to have run is hidden: one that is switched off (Disabled, also with its whole group), one that reported that its condition was not met, and the steps of a group that reported that it was skipped. **Show skipped** makes them rows, and **Hide skipped** at the end of the list hides them again; TrackVice remembers the choice. A failed step is never hidden.

  ![A failed task sequence run: the failed step, with the skipped steps of its group hidden behind one line](images/trackvice-new-watch-ts-failed.png)

- **A step the run went past without a status message stays a row** and says **Not reported**: nothing tells whether it was skipped or its message is late or lost. It is counted apart ("8 done, 2 skipped, 1 not reported"), and when its message comes after all the row shows what it says.
- **A finished step shows how long it took** in the right column. Status messages say when a step ended, not when it started, so through the site the time is counted from the end of the step before it; a restart between two steps counts for the step after it.
- The item that stands for the whole task sequence has no row: the head says how far the task sequence is. It shows only when the task sequence failed and no step did. Apps that are expected and not on the device yet are in their own group **Not on the device yet**, at the end.
- Click a group header to open or fold it. With the keys: Right opens, Left folds (on an item, Left goes to its group), Up, Down, Home, End and Page Up and Down move, Enter and Space open or fold a header. **Expand all** and **Collapse all** do every group at once. TrackVice remembers which groups are open for each device, for the last devices only.
- **Comfortable** rows have two lines per item, **Compact** rows one, so about twice as many fit. The switch is above the list, and **Settings > Appearance > Row size on Watch** sets it for both layouts. When the window is narrow the switch becomes one small button, and then Expand all and Collapse all go first; a click on a header still folds. "finished: success" is not repeated next to Done; anything other than plain success keeps its words. Long text ends with "…".
- A refresh does not move the selection or the keyboard cursor.

![Compact rows in the classic layout](images/trackvice-watch-compact.png)

## What it follows

| Deployment | Phases | Read from |
|---|---|---|
| Autopilot and the ESP | Device preparation, device setup, account setup | `HKLM\SOFTWARE\Microsoft\Windows\Autopilot\EnrollmentStatusTracking`, also the keys of the user in account setup, the Autopilot profile and the ESP time limit |
| Autopilot milestones | Device preparation, and on the timeline | The Autopilot event log (`ModernDeployment-Diagnostics-Provider/Autopilot`), the MDM, User Device Registration and Shell-Core event logs: TPM attestation, device enrollment by Autopilot, MDM enrollment, offline domain join, the domain controller check, hybrid Entra join, pre-provisioning and Autopilot device preparation |
| Intune Win32 apps | Apps, grouped by device or user, required, available, dependency or uninstall, or the ESP phase that waits for them | `IntuneManagementExtension.log`, `AppWorkload.log`, `AgentExecutor.log` and the `Win32Apps` key |
| What the ESP waits for | Device setup, account setup | The policies, Wi-Fi and VPN profiles, certificates, MSI and Store apps under `EnrollmentStatusTracking\ESPTrackingInfo\Diagnostics`, with the time of each change |
| Microsoft 365 Apps | The ESP phase that waits for it, or Apps | `HKLM\SOFTWARE\Microsoft\OfficeCSP`: products, channel, languages, result, how often it tried and when last (agent 3.0.1), and `ClickToRun` for the installed version, channel and edition. A channel switch that waits for the next Office update shows as "Installed · Intune waiting" with the reason, not "Installing 100 %" (see the picture below) |
| MSI apps from Intune | The ESP phase that waits for them, or Apps | `HKLM\SOFTWARE\Microsoft\EnterpriseDesktopAppManagement`: download and install state, error and product name. With agent 3.0.1, Programs and Features too, for MSI apps and Win32 apps with an MSI product code: an app that is installed but still reported as installing shows as "Installed · Intune waiting" |
| Platform scripts | Platform scripts | `IntuneManagementExtension.log`, `AgentExecutor.log` and the `IntuneManagementExtension\Policies` key: result, exit code, output and error text |
| Remediations | Remediations | `HealthScripts.log` and the `SideCarPolicies\Scripts` key: detection and remediation result and exit codes |
| MDM policies | Policies, one item per policy area | Every setting the MDM client set, from the DeviceManagement Admin event log |
| MDM and Entra | On the timeline | The DeviceManagement Admin, User Device Registration and AAD event logs, errors and warnings only |
| SCCM task sequence | Windows PE, full Windows | `smsts.log` in all its places as it moves: `X:\Windows\Temp\SMSTSLog`, `_SMSTaskSequence\Logs\Smstslog`, `CCM\Logs\SMSTSLog` and `CCM\Logs` |
| SCCM applications | Applications | `AppEnforce.log`, `AppDiscovery.log`, `AppIntentEval.log`, and `CCM_Application` in `root\ccm\ClientSDK` |
| SCCM packages and programs | Packages | `execmgr.log` and `CCM_Program` |
| SCCM content | Content downloads | `CAS.log` |
| SCCM software updates | Software updates | `UpdatesDeployment.log`, `UpdatesHandler.log` and `CCM_SoftwareUpdate` |
| Restarts | Restarts, and on the timeline and Gantt | The System event log: who asked for the restart (User32 1074), when Windows stopped and started again, and unexpected shutdowns (6008, Kernel-Power 41) with the stop error |

Every source is mapped to one set of states: waiting, downloading, installing, detecting, restart needed, done, failed, skipped and not applicable. The original code stays on the event. Win32 app names come from the IME logs, the same way PolicyVice finds them. A Win32 app also shows its download size, time and speed from `AppWorkload.log`. Platform scripts, remediations and configuration profiles have no names on the device, only IDs, so a script shows as "Platform script" with the start of its ID, and policies show by policy area and setting. [Names from Intune](#names-from-intune) reads the names from Intune.

**Installed but still waiting, and Done with a note.** TrackVice compares what Intune reports with what the device shows. An app that is installed but still reported as installing shows as **Installed · Intune waiting**, with the reason and how long it has waited, and no "100 %". A platform script or remediation that succeeded and was later reported as failed with exit code 0 and no error shows as **Done · note** and does not count as failed. The note says what happened. This needs agent 3.0.1 for the app checks; the script correction also works for older agents. Overview, Watch and the live view page show the same state.

![Microsoft 365 Apps installed, waiting for Intune, in Watch](images/trackvice-new-watch-office.png)

**Pre-provisioning.** When the technician phase of pre-provisioning finished, the time the device was resealed and boxed is not counted as running time, and does not give a **No progress** finding. The Session tab says when the technician phase finished and when the user phase started. A finished technician phase that is logged after a user's account setup started is not taken as pre-provisioning, since a program of the signed-in user may have written that event; the Session tab says so.

**Autopilot device preparation** does not use the ESP. When its events are there and no ESP items are, the Session tab says it is probably in use. Its setup page keeps its progress in no documented place, so TrackVice shows its events, apps, scripts and policies, but not the page's own progress.

A folder you open can also hold registry exports (`.reg`) of those keys. TrackVice reads them like the registry of the device they came from.

## Findings

| Finding | Meaning |
|---|---|
| **Failed** | An item failed. The error is decoded: Windows Installer codes, HRESULTs, Intune Management Extension and ConfigMgr codes, with what they mean and what to do next |
| **Not detected after install** | The installer finished with a success code, but the detection rule did not find the app afterwards (0x87D1041C in Intune, 0x87D00324 in SCCM) |
| **Retry loop** | An item was tried three times or more and at least two attempts failed |
| **Restart needed** | An item installed and is waiting for a restart (3010, 1641, pending soft or hard reboot) |
| **ESP time limit** | Device setup or account setup has run past the time limit in the ESP profile. Lists what it is still waiting for |
| **Near the ESP time limit** | Device setup or account setup has used three quarters of the time limit and still runs. Lists what runs and how many minutes are left |
| **Waiting for a restart** | An item asked for a restart over 5 minutes ago, and the items after it in the phase wait for it |
| **Same error on several items** | Three or more items in one phase failed with the same code. That usually points at one cause on the device, such as the network or disk space, and it is listed before the items |
| **Hybrid join** | The domain join blob did not arrive or could not be applied, or no domain controller could be reached, with where to look |
| **No progress** | While watching: an item has been downloading or installing for 15 minutes without any source saying anything about it |
| **MDM errors** | The DeviceManagement Admin event log has errors from the deployment. **MDM events in LogVice** opens that log at the first error, and **Policies in PolicyVice** shows the device's policies. On this PC they read this PC. On a device with the agent they open the [MDM pack](AGENT.md#the-mdm-pack) the agent sends by itself; until it has come, **Collect diagnostics…** asks for it |
| **Slow download** | A Win32 app took over 5 minutes to download, at under 5 Mbit/s on average |
| **Differs from the reference** | The enrollment is missing items the [reference](#reference-enrollment) has, has items it does not, or failed or ran clearly slower where the reference did not |
| **Task sequence failed** | The task sequence ended with an error |

Findings say why something failed where the sources tell:

- A failed platform script shows its exit code, the PowerShell host it ran in and its error text. When a script that ran in 32-bit PowerShell failed with an error that usually comes from that, such as a path under System32 or a missing module, the finding says to run it in the 64-bit host.
- Microsoft 365 Apps and MSI apps from the MDM client show the status they reported, with its meaning.
- **Not detected after install** shows the last detection result that was seen.

![Findings for a failed Win32 app](images/trackvice-findings-dark.png)

## Gantt

The **Gantt** tab shows every item as a bar from its start to its end, grouped by phase, on one time axis. A running item grows until now. A thin line marks each restart of the device. Click a bar to go to the item in the progress list.

| Button | What it does |
|---|---|
| **Policies** | Adds the Policies phase. It is left out at first, since policies arrive in an instant |
| **Only what took time** | Leaves out items that took less than a second, unless they still run |

![The Gantt tab](images/trackvice-gantt.png)

## Where to run it

| Where | How to start it | What it sees |
|---|---|---|
| Windows, as administrator | Start menu, or the portable exe | Everything |
| Autopilot OOBE and the ESP | Shift+F10, then run `TrackVice.exe` from a USB stick or a share | ESP, Autopilot, IME logs, event logs |
| Task sequence, full Windows part | F8 command prompt (command support must be enabled on the boot image) | smsts.log, and the ConfigMgr logs and WMI once the client is installed |
| Task sequence, Windows PE part | F8 command prompt | smsts.log only, and only if the boot image has the WinPE-NetFx component |

**Compact** opens a small window that stays on top: the phase, what is installing now with its progress, overall progress and the counts. It is made for OOBE screens and for watching over someone's shoulder.

<p align="center"><img src="images/trackvice-compact.png" width="480" alt="The compact view"></p>

## Percentage and time left

The overall percentage weighs every item by how long it is expected to take, so one slow app counts for more than a policy that applies in a second. The time left comes from the same expected times, so the two agree.

The expected times come from the finished deployments TrackVice has seen of the same customer and kind (the Autopilot profile or task sequence when known): the agent uploads Overview reads, sessions you open and the reference enrollment. Per customer and kind it keeps the newest 20 in `%LOCALAPPDATA%\TrackVice\history.json`: the total time from the start of the deployment to the end of its last item, the time per phase and per item, and the number and length of restarts. It uses the middle value (median) and the 20th to 80th percentile as the spread. Failed, still running and replaced deployments, ones where the device was off for more than an hour, and totals more than three times the middle are left out. Without history, the defaults per kind of item are used and the estimate is marked rough.

The time left counts what runs now (what is expected minus what has run, at least 30 seconds), what waits (apps one after the other, policies side by side and small) and the restarts still to come. Items that are not visible yet are covered by the historical total times what is left of it; the larger of the two is shown. With three or more earlier deployments the range is the spread; with fewer there is only the point. The finish time is now plus the point. The estimate never shows a time that has passed: when the deployment has run longer than the high end of the spread, it says "taking longer than usual (usually 35 min)".

The chip reads like `about 25 min left · 20–35 · done ~16:35`, with the basis (`Based on 6 earlier deployments of <profile>`) in its tooltip. In a narrow window the range is dropped first, then the clock. The Compact window and the Now rows of Overview show the same estimate, and the window title keeps the percentage only.

### Expected apps

A device only learns of the apps for the user when Intune delivers them after sign-in, so an Autopilot deployment that starts at "2 of 2" apps grows to "8 of 9", and the percentage and the time left jump with it. **Settings > Intune / cloud > Expected apps** lists the whole set from the start, as waiting items. Each source has its own switch, both on by default. The sources are used in this order, and only one of them sets what is expected:

| Source | What it uses |
|---|---|
| The device itself | The apps the device lists as assigned to it and its user: the app list the Intune Management Extension keeps (the "Get policies" lines of the log, with required or available and device or user), and the MDM registry for MSI line-of-business apps and Store apps. The TrackVice agent 3.0.5 or newer uploads it, and a device read directly shows it too. No sign-in needed. This is the main source once the device has its list, and a Graph wait or error does not change what is expected. Agents before 3.0.5 do not send it; the status line says so once, and Graph is used as before |
| Expected apps from Intune | The apps Intune has assigned as required to the device and its user. It is used before the device knows its apps, and for the names of apps the device only knows by ID. It reads the device (by its Intune device ID, else its serial number, else its name) and its primary user, then `beta/users/{id}/mobileAppIntentAndStates/{device id}`, the app list the Intune admin center shows for a device. Required installs (`requiredInstall`, `requiredAndAvailableInstall`) are expected, required removals are listed apart with their own wording, and apps already installed or not applicable are left out. It needs an Intune sign-in for the customer and uses `DeviceManagementManagedDevices.Read.All` of that sign-in, and `DeviceManagementApps.Read.All` if Intune asks for it (tick App names under Names from Intune). It is read once, every 5 minutes while the deployment runs and while the device has no list, and once more when the user phase starts. There is no fallback that works out the assignments from groups, because that needs permission to read groups and directory objects |
| Expected apps from earlier deployments | A hint only: the apps seen in at least 60 % of the newest ten finished deployments of the same customer, kind and profile (see [Percentage and time left](#percentage-and-time-left)), when there are at least two. No sign-in needed. They are named on the Session tab ("Earlier deployments also had: ..."), never expected, never missing and never hold a phase open |

Expected apps the device has not shown yet are waiting items, dimmed and labelled Expected, with where the expectation comes from: "Assigned in Intune, not on the device yet", "In this device's app list" or, for the hint, nothing. While the deployment runs they are, in the new layout, in "Still running" as "Not on the device yet" and do not count in the phase totals. They are never failed and never raise an alert, are not part of the Enrollment Status Page logic, are not in the Timeline or the Gantt, and exist only in the viewer: a saved or uploaded session does not have them. When the real item shows up, matched by app ID and else by name, its placeholder goes. Microsoft 365 Apps that Intune lists and the Office install on the device are one item, named as Intune names the app; with several Office apps assigned, the one whose name says Microsoft 365 or Office takes the Office item. The Session tab says `Expected: 9 apps (this device)` or `(Intune)`.

A deployment is finished when every item that counts is done or failed, and, for Autopilot, the user has signed in or the wait for them has passed. The head, the phase bars and the groups use that one rule. Then an app that is required but was not seen goes to **Not on the device**, the phase says "1 not seen", and the head still says the deployment finished. Select it to see the likely reasons: it is only available in Company Portal for the user, a requirement rule is not met, it installs later (the agent checks for apps every hour), or it is not assigned anymore. **Open in Intune** opens the app. An app that was required but never seen is also an Info item on the Findings tab, "Not seen on the device: <app>", never a warning, and only when nothing failed. Switch both sources off and the groups show only what the device has shown.

The demo shows all of it: `--demo apps` ends finished, with a device app and a user app in their groups, "Contoso Remote Support" with the "after setup" tag, "Contoso Training" under Available and "Contoso Intranet Shortcut" under Not on the device.

![A finished deployment: the app that is not on the device is selected, with its likely reasons](images/trackvice-new-watch-apps.png)

## Other devices

![The Devices menu, Intune / cloud side](images/trackvice-devices-menu.png)

**Devices** (Ctrl+D) lists deployments on other devices and follows the one you pick, in the same window as a local deployment.

A switch at the top of the Devices menu chooses one of two sides, and the menu shows only that side. TrackVice remembers the last one, and a customer can have both.

| Side | Holds |
|---|---|
| Intune / cloud | Autopilot in Intune, devices with the TrackVice agent, Check devices before enrollment, Pre-flight check and Names from Intune |
| SCCM / on-premises | Task sequences in SCCM, devices with the agent in a task sequence and the SMS Provider connection |
| Both | Statistics, Wall view, Compare, the reference, Watch this device, and **Demos** |

Setting up and looking after customers is in the **Customers** menu next to it: Set up a customer, Manage customers, Check my setup, Agent in a task sequence, Update the agents, Hosted storage, Add customer and New customer with links. In the new layout these are on the **Customers** page: **More** on a card has **Agent in a task sequence…** (that customer, without switching to it), **Update the agents…** and **Live view…**. A card says "Task sequence package has 3.1.2 · Update" when the TrackVice.exe in the source folder of that customer's package is older than this TrackVice; **Update** opens the task sequence window for that customer. TrackVice looks only at the file in the folder it recorded for the customer, away from the window, and connects to no SMS Provider for it. A customer without storage is not a problem: its card says **Read from Intune. Nothing is installed.** and **All good**, and its main button, **Add the agent**, opens Set up a customer for that customer, with customer storage chosen and its name filled in (a setup of that customer that was started goes on where it stopped; when another customer's setup is not finished, TrackVice asks first, because it remembers one unfinished setup and the new one takes its place). The row in Manage customers and the line in Check my setup say the same. Without storage the tiles Data kept and Live view show a dash. Where Status through Intune was set up for the customer from this PC, the sentence is **Read from Intune, with the remediation TrackVice status. No program is installed.**; a customer with an SCCM server and no storage reads **Read from the SCCM site. No agent is installed.** in Check my setup.

A side with nothing set up says what it needs to start: a sign-in or Add customer for Intune, the SMS Provider for SCCM. Statistics and the list of devices with the agent have a filter for Intune, SCCM or both. A task sequence followed by Autopilot counts for both.

![Autopilot deployments from Intune](images/trackvice-intune-list.png)

![One Autopilot device, as Intune reports it](images/trackvice-intune-remote.png)

### Autopilot in Intune

TrackVice signs in to Microsoft Graph in your browser (or with a device code, see Settings > Intune / cloud > Sign in with), read-only, and reads the Autopilot deployment events that the Intune Autopilot deployments report is built on.

| | |
|---|---|
| Permission | `DeviceManagementManagedDevices.Read.All`, delegated. Your tenant may need an administrator to consent to it |
| App | Microsoft Graph Command Line Tools, or your own app registration set in Settings |
| The list | Device, state, user, profile, when it started, how long it has run and when Intune last heard from it. A device without a name in Intune yet shows its serial number. Read every minute while a deployment runs, every 2 minutes when none does |
| One device | Device setup and account setup with their state and duration, the failure Intune recorded, and every app and policy with its status and error code, split into what the ESP waits for and the rest. Account setup waits until device setup has ended. The percent counts what Intune says is done. Read every 30 seconds, every minute when Intune has had no news for 10 minutes |
| No news | A deployment that is not finished and that Intune has said nothing new about for 45 minutes shows as **Not known**, with its clocks stopped at the last news: Intune reports Autopilot deployments late, sometimes only when they end |
| Reinstalled | A device that starts over gets a new record in Intune, and the old one stays in progress. When a newer deployment has the same serial number or Intune device ID, the old one shows as **Replaced by a newer deployment** and no longer counts as running. An older one that ended is left out of the list |
| Sign-in | Kept encrypted for your Windows account, per customer, until you sign out in Settings |

Intune only knows what a device has reported, so this view lags behind the device and has no log lines. For every step as it happens, run TrackVice on the device itself.

### Devices with the TrackVice agent

Intune and SCCM only know what a device has reported. With the agent, the device sends everything: TrackVice runs on it without a window while it deploys, and uploads its whole session as it changes to an Azure Storage container or a folder. The list shows every device that has uploaded, and watching one gives the same view as running TrackVice on it, with the log lines behind every event.

![Devices with the TrackVice agent](images/trackvice-agent-list.png)

![One device with the agent: the same view as on the device itself](images/trackvice-agent-device.png)

| | |
|---|---|
| Set up | **Customers > Set up a customer**: a storage account in the customer's own Azure, the customer code, and in Intune the platform script assigned to a group. See [QUICKSTART.md](QUICKSTART.md). On a PC that has Hosted storage, **Customers > Add customer** adds a private container per customer there instead |
| Install | The platform script `agent/Install-TrackViceAgent.ps1` holds one line, the customer code. On the device it downloads the newest signed TrackVice from the place in the code (the customer's storage, or Hosted storage), checks it and runs `TrackVice.exe /agent-install /customer "<code>"`. A Win32 app can run the same command |
| On the device | A startup task that runs as SYSTEM, survives restarts and a pre-provisioning reseal, and removes itself 48 hours after the deployment is done, and at most 30 days after it was installed |
| Location | A container SAS link: Create and Write for the devices, Read and List for the viewer. Or a folder. Setups made with links per customer keep working with `agent/Install-TrackViceAgent-Links.ps1` |
| The list | Device, progress with the current item, deployment, profile, start, duration and last upload. Read every 15 seconds while a device deploys, every minute when none does |
| One device | Everything the device itself shows. Read every 5 seconds while it changes, then every 15, 30 and 60 seconds as it stays quiet. A read of a session that did not change sends nothing back |

The agent can also run in an **SCCM task sequence**, from Windows PE to the end, as one session. It can send **alerts** to a Teams channel when something fails, and it uploads the **device's logs** beside the session. An installed agent **updates itself** to the version **Update the agents** puts there, signed with an update signature only your PC has.

**[AGENT.md](AGENT.md) is the guide**: Hosted storage, Add customer, the customer code, testing on one device, new versions, alerts, task sequences, the setup with links for existing customers, maintenance and troubleshooting.

### Wall view

![The wall view](images/trackvice-wall.png)

**Devices > Wall view** shows every device with the agent on one screen, made for a screen in the room where devices are set up. It opens full screen; F11 switches, Esc leaves. Each device is a tile with its progress, what runs now or how it ended, how long it has run and its last upload. A device that has not uploaded for 5 minutes says so. The top line counts what runs, and what finished and failed today, with the average time.

Move the mouse to show the filters: All, Running, Failed or Finished today, a search for devices and profiles, and how long finished devices stay (1 to 8 hours). Failed devices stay until midnight. It reads the uploads every 15 seconds while a device deploys and every minute when none does, and F5 reads them at once. Click a tile to watch the device. `TrackVice.exe --wall` starts in it.

### Check devices before enrollment

**Devices > Check devices before enrollment** finds problems before a device is turned on. Type or paste serial numbers, one per line or a CSV such as a hardware hash export, or pick them with **From Autopilot**. For each device it reads from Intune:

| Check | What it says |
|---|---|
| Windows Autopilot | Registered or not, or more than once, the group tag, the assigned user, the profile assignment state and the Entra device object |
| Deployment profile | The profile, join type and mode, and the device name its template gives, with a warning over 15 characters |
| Enrollment Status Page | Which ESP applies and why, its time limit and the apps it blocks on |
| Prediction | How long those apps took in the agents' uploads of the last 30 days, a warning near the time limit, and apps that failed often |

It needs `DeviceManagementServiceConfig.Read.All`. Two switches add more: the names of the blocking apps with `DeviceManagementApps.Read.All` (on at first), and the device's groups with `Device.Read.All`, to tell which group-targeted ESP applies. The prediction uses the uploads of the agent list you connected to. **Export CSV** and **Export HTML** save the result.

### Pre-flight check

**Devices > Intune / cloud > Pre-flight check** asks Intune whether a device will deploy, before it is turned on, and answers with a checklist. Paste one or more serial numbers (one per line, or a CSV such as a hardware hash export), pick the customer at the top right, and press **Check** (Ctrl+Enter). It uses the Intune sign-in of that customer and asks for the permissions it lacks. It only reads.

Each device gets a verdict, **Ready**, **Check** or **Will fail**, and its lines: ✓ fine, ! look at this, ✕ this stops the deployment. A line that is not fine comes with the fix. A device that is ready starts closed; click its row to open it.

| Part | What it checks |
|---|---|
| Windows Autopilot | Registered or not, or more than once; the group tag, model, assigned user, enrollment state and last contact; whether a deployment profile is assigned, pending, out of sync or failed, and its name |
| Groups | The groups of the Entra device, and of the assigned user when they can be read |
| Enrollment Status Page | Which ESP the device gets (its groups, else all users, else the default), the time limit, and what it blocks on: the selected apps or every required app. Apps in the blocking list that are gone from Intune. A Win32 app that installs for the user but is assigned to the device and blocks. How long the blocking apps usually take against the time limit |
| Required apps | The Windows apps required for the device's groups and the user's groups, with All devices, All users and exclusions. An app that is both required and set to uninstall. A dependency that is not installed automatically and is not required for the device. Supersedence that goes in a circle. Line-of-business MSI apps next to Win32 apps |

The times are the medians of the finished Autopilot deployments TrackVice has seen for the customer on this PC ([Percentage and time left](#percentage-and-time-left)); without them no time is estimated. **Copy as text** puts the whole checklist on the clipboard, for a ticket or a mail.

| Permission | Read with it |
|---|---|
| `DeviceManagementServiceConfig.Read.All` | Autopilot devices, deployment profiles and Enrollment Status Pages. Always needed |
| `DeviceManagementApps.Read.All` | Apps with their assignments, dependencies and supersedence. Switch **Apps** |
| `DeviceManagementConfiguration.Read.All` | The names of assignment filters. Asked for with **Apps** |
| `Device.Read.All` | The groups of the device. Switch **Groups** |
| `GroupMember.Read.All` | Group names, and the groups of the assigned user. Asked for with **Groups** |

A read that is refused says which permission is missing, as a line of its own, and the other checks go on. With a switch off, the sign-in does not ask for its permissions and the lines say what was left out.

### Task sequences in SCCM

**Devices > SCCM / on-premises > SMS Provider connection** (in the new layout, **Settings > SCCM / on-premises**) saves the server, usually the site server, with the customer in use. TrackVice connects to it with your Windows account, the way the console does, and reads the status message each task sequence step sends to the site (`SMS_TaskSequenceExecutionStatus`).

| | |
|---|---|
| Rights | A role that can read task sequence deployment status, for example Read-only Analyst, and remote WMI access to the SMS Provider |
| The list | One row per run: device, state with the last step, task sequence, deployment, when the run started and the last status. A run begins at the start message of the task sequence (11140). Only the newest run of each device and deployment shows; **Show earlier runs** lists the others. Read every 30 seconds while a run is going, every 2 minutes when none is |
| One run | Every step of the task sequence in its own order, a group per task sequence group, with the step that probably runs now marked (see [The Progress list](#the-progress-list)); each step that reported has its exit code and its output as evidence. Read every 15 seconds; a small query first checks whether anything changed, and when nothing did for a while, every 30 seconds to a minute |

Status messages arrive a little after each step, and a step only shows once it has reported. A device sends the messages it kept during Windows PE and restarts when it can, and they show in their run with the time of the step. A device in Windows PE with no network sends nothing until it can reach the management point.

![Task sequences from the SCCM site](images/trackvice-sccm-list.png)

![A task sequence followed through the site](images/trackvice-sccm-remote.png)

Autopilot in Intune, the devices with the agent and the task sequences in SCCM each have a demo with made-up devices under **Devices > Demos**, so you can see them without signing in.

### Customers

![Customers in Settings](images/trackvice-customers.png)

If you work for several customers, TrackVice keeps the connection details of each: the Intune tenant and client ID, the agent upload location and the SCCM site. Choose a customer at the top of any device list to connect to it. **Settings > Customers** adds, edits and removes them, and imports and exports them to move them to another PC. The storage links are encrypted for your Windows account. An export only has them when you tick **Include the storage links**, and then the file is always protected with a password (a `.tvcustomers` file). Import reads both that file and the older JSON.

**Customers in your own Key Vault.** Settings > Customers > Key Vault keeps your customers in an Azure Key Vault in your own subscription, one secret per customer. On a new PC, enter the vault address, press **Sign in** (Entra ID, in your browser) and **Get customers from the vault**. **Save customers to the vault** puts the ones you pick there. It only adds and updates, never deletes, and asks before it overwrites a secret that changed after your last sync. The vault must use Azure RBAC: **Key Vault Secrets User** reads, **Key Vault Secrets Officer** adds and changes. Key Vault encrypts the secrets, logs who read them, and Conditional Access and MFA apply to the sign-in. Each PC still keeps its own copy, so it works offline.

![Customers in the Key Vault](images/trackvice-key-vault.png)

**The whole setup in the vault.** **Save my setup to the vault** also saves Hosted storage (the account, the links and the account key) and the update signature, in two secrets that start with `trackvice-`. On another PC, **Get my setup from the vault** (also in Publish, when it finds another update signature, and in Get started) fetches them, and that PC can then publish and add customers like the first one. A key on the PC is never replaced without asking, and nothing in the vault is ever deleted. The update signature is the one secret that lets someone sign updates for every device, so give the role on that secret only to the people who may publish. Azure RBAC can be set per secret. If an account can read the customers but not the update signature, TrackVice says so and gets the rest.

![My setup in the vault](images/trackvice-vault-setup.png)

**Download scripts and app details.** In a deployment you follow for a customer, right-click an Intune script or remediation, an app, an SCCM task sequence step or an SCCM application and choose **Download…** to save its script text, command lines, or for an app its details: install and uninstall command, detection rule, requirements, return codes and assignments. The installer files of apps are not downloaded. It is off until you turn on **Allow downloading scripts and app details** for the customer in Settings > Customers. **Ask before each download** and **Hide secrets in downloads** are on at first. Every download is written to `downloads.log` in the TrackVice folder with the time, Windows user, customer, item and file name, never the content, and **Open the log** shows it. A customers file you import never turns downloads on. Task sequence steps can be downloaded from remote SCCM runs. A device list that connects with details you type in saves them with the customer in use, and as the customer Default only on a PC that has no customer yet; Set up a customer later offers to use that Default instead of adding a second entry.

![The permission for downloads in Settings > Customers](images/trackvice-downloads-settings.png)

![The question before a download](images/trackvice-download-dialog.png)

**Customers > Set up a customer** is the guided way, in one window: where the devices send their progress (Azure, a file share, or Intune only without an agent), sign in with a check of what the account may do, the storage found or made (customer storage; Hosted storage only on a PC that has it), the customer, which devices get the agent, and a last page that waits for the first device. Closing it keeps the place; each step can run again without making anything twice. A fourth choice, **Status through Intune**, adds the remediation of [WITHOUT-AZURE.md](WITHOUT-AZURE.md) instead of the agent. On a PC with Hosted storage or a customer made with New customer with links, its first page has the separate windows below under **Advanced**; other PCs find the task sequence window and Update the agents in the Customers menu, on a customer's card and with Ctrl+K. **Check** on a customer's row in Customers (Check my setup) reads storage, customer code end date, the agent links (can they be stopped, does the script in Intune still have the one from before New agent links), published and installed versions ("The devices get TrackVice X; this PC runs Y", with Publish when older, missing its exe or signed with another key), the last device, the script in Intune (called `TrackVice agent · <customer>` from 2.8.1; an old `TrackVice agent` gets Rename, name and description only) and another customer's TrackVice script assigned to the same devices in the same tenant, and says what to fix. See [QUICKSTART.md](QUICKSTART.md).

**Keep data.** For a customer with storage in its own Azure, choose how long that storage keeps the data: sessions and logs **30 days** (the default), 90, 180 days or 1 year, and Live view summaries **7 days** or 30. Choose it on the Storage step of Set up a customer, or later with Customers > Keep data… (also on the customer's row in Manage customers, in Edit and in the command palette). Saving signs in to the customer's Azure and sets only TrackVice's own lifecycle rules in the storage account (`trackvice-cleanup`, `trackvice-history` and, with live view, `trackvice-live-cleanup`); other rules there stay as they are. Sessions and logs can hold user names, so keep them no longer than you need. Customers set up before 2.9.2 keep 30 and 7 days until you change it. **Check my setup** shows the days, and with a sign-in to the customer's Azure kept on this PC it compares them with the rules and flags a rule that differs, with **Fix in Keep data**. The device list (**All**), Statistics and reports reach back as far as the data is kept. Hosted storage keeps its own setting (Settings > Agents and updates > Check security).

**Customers > Add customer** adds the agent for a new customer in three steps: the customer, a sign-in to its tenant, and Create. It makes a container in Hosted storage, the customer code and the platform script, and can add the script to Intune. Nothing is made until you press Create. For a name that exists, it asks first: updating the customer makes new links, and the old ones stop.

Step 3 has three choices for the script's assignment: create the group **TrackVice - Autopilot devices** (every Autopilot device), **a group I choose** from a search of the tenant's security groups, or **do not assign**. In a production tenant, start with a small test group, then change the assignment to all Autopilot devices. **Customer code…** on a customer's row shows the code, changes the alert link and updates the script in Intune. See [Add a customer in three steps](AGENT.md#add-a-customer-in-three-steps). **Customers > New customer with links** is the earlier guide, with a storage account and links per customer, and `agent/New-TrackViceCustomer.ps1` does its Azure part.

**Clean up devices.** On a customer's row, **Clean up…** > **Clean up devices** deletes what TrackVice made for old or test devices in the customer's storage: sessions, logs and diagnostics bundles, live view summaries and diagnostics requests. It is also in the More menu of a customer card, in the Devices list and in the command palette (Ctrl+K). Pick the devices from a list, by **last seen before** a date, or by a name with `*` (for example `CONTOSO-*`). The next page is a plan with a count for each kind of data, and nothing is deleted before you type the customer's name and choose **Delete**. History records stay unless you tick them, because the reports that reach back 13 months use them. A device that uploaded in the last hour is left out unless you tick it by hand. If Azure refuses or the link has run out, nothing is deleted and the result says what to do; each step that failed has its own **Retry**. The devices are forgotten on this PC last. A session that lost its computer name is listed by its file name.

![The plan of Clean up devices: what was found for each kind of data](images/trackvice-clean-up.png)

**Hide from the dashboard** uses the same picker and deletes nothing: the devices are left out of Overview, Devices, Reports and the customer counts. **Hidden devices** lists them, with **Show again**. The list is kept on this PC, so it does not travel with a customers export or the Key Vault.

**Remove…** on a customer's row removes the customer: it reads, live, what TrackVice made for it, shows each item with a switch and changes nothing until you type the customer's name. Links stop first (access policies in Hosted storage or the customer's storage, and live view off); the customer's container in Hosted storage, or the storage account and `rg-trackvice` TrackVice made in the customer's Azure, are deleted only when ticked, and offered only when they hold nothing that is not TrackVice's. In Intune it removes the platform script **TrackVice agent** and its assignments, the remediation **TrackVice status** and the group **TrackVice - Autopilot devices** when TrackVice made it and it is empty or only TrackVice uses it. In Configuration Manager it removes the two steps TrackVice added (keeping a copy for Undo) and the package; an unreachable site gives the steps to do in the console. The customer's secret in the Key Vault is deleted only when ticked. Each step runs on its own with **Retry** for those that failed; this PC forgets the customer last. **Settings > Data and privacy > Remove TrackVice from this PC** does the same for the customers you choose, then Hosted storage and everything TrackVice keeps on this PC, and offers to uninstall the MSI after closing. See [PRIVACY.md](PRIVACY.md#deleting).

### Customers that are probably one

A customer is a name in TrackVice, so one customer can end up as two or three entries: one from a connection to SCCM (Default), one from a file share, one from Azure. From 3.1.5 TrackVice compares what it keeps, without asking the network: the tenant (two IDs, the same domain, or a domain and an ID where a sign-in kept on this PC or an earlier lookup says they are one), the file share (capital letters and a slash at the end do not count) and the SCCM server (the SMS Provider of the customer, or the server its task sequence steps were added on).

- **When a customer is added** (the Customer step of Set up a customer, **Add without the guide** and New customer with links): "This is Northwind's tenant." with **Use Northwind** and **Make a separate one**. Use fills the empty fields of the customer that is there. A field that differs is never written over: Add without the guide then adds the new one as its own entry and says what differs.
- **For customers that are there**: the Customers page, each row in Manage customers and Check my setup show a quiet line, such as "Default and Northwind use the same SCCM server.", with **Merge…** when the two can be merged and **Open** when they cannot. **They are two customers** in that window hides the line for the pair.
- **Merge** is offered only when no field differs (one has what the other lacks) and at most one of the two holds things kept on this PC that belong to one customer: the customer code, the write link of the agent files, live view links, what was set up for its devices, the reference deployment. Two entries with two places to upload to (Azure storage and a file share) stay two. The window lists exactly what is joined and which name stays (the one that holds the kept things, else the one with storage, else not Default). It first keeps the list of customers as it is as a backup in the settings of this Windows account (the last two are kept, and they go when a customer is removed), then fills the customer that stays, moves what is kept under the other name as a rename moves it, without replacing anything the customer that stays has, and removes the other entry last. Nothing is changed in Intune, in Azure, on a share or on a site. When both keep an Intune sign-in to the same tenant, the one of the customer that stays is kept and the other is signed out on this PC; the window says so, with both accounts, before you merge. A merge does nothing when one of the two was changed after its window opened, or when Windows does not save the list. The backup is the value `Customers.backup` (the one before it: `Customers.backup.2`) in `HKCU\Software\TrackVice`: to go back to the list as it was, close TrackVice and copy its data into the value `Customers`; what was kept under the removed name is under the name that stayed. Downloads stay off unless both had them on.

<img src="images/trackvice-merge-customers.png" width="620" alt="The merge window: what is joined and which name stays">

### Statistics

**Devices > Statistics for devices with the agent** reads every session the agents uploaded in the last 24 hours, 7, 30 or 90 days or 12 months. Deployments whose sessions are no longer kept (or beyond the newest 300 read) come from the history records the agents of 2.9.2 and newer write, one per finished deployment, kept 13 months: they count in the chips and the Enrollments tab with their time and result, but have no items, so the Apps, scripts and steps tab covers the sessions only. Each deployment counts once: a session that was read is used instead of its record.

| Part | Contents |
|---|---|
| Chips | Enrollments, finished, with failures, and the average, median and longest time of the finished ones |
| Apps, scripts and steps | Each item over every enrollment: kind, devices, failed, fail rate, average and longest time, the average download time and speed of Win32 apps, and the device where it was slowest |
| Enrollments | Each enrollment: device, deployment, profile, start, duration, items, failed and its slowest part, and whether it matches the reference. Double-click one to watch it |

**Export CSV** saves the table you see. **Export for Power BI** saves every enrollment of the period in a folder as `Enrollments.csv`, `Items.csv` and `Findings.csv`, linked by SessionId, with a `README.txt` that describes the columns and how to load them. Times only count finished enrollments, and the fail rate only counts devices where the item finished.

![Statistics for devices with the agent](images/trackvice-stats.png)

### Compare

**Devices > Compare with another enrollment** puts the session you watch (A) beside another one (B): **A device with the agent** from the uploads, or **A saved session file**. The table shows items only one side has, different results, exit codes and tries, times that differ by at least a minute and half again as long, and findings only one side has. Items match by ID first, then by name. Select a row to see its last events on both sides. **Only differences** hides the items that are the same, and **Export** saves the table as CSV.

![Two enrollments compared](images/trackvice-compare.png)

### Reference enrollment

**Devices > Use this enrollment as the reference** keeps the enrollment you watch as the reference of the customer in use: its items, results and times, in `%LOCALAPPDATA%\TrackVice\References`. Every enrollment you watch for that customer is then compared with it. A badge in the header says whether it matches, and a **Differs from the reference** finding lists what is missing, extra, failed only here or clearly slower. While items still run, items it has not reached yet are not counted as missing. **Compare with another enrollment > The reference** shows every item side by side. **Clear the reference** removes it.

**Export > Ready to ship report** writes one page that says whether the device can go to its user: not ready when an item failed, still runs or has not started, or an item of the reference is missing. Extra and slower items are listed but do not stop it. After pre-provisioning, account setup waiting for the user does not count. It lists what was installed, the reference check, and lines for the technician's name, signature and date.

### Names from Intune

![Names from Intune](images/trackvice-names.png)

A device knows platform scripts, remediations and some apps by ID only. **Devices > Names from Intune** reads from Intune what you tick, each with a read permission of its own:

| Lookup | Permission | What you get |
|---|---|---|
| Script names | `DeviceManagementScripts.Read.All` | Platform scripts show their name |
| App names | `DeviceManagementApps.Read.All` | Intune apps the device only knows by ID show their name |
| Remediation names | `DeviceManagementScripts.Read.All` | Remediations show their name |
| Configuration profiles of this device | `DeviceManagementConfiguration.Read.All` | Every configuration profile Intune has for the device, with its state: succeeded, error, conflict or not applicable, as the device last reported it to Intune |

The sign-in asks only for the permissions of what you ticked, and each needs consent in your tenant. A lookup without its permission fails on its own and the others still apply. When Microsoft Graph says to wait (HTTP 429), all reads on the same sign-in wait together. The name reads are spread out and never wait on their own; the part that was skipped is read again by itself, and the status line says when: "Configuration profile names will be read again at 09:31."

The names and the sign-in are kept on your PC for each customer: the names in `%LOCALAPPDATA%\TrackVice\Names`, the sign-in encrypted for your Windows account. At the next start the names are there at once, also in Statistics and Compare, and are read again in the background once a day. When a device shows a script, app or remediation by its ID, TrackVice asks Intune for the new names by itself. You sign in again only when Microsoft asks for it. **Settings > Intune / cloud > Intune sign-in > Sign out** deletes the kept sign-in and names of the customer in use.

**Sessions from the agent** get these names without this dialog (2.9.1). When you open a device in **Devices with the TrackVice agent** and TrackVice has an Intune sign-in for the customer whose permissions allow it, the names of platform scripts, remediations (`DeviceManagementScripts.Read.All`) and apps (`DeviceManagementApps.Read.All`) are read in the background, and items that only showed their ID, such as `Platform script bd9d626e`, show their name. TrackVice never asks for a sign-in or a permission for this: without one, or when Intune refuses or does not answer, the item keeps its ID. The ID stays in the item's details. The names are kept per customer next to the others (a file of their own), read again after 12 hours, and at most every 15 minutes when a device shows an ID that has no name yet. Sign out deletes them too. With live view on, TrackVice also writes them for the page when you make a link ([Names of scripts, remediations and apps](LIVE.md#names-of-scripts-remediations-and-apps)).

### Logs from the device

When you watch a device with the agent, **Vice tools > Logs from the device** downloads the zip of logs the device uploaded, unpacks it under `%LOCALAPPDATA%\TrackVice\Logs` and opens the folder. **Open in LogVice** on an item or an event opens the device's copy of that log. Copies older than 30 days are removed.

## Watch, save and share

**Watch** reads the device every 2 seconds: new log lines, ESP tracking changes and new event log records every time, and the Win32 app registry state and ConfigMgr client WMI every third time. It reads logs from the last 24 hours when it starts. On a device that was deployed some time ago, set **History to read** to **Since install**.

ESP and Win32 app states come from the registry, and always carry the time their key was written, so a deployment that finished weeks ago shows when it really happened.

## Settings

**Settings** (Ctrl+,) holds the customers, the theme, how far back to read (6 hours to 30 days, or everything since Windows was installed), whether to read ConfigMgr client WMI and the event logs, whether to start watching when TrackVice opens, how often to read while watching, how long to wait before an item gets a **No progress** finding, and where LogVice is. They are kept in `HKCU\Software\TrackVice`.

**Changed** beside the search lists every setting that is not at its default, with its value now and the default, and **Reset** for each one. A changed setting also has **Reset** beside its mark on its page. A setting your organization sets by policy says **Locked** with the value and the policy, and cannot be changed or reset there. Changes are used at once; **History to read**, **ConfigMgr client WMI** and **Event logs** are used when Settings closes, when the device is read again, and **Watch when TrackVice opens** at the next start.

<img src="images/trackvice-settings-changed.png" width="620" alt="Changed in Settings, beside the search: every setting that is not at its default, with its value now, the default, Show and Reset">

**Data and privacy > Settings file**: **Export** saves every setting that has a default to a JSON file; **Import** reads one, such as from another PC, shows each change first and checks every value. The file never has customers, sign-ins, keys, Hosted storage or the usage data choice. A LogVice path in the file must be the full path of an .exe on a drive, and the question says that TrackVice starts it.

The policies are in [policy/](../policy/) as `TrackVice.admx` and `en-US/TrackVice.adml`: **DisableUpdateCheck**, **Refresh**, **SignInMethod**, **DisableUsageData** and **Layout**, all under `HKLM\SOFTWARE\Policies\TrackVice`.

**Refresh** (General) says how often other devices are read: **Automatic** (the times above, faster while something deploys and slower when it is quiet), **Fast** (always the shortest times) or **Battery saver** (about half as often, and at most every 2 to 5 minutes when nothing changes). In every mode nothing is read while the window is minimised, coming back to it or F5 reads at once, and when Microsoft Graph asks TrackVice to wait (HTTP 429) it waits that long. The status bar and the line under each list say how often it reads now. Administrators can set it for everyone with the value `Refresh` under `HKLM\SOFTWARE\Policies\TrackVice`: REG_SZ `Automatic`, `Fast` or `BatterySaver`, or DWORD `0`, `1` or `2`. Any other value is ignored, as if there were no policy. Settings then shows it and cannot change it. A new choice, and **Reset** on the General page, is used at once, without a restart. **Hosted storage** sets up the storage for all customers and publishes new versions to it, see [AGENT.md](AGENT.md#set-up-once-hosted-storage). **Agents and updates > Update the agents** (also in the Customers menu) publishes a new agent version to every place your customers' agents read updates from, see [AGENT.md](AGENT.md#update-locations). **Updates** is described below.

**Settings > Customers > Naming** sets the names Set up a customer suggests for what it makes: **CAF** (Microsoft's Cloud Adoption Framework names, such as `rg-trackvice-contoso-weu` and `stcontosotv01`, the default for new installs), **Classic** (the names TrackVice always used; a PC that already had customers or Hosted storage keeps them) or **Custom**. Templates take `{customer}`, `{region}`, `{env}` and `{nn}`, with a prefix and a suffix, and **Preview** shows the names for a sample customer. The containers, the remediation, the package and the vault secret keep their fixed names.

<img src="images/trackvice-naming-settings.png" width="620" alt="Settings > Customers > Naming, with templates and a preview">

### Updates

At every start (right after the window is shown, also when a check of an earlier start was recent) and every 6 hours while TrackVice is open, TrackVice asks GitHub (`api.github.com`) for its latest release, one check at a time. Following or watching a deployment does not stop the check. The card at the top of Overview, in both layouts, shows the installed version ("Installed: 3.0.3 (MSI), 16 December 2026") and the answer: "Checking for updates…", "Up to date, checked at 08:41", "3.1.0 is ready" with **Update** and **What's new**, "GitHub could not be reached" with **Check again**, "Update check is off" or "Updates are managed by your organization". **Check now** is on the card. **Update** looks at the release again before it installs, so a release whose files were attached after it was published still installs. When it is newer, the status bar also says so with **Install**. Install downloads `TrackVice.msi`, or `TrackVice.exe` for a copy run from a folder, to a new folder under `%LOCALAPPDATA%\TrackVice`, checks it against the release's `SHA256SUMS.txt`, installs it and opens TrackVice again. A TrackVice built with the author's release key also requires `SHA256SUMS.txt.sig`, a signature of that list for the version it installs, and otherwise only offers the release page (see [The release key](RELEASE.md#the-release-key)); in this version the key is not set yet, so the list alone is checked. Install is refused only in Windows PE, as SYSTEM, while a task sequence or Windows setup / the Enrollment Status Page runs on this device, or by the policy. When Watch is on, TrackVice restarts to update, then opens again and continues watching this device. It then offers to publish the new version to Hosted storage. For customers with their own storage, the first start of a new version reads `agent/latest.json` of each place this PC can read, with the kept link, in the background and without a sign-in. When devices there still get an older version, a bar says so, with **Update…** (Update the agents with those places turned on) and **Later**, which hides it until the next version. Update the agents never runs by itself, and a storage that does not answer within 15 seconds is left out. Where the policy turns off the Help pages that go online, there is no such read. Pre-releases are not offered.

**Settings > Updates** turns the check on or off, has **Check now**, and says when it last checked. **Release page** opens the TrackVice releases on GitHub, and **What's new** shows the changelog that comes with TrackVice, newest first, with this version marked. To turn it off for everyone, set the DWORD `DisableUpdateCheck` to 1 under `HKLM\SOFTWARE\Policies\TrackVice`.

There is no check on the command line, as the agent, in Windows PE, during Windows setup or the ESP, while a task sequence runs or TrackVice follows a deployment on the device, or as SYSTEM.

**Save > Save the session** writes everything as one JSON file that opens on any PC. **Save > Collect the session and its logs in a zip** adds every log file the session has a line from, so a supporter can send the evidence instead of the device. **Open > Open a folder of logs** reads a CCM Logs folder, an IME Logs folder or an unpacked bundle; it reads every log TrackVice knows in it and its subfolders, including rolled-over copies.

**Export** writes an HTML report, every event as CSV, or a [ready to ship report](#reference-enrollment). The report has a summary with the result and the slowest items, the findings, the deployment details, a time line like the Gantt tab, details per phase and every event. It follows the light or dark mode of the browser and has a print layout.

### Customer report

**Export > Customer report (PDF)** makes a report of the device you watch that is meant to be handed to the customer. It asks for the customer's name and for who prepared it (your Windows display name at first, remembered once you change it), then where to save it. The report is one HTML file with nothing to load from elsewhere, always light and laid out for A4. When Microsoft Edge is installed, TrackVice also has Edge print it to a PDF with the same name next to the HTML file and opens the PDF. Edge gets 60 seconds; if it is missing, does not finish or makes no PDF, the HTML file stays and the status line says why.

It shows the customer and the device with the result as a badge (**Done**, **Done with failures** when the device is set up but an item failed, or **Failed** when the task sequence or a step the Enrollment Status Page waits for failed), the serial number, model, user, Autopilot profile or task sequence, start, end and total time without the time the device was off. Then a bar per phase over time with the restarts marked, the apps, scripts, policies and steps with state, attempts and duration (failed first, then the slow ones, then the rest; policies are counted and only the failed ones listed), the findings with their explanations, and the restarts and network outages. Passwords, keys and tokens are hidden the same way as in **Copy for ticket**.

**Overview > Report** makes the same kind of report over the devices of the current filter (customer, Intune or SCCM, search) that started in a period: today, the last 7, 30 or 90 days, the last 12 months, or days you pick. A period longer than 62 days has a bar per month. Deployments whose sessions are no longer kept come from the history records, with their time and result only (no user, no page of their own), and the report says how many. It has the number of devices, done and failed, the success rate (done with no failed item, of those that ended), the median time and the time 90 % finished within, a bar per day, the table of devices, the items that failed on most devices and the slowest ones. **A page for every device** adds the device report of each device after it, each starting on a new page; in the HTML and the PDF the device names in the table lead to them.

`/fleet-report` writes one report over every enrollment the agents uploaded to a location: the duration over time, every enrollment, the slowest items and what fails most. `/export-data` writes the same enrollments as CSV tables for Power BI.

![The timeline with the raw line behind an event](images/trackvice-timeline.png)

## The new layout

TrackVice 3.0 has a second layout beside the classic one. It has a sidebar and one time range for every page. The classic layout is the default, and it looks and works as it did in 2.9.

**Try the new UI** at the top right of the classic Overview switches to it, and **Back to classic** at the top right of the new Overview switches back (left out in a narrow window), with nothing read again: the device you watch, the sign-in and the history stay as they are. **Settings > Appearance > Use the new layout** and the command palette (**Use the new layout**, **Use the classic layout**) switch both ways, and the choice is kept. In the new layout, Back and Forward and the palette work as before.

**The sidebar** has Overview, Watch, Devices, Customers and Reports, then Vice tools. At the bottom it has Settings, Help and **Fold to icons**. Vice tools and Help open their menus beside the item. Watch shows the name of the device when it is not this PC. The sidebar folds to icons by itself when the window is narrower than 1000 pixels. **Settings > Appearance > Fold the sidebar** keeps it folded in a wider window.

**The top bar** has Back and Forward, the search (Ctrl+K), the customer, the time range and, at the right, how many devices deploy and how many need attention. The customer filters what the pages show. It does not change the customer in use. The time range is **Today**, **Last 24 hours**, **Last 3 days**, **Last 7 days**, **Last 30 days**, **Last 90 days** or **Last 12 months**. Every page that shows a period follows it, and a change at the top is for this session only. **Settings > Appearance > Start with time range** sets the one TrackVice starts with (Last 7 days when it is not set). Watch and Settings do not use the time range or the customer filter, and their buttons are greyed out.

![The new layout: Overview](images/trackvice-new-overview.png)

**The pages.** Every page follows the customer and the time range at the top.

- **Overview** has four cards (Deploying now, Finished, Success rate, Median time) with the change against the period before, a ring for each device that deploys, what needs attention and a bar per customer.
- **Watch** is the device you follow, with its phases, items and what to do about a failed one. Timeline, Gantt, Findings and Session are tabs of it. The items follow [The Progress list](#the-progress-list): Still running first (a task sequence is one list in its own order instead, with the step that runs marked), groups that open and fold, Expand all and Collapse all, and Comfortable or Compact rows. The head and the phase bars can fold into one line with the percent, the phase, the time left and the buttons (the arrow at the right of the head), and the details panel folds to the side (the arrow on the panel). Both are remembered.

![The new layout: Watch](images/trackvice-new-watch.png)

![The new layout: Watch with compact rows](images/trackvice-new-watch-compact.png)

![The new layout: Watch with the top and the details folded](images/trackvice-new-watch-folded.png)

- **Devices** lists every device seen in the range in one table. The chips (All, Deploying, Failed, Older agent) and the search narrow it.

![The new layout: Devices](images/trackvice-new-devices.png)

- **Customers** has a card for each customer with where its data goes, the devices, the agent, how long data is kept and the first thing to fix.

![The new layout: Customers](images/trackvice-new-customers.png)

- **Reports** has charts and tables for the range (per day, customer, profile, apps that fail, 12 months) and the exports.

![The new layout: Reports](images/trackvice-new-reports.png)

- **Settings** is the Settings window as a page, with the same subjects, search, Changed list and Reset. Appearance has the layout, the start time range, the sidebar and the row size on Watch.

![The new layout: Settings > Appearance](images/trackvice-new-settings.png)

| Key | Action in the new layout |
|---|---|
| Ctrl+1 to Ctrl+7 | Overview, Watch, Devices, Customers, Reports, Settings, Mobile |
| Ctrl+B | Fold or unfold the sidebar |
| Ctrl+F | Search on the page, or the search at the top |
| F5 | Read the page again |

The administrator policy **Layout** (`Classic` or `New`, under `HKLM\SOFTWARE\Policies\TrackVice`) fixes the layout for everyone. Settings then says **Locked**, and the buttons that switch layouts are not shown. `TrackVice.exe --layout new` and `--layout classic` choose the layout for one run, and a policy still wins.

## Phones and tablets (Mobile)

**Mobile** (Ctrl+7 in the new layout, **Devices > Phones and tablets in Intune...** in the classic layout) shows the Android and iOS/iPadOS devices enrolled in Intune for the customer in use. It is the same control in both layouts. Nothing is installed on a phone: TrackVice reads Microsoft Graph with your own sign-in, only reads, and keeps what it read in memory ([PRIVACY.md](PRIVACY.md#phones-and-tablets-31)). It is status, not live progress: a phone reports to Intune every few hours, so every value is as of the time Intune last heard from it. The page follows the customer filter and ignores the time range.

![The Mobile page in the new layout](images/trackvice-new-mobile.png)

**The groups.** Needs attention (a failed app, a profile with an error or conflict, a phone that is not compliant), Waiting (an app or profile that is pending, a required app without a status, a wipe or retire that is pending, a grace period, enrolled less than 24 hours ago), Not checked in (no check-in for 7 days; and every phone that has not checked in for more than 30 days, also when Intune lists it as not compliant, because a phone that is switched off cannot become compliant: its row says the age and then "Intune lists it as not compliant") and Healthy. In Needs attention and Not checked in the phone seen last comes first; in Waiting the longest wait. One short line under the chips says the rule a group cannot show; point at it, or at a chip, for all that the numbers count. In Healthy only a phone whose apps, profiles and compliance were all read and are fine has the green check mark; a phone that was not opened has a ring, and one that was partly read or has no compliance result has a grey mark. The line of the group counts them, such as "125 not opened, 3 partly read". Each has a count and a chip that filters. The search finds a phone by name, user, serial number or model. Rows are comfortable (two lines) or compact (one line, cut with an ellipsis), and the row size follows Watch until you choose one for Mobile. Groups open and fold, with Expand all and Collapse all, and the top strip and the details panel fold.

![Compact rows](images/trackvice-new-mobile-compact.png)

**One phone.** No phone is opened for you: open one to see its enrolment (the type and the profile), last check-in, compliance, and its apps, configuration profiles and compliance policies with the failed ones first. The facts from the list show at once, and each of the three parts shows as soon as its answer is there; until then its section says "Reading…", or "Microsoft Graph asked to wait. Reads again at 10:19." when Graph asked to wait for that part. A failed profile names the setting to blame. An app that Intune was told to remove shows "Removed" when it is gone. **Details** says when the apps and profiles were read, and a part that was read at another time than the rest says when. **Copy details** puts that phone's facts on the clipboard, with no secret. **Refresh this** reads that one phone again, never sooner than 30 seconds after the last read. **Refresh** and F5 read the list and the open phone.

![A phone with one part waiting for Microsoft Graph, and the other parts shown](images/trackvice-new-mobile-part.png)

![A phone selected](images/trackvice-new-mobile-detail.png)

![The light theme](images/trackvice-new-mobile-light.png)

![The classic layout](images/trackvice-mobile-classic.png)

**How it reads.** TrackVice reads the list (in pages, with a cap) and nothing else: no phone is read ahead, neither when the page opens nor on Refresh. A phone is read when you open it, in steps, and the Mobile page sends one request at a time (the list and the open phone never read at the same moment). First one batch: `deviceCompliancePolicyStates`, `deviceConfigurationStates`, the apps from `users/{user id}/mobileAppIntentAndStates/{device id}` and, when the list has none, the enrolment profile. Then the report `getConfigurationPoliciesReportForDevice` (every profile, Settings catalog included, in pages of 50), in a batch of its own: not with the other three, because a batch answers only when its slowest call has, and not as a plain request, because a wait Graph asks for on a plain request holds every read of the sign-in, and inside a batch only the report waits, so the next phone you open is read at once. When the batch does not carry the report, it is asked for alone once, and from then on alone. Then one batch with the settings of at most 3 policies, those with a problem first. A phone without a user is asked for with an empty user id (all zeros). If the apps of the phone do not come, the list `users/{user id}/mobileAppIntentAndStates` is read and the entry of this phone taken; no entry shows as "not read", not as "no apps". A profile that Intune lists more than once shows its worst state, and a state TrackVice does not know shows as Unknown. A phone that was only read from the list is judged on compliance, last check-in and enrolment age, and says that its apps and profiles were not looked at.

When Microsoft Graph asks to wait for one call, the other answers are kept and shown, and only that part waits, until the time Graph gave (TrackVice takes at most five minutes from it). That endpoint is not asked for any phone before then. When the time is over, the open phone asks once more, and only for the parts that are missing. A part told to wait a second time stays as it is and says "Refresh this reads it after that": there is no third read by itself. A wait inside a batch holds only its own endpoint; a wait of a call that went alone holds every read of the sign-in until its time, as everywhere in TrackVice. When you open another phone while one is read, the one you opened last goes first, after at most the one request that is on its way; a phone you moved past before anything was sent is not read. What was read of a phone stays shown while it is read again, also across Refresh. When the list cannot be read again, the phones stay, one line says why, and TrackVice tries again after a minute; if only a later page failed, the phones of that page stay as they were read before. The list is kept for 5 minutes and one phone for 10 minutes, in memory, and cleared on sign-out and customer switch; a list older than that says how old it is next to **Refresh**. A phone whose details are older than that is judged on the list again, and its row says when they were read.

**What it needs.** Besides `DeviceManagementManagedDevices.Read.All`, two read permissions: `DeviceManagementApps.Read.All` and `DeviceManagementConfiguration.Read.All`, and an Intune role that can read devices, apps and configuration, such as Read Only Operator. In **Set up a customer**, the Intune sign-in step has the switch **Phones and tablets** (off by default); on, the sign-in asks for them. A customer that was set up before has consent for fewer permissions: the first time Mobile is opened, the sign-in asks again. In a tenant where users may consent, the user sees one more consent page. In a tenant that needs an administrator, the browser says "Needs admin approval": an administrator approves it once, and **Copy message to admin** puts the request, with the permissions, on the clipboard. Windows features keep working with the old consent.

![Mobile when the sign-in lacks the permissions](images/trackvice-mobile-consent.png)

**When a part cannot be read.** A part that Intune or Graph does not give (for example profiles without the configuration permission, or a report that answers in another shape) is one line, "not read", with the permission it needs, never "none" or "fine". A phone with a part not read says "Partly read" and has a neutral mark, not the green check mark. An error code is explained in plain words only when the meaning is certain; any other shows as the code with "see Intune".

## Command line

```text
TrackVice.exe                          Watch this device
TrackVice.exe <session.json>           Open a saved session
TrackVice.exe <folder>                 Read a folder of logs, such as a CCM Logs folder or a collected bundle
TrackVice.exe --demo [osd]             Play the Autopilot demo, or with osd the task sequence demo
TrackVice.exe --layout new --page mobile --demo mobile
                                       The Mobile page with 150 made-up Contoso phones and tablets. --pick <phone>,
                                       --rows compact, --groups fold|open, --top fold, --details fold and
                                       --select signin|consent|norole|empty|error|loading|throttled set what it shows;
                                       --select partwait|partretried|partreading show one phone part by part.
                                       --demo mobile --remote mobile is the classic window
TrackVice.exe --wall [/upload <location>]
                                       Start in the wall view. Without /upload it uses the location of the customer in use
TrackVice.exe --layout new|classic     Start in the new layout or the classic one, for this run only. A policy still wins

TrackVice.exe /report <file.html>      Save an HTML report of this device and exit
TrackVice.exe /csv <file.csv>          Save every event as CSV and exit
TrackVice.exe /session <file.json>     Save the session as JSON and exit
  /folder <path>                       Read a folder of logs instead of this device
  /hours <n>                           Hours of history to read (default 24, 0 for everything since Windows was installed)
  /title <text>                        The title at the top of the report

TrackVice.exe /ship-report <file.html> [/from <session.json>]
                                       Save a ready to ship report of this device, or of a saved session, checked
                                       against the reference of the customer in use, and exit
  /folder <path>                       Read a folder of logs instead of this device

TrackVice.exe /fleet-report <file.html> /upload <location>
                                       Save an HTML report over every enrollment the agents uploaded there and exit
  /hours <n>                           The uploads of the last n hours (default 24, 0 for all)
  /title <text>                        The title at the top of the report
TrackVice.exe /export-data <folder> /upload <location>
                                       Save every enrollment the agents uploaded there as CSV tables for Power BI
  /hours <n>                           The uploads of the last n hours (default 24, 0 for all)
  /side intune|sccm|both               With /fleet-report or /export-data: only the enrollments of Intune, of SCCM
                                       task sequences, or both (default)

TrackVice.exe /agent-install /customer <code>
                                       Install the agent with the customer code from Add customer: the upload link,
                                       the alert link, the settings, and self-update from Hosted storage
TrackVice.exe /agent-install /upload <location>
                                       Install the agent. The location is a storage container SAS link or a folder
  /keep <hours>                        Hours the agent stays after the deployment is done (default 48)
  /max-days <days>                     Days after install when the agent always removes itself (default 30)
  /update-key <key> /update <location> Install newer versions it finds there, signed with this key. The location
                                       is a SAS link with Read, or a folder
TrackVice.exe /agent-remove            Remove the agent
TrackVice.exe /agent-check             As administrator: check the installed agent (folder and registry
                                       permissions, task, exe against the signed version, links, last upload).
                                       Changes nothing. Exits with 1 when a check fails
TrackVice.exe /agent-start /upload <location>
                                       In a task sequence: start the agent in the background and return at once.
                                       /customer <code> works here too, instead of /upload
  /customer-file <name>                With /agent-install or /agent-start: the customer code from the file <name>
                                       next to TrackVice.exe, such as Contoso.customer. Keeps the code out of the
                                       command line, which a task sequence writes to smsts.log
  /id <id>                             The session ID, kept across restarts (default: from the device's hardware)
  /keep <hours>                        How long it runs at most (default 48)
TrackVice.exe /agent-stop              Make the last upload and stop the agent started with /agent-start
TrackVice.exe /agent /upload <location>
                                       Run the agent here without installing it
  /once                                Upload one time and exit
  /alert <link>                        With /agent, /agent-install or /agent-start: send failures and the end
                                       of a deployment to a Teams workflow or other webhook
  /no-mask                             With /agent, /agent-install or /agent-start: upload passwords, keys and
                                       tokens as they are, without hiding them
  /raw-logs                            With /agent, /agent-install or /agent-start: upload the log files in the
                                       log zip as they are on the device. The session and the alerts stay masked
  /auto-timezone                       With /agent-install: turn on automatic time zone on the device. A customer
                                       code can ask for it too (tz). See AGENT.md, Time zone and clock
  /no-mdm-pack                         With /agent-install: send no MDM pack (the MDM event logs and a PolicyVice
                                       snapshot) when MDM errors appear, and leave them out of Collect diagnostics
TrackVice.exe /agent /alert <link> /alert-test
                                       Send one test alert and exit
TrackVice.exe /publish-agent /to <location> [/exe <path>]
                                       Upload this TrackVice.exe, or the given one, with a signed agent/latest.json
                                       for the agents to update to. The location needs Create and Write

TrackVice.exe /?                       Show this list (also /h and /help)
```

Options start with `/` or `-`. `/ts` is added by `/agent-start` to the agent it starts; you do not give it yourself. [AGENT.md](AGENT.md) explains the agent options.

The exit code is 0 when done, 1 on an error and 2 when failed items were found (for `/fleet-report`: when an enrollment had failed items; for `/ship-report`: when the device is not ready), so it works in a script or an Intune remediation. In PowerShell, use `Start-Process -Wait -PassThru` to get the exit code.

## Keyboard

| Key | Action |
|---|---|
| F5 | Read everything again |
| Ctrl+W | Start or pause watching |
| Ctrl+F | Search items, IDs and command lines |
| Ctrl+Tab, Ctrl+Shift+Tab | Next or previous view (Progress, Timeline, Gantt, Findings, Session); also Ctrl+PageDown and Ctrl+PageUp. Left and Right move between the views when they have the focus |
| Ctrl+O | Open a saved session |
| Ctrl+S | Save the session |
| Ctrl+E | Export an HTML report |
| Ctrl+L | Open the selected item's log in LogVice |
| Ctrl+M | Compact view |
| Ctrl+D | The Devices menu; in the new layout, the Devices page |
| Ctrl+K or Ctrl+P | Search, jump or act: devices, actions, pages and settings |
| Alt+Home | Overview |
| Alt+Left, Alt+Right | Back and forward between pages |
| Arrow keys | Move through the list; Left and Right fold and unfold a phase |
| Ctrl+C | Copy the selected row |
| Ctrl+, | Settings |
| F1 | About and the command line |
| Ctrl+1 to Ctrl+7, Ctrl+B | The new layout only: go to a page, fold the sidebar. See [The new layout](#the-new-layout) |
| Esc | Clear the search, or close a page |

## Privacy and safety

TrackVice only reads. It never starts, retries or cancels a deployment, and writes nothing to the device except its own settings in `HKCU\Software\TrackVice` and the files you save. At every start and every 6 hours while it is open it asks `api.github.com` for the latest TrackVice release, unless that is turned off in Settings > Updates or by the policy value `DisableUpdateCheck`; it sends nothing about you or your devices, and downloads an update only when you press Install. Otherwise it makes no network connections unless you open something under **Devices**, **Hosted storage** or **Update the agents**: then it talks to Microsoft Graph, to the SMS Provider you name, to the upload location you enter, and in **Hosted storage**, **Add customer** and **New customer with links** to Azure, and nothing else. The upload locations of your customers and the Intune sign-in are encrypted for your Windows account. Once Hosted storage is set up, TrackVice also reads `agent/latest.json` from it at start, to offer a newer version for publishing, and after an update it reads that file once in the storage or share of each customer ([Updates](#updates)). Anonymous usage data is sent only when you turn it on, see [PRIVACY.md](PRIVACY.md#anonymous-usage-data). Every address TrackVice and the agent talk to, and how to turn each off: [Runs inside your own environment](YOUR-ENVIRONMENT.md).

These change something outside your PC, and only when you press their button: **Hosted storage** creates the storage account and container in your Azure. **Add customer** and **New customer with links** create the customer's storage, and, if you choose, the group and the platform script in Intune. **Customer code…** replaces the content of the platform script after you confirm. **Update the agents** writes a new version to the customers' storage or shares, Hosted storage or the location you give. **Check now** on the File share step of Set up a customer writes a small test file in the folder, reads it back and deletes it. The account key of Hosted storage and the customer codes are kept encrypted for your Windows account. Check devices before enrollment and Pre-flight check only read. The update signature is kept in `%LOCALAPPDATA%\TrackVice\agent-update-key.bin`, encrypted for your Windows account.

The agent is the one exception, and only where you install it: it adds a scheduled task, a folder in Program Files and a registry key, uploads the device's session to the location you gave it, and removes its task and key when its time is up. With an update signature it replaces its own TrackVice.exe in its folder with a version signed with it, and keeps the one before as `TrackVice.exe.old`. In a task sequence it installs nothing; it keeps its log and a small state file under `%WINDIR%\Temp\TrackVice`.

What the agent sends:

| | |
|---|---|
| Masking | Before a session, a log zip or an alert leaves the device, passwords, keys and tokens in command lines, script output and log lines are replaced by `***`. It finds them by name (such as password, secret, token, key and `sig`), by switches such as `-Password`, by the tool they are given to (such as `net use`, `curl -u` and `sqlcmd -P`), and by their own shape (such as a JWT, a product key, a BitLocker recovery password and a private key). It is on by default; `/no-mask` turns it off, and `/raw-logs` turns it off for the log files only. It cannot catch every secret, so treat the uploads like the logs themselves |
| Alerts | With `/alert`, the device name, the deployment, the progress, the title, text and advice of each failure, and how long the deployment took when it finished go to the webhook address you gave, and from there into Teams. Nothing else is sent there |
| Log zips | The zip of logs holds the session and the log files of the device: every log the session read, the Intune Management Extension logs and the task sequence logs. The log files are masked line by line like the session; a line without a secret is byte for byte as on the device, and a log viewer reads the copy as it reads the log. With `/raw-logs` they go in as they are. A log over 20 MB goes in as its last 20 MB, and a zip over 60 MB is not uploaded |

### Privacy and data

TrackVice only reads. It never starts, retries or cancels a deployment, and writes nothing to the device except its own settings in `HKCU\Software\TrackVice` and the files you save.

- **Network.** At every start and every 6 hours while it is open, it asks `api.github.com` for the latest release, unless you turn that off in Settings > Updates (or the policy value `DisableUpdateCheck`). It sends nothing about you or your devices. Otherwise it connects to what you set up and follow: Overview and the device lists read the customers' upload places, Intune and SCCM on their own (more often while something deploys, not while the window is minimised; Settings > General > Refresh), and **Devices**, **Hosted storage** and **Update the agents** talk to Microsoft Graph, the SMS Provider you name, the upload location you enter, Azure and your Key Vault. Every address TrackVice and the agent talk to, and how to turn each off: [Runs inside your own environment](YOUR-ENVIRONMENT.md).
- **What is kept, and how.** Upload links, the Intune sign-in, the account key of Hosted storage and customer codes are encrypted for your Windows account. The update signature is in `%LOCALAPPDATA%\TrackVice\agent-update-key.bin`, encrypted the same way.
- **The agent** is the one exception, and only where you install it: it adds a scheduled task, a folder in Program Files and a registry key, uploads the device's session to the location you gave it (a change within seconds, and every minute while nothing changes, every 10 minutes when idle), and removes itself when its time is up. Passwords, keys and tokens are masked before anything leaves the device.
- **Checks.** **Security check of this PC** (Settings > Data and privacy, or Ctrl+K) checks the TrackVice folders, the update signature and the kept sign-ins; `TrackVice.exe /agent-check`, as administrator on a device, checks the installed agent and changes nothing. What is collected and how to delete it is in [PRIVACY.md](PRIVACY.md).
- **Nothing is sent by TrackVice itself**, unless you turn on anonymous usage data (Settings > Data and privacy, off until you do). The Help menu can open a pre-filled GitHub issue or e-mail, and you send it.

The full list of what changes where, and what the agent sends, is in [REFERENCE.md](#privacy-and-safety) and [AGENT.md](AGENT.md#what-is-uploaded-and-security).

## Hosted storage and the separate windows

This is the setup with the separate windows and Hosted storage, one storage account in your Azure for all customers. It is for a PC that has Hosted storage set up already; on a new PC use **Set up a customer**, which keeps each customer's data in customer storage (see [QUICKSTART.md](QUICKSTART.md#3-the-steps)). Hosted storage is not offered on a PC that never set it up, and the windows below do not show there.

**Help > Get started** lists the same steps and ticks each one when TrackVice sees it is done.

<img src="images/trackvice-get-started.png" width="620" alt="The Get started page">

1. **Hosted storage.** On a PC that has it, **Settings > Agents and updates** shows it, with **Set up again**. It is one storage account in your own Azure for all customers. You need Contributor on the subscription for a new account, or Storage Account Contributor on an existing one. See [Permissions](#permissions).

   <img src="images/trackvice-your-storage.png" width="620" alt="Hosted storage: what you need, then sign in to Azure">

2. **Add the customer.** Choose **Customers > Add customer**. Step 1 asks for the customer name. Step 2 signs in to the customer's tenant. Step 3 shows exactly what **Create** will make, and nothing is made before you press it.

   <img src="images/trackvice-add-customer.png" width="620" alt="Add customer, step 1">

3. **Choose who gets the script (step 3).** The default creates the group **TrackVice - Autopilot devices**, which holds every Autopilot device. In a production tenant, start with **a group I choose** that holds a few test devices, then change the assignment later.

   <img src="images/trackvice-add-customer-create.png" width="620" alt="Add customer, step 3: what Create makes and who gets the script">

4. **Press Create.** TrackVice makes a private container `tv-<customer>`, two links, the **customer code**, and the script `Install-TrackViceAgent-<customer>.ps1` to copy, or to save with **Save the script** (the file holds the code: delete it after use). If you signed in to Intune, it also adds the platform script **TrackVice agent · <customer>**. If you skipped that, add the script to Intune yourself: system context, no signature check, 64-bit PowerShell, assigned to a device group.
5. **Test on one device.** On a test PC, in PowerShell as administrator, run `.\TrackVice.exe /agent-install /customer "<customer code>"`. Check that it appears in the list (next step), then run `TrackVice.exe /agent-remove` to take it off again.
6. **Follow the devices.** Choose **Devices > Intune / cloud > Devices with the TrackVice agent**, with the customer chosen at the top. A device shows up during device setup. Select it and choose **Watch this device** to see it as if you sat at it.

## Names of storage accounts

Set up a customer suggests the names of what it makes with the naming style of **Settings > Customers > Naming**. A new PC uses the Cloud Adoption Framework names, such as `stnorthwindtv01` in `rg-trackvice-northwind-weu`. A PC that had customers before 2.8.2 keeps the classic names, such as `northwindtrackvice` in `rg-trackvice`, so the names stay the same. Before anything is made, the **Names** card shows them, and they can be edited. A storage account that was made before is found by its group (`rg-trackvice` or an `rg-trackvice-...` group) or by a name that ends in `trackvice`, when no other customer uses it.

**Hosted storage in Set up a customer** (a PC that has it set up). The Storage step offers Hosted storage beside customer storage. TrackVice looks for Hosted storage first: the one this PC uses, or one it made before. Otherwise it suggests a new storage account named after your organization, in the resource group `rg-trackvice`, with uploads deleted after 30 days. **Set up storage** makes it and puts this TrackVice there for the devices. Storage saved on this PC is checked first: if the account was deleted in Azure, the page says so and offers **Set up storage again** (it forgets the saved storage on this PC, then finds or makes one; the customers that used it need a new customer code) and **Look again** (after a restore in the Azure portal). A setup started with Hosted storage on a PC that does not have it goes on with customer storage, and says so in one line. With Hosted storage the customer step first makes a private container `tv-<customer>` for the customer there.

## Limitations

- The Intune view uses a beta Graph API, which Microsoft can change, and the status message names the SCCM view reads differ a little between ConfigMgr versions.
- Microsoft does not document the log formats of the Intune Management Extension and HealthScripts.log, the ESP registry layout, or the fields of the Autopilot events. TrackVice follows them as they are today, and they can change.
- Autopilot device preparation keeps the progress of its own page in no documented place, so that progress is not shown.
- Configuration profiles from Names from Intune are what the device last reported to Intune, not what it has right now.
- Expected apps from Intune reads a beta Graph API and shows what Intune says at that time; the permission it needs is not documented in one place and could not be checked against every tenant. Expected apps from earlier deployments know apps by name only, so a renamed app counts as a new one.
- LogVice 1.5 and older cannot open a log at a line, so TrackVice says in the status bar which line to look for. LogVice 2.0 or later opens at the line.
- The Intune Management Extension log format changes between IME versions. Lines TrackVice does not recognise are left out, and the ESP and Win32Apps registry keys still give the state.
- The exe and MSI are unsigned. SmartScreen warns on downloaded copies, and AppLocker or WDAC need them signed with your own certificate.
- Restarts come from the System event log of the device. A folder of logs, Intune and SCCM have none, and the agent in Windows PE reads no event logs.
- Download size and time are what `AppWorkload.log` says. Delivery Optimization keeps its own data in no documented place, so bytes from peers show only when a log line names them.
- The wall view reads only what each upload says about itself. An agent older than 1.1.0 does not say when it finished, so the wall counts from when it first saw it finished.
- Pre-flight check reads beta Graph APIs for Autopilot, the ESPs and the apps, and shows what Intune has at that time. Assignment filters are named but not evaluated, because a filter looks at the enrolled device. An ESP or an app for users is only known for a device with an assigned user; in self-deploying mode nothing that targets users counts. Apps of other platforms are left out. Times match apps by name.
- Check devices before enrollment reads beta Graph APIs, and shows what Intune has at that time. Without `Device.Read.All` it cannot tell which group-targeted ESP applies, and an ESP for users is only known for a device with an assigned user. The prediction matches apps by name, over at most 300 enrollments.
- The Windows PE part of a task sequence needs WinPE-NetFx in the boot image for TrackVice to start there.
- User-targeted SCCM applications are only fully visible from the user's own session.
- References are kept per Windows user on one PC. `/ship-report` on another PC, such as the device itself, has no reference and judges only the device.
- Only an installed agent updates itself, not one in a task sequence or started with `/agent`. The update signature file cannot be moved to another PC or Windows user (a Key Vault can carry it); a new update signature means new customer codes, or a new `$UpdateKey` in a script with links.
- Add customer has no fields for the 24, 48 and 30 in the customer code.
- A release without `SHA256SUMS.txt` is offered only as a download, not installed. Pre-releases are not offered.
- Show earlier runs lists the runs of the period read. Status messages the site no longer keeps are not shown.

## Same setup on every PC

Your customers, Hosted storage and the update signature live on one PC and one Windows user. With an **Azure Key Vault** in your own subscription, a second PC gets the same setup after one Entra ID sign-in.

1. **Make the vault.** It must use **Azure RBAC** as its permission model. Give people the role **Key Vault Secrets User** to read, and **Key Vault Secrets Officer** to add and change.
2. **On the first PC,** choose **Settings > Customers > Key Vault**, enter the vault name or its address, and press **Sign in**. Then press **Save customers to the vault** and pick the customers. Press **Save my setup to the vault** to save Hosted storage and the update signature too.
3. **On another PC,** enter the vault, press **Sign in**, then **Get customers from the vault** and **Get my setup from the vault**. That PC can now update the agents and add customers like the first one.

<img src="images/trackvice-key-vault.png" width="620" alt="Customers in the Key Vault: sign in, get customers, save customers">

<img src="images/trackvice-vault-setup.png" width="620" alt="My setup in the vault: save, get and check">

What to know:

- Customers are one secret each. **My setup** is two secrets whose names start with `trackvice-`: one for Hosted storage (the account, the links and the account key) and one for the update signature.
- **Save** only adds and updates. TrackVice never deletes anything in the vault, asks before it overwrites a secret that changed after your last sync, and never replaces a key on the PC without asking.
- The update signature is the one secret that lets someone sign updates for every device. Give the role on that one secret only to the people who may update the agents. Azure RBAC can be set per secret. An account that can read the customers but not the update signature gets the rest, and TrackVice says so.
- Key Vault encrypts the secrets and logs who read them. Conditional Access and MFA apply to the sign-in. Each PC keeps its own copy, so it works offline.
- **Get my setup from the vault** is also in **Update the agents** (when it finds another update signature) and on **Get started**.

## Permissions

TrackVice only reads, except where you press a button that creates something. This table says what each feature needs. Graph permissions are **delegated** (they work as the signed-in account) and need consent in the tenant. [Who gives consent, and how](AGENT.md#what-you-need).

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
| Hosted storage, list subscriptions and accounts | **Reader** (or Contributor or Owner) on the subscription | None | See [Troubleshooting](TROUBLESHOOTING.md#longer-answers) |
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
- **The app.** TrackVice signs in as Microsoft Graph Command Line Tools, or as your own app registration set in Settings. See [App registration](AGENT.md#app-registration), which lists each permission and its ID.
- **Azure roles.** Contributor cannot give roles to others, so an Owner of the subscription gives them: in the Azure portal, open the subscription, then **Access control (IAM)** and **Add role assignment**. A role given a minute ago can take a few minutes to work.
- **The Reader row.** Listing subscriptions, resource groups and storage accounts is a read on the subscription. The code does not name the role; Reader, Contributor and Owner all allow it.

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

| Path | Contents |
|---|---|
| `src/Model.cs` | Session, phases, items, attempts, events, evidence, findings; JSON save and load |
| `src/Track.cs` | Observations, the tracker that builds the session, findings and error decoding |
| `src/CmLog.cs` | CMTrace and simple ConfigMgr log parsing, and the tailer that follows a growing log |
| `src/Intune.cs` | IME logs, ESP tracking, Win32 app state and the Autopilot profile |
| `src/Ime.cs` | The Win32 app registry reader and error codes, shared with PolicyVice |
| `src/Sccm.cs` | smsts.log, AppEnforce, AppDiscovery, AppIntentEval, execmgr, CAS and update logs |
| `src/Live.cs` | Reads this device: log discovery, registry, ConfigMgr client WMI, event logs; and folders of logs |
| `src/Engine.cs` | Ties a source (device, folder, file, demo) to the session |
| `src/Remote.cs` | Other devices through Intune: Graph sign-in, Autopilot events and policy status |
| `src/RemoteSccm.cs` | Other devices through SCCM: the SMS Provider and task sequence status messages |
| `src/AutopilotEvents.cs`, `src/AutopilotFlow.cs` | Autopilot events, account setup, pre-provisioning, hybrid join and device preparation |
| `src/Remediations.cs` | Remediations from the IME registry and HealthScripts.log |
| `src/Why.cs`, `src/ErrorBase.cs` | Why things failed: error meanings, next steps, and findings over the whole session |
| `src/Agent.cs`, `src/AgentAlerts.cs`, `src/AgentTs.cs` | The agent, its stores, alerts, log uploads, and the agent in task sequences |
| `src/Insights.cs`, `src/Compare.cs` | Masking, statistics, alerts, log bundles, and the comparison of two enrollments |
| `src/Customers.cs`, `src/IntuneLookup.cs`, `src/DeviceLogs.cs` | Customers, names from Intune, and the logs a device uploaded |
| `src/ExpectedApps.cs`, `src/ExpectedChoice.cs`, `src/DeviceApps.cs`, `src/AppPlace.cs`, `src/ExpectedIntune.cs`, `src/Ui.Expected.cs` | Expected apps: the merge into a session, the choice of source, the Graph read of the apps assigned to a device, and the settings and refresh in the window |
| `src/Report.cs`, `src/ReportFleet.cs` | HTML report, fleet report, CSV and the zip bundle |
| `src/Preflight.cs`, `src/PreflightGraph.cs`, `src/Ui.Preflight.cs` | The pre-flight check: the evaluation, the Graph reads and the page |
| `src/WallModel.cs`, `src/AgentUpdate.cs`, `src/Readiness.cs`, `src/Restarts.cs`, `src/Downloads.cs`, `src/Reference.cs`, `src/DataExport.cs`, `src/CustomerSetup*.cs` | Wall view, agent updates, check before enrollment, restarts, downloads, the reference and ready to ship report, the Power BI export and New customer with links |
| `src/CustomerCode.cs`, `src/CustomerInstall.cs`, `src/CustomerScript.cs`, `src/AddCustomer.cs`, `src/AddCustomerGroups.cs` | The customer code, `/customer`, the platform script for a code, Hosted storage, Add customer and its group search |
| `src/Welcome.cs`, `src/DeviceSides.cs`, `src/AppUpdate.cs` | The welcome and Getting started, the two sides of Devices, and updates from GitHub |
| `src/Demo.cs` | The two demos, written as real log lines and registry values |
| `src/Ui.*.cs` | The window, the phase rail, the progress list, the Gantt tab, the device lists, statistics, compare, customers, the compact view and the themes |
| `tests/` | Log parsing and tailing, every parser, the tracker, findings, save and load, and both demos end to end |
| `agent/` | The platform script that installs the agent with a customer code, the one with links for existing setups, and `New-TrackViceCustomer.ps1` |
| `art/` | The icon, drawn in the same style as the other Vice icons |
| `release.ps1`, `bump.ps1`, `bump.sh`, `sums.sh`, `winget/` | Release tooling, see [RELEASE.md](RELEASE.md) |

