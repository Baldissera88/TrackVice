# The TrackVice agent, in short

This is the short guide. Everything behind it is in the full guide, [AGENT.md](AGENT.md).

## What the agent is

Intune and SCCM only know what a device has reported. The agent is TrackVice itself, running on the device without a window while it deploys, as SYSTEM. It reads the device and uploads what it sees as it changes: every app, policy and task sequence step, with the log lines behind them. You read it on your own PC, in **Devices > Intune / cloud > Devices with the TrackVice agent**.

You may not need it for a first look. Without the agent, TrackVice already shows the Autopilot devices Intune is setting up and the task sequences an SCCM site reports. See the [quick start](QUICKSTART.md).

## The ways to add it

All of them start in **Set up a customer**. Its first page asks where the devices send their progress, and its Devices step asks how the devices get the agent.

1. **A script in Intune.** On the Devices step, choose **Intune / Autopilot**. TrackVice adds a script in Intune (under Platform scripts) and assigns it to a group. Start with a group that holds one test device. The data goes to customer storage, a storage account in the customer's own Azure, and to no service of TrackVice ([Runs inside your own environment](YOUR-ENVIRONMENT.md)). If someone else adds scripts in the tenant, choose **I add the script myself**: TrackVice gives you the script and changes nothing in Intune. [Test on one device first](AGENT.md#test-on-one-device-first).
2. **A file share instead of Azure.** On the first page, choose **A file share in your network** and give a path such as `\\server\TrackVice\Contoso`. The devices get the same agent, and it writes to the share. This is for domain-joined devices on the company network. [A folder instead of a storage account](AGENT.md#alternative-a-folder-instead-of-a-storage-account).
3. **Status through Intune.** This is not the agent. A remediation named **TrackVice status** reports each device's apps and setup steps about once an hour. There is no storage and no program on the devices. It needs a Remediations licence. [Following devices without Azure storage](WITHOUT-AZURE.md#status-through-intune).
4. **A task sequence.** On the Devices step, choose **SCCM task sequence**. TrackVice makes the package **TrackVice agent** and adds two steps to the task sequence you pick, after you confirm. The part in Windows PE needs the **WinPE-NetFx** component on the boot image. [SCCM task sequences](AGENT.md#sccm-task-sequences).

**Both** on the Devices step does Intune / Autopilot and SCCM task sequence for one customer.

## Pick this when

| Pick | When |
|---|---|
| A script in Intune, with Azure storage | The devices are set up with Autopilot. Devices reach the storage from anywhere, also at home. This is the default |
| A file share | The devices are on the company network (Hybrid Autopilot, task sequences) and the customer has no Azure subscription. It does not fit cloud-only Autopilot devices on the internet |
| Status through Intune | No storage at all is wanted, and a status about once an hour is enough. It gives far less than the agent |
| A task sequence | The devices are installed with an SCCM task sequence, and you want every log line, also in Windows PE |
| No agent | A first look is enough: Autopilot as Intune reports it, or task sequences as the SCCM site reports them |

## Five things people ask

**Does it stay on the device?**
No. 48 hours after the deployment is done it uploads one last time and removes its task, its registry key and its files; the folder goes at the next restart. In any case it removes itself 30 days after it was installed. In a task sequence it is not installed at all, and it stops when the task sequence ends. [How it works](AGENT.md#how-it-works).

**What does it send?**
One session file for each device, and a zip of the device's logs. They hold the computer name, the serial number, the user's name and sign-in name, the Autopilot profile and tenant, app and policy names, command lines, exit codes and log lines. Passwords, keys and tokens it recognises are masked first; names are not. When the device has MDM errors, the agent also sends the MDM event logs of Windows, and these are not masked. You can [turn that off](AGENT.md#the-mdm-pack). [What is uploaded, and security](AGENT.md#what-is-uploaded-and-security) and [Privacy and data](PRIVACY.md).

**How is it updated?**
You choose **Customers > Update the agents…** (in the new layout, **More > Update the agents…** on the customer's card). That puts the new TrackVice in the customer's storage or share. The agents look there at start, every 30 minutes during a deployment and every 6 hours after it, and install only a newer version signed with your update signature. [New TrackVice versions](AGENT.md#new-trackvice-versions).

**How do I remove it?**
It removes itself when its time is up. To stop new devices from getting it, remove the assignment in Intune. To remove it from one device now, run `& 'C:\Program Files\TrackVice Agent\TrackVice.exe' /agent-remove` on it. [Maintenance](AGENT.md#maintenance).

**What if the device has no internet path?**
With Azure storage the devices need outbound HTTPS (port 443) to `<account>.blob.core.windows.net`. For devices that only reach the company network, use a file share. A failed upload is tried again. [What you need](AGENT.md#what-you-need) and [Following devices without Azure storage](WITHOUT-AZURE.md).
