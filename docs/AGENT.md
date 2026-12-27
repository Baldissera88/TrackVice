# The TrackVice agent

Intune and SCCM only know what a device has reported. The agent is TrackVice itself, running on the device without a window while it deploys. It reads the device the way the window does and uploads the whole session as it changes: every app, policy and task sequence step, with the log lines, registry values and events behind them.

On your own PC, **Devices > Intune / cloud > Devices with the TrackVice agent** lists every device that has uploaded and follows one live, and **Devices > Wall view** shows them all on one screen. For task sequences, **Devices > SCCM / on-premises** has the same list for devices with the agent in a task sequence. The switch at the top of the Devices menu chooses the side.

**New to the agent?** Read the short guide first: [AGENT-START.md](AGENT-START.md) has what the agent is, the ways to add it, which to pick and the five things people ask, on one page. This page is the full guide.

![Devices with the TrackVice agent](images/trackvice-agent-list.png)

## What the agent is, the three ways to add it, which to pick

**What it is.** A copy of TrackVice that runs on a device while it deploys, as SYSTEM and without a window, sends what it sees to a place you chose, and removes itself two days after the deployment is done. You read it from your own PC.

**You may not need it for a first look.** Without the agent TrackVice already shows the Autopilot devices Intune is setting up (**Devices > Intune / cloud > Autopilot in Intune**: sign in, nothing installed, about 3 minutes) and the task sequences an SCCM site reports. The agent adds what Intune and the site do not have: every step and log line, live, also in Windows PE. See [QUICKSTART.md](QUICKSTART.md).

**The three ways to add it.** All three are in **Set up a customer**, on its Devices step, and all three install the same agent.

| Way | What TrackVice does | Pick it when |
|---|---|---|
| **Intune / Autopilot** | Adds a script in Intune (under Platform scripts) and assigns it to a group | The devices are set up with Autopilot. Start with a group that holds one test device |
| **I add the script myself** (a choice under Intune / Autopilot) | Gives you the script and the command, and changes nothing in Intune or on the site | Someone else adds scripts in the tenant, or you want to try it by hand on one test PC first. See [Test on one device first](#test-on-one-device-first) |
| **SCCM task sequence** | Makes the package **TrackVice agent** on the site and adds two steps to the task sequence you pick, after you confirm | The devices are installed with a task sequence. See [SCCM task sequences](#sccm-task-sequences) |

**Both** on the same step does Intune / Autopilot and SCCM task sequence for one customer.

**Where the data goes** is the other choice, on the first page of Set up a customer:

| Place | Pick it when |
|---|---|
| **Azure** (the default) | Always, unless one of the next two fits better. The data is kept in customer storage, a storage account in the customer's own Azure, and devices reach it from anywhere, also during Autopilot at home. See [Customer storage](#customer-storage) |
| **A file share in your network** | The devices are on the company network (Hybrid Autopilot, task sequences) and the customer has no Azure subscription. See [Alternative: a folder instead of a storage account](#alternative-a-folder-instead-of-a-storage-account) |
| **Status through Intune** | No storage at all is wanted. It is not the agent: a remediation reports about once an hour. See [Alternative: no Azure at all](#alternative-no-azure-at-all) |

```text
 YOUR PC                          THE CUSTOMER'S AZURE                    THE DEVICE
 -------------------------        --------------------                    ----------
 1. Set up a customer  -------->  storage account (customer storage)
                                    trackvice-agent/   TrackVice for      (downloads TrackVice from here,
                                                       the devices         checks the signature)
 2. A script in Intune, or two steps in a task sequence  ------------->  3. Installs / starts the agent
                                    trackvice/         sessions, logs  <---- 4. Uploads while it deploys
 5. Devices with the TrackVice agent  <---- reads
```

**Customer storage.** **Set up a customer** keeps each customer's data, by default, in customer storage: a storage account in the customer's own Azure. Its uploads, the TrackVice versions its agents install, `agent/settings.json` and Collect diagnostics requests all stay there, and nothing of its devices goes to your Azure. See [Customer storage](#customer-storage). The other place, Hosted storage, is one storage account in your own Azure for all customers. A new PC does not offer it; a PC that set it up before keeps it. It has its own part of this guide: [Hosted storage: the big picture](#hosted-storage-the-big-picture).

## Which part do I read?

| I want to | Read |
|---|---|
| Set this up for the first time | [QUICKSTART.md](QUICKSTART.md): Set up a customer, with customer storage. Or the separate windows: [Set up once: Hosted storage](#set-up-once-hosted-storage), then [Add a customer in three steps](#add-a-customer-in-three-steps), then [Test on one device first](#test-on-one-device-first) |
| Keep each customer's data in its own Azure | [Customer storage](#customer-storage) |
| Use the same setup on a second PC | [Same setup on every PC: Key Vault](#same-setup-on-every-pc-key-vault) |
| Send a new TrackVice version to the devices | [New TrackVice versions](#new-trackvice-versions) |
| Fix a problem | [TROUBLESHOOTING.md](TROUBLESHOOTING.md) (symptom, cause, fix), [Troubleshooting](#troubleshooting) below, and [Where the logs are](#where-the-logs-are) |
| Know who needs which role | [What you need](#what-you-need) |
| Follow SCCM task sequences | [SCCM task sequences](#sccm-task-sequences) |

Setups made before customer codes, with a storage account and links per customer, keep working. They are described in [Setup with links](#setup-with-links-existing-setups).

## Contents

**Start here**

- [What the agent is, the three ways to add it, which to pick](#what-the-agent-is-the-three-ways-to-add-it-which-to-pick)
- [How it works](#how-it-works)
- [What you need](#what-you-need)
- [Hosted storage: the big picture](#hosted-storage-the-big-picture)
- [Set up once: Hosted storage](#set-up-once-hosted-storage)
- [Same setup on every PC: Key Vault](#same-setup-on-every-pc-key-vault)
- [Add a customer in three steps](#add-a-customer-in-three-steps)
- [App registration](#app-registration)
- [The customer code](#the-customer-code)
- [Test on one device first](#test-on-one-device-first)
- [Follow the devices](#follow-the-devices)

**Storage and updates**

- [What is where: the storage layout](#what-is-where-the-storage-layout)
- [New TrackVice versions](#new-trackvice-versions)
  - [What does Update the agents do?](#what-does-update-the-agents-do)
- [Agent updates](#agent-updates)
  - [Update locations](#update-locations)
- [Customer storage](#customer-storage)
- [Change a customer later](#change-a-customer-later)

**On the device**

- [The settings in the code](#the-settings-in-the-code)
- [Assigning it to all devices](#assigning-it-to-all-devices)
- [Alerts in Teams](#alerts-in-teams)
- [Masking of secrets](#masking-of-secrets)
- [Logs from the device](#logs-from-the-device)
- [The MDM pack](#the-mdm-pack)
- [Assigned apps (3.0.5 agents)](#assigned-apps-305-agents)
- [Collect diagnostics](#collect-diagnostics)
- [Statistics and Compare](#statistics-and-compare)
- [Alternative: a Win32 app](#alternative-a-win32-app)
- [Alternative: no Azure at all](#alternative-no-azure-at-all)
- [Alternative: a folder instead of a storage account](#alternative-a-folder-instead-of-a-storage-account)
- [SCCM task sequences](#sccm-task-sequences)
- [Time zone and clock](#time-zone-and-clock)

**Older setups, upkeep and problems**

- [Setup with links (existing setups)](#setup-with-links-existing-setups)
- [Maintenance](#maintenance)
- [Troubleshooting](#troubleshooting)
- [Where the logs are](#where-the-logs-are)
- [Live view (2.8)](#live-view-28)
- [What is uploaded, and security](#what-is-uploaded-and-security)
- [Security in this release](#security-in-this-release)

## How it works

```text
Your PC                     Intune platform script             Device                                  Hosted storage
-------                     ----------------------             ------                                  ------------
Update the agents   ------------------------------------------------------------------------------>  trackvice-agent
                            Install-TrackViceAgent.ps1  --->   reads agent/latest.json, checks the     agent/latest.json
                            ($Customer = 'tv1:...')            signature, downloads TrackVice.exe,     agent/TrackVice-<version>.exe
                                                               checks size and SHA-256
                                                               TrackVice.exe /agent-install /customer
                                                               scheduled task "TrackVice Agent"
                                                               reads logs, ESP keys, events
                                                               uploads sessions/<id>.json.gz  ----->  tv-<customer>
                                                               and logs/<id>.zip
TrackVice lists and follows it  <------------------------------------------------------------------  (viewer link)
```

| | |
|---|---|
| Install | The platform script runs `TrackVice.exe /agent-install /customer "<code>"`. That copies TrackVice to `C:\Program Files\TrackVice Agent`, saves the upload link and the settings, registers the scheduled task **TrackVice Agent** (SYSTEM, at startup), starts it and returns within seconds, so it does not hold up the Enrollment Status Page |
| While it runs | Reads the device every 2 seconds, at below normal priority so the deployment comes first. Uploads a change within a few seconds: at most one upload every 3 seconds, so a burst of log lines is one upload, and longer apart only for a very large session (packing it may take at most 5 % of the time, never more than a minute apart). With nothing new it uploads every minute so the list shows it is alive; that upload sends the session packed last time with the new time, without packing it again. A failed upload is tried again after 10, 20 and then every 30 seconds |
| Restarts | The task starts the agent again. It reads everything since Windows was installed and continues as the same row in the list |
| Idle | With nothing running and nothing new for 30 minutes it reads every 15 seconds and uploads every 10 minutes, or when something changed. It wakes up when something starts, such as account setup after pre-provisioning |
| Logs | Uploads a zip of the device's logs when something fails, when it goes idle and at the end. See [Logs from the device](#logs-from-the-device) |
| Alerts | With an alert link, posts to Teams when something fails and when the deployment is finished. See [Alerts in Teams](#alerts-in-teams) |
| History record | From 2.9.2: when the deployment is done (a task sequence agent: when it ends) it writes one small record, `history/<session>.json` (a task sequence one per run, `history/<session>~<start>.json`), only when the signed `agent/history.json` where it reads its updates says on for its storage account (written once a lifecycle rule deletes the records), with the same upload link, and again if something new ran and ended. It holds the device name, tenant, kind, profile or task sequence, times, result, number of items, the failed item's name, ID and error code, and its version: no log lines, command lines or user names. Kept 13 months (rule `trackvice-history`), so Statistics and reports reach back a year. A store that refuses it (a receiver of your own) is tried a few times and then left alone; the session upload is never held up. Agents before 2.9.2 write none: run Update the agents with 2.9.2 so they update. See [PRIVACY.md](PRIVACY.md#history-records) |
| Updates | Checks the place in its customer code (Hosted storage, or the customer's own storage account) for a newer signed TrackVice at start, every 30 minutes during a deployment and every 6 hours after it, and replaces itself. When the new version does not start within 3 minutes (for example because AppLocker or App Control for Business blocks it), the version it had is put back and the new one is not tried again on that device; a newer one is. A check that failed for a passing reason is tried again sooner. See [New TrackVice versions](#new-trackvice-versions) |
| End | 48 hours after the deployment is done it uploads one last time and removes its task, its registry key and its folder (TrackVice.exe itself at the next restart). Something new that starts in that time, such as an app or a restart, makes it count again when that is done. After pre-provisioning it waits for the user phase without counting. In any case it removes itself 30 days after it was installed |

The first minutes of a deployment happen before Intune can run anything on the device. They are still in the session, because the agent reads the logs and the ESP registry keys back to the Windows install.

The Intune Management Extension runs platform scripts before it installs Win32 apps, which is why a platform script is the recommended way to install the agent.

## What you need

Each sign-in asks for an account with a role, and for consent in the tenant. **Add customer** step 1, **Hosted storage** and the guide with links show the same as a short checklist that you can tick. Signing in changes nothing.

| Sign-in | Account | Role it needs | Consent | Who can give it |
|---|---|---|---|---|
| Hosted storage, a new account | Your Azure account, with the public client of Azure PowerShell | Contributor or Owner on the subscription | None to ask for | An Owner of the subscription: in the Azure portal, open the subscription, then Access control (IAM) and Add role assignment |
| Hosted storage, an existing account | Your Azure account | Storage Account Contributor on the storage account | None to ask for | An Owner of the storage account, its resource group or the subscription, in the same way |
| Add customer and Update the agents, when the account key is not kept | Your Azure account | Storage Account Contributor on the Hosted storage account, to read its key | None to ask for | As above |
| Add customer, the Intune part | An account in the customer's tenant | Intune Administrator, or an Intune role that can add and assign platform scripts. To make the group: the right to make groups, which every user has unless the tenant limited it, or the Groups Administrator role. A dynamic group needs Microsoft Entra ID P1 (or Intune for Education) in the tenant | Admin consent for the delegated permissions `DeviceManagementScripts.ReadWrite.All` and `Group.ReadWrite.All` | For the consent: a Global Administrator, Privileged Role Administrator, Cloud Application Administrator or Application Administrator. For the Intune Administrator role: a Global Administrator or Privileged Role Administrator, in Roles and administrators in the Microsoft Entra admin center. For an Intune role: an Intune Role Administrator |
| Customer code…, Update the script in Intune | An account in the customer's tenant | The same Intune role | Admin consent for `DeviceManagementScripts.ReadWrite.All` | As above |
| Set up a customer or Add customer, with customer storage | An account in the customer's tenant, a guest account there too | Contributor on a subscription or resource group for a new account, or Storage Account Contributor on an existing one | None to ask for | An Owner of the customer's subscription |
| The guide with links, the Intune part | An account in the customer's tenant | The same Intune role | Admin consent for `DeviceManagementScripts.ReadWrite.All` and `GroupMember.Read.All` | As above |

The two Azure roles are Azure built-in roles. Contributor cannot give roles to others, so an Owner is needed for that. Storage Account Contributor allows `Microsoft.Storage/storageAccounts/*`, which covers making the account, reading its keys, the container and the lifecycle rule. The Intune Administrator role is a Microsoft Entra role, shown as Intune Service Administrator in Microsoft Graph. Microsoft's documentation does not say which Intune permission covers platform scripts, so try a narrower Intune role on a test tenant before you rely on it.

The consent is for delegated permissions, which work as the signed-in account. A Cloud Application Administrator or Application Administrator can give consent for them. For application permissions of Microsoft Graph only a Privileged Role Administrator can, and TrackVice asks for none. An administrator gives the consent in the Microsoft Entra admin center: **Enterprise apps**, the app, **Permissions**, **Grant admin consent**. The app is Microsoft Graph Command Line Tools, or your own [app registration](#app-registration).

Besides the accounts:

| For | What is needed |
|---|---|
| Cost | Small: a session is a few hundred kilobytes per device. With customer storage the customer pays for its account, usually less than 1 USD or EUR a month |
| The devices | Outbound HTTPS (port 443) to `<account>.blob.core.windows.net` of Hosted storage, and of the customer's storage when the data is kept there |
| Files | `TrackVice.exe` on your PC. Add customer writes the platform script from `agent/Install-TrackViceAgent.ps1` for you |

Hosted storage does not have to be in the customer's tenant. The devices only use the links in the customer code.

The roles and the consent were checked against Microsoft's documentation: [Azure built-in roles](https://learn.microsoft.com/azure/role-based-access-control/built-in-roles), [Storage Account Contributor](https://learn.microsoft.com/azure/role-based-access-control/built-in-roles/storage), [Grant tenant-wide admin consent](https://learn.microsoft.com/entra/identity/enterprise-apps/grant-admin-consent), [Intune role-based access control](https://learn.microsoft.com/intune/fundamentals/role-based-access-control/overview) and [dynamic membership groups](https://learn.microsoft.com/entra/identity/users/groups-create-rule).

## Hosted storage: the big picture

For a PC that has Hosted storage set up. A new PC does not see these windows, and Set up a customer does not use them.

**Two places for the data.** Customer storage, the default, is described at the top of this guide and in [Customer storage](#customer-storage). The other is **Hosted storage**: one storage account in your Azure that holds all your customers, which the separate windows (Hosted storage, Add customer) set up. With Hosted storage the data of every customer is kept in your subscription, so you are their data processor. **Hosted storage is coming later for new setups**: where it would be set up it is shown greyed out with **Coming later**, and Add customer, which needs it, is greyed out too. A PC that has Hosted storage set up keeps all of it: Settings, Update the agents, Check my setup, New links, agent updates and its customers work as before. The picture below, and most of this guide, show Hosted storage; the customer code, the script and the agent work the same with both.

```text
 YOUR PC                               YOUR AZURE                         THE DEVICE
 -------------------------             ----------                         ----------
 1. Hosted storage (once)  ----------->  storage account
 2. Update the agents    ----------->    trackvice-agent/                 (downloads TrackVice from here,
    signed by your PC                      agent/latest.json               checks the signature)
                                           agent/TrackVice-<version>.exe
 3. Add customer (per customer)  ---->    tv-<customer>/  (private)
        makes the customer code
                  |
                  |  Intune platform script  or  SCCM task sequence step
                  +-------------------------------------------------->  4. Installs / starts the agent
                                                                           with the customer code
                                         tv-<customer>/sessions/<id>.json.gz  <---- 5. Uploads while it deploys
                                         tv-<customer>/logs/<id>.zip
 6. Devices with the TrackVice agent  <---- reads with the viewer link
```

In words:

1. With Hosted storage, you set it up once: one storage account in your own Azure for all customers. (With customer storage, Set up a customer makes one account per customer instead.)
2. **Update the agents** puts TrackVice in it. Devices download only a TrackVice signed by your PC.
3. For each customer you **add a customer**. That makes a private container, two links and one **customer code**.
4. The **customer code** goes into an Intune platform script (Autopilot) or a task sequence step (SCCM). It is the only value in the script, so the script never needs a new hash.
5. The agent on the device **uploads** its session to the customer's container while it deploys, and removes itself when it is done.
6. You **follow** the devices from your PC with a viewer link that only you have.

## Set up once: Hosted storage

For a PC that has Hosted storage set up; it is coming later for new setups. **Settings > Agents and updates > Set up again** runs a short guide.

1. **Sign in to Azure**, in your browser (or with a code). Leave Azure tenant empty for the tenant of your account. Signing in and listing change nothing.
2. **Pick the subscription.**
3. **Pick the account**. When customers you set up with links already upload to an account, TrackVice finds it in the subscriptions and selects it, with the names of those customers. You can also pick another existing account, or make a new one just for TrackVice with a resource group (pick one or type a new name), a name and a region.
4. **Set up.** TrackVice shows what it will make and asks before it starts.

<img src="images/trackvice-your-storage.png" width="620" alt="Hosted storage: what you need, then sign in to Azure">

When it is done, the page lists what was made and what to do next, and **Check security** shows the state of the account:

<img src="images/trackvice-your-storage-done.png" width="620" alt="Hosted storage after Set up: what was made, and Check security">

**What it makes and keeps**

| Where | What |
|---|---|
| Resource group | Only when you type a name that does not exist yet |
| Storage account | For a new one: StorageV2, Standard_LRS, HTTPS only, TLS 1.2, no anonymous blob access. An existing account keeps its settings. Allow storage account key access must be on |
| Container `trackvice-agent` | Private. TrackVice versions for the devices: `agent/latest.json` and `agent/TrackVice-<version>.exe`. A container that is there already is left as it is |
| On this PC | The account name, the account key, a Read link and a Create and Write link to `trackvice-agent`, valid 5 years. Encrypted for your Windows account with DPAPI, in the TrackVice settings of your Windows user |
| The update signature | Made when this PC has none. The private key stays in `%LOCALAPPDATA%\TrackVice\agent-update-key.bin`, encrypted for your Windows account. It is the same key as for [Agent updates](#agent-updates) |
| First version | When `trackvice-agent` has no `agent/latest.json`, the running TrackVice.exe is put there, signed by this PC |

The account key is kept so Add customer can make a container for each customer and sign its links without a new sign-in. Treat this PC and your Windows account like the key. If you would rather not keep it, turn on **Ask for Azure sign-in when adding a customer**: the key is then not kept, and Add customer and Update the agents sign in to Azure and read the key only for that run.

### Check security

**Settings > Agents and updates > Check security** reads the account through Azure and shows each setting with a plain line. Reading changes nothing. A setting that is not in order has a button that changes only that setting, after you confirm it with the account name and the change. The account may be used for other things too, so TrackVice never changes network rules or keys.

| Setting | In order when |
|---|---|
| Anonymous blob access | Off (`allowBlobPublicAccess` false) |
| HTTPS only | On |
| Minimum TLS | 1.2 or later |
| Container soft delete | On, 7 days, so a deleted customer container can be brought back |
| Delete old uploads | The lifecycle rule `trackvice-customers` is there: block blobs whose path starts with `tv-`, which is every customer container, are deleted 30 days after they last changed. Other rules on the account are kept as they are |
| Blob soft delete | Shown only. It is not needed: the agents overwrite their session every few seconds, and soft delete would keep every overwritten copy |

After you add the rule, check in the portal under **Lifecycle management** that it is there. A rule can take up to a day before it first runs.

Settings shows the account, the date the links expire, and the version that is there for the devices. **Update the agents** puts the running TrackVice there when it is newer. **Set up again** signs new links, for example before they expire. **Remove** forgets the key and the links on this PC only. Nothing in Azure is deleted, and devices keep working.

## Same setup on every PC: Key Vault

Hosted storage, the update signature and your customers live on one PC and one Windows user. With an **Azure Key Vault** in your own subscription, another PC gets the same setup after one Entra ID sign-in, and can then update the agents and add customers like the first one.

**What you need**

| | |
|---|---|
| The vault | In your own subscription, with **Azure role-based access control** as its permission model |
| To read | The role **Key Vault Secrets User** on the vault |
| To add or change | The role **Key Vault Secrets Officer** on the vault |
| The sign-in | Entra ID, in your browser (or with a code), for the Azure Key Vault permission `user_impersonation`. If the tenant blocks it, an administrator can give admin consent for it |

TrackVice says it plainly when the role is missing: "Your account needs the role Key Vault Secrets User on this vault (Secrets Officer to add or change)."

**On the first PC**

1. Open **Settings > Customers > Key Vault**. Enter the name of the vault or its address (`https://<name>.vault.azure.net`) and press **Sign in**.
2. Press **Save customers to the vault** and pick the customers. One secret is made for each.
3. In **My setup in the vault**, press **Save my setup to the vault**. That saves Hosted storage (the account, the links and the account key) and the update signature, as two secrets: `trackvice-setup-storage` and `trackvice-setup-updatekey`.

<img src="images/trackvice-key-vault.png" width="620" alt="Customers in the Key Vault">

<img src="images/trackvice-vault-setup.png" width="620" alt="My setup in the vault">

**On another PC**

1. Enter the same vault and press **Sign in**.
2. Press **Get customers from the vault**, then **Get my setup from the vault**. It is also in **Update the agents**, when TrackVice finds that the version for the devices was signed with another update signature, and on **Get started**.

**Check the vault** shows what it holds: the storage account and the fingerprint of the update signature.

**Safe by design**

- TrackVice only adds and updates. It never deletes anything in the vault.
- It asks before it overwrites a secret that changed after your last sync.
- It never replaces a key on the PC without asking.
- The update signature is the one secret that lets someone sign updates for every device. Give **Key Vault Secrets User** on that one secret only to the people who may update the agents. Azure RBAC can be set per secret. If an account can read the customers but not the update signature (the vault answers 403), TrackVice says so and gets the rest. Then update the agents from a PC that has it.
- Key Vault encrypts the secrets and logs who read them. Conditional Access and MFA apply to the sign-in.
- Each PC keeps its own copy of the setup, so it works offline.

See also [Maintenance](#maintenance), A new PC or Windows user.

## Add a customer in three steps

**Customers > Add customer…**, on a PC that has Hosted storage set up. Without it, Add customer is greyed out as coming later; use **Set up a customer**. Nothing is created until you press **Create** in step 3. **Devices > Demos > Add customer** shows it with made-up data. **Getting started** on the welcome page leads to the same steps.

<img src="images/trackvice-add-customer.png" width="620" alt="Add customer, step 1">

**1. Customer**

| Field | What it does |
|---|---|
| Customer name | Shown at the top of the device lists. When a customer with this name exists, Next asks first: **Update <name>** makes new links, the old ones stop, and the script in Intune must be updated too. **Choose another name** goes back to the name |
| Customer storage | Not chosen by default: the uploads go to Hosted storage. Chosen: see [Customer storage](#customer-storage) |
| Alert link (optional) | A Teams workflow link, see [Alerts in Teams](#alerts-in-teams). It must be an https address |

**2. Sign in**

Sign in to the customer's tenant for Intune, in your browser (or with a code). Tenant is optional: the tenant ID or a domain such as `contoso.onmicrosoft.com`. Signing in changes nothing.

<img src="images/trackvice-add-customer-signin.png" width="620" alt="Add customer, step 2: sign in to the customer's tenant">

**Skip: I add the script to Intune myself** goes on without Intune. Create then makes the storage, the customer code and the script. **Save the script (holds the code)…** writes it to a file when you choose it.

**3. Create**

The page lists exactly what will be made. **Add the platform script TrackVice agent · <customer>** is on: system context, no signature check, 64-bit PowerShell, with a description that names the customer and its storage account. When the tenant has this customer's script (or one called TrackVice agent from before 2.8.1), TrackVice asks before it replaces its content. Under it, where the script is assigned:

- **Create the group TrackVice - Autopilot devices** (default): a dynamic device group with the rule `(device.devicePhysicalIds -any (_ -contains "[ZTDId]"))`, which holds every device registered with Windows Autopilot. Only new enrollments install the agent. A group with that name is used when it is there.
- **Assign to a group I choose**: search the security groups of the tenant by a word of their name. The list shows at most 50, with their members, dynamic or assigned. No group is made.
- **Do not assign: I assign it in Intune myself**: the script is added without an assignment.

When the script is assigned, the assignments it has are kept.

**In a production tenant, start with a small test group**, then change the assignment to all Autopilot devices. A platform script runs on every device it is assigned to, so a group you choose lets you check the agent on a few devices first.

Press **Create**. The result page lists what was made, with **Copy** for the customer code and the script, and **Open** for the saved script.

<img src="images/trackvice-add-customer-create.png" width="620" alt="Add customer, step 3: what Create makes and who gets the script">

**What Create makes**

| Where | What |
|---|---|
| Hosted storage | A private container `tv-<customer>`, such as `tv-contoso` or `tv-northwind-traders`: lowercase letters, digits and single hyphens. A container that is there is used |
| Links | An upload link with Create and Write, for the devices, and a viewer link with Read and List, for you. Both on that container, valid 2 years |
| The customer code | See [The customer code](#the-customer-code) |
| The script | `agent/Install-TrackViceAgent.ps1` with `$Customer` filled in. **Copy** puts it on the clipboard; **Save the script** writes `Install-TrackViceAgent-<customer>.ps1` where you choose (default `Documents\TrackVice\Scripts`). The file holds the customer code: delete it when you no longer need it. Nothing is saved unless you choose it |
| Intune, if signed in | The platform script, and the group or the assignment you chose |
| TrackVice on this PC | The customer with its tenant and the viewer link, and the customer code. Both encrypted for your Windows account |

### Who signs in, and what they need

The table in [What you need](#what-you-need) says it for each sign-in. The sign-in of Add customer uses the client ID saved for the customer, or Microsoft Graph Command Line Tools. The Azure sign-in uses the public client of Azure PowerShell.

### When a role or consent is missing

When Azure or Microsoft Graph refuses, the message says which role or consent is missing, who can give it and where. What each answer means:

| Answer | What the message says |
|---|---|
| Azure 403 `AuthorizationFailed` | The account lacks an Azure role: Contributor or Owner on the subscription for the resource group, the name check and the account, Storage Account Contributor on the account for its key, container and rule. An Owner gives it in the Azure portal under Access control (IAM). A new role can take a few minutes |
| Azure `LinkedAuthorizationFailed` or 401 `InvalidAuthenticationTokenTenant` | The account is in another tenant than the resource. Enter that tenant in Azure tenant |
| Azure `RequestDisallowedByPolicy` | An Azure Policy of the subscription does not allow it. Pick another region or resource group, or ask the Owner which policy applies |
| Azure `MissingSubscriptionRegistration` | The subscription is not registered for `Microsoft.Storage`. An Owner or Contributor registers it under Resource providers |
| Azure `SubscriptionNotFound` | The account has no role on the subscription, or the sign-in is for another tenant |
| Graph 403 `Forbidden` or `Authorization_RequestDenied` | The account lacks the Intune role, or the right to make groups. The message names the role and who gives it. When Graph's message lists scopes, the sign-in lacks the permission: an administrator gives admin consent |
| Graph 400 about a license, for the dynamic group | The tenant has no Microsoft Entra ID P1. Choose Assign to a group I choose, or Do not assign |
| Sign-in `AADSTS65001` or `AADSTS90094` (consent or admin consent required) | The tenant has not given consent for the permissions to the app. The message names the permissions and who can give consent |
| Sign-in `AADSTS50011` | The app registration has no redirect URI `http://localhost` for the browser sign-in. Add it under Authentication > Mobile and desktop applications, or sign in with a code. Microsoft shows this in the browser, so TrackVice may only report that the sign-in was not finished in 3 minutes |
| Sign-in `AADSTS65004` | The consent was declined in the browser. Sign in again and accept it |
| Sign-in `AADSTS700016` | The tenant does not know the app. Check the Client ID and the tenant |
| Sign-in `AADSTS7000218` | The app registration is not a public client. Set Allow public client flows to Yes, see [App registration](#app-registration) |
| Sign-in `AADSTS70011` | The app does not know a permission that was asked for. Add it under API permissions |
| Sign-in `AADSTS53003` or `AADSTS53000` | A Conditional Access policy blocked the sign-in. An administrator finds the policy in the sign-in logs |
| Sign-in `AADSTS50076` or `AADSTS50079` | The tenant asks for multifactor authentication. Finish it in the browser, or register a method first |
| Sign-in `AADSTS50105` | The account is not assigned to the app, and the app needs an assignment |
| Sign-in `AADSTS50020`, `AADSTS90002` or `AADSTS50059` | The account is not in the tenant, or the tenant was not found. Check Tenant |

The codes are the ones in Microsoft's lists of [AADSTS error codes](https://learn.microsoft.com/entra/identity-platform/reference-error-codes) and of [common Azure deployment errors](https://learn.microsoft.com/azure/azure-resource-manager/troubleshooting/common-deployment-errors). Any other answer keeps Microsoft's own words.

## App registration

TrackVice reads Intune and Add customer writes to it with Microsoft Graph, after a sign-in in your browser or with a code (Settings > Intune / cloud > Sign in with). By default it signs in as **Microsoft Graph Command Line Tools**, the app that Microsoft Graph PowerShell uses. **Settings > Intune / cloud > Client ID** can name an app registration of the customer's own instead. Settings explains the choice in the same words as here.

### Why use your own

- The customer controls it: they can see it, change it and remove it.
- It can be limited to the permissions TrackVice uses. The read permissions need no write permission at all.
- Conditional Access and the sign-in logs can target it by name.
- Some tenants block Microsoft Graph Command Line Tools, or ask for admin consent for it.

Microsoft Graph Command Line Tools needs nothing made, which is why it is the default.

### What it needs

- **A public client, with no secret.** TrackVice signs in in a browser or with a code, so it cannot keep a secret. In the app registration, **Authentication > Advanced settings > Allow public client flows** must be **Yes** (the sign-in with a code needs it). With it off, Microsoft treats the app as a confidential client and the sign-in fails with `AADSTS7000218`.
- **The redirect URI `http://localhost`** under **Authentication > Add a platform > Mobile and desktop applications**, for the browser sign-in. Microsoft accepts any port for `http://localhost` on a public client, and TrackVice listens on the loopback address only. Without it, Microsoft shows `AADSTS50011` in the browser and TrackVice offers the code. The sign-in with a code needs no redirect URI. When no redirect URI is sent, Microsoft decides the client type from Allow public client flows. The button that makes the app adds `http://localhost` for the browser sign-in, and `https://login.microsoftonline.com/common/oauth2/nativeclient` so that the consent link has a page to return to.
- **The delegated Microsoft Graph permissions below**, with admin consent. They are delegated: they work as the signed-in account, and TrackVice asks for no application permission.
- **Who can make it:** an Application Developer, Application Administrator or Cloud Application Administrator, or any user when the tenant lets users register applications.
- **Who can give admin consent for delegated permissions:** a Global Administrator, Privileged Role Administrator, Cloud Application Administrator or Application Administrator.

| Permission | Permission ID | What for |
|---|---|---|
| `DeviceManagementManagedDevices.Read.All` | `314874da-47d6-4978-88dc-cf0d37f0bb82` | Read only. Autopilot in Intune, and finding the device for its profiles |
| `DeviceManagementScripts.Read.All` | `d32381d8-ee89-4220-9c83-b672aa68d404` | Read only. Names of platform scripts and remediations |
| `DeviceManagementApps.Read.All` | `4edf5f54-4666-44af-9de9-0144fb4b6e8c` | Read only. Names of apps |
| `DeviceManagementConfiguration.Read.All` | `f1493658-876a-4c87-8fa7-edb559b3476a` | Read only. Configuration profiles of a device |
| `DeviceManagementServiceConfig.Read.All` | `8696daa5-bce5-4b2e-83f9-51b6defc4e1e` | Read only. The check before enrollment: Autopilot devices, profiles and Enrollment Status Pages |
| `Device.Read.All` | `951183d1-1a61-466f-a6d1-1fde911bfd95` | Read only. The groups of a device, in the check before enrollment |
| `DeviceManagementScripts.ReadWrite.All` | `8b9d79d0-ad75-4566-8619-f7500ecfcebe` | Writes. Only Add customer and Customer code: adds and assigns the platform script |
| `Group.ReadWrite.All` | `4e46008b-f24c-477d-8fff-7bb4ec7aafe0` | Writes. Only Add customer: makes the Autopilot device group and searches groups |

The first six only read. Each is asked for only when the feature that needs it is on, so an app that has only these six cannot add or change anything. The last two are asked for only when you add a customer or update its script. The guide with links also asks for `GroupMember.Read.All`, which is not in this list or in the app that the button makes.

### Step by step in the Microsoft Entra admin center

1. Sign in as one of the roles above. Open **Identity > Applications > App registrations > New registration**.
2. Name it `TrackVice`. Choose **Accounts in this organizational directory only**. Choose **Register**.
3. Copy the **Application (client) ID**.
4. Open **Authentication > Add a platform > Mobile and desktop applications**, enter the redirect URI `http://localhost` and save. Open **Advanced settings**, set **Allow public client flows** to **Yes** and save (for the sign-in with a code).
5. Open **API permissions > Add a permission > Microsoft Graph > Delegated permissions**. Add the permissions in the table, all of them to use Add customer, or only the first six to read.
6. Choose **Grant admin consent**, or send the consent link to an administrator.
7. In TrackVice, paste the Client ID in **Settings > Intune / cloud > Client ID**. Sign out there and sign in again, so that TrackVice uses the app. The Client ID is kept for the customer in use.

### The button that makes it

**Settings > Intune / cloud > Make the app registration > Make it…** does steps 1 to 5 for you.

1. **Sign in** to the customer's tenant in the browser, as Microsoft Graph Command Line Tools, for the delegated permission `Application.ReadWrite.All`. Microsoft lists it for making the enterprise application, and as the higher of two for the application. The account needs one of the roles above. Signing in and looking change nothing.
2. TrackVice looks for an app named `TrackVice`. When there is one, it is not changed: **Use it** fills in its Client ID, and makes its enterprise application only when that is missing.
3. When there is none, the page lists exactly what **Make** will make, and Make asks again before it starts:
   - `POST /v1.0/applications` with the name `TrackVice`, `signInAudience` `AzureADMyOrg`, `isFallbackPublicClient` true, the redirect URIs above (`https://login.microsoftonline.com/common/oauth2/nativeclient` and `http://localhost`) under `publicClient`, and `requiredResourceAccess` for Microsoft Graph (`00000003-0000-0000-c000-000000000000`) with exactly the eight permissions above, each of type `Scope`.
   - `POST /v1.0/servicePrincipals` with the new app's ID. The directory can need a minute to know a new app, so TrackVice tries again a few times.
4. The Client ID is filled in on the settings page, with **Copy**. The page shows the **admin consent link**, `https://login.microsoftonline.com/<tenant>/adminconsent?client_id=<id>`, with **Open the link** and **Copy**. An administrator opens it, signs in and accepts. Until then the sign-in asks for consent and fails with `AADSTS65001`.

It makes no secret, no certificate, no application permission and no consent, and it changes nothing else in the tenant. To remove the app later, delete it under **App registrations**.

## The customer code

The customer code is one line that starts with `tv1:`. It is the only value in the platform script:

```powershell
$Customer = 'tv1:eyJuIjoiQ29udG9zbyIsInUiOi...'   # The customer code from TrackVice > Customers > Add customer
```

It holds, as base64url of a small JSON:

| Name | What |
|---|---|
| `n` | The customer name |
| `u` | The upload link: Create and Write on the customer's container |
| `a` | The Read link to `trackvice-agent` in Hosted storage, where devices download TrackVice |
| `k` | The public update signature. Devices only run a TrackVice that is signed with the private key on your PC |
| `h` | The alert link, when there is one |
| `m`, `keep`, `d` | 24, 48 and 30, see [The settings in the code](#the-settings-in-the-code) |

**Keep it like a password.** Anyone with it can upload to the customer's container and read the TrackVice versions in `trackvice-agent`. It cannot read the uploads, and it cannot change what the devices run, since that needs the private key.

TrackVice keeps each code on this PC, encrypted for your Windows account. **Settings > Customers > Customer code…** shows it masked, with **Copy**.

**What the script does on the device**

1. Reads the code, and stops with a message when it is empty or not a code.
2. Exits with success and installs nothing on a device enrolled more than 24 hours ago (`m`).
3. Downloads `agent/latest.json` from `trackvice-agent` and checks its signature with the key in the code. It refuses a file that names anything but `agent/TrackVice-<version>.exe`, or that is not signed with that key.
4. Downloads that exe to `%TEMP%`, and checks its size and SHA-256 against the signed ones.
5. Runs `TrackVice.exe /agent-install /customer "<code>"` and reports its output and exit code.

So a device always installs the newest version that is there for it, and the script never needs a new hash.

## Test on one device first

On a test PC or virtual machine, in PowerShell **as administrator**, in the folder with `TrackVice.exe`:

```powershell
.\TrackVice.exe /agent-install /customer "<customer code>"
```

This skips the 24-hour check of the script, so it also works on a PC enrolled long ago. It prints "The TrackVice agent is installed and running" with when it removes itself. Check:

- Task Scheduler has the task **TrackVice Agent**, running.
- `C:\Program Files\TrackVice Agent\agent.log` says the agent started, made its first upload, and that self-update is on.
- **Devices > Intune / cloud > Devices with the TrackVice agent**, with the customer chosen at the top, has a row for the PC.
- `& 'C:\Program Files\TrackVice Agent\TrackVice.exe' /agent-check`, as administrator, prints an OK line for the folder and registry permissions, the task, the exe against the signed version, the links and the last upload, and ends with `Result: OK`. It changes nothing; a FAIL line says what is wrong, and the exit code is 1.

Remove it again:

```powershell
& 'C:\Program Files\TrackVice Agent\TrackVice.exe' /agent-remove
```

A 2.9 agent makes a last upload before it goes, so the device list shows it as **Agent removed** and Check my setup does not count it as a device that stopped sending. The task, the registry key and the folder are deleted; TrackVice.exe itself goes at the next restart. Agents that 2.8 or older installed as a 32-bit process (some ARM64 devices) in `Program Files (x86)` are found there and moved to `Program Files` at their next start, with their link, session and settings kept.

Then enroll or reset one Autopilot device of the customer. The script runs during device setup, and the device appears in the list.

## Follow the devices

Keep the list open on your PC. The device appears during device setup. The list refreshes every 15 seconds while a device deploys, and watching a device reads its session every 5 seconds while it changes (less often when it is quiet; Settings > General > Refresh).

| Column | Meaning |
|---|---|
| State | How many items are done, what is running right now, and how many failed |
| Deployment | Autopilot, task sequence, or both |
| Agent | The TrackVice version the agent runs, with "· older" when a newer one is there. See [Agent updates](#agent-updates) |
| Last upload | When the device last uploaded. A running device that has been silent for 5 minutes says so: it is off, has no network, or is restarting |

The period at the top (24 h, 3 d, 7 d or 30 d; 3 d at first) counts from the last upload, so a device that has not uploaded for longer is not listed. An empty list says "No deployments in this period.": choose a longer period. More in [Troubleshooting](TROUBLESHOOTING.md).

Add customer saves the viewer link with the customer, encrypted for your Windows account, so there is nothing to paste.

Select a device and choose **Watch this device** to see it as if you sat at it, with the log line behind every event:

![One device with the agent](images/trackvice-agent-device.png)

**Devices > Demos > Devices with the agent** shows the view with made-up devices.

## What is where: the storage layout

```text
Hosted storage account
|  New account: StorageV2, Standard_LRS, HTTPS only, TLS 1.2, no anonymous blob access
|
+-- trackvice-agent                  private. What the devices download.
|     agent/latest.json              signed with your update signature
|     agent/TrackVice-<version>.exe
|     agent/settings.json            signed: whether the agents send the MDM pack
|
+-- tv-contoso                       private. One container per customer.
|     sessions/<id>.json.gz          one file per device session
|     logs/<id>.zip                  the device's logs
|     logs/<id>-mdm.zip              the MDM pack, when MDM errors appear
|     logs/<id>-diagnostics-<request id>.zip    Collect diagnostics
|
+-- tv-northwind-traders             another customer
```

| Part | Detail |
|---|---|
| `trackvice-agent` | Written by Update the agents. The devices read it with the **Read link** in the customer code |
| `tv-<customer>` | Lowercase letters, digits and single hyphens. The devices write with the **upload link** (Create, Write). You read with the **viewer link** (Read, List). Each customer has its own two stored access policies, `upload` and `viewer`, so one customer's links can be stopped without touching the others |
| Lifecycle rule `trackvice-customers` | Deletes blobs in containers that start with `tv-` 30 days after they last changed. Add it in **Check security** |
| Soft delete | Container soft delete is on for 7 days, so a deleted customer container can be brought back |
| Customer storage | Containers `trackvice` (the uploads, laid out as `tv-<customer>` above) and `trackvice-agent` (TrackVice versions, `agent/settings.json` and `agent/requests/`) in their account, with the rule `trackvice-cleanup`. See [Customer storage](#customer-storage) |
| On your PC | The account name and key, the links, the update signature and the customer codes, encrypted for your Windows account. Optionally also in your [Key Vault](#same-setup-on-every-pc-key-vault) |

## New TrackVice versions

Update the agents puts the new TrackVice in the customer's storage or share; the devices fetch it from there. A version goes to each place the agents read updates from: Hosted storage, and the storage account of each customer with customer storage. **Update the agents** lists every place and puts it in all of them in one go, see [Update locations](#update-locations).

**Update the agents.** When TrackVice starts and the version in Hosted storage is older than the one running, a banner at the top of the window says "TrackVice <new> is installed. Your devices still get <old>." with **Update the agents**, **What does Update the agents do?** and **Later**, which hides it until the next start. The status bar says "TrackVice <version> is not in Hosted storage for the devices." with **Update the agents**, also when nothing is there yet. Nothing is put there until you click it. After an update from GitHub, TrackVice opens with the banner. **Settings > Agents and updates > Update the agents** does the same. TrackVice uploads `agent/TrackVice-<version>.exe` first and `agent/latest.json` last, signed by this PC. For another version, run Update the agents from that version of TrackVice.

<img src="images/trackvice-publish.png" width="620" alt="Update the agents: the update signature, the version and where it goes">

**New devices** download the newest version that is there when the script runs.

**Installed agents** check `agent/latest.json` at start, every 30 minutes while the deployment runs and every 6 hours after it, and install a newer version signed with the update signature in their customer code. A version that is the same or older is not installed. How the replacement works is in [Agent updates](#agent-updates).

**An update location that was changed.** Someone who can write to `trackvice-agent` but does not have the update signature cannot make devices run anything, but could put an older signed `agent/latest.json` back to keep agents on an old version, or put one there that is not signed. The agent keeps the highest version it found signed there in `update-seen.txt` in its folder. An older one later, or one that is not signed with its update signature, is not used; the device's self-update state in the viewer says so ("Held back" or "The signature check failed"), and with an [alert link](#alerts-in-teams) the agent sends one alert about it. Update the agents puts the right version back. An agent that never saw a newer version cannot tell an old one from the newest, so keep write access to the update location as narrow as the update signature.

If Update the agents makes a new update signature, because this PC had none, TrackVice says so. Codes made before have the old one, so their devices refuse the new version. See [Maintenance](#maintenance).

<a id="what-does-publish-do"></a>

### What does Update the agents do?

**What does Update the agents do?** next to each Update the agents button shows this, with a drawing.

```text
This PC                      Hosted storage                        Devices at your customers
TrackVice <version>  ----->  trackvice-agent              ----->  New: at enrollment
the update signature  Update the agents  agent/latest.json, signed  Read  Installed agents: within 6 hours
                             agent/TrackVice-<version>.exe
```

**What is sent.** This TrackVice.exe, as agent/TrackVice-&lt;version&gt;.exe, and agent/latest.json, which names that version, its size and its SHA-256 and is signed by this PC. The exe goes first and agent/latest.json last. Nothing else is sent, and only to trackvice-agent in Hosted storage.

**Who gets it, and when.** New devices: the platform script reads agent/latest.json when it runs at enrollment, checks the signature, size and SHA-256, and installs that version. Installed agents: they check at their start, every 30 minutes during the deployment and every 6 hours after it, and install it when it is newer than their own and signed with the update signature in their customer code. The platform script in Intune is not changed. The agent in an SCCM task sequence does not update itself: its package decides the version.

**What is not affected.** Your customers' containers with their sessions and logs, the customer codes and links, the scripts in Intune, and GitHub.

### Update locations

A customer can have its own storage account or a share, so the agents of different customers do not always check the same place. Update the agents lists every place where the agents of your customers check for updates, and puts the new TrackVice in all of them in one go.

For each customer TrackVice takes the place from, in this order: the agent link in its customer code, the link or folder saved for Update the agents, and last the viewer link or share of the customer (then `trackvice-agent` in the same account, or the share itself, and the row says it was taken from there). Customers that use the same container or share are one place, with all their names. Hosted storage is a place too.

| Row | Meaning |
| --- | --- |
| Used by | The customers whose agents check there |
| There now | The version in its `agent/latest.json`, or "nothing yet". It is read with a read link, so it is not known for a place that only has a write link without Read |
| Turn on | Turned on by itself for a place that this PC can write to and that is behind the TrackVice.exe you chose. A place whose `latest.json` is signed with another update signature is never turned on |
| Add a link | For a place without write access: paste a link with Read, Create and Write for that container, made in the Azure portal under the account > Containers > the container > Shared access tokens. It is checked against the account and container, kept encrypted for the customers of the place, and used from then on. For the account of Hosted storage, TrackVice signs the link itself when it keeps the account key. Or set up the account as Hosted storage while signed in to Azure with Storage Account Contributor on it, so TrackVice gets the key itself |

Press **Update the agents** once. Each turned on place gets its own result line: got the version, skipped with the reason (no write access, another update signature, the same or a newer version there, the same place twice), or failed with the exact error. One place failing does not stop the others. The banner names the places, for example "TrackVice 2.0.4 is there for the devices in 2 places: Hosted storage, trackviceadatum2026a1/trackvice-agent." **Another place** adds a place that is not listed.

Update the agents puts `agent/TrackVice-<version>.exe` and the signed `agent/latest.json` in each place. A device with a customer code reads these when it is installed, so it gets the new version at once. TrackVice does not replace the plain `TrackVice.exe` that a script from links or from a share downloads: that script fixes its SHA-256, so a new file there would make every new install fail. Devices installed by such a script get that exe, and update themselves within 6 hours. The result line says so. To give them the new version at once, make a customer code for the customer and use **Customer code... > Update the script in Intune**.

**Overview** shows the same: under Agents, each place with the customers that use it, how many agents run which version, and what the place has, with "(update here)" when it is behind. What a place has is read in the background and shown the next time Overview is drawn.

**How to go back.** Installed agents never install an older version, so they keep the new one until they remove themselves: 48 hours after their deployment is done, and at the latest 30 days after they were installed, unless the customer code sets other times. For new devices, put the older version there from the command line on this PC, which has the update signature: TrackVice.exe /publish-agent /to "&lt;link to trackvice-agent with Create and Write&gt;" /exe "&lt;the older TrackVice.exe&gt;". Make the link in the Azure portal. Update the agents in the window only offers a version newer than the one that is there.

Update the agents never runs by itself.

## The settings in the code

Add customer puts these defaults in every customer code. They come from `src/CustomerCode.cs`.

| Name | Default | What it does |
|---|---|---|
| `m` | 24 | The script installs the agent only on a device enrolled less than this many hours ago. 0 installs it on every device |
| `keep` | 48 | Hours the agent stays after the deployment is done |
| `d` | 30 | Days after install when the agent always removes itself |

Add customer has no fields for them. To use other values for one customer, change them in the code, put the new code in `$Customer` of the script, and add the script to Intune again. In PowerShell:

```powershell
$code = 'tv1:...'
$text = $code.Substring(4).Replace('-', '+').Replace('_', '/')
while ($text.Length % 4) {
    $text += '='
}
$values = [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($text)) | ConvertFrom-Json
$values.m = 12
$json = $values | ConvertTo-Json -Compress
'tv1:' + [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($json)).TrimEnd('=').Replace('+', '-').Replace('/', '_')
```

TrackVice keeps the code it made, not one changed by hand. **Customer code…** shows and uses its own copy, so **Update the script in Intune** there puts the defaults back.

For a test on one device, `/keep <hours>` and `/max-days <n>` after `/customer "<code>"` on the command line override the values in the code.

## Customer storage

**Set up a customer** keeps the data here by default: its Storage step starts on **Customer storage (recommended)**: a storage account in the customer's own Azure, for this customer only. The customer owns the data and pays for it, usually less than 1 USD or EUR a month. **Hosted storage**, one storage account in your Azure that holds all your customers, is shown under it, greyed out as coming later; on a PC that has Hosted storage set up it can still be chosen. When the customer is your own organization (**My own organization** on the welcome page, or the same tenant as Hosted storage), the first choice reads **Your organization's storage (recommended)** and the page names no customer.

1. **Sign in** asks for the customer's Intune, which gives the customer's tenant.
2. **Storage** signs in to Azure in that tenant, with the public client of Azure PowerShell. Without an Intune sign-in (a task sequence only), type the customer's domain or tenant ID under **Tenant**. The account needs **Contributor** on a subscription there or on the resource group TrackVice uses, or **Storage Account Contributor** on a storage account that is there. It can be a guest account in the customer's tenant: the sign-in goes to that tenant by its ID, and a sign-in that lands in another tenant is refused.
3. TrackVice suggests the first subscription and says in one sentence what will be made: the storage account, its resource group, the region, the subscription and how long uploads are kept. **Change…** opens the settings behind that sentence (subscription, storage account, resource group, region, how long data is kept, and the names). It also shows whether your account may make the storage account there. When a role is missing, **Copy request to the customer** (for your own organization, **Copy request**) puts a request with the exact role on the clipboard.
4. It looks for the account first: the one this customer uses on this PC, one with the name TrackVice gives the customer, or one it made before (in `rg-trackvice` or an `rg-trackvice-…` group, or with a name that ends in `trackvice`) that no other customer on this PC uses. Hosted storage is never used for it. Otherwise it makes a new one with the names of **Settings > Customers > Naming**: on a new PC `st<customer>tv01` in `rg-trackvice-<customer>-<region>`, such as `stnorthwindtv01` in `rg-trackvice-northwind-weu`; on a PC that had customers before 2.8.2 `<customer>trackvice` in `rg-trackvice`, such as `northwindtrackvice` in `rg-trackvice`. The **Names** card shows them, and each can be changed.
5. **Set up storage** makes, in the customer's account:

| | |
|---|---|
| Storage account | For a new one: StorageV2, Standard_LRS, HTTPS only, TLS 1.2, no anonymous blob access, as Hosted storage. An existing account keeps its settings. Allow storage account key access must be on |
| Containers | `trackvice` for the uploads (sessions, logs, MDM packs and diagnostics), and `trackvice-agent` for the TrackVice versions, `agent/settings.json` and Collect diagnostics requests. Both private |
| Lifecycle rule | `trackvice-cleanup` deletes the blobs under `trackvice/sessions/` and `trackvice/logs/` after 30 days, or 90, 180 or 365 days as chosen on the Storage step or in **Keep data**. `trackvice-history` deletes `trackvice/history/` after 400 days |
| TrackVice | The running TrackVice.exe and a signed `agent/latest.json`, when nothing is there, an older version is (an account made by an older TrackVice), or this version without its exe; and `agent/settings.json` with the MDM pack setting of Update the agents. Signed by this PC; an update signature is made when there is none. A newer version is kept. When `agent/latest.json` is signed with another update signature the guide explains it and asks before it replaces it: agents installed with that signature then stop updating from there, while new devices with a customer code made on this PC need this PC's |
| Links | Upload (Create, Write) and viewer (Read, List) on `trackvice`, and read and write on `trackvice-agent`, valid 2 years and signed with the stored access policies `upload`, `viewer`, `agent-read` and `agent-publish`, so they can be stopped. The account key is read to sign them, and not kept |

6. **Add the customer** puts the upload link and the read link of `trackvice-agent` in the customer code, keeps the viewer link for the device list, and keeps the write link of the agent files, encrypted, for Update the agents, which lists `<account>/trackvice-agent` as the place of this customer. The devices only reach the customer's storage account.

Running the guide again for a customer whose customer code is on this PC, or whose storage account already has links in use (also when another PC made them), finds its account and makes no new links: it signs the same links again, says so, and changes nothing in Azure, so its devices keep sending. **Make new links** in the guide, behind a warning, is the only way to replace them. It does bring `trackvice-agent` up to the running TrackVice, and says so in one line; so does **New links** in Customer code, and **Check my setup** shows "The devices get TrackVice X; this PC runs Y" with **Update…** when the version there is older. Hosted storage found again gets the same, except that `agent/latest.json` signed with another update signature is never replaced there: it holds the agents of every customer. Customers you set up before are not changed. A setup started with Hosted storage goes on with it on a PC that has Hosted storage set up, and with customer storage otherwise.

**If the customer has no Azure subscription**, they can make one in the Azure portal (pay as you go) and give your account the role.

**Check my setup** names the place it checked: **Customer storage <account>**, **Hosted storage**, the file share or your own web server. It no longer says the customer code works from a saved end date alone: it reads the access policies, or says to sign in to the customer's Azure.

**Add customer** (Advanced) has this as the choice **Customer storage** in step 1. Step 2 then also signs in to Azure in the same tenant, where you pick the subscription and a new or existing storage account, as in the [New customer with links](#new-customer-with-links) guide. Create makes the containers `trackvice` and `trackvice-agent`, the rule `trackvice-cleanup` and the upload and viewer links, valid 2 years. There `trackvice-agent` stays empty: the code holds the Read link to your `trackvice-agent`, so the devices of such a customer download TrackVice and read Collect diagnostics requests from Hosted storage, and need to reach both storage accounts.

## Change a customer later

**Settings > Customers**, on the customer's row, **Customer code…** It is there for customers made with Add customer on this PC.

| | |
|---|---|
| Customer code | Masked, with **Copy** |
| Alert link | Change or clear it, then **Save the alert link**. That makes a new customer code. **Save the script** writes the new script to a file, only when you choose it |
| Update the script in Intune | Sign in to the customer's tenant, then **Update**. It puts the script for the code in the customer's platform script (**TrackVice agent · <customer>**, or **TrackVice agent** from before 2.8.1, which then gets the new name and description), after you confirm. Its assignments are kept |
| New links | Asks first, on every PC, and says what stops: other PCs with this customer and every device with the current code. It replaces the customer's two access policies and makes new links; you can keep the old links working for 30 days. Then update the script in Intune and save the customers to the Key Vault |
| Get the new links | Takes the links that are in Azure now, after **New links** on another PC, and puts them in this PC's customer. It changes nothing in Azure. **Check my setup** offers it when it says "The links were renewed on another PC at HH:MM", and **Overview** and **Watch** point to it when Azure refuses the links (HTTP 403) |
| Remove customer | Removes the customer's access policies, so every link of the customer stops working at once, and removes the customer from TrackVice. Deleting the container with all its data is a separate choice you tick |

Each customer container has two stored access policies, `upload` (Create and Write) and `viewer` (Read and List). The customer's links refer to them, so one customer's links can be stopped without touching anyone else. A new policy can take up to 30 seconds before Azure uses it.

**The agent links.** The read link to `trackvice-agent` that is in every customer code (updates and Collect diagnostics requests) and the write link this PC keeps are signed with the stored access policies `agent-read` and `agent-publish` when Hosted storage is set up with this version. Links made before have no policy and work until they expire (5 years). **Settings > Agents and updates > New agent links** makes new policies and links: the links signed with a policy before stop within 30 seconds, and TrackVice puts the new read link in the customer codes it keeps. Devices keep uploading with their old code, but do not find new versions or diagnostics requests until they get the new code: update the script in Intune of each customer it names, and the task sequence package. It needs the account key on this PC. Copies of the customers and of your setup in a Key Vault keep the old read link: save them again (Settings > Customers > Save customers…, and Save my setup to the vault), as the result line says.

With **a customer's own storage account** (the setup with links), the upload and viewer links, the download link and the read and write links of the agent files are also signed with stored access policies (`upload`, `viewer`, `agent-read`, `agent-publish`), so they can be stopped by removing the policies in the Azure portal. If the policies cannot be set, the links are signed without them, as before, and the setup says so.

Devices that run the script from then on get the new code. Editing a script in Intune makes it run again on the devices that already ran it, but on a device enrolled more than 24 hours ago it installs nothing. Agents already installed keep the alert link they were installed with.

## Assigning it to all devices

A platform script runs once on every device it is assigned to, also on devices that were enrolled long ago. Those would each install the agent, upload their history and fill your list.

The group **TrackVice - Autopilot devices** holds every Autopilot device, also old ones. The script therefore installs the agent only on a device whose Intune Management Extension folder is younger than 24 hours (`m` in the code), which means a device that has just enrolled. Older devices exit with success and install nothing.

A platform script runs once per device. After a reset the device runs it again. Editing a script in Intune makes it run again on the devices that already ran it.

## Alerts in Teams

The agent can post to a Teams channel when something fails and when a deployment is finished, so you do not have to keep the list open. It posts to a Teams workflow, or to any other web address that takes JSON.

**Make the workflow**

1. In Teams, open the channel, choose **…** > **Workflows**, and pick the template **Post to a channel when a webhook request is received**. Its trigger is **When a Teams webhook request is received**.
2. Give it a name, such as TrackVice alerts, choose the team and the channel, and add the workflow.
3. Copy the link it shows. That is the alert link. It starts with `https://`.

Anyone with the link can post to the channel, so keep it like the upload link.

**Test it** from your own PC:

```powershell
.\TrackVice.exe /agent /alert "<alert link>" /alert-test
```

It prints "The test alert was sent." and a card with a test alert appears in the channel.

**Use it.** Enter it in step 1 of Add customer, or later in **Customer code…**. With links, fill in `$Alert` in `agent/Install-TrackViceAgent-Links.ps1`. On the command line, add `/alert "<alert link>"` to `/agent-install`, `/agent-start` or `/agent`.

| | |
|---|---|
| What is sent | One card per failure: failed items, items not detected after install, a failed task sequence, the ESP time limit and a failed hybrid join, with the device, the deployment, the progress and what to do. One card when the deployment is finished: nothing has run for 30 minutes, with how long it took and its slowest part |
| What is not sent | Warnings, MDM event log errors, and failures that ended more than 2 hours before the agent started, such as those of a device enrolled long ago |
| How often | Each failure once. At most 15 alerts per device. Account setup after pre-provisioning gives a second finished card |
| When it fails | It tries again after 1, 2 and 4 minutes, then gives up. `agent.log` says "Alert sent" or why not |
| Restarts | Sent alerts are remembered in `alerts.txt` in the agent's folder, so a restart does not send them again |
| On the device | The alert link is saved with the upload link under `HKLM\SOFTWARE\TrackVice\Agent` and removed with it |

Alerts go over https. The texts are masked like the session, see below.

## Masking of secrets

Before a session, a log zip or an alert leaves the device, the agent replaces passwords, keys and tokens with `***`. It finds them:

- by name, in `name=value`, `name: value`, JSON and XML: names with password, pwd, passphrase, secret, token, api key, access key, account key, license key, product key, client secret and `sig`. For any other name that ends with `key`, and for `pass`, only a value that looks like a key: letters and digits, not a path or a GUID
- after switches such as `-Password`, `--token` and `/password`
- by the tool they are given to: `net user`, `net use`, `schtasks /RP`, `psexec -p`, `cmdkey /pass:`, `curl -u`, `sqlcmd -P`, `bcp -P`, `7z -p`, `certutil -p`, `plink -pw`, `reg add /v <name with password> /d`, `ConvertTo-SecureString "..." -AsPlainText` and PowerShell's `-EncodedCommand`
- by their own shape: `Bearer` and `Basic` headers, `Cookie:` headers, `https://user:password@host`, a JWT or another JSON object in Base64 (`eyJ...`), a Windows product key (the last five characters stay), a BitLocker recovery password, a private key in PEM form, a storage account key, a client secret of an app registration, GitHub, GitLab, Slack and Tailscale tokens, Teams, Slack and Discord webhook addresses, a CrowdStrike `CID`, and a TrackVice customer code (`tv1:`)

Settings about passwords, such as `PasswordExpirationDays`, and values that are only a variable, such as `-Password $pw`, are left as they are.

Masking is on by default, and covers the session, the alerts and the log files in the log zip. Add `/no-mask` to `/agent-install`, `/agent-start` or `/agent` to upload everything as it is.

The log files are masked while they are copied into the zip, one line at a time. A line without a secret is byte for byte as on the device, and a line with one keeps its place and its shape, so LogVice and CMTrace read the copy as they read the log, with the same line numbers. A line that is longer than 1 MB, or too complex to check in 2 seconds, is replaced by a note. If the logs of one zip take more than 4 minutes, the rest of the log that was being copied is left out with a note. Add `/raw-logs` to upload the log files as they are on the device and still mask the session and the alerts.

Masking cannot know every secret: a password that stands alone on a line, or after a name of your own, stays. Treat the container like the logs themselves.

## Logs from the device

Besides its session, the agent uploads the device's logs as one zip, `logs/<id>.zip`, next to `sessions/<id>.json.gz`:

| | |
|---|---|
| When | When the first item fails, when the device goes idle after something ran, and at the end. Never more often than every 10 minutes |
| What | The session, every log file the session has a line from, every Intune Management Extension log, and the task sequence logs. A log over 20 MB goes in as its last 20 MB |
| Size | A zip over 60 MB is not uploaded. `agent.log` says so |

On your PC, watch the device from the list, then choose **Vice tools > Logs from the device**. TrackVice downloads the zip, unpacks it under `%LOCALAPPDATA%\TrackVice\Logs\<device>-<id>` and opens the folder. **Open in LogVice** on an item or an event then opens the device's copy of that log. A new download replaces the older copy of that device, and copies older than 30 days are removed.

The demo devices under **Devices > Demos > Devices with the agent** have logs too, made up like the rest.

## The MDM pack

When the agent sees MDM errors on the device (the finding **MDM errors in the event log**), it sends an MDM pack by itself. With it, the buttons under that finding open the device's MDM event log in LogVice and its policies in PolicyVice on your PC, as they do for the PC TrackVice runs on.

| | |
|---|---|
| When | About a minute after the first MDM errors, so a burst of errors goes in one pack. Again when there are more MDM errors, at most every 30 minutes and at most 12 times in a session. A pack without the snapshot, for a reason that can pass (no network, GitHub's rate limit, PolicyVice failed), is sent again after 30 minutes, at most 3 times, also without new errors. Collect diagnostics with the same errors counts as sent, and while it collects the pack waits. What was sent is kept in `mdm-pack.txt` in the agent's folder with the session id, so the same errors read again after a restart send nothing, and an agent installed again starts afresh |
| What | The event channels `Microsoft-Windows-DeviceManagement-Enterprise-Diagnostics-Provider/Admin` and `.../Operational`, exported with `wevtutil epl` from the Windows system folder, from an hour before the deployment started (or before the first MDM error, when that is earlier): `mdm-admin.evtx` and `mdm-operational.evtx`. A PolicyVice snapshot of the device, made with `PolicyVice.exe /snapshot`: `policyvice-snapshot.json`. `mdm-pack-notes.txt` says what is in it, what was left out and why |
| Where | `logs/<id>-mdm.zip`, beside the session, uploaded with the agent's upload link like the logs. A newer pack replaces the older one |
| Size | Each event log at most 8 MB and the snapshot at most 16 MB; a larger one is left out with a note. The zip at most 16 MB: above that the Operational log is left out first, then the snapshot. Windows keeps 1 MB per channel by default, so a pack is usually a few hundred KB |
| PolicyVice | A PolicyVice 2.1.0 or later installed under Program Files on the device is used as it is; an older one is passed over. Otherwise the agent downloads `PolicyVice.exe` of the latest [PolicyVice release](https://github.com/Baldissera88/PolicyVice/releases) from GitHub into `diagnostics-tmp` in its folder, which only SYSTEM and administrators can use, and checks it against the release's `SHA256SUMS.txt`. It downloads it once per start of the agent (a restart of the device starts it again), when the first pack needs it; after a failed download it tries again after 25 minutes at the earliest. Before each run it checks the file again and holds it open, so it cannot be swapped while it runs; a copy that changed is deleted with its folder. PolicyVice gets 3 minutes. A collection that takes more than 10 minutes is stopped, PolicyVice and wevtutil with it, and the agent does not update itself until it has ended. When the policy value `DisableUpdateCheck` is set, GitHub cannot be reached or its rate limit is used up, or PolicyVice fails, the pack goes without the snapshot and the notes say why |
| Masking | The event logs and the snapshot cannot be masked line by line, so they go up as Windows and PolicyVice wrote them, as the MDM diagnostics cab of Collect diagnostics does. They hold policy names and values, enrollment IDs and the device's settings. `/no-mask` and `/raw-logs` change nothing here |

On your PC, watch the device and open the finding on **Findings**:

- **MDM events in LogVice** downloads the newest pack, unpacks it under `%LOCALAPPDATA%\TrackVice\Logs\<device>-<id>-mdm` and opens both event logs in LogVice at the time of the first error (LogVice 2.0 or later).
- **Policies in PolicyVice** opens the snapshot in PolicyVice: every setting the device got, where it came from, and the ones in conflict or with an error. When PolicyVice is not on your PC, TrackVice asks first, then gets it, as it does from **Vice tools**.
- Until a pack has come, the buttons are **Collect diagnostics…** and **PolicyVice on this PC**, and the text under **What to check** says that the pack comes by itself. Agents before 2.6.0 send no pack; the text says so.

The demo device CONTOSO-LT0433 under **Devices > Demos > Devices with the agent** has MDM errors and a pack, made up like the rest.

<img src="images/trackvice-mdm-pack.png" width="620" alt="The finding MDM errors in the event log on a device with the agent, with MDM events in LogVice and Policies in PolicyVice">

**Turn it off for all devices.** In **Update the agents**, turn **Send the MDM pack** off and press **Save to the places** (or Update the agents). TrackVice writes `agent/settings.json`, signed by this PC, to each place turned on there. Every agent from 2.6.0 that reads its updates from that place follows it within 10 minutes, also one that runs already: it sends no pack, Collect diagnostics leaves the event logs and the snapshot out, and the session says it is off. A place is shared by the customers that use it: Hosted storage by every customer made with it, a customer's own storage or share by that customer. Turn it on again the same way. An older `settings.json` put back in the place is ignored, and a file that is not signed with the update signature is never followed. Agents without an update link (a script with links and no `$UpdateKey`) only have the switch on the device.

<img src="images/trackvice-agent-settings.png" width="620" alt="Update the agents with Agent settings: Send the MDM pack and Save to the places">

**Turn it off on the devices that enroll.** Set `$MdmPack = $false` at the top of the platform script, which adds `/no-mdm-pack` to `/agent-install`, or give `/no-mdm-pack` yourself. The agent saves it as `MdmPack` = `0` under `HKLM\SOFTWARE\TrackVice\Agent` and reads it at every start. The script does nothing on a device where the agent is installed already, so a change reaches the devices that enroll after it; on an agent that runs, set the value yourself and it counts from its next start. With it off, the agent sends no pack and does not download PolicyVice, Collect diagnostics brings no event logs or snapshot (the cab still has its own copy of the MDM logs), and the session says it is off, so the finding says so too. The agent in a task sequence (`/agent-start`) sends no pack.

## Assigned apps (3.0.5 agents)

From 3.0.5 the agent also keeps the list of apps that are assigned to the device, as the device itself knows them. The viewer uses it to show each app where it belongs (device or user) and to tell an app that is not on the device from one that never was assigned. It is part of the session the agent uploads, as `Assigned`. No new network call is made and nothing is written to the device.

| Where it comes from | What it gives | How sure it is |
|---|---|---|
| The Intune Management Extension logs, the line `Get policies` (Win32 apps and Microsoft Store apps through WinGet) | App ID, name, type, device or user (`TargetType` 2 is device, 1 is user), required, available, uninstall or dependency (`Intent`), and the time of the line | Seen on real devices; Microsoft does not document the log. A `TargetType` other than 1 or 2 is taken as the device, which is a guess. A line without a time gives no record |
| `HKLM\SOFTWARE\Microsoft\EnterpriseDesktopAppManagement\<SID>\MSI\<product code>` (MSI line-of-business apps) | Product code, name, `Status`, and the context: the all-zero device SID or the system account is the device, any other `S-1-` SID is a user. `AssignmentType` is kept as it is, and only a text value that says required or available gives an intent | The context is where the app installs, not who it is assigned to; the viewer decides the target from the ESP first |
| `HKLM\SOFTWARE\Microsoft\EnterpriseModernAppManagement\...\AppInstallation\<package family name>` (Store and MSIX apps the MDM installs) | Package family name, `Status` (0 not installed, 1 installing, 2 failed, 3 installed), `LastError`, `ProgressStatus`, and the context | **The layout of this key is not documented by Microsoft.** The agent only reads package keys with a `Status` under a key named `AppInstallation`, down to 6 levels and 500 keys. When the layout is another one, nothing is read and nothing fails. The package inventory under `AppManagement` is never read |

What is saved: app ID, name, type, device or user, intent, source, the raw status and the time. Not saved: download links, user IDs or SIDs (the context is only `Device` or `User`), command lines. At most 2000 records; a record that the device stops listing is not removed, but the viewer treats an IME record that is older than 2 hours as stale. Names are masked like other names ([Masking of secrets](#masking-of-secrets)).

A change in the list makes the agent upload (the count is part of what it compares). Compatibility: an older TrackVice reads a 3.0.5 session and ignores `Assigned`; a 3.0.5 TrackVice reads an older agent's session as an empty list and then places apps as before, with Microsoft Graph for what is expected. Run **Update the agents** once so the devices update.

## Collect diagnostics

When the logs are not enough, ask a device for more. Watch the device from the list and choose **Collect diagnostics** beside Copy for ticket (it is also under **Vice tools**). TrackVice shows what is collected and where the request is written. The agent then collects:

| What | In the zip as |
|---|---|
| Everything in [Logs from the device](#logs-from-the-device): the session and the logs it read | `session.json` and the log files |
| `MdmDiagnosticsTool.exe -area "Autopilot;DeviceEnrollment;DeviceProvisioning;TPM" -cab ...` | `MDMDiagnostics.cab` |
| The MDM event logs and a PolicyVice snapshot, as in [The MDM pack](#the-mdm-pack). Agents from 2.6.0, unless the MDM pack is turned off | `mdm-admin.evtx`, `mdm-operational.evtx`, `policyvice-snapshot.json` |
| `dsregcmd /status` | `dsregcmd-status.txt` |
| The registry keys `Win32Apps` and `SideCarPolicies` under `HKLM\SOFTWARE\Microsoft\IntuneManagementExtension` | `ime-registry.txt` |
| The Office policy `OfficeCSP`, the Office install settings `ClickToRun`, the MSI app records `EnterpriseDesktopAppManagement`, the Store and MSIX app records `EnterpriseModernAppManagement` (3.0.5 agents) and the Office update policy (3.0.1 agents; secrets and e-mail addresses hidden) | `apps-registry.txt` |
| What was left out or skipped, and why | `diagnostics-notes.txt` |

The window follows the request: **Requested**, **Received by the agent**, **Collecting on the device**, **Uploaded**. The agent reads requests every minute while the device deploys and every 10 minutes after, so that is how long Received can take. You can close the window; the progress is in the session the agent uploads. When it is uploaded, **Open in LogVice** downloads and opens the text files and the event logs, **Open in PolicyVice** opens the snapshot when the bundle has one, and **Save zip** saves the zip as the device uploaded it.

How it works, and why it is safe:

- Nothing connects to the device. TrackVice writes a small file, `agent/requests/<id>.json`, to the place the agents read their updates from (see [Update locations](#update-locations)), and the agent reads it with the link it checks for updates with. So this PC needs the same access as **Update the agents**; when something is missing the window says what.
- The request is signed by this PC, the same key that signs `agent/latest.json`. The agent checks it with the update signature it was installed with. A request that is not signed, is signed with another update signature or was changed is ignored and written once to `agent.log`. Someone who can write to the container but does not have the key cannot make a device do anything.
- A request is for one device (its session id), is valid for 2 hours, and is followed once: the agent keeps the ids of the requests it followed in `diagnostics.txt` in its folder, also over a restart. A request that is put back later, or copied to another device, is ignored. If the agent cannot save the id, it does not follow the request.
- The request holds no commands. It only says which of the four parts above to collect, and the agent runs exactly the programs in the table, from the Windows system folder, with these arguments, and with the MDM diagnostics `wevtutil` and PolicyVice as the MDM pack does. MdmDiagnosticsTool gets 120 seconds; if it is missing, fails or takes longer, it is skipped with a note.
- Secrets are masked in the session, in the two text files and in the log files, as described in [Masking of secrets](#masking-of-secrets). The cab, the event logs and the snapshot are uploaded as Windows and PolicyVice made them: nothing in them is masked. `/no-mask` turns the masking off here too, and `/raw-logs` for the log files.
- The zip goes up with the agent's upload link as `logs/<id>-diagnostics-<request id>.zip`, and is at most 60 MB like the logs. If it would be larger, the cab is left out first, then the log files, and the notes say so.
- An agent only follows a request while it runs: until the hours after the deployment are over (see [The settings in the code](#the-settings-in-the-code)).

`apps-registry.txt` needs the 3.0.1 agent; older agents leave it out, and agents before 3.0.5 leave out `EnterpriseModernAppManagement`.

Agents older than the TrackVice you run ignore requests. The window then says "This agent is 2.0.11; Collect diagnostics needs 2.1.0 or later" with the real versions; run Update the agents and try again when the device has it.

## Statistics and Compare

The uploads also feed two views on your PC. Both read the location you connected to in **Devices with the TrackVice agent**, or ask for it. Both are in the Devices menu on either side, and Statistics has a filter for Intune, SCCM or both.

- **Devices > Statistics for devices with the agent** goes over every session uploaded in the last 24 hours, 7, 30 or 90 days: how long enrollments take, and which apps, scripts and steps are slow or fail. Double-click an enrollment to watch it. See [Statistics](REFERENCE.md#statistics).
- **Devices > Compare with another enrollment > A device with the agent** puts the session you watch beside one from the uploads. See [Compare](REFERENCE.md#compare).

The same uploads make a report from the command line, for example every enrollment of the last week:

```powershell
.\TrackVice.exe /fleet-report fleet.html /upload "<viewer link>" /hours 168
```

## Agent updates

An installed agent can update itself, so a new TrackVice version reaches the devices without a new hash in the platform script. Update the agents puts a version there with a signed file next to it, and the agents install it only when it is signed with your update signature.

With a customer code this is always on: the code holds the public key of the update signature and the link to `trackvice-agent` in Hosted storage, and you update the agents as in [New TrackVice versions](#new-trackvice-versions). The rest of this section is for setups with links, and describes what every installed agent does.

**Make the update signature.** In TrackVice, open **Customers > Update the agents…** (in the new layout **More > Update the agents…** on a customer's card) and press **Create signature**. It is also made the first time Update the agents runs, and by Hosted storage. Its private key stays on your PC in `%LOCALAPPDATA%\TrackVice\agent-update-key.bin`, encrypted for your Windows account, and is used for every customer. The dialog shows its fingerprint, and **Copy** copies the public key.

**Put the key in the script.** Fill in the two lines of `agent/Install-TrackViceAgent-Links.ps1`:

```powershell
$UpdateKey  = '<the public key>'
$UpdateLink = 'https://<account>.blob.core.windows.net/trackvice-agent?sp=r&...'
```

`$UpdateLink` is a container link with **Read** only, or a folder. Use a container only you write to, such as `trackvice-agent` from [New customer with links](#new-customer-with-links), not the one the devices upload to. The script passes them to `/agent-install` as `/update-key` and `/update`. An install with a key that is not an RSA public key of at least 3072 bits, or with a link that cannot be used, fails with the reason.

**Put a version there.** In **Update the agents**, choose the TrackVice.exe and the places (see [Update locations](#update-locations)), and press **Update the agents**. For a place that lists no write access, press **Add a link** and paste the link of the container with **Read**, **Create** and **Write**. Or from the command line:

```powershell
.\TrackVice.exe /publish-agent /to "<link with Create and Write>" /exe "<path to the new TrackVice.exe>"
```

Without `/exe` it takes itself. It uploads `agent/TrackVice-<version>.exe` first and `agent/latest.json` last. That file names the version, the SHA-256, the size, the file name and the time, signed by this PC.

**What the devices do**

| | |
|---|---|
| When | At start, every 30 minutes while the deployment runs and every 6 hours after it. After a network error it tries again after 5, 10, 20 and 40 minutes; when nothing is there yet, after 30 minutes. A refused link or a bad signature waits for the normal interval |
| Check | Reads `agent/latest.json`, checks the signature with its key, and installs only a newer version. The same version does nothing, and an older one is not installed |
| Download | Downloads `agent/TrackVice-<version>.exe` into the `update` folder of the agent, and checks its size and SHA-256 against the signed ones |
| Replace | Starts a copy of itself, `TrackVice-apply.exe`, makes its last upload and exits. The copy waits up to a minute for it, replaces `TrackVice.exe`, keeps the one before as `TrackVice.exe.old`, checks the hash again and starts the task |
| After | The agent continues as the same row in the list, with the same session and the same end time. The next start removes `TrackVice-apply.exe` and the `update` folder |
| On failure | When the exe cannot be replaced or has another hash, the earlier version is started again |

**When the signature does not match**, `agent.log` says "agent/latest.json is not signed with the update signature of this device. It is ignored." The agent goes on with the version it has. The same happens with a manifest signed with another update signature, such as one from another PC: devices only trust the one they were installed with. A wrong size or SHA-256 says "It is not installed."

Only an agent installed with `/agent-install` updates itself. The agent in a task sequence and `/agent` do not. With links, devices still download the TrackVice.exe of `$Download` first, and update right after they start. To save that restart, also upload the new exe over `TrackVice.exe` and update `$Sha256`.

## Alternative: a Win32 app

Use this when you want the Enrollment Status Page to track the agent, or when scripts are not allowed. It starts when the Intune Management Extension reaches it, which can be after other apps.

| | |
|---|---|
| Content | `TrackVice.exe` and a file with the customer code, such as `Contoso.customer`, packed as .intunewin |
| Install command | `TrackVice.exe /agent-install /customer-file Contoso.customer`, or with links `/upload "<upload link>"` |
| Uninstall command | `"%ProgramFiles%\TrackVice Agent\TrackVice.exe" /agent-remove` |
| Install behavior | System |
| Detection rule | File `%ProgramFiles%\TrackVice Agent\TrackVice.exe` exists |

No download and no hash check are needed, because the exe is in the package. With a customer code the agent then updates itself from Hosted storage. The 24-hour check is in the script only, so assign the app to new devices only.

**Why the file.** The Intune Management Extension writes install commands to its log on the device, and the users of the device can often read that log. With `/customer-file` only the file name is in it. The name takes letters, digits, `-` and `_` and ends with `.customer`; the file holds the code as text and is next to `TrackVice.exe`. Someone who can open the unpacked package on the device while it installs can still read the code. `/customer "<customer code>"` in the install command still works, and apps you have now go on working; what a code gives is under [What is uploaded, and security](#what-is-uploaded-and-security).

## Alternative: no Azure at all

For a customer without an Azure subscription, **Status through Intune** shows how far each device is without any storage and without the agent: a small Intune remediation reports each device's apps, platform scripts and Enrollment Status Page once an hour, and the Intune list reads it. It needs the Intune Remediations licence and gives far less than the agent. A customer who can run a web server gets the full agent with **Your own web server** instead: the agent uploads to nginx with a token that can only write. [Following devices without Azure storage](WITHOUT-AZURE.md) compares the choices and has the setup of both.

## Alternative: a folder instead of a storage account

The upload location can also be a folder or a share:

```powershell
TrackVice.exe /agent-install /upload "\\server\share\TrackVice"
```

The agent writes as the device's computer account, so the share has to allow that. This fits domain-joined devices and testing, not Autopilot devices on the internet. In the list, enter the same folder as the upload location. A folder on the device itself is for testing: the agent writes there as SYSTEM, so use one that only administrators can write to. It does not write through links in the folder.

### In New customer

**Customers > New customer with links…** offers the choice at the top of step 2: **Azure storage** or **Share (UNC)**. With a share:

| | |
|---|---|
| Storage | Enter the folder, such as `\\server\TrackVice\Contoso`. **Check** tests from this PC that the path is a UNC path, that the folder exists or can be made, and that a test file can be written, read back and deleted. A local or mapped path is accepted with a warning, because devices need a UNC path. **Copy icacls commands** puts the commands for the permissions below on the clipboard |
| Links | Skipped. The steps bar shows it as not needed, and Next and Back go past it |
| Upload | Copies TrackVice.exe to `<share>\agent\TrackVice.exe` for the script, and puts the same version there as a signed agent update, `agent\latest.json` and `agent\TrackVice-<version>.exe`, signed by this PC. An update signature is made when there is none. It refuses a share whose `latest.json` is signed with another one |
| Alerts | The same as for Azure storage |
| Script | `Install-TrackViceAgent-Share.ps1` (`agent/Install-TrackViceAgent-Share.ps1`) is filled in: `$Download` is `<share>\agent\TrackVice.exe`, `$Upload` is the share and, with an update signature, `$UpdateLink` is the share. The script copies TrackVice.exe from the share and checks its SHA-256. Adding it to Intune works as before. The page also shows the command line for a task sequence step: `TrackVice.exe /agent-start /upload "\\server\TrackVice\Contoso"`. The script is saved as UTF-8 with a byte order mark, and the values in it (share path, links, alert link) may only hold plain ASCII letters, digits and punctuation, so Windows PowerShell cannot read a character of a value as a quote |
| Saved | The customer has the share as its upload location, so **Devices with the TrackVice agent** lists the sessions from it. The share is also saved for Update the agents |
| Customer code | None is made for a share. The code (`tv1:`) holds Azure links, so the script and the command line carry the values instead |

Permissions, run on the file server as administrator (the same lines as **Copy icacls commands**, shown for `\\server\TrackVice\Contoso`):

```text
if not exist "\\server\TrackVice\Contoso\agent" mkdir "\\server\TrackVice\Contoso\agent"
if not exist "\\server\TrackVice\Contoso\sessions" mkdir "\\server\TrackVice\Contoso\sessions"
if not exist "\\server\TrackVice\Contoso\logs" mkdir "\\server\TrackVice\Contoso\logs"
icacls "\\server\TrackVice\Contoso" /inheritance:r /grant "NT AUTHORITY\SYSTEM:(OI)(CI)F" /grant "BUILTIN\Administrators:(OI)(CI)F"
icacls "\\server\TrackVice\Contoso" /grant:r "Domain Computers:(CI)(X,RA,WD,AD)" /grant:r "CREATOR OWNER:(OI)(CI)(IO)M"
icacls "\\server\TrackVice\Contoso\sessions" /setowner "BUILTIN\Administrators"
icacls "\\server\TrackVice\Contoso\sessions" /reset
icacls "\\server\TrackVice\Contoso\logs" /setowner "BUILTIN\Administrators"
icacls "\\server\TrackVice\Contoso\logs" /reset
icacls "\\server\TrackVice\Contoso\agent" /setowner "BUILTIN\Administrators" /T /C
icacls "\\server\TrackVice\Contoso\agent" /reset /T /C
icacls "\\server\TrackVice\Contoso\agent" /inheritance:r /grant:r "NT AUTHORITY\SYSTEM:(OI)(CI)F" /grant:r "BUILTIN\Administrators:(OI)(CI)F" /grant:r "Domain Computers:(OI)(CI)RX"
```

The share itself also needs the share permission Change for Domain Computers. The `agent`, `sessions` and `logs` folders are made by you, so no device owns them. Domain Computers can create files and folders but not list or read what other devices sent; the right is on the folders only, so a device cannot write over another device's file, and `CREATOR OWNER` lets a device replace its own session file. The `agent` folder gets its owner and rights anew, and devices can only read there. The group name is localized on non-English servers. A share set up with an earlier version needs these lines run again, see [Security in this release](#security-in-this-release).

Limits: it fits Hybrid Autopilot devices that can reach the share, and SCCM task sequences in full Windows. It does not fit cloud-only Autopilot devices on the internet, and Windows PE only when the share accepts the account it has there.

## SCCM task sequences

The agent can also follow an SCCM task sequence, from Windows PE to the end, as one session in the list. In a task sequence it is not installed: `/agent-start` starts it in the background and returns at once, and it stops by itself when the task sequence ends.

**What you need**

- A boot image with the **WinPE-NetFx** component, for the part in Windows PE. Without it, the agent can only start once Windows runs.
- A network path from Windows PE and Windows to the storage account, or to the share.
- A package with `TrackVice.exe` in it, distributed to your distribution points. No program is needed.
- The customer code, or an upload link from [step 3](#step-3-the-three-links) of the setup with links.

**Customers > Agent in a task sequence** (in the new layout, **More > Agent in a task sequence…** on the customer's card of the Customers page; in both, Ctrl+K) shows the command with the customer code of the customer in use, with **Copy**, and where the steps go. **Devices > SCCM / on-premises > Devices with the agent in a task sequence** lists these devices.

<img src="images/trackvice-ts-agent.png" width="620" alt="The agent in a task sequence: the command and where the steps go">

**Let TrackVice do it.** In **Agent in a task sequence**, connect to the SMS Provider (the server saved in **SMS Provider connection**, in the new layout **Settings > SCCM / on-premises**; TrackVice asks once before it connects to a server this PC has not used). TrackVice then:

- Makes the package **TrackVice agent** from a source folder you give, a share the site server can read. It copies TrackVice.exe there with the customer code of the customer in use in a file next to it, `TrackVice-<8 characters>.customer`, makes a package without a program, and adds it to the distribution point groups you tick. Next time it updates the package content instead.
- Adds a step **TrackVice agent (WinPE)** after Partition Disk and a step **TrackVice agent (Windows)** after Setup Windows and ConfigMgr to the task sequence you pick. Both have Continue on error and `TrackVice.exe /agent-start /customer-file TrackVice-<8 characters>.customer`, which reads the code from the package. A step that is there already is set again, not added twice.
- When the package holds no code file yet, or an older TrackVice, the steps get the code itself, `/customer "<customer code>"`, and the page says so. Update the package, then add the steps again: they then name the file.
- Says whether the boot image has WinPE-NetFx. It does not change boot images.
- Never adds a second step beside one you made by hand that already starts the agent (with `/customer`, `/customer-file` or `/upload`), so the agent does not start twice. **Replace hand-made steps** sets such a step to its own, after you confirm.
- **Change…** next to the source folder of a package that is there gives the package another source folder through the SMS Provider (`PkgSourcePath`), after you confirm: TrackVice copies itself (and the code file) there first, then updates the content. The package ID stays, so the steps keep working; the old folder is left as it is. Keep the source folder apart from the upload share: a folder in it, or one that holds `sessions` or `logs`, would put the devices' uploads in the package, and devices may add files there. The page and the confirm warn about it.

The top of the window names the customer it works for and where its devices upload. **A file share customer** has no customer code: the steps are `TrackVice.exe /agent-start /upload "\\server\share"`, no code file is written (the confirm says so), and the rest works the same. In Windows PE a device has no computer account on the network, so the agent uploads as the network access account of the site: give that account the same right as Domain Computers on the share, `icacls "\\server\share" /grant:r "DOMAIN\NetworkAccessAccount:(CI)(X,RA,WD,AD)"` (the page has **Copy**). **Set up a customer** does the same inside the guide: on its Devices step choose **SCCM task sequence** (or **Both**), and it connects, makes or updates the package, lets you pick the task sequence, shows the two steps in plain words and as the exact command, and adds them after you confirm, with **Undo**. It uses the same code as this window, so the result is the same. **Settings > Customers > Add a task sequence** opens it for a customer that exists. Both record the task sequence for the Customers page; **Undo** forgets it again.

**Why the file, and where it can still be read.** The task sequence writes the command line of every step to `smsts.log`, and every user of the device can read `C:\Windows\CCM\Logs\smsts.log`; a code in the command line gives them the upload link and the alert link. In the package, the device reads the code from its task sequence cache, which only SYSTEM and administrators can open, and only the file name is in the log. The agent reads the file only when it is the file at its path (no junction or hard link) and, on the device, owned by SYSTEM or the administrators. But the package is on the distribution points: anyone who may download package content there can read the code, which includes the network access account and, when a distribution point allows clients to connect anonymously, anyone on the network. Keep the code in the package when the distribution points use HTTPS or Enhanced HTTP and do not allow anonymous connections (the properties of each distribution point in the console). Otherwise **Customer code in the package** on the page can be turned off: the steps then get the code in the command line, and every user of a device can read it in smsts.log. It is on by default, since most sites do not allow anonymous connections.

<img src="images/trackvice-ts-agent-setup.png" width="620" alt="Agent in a task sequence: the package">

It shows what it will change and asks first. Before a change it keeps a copy of the task sequence in `%LOCALAPPDATA%\TrackVice\task-sequence-copies`, and **Undo** puts the last copy back. It needs the right to change packages and task sequences in the console, as a security role that can modify packages and task sequences. When the Update the agents banner shows and the package holds an older TrackVice than this PC, a second line offers **Update the TrackVice package**. In the new layout the card of the customer says the same with **Update the package**, also for a customer on a file share or its own storage, who has no such banner. Opened for a customer that is not the one in use, the window connects to that customer's SMS Provider and starts with the source folder recorded for that customer, or with none: the folder saved for the customer in use is never offered for another customer's site. After a new TrackVice, open the window and connect: an older package is named at the top, with **Update the package**. Devices get the new version at their next task sequence, and the steps stay as they are.

**The steps by hand.** Put the customer code in a file next to TrackVice.exe in the source folder of the package, such as `Contoso.customer` (letters, digits, `-` and `_`, ending with `.customer`), and update the package on its distribution points. Add a **Run Command Line** step at each of these places, all with the same command line and the TrackVice package:

```text
TrackVice.exe /agent-start /customer-file Contoso.customer
```

The agent reads the file only from the folder of TrackVice.exe itself. `/customer "<customer code>"` still works, and TrackVice 2.1.1 and older only know that one, but the code is then in smsts.log.

With links, use `/upload "<upload link>"` instead of `/customer "<customer code>"`. From the code, the agent in a task sequence uses the upload link and the alert link. It does not update itself, so the package decides the version.

| Where | Why |
|---|---|
| After **Partition Disk** | Starts the agent in Windows PE |
| After **Setup Windows and ConfigMgr** | The restart into Windows ends the agent from Windows PE. This starts it again in Windows |
| After each **Restart Computer** step | A restart ends the agent. This starts it again |
| Last step, optional | `TrackVice.exe /agent-stop` makes the last upload and stops the agent at once, instead of when it sees the end in smsts.log |

On every one of these steps, tick **Continue on error** on the Options tab, so the task sequence goes on if the agent cannot start or stop. `/agent-start` returns at once when the agent already runs, so an extra step does no harm.

Add `/alert "<alert link>"` to send [alerts](#alerts-in-teams), and `/no-mask` to turn off [masking](#masking-of-secrets). Give them on every `/agent-start` step.

**One session from Windows PE to Windows.** The session ID comes from the device's SMBIOS UUID, or its wired MAC address when the UUID is missing, hashed, so it is the same in Windows PE and in Windows. The agent also writes it to `Windows\Temp\TrackVice` on the Windows being installed, once Apply Operating System has put that there. The list shows the device under its current name; the earlier names, such as the `MININT-` name of Windows PE, are kept in the session, and searching the list for one finds the device. Give `/id <id>` on every step only when the hardware has no usable UUID or MAC address. A new run of a task sequence on the same device uses the same ID, so it replaces the earlier session.

| | |
|---|---|
| In Windows PE | Reads smsts.log only. ConfigMgr client WMI and the event logs come once Windows runs |
| In Windows | Reads everything, as the installed agent does |
| End | When smsts.log says the task sequence ended, when no step has run for 30 minutes, after `/keep <hours>` (default 48), or with `/agent-stop`. It uploads the session and the logs one last time |
| Its log | `%WINDIR%\Temp\TrackVice\agent.log`. In Windows PE that is on `X:` and is gone after the restart |
| On the device | Nothing is installed: no task, no registry key. The state file and log stay in `%WINDIR%\Temp\TrackVice` |

To check the steps before a real deployment, run a task sequence with them on a test device, keep the list open on your PC, and look at `agent.log` with F8 in Windows PE.

## Setup with links (existing setups)

Before customer codes, each customer had its own storage account, and the platform script held the links and the SHA-256 of TrackVice.exe. Those setups keep working. Their script is `agent/Install-TrackViceAgent-Links.ps1`, with `$Download`, `$Sha256`, `$Upload`, `$KeepHours`, `$MaxDays`, `$MaxAgeHours`, `$Alert`, `$UpdateKey`, `$UpdateLink` and `$MdmPack`. For a new customer, use [Add customer](#add-a-customer-in-three-steps) instead.

### New customer with links

<img src="images/trackvice-new-customer.png" width="620" alt="New customer with links, step 1">

**Customers > New customer with links…** does the work of steps 1 to 6 below. It goes through Customer, Storage, Links, Upload, Alerts and Script, and nothing is created until you press a step's button. **Devices > Demos > New customer** shows it with made-up data.

| | |
|---|---|
| In Azure | A storage account (new, or an existing one that keeps its settings), the private containers `trackvice` and `trackvice-agent`, and the lifecycle rule `trackvice-cleanup` that deletes `trackvice/sessions/` and `trackvice/logs/` after 30 days. It uploads TrackVice.exe to `trackvice-agent` and checks that the download link can read it |
| Links | Valid 6 months, 1 year or 2 years. Upload (Create, Write on `trackvice`), viewer (Read, List on `trackvice`), download (Read on `TrackVice.exe`), agent updates (Read on `trackvice-agent`) and agent files (Create, Write on `trackvice-agent`). The account key is read once to sign them, and not kept |
| The script | `Install-TrackViceAgent-<customer>.ps1`, a copy of `agent/Install-TrackViceAgent-Links.ps1` with the links, the SHA-256, `$Alert`, `$MaxAgeHours` (24) and, when this PC has an update signature, `$UpdateKey` and `$UpdateLink` filled in. Keep it like a password |
| Intune, if you choose | The platform script **TrackVice agent**, set as in [step 6](#step-6-the-platform-script-in-intune), assigned to the device group you pick. It needs an Intune role that can add and assign platform scripts, and consent for `DeviceManagementScripts.ReadWrite.All` and `GroupMember.Read.All` |
| On this PC | The customer with its tenant and the viewer link, and the write link of the agent files, encrypted for your Windows account |

The Azure sign-in needs the same roles as [Hosted storage](#who-signs-in-and-what-they-need). If your organization blocks the Azure PowerShell client, enter your own app registration under Client ID.

`agent/New-TrackViceCustomer.ps1` does the Azure part from PowerShell 5.1 with the Az.Accounts and Az.Storage modules, without Intune. It writes the filled script and returns the links; paste the viewer link into **Devices with the TrackVice agent** yourself.

```powershell
.\New-TrackViceCustomer.ps1 -CustomerName Contoso -SubscriptionId <subscription id> -ResourceGroupName rg-trackvice
```

The links are signed with stored access policies, as the ones TrackVice makes: `upload` and `viewer` on `trackvice`, `agent-read` and `agent-publish` on `trackvice-agent`. To stop a link, set the end of its policy to a past date in the Azure portal; it stops within 30 seconds. Keep the policy, so that its name is not used again. When the containers have valid policies already, the script signs the links with those again and changes none, so links in use keep working and `-LinkDays` is not used. Links made with the script of 3.1.1 or older have no policy: they work until they expire, or until the account key is rotated.

Its other parameters are `-TenantId`, `-StorageAccountName`, `-Location` (default westeurope), `-RetentionDays` (30), `-LinkDays` (365), `-ExePath`, `-Alert`, `-MaxAgeHours` (24), `-UpdateKey` and `-OutputPath`. `Get-Help .\New-TrackViceCustomer.ps1 -Detailed` describes them.

`$MaxAgeHours` is 24 in the filled script, so it installs nothing on a PC that was enrolled long ago. To test on your own PC as in [step 4](#step-4-test-from-your-own-pc) and [step 5](#step-5-fill-in-and-test-the-script), set `$MaxAgeHours = 0` in a copy of the script.

### Step 1: the storage container

Use an existing storage account, or create one: Azure portal > Storage accounts > Create.

| Setting | Value |
|---|---|
| Performance | Standard |
| Redundancy | Locally-redundant storage (LRS) |
| Advanced > Allow storage account key access | Enabled (the default) |
| Networking > Public network access | Enabled from all networks |

Devices upload from wherever they enroll, so the account has to be reachable from the internet. That setting only decides who can reach the account. The container stays private, and nothing in it can be read or written without a link.

Then create the container:

1. Open the storage account > Data storage > Containers > **+ Container**.
2. Name it `trackvice`. Keep the access level private.

Give TrackVice its own container. A link gives access to the whole container it was made for, so do not reuse a container that holds other files.

### Step 2: upload TrackVice.exe

1. Open the `trackvice` container and choose **Upload**. Upload `TrackVice.exe`.
2. Note the hash of that file. `agent/Install-TrackViceAgent-Links.ps1` checks it before running the exe:

```powershell
(Get-FileHash .\TrackVice.exe -Algorithm SHA256).Hash
```

Instead of uploading the exe, the script can download it from this repository's release. Then you need no download link, only the hash of that release's `TrackVice.exe`, which is in the release notes:

```powershell
$Download = 'https://github.com/Baldissera88/TrackVice/releases/download/v1.0.0/TrackVice.exe'
```

Your own container keeps you independent of GitHub and lets you decide when devices get a new version.

### Step 3: the three links

A link is a shared access signature (SAS): a URL with a token that allows only what you tick. You need three.

| Link | Made on | Permissions | Goes into |
|---|---|---|---|
| Download | The blob `TrackVice.exe` | Read | `$Download` in `agent/Install-TrackViceAgent-Links.ps1`. Not needed when you download from GitHub |
| Upload | The container `trackvice` | Create, Write | `$Upload` in `agent/Install-TrackViceAgent-Links.ps1` |
| Viewer | The container `trackvice` | Read, List | TrackVice on your PC |

For all three: signing method **Account key**, allowed protocols **HTTPS only**, and an expiry you will remember to renew, such as one year. Copy the **Blob SAS URL**, not only the token. The portal shows it once, so save each link as you make it.

**Download link**

1. Open the `trackvice` container and click `TrackVice.exe`.
2. Open the **Generate SAS** tab.
3. Permissions: **Read** only. Set the expiry. Press **Generate SAS token and URL**.

**Upload link**

1. Data storage > Containers. On the `trackvice` row, click `…` > **Generate SAS**.
2. Permissions: **Create** and **Write** only. Set the expiry. Generate.

**Viewer link**

1. On the same screen, change the permissions to **Read** and **List** only.
2. Generate again and copy the new URL.

The links look like this:

```text
Download  https://<account>.blob.core.windows.net/trackvice/TrackVice.exe?sp=r&...&sig=...
Upload    https://<account>.blob.core.windows.net/trackvice?sp=cw&...&sig=...
Viewer    https://<account>.blob.core.windows.net/trackvice?sp=rl&...&sig=...
```

### Step 4: test from your own PC

Before Intune is involved, check that the links work. In PowerShell as administrator, in the folder with `TrackVice.exe`:

```powershell
.\TrackVice.exe /agent /upload "<upload link>" /once
```

It prints nothing when it works. A `sessions` folder with one file appears in the container.

Then open TrackVice > **Devices > Devices with the TrackVice agent**, paste the **viewer** link into Upload location and press **Connect**. Your PC is in the list. **Watch this device** shows the same as TrackVice run on the PC itself.

### Step 5: fill in and test the script

Open `agent/Install-TrackViceAgent-Links.ps1` and fill in the first lines. Keep the single quotes:

```powershell
$Download  = 'https://<account>.blob.core.windows.net/trackvice/TrackVice.exe?sp=r&...'
$Sha256    = '<the hash from step 2>'
$Upload    = 'https://<account>.blob.core.windows.net/trackvice?sp=cw&...'
$KeepHours = 48
$MaxAgeHours = 0
$Alert     = ''
```

`$MaxAgeHours` works like `m` in a customer code, see [Assigning it to all devices](#assigning-it-to-all-devices). Leave it at `0` while you test on your own PC, and set it to `24` before you assign the script to all devices. `$Alert` is explained in [Alerts in Teams](#alerts-in-teams).

Run it on your own PC, in PowerShell **as administrator**:

```powershell
powershell.exe -ExecutionPolicy Bypass -File .\Install-TrackViceAgent-Links.ps1
```

It prints "The TrackVice agent is installed and running" within a few seconds. Check:

- Task Scheduler has the task **TrackVice Agent**, running.
- `C:\Program Files\TrackVice Agent\agent.log` says the agent started and made its first upload.
- The list in TrackVice has a new row for your PC, and its last upload stays recent.

Remove it from your PC again:

```powershell
& 'C:\Program Files\TrackVice Agent\TrackVice.exe' /agent-remove
```

### Step 6: the platform script in Intune

Intune admin center > Devices > Scripts and remediations > **Platform scripts** > Add > Windows 10 and later.

| Setting | Value |
|---|---|
| Name | TrackVice agent |
| Description | Installs the TrackVice agent during enrollment. It uploads the device's deployment progress to the trackvice storage container until 48 hours after the deployment is done, then removes itself. |
| Script location | Your filled-in `Install-TrackViceAgent-Links.ps1` |
| Run this script using the logged on credentials | No |
| Enforce script signature check | No |
| Run script in 64 bit PowerShell Host | Yes |
| Assignments | A **device** group with your Autopilot devices. Start with one test device |

Assign it to devices, not users, so it runs during device setup before anyone signs in. The same settings apply when you add a script from Add customer by hand.

### Step 7: follow the devices

Enroll or reset the test device and keep the list open on your PC, as in [Follow the devices](#follow-the-devices). The viewer link is saved encrypted for your Windows account, so you only paste it once.

## Time zone and clock

TrackVice shows the device's time zone and whether its clock is off, and a finding when the zone changed during the deployment or the clock is more than 2 minutes off.

Where one time zone fits all devices, set it with an Intune setting. This is better than the agent's tick **Turn on automatic time zone on new devices**, which changes a device setting.

In the Intune settings catalog, or as a custom profile with OMA-URI, use the Policy CSP TimeLanguageSettings setting `ConfigureTimeZone`:

| | |
|---|---|
| OMA-URI | `./Device/Vendor/MSFT/Policy/Config/TimeLanguageSettings/ConfigureTimeZone` |
| Data type | String |
| Value | The standard Windows name of the time zone, for example `Romance Standard Time`. `Get-TimeZone -ListAvailable` lists the names |
| Windows | Windows 10 version 1903 and later, in Pro, Enterprise, Education and IoT Enterprise |

The tick in Add customer and Customer code is off by default. When it is on, the agent does what Microsoft documents for Set time zone automatically. It sets `Start` of the `tzautoupdate` service under `HKLM\SYSTEM\CurrentControlSet\Services` to 3, sets `Value` under `HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\location` to `Allow`. Then it runs `w32tm /resync`, which is not part of that setting, to sync the clock. Each change is written to `agent.log`. A policy that turns location off takes precedence. With the classic links script it is only done with `/auto-timezone`.

## Maintenance

| When | Do this |
|---|---|
| A new TrackVice version | Put it in Hosted storage: click **Update the agents** in the status bar or on the row **TrackVice for the devices** in **Settings > Agents and updates**. Customers with their own storage or a share are not reached by those: use **Customers > Update the agents…** (in the new layout **More > Update the agents…** on a customer's card, or the row **Update the agents** in Settings > Agents and updates), which lists every place the agents check. New devices get it at once, and installed agents within 6 hours. With links, put it in each customer's `trackvice-agent` with **Update the agents**, or upload the new `TrackVice.exe` over the old one and update `$Sha256` in `agent/Install-TrackViceAgent-Links.ps1` in Intune. Until the hash is updated that script fails on purpose |
| The customer's links expire | Upload and viewer links from Add customer are valid 2 years. Run **Add customer** again with the same name and choose **Update <name>**: it uses the container that is there, signs new links, and replaces the upload location of the customer. Put the new script in Intune (it asks before it replaces the content) |
| The links to `trackvice-agent` expire | They are valid 5 years. **Settings > Agents and updates > Set up again** signs new ones. Codes made before keep the old Read link, so make them again as above before it expires |
| Links of a setup with links expire | Run **New customer with links** again with the same customer name and the existing account, or make new links by hand. Then update `$Download`, `$Upload` and `$UpdateLink` in `agent/Install-TrackViceAgent-Links.ps1` in Intune, the task sequence steps and the upload location in TrackVice |
| A new PC or Windows user | The update signature, the account key and the customer codes are kept for one Windows user. With a Key Vault, press **Save my setup to the vault** on the PC that has them and **Get my setup from the vault** on the new one. Without a vault, a new update signature is made there (**Update the agents > Create signature**, or the first Update the agents or Set up storage). Then run Update the agents, make every customer code again and update the scripts in Intune: devices only trust the one in their code. With links, put the new public key in `$UpdateKey` and update the script in Intune |
| A link or customer code got out | Rotate the storage account key the links were signed with (Security + networking > Access keys). That cancels every link signed with that key: in Hosted storage, every customer's links and the links to `trackvice-agent`. Then **Set up again** in Hosted storage and make the customer codes again |
| The containers grow | Hosted storage: add the rule in **Check security**. With customer storage and with links, the rule `trackvice-cleanup` deletes uploads after 30 days |
| Stop using it | Remove the assignment in Intune. Agents already installed remove themselves when their time is up |

To remove the agent from one device now:

```powershell
& 'C:\Program Files\TrackVice Agent\TrackVice.exe' /agent-remove
```

It stops the running agent and deletes its task, registry key and folder. TrackVice.exe, which runs the removal, is deleted at the next restart.

## Troubleshooting

**Hosted storage, Update the agents and the vault**

| What you see | Why, and what to do |
|---|---|
| Hosted storage: the **Existing account** list is empty, and the line says "This subscription has no storage accounts." | The line under it says what Azure answered: the subscription, how many resource groups and storage accounts it found, and the account you are signed in as. Check the **Subscription** box and the **ID** line under it: it must be the subscription that holds the account. Your account needs read access on that subscription (Reader, Contributor or Owner). If the subscription is in another tenant, enter that tenant in **Azure tenant** and sign in again |
| "Your account may not create the resource group ..." (Azure: not authorized to perform `Microsoft.Resources/subscriptions/resourcegroups/write`) | You chose **New account**. Either the box shows the wrong subscription (check the ID line), or your account lacks **Contributor** or **Owner** on it. An Owner of the subscription gives the role in the Azure portal: Access control (IAM), Add role assignment. Or choose **Existing account**, which makes no resource group and needs only **Storage Account Contributor** on the account |
| Update the agents: "The devices did not get it: latest.json in ... is signed with another update signature than the one on this PC, so devices would refuse what this PC makes." | The version in `trackvice-agent` was signed with another update signature, usually from the first PC. Press **Get my setup from the vault** in Update the agents, or run it on the first PC. Do not make a new one: every customer code holds the old public key, so devices would refuse the new version |
| Vault: "Your account needs the role Key Vault Secrets User on this vault (Secrets Officer to add or change)." | Ask an owner of the vault to give the role. The vault must use Azure role-based access control |
| Update the agents: a row says "This PC cannot put versions here yet" | This PC has no link it may write with for that place, usually a customer with its own storage account. Press **Sign in to Azure and get access**: TrackVice finds the account in your subscriptions, reads its key and makes a link for `trackvice-agent` itself. It needs **Storage Account Contributor** or **Owner** on the account and changes nothing in Azure. Or press **Add a link** and follow the steps it shows |
| The agent script shows Failed in Intune, but the agent runs | The script ran a second time, often when a user signed in, and failed on a short network outage. From 2.0.7 the script ends with success when the agent is already installed, waits for the network and retries the download. Use **Customer code... > Check the script in Intune**: it shows whether the script runs as System and whether it is also assigned to groups with users, and **Assign only to the device group** fixes that. TrackVice shows such a later failed run of its own script as a warning, not as a failed deployment |
| "No network to the storage" in the timeline | The agent could not upload for that time: name resolution, could not connect, connection closed or timeout. The Session tab counts these outages, and a failure in the same minute says the device had no network then |
| Vault: "This account can read the setup but not the update signature (the vault answered 403)." | The role on the secret `trackvice-setup-updatekey` is missing. Ask for **Key Vault Secrets User** on that secret, or update the agents from a PC that has it |

<img src="images/trackvice-publish-vault.png" width="620" alt="Update the agents when the version for the devices is signed with another update signature">

**The agent, the script and Add customer**

| What you see | Why, and what to do |
|---|---|
| The script stops with "cannot be run because it contains a #requires statement" | PowerShell is not running as administrator |
| "Fill in $Customer at the top of the script" | The script has no customer code. Copy the script from Add customer, or put the code from **Customer code…** in `$Customer` |
| "$Customer holds '...', which looks like a customer name. Paste the customer code from TrackVice > Settings > Customers > Customer code..., which starts with tv1:" | `$Customer` holds the customer's name instead of its code. Paste the code from **Settings > Customers > Customer code…**, or copy the script again from the result page of Add customer |
| "This is not a TrackVice customer code. It starts with tv1:" | `$Customer` holds something else, such as a link. Copy the code again |
| "The customer code could not be read" | The code was cut off or changed when copied. Copy it again with **Copy** in **Customer code…** |
| "The customer code has no upload link, download link or update signature" | The code is not one Add customer made. Make it again |
| The script fails at `Invoke-WebRequest` with 404 for `agent/latest.json` | Nothing is in `trackvice-agent` yet. Run **Update the agents** (**Customers > Update the agents…**, or Settings > Agents and updates) |
| The script fails at `Invoke-WebRequest` with 403 | The Read link to `trackvice-agent` in the code expired, or the account key was rotated. Set up Hosted storage again and make the code again. A device that cannot reach the storage account at all fails here too |
| "agent/latest.json is not signed with the update signature in the customer code. It is refused." | The version was signed with another update signature than the one in the code, such as from another PC. Run Update the agents on the PC that made the code, or make the code again on the PC that updates the agents |
| "agent/latest.json names ... It is refused." or "has no valid SHA-256 or size" | The file in `trackvice-agent` was not made by Update the agents. Run it again |
| "... has ... bytes and SHA-256 ..., expected ... It is refused." | The exe in `trackvice-agent` is not the one that was signed, or the download was cut off. Run Update the agents again |
| "TrackVice.exe /agent-install returned 1." | The reason follows, from TrackVice itself, such as a code with a setting below zero or an alert link that is not https |
| The script installs nothing and says "Not a new enrollment" | The device was enrolled more than 24 hours ago (`m` in the code, `$MaxAgeHours` with links). To test on such a device, run `TrackVice.exe /agent-install /customer "<code>"` as in [Test on one device first](#test-on-one-device-first) |
| Hosted storage: "Your account may not ..." | The account lacks a role on the subscription or the storage account, see [What you need](#what-you-need). The message names the role and who gives it. A blocked sign-in usually means the Azure PowerShell client is not allowed in your tenant |
| Add customer: "refused the account key (HTTP 403...)" | The key of the Hosted storage account was rotated. Set up Hosted storage again |
| Add customer: "Access denied" in Intune | The account needs the Intune Administrator role or an Intune role that can add scripts, the right to make groups, and consent for `DeviceManagementScripts.ReadWrite.All` and `Group.ReadWrite.All`. The message says which is missing and who gives it, see [When a role or consent is missing](#when-a-role-or-consent-is-missing). The result page says what was not done. Add the saved script by hand, or use **Customer code… > Update the script in Intune** later |
| Customer code…: "This tenant has no platform script called TrackVice agent" | It was not added, or has another name. Add the saved script as a platform script with that name, or run Add customer again |
| **Customer code…** is not on the customer's row | The customer was not made with Add customer on this PC and Windows user |
| The script says the SHA-256 is not the expected one | Links only: the exe in the container is not the one `$Sha256` in `agent/Install-TrackViceAgent-Links.ps1` was taken from. Take the hash again from the uploaded file |
| The script fails at `Invoke-WebRequest` with 403 or 404, with links | `$Download` is wrong or expired. Opening it in a browser should download the exe |
| "The link does not allow TrackVice to upload" | The upload link lacks Create and Write, or you used the viewer link |
| "The link does not allow TrackVice to list" | The viewer link lacks Read and List, or you used the upload link |
| "The storage account refused the link" | The link expired or was cut off when copied, or the storage account's networking does not allow this network |
| "The link points at a file in the container" | Use the link of the container itself, not of a folder or a blob in it |
| The device is not in the list | Look at `C:\Program Files\TrackVice Agent\agent.log` on the device. No folder means the script did not run or stopped: check the script's device status in Intune and `IntuneManagementExtension.log`, which has the script's output. An "Upload failed" line gives the reason |
| The device is in the list twice | The agent was installed again, which starts a new session. The older row stops updating |
| No alerts arrive | Run the test in [Alerts in Teams](#alerts-in-teams). `agent.log` says "Alerts are off" when the link is not an https address, and "Alert not sent" with the reason when the workflow refused it |
| "The device has not uploaded its logs yet" | The agent uploads them when something fails, when the device goes idle and at the end. Try again later |
| New customer with links: "Your account may not ..." in Azure | The account lacks a role on the subscription or the storage account. A blocked sign-in usually means the Azure PowerShell client is not allowed: enter your own app under Client ID |
| New customer with links or Hosted storage: "has no account key" | The storage account has Allow storage account key access turned off. The links need it |
| New customer with links: "Access denied" in Intune | The account needs an Intune role that can add scripts, and consent for `DeviceManagementScripts.ReadWrite.All` and `GroupMember.Read.All`. Or skip the Intune part and add the saved script by hand |
| `agent.log` says "Self-update is off" | The reason follows: an update signature but no update link, a key that is not usable, or a link that cannot be opened |
| `agent.log` says "is not signed with the update signature of this device" | The version was signed with another update signature than the one the agent was installed with. Run Update the agents on the PC that has it. With links, you can also update `$UpdateKey` |
| `agent.log` says "Nothing is in ... for the devices yet" | agent/latest.json is missing there: nothing was put there, or the link points at another container (a link without Read says "Could not read" instead). Open **Update the agents**: the row of that place shows what it has. Its customers may use a storage account of their own, not Hosted storage |
| The agent stays on its version | It checks every 30 minutes during a deployment and every 6 hours after it. A version that is not newer than the one it runs is not installed. `agent.log` says "Update check:" with the reason |
| The script is blocked | `TrackVice.exe` is not code signed. App Control for Business (WDAC), AppLocker or Smart App Control can block it. Sign it with your own certificate or allow it by hash; a rule by folder does not help, since the script checks it in a temporary folder first. The script then says "TrackVice.exe could not be started" |
| The script says PowerShell runs in ConstrainedLanguage | AppLocker or App Control for Business script rules apply to the script, and it cannot check its download in that mode. Sign the script with a certificate the policy trusts, or allow it |
| The script says the agent "uploads to another place than this script" | Another customer's TrackVice script installed the agent first, or it was installed for earlier storage. A device has one agent at a time; it is kept until it removes itself. Assign one TrackVice script to the device |
| `agent.log` says a version "did not start on this device" | The update helper put the earlier version back because the new one did not start within 3 minutes. Check AppLocker or App Control for Business, then run Update the agents with a newer version |
| In a task sequence, the device is not in the list | Look at `%WINDIR%\Temp\TrackVice\agent.log` with F8. No log in Windows PE usually means the boot image lacks WinPE-NetFx |

## Where the logs are

| Where | Path | What it says |
|---|---|---|
| The installed agent, on the device | `C:\Program Files\TrackVice Agent\agent.log` | The agent started, each upload and why one failed, alerts ("Alert sent" or why not), and self-update ("Update check:", "Self-update is off", the signature messages) |
| The platform script, on the device | `IntuneManagementExtension.log` of the Intune Management Extension | The output of the script and its exit code |
| Alerts already sent, on the device | `alerts.txt` in the agent's folder | So a restart does not send them again |
| MDM packs already sent, on the device | `mdm-pack.txt` in the agent's folder | How many MDM errors the last pack had, and when, so a restart does not send the same pack again |
| The MDM pack of a device, on your PC | `%LOCALAPPDATA%\TrackVice\Logs\<device>-<id>-mdm` | The event logs and the snapshot the buttons under the finding opened |
| The device's logs, on your PC | `%LOCALAPPDATA%\TrackVice\Logs\<device>-<id>` | The zip from **Vice tools > Logs from the device**, unpacked |
| The agent in a task sequence | `%WINDIR%\Temp\TrackVice\agent.log` | The same as for the installed agent. In Windows PE this is on `X:` and is gone after the restart. Open it with F8 |
| Copies of task sequences, on your PC | `%LOCALAPPDATA%\TrackVice\task-sequence-copies` | What **Undo** puts back |

## Live view (2.8)

Agents from 2.8 can write a short **live summary** of their deployment for [TrackVice Live](LIVE.md), the web page you share with people who do not have TrackVice. It is off until you turn live view on for the customer in **Customers > Live view…**, and it works with customer storage only.

**`agent/live.json`.** Turning live view on publishes `agent/live.json` next to `agent/latest.json` in the customer's `trackvice-agent`, signed by your PC. It says whether live view is on, the link the agents write with (Create and Write on the container `trackvice-live` only), a value per customer that the device's code is made from, what viewers may see (user names, device names, finding details), the organization name and when it was published. It is a file of its own: agents before 2.8 check `agent/settings.json` against a fixed text and would refuse new fields there.

The agent follows `agent/live.json` only when:

- it is signed with the agent's update signature, with its own title line, so a signed `latest.json`, `settings.json` or request is never one;
- every value is one of the allowed ones, and it is not older than one the agent followed before;
- its link is https, on the same storage account as the agent's update link and upload link, points at `trackvice-live` itself, has exactly the fields TrackVice signs, a `live-up-N` policy, and has not expired.

Without the file the agent does exactly what 2.7 did and sends nothing extra. An agent without an update signature and link has no live view.

**Reading.** At its start, at each update check and at least every 10 minutes, with the same read link as `agent/latest.json`. The verified file is kept under the agent's registry key, so a restart does not wait for the network. `live` set to `off` stops the writes at its next read.

**Writing.** After the session upload, never before it and never in its way, one request at a time, 15 seconds at most:

| When | |
|---|---|
| Something changed | at most every 15 seconds (the `interval` in `agent/live.json`, 10 to 120) |
| Nothing changed | every minute while it waits, runs or restarts; every 10 minutes when idle |
| The end | one last write with how it ended, up to 3 tries within 2 minutes |
| Not | while the session upload fails for the network |

| Answer | What the agent does |
|---|---|
| Written | Keeps the ETag and the sequence number |
| 412 | Someone else wrote the device's summary since this agent's last write: another writer, or someone with the customer's upload link. The agent logs it, waits 5 minutes and writes its own again. It never gives up for good |
| 403, or the container is gone | Stops until it reads `agent/live.json` again (at most 10 minutes), then tries once |
| 5xx, timeout, no network | Waits 30 seconds, 2 minutes, then 5 minutes, each 20 % either way |
| Anything else | Waits 5 minutes and logs the error code once |

The live writes never count as upload outages and never hold up a session upload.

**One summary per device.** The summary is `trackvice-live/d/<code>.json`, where `<code>` is an HMAC of the SMBIOS UUID (else the lowest wired MAC address, else the session ID) with the customer's value from `agent/live.json`. The same device always writes the same blob, so a link follows the device across a reinstall; the name says nothing about the hardware and differs per customer. Which deployment writes it is decided on the device, never by the storage: every agent records its session and start time in `HKLM\\SOFTWARE\\TrackVice\\Live` (`LiveOwner`), and the newest session on the device owns the summary. An older one (a task sequence agent when the Intune agent of a later deployment runs) stops writing it and logs "Live view moved to a newer deployment on this device". Every write after the first is conditional on the agent's own last write, so a write by anyone else shows as a 412. A device without a hardware ID gets a code per session (`sid`), and its links follow that deployment only. A session that an agent before 2.8 started and that this agent continues after updating itself also writes a copy under the session's own code, for links made while the agent was older.

**What is in it** is in [docs/PRIVACY.md](PRIVACY.md#the-live-summary-28): progress, phase and item names, states and codes, never command lines, log lines or user names unless the customer chose to show names.

**Registry values** under `HKLM\SOFTWARE\TrackVice\Agent`: `LiveJson`, `LiveDid`, `LiveSource`, `LiveSessionId`, `LiveETag`, `LiveSeq`, `LiveLegacy`, `LivePublished`, `LiveLast`, `LiveYielded`. They go with the agent's key when it ends. A task sequence agent keeps the same values in its state file, so Windows PE and full Windows write the same blob one after the other.

**`/agent-check`** has a line for live view: on or off, when the settings were published, where the device's code comes from (`uuid`, `mac` or `sid`), the last write and its time, and whether a newer deployment took over.

The session list gets one more value, `liveid` (the device's code), and the session the line **Live ID**, so TrackVice knows which blob a link should read. Older versions of TrackVice ignore it.

## What is uploaded, and security

One file per device session, `sessions/<id>.json.gz`, in the same format as a saved session, and the device's logs as `logs/<id>.zip`. It holds the computer name, the Autopilot profile and tenant, app and policy names, install command lines, exit codes and the log lines about them, the policy settings the MDM client set, and the output and error text of platform scripts. Install command lines and script output can hold secrets when a package passes them that way. The agent [masks](#masking-of-secrets) the ones it recognises, in the session and in the log files in the zip. Treat the container like the logs themselves.

| | |
|---|---|
| The customer code | Holds the upload link, the Read link to `trackvice-agent`, the public update signature and the alert link. Anyone with it can upload to that customer's container, post to the alert channel, and download the TrackVice versions. It cannot read uploads or list containers. Keep it like a password |
| The upload link | Can add and replace files in one customer's container. It cannot list or read, so one device cannot see another device's session, and one customer cannot reach another customer's container |
| The viewer link | Can read every session and every log zip of one customer. Treat it like a password |
| `logs/<id>.zip` | The session and the device's log files. Readable with the viewer link only |
| `logs/<id>-mdm.zip` | The MDM pack: the MDM event logs and a PolicyVice snapshot, not masked. Readable with the viewer link only. `/no-mdm-pack` turns it off |
| The alert link | Anyone with it can post to the Teams channel. The alerts carry the device name, the deployment and the text of each failure, masked |
| The Read link to `trackvice-agent` | Can read every file in that container. Keep only TrackVice files there |
| The account key of Hosted storage | Kept on your PC, encrypted for your Windows account. It can do anything in that storage account, including reading every customer's uploads. It is used only to make customer containers and sign links. Remove in Settings forgets it |
| The write link of the agent files and the update signature | Together they put a version on every device that trusts the signature. Its private key is on your PC only, encrypted for your Windows account. Someone who can write to `trackvice-agent` cannot make the devices run anything else, since the script and the agent check the signature, the size and the SHA-256 |
| The download link | With links only: can only download `TrackVice.exe` |
| On the device | The upload link, the alert link, the update signature, the update link and the customer name, when there are any, are saved under `HKLM\SOFTWARE\TrackVice\Agent`, readable by administrators and SYSTEM only, and removed when the agent ends. In a task sequence nothing is saved there |
| In Intune | The script, with the customer code or the links, is readable by Intune administrators. On the device, Windows PowerShell can write the text of the script, with the code in it, to its event log (Microsoft-Windows-PowerShell/Operational), and the Intune Management Extension writes the install command of a Win32 app to its log. The users of that device can often read both |
| When a code may be known | Someone with the code can add uploads, also made-up ones, and post to the alert channel. They cannot read or list sessions or logs, and cannot make a device run anything. **Customer code > New links** stops the upload link in it; then update the script in Intune, the Win32 app or the task sequence package. Links without an access policy work until they expire |
| In SCCM | With the code in the package (the default of **Agent in a task sequence**), the code is a file in the package: readable by whoever may read the package on a distribution point, and from the task sequence cache by administrators and SYSTEM only. With the code in the command line, the task sequence and `smsts.log` hold it: readable by anyone who can read task sequences, and by the users of the device |
| Your own web server | The upload token is in the customer code, as the upload link is: it can only add files under `sessions/` and `logs/`. The viewer token stays on your PC. The nginx configuration holds both: keep it like a password |
| The agent links | The Read link and the write link of `trackvice-agent`. Made by this version of TrackVice they are signed with access policies, and **New agent links** stops them; made before, they work until they expire |
| PolicyVice on the device | For the MDM pack the agent runs a PolicyVice installed under Program Files, or downloads `PolicyVice.exe` from its GitHub release and checks it against the release's `SHA256SUMS.txt` before every run. It runs as SYSTEM and only reads. Not downloaded with `/no-mdm-pack` or the policy value `DisableUpdateCheck` |
| On the device, otherwise | The agent only reads. It adds its folder, its task and its registry key, and nothing else. An update only replaces `TrackVice.exe` in its own folder. In a task sequence it only adds `%WINDIR%\Temp\TrackVice` |

## Security after 2.1.1

- **Scripts with a byte order mark.** Scripts that TrackVice uploads or saves now start with a UTF-8 byte order mark, so Windows PowerShell 5.1 reads every character as written. Update the script in Intune of each customer once (**Customer code > Update the script in Intune**), and save scripts again that you keep as files.
- **Agent links that can be stopped.** Hosted storage set up before has agent links without an access policy. Press **New agent links** in Settings > Agents and updates once, then update the script in Intune of each customer and the task sequence package; Check my setup names the customers whose script still has the old link.
- **The tenant is confirmed.** Add customer, Customer code, Status through Intune and Your own web server check that the Intune sign-in is to the customer's tenant by its ID, and ask you to confirm the tenant by name and ID for a customer that has none yet.
- **Log files are masked** in every bundle and diagnostics upload, wherever the agent uploads to. `/raw-logs` on the agent's command line turns it off.

## Security in this release

TrackVice 2.1.1 hardens the viewer and the agent against hostile uploads, links and names. [SECURITY.md](../SECURITY.md) describes the trust model and how to report a problem. What changes for administrators:

- **Share permissions.** A share set up with an earlier version had rights that let a device read or change files of other devices and of the `agent` folder. Run the lines of **Copy icacls commands** again on the file server, as administrator. They are shown in [Alternative: a folder instead of a storage account](#alternative-a-folder-instead-of-a-storage-account).
- **SCCM server.** The first time TrackVice connects to an SMS Provider from your Windows account, it asks you to confirm the server, also when you type it in Settings. A server that came with a customer file from someone else is not connected to on its own until you confirm it once.
- **Customer codes from the vault.** A customer code in Key Vault is only used when it holds the update signature of this PC. A PC with another update signature does not pick the code up: set up the same update signature on that PC, see [Same setup on every PC: Key Vault](#same-setup-on-every-pc-key-vault).
- **App registration.** **Make** no longer picks up an existing app registration of the same name that has client secrets, certificates, other redirect URIs or lets other tenants sign in. TrackVice says what it found and does not use it: check who made it, or remove it and press **Make** again.
- **Links and redirects.** Requests that carry a sign-in token, a storage link or an alert link no longer follow redirects, and the browser only opens links to GitHub and to the Microsoft sign-in and portal pages. An alert address that redirects must be replaced with the address it redirects to.
