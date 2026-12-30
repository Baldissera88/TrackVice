# Data protection sheet

A sheet to file, for a record of processing under the GDPR. It says what TrackVice does with personal data, and leaves blank what only you know. Every detail is in [PRIVACY.md](PRIVACY.md). It is a description of the program, not legal advice: let your data protection officer read it.

På dansk: [da/DATABESKYTTELSE.md](da/DATABESKYTTELSE.md).

## Fill in

| | |
|---|---|
| Organization (controller) | |
| Contact, or data protection officer | |
| Consultant (processor), and the date of the agreement | |
| Where the uploads are: storage account and region, or file share | |
| How many days uploads are kept | |
| Which options are on: MDM pack, alerts in Teams, live view, usage data | |
| TrackVice version, date, approved by | |

## Purpose

To follow the setup of the organization's devices while it runs, and to find what failed.

## Roles

| Who | Role | Why |
|---|---|---|
| The customer (the organization whose devices are set up) | Controller | It decides why and how the data is used, and where it is kept |
| A consultant who follows the devices for the customer | Acts for the customer, normally as its processor | The consultant reads the uploads on a PC, and keeps copies there, also when the storage is the customer's own. That needs a data processing agreement |
| Microsoft | The customer's supplier of Azure, Intune, Entra ID and Teams | Under the customer's own agreement with Microsoft |
| The author of TrackVice | No role in this data | The author processes nothing and receives nothing of it. The one exception is usage data about the TrackVice program, off until someone turns it on, see [below](#usage-data-to-the-author) |

If your own IT department follows your own devices, there is no consultant and no such agreement. If the uploads go to a consultant's storage (**Hosted storage**), the consultant also stores them for the customer.

## Whose data, and which

| Whose | What |
|---|---|
| The user a device is set up for | **Name and sign-in name (UPN)** |
| The device, which points to that user | **Computer name, serial number**, maker and model, Entra and Intune device IDs, tenant, time zone |
| What happened on the device | App, policy and script names, command lines, exit codes, times and log lines |
| Administrators | The sign-in name of a kept Intune sign-in, and the Windows user name in the log of downloads, on their own PC |

**Log files can hold more.** The agent uploads the device's own Intune, Windows and SCCM setup logs. They can hold names, e-mail addresses, IP addresses, server names and paths, because Windows and Intune write them there.

**Masked, and not masked.** Passwords, keys and tokens that TrackVice recognises are replaced with `***` before anything leaves the device. Names, sign-in names, serial numbers and e-mail addresses are not. When a device has MDM errors, the agent also sends Windows' MDM event logs, and these are **uploaded unmasked**. That can be turned off ([The MDM pack](AGENT.md#the-mdm-pack)).

**Special categories** are not collected on purpose. The name of an app or a profile can hint at something, such as a department or a health system.

**Phones and tablets** on the Mobile page are read from Intune and kept in memory only. Nothing about them is saved or uploaded.

## Where, how long, and who can read it

| Where | How long | Who can read it |
|---|---|---|
| The device, while the agent runs | Until 48 hours after the setup, at most 30 days | Administrators of the device |
| The customer's storage account (the default), in the region the customer chose | 30 days, or 90, 180 or 365 when chosen | Whoever has the viewer link, a role with access to the data, or the account key |
| History records in the same account: device name, profile, times and result, no user | 400 days | The same |
| A file share, instead of Azure | Nothing deletes by itself. **Check my setup** counts the uploads older than 30 days, and an administrator deletes them with **Delete old uploads…** there, after a confirmation. When nobody does, they stay | The accounts with rights on the folder |
| The PC of each administrator who follows devices | Downloaded logs 30 days, recent devices 90 days; the rest is in [On your PC](PRIVACY.md#on-your-pc) | That Windows account, and administrators of the PC |
| Teams, only with an alert link: device name, profile and what failed | As long as Teams keeps messages | The members of the channel |
| A live view link, only when someone shares one: device name and progress; the user's name only if you chose it | The link ends after at most 7 days (30 for all devices); the data is kept 7 or 30 days | Whoever has the link |

**Transfer out of the EU.** TrackVice itself sends the data only to the places above. Where Azure, Intune and Teams keep it follows from the region the customer chose and from Microsoft's terms.

## Answer a request from a person

1. **Find** the devices of the person: search the list of devices with the agent for the name, the sign-in name or the computer name.
2. **Give access:** open the device and choose **Save > Save the session**, or **Export**. The logs are under **Vice tools > Logs from the device**. Read them first: they can hold data about others.
3. **Delete:** [One device](PRIVACY.md#one-device) has the steps for the storage, each PC and the device.
4. **Not covered by that:** reports and files someone saved, messages in Teams, and what Intune, Entra ID and SCCM keep themselves.

## Security

- The data goes over HTTPS (TLS 1.2 or later) to Azure, or over SMB to your share.
- A device can add its own data, but not read or list what others sent. Links can be stopped within 30 seconds.
- On a PC, links and sign-ins are encrypted for the Windows account. Device lists and downloaded logs are not encrypted by TrackVice.
- More: [Security summary](SECURITY-SUMMARY.md).

## When it ends

[Remove TrackVice](REMOVE.md) has the steps and a checklist to file.

## Usage data to the author

Off until a person turns it on in TrackVice. It then sends the version, the Windows build, which features were used and the type of a crash, once a day, with a random install ID. It is **pseudonymous**: it names nobody, but the ID ties the messages of one PC together. It holds nothing about customers, devices or users. The author, Daniel L. Baldissera, is the controller for it. An organization can turn it off for everyone with the policy `DisableUsageData` = 1. [Usage data](PRIVACY.md#usage-data-optional).
