# Quick start: from download to the first device

About 10 minutes, in one window. You need an account that may make things in Azure and in the customer's Intune (see [What you need](#what-you-need)); TrackVice checks it for you after the sign-in.

## 1. Download and start

[Download the latest release](https://github.com/Baldissera88/TrackVice/releases/latest): `TrackVice.msi`, or the portable `TrackVice.exe`. Start it on your own PC. SmartScreen warns the first time, because the files are not code signed.

## 2. Open Set up a customer

On the welcome page choose **Follow devices from my PC**, then **Customers** (or **My own organization**), then **Set up a customer**. Later it is in the **Devices** menu, on the **Customers** page, on **Get started**, and in **Ctrl+K** when you type "set up".

Each step is one page. The button at the bottom right says what it does, such as **Set up storage**. You can close the window at any time: it opens again where you stopped, and every step can run twice without making anything twice.

## 3. The steps

**Where.** Choose where the devices send their progress.

| Choice | Needs | You get |
|---|---|---|
| **Azure** (recommended) | An Azure subscription where you may make a storage account | Every step and log line from each device, wherever it is, also during Autopilot at home |
| **A file share in your network** | A folder on a file server the devices can write to | The same, for devices on the company network: task sequences and Hybrid Autopilot |
| **No agent: Intune only** | An account that can read devices in Intune | What Intune reports about each Autopilot device. Nothing is installed |

<img src="images/trackvice-setup-where.png" width="620" alt="Where should devices send their progress?">

**Sign in.** Each button shows a code to enter in the browser. Azure and Intune are two apps at Microsoft, so there are two codes. Signing in changes nothing. TrackVice then shows **what your account can do**: each line is Ready, Missing or Checked later. For a missing role it names the exact role and who can give it, and **Copy request** puts that as a short message on the clipboard. If you only use SCCM task sequences, choose **Skip: I use a task sequence**.

<img src="images/trackvice-setup-signin.png" width="620" alt="Sign in, and what your account can do">

**Storage.** TrackVice looks for your storage first: the one this PC uses, or one it made before. Otherwise it suggests a new storage account named after your organization, in the resource group `rg-trackvice`, with uploads deleted after 30 days. **Change** is there for the rare case. **Set up storage** makes it and publishes this TrackVice for the devices. With a file share, this step asks for the path instead and copies the permission commands for the file server.

<img src="images/trackvice-setup-storage.png" width="620" alt="Storage, found or made with sensible names">

**Customer.** The name, shown at the top of the device lists. The tenant comes from your Intune sign-in. **Add the customer** makes a private container for it and the customer code. For your own organization, use its name.

<img src="images/trackvice-setup-customer.png" width="620" alt="The customer">

**Devices.** Which devices get the agent:

- **All Autopilot devices** (default): TrackVice makes the group **TrackVice - Autopilot devices**, or uses it, and adds the platform script **TrackVice agent** assigned to it. A dynamic group needs Entra ID P1.
- **A group I pick**: such as a few test devices. Good for the first days in a production tenant.
- **I use a task sequence (SCCM)**: copy one Run Command Line step. Nothing is changed in Intune.
- **I add the script myself**: TrackVice saves the script on this PC.

<img src="images/trackvice-setup-devices.png" width="620" alt="Which devices get the agent?">

**Done.** A checklist of what was made, with links to the Azure portal and the Intune admin center, the customer code with **Copy**, and how to test with one device. The card at the top waits for the first device and turns green when it has sent its progress. Then choose **Open the device list**.

<img src="images/trackvice-setup-done.png" width="620" alt="Done: the first device is here">

## 4. Test with one device

Enroll or reset one device with Autopilot (in the group you picked), or run the task sequence on one test device. Intune can take a few minutes to hand out the script. The device shows up in **Devices > Devices with the TrackVice agent** during its setup.

## When something fails

The page says what happened, why, and the one thing to do, with **Retry**. Retry is safe: what was made is found and used, not made again. When the sign-in has expired it offers **Sign in again** instead.

<img src="images/trackvice-setup-error.png" width="620" alt="A failure with what to do and Retry">

## What you need

| For | Role | Who gives it |
|---|---|---|
| Storage (Azure) | **Contributor** on the subscription | An Owner of the subscription: Azure portal > the subscription > Access control (IAM) > Add role assignment |
| The platform script and the group | **Intune Administrator**, or an Intune role that can add and assign platform scripts | A Global Administrator or Privileged Role Administrator |
| Consent, once per tenant | `DeviceManagementScripts.ReadWrite.All` and `Group.ReadWrite.All` for Microsoft Graph Command Line Tools | A Global Administrator, Privileged Role Administrator, Cloud Application Administrator or Application Administrator |
| No agent: Intune only | An Intune role that can read devices, and `DeviceManagementManagedDevices.Read.All` | As above |

The full table is in [Permissions](../README.md#permissions).

## Advanced

The separate windows are still there, under **Advanced** on the first page of Set up a customer: Your storage, Add customer, New customer with links, Add the agent to a task sequence, and Publish. They offer what the guided window leaves out, such as a storage account in the customer's own Azure, an alert link, or keeping no account key on this PC. The [agent guide](AGENT.md) describes each of them.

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
