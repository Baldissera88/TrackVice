# Testing TrackVice on a real device

For the newest TrackVice. A test that needs a certain version says so.

This checklist compares what it shows with the logs themselves during real deployments. Note anything it misses or gets wrong, together with the log lines around it, so the parsers can be fixed.

Everything TrackVice does is read-only.

## Before you start

1. Copy `TrackVice.exe` to a folder only administrators can change, or install `TrackVice.msi`. For OOBE and task sequences, put the portable exe on a USB stick or a share.
2. Have LogVice at hand to compare with the raw logs.
3. Start TrackVice as administrator.

## 1. An idle device

- [ ] The window opens without an error.
- [ ] With nothing deploying, it says so, and the Session tab lists the logs and keys it read.
- [ ] Watch is on, and the status bar says when it last read the device.
- [ ] Open > History to read: 7 days shows older SCCM application installs, if the device had any.

## 2. Autopilot

Reset a device and run a user-driven Autopilot deployment with an ESP. Press Shift+F10 at the ESP and start TrackVice from USB.

- [ ] The Autopilot profile, tenant, join type and ESP time limit are right, compared with the Intune portal.
- [ ] Device preparation, device setup and account setup show the apps and policies the ESP waits for.
- [ ] Win32 apps have their names, not only IDs.
- [ ] App states match the ESP screen.
- [ ] Downloads show progress where the IME logs it.
- [ ] Let one app fail. It shows as failed with its exit code from AppWorkload.log or IntuneManagementExtension.log.
- [ ] Let one app run past the ESP time limit. **ESP time limit** names it.
- [ ] Compact view stays on top over the ESP screen and keeps updating.

Export the ESP tracking key for comparison:

```powershell
reg export HKLM\SOFTWARE\Microsoft\Windows\Autopilot\EnrollmentStatusTracking esp.reg
```

## 3. Apps after the ESP

- [ ] A Win32 app assigned after enrollment shows under Apps, in Device, after the ESP or User, after the ESP. An available app shows under Available in Company Portal and is not counted as waiting.
- [ ] The ESP step Apps in device setup and account setup says which app it waits for.
- [ ] On a device whose time zone changes during the deployment (an en-US image moved to another region), the Started time in the header matches when the deployment started, not hours before.
- [ ] A retried install counts its attempts.

## 4. SCCM application install

Deploy a required application, or install an available one from Software Center.

- [ ] The application shows up under Applications, with the deployment type name, then the application name once WMI is read.
- [ ] Its state goes waiting → downloading or installing → done, at about the times in AppEnforce.log.
- [ ] The command line and the installer exit code match AppEnforce.log.
- [ ] Its content shows under Content downloads, matching CAS.log.
- [ ] Deploy an app with a wrong detection rule. It fails with **Not detected after install** and the installer's exit code.
- [ ] Deploy an app that exits 1603. It fails, and the finding explains 1603.
- [ ] Open in LogVice opens AppEnforce.log.

## 5. SCCM task sequence

Run an OSD task sequence. Start TrackVice with F8 once full Windows runs, or in Windows PE if the boot image has WinPE-NetFx.

- [ ] The task sequence name shows in the header.
- [ ] Steps run in the order of smsts.log, with their exit codes.
- [ ] Steps in Windows PE and in full Windows land in their own phases.
- [ ] Skipped steps show as skipped.
- [ ] Nothing is counted twice when smsts.log moves between folders.
- [ ] A failing step makes **Task sequence failed** and points at the step.
- [ ] Software updates installed by the task sequence show under Software updates, with restart needed where it applies.
- [ ] A step that rolls smsts.log over (a long task sequence, or one with many restarts): no step is missing and none is counted twice.

## 6. Saving and sharing

- [ ] Save the session, open it on another PC: same items, states and findings.
- [ ] Collect the zip, unpack it, and open the folder: the items come back from the logs alone.
- [ ] The HTML report opens in a browser in light and dark mode, with the summary, findings, time line, details per phase and events.
- [ ] Print the report, or print it to PDF: the print layout is readable on paper, without dark backgrounds.
- [ ] `TrackVice.exe /report report.html /title "CONTOSO-PC01 after the upgrade"` writes a report with that title and returns 2 when something failed.

## 7. Other devices: Autopilot in Intune

- [ ] Devices > Intune / cloud > Autopilot in Intune > Sign in opens the browser, and signing in works (see 32). If consent is needed, note the message. **Sign in with a code instead** gives a code, and signing in at microsoft.com/devicelogin works.
- [ ] The list matches Devices > Monitor > Windows Autopilot deployments in the Intune admin center: devices, states and start times.
- [ ] Start an Autopilot deployment. It shows as In progress, and how long after the device it changes.
- [ ] Watch one device: device setup and account setup states and durations match the report.
- [ ] Apps and policies are listed with the right status. Note whether "the ESP waits for" matches the ESP profile's blocking apps.
- [ ] A failed deployment shows the failure text from Intune.
- [ ] A deployment Intune has said nothing about for 45 minutes shows Not known, with the time of the last news, and its clocks stop.
- [ ] Reinstall a VM during a deployment: the old record shows Replaced by a newer deployment once the new one is in the list.
- [ ] After more than an hour of watching it still updates (the sign-in is renewed).

## 8. Other devices: task sequences in SCCM

- [ ] Devices > SCCM / on-premises > Task sequences in SCCM connects with only the SMS Provider name, and finds the site code.
- [ ] The list matches Monitoring > Deployments for the task sequence. Check the Started time against the console: a shift of whole hours means the time zone handling is wrong.
- [ ] Watch a running task sequence: steps appear in order under their groups, a little after they finish on the device.
- [ ] Note the exact status message names for a completed, failed and skipped step, and for the task sequence ending. TrackVice reads the state from these names.
- [ ] A group whose condition is false: note the name and the ID of the message the group sends, and whether ActionName or GroupName holds the name of the group. Its steps should be hidden as skipped, not shown as **Not reported**.
- [ ] A task sequence with a **Run Task Sequence** step: note the type of that step in the task sequence, and the Step numbers and GroupName of the child's steps. While the child runs, the step that runs it says **Probably now**, and no step after it is taken for done.
- [ ] Scroll up in a long task sequence while it runs, and pick a row: neither the list nor the choice moves when the next step reports.
- [ ] A failed step shows its exit code and its output in the evidence.
- [ ] A device that starts from PXE as an unknown computer shows up, and under which name.

## 9. The agent

Use a test subscription, a test tenant and a test device or virtual machine. [docs/AGENT.md](AGENT.md) has the setup.

**Hosted storage** (only on a PC that has it)

- [ ] On a PC that never set it up, Hosted storage is not shown in Settings, the menus, Get started or Set up a customer.
- [ ] On a PC that has it, **Settings > Agents and updates** shows it, with **Set up again**.
- [ ] Sign in to Azure, pick a subscription, and set up a new account. Before anything is made, TrackVice shows what it will make and asks. The Azure portal then has the account (StorageV2, Standard_LRS, HTTPS only, TLS 1.2, no anonymous access) and the private container `trackvice-agent`.
- [ ] `trackvice-agent` has `agent/latest.json` and `agent/TrackVice-<version>.exe` of the running version. Settings shows the account, when the links expire and the version for the devices.
- [ ] Set up again with **Existing account**: the account keeps its settings, and nothing is put there again.
- [ ] `HKCU\Software\TrackVice` holds no account key or link in plain text.
- [ ] **Remove** asks first, forgets the setup on this PC, and leaves the account in Azure as it was.

**Add customer, in Hosted storage**

- [ ] **Devices > Demos > Add customer** goes through Customer, Sign in and Create with made-up data.
- [ ] **Customers > Add customer**: enter a name such as Contoso and an alert link. A link that does not start with `https://` is refused.
- [ ] Sign in to the test tenant. Before Create, nothing is in Azure or Intune.
- [ ] Create: the container `tv-contoso` is in Hosted storage, private. The group **TrackVice - Autopilot devices** is dynamic with the ZTDId rule. The platform script **TrackVice agent** runs in system context, 64-bit, without a signature check, and is assigned to the group.
- [ ] The result page copies the customer code and the script. No file is written until **Save the script (holds the code)** is chosen; then **Open** opens the saved file. Its only filled line is `$Customer`.
- [ ] Add a second customer in the same tenant: the group is used as it is, and TrackVice asks before it replaces the script's content. No keeps the content.
- [ ] Add a customer with **Skip: I add the script to Intune myself**: Intune is not changed, and the result page says so.
- [ ] An account without consent for `Group.ReadWrite.All`: the storage, code and script are made, and the result page says what was not done in Intune.
- [ ] **Devices with the TrackVice agent** connects to the new customer without a link to paste.

**Add customer, customer storage**

- [ ] Choose **Customer storage**. Step 2 asks for the Azure sign-in, subscription and account as well.
- [ ] Create: the customer's account has the containers `trackvice` and `trackvice-agent` and the lifecycle rule `trackvice-cleanup`. Hosted storage has no new container.
- [ ] The device of that customer uploads to the customer's `trackvice`, and downloads TrackVice from your `trackvice-agent`.

**The one-line script on a new Autopilot device**

- [ ] `TrackVice.exe /agent-install /customer "<code>"` as administrator on a test PC returns at once, the task TrackVice Agent runs as SYSTEM, and the PC shows in the list within a minute.
- [ ] `C:\Program Files\TrackVice Agent\agent.log` says it started, uploaded and that self-update is on.
- [ ] `HKLM\SOFTWARE\TrackVice\Agent` has the upload link, the alert link, the update signature, the update link and the customer name. A standard user cannot read it.
- [ ] `/agent-remove` stops the running agent and removes the task, the key and the folder (TrackVice.exe after a restart).
- [ ] An update to a version that cannot start (blocked by AppLocker) is put back within 3 minutes, and `update-failed.txt` names it.
- [ ] On an ARM64 device the agent is in `C:\Program Files\TrackVice Agent` and its key in `HKLM\SOFTWARE\TrackVice\Agent`.
- [ ] The task's permissions (`schtasks /Query /TN "TrackVice Agent" /XML`) have the SecurityDescriptor; standard users cannot change the task or the folder.
- [ ] As a standard user, `schtasks /Run /TN "TrackVice Agent"` and `schtasks /End /TN "TrackVice Agent"` are refused. The same on a device where 3.1.1 updated itself to this version: `agent.log` says users can now only read the task, and the agent goes on running.
- [ ] A Win32 app with `/agent-install /customer-file <name>.customer` installs the agent, and `tv1:` is not in the Intune Management Extension logs.
- [ ] On a test device, as a standard user, look for `tv1:` in the event log Microsoft-Windows-PowerShell/Operational after the platform script ran, and note the result: it has not been confirmed on a device.
- [ ] Reset an Autopilot device of the test tenant. The script runs during device setup, and the device shows in the list. Note when, compared with the ESP, and whether device preparation is in the session.
- [ ] The script's output in Intune, or `IntuneManagementExtension.log`, says the TrackVice version and that the agent is installed.
- [ ] After a restart the device continues as the same row in the list. Watching it shows the same items as TrackVice run on it.
- [ ] A device enrolled long ago that is in the group: the script says "Not a new enrollment" and installs nothing.
- [ ] Put a cut code in `$Customer`, and a link: the script stops with "could not be read" and "not a TrackVice customer code".
- [ ] Run Update the agents from another Windows user with a new update signature, then run the script: it says `agent/latest.json` is not signed with the update signature in the customer code. Run Update the agents again from your own Windows user afterwards.

**A new version**

- [ ] Start a newer TrackVice. The status bar says it is not in Hosted storage for the devices, with **Update the agents**. Nothing is put there before the click.
- [ ] Click **Update the agents**: `agent/latest.json` names the new version, and the status bar line goes away. **Settings > Agents and updates** shows the new version for the devices.
- [ ] An installed agent takes the new version after a restart, or within 6 hours, and stays the same row in the list.
- [ ] A new device gets the new version directly from the script.
- [ ] An older TrackVice does not offer Update the agents.

**Customer code…**

- [ ] **Settings > Customers**: the customer made with Add customer has **Customer code…**, and one made otherwise has not.
- [ ] The code is masked, and **Copy** copies the whole code.
- [ ] Change the alert link and save: the code changes, and the saved script has the new code.
- [ ] Sign in and **Update the script in Intune**: it asks first, the platform script **TrackVice agent** has the new content, and its assignment is kept.
- [ ] A device that runs the new script sends its alerts to the new link.

## 10. Scripts, Office, MSI apps and policies

- [ ] Every platform script assigned to the device is under Platform scripts, with the right result. A failed one shows its error text.
- [ ] Microsoft 365 Apps shows as installing while it installs and done after, with the right products.
- [ ] With Expected apps from Intune: the Microsoft 365 Apps app of Intune and the Office install on the device are one item, named as Intune names it. When everything else is done, the deployment is Done, not "Waiting for the next item".
- [ ] MSI line-of-business apps show with their product name once installed.
- [ ] Policies lists the policy areas, and the settings under one area match the profile in Intune.
- [ ] What the ESP waits for matches the ESP profile: blocking apps, certificates, Wi-Fi.
- [ ] Account setup after the user signs in: note anything missing compared with the ESP screen.

### Before release: confirm the Store and MSIX registry layout (3.0.5)

The agent reads `HKLM\SOFTWARE\Microsoft\EnterpriseModernAppManagement` for Store and MSIX apps the MDM installs. Microsoft documents the CSP but not this key, so its layout is not confirmed. Daniel runs this once on a test device, **while a Store or MSIX app installs**:

- [ ] Assign a Microsoft Store app (or an MSIX line-of-business app) to the test user, and start the sync on the device.
- [ ] While it installs (before it finishes), run as administrator: `reg export "HKLM\SOFTWARE\Microsoft\EnterpriseModernAppManagement" C:\tv\modern.reg /y`. Run it again when the app is installed, to `C:\tv\modern-after.reg`.
- [ ] Look for a key `...\AppInstallation\<name>_<13 characters>` with a `Status` value, under a SID or `Device` or `User`. Send both files. If the keys are somewhere else, the agent finds nothing (it never fails), and the reader is changed from the files.
- [ ] With the 3.0.5 agent on that device: the app shows in the session with its state, and under Device setup or Account setup as the target says.

To collect the same data for a parser fix, run this on the device as administrator and send the zip:

```cmd
md C:\tv
xcopy C:\ProgramData\Microsoft\IntuneManagementExtension\Logs C:\tv\IME\ /e /y
reg export "HKLM\SOFTWARE\Microsoft\Windows\Autopilot\EnrollmentStatusTracking" C:\tv\esp.reg /y
reg export "HKLM\SOFTWARE\Microsoft\IntuneManagementExtension" C:\tv\ime.reg /y
reg export "HKLM\SOFTWARE\Microsoft\EnterpriseDesktopAppManagement" C:\tv\msi.reg /y
reg export "HKLM\SOFTWARE\Microsoft\EnterpriseModernAppManagement" C:\tv\modern.reg /y
reg export "HKLM\SOFTWARE\Microsoft\OfficeCSP" C:\tv\office.reg /y
wevtutil epl Microsoft-Windows-DeviceManagement-Enterprise-Diagnostics-Provider/Admin C:\tv\mdm-admin.evtx
powershell Compress-Archive C:\tv\* C:\tv.zip
```

TrackVice opens the unpacked folder directly.

## 11. Gantt

- [ ] The Gantt tab shows one bar per item, under its phase, at the times in the progress list.
- [ ] A running item's bar grows while you watch.
- [ ] **Policies** adds and removes the Policies phase.
- [ ] **Only what took time** hides items shorter than a second, but not running ones.
- [ ] Clicking a bar selects the item in the progress list.
- [ ] Scrolling with the mouse wheel and dragging the scroll bar keep the time axis on top.

## 12. Findings that explain

- [ ] A failed Win32 app with 1603 or 1618: the finding says what the code means and what to do.
- [ ] A platform script that fails, set to run in 32-bit PowerShell, with a 64-bit only command such as `Get-WindowsCapability`: the finding has the error text and says to run it in the 64-bit host.
- [ ] An ESP with a short time limit, such as 15 minutes, and a slow app: **near the ESP time limit** shows before the limit passes, with the minutes left.
- [ ] An app that asks for a restart while others wait in the same phase: after 5 minutes, **Waiting for a restart** names it.
- [ ] Three apps in one phase that fail with the same code, for example with the network cut: one finding about the common cause, before the items.

## 13. Autopilot events, device preparation and pre-provisioning

- [ ] Device preparation lists the items the events give: TPM attestation (self-deploying or pre-provisioning), device enrollment by Autopilot, MDM enrollment.
- [ ] The timeline has the Autopilot milestones in plain words, such as the profile download.
- [ ] Hybrid Entra join: offline domain join, the domain controller check and hybrid Entra join show in Device preparation. With the connector stopped, the **Hybrid join** finding names it.
- [ ] Account setup: the user's apps and policies show under account setup after the user signs in.
- [ ] Pre-provisioning: after the technician phase, reseal and leave the device off for more than 10 minutes. The time it was off does not count in the duration, and gives no **No progress** finding. The Session tab says when the technician phase finished and when the user phase started.
- [ ] Autopilot device preparation (v2): the Session tab says it is probably in use, and its apps and scripts show.

## 14. Remediations and Names from Intune

- [ ] Assign a remediation. It shows under Remediations, with its result and exit codes, matching the Intune portal.
- [ ] **Devices > Names from Intune** with each lookup on its own: script, app and remediation names replace the IDs, and the sign-in asks only for the permissions ticked.
- [ ] Configuration profiles of this device: every profile and its state match the device's Device configuration page in Intune.
- [ ] Turn off consent for one permission: that lookup fails with a clear message, and the others still apply.

## 15. Customers

- [ ] **Settings > Customers**: add two customers with a tenant, an upload location and an SCCM site each.
- [ ] Each device list has the customer selector, and switching connects to that customer's tenant, location or site.
- [ ] A Graph sign-in for one tenant is not used for another customer.
- [ ] Export without the storage links: the file has no links. Export with them, import on another PC: the customers come back and connect.
- [ ] `HKCU\Software\TrackVice` does not hold a storage link in plain text.
- [ ] **Clean up devices** on a test customer: pick two test devices by **Name like**, check the counts, type the customer name, delete. Only those devices' blobs are gone in the storage account; other devices and history records stay.
- [ ] **Hide from the dashboard** on one device: it is gone from Overview, Devices, Reports and the customer counts. **Hidden devices > Show again** brings it back.

## 16. Statistics and Compare

- [ ] **Devices > Statistics for devices with the agent** with a few uploaded enrollments: the counts match the list, and the times match the sessions.
- [ ] Each period (24 h, 7 d, 30 d, 90 d) changes the counts as expected.
- [ ] A failed app shows its fail rate out of the devices where it finished.
- [ ] **Export CSV** opens in Excel with the same rows.
- [ ] Double-clicking an enrollment watches it.
- [ ] **Devices > Compare with another enrollment > A device with the agent**: two enrollments of the same profile, one with a failed app. The failed app and clearly slower items are listed, and the last events of both sides show.
- [ ] **A saved session file** works the same, and **Export** writes a CSV.
- [ ] `TrackVice.exe /fleet-report fleet.html /upload "<viewer link>" /hours 168` writes a report and returns 2 when an enrollment had failed items.

## 17. The agent: alerts, masking and logs

- [ ] Make the Teams workflow as in [docs/AGENT.md](AGENT.md#alerts-in-teams). `/agent /alert "<link>" /alert-test` posts a test card.
- [ ] A link that does not start with `https://` is refused with a clear message.
- [ ] With an alert link in the customer code, or `$Alert` in a script with links, a failed app gives one card in the channel, with the device, the deployment and what to do. A restart of the device does not send it again.
- [ ] When the deployment is finished and nothing runs for 30 minutes, a finished card arrives.
- [ ] Give an app an install command with `/password=Secret123` or a script that prints `token=...`: the uploaded session shows `***`. With `/no-mask` it shows the value.
- [ ] After a failure, `logs/<id>.zip` appears in the container. **Vice tools > Logs from the device** downloads and opens it, and **Open in LogVice** opens the device's copy of a log.

## 18. The agent in an SCCM task sequence

Set up the steps as in [docs/AGENT.md](AGENT.md#sccm-task-sequences), on a boot image with WinPE-NetFx.

- [ ] The device shows in the list during Windows PE, under its `MININT-` name.
- [ ] After Setup Windows and ConfigMgr it continues as the same row, now under its new name, and searching for the `MININT-` name finds it.
- [ ] After a Restart Computer step it continues as the same row.
- [ ] Steps from Windows PE and from Windows are all in the session, each once.
- [ ] The agent stops by itself when the task sequence ends, or at once with `/agent-stop`, and the last upload has the end.
- [ ] With a wrong upload link, the step fails, and the task sequence goes on because of Continue on error.
- [ ] `%WINDIR%\Temp\TrackVice\agent.log` says when it started, uploaded and stopped.

## 19. Wall view

- [ ] **Devices > Wall view** opens full screen with a tile for every device that uploaded today. F11 switches full screen, Esc closes it.
- [ ] A device that deploys shows its progress and what runs now, and moves on as it uploads.
- [ ] Turn off the network of a running device: after 5 minutes its tile says it has not uploaded.
- [ ] With more devices than tiles, the page changes every 15 seconds, and the display stays on in full screen.
- [ ] The top line counts running, finished today and failed today, and the average matches the devices.
- [ ] Moving the mouse shows the filters. Running, Failed and Finished today show the right devices, and the search finds a device by name and by profile.
- [ ] A finished device leaves the wall after the time chosen under Finished devices stay. A failed one stays until midnight.
- [ ] Clicking a tile closes the wall and watches that device.
- [ ] `TrackVice.exe --wall` starts in the wall view with the customer in use, and `--wall /upload "<viewer link>"` with that location.

## 20. Agent updates

For a setup with links, as in [docs/AGENT.md](AGENT.md#agent-updates), with a test device or a virtual machine. A setup with a customer code is checked in section 9.

- [ ] **Update the agents > Create signature** shows a fingerprint, and **Copy** copies the public key.
- [ ] Install the agent with `$UpdateKey` and `$UpdateLink`. `agent.log` says "Self-update is on".
- [ ] Run Update the agents with a newer TrackVice.exe. The container has `agent/TrackVice-<version>.exe` and `agent/latest.json`.
- [ ] Restart the device, or wait up to 6 hours: `agent.log` says the version is downloaded and the helper is started, and the agent comes back with the new version as the same row in the list.
- [ ] `C:\Program Files\TrackVice Agent` has `TrackVice.exe.old`, and no `TrackVice-apply.exe` or `update` folder after the next start.
- [ ] Put the same version there again, and an older one (command line): the agent says so and installs nothing.
- [ ] Run Update the agents from another Windows user with a new update signature: `agent.log` says the file is not signed with the update signature of this device, and the agent keeps running.
- [ ] Change one byte of the exe in the container: the agent says the SHA-256 does not match and installs nothing.
- [ ] `TrackVice.exe /publish-agent /to "<link>"` puts it there from the command line and prints the public key.
- [ ] `/agent-install` with a key that is cut short fails with a clear message.

## 21. Check devices before enrollment

- [ ] **Devices > Check devices before enrollment**: sign in, paste three serial numbers, one of them not registered. The unregistered one is a problem, the others show their group tag, profile and ESP as the Intune admin center has them.
- [ ] **From Autopilot** lists the registered devices, and the filter finds one by serial number, model or group tag.
- [ ] Paste a hardware hash CSV: the serial numbers are taken from its serial column.
- [ ] A device whose profile has a name template: the name it gives matches what the device gets.
- [ ] With the groups switch on, an ESP assigned to a device group is chosen over the default. Without it, the check says targeted ESPs could not be resolved, when there are any.
- [ ] Connect to the agent list first: the prediction lists the blocking apps with their typical time, and warns when they come near the ESP time limit.
- [ ] **Export CSV** and **Export HTML** save the same results.

## 22. Restarts and downloads

- [ ] A deployment with a restart: the Restarts phase has one item per restart, with who asked for it, when Windows stopped and when it started again.
- [ ] The Gantt tab has a line at the time of each restart.
- [ ] Turn off a virtual machine without shutting it down: the next start shows an unexpected shutdown.
- [ ] A Win32 app shows its download size, time and speed in the details, matching AppWorkload.log.
- [ ] Throttle the network of a virtual machine and install a large app: **Slow download** names it when it took over 5 minutes at under 5 Mbit/s.
- [ ] Statistics shows the download time and speed of Win32 apps.

## 23. Reference and ready to ship

- [ ] Watch a good enrollment and choose **Devices > Use this enrollment as the reference**. The badge says it matches.
- [ ] Watch another enrollment of the same customer with one app less and one failed: the badge counts the differences, and **Differs from the reference** lists them.
- [ ] While an enrollment still runs, items it has not reached are not missing.
- [ ] **Compare with another enrollment > The reference** shows both side by side.
- [ ] Statistics has a Reference column for each enrollment.
- [ ] **Export > Ready to ship report** prints on one page with the verdict, what was installed, the reference check and the lines to sign.
- [ ] `TrackVice.exe /ship-report ship.html /from session.json` returns 0 for a ready device and 2 for one that is not.
- [ ] **Clear the reference** removes the badge and the finding.

## 24. Power BI

- [ ] Statistics > **Export for Power BI** writes `Enrollments.csv`, `Items.csv`, `Findings.csv` and `README.txt`. Load the folder in Power BI as the README says, and relate the tables on SessionId.
- [ ] `TrackVice.exe /export-data C:\Temp\export /upload "<viewer link>" /hours 168` writes the same files.

## 25. New customer with links

For existing setups. Use a test subscription and a test tenant.

- [ ] **Devices > Demos > New customer** goes through every step with made-up data.
- [ ] **Customers > New customer with links** with a new storage account: the resource group, the account, both containers and the lifecycle rule are in the Azure portal as the guide said.
- [ ] Again with the same customer and the existing account: the account keeps its settings and other lifecycle rules are kept.
- [ ] The five links have the permissions in [docs/AGENT.md](AGENT.md#new-customer-with-links), and the account key is not saved anywhere on the PC.
- [ ] Upload says the download link reads TrackVice.exe. The test alert arrives in Teams.
- [ ] The saved script is a copy of `agent/Install-TrackViceAgent-Links.ps1` with the links, the SHA-256 and `$MaxAgeHours`, and installs the agent on a test device.
- [ ] The Intune part adds the platform script **TrackVice agent**, 64-bit, system context, assigned to the chosen group.
- [ ] After Finish, the customer is in Settings > Customers and **Devices with the TrackVice agent** connects without a new link.
- [ ] `agent/New-TrackViceCustomer.ps1` with the same values makes the same storage, links and script. The links carry `si=` and no `se=`; the four access policies are on the two containers.
- [ ] The same script again on that account changes no policy and gives links that work. With the end of `upload` and `viewer` set to a past date, the old links give 403 within 30 seconds, and the next run makes `upload-2` and `viewer-2`.
- [ ] An account without a role on the subscription gets a message that says what it may not do.

## 26. Welcome and Getting started

Use a Windows user that has not started TrackVice before, or remove `WelcomeSeen` from `HKCU\Software\TrackVice`.

1. Start TrackVice. The welcome page shows the four choices, and nothing is read from Intune or Azure before a click.
2. **Follow this PC** watches this PC. **Open logs or a session** offers both. **Look around** plays the Autopilot demo.
3. **Follow devices from my PC** asks for your own organization or for customers, and Getting started uses the words of the choice.
4. Each step opens its guide. After Hosted storage and Add customer, those steps are ticked. After a test device uploads and the list is opened, the last two are ticked, and the line under the toolbar goes away.
5. **Don't show again**: the next start opens without the welcome. **Help > Welcome** and **Help > Getting started** show them again.
6. At Shift+F10 during the ESP, in a task sequence and as SYSTEM: no welcome, TrackVice follows the device at once.

## 27. Devices: Intune / cloud and SCCM / on-premises

1. The switch at the top of the Devices menu changes the entries to the other side. A restart of TrackVice keeps the side.
2. With nothing set up, Intune / cloud says what it needs and offers **Add customer**, and SCCM / on-premises offers **Enter the SMS Provider**.
3. **SMS Provider connection** saves the server with the customer in use. Switching customers switches the site.
4. **Agent in a task sequence** copies the command with the customer code of the customer in use.
5. **Devices > Demos** has the demos of the side in use and those for both.
6. Statistics with Intune, SCCM and Both: the counts match the enrollments of each kind. A task sequence followed by Autopilot counts under both.
7. `TrackVice.exe /fleet-report fleet.html /upload "<viewer link>" /side sccm` lists only task sequences. `/side x` stops with a message.

## 28. Updates from GitHub

Use a PC where the previous release is installed with the MSI, and a copy of the exe in a folder.

1. **Settings > Updates > Check now** says the newer version, and when it last checked.
2. Right after the next start, the card at the top of Overview says "Checking for updates…", then "<version> is ready" with Update and What's new, and the status bar says "TrackVice <version> is out". It checks again every 6 hours while TrackVice is open.
3. **Install** with the MSI: Windows asks for administrator rights, TrackVice closes, installs and opens again in the new version.
4. **Install** with the copy in a folder: the exe in that folder is replaced and opens again.
5. After the update, the status bar offers Update the agents for the new version in Hosted storage.
6. Set `DisableUpdateCheck` = 1 (DWORD) under `HKLM\SOFTWARE\Policies\TrackVice`: Settings > Updates says it is turned off by your organization, and no connection to `api.github.com` is made.
7. As the agent, at Shift+F10 during the ESP and in a task sequence: no connection to `api.github.com`.
8. The release has `SHA256SUMS.txt`, and its hashes match `Get-FileHash` of the MSI, the exe and the three scripts.
9. Install an update once from a TrackVice that runs as administrator. While it downloads, `C:\Windows\Temp` has a folder `TrackVice-update-<version>-<32 characters>`; a prompt of the same user without administrator rights cannot open it or add a file. TrackVice installs and opens again, and the folder is gone after about 11 minutes, or at the next start as administrator. The same with another installation running, so that it waits.
10. As administrator, get LogVice from TrackVice: it installs, and its folder under `C:\Windows\Temp` is gone afterwards.

## 29. Task sequences in SCCM: one row per run

1. Run the same task sequence deployment twice on one test device. The list has one row for the newest run, with its own Started and Duration, as the console shows them.
2. **Show earlier runs** adds the first run as a row of its own, and the status line counts the runs left out when it is off.
3. Open each run: it shows only the steps of that run.
4. A run that restarts into Windows stays one run.
5. Status messages the device sends after Windows PE show in the run with the time of their step, after a Refresh.

## 30. Add customer: an existing name, the assignment and the script message

1. Add customer with the name of a customer that exists: Next asks first. **Choose another name** goes back to the name with it selected. **Update** goes on.
2. Step 3 offers the three assignments. **Create the group TrackVice - Autopilot devices** is the default.
3. **Assign to a group I choose**: searching a word of a group's name lists security groups, each marked dynamic or assigned. Create assigns the script to that group and makes no group.
4. **Do not assign**: the script is in Intune without an assignment, and no group is made. The result page says to assign it.
5. Put the customer's name in `$Customer` and run the script: it says the value looks like a customer name and where to copy the code.

## 31. TrackVice 2.0.0: Hosted storage, Key Vault, names, downloads and the narrow overview

1. **Hosted storage, the subscription.** Sign in to Azure with an account that has more than one subscription. Pick another subscription: the box, the **ID** line under it, the resource groups and the storage accounts all change to that subscription. **Existing account** lists its accounts, or says "This subscription has no storage accounts." with what Azure answered. Repeat in **Add customer** and **New customer with links**.
2. **Hosted storage, a new account.** With Reader only, **New account** fails with a message that names Contributor or Owner. With Contributor it makes the account.
3. **Key Vault, customers.** On a vault with Azure RBAC, **Sign in**, **Save customers to the vault** needs Key Vault Secrets Officer, **Get customers from the vault** needs Key Vault Secrets User. A secret changed after your last sync asks before it is overwritten. Nothing is deleted in the vault.
4. **Key Vault, my setup.** **Save my setup to the vault** makes `trackvice-setup-storage` and `trackvice-setup-updatekey`. On a second PC (or Windows user), **Get my setup from the vault** gives Hosted storage and the update signature, and Update the agents works there. With User on the first secret only, TrackVice says the update signature is denied and still gets the rest.
5. **Update the agents with another update signature.** Run Update the agents on PC A. On PC B, which has its own update signature, Update the agents says it is signed with another update signature and offers **Get my setup from the vault**.
6. **Names from Intune.** Each switch alone: a script, a remediation, an app and a configuration profile show their name. A switch without its permission fails alone.
7. **Downloads.** With **Allow downloading scripts and app details** off, there is no **Download…** in the right-click menu. Turn it on: a platform script, a remediation and an app can be downloaded after the question, secrets are hidden, and `downloads.log` has one line each, without the content.
8. **The narrow overview.** Make the window 700 pixels wide: Overview and a followed deployment keep all their tiles, which shrink and wrap, and all phases stay visible.

## 32. Browser sign-in (TrackVice 2.3.0)

Use the Autopilot in Intune window (Devices > Intune / cloud) unless a check says another one. Azure is in Set up a customer > Sign in to Azure, and the Key Vault is in Settings > Customers > Key Vault. The changes of this version are in `Settings > Intune / cloud > Sign in with`.

1. **Entra-joined PC with Edge (single sign-on).** Settings > Intune / cloud > Sign in with is **Browser**. Press **Sign in with Microsoft**. Edge opens on login.microsoftonline.com and signs in with the PC's account with one click or none, and shows "Signed in. You can close this tab and go back to TrackVice." The TrackVice window comes to the front, shows the account and lists the deployments. Note whether Edge asked for anything.
2. **Azure and Key Vault.** Do the same for **Sign in to Azure** (the app name is Microsoft Azure PowerShell) and for the Key Vault **Sign in**. Both open the browser and sign in. Signing in to Azure and then to Intune does not ask for a second sign-in when the browser has a session.
3. **Another default browser.** Set Chrome or Firefox as the default browser and sign in. It opens there, asks for the account and password (no single sign-on), and returns to TrackVice. The page the browser shows after the sign-in has no remote content (look at it with the browser's developer tools).
4. **Cancel.** Press **Cancel** while the browser waits: the window goes back to the first screen at once. `netstat -ano | findstr LISTENING` shows no port of TrackVice any more. In a Set up a customer window, closing the window does the same.
5. **Cancelled in the browser.** Close the browser tab on the Microsoft page: nothing comes back, and TrackVice says after 3 minutes that the sign-in was not finished. On the consent page, choose Cancel: TrackVice says the consent was declined or the sign-in was cancelled in the browser.
6. **Time out.** Open the sign-in and do nothing for 3 minutes: TrackVice says it was not finished and offers the code. The listener is closed (see 4).
7. **Use another account.** Press **Use another account** on the first screen and while the browser waits: Microsoft shows the account picker even though the PC could sign in alone. The sign-in that was waiting is replaced, not doubled.
8. **A code instead.** Press **Sign in with a code instead** on the first screen and while the browser waits: a code appears, the page of Microsoft opens, and signing in with the code works. Set **Sign in with** to **A code**: no browser opens at any sign-in, and the code is shown as before.
9. **Browser blocked.** With no default browser (or a policy that blocks it), the sign-in shows a code and says "TrackVice could not start the browser. Signing in with a code instead."
10. **The policy.** Set the string `SignInMethod` to `DeviceCode` under `HKLM\SOFTWARE\Policies\TrackVice` (or import `policy/TrackVice.admx` and `policy/en-US/TrackVice.adml` in Group Policy, or use a custom setting in Intune): Settings > Intune / cloud > Sign in with is fixed on A code and says your organization set it, and no sign-in opens the browser. Set it to `Browser`: it is fixed on Browser. Remove it: the choice is free again. A value that is not `Browser` or `DeviceCode` counts as not set.
11. **An app registration of your own.** Set a Client ID of an app registration that has no redirect URI `http://localhost`: the sign-in times out after 3 minutes (Microsoft shows AADSTS50011 in the browser) and says to add the redirect URI or use a code. Add `http://localhost` under Mobile and desktop applications and sign in again: it works. Settings > Intune / cloud > Make the app registration lists the redirect URI `http://localhost`, and an app it makes signs in in the browser.
12. **Consent.** In a tenant where Microsoft Graph Command Line Tools needs admin consent, the browser shows the request for approval or the consent page, and TrackVice shows the message about asking an administrator.
13. **A tenant that blocks the device code flow.** A Conditional Access policy that blocks the device code flow: the sign-in in the browser works, and **Sign in with a code instead** fails with the message about Conditional Access (AADSTS53003 or similar). With the policy `SignInMethod` = `Browser`, users meet no code.
14. **MFA.** An account that needs multifactor authentication: finish it in the browser. TrackVice waits and signs in when it is done.
15. **Stay signed in.** After a sign-in in the browser, close TrackVice and start it again: Autopilot in Intune signs in without asking, as it did with a code. Sign out in Settings removes it.
16. **Other clouds.** A Key Vault in Azure Government (`.vault.usgovcloudapi.net`) shows a code, as before.

## 33. The MDM pack (TrackVice 2.6.0)

Use a device with the agent of this version, a test policy that fails on purpose (such as `Update/ActiveHoursStart` set to 25 in a custom OMA-URI profile), and your PC with LogVice 2.0 or later.

1. **Sent by itself.** When the finding **MDM errors in the event log** appears in the session, `agent.log` says "MDM errors found" and, about a minute later, "MDM pack uploaded". `logs/<id>-mdm.zip` is in the container, with `mdm-admin.evtx`, `mdm-operational.evtx`, `mdm-pack-notes.txt` and `trackvice-paths.txt`, and `policyvice-snapshot.json` only with PolicyVice installed on the device or its download turned on.
2. **The buttons.** On your PC, watch the device and open the finding. The buttons are **Policies in PolicyVice** and **MDM events in LogVice**. LogVice opens both event logs at the time of the first error. PolicyVice opens the snapshot and shows the device's name and the failing setting. Before the pack has come, the buttons are **PolicyVice on this PC** and **Collect diagnostics…**, and the text says the pack comes by itself.
3. **Not again for the same errors.** Restart the device: no new pack. Make the policy fail again: a new pack comes 30 minutes after the first at the earliest.
4. **Without PolicyVice, the default.** The pack has the event logs and no snapshot, the device asks github.com for nothing, the notes say that PolicyVice is not installed and its download is not turned on, and on your PC the PolicyVice button says PolicyVice on this PC and the text says why there is no snapshot. Install PolicyVice with its MSI on the device: the next pack has a snapshot made with it. On another device, turn on **Let the agents download PolicyVice from GitHub** in Update the agents: the agent downloads it when the next pack needs it. With `DisableUpdateCheck` = 1 under `HKLM\SOFTWARE\Policies\TrackVice` on the device it does not.
5. **Collect diagnostics.** The zip has the two event logs and the snapshot at the top. The window has **Open in PolicyVice**, which opens the snapshot, and **Open in LogVice** opens the event logs with the text files.
6. **Turned off.** Install the agent with `$MdmPack = $false` in the platform script. `HKLM\SOFTWARE\TrackVice\Agent` has `MdmPack` = `0`, `agent.log` says "The MDM pack is turned off.", no pack is uploaded, Collect diagnostics has no event logs or snapshot, and the text under the finding says the pack is turned off.
7. **Rights.** While a pack is made, `C:\Program Files\TrackVice Agent\diagnostics-tmp` and the folders in it are readable by SYSTEM and administrators only. No PolicyVice process is left running afterwards.

## 34. Phones and tablets (TrackVice 3.1.0)

Needs a test customer with Intune, at least one Android Enterprise device (fully managed, and a work profile), and one iPhone or iPad (ADE, and Company Portal or User Enrollment). One required app that installs, one that fails, one profile with an error. Compare every line with the Intune admin center. The report calls for apps, profiles, the Android enrollment types, the install-state numbers and the error codes were written from Microsoft's documentation and have not been tried on a live tenant, so this is the first test of them.

1. **Off by default.** Set up a customer, Intune sign-in step: the switch **Phones and tablets** is off. Sign in with it off: the sign-in asks for no apps or configuration permission. Turn it on for another customer: the sign-in asks for them, "What your account can do" has a line for them and the role, and the Done step says "Phones and tablets: on".
2. **An existing customer.** Open Mobile (Ctrl+7, or Devices > Phones and tablets in Intune in the classic layout) for a customer signed in without the switch: the page says the permissions are missing, with **Sign in again** and **Copy message to admin**. Sign in again: one new consent page (or "Needs admin approval" when the tenant needs an administrator, then **Copy message to admin**, approval and Retry). Windows pages still work before and after.
3. **No role.** With an account that has no Intune role: the page says Intune refused, with **Copy request**.
4. **The list.** Every Android and iOS/iPadOS device of the customer is there, and the counts of the chips add up. iPads are listed (check whether Intune reports them as iOS or iPadOS). The platform, OS version, model, user, owner and enrollment type match Intune. Check each enrollment type: Android fully managed, dedicated, corporate work profile, personal work profile, Apple ADE, Company Portal, User Enrollment. Note any shown as Unknown.
5. **The groups.** A phone with a failed app or error profile or not compliant is in Needs attention. A phone enrolled less than 24 hours ago, or with a pending app, is in Waiting. A phone with no check-in for 7 days is in Not checked in. The line under each phone says why.
6. **One phone: apps.** Choose the phone with the failed app: the app is first, with its state and code. Compare the install state of every app with Intune (Managed apps on the device). **Verify the report endpoints:** the apps report, the install-state numbers and the error codes. If a part shows "not read", note the status code and the line, and compare with the Network tab of the admin center for the same blade.
7. **One phone: profiles and compliance.** The failed profile names the setting to blame. Compare with Device configuration and Device compliance in Intune. Check a Settings catalog profile: it may be missing from the list, which is a known gap.
8. **Error codes.** A code that is explained says what it means in plain words, and is right. A code that is not certain shows as the code with "see Intune".
9. **Throttling.** Open many phones quickly or press Refresh often: when Microsoft Graph asks to wait, what is shown stays and the page says when it reads again. No error dialog.
10. **Memory only.** Sign out, or switch customer: the phones are gone from the page. Look in `%LOCALAPPDATA%\TrackVice` and `HKCU\Software\TrackVice`: no phone name, serial number or ID, only layout choices. Nothing about phones is in a saved session, the live view or a report.
11. **Copy details.** For one phone: the clipboard has its facts and no secret.
12. **Layouts and themes.** The same in the new layout and the classic dialog, Vice and Light, comfortable and compact rows, 125 % scale and a 900 pixel wide window. Row size follows Watch until you choose one for Mobile.
13. **No agent update.** Windows devices keep working with the old agent.
14. **The update wait.** Start an update while another installation runs (for example start an MSI): the update window says "Waiting for another installation to finish...", and installs when it is done, or says "Another installation kept Windows Installer busy for 10 minutes" and TrackVice starts again.

## What to send back

For anything wrong: a screenshot, the session (Save > Collect the session and its logs in a zip), and which log line TrackVice should have read differently.
