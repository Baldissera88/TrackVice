# Releasing TrackVice

How a release is made. Nothing here signs or publishes anything by itself: the keys stay on the author's PC, and `-Publish` is always given by hand.

**The official build is the one `package.sh` makes** on Linux or WSL, with Mono, from the released commit: `TrackVice.exe`, `TrackVice.msi` with that same exe inside, and `SHA256SUMS.txt`. It is built once. Those files are tested, and those files are published: `release.ps1 -Publish` builds nothing and stops when a file does not have the hash in `SHA256SUMS.txt`. The tests are compiled with the same compiler.

The build on GitHub (`.github/workflows/build.yml`) is a check, not a release: it publishes nothing and needs no secret. Its log and summary show the SHA-256 of the `TrackVice.exe` it built. The same commit and the same Mono version give the same exe, so compare that hash with the one in `SHA256SUMS.txt` before you publish. The MSI cannot be compared that way: it holds the time it was made.

`release.ps1` without `-Publish`, which builds with the compiler of Windows and WiX, is the fallback and the way to code sign. Its files are other files: test them again.

## What you need

- Linux or WSL with Mono, wixl and msitools for `package.sh` (on Ubuntu 24.04: `mono-devel wixl msitools`, the versions the build on GitHub uses).
- Windows with .NET Framework 4.5 or later, for `release.ps1`.
- Git and the [GitHub CLI](https://cli.github.com/) (`gh auth login` once).
- For the fallback only: [WiX Toolset 3](https://github.com/wixtoolset/wix3/releases) (3.14). See step 5.
- For signing: `signtool.exe` from the Windows SDK, and a code signing certificate or an Azure Trusted Signing account. See step 5.
- For winget: `winget` and `wingetcreate` (`winget install wingetcreate`).
- For the release key: `openssl.exe`, which comes with Git for Windows (`C:\Program Files\Git\usr\bin\openssl.exe`), and the key itself. See [The release key](#the-release-key).

## Steps

0. **Merge the work branches.** Work for a release is done in branches, often each in its own worktree (`git worktree list`). On a clean `main`, merge them one at a time:

   ```sh
   git merge --no-ff <branch>
   ./build.sh && ./tests/run.sh
   ```

   Build and test after each merge, not only after the last one: two branches that each pass can break together. Branches do not touch `CHANGELOG.md` or the version; the changelog lines of each branch are kept next to it and go into the new section in step 2. When a branch is merged, remove its worktree and the branch (`git worktree remove <folder>`, `git branch -d <branch>`).

1. **Bump the version.** On a clean `main`:

   ```powershell
   .\bump.ps1 1.2.0
   ```

   or `./bump.sh 1.2.0` on Linux. It writes the version to `TrackVice.wxs` with a new product code (the upgrade code stays, so the MSI upgrades the old version), `src/AssemblyInfo.cs` and `tests/Stubs.cs`, sets it in the README badge, `ROADMAP.md`, the bug form (`.github/ISSUE_TEMPLATE/bug_report.yml`) and the live view page version, and adds a dated section to the top of `CHANGELOG.md`. It refuses a version that is not higher than the current one. **Never release two builds with the same version:** Windows Installer can keep the exe that is there.

   The live view page version is `pageVersion` in `live/contract/contract.json`; `PageVersion` in `src/LiveViewContract.cs` is taken from the assembly version, so it follows by itself. `bump.sh` builds `live/TrackVice.live.html` again with `node live/build.mjs` when Node is installed; after `bump.ps1`, or without Node, run that yourself. The page version must be the TrackVice version: `live/build.mjs`, the tests and `release-check.sh` refuse anything else. **Add the version and the SHA-256 of the page of the last release to `Released` in `src/LiveViewPage.cs`**, so Check my setup knows the page customers have now: `git show v<last version>:live/TrackVice.live.html | sha256sum`. `release-check.sh` stops when it is missing, and shows the line to add.

2. **Write the changelog.** Fill in the new section in `CHANGELOG.md` in the same style as the others. It becomes the release notes and the winget release notes. `release.ps1` stops while the section has only the date.

   **Then the front page.** `README.md` has one section "What's new in <version>": change its heading to the new version and write its highlights in five bullets or fewer, with no other version in it. Put the full highlights at the top of the fitting section of [HISTORY.md](HISTORY.md), where those of the earlier versions stay. The front page stays short: the features are in [FEATURES.md](FEATURES.md), the permissions in [REFERENCE.md](REFERENCE.md#permissions), and a new page gets a line on the documentation start page, [docs/README.md](README.md). The tests refuse a README that is 1,200 words or longer, that names another version than the top of the changelog in What's new, or a page in `docs/` that the start page does not link (`tests/V315FrontTests.cs`).

3. **Check.** `./release-check.sh --no-tests` takes a minute and says what is missing. Commit and push:

   ```sh
   git commit -am "TrackVice 1.2.0"
   git push
   ```

4. **Build once, and test those files.** On the pushed commit, on Linux or WSL:

   ```sh
   ./package.sh           # TrackVice.exe, TrackVice.msi and SHA256SUMS.txt
   ./release-check.sh     # the checks, and all tests, which must end with "0 failed"
   ```

   When `SHA256SUMS.txt` is of this version, `release-check.sh` does not build again: it checks that the files have the hashes in it, and leaves them as they are. From here, build nothing more in that folder. Compare the hash of `TrackVice.exe` with the one in the build log of this commit on GitHub. Go through the device checklist below **with these files**: install, upgrade over the previous version with TrackVice running, uninstall, and the parts that changed. When something has to be fixed, start again at step 3.

   **`release-check.sh`** stops at the first problem, before the build and the tests, which take long:

   - the version differs between `src/AssemblyInfo.cs`, `TrackVice.wxs`, `pageVersion` in `live/contract/contract.json`, the built `live/TrackVice.live.html` (and, with Node, `node live/build.mjs --check` fails), or `PageVersion` in `src/LiveViewContract.cs` is a fixed text instead of the assembly version;
   - the top section of `CHANGELOG.md` is not for this version, or has no date line or no items;
   - a picture in `docs/images/` holds a Linux path (`/tmp/`, `/root/`, `/home/`): in its bytes always, and in its text when `tesseract` and ImageMagick are installed (each picture is enlarged three times first, since small text is not read otherwise; `TV_NO_OCR=1` skips this, which takes a few minutes);
   - `README.md` (the badge and **What's new in <version>**), `ROADMAP.md` or the bug form does not name this version;
   - the live view page of the release before this one is not in `Released` in `src/LiveViewPage.cs` (it needs the tag: `git fetch --tags`);
   - `src/ReleaseSignature.cs` has a release key, and `SECURITY.md` still has the placeholder `RELEASE-KEY-FINGERPRINT` or another fingerprint. While no key is set, the placeholder stays and the check passes;
   - `SHA256SUMS.txt` is of this version and a built file has another hash, `TrackVice.exe` is older than what it is built from, or the MSI holds another exe;
   - a tracked file has one of the words that must not be in the repository. The list is in `release-check.sh`, encoded; a third-party notice file may name the one web address the list allows.

   `./release-check.sh --no-tests` runs only the checks.

5. **Only when you code sign, or without Linux: build and sign on Windows.** Skip this step for an official build that is not code signed. Signing changes the files, so it comes before the tests: run this step, then test `out\release\<version>` as in step 4, and publish with `-From` in step 8. Look first at what would happen. `-WhatIf` runs every check and changes nothing:

   ```powershell
   .\release.ps1 -Thumbprint <thumbprint> -WhatIf
   ```

   It stops when the tree has changes, when `TrackVice.wxs`, `src/AssemblyInfo.cs` and the top of `CHANGELOG.md` give different versions, or when the tag `v<version>` already exists. Then run it without `-WhatIf`, with one of:

   | Signing | Parameters |
   |---|---|
   | Certificate in the store, or on a token | `-Thumbprint <thumbprint>` |
   | Certificate in a .pfx file | `-PfxPath <file> -PfxPassword (Read-Host -AsSecureString)` |
   | Azure Trusted Signing | `-TrustedSigningMetadata <metadata.json>` |
   | No signing | nothing |

   With a .pfx file, `signtool.exe` gets the password on its command line, where every process on the PC can read it while it signs. Prefer a certificate in the store or on a token, or Trusted Signing, and never keep a .pfx, a key or a `metadata.json` in the repository folder (`.gitignore` leaves them out, but a copy of the folder would not).

   It signs `TrackVice.exe` first and builds the MSI around the signed exe, then signs the MSI. Every signature uses SHA-256 and an RFC 3161 time stamp (`-TimestampUrl`, by default `http://timestamp.acs.microsoft.com` for Trusted Signing and `http://timestamp.digicert.com` for a certificate; use the server of your CA). After signing, it checks each file with `signtool verify /pa` and `Get-AuthenticodeSignature`, and stops when a signature is not valid or has no time stamp.

   For Trusted Signing, install the client tools (`winget install -e --id Microsoft.Azure.ArtifactSigningClientTools`), sign in with `az login`, and write a `metadata.json`:

   ```json
   {
     "Endpoint": "https://weu.codesigning.azure.net",
     "CodeSigningAccountName": "<account>",
     "CertificateProfileName": "<certificate profile>"
   }
   ```

   The endpoint must be the region of the account. A wrong region gives 403 Forbidden. If the tools are not found, give the path of the x64 `Azure.CodeSigning.Dlib.dll` with `-TrustedSigningDlib`.

   **Which kind of signing.** All three give the same signature to Windows. What differs is how you get it:

   - An **OV or EV certificate** from a CA. The key has to be on a hardware token or in a cloud HSM, so signing is tied to that token or service. Since 2024, an EV certificate no longer gets SmartScreen reputation right away; it gets no head start over OV there.
   - **Azure Trusted Signing** (now also called Artifact Signing). Microsoft validates your identity and holds the key; the certificates last three days and are renewed for you, which is why the time stamp is required. It needs an Azure subscription, and not every country and kind of publisher can be validated yet. Check before relying on it.

   With any of them, SmartScreen still warns on a new file until enough people have run it without problems. The reputation builds over time and follows the publisher, so the warning becomes rarer with each release from the same signer. An unsigned file is judged by its own hash, so every new version starts again from nothing.

6. **The MSI.** `TrackVice.wxs` is plain WiX 3 source, so there are two ways:

   - **`package.sh`**, the official one: wixl, then `patch_msi.sh` for the parts wixl leaves out (long file names, and closing a running TrackVice before an upgrade), then `sums.sh`, which writes `SHA256SUMS.txt`.
   - **WiX Toolset 3 on Windows**, in step 5: `release.ps1` runs `candle.exe -arch x64` and `light.exe` after signing the exe. `.\build.ps1 -Msi` does the same without signing. WiX 3 has been out of community support since February 2025; WiX 4 and later use a different source format and are not used here. With `-MsiPath` it takes an MSI of `package.sh` instead; the exe inside that MSI is then not the signed one.

7. **The text of the release.** Copy `.github/RELEASE_TEMPLATE.md` to a file outside the repository and fill it in: one sentence, **New** in at most five bullets, **Fixed**, **How to update** and **Files**. Give it to the next step with `-NotesHead`. `release.ps1` stops while a placeholder such as `<version>` is left, takes the comments out, and puts the table of files with their SHA-256, the product code and the install and uninstall commands under it. Without `-NotesHead` the text is the changelog section.

   `SHA256SUMS.txt` has one `<hash>  <file>` line, as `sha256sum` writes it, for `TrackVice.msi`, `TrackVice.exe`, `Install-TrackViceAgent.ps1`, `Install-TrackViceAgent-Links.ps1`, `Install-TrackViceAgent-Share.ps1` and `New-TrackViceCustomer.ps1`, and a last line `# TrackVice <version>` (`sha256sum -c` skips it with a warning). `sums.sh` and `release.ps1` both write it so. With `-ReleaseKey`, `release.ps1` also writes `SHA256SUMS.txt.sig`, see [The release key](#the-release-key). Every release must have it: TrackVice installs an update from Settings > Updates or the status bar only when the downloaded MSI or exe has the hash this file gives. A release without it is only offered as a download.

8. **The GitHub release.** In the folder with the files of `package.sh` (on Windows, a checkout of the same commit with `-From` for that folder, such as `\\wsl$\Ubuntu\home\<you>\TrackVice`):

   ```powershell
   .\release.ps1 -Publish -NotesHead C:\Temp\notes.md -WhatIf
   .\release.ps1 -Publish -NotesHead C:\Temp\notes.md
   ```

   Add `-ReleaseKey <file>` once the release key is set, and `-Prerelease` for a pre-release. **It builds nothing.** It stops when a file is missing or has another hash than in `SHA256SUMS.txt`, or is of another version. Then it makes a **draft** release with `TrackVice.exe`, `TrackVice.msi`, `SHA256SUMS.txt` (and `SHA256SUMS.txt.sig`) and the four scripts in `agent/`, downloads them again, compares every hash, and only then makes the release public, with the tag `v<version>` on the pushed commit. When it stops half way, the draft stays and nobody sees it: delete it and start again.

   **By hand**, when `release.ps1` cannot be used: run `./release-check.sh --no-tests`, make a draft release, attach those seven files (eight with `SHA256SUMS.txt.sig`), download them into an empty folder, run `sha256sum -c SHA256SUMS.txt` there, and only then publish the draft. Without `SHA256SUMS.txt`, TrackVice offers the release only as a download.

   Do not mark a normal release as a pre-release: TrackVice asks GitHub for the latest release, which leaves pre-releases out. **A published release is not changed.** Turn on immutable releases in the settings of the repository, so that GitHub does not allow it either, and correct a mistake with a new version.

9. **The agent.** Start the new TrackVice on your PC and run **Update the agents**: **Update…** on the bar, or **Customers > Update the agents…** (in the new layout **More > Update the agents…** on a customer's card; with Hosted storage also **Update the agents** in the status bar). New devices get it from the script at once, and installed agents within 6 hours. The script with the customer code needs no change. See [New TrackVice versions](AGENT.md#new-trackvice-versions) in docs/AGENT.md.

   For setups with links, as in [Maintenance](AGENT.md#maintenance): run **Update the agents**, or upload the new `TrackVice.exe` over the old one and update `$Sha256` in `agent/Install-TrackViceAgent-Links.ps1` in Intune with the hash from the release notes. For the Win32 app route, upload a new .intunewin with the new exe.

10. **winget.** After the release is published, with the same `TrackVice.msi`:

    ```powershell
    .\winget\New-Manifests.ps1 -Validate
    winget settings --enable LocalManifestFiles
    winget install --manifest .\out\winget\manifests\d\DanielBaldissera\TrackVice\<version>
    .\winget\New-Manifests.ps1 -Submit
    ```

    It writes the version, installer and en-US locale manifests (schema 1.12.0) for `DanielBaldissera.TrackVice`, with the MSI's SHA-256 and the product code from `TrackVice.wxs`, and validates them with `winget validate`. Install from the manifest on a test device before submitting. `-Submit` opens a pull request to microsoft/winget-pkgs with `wingetcreate submit`; store a token once with `wingetcreate token --store`, or give `-Token`, which is passed in the `WINGET_CREATE_GITHUB_TOKEN` environment variable and not on the command line. On Linux, `winget/manifests.sh <version> TrackVice.msi <notes file> out/winget` writes the same files. Do not submit pre-releases.

## The release key

`SHA256SUMS.txt` protects an update against a broken download, not against someone who can change the GitHub release: whoever can upload a new `TrackVice.msi` can upload a matching `SHA256SUMS.txt` too. The release key closes that. It is an RSA key that only you hold. `release.ps1 -ReleaseKey` signs `SHA256SUMS.txt` with it and publishes the signature as `SHA256SUMS.txt.sig`, and the public half is built into `TrackVice.exe` (`PublicKeyHex` in `src/ReleaseSignature.cs`). A TrackVice with the key installs an update only when `SHA256SUMS.txt.sig` is a valid signature of `SHA256SUMS.txt` and the list names the version it installs; otherwise it offers the release only as a download. It needs no code signing certificate: it is a plain openssl key.

The same key covers **LogVice and PolicyVice**: a TrackVice with the key uses a download of them only from a release whose `SHA256SUMS.txt` is signed with it and ends with `# LogVice <version>` or `# PolicyVice <version>`. Sign and publish a release of those two before the first TrackVice with the key, or its buttons and the agents' PolicyVice download refuse them. **Security check of this PC** shows the fingerprint of the key in the build.

Until you put your public key in, `PublicKeyHex` holds the placeholder `NOT-CONFIGURED`. The check is then off and updates work exactly as in 2.1.1. There is no "trust the first signed release": a TrackVice either has your key built in or it does not check.

### Make the key (once)

On your own PC, in PowerShell, outside the repository folder (for example on an encrypted USB stick, here `E:`):

```powershell
$openssl = 'C:\Program Files\Git\usr\bin\openssl.exe'
& $openssl genpkey -algorithm RSA -pkeyopt rsa_keygen_bits:3072 -aes-256-cbc -out E:\trackvice-release.key
& $openssl rsa -in E:\trackvice-release.key -noout -modulus
& $openssl rsa -in E:\trackvice-release.key -pubout -out E:\trackvice-release.pub.pem
```

The first command asks for a password: choose a long one and keep it in your password manager. The key file is encrypted with it. The second prints `Modulus=` and 768 hexadecimal characters. The third writes the public key for people who want to check a release by hand.

### Build the key into TrackVice

In `src/ReleaseSignature.cs`, replace

```csharp
public const string PublicKeyHex = Placeholder;
```

with the hexadecimal characters after `Modulus=`:

```csharp
public const string PublicKeyHex = "C3A1...";
```

Build and run the tests. Then run `./release-check.sh --no-tests`: it stops, and shows the fingerprint of the key. In `SECURITY.md`, under "Checking a download":

1. replace the one word `RELEASE-KEY-FINGERPRINT` with the fingerprint, and put the public key, the text of `trackvice-release.pub.pem`, under that line; `release-check.sh` shows both;
2. compare the fingerprint with your own key: `openssl pkey -pubin -in trackvice-release.pub.pem -outform DER | openssl dgst -sha256`.

`release-check.sh` fails while the placeholder is there and a key is set, and when the fingerprint or the public key is not the one in the source. While no key is set it passes. Release that version with the key (below). From then on, every release must be signed with this key.

### Release with the key

```powershell
.\release.ps1 -Publish -ReleaseKey E:\trackvice-release.key -NotesHead C:\Temp\notes.md -WhatIf
.\release.ps1 -Publish -ReleaseKey E:\trackvice-release.key -NotesHead C:\Temp\notes.md
```

`release.ps1` asks for the password once and gives it to openssl in an environment variable of its own process, never on a command line, and removes it at the end. It refuses a key inside the repository folder, a key of less than 3072 or more than 4096 bits, an exponent other than 65537, a key whose modulus is not the one in `src/ReleaseSignature.cs`, and checks the signature with the public half before it publishes. Once `src/ReleaseSignature.cs` holds a key, it refuses to release without `-ReleaseKey`.

Without `-OpenSsl` it uses `openssl.exe` from the PATH or from Git for Windows.

### Keeping the key

- Keep the key file only on two encrypted USB sticks (BitLocker To Go) in two places, and the password in your password manager. Not in the repository, not in OneDrive or another synced folder, not on a build server, not in a GitHub secret: the point is that a stolen GitHub account cannot sign.
- Plug the stick in only to release. The release PC should be one only you use.
- Test the backup once: run the `-modulus` command against the second copy and compare.

### Upgrades, and when something goes wrong

- **From 2.1.x.** Versions without the key do not read `SHA256SUMS.txt.sig`; they update to the first version with the key by the checksum alone, as before. That version and every later one require the signature.
- **A new key (rotation).** Put the new modulus in `src/ReleaseSignature.cs` and sign that release with the old key: devices check it with the key they have, then get the new one with the update. Sign every later release with the new key.
- **The key is lost.** Versions with the key can no longer update themselves. Release a version with a new key; users install it by hand from the release page (or winget), after which updates work again.
- **The key is stolen.** Make a new key, release a version with it signed with the old key at once (so devices move off the old key), say so in the release notes and SECURITY.md, and revoke what you can (GitHub tokens, the release PC).

### What exactly is signed

The signature is RSA PKCS #1 v1.5 with SHA-256 (what .NET Framework 4.5 can check; it has no PSS) over the exact bytes of `SHA256SUMS.txt`, nothing more and nothing less. TrackVice reads the hashes and the version line from those same bytes, as strict UTF-8. The list must have exactly one `# TrackVice <version>` line, and it must name the version the release is tagged with, so a signed list of an older release cannot be published again as a newer one. A version that is older than the one installed is never offered. What the signature cannot stop: someone who controls the GitHub release can hide a newer release (devices then stay on the version they have), but cannot make them install anything you did not sign.

### Checking a release by hand

```sh
openssl dgst -sha256 -verify trackvice-release.pub.pem -signature SHA256SUMS.txt.sig SHA256SUMS.txt
```

It prints `Verified OK`. Then compare the files with `SHA256SUMS.txt` as before.

## Screenshots for the documentation

The pictures in `docs/images/` come from the demos, so they hold no real data. Retake them when the look of a window changes, and for every major version, so the version in the status bar is right.

Each picture is one command. `--page` chooses the window (the names are in the `--page` comments in `src/`, for example `overview`, `getstarted`, `yourstorage`, `addcustomer`, `keyvault`, `vaultsetup`, `names`, `downloads-confirm`, `publish`, `stats`, `compare`, `wall`, `tsagent`, `intunestatus`, `receiver`), `--tab` the step or tab, `--size` the size of the window and `--theme` the theme:

```sh
cd /tmp
xvfb-run -a -s "-screen 0 1600x1000x24" mono /path/to/TrackVice.exe --demo --at 40 --size 1400x900 --theme vice --shot docs/images/trackvice-autopilot.png
xvfb-run -a -s "-screen 0 1600x1000x24" mono /path/to/TrackVice.exe --size 900x700 --theme vice --page yourstorage --tab 0 --shot docs/images/trackvice-your-storage.png
```

The new layout (3.0) has its own pictures. `--layout new` shows the window itself, not a dialog, with made-up data, and `--page` is one of `overview`, `watch`, `devices`, `customers`, `reports`, `settings`. `--range today|24h|3d|7d|30d|90d|12mo`, `--customer <name>`, `--fold` (sidebar folded) and `--offline` (the offline line) change what it shows, and `--select` and `--tab` go to the page. Without `--layout`, or with `--layout classic`, every command above gives the classic picture:

```sh
xvfb-run -a -s "-screen 0 1600x1000x24" mono /path/to/TrackVice.exe --layout new --page overview --size 1320x860 --theme vice --shot docs/images/trackvice-new-overview.png
xvfb-run -a -s "-screen 0 1600x1000x24" mono /path/to/TrackVice.exe --layout new --page overview --fold --range 30d --size 900x700 --theme vice --shot docs/images/trackvice-new-overview-folded.png
xvfb-run -a -s "-screen 0 1600x1000x24" mono /path/to/TrackVice.exe --layout new --page watch --demo autopilot --size 1320x860 --theme vice --shot docs/images/trackvice-new-watch.png
xvfb-run -a -s "-screen 0 1600x1000x24" mono /path/to/TrackVice.exe --layout new --page devices --select failed --range 3d --size 1320x860 --theme vice --shot docs/images/trackvice-new-devices.png
xvfb-run -a -s "-screen 0 1600x1000x24" mono /path/to/TrackVice.exe --layout new --page customers --select Fabrikam --size 1320x860 --theme vice --shot docs/images/trackvice-new-customers.png
xvfb-run -a -s "-screen 0 1600x1000x24" mono /path/to/TrackVice.exe --layout new --page reports --select customers --range 30d --size 1320x860 --theme vice --shot docs/images/trackvice-new-reports.png
xvfb-run -a -s "-screen 0 1600x1000x24" mono /path/to/TrackVice.exe --layout new --page settings --select appearance --size 1320x860 --theme vice --shot docs/images/trackvice-new-settings.png
xvfb-run -a -s "-screen 0 1600x1000x24" mono /path/to/TrackVice.exe --layout new --page overview --offline --size 1320x860 --theme vice --shot docs/images/trackvice-new-offline.png
```

`--rows compact|comfortable`, `--groups open|folded|auto`, `--top fold` and `--details fold` set the row size, the groups, the folded top and the folded details panel of Watch, in both layouts (`--top` and `--details` only in the new one):

```sh
xvfb-run -a -s "-screen 0 1600x1000x24" mono /path/to/TrackVice.exe --layout new --page watch --demo autopilot --rows compact --size 1320x887 --theme vice --shot /tmp/watch.png
xvfb-run -a -s "-screen 0 1600x1000x24" mono /path/to/TrackVice.exe --layout new --page watch --demo autopilot --rows compact --top fold --details fold --size 1320x887 --theme vice --shot /tmp/watch-folded.png
xvfb-run -a -s "-screen 0 1600x1000x24" mono /path/to/TrackVice.exe --demo --at 40 --groups folded --size 1400x900 --theme vice --shot /tmp/watch-groups.png
```

The new-layout window leaves the same dark strip of 27 pixels, so take 1320x887 and crop to 1320x860.

`--demo apps` plays a finished deployment with device and user apps, an app after setup, an Available app and an app that is not on the device. The picture `trackvice-new-watch-apps.png` is `--layout new --page watch --demo apps --rows compact --groups open --top fold --select Intranet`, 1320x887 cropped to 1320x860.

`--remote sccm --pick CONTOSO-LT0530` opens the device of the SCCM demo that is in the middle of a long task sequence (45 steps, nested groups, skipped and switched-off steps), read from status messages: `--layout new --page watch --remote sccm --pick CONTOSO-LT0530 --size 1500x950 --theme vice`. `--at 16.5` moves the demo site that many minutes on (here to the step that installs applications from a variable list), and `--skipped show` makes the skipped steps rows. `--pick CONTOSO-PC117` is a run that failed.

States of 3.1.6: `--select notreached` on `overview` and `customers` (both layouts) is a customer that does not answer; `--select unfinished` on `customers` (new layout) one whose devices have no way to get the agent; `--page getstarted --select intune` a customer read from Intune only; `--remote intune --select signin-error-policy`, `signin-error-tenant`, `signin-error-unknown` and `signin-list-cut` the sign-in of Autopilot in Intune; `--page mobile --select throttled-shared` the note on the shared request limit.

`--select empty` on `overview`, `customers` and `devices` shows a PC with nothing set up, for the empty states. `--select same` on `customers` (both layouts) shows made-up customers that are probably one: a line with **Merge…**, a line with **Open**, and a customer that is read from Intune only with **Add the agent**. `--page merge-customers` is the window behind Merge… (`--select collide`: two that stay two; `--select signout`: both keep an Intune sign-in, and the window says which one is signed out; `--select ask`: the question of Add without the guide), `--page setup-check --select same` the line in Check my setup. In `--page setup-wizard`, `--select sametenant` and `share-same` show the question "This is Northwind's tenant." on the Customer step, `suggested` and `intune-suggested` the name the window fills in by itself, `add-agent` the window as **Add the agent** opens it, and `where-plain` the first page on a PC without Hosted storage (no Advanced row). A step of Set up a customer that is longer than the window makes the window higher, so take its pictures on a screen that is high enough (`-screen 0 1600x1400x24`) or they are cut as on a small screen. `--update` sets the version card on Overview, in both layouts: `uptodate` (the default, checked at 08:41), `available`, `noinstall` (available, installs managed by the organization), `checking`, `failed`, `off` or `managed`. A picture never asks GitHub. `--demo office` plays a clean Autopilot deployment where Intune's Microsoft 365 Apps app installs Office, for the picture of a finished device; `--select "Microsoft 365"` selects the Office item.

Take the classic pictures too, once without `--layout` and once with `--layout classic`, and compare them with the pictures from the version before: only the Try the new UI button on Overview and the Appearance subject in Settings may differ. Take the new ones in light, dark and vice, at 1320x860 and 900x700, and once with `--scale 125`.

Look at every picture before you keep it. Leave out `--demo` for dialogs, so that no tooltip of the main window shows in the picture.

With `--demo` or `--shot`, TrackVice shows every local path as a made-up Windows path: its own exe as `C:\Program Files\TrackVice\TrackVice.exe`, `%LOCALAPPDATA%` as `C:\Users\ada\AppData\Local`, the temp folder, Documents and the others alike (`src/ShownPath.cs`). Pages like Update the agents, Settings > Downloads and Remove everything show them. Still, copy the exe to a short path first, so a path that is missed is easy to see, and check the pictures with `release-check.sh`:

```sh
mkdir -p /tmp/tvs && cp TrackVice.exe /tmp/tvs/TrackVice.exe
```

To retake a picture with the same size: on Linux the window leaves a dark strip of 27 pixels along the bottom. Take it 27 pixels higher than the picture, crop the strip off and reduce it to 256 colors in one step, for example for the 800x573 `trackvice-publish.png`:

```sh
xvfb-run -a -s "-screen 0 1600x1100x24" mono /tmp/tvs/TrackVice.exe --size 800x600 --theme vice --page publish --shot /tmp/publish.png
convert /tmp/publish.png -crop 800x573+0+0 +repage -dither None -colors 256 PNG8:docs/images/trackvice-publish.png
```

A settings page that scrolls to its row shows a little more of the row above when the window is higher, so compare the new picture with the old one, not only its size (`identify` shows the size and the number of colors).

## Before a release: device checklist

Go through [TESTING.md](TESTING.md) on real devices for the parts the release changes, and at least:

- [ ] The files on the test device are the ones to be published: `Get-FileHash` gives the hashes in `SHA256SUMS.txt`.
- [ ] The idle device test (1) on Windows 10 and Windows 11.
- [ ] The parts the changelog mentions, with their test from TESTING.md.
- [ ] The agent (9): install with the new hash, an upload, the device in the list, removal after its time.
- [ ] The MSI: a clean install, an upgrade over the previous release with TrackVice open, an uninstall.
- [ ] The update from the previous release, once published: Settings > Updates > Check now, then Install, with the MSI install and with a copy in a folder. TrackVice opens again in the new version and offers Update the agents.
- [ ] What's new in `README.md` names this version, and `docs/HISTORY.md` has the highlights.
- [ ] The live view page of the last release is in `Released` in `src/LiveViewPage.cs`.
- [ ] `SECURITY.md`: `RELEASE-KEY-FINGERPRINT` is there while no release key is set, and is replaced by the fingerprint and the public key when one is.
- [ ] The hash of `TrackVice.exe` is the one in the build log of this commit on GitHub.
- [ ] When the release is code signed: the exe and MSI show the publisher in the file properties and the UAC prompt.
- [ ] The pictures in `docs/images/` show this version, see Screenshots for the documentation.
- [ ] For a release that changes TrackVice Live or its storage: the Azurite tests (`TV_AZURITE`, see `tests/LiveViewAzuriteTests.cs`) and the check against a real Azure storage account, which is kept outside the repository because it needs a subscription and signs in. Azure answers some things differently from Azurite, such as 403 `AuthenticationFailed` for stopped and expired links alike (see [What Azure answers](LIVE.md#what-azure-answers)).
- [ ] `./release-check.sh` passes on the commit that is released.
- [ ] Anything that failed is in the changelog or fixed before the release.
