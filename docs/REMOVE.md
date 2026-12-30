# Remove TrackVice, and leave nothing behind

For a customer who stops, a consultant who leaves, or a test that is over. TrackVice removes most of it by itself; the rest is a short list by hand.

First save what you must keep, such as reports: the uploads are gone afterwards.

## 1. Let TrackVice do it

**One customer:** on the PC that set the customer up, **Customers**, then **More > Remove…** on the customer's row or card. Sign in to the customer's Intune and Azure when it asks, and press **Read again**.

**Everything on this PC:** **Settings > Data and privacy > Remove TrackVice from this PC**. It does the same for each customer you choose, and then for the PC.

It reads what is there, shows each item with a switch, and deletes nothing before you type the name. The links stop first, so the agents can no longer send. One step that fails does not stop the others: **Retry** runs it again. **Copy** gives you the report for the ticket.

| Where | What it removes |
|---|---|
| Azure | The access policies (every link stops within 30 seconds), live view, and, **only when you tick it**, the history records, the storage account TrackVice made and its resource group. An account or group that holds something else is kept |
| Intune | The platform script **TrackVice agent**, the remediation **TrackVice status**, and the group **TrackVice - Autopilot devices** when TrackVice made it and nothing else uses it |
| SCCM | The two steps in the task sequences, and the package **TrackVice agent** when no other step uses it |
| This PC | The customer with its links, code, sign-in, names and lists |

## 2. The devices

An agent that is installed removes itself 48 hours after the deployment, and at most 30 days after it was installed, also when it can no longer send. To remove it now, run this as administrator, or with the script the Remove window copies for Intune:

```powershell
& 'C:\Program Files\TrackVice Agent\TrackVice.exe' /agent-remove
```

TrackVice.exe itself and the folder go at the next restart. Check a device after it:

```powershell
Get-ScheduledTask -TaskName 'TrackVice Agent' -ErrorAction SilentlyContinue
Test-Path 'C:\Program Files\TrackVice Agent'
Test-Path 'HKLM:\SOFTWARE\TrackVice\Agent'
```

The first line shows nothing, and the other two say False.

**Two things stay on a device:**

- After a task sequence, a small state file and log in `C:\Windows\Temp\TrackVice`. Delete the folder.
- If **Turn on automatic time zone on new devices** was on: the automatic time zone service and the Windows location service stay on. Set them with an Intune policy, or turn them off in Settings on the device.

## 3. By hand, what TrackVice does not remove

| Where | What to look for |
|---|---|
| Intune | A Win32 app with the agent that you made yourself, and its assignments. The ADMX template and its policies |
| Entra ID, Enterprise applications | The approval of **Microsoft Graph Command Line Tools** and **Microsoft Azure PowerShell**. They are Microsoft's apps, and other tools may use them: remove only the permissions nobody else needs |
| Entra ID, App registrations | `TrackVice`, when one was made |
| Entra ID and Azure | The consultant's guest account, and the roles given to it |
| Azure | A storage account you did not tick, or that holds other data. In Hosted storage a deleted container can be brought back for 7 days |
| Your Key Vault | The secrets `tv-…` and `trackvice-setup-…`. TrackVice deletes a customer's secret only when you tick it. A deleted secret can be brought back until the vault's retention ends |
| The file share | The customer's folder, the share, and the rights given to the network access account |
| SCCM | The source folder of the package, and its content on the distribution points |
| Teams | The workflow behind the alert link, and the messages in the channel |
| Other PCs | Each PC that has the customer keeps its own copy: do step 1 there too. Exported customers files, saved scripts with a customer code, reports and logs you saved |

## 4. The administrator's PC

Remove TrackVice from this PC deletes `HKCU\Software\TrackVice` and `%LOCALAPPDATA%\TrackVice` for your Windows account, and offers to uninstall the MSI. Without it: uninstall **TrackVice** in Windows, or delete `TrackVice.exe`, and delete those two. An administrator removes the policies under `HKLM\SOFTWARE\Policies\TrackVice`.

If usage data was on, note the install ID first (**Settings > Data and privacy > What is sent**): it is the only way to find what was sent. See [Usage data](PRIVACY.md#usage-data-optional).

## Checklist

| Part | Done by | Date |
|---|---|---|
| Links stopped, customer removed in TrackVice | | |
| Intune: script, remediation, group, own apps | | |
| Azure: storage account, resource group, roles | | |
| SCCM: steps, package, source folder, share | | |
| Devices: no agent on a sample of devices | | |
| Entra ID: approvals, app registration, guest accounts | | |
| Key Vault, Teams workflow | | |
| Every administrator's PC | | |
