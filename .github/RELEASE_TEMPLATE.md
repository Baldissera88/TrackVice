<!--
The fixed form of the text of a TrackVice release. Copy it to a file outside the repository, fill it in, and give it to
release.ps1 -Publish with -NotesHead. The table with the hashes is put under it by the script.
Keep the headings and their order. Plain words, short sentences. No customer names: use Contoso, Northwind or Fabrikam.
Leave out "Fixed" when nothing was fixed. The full list of changes stays in CHANGELOG.md.
-->

TrackVice <version> <one sentence that says what this version is for>.

## New

<!-- At most five bullets. Start each with what the reader sees, in bold. -->

- **<What>.** <One sentence.>
- **<What>.** <One sentence.>

## Fixed

- <What was wrong, and what happens now.>

## How to update

- **TrackVice on your PC.** The card at the top of Overview says when the new version is ready: choose **Update**. Or download `TrackVice.msi` below and install it over the old version.
- **The agents at your customers.** <Either "This version needs no agent update." or the two lines below.>
  - Intune / Autopilot: on the Customers page, choose **More > Update the agents…** on the customer's card (classic layout: **Customers > Update the agents…**).
  - SCCM task sequences: choose **More > Agent in a task sequence… > Update the package** on the customer's card.

## Files

| File | What it is |
|---|---|
| `TrackVice.msi` | Installs TrackVice, and upgrades an older version |
| `TrackVice.exe` | TrackVice without an install: runs from a folder, a USB stick or a share |
| `SHA256SUMS.txt` | The SHA-256 hash of every file here, to check a download |
| `SHA256SUMS.txt.sig` | The signature of that list with the author's release key. Take this line out while no release key is set |
| `Install-TrackViceAgent.ps1` | The platform script that installs the agent with a customer code. Set up a customer makes it for you |
| `Install-TrackViceAgent-Share.ps1` | The same for a file share |
| `Install-TrackViceAgent-Links.ps1` | For existing setups with links |
| `New-TrackViceCustomer.ps1` | Makes the storage and links for a setup with links, from PowerShell |

The files are not code signed yet, so SmartScreen warns on the first start. How to check a download: [SECURITY.md](https://github.com/Baldissera88/TrackVice/blob/main/SECURITY.md#checking-a-download). Every change is in [CHANGELOG.md](https://github.com/Baldissera88/TrackVice/blob/main/CHANGELOG.md).
