# Quick start: from download to the first device

**The fastest first look takes about 3 minutes and installs nothing.** Start TrackVice, open **Devices > Intune / cloud > Autopilot in Intune** (in the new layout: the **Devices** page, then **Intune list…**) and sign in with an account that can read devices in Intune. You see the Autopilot devices Intune is setting up, as Intune reports them: a few minutes behind the device, and without log lines. Nothing is installed and nothing is changed. The first sign-in in a tenant may need an administrator to approve Microsoft's sign-in app once: **Copy message to admin** gives you the text to send.

**Then the agent**, a small program on each new device, for every step and log line, live. That is the rest of this page: about 10 minutes, in one window, once you have the roles. Getting them from the customer can take days, so ask first. You need an account that may make things in Azure (the customer's subscription, or yours) and in the customer's Intune (see [What you need](#what-you-need)); TrackVice checks it for you after the sign-in.

## The short way

For Intune / Autopilot with the agent, from install to the first device seen:

1. [Download](https://github.com/Baldissera88/TrackVice/releases/latest) `TrackVice.msi` or `TrackVice.exe` and start it on your own PC.
2. On the first start, choose **Set up a customer**. To look first, choose **Sign in and see your Autopilot devices** or **Look around (demo)**.
3. **Where**: **Azure**, then **Next**. Missing a role? **Copy request to the customer** puts everything you need from them in one message.
4. **Sign in**: sign in to the customer's Intune. Each line of "what your account can do" should say Ready; **Copy request** asks for what is missing. **Next**.
5. **Storage**: **Sign in** to Azure, then **Set up storage**.
6. **Customer**: check the name (the tenant's is filled in), then **Save the customer**.
7. **Devices**: **Intune / Autopilot**, then **A group you pick** with one test device in it, then **Add to Intune**.
8. Enroll or reset that test device with Autopilot. The **Done** page turns green when the device has sent its progress. Choose **Open the device list**.

Nothing in the list? Choose **30 d** at the top of the list, and see [Troubleshooting](TROUBLESHOOTING.md). Watching only the PC you are on needs none of this: choose **I just want to follow this PC**.

The classic and the new layout have the same window. In both, **Customers > Set up a customer** opens it.

The rest of this page explains each step and its choices.

## 1. Download and start

[Download the latest release](https://github.com/Baldissera88/TrackVice/releases/latest): `TrackVice.msi`, or the portable `TrackVice.exe`. Start it on your own PC. SmartScreen warns the first time, because the files are not code signed.

## 2. Open Set up a customer

The first time, on a PC with nothing set up, TrackVice opens on **Set up a customer**, with two quick looks under it: **Sign in and see your Autopilot devices** (nothing is installed) and **Look around (demo)**. If you only want to watch the PC you are on, choose **I just want to follow this PC**.

<img src="images/trackvice-setup-first-start.png" width="620" alt="The first start: Set up a customer">

Later, choose **Customers > Set up a customer**: in the classic layout it is in the **Customers** menu in the header, in the new layout on the **Customers** page. It is also in **Help > Get started**, and in **Ctrl+K** when you type "set up". **Help > Get started** lists the steps and ticks each one when TrackVice sees it is done.

Each step is one page. The button at the bottom right says what it does, such as **Set up storage**; Enter does the same. You can close the window at any time: it opens again where you stopped, and every step can run twice without making anything twice. Only names are kept for that, never a code, link or sign-in.

## 3. The steps

**Where.** Choose where the devices send their progress. Every choice is a place you or the customer own; there is no TrackVice service in between ([Runs inside your own environment](YOUR-ENVIRONMENT.md)).

| Choice | Needs | You get |
|---|---|---|
| **Azure** (recommended) | An Azure subscription, the customer's or yours, where you may make a storage account | Every step and log line from each device, wherever it is, also during Autopilot at home |
| **A file share in your network** | A folder on a file server the devices can write to | The same, for devices on the company network: Hybrid Autopilot and task sequences |
| **No agent: Intune only** | An account that can read devices in Intune | What Intune reports about each Autopilot device. Nothing is installed |
| **Status through Intune** | Intune Remediations: Windows Enterprise E3 or E5, Microsoft 365 F3, E3 or E5, Education A3 or A5, or VDA | The status of each device's apps and setup steps, about once an hour. No storage, and nothing secret on the devices |

Under the chosen card, **You need** says what has to be there before you start: the approval of the sign-in app, the Intune role and, for Azure, the Azure role. **Copy request to the customer** puts all of it in one message: the link that approves the sign-in app, the Intune role, the Azure role, and the two Azure PowerShell lines an Owner runs to make a resource group and give the role on it only.

<img src="images/trackvice-setup-where.png" width="620" alt="Where should devices send their progress?">

**Sign in.** Each button opens your browser on the Microsoft sign-in page, often with no password or code on a PC joined to Entra ID. Azure and Intune are two apps at Microsoft, so there are two sign-ins. The first time in a tenant, an administrator may have to approve the sign-in app once: **Copy message to admin** is beside every Microsoft sign-in from the start, and puts the link to approve it on the clipboard. With customer storage (the default), this page signs in to the customer's Intune only, which gives the customer's tenant; the Storage step then signs in to Azure in that tenant. If your account is a guest in the customer's tenant, choose **Other tenant** and type the customer's domain. Got a role just now, or signed in with the wrong account? **Sign in again** asks which account to use. For a customer that is in your list already (**Add the agent**), TrackVice signs in to that customer's tenant and stops here, before anything is made, when you signed in to another one. **Sign in with a code instead** shows a code to enter in the browser. Signing in changes nothing. For Azure, Microsoft shows the app name **Microsoft Azure PowerShell**; for Intune, **Microsoft Graph Command Line Tools**, or the name of your own app registration when one is set for the customer. That is expected: TrackVice uses Microsoft's own sign-in apps, so your tenant needs no app registration. Only approve a sign-in you started in TrackVice. TrackVice then shows **what your account can do**: each line is Ready, Missing or Checked later. For a missing role it names the exact role and who can give it, and **Copy request** puts that as a short message on the clipboard. The sign-in step also has a switch, **Phones and tablets**, off by default. Turn it on to also read the Android and iOS/iPadOS devices of the customer on the [Mobile page](REFERENCE.md#phones-and-tablets-mobile): the sign-in then asks for two more read permissions (apps and configuration), "What your account can do" checks them, and the Done step says so. Leave it off if you only follow Windows devices; Mobile asks again when it is first opened. If you only use SCCM task sequences, choose **Skip: I use a task sequence**: the Devices step then starts on the task sequence.

<img src="images/trackvice-setup-signin.png" width="620" alt="Sign in, and what your account can do">

**Storage.** The devices' data is kept in **customer storage**: a storage account in the customer's own Azure, for this customer only. It has the container `trackvice` for the uploads, and `trackvice-agent` for the TrackVice versions, the agent settings and Collect diagnostics requests. The customer holds the data, so nothing of its devices goes to your Azure. The customer owns the data and pays for it: usually less than 1 USD or EUR a month.

When the customer is your own organization (you chose **My own organization** under **More choices > Follow devices from my PC**), every step says "your organization's" instead of the customer's.

**Sign in** signs in to Azure in the customer's tenant, the one of your Intune sign-in; without one (a task sequence only), type the customer's domain or tenant ID under **Tenant**. The account needs **Contributor** on a subscription there or on the resource group TrackVice uses, or **Storage Account Contributor** on a storage account that is there. A guest account works when the customer has given it the role. TrackVice suggests the first subscription and says in one sentence what will be made: the storage account, its resource group, the region, the subscription and how long uploads are kept. **Change…** opens the settings behind that sentence: the subscription, the storage account, the resource group, the region, how long sessions, logs and live view summaries are kept, and the names. The page also shows whether your account may make the storage account there; when a role is missing, **Copy request to the customer** puts the request on the clipboard. A role on a resource group that already exists is enough: TrackVice then puts the account in that group and makes no group. The page also says when the subscription does not have `Microsoft.Storage` registered, when your account may read that. It looks for the account first: the one this customer uses on this PC, or one it made before. Otherwise it suggests a new account named after the customer, such as `stnorthwindtv01` in `rg-trackvice-northwind-weu` (the Cloud Adoption Framework names; the other styles are in [REFERENCE.md](REFERENCE.md#names-of-storage-accounts)). Nobody can read the account without a link, a key or a role on it. Its address can be reached from the internet, because devices at home must reach it. It takes HTTPS only, TLS 1.2 or later and no anonymous access, and uploads are deleted after 30 days. **Set up storage** makes it, publishes this TrackVice there, signed by this PC, and signs the links for the customer code with access policies. Run again for a customer whose code is on this PC, it makes no new links, so its devices keep sending. If the customer has no Azure subscription, they can make one in the Azure portal (pay as you go) and give you the role.

<img src="images/trackvice-setup-storage.png" width="620" alt="Storage: customer storage, found or made with sensible names">

*Names.* The suggested names are behind **Change…**, on the card **Names**. **Change names** shows the resource group and the storage account TrackVice will use. Each name can be edited and is checked as you type and for availability in Azure; a taken storage account name offers a free one (02, 03 and on), and what is there already is reused. The names open by themselves when one is taken. The containers keep their names, because the agents find them by name. The names chosen are kept with the customer.

<img src="images/trackvice-setup-names.png" width="620" alt="The Names card: resource group, storage account and containers">

*A file share.* This step asks for the path instead, copies this TrackVice.exe there and copies the permission commands for the file server. **Check now** writes a small test file in the folder and deletes it again, before anything is copied: it tells whether your PC can write there. It cannot tell what the devices may do. They write as their computer account (the agent runs as SYSTEM), and in Windows PE as the network access account of the site, and both need the rights the permission commands give; a first device shows that they have them. The script for the devices pins the SHA-256 of that exact file; if TrackVice.exe on the share is changed later, TrackVice refuses to make the script and asks you to choose **Use this share** again.

**Customer.** The name, shown at the top of the device lists. It is filled in with the name of the tenant you signed in to, such as Northwind Traders, ready to accept or change. When a customer in your list already has this tenant (or, with a file share, this share), the page says so first: **This is Northwind's tenant.** **Use Northwind** adds what you set up here to that customer, and is the answer in almost every case; **Make a separate one** is for two customers that really share a tenant, such as test and production. The same question comes when a customer called Default holds nothing but the SCCM server you connected to before you had a customer. The tenant comes from your Intune sign-in; without one, type the customer's domain (such as `contoso.onmicrosoft.com`) or its tenant ID, or leave it empty. With a file share nothing goes to Intune at this step: the name may have any letters (such as Nørdvind), and an Intune sign-in made elsewhere in TrackVice is not taken as the customer's tenant. When the main button cannot be pressed, the line next to it says why, such as "Answer the question above" or "Type a name". **Save the customer** makes the customer code: it holds the links of the customer's storage account, and Update the agents lists the account as the customer's update place. For your own organization, use its name. If a customer of that name is kept with another tenant, or TrackVice cannot check its tenant, it stops and asks you to sign in again: it never puts a customer's script in another tenant. For a customer with no tenant yet, it first shows the tenant you signed in to, by name and ID, and asks **Is this the tenant of** that customer, with **Yes, it is**, before anything is saved or added to it.

<img src="images/trackvice-setup-confirm.png" width="620" alt="Is this the customer's tenant?">

<img src="images/trackvice-setup-customer.png" width="620" alt="The customer">

<img src="images/trackvice-setup-same.png" width="620" alt="This is the tenant of a customer in your list: use it, or make a separate one">

**Every step** names the customer and where its devices send their progress at the top (such as `NørdvindTrackVice · file share \\NV-SCCM\TrackViceStorage$`), and ends with one sentence on what happens next. A file share customer never needs a customer code, and an Azure or web server customer never needs a share command.

**Devices.** One question: **How are your devices installed?** Each choice says what it needs and what happens.

| Choice | Needs | What happens |
|---|---|---|
| **Intune / Autopilot** | An Intune Administrator of the customer's tenant | The platform script **TrackVice agent · <customer>** is added in Intune and assigned |
| **SCCM task sequence** | This PC can reach the SMS Provider of the site, and your Windows account may edit task sequences and packages | The package **TrackVice agent** is made on the site and two steps are added to the task sequence you pick, after you confirm. **Undo** puts it back |
| **Both** | Both of the above | Intune first, then the task sequence, each with its own done mark. Closed in between, the guide opens at the task sequence |
| **I do this later** | Nothing | The customer is saved and usable. **Customers** and **Check my setup** show what is missing |

<img src="images/trackvice-setup-devices.png" width="620" alt="How are your devices installed?">

*Intune / Autopilot.* A smaller choice under it says which devices get the script:

- **All Autopilot devices** (default): TrackVice makes the group **TrackVice - Autopilot devices**, or uses it, and assigns the script to it. Only devices enrolled in the last 24 hours install the agent; older ones are left alone. If a platform script of that name is there, TrackVice asks before it replaces its content. A dynamic group needs Entra ID P1.
- **A group you pick**: such as a few test devices. Good for the first days in a production tenant. The search is right under it.
- **I add the script myself**: copy the script, or choose **Save the script (holds the code)**. TrackVice writes no file with the customer code unless you choose that; delete the file after you have added it to Intune.

With a file share, the page says plainly that a file share is only reached from your network: Autopilot devices on the internet cannot upload to it, so choose Azure or your own web server for those. **Go on with Intune** is for devices that are on your network during setup, such as Hybrid Autopilot in the office.

*SCCM task sequence.* Everything happens in this window; the main button does the next thing:

1. **Connect**: type the SMS Provider server (the one saved in **SMS Provider connection** is filled in). TrackVice asks once before it connects to a server this PC has not used, and reading changes nothing.
2. **Make the package** (or **Update the package** when it holds an older TrackVice): the source folder suggested is a folder of its own on the site server, never the upload share, since devices write there. Tick the distribution point groups. For an Azure or web server customer the customer code goes into a file in the package, so it is not in `smsts.log` (the page says who can still read it); for a file share customer the steps name the share and nothing secret goes into the package. A file share customer also gets the `icacls` line for the network access account, which uploads in Windows PE.
3. Pick the task sequence. The page shows the two steps in plain words and the exact command (a customer code is masked; **Copy** copies it whole).
4. **Add the steps**: TrackVice shows what changes and asks first, keeps a copy of the task sequence and offers **Undo**.

If this PC cannot reach the site, the page has the whole way by hand: **Save the package files…** puts TrackVice.exe and, for an Azure customer, the file with the customer code in a folder you pick; make a package named TrackVice agent from that folder in the SCCM console, add the two steps with the command on the page, and choose **I add the steps by hand**. The window **Agent in a task sequence** (More on the customer's card, or Ctrl+K) does what the page does with more choices, such as moving the package or the code in the command line.

<img src="images/trackvice-setup-ts.png" width="620" alt="The task sequence part: package, task sequence and the two steps">

*Both.* The Intune part first, then the task sequence part on the same page, each with its own done mark.

<img src="images/trackvice-setup-both.png" width="620" alt="Both: Intune done, the task sequence now">

*Adding the other way later.* **Customers** shows on each row how its devices are set up, in words, such as "Intune: script assigned to TrackVice - Autopilot devices", "Task sequence: Deploy Windows 11 x64 Enterprise" or "Not set up yet". In the new layout, a customer whose devices have no way yet and none of which has been seen lately says **Not finished** on its card. It comes from what this PC set up (the guide and the task sequence window), and, when you are signed in to that tenant in TrackVice, a quick look at Intune. **Add Intune** and **Add a task sequence** (only the missing ones) open the guide at that part for that customer. What is there is found and used, never made twice. **Check my setup** has a line per way with the same button.

<img src="images/trackvice-setup-customers.png" width="620" alt="Customers: how the devices of each customer are set up">

**Done.** One checklist per way with green marks, with links to the Azure portal and the Intune admin center, the customer code and the script with **Copy**, and how to test with one device for the way you chose (for a task sequence: start it on one device; it shows here within a minute of Partition Disk). **Customer code…** (**More** on the customer in **Customers**) shows the code and the script again later. The card at the top waits for the first device, says how long it has waited and what is normal, and turns green when it has sent its progress. **Open the device list** works at any time, and **Set up another customer** starts without the sign-ins and the tenant of this one. To test without waiting for Intune, **Copy test command** copies a command to run in PowerShell as administrator on a test PC or VM, in the folder with TrackVice.exe; it holds the customer code.

<img src="images/trackvice-setup-done.png" width="620" alt="Done: the first device is here">

<img src="images/trackvice-setup-share-ts-done.png" width="620" alt="Done with a file share and a task sequence: waiting for the first device">

With **Status through Intune**, the Devices step adds the remediation **TrackVice status** instead of the agent, and the last page says to **test on one device first**: devices report about once an hour, but Intune may pass new statuses on less often, so follow one device for three hours as [The test on one device](WITHOUT-AZURE.md#the-test-on-one-device) describes. The next sign-in to the Autopilot list may ask for one more permission, to read remediations.

<img src="images/trackvice-setup-status-done.png" width="620" alt="Done with Status through Intune: test on one device first">

## 4. Test with one device

Enroll or reset one device with Autopilot (in the group you picked), or run the task sequence on one test device. Intune can take a few minutes to hand out the script. The device shows up in **Devices > Devices with the TrackVice agent** during its setup.

After you update TrackVice, the devices get the new agent only after Update the agents: it puts the new TrackVice in the customer's storage or share; the devices fetch it from there. TrackVice reads once, in the background and without a sign-in, what each customer's storage holds, and a bar says when devices still get an older version. A file share is read only when its customer is in use. **Update…** opens Update the agents for those customers; nothing is put there until you choose it there. A storage that cannot be read is left out, so no bar does not prove that every customer is up to date: Update the agents lists every place.

After the first device, a small **What next** bar offers the rest: update the agents, share the setup with a colleague through your Key Vault, collect diagnostics from a device, and the customer report. **Hide** puts it away for good.

<img src="images/trackvice-setup-what-next.png" width="620" alt="What next, after the first device">

## Check my setup

**Check my setup** reads the setup of one customer. It is on the customer's card or row in **Customers**, or **Ctrl+K** "check". Each line says OK, Soon or Fix, with one button that fixes it. Checking changes nothing. For a customer on a file share it counts the uploads older than 30 days there, and **Delete old uploads…** on that line deletes them after you confirm ([why](PRIVACY.md#where-the-uploads-are-who-can-read-them-and-for-how-long)). It looks at:

- the storage, share or web server: can it be read;
- the customer code: when it stops working (its links are valid 2 years);
- the agent links: can they be stopped, and does the script in Intune have the newest ones;
- the version for the devices, the versions they run, and the last device heard from;
- after a sign-in, the script in Intune: is it there, does it run as System, and is it assigned only to devices.

A customer without storage is not a problem: its line reads **Read from Intune. Nothing is installed.**, with **Add the agent**. When another customer in your list uses the same tenant, share or SCCM server, a quiet line at the end says so, with **Merge…** or **Open** (see [Customers that are probably one](REFERENCE.md#customers-that-are-probably-one)).

*The version for the devices* reads "The devices get TrackVice X; this PC runs Y". When X is older, its exe is missing, or `agent/latest.json` is signed with another update signature, **Update…** puts this TrackVice where this customer's agents read updates, signed by this PC (it asks first when what is there has another update signature). A newer version is never replaced.

*The script's name.* The platform script is called `TrackVice agent · <customer>`, with a description that names the customer and its storage account. A script with the old name `TrackVice agent` is still found; the guide gives the customer's own script the new name and description (never new content or assignments without asking), and Check my setup offers **Rename**.

*Two customers on the same devices.* When two customers in one tenant have TrackVice scripts assigned to the same group, a device runs both and sends to whichever ran first. Check my setup and the customer's row in **Customers** warn: "Northwind and Northwind Test both send their agent to the same devices (the group NW Test devices). Remove one script or change its group (TrackVice agent · Northwind or TrackVice agent · Northwind Test).", with a button that opens the platform scripts in Intune. It comes from what this PC set up; with a sign-in to that tenant, Check my setup reads both scripts' assignments in Intune first.

*Devices and clocks.* Check my setup also says whether the Intune sign-in is to the customer's tenant (with **Sign in again** when it is not; the Intune lines are then not read), which devices stopped sending in the middle of a deployment, which devices have a clock that is off against the storage's clock, and whether this PC's clock is off against Azure's (**Date and time** opens the Windows setting). A line that could not be read says it was not checked. **Fix all** runs the fixes that need no choice (update the agents, rename the script, remove user assignments) after one question.

<img src="images/trackvice-check-setup-lines.png" width="620" alt="Check my setup: the customer's tenant, a device that stopped sending during a deployment, a device clock that is off and this PC's clock">

<img src="images/trackvice-check-agent-version.png" width="620" alt="Check my setup: the devices get an older TrackVice than this PC runs, and two customers' scripts reach the same devices">

<img src="images/trackvice-setup-check.png" width="620" alt="Check my setup">

## Remove a customer

**More > Remove…** on a customer's row or card in **Customers** reads what TrackVice made for it, and shows it with a switch for each item:

- **Storage:** the links, which stop first, live view, and the storage account TrackVice made (not ticked at first, and offered only when it holds nothing else).
- **Intune:** the platform script, the remediation, and the group when TrackVice made it and nothing else uses it.
- **Configuration Manager:** the two steps and the package.
- **This PC:** what it keeps for the customer.

Sign in to Intune and to the customer's Azure first, and press **Read again**; what cannot be reached is listed as steps by hand. **Next** shows what is deleted and asks you to type the customer's name. Each step shows its result, and **Retry** runs the ones that failed. What is left after that, and a checklist: [Remove TrackVice](REMOVE.md).

<img src="images/trackvice-remove-customer.png" width="620" alt="Remove a customer: what is there, with a switch per item">

To leave TrackVice altogether, **Settings > Data and privacy > Remove TrackVice from this PC** removes the customers you choose, Hosted storage with the same rules where this PC has it, and everything TrackVice keeps on this PC, then tells you how to uninstall it.

## When something fails

The page says what happened, why, and the one thing to do, with **Retry**. Retry is safe: what was made is found and used, not made again. When the sign-in has expired it offers **Sign in again** instead. When the storage account's name cannot be found while Microsoft's sign-in service can, the page says the storage account does not exist, rather than blaming the connection, and offers **Set up storage again**.

<img src="images/trackvice-setup-error.png" width="620" alt="A failure with what to do and Retry">

For problems after the setup, such as an empty device list or an agent on an old version, see [Troubleshooting](TROUBLESHOOTING.md).

## What you need

| For | Role | Who gives it |
|---|---|---|
| Customer storage (the default) | **Contributor** on a subscription of the customer, or on the resource group TrackVice uses (shown on the **Names** card); **Storage Account Contributor** for an account that is there. Your own account, or a guest account in the customer's tenant | An Owner of the customer's subscription: Azure portal > the subscription > Access control (IAM) > Add role assignment |
| The platform script and the group | **Intune Administrator**, or an Intune role that can add and assign platform scripts | A Global Administrator or Privileged Role Administrator |
| Consent, once per tenant | `DeviceManagementScripts.ReadWrite.All` and `Group.ReadWrite.All` for Microsoft Graph Command Line Tools | A Global Administrator, Privileged Role Administrator, Cloud Application Administrator or Application Administrator |
| No agent: Intune only | An Intune role that can read devices, and `DeviceManagementManagedDevices.Read.All` | As above |
| Status through Intune | The Remediations licence above, and the same Intune role and consent as the script | As above |

The full table is in [Permissions](REFERENCE.md#permissions). TrackVice works with the global Microsoft cloud only for Intune, not with GCC High, DoD or 21Vianet.

**Azure Policy.** The storage account needs **Allow storage account key access**, because TrackVice signs its links with the account key, and public network access, because devices at home must reach it. A policy that denies one of them stops the setup: ask for an exemption for this account. With customer storage TrackVice reads the key only when it signs, and does not keep it.

## Advanced

Agent in a task sequence and Update the agents are in the **Customers** menu, under **More** on a customer's card and in the search (**Ctrl+K**). A PC that has Hosted storage set up, or a customer made with New customer with links, also has **Advanced** on the first page of Set up a customer, with those two and the windows that belong to it: its Hosted storage windows, New customer with links and Your own web server. A PC that never used them does not see them: Your own web server needs Hosted storage, so it is offered only where that is set up. They offer what the guided window leaves out, such as an alert link. The [agent guide](AGENT.md) describes each of them, and [REFERENCE.md](REFERENCE.md#hosted-storage-and-the-separate-windows) the Hosted storage way.

## Words used

The same word means the same thing in every window.

| Word | Meaning |
|---|---|
| **Agent** | `TrackVice.exe` running on a device as a scheduled task. It sends the device's progress and updates itself. |
| **Customer storage** | A storage account in the customer's own Azure subscription, for that customer only, the default in Set up a customer: container `trackvice` for the uploads, and `trackvice-agent` for TrackVice, the agent settings and Collect diagnostics requests. The customer holds the data. |
| **File share** | A folder on a file server used instead of Azure storage, for devices on the company network. |
| **Customer** | One tenant you follow devices in. Your own organization is a customer too. |
| **Customer code** | One line that starts with `tv1:` and tells the agent where to upload and where to get updates. It holds an upload link, so keep it like a password. |
| **Script for the devices** | The PowerShell script with the customer code in it, `Install-TrackViceAgent-<customer>.ps1`. In Intune it is the platform script **TrackVice agent · <customer>** (**TrackVice agent** when it was made long ago). |
| **Update signature** | A key made on this PC that signs the TrackVice versions the devices accept. It is not the account key of the storage. |
| **Update the agents** | Put this version of TrackVice where the agents read updates: each customer's storage and each share (and Hosted storage, on a PC that has it). Set up storage does it the first time; Update the agents lists every place. |
| **Device list** | **Devices > Devices with the TrackVice agent**, with the customer chosen at the top. |
| **Your own web server** | A web server of the customer's own, such as nginx, that the agents upload to instead of Azure (**Customers > Manage customers… > Own web server…**, on a PC where Hosted storage is set up). |
| **Status through Intune** | The Intune remediation **TrackVice status**: no agent, one status line per device about once an hour (**More > Intune status…** on a customer's row in **Manage customers**). |
| **Agent links** | The links in every customer code that the agents read updates and Collect diagnostics requests with. **Make new agent links** in **Settings > Agents and updates** makes links that can be stopped; then the script of each customer must be updated. |
