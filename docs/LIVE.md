# TrackVice Live

TrackVice Live is a web page that follows a deployment while it happens, for people who do not have TrackVice: the user at the PC, a colleague in another office, a field engineer, or a service desk wall screen. You share a link; they open it in any browser. There is no sign-in, no app and no server of ours. The page and the data stay in the customer's own storage account.

New in TrackVice 2.8.0. It works with **customer storage**, the storage account in the customer's own Azure that Set up a customer makes. For Hosted storage it is coming later.

## Contents

- [What the viewer sees](#what-the-viewer-sees)
- [Turn on live view for a customer](#turn-on-live-view-for-a-customer)
- [Share one device](#share-one-device)
- [Share all devices of a customer](#share-all-devices-of-a-customer)
- [Links: how long they work, and stopping them](#links-how-long-they-work-and-stopping-them)
- [What viewers see, and what they never see](#what-viewers-see-and-what-they-never-see)
- [Names of scripts, remediations and apps](#names-of-scripts-remediations-and-apps)
- [Agents older than 2.8](#agents-older-than-28)
- [Turn off live view](#turn-off-live-view)
- [Live data is reported by the devices](#live-data-is-reported-by-the-devices)
- [What is where](#what-is-where)
- [Check my setup](#check-my-setup)
- [Storage firewall](#storage-firewall)
- [Cost](#cost)
- [Update the agents](#update-the-agents)
- [Troubleshooting](#troubleshooting)

## What the viewer sees

A **device link** shows one device: how far it is, the phase it is in, the app installing now, time left, the items done, and when something fails, what happened and what to do, with a reference such as `7KQM · 5V6W` (the device, then the deployment) to give the service desk. **Simple** uses plain words for the person at the PC; **Technical** shows every item, state and error code. The viewer can switch between them.

<img src="images/trackvice-live-device.png" width="620" alt="A device link in Simple: progress, the phase, the app installing now and time left">

<img src="images/trackvice-live-technical.png" width="620" alt="The same device in Technical: every item with its state, and the findings with what to do">

<img src="images/trackvice-live-phone.png" width="390" alt="A device link on a phone">

A **link to all devices** shows every device of the customer that writes the live view: running, stopped, finished today, with today's numbers. A device opens in the same page, also from the Finished today list, and Back returns.

<img src="images/trackvice-live-customer.png" width="620" alt="A link to all devices of a customer: devices that need attention, then the devices deploying now">

The page updates by itself: every 15 to 30 seconds while the device works, more slowly when it is done or the tab is hidden. Each summary carries when the PC wrote it (at least every minute while it deploys) and when something last changed. The page tells a PC that has stopped writing (it may be off, restarting or offline) from one that writes but has had no news for a while, and says when it restarts and when a new deployment starts on the same device. Times are in the viewer's time zone.

## Turn on live view for a customer

Once per customer, in **Customers > Live view…** (or Ctrl+K, "Live view settings"):

1. Choose **Turn on live view…**. TrackVice signs in to the customer's Azure (the same sign-in as Make new links in Customer code: Storage Account Contributor on the customer's storage account).
2. It reads the account key for this step only; the key is not kept.
3. In the customer's storage account it makes the private containers `trackvice-live` and `trackvice-web`, sets their access policies, adds the lifecycle rule `trackvice-live-cleanup` (summaries are deleted 7 days after their last change, or 30 days when chosen in Keep data, next to `trackvice-cleanup`), publishes the page `trackvice-web/live/index.html`, and publishes `agent/live.json` signed by your PC.
4. Agents 2.8 and newer read `agent/live.json` within 10 minutes and start writing.

It needs the customer code on this PC (Set up a customer made it) and the update signature the customer's agents follow. TrackVice refuses when either is missing or when the agents follow another PC's update signature: turn it on from the PC that set the customer up. "Allow storage account key access" must stay on, as it is for every customer storage account.

If the lifecycle rule cannot be added, nothing is published: no summary is ever kept longer than chosen (7 days unless you chose 30 in Customers > Keep data…, which sets the rule again).

Turning it on again changes nothing that is there: links made before keep working.

## Share one device

Open the device from **Devices > Devices with the TrackVice agent**, then **Share live view…** next to Collect diagnostics (also in the tools menu and Ctrl+K, "Share live view of this device").

- **What they see**: one line from the customer's settings. **Change…** opens the customer's live view settings; a link can never show more than they allow.
- **Link ends after**: 8 hours, **24 hours**, 3 days or 7 days.
- **Opens in**: **Simple** or Technical.
- **Note**: for you, such as "Sent to Anna in Teams". It stays on this PC.
- **Make link** signs in to the customer's Azure when needed, signs the link and shows it masked. **Copy link** or **Copy as message** (the link, one sentence and when it ends) put it on the clipboard.

If the device already has an active link made on this PC, the window says so, with **Copy again**.

<img src="images/trackvice-live-share.png" width="620" alt="Share live view with a link ready to copy">

## Share all devices of a customer

In **Customers > Live view… > Share all devices**: choose 1 day, **7 days** or 30 days and a note, then **Make link** for slot A or slot B. Two such links can be active at once. When both are in use, **Replace…** stops the link in that slot and makes a new one.

Devices appear once their agent is 2.8 or newer and has written the live view.

## Links: how long they work, and stopping them

| Link | Ends after | Stopped by |
|---|---|---|
| One device | 8 h, 24 h (default), 3 days, 7 days | **Stop all device links…**, or Stop on any device link |
| All devices, slot A or B | 1 day, 7 days (default), 30 days | **Stop** on that link, or Replace |
| The agents' upload link | 2 years | **New live upload link…** |

A link stops working on its own at its end. The page then says "This link expired".

**Device links stop as a group.** Stopping one device link stops every device link of the customer within 30 seconds. TrackVice lists the other active device links made on this PC with a tick box each: the ticked ones are signed again with the same link ID and the same end, and copied so you can send them again. **Stop all live links…** stops device links and both slots at once. A stopped link says "This link was turned off by the person who shared it".

**Customers > Live view > Active links** lists the links made on this PC: ID, device or slot, note, made, ends, and Active, Expired or Stopped, with **Copy again** and **Stop**. Links that ended are forgotten 30 days later. Links made on other PCs are not listed: stop all device links or a slot to be sure.

<img src="images/trackvice-live-links.png" width="620" alt="Customers > Live view: the slots, the active links and the links that ended">

**New live upload link…** replaces the link the agents write with and publishes it in `agent/live.json`. Agents use it within 10 minutes; their live writes are refused until then. The deployments are not affected.

## What viewers see, and what they never see

Set per customer in **Customers > Live view > What viewers see**, and published in the signed `agent/live.json`. The agent applies them on the device before anything is written, so no link can show more.

| Setting | Choices | Default | Shows |
|---|---|---|---|
| User names | Hidden, First name, Full name | **Hidden** | "Anna" or "Anna Hansen". Never the sign-in name or e-mail |
| Device names | Shown, Replaced by a code | Shown | `Device 7F3A9C1B` instead of the computer name, for customers whose device names hold user names |
| Finding details | Off, On | **Off** | The longer text of each finding, cleaned. Off still shows what went wrong and what to do |
| Organization name | text | the customer's name | At the top of the page |
| Shared by | text | empty | In the footer, such as "Contoso IT Service Desk" |

**Never in the live view, whatever the settings:** the user's sign-in name or e-mail, serial numbers, the SMBIOS UUID, MAC and IP addresses, Wi-Fi names, tenant, Entra and Intune device IDs, install command lines, script output, log lines, event text, registry values, file paths, links, and your notes. Passwords, keys and tokens are masked as in the session.

The page has a **Hide names** button for screen sharing; it changes only what that screen shows.

## Names of scripts, remediations and apps

A device knows platform scripts and remediations, and some apps, by ID only, so the page shows `Platform script bd9d626e`. From 2.9.1 the page shows their names when TrackVice on your PC has read them from Intune for the customer: with [Names from Intune](REFERENCE.md#names-from-intune), or by itself when you open a device in **Devices with the TrackVice agent** with an Intune sign-in for the customer at hand.

- TrackVice writes the names to `trackvice-web/live/names.json`, next to the page, with the account key when you turn on live view, make or renew a link, publish the page (Replace, or before Update the agents) or make a new live upload link. Each such write also gives this PC a write link for that one file (write only, 30 days, kept encrypted like the other links), and TrackVice uses it without a sign-in when it reads names or new items for a device with the agent, at most every 3 hours (an unchanged file once a day). The agents' upload link is for `trackvice-live` and cannot change the file. Nothing else is in it: the item IDs the summaries use or the label a device shows, each with a name, at most 2,000 names and 128 KB. The agents do not read Intune.
- Only items that the customer's agent uploads of the last 7 days named by ID are in it, as TrackVice on this PC read those uploads (devices you opened, Statistics, Compare, reports), not every script and app of the tenant.
- A link carries a second signature for this one file, read only, under the same access policy, start and end as the link: TrackVice keeps a read-only copy of the device and customer access policies on `trackvice-web` for it, so Stop and the link's end stop it too. No link can read anything else because of it. The signature is the `n` parameter after the token (`#tvl1....&n=...`), which a page from before 2.9.1 ignores, so the link works there too and shows IDs. Links made before 2.9.1 keep working and show IDs.
- The page reads the file only while something on it shows an ID, then at most every 10 minutes. It treats the names as untrusted text, and shows the ID when the file is missing, refused, too big or not valid. **Technical** shows the label with the start of the ID under the name.
- **Stop all live links** and **Turn off** delete the file. TrackVice writes it again when you make a link, publish the page, or open a device with the agent.
- TrackVice never replaces the page in storage with an older one, and replaces an older one when it publishes or makes a link. Update TrackVice on every PC that publishes for a customer, so they all have the same page.

Saving the settings publishes `agent/live.json` again, with the write link of Update the agents when this PC has it, else after a sign-in to the customer's Azure.

## Agents older than 2.8

Agents before 2.8 do not write the live view. A link to such a device still works later:

- **Share live view** says "This device's agent is too old for live view" and offers **Update the agents…** when the customer's agents are not offered 2.8 yet. The link points at the blob that the agent writes once it has updated itself to 2.8, usually within 10 minutes after 2.8 is there for the customer's devices; until then the page says the agent is too old and waits.
- Such a link follows that deployment only, not a later reinstall of the device.
- The link to all devices shows devices from the moment their agent is 2.8.

Check my setup says how many devices of the last 7 days run an older agent.

## Turn off live view

**Customers > Live view > Turn off…** removes every live view access policy (every link stops within 30 seconds), publishes `agent/live.json` with live view off (agents stop writing within 10 minutes) and deletes the page and the names for it. The containers and the lifecycle rule stay, so what is there is deleted within 7 days.

## Live data is reported by the devices

Everything the page shows comes from the devices, and is not proof of anything. Anyone who has the customer code (any Intune administrator of the customer, or whoever reads a task sequence package or `smsts.log`) can read `agent/live.json` and write summaries to `trackvice-live`, as they can upload sessions today. They cannot read the summaries or the links. The page treats every summary as untrusted text: fixed lists, caps, no markup, and a summary must sit at the name it claims.

A device decides on the device which deployment writes its summary: the newest session on that device. When someone else writes a device's summary, the agent notes it in its log and writes its own again after 5 minutes; it never gives the summary up for good. The read links make Azure answer every summary as a file to download (`rsct=application/json`, `rscd=attachment`), so a summary opened by itself in a browser is never shown as a page.

## What is where

In the customer's storage account:

```text
trackvice/          the sessions and logs, as before; nothing changes here
trackvice-agent/    + agent/live.json      the live view settings, signed with your update signature
trackvice-live/     NEW, private           d/<device>.json, one summary per device, written by the agents
                                           access policies live-up-N, live-dev-N, live-cust-a-N, live-cust-b-N
trackvice-web/      NEW, private           live/index.html, the page; access policy page-N
                                           live/names.json, names of scripts, remediations and apps (2.9.1), written by TrackVice
                                           read-only copies of live-dev-N, live-cust-a-N, live-cust-b-N for it
```

`<device>` is a code made from the device's hardware ID (the SMBIOS UUID, else the lowest wired network adapter) and a value per customer, so the name says nothing about the device and stays the same when the device is installed again. A device link then follows the device: after a reinstall it shows the new deployment. A device with neither ID (some virtual machines, devices with only Wi-Fi) gets a code per session, and its link follows that one deployment only; `/agent-check` shows `sid` as the source then.

The whole container `trackvice-live` falls under the cleanup rule: anything in it is deleted 7 days after its last change.

On your PC: the links you made, with their notes (encrypted for your Windows account, as the customer codes are), the agents' upload link, the page link and the write link for the names. The account key is never kept.

A link looks like `https://<account>.blob.core.windows.net/trackvice-web/live/index.html?...#tvl1....`. The part after `#` holds the read-only access to one device or to the container's summaries; browsers never send it to any server. Anyone who has the whole link can open it until it ends or is stopped, so share it like any link to internal data, and choose the shortest time that works.

## Check my setup

With live view on, Check my setup adds:

- **Live view page**: the page in storage is the one of this TrackVice, the page of an older version (Update), or changed outside TrackVice (Replace). TrackVice reads the page itself for this. A page that is not the one of the version it names is a warning, and so is one that says it is newer than this TrackVice: it is not replaced, so update TrackVice on this PC and check again.
- **agent/live.json**: signed by this PC, live view on, and when the agents' upload link ends (a warning 60 days before).
- **Live view containers and access policies**, and the cleanup rule: read with the account key, so **Check** in Customers > Live view signs in and checks them, with the storage firewall.
- **Agents that write the live view**: how many devices of the last 7 days run an agent older than 2.8.

## Storage firewall

When the customer's storage account only allows some networks (Networking: "Enabled from selected networks", or public access off), a link works only from those networks: someone at home or on a phone sees an error. The share window and Check say so. TrackVice changes no network setting.

## Cost

The customer pays, in the customer's storage account (standard, hot, locally redundant). Roughly:

- A device that deploys for a day: about 1,000 small writes, about 0.01 USD.
- A device page open all day: about 0.002 USD and 3 MB of data.
- A page of all devices with 200 devices open all day: about 0.02 USD and 0.3 to 0.6 GB of data.

Hidden tabs slow down, and pages left open pause after 12 hours. The summaries themselves take almost no space and are deleted after 7 days.

<a id="publish-agent-update"></a>

## Update the agents

Update the agents publishes the page of each customer with live view on before the agent, when a sign-in to the customer's Azure is at hand without asking. Otherwise the page follows with the next link you make, or with Check in Customers > Live view. Agents from 2.8 write summaries that every 2.8 page reads.

## Troubleshooting

| The page says | What to do |
|---|---|
| This link is incomplete | The link was cut, for example by a mail program. Copy the whole link again. |
| This link expired | The link's end date has passed (Azure: 403 `AuthenticationFailed`). Make a new link. |
| This link was turned off | Someone stopped it, or all device links were stopped (Azure: 403 `AuthenticationFailed` before the link's end). Make a new link. |
| Not started yet | The device has not written the live view yet: is its agent installed, 2.8 or newer, and is live view on? `/agent-check` on the device shows the live view line. |
| This device's TrackVice agent is too old | Update the agents; the agent updates itself, usually within 10 minutes. |
| The storage account does not allow this network | See [Storage firewall](#storage-firewall). |
| Live view is not set up for this organization anymore | Live view was turned off, or the container was deleted. |

### What Azure answers

Azure gives few details when it refuses a live view link. The error code is in the `x-ms-error-code` header, which the browser's developer tools show:

| HTTP and code | Meaning |
|---|---|
| 403 `AuthenticationFailed` | The link has ended, or its access policy was removed or replaced (Stop, Stop device links, Turn off). Azure gives the same answer for both: a link refused before its end date was stopped. A stop takes effect within seconds. |
| 403 `AuthorizationFailure` | The storage firewall does not let this network in. See [Storage firewall](#storage-firewall). |
| 403 `AuthorizationPermissionMismatch` | The link's access policy does not allow reading. TrackVice never makes such a link: turn on live view again. |
| 404 `BlobNotFound` | The device has not written its summary yet, or it was deleted 7 days after the last change. |

Check my setup and **Check** in Customers > Live view read the page and `agent/live.json` with their links and explain these answers in the same words. A refused page link is fixed with **Replace**, which publishes the page with a new page link. Device and customer links made before keep working.

On a device, `TrackVice.exe /agent-check` as administrator prints whether live view is on, when its settings were published, where the device's code comes from (`uuid`, `mac` or `sid`), the last write and whether a newer deployment on the device took over, and how often someone else wrote the device's summary. The agent's log (`C:\Program Files\TrackVice Agent\agent.log`) has a line for each change.
