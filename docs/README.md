# TrackVice documentation

På dansk: [Kom godt i gang](da/README.md) · [Sikkerhed](da/SIKKERHED.md) · [Databeskyttelse](da/DATABESKYTTELSE.md)

Start here. Pick what you want to do, and read that one page. New to TrackVice? The [front page](../README.md) says what it is and has the fastest first look.

## I want to…

| I want to… | Read |
|---|---|
| Know what leaves our network | No TrackVice service or account. Every address TrackVice and the agent talk to, who owns it, and how to turn it off: [Runs inside your own environment](YOUR-ENVIRONMENT.md) |
| See it work without installing anything | `TrackVice.exe` runs without an install. **Look around** plays a made-up deployment, and a sign-in lists the Autopilot devices Intune is setting up: [Quick start](QUICKSTART.md) |
| Follow Autopilot at a customer | **Set up a customer** makes the storage, the customer and the script in Intune in one window: [the short way](QUICKSTART.md#the-short-way) |
| Follow SCCM task sequences | Read them from your site, or add the agent to a task sequence: [Follow SCCM task sequences](FEATURES.md#b-follow-sccm-task-sequences) |
| See phones | The Mobile page shows the Android and iOS/iPadOS devices enrolled in Intune: [Phones and tablets (Mobile)](REFERENCE.md#phones-and-tablets-mobile) |
| Share a live view | Give someone without TrackVice a link to a web page that follows a device: [TrackVice Live](LIVE.md) |
| Work without Azure | Use a file share, Status through Intune or a web server of your own: [Following devices without Azure storage](WITHOUT-AZURE.md) |
| Fix a problem | Find what you see, with its usual cause and fix: [Troubleshooting](TROUBLESHOOTING.md) |
| Get it approved | One page for a change board: [Security summary](SECURITY-SUMMARY.md). A sheet for the data protection officer: [Data protection sheet](DATA-PROTECTION.md). What it needs: [Requirements](REQUIREMENTS.md) |
| Remove it | Everything it made, and what is left to do by hand: [Remove TrackVice](REMOVE.md) |
| Know what is collected | What the agent collects, where it is kept, for how long and how to delete it: [Privacy and data](PRIVACY.md) |

## All pages

**To get going**

| Page | Contents |
|---|---|
| [QUICKSTART.md](QUICKSTART.md) | The short way to the first device, Set up a customer step by step, Check my setup, and the words used |
| [FEATURES.md](FEATURES.md) | What TrackVice does, with pictures: the ways to follow a deployment, every feature, signing in and the Help menu |
| [AGENT-START.md](AGENT-START.md) | The agent, in short: what it is, the ways to add it, which to pick, and the five things people ask |
| [TROUBLESHOOTING.md](TROUBLESHOOTING.md) | What you see, the usual cause and the fix, in one table |

**For an approval**

| Page | Contents |
|---|---|
| [REQUIREMENTS.md](REQUIREMENTS.md) | Windows, .NET, Intune licences, Azure and SCCM: what is needed, and what is not stated |
| [SECURITY-SUMMARY.md](SECURITY-SUMMARY.md) | One page: what runs where and as whom, what it can change, addresses, secrets, updates, what to allow |
| [DATA-PROTECTION.md](DATA-PROTECTION.md) | A sheet to file: roles, which personal data, where, how long, who can read it, how to answer a request |
| [YOUR-ENVIRONMENT.md](YOUR-ENVIRONMENT.md) | Runs inside your own environment: what there is not, where the data is, every address, a closed network, the firewall list |
| [SUPPORT.md](SUPPORT.md) | Which versions are supported, how to get help, how security fixes are announced |
| [REMOVE.md](REMOVE.md) | Leave nothing behind: tenant, Azure, SCCM, devices and the administrator's PC, with a checklist |

**In depth**

| Page | Contents |
|---|---|
| [AGENT.md](AGENT.md) | The agent, in full: customer storage, Hosted storage, the customer code, task sequences, updates, Key Vault, troubleshooting |
| [LIVE.md](LIVE.md) | TrackVice Live: turn it on for a customer, share a device or all devices, stop links, what viewers see, cost |
| [WITHOUT-AZURE.md](WITHOUT-AZURE.md) | Status through Intune and Your own web server: what they give, set up, test and limits |
| [PRIVACY.md](PRIVACY.md) | What is collected about devices and users, where it is kept, for how long, and how to delete it |
| [REFERENCE.md](REFERENCE.md) | What TrackVice shows and follows, every finding, settings, the command line, keys, the same setup on every PC, permissions, privacy and limits |
| [SECURITY.md](../SECURITY.md) | Supported versions, how to report a vulnerability, what the agent does on a device, and how to check a download |

**Versions**

| Page | Contents |
|---|---|
| [CHANGELOG.md](../CHANGELOG.md) | Every change, version by version |
| [HISTORY.md](HISTORY.md) | The highlights of each version, as the front page showed them |
| [ROADMAP.md](../ROADMAP.md) | What is planned |

**For the author, and for building it yourself**

| Page | Contents |
|---|---|
| [TESTING.md](TESTING.md) | The checklist for checking TrackVice against the logs during real deployments |
| [RELEASE.md](RELEASE.md) | How a release is made |
| [Build from source](REFERENCE.md#build-from-source) | The build commands and the source layout |

TrackVice is free to use under the [Vice Tools License](../LICENSE).
