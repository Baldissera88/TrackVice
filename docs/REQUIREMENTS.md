# Requirements

What TrackVice needs, in one place, for the one who approves or prepares it. "Not stated" means that nobody has promised it: test it, or [ask](SUPPORT.md).

På dansk: [da/README.md](da/README.md).

## The PC you follow from

| | Needs | Not stated or not supported |
|---|---|---|
| Windows | Windows 10 or 11, or Windows Server 2016 or later | Older Windows: not supported. Which builds: not stated |
| .NET Framework | 4.5 or later, which these Windows versions have | |
| `TrackVice.msi` | 64-bit Windows, and administrator rights to install | 32-bit Windows: the MSI does not install there |
| `TrackVice.exe` | Runs from a folder, a USB stick or a share, without an install | ARM64: not stated |
| Rights | An ordinary user follows other devices. To follow the PC itself, run as administrator to see everything | |
| Microsoft Edge | Only for a report as PDF. Without it you get HTML | |
| LogVice, PolicyVice | Optional | |

## The devices with the agent

| | Needs | Not stated or not supported |
|---|---|---|
| Windows | Windows 10 or 11 with .NET Framework 4.5 or later | Which builds and editions: not stated. ARM64: the agent has code for it, but no promise is made |
| Install | The platform script needs Windows PowerShell 5.1 in Full Language mode, 64-bit, as System | Constrained Language mode: the script stops and says so |
| Windows PE | A boot image with **WinPE-NetFx** | Without it the agent starts first in Windows |
| Network | HTTPS (TCP 443) to the storage account, or SMB (TCP 445) to the file share | To a proxy that asks for a sign-in, the agent signs in as the computer account. Allow that account, or let the storage account through without a sign-in |

## Intune and Entra ID

| For | Needs |
|---|---|
| Reading the Autopilot devices | An Intune role that can read devices, and approval of `DeviceManagementManagedDevices.Read.All` for Microsoft's sign-in app |
| Adding the agent | Intune Administrator, or an Intune role that can add and assign platform scripts |
| The group with all Autopilot devices | Microsoft Entra ID P1, because the group is dynamic. A group you pick does not need it |
| Status through Intune | A licence with Intune Remediations: Windows Enterprise E3 or E5, Microsoft 365 F3, E3 or E5, Education A3 or A5, or VDA |
| The Intune licence itself | The customer's own. TrackVice needs no other one than the features above |

Every permission, feature by feature: [Permissions](REFERENCE.md#permissions).

## Azure, with customer storage

- A subscription, and **Contributor** on it or on one resource group. For an account that is there: **Storage Account Contributor**.
- `Microsoft.Storage` registered on the subscription.
- No Azure Policy that forbids **storage account key access** or **public network access** for this account. The links are signed with the account key, and devices at home must reach the account.

Without Azure: a [file share](AGENT.md#alternative-a-folder-instead-of-a-storage-account) or [Status through Intune](WITHOUT-AZURE.md).

## SCCM (Microsoft Configuration Manager)

- Network access and remote WMI from your PC to the SMS Provider: the ports Microsoft lists for the console.
- A role that reads deployment status, such as Read-only Analyst. To add the agent to a task sequence: a role that can modify packages and task sequences.
- **Versions of Configuration Manager: not stated.** The status messages differ a little between versions ([Limitations](REFERENCE.md#limitations)).

## App control

The files are not code signed. App Control for Business, AppLocker or Smart App Control need a rule for the SHA-256 of `TrackVice.exe`, from the `SHA256SUMS.txt` of the release, and a new rule for each version. Script rules must allow the platform script.

## Addresses

The list for the firewall: [YOUR-ENVIRONMENT.md](YOUR-ENVIRONMENT.md#for-the-firewall).
