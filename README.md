<p align="center">
  <img src="docs/images/logo.png" alt="TrackVice logo" width="112">
</p>

<h1 align="center">TrackVice</h1>

<p align="center">
  Watch a Windows deployment while it happens: Intune Autopilot and SCCM task sequences, on the device or from your own PC. Also see the status of the phones and tablets enrolled in Intune. No TrackVice service and no account: a deployment's data stays in your own or your customer's tenant, storage or share.
</p>

![TrackVice following an Autopilot deployment](docs/images/trackvice-autopilot.png)

**[Download the latest release](https://github.com/Baldissera88/TrackVice/releases/latest)**: `TrackVice.msi` installs it, `TrackVice.exe` runs without an install. It needs .NET Framework 4.5 or later, which Windows 10 and 11 have.

<p>
  <img alt="Version 3.1.5" src="https://img.shields.io/badge/version-3.1.5-005fb8">
  <a href="../../actions/workflows/build.yml"><img alt="Build" src="../../actions/workflows/build.yml/badge.svg"></a>
  <img alt="Windows 10, 11 and Server 2016 or later" src="https://img.shields.io/badge/Windows-10%20%7C%2011%20%7C%20Server%202016%2B-0078d4">
  <img alt=".NET Framework 4.5 or later, included in Windows" src="https://img.shields.io/badge/.NET%20Framework-4.5%2B%20(in%20Windows)-512bd4">
  <img alt="No dependencies" src="https://img.shields.io/badge/dependencies-none-0f7b0f">
  <a href="LICENSE"><img alt="Vice Tools License" src="https://img.shields.io/badge/license-Vice%20Tools%20License-6b4fbb"></a>
</p>

## What it is

- **Autopilot, from Intune and live.** Sign in, and you see the devices Intune is setting up, as Intune reports them. With the small TrackVice agent on the devices, you see every step, app and policy while it happens.
- **SCCM task sequences.** Read from your site, or followed from the device itself, also in Windows PE.
- **Phones and tablets.** The status of the Android and iOS/iPadOS devices enrolled in Intune.
- **The log line behind each step.** Where TrackVice reads the device itself, on the PC or through the agent, a step shows its raw log line, and **Open in LogVice** opens the log at that line.
- **Several customers in one window.** Look at all of them or at one.

## Runs inside your own environment

- **No service, no account.** No TrackVice server, sign-up or licence check, and no app of the author in your tenant.
- **Devices send only to a place you chose:** by default a storage account in the customer's own Azure, or a file share in your network. Nothing goes to the author.
- **The only other addresses** are Microsoft's, for the Intune and Azure features you use, and GitHub's: for the version check, and for a PolicyVice download by the agent when a device has MDM errors. Both can be turned off. Anonymous usage data, to the author, is off until you turn it on.
- **A closed network works.** With SCCM or a file share, and those two turned off, nothing is asked outside your network.
- More: [every address, and how to turn it off](docs/YOUR-ENVIRONMENT.md).

## Start in 3 minutes

**The fastest first look takes about 3 minutes and installs nothing:** start TrackVice, open **Devices > Intune / cloud > Autopilot in Intune** and sign in. You see the devices Intune is setting up, as Intune reports them: a few minutes behind the device, and without log lines. Nothing is changed in Intune.

No tenant at hand? Choose **Look around** on the welcome page: it plays a made-up Autopilot deployment. Only want to watch the PC you are on? Choose **Follow this PC**: it needs no setup.

## Then follow every step

To follow every step and log line of each device, live, add the agent:

1. **Download and start TrackVice** on your own PC. SmartScreen warns on the first start, because the files are not code signed.
2. **Choose Set up a customer.** One window makes the storage, the customer and the script in Intune. About 10 minutes.
3. **Enroll a test device.** It shows up in the device list during setup, and you watch every step.

**[Quick start](docs/QUICKSTART.md)** has each click. For SCCM task sequences, see [Follow SCCM task sequences](docs/FEATURES.md#b-follow-sccm-task-sequences). Something wrong? **[Troubleshooting](docs/TROUBLESHOOTING.md)**.

## What it looks like

<img src="docs/images/trackvice-new-watch-ts.png" width="760" alt="A running task sequence: the finished groups folded, and the step that is probably running">

A task sequence read from the SCCM site, with the step that is probably running now.

<img src="docs/images/trackvice-new-customers.png" width="760" alt="The Customers page: a card for each customer">

Customers: a card for each one, with its storage, agents, live view and the first thing to fix.

<img src="docs/images/trackvice-new-mobile.png" width="760" alt="The Mobile page: phones and tablets grouped as Needs attention, Waiting, Not checked in and Healthy">

Mobile: phones and tablets, grouped by what they need.

## What you need

| | |
|---|---|
| Windows | Windows 10 or 11, or Windows Server 2016 or later, on your own PC |
| Permissions | Reading from Intune: an account that can read devices there. Adding the agent: an account that may add a script in Intune and, by default, a storage account in the customer's Azure. SCCM: a role that reads deployment status. See [the full table](docs/REFERENCE.md#permissions) |

## Is it safe?

- **It only reads.** TrackVice never starts, retries or cancels a deployment. It creates something only when you press a button that says so, such as **Set up a customer**.
- **The agent is optional.** It is TrackVice itself, running without a window on a device while it deploys. It sends what it sees to the place you chose, masks the passwords, keys and tokens it recognises, and removes itself 48 hours after the deployment is done.
- **The files are not code signed yet.** SmartScreen warns on the first start. Each release has `SHA256SUMS.txt` with the hash of every file.
- More in [SECURITY.md](SECURITY.md) and [docs/PRIVACY.md](docs/PRIVACY.md).

## Documentation

Start at the [documentation start page](docs/README.md): it has an "I want to…" table.

- [Quick start](docs/QUICKSTART.md): from download to the first device.
- [What TrackVice does](docs/FEATURES.md): every feature, with pictures.
- [The agent, in short](docs/AGENT-START.md): what it is, how to add it, and what people ask.
- [Troubleshooting](docs/TROUBLESHOOTING.md): what you see, the usual cause and the fix.
- [Privacy and data](docs/PRIVACY.md): what is collected, where it is kept and how to delete it.
- [Reference](docs/REFERENCE.md): permissions, settings, the command line and keys.

## What's new in 3.1.5

- **Easier to start.** **Set up a customer** says what you need before you need it, and **Copy request to the customer** puts it in one message.
- **Customers.** A customer read from Intune only is no longer shown as a problem, and two customers that are probably one can be merged with **Merge…**.
- **Task sequences.** The Compact window and the classic list of Watch show the step that runs.
- **Plainer names**, such as **Update the agents**. Ctrl+K still finds them by the old words.
- No agent update is needed.

Every change: [CHANGELOG.md](CHANGELOG.md). Earlier versions: [docs/HISTORY.md](docs/HISTORY.md).

## Using TrackVice? Tell me

- **Using it?** The author only knows when you say so: **Help > Tell the author you use TrackVice**, or a [GitHub discussion](https://github.com/Baldissera88/TrackVice/discussions).
- **A problem or an idea?** Read [Troubleshooting](docs/TROUBLESHOOTING.md) first, then open an [issue](https://github.com/Baldissera88/TrackVice/issues/new/choose). **Help > Report a problem** and **Help > Suggest a feature** fill in the form, and you send it: [what each one sends](docs/FEATURES.md#help-menu-tell-the-author-report-a-problem-suggest-a-feature).

## License

TrackVice is free to use, also at work and for customers, under the [Vice Tools License](LICENSE). The source code is public so you can see what TrackVice does, but it may not be copied, changed or shared without permission. Versions up to 2.5.0 keep the MIT license they were released with.

For other uses or questions, write to [dbal.itx@gmail.com](mailto:dbal.itx@gmail.com).

## Credits

Developed by **Daniel L. Baldissera**.
