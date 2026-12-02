# Quick start: from download to the first device

About 10 minutes, in one window. You need an account that may make things in Azure and in the customer's Intune (see [What you need](#what-you-need)); TrackVice checks it for you after the sign-in.

## 1. Download and start

[Download the latest release](https://github.com/Baldissera88/TrackVice/releases/latest): `TrackVice.msi`, or the portable `TrackVice.exe`. Start it on your own PC. SmartScreen warns the first time, because the files are not code signed.

## 2. Open Set up a customer

The first time, on a PC with nothing set up, TrackVice opens on one choice: **Set up a customer**. If you only want to watch the PC you are on, choose **I just want to follow this PC**.

<img src="images/trackvice-setup-first-start.png" width="620" alt="The first start: Set up a customer">

Later, on the welcome page, choose **Follow devices from my PC**, then **Customers** (or **My own organization**), then **Set up a customer**. Later it is in the **Devices** menu, on the **Customers** page, on **Get started**, and in **Ctrl+K** when you type "set up".

Each step is one page. The button at the bottom right says what it does, such as **Set up storage**; Enter does the same. You can close the window at any time: it opens again where you stopped, and every step can run twice without making anything twice. Only names are kept for that, never a code, link or sign-in.

## 3. The steps

**Where.** Choose where the devices send their progress.

| Choice | Needs | You get |
|---|---|---|
| **Azure** (recommended) | An Azure subscription where you may make a storage account | Every step and log line from each device, wherever it is, also during Autopilot at home |
| **A file share in your network** | A folder on a file server the devices can write to | The same, for devices on the company network: task sequences and Hybrid Autopilot |
| **No agent: Intune only** | An account that can read devices in Intune | What Intune reports about each Autopilot device. Nothing is installed |
| **Status through Intune** | Intune Remediations: Windows Enterprise E3 or E5, Microsoft 365 F3, E3 or E5, Education A3 or A5, or VDA | The status of each device's apps and setup steps, about once an hour. No storage, and nothing secret on the devices |

<img src="images/trackvice-setup-where.png" width="620" alt="Where should devices send their progress?">

**Sign in.** Each button opens your browser on the Microsoft sign-in page, often with no password or code on a PC joined to Entra ID. Azure and Intune are two apps at Microsoft, so there are two sign-ins. **Sign in with a code instead** shows a code to enter in the browser. Signing in changes nothing. For Azure, Microsoft shows the app name **Microsoft Azure PowerShell**; for Intune, **Microsoft Graph Command Line Tools**, or the name of your own app registration when one is set for the customer. That is expected: TrackVice uses Microsoft's own sign-in apps, so your tenant needs no app registration. Only approve a sign-in you started in TrackVice. TrackVice then shows **what your account can do**: each line is Ready, Missing or Checked later. For a missing role it names the exact role and who can give it, and **Copy request** puts that as a short message on the clipboard. If you only use SCCM task sequences, choose **Skip: I use a task sequence**.

<img src="images/trackvice-setup-signin.png" width="620" alt="Sign in, and what your account can do">

**Storage.** TrackVice looks for your storage first: the one this PC uses, or one it made before. Otherwise it suggests a new storage account named after your organization, in the resource group `rg-trackvice`, with uploads deleted after 30 days. **Change** is there for the rare case. **Set up storage** makes it and publishes this TrackVice for the devices. Storage saved on this PC is checked first: if the account was deleted in Azure, the page says so and offers **Set up storage again** (it forgets the saved storage on this PC, then finds or makes one; the customers that used it need a new customer code) and **Look again** (after a restore in the Azure portal). With a file share, this step asks for the path instead, copies this TrackVice.exe there and copies the permission commands for the file server. The script for the devices pins the SHA-256 of that exact file; if TrackVice.exe on the share is changed later, TrackVice refuses to make the script and asks you to choose **Use this share** again.

<img src="images/trackvice-setup-storage.png" width="620" alt="Storage, found or made with sensible names">

**Customer.** The name, shown at the top of the device lists. The tenant comes from your Intune sign-in; without one, type the customer's domain (such as `contoso.onmicrosoft.com`) or its tenant ID, or leave it empty. With a file share nothing goes to Intune at this step: the name may have any letters (such as Solrød), and an Intune sign-in made elsewhere in TrackVice is not taken as the customer's tenant. When the main button cannot be pressed, the line next to it says why, such as "Answer the question above" or "Type a name". **Add the customer** makes a private space for it in Your storage and the customer code. For your own organization, use its name. If a customer of that name is kept with another tenant, or TrackVice cannot check its tenant, it stops and asks you to sign in again: it never puts a customer's script in another tenant. For a customer with no tenant yet, it first shows the tenant you signed in to, by name and ID, and asks **Is this the customer's tenant?** before anything is saved or added to it.

<img src="images/trackvice-setup-confirm.png" width="620" alt="Is this the customer's tenant?">

<img src="images/trackvice-setup-customer.png" width="620" alt="The customer">

**Devices.** Which devices get the agent:

- **All Autopilot devices** (default): TrackVice makes the group **TrackVice - Autopilot devices**, or uses it, and adds the platform script **TrackVice agent** assigned to it. Only devices enrolled in the last 24 hours install the agent; older ones are left alone. If a platform script of that name is there, TrackVice asks before it replaces its content. A dynamic group needs Entra ID P1.
- **A group I pick**: such as a few test devices. Good for the first days in a production tenant.
- **I use a task sequence (SCCM)**: with Azure, **Add to a task sequence…** puts the customer code in a file in a package and adds the steps, so it is not in `smsts.log` (the page says who can read it there); or copy one Run Command Line step with the code in it. With a file share, copy the step. Nothing is changed in Intune.
- **I add the script myself**: copy the script, or choose **Save the script (holds the code)**. TrackVice writes no file with the customer code unless you choose that; delete the file after you have added it to Intune.

<img src="images/trackvice-setup-devices.png" width="620" alt="Which devices get the agent?">

**Done.** A checklist of what was made, with links to the Azure portal and the Intune admin center, the customer code and the script with **Copy**, and how to test with one device. **Settings > Customers > Customer code…** shows the code and the script again later. The card at the top waits for the first device and turns green when it has sent its progress. Then choose **Open the device list**.

<img src="images/trackvice-setup-done.png" width="620" alt="Done: the first device is here">

With **Status through Intune**, the Devices step adds the remediation **TrackVice status** instead of the agent, and the last page says to **test on one device first**: devices report about once an hour, but Intune may pass new statuses on less often, so follow one device for three hours as [The test on one device](WITHOUT-AZURE.md#the-test-on-one-device) describes. The next sign-in to the Autopilot list may ask for one more permission, to read remediations.

<img src="images/trackvice-setup-status-done.png" width="620" alt="Done with Status through Intune: test on one device first">

## 4. Test with one device

Enroll or reset one device with Autopilot (in the group you picked), or run the task sequence on one test device. Intune can take a few minutes to hand out the script. The device shows up in **Devices > Devices with the TrackVice agent** during its setup.

After the first device, a small **What next** bar offers the rest: publish updates, share the setup with a colleague through your Key Vault, collect diagnostics from a device, and the customer report. **Hide** puts it away for good.

<img src="images/trackvice-setup-what-next.png" width="620" alt="What next, after the first device">

## Check my setup

For a customer that exists, **Check** on its row in **Customers** (or **Ctrl+K** "check") reads its setup and shows one line per part: OK, Soon or Fix, each with the one button that fixes it. It looks at whether Your storage (or the file share or your own web server) can be read, when the customer code stops working, whether the agent links can be stopped and whether the script in Intune still has the agent link from before **New agent links**, the version published for the devices and the versions they run, the last device heard from, and, after a sign-in, whether the script is in Intune, runs as System and is assigned only to devices (exclusions are kept when you fix it). Checking changes nothing.

<img src="images/trackvice-setup-check.png" width="620" alt="Check my setup">

## When something fails

The page says what happened, why, and the one thing to do, with **Retry**. Retry is safe: what was made is found and used, not made again. When the sign-in has expired it offers **Sign in again** instead. When the storage account's name cannot be found while Microsoft's sign-in service can, the page says the storage account does not exist, rather than blaming the connection, and offers **Set up storage again**.

<img src="images/trackvice-setup-error.png" width="620" alt="A failure with what to do and Retry">

## What you need

| For | Role | Who gives it |
|---|---|---|
| Storage (Azure) | **Contributor** on the subscription | An Owner of the subscription: Azure portal > the subscription > Access control (IAM) > Add role assignment |
| The platform script and the group | **Intune Administrator**, or an Intune role that can add and assign platform scripts | A Global Administrator or Privileged Role Administrator |
| Consent, once per tenant | `DeviceManagementScripts.ReadWrite.All` and `Group.ReadWrite.All` for Microsoft Graph Command Line Tools | A Global Administrator, Privileged Role Administrator, Cloud Application Administrator or Application Administrator |
| No agent: Intune only | An Intune role that can read devices, and `DeviceManagementManagedDevices.Read.All` | As above |
| Status through Intune | The Remediations licence above, and the same Intune role and consent as the script | As above |

The full table is in [Permissions](../README.md#permissions).

## Advanced

The separate windows are still there, under **Advanced** on the first page of Set up a customer: Your storage, Add customer, New customer with links, Add the agent to a task sequence, Your own web server, and Publish. They offer what the guided window leaves out, such as a storage account in the customer's own Azure, an alert link, or keeping no account key on this PC. The [agent guide](AGENT.md) describes each of them.

## Words used

The same word means the same thing in every window.

| Word | Meaning |
|---|---|
| **Agent** | `TrackVice.exe` running on a device as a scheduled task. It sends the device's progress and updates itself. |
| **Your storage** | The one Azure storage account in your own subscription for all customers. It holds TrackVice for the devices (container `trackvice-agent`) and one private container per customer (`tv-<customer>`). |
| **File share** | A folder on a file server used instead of Your storage, for devices on the company network. |
| **Customer** | One tenant you follow devices in. Your own organization is a customer too. |
| **Customer code** | One line that starts with `tv1:` and tells the agent where to upload and where to get updates. It holds an upload link, so keep it like a password. |
| **Script for the devices** | The PowerShell script with the customer code in it, `Install-TrackViceAgent-<customer>.ps1`. In Intune it is the platform script **TrackVice agent**. |
| **Update key** | A key made on this PC that signs the TrackVice versions the devices accept. It is not the account key of the storage. |
| **Publish** | Put this version of TrackVice in Your storage, so the agents update to it. Set up storage does it the first time. |
| **Device list** | **Devices > Devices with the TrackVice agent**, with the customer chosen at the top. |
| **Your own web server** | A web server of the customer's own, such as nginx, that the agents upload to instead of Azure (**Customers > Own web server…**). TrackVice, its updates and Collect diagnostics still go through Your storage. |
| **Status through Intune** | The Intune remediation **TrackVice status**: no agent, one status line per device about once an hour (**Intune status…** on a customer's row). |
| **Agent links** | The links in every customer code that the agents read updates and Collect diagnostics requests with. **New agent links** in **Settings > Your storage and agents** makes links that can be stopped; then the script of each customer must be updated. |
