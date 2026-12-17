# Roadmap

What is planned for the next version of TrackVice.

Everything released so far is in CHANGELOG.md (latest: TrackVice 3.0.2).

## In the next release: version and updates on the Start page

The same in every Vice tool: LogVice, TrackVice, PolicyVice, PxeVice, NotifyVice and PackVice.

- **The installed version on the Start page.** A small card on the Start page, in both layouts, shows the version that is installed and its build date, for example "Installed: 3.1.0, 16 December 2026".
- **A check when TrackVice opens.** TrackVice asks GitHub for the latest release as soon as it opens, and the card shows the answer: "Checking for updates…", "Up to date", "3.2.0 is ready" with **Update** and **What's new**, "GitHub could not be reached" with **Check again**, or "The update check is turned off by your organization".
- **The same rules as today.** Only published releases, no pre-releases. The setting and the policy `DisableUpdateCheck` still turn the check off, and the check every 6 hours while TrackVice is open stays. Nothing about you or the PC is sent.
- **One shared part.** The card is made once and used in all the Vice tools, so it looks and works the same everywhere.

## Next release: version and update status on the start page

The start page shows which version is installed and whether it is the newest one, in the same place and with the same words in every Vice app: LogVice, TrackVice, PolicyVice, PxeVice, NotifyVice and PackVice.

- **A version card on the start page** (Home, and the Overview in the classic layout): the installed version, whether it is the MSI or the exe, and the update state in one line: *Checking for updates*, *Up to date, checked at 08:41*, *3.1.0 is available* with **Install** and **What's new**, *Could not check* (offline, with **Retry**), or *Update check turned off* (in Settings or by policy).
- **The check starts the moment the app opens**, not after a delay, and the card shows the answer as soon as it comes. While the app is open it still checks every 6 hours. It sends nothing but the request for the latest release.
- **Check now** on the card.
- **One shared card**: the same code and texts in every app, so a fix in one reaches the others.
- It respects `DisableUpdateCheck` and `DisableUpdateInstall`, and stays quiet on the command line, in screenshot and demo runs, as SYSTEM, in Windows PE and during setup, as the update check does today.

## 1. First use in a few minutes: Quick start

A first-time user goes from install to watching a first deployment in four steps, with no choices that have a good default.

- **Step 0, nothing to set up.** On first start the page offers "Follow this device now": TrackVice follows the deployment on the PC it runs on, with no sign-in and no storage. This works today and is made the first thing you see.
- **Step 1, sign in once** with your Microsoft work account ("Sign in with Microsoft" on the page and in the header). One sign-in is used for Azure, your Key Vault and Intune, and is kept on the PC, encrypted for your Windows account, until you sign out.
- **A setup you made on another PC is found by itself.** After the sign-in TrackVice looks for your Key Vault in your subscriptions. When it finds your setup there, it shows what it found (Hosted storage, the update key, the customers) and one button: **Use this setup**. Nothing is changed in Azure or Intune, and Step 2 and 3 are skipped.
- **Step 2, one button: Set up everything.** TrackVice makes what is needed in order and shows each part as it is done: the storage account (resource group, containers, lifecycle rule, access policies), the update key, the first published version, the customer with its container and links, and the customer code. The only questions are the subscription, the customer name and the Intune device group, each with a default.
- **Step 3, add the script.** TrackVice adds the platform script to Intune and assigns it to the group (or copies the task sequence step), and says what it did and where to see it.
- **Step 4, watch live.** The page opens the device list and says when the first device shows up.
- **Saved to your Key Vault at the end**, so the next PC you sign in on gets the same setup.
- **An account button in the header on every page**: your name and account. It opens a panel that says what the sign-in is used for (Hosted storage, the Key Vault, Intune for each customer, Intune names) with Ready, In sync or Needs consent, and buttons for Give consent, Switch account and Sign out. It replaces the separate sign-in buttons in the dialogs.
- **A checklist at the top** shows the missing role or consent for a step and who can give it, and the next step to do. Nothing is hidden: each part can still be set up by hand.

## 2. Upload link that can be revoked: a create-only SAS bound to a stored access policy

TrackVice-hosted storage is not the plan: the uploads stay in storage that you or the customer own. The upload link in the customer code becomes create-only: a SAS bound to the customer's stored access policy that can add files but not read, list, replace or delete them, so a customer code that leaks cannot change what devices uploaded, and **New links** stops it within 30 seconds without touching the other customers.

## 3. Signed files: no "unknown publisher" warning

Today the files are not code signed, so Windows SmartScreen and the UAC prompt warn about an unknown publisher.

- **Sign every file** that is released or published to storage: TrackVice.exe, TrackVice.msi, the agent and the PowerShell scripts, with a timestamp so the signature stays valid after the certificate expires.
- **Microsoft Artifact Signing** (formerly Trusted Signing) in Azure. It is a monthly fee, the keys stay in Azure, and the signature gives a base reputation in SmartScreen. Public Trust is open to organizations in the EU, but individual developers only in the USA and Canada, so the publisher must be a company (for example a consulting company, if it can and wants to be the publisher). The other choice is an OV code signing certificate from a certificate authority, which today must be kept on a hardware token or in a cloud HSM.
- **Signing in the build**, so no unsigned file is ever released, and a check in TrackVice that an update is signed by the same publisher before it is installed.
- **What it changes:** the publisher name is shown instead of "Unknown publisher". SmartScreen may still warn for a short time after the first signed release while reputation builds up. Files deployed by Intune or SCCM are not checked by SmartScreen, so devices are not affected either way.

## 4. PolicyVice for the agent from Hosted storage, signed

LogVice and PolicyVice for a device that is not this PC are done in 2.6.0: the agent sends an MDM pack with the MDM event logs and a PolicyVice snapshot, and the buttons under the finding open them. What is left:

- **PolicyVice reaches the device through Hosted storage, signed.** Today the agent uses a PolicyVice installed on the device, or downloads `PolicyVice.exe` from its GitHub release and checks it against that release's `SHA256SUMS.txt`. Publish agent update should also put PolicyVice.exe in Hosted storage with a manifest signed by your update key, and the agent should run only a copy whose signature checks out, the same protection its own updates have.
- **A file share or your own web server** as the place the devices send to gets the same: PolicyVice.exe and its signed manifest are published there too.

## 5. TrackVice Live, next steps

TrackVice Live is new in 2.8.0 ([docs/LIVE.md](docs/LIVE.md)). What comes after it:

- **Hosted storage.** Live view for customers whose data is in Hosted storage, once Hosted storage is offered again.
- **A QR code** in Share live view, for showing a device's link to the user at the PC. It needs a shorter link or an encoder of its own.
- **Time left from history.** The usual time and its range from the earlier deployments of the customer, published with the live view settings, so the page can say "usually 42 min" as TrackVice does.
- **A link code**, given separately by phone or text, for customers who do not want a link that works on its own in a mail.
- **Sign-in with Entra ID** instead of a link, for service desks that should see every device of a customer with their own account.
- **Exact statistics per deployment** on the page for all devices, from a small daily log of finished deployments, where today the page counts each device's latest deployment.

## 6. Hosted storage for new customers

Planned. Hosted storage, one storage account in your Azure for all your customers, is shown as coming later for new setups in 2.7.2. It is offered again when it is ready; PCs that have it set up keep using it until then.

Wishes are welcome: in TrackVice, Help > Suggest a feature, or [Discussions](https://github.com/Baldissera88/TrackVice/discussions).

## 7. TrackVice 3.0: a sidebar and a Reports page

The main window moves from buttons along the top to a fixed sidebar on the left that can fold to icons: Overview, Watch, Devices, Customers, Reports and Vice tools, with Settings and Help at the bottom. The top keeps the search (Ctrl+K) and one time range (for example Last 7 days) that every card on the page follows. A new Reports page gathers what is spread out today: the customer report, statistics per customer and profile, and exports. Cards get a "View all" link to the full list behind them.

The Vice look stays: the same colours as LogVice, PolicyVice and TrackVice Live, colour that means state (good, needs attention, failed) and not a kind of card, and no decoration that does not carry information. Mockups come first, before anything is built.
