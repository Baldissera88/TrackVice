<p align="center">
  <img src="docs/images/logo.png" alt="TrackVice logo" width="112">
</p>

<h1 align="center">TrackVice</h1>

<p align="center">
  Watch a Windows deployment while it happens: Intune Autopilot and SCCM task sequences, on the device or from your own PC. Also see the status of the phones and tablets enrolled in Intune. No TrackVice service and no account: a deployment's data stays in your own or your customer's tenant, storage or share.
</p>

![TrackVice following an Autopilot deployment](docs/images/trackvice-autopilot.png)

**[Download the latest release](https://github.com/Baldissera88/TrackVice/releases/latest)**: `TrackVice.msi` installs it, `TrackVice.exe` runs without an install. It needs .NET Framework 4.5 or later, which Windows 10 and 11 have.

På dansk: [Kom godt i gang](docs/da/README.md), [Sikkerhed](docs/da/SIKKERHED.md) og [Databeskyttelse](docs/da/DATABESKYTTELSE.md).

<p>
  <img alt="Version 3.1.5" src="https://img.shields.io/badge/version-3.1.5-005fb8">
  <a href="../../actions/workflows/build.yml"><img alt="Build" src="../../actions/workflows/build.yml/badge.svg"></a>
  <img alt="Windows 10, 11 and Server 2016 or later" src="https://img.shields.io/badge/Windows-10%20%7C%2011%20%7C%20Server%202016%2B-0078d4">
  <img alt=".NET Framework 4.5 or later, included in Windows" src="https://img.shields.io/badge/.NET%20Framework-4.5%2B%20(in%20Windows)-512bd4">
  <img alt="No dependencies" src="https://img.shields.io/badge/dependencies-none-0f7b0f">
  <a href="LICENSE"><img alt="Vice Tools License" src="https://img.shields.io/badge/license-Vice%20Tools%20License-6b4fbb"></a>
</p>

## What it is

- **Autopilot, from Intune and live.** Sign in, and you see the devices Intune is setting up. With the small TrackVice agent on them, you see every step, app and policy while it happens.
- **SCCM task sequences.** From your site, or from the device itself, also in Windows PE.
- **Phones and tablets.** The status of the Android and iOS/iPadOS devices enrolled in Intune.
- **The log line behind each step.** On the PC, or through the agent, a step shows its raw log line, and **Open in LogVice** opens the log there.
- **Several customers in one window.** Look at all of them or at one.

## Runs inside your own environment

- **No service, no account.** No TrackVice server, sign-up or licence check, and no app of the author in your tenant.
- **Devices send only to a place you chose:** by default a storage account in the customer's own Azure, or a file share in your network. Nothing goes to the author.
- **The only other addresses** are Microsoft's, for the Intune and Azure features you use, GitHub's, for the version check on your PC, which can be turned off, and your alert link, if you set one. The agent asks GitHub for nothing unless you turn that on. Usage data, to the author, is off until you turn it on.
- **A closed network works,** with SCCM or a file share and the version check turned off.
- More: [every address, and how to turn it off](docs/YOUR-ENVIRONMENT.md).

## Start in 3 minutes

**The fastest first look takes about 3 minutes and installs nothing:** start TrackVice, open **Devices > Intune / cloud > Autopilot in Intune** and sign in. You see the devices Intune is setting up, a few minutes behind and without log lines. Nothing is changed in Intune.

The first time in a tenant, an administrator may have to approve Microsoft's sign-in app once, to read devices only. **Copy message to admin** in the sign-in window gives you the text to send.

No tenant at hand? Choose **More choices**, then **Look around**: it plays a made-up deployment. Only want to watch the PC you are on? Choose **I just want to follow this PC**.

## Then follow every step

To follow every step and log line, live, add the agent:

1. **Download and start TrackVice** on your own PC. SmartScreen warns on the first start.
2. **Choose Set up a customer.** One window makes the storage, the customer and the script in Intune. About 10 minutes, once you have the roles.
3. **Enroll a test device.** It shows up in the device list during setup, and you watch every step.

**[Quick start](docs/QUICKSTART.md)** has each click. For SCCM task sequences, see [Follow SCCM task sequences](docs/FEATURES.md#b-follow-sccm-task-sequences). Something wrong? **[Troubleshooting](docs/TROUBLESHOOTING.md)**.

## What it looks like

<img src="docs/images/trackvice-new-watch-ts.png" width="760" alt="A running task sequence: the finished groups folded, and the step that is probably running">

<img src="docs/images/trackvice-new-customers.png" width="760" alt="The Customers page: a card for each customer">

<img src="docs/images/trackvice-new-mobile.png" width="760" alt="The Mobile page: phones and tablets grouped as Needs attention, Waiting, Not checked in and Healthy">

## What you need

| | |
|---|---|
| Windows | Windows 10 or 11, or Windows Server 2016 or later, on your own PC |
| Permissions | Reading from Intune: an account that can read devices there, and `DeviceManagementManagedDevices.Read.All`. Adding the agent: an account that may add a script in Intune and, by default, a storage account in the customer's Azure. SCCM: a role that reads deployment status. See [the full table](docs/REFERENCE.md#permissions) |

## Is it safe?

- **It only reads** until you press a button that says it makes or changes something, such as **Set up a customer**. It never starts, retries or cancels a deployment.
- **The agent is optional.** It is TrackVice itself, running without a window on a device while it deploys. It sends what it sees to the place you chose, and removes itself 48 hours after the deployment is done.
- **It sends** the device name, serial number, and the user's name and sign-in name. Passwords, keys and tokens it recognises are masked. On MDM errors it also sends Windows' MDM event logs, unmasked; you can turn that off.
- **The files are not code signed yet.** SmartScreen warns on the first start. Each release has `SHA256SUMS.txt`: [how to check a download](SECURITY.md#checking-a-download).
- More in [SECURITY.md](SECURITY.md) and [docs/PRIVACY.md](docs/PRIVACY.md).

## Documentation

Start at the [documentation start page](docs/README.md).

- [Quick start](docs/QUICKSTART.md): from download to the first device.
- [What TrackVice does](docs/FEATURES.md), with pictures, and [the agent, in short](docs/AGENT-START.md).
- [Troubleshooting](docs/TROUBLESHOOTING.md): what you see, the usual cause and the fix.
- For an approval: [Requirements](docs/REQUIREMENTS.md), [Security summary](docs/SECURITY-SUMMARY.md), [Data protection](docs/DATA-PROTECTION.md), [Support](docs/SUPPORT.md) and [Remove TrackVice](docs/REMOVE.md).
- In depth: [Privacy and data](docs/PRIVACY.md) and the [Reference](docs/REFERENCE.md).

## What's new in 3.1.5

- **Easier to start.** **Set up a customer** says what you need before you need it, and **Copy request to the customer** puts it in one message.
- **Customers.** A customer read from Intune only is no longer shown as a problem, and two customers that are probably one can be merged with **Merge…**.
- **Task sequences.** The Compact window and the classic list of Watch show the step that runs.
- **Plainer names**, such as **Update the agents**. Ctrl+K still finds them by the old words.
- No agent update is needed.

Every change: [CHANGELOG.md](CHANGELOG.md). Earlier versions: [docs/HISTORY.md](docs/HISTORY.md).

## Using TrackVice? Tell me

- **Using it?** **Help > Tell the author you use TrackVice**, or a [GitHub discussion](https://github.com/Baldissera88/TrackVice/discussions).
- **A problem or an idea?** Open an [issue](https://github.com/Baldissera88/TrackVice/issues/new/choose). The Help menu fills in the form, and you send it: [what each one sends](docs/FEATURES.md#help-menu-tell-the-author-report-a-problem-suggest-a-feature).

## License

Free to use under the [Vice Tools License](LICENSE). **In plain words:**

- Use it at work and for your customers, in a company or a municipality. A consultant may bill for the time spent using it.
- You may adapt the scripts in `agent/` for your own use. The rest of the source is public to read, not to copy, change or share without permission.
- No warranty: test it yourself first.

The license decides, not this summary. PolicyVice has its own license. Versions up to 2.5.0 keep the MIT license. Questions: [dbal.itx@gmail.com](mailto:dbal.itx@gmail.com).

## Credits

Developed by **Daniel L. Baldissera**.
