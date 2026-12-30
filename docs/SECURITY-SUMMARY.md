# Security summary

One page for a change board. The design behind it is in [SECURITY.md](../SECURITY.md).

På dansk: [da/SIKKERHED.md](da/SIKKERHED.md).

## What it is

TrackVice shows how the setup of Windows devices goes, with Intune Autopilot or SCCM. It is a program on an administrator's PC and, if you want every step live, an agent on the devices while they are set up. There is no TrackVice service, account or licence check.

## What runs where, and as whom

| Where | What | As whom |
|---|---|---|
| The administrator's PC | `TrackVice.exe`, installed or from a folder | That user, with that user's own rights in Intune, Azure and SCCM |
| A device, optional | The agent: the same `TrackVice.exe` in `C:\Program Files\TrackVice Agent`, started by the scheduled task **TrackVice Agent** | SYSTEM, until 48 hours after the setup, at most 30 days. Then it removes itself |
| A task sequence, optional | The same, started by a step. Nothing is installed | SYSTEM, until the task sequence ends |
| Your storage account or file share | Files only | |

## What it can change

TrackVice never starts, retries or cancels a deployment. It changes something only when an administrator presses a button for it:

- **Intune:** adds the platform script and assigns it, makes one device group, adds one remediation.
- **Azure:** makes a storage account with its containers, links and rules, in the subscription you pick.
- **SCCM:** makes one package and adds two steps to one task sequence, after a question, with Undo.
- **A device:** the agent adds its task, folder and registry keys, and removes them. One option, off by default, turns on automatic time zone and Windows location, and these stay on.

The permissions, and which of them can write: [Permissions](REFERENCE.md#permissions).

## Addresses

Microsoft (sign-in, Graph, Azure), your storage account or share, your SMS Provider, GitHub from the administrator's PC for the version check (can be turned off), and your alert link if you set one. **The agent asks GitHub for nothing unless you turn that on.** The whole list, and the one for the firewall: [YOUR-ENVIRONMENT.md](YOUR-ENVIRONMENT.md#every-address-trackvice-talks-to).

## What leaves a device

The progress of the setup and the setup logs, with the computer name, the serial number, and the user's name and sign-in name. Passwords, keys and tokens it recognises are masked. When the device has MDM errors, Windows' MDM event logs go too, **unmasked**; this can be turned off. It goes to your storage or share, and never to the author. [Data protection sheet](DATA-PROTECTION.md).

## Secrets, and where they are

| Secret | Where | If it leaks |
|---|---|---|
| The customer code: an upload link, valid 2 years, a link to the agent's files, and the alert link if there is one | In the platform script in Intune, or a file in the SCCM package. Readers of scripts in Intune can see it, and users of a device can often read it in the PowerShell event log | Someone can add or overwrite uploads and post to the alert channel. They cannot read or list uploads, and cannot make a device run anything. **Make new links** stops it within 30 seconds |
| The viewer link, valid 2 years | The administrator's PC, encrypted for the Windows account | Someone can read the uploads. The same button stops it |
| The update signature (a private key) | The administrator's PC, encrypted, and your Key Vault if you save it there | Together with write access to the storage, someone can put a program on devices with the agent. Protect that PC and that secret like an administrator account |
| The Intune sign-in | The administrator's PC, encrypted. **Sign out everywhere** removes it | It works as that user, for every permission the tenant approved for Microsoft's sign-in app. [What an administrator approves](../SECURITY.md#the-trust-model) |

## Updates, and how they are checked

- **TrackVice on the PC** checks GitHub and installs only after a click. The file must have the hash in the release's `SHA256SUMS.txt`. When the author's release key is set, that list must also be signed with it: [see whether it is](../SECURITY.md#checking-a-download).
- **The agent** takes a new version only from your own storage or share, and only when it is signed with your update signature.

## Known limits

- The files are not code signed. Windows shows no publisher, and app control needs a rule by hash for each version.
- What a device reports is not proof: someone with a customer code can send made-up progress.
- TrackVice is made by one author, without a support contract: [Support and versions](SUPPORT.md).

## What to allow, and recommended settings

1. Start with a group with a few test devices.
2. Allow `TrackVice.exe` by its SHA-256 in App Control or AppLocker, if you use them, and check the download first ([how](../SECURITY.md#checking-a-download)).
3. Open the addresses in [the firewall list](YOUR-ENVIRONMENT.md#for-the-firewall).
4. Use an [app registration of your own](AGENT.md#app-registration), with **Assignment required** on, instead of Microsoft's shared app.
5. Keep uploads 30 days, the default.
6. If you deploy TrackVice yourself, set the policies `DisableUpdateCheck` = 1 and `DisableUsageData` = 1.

## Roll back

Remove the assignment of the script in Intune, or the two steps in the task sequence: no new device gets the agent. Then [remove TrackVice](REMOVE.md). The setup of the devices does not depend on the agent: Intune and SCCM go on without it.
