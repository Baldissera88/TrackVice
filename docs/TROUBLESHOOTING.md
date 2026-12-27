# Troubleshooting index

One line per problem: what you see, the usual cause, and the fix. The link at the end of a line goes to the details.

## Device lists and the first device

| What you see | Usual cause | Fix |
|---|---|---|
| A device list is empty: "No deployments in this period." | The period at the top (**24 h**, **3 d**, **7 d**, **30 d**; 3 d at first) counts from each device's last upload or report. A device that last uploaded before that is left out | Choose **30 d**. Also check the customer chosen at the top of the list, and the **Both / Intune / SCCM** filter in the list of devices with the agent |
| Overview or Statistics shows 0 devices, but the device list has them | Their own period: Overview has Today, Last 7 days, Last 30 days and All, counted from the start of each deployment; Statistics has 24 hours, 7, 30 and 90 days | Choose a longer period, and **All customers** and **Intune and SCCM** at the top of Overview |
| Statistics or a report over 90 days or 12 months has fewer deployments than you expect | Older deployments come from the history records, which newer agents write. Deployments of agents that were not updated have no record, and a receiver of your own takes no records | Run **Update the agents** (**Customers > Update the agents…**, in the new layout **More** on a customer's card) so the agents update. Within the kept days the sessions themselves are counted |
| Check my setup says a lifecycle rule differs from the choice | Someone changed or removed `trackvice-cleanup`, `trackvice-history` or `trackvice-live-cleanup` in the Azure portal, or the customer was set up long ago and has no `trackvice-history` yet | **Fix in Keep data**: it signs in to the customer's Azure and sets TrackVice's rules to the choice. Other rules stay |
| Check my setup says History records are off | The customer was set up long ago, so its storage has no `trackvice-history` rule and no signed `agent/history.json`: agents write no history record until a rule deletes them. Or the account already has 100 lifecycle rules | **Turn on history**: it adds the rule (other rules stay) and writes `agent/history.json`. Getting access in Update the agents does it too. With 100 rules, remove one first. Where this PC has Hosted storage, Check security and then Update the agents |
| The first device never shows up after Set up a customer | Intune has not run the platform script yet (it can take a few minutes after enrollment), or the device enrolled more than 24 hours ago and the script installed nothing ("Not a new enrollment") | Wait a few minutes. On the device, look at `C:\Program Files\TrackVice Agent\agent.log`; no folder means the script did not run: check the script's status in Intune and `IntuneManagementExtension.log`. To test on an older PC, run `TrackVice.exe /agent-install /customer "<code>"` as administrator. [Test on one device first](AGENT.md#test-on-one-device-first) |
| `agent.log` says "Upload failed" | The device cannot reach `<account>.blob.core.windows.net` (proxy, firewall, no network), or the upload link in the code has expired or was stopped | `TrackVice.exe /agent-check` as administrator on the device names the failing part. [Where the logs are](AGENT.md#where-the-logs-are) |
| A device stopped updating, "silent for 5 minutes" | The device is off, restarting or has no network | Nothing to do: it goes on when it is back. The Session tab counts upload outages |
| The device is in the list twice | The agent was installed again, which starts a new session. The older row stops updating | Watch the newer row |
| A task sequence device is not in the list | The boot image lacks WinPE-NetFx, so the agent cannot start in Windows PE | Add WinPE-NetFx to the boot image. Look at `%WINDIR%\Temp\TrackVice\agent.log` with F8. [SCCM task sequences](AGENT.md#sccm-task-sequences) |

## Agent versions

| What you see | Usual cause | Fix |
|---|---|---|
| After an update a bar says "The devices of … still get …" | The storage of those customers holds an older TrackVice than this PC runs | **Update…** opens Update the agents with those places turned on. **Later** hides the bar until the next version |
| The **Agent** column says "· older", or Check my setup says "The devices get TrackVice X; this PC runs Y" | Nothing newer is where that customer's agents read updates. With customer storage that is the customer's own `trackvice-agent`, not Hosted storage | **Customers > Update the agents…** (in the new layout **More > Update the agents…** on a customer's card) lists every place and puts the new TrackVice in all of them. Installed agents check every 30 minutes during a deployment and every 6 hours after it. [Update locations](AGENT.md#update-locations) |
| Update the agents ran, but installed agents stay old, and `agent.log` says "is not signed with the update signature of this device" | The version was signed with another update signature than the one in the customer code, often from another PC | Run Update the agents on the PC that made the code, or **Get my setup from the vault** on this PC. Do not make a new update signature. [Agent updates](AGENT.md#agent-updates) |
| The self-update state says "Held back" | The update place has an older signed version than one the agent saw there before | Update the agents again. [New TrackVice versions](AGENT.md#new-trackvice-versions) |
| New devices get the old version from a script with links or a share | That script pins the SHA-256 of the plain `TrackVice.exe`, which Update the agents does not replace | Those devices update themselves within 6 hours. For the new version at once, make a customer code and **Customer code… > Update the script in Intune** |
| Update the agents ran, but an agent in a task sequence stays old | The agent in a task sequence never updates itself: the package decides the version | **Update the package** in Agent in a task sequence, in the new layout **More > Agent in a task sequence…** on the customer's card (or update its content on the distribution points) |

## 403 and refused links

| What you see | Usual cause | Fix |
|---|---|---|
| "The storage account refused the link (AuthenticationFailed)" or HTTP 403 in a device list | The viewer link has ended (links are valid 2 years) or its access policy was removed (Make new links, Remove) | **Customer code… > Make new links** on the customer in **Customers**, then update the script in Intune. **Check my setup** on the customer says which link and offers the fix |
| Check my setup says "The links were renewed on another PC at HH:MM", or Overview and Watch say the links were probably renewed on another PC (HTTP 403) | **Make new links** was made on another PC, so the links on this PC are the old ones | **Customer code… > Get the new links**. It takes the links that are in Azure now and changes nothing there. Do not press Make new links again. [Change a customer later](AGENT.md#change-a-customer-later) |
| "... (AuthorizationFailure)" | The storage firewall of the account does not let this network in | Allow the network in the account's Networking, or follow from a network that is allowed. TrackVice changes no network setting |
| The platform script fails at `Invoke-WebRequest` with 403 | The Read link to `trackvice-agent` in the customer code has ended or was stopped by **Make new agent links**, or the account key was rotated | Make the code again and update the script in Intune. [Troubleshooting in AGENT.md](AGENT.md#troubleshooting) |
| Update the agents: "This PC cannot put versions here yet" | This PC has no link it may write with for that place | **Sign in to Azure and get access**, or **Add a link**. [Update locations](AGENT.md#update-locations) |
| A live view link says "This link expired" or "This link was turned off" (403 `AuthenticationFailed`) | The link has passed its end, or it was stopped (Stop, Stop all device links, Turn off) | Make a new link. [TrackVice Live, Troubleshooting](LIVE.md#troubleshooting) |

## Setup and sign-in

| What you see | Usual cause | Fix |
|---|---|---|
| **Hosted storage** is not in the menus or in Set up a customer | Hosted storage is shown only on a PC that has it set up. A PC that never set it up is not offered it | Use **Customers > Set up a customer**, which keeps the data in the customer's own Azure. A second PC gets Hosted storage from the first one with **Get my setup from the vault**. [Customer storage](AGENT.md#customer-storage) |
| **Check the script in Intune** says "This tenant has no platform script called TrackVice agent · Contoso" | The script was deleted in Intune, or the Intune sign-in is to another tenant. A script that was only renamed is found by the ID this PC saved | Sign in to the customer's tenant and try again. If the script is gone, choose **Set up a customer**: it finds what is there and adds what is missing |
| **Own web server…** is not there | Devices of a web server customer still get TrackVice and its updates from Hosted storage, so the button shows only on a PC that has Hosted storage set up | On a PC without it, use Azure (customer storage) or Status through Intune. [Your own web server](WITHOUT-AZURE.md#your-own-web-server) |
| **Live view…** is greyed out | The customer in use keeps its data in Hosted storage. Live view works with customer storage only | Set the customer up with Set up a customer. [TrackVice Live](LIVE.md) |
| A line in "What your account can do" is Missing | The account lacks an Azure role or Intune role, or consent | **Copy request** (on the Storage step **Copy request to the customer**) puts the exact role and who can give it on the clipboard. [What you need](QUICKSTART.md#what-you-need) |
| "Your account may not create the resource group ..." | Wrong subscription, or no Contributor on it | Check the subscription and its ID line, or use an existing account with Storage Account Contributor. [Longer answers](#longer-answers) |
| The browser sign-in never finishes, or `AADSTS50011` in the browser | Your own app registration has no redirect URI `http://localhost` | Add it, or choose **Sign in with a code instead**. [App registration](AGENT.md#app-registration) |
| `AADSTS65001` or `AADSTS90094` | The tenant has not given consent for the permissions | An administrator gives admin consent. Press **Copy message to admin** in the sign-in step and send it. [When a role or consent is missing](AGENT.md#when-a-role-or-consent-is-missing) |
| The browser says "Needs admin approval" and TrackVice says "The sign-in was not finished in 3 minutes" | The tenant lets only an administrator approve Microsoft Graph Command Line Tools, and the browser is not sent back | Press **Copy message to admin**, which is there from the start of the sign-in, and send it to an administrator of the tenant. When it is approved, press Retry |
| Update the agents: "signed with another update signature than the one on this PC" | Another PC put the versions in those places | **Get my setup from the vault**, or run Update the agents on the first PC. Do not make a new update signature. [Same setup on every PC](REFERENCE.md#same-setup-on-every-pc) |
| **Customer code…** is not on a customer's row | The customer was not made on this PC and Windows user | Get the customer from the Key Vault, or make the code on the PC that has it |
| No names from Intune for scripts or apps | Names come from the customer in use, and each lookup needs its own permission | Choose the customer, run **Devices > Names from Intune**, give consent. **Settings > Intune / cloud > Intune sign-in > Sign out** clears a stale sign-in |

## On a device you follow

| What you see | Usual cause | Fix |
|---|---|---|
| An app shows **Installed · Intune waiting**, for example Microsoft 365 Apps | The app is on the device, but Intune still reports it as installing. For Office this is often a channel switch that waits for the next Office update | Wait, or sync the device from Intune. The details say the reason and how long it waits. If the note is missing, choose **Update the agents**. [Installed but still waiting](REFERENCE.md#what-it-follows) |
| A platform script or remediation shows **Done · note** | It ran well on the device, and Intune later reported it as failed with exit code 0 and no error | Nothing to fix; it does not count as failed. The note says what happened. If it should run again, check the assignment in Intune |
| Reading Intune names stops with HTTP 429 | Microsoft Graph asked TrackVice to wait. All reads on the same sign-in wait together | Nothing to do: the part that was skipped is read again by itself, at the time the status line gives, for example "Configuration profile names will be read again at 09:31." |
| Collect diagnostics stays at **Requested** | The agent reads requests every minute while the device deploys and every 10 minutes after; an old agent ignores them; an agent that has ended reads none | Wait up to 10 minutes. The window names the agent version when it is too old. [Collect diagnostics](AGENT.md#collect-diagnostics) |
| "The device has not uploaded its logs yet" | The agent uploads its logs when something fails, when the device goes idle and at the end | Try again later, or use Collect diagnostics |
| The update of TrackVice is refused | TrackVice does not update while it follows a deployment on this device, because the update restarts it | Update when the deployment is done |
| Status through Intune: the statuses do not move | Intune may pass a new remediation output on only when the result changes | Run [the test on one device](WITHOUT-AZURE.md#the-test-on-one-device) |
| SmartScreen warns, or WDAC, AppLocker or Smart App Control blocks TrackVice | The files are not code signed | Allow it by hash, or sign it with your own certificate |

More: [AGENT.md, Troubleshooting](AGENT.md#troubleshooting) (every message of the platform script, the agent and Set up a customer), [LIVE.md, Troubleshooting](LIVE.md#troubleshooting) and [Where the logs are](AGENT.md#where-the-logs-are).

## Phones and tablets (Mobile)

| What you see | Usual cause | Fix |
|---|---|---|
| Mobile says the sign-in needs two more read permissions | The customer was signed in before 3.1, or without the switch **Phones and tablets**. The sign-in has only `DeviceManagementManagedDevices.Read.All` | Press **Sign in again**. Windows features keep working without it |
| The browser says "Needs admin approval" when Mobile signs in again | The tenant lets only an administrator approve the extra read permissions `DeviceManagementApps.Read.All` and `DeviceManagementConfiguration.Read.All` | Press **Copy message to admin** and send it to an administrator, who approves it once for the organization. Press Retry when it is approved. A user may consent in a tenant that allows it |
| Mobile says Intune refused to show devices | The account has no Intune role that can read devices | Press **Copy request** and ask for a role such as Read Only Operator |
| No phones are shown | No Android or iOS/iPadOS device is enrolled in Intune for this customer, or the customer filter at the top is on another customer, or the search or a chip hides them | Choose the customer, clear the search and the chip. **Open in Intune** shows the devices there. If Intune has phones that TrackVice does not list, tell me how they appear in Intune |
| Apps, profiles or compliance show "not read" | That part of Intune answered with an error, a missing permission or a shape TrackVice does not know. The phone then says "Partly read" and has a neutral mark | Read the line: it names the permission. **Sign in again**, or **Refresh this**. If it stays, the report is probably different on your tenant: send the line with the status code |
| A line over the phones, or a section of a phone, says "Microsoft Graph asked to wait. Reads again at 14:05." | Intune limits how fast one app may read a tenant, and reports are slower than lists. Over the phones it is the list; in a section it is that one part of the phone, and the other parts are shown | Nothing to do. What was read stays on screen, and TrackVice reads again at that time, once, and only what is missing. Do not press Refresh in a loop |
| A section says "Microsoft Graph asked to wait until 14:05. Refresh this reads it after that." | Graph asked to wait a second time for that part (or for five minutes or longer). TrackVice does not ask a third time by itself | Press **Refresh this** after that time. If it happens often, press **Copy diagnostics** and send the text: it shows which call Intune limits |
| A section says "Reading…" | That part of the phone is asked for and has not answered yet. The parts show one by one, as they come | Wait. If you open another phone meanwhile, that one is read first |
| Opening the page reads no phone, and the details say "Open a phone to read its apps, profiles and compliance." | Since 3.1.4 only the list is read when the page opens, and a phone when you open it. Reading ahead is what made Intune ask to wait on a tenant with many phones | Open the phone you want to see |
| Many phones that are "not compliant" are in Not checked in, not in Needs attention | They have not checked in for more than 30 days. Intune marks a phone not compliant when it stays away longer than the validity period, and a phone that is switched off cannot become compliant. The group says how many, and each row says its age and "Intune lists it as not compliant" | Nothing to fix from TrackVice. Retire or delete phones that are gone in Intune (a device clean-up rule does it by itself) |
| Apps (required), Configuration profiles or Compliance policies say "Not read. The reason is under the lists." | That part of the phone could not be read. The lines under the lists say which endpoint, the HTTP status, Graph's error code and its words | Read the line. A 403 names the permission (**Sign in again**) and the Intune role (**Copy request**). A 400 or 404 means Intune refused or did not find that endpoint on your tenant: press **Copy diagnostics** and send the text. The phone's name, user and serial number, ids, e-mail addresses and tokens are taken out; read it before you send it |
| "The sign-in has expired", with AADSTS70043 | The customer's Conditional Access asks for a new sign-in at set times (sign-in frequency). TrackVice cannot renew the sign-in itself | Press **Sign in again**. How often it comes is set in the customer's Conditional Access policy |
| A line over the phones says "Could not be read again at 14:07" | The last read of the list failed. The phones on the page are from the time next to **Refresh** | Read the reason in the line. TrackVice tries again after a minute, or press **Refresh** |
| "App status not read: Intune has no app list for this phone yet." | Intune answered, but not about this phone. That is common just after enrolment | Wait for the next check-in and press **Refresh this** |
| "Settings catalog profiles not read" | The other profiles were read, but not the report that has the Settings catalog ones | Read the reason in the line. If it stays, press **Copy diagnostics** and send the text |
| **Copy diagnostics** | One line per read of the phone: part, method and path with `{id}` instead of ids, HTTP status, Graph's code and message (200 characters), how long the request took in milliseconds, whether it went in a batch (and of how many calls) or alone, whether it was the second read after a wait or was not sent because Graph's wait still ran, and the time it was sent (UTC) | Paste it where you ask for help. It is the way to tell me which endpoint to change, and which call Intune is slow with or asks to wait for |
| Needs attention shows many phones, more than you expected | It counts phones that Intune lists as not compliant (or in conflict or error) before any app or profile is read, and phones with a failed required app or a profile in error, when they checked in within the last 30 days. The phone seen last comes first. The group says how many for which reason | If most are "not compliant", look in Intune under Compliance, Compliance policy settings, "Mark devices with no compliance policy assigned as": phones that no policy covers show as not compliant when it says so. Open a phone to see the policy |
| An error code shows as "Intune code 0x... see Intune" | The meaning of that code is not certain, so it is not explained | Look the code up in the Intune admin center under the app or profile of that device. **Copy details** lists it |
| A phone in Healthy has a ring, and the group says "not opened" or "not read lately" | Only the list was read for it, or its apps and profiles were read more than 10 minutes ago. That keeps the load on Intune low | Choose the phone: its details are read when opened |
| A phone looks different from the Intune admin center | The values are what Intune last heard at the phone's check-in | **Refresh this**, then compare with the device's page in Intune and report what differs |

## When the tenant asks for an administrator to approve the sign-in

TrackVice reads devices from Intune and needs the permission **DeviceManagementManagedDevices.Read.All** for Microsoft Graph Command Line Tools. Not every tenant has approved it. If you are a Global Administrator you can give it yourself during the sign-in. Otherwise the browser says that an administrator must approve the app, and TrackVice waits until the sign-in times out.

Approve it once for the whole organization. A Global Administrator, Privileged Role Administrator or Cloud Application Administrator can do it:

- **PIM.** If you hold one of those roles through Privileged Identity Management, activate it first, then sign in again in TrackVice and accept "Consent on behalf of your organization".
- **PowerShell.** Run `Install-Module Microsoft.Graph.Authentication -Scope CurrentUser` if the module is missing, then `Connect-MgGraph -TenantId contoso.onmicrosoft.com -Scopes "DeviceManagementManagedDevices.Read.All"`. Sign in as the administrator, tick "Consent on behalf of your organization" and accept.
- **Send it.** **Copy message to admin**, beside each Microsoft sign-in, puts a message with the link to approve it on the clipboard.

Afterwards everyone in the tenant can sign in to TrackVice without an administrator. Press Retry. "Grant admin consent" on the enterprise app's Permissions page does not add a permission that is not on its list.

## Longer answers

The tables above are short. These problems have more detail.

**The Existing account list in Hosted storage is empty.**
It says "This subscription has no storage accounts" and, under it, what Azure answered: the subscription, how many resource groups and storage accounts it found, and the account you are signed in as. Check two things. First, the subscription in the **Subscription** box and the **ID** line under it: it must be the one that holds the account. Pick another subscription if not. Second, your account needs **Reader** (or more) on that subscription, or Azure returns an empty list. If the subscription is in another tenant, enter that tenant in **Azure tenant** and sign in again.

**"Your account may not create the resource group …" or "not authorized … resourcegroups/write".**
You chose **New account**, and your account cannot make the resource group. Either the box shows the wrong subscription (check the ID line), or you lack **Contributor** or **Owner** on it. Ask an Owner of the subscription to give the role, or choose **Existing account** instead: that makes no resource group, and needs only **Storage Account Contributor** on the account.

**Update the agents says "The devices did not get it: latest.json … is signed with another update signature than the one on this PC".**
The version in Hosted storage was signed with a different update signature, often from the first PC, so devices would refuse what this PC makes. Do not make a new update signature: that would break every customer code. Press **Get my setup from the vault** in Update the agents (see [Same setup on every PC](REFERENCE.md#same-setup-on-every-pc)), or run Update the agents on the first PC.

**Agents never update, and Overview says "update here".**
A customer made with its own storage account or a share checks that place for updates, not Hosted storage. Open **Customers > Update the agents…** (in the new layout **More > Update the agents…** on a customer's card): it lists every place the agents check, what is there now and whether this PC can write there. For a place without write access, press **Add a link** and paste a link with Read, Create and Write for that container, then press **Update the agents**. See [Update locations](AGENT.md#update-locations).

**No names from Intune.**
Names come from the customer in use, so choose that customer and run **Devices > Names from Intune** for its tenant. Sign in with an account of that tenant and give consent when it asks. Each switch needs its own permission, and a lookup without it fails alone while the others still work. If the sign-in is stale, use **Settings > Intune / cloud > Intune sign-in > Sign out** and try again.

**The update is refused while you follow a deployment.**
TrackVice says "It is not installed while TrackVice follows a deployment on this device, because the update restarts TrackVice." Update when the deployment is done, or download it and install it on another PC.

**The browser sign-in never finishes, or Microsoft shows `AADSTS50011` in the browser.**
Microsoft shows this error in the browser and does not send it back to TrackVice, so TrackVice only sees a timeout after 3 minutes. It means the app registration you set as Client ID has no redirect URI `http://localhost`. Add it under Authentication > Mobile and desktop applications, or choose **Sign in with a code instead**, or set **Settings > Intune / cloud > Sign in with** to A code.

**Something else.** Look in [AGENT.md, Troubleshooting](AGENT.md#troubleshooting). It lists the messages of the platform script, the agent and Set up a customer, and what each one means.
