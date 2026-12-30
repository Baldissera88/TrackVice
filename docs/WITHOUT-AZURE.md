# Following devices without Azure storage

The TrackVice agent uploads to an Azure storage account, or to a network share. Some customers have no Azure subscription, may not make one, or have no one to pay for it. A network share does not help Autopilot devices that install at home. This page explains what TrackVice offers then, and why some other places were looked at and left out.

## The short answer

| | Azure Blob storage | File share | **Your own web server** | **Status through Intune** |
|---|---|---|---|---|
| The customer needs | An Azure subscription | A file share the devices can reach | A server on the internet with https, such as nginx | Intune Remediations (licence below) |
| Works for Autopilot at home | Yes | No | Yes | Yes |
| Something secret on the device | An upload link for one container (add and overwrite only) | No | An upload token (add and overwrite only, in two folders) | **No** |
| How fresh | A few seconds | A few seconds | A few seconds | **Once an hour** |
| What you see | Everything: log lines, timings, downloads, restarts | Everything | Everything | Which apps and platform scripts are done, running, waiting or failed, with error codes, and the parts of the Enrollment Status Page |
| Agent updates, diagnostics requests | Yes | Yes | Yes, from Hosted storage | No: there is no agent |
| Cost | A few euros a month | None | The server | None |

**Your own web server** gives everything the agent gives, for a customer who can run a small web server. **Status through Intune** is for the customer with no Azure and no server. It is less than the agent, but it needs no storage, no link and no key, and nothing of TrackVice is installed on the devices.

## Status through Intune

A small Intune **remediation** named **TrackVice status** runs on each device every hour. Its detection script reads a few registry keys and writes one line, at most 2048 characters, which is what Intune keeps of a detection script's output. TrackVice reads those lines from Intune through Microsoft Graph and shows them in **Devices > Intune / cloud > Autopilot in Intune**:

- A device that Intune also lists as an Autopilot deployment gets the device's own status added to its row, such as *Account setup · 4 of 5 apps done, 1 running*.
- A device with a status but no Autopilot deployment in the list (for example after a Windows reset by a technician) gets a row of its own. Its **Profile** column says *Status from the device, hourly*.
- Opening a device shows its apps, platform scripts and the three parts of the Enrollment Status Page, each marked *Device status*, with the error code and what it means.

![The Autopilot list with device statuses](images/trackvice-intune-status-list.png)

### What it needs

- **Licence.** Remediations need one of these for the users of the devices: Windows Enterprise E3 or E5 (also in Microsoft 365 F3, E3 and E5), Windows Education A3 or A5 (also in Microsoft 365 A3 and A5), or Windows Virtual Desktop Access (VDA) per user. An Intune administrator must have confirmed the licence once under **Devices > Scripts and remediations**. Without it Intune refuses the remediation, and TrackVice says which licence is missing.
- **To set it up:** an Intune administrator who can add remediations (DeviceManagementScripts.ReadWrite.All) and, for the default group, make a group (Group.ReadWrite.All).
- **To read it:** the Intune list asks for DeviceManagementScripts.Read.All. Setting it up turns on **Names from Intune > Remediations** on your PC, which makes the next sign-in to the list ask for it. Without it the list is what Intune itself reports, as before, and says nothing about statuses.

### Set it up

1. **Settings > Customers**, the customer's row, **More > Intune status…** (or **Set up a customer** and choose **Status through Intune**).
2. **Sign in** to the customer's tenant. It must be the tenant kept for the customer (compared by tenant ID); for a customer without one, TrackVice shows the tenant's name and ID and asks first.
3. Choose where it is assigned: the group **TrackVice - Autopilot devices** (the dynamic group the agent uses; made when it is not there), a group you pick, such as a few test devices, or no assignment.
4. **Add to Intune.** TrackVice adds the remediation (detection script only, system context, 64-bit, no signature check) and assigns it to run **every hour**.

When a remediation with that name is there already, TrackVice asks before it replaces the script, and keeps every assignment it has: groups, exclusions, *All devices*, filters and schedules. An assignment it cannot send back as it is stops the setup with a message, so nothing is lost. If you keep the script, TrackVice assigns the remediation only when it could read its detection script, the script is exactly TrackVice's, and there is no remediation script; otherwise nothing is assigned.

The list never trusts the name alone. It reads the remediation that was set up for the customer from this PC first, and any other with the name only when its detection script is TrackVice's own. A remediation someone else named the same cannot put statuses in the list, and the list says so when there is more than one.

To set it up by hand instead: in Intune, **Devices > Scripts and remediations > Create**, name it `TrackVice status`, use the detection script `Get-TrackViceStatus.ps1` (the text is in `src/IntuneStatusScript.cs`), no remediation script, run it in system context, 64-bit, and assign it with the schedule **Hourly, every 1 hour**. TrackVice finds it by its name, and reads or assigns it only when its detection script is exactly TrackVice's.

### When the statuses come

The Intune Management Extension picks the remediation up at its next check-in. During Autopilot, an **hourly** remediation has been seen to run about 5 minutes after the device part of the Enrollment Status Page starts; a **daily** one does not run during Autopilot. Remediations are not tracked by the Enrollment Status Page, so a short device setup can end before the first run. After that the script runs every hour while the device is on.

**Test this on one device before you rely on it.** Microsoft documents that a recurring remediation reports to Intune *only if a change occurs*, and at least every 7 days. The line changes at every run (it holds the time it ran), but Microsoft does not say whether a new output counts as a change or only a new result. If only a new result counts, Intune would keep the first line for up to a week, and the statuses would not move. TrackVice shows the time Intune got each line, not the time in it, and a busy device with no new status for 3 hours is shown as *not known* instead of *running*, so an old status is never shown as live.

### The test on one device

Do this once, before you tell a customer to rely on it. It takes about three hours, most of it waiting.

1. Put one test device in a group of its own, and in the setup choose **A group I choose** with that group.
2. On the device, as administrator: `Restart-Service IntuneManagementExtension`. The extension then reads its policies at once instead of within 8 hours.
3. In `C:\ProgramData\Microsoft\IntuneManagementExtension\Logs\HealthScripts.log`, find the remediation's ID and check that it runs, and note the times. Run `Get-TrackViceStatus.ps1` by hand as well, to see the line it writes.
4. In TrackVice, **Devices > Autopilot in Intune**, with a period that includes the device: the row shows *device status N min ago*, which is the time Intune got the line. Or, in Graph Explorer: `GET https://graph.microsoft.com/beta/deviceManagement/deviceHealthScripts/<id>/deviceRunStates?$expand=managedDevice($select=deviceName)` and look at `lastStateUpdateDateTime` and the `t=` in `preRemediationDetectionScriptOutput`.
5. Look again after each of the next two hourly runs that HealthScripts.log shows.

- **Passed:** the time and the `t=` move on with every run, give or take a few minutes. Hourly status works in that tenant.
- **Failed:** HealthScripts.log shows new runs, but Intune keeps the first line. Intune then passes a new line on only when the result changes, or once a week, and Status through Intune is only useful as a weekly summary. Tell the maker of TrackVice what you saw.

**Why not let the script end with exit 1 to force a report?** Microsoft does not document that it helps: "with issues" every hour is no change either. It would also show every device as *with issues* in Intune and in reports, and a remediation script, if one were ever added, would run every hour. TrackVice does not offer it.

### What the script reads, and what it writes

It only reads, under `HKLM`:

- `SOFTWARE\Microsoft\Provisioning\AutopilotSettings`: the state of the three parts of the Enrollment Status Page.
- `SOFTWARE\Microsoft\Windows\Autopilot\EnrollmentStatusTracking`: the apps the Enrollment Status Page waits for, for the device and for the user, and whether provisioning is complete.
- `SOFTWARE\Microsoft\IntuneManagementExtension\Win32Apps` and `...\Policies`: the state and error code of each Win32 app and platform script.

It writes nothing, downloads nothing, starts nothing and always ends with exit code 0, so Intune never reports an issue and never runs a remediation. TrackVice checks the script before it sends it: it must be plain ASCII, have no double quote or backtick, and use none of a list of commands that write, run or fetch something. The same text is used for every customer: it holds no value of a customer at all.

The line holds the IDs of apps and scripts, a state letter and error codes, and nothing else: no names, no user, no serial number. Intune knows which device it came from. An example:

```text
TV1 t=202611282106 v=1 c=SSR h=1 dn=1.0.0.1 d=kn7EoTsNXk-KbCudHk96AgF80070643,HiyKP21bfkqcIX1OX2qLAQS un=0.1.0.0 u=cV8-m0wqjk228Bx6Pl2fBAR on=0.0.0.1 o=1qLoxUsfnEqNPmsPKnxOBgF643 sn=1.0.0.1 s=YF-cXoJxnk2foCs8TV5vcQF1,YF-cToJxnk2foCs8TV5vcAS x=0
```

| Field | Means |
|---|---|
| `TV1` | The format, version 1 |
| `t` | When the script ran, UTC, `yyyyMMddHHmm` |
| `v` | The version of the script |
| `c` | Device preparation, device setup, account setup: `N` not started, `R` running, `S` succeeded, `F` failed, `X` not known |
| `h` | `1` when the Enrollment Status Page says provisioning is complete |
| `dn` `un` `on` `sn` | Counts done.running.waiting.failed of: apps the device setup waits for, apps the account setup waits for, other apps, platform scripts |
| `d` `u` `o` `s` | The items of each: the ID in 22 characters, a state letter (`S` `R` `P` `F`), and for a failed one its error code in hexadecimal |
| `x` | Items counted but left out to stay inside 2048 characters |

Failed items come first, then running, waiting and done, so a long list loses done items first. The counts are always complete. With about 65 items the line is full.

Everything TrackVice reads back is checked: a line that is not exactly this format, is longer than 2048 characters, or has any other character, is not shown. Names of devices and users come from Intune, not from the line.

### What a device could fake

The line is written by the device. Someone with administrator rights on a device can make it report any state for **that device**, as they could with the agent. They cannot change what other devices report, and nothing they write is run or opened by TrackVice.

## Your own web server

The agent uploads over https to a web server the customer runs. TrackVice writes the nginx configuration for it, with two tokens:

| Token | Where it is | What it can do |
|---|---|---|
| Upload token | In the customer code, so on every device | PUT a file in `<folder>/sessions/` or `<folder>/logs/`. Nothing else: it cannot read, list, delete, move or make folders |
| Viewer token | On your PC only, with the customer, encrypted | GET a file and list those two folders. It cannot write |

The links look like a storage link: `https://trackvice.northwind.com/tv-northwind?tvr=1&sig=<token>`. That is on purpose: agents of 2.0 to 2.1.1 upload to them too. They send the summary of the session in a way only Azure keeps, so the list reads their sessions to show them (at most 25 per refresh, then only the ones that changed). Newer agents put the summary beside the session.

TrackVice itself, its updates and diagnostics requests still come from **Hosted storage**: only the sessions and logs go to the customer's server. So Your own web server needs Hosted storage set up on this PC. Hosted storage is coming later for new setups: on a PC without it, **Own web server…** says "Set up Hosted storage first." and cannot go on.

### Set it up

1. **Customers > Manage customers… > Own web server…** (on a PC that has Hosted storage).
2. Enter the customer, the server (its name on the certificate, with `:port` if not 443) and a folder name. **Make** makes the two tokens and the configuration.
3. Either **Copy** or **Save...** the configuration for an nginx you run: put it in `/etc/nginx/conf.d/`, set the paths of the certificate, then `nginx -t` and reload nginx. It needs only modules of the standard nginx packages (dav, autoindex, map, limit_req). Or **Save for Docker...**: see [In Docker, in five commands](#in-docker-in-five-commands). Both hold the two tokens: keep them like a password and delete your copy when they are on the server.
4. **Check** writes one small file with the upload token, reads it with the viewer token, and checks that the upload token cannot read or list and the viewer token cannot write. **Add customer** stays off until every check passes.
5. **Sign in** to the customer's Intune and **Add customer**: the customer code, the platform script **TrackVice agent** and its group, as in Add customer, and the customer is saved with the viewer link. The sign-in must be to the customer's tenant; for a new customer TrackVice shows the tenant's name and ID and asks first. The script holds the customer code: **Copy** it, or **Save the script (holds the code)…** to write it to a file you choose.

### In Docker, in five commands

**Save for Docker...** writes `docker-compose.yml`, `nginx.conf` and an empty `certs` folder. The container is the pinned image `nginxinc/nginx-unprivileged:1.26.2-alpine`, runs as user 101 with a read-only system and no capabilities, and keeps the files in the volume `trackvice-data`. A first short-lived container, with no network and only the right to change owners, gives the new volume to user 101. On a Linux server with Docker and a certificate for the server's name:

```sh
scp -r trackvice/ admin@trackvice.northwind.com:~/          # 1. the folder TrackVice saved, from your PC
cp fullchain.pem privkey.pem ~/trackvice/certs/              # 2. the certificate, on the server
sudo chown 101:101 ~/trackvice/nginx.conf ~/trackvice/certs/*.pem && sudo chmod 600 ~/trackvice/nginx.conf ~/trackvice/certs/*.pem   # 3. only nginx reads them
cd ~/trackvice && docker compose up -d                       # 4. start
docker compose ps                                            # 5. "healthy" after half a minute
```

The image is pinned by its tag. To pin it by its digest too, so the registry cannot change what runs, on the server: `docker pull nginxinc/nginx-unprivileged:1.26.2-alpine`, then `docker inspect --format '{{index .RepoDigests 0}}' nginxinc/nginx-unprivileged:1.26.2-alpine`, and put the `@sha256:...` it prints after the tag in both `image:` lines. The comments in `docker-compose.yml` say the same.

Then press **Check** in TrackVice. To delete files older than 30 days, once a day from cron:

```sh
docker compose -f ~/trackvice/docker-compose.yml exec -T trackvice find /srv/trackvice -type f -mtime +30 -delete
```

The compose file and the nginx configuration were checked with `docker compose config` and with nginx 1.24 using the same paths; the image itself could not be pulled where they were made, so run **Check** before devices get the code. nginx is the server TrackVice supports: other servers need to meet [what the server must do](#what-the-server-must-do) exactly, and are not tested.

### What the server must do

The configuration is tested with nginx 1.24. Any other server will do if it does exactly this:

- `PUT /<folder>/(sessions|logs)/<name>?tvr=1&sig=<upload token>` stores the file (201 or 204), up to 64 MB. `<name>` starts with a letter, digit or `_`, then up to 200 letters, digits, `.`, `-` and `_`.
- `GET /<folder>/(sessions|logs)/<name>?tvr=1&sig=<viewer token>` returns it (200), or 404.
- `GET /<folder>/(sessions|logs)/?tvr=1&sig=<viewer token>` returns the list as nginx writes it with `autoindex_format json`: `[{"name":"...","type":"file","mtime":"Sat, 28 Nov 2026 21:35:51 GMT","size":6}]`. TrackVice takes only a whole, well-formed list.
- The token matches exactly, upper and lower case included. Everything else is 403 (TRACE 405): any other method, any other path, and each token for the other's use. No redirects: TrackVice does not follow them, so the token never goes to another address.
- https only, TLS 1.2 or later, with a certificate the devices trust.
- The token is in the address, so leave it out of the logs. The configuration writes no query string to the access log, and keeps the error log at `emerg`, because nginx writes the whole request line in error lines; a full disk, for one, is logged as `alert` with the token in it. Watch the disk space with your own monitoring instead.

### Test the server yourself

**Check** in TrackVice does the first six lines below. The rest is what an attacker with the upload token, or anyone on the internet, would try. Set `UP`, `RD` (the two tokens, from the configuration) and `B=https://<server>/<folder>`; `c` prints only the status:

```sh
c(){ curl -s -o /dev/null -w '%{http_code}\n' "$@"; }
c -X PUT --data-binary @f.txt "$B/sessions/test.json.gz?tvr=1&sig=$UP"        # 201 or 204
c "$B/sessions/test.json.gz?tvr=1&sig=$RD"                                     # 200
c "$B/sessions/?tvr=1&sig=$RD"                                                 # 200, a JSON list
c "$B/sessions/test.json.gz?tvr=1&sig=$UP"                                     # 403: the upload token cannot read
c "$B/sessions/?tvr=1&sig=$UP"                                                 # 403: nor list
c -X PUT --data-binary @f.txt "$B/sessions/v?tvr=1&sig=$RD"                    # 403: the viewer token cannot write
c "$B/sessions/"                                                               # 403: no token, no list
c -X PUT --data-binary @f.txt "$B/sessions/u?tvr=1&sig=$(echo $UP | tr a-z A-Z)"  # 403: case matters
for m in DELETE MOVE COPY MKCOL PROPFIND PROPPATCH LOCK OPTIONS POST; do c -X $m "$B/sessions/test.json.gz?tvr=1&sig=$UP"; done   # 403 each
c -X TRACE "$B/sessions/test.json.gz?tvr=1&sig=$UP"                            # 405
c -X PUT --data-binary @f.txt "$B/agent/latest.json?tvr=1&sig=$UP"             # 403: only sessions/ and logs/
c -X PUT --data-binary @f.txt "$B/sessions/a%2Fb?tvr=1&sig=$UP"                # 403: no encoded /
c -X PUT --data-binary @f.txt "$B/sessions/%2e%2e/%2e%2e/x?tvr=1&sig=$UP"      # 403: no way out of the folder
c -X PUT --data-binary @f.txt "$B/sessions/.htaccess?tvr=1&sig=$UP"            # 403: no hidden names
c -X PUT --data-binary @f.txt "$B/sessions/$(head -c 300 /dev/zero | tr '\0' a)?tvr=1&sig=$UP"   # 403: name too long
head -c 70000000 /dev/zero > big.bin; c -X PUT --data-binary @big.bin "$B/logs/big.zip?tvr=1&sig=$UP"   # 413
c --tlsv1.1 --tls-max 1.1 "https://<server>/healthz"                           # 000: no TLS 1.1
grep -c "$UP" /var/log/nginx/trackvice*.log                                    # 0 (0 0)
```

All of these give the status shown against nginx 1.24 with the configuration TrackVice writes.

### The test on one Windows device

Before a customer relies on it, once:

1. Set up the customer as above, with **Do not assign** in the Intune part, and assign the platform script **TrackVice agent** to a group with one test device.
2. Reset or enroll the test device with Autopilot. During device setup, on the device (Shift+F10 at the ESP, or later as administrator): `Get-Content "$env:ProgramFiles\TrackVice Agent\agent.log" -Tail 20` should say *First upload done*. An error there names the server, never the token.
3. In TrackVice, **Devices > Devices with the TrackVice agent** with the customer: the device is listed within a minute and follows live while it deploys.
4. On the server, the access log shows `PUT /<folder>/sessions/<id>.json.gz` and `.meta` with 201 or 204, and no `sig=`.
5. **Collect diagnostics** for the device: the bundle arrives under `<folder>/logs/` and opens from TrackVice. Requests go through Hosted storage, as for every customer.
6. Turn the device off for a while: the list says it has not uploaded since then.

### Limits to know

- Like the Azure upload link, the upload token can overwrite any file in the two folders, including another device's session. It cannot read or list them, so it has to guess the name. For Autopilot the name is a random 128-bit ID. For a task sequence it is a hash of the device's hardware ID (SMBIOS UUID or MAC address), so someone with the upload token and that ID could overwrite it. This is the same as with Azure, and TrackVice keeps it so that the session goes on from Windows PE to Windows.
- The token is compared by nginx as a regular expression on the address. That is not a constant-time comparison, but the token is 256 random bits and nginx gives no partial answer, so it cannot be guessed piece by piece.
- Anyone with the upload token can fill the disk up to the space it has. A PUT is at most 32 MB in `sessions/` and 64 MB in `logs/`, but many PUTs add up. Give the files a filesystem of a fixed size: **Disk space > Copy** in the setup gives the commands (a 20 GB file with an ext4 filesystem, mounted with nosuid, nodev and noexec, tested with nginx: when it is full, uploads get 500 and nothing else on the server is touched). For Docker, mount it at `/srv/trackvice-data` and use the `driver_opts` line in `docker-compose.yml`. Delete files older than 30 days (`find <root>/<folder> -type f -mtime +30 -delete` once a day), and watch the free space: the error log keeps no disk errors, because they would carry the token.
- Requests are limited per address: 30 a second with bursts of 200, and 50 connections. A device that installs sends at most two requests (the session and its summary) every 3 to 4 seconds, and two a minute when nothing changes, so that is about 60 devices behind one office address that all install at the same moment; raise `rate=` for more. Refused requests are answered at once and are not counted, and a refused device tries again after 10 to 30 seconds.
- One configuration per server name: two customers on one nginx need two server names (two certificates or one with both names), else nginx keeps only the first and warns about a conflicting server name.
- To stop a token: change the configuration and reload nginx. Devices with the old customer code can then no longer upload; make the customer again and update the script in Intune.
- **IIS** cannot do this without extras: it checks a user name and password, not a token in the address, and the agent sends none. With the URL Rewrite module it may be possible, but it is not tested and not documented here. **Caddy** has no PUT without plugins; it is not supported.


## Other places that were looked at

| Place | Why it is not offered |
|---|---|
| **SharePoint or OneDrive** through Microsoft Graph | A device would need an app secret or certificate. Even with Sites.Selected (or a permission for one list), the smallest permission that can upload to a site is *write*, which can also read, change and delete every file in that site: every device's sessions, from every device. A stolen secret works from anywhere until it is removed. That is far more than the add-only link the agent has today. |
| **Amazon S3, Cloudflare R2, Backblaze B2, Google Cloud Storage** with pre-signed links | A pre-signed upload link names one file and works for 7 days at most. Every device would need a service that hands out new links, and reading the list back needs a key of its own. It also needs an account at a cloud provider, which is what the customer did not have. A customer who wants their own place can use their own web server instead. |
| **Azure Log Analytics, Azure Files, Table storage, Service Bus** | They all need an Azure subscription, so they do not help a customer without one, and Blob storage already does the job there. |
| **E-mail or a Teams workflow** | Fine for an alert, which the agent already sends. Not a place to keep and read sessions. |
| **Storage run by the maker of TrackVice** | Device data of every customer, with user names and device names, would sit with one person. That makes the maker a data processor under GDPR for every customer, with contracts, security and deletion duties, and a target. Not without a company behind it. |
| **Custom compliance, device notes, extension attributes** | Custom compliance scripts run with the compliance check, about every 8 hours. Notes and attributes would need a secret on the device to write them. Remediations are the only one that runs hourly without a secret. |
