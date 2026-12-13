# Quick start: from download to the first device

About 10 minutes, in one window. You need an account that may make things in Azure (the customer's subscription, or yours) and in the customer's Intune (see [What you need](#what-you-need)); TrackVice checks it for you after the sign-in.

## The short way

For Intune / Autopilot with the agent, from install to the first device seen:

1. [Download](https://github.com/Baldissera88/TrackVice/releases/latest) `TrackVice.msi` or `TrackVice.exe` and start it on your own PC.
2. On the first start, choose **Set up a customer**.
3. **Where**: **Azure**, then **Next**.
4. **Sign in**: sign in to the customer's Intune. Each line of "what your account can do" should say Ready; **Copy request** asks for what is missing. **Next**.
5. **Storage**: **Sign in** to Azure, then **Set up storage**.
6. **Customer**: type the name, then **Add the customer**.
7. **Devices**: **Intune / Autopilot**, then **A group you pick** with one test device in it, then **Add to Intune**.
8. Enroll or reset that test device with Autopilot. The **Done** page turns green when the device has sent its progress. Choose **Open the device list**.

Nothing in the list? Choose **30 d** at the top of the list, and see [Troubleshooting](TROUBLESHOOTING.md). Watching only the PC you are on needs none of this: choose **I just want to follow this PC**.

The rest of this page explains each step and its choices.

## 1. Download and start

[Download the latest release](https://github.com/Baldissera88/TrackVice/releases/latest): `TrackVice.msi`, or the portable `TrackVice.exe`. Start it on your own PC. SmartScreen warns the first time, because the files are not code signed.

## 2. Open Set up a customer

The first time, on a PC with nothing set up, TrackVice opens on one choice: **Set up a customer**. If you only want to watch the PC you are on, choose **I just want to follow this PC**.

<img src="images/trackvice-setup-first-start.png" width="620" alt="The first start: Set up a customer">

Later, on the welcome page, choose **Follow devices from my PC**, then **Customers** (or **My own organization**), then **Set up a customer**. It is also in the **Customers** menu, on the **Customers** page, on **Get started**, and in **Ctrl+K** when you type "set up". **Get started** (Devices > Get started) lists the same steps one at a time and ticks each one when it is done; its storage step starts with customer storage, through Set up a customer, with Hosted storage below it, greyed out as coming later.

Each step is one page. The button at the bottom right says what it does, such as **Set up storage**; Enter does the same. You can close the window at any time: it opens again where you stopped, and every step can run twice without making anything twice. Only names are kept for that, never a code, link or sign-in.

## 3. The steps

**Where.** Choose where the devices send their progress.

| Choice | Needs | You get |
|---|---|---|
| **Azure** (recommended) | An Azure subscription, the customer's or yours, where you may make a storage account | Every step and log line from each device, wherever it is, also during Autopilot at home |
| **A file share in your network** | A folder on a file server the devices can write to | The same, for devices on the company network: task sequences and Hybrid Autopilot |
| **No agent: Intune only** | An account that can read devices in Intune | What Intune reports about each Autopilot device. Nothing is installed |
| **Status through Intune** | Intune Remediations: Windows Enterprise E3 or E5, Microsoft 365 F3, E3 or E5, Education A3 or A5, or VDA | The status of each device's apps and setup steps, about once an hour. No storage, and nothing secret on the devices |

<img src="images/trackvice-setup-where.png" width="620" alt="Where should devices send their progress?">

**Sign in.** Each button opens your browser on the Microsoft sign-in page, often with no password or code on a PC joined to Entra ID. Azure and Intune are two apps at Microsoft, so there are two sign-ins. With customer storage (the default), this page signs in to the customer's Intune only, which gives the customer's tenant; the Storage step then signs in to Azure in that tenant. If your account is a guest in the customer's tenant, choose **Other tenant** and type the customer's domain. **Sign in with a code instead** shows a code to enter in the browser. Signing in changes nothing. For Azure, Microsoft shows the app name **Microsoft Azure PowerShell**; for Intune, **Microsoft Graph Command Line Tools**, or the name of your own app registration when one is set for the customer. That is expected: TrackVice uses Microsoft's own sign-in apps, so your tenant needs no app registration. Only approve a sign-in you started in TrackVice. TrackVice then shows **what your account can do**: each line is Ready, Missing or Checked later. For a missing role it names the exact role and who can give it, and **Copy request** puts that as a short message on the clipboard. If you only use SCCM task sequences, choose **Skip: I use a task sequence**: the Devices step then starts on the task sequence.

<img src="images/trackvice-setup-signin.png" width="620" alt="Sign in, and what your account can do">

**Storage.** First, where the devices' data is kept:

| Choice | What it is | Who holds the data |
|---|---|---|
| **Customer storage** (recommended, the default) | A storage account in the customer's own Azure, for this customer only: the container `trackvice` for the uploads, and `trackvice-agent` for the TrackVice versions, the agent settings and Collect diagnostics requests | The customer. Nothing of its devices goes to your Azure. The customer owns the data and pays for it: usually less than 1 USD or EUR a month |
| **Hosted storage** (coming later) | One storage account in your Azure that holds all your customers, each in a private container `tv-<customer>` | You: you keep every customer's data and are their data processor |

Hosted storage is coming later for new setups: the card is shown greyed out with **Coming later**, and customer storage is always chosen. A setup started with Hosted storage goes on with customer storage, and says so in one line. On a PC that has Hosted storage set up already, it can still be chosen, and everything made with it keeps working.

When the customer is your own organization (you chose **My own organization** on the welcome page, or the Intune sign-in is in the tenant of Hosted storage), the first choice reads **Your organization's storage (recommended)**, "a storage account in your own Azure, for your own devices", and the page names no customer.

*Customer storage.* **Sign in** signs in to Azure in the customer's tenant, the one of your Intune sign-in; without one (a task sequence only), type the customer's domain or tenant ID under **Tenant**. The account needs **Contributor** on a subscription there or on the resource group TrackVice uses, or **Storage Account Contributor** on a storage account that is there. A guest account works when the customer has given it the role. TrackVice suggests the first subscription (**Change** picks another) and shows whether your account may make the storage account there; when a role is missing, **Copy request** puts the request to the customer on the clipboard. It looks for the account first: the one this customer uses on this PC, one with the name TrackVice gives the customer, or one it made before (in `rg-trackvice` or an `rg-trackvice-…` group, or with a name that ends in `trackvice`) that no other customer uses. Hosted storage is never used for it. Otherwise it suggests a new account named after the customer, as the naming style says (Settings > Customers > Naming): on a new PC the Cloud Adoption Framework names, such as `stnorthwindtv01` in `rg-trackvice-northwind-weu`; on a PC that had customers before 2.8.2 the classic names, such as `northwindtrackvice` in `rg-trackvice`. The account gets the settings of Hosted storage: private, HTTPS only, TLS 1.2, no anonymous access, uploads deleted after 30 days. **Set up storage** makes it, publishes this TrackVice there, signed with the update key of this PC, and signs the links for the customer code with access policies. Run again for a customer whose code is on this PC, it makes no new links, so its devices keep sending. If the customer has no Azure subscription, they can make one in the Azure portal (pay as you go) and give you the role.

<img src="images/trackvice-setup-storage.png" width="620" alt="Storage: customer storage, found or made with sensible names">

*Names.* Before anything is made, the **Names** card shows the resource group and the storage account TrackVice will use, as the naming style suggests them (Settings > Customers > Naming). Each name can be edited and is checked as you type and for availability in Azure; a taken storage account name offers a free one (02, 03 and on), and what is there already is reused. The containers keep their names, because the agents find them by name. The names chosen are kept with the customer.

<img src="images/trackvice-setup-names.png" width="620" alt="The Names card: resource group, storage account and containers">

*Hosted storage* (a PC that has it set up). TrackVice looks for Hosted storage first: the one this PC uses, or one it made before. Otherwise it suggests a new storage account named after your organization, in the resource group `rg-trackvice`, with uploads deleted after 30 days. **Change** is there for the rare case. **Set up storage** makes it and publishes this TrackVice for the devices. Storage saved on this PC is checked first: if the account was deleted in Azure, the page says so and offers **Set up storage again** (it forgets the saved storage on this PC, then finds or makes one; the customers that used it need a new customer code) and **Look again** (after a restore in the Azure portal).

*A file share.* This step asks for the path instead, copies this TrackVice.exe there and copies the permission commands for the file server. The script for the devices pins the SHA-256 of that exact file; if TrackVice.exe on the share is changed later, TrackVice refuses to make the script and asks you to choose **Use this share** again.

**Customer.** The name, shown at the top of the device lists. The tenant comes from your Intune sign-in; without one, type the customer's domain (such as `contoso.onmicrosoft.com`) or its tenant ID, or leave it empty. With a file share nothing goes to Intune at this step: the name may have any letters (such as Nørdvind), and an Intune sign-in made elsewhere in TrackVice is not taken as the customer's tenant. When the main button cannot be pressed, the line next to it says why, such as "Answer the question above" or "Type a name". **Add the customer** makes the customer code: with the customer's own storage it holds the links of that account, and Publish agent update lists the account as the customer's update place; with Hosted storage, TrackVice first makes a private space for the customer there. For your own organization, use its name. If a customer of that name is kept with another tenant, or TrackVice cannot check its tenant, it stops and asks you to sign in again: it never puts a customer's script in another tenant. For a customer with no tenant yet, it first shows the tenant you signed in to, by name and ID, and asks **Is this the customer's tenant?** before anything is saved or added to it.

<img src="images/trackvice-setup-confirm.png" width="620" alt="Is this the customer's tenant?">

<img src="images/trackvice-setup-customer.png" width="620" alt="The customer">

**Every step** names the customer and where its devices send their progress at the top (such as `NørdvindTrackVice · file share \\NV-SCCM\TrackViceStorage$`), and ends with one sentence on what happens next. A file share customer never needs a customer code, and an Azure or web server customer never needs a share command.

**Devices.** One question: **How are your devices installed?** Each choice says what it needs and what happens.

| Choice | Needs | What happens |
|---|---|---|
| **Intune / Autopilot** | An Intune Administrator of the customer's tenant | The platform script **TrackVice agent** is added in Intune and assigned |
| **SCCM task sequence** | This PC can reach the SMS Provider of the site, and your Windows account may edit task sequences and packages | The package **TrackVice agent** is made on the site and two steps are added to the task sequence you pick, after you confirm. **Undo** puts it back |
| **Both** | Both of the above | Intune first, then the task sequence, each with its own done mark. Closed in between, the guide opens at the task sequence |
| **I do this later** | Nothing | The customer is saved and usable. **Customers** and **Check my setup** show what is missing |

<img src="images/trackvice-setup-devices.png" width="620" alt="How are your devices installed?">

*Intune / Autopilot.* A smaller choice under it says which devices get the script:

- **All Autopilot devices** (default): TrackVice makes the group **TrackVice - Autopilot devices**, or uses it, and assigns the script to it. Only devices enrolled in the last 24 hours install the agent; older ones are left alone. If a platform script of that name is there, TrackVice asks before it replaces its content. A dynamic group needs Entra ID P1.
- **A group you pick**: such as a few test devices. Good for the first days in a production tenant.
- **I add the script myself**: copy the script, or choose **Save the script (holds the code)**. TrackVice writes no file with the customer code unless you choose that; delete the file after you have added it to Intune.

With a file share, the page says plainly that a file share is only reached from your network: Autopilot devices on the internet cannot upload to it, so choose Azure or your own web server for those. **Go on with Intune** is for devices that are on your network during setup, such as Hybrid Autopilot in the office.

*SCCM task sequence.* Everything happens in this window; the main button does the next thing:

1. **Connect**: type the SMS Provider server (the one saved in **SMS Provider connection** is filled in). TrackVice asks once before it connects to a server this PC has not used, and reading changes nothing.
2. **Make the package** (or **Update the package** when it holds an older TrackVice): the source folder suggested is a folder of its own on the site server, never the upload share, since devices write there. Tick the distribution point groups. For an Azure or web server customer the customer code goes into a file in the package, so it is not in `smsts.log` (the page says who can still read it); for a file share customer the steps name the share and nothing secret goes into the package. A file share customer also gets the `icacls` line for the network access account, which uploads in Windows PE.
3. Pick the task sequence. The page shows the two steps in plain words and the exact command (a customer code is masked; **Copy** copies it whole).
4. **Add the steps**: TrackVice shows what changes and asks first, keeps a copy of the task sequence and offers **Undo**.

If this PC cannot reach the site, add the steps in the console with the command on the page and choose **I add the steps by hand**. The task sequence window (Advanced > Add the agent to a task sequence) does the same with more choices, such as moving the package or the code in the command line.

<img src="images/trackvice-setup-ts.png" width="620" alt="The task sequence part: package, task sequence and the two steps">

*Both.* The Intune part first, then the task sequence part on the same page, each with its own done mark.

<img src="images/trackvice-setup-both.png" width="620" alt="Both: Intune done, the task sequence now">

*Adding the other way later.* **Settings > Customers** shows on each row how its devices are set up, in words, such as "Intune: script assigned to TrackVice - Autopilot devices", "Task sequence: Deploy Windows 11 x64 Enterprise" or "Not set up yet". It comes from what this PC set up (the guide and the task sequence window), and, when you are signed in to that tenant in TrackVice, a quick look at Intune. **Add Intune** and **Add a task sequence** (only the missing ones) open the guide at that part for that customer. What is there is found and used, never made twice. **Check my setup** has a line per way with the same button.

<img src="images/trackvice-setup-customers.png" width="620" alt="Customers: how the devices of each customer are set up">

**Done.** One checklist per way with green marks, with links to the Azure portal and the Intune admin center, the customer code and the script with **Copy**, and how to test with one device for the way you chose (for a task sequence: start it on one device; it shows here within a minute of Partition Disk). **Settings > Customers > Customer code…** shows the code and the script again later. The card at the top waits for the first device and turns green when it has sent its progress. Then choose **Open the device list**.

<img src="images/trackvice-setup-done.png" width="620" alt="Done: the first device is here">

<img src="images/trackvice-setup-share-ts-done.png" width="620" alt="Done with a file share and a task sequence: waiting for the first device">

With **Status through Intune**, the Devices step adds the remediation **TrackVice status** instead of the agent, and the last page says to **test on one device first**: devices report about once an hour, but Intune may pass new statuses on less often, so follow one device for three hours as [The test on one device](WITHOUT-AZURE.md#the-test-on-one-device) describes. The next sign-in to the Autopilot list may ask for one more permission, to read remediations.

<img src="images/trackvice-setup-status-done.png" width="620" alt="Done with Status through Intune: test on one device first">

## 4. Test with one device

Enroll or reset one device with Autopilot (in the group you picked), or run the task sequence on one test device. Intune can take a few minutes to hand out the script. The device shows up in **Devices > Devices with the TrackVice agent** during its setup.

After the first device, a small **What next** bar offers the rest: publish updates, share the setup with a colleague through your Key Vault, collect diagnostics from a device, and the customer report. **Hide** puts it away for good.

<img src="images/trackvice-setup-what-next.png" width="620" alt="What next, after the first device">

## Check my setup

For a customer that exists, **Check** on its row in **Customers** (or **Ctrl+K** "check") reads its setup and shows one line per part: OK, Soon or Fix, each with the one button that fixes it. It looks at whether the customer's storage (its own storage account, Hosted storage, the file share or your own web server) can be read, when the customer code stops working, whether the agent links can be stopped and whether the script in Intune still has the agent link from before **New agent links**, the version published for the devices and the versions they run, the last device heard from, and, after a sign-in, whether the script is in Intune, runs as System and is assigned only to devices (exclusions are kept when you fix it). Checking changes nothing.

*The version for the devices* reads "The devices get TrackVice X; this PC runs Y". When X is older, its exe is missing, or `agent/latest.json` is signed with another update key, **Publish** puts this TrackVice where this customer's agents read updates, signed with this PC's update key (it asks first for another key). A newer version is never replaced.

*The script's name.* From 2.8.1 the platform script is called `TrackVice agent · <customer>`, with a description that names the customer and its storage account. A script from before, called `TrackVice agent`, is still found; the guide gives the customer's own script the new name and description (never new content or assignments without asking), and Check my setup offers **Rename**.

*Two customers on the same devices.* When two customers in one tenant have TrackVice scripts assigned to the same group, a device runs both and sends to whichever ran first. Check my setup and the customer's row in **Customers** warn: "Northwind and Northwind Test both send their agent to the same devices (the group NW Test devices). Remove one script or change its group (TrackVice agent · Northwind or TrackVice agent · Northwind Test).", with a button that opens the platform scripts in Intune. It comes from what this PC set up; with a sign-in to that tenant, Check my setup reads both scripts' assignments in Intune first.

*Devices and clocks.* From 2.9 Check my setup also says whether the Intune sign-in is to the customer's tenant (with **Sign in again** when it is not; the Intune lines are then not read), which devices stopped sending in the middle of a deployment, which devices have a clock that is off against the storage's clock, and whether this PC's clock is off against Azure's (**Date and time** opens the Windows setting). A line that could not be read says it was not checked. **Fix all** runs the fixes that need no choice (publish, rename the script, remove user assignments) after one question.

<img src="images/trackvice-check-setup-lines.png" width="620" alt="Check my setup: the customer's tenant, a device that stopped sending during a deployment, a device clock that is off and this PC's clock">

<img src="images/trackvice-check-agent-version.png" width="620" alt="Check my setup: the devices get an older TrackVice than this PC runs, and two customers' scripts reach the same devices">

<img src="images/trackvice-setup-check.png" width="620" alt="Check my setup">

## Remove a customer

**Remove…** on a customer's row in **Customers** reads what TrackVice made for it and shows it with a switch per item: the links in its storage (they stop first), live view, the storage account and `rg-trackvice` it made (offered only when they hold nothing else, with the containers and their sizes; not ticked), the platform script, remediation and group in Intune (the group only when TrackVice made it and nothing else uses it, with its member count), the steps and package in Configuration Manager, and what this PC keeps. Sign in to Intune and to the customer's Azure first, and press **Read again**; what cannot be reached is listed as steps by hand. **Next** shows what is deleted in Azure and Intune and asks you to type the customer's name. Then each step shows its result; **Retry** runs the ones that failed, and **Copy** takes the report. Installed agents stop uploading and remove themselves when their time is up; the window has the script to remove them at once through Intune.

<img src="images/trackvice-remove-customer.png" width="620" alt="Remove a customer: what is there, with a switch per item">

To leave TrackVice altogether, **Settings > Data and privacy > Remove TrackVice from this PC** removes the customers you choose, Hosted storage with the same rules, and everything TrackVice keeps on this PC, then tells you how to uninstall it.

## When something fails

The page says what happened, why, and the one thing to do, with **Retry**. Retry is safe: what was made is found and used, not made again. When the sign-in has expired it offers **Sign in again** instead. When the storage account's name cannot be found while Microsoft's sign-in service can, the page says the storage account does not exist, rather than blaming the connection, and offers **Set up storage again**.

<img src="images/trackvice-setup-error.png" width="620" alt="A failure with what to do and Retry">

For problems after the setup, such as an empty device list or an agent on an old version, see [Troubleshooting](TROUBLESHOOTING.md).

## What you need

| For | Role | Who gives it |
|---|---|---|
| Customer storage (the default) | **Contributor** on a subscription of the customer, or on the resource group TrackVice uses (shown on the **Names** card); **Storage Account Contributor** for an account that is there. Your own account, or a guest account in the customer's tenant | An Owner of the customer's subscription: Azure portal > the subscription > Access control (IAM) > Add role assignment |
| Hosted storage | **Contributor** on your subscription | An Owner of the subscription, in the same way |
| The platform script and the group | **Intune Administrator**, or an Intune role that can add and assign platform scripts | A Global Administrator or Privileged Role Administrator |
| Consent, once per tenant | `DeviceManagementScripts.ReadWrite.All` and `Group.ReadWrite.All` for Microsoft Graph Command Line Tools | A Global Administrator, Privileged Role Administrator, Cloud Application Administrator or Application Administrator |
| No agent: Intune only | An Intune role that can read devices, and `DeviceManagementManagedDevices.Read.All` | As above |
| Status through Intune | The Remediations licence above, and the same Intune role and consent as the script | As above |

The full table is in [Permissions](../README.md#permissions).

## Advanced

The separate windows are still there, under **Advanced** on the first page of Set up a customer: Hosted storage, Add customer, New customer with links, Add the agent to a task sequence, Your own web server, and Publish TrackVice to the devices. Hosted storage and Add customer are greyed out as coming later on a PC that has no Hosted storage. They offer what the guided window leaves out, such as an alert link, or keeping no account key of Hosted storage on this PC. The [agent guide](AGENT.md) describes each of them.

## Words used

The same word means the same thing in every window.

| Word | Meaning |
|---|---|
| **Agent** | `TrackVice.exe` running on a device as a scheduled task. It sends the device's progress and updates itself. |
| **Customer storage** | A storage account in the customer's own Azure subscription, for that customer only, the default in Set up a customer: container `trackvice` for the uploads, and `trackvice-agent` for TrackVice, the agent settings and Collect diagnostics requests. The customer holds the data. |
| **Hosted storage** | The one Azure storage account in your own subscription that holds all your customers. Coming later for new setups; a PC that has it set up keeps using it. It holds TrackVice for the devices (container `trackvice-agent`) and one private container per customer (`tv-<customer>`). The data of every customer that uses it is in your subscription. |
| **File share** | A folder on a file server used instead of Azure storage, for devices on the company network. |
| **Customer** | One tenant you follow devices in. Your own organization is a customer too. |
| **Customer code** | One line that starts with `tv1:` and tells the agent where to upload and where to get updates. It holds an upload link, so keep it like a password. |
| **Script for the devices** | The PowerShell script with the customer code in it, `Install-TrackViceAgent-<customer>.ps1`. In Intune it is the platform script **TrackVice agent · <customer>** (**TrackVice agent** before 2.8.1). |
| **Update key** | A key made on this PC that signs the TrackVice versions the devices accept. It is not the account key of the storage. |
| **Publish** | Put this version of TrackVice where the agents read updates: Hosted storage, each customer storage and each share. Set up storage does it the first time; Publish agent update lists every place. |
| **Device list** | **Devices > Devices with the TrackVice agent**, with the customer chosen at the top. |
| **Your own web server** | A web server of the customer's own, such as nginx, that the agents upload to instead of Azure (**Customers > Manage customers… > Own web server…**). TrackVice, its updates and Collect diagnostics still go through Hosted storage. |
| **Status through Intune** | The Intune remediation **TrackVice status**: no agent, one status line per device about once an hour (**Intune status…** on a customer's row). |
| **Agent links** | The links in every customer code that the agents read updates and Collect diagnostics requests with. **New agent links** in **Settings > Hosted storage and agents** makes links that can be stopped; then the script of each customer must be updated. |
