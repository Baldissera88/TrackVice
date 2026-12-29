# Roadmap

What is planned for the next version of TrackVice.

Everything released so far is in CHANGELOG.md (latest: TrackVice 3.1.5).

## Signed files and support

First for customers: the release key that signs the list of hashes of each release (what it does: [docs/RELEASE.md](docs/RELEASE.md#the-release-key)), and then code signing ([below](#3-signed-files-no-unknown-publisher-warning)). What is supported today: [docs/SUPPORT.md](docs/SUPPORT.md).

## Mobile, next steps

Mobile is read only in 3.1. Planned next:

- **Sync now** for a phone, to ask Intune to check it in. It needs the write permission `DeviceManagementManagedDevices.PrivilegedOperations.All`, so it comes behind its own opt-in, and the page stays read only until it is turned on.
- **More explained error codes** for apps and profiles on Android and iOS/iPadOS.
- **Setting-level detail** for Settings catalog profiles, and the names of enrollment profiles.

## 1. First use in a few minutes: Quick start

A first-time user goes from install to watching a first deployment in four steps, with no choices that have a good default.

- **Step 0, nothing to set up.** On first start the page offers "Follow this device now": TrackVice follows the deployment on the PC it runs on, with no sign-in and no storage. This works today and is made the first thing you see.
- **Step 1, sign in once** with your Microsoft work account ("Sign in with Microsoft" on the page and in the header). One sign-in is used for Azure, your Key Vault and Intune, and is kept on the PC, encrypted for your Windows account, until you sign out.
- **A setup you made on another PC is found by itself.** After the sign-in TrackVice looks for your Key Vault in your subscriptions. When it finds your setup there, it shows what it found (Hosted storage, the update signature, the customers) and one button: **Use this setup**. Nothing is changed in Azure or Intune, and Step 2 and 3 are skipped.
- **Step 2, one button: Set up everything.** TrackVice makes what is needed in order and shows each part as it is done: the storage account (resource group, containers, lifecycle rule, access policies), the update signature, the first version for the devices, the customer with its container and links, and the customer code. The only questions are the subscription, the customer name and the Intune device group, each with a default.
- **Step 3, add the script.** TrackVice adds the platform script to Intune and assigns it to the group (or copies the task sequence step), and says what it did and where to see it.
- **Step 4, watch live.** The page opens the device list and says when the first device shows up.
- **Saved to your Key Vault at the end**, so the next PC you sign in on gets the same setup.
- **An account button in the header on every page**: your name and account. It opens a panel that says what the sign-in is used for (Hosted storage, the Key Vault, Intune for each customer, Intune names) with Ready, In sync or Needs consent, and buttons for Give consent, Switch account and Sign out. It replaces the separate sign-in buttons in the dialogs.
- **A checklist at the top** shows the missing role or consent for a step and who can give it, and the next step to do. Nothing is hidden: each part can still be set up by hand.

## 2. Upload link that can be revoked: a create-only SAS bound to a stored access policy

TrackVice-hosted storage is not the plan: the uploads stay in storage that you or the customer own. The upload link in the customer code becomes create-only: a SAS bound to the customer's stored access policy that can add files but not read, list, replace or delete them, so a customer code that leaks cannot change what devices uploaded, and **Make new links** stops it within 30 seconds without touching the other customers.

## 3. Signed files: no "unknown publisher" warning

Today the files are not code signed, so Windows SmartScreen and the UAC prompt warn about an unknown publisher.

- **Sign every file** that is released or published to storage: TrackVice.exe, TrackVice.msi, the agent and the PowerShell scripts, with a timestamp so the signature stays valid after the certificate expires.
- **Microsoft Artifact Signing** (formerly Trusted Signing) in Azure. It is a monthly fee, the keys stay in Azure, and the signature gives a base reputation in SmartScreen. Public Trust is open to organizations in the EU, but individual developers only in the USA and Canada, so the publisher must be a company (for example a consulting company, if it can and wants to be the publisher). The other choice is an OV code signing certificate from a certificate authority, which today must be kept on a hardware token or in a cloud HSM.
- **Signing in the build**, so no unsigned file is ever released, and a check in TrackVice that an update is signed by the same publisher before it is installed.
- **What it changes:** the publisher name is shown instead of "Unknown publisher". SmartScreen may still warn for a short time after the first signed release while reputation builds up. Files deployed by Intune or SCCM are not checked by SmartScreen, so devices are not affected either way.

## 4. PolicyVice for the agent from Hosted storage, signed

LogVice and PolicyVice for a device that is not this PC are done in 2.6.0: the agent sends an MDM pack with the MDM event logs and a PolicyVice snapshot, and the buttons under the finding open them. What is left:

- **PolicyVice reaches the device through Hosted storage, signed.** Today the agent uses a PolicyVice installed on the device or, only when that is turned on, downloads `PolicyVice.exe` from its GitHub release and checks it against that release's `SHA256SUMS.txt`. Update the agents should also put PolicyVice.exe in Hosted storage with a manifest signed by your update signature, and the agent should run only a copy whose signature checks out, the same protection its own updates have.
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
