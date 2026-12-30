# Changelog

## TrackVice 3.1.6

30 December 2026.

TrackVice 3.1.6 makes TrackVice ready for more customers: the agent asks GitHub for nothing by itself, a run is called what it really was, and Microsoft's errors come with the next step.

**Before you update**

- **PolicyVice snapshots.** The agent no longer downloads PolicyVice from GitHub unless you turn it on. The MDM pack still sends Windows' MDM event logs, but has a PolicyVice snapshot only where PolicyVice 2.1.0 or later is installed on the device. To get the download back: **Update the agents > Let the agents download PolicyVice from GitHub**, or `$PolicyViceDownload = $true` in the script.
- **The install script.** The new script installs no agent older than 3.1.6. Run **Update the agents** first, then replace the script in Intune.
- **Overview and other customers' servers.** Overview reads a file share or an SCCM site only for the customer in use and for customers you opened since TrackVice started. The others show their kept list and "Not read", with **Read now**. Storage in Azure is read for every customer, as before.
- **File shares.** **Check my setup** now counts the uploads on a customer's file share that are older than 30 days and says how many there are. It deletes nothing: checking reads only. **Delete old uploads…** on that line deletes them after you confirm; the question names the customer, the share, how many uploads and how old the oldest is. It cannot be undone, so copy what you want to keep first.
- **Key Vault.** The vault sign-in now always uses Microsoft Graph Command Line Tools. If yours was kept with a customer's own app registration, sign in to the vault once more.

**Security**

- LogVice and PolicyVice are checked with the release key too, once a TrackVice has one. This build has none yet: Settings > Updates and **Security check of this PC** say "checksum only".
- **Copy message to admin** says what the approval covers. An app that is not one of Microsoft's two sign-in apps is named by its client ID, and TrackVice warns before it copies the message.
- The Key Vault section says who can read what. **Save my setup to the vault** lists what it writes and asks first. An account that may read some customers only gets those.
- More secrets are masked: a password after a space, `DOMAIN\user:password`, SCEP challenges, ConfigMgr policy secrets and domain join blobs. `agent.log` is masked too.
- When something else changed or removed a file the agent uploaded, the agent writes it again and the session shows **Storage warning**.
- A new customers file needs a password of at least 12 characters. Older files open as before.

**Following a deployment**

- A task sequence that succeeded is **Done**, also when a step with Continue on error failed. That step says "Failed, went on" and has its own finding.
- One percent and one count for a device on every page, and one success rate: of the runs that ended.
- A task sequence the agent reads shows the step and the time, and no percent, time left or bar until its total is known. The live view page does the same.
- A task sequence read from smsts.log (the agent, or This PC) no longer says "Deployment finished" between two steps or during a restart. It says "Waiting for the next step" with the step that ended last, and the lists show the device as deploying. It is finished when the log says the task sequence ended, or when no step has run for 30 minutes. In that gap the agent no longer counts the device as idle, so it sends no "finished" message and does not start the count to its own removal there.
- New findings when a device does not get into Autopilot or Intune: no profile, not registered, no valid MDM, a refused enrollment, a hybrid join that does not register. Most show with Follow this PC or a folder of logs, because the agent comes through Intune.
- **No progress** waits for twice the usual time of an item, and 45 minutes for steps that are known to be slow.
- The time of a finished deployment stops at its end, and one without news for a day is "Not finished" in the reports.
- Status messages of a site in another language than English give steps.
- In a small window, **What to do** comes before the facts in the details of Watch.

**Sign-in and Intune**

- Sign-in errors say what to do: over 30 of Microsoft's codes have a sentence of their own, and any other is shown with its code. **Copy diagnostics** in Autopilot in Intune has Microsoft's answer for an administrator.
- Autopilot in Intune uses the kept sign-in, so it does not ask again after a restart. A sign-in you cancel leaves the old one in use.
- A long Autopilot list is read whole every 10 minutes, the newest page in between, with **Load more** after 50 pages.
- TrackVice keeps the wait Microsoft Graph asks for, up to a day, and says until when. **Refresh** and **Refresh this** ask sooner.
- A refusal names the permission and the role that are missing. After you activate a role in PIM, **Read again** gets a new access token.
- In Mobile, the keys read only the phone you stop on.

**Setting up and customers**

- The first page also has **Sign in and see your Autopilot devices** and **Look around (demo)**.
- **Sign in again** asks which account to use. **Set up another customer** starts without the sign-ins of the last one.
- **Add the agent** signs in to the customer's own tenant, and stops before anything is made when you signed in to another one.
- **Manage customers** has fewer buttons on a row: the rest is under **More**. A card says **Not finished** when no way for the devices to get the agent is set up.
- Get started counts a customer with a file share, Intune only or Status through Intune as set up.

**Staying running**

- The agent comes back within 15 minutes when it ended unexpectedly, and installing or removing the MSI no longer stops it. `agent.log` says why it ended.
- A clock that is set during setup no longer removes the agent too early.
- Overview reads all customers side by side. One that does not answer in 20 seconds says "Not reached" with the time it was last seen, and no longer holds up the others.
- The wall keeps the display on in full screen, and shows more devices than fit a page at a time.
- Errors of the window are kept in `errors.log` on this PC, with links, IDs and the names TrackVice knows taken out. The file is not sent.

**Documentation**

- New short pages for an approval: a security summary, a data protection sheet, requirements, support, and how to remove TrackVice. Three pages in Danish.
- The pages say exactly what the agent sends, what an administrator approves, and what to do when a link gets out.
- The license says that you may adapt the scripts in `agent/` for your own use.

## TrackVice 3.1.5

22 December 2026.

TrackVice 3.1.5 is easier to start with: it says what you need before you need it, treats a customer that is only read from Intune as fine, and spots two customers that are probably one. No new agent is needed.

**Easier to start**

- **Set up a customer** says what you need before you need it ("You need" under the chosen way), and **Copy request to the customer** copies one request: the consent link, the Intune role, the Azure role and the PowerShell lines.
- **Copy message to admin** is there from the start of a Microsoft sign-in (Set up a customer, Autopilot in Intune, Mobile, Azure), and after a sign-in that did not work it shows once.
- A role on an existing resource group is enough for customer storage: TrackVice puts the account in that group and makes no group.
- Storage: one sentence says what will be made, and **Change…** opens the settings.
- The customer name is filled in with the name of the tenant you signed in to.
- The last page shows how long it has waited for the first device and what is normal, and has **Copy test command**.
- File share: **Check now** tells whether this PC can write to the share, and says that this does not check the devices.
- Devices step: a PC that cannot reach the SCCM site gets **Save the package files…** and the whole way by hand on the page.
- **Set up a customer** grows to show a long step, never beyond the screen.
- Plainer words in Set up a customer and Update the agents. The sign-in texts no longer promise a code when the browser asks for none.
- **Own web server** is only on a PC with Hosted storage, and **Advanced** on the first page only where it holds something that is nowhere else.

**Customers**

- A customer read from Intune only is no longer shown as a problem: its card says "Read from Intune. Nothing is installed.", All good, with **Add the agent**, which asks before it takes the place of another customer's unfinished setup.
- With Status through Intune it reads "Read from Intune, with the remediation TrackVice status. No program is installed.". With only an SCCM server, Check my setup says "Read from the SCCM site. No agent is installed."
- The tiles **Data kept** and **Live view** show a dash without storage.
- Adding a customer whose tenant, file share or SCCM server a customer in the list already has: TrackVice says so ("This is Northwind's tenant.") with **Use Northwind** or **Make a separate one**. Set up a customer offers to use the "Default" that was made when SCCM was connected first.
- Two customers that are probably one get a quiet line on the Customers page, in Manage customers and in Check my setup, with **Merge…** when nothing collides. Two that differ stay two.
- The merge window lists exactly what is joined and says which kept sign-in is signed out on this PC when both have one. It keeps a backup of the list first, and does nothing when one of the two was changed meanwhile or Windows does not save the list.
- After an update a bar says when the devices of customers with their own storage still get the older agent, with **Update…** and **Later**. Update the agents never runs by itself, and a storage that cannot be read is left out.

**New names**

Plainer names for a few things. Nothing that is stored changes, and Ctrl+K still finds each of them by its old words.

- **Publish agent update** (also **Publish…** and **Publish**) is now **Update the agents**; on the bar and in Check my setup the button is **Update…**. Update the agents puts the new TrackVice in the customer's storage or share; the devices fetch it from there. After it ran it says "TrackVice 3.1.5 is there for the devices".
- **Update key** is now **Update signature**: made on this PC, it signs the TrackVice versions the devices accept.
- **Another link or folder** in Update the agents is now **Another place**.
- **Add the agent to a task sequence** and **Task sequence agent…** were two names for one window. It is **Agent in a task sequence…** everywhere, and **Update the package** inside it keeps its name.
- **Add by hand** in Manage customers is now **Add without the guide**.
- So that nothing else is taken for Update the agents: the link for an older task sequence package on a customer's card says **Update the package**, and the live view check says **Update the page**.

**Task sequences (Watch)**

- The Compact window tells the same story as the main window: step N of M, the step that runs with "Now" or "Probably now", and its time.
- The classic list hides skipped steps behind "N skipped steps hidden · Show skipped", as the new layout does. Failed and "Not reported" steps stay.
- A step the agent sees running says "Now" in the classic list and its details, and a group with nothing to count never says "0/0".
- In the classic layout an application that a step installed stands under that step, and the details of a "Not reported" step say what is known.
- An empty Devices page says the next step.

**Documentation**

- The README, the quick start and the agent guide start with the fastest first look (sign in and read from Intune, nothing installed) and with what a new PC offers.

## TrackVice 3.1.4

22 December 2026.

TrackVice 3.1.4 shows a task sequence in its own order, reads a phone part by part, and puts the task sequence package where you can find it. No new agent is needed.

**Watch: a task sequence in its own order**

- In the new layout, a task sequence is one list in its own order: a group per task sequence group, each whole, with nested groups indented under their name. There is no "Still running" group for a task sequence. Autopilot deployments look as before.
- In the new layout, finished groups are folded with a summary ("8 done, 2 skipped · 5 min"), the group with the step that runs is open, later groups are folded ("4 to go"). Your own choices are kept.
- The step that runs is marked, in both layouts. Read through the site it says **Probably now**, because the site only hears of a step when it has ended. Read by the agent from smsts.log it says **Now** in the new layout, and what the step does in the classic one. In the new layout the list follows it, only until you pick a row or scroll away, and never scrolls back by itself.
- In the new layout the head says "Step 19 of 43 · Dynamically Apply Drivers", counted without skipped steps. In both layouts the tab, the phase strip, the group headers and the status bar count the same steps. "Whole task sequence" is no longer a row.
- In the new layout, skipped and switched-off steps are hidden behind one line per group, with **Show skipped**; the choice is remembered. Only steps known to be skipped are hidden. A step the run went past without a status message stays as "Not reported", and a failed step is never hidden.
- A finished step shows how long it took. Through the site that is counted from the end of the step before it, so it includes a restart.
- In the new layout, the phase strip of a task sequence is its top groups, gives room to long names and cuts with an ellipsis, and the header no longer cuts "This PC".
- Beside a "Run Task Sequence" step, a step of the child no longer takes the place of a later step with the same name.
- The classic layout keeps its list by phase, with skipped steps as rows. It no longer has the "Whole task sequence" row, says Probably now in the list and in the details, and shows the step times. A session that is only a task sequence has a **Steps** tile and a Progress tab that count as the status bar does, the step that probably runs is counted as In progress, and Failed counts the failed steps. A group header says "1 of 6 done, 1 skipped", and a phase that has not started shows no time. A step that has not reported says how it stands instead of "Last heard of".

**Mobile: only the phone you open, part by part**

- Nothing is read ahead when the page opens or on Refresh, and no phone is opened for you. Only the phone you open is read.
- A phone shows part by part: its facts at once, then compliance, profiles and apps as each answer comes. A part on its way says "Reading…".
- When Microsoft Graph asks to wait for one part, the others are shown. That part says when it reads again, is read once by itself at that time, and after that waits for **Refresh this**. A wait of five minutes or more is left to you.
- A wait on the Settings catalog report holds only that report: it is asked for by itself, after the rest, and the next phone you open is read at once.
- The phone you opened last goes first.
- Phones that have not checked in for more than 30 days are in **Not checked in**, also when Intune lists them as not compliant: a phone that is switched off cannot become compliant. Needs attention shows the phone seen last first.
- A section never says "none assigned" while one of its reads is missing.
- **Copy diagnostics** says how long each request took, whether it went in a batch, and when it was sent.
- One short line under the chips, with the full account as a tooltip. The buttons under a phone's details are no longer cut off, and a list older than five minutes says how old it is.

**Customers and the task sequence package**

- In the new layout, **More** on a customer card has **Task sequence agent…**, which opens for that customer without switching to it, and **Publish agent update…** and **Live view…**.
- A card says when that customer's task sequence package holds an older TrackVice, with **Update**. The window says the same at its top, and after the update what happens next.
- Opened for a customer that is not in use, the window uses that customer's own SCCM server and source folder, never those of the customer in use.
- Ctrl+K finds "Update the SCCM package" and "Add the agent to a task sequence".
- The new Overview has **Back to classic**.

## TrackVice 3.1.3

22 December 2026.

TrackVice 3.1.3 says what to do when a customer's sign-in rules end the sign-in. No new agent is needed.

- **Mobile has Sign in again when the sign-in has expired.** Some customers have a Conditional Access rule that asks for a new sign-in at set times (AADSTS70043). The page only offered "Read again", which could not help. Phones that were already read stay on the page, and **Refresh** becomes **Sign in again**.
- **An expired sign-in is said in one short sentence**, with Microsoft's code, and not once for each kind of name in the status bar. TrackVice asks Microsoft again only every 5 minutes with a sign-in that has ended.
- **The customer button no longer covers the time range** at the top when the customer has a long name.

## TrackVice 3.1.2

21 December 2026.

TrackVice 3.1.2 makes TrackVice safer and more stable, and Mobile says more exactly what it knows.

**Publish the agent once.** Everything on your PC works right away. Devices get the corrections of the agent (marked "agent" below) after **Publish agent update**. Older agents go on working.

**Mobile**

- The apps of a phone are read from the entry of that phone, also for phones without a user, and the profiles report asks for the phone with the columns that the report uses. An error or a conflict in a profile no longer shows as "Not applicable".
- A phone in Healthy has the green mark only when its apps, profiles and compliance were all read and are fine. A grey ring means "compliant, not opened yet", a question mark "partly read" and a dash "no compliance result". The group says how many there are.
- Details older than 10 minutes no longer decide the group. The details say when they were read, and Refresh reads the open phone too.
- When Microsoft Graph asks to wait, TrackVice makes one new attempt after the wait. Before, an open phone could keep the page busy the whole time.
- One failed refresh no longer empties the list. The phones stay, a line says what failed, and TrackVice tries again after a minute.
- An Android phone with a personally owned work profile was shown as "Device admin". It says "Personal work profile" now.
- An app that was removed as asked is no longer shown as missing.
- **Copy diagnostics** takes out the phone's name, user and serial number, also when they are in Graph's own words.

**Lists and keyboard**

- Mobile and Watch show lists of any length. Before, Windows cut them off after a few hundred rows.
- Watch and Customers no longer jump when they refresh. The chosen row stays chosen in Devices, the device list and Findings, and if the device is gone, nothing is chosen.
- Every search field shows its hint text.
- The details of a phone can be opened, folded and scrolled with the keyboard, and a screen reader reads the lists and the details.
- Small windows and high scaling keep room for the details. Text on a chosen row is easier to read.

**Sign-in and customers**

- A kept Intune sign-in is used only for the customer and the tenant it was made for. Renaming a customer moves its sign-in, customer code, links and names, and a new customer never gets what an earlier one with the same name left.
- For a customer without a tenant, the browser asks which account to use. TrackVice asks before it takes another tenant than before.
- Sign out ends reads that still run, so the sign-in is not kept again. Sign out everywhere also signs out of the Key Vault and deletes the names read from Intune.
- **Copy message to admin** has a new link that asks for approval only.
- A busy sign-in service is no longer shown as an expired sign-in, and a stray answer in the browser no longer ends a sign-in.
- Customers files with a password are harder to guess, and take a few seconds to make or open. Older files still open.
- Copied links and customer codes stay out of the Windows clipboard history.

**Stability**

- Notes, pinned and hidden devices, the deployment history and storage links are no longer lost when a file is locked or cannot be decrypted for a moment. Two TrackVice windows keep each other's changes.
- Opening an SCCM device while the site is away no longer freezes the window.
- This PC no longer shows events from months ago (agent).
- ConfigMgr app states are no longer lost after a slow answer, and show when the client is installed after TrackVice started (agent).
- A folder of logs opens even if one subfolder cannot be read. Saving over an old file keeps the old one if the save fails.
- An upload that is not a real session is refused much faster.

**Security and privacy**

- When TrackVice runs as administrator, updates and the LogVice and PolicyVice downloads use a new folder that only administrators can write to.
- Users of a device can read the agent's scheduled task but no longer start it, and the temporary folder for the log zip is private (agent).
- The device lists of Overview are deleted after 7 days, with their customer, and with Forget a device.
- The live view page is checked by its content when you make a link and in Check my setup. A page that TrackVice does not know is a warning.
- New-TrackViceCustomer.ps1 makes links that can be stopped, as TrackVice does.
- [PRIVACY.md](docs/PRIVACY.md) and [SECURITY.md](SECURITY.md) list everything that is kept on the PC, and say where a customer code can be read on a device.

## TrackVice 3.1.1

21 December 2026.

TrackVice 3.1.1 makes Mobile gentler on Microsoft Graph, reads the apps of a phone from the endpoint Microsoft documents for it, and says plainly what each read did.

**Gentler on Graph**

- Only the phone you open is read at once, and what was read is kept. The read ahead is at most 10 phones (it was 25), only phones in Needs attention or Waiting, strictly one after the other with at least one second between them. It ends at the first wait Graph asks for, and the wait is kept.
- One phone is now one request to Graph instead of several: compliance, configuration profiles, the report of Settings catalog profiles and the apps go in one `$batch`. Setting details are read for at most 3 policies (it was 8), in one more batch, and only for policies that are not fine. App names are read once per sign-in and kept.
- When Graph asks to wait while a phone is read, the details say when ("Reading again at 14:05"), TrackVice waits that time (up to two minutes) and reads the phone again once, then shows the result. A longer wait is shown, not waited for. Nothing more is sent for the apps while Graph asks to wait.

**Apps of a phone**

- The primary read is now `users/{id}/mobileAppIntentAndStates`, the list that Microsoft documents for the apps of a user's devices, with the delegated permission `DeviceManagementConfiguration.Read.All` or `DeviceManagementManagedDevices.Read.All`. The entries of this phone are picked by `managedDeviceIdentifier`. The reports `retrieveDeviceAppInstallationStatusReport` and `getDeviceInstallStatusReport`, then the old single read, are fallbacks, tried only when the list failed and Graph did not ask to wait.
- The likely reason for the failed app read in 3.1.0: the report was the only real read, and Microsoft's examples for it filter by app (`ApplicationId` is required for reports based on an app), not by device. The single read took the device id for the id of the entry, which Microsoft does not document. Which endpoint your tenant answers is shown in the diagnostics.
- A required-and-available app is now counted as required.

**Diagnostics**

- Under the lists, every read of the phone that did not come back fine is told in plain words: the endpoint (ids replaced by `{id}`), the HTTP status, the Graph error code and its message. A 403 names the permission and the Intune role that is missing, a 429 the time it reads again, a 400 or 404 says the endpoint was refused or not found.
- **Copy diagnostics** puts every read of that phone on the clipboard, with no phone name, user name, id or token.

**Needs attention**

- The count was right: it counts phones that Intune lists as not compliant (or in conflict or error), and phones with a failed required app or a profile in error. A phone that was only read from the list counts for its compliance state alone. The page now says so in one quiet line under the chips, and each group says how many phones are there for which reason ("214 not compliant, 12 with a failed app"). Many phones that are not compliant at once often come from the Intune setting "Mark devices with no compliance policy assigned as", and the line says where to look.

## TrackVice 3.1.0

20 December 2026.

TrackVice 3.1.0 "Mobile" shows the phones and tablets of a customer, read from Intune.

**No new agent is needed.** Nothing is installed on phones and tablets, and the Windows agent did not change.

Parts that cannot be read are shown as "not read" and never as fine. Error codes that are not certain are shown as the code with "see Intune".

**The Mobile page**

- New page **Mobile** (Ctrl+7) in the new layout, and **Devices > Phones and tablets in Intune...** in the classic layout. It is the same control in both. It shows Android and iOS/iPadOS devices that are enrolled in Intune.
- It only reads. Nothing is installed on a phone, nothing is changed in Intune, and nothing about phones is saved or uploaded: what was read stays in memory until you sign out, switch customer or close TrackVice.
- Phones and tablets are grouped as Needs attention, Waiting, Not checked in and Healthy, with a count and a filter chip on each group and one short line that says why. A search finds a phone by name, user, serial number or model. Rows are comfortable (two lines) or compact (one line). The page follows the customer filter and ignores the time range, because status has no period.
- Choose a phone to see its enrolment, last check-in and compliance, and its apps, configuration profiles and compliance policies with the failed ones first. A failed profile names the setting to blame. **Copy details** puts that one phone's facts on the clipboard; it holds no secret.
- It is status, not live progress: a phone reports to Intune every few hours, so every value says when it was read.
- TrackVice reads the list first, then the details of up to 25 phones that wait or need attention, at low priority. When Microsoft Graph asks to wait, the phones already read stay on screen and the page says when it reads again.
- A phone that was only read from the list is judged on compliance, last check-in and enrolment age, and says that apps and profiles were not looked at. Explained error codes are in plain words only when the meaning is certain.
- Only layout choices are kept (row size, open groups, folded top), never a name or an ID.

**What it needs**

- Two more read permissions in Microsoft Graph, besides the one for devices: apps (`DeviceManagementApps.Read.All`) and configuration (`DeviceManagementConfiguration.Read.All`). There is no write permission.
- **Existing customers see a new consent once**, the first time Mobile is opened. Windows features keep working with the old consent, and nothing is asked until Mobile is used. In a tenant where users may consent, the user sees one more consent page. In a tenant that needs an administrator, the browser shows "Needs admin approval": an admin can approve it, and **Copy message to admin** (from 3.0.6) puts the request on the clipboard, now naming the phone permissions. Press Retry when it is approved.
- When the sign-in lacks the permissions, Mobile says so and offers **Sign in again** and **Copy message to admin**. When Intune refuses to show devices, it offers **Copy request** for an Intune role such as Read Only Operator.
- Set up a customer: the Intune sign-in step has a new switch, **Phones and tablets**, off by default. On, that sign-in also asks for the extra read permissions, "What your account can do" checks them and the Intune role, and the Done step says so.

**Updates**

- Before it installs, the update window waits while another installation is running (it says "Waiting for another installation to finish..."), checks every 2 seconds and waits up to 10 minutes. If Windows Installer still answers that it is busy, it waits and tries again up to 3 more times, at least 30 seconds apart. After that it says "Another installation kept Windows Installer busy for 10 minutes" and TrackVice starts again; select Update to try again. Close stops the update. The installer file stays open and checked during the wait, so the file that was checked is the file that is installed. An update to this version is still run by the older TrackVice, which does not wait: select Update again if it says another installation is running.
- The update check says why it failed (no internet, a proxy that asks for a sign-in, a connection that was not trusted, GitHub did not answer in time, or the status GitHub gave), and Settings > Updates shows the exact status with "Last tried".
- The update check uses far fewer calls to GitHub. It asks whether the release changed since the last answer, which is not counted against GitHub's limit, and checks only when asked or every 6 hours. When GitHub asks TrackVice to wait (60 calls an hour for each public address), TrackVice keeps the last answer, waits for the time given, and meanwhile reads the release page of github.com. Check now always tries.
- Overview: the version is a small chip after the title, and a slim bar shows only when a new version is ready (as in the other Vice tools). Settings > Updates has a Version row.

**Demo and screenshots**

- `--demo mobile` shows 142 made-up Contoso phones and tablets, in the new layout (`--layout new --page mobile --demo mobile`) and the classic one (`--remote mobile`). It turns the page on for that run. `--pick`, `--rows`, `--groups`, `--top`, `--details` and `--select signin|consent|norole|empty|error|loading|throttled` set what it shows.

## TrackVice 3.0.6

18 December 2026.

TrackVice 3.0.6 makes it easier to get a customer's tenant to approve the sign-in.

**No new agent is needed.** The agent did not change.

**When the tenant asks for an administrator's approval**

- Some tenants do not let users sign in with Microsoft Graph Command Line Tools until an administrator has approved it once. The browser then shows "Needs admin approval" and never sends the sign-in back, so TrackVice waited for 3 minutes and said "Could not sign in".
- The sign-in step has a new button, **Copy message to admin**. It is there while the browser waits, and on the failure card next to Retry. It puts a ready message on the clipboard: what the app is, who can approve it, a link that shows "Consent on behalf of your organization", and the permissions asked for. Send it by mail or chat, and press Retry when it is approved.
- The text after a timeout now says that an administrator may have to approve the app, and what to do.
- The message also says that an administrator who does not hold the role all the time can activate it with PIM first, and gives the PowerShell line (`Connect-MgGraph -TenantId ... -Scopes ...`) as the other way to approve.
- The message holds the tenant and the permission names, and nothing secret.

## TrackVice 3.0.5

17 December 2026.

TrackVice 3.0.5 puts apps where they belong and reads the apps assigned to a device from the device itself.

**This release has a new agent: publish the agent once (Publish)**, in the status bar or under Settings > Agents and updates, so the devices send their app list. Agent 3.0.5 keeps the list of apps assigned to the device and its user. Older agents keep working: TrackVice then asks Microsoft Graph for the expected apps, as before.

**Apps where they belong**

- Apps assigned to the device are listed under Device setup, and apps assigned to the user under Account setup, in both layouts. An app that installed after the setup ended stays in its group with a small "after setup" tag.
- Apps that are only available in Company Portal have their own folded group, "Available", and are never counted as missing.
- The ESP step is called "Apps (ESP)", and the phase for apps with no known target is called "Other apps".

**Assigned apps read from the device**

- The device's own app list is the main source of expected apps: the Intune Management Extension list, and the MSI and Store app state the agent reads from the MDM registry. Graph is used only before the device knows its apps, and for names.
- A Graph "wait" or rate limit no longer changes what is expected.
- Apps from earlier deployments are only a hint: they are never missing and never hold a phase open.

**One rule for a finished deployment**

- A finished deployment never shows "Still running", and no longer says "Taking longer than usual".
- A required app that was not seen goes to "Not on the device", and the phase shows done with "1 not seen". The details give the likely reasons (only available, a requirement rule not met, installs later, not assigned anymore) and Open in Intune.
- In Findings it is an Info item, not a warning.

**Demo and screenshots**

- New demo: `--demo apps` ends finished, with device and user apps, an "after setup" app, an Available app and an app that is not on the device.

**Known difference**

- The live view keeps the phases of the Enrollment Status Page, so its phase words can differ from the Watch page.

## TrackVice 3.0.4

17 December 2026.

TrackVice 3.0.4 makes the Watch page easier to read, in both layouts. The head says what is running, what has not finished is first, and every group opens and folds. No agent update is needed.

**A head that says what runs**

- The head names the phase that is running, with "N failed: …" when items failed and "waiting for: …" for what is still open. It no longer says "Apps" while the Account setup step "Apps" is the one running, and the head and the phase cards agree.

**Groups that open and fold**

- A "Still running" group is first, with failed items on top. Finished phases fold to one line, for example "Device preparation, 2 of 2 done, 56 s".
- Every group opens and folds with a click on its header or with the keys. Expand all and Collapse all do it for every group. TrackVice remembers it for each device.
- The phase strip is one row. Click a phase to go to its group and open it.

**Rows you can make smaller**

- Comfortable and Compact rows, in both layouts. Compact rows are one line, so about twice as many fit. The switch is above the list and in Settings > Appearance, "Row size on Watch".
- "finished: success" is no longer repeated next to Done. Anything other than plain success still says its words.
- Long text is cut with "…" and not clipped.

**More room for the list**

- The top of the page (head and phase strip) folds into one line with the percent, the phase, the time left and the buttons. TrackVice remembers it.
- The details panel shows the facts: started, ended, took, type, phase, source, ID, exit code and tries. It folds to the side. Copy details includes the facts.
- Refresh no longer moves the selection or the keyboard cursor.
- Screenshots: new flags --rows, --groups, --top and --details.

## TrackVice 3.0.3

17 December 2026.

TrackVice 3.0.3 shows the installed version and the update state at the top of Overview, in both layouts. The update check runs every time TrackVice opens. No agent update is needed.

**Version and updates on the start page**

- Overview, in both layouts, has a card at the top with the installed version, MSI or exe, and its build date, for example "Installed: 3.0.3 (MSI), 16 December 2026".
- The card shows the answer of the update check: "Checking for updates…", "Up to date, checked at 08:41", "3.1.0 is ready" with Update and What's new, "GitHub could not be reached" with Check again, "Update check is off" or "Updates are managed by your organization". Check now is on the card.
- TrackVice checks for updates right after the window opens, also when an earlier check was recent, and then every 6 hours while it is open. Only one check runs at a time.
- Update on the card looks at the release on GitHub again before it installs, so a release whose files were attached later still installs.
- What's new on the card shows the notes of the new version.
- No check in screenshots and demos, as SYSTEM, in Windows PE, during Windows setup or in a task sequence, as before. The policy DisableUpdateCheck turns the check off and the card says so.

## TrackVice 3.0.2

16 December 2026.

TrackVice 3.0.2 makes the first start easier for someone who has not set up a customer before, shows Office once, and adds a way to clean up old test devices. No agent update is needed.

**Easier to start**

- Get started has three rows: Set up a customer, Test with one device, and the optional SCCM task sequence. The count says "0 of 2 done · SCCM is optional", and counts the SCCM row once SCCM is in use. Help has Welcome and Get started, and the classic Devices menu opens the same Get started page.
- Overview: the setup tile says Set up a customer and opens the window at once. Using SCCM is a way in, not counted as missing. An empty Devices list says the next step.
- Set up a customer: Names are folded under Change names, the Customer step button is Save the customer, and the last page always shows Open the device list (on when the first device arrived) and has no Back.
- The Advanced menu of Set up a customer shows "Add customer" and "New customer with links" only on a PC that used them.
- Hosted storage is not shown anywhere on a PC that never set it up: not in the menus, the wizard or Get started. A PC that has it keeps it.
- README starts with what TrackVice is, a picture and three steps. QUICKSTART and TROUBLESHOOTING use the same names as the app, and the Hosted storage steps moved to REFERENCE.

**One Office item**

- Microsoft 365 Apps that Intune lists and the Office install on the device are now one item, named as Intune names the app, in Device setup. No more "Not on the device yet" next to an installed Office.
- With several Office apps assigned, the app whose name says Microsoft 365 or Office takes the Office item.
- App types now come from Intune (Microsoft 365 Apps, Win32, MSI, Store). An app whose type Intune did not give is shown as "App from Intune", not as a Win32 app.
- An expected app that never shows no longer holds the deployment open: with everything else done, the deployment is Done at 100 % with "1 expected app not seen on the device." After the wait it becomes the finding "Not seen on the device", with a note that Intune's report can be hours behind.
- Expected apps that have not shown yet say "Not on the device yet" instead of "Waiting".

**Clean up and hide**

- New Clean up devices on each customer (Customers card More menu, Devices list, Customers window, Ctrl+K): pick devices from a list, by last seen date or by a name with * (for example CONTOSO-*), see what will be deleted with counts, type the customer name, and delete.
- Clean up deletes only what TrackVice made for the devices in the customer's storage (sessions, logs, live view summaries, diagnostics requests), and forgets the devices on this PC. History records stay unless you tick them.
- A device that uploaded in the last hour is left out unless you tick it by hand. If Azure refuses or the link has expired, nothing is deleted and the result says what to do. Each failed step has its own Retry.
- A session that lost its computer name is listed by its file name instead of being missed.
- New Hide from the dashboard: leaves devices out of Overview, Devices, Reports and the customer counts without deleting anything. Hidden devices lists them with Show again.

**Clearer words**

- The Settings section is now "Agents and updates", and the Settings search box says "Search settings".
- Check my setup and Settings name the buttons "Make new links" and "Make new agent links". The customer card button for a Live view link that ends soon is "Live view link...".
- Check the script in Intune (customer code) finds the customer's script the same way as Check my setup: by the saved ID, the chosen name, the customer's name or the old name. Texts name the real script of the customer, not the old fixed name.
- Publish agent update: when the storage of a customer refuses the link, the advice names the storage account and the customer, and points to Get the new links. A problem with a place is shown once, and a place without a link is one line with the steps behind More.
- Collect diagnostics: the main button is right-most with Close to its left, and the text names no agent version. Live view no longer talks about slot A and slot B.
- The demo for Publish and Check my setup uses customer storage.

**Fixes**

- Install in the status bar looks at the release again when you click it, so it installs a release whose files were attached after the first check. It opens the release page only when the files are still missing, and says so.
- Clean up checks the container it deletes in: the customer's container in Hosted storage, trackvice in customer storage.
- The classic hero and the compact strip follow the head card, so a finished deployment does not stay Waiting for an expected app.
- A renamed customer keeps its hidden devices.

## TrackVice 3.0.1

16 December 2026.

TrackVice 3.0.1 fixes what a deployment looked like when Intune and the device disagreed, and stops it from replacing storage links without asking. **Publish the agent update** (Customers > Publish agent update) so devices send the new details. Older agents show what they showed before, and TrackVice still corrects the state it reads from them where it can.

**Installed but still waiting**

- An app that is installed on the device but still reported as installing by Intune shows as "Installed · Intune waiting", with the reason. The agent checks Programs and Features for apps installed by the MDM client (MSI) and for Win32 apps with an MSI product code.
- Microsoft 365 Apps: the agent reads how often the Office CSP has tried, when it tried last, and what Click-to-Run has installed (version, channel, edition). Watch says why Office waits, for example a channel switch that happens with the next Office update, instead of "Installing 100 %" for hours. A known Office setup error shows as failed, and status 0 shows as installed.
- An app that the Intune Management Extension or the MDM client has finished, but the Enrollment Status Page still shows as in progress, shows as done.
- A device that only waits for Intune shows as "Waiting for Intune: Microsoft 365 Apps" in Watch and in Now on Overview while its ESP runs. Its ring counts the installed app, no time left is guessed, and it counts as finished (a success) after.
- An installing item no longer shows "Installing 100 %" for hours or "for 0 s". An item that waits shows how long it has waited.
- A restart whose start of Windows was never logged no longer keeps a deployment in progress for good, and no longer swallows all later time as "device off". Once the device has worked on for 15 minutes after it, the restart shows as Done with a note.
- The watch lists, details, classic pill, live view page and Overview show the same state: chip, sub line, what happened, what to do and the attempts. Older live view pages show the state as before.

**Scripts that ran again**

- A platform script that succeeded once and was later reported as failed with exit code 0 and no error text shows as Done with a note that says what happened and why. It no longer counts as failed or as needing attention, also for agents before 3.0.1.
- "The script failed with exit code 0" is gone. A script that Intune reports as failed while PowerShell exited with 0 says so in plain words and what to check. A script that failed on the signature check says that.
- An error from an earlier run is no longer blamed on the later run.
- A remediation that ran fine on the device and was reported as failed without an error shows as Done with a note.
- The agent reads the script result for the device and for the user separately, the "Fail, the details are" line of the Intune Management Extension, and "The policy needs be run as System". Account names, user folders and e-mail addresses are taken out of these details.

**Storage links (never replaced without asking)**

- Set up a customer, Add customer, Get it from Hosted storage and setting up Hosted storage again no longer replace the links of a storage account that is in use, also when another PC made them. They sign the same links again and say so. Nothing in Azure is changed.
- Make new links is the only way to replace them. It asks first on every PC and says what stops: other PCs with this customer and every device with the current code. You can keep the old links working for 30 days. In Set up a customer the button is behind a warning until the customer is saved.
- After new links, the code, viewer link, publish link and end date are updated on this PC, Intune is marked for an updated script, and you are reminded to save customers to the Key Vault.
- If the links were replaced on another PC, Check my setup says "The links were renewed on another PC at HH:MM". **Get the new links** in Customer code takes the links that are in Azure now and fixes it without replacing them.
- Check my setup no longer says the customer code works from a saved end date alone. It reads the access policies, or says to sign in to the customer's Azure. It names the place: Customer storage <account>, Hosted storage, the file share or your own web server.
- Set up a customer with Hosted storage on a second PC keeps the links of the customer's private space, so devices and other PCs keep working.

**Overview and lost reads**

- Overview no longer says "A first customer" and "Nothing set up yet" for a customer made with Set up a customer. If that customer has no viewer link on this PC, the Setup card says so and has an Edit customer button.
- Overview says which source could not be read and why, for example "Contoso (devices with the agent) could not be read: the viewer link has expired. Edit the customer to renew the viewer link." It also adds a "Not read" tile in Needs attention. When Azure refuses the links (HTTP 403), the line says they were probably renewed on another PC and how to get the new ones. This shows on Watch too.
- Overview keeps the last good device list of each customer on this PC (no links or keys in it). When a read fails, even right after TrackVice starts, those devices still count in Now and Finished, marked "as read 09:12".

**Intune names**

- When Microsoft Graph asks TrackVice to wait (HTTP 429), all reads on the same sign-in wait together, so reading Intune names no longer makes the other reads fail.
- Name reads are spread out and never wait on their own. The part that was skipped, for example configuration profile names, is read again by itself after the wait, and the status line says so: "Configuration profile names will be read again at 09:31."
- The status line no longer shows broken text such as "An error has occurred 0 named here." Texts end with a full stop, and "named here" is only said when some items got a name.
- A name problem no longer hides a sign-in or permission problem in the status line.

**Collect diagnostics**

- Collect diagnostics also saves apps-registry.txt: the Office policy (OfficeCSP), the Office install settings (ClickToRun), the MSI app records (EnterpriseDesktopAppManagement) and the Office update policy. Secrets and e-mail addresses in it are hidden. It needs the 3.0.1 agent; older agents leave it out.

**Fixes**

- Classic layout: long state pills are no longer cut. The details show how long an item waits instead of "0 s" or "100 %", and the line under an item with a reconciled state says it ("finished: success · note", "status 997 · tried 12×") instead of the newest log line.

## TrackVice 3.0.0

15 December 2026.

TrackVice 3.0 has a second layout to try, beside the classic one. The classic layout stays the default and works as it did in 2.9. Nothing changes until you switch. No agent update needs to be published.

**New layout (try it)**

- Try the new UI is at the top right of Overview. Settings > Appearance (layout, start time range, fold the sidebar) and the command palette switch the layout without a restart. Nothing is read again, and the device you watch keeps going.
- The policy **Layout** (Classic or New) fixes the layout for everyone and hides the buttons that switch it. The policy files are ADMX revision 1.1. `--layout new|classic` starts in one layout for one run, and a policy still wins.
- A sidebar with Overview, Watch, Devices, Customers, Reports and Vice tools, and a top bar with Back and Forward, search, a customer filter and one time range (Today, Last 24 hours, 3 days, 7 days, 30 days, 90 days, 12 months). Back and Forward bring back what a page showed.
- The sidebar folds to icons by itself in a window narrower than 1000 pixels. Ctrl+B folds it at every width, and Ctrl+1 to Ctrl+6 go to the pages. These keys work in the new layout only, and the shortcut list shows Ctrl+D for the Devices page there.
- The classic Settings window is unchanged.

**Pages**

- Overview: cards for Deploying now, Finished, Success rate and Median time that follow the time range, with the change against the period before (shown only when that period has complete data). A Now section with a progress ring per deploying device, Needs attention and By customer. The heading says the date, customer, sources and range, when the data was read and what could not be read.
- Watch: a head card with the progress ring, status and Copy for ticket, Share live view, Open in LogVice and Collect diagnostics, then phase cards, an items list grouped by phase and a details panel that says what happened and what to do. Timeline, Gantt, Findings and Session still work in it, and it keeps watching when you open it.
- Devices: every device seen in the time range in one table (Device, State, Customer, Profile or task sequence, Agent, Last seen), with chips for All, Deploying, Failed and Older agent. The search finds a device by name, serial number, user, profile, task sequence, customer or note. For 30 days, 90 days and 12 months the page also reads each customer's device list and says that those rows come from the lists. A device started over after a reset shows once, with its newest deployment. In a narrow window, Last seen and the state label stay and Agent gives way first. If a list cannot be read, the page says why and keeps the last rows.
- Customers: one card per customer with where its data goes, the devices in the range, the agent version, how long data is kept, whether live view is on and the first thing to fix. Customers that need something come first. Each card has one main button (Publish agent update, New links, Open live view or Open share), Check my setup, Keep data and a More menu with Edit, Customer code and Remove. Check all runs Check my setup for every customer, and the results show on the cards. An older agent counts as something to fix only after it missed its update.
- Reports: deployments per day, per customer, per profile, apps that fail and 12 months by month. Numbers older than 7 days come from history records, and the page names a customer that has none. The Export card makes the customer report (PDF), every deployment (CSV), the fleet report (HTML) and Statistics for the range and customer at the top. Statistics and the customer report open on the period of the range when started from Reports.
- Settings: a page in the window with the same subjects, search, Changed list, per-setting Reset and policy locks. It shows "Changed 4" and a "Locked by policy" tag. Esc clears the search, and leaving the page applies what the Settings window applies when it closes. The layout row says when the window changes.
- Overview, Devices, Customers and Reports keep reading while they are shown. Devices and Customers count devices the same way, also for ranges longer than 7 days.

**Lost connection**

- When TrackVice cannot reach customer storage, Microsoft Graph or the SMS Provider, it keeps what it last read and shows "No connection - showing what was read at 10:42" with Retry. Lists, sessions and numbers are no longer emptied.
- It reads again on its own when the network is back, at most once every 10 seconds per place.
- The line shows on Overview, on a watched remote device, on the wall view and on the compact window, in both layouts. In the new layout it follows the page shown, and Retry reads that page again.
- Statistics keeps what it showed, says when it was read and reads again when the network is back.
- A lost connection to a watched device shows the line instead of "Reading failed" in the status bar.
- Sign-in errors, permission errors, a missing container and a deleted storage account keep their own messages. Sign-in problems reach the status line in the new layout too.

**Fixes**

- The top bar and Overview show the same count of devices that need attention.
- The status line follows the page shown.
- Reports keeps Alt+Left and Alt+Right for Back and Forward.
- Customer card labels and buttons fit a 1320 px window, and Reports keeps the chart numbers apart and the short customer table whole in a small window.
- A read problem line on Overview clears after a good read.
- A long line under Success rate on Overview is no longer cut by the ring.
- A screen reader hears the sidebar item under the arrow keys.
- An imported layout setting is used at once, and Reset of the layout row no longer reads the device again.

## TrackVice 2.9.2

14 December 2026.

- Keep data: choose per customer how long its own storage keeps sessions and logs (30, 90, 180 days or 1 year) and Live view summaries (7 or 30 days), in Set up a customer and with Keep data on the customer. Only TrackVice's own lifecycle rules are changed. Customers set up earlier keep 30 and 7 days.
- Check my setup shows how long a customer's data is kept and flags a lifecycle rule that differs from the choice, with a fix.
- The device list has All, to show every device the storage still keeps.
- Editing a customer no longer drops its live view settings, download permission and chosen names.
- History records: agents write one small record of each finished deployment (device, profile, times, result, failed item and error code; no logs or user names), kept 13 months by its own lifecycle rule (trackvice-history). Agents write them only after TrackVice has added that rule and published the history switch (agent/history.json, signed with the update key): Set up a customer, Keep data or Publish agent update does it, and Check my setup has Turn on history. Each task sequence run gets its own record. File shares and your own web server write none. Needs agent 2.9.2: publish the agent update.
- Statistics has 12 months, and the report over many devices has Last 90 days and Last 12 months. Deployments whose sessions are no longer kept come from the history records, each counted once. A period longer than 62 days has a bar per month.
- Remove a customer deletes its history records too.
- Set up a customer no longer fails on a storage account that already has Azure's 100 lifecycle rules; history then stays off, with a warning.

## TrackVice 2.9.1

14 December 2026.

- Devices with the TrackVice agent: the list fits a 1400 px window without scrolling sideways, and a sideways scroll bar in a list follows the theme.
- Devices with the TrackVice agent: platform scripts, remediations and apps that showed only their ID (such as "Platform script bd9d626e") show their name from Intune, when TrackVice already has an Intune sign-in for the customer with the permission. No new sign-in is asked for; without one the ID stays. The ID stays in the item's details.
- TrackVice Live: the page shows the names of platform scripts, remediations and apps instead of their ID, from a small names file (trackvice-web/live/names.json) that only TrackVice writes, never the agents. It is written when you turn on live view, make or renew a link or publish the page, and at most every 3 hours when TrackVice reads names for a device with the agent. It holds only the names of items that agent uploads of the last 7 days named by ID. Turn off and Stop all delete it. The page falls back to the ID when the file is missing or not valid. Device links made before 2.9.1 keep working and show IDs.
- TrackVice Live, all devices: a device under Finished today now opens what it did (its items, times and any error), the same as a device that is still deploying.
- Docs: the Settings > Changed picture text matches the window (Changed is a button beside the search).
- Live view: every PC that publishes for a customer (live view, links, Publish agent update) should be updated to 2.9.1. TrackVice now keeps a newer live view page instead of replacing it with an older one.

## TrackVice 2.9.0

13 December 2026.

- Set up a customer: a sign-in that was cancelled or refused now offers Retry, which starts the same sign-in again. The message keeps all of Microsoft's advice, such as who can give consent, and no longer says "press Retry" when there was no Retry button.
- Set up a customer: an Azure sign-in that went to the wrong tenant is forgotten, so Retry asks for an account again instead of using the same one.
- Set up a customer: an error that asks you to sign in again now also says why, such as which tenant you signed in to.
- Set up a customer: a run that stopped after the customer was saved but before its customer code was kept now gives the same customer its code when it runs again. Before, it asked to replace "other storage" the customer did not have.
- Set up a customer: an Azure conflict that is not a taken name, such as a lock or a resource group that is being deleted, says what to do instead of asking for another name.
- Set up a customer: a storage account with account key access turned off is stopped before links are made that could not work. The message says where to turn it on, and Retry goes on once it is on.
- Set up a customer: when the storage accounts in the customer's subscription cannot be read (for example when Azure is busy), no second storage account is made. Retry reads them again and finds the one that is there.
- Set up a customer: the name of a new storage account is kept as soon as the account is made. A run that fails later and is opened again finds the account, also with a name you typed yourself.
- Set up a customer: if the platform script was added but its assignment failed, Retry assigns it without asking whether to replace a script TrackVice did not add, and adds no second script.
- "Set up a customer is open already" now says what to do next.
- Check my setup no longer says "No device yet" or "no device in 30 days" when the uploads could not be read; those lines now say they were not checked.
- Check my setup no longer says the devices run the published agent when no published version could be read.
- Check my setup finds a customer code whose access policy was removed from the container (Azure refuses its links), instead of showing it as working.
- Check my setup finds a script in Intune that has only exclusions, or whose groups were all deleted, as not assigned. Add Intune fixes it from the line.
- A script assigned only to All users now opens the scripts in Intune, where it can be fixed, instead of the customer code.
- A device with its clock behind no longer looks quiet in Check my setup.
- The live view line no longer counts the .meta files next to uploads as old agents.
- When some lines could not be checked, the headline says so instead of "is set up well".
- New line: the tenant of the Intune sign-in against the customer's tenant. A sign-in to another tenant is shown, with Sign in again, and the Intune lines are not read with it.
- New line: devices that stopped sending in the middle of a deployment (uploads failing or turned off), by name.
- New line: devices whose clock is off against the storage's clock.
- New line: this PC's clock against Azure's. A clock far enough off makes the links TrackVice signs fail; Date and time opens the Windows setting.
- Fix all runs the fixes that need no choice (publish, rename the script, remove user assignments) after one question.
- Check my setup is faster: the storage, the published version, Azure and Intune are read at the same time, and each group is read once.
- Settings: **Changed** beside the search lists every setting that is not at its default, with its value now, the default, and Reset for each one.
- Settings: a changed setting has **Reset** beside its mark, so one setting can go back to its default without resetting the whole page.
- Settings: a setting your organization sets by policy says **Locked**, with the value and the policy name, in its row, in search and in the Changed list. It cannot be changed or reset there.
- Settings > Data and privacy > **Settings file**: Export saves your settings to a file, Import reads them back, such as on another PC. Import shows each change first and checks every value. Customers, sign-ins, keys, Hosted storage and the usage data choice are never in the file.
- Settings that are used when Settings closes (History to read, ConfigMgr client WMI, Event logs) or at the next start (Watch when TrackVice opens) now say so. Everything else is used at once, also after Reset and Import.
- Policy files: the **Refresh** policy (Automatic, Fast or Battery saver) is now in TrackVice.admx and TrackVice.adml. It was read since 2.2.1 but had no template.
- Agent: when the storage asks to wait (HTTP 429 or 503 with Retry-After), the agent waits that long before it tries again, with a small random spread so many devices do not come back at once.
- Agent: an expired or removed upload link (HTTP 403 AuthenticationFailed and the like) no longer makes the agent retry every 30 seconds. It says so in agent.log and checks once an hour.
- Agent: a 403 from a proxy or firewall, a proxy that asks for a sign-in (407), a TLS failure (for example a proxy that inspects TLS) and a full share are each told apart in agent.log, with what to do, and retried every few minutes. They no longer count as network outages.
- Agent: when uploads fail through the system's proxy settings, the agent tries the device's WinHTTP proxy (netsh winhttp), and keeps the one that works.
- Agent: logs that could not go up while the device was offline are kept in a small queue and sent when the storage can be reached again. When the queue is full, the oldest is dropped.
- Agent: alerts wait for the network instead of being given up after a few minutes offline (up to 6 hours, at most 30 waiting).
- Agent: a wait asked as a date is read against the storage's clock, so a device whose clock is off waits the right time.
- Live view: the agent waits as long as the storage asks after HTTP 429 or 503.
- Device list: a device whose clock is off no longer shows "No upload for ..." while it uploads.
- Install scripts: a refused download link (HTTP 401, 403, 404) stops at once with a clear message; Retry-After is followed, up to 5 minutes.
- Agent self-update: when a new version does not start within 3 minutes (for example blocked by AppLocker or App Control for Business), the version the device had is put back and that version is not tried again there. The device shows "Held back" with the reason.
- Removing the agent (when its time is up, or with /agent-remove) now also stops the running agent and deletes its folder in Program Files. TrackVice.exe itself goes at the next restart.
- The uninstall script for offboarding finds the agent also when Intune runs it in 32-bit PowerShell, and waits for the removal to finish.
- The agent's folder and its scheduled task can be changed only by SYSTEM and administrators. Agents installed earlier fix the folder permissions at their next start.
- ARM64: the agent always uses the 64-bit Program Files and registry, so the install script finds it again.
- The install scripts stop with a clear message in PowerShell Constrained Language Mode, in Windows PE, and when AppLocker or App Control for Business blocks TrackVice.exe.
- Two customers' scripts on one device: the second script now says the agent belongs to another place and leaves it, instead of saying "already installed". The warning in Check my setup now says the first script wins.
- Links and share scripts: a device whose agent updated itself and lost its task registers it again instead of failing on the SHA-256 check.
- The agent cannot be installed in Windows PE by mistake; it points to the task sequence agent (/agent /ts).
- Log times stay right when the clocks change for summer or winter time: the hour that happens twice is read in order, and a time in the skipped hour is no longer an hour off.
- A log record cut off by a restart or power loss no longer hides the record after it. Empty (NUL) gaps in a log are skipped.
- A followed log that is rolled over is read correctly: the lines written just before the rollover are read from the renamed copy, and the new log is read from its start.
- Rolled-over copies of a log (with a date in the name, or .lo_) are read oldest first by their names, also when they come from a zip where every file has the same time.
- Intune app states written as numbers in the IME log are read correctly. An app could show as Not applicable when it was applicable.
- Apps removed or not installed because a newer app supersedes them show as Skipped (Replaced by a newer app) instead of Waiting.
- Microsoft Store apps (new) show as Store apps, not as Win32 apps.
- Task sequence: a step that failed with Continue on error is marked so, a group skipped by its condition is shown as skipped, and "Failed to run the last action" is read as a failed step that ends the task sequence.
- Dates from Danish and German devices (day first, also with dots in the time) are read correctly on a PC in another language.
- Large deployments (thousands of items) refresh faster: the overall progress and the time left take a fraction of the time they did, also every second while watching.
- Searching the item list, the timeline and the device lists is faster.
- The demo no longer stutters every second while it runs: the made-up devices it compares with are read once, in the background.
- Settings and dialogs: when a row's buttons leave less than about 200 px for its title and description, the buttons move under the text instead of squeezing it to a few words (for example Customers in a narrow window or at 150 %).
- Dark themes: the scroll bars of multi-line text boxes, the item details, lists and grids, and the drop-down of a combo box are dark in every window, also after you change the theme.
- A selected or hovered row in a table keeps its colour (failed, running, waiting) but is now always readable at 4.5:1 or better, in all six themes. The same goes for the state on the selected line in Ctrl+K.
- Devices menu: the Intune / cloud and SCCM / on-premises switch sits on the menu's colour instead of a light grey box.
- Statistics: in a narrow window or at 125 % and 150 % the buttons, the search and the numbers wrap to a second row instead of running past the edge, and the Name column keeps at least 140 px (the table scrolls sideways) instead of being cut to two letters. Other tables do the same for their main column.
- Keyboard: Ctrl+Tab and Ctrl+Shift+Tab (or Ctrl+PageDown and Ctrl+PageUp) go to the next and previous view of a device (Progress, Timeline, Gantt, Findings, Session) and the tables in Statistics. The views can be reached with Tab and switched with Left, Right, Home and End, with a visible focus ring. Help > Keyboard shortcuts lists them.
- Choices such as Automatic / Fast / Battery saver also take Home and End.
- The Gantt chart is no longer a Tab stop that did nothing with the keyboard; a click still gives it the focus for the mouse wheel.
- Screen readers: switches are read as check boxes with their setting's name and On or Off; tabs, choices, the settings subjects, the theme tiles and the needs in Set up a customer are read as lists of items with which one is selected or ticked. Buttons that show only an icon (Back, Forward, Theme, Settings, Help, closing the wall) are named after their tooltip instead of an icon character. Buttons in a settings row carry the row's title as their description, search boxes are named by their grey hint, and the customer picker, Welcome cards and the header search say what they are.
- Update in Intune and Remove a customer no longer treat a platform script as TrackVice's only because it has the name chosen in Set up a customer; a script without TrackVice's description is shown as not sure and its content is never replaced.
- Resource groups that Set up a customer makes are now tagged createdBy TrackVice. Remove a customer deletes a resource group with a name you chose only when it has that tag, so a group that was there before is never deleted.
- A resource group with a chosen name that 2.8.2 made has no such tag, so Remove keeps it and says to delete it in Azure.
- New troubleshooting page (docs/TROUBLESHOOTING.md): what you see, the usual cause and the fix, for an empty device list, an agent on an old version, 403 on a link, Hosted storage greyed out and more.
- The quick start now starts with the short way from install to the first device.
- Docs: the storage names Set up a customer suggests on a new PC (such as stnorthwindtv01 in rg-trackvice-northwind-weu) are shown, not only the classic ones.
- Docs: corrected menu paths (Settings > Intune / cloud > Intune sign-in, Settings > Data and privacy, Vice tools > Collect diagnostics, Publish agent update) and the keyboard shortcuts (Ctrl+K, Alt+Home, Alt+Left and Right).
- Docs: Your own web server is said to need Hosted storage on the PC, and the device list period (24 h to 30 d) and the Agent column are explained.
- Agents installed by 2.8 or older as a 32-bit process (some ARM64 devices) are found in Program Files (x86) and WOW6432Node again. They move to Program Files on their next start or install, with their upload link, session and settings kept. Update rollback works for them, and removal deletes the old key and folder too.
- An update that starts while the agent removes itself no longer leaves update-failed.txt or agent.log in the folder that is deleted at the next restart.
- /agent-remove asks a running 2.9 agent to make its last upload and remove itself. The device list shows it as "Agent removed", and Check my setup no longer counts it as a device that stopped sending. Older agents are stopped as before.
- Install scripts: an HTTP 404 now says which file is not there (for example agent/latest.json when nothing is published yet) instead of saying the link has expired.
- Install scripts: the one-agent-per-device check also works when the script runs in 32-bit PowerShell, and it finds an agent that 2.8 or older put in Program Files (x86).

## TrackVice 2.8.2

11 December 2026.

- Set up a customer starts every new setup with customer storage (Your organization's storage), also on a PC that still has Hosted storage set up after all customers were removed. Hosted storage is used only when it is picked in that setup; a setup in progress keeps its choice.
- Set up a customer shows a Names card before anything is made: the resource group, storage account and containers on the Storage step, the platform script, Entra group, remediation and SCCM package on the Devices step, and the Key Vault secret on the Customer step. Each name is suggested by the naming style, can be edited, is checked as you type and checked for availability; a taken name offers a free one, and what is there already is reused. The names chosen are the ones made, and a second run finds them again.
- The names chosen in Set up a customer are kept with the customer (also in exports and the Key Vault): a later run, Publish agent update and Check my setup use them, and nothing is made twice.
- A storage account name taken just before it is made: Set up a customer offers a free one and uses the resource group it made.
- A PC with customers only in a Key Vault, or a setup in progress, keeps the classic names.
- Naming: Set up a customer suggests names for what it makes, checked against Azure's rules before anything is created. New installs use Microsoft's Cloud Adoption Framework names, such as rg-trackvice-contoso-weu and stcontosotv01; a PC that already had customers or Hosted storage keeps the names it has always used.
- Settings > Customers > Naming: choose CAF, Classic or Custom, with templates ({customer} {region} {env} {nn}), a prefix and a suffix, and a live preview for a sample customer. Settings search finds it by "naming" and "resource group name".
- Names with Danish letters are written so Azure takes them: Køge becomes koege, Blåbær becomes blaabaer.
- When a storage account name is taken in Azure, the next free one is offered: 02, 03 and on.
- The containers (trackvice, trackvice-agent, trackvice-live, trackvice-web), the vault secrets, the remediation and the task sequence package keep their names, because the agents and TrackVice find them by name.
- Remove a customer: a step that needs a sign-in you have not done yet now says so on the step ("Needs sign-in to Azure (...)", "Needs sign-in to Intune (...)") with a Sign in button right there, and is not run. Next waits until you sign in, or until you choose Continue without these, which unticks those steps. Before, the steps for Hosted storage ran and failed with "Sign in to Azure first", and the Intune steps ended up as steps to do by hand.
- Remove a customer: after a sign-in the plan reads again by itself, keeping the switches you set. Read again is still there.
- Remove a customer and Remove TrackVice from this PC: a step that failed because its sign-in was missing or had expired shows Sign in next to it. Retry what failed then runs it, along with the steps that waited for it, such as forgetting the customer.
- Remove a customer: when a Key Vault is set up, its sign-in is offered on the plan, so the customer's secret can be deleted there instead of only being listed as a step to do by hand. A Configuration Manager server you did not confirm gets a Connect button.
- Remove a customer: when the account key of Hosted storage is not kept on this PC, the Azure sign-in reads it for the removal (it is still not kept), so stopping the links and deleting the container work.
- Remove a customer finds the customer's Entra ID group even after it was renamed: first by the group ID recorded when the customer was set up, then by its recorded name, then by the groups TrackVice's script and remediation are assigned to (only one carrying TrackVice's marks), and last by the name TrackVice - Autopilot devices.
- Remove a customer can now delete a resource group with the CAF names, rg-trackvice-<customer>-<region>, as well as rg-trackvice. It still does so only when the group holds nothing but TrackVice's storage account.
- Remove a customer and Remove TrackVice from this PC check the tenant of the sign-in before each step. If you signed in again with an account in another tenant, Retry refuses the step. A retry on the customer's side is also refused when no tenant is recorded for the customer.
- A step waiting for a sign-in that you unticked stays unticked after you sign in.
- Remove a customer uses the names Set up a customer kept on the customer first: the storage account, the resource group (deleted only when it holds nothing but TrackVice's account), the platform script title and the group ID. When those names are not there, it falls back to looking the items up as before.
- The reference badge beside the title in the main window is no longer cut off by the buttons in a narrow window. It shows "4 differences" while there is room, then only the number, and in the narrowest window a dot on the corner of the TrackVice mark; the buttons fold into More as before. The tooltip always has the full text.
- Recent devices and search: the column headers stay on one line, and the columns share the width by importance. Device, State and Profile or task sequence get their room first; in a narrow window Note, Pinned and Serial number hide before a profile is cut to a few letters. A column you drag to a width keeps it while the window is open.
- A new Agent column in Recent devices and search shows the TrackVice agent version of devices with the agent, with "· older" when this PC publishes a newer one, and sorts by version. In Devices with the TrackVice agent the Version column is now called Agent and shows the same.
- **Pictures show Windows paths.** In the demos and for screenshots (`--demo`, `--shot`), TrackVice shows its own path, `%LOCALAPPDATA%`, the temp folder and other local folders as made-up Windows paths, such as `C:\Program Files\TrackVice\TrackVice.exe`, in Publish agent update, Settings, status lines and notes. Other runs show the real paths as before. The pictures of Publish agent update, its Agent settings and Settings > Downloads are retaken.
- **release-check.sh** stops a release when the version in `src/AssemblyInfo.cs`, `TrackVice.wxs`, the live view contract and the built live page differ, when the top section of `CHANGELOG.md` has no date or items, when a picture in `docs/images/` shows a Linux path (read with tesseract when installed), or when a tracked file has a word from its list. Then it builds and runs the tests.
- **bump.sh** also builds the live view page again with the new page version when Node is installed. docs/RELEASE.md describes merging the work branches, `release-check.sh`, retaking a picture at the same size and the live view check against real Azure.
- **Live view page version.** TrackVice 2.8.1 still called the live view page it publishes 2.8.0 inside the app, while the page itself was 2.8.1. The app now takes the page version from its own version, so the two cannot differ again; `release-check.sh` also compares it with the live view contract.

## TrackVice 2.8.1

11 December 2026.

- **Remove a customer, guided.** **Remove…** on a customer's row in Customers (and Remove customer in its Customer code window) first reads, live, what TrackVice made for the customer and shows each item with a switch. Reading changes nothing.
- **Links stop first.** In Hosted storage the customer's access policies are removed; in customer storage those on `trackvice` and `trackvice-agent`, and live view is turned off as Turn off does it. Every upload, viewer, update, publish and live link stops within 30 seconds.
- **Data only when ticked, and never what is not TrackVice's.** Hosted storage: the customer's container `tv-<customer>` only, never the account. Customer storage: the storage account TrackVice made, shown with its containers and sizes and its createdBy tag, offered only when it holds nothing but TrackVice's containers and no file shares, queues or tables; `rg-trackvice` only when it holds nothing but that account. When something else is there, the page names it and keeps it.
- **Intune:** the platform script TrackVice agent (by its name and the ID this PC saved) with its assignments, the remediation TrackVice status when its script is TrackVice's, and the group TrackVice - Autopilot devices only when TrackVice made it and it is empty or nothing else is assigned to it, with its member count. A group someone else made is never deleted, and nothing is removed in a tenant another customer on this PC also uses.
- **Configuration Manager:** the two steps TrackVice added are removed from each task sequence, with a copy kept first as for Undo, then the package TrackVice agent when no other step uses it. A site that cannot be reached gives the steps to do in the console.
- **This PC** forgets the customer, its code, links, live view links, publish link, kept Intune sign-in, names and reference, last, and only when every step before it worked. The customer's Key Vault secret is deleted only when ticked, since other PCs use the vault.
- **Type the name to confirm.** A summary lists what is deleted in Azure and Intune. Each step then shows its result: one that fails does not stop the others, Retry runs it again, and Copy takes a report with links hidden. Running it twice is safe.
- **Devices:** installed agents stop uploading and remove themselves when their time is up; the window copies a script for Intune that removes them at once with `/agent-remove`.
- **Remove TrackVice from this PC** in Settings > Data and privacy: removes the customers you choose (or none), Hosted storage with the same rules (links first, customer containers when ticked, the account and `rg-trackvice` only when they hold only TrackVice's data), then `HKCU\Software\TrackVice` and `%LOCALAPPDATA%\TrackVice`, after you type TrackVice. Installed with the MSI, **Uninstall after closing** starts Windows Installer's removal once TrackVice has closed.
- **A customer storage account made by an older TrackVice now gets the running version.** When Set up a customer found a storage account that was there, it said TrackVice was published there, but kept whatever `agent/latest.json` it found, so new devices installed the old agent (such as 2.2.0). Now the guide publishes the running TrackVice over an older version, or over this version when its exe is missing, signed with the update key of this PC, and says so in one line on the checklist. A newer version is never replaced. The same goes for Hosted storage found again.
- **Another update key is explained and asked about.** When `agent/latest.json` in the customer's account is signed with another update key, the guide says so and asks before it publishes over it: agents installed with that key then stop updating from there, while new devices with a customer code made on this PC need this PC's key. When the version there is newer than this TrackVice, the question says plainly that it is a downgrade. Hosted storage, which holds every customer's agents, is never replaced this way, from the guide or from Check my setup.
- **A damaged `agent/latest.json`** (unreadable, unsigned, or signed with this PC's key but with wrong fields) is said as damaged, not as another key, and the running version is published in its place.
- **New links** in Customer code (customer storage) also brings `trackvice-agent` up to the running TrackVice, and says so in one line.
- **Check my setup** shows "The devices get TrackVice X; this PC runs Y". When X is older, its exe is missing, `agent/latest.json` is damaged, or (in customer storage) it is signed with another key, **Publish** puts this TrackVice there for that customer at once (asking first for another key); a place this PC cannot write to opens Publish agent update.
- **Two customers on the same devices.** When two customers in one tenant have TrackVice scripts assigned to the same group, a device runs both and uploads wherever the last one ran. Check my setup and the customer's row in Customers now warn, for example "Northwind and Northwind Test both send their agent to the same devices (the group NW Test devices). Remove one script or change its group (TrackVice agent · Northwind or TrackVice agent · Northwind Test).", with a button that opens the platform scripts in Intune. It comes from what this PC recorded when it set up each customer: the group by its ID (from 2.8.1; by name for customers set up before). With a sign-in to that tenant, Check my setup confirms it from both scripts' assignments in Intune, counting exclusions, All devices and All users, and drops it when one script is gone or the two reach different devices.
- **The Intune platform script names its customer.** Set up a customer now adds `TrackVice agent · <customer>`, with a description that names the customer, the storage account and container it uploads to, that it installs the version published there, and which TrackVice made it on which day. No agent version is in the name: the script installs whatever is published. Two customers in one tenant can now be told apart in Intune.
- **Scripts from before are still found**: by the ID this PC saved, by the new name, by a description that names the customer, or by the old name `TrackVice agent`. An old-named script whose file belongs to another customer is left alone, and the new customer gets a script of its own. When the guide finds the customer's own script with the old name it gives it the new name and description only; its content and assignments change only when you say so. Update the script in Intune never replaces the content of a script found by its old name alone, without the customer's file name or description. Check my setup shows **The script has the old name** with **Rename** (name and description only, after a question). Update the script in Intune (Customer code) also gives it the new name and description.
- The warning about two customers on the same devices names both scripts, as Intune has them when you are signed in to that tenant.

## TrackVice 2.8.0

11 December 2026.

- **TrackVice Live: share a web page that follows a device while it deploys.** On a device with the agent, **Share live view…** (next to Collect diagnostics, in the tools menu and in Ctrl+K) makes a link for the user at the PC, a colleague or the service desk. It opens in any browser, with no TrackVice, no sign-in and no app: progress, phases, the app installing now, time left, and what to do when something fails, in plain words (Simple) or with every item and code (Technical). The page updates by itself.
- **Share all devices of a customer.** Customers > **Live view…** makes a link to every device of the customer, for a wall screen or a service desk, with today's numbers. Two such links can be active at once (slot A and slot B), each stopped by itself.
- **Customer storage only.** The page, the summaries and the settings stay in the customer's own storage account, in two new private containers, `trackvice-live` and `trackvice-web`. Nothing goes through a server of ours. For Hosted storage live view is coming later: its entries show greyed out with Coming later.
- **Turn on live view** once per customer: TrackVice signs in to the customer's Azure, makes the containers, the access policies and a lifecycle rule that deletes summaries 7 days after their last change, publishes the page and a signed `agent/live.json`. Turn off removes every live access policy and the page; the containers and the rule stay, so the summaries are gone within 7 days.
- **Agents from 2.8 write a short live summary** of their deployment, after the session upload and never in its way: at most every 15 seconds while something changes, every minute while it runs, every 10 minutes when idle, and a last one when it ends. Agents without `agent/live.json` behave exactly as before and send nothing extra. Older agents show "agent too old" on the page and start once they update themselves; a link made before then works from that moment.
- **Privacy by default.** The summary holds progress, phase and app names, states and error codes. User names are hidden unless you choose first names or full names, device names can be replaced by a code, and longer finding details are off. Log lines, command lines, script output, event text, paths, serial numbers, tenant and device IDs, network details and e-mail addresses are never in it. The agent applies these settings on the device, so a link can never show more.
- **Links end and can be stopped.** A device link ends after 8 hours, 24 hours (the default), 3 days or 7 days; a link to all devices after 1, 7 (the default) or 30 days. Stopping a device link stops all device links of the customer: TrackVice lists the others made on this PC and signs the ones you tick again, with the same ID and end. **Stop all live links…** and **New live upload link…** are there too. Customers > Live view lists the links made on this PC with Copy again and Stop.
- The link is shown masked; Copy link and Copy as message put the whole link on the clipboard. The data part of the link stays after # in the address, which the browser never sends anywhere, and the page talks only to the customer's storage account.
- **Check my setup** has live view lines: the page, `agent/live.json` signed with this PC's update key and when its upload link ends, and how many devices of the last 7 days run an agent older than 2.8. **Check** in Customers > Live view also reads the containers, access policies, the cleanup rule and the storage firewall.
- **Publish agent update** publishes the live view page of each customer with live view on before the agent, when a sign-in to the customer's Azure is at hand; otherwise the page follows with the next link.
- Ctrl+K finds a device by the reference on the live view page, such as `7KQM · 5V6W`: four characters for the device, which stay when it is renamed, and four for the deployment.
- `/agent-check` says whether live view is on, when its settings were published, where the device ID comes from, the last write, whether a newer deployment on the device took over, and how often someone else wrote the device's summary.

## TrackVice 2.7.2

8 December 2026.

- **Hosted storage is coming later for new setups.** The Storage step of Set up a customer shows the Hosted storage card greyed out with **Coming later**: it cannot be chosen, and customer storage is always selected.
- A setup in progress with Hosted storage goes on with customer storage, and says so in one line, unless Hosted storage is set up on this PC.
- Where a new Hosted storage would be set up, it is greyed out with Coming later: the line under Get started's storage step, Customers > Hosted storage… and Add customer…, and the same two under Advanced in Set up a customer. Settings > Hosted storage and agents shows Set up as Coming later. Ctrl+K leaves the Hosted storage settings out, and Overview, the welcome checklist and Publish agent update no longer ask for it.
- **A PC with Hosted storage set up keeps all of it**: Settings, Publish, Check my setup, New links, agent updates, its customers, and a setup in progress with Hosted storage.

## TrackVice 2.7.1

8 December 2026.

- **New names for the two storage choices.** The Storage step of Set up a customer now offers **Customer storage (recommended)**, a storage account in the customer's own Azure for this customer only, and **Hosted storage**, one storage account in your Azure that holds all your customers, each in a private space.
- **Your storage is now Hosted storage** everywhere: Settings > Hosted storage and agents, Customers > Hosted storage…, Get started, the welcome checklist, Check my setup, Publish agent update, messages and the docs. Ctrl+K still finds it when you type "your storage". Saved setups, settings and command-line options are unchanged.
- **Your own organization.** When the customer is your own organization (My own organization on the welcome page, or the Intune sign-in is in the tenant of Hosted storage), the first choice reads **Your organization's storage (recommended)**, the top line reads "Your organization · your organization's storage", and the Storage step names no customer.
- The cost of customer storage is given as usually less than 1 USD or EUR a month.
- **No more months of time off in the header.** A device whose first start paired with a shutdown from long before its deployment, such as the last shutdown of the factory image, showed the months in between as time off ("Overall 1 h 06 min · off 7642 h 27 min") and began its session then. Such a shutdown now counts from the start of Windows, the session starts with the deployment, and time off never starts before the session does. This also fixes sessions that agents 2.6.0 and 2.7.0 uploaded.

## TrackVice 2.7.0

7 December 2026.

- **Set up a customer keeps the data in the customer's own Azure.** The Storage step now starts on **In the customer's own Azure (recommended)**: a storage account in the customer's subscription, for that customer only. The devices' sessions, logs, MDM packs and diagnostics, and the TrackVice versions, `agent/settings.json` and Collect diagnostics requests they read, all stay there. Nothing of the customer's devices goes to your Azure.
- The Storage step signs in to Azure in the customer's tenant, the one of the Intune sign-in (a guest account there works when it has the role), suggests a subscription and shows whether your account may make the storage account, with **Copy request** when a role is missing. It finds the account the customer uses, one named after it, or one it made before in `rg-trackvice`, and otherwise makes `<customer>trackvice` in `rg-trackvice` with the settings of Your storage: private, HTTPS only, TLS 1.2, no anonymous access, uploads deleted after 30 days. It publishes this TrackVice there and signs the links with access policies.
- **Publish agent update** lists the customer's `trackvice-agent` as the place of that customer and publishes to it with the others. Check my setup reads the version published there.
- **Your storage (one account for all customers)** is the second choice, as before. The page says that the data of every customer is then kept in your subscription, so you are their data processor.
- Running the guide again finds the customer's account and keeps its customer code, so the devices keep sending. Customers you set up before are not changed, and a setup started with 2.6.0 goes on with Your storage.
- **Get started** starts with the storage for the devices' data: a storage account in each customer's own Azure, through Set up a customer, with **set up Your storage** under it as the alternative. A customer in its own Azure ticks the storage and publish steps, and Add a customer opens Set up a customer.
- **Check my setup** says until when the customer code of a customer in its own Azure works, from the end kept on this PC when Set up a customer signed its links.
- **New links** (Check my setup, Customer code…) for a customer in its own Azure signs in to the customer's tenant and makes new links in its own storage account, for the uploads and for its agent updates, and keeps their new end. Before, it could not make new links for such a customer.
- The welcome checklist matches Get started: the storage step starts with the customer's own Azure, and the customer step opens Set up a customer.
- **Advanced > Publish** opens Publish agent update when Your storage is not set up.

## TrackVice 2.6.0

7 December 2026.

- **The MDM pack.** When the agent sees MDM errors on a device, it sends the device's MDM event logs (the DeviceManagement Admin and Operational channels, as `.evtx`) and a PolicyVice snapshot of its policies by itself, as `logs/<id>-mdm.zip` beside the session. It goes about a minute after the first errors, and again when there are more, at most every 30 minutes and 12 times in a session. It is at most 16 MB, usually a few hundred KB. The event logs and the snapshot are uploaded as Windows and PolicyVice wrote them, like the cab of Collect diagnostics: they cannot be masked line by line.
- **PolicyVice on the device**: one installed under Program Files is used as it is. Otherwise the agent downloads `PolicyVice.exe` from its GitHub release once, into a folder only SYSTEM and administrators can use, checks it against the release's `SHA256SUMS.txt`, and checks it again before each run. With `DisableUpdateCheck`, or when GitHub cannot be reached, the pack goes without the snapshot and its notes say why.
- **MDM errors on a device with the agent** have the same two buttons as on this PC. **MDM events in LogVice** opens the device's MDM event log at the first error, and **Policies in PolicyVice** opens its snapshot. Until the pack has come the button is Collect diagnostics…, and the text says the pack comes by itself.
- **Collect diagnostics** also brings the MDM event logs and the PolicyVice snapshot, at the top of the zip, and its window has **Open in PolicyVice**.
- **Agents you have now start sending the MDM pack when they update to 2.6.0.** To stop that for all devices of a place, turn **Send the MDM pack** off in **Publish agent update** and press **Save to the places** before or when you publish 2.6.0: agents follow `agent/settings.json`, signed with your update key, within 10 minutes. For the devices that enroll, set `$MdmPack = $false` at the top of the platform script, or give `/no-mdm-pack` with `/agent-install`; the agent keeps it as `MdmPack` = `0` under `HKLM\SOFTWARE\TrackVice\Agent`. Either way Collect diagnostics then leaves the event logs and the snapshot out too.
- A pack without the snapshot, for a reason that can pass, is sent again after 30 minutes, at most 3 times. GitHub's rate limit is named as such. A PolicyVice older than 2.1.0 on the device is passed over for the download.
- The demo device CONTOSO-LT0433 has MDM errors and a pack that has arrived.
- The details of a finding have their margin again when there are buttons under them.
- Messages and docs name the settings page Your storage and agents.
- **License**: TrackVice is now free to use under the Vice Tools License; the source may not be copied, changed or shared without permission. Versions up to 2.5.0 keep the MIT license.

## TrackVice 2.5.0

5 December 2026.

- **Anonymous usage data**, off until you turn it on. TrackVice is made by one person, and this shows how many use it, on which versions and Windows builds, and which features matter most. TrackVice asks once; closing the question is No thanks. Once a day it sends the version, the Windows build, which features were used and how often, how many customers are saved as a range (such as 2-5), the kinds of place they send to (Azure, file share, web server, Intune only), and the type of a crash. Never the name of a customer, device, user, tenant or storage account, an address, a serial number or a line of a log. Only the TrackVice window sends: the agent on a device sends nothing.
- **Settings > Data and privacy > What is sent** shows the exact message, with your random install ID. Turning usage data off deletes the ID and everything counted.
- **Turn off usage data** (`DisableUsageData`), a new policy in the ADMX templates, turns it off for an organisation: TrackVice then counts nothing, sends nothing and does not ask. See [Privacy](docs/PRIVACY.md#anonymous-usage-data).

## TrackVice 2.4.0

3 December 2026.

- **Vice tools at the top**, where LogVice was: one group for LogVice and one for PolicyVice, each with the version on this PC. The LogVice entries are the ones it had.
- **PolicyVice from TrackVice**: Policies on this PC opens PolicyVice with the theme TrackVice has. When PolicyVice is not on the PC, TrackVice asks first, then downloads it from its GitHub release, checks it against the release's SHA256SUMS.txt, and installs it or keeps the exe, the same way it gets LogVice.
- **Tools under a finding**: a finding about MDM errors has MDM events in LogVice and Policies in PolicyVice. A finding about an app or a script has Open in LogVice, which opens that item's log at its line.
- **A device that is not this PC**: PolicyVice reads the PC it runs on, so the button then says PolicyVice on this PC and the text says to run it on the device. For a device with the agent, the finding offers Collect diagnostics, which brings its MDM event log. Opening both for another device in one click is on the roadmap.

## TrackVice 2.3.6

3 December 2026.

- **Publish to your storage**, opened from the note about a new version, was light also on a dark theme. It now has the theme TrackVice has.

## TrackVice 2.3.5

3 December 2026.

- **Customers has its own place at the top**, next to Devices: Set up a customer, Manage customers, Check my setup for the customer in use, Add the agent to a task sequence, Publish agent update, Your storage, and the two ways by hand, Add customer and New customer with links.
- **The Devices menu only follows devices**: Autopilot in Intune, devices with the agent, the checks before enrollment, statistics, the wall view and compare, and on the SCCM side the task sequences and the SMS Provider connection.
- Messages and the guide that pointed to Devices > Set up a customer now point to Customers.

## TrackVice 2.3.4

3 December 2026.

- **Updating shows one window**: TrackVice's own, with the mark, what it is doing and a moving bar in the colours of the theme. The window of Windows Installer and the black console window are gone. Windows still asks for administrator rights. The update to this version still shows the old windows, because the version you have runs it; the one after this is the first that looks new.
- **Scroll bars in the colours of the theme** on Overview, the welcome page and in every window with pages (Settings, Customers, Set up a customer, Check my setup, Update): a slim bar that widens under the mouse and takes the accent colour while dragged. Lists keep the Windows scroll bar.

## TrackVice 2.3.3

2 December 2026.

- **The buttons at the top lay over the title** ("TrackVice erview") after a wide window was made narrow. The bar now shrinks with its buttons and never starts left of the title.
- **After an update that did not change the version**, TrackVice says so at the next start, with the likely cause: a release that holds the files of an older version. Before, Install seemed to work and nothing changed.
- **A long message at the bottom of a window** was cut off after a few lines, and the Close button grew as high as the message. The message now gets up to twice the room, and the buttons keep their height.
- **Customer code** for a customer without a code on this PC says why and what to do.

## TrackVice 2.3.2

2 December 2026.

- **Check my setup** said "Your storage cannot be read: This link is only used to read and write single files" for every customer with Azure storage, also when the storage was fine. It now reads the uploads the same way the device lists do.
- **Check my setup**: Add Intune and Add a task sequence closed the window and did nothing for a customer that has no customer code on this PC. The lines now say so and offer Set up a customer. They also say "not set up from this PC" in place of "No device gets the agent yet", because another PC may have set it up.
- **Set up a customer**: "Waiting for the first device" on the last page could not look in Azure storage for the same reason. It can now.

## TrackVice 2.3.1

2 December 2026.

- **Set up a customer asks one question: How are your devices installed?** Intune / Autopilot, SCCM task sequence, Both, or I do this later. Each choice says what it needs and what happens.
  - **SCCM task sequence is done inside the guide**: connect to the site, make or update the package TrackVice agent, pick the task sequence, see the two steps and the exact command, confirm, and the steps are added. Undo puts the task sequence back. "I add the steps by hand" shows the command when the site cannot be reached.
  - **Both** does Intune first and then the task sequence, each with its own done mark. A guide that was closed in between opens again where it stopped.
  - **A file share customer** starts on SCCM task sequence, gets the line for the network access account in Windows PE, and is never asked for a customer code. Choosing Intune for it warns that the devices must reach the share.
  - Every step names the customer and where its data goes at the top, and says what happens next at the bottom.
  - The last page has one checklist per way and how to test with one device.
- **Customers**: each customer says how its devices are set up, with **Add Intune** and **Add a task sequence** for the way that is missing. They open the guide at that part and make nothing twice. Check my setup has one line per way.
- **Task sequence window**: asks before it connects to a server not confirmed on this PC, and says Nothing secret instead of Customer code for a file share customer.
- The guide does not make the package with its source folder inside the share the devices upload to.
- **Publish agent update and Collect diagnostics**: when the storage refuses the saved link (HTTP 403) and this PC has the key of Your storage, TrackVice signs its own link and goes on. When it cannot, the message says what to do: New agent links, Set up Your storage again, or Networking of the storage account.

## TrackVice 2.3.0

2 December 2026.

- **Sign in with the browser**: every sign-in to Entra ID now opens your default browser on the Microsoft sign-in page, in place of a code. On a PC joined to Entra ID, with Edge, the browser signs in with the PC's own sign-in, so it is often one click and no password or code. It covers Intune and Graph (Autopilot in Intune, Names from Intune, Add customer, Set up a customer, Check my setup, the app registration), Azure (Your storage, Publish, Set up a customer) and the Azure Key Vault. Same apps, same permissions, same consent as before.
  - It uses the authorization code flow with PKCE and a redirect to `http://localhost` on a port Windows picks. TrackVice listens on the loopback address of this PC only, takes one answer with the right state, closes the listener at once and gives up after 3 minutes. Cancel stops it straight away. The page the browser shows afterwards is plain and loads nothing from outside. Codes and tokens are not written to any log, and go only to `login.microsoftonline.com`.
  - **Sign in with a code instead** is in every sign-in window, and **Use another account** asks which account to use. TrackVice changes to a code by itself when the browser cannot be started, when it cannot listen on this PC, or when Microsoft says the redirect URI is not allowed (AADSTS50011). Azure Government and China keep the code.
  - **Settings > Intune / cloud > Sign in with**: Browser (the default) or A code.
  - **Policy**: the string `SignInMethod` (`Browser` or `DeviceCode`) under `HKLM\SOFTWARE\Policies\TrackVice` fixes the choice for every user. New in `policy/`: `TrackVice.admx` and `en-US/TrackVice.adml`, with this policy and `DisableUpdateCheck`.
  - **Your own app registration** needs the redirect URI `http://localhost` under Mobile and desktop applications for the browser sign-in. The button that makes the app registration adds it. Without it, Microsoft shows the error in the browser, so TrackVice sees a timeout: it then names the missing redirect URI and offers the code. The sign-in with a code still needs Allow public client flows.
  - Clearer messages for the usual refusals: redirect URI missing, consent needed (ask an administrator), blocked by Conditional Access, multifactor authentication (finish it in the browser), app not found in the tenant and cancelled in the browser.

## TrackVice 2.2.1

2 December 2026.

- **Customers without the agent (Intune only)**:
  - When Intune has sent nothing new for 45 minutes, the deployment shows **Not known** with "No news from Intune since 15:18", and its clocks stop. Intune reports Autopilot deployments late, sometimes only when they end.
  - The percentage counts only what Intune says is done. It no longer climbs with time to 90 % while nothing is finished.
  - An older unfinished record of a device that enrolled again is marked **Replaced by a newer deployment**.
  - Account setup shows Waiting until device setup has ended. The third row, Autopilot deployment, only shows when the two parts cannot tell the result.
  - The status line and Running for in the details now follow every update, so the numbers agree with the list.
  - A device Intune has not named yet is shown by its serial number, not an ID.
- **A storage account that is gone**: Set up a customer checks the saved storage before it uses it, says "The storage account is no longer in Azure" and offers Set up storage again. Check my setup, Your storage, Publish and the device lists say the same instead of blaming the internet connection.
- **Sign-in**: every sign-in with a code says which app name Microsoft will show (for Azure: Microsoft Azure PowerShell) and that you should only approve a sign-in you started here.
- The Intune sign-in no longer says it is never saved: it is kept on this PC, encrypted, per customer.
- **Faster**:
  - **The agent** uploads a change within a few seconds instead of on a fixed clock, with a heartbeat every 60 seconds while deploying and every 10 minutes after. It reads only what is new in the Intune logs, reuses its last upload for a heartbeat, and runs below normal priority.
  - **The device you watch** is read every 5 seconds while it changes and less often when it is quiet, and is only downloaded again when it changed. Lists and Overview are read every 15 to 30 seconds while something deploys. Nothing is read while the window is minimised.
  - **Settings > General > Refresh**: Automatic, Fast or Battery saver, also by policy. The status line shows the pace.
  - **The window** shows at once at start, opens big saved sessions in the background, and keeps the Timeline position while watching. A Timeline with 50,000 events and an Overview with 2,000 devices no longer hang.
  - Fixed: starting the demo and then Watch this device could save an empty history over the learned one.
- **Security, third review**:
  - Set up storage again only forgets the saved storage when Azure says the account is gone, not when only DNS fails or you are signed in to another tenant.
  - Get customers from the vault lists every new place and every change of where devices send data, and asks first.
  - A device cannot freeze its Overview tile by keeping a value constant, and cached reads are kept per customer.
  - A standard user can no longer make a second task sequence agent start, or `/agent-stop` stop nothing.
  - An older Intune record is marked Replaced by the device ID; the serial number only counts when neither record has an ID.
  - Check my setup warns about a share named without its domain.
- **Privacy and checks**:
  - `docs/PRIVACY.md`: what is collected, where it is kept, for how long, and how to delete it.
  - The history no longer holds device names, recent devices drop out after 90 days, and downloaded device logs are removed after 30 days at every start.
  - **Security check of this PC** (Settings > Data): who can change TrackVice.exe and open its data folder, the update key, kept sign-ins with Sign out everywhere, and Forget a device.
  - **`TrackVice.exe /agent-check`** on a device: folder, registry and task permissions, the exe against the signed list, when the links end, and the last upload. It only reads.
  - Check my setup shows the days left on the customer code, whether old uploads are deleted, and the settings of Your storage.
- **Set up a customer**:
  - Whenever the main button is off, the line at the bottom says why. A file share no longer asks about an Intune tenant. The Tenant box takes a domain or a tenant ID, and a name may hold any letters.
- **Task sequence with a file share**: the window names the customer it works for and adds the two steps for a file share customer (`/agent-start /upload "\\server\share"`). It offers to replace hand-made steps, warns when the package folder is inside the upload share, has Change... for the source folder, and gives the permission line for the network access account in Windows PE. The last page of the guide has the command and Add to a task sequence.


## TrackVice 2.2.0

1 December 2026.

- **Set up a customer**: one guided window from nothing to the first device. Choose where devices send their progress (Azure, a file share, your own web server under Advanced, or Intune only), sign in, and TrackVice finds or makes the storage, the customer and the Intune script, then waits for the first device. It shows what your account can do and which role to ask for, keeps going where you stopped, and every step can run twice. A PC with nothing set up opens on it.
- **Check my setup** (the Check button on a customer, or Ctrl+K): storage, customer code and when it ends, agent links, published and installed agent versions, the last device heard from, and the Intune script and its assignment, each with the one thing to do.
- **Status through Intune** (preview): no storage and no agent. A remediation runs hourly as SYSTEM, reads the registry and writes one short line with the setup parts, apps and scripts; TrackVice reads it back from Intune. Nothing secret is on the devices. Needs the Remediations licence. Test it on one device first: Intune may report less often than hourly.
- **Your own web server**: for the full agent without Azure. TrackVice writes an nginx configuration (also for Docker) with an upload token that can only store files and a viewer token that can only read. See docs/WITHOUT-AZURE.md.
- **Security, second review**:
  - **Install scripts** are saved and uploaded as UTF-8 with a byte order mark, and their values must be plain ASCII. Without the mark, Windows PowerShell 5.1 could misread a character as a quote and run the rest as SYSTEM. **Press Update the script in Intune for every customer.**
  - **Task sequence agent**: a folder a user prepared in `C:\Windows\Temp` is moved aside, never deleted, so SYSTEM cannot be made to delete other files. Logs are only read when the opened file is the file at that path.
  - **Customer code in a task sequence** can be read from a file in the package instead of the command line, so it is not written to `smsts.log`. Update the package and add the steps again; renew codes that may have been in `smsts.log`.
  - **Log files in log bundles and diagnostics are masked** line by line. `/raw-logs` gives them unmasked.
  - **Agent links that can be stopped**: new setups use stored access policies, and Settings > Your storage and agents > New agent links stops the old ones. Links made before cannot be stopped until they end.
  - **Wrong tenant**: every window that writes to Intune compares the tenant ID with the customer's, refuses when unsure, and asks before the first write to a new tenant.
  - **Update location**: an agent that sees an older or unsigned update list after a newer signed one reports it and sends one alert.
  - **Key Vault**: a customer secret can no longer change another customer.
  - Script files with the customer code are only saved when you press Save the script. Copied text hides secrets. Data from log folders, Intune and SCCM is cleaned and capped like uploads. A broken history file is kept aside instead of overwritten.
  - **Signed releases** are prepared: TrackVice can check a signature on SHA256SUMS.txt with a key built into the exe. It is off until the key is built in (docs/RELEASE.md).
- On the Customers page, Add a customer is now Add by hand; the old windows are under Advanced in the guide.

## TrackVice 2.1.1

28 November 2026.

- **A security review of all the code**, with every flaw found fixed and tested. Nothing is known to have been misused. The ones that matter most:
  - **Install script**: a value with a curly quote (’) in the customer code, alert link or share path could run commands as SYSTEM on the customer's devices. All quote characters are now handled, and customer codes are strictly checked before they reach a script or a task sequence step.
  - **Agent as SYSTEM**: the task sequence agent kept its log and state in a folder under `C:\Windows\Temp` that any user could prepare, which let a user make SYSTEM write or delete files, stop the agent, or feed it a fake `smsts.log`. The folder is locked to SYSTEM and administrators, and logs are only read when SYSTEM or administrators own them.
  - **Your Windows sign-in**: a customers file, a shared customer, or a session from storage could make TrackVice connect to another server (an SCCM server, a share in a log path), which sends your Windows sign-in there. Imported values are checked, a new SCCM server must be confirmed once, and only local log paths are opened.
  - **Sign-in tokens** for Graph, Azure and Key Vault are only sent to Microsoft's hosts, never to a host named in a reply, and no call with a token follows a redirect.
  - **Key Vault**: a customer secret can only hold its own customer, and a customer code from the vault is only kept when it holds this PC's update key.
  - **Intune script assignment**: adding the TrackVice group to an existing script no longer turns excluded groups into included ones.
  - **What devices upload** is treated as hostile: size and depth limits, cleaned text, zip limits, and bundle files that are not logs get `.txt` added. One crafted log line can no longer stall the agent or the viewer.
  - **Secrets** are masked in more places: customer codes (`tv1:`), encoded commands, `net use`, `schtasks` and `psexec` passwords, unattend passwords, error messages, Copy details and public bug reports.
  - **Downloads**: TrackVice's own update is checked again and held locked until the installer has run, LogVice is downloaded to a folder only administrators can write, and only GitHub's hosts are followed.
  - **MSI**: a repair started by a standard user no longer runs a command as SYSTEM. TrackVice loads DLLs from the Windows system folder only.
  - HTML reports forbid scripts and remote content. CSV cells cannot start a formula.
- **What changes for you**:
  - **Shares (UNC)**: run the new permission commands from Your storage again; with the old ones, devices could overwrite each other's uploads.
  - **Agent install** fails, with a message, if its registry key cannot be locked to SYSTEM and administrators.
  - **Alert address** must be the final address; one that redirects now fails.
  - **App registration** named TrackVice with a secret, other redirect addresses or multi-tenant is no longer picked up by itself; type its Client ID in Settings.
  - **Collect the session and its logs** from an uploaded, Intune or SCCM session holds the session only, no longer this PC's own logs.
  - **Customers from the vault** on a PC without the update key keep no customer codes; get the setup first.
- **SECURITY.md**: how to report a flaw privately, what the agent does on a device, the trust model, and how to check downloads.

## TrackVice 2.1.0

28 November 2026.

- **Collect diagnostics**: on a device with the TrackVice agent, Collect diagnostics asks the agent for its logs, the MDM diagnostics of Windows (Autopilot, enrollment, provisioning and TPM), `dsregcmd /status` and the Intune Management Extension registry keys. The request is signed with your update key, belongs to that one device, is valid for 2 hours and is used once. The agent only runs its own fixed list of tools; nothing in the request is run. The window shows Requested, Received, Collecting and Uploaded, then Open in LogVice or Save zip. The agent needs 2.1.0 or later: publish it with Publish agent update.
- **Pre-flight check** (Devices > Intune / cloud): paste one or more serial numbers and TrackVice asks Intune whether each device will deploy: the Autopilot registration and profile, the device's groups, the Enrollment Status Page with its time limit compared with your earlier deployments, and the required apps with their dependencies and supersedence. Every device gets Ready, Check or Will fail, with what to fix. Read only. Copy as text.
- **Customer report**: Export > Customer report (PDF) for one device, and Report... on Overview for all devices in a period. A clean, printable page with the result, the phases, every app, policy and step, what TrackVice found, network outages and restarts. It is saved as HTML and, with Microsoft Edge on the PC, as PDF. Secrets are masked as in Copy for ticket.
- **Search, jump or act (Ctrl+K)**: one box for devices, the actions on the device in the window, pages and settings.
- **A new look**, with the same information:
  - The top of the device view has a progress ring with the time left, calmer number cards, and phases as connected steps. In a narrow window every card stays.
  - The Progress list has a tile per kind, state pills, a bar under what is running, and phase headers that stay at the top while you scroll.
  - The details of an item say what happened, the likely why and what to do, show the attempts on a small timeline, and put the evidence in a box with Open in LogVice at this line.
  - Overview opens with the answer ("6 deploying · 3 need attention"), key figures, device cards with rings, a chart of the last 7 days and cards for what needs attention.
  - The header shows where you are and the device's facts as chips. Compact, Wall, Gantt, Timeline, Findings, buttons, switches, tabs and the settings pages are redrawn.
  - In the Vice theme, failures are red instead of pink, so they never look like the accent.
  - Short animations, which are off when Windows animations are off or over Remote Desktop.

## TrackVice 2.0.11

25 November 2026.

- Publish agent update: a place that has the version already is no longer counted as "not published". The result says "1 place had it already", or "2.0.10 is already in every place" when there was nothing to publish.
- Fixed: after Publish agent update, the banner in the main window could still show an older publish to Your storage only. It now says what Publish agent update did.
- The publish texts say that installed agents update within 30 minutes during a deployment, otherwise within 6 hours.

## TrackVice 2.0.10

25 November 2026.

- **Settings > Updates**: updates have their own page, as in LogVice: Check for updates, the version you have with Check now or Install, the Release page, and What's new, which shows what changed in this version and the ones before it, also without network.
- The Publish agent update row in Settings says what it does today: it publishes to every place your customers' agents check.

## TrackVice 2.0.9

25 November 2026.

- Fixed: after reinstalling the same device several times, Overview counted every earlier deployment. Agents that stopped sending listed finished deployments and ones replaced by a newer deployment of the device, Agents counted the agents of earlier deployments that no longer exist, and Failed devices listed a failure the device has since deployed past. Now only the newest deployment of each device counts there; the earlier ones stay in the lists and the statistics as history. A finished deployment is never "stopped in the middle".
- The Agents line says why a place's version is not known, for example that this PC has no link that can read there, with the way to fix it.

## TrackVice 2.0.8

25 November 2026.

- **Expected apps** (an option in Settings > Intune / cloud): the Apps phase shows every app the deployment is going to install from the start, instead of growing one by one when Intune delivers the user's apps after sign-in. With an Intune sign-in for the customer, TrackVice asks Intune which apps are required for this user on this device. Without one, it uses the apps of earlier deployments of the same profile. Expected apps are dimmed, marked "Expected" with the reason, count in the phase, the % and the time left, and are replaced by the real item when it appears. They never count as failed, send no alerts and are not uploaded. When the deployment is done, an app assigned in Intune that never came is a finding. Each source can be turned off.

## TrackVice 2.0.7

25 November 2026.

- **Install scripts that do not fail for nothing**: the agent scripts (customer code, links and share) end with success when the agent is already installed and running, and download nothing. A self-updated agent is never replaced by an older one. Before a download they wait up to 3 minutes for the network and try up to 5 times. Update the script in Intune to get this (Customer code... > Update the script in Intune).
- **Check the script in Intune**: Customer code... shows whether the agent script runs as System and which groups it is assigned to, and warns when a group with users or All users is targeted, because the script then also runs when a user signs in. **Assign only to the device group** removes those assignments after asking.
- A later failed run of the agent's own script, while the agent runs, is a warning instead of a failed deployment. For other platform scripts that first succeeded and then failed when they ran again, the details say when, and whether the second run was for the user, with a finding when a script runs for users too. A network error is said in plain words.
- **Get publish access by signing in**: in Publish agent update, a place this PC cannot write to has **Sign in to Azure and get access**. TrackVice finds the storage account in your subscriptions, reads its key and makes the link itself, or says exactly which role is missing. Add a link shows the portal steps with the account and container filled in and checks the pasted link.
- **Agents update sooner**: an installed agent checks every 30 minutes during a deployment and every 6 hours after it, and tries again after 5 to 40 minutes after a network error, or after 30 minutes when nothing is published yet. Its log no longer repeats the same line.
- **Network outages**: the agent records when it could not reach the storage. They show in the timeline ("No network to the storage"), on the Session tab, and in the details of a failure in the same minute.

## TrackVice 2.0.6

25 November 2026.

- **Better time left**: TrackVice learns from earlier deployments of the same customer and Autopilot profile or task sequence (medians, without failed, replaced or unusual ones) and keeps that history on the PC. The estimate adds up what is left one app at a time, covers apps that are not visible yet and the usual restarts, and shows a range and the finish time, for example "about 25 min left · 20–35 · done ~16:35". When a deployment passes the usual time it says "taking longer than usual". The overall % uses the same figures.
- Fixed: when nothing was published yet, agent.log said "That session is no longer in the container". It now says that nothing is published in that place yet and how to publish there.

## TrackVice 2.0.5

25 November 2026.

- **Publish to every place agents check**: Publish agent update now lists every place your customers' agents check for updates (Your storage, a customer's own storage account, a share), with the customers that use it and the version published there. Places that are behind and that this PC can write to are switched on, and one press publishes to all of them, with a result line for each. A place this PC cannot write to says what is missing, and Add a link saves a link for it.
- Overview > Agents compares each agent with the place it checks, not with Your storage, and says where to publish, for example "Contoso: 3 on 2.0.4; contosoagents/trackvice-agent has 1.4.0 (behind)".
- Fixed: agents of a customer with its own storage account never updated, because Publish only published to Your storage.

## TrackVice 2.0.4

25 November 2026.

- **A share instead of Azure storage**: in New customer, step 2 Storage now offers Azure storage or **Share (UNC)**, such as \\server\TrackVice\Contoso, for domain-joined devices on the company network (SCCM task sequences and Hybrid Autopilot). Check tests from this PC that the share can be reached, written and read. Copy icacls commands gives the permissions the devices need. The Links step is skipped, TrackVice.exe and the signed agent update go to the share's agent folder, and the platform script and the task sequence command are made with the share filled in. No customer code is made for a share.

## TrackVice 2.0.3

25 November 2026.

- Fixed: on a device installed from an older image, one app or log entry with an old date could make the deployment look months long (for example "4584 h"). The start is now taken from the enrollment itself, and anything recorded more than an hour before it no longer pulls the start, the phases or the durations back. The old time is still shown in the item details as "Recorded earlier".
- **Overall % by time**: the overall progress now weighs each item by how long it usually takes, from earlier deployments of the same customer when there are some. Microsoft 365 Apps counts as minutes, a policy as seconds, so the % no longer jumps to 97 % while a large app still installs. It stays at most 99 % until everything is done.
- Fixed: Overview listed a device under "Agents that stopped sending" when its old deployment was replaced by a new one on the same device, for example after reinstalling a VM. Such a deployment now shows as "Replaced by a newer deployment".

## TrackVice 2.0.2

25 November 2026.

- **Updates are found at once**: TrackVice checks for a new version at every start, about 8 seconds after it opens, and every 6 hours while it stays open, instead of once a day.
- **Update while watching**: following or watching a deployment no longer blocks the check or the install. TrackVice restarts to update, then opens again and continues watching this device.
- Fixed: after turning Watch off, a found update could not be installed until TrackVice was restarted. Install now checks the device each time it is pressed. It is still not installed in Windows PE, as SYSTEM, while a task sequence or Windows setup and the Enrollment Status Page run, or when the policy DisableUpdateCheck is set.

## TrackVice 2.0.1

24 November 2026.

- **Open in LogVice at the line**: with LogVice 2.0 or later, the log behind a step opens on its line, in the same theme as TrackVice. An older LogVice opens the log as before, and the status bar says that LogVice 2.0 can open at the line.

## TrackVice 2.0.0

24 November 2026.

A new major version, in line with LogVice 2.0. It brings together everything since 1.10.0:

- Your storage in one step: sign in to Azure, pick the subscription, make or choose the storage account and set it up. The subscription box, the ID line and the account list always belong to the same subscription, also in New customer and Add customer.
- The same setup on every PC: customers, Your storage and the update key are saved to your Key Vault and fetched on another PC after an Entra ID sign-in.
- Names from Intune for platform scripts, apps, remediations and configuration profiles.
- Downloads of a deployment's scripts and apps, by permission.
- The overview fits a narrow window: tiles shrink and wrap instead of disappearing.
- Errors wrap in the footer, and subscriptions show the start of their ID.

See 1.11.12 and older below for each change.

## TrackVice 1.11.12

24 November 2026.

- Fixed: in a narrow window the overview no longer removes tiles. Items, In progress, Waiting, Failed, Findings and the overall progress shrink first, then wrap to a second row; Copy for ticket, the note and Open in Intune move to their own row instead of disappearing. The phase tiles get narrower with shortened text, so all phases stay visible down to about 700 pixels.

## TrackVice 1.11.11

24 November 2026.

- Fixed: New customer and Add customer had the same subscription problem as Your storage. The box showed one subscription while the storage accounts and the resource group belonged to another, so an old error stayed and the account list was empty. They now read the subscription the box shows, and Create names the subscription with its full ID.

## TrackVice 1.11.10

24 November 2026.

- Fixed: Set up in Your storage now always uses the subscription the box shows, and the confirmation names the subscription with its full ID, so it is clear where the account and resource group are made.

## TrackVice 1.11.9

24 November 2026.

- Fixed: in Your storage, picking another subscription did nothing on some PCs. The window now checks every moment which subscription the box shows and reads that one when it is free, so it no longer depends on the box telling the window about the change.

## TrackVice 1.11.8

24 November 2026.

- Fixed: in Your storage the subscription you pick is now remembered by TrackVice itself and the box is set back to it after every step, so the box, the ID line and the storage accounts that are read always belong to the same subscription.

## TrackVice 1.11.7

24 November 2026.

- Fixed: in Your storage the storage accounts were read for another subscription than the one shown in the box. The subscription named in the box is now the one that is read.

## TrackVice 1.11.6

24 November 2026.

- New: when Your storage finds no storage accounts, the line under Existing account says what Azure answered: the subscription, how many resource groups and storage accounts it returned, and the account you are signed in as.

## TrackVice 1.11.5

24 November 2026.

- Fixed: in Your storage and Add customer, picking another subscription while the window was still busy (for example right after signing in) was ignored. The box showed the new subscription, but the ID line and the list of storage accounts still belonged to the old one, so the account you wanted was not listed. The choice is now read as soon as the window is free.

## TrackVice 1.11.4

24 November 2026.

- Fixed: an error about one subscription stayed at the bottom of the Your storage and Add customer windows after another subscription was picked. It is cleared when the subscription changes.

## TrackVice 1.11.3

24 November 2026.

- The subscription lists in the setup windows show the start of each subscription ID next to its name, because two subscriptions can have the same name and the storage account may be in the other one.

## TrackVice 1.11.2

24 November 2026.

- Fixed: a long message at the bottom of a setup window, such as the one that says which Azure role is missing, was cut off after one line. It now wraps and the footer grows to show all of it.

## TrackVice 1.11.1

24 November 2026.

- **Edit customer** has a **Get it from Your storage** button under Upload location. It makes the customer's container and viewer link from Your storage, the same way Add customer does, and fills the box in. It also shows the upload link for the devices, with Copy. The button is only there when Your storage is set up on this PC.

## TrackVice 1.11.0

23 November 2026.

- **The same setup on every PC you sign in on**: **Save my setup to the vault** keeps Your storage and the update key in your Key Vault, next to the customers. On another PC, **Get my setup from the vault** fetches them, and that PC can publish too. The same button is in Publish, when it finds another update key than the one on this PC, and in Get started. A key on a PC is never replaced without asking, and nothing in the vault is deleted. The update key is its own secret, so its role can be given only to the people who may publish.
- Publish checks the update key before it publishes to Your storage, and says when it is another one than the one in your storage.

## TrackVice 1.10.0

23 November 2026.

- **Get started**: a page that lists the setup in order (Your storage, Publish, Add customer, the script or task sequence step, a test device), says what each step makes, shows what is done and what is next, and has one button per step. It is in Devices > Get started and in Help, and opens once at start when nothing is set up.
- **Publish agent update** says when Your storage is not set up and offers to set it up, instead of an empty box asking for a SAS link. With Your storage it names the account. The link or folder, and the update key details, are behind a button.
- **Sign in once**: the Azure sign-in and each customer's Intune sign-in are reused by the next dialog in the same run, which asks only for extra permissions. Sign out in Settings, or choosing another customer, forgets them.
- Fixed: on a Windows Server, such as the SCCM site server, TrackVice no longer shows a "Hybrid Entra join" item as a deployment because of repeating device registration events. A server is not followed as an Autopilot enrollment; its task sequences are still followed.

## TrackVice 1.9.0

23 November 2026.

- **Download scripts and app details from a deployment**: right-click an Intune script or remediation, an app, an SCCM task sequence step or an SCCM application and choose Download. You get the script text and command lines, and for an app its details (install command, detection rule, requirements, assignments), not its installer files. It is off until you turn it on per customer, asks before each download, hides secrets, and every download is written to a log with who, what and when.
- **Customers in your own Key Vault**: Settings > Customers > Key Vault keeps your customers in an Azure Key Vault, one secret per customer. On a new PC you sign in with Entra ID and get them. It uses the Key Vault roles (Secrets User to read, Secrets Officer to add and change), and only adds and updates, never deletes.
- **A password-protected customers file**: exporting with the storage links needs a password and makes a .tvcustomers file. Import reads it and the older JSON.
- Fixed: when TrackVice follows a deployment (or a task sequence or Windows setup runs), Update now no longer offers to install and then fails with "could not be installed automatically". It says at once that the update waits until the deployment is done, because the update restarts TrackVice, and offers the release page.

## TrackVice 1.8.0

23 November 2026.

- Fixed: after Publish, the banner showed a squeezed piece of "What does Publish do?" next to Close. After publishing it shows only the result and Close, and the banner's buttons are sized from their text every time, so they are never cut.

## TrackVice 1.7.0

23 November 2026.

- Fixed: after 1.6.0 the header buttons were all squeezed to the same width and lost their look. They keep their own width again and still fold into More in a narrow window.
- Fixed: Copy for ticket, Open in Intune and the note are proper buttons; the detail panel has its margin back, its buttons wrap in a narrow window, and phase titles end with an ellipsis instead of being cut.

## TrackVice 1.6.0

23 November 2026.

- **The whole task sequence**: an SCCM run shows every group and step of the task sequence from the start, read from the site: Waiting until it runs, Skipped or Disabled. Steps that install from a variable list show the variable name.
- **Add the agent to a task sequence for you**: Devices > SCCM / on-premises makes the package with TrackVice.exe, distributes it, checks the boot image for WinPE-NetFx and adds the two steps with the customer code. It asks first, keeps a copy of the task sequence and can undo. The Publish banner offers to update the package when it holds an older version.
- **What you need**: Add customer, Your storage and the guide with links say which account, role and consent each step needs, with a checklist, and say which role or consent is missing and who can give it.
- **Your own app registration**: Settings > Intune / cloud explains why and how, lists the exact Microsoft Graph permissions, and can make the app registration for you.
- **Overview counts deployments**: today, 7 days, 30 days and all, every run counted ("48 deployments on 41 devices"), and the devices deployed more than once.
- **LogVice when it is missing**: a LogVice button asks first, then downloads LogVice from GitHub, checks it against the release's SHA256SUMS.txt and opens the logs. Settings > LogVice shows the version and a Download button.
- **The agent version** on the device, in the agent device list, on the wall, on Overview (Agents) and in reports. Needs attention lists agents behind the published version.
- **Who is enrolling**: the user on the device, in Overview, Recent devices, the device list, the wall and search.
- **For support**: serial, model, Autopilot profile and group tag, Entra and Intune IDs, network, disk, TPM, Secure Boot and time zone in one place; time left; Copy for a ticket; Open in Intune and Entra; notes per device.
- **Time the device was off does not count**: a shutdown of more than 15 minutes is shown as time off ("26 min · off 9 h 01 min"), not as deployment time, in every view, report and statistic, and the device shows "Off since" instead of stalled.
- **Correct time**: the device's time zone and clock, a finding when the zone changed during the deployment or the clock is off, and an option in Add customer to turn on automatic time zone on new devices. docs/AGENT.md explains the Intune setting for a fixed time zone.
- Fixed: the Publish banner no longer runs out of a narrow window.
- Fixed: with no e-mail program on the PC, the text is copied and the page says where to send it.
- Fixed: the window, Overview and the dialogs work at small sizes and at 125 % and 150 % scaling; the header buttons fold into More.
- Fixed: the guide with links asked for a Microsoft Graph permission that does not exist (Group.ReadBasic.All). It asks for GroupMember.Read.All.

## TrackVice 1.5.0

18 November 2026.

- **Overview** is the home page on a PC that is not deploying: devices deploying now, today and the last 7 days, what needs attention (failed devices, agents that stopped sending, findings, a newer version to publish), recent and pinned devices, and setup. All customers or one, Intune, SCCM or both.
- **Recent devices** with one search over all customers and sources, pins, and **Back and Forward** (Alt+Left, Alt+Right and the mouse buttons).
- **Publish** is easy to see: a banner after a newer version starts, a tile on Overview, and **What does Publish do?** next to every Publish button.
- **Help**: Report a problem, Suggest a feature, Tell the author you use TrackVice, and Downloads. They open a pre-filled GitHub issue or e-mail; TrackVice sends nothing by itself. GitHub has bug and feature forms.
- **Settings** is divided into subjects, with search, a mark on changed settings and Reset on each page. Command line and Keyboard shortcuts are under Help.
- PackVice and NotifyVice are taken out of TrackVice for now. LogVice stays.

## TrackVice 1.4.0

17 November 2026.

- **Themes**: Vice is the default on a new install. Three new themes: **Terminal** (green on black, like an old phosphor screen), **Amber** (amber on black) and **Synthwave** (dark purple with neon pink and cyan). Terminal and Amber have square corners and show numbers, times and durations in a monospace font. Settings shows each theme with a small colour sample, and `--theme terminal|amber|synthwave`. Light's secondary text is darker and easier to read.
- **SCCM: applications from a variable list**: each application an Install Application step installs from a task sequence variable list is its own row, Done or Failed with its exit code and how long it took; the step shows how many are done.
- **SCCM: a newer run**: a device window that follows a run says when a newer run of the same task sequence starts on the device, with Follow it.
- Fixed: a task sequence that restarts the computer in Windows and resumes was split into two runs, so the run being followed never ended. It is now one run.
- Fixed: the warning a Run PowerShell Script step with execution policy Bypass sends (11910) became a step of its own shown as Unknown, and could keep a finished run at Waiting. It is now a warning on that step.

## TrackVice 1.3.0

17 November 2026.

- **Welcome.** On first start TrackVice offers four choices: Follow this device, Follow devices from my PC, Open logs or a session, and Look around with the demo. It does not show on a device that deploys, in Windows PE, as SYSTEM or when started with an option. Help > Welcome shows it again.
- **Getting started**, for your own organization or for customers: Your storage, the first customer, a test on one VM, and the device list. Each step opens its guide and ticks itself off. Help > Getting started.
- **Devices in two parts.** A switch at the top of the Devices menu chooses Intune / cloud or SCCM / on-premises, and the menu shows only that side. Each side says what it needs when nothing is set up. SCCM / on-premises has the SMS Provider connection and Add the agent to a task sequence. The demos are in Devices > Demos.
- Statistics and the list of devices with the agent filter by Intune, SCCM or both. `/side intune|sccm|both` does the same for `/fleet-report` and `/export-data`.
- **TrackVice updates itself** from its GitHub releases. Once a day at start it asks GitHub for the latest release and shows a line in the status bar when there is a newer one. Install checks the download against `SHA256SUMS.txt`, installs it and opens TrackVice again. Settings > Updates turns it off; the policy value `DisableUpdateCheck` under `HKLM\SOFTWARE\Policies\TrackVice` turns it off for everyone.
- Every release now has `SHA256SUMS.txt`, with the hashes of the MSI, the exe and the three agent scripts.
- **Task sequences in SCCM: one row per run.** A run begins at the task sequence start message (11140), so Started and Duration are those of the run. Show earlier runs lists the runs before the newest.
- Status messages a device sends late, such as those it kept during Windows PE, now show in the run they belong to.
- **Add customer** asks before it updates a customer that exists: Update makes new links and the old ones stop, Choose another name goes back to the name.
- Step 3 of Add customer has three choices for the assignment: create the group TrackVice - Autopilot devices, a group you choose from a search of the tenant's groups, or no assignment. In a production tenant, start with a small test group.
- The install script says when `$Customer` holds a customer name instead of the code, and where to copy the code.

## TrackVice 1.2.1

16 November 2026.

- Your storage finds the account your customers already upload to and selects it.
- Each customer container has two stored access policies, upload and viewer, and the customer's links refer to them. **New links** and **Remove customer** stop one customer's links at once; deleting the container is a separate choice.
- **Check security** for Your storage: anonymous blob access, HTTPS only, TLS 1.2, container soft delete and the lifecycle rule `trackvice-customers` that deletes uploads in every `tv-` container after 30 days. Each setting is changed only after you confirm it.
- Optional: do not keep the account key on this PC; Add customer and Publish then sign in to Azure.
- Add customer explains the two choices, Your storage and the customer's own Azure, and lists what is uploaded.
- Fixed: with the customer's own Azure, an unused container trackvice-agent was made in their account.

## TrackVice 1.2.0

16 November 2026.

- **Add a customer in three steps.** Devices > Add customer: name, sign in to the customer's tenant, Create. TrackVice makes a private container for the customer, the dynamic group TrackVice - Autopilot devices, the platform script TrackVice agent assigned to it, and adds the customer to the device list. The customer's data can also be kept in their own Azure.
- **Your storage, set up once.** Settings > Your storage: one storage account in your Azure for all customers, where TrackVice versions are published, signed with your key.
- **The platform script has one line**, `$Customer`, the customer code. Devices download the newest TrackVice you published and check its signature, size and SHA-256 before they run it, so the script needs no SHA-256 and no change when you release a new version.
- When TrackVice is newer than the version in your storage, the status bar offers to publish it.
- Customers > Customer code… copies the code, changes the alert link and updates the script in Intune.
- The script with links is now `agent/Install-TrackViceAgent-Links.ps1`. Existing setups keep working.
- Fixed: the install scripts downloaded TrackVice.exe to a fixed name in the Windows Temp folder, where another local account could replace it between the check and the start. They now use a new folder only SYSTEM and administrators can change.
- `/agent-install /customer <code>`.

## TrackVice 1.1.3

16 November 2026.

- Apps lists every app in one place. The apps the ESP waits for come first, in Device setup waits for and Account setup waits for, and Device setup and Account setup show their ESP steps and policies. Device setup and Account setup still count their apps, so the phase cards are unchanged.

## TrackVice 1.1.2

16 November 2026.

- Apps: one phase for every app the ESP does not wait for, grouped into Device, after the ESP; User, after the ESP; Available in Company Portal; Dependencies; and Uninstall. Each app says whether it targets the device or a user, and whether it is required or available. Available apps are not counted as waiting.
- The ESP step Apps in device setup and account setup says which app it waits for.
- The agent stays until 48 hours after the deployment is done instead of 48 hours after it was installed, waits through a pre-provisioning reseal for the user phase, and always removes itself after at most 30 days (`$MaxDays`, `/max-days`).
- Fixed: on a device that changed time zone during the deployment, such as an en-US image moved to the time zone of its region, Intune Management Extension log lines written before the change were read hours wrong, and the deployment seemed to have started hours earlier. TrackVice now reads the changes of time zone from the System event log.
- Fixed: an ESP step could stay Installing when Windows never wrote its time, such as after Continue anyway.
- Fixed: a log separator line could show as an app's text.
- Fixed: a platform script with a warning in its output could stay Installing.

## TrackVice 1.1.1

16 November 2026.

- Fixed: on a device where Windows was installed long before the enrollment, restarts from months back were read from the System event log. The deployment then seemed to have started then, and ran for thousands of hours. Restarts now count from an hour before the first thing the deployment logged, and not from before Intune Management Extension came on the device.
- Fixed: a restart that was asked for but where Windows never started again stayed Installing. It is now closed when the next restart begins, or on the device after half an hour, with the note that no start of Windows was logged.

## TrackVice 1.1.0

15 November 2026.

- Devices > Wall view: every device with the agent on one screen, full screen, as a tile with its progress, what runs now and its last upload. A summary of running, finished and failed today, filters for running, failed and finished today, a search, and finished devices that stay 1 to 8 hours. Click a tile to watch it. `--wall [/upload <location>]` starts in it.
- The agent updates itself. Settings > Agent updates > Publish agent update uploads a TrackVice.exe with a signed `agent/latest.json`, or `/publish-agent /to <location>` from the command line. Agents installed with `$UpdateKey` and `$UpdateLink` (`/update-key` and `/update`) check at start and every 6 hours, and install a newer version only when its signature, size and SHA-256 match. See docs/AGENT.md.
- Devices > Check devices before enrollment: for serial numbers you type, paste or pick from Autopilot, whether each is registered in Windows Autopilot, which deployment profile and Enrollment Status Page it gets, and whether the ESP is likely to run past its time limit, going by earlier enrollments. Export as CSV or HTML. Reads `DeviceManagementServiceConfig.Read.All`, with `DeviceManagementApps.Read.All` and `Device.Read.All` when their switches are on.
- Restarts from the System event log in a phase of their own and on the timeline: who asked for each, when the device went down and came back, and unexpected shutdowns. The Gantt tab draws a line at each restart.
- Win32 apps show their download size, time and speed, and a **Slow download** finding when a download took over 5 minutes at under 5 Mbit/s. Statistics has a Download column.
- Devices > Use this enrollment as the reference: one reference enrollment per customer. Every enrollment you watch for that customer gets a badge and a **Differs from the reference** finding, Statistics a Reference column, and Compare with another enrollment a third choice, The reference.
- Export > Ready to ship report, and `/ship-report <file.html> [/from <session.json>]`: one page that says whether a device can go to its user, checked against the reference, with room for the technician to sign. Exit code 2 when it is not ready.
- PackVice: Open the installer in PackVice opens the .msi a Win32 app or SCCM application was installed from, when it is still in the IME cache or ccmcache on this PC. NotifyVice: Devices > Tell the user with NotifyVice, for a device with the agent that finished without failures.
- Statistics > Export for Power BI, and `/export-data <folder> /upload <location>`: Enrollments.csv, Items.csv and Findings.csv with a README that says how to load them.
- Devices > New customer: a guide that makes the storage account, the containers, the lifecycle rule and the links in Azure, uploads TrackVice.exe, fills in the platform script and can add it to Intune. `agent/New-TrackViceCustomer.ps1` does the same with the Az modules, without Intune. See docs/AGENT.md.

## TrackVice 1.0.5

14 November 2026.

- An app whose MSI product code is not on the device yet says so in plain words: Detection: not installed yet.
- An error from Intune shows its sentence only, not the JSON around it, and a server error says it is usually passing.

## TrackVice 1.0.4

14 November 2026.

- Fixed: the ESP steps of account setup showed as done as soon as they started. Windows counts each step's time while it runs, so a step is now running while its count still goes on, and done when it stops.

## TrackVice 1.0.3

14 November 2026.

- Account setup is shown: Security policies, Certificates, Network connections and Apps as the ESP shows them, with when each was done, and what account setup waited for. Read from the FirstSync keys of the enrollment and the user.
- Device setup shows the same four steps, and Continue anyway when the ESP was left before device setup was done.
- Fixed: a policy or profile that account setup waited for was counted in device setup.
- Fixed: installing the agent again while it ran, as Intune does when the platform script is changed, failed because the exe was in use. The running agent is now left alone when the exe is the same, and stopped and replaced when it is new. The device keeps its session.

## TrackVice 1.0.2

14 November 2026.

- Names from Intune are kept per customer, so they are there at the next start, also in Statistics and Compare, and are read again in the background once a day.
- The Intune sign-in is kept encrypted for your Windows account per customer, so the names and the Autopilot list need no new sign-in. Settings > Intune sign-in > Sign out deletes it and the kept names.
- A script, app or remediation that shows by its ID makes TrackVice ask Intune for the new names by itself.
- About lists the agent, statistics and comparisons, and shows the right build date.

## TrackVice 1.0.1

14 November 2026.

- Fixed: Statistics and Compare showed platform scripts and apps by their ID, also after their names were read from Intune.

## TrackVice 1.0.0

14 November 2026. The first full release.

New

- Gantt tab: one bar per item across time, grouped by phase. **Policies** adds the policy areas, and **Only what took time** leaves out items that took less than a second. Click a bar to go to the item.
- Findings explain failures: what an error code means and what to do next, the error text of a failed platform script with a hint when a 64-bit script ran in 32-bit PowerShell, a phase that is near the ESP time limit, items that wait for a restart, and a common cause when three or more items in a phase fail with the same code.
- Autopilot event log: milestones on the timeline, and Device preparation items for TPM attestation, device enrollment by Autopilot, MDM enrollment, offline domain join, the domain controller check and hybrid Entra join, with findings for a hybrid join that fails.
- Account setup is read from the ESP keys of the user who signed in.
- Pre-provisioning: the time the device was boxed between the technician phase and the user does not count as running time or as no progress.
- Autopilot device preparation is recognised, and the Session tab says so.
- Remediations on the device, from the Intune Management Extension registry and HealthScripts.log, in a phase of their own.
- Devices > Statistics for devices with the agent: enrollments, finished, with failures, average, median and longest time over 24 hours to 90 days, a table of apps, scripts and steps with fail rate and times, and a table of enrollments. Export as CSV. Double-click an enrollment to watch it.
- Devices > Compare with another enrollment: the session you watch side by side with an upload from a device with the agent, or a saved session file. Items that differ in result, exit code, tries or time, findings only one side has, and the last events of each. Export as CSV.
- Customers: the Intune tenant, agent upload location and SCCM site of each customer you work for. A selector at the top of every device list switches between them. Settings > Customers adds, edits, imports and exports them. The storage links are encrypted for your Windows account and only exported when you ask for it.
- Devices > Names from Intune replaces Get script names from Intune. It reads script names (`DeviceManagementScripts.Read.All`), app names (`DeviceManagementApps.Read.All`), remediation names (`DeviceManagementScripts.Read.All`) and the configuration profiles Intune has for the device (`DeviceManagementConfiguration.Read.All`). The sign-in asks only for the permissions of what you tick.
- HTML report rewritten: a summary, a Gantt time line, the findings, details per phase, every event, and a print layout. `/title` sets its title.
- `/fleet-report <file> /upload <location> [/hours n]` writes one report over every enrollment the agents uploaded: duration over time, every enrollment, the slowest items and what fails most.
- Release tooling: `release.ps1` builds, signs and publishes a release, `bump.ps1` and `bump.sh` set the version, `winget/New-Manifests.ps1` writes the winget manifests for `DanielBaldissera.TrackVice`, a CI build runs on every push, and docs/RELEASE.md describes the steps.

Agent

- `/alert <https link>` sends an alert to a Teams workflow or another webhook when something fails and when a deployment is finished. `/alert-test` sends one test alert. `$Alert` in `agent/Install-TrackViceAgent.ps1` sets it from Intune.
- Passwords, keys and tokens in command lines, script output and log lines are masked before the session leaves the device. `/no-mask` turns that off.
- The agent uploads a zip of the device's logs when something fails, when the device goes idle and at the end.
- LogVice > Logs from the device downloads that zip for a device you watch, and Open in LogVice opens the device's copy of a log.
- SCCM task sequences: `/agent-start` starts the agent from a Run Command Line step and returns at once, `/agent-stop` makes the last upload and stops it, and `/id` sets the session ID. One session runs from Windows PE to Windows, across restarts and a new computer name, and the agent ends with the task sequence. See docs/AGENT.md.

Fixed

- A rolled-over smsts.log could lose lines or count a step twice.
- Unpacking a log zip could write outside its folder.
- Statistics: the fail rate and the averages were counted wrong.
- Menus listed some entries twice.

## TrackVice 0.0.10

13 November 2026.

- When a device with the agent stops uploading, the window says so: a finding with the time of the last upload, and "NO UPLOAD" in the status bar. Until now it kept showing the last state as if it were live.
- Fixed: the ID of a workload thread in the IME log became an app named after that ID.
- Fixed: a user app in the device phase showed as unknown. It is not applicable there, as the agent itself reports.
- The platform script can skip devices that were enrolled long ago (`$MaxAgeHours`), so it can be assigned to all devices.

## TrackVice 0.0.9

13 November 2026.

- Devices > Get script names from Intune: platform scripts show their name from Intune instead of the start of their ID. It signs in with one more read permission, DeviceManagementScripts.Read.All, and only when you ask for it. After that, the names are read at every Intune sign-in and kept while a device uploads again.
- Fixed: the Policies group could show a duration of over a year. It counted policies the Windows image set before the device was enrolled. Only policies from the device's own MDM enrollments count now.

## TrackVice 0.0.8

13 November 2026.

- Fixed: listing task sequences from a real SCCM site failed with "Generic failure". The time in the query was written with a time zone offset, which the SMS Provider does not take.
- Times from the SMS Provider are read as UTC, so they are no longer shifted by the time zone of your PC.
- When the SMS Provider refuses a query, the message now gives its reason and the query.

## TrackVice 0.0.7

13 November 2026. Built against the logs and registry of a real Autopilot enrollment.

- Platform scripts: every script with its result, exit code, output and error text, in a phase of their own.
- Microsoft 365 Apps from the Office CSP, with products, channel, languages and result.
- MSI apps the MDM client installs, with download and install state, error and product name.
- What the ESP waits for: policies, Wi-Fi and VPN profiles, certificates, MSI and Store apps, each with the time the ESP saw it arrive.
- Policies: every setting the MDM client set, grouped by policy area, from the MDM event log.
- A folder with registry exports (.reg) is read like the registry of the device.
- Fixed: a line about a device session made an item named after the all-zero user ID.
- Fixed: Win32 app state changes were not read from the report lines the agent writes today, so apps stayed at their first state.
- Fixed: the agent's first pass over every app, where it only works out what the ESP waits for, showed as an install starting.
- The install command of a Win32 app is read from the line after the step that announces it.
- Reporting bookkeeping no longer fills the events of an app, and the same thing is not said twice in a row.
- The ESP's "Sidecar" shows as the Intune Management Extension.

## TrackVice 0.0.6

13 November 2026.

- The TrackVice agent: TrackVice runs on a device without a window while it deploys, and uploads its whole session as it changes, to an Azure Storage container or a folder. See docs/AGENT.md.
- `/agent-install /upload <location>` installs it as a startup task that runs as SYSTEM, survives the restarts of a deployment and removes itself after 48 hours. `/agent-remove` removes it.
- `agent/Install-TrackViceAgent.ps1` installs it from an Intune platform script, so it runs from the start of device setup. It checks the exe's hash and reports why an install failed.
- docs/AGENT.md is the guide: storage container, links, Intune, testing, maintenance and troubleshooting.
- Devices > Devices with the TrackVice agent lists the uploaded sessions and follows one live, with every item, log line and finding the device itself has.
- A demo of that list, with made-up devices that move on while you watch.

## TrackVice 0.0.5

13 November 2026.

- Fixed: watching a device from the Intune list could show an empty window. When Intune does not return a deployment on its own, TrackVice now shows it from the list, and says why the rest is missing.
- A deployment from Intune always shows the deployment as a whole, with its state and duration.
- A read error is shown in the window and the status bar instead of "Nothing found".
- Times more than two days back read as days, not hours.

## TrackVice 0.0.4

13 November 2026.

- The Intune sign-in is one button: it gets the code, copies it and opens the sign-in page, shows the code large while it waits, and explains the common sign-in errors.

## TrackVice 0.0.3

13 November 2026.

- Devices (Ctrl+D): follow deployments on other devices.
- Autopilot in Intune: sign in to Microsoft Graph read-only with a device code, list Autopilot deployments, and follow one: device setup, account setup, the failure Intune recorded, and every app and policy with its status.
- Task sequences in SCCM: connect to the SMS Provider with your Windows account, list task sequence runs, and follow one step by step from its status messages, with each step's output.
- Settings: the client ID and tenant for the Intune sign-in.
- Fixed: columns set to share the remaining width did not, in the timeline and findings tables.
- Demos of both lists, with made-up devices.

## TrackVice 0.0.2

12 November 2026.

- Settings page (Ctrl+,): theme, history to read, ConfigMgr client WMI and event logs on or off, watch when TrackVice opens, how often to read, when to warn about no progress, and where LogVice is.
- History to read can now be Since install, which reads everything since Windows was installed, for a device that was deployed some time ago.
- Fixed: on a device that finished its deployment earlier, ESP and Win32 app states showed the time TrackVice read them instead of the time they were saved. They now carry the time their registry key was written, so the timeline, durations and the start of the deployment are right.
- When the deployment started before the history TrackVice reads, the status bar and the Session tab say so.
- An install the ESP still records as running from more than a day ago is called out as left over, not as stuck now.
- The Session tab shows when Windows was installed.

## TrackVice 0.0.1

11 November 2026. The first version.

- Follows SCCM task sequences through Windows PE and full Windows, following smsts.log as it moves.
- Follows SCCM applications, packages, content downloads and software updates from the client logs and ConfigMgr client WMI.
- Follows Autopilot with the Enrollment Status Page: device preparation, device setup and account setup, the profile, the join type and the ESP time limit.
- Follows Intune Win32 apps from the IME logs and the Win32Apps key, with names from the IME logs.
- One timeline in UTC with the log line, registry value, WMI instance or event record behind every event.
- Findings: failed, not detected after install, retry loop, restart needed, ESP time limit, no progress, task sequence failed and MDM errors.
- Phase rail, progress list with live progress, details, timeline, findings and session tabs.
- Compact view that stays on top, for OOBE and for watching over a shoulder.
- Save and open sessions, read a folder of logs, collect a zip with the session and its logs, export HTML and CSV.
- Command line for scripts and remediations, with exit code 2 when something failed.
- Opens logs and event channels in LogVice.
- Light, Dark, Vice and follow-Windows themes, the same as LogVice and PolicyVice.
- `--demo` and `--demo osd` play an Autopilot deployment and a task sequence through the real parsers.
