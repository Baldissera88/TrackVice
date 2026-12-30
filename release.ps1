<#
.SYNOPSIS
    Prepares a TrackVice release (build, sign, hash), or with -Publish puts files that are already built and tested on GitHub.

.DESCRIPTION
    Run it on Windows from a clean checkout of the commit to release, after bump.ps1 and the changelog.

    It stops when the working tree has changes, when TrackVice.wxs, src/AssemblyInfo.cs and the top of
    CHANGELOG.md give different versions, or when the tag v<version> already exists.

    With -Publish it never builds and never signs a file: the files that were tested are the files that are
    published. It takes TrackVice.exe, TrackVice.msi, SHA256SUMS.txt and the agent scripts from the folder -From
    (by default this folder, where package.sh writes them), and stops when a file is missing, when a hash is not the
    one in SHA256SUMS.txt, when SHA256SUMS.txt names another version, or when the exe or the MSI is of another
    version. It makes a draft release, downloads its files again, compares them with SHA256SUMS.txt, and only then
    makes the release public.

    Without -Publish it builds TrackVice.exe with build.ps1, signs it, builds TrackVice.msi with WiX Toolset 3 around
    the signed exe (or takes an MSI built with package.sh, see -MsiPath), signs the MSI and checks both signatures.
    It puts the files, SHA256SUMS.txt and release-notes.md in out\release\<version>. Test those files, then publish
    them with -Publish -From out\release\<version>. SHA256SUMS.txt has a "<hash>  <file>" line for TrackVice.msi,
    TrackVice.exe and the scripts in agent/, and the version as its last line. TrackVice checks an update against it.

    Signing is optional. Give a certificate with -Thumbprint or -PfxPath, or Azure Trusted Signing
    with -TrustedSigningMetadata. Without any of them the files are not signed.

    The release key is separate from that: with -ReleaseKey, SHA256SUMS.txt is signed with openssl and
    SHA256SUMS.txt.sig is published next to it. Once src/ReleaseSignature.cs holds the public release key,
    -ReleaseKey is required, because every TrackVice built with that key refuses an update without it.
    See "The release key" in docs/RELEASE.md.

    -WhatIf runs the checks and says what would be done, and changes nothing.

.PARAMETER Thumbprint
    Sign with this certificate from the CurrentUser\My or LocalMachine\My store.

.PARAMETER PfxPath
    Sign with the certificate in this .pfx file.

.PARAMETER PfxPassword
    The password of the .pfx file. When it is left out, the file must have no password.
    signtool.exe takes the password on its command line, where every process on this PC can read it while
    it signs. Prefer -Thumbprint or -TrustedSigningMetadata, and sign with a .pfx file only on a PC nobody else uses.

.PARAMETER TrustedSigningMetadata
    Sign with Azure Trusted Signing. The path of the metadata.json with Endpoint, CodeSigningAccountName
    and CertificateProfileName. Sign in with Azure CLI (az login) first.

.PARAMETER TrustedSigningDlib
    The path of Azure.CodeSigning.Dlib.dll (x64). When it is left out, the folder of the Trusted Signing
    client tools is searched.

.PARAMETER TimestampUrl
    The RFC 3161 time stamp server. The default is http://timestamp.acs.microsoft.com with Trusted Signing
    and http://timestamp.digicert.com with a certificate. Use the server of the CA that issued the certificate.

.PARAMETER MsiPath
    Take this TrackVice.msi instead of building one with WiX, for example one built with package.sh on
    Linux or WSL. Its version and product code must match TrackVice.wxs.

.PARAMETER ReleaseKey
    The private release key, a PEM file made with openssl as docs/RELEASE.md describes. Its password is asked
    once and given to openssl in an environment variable of this process only, never on a command line.

.PARAMETER OpenSsl
    The path of openssl.exe. When it is left out, openssl on the PATH is used, then the one of Git for Windows.

.PARAMETER Publish
    Create the GitHub release v<version> with gh, with TrackVice.exe, TrackVice.msi, SHA256SUMS.txt and
    the scripts in agent/, from the folder -From. Nothing is built. The commit must be pushed first.

.PARAMETER From
    With -Publish, the folder with the files to publish: the ones package.sh made (by default this folder), or
    out\release\<version> for files this script prepared.

.PARAMETER NotesHead
    With -Publish, a filled-in copy of .github/RELEASE_TEMPLATE.md. It becomes the text of the release, with the table
    of hashes under it. Without it the text is the top CHANGELOG.md entry. The script stops while a placeholder such as
    <version> is left in it.

.PARAMETER Prerelease
    With -Publish, mark the release as a pre-release.

.EXAMPLE
    .\release.ps1 -WhatIf

.EXAMPLE
    .\release.ps1 -Publish -NotesHead C:\Temp\notes.md

.EXAMPLE
    .\release.ps1 -Thumbprint 0123456789ABCDEF0123456789ABCDEF01234567
    .\release.ps1 -Publish -From .\out\release\1.2.0
#>
[CmdletBinding(SupportsShouldProcess = $true, DefaultParameterSetName = 'Unsigned')]
param(
    [Parameter(Mandatory = $true, ParameterSetName = 'Thumbprint')]
    [string]$Thumbprint,

    [Parameter(Mandatory = $true, ParameterSetName = 'Pfx')]
    [string]$PfxPath,

    [Parameter(ParameterSetName = 'Pfx')]
    [securestring]$PfxPassword,

    [Parameter(Mandatory = $true, ParameterSetName = 'TrustedSigning')]
    [string]$TrustedSigningMetadata,

    [Parameter(ParameterSetName = 'TrustedSigning')]
    [string]$TrustedSigningDlib,

    [string]$TimestampUrl,

    [string]$MsiPath,

    [string]$ReleaseKey,

    [string]$OpenSsl,

    [switch]$Publish,

    [string]$From,

    [string]$NotesHead,

    [switch]$Prerelease
)

$ErrorActionPreference = 'Stop'
Set-Location -Path $PSScriptRoot

# The password of the release key is in the environment of this PowerShell while the script runs, and taken out again
# however it ends.
trap {
    Remove-Item -Path Env:\TV_RELEASE_KEY_PASS -ErrorAction SilentlyContinue
    break
}

$repoUrl = 'https://github.com/Baldissera88/TrackVice'
$script:signMode = $PSCmdlet.ParameterSetName
$script:signTool = $null

function Get-VersionInfo {
    $wxs = [xml](Get-Content -Path TrackVice.wxs -Raw)
    $assembly = Get-Content -Path src\AssemblyInfo.cs -Raw
    $changelog = Get-Content -Path CHANGELOG.md

    $info = [ordered]@{
        Wxs         = [string]$wxs.Wix.Product.Version
        ProductCode = '{' + ([string]$wxs.Wix.Product.Id).ToUpperInvariant() + '}'
        Assembly    = $null
        Changelog   = $null
        Notes       = @()
    }
    if ($assembly -match 'AssemblyInformationalVersion\("([^"]+)"\)') {
        $info.Assembly = $Matches[1]
    }

    # The top entry runs from the first "## TrackVice <version>" line to the next "## " line.
    $inEntry = $false
    foreach ($line in $changelog) {
        if ($line -match '^## ') {
            if ($inEntry) {
                break
            }
            if ($line -match '^## TrackVice (\S+)\s*$') {
                $info.Changelog = $Matches[1]
            }
            $inEntry = $true
            continue
        }
        if ($inEntry) {
            $info.Notes += $line.TrimEnd()
        }
    }
    $text = ($info.Notes -join "`n").Trim()
    $info.Notes = $text
    return $info
}

function Find-SignTool {
    $command = Get-Command -Name signtool.exe -ErrorAction SilentlyContinue
    if ($command) {
        return $command.Source
    }
    $kits = "${env:ProgramFiles(x86)}\Windows Kits\10\bin"
    $found = Get-ChildItem -Path $kits -Filter signtool.exe -Recurse -ErrorAction SilentlyContinue |
        Where-Object { $_.Directory.Name -eq 'x64' } |
        Sort-Object -Property { $_.Directory.Parent.Name -as [version] } -Descending |
        Select-Object -First 1
    if (-not $found) {
        throw 'signtool.exe was not found. Install the Windows SDK signing tools, or put signtool.exe on the PATH.'
    }
    return $found.FullName
}

function Find-TrustedSigningDlib {
    $folders = @(
        (Join-Path -Path $env:LOCALAPPDATA -ChildPath 'Microsoft\MicrosoftArtifactSigningClientTools'),
        (Join-Path -Path $env:LOCALAPPDATA -ChildPath 'Microsoft\MicrosoftTrustedSigningClientTools')
    )
    foreach ($folder in $folders) {
        $found = Get-ChildItem -Path $folder -Filter Azure.CodeSigning.Dlib.dll -Recurse -ErrorAction SilentlyContinue |
            Where-Object { $_.Directory.Name -ne 'x86' } |
            Select-Object -First 1
        if ($found) {
            return $found.FullName
        }
    }
    throw 'Azure.CodeSigning.Dlib.dll was not found. Install the client tools (winget install -e --id Microsoft.Azure.ArtifactSigningClientTools) or give -TrustedSigningDlib.'
}

function Find-WixBin {
    $candle = Get-Command -Name candle.exe -ErrorAction SilentlyContinue
    if ($candle) {
        return (Split-Path -Path $candle.Source)
    }
    $found = Get-ChildItem -Path "${env:ProgramFiles(x86)}\WiX Toolset v3*\bin\candle.exe" -ErrorAction SilentlyContinue |
        Sort-Object -Property FullName -Descending |
        Select-Object -First 1
    if ($found) {
        return $found.DirectoryName
    }
    return $null
}

function Get-MsiProperty {
    param(
        [string]$Path,
        [string]$Name
    )
    $installer = New-Object -ComObject WindowsInstaller.Installer
    $database = $installer.GetType().InvokeMember('OpenDatabase', 'InvokeMethod', $null, $installer, @($Path, 0))
    $view = $database.GetType().InvokeMember('OpenView', 'InvokeMethod', $null, $database, @("SELECT Value FROM Property WHERE Property = '$Name'"))
    [void]$view.GetType().InvokeMember('Execute', 'InvokeMethod', $null, $view, $null)
    $record = $view.GetType().InvokeMember('Fetch', 'InvokeMethod', $null, $view, $null)
    $value = $null
    if ($record) {
        $value = $record.GetType().InvokeMember('StringData', 'GetProperty', $null, $record, 1)
    }
    [void]$view.GetType().InvokeMember('Close', 'InvokeMethod', $null, $view, $null)

    # The database stays open, and the file locked, until the COM objects are released.
    foreach ($object in @($record, $view, $database, $installer)) {
        if ($object) {
            [void][System.Runtime.InteropServices.Marshal]::ReleaseComObject($object)
        }
    }
    [System.GC]::Collect()
    [System.GC]::WaitForPendingFinalizers()
    return $value
}

function Invoke-Sign {
    param(
        [string]$Path
    )
    $signArgs = @('sign', '/fd', 'SHA256', '/tr', $script:timestamp, '/td', 'SHA256', '/d', 'TrackVice', '/du', $repoUrl)
    switch ($script:signMode) {
        'Thumbprint' {
            $signArgs += @('/sha1', $Thumbprint)
        }
        'Pfx' {
            $signArgs += @('/f', $PfxPath)
            if ($PfxPassword) {
                $signArgs += @('/p', (New-Object System.Net.NetworkCredential -ArgumentList '', $PfxPassword).Password)
            }
        }
        'TrustedSigning' {
            $signArgs += @('/dlib', $script:dlib, '/dmdf', $TrustedSigningMetadata)
        }
    }
    $signArgs += $Path
    & $script:signTool @signArgs
    if ($LASTEXITCODE -ne 0) {
        throw "signtool.exe could not sign $Path (exit code $LASTEXITCODE)."
    }

    & $script:signTool verify /pa $Path
    if ($LASTEXITCODE -ne 0) {
        throw "The signature of $Path did not verify (exit code $LASTEXITCODE)."
    }
    $signature = Get-AuthenticodeSignature -FilePath $Path
    if ($signature.Status -ne 'Valid') {
        throw "The signature of $Path is $($signature.Status): $($signature.StatusMessage)"
    }
    if (-not $signature.TimeStamperCertificate) {
        throw "The signature of $Path has no time stamp."
    }
    Write-Output "Signed $Path by $($signature.SignerCertificate.Subject)"
}

# The hashes in a SHA256SUMS.txt, by file name. Stops when a line is not one sha256sum writes, or when the list is not
# of this version: TrackVice takes a signed list only for the version it names.
function Read-Sums {
    param(
        [string]$Path,
        [string]$Version
    )
    $list = @{}
    $versionLines = @()
    foreach ($raw in [System.IO.File]::ReadAllText($Path).Split("`n")) {
        $line = $raw.TrimEnd("`r")
        if (-not $line) {
            continue
        }
        if ($line.StartsWith('#')) {
            $versionLines += $line
            continue
        }
        if ($line -notmatch '^([0-9A-Fa-f]{64}) [ *]([A-Za-z0-9._-]+)$') {
            throw "$Path has a line that is not a hash and a file name: $line"
        }
        if ($list.ContainsKey($Matches[2])) {
            throw "$Path names $($Matches[2]) twice."
        }
        $list[$Matches[2]] = $Matches[1].ToLowerInvariant()
    }
    if ($versionLines.Count -ne 1 -or $versionLines[0] -ne "# TrackVice $Version") {
        throw "$Path is not the list of version $Version. Its last line must be: # TrackVice $Version. Run package.sh again."
    }
    return $list
}

# Stops unless every file has the hash the list gives it, and the list has no other file.
function Assert-Hashes {
    param(
        [hashtable]$List,
        [hashtable]$Paths,
        [string]$Where
    )
    foreach ($name in $Paths.Keys) {
        if (-not $List.ContainsKey($name)) {
            throw "SHA256SUMS.txt does not name $name."
        }
        if (-not (Test-Path -Path $Paths[$name] -PathType Leaf)) {
            throw "$name was not found in $Where."
        }
        $hash = (Get-FileHash -Path $Paths[$name] -Algorithm SHA256).Hash.ToLowerInvariant()
        if ($hash -ne $List[$name]) {
            throw "$name in $Where is not the file in SHA256SUMS.txt. Expected $($List[$name]), found $hash. Nothing else is done: build and test again."
        }
    }
    foreach ($name in $List.Keys) {
        if (-not $Paths.ContainsKey($name)) {
            throw "SHA256SUMS.txt names $name, which is not a file of a release."
        }
    }
}

# The public release key built into this version, or $null while src/ReleaseSignature.cs holds the placeholder.
function Get-EmbeddedReleaseKey {
    $source = Get-Content -Path src\ReleaseSignature.cs -Raw
    if ($source -notmatch 'public const string PublicKeyHex = ([^;]+);') {
        throw 'src/ReleaseSignature.cs has no PublicKeyHex.'
    }
    $value = $Matches[1].Trim()
    if ($value -eq 'Placeholder') {
        return $null
    }
    if ($value -notmatch '^"(?:Modulus=)?([0-9A-Fa-f]+)"$') {
        throw "PublicKeyHex in src/ReleaseSignature.cs is not the placeholder and not a modulus in hexadecimal: $value"
    }
    return $Matches[1].TrimStart('0').ToUpperInvariant()
}

function Find-OpenSsl {
    if ($OpenSsl) {
        if (-not (Test-Path -Path $OpenSsl -PathType Leaf)) {
            throw "$OpenSsl was not found."
        }
        return (Resolve-Path -Path $OpenSsl).Path
    }
    $command = Get-Command -Name openssl.exe -ErrorAction SilentlyContinue
    if ($command) {
        return $command.Source
    }
    foreach ($root in @($env:ProgramFiles, ${env:ProgramFiles(x86)})) {
        if (-not $root) {
            continue
        }
        $candidate = Join-Path -Path $root -ChildPath 'Git\usr\bin\openssl.exe'
        if (Test-Path -Path $candidate -PathType Leaf) {
            return $candidate
        }
    }
    throw 'openssl.exe was not found. Install Git for Windows, or give its path with -OpenSsl.'
}

# Runs openssl with the password of the release key in TV_RELEASE_KEY_PASS, which only this process and its
# children can read. Returns the output lines.
function Invoke-OpenSsl {
    param([string[]]$Arguments)
    $ErrorActionPreference = 'Continue'
    $output = & $script:openssl @Arguments 2>&1
    $code = $LASTEXITCODE
    $ErrorActionPreference = 'Stop'
    if ($code -ne 0) {
        throw ("openssl {0} failed with exit code {1}: {2}" -f $Arguments[0], $code, (($output | ForEach-Object { "$_" }) -join ' '))
    }
    return $output
}

# Checks. These change nothing, so they also run with -WhatIf.

if ($Publish -and ($PSCmdlet.ParameterSetName -ne 'Unsigned' -or $MsiPath)) {
    throw '-Publish takes files that are built, signed and tested already. Prepare them first without -Publish, test them, then run -Publish -From out\release\<version>.'
}
if (-not $Publish -and ($From -or $NotesHead)) {
    throw '-From and -NotesHead are used with -Publish.'
}
$headText = $null
if ($NotesHead) {
    $headText = [System.IO.File]::ReadAllText((Resolve-Path -Path $NotesHead).Path)
    $headText = [regex]::Replace($headText, '(?s)<!--.*?-->', '').Trim()
    # <version> and <What was wrong ...> are placeholders; a few HTML tags may stay.
    if ($headText -match '<(?!/?(?:img|br|a|b|p|kbd|details|summary)\b)[A-Za-z][^>`]*>') {
        throw "$NotesHead still has a placeholder: $($Matches[0])"
    }
}

$git = Get-Command -Name git -ErrorAction SilentlyContinue
if (-not $git) {
    throw 'git.exe was not found.'
}
$changes = @(git status --porcelain)
if ($LASTEXITCODE -ne 0) {
    throw 'git status failed. Run this script in the TrackVice repository.'
}
if ($changes.Count -gt 0) {
    throw ("The working tree has changes. Commit or remove them first:`n" + ($changes -join "`n"))
}

$info = Get-VersionInfo
$version = $info.Wxs
if (-not $version -or $info.Assembly -ne $version -or $info.Changelog -ne $version) {
    throw ("The versions do not agree. TrackVice.wxs: {0}, src/AssemblyInfo.cs: {1}, top of CHANGELOG.md: {2}. Run bump.ps1." -f $info.Wxs, $info.Assembly, $info.Changelog)
}
# bump.ps1 writes only the date line, so an entry with nothing else in it is still empty.
if (-not ($info.Notes -replace '(?m)^\d{1,2} [A-Za-z]+ \d{4}\.[ \t]*$', '').Trim()) {
    throw "The CHANGELOG.md entry for $version is empty. Write it first."
}
$tag = 'v' + $version

$localTag = @(git tag --list $tag)
if ($localTag.Count -gt 0) {
    throw "The tag $tag already exists in this repository."
}
$remoteTag = @(git ls-remote --tags origin "refs/tags/$tag")
if ($LASTEXITCODE -ne 0) {
    if ($Publish) {
        throw 'Could not reach origin to check its tags.'
    }
    Write-Warning 'Could not reach origin to check its tags.'
}
elseif ($remoteTag.Count -gt 0) {
    throw "The tag $tag already exists on origin."
}

$commit = (git rev-parse HEAD).Trim()

# The release key. A version with the public key built in refuses every update that is not signed with it, so such a
# version cannot be released without the key, and the key must be the one built in.
$embeddedKey = Get-EmbeddedReleaseKey
$script:openssl = $null
if ($embeddedKey -and -not $ReleaseKey) {
    throw 'src/ReleaseSignature.cs holds the public release key, so the release must be signed with it. Give the private key with -ReleaseKey.'
}
if ($ReleaseKey) {
    if (-not (Test-Path -Path $ReleaseKey -PathType Leaf)) {
        throw "$ReleaseKey was not found."
    }
    $ReleaseKey = (Resolve-Path -Path $ReleaseKey).Path
    $repoRoot = $PSScriptRoot.TrimEnd('\') + '\'
    if ($ReleaseKey.StartsWith($repoRoot, [StringComparison]::OrdinalIgnoreCase)) {
        throw 'The release key is inside the repository folder. Keep it outside, as docs/RELEASE.md describes.'
    }
    $script:openssl = Find-OpenSsl
    $password = Read-Host -Prompt 'Password of the release key' -AsSecureString
    $bstr = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($password)
    try {
        $env:TV_RELEASE_KEY_PASS = [Runtime.InteropServices.Marshal]::PtrToStringBSTR($bstr)
    }
    finally {
        [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($bstr)
    }
    $modulusLine = @(Invoke-OpenSsl -Arguments @('rsa', '-in', $ReleaseKey, '-passin', 'env:TV_RELEASE_KEY_PASS', '-noout', '-modulus')) | Where-Object { "$_" -like 'Modulus=*' } | Select-Object -First 1
    if (-not $modulusLine) {
        throw "openssl gave no modulus for $ReleaseKey."
    }
    $keyModulus = ("$modulusLine".Substring('Modulus='.Length)).Trim().TrimStart('0').ToUpperInvariant()
    # TrackVice takes 3072 to 4096 bits and the exponent 65537 only (src/ReleaseSignature.cs). Only the public part is printed.
    $publicText = @(Invoke-OpenSsl -Arguments @('pkey', '-in', $ReleaseKey, '-passin', 'env:TV_RELEASE_KEY_PASS', '-text_pub', '-noout')) | ForEach-Object { "$_" }
    if (-not ($publicText -match '^\s*Exponent: 65537 ')) {
        throw 'The release key does not have the exponent 65537, which TrackVice expects. Make the key as docs/RELEASE.md describes.'
    }
    $keyBits = $keyModulus.Length * 4
    if ($keyBits -lt 3072 -or $keyBits -gt 4096) {
        throw "The release key has about $keyBits bits. TrackVice takes 3072 to 4096."
    }
    if ($embeddedKey -and $keyModulus -ne $embeddedKey) {
        throw 'The release key is not the one in src/ReleaseSignature.cs. Every TrackVice of this version would refuse the updates it signs.'
    }
    if (-not $embeddedKey) {
        Write-Warning 'src/ReleaseSignature.cs still holds the placeholder. The release is signed, but this version does not check signatures. Put the public key in first (docs/RELEASE.md, The release key).'
    }
}

if ($PSCmdlet.ParameterSetName -ne 'Unsigned') {
    $script:signTool = Find-SignTool
    switch ($PSCmdlet.ParameterSetName) {
        'Thumbprint' {
            $certificate = @(Get-ChildItem -Path Cert:\CurrentUser\My, Cert:\LocalMachine\My |
                Where-Object { $_.Thumbprint -eq $Thumbprint.Replace(' ', '').ToUpperInvariant() })
            if ($certificate.Count -eq 0) {
                throw "No certificate with thumbprint $Thumbprint is in CurrentUser\My or LocalMachine\My."
            }
        }
        'Pfx' {
            if (-not (Test-Path -Path $PfxPath -PathType Leaf)) {
                throw "$PfxPath was not found."
            }
            $PfxPath = (Resolve-Path -Path $PfxPath).Path
        }
        'TrustedSigning' {
            if (-not (Test-Path -Path $TrustedSigningMetadata -PathType Leaf)) {
                throw "$TrustedSigningMetadata was not found."
            }
            $TrustedSigningMetadata = (Resolve-Path -Path $TrustedSigningMetadata).Path
            if ($TrustedSigningDlib) {
                if (-not (Test-Path -Path $TrustedSigningDlib -PathType Leaf)) {
                    throw "$TrustedSigningDlib was not found."
                }
                $script:dlib = (Resolve-Path -Path $TrustedSigningDlib).Path
            }
            else {
                $script:dlib = Find-TrustedSigningDlib
            }
        }
    }
    if ($TimestampUrl) {
        $script:timestamp = $TimestampUrl
    }
    elseif ($PSCmdlet.ParameterSetName -eq 'TrustedSigning') {
        $script:timestamp = 'http://timestamp.acs.microsoft.com'
    }
    else {
        $script:timestamp = 'http://timestamp.digicert.com'
    }
}
elseif (-not $Publish) {
    Write-Warning 'No signing was asked for. The files will not be signed.'
}

$wixBin = $null
if ($Publish) {
    # Nothing is built, so WiX is not needed.
}
elseif ($MsiPath) {
    if (-not (Test-Path -Path $MsiPath -PathType Leaf)) {
        throw "$MsiPath was not found."
    }
    $MsiPath = (Resolve-Path -Path $MsiPath).Path
    $msiVersion = Get-MsiProperty -Path $MsiPath -Name ProductVersion
    $msiCode = Get-MsiProperty -Path $MsiPath -Name ProductCode
    if ($msiVersion -ne $version -or $msiCode -ne $info.ProductCode) {
        throw "$MsiPath has version $msiVersion and product code $msiCode. TrackVice.wxs has $version and $($info.ProductCode). Build it again from this commit."
    }
}
else {
    $wixBin = Find-WixBin
    if (-not $wixBin) {
        throw 'WiX Toolset 3 was not found. Install it, or build the MSI with package.sh on Linux or WSL and give it with -MsiPath.'
    }
}

if ($Publish) {
    if (-not (Get-Command -Name gh -ErrorAction SilentlyContinue)) {
        throw 'gh.exe (GitHub CLI) was not found.'
    }
    # Windows PowerShell 5.1 turns redirected stderr of a native command into an error, which would stop here.
    $ErrorActionPreference = 'Continue'
    gh auth status 2>&1 | Out-Null
    $signedIn = $LASTEXITCODE -eq 0
    $ErrorActionPreference = 'Stop'
    if (-not $signedIn) {
        throw 'gh is not signed in. Run: gh auth login'
    }
    $pushed = @(git branch -r --contains $commit)
    if ($pushed.Count -eq 0) {
        throw "Commit $commit is not on origin. Push it first."
    }
}

Write-Output "TrackVice $version, commit $commit, product code $($info.ProductCode)"

$outDir = Join-Path -Path $PSScriptRoot -ChildPath "out\release\$version"
$exe = Join-Path -Path $PSScriptRoot -ChildPath 'TrackVice.exe'
$msi = Join-Path -Path $PSScriptRoot -ChildPath 'TrackVice.msi'
$agentScript = Join-Path -Path $PSScriptRoot -ChildPath 'agent\Install-TrackViceAgent.ps1'
$linksScript = Join-Path -Path $PSScriptRoot -ChildPath 'agent\Install-TrackViceAgent-Links.ps1'
$shareScript = Join-Path -Path $PSScriptRoot -ChildPath 'agent\Install-TrackViceAgent-Share.ps1'
$customerScript = Join-Path -Path $PSScriptRoot -ChildPath 'agent\New-TrackViceCustomer.ps1'
$sumsPath = Join-Path -Path $outDir -ChildPath 'SHA256SUMS.txt'
$sigPath = Join-Path -Path $outDir -ChildPath 'SHA256SUMS.txt.sig'

# The signature over the exact bytes of SHA256SUMS.txt, checked with the public half before it is kept.
function Write-SumsSignature {
    Remove-Item -Path $sigPath -ErrorAction SilentlyContinue
    if (-not $ReleaseKey) {
        return
    }
    $publicPem = Join-Path -Path $outDir -ChildPath 'release-key.public.pem'
    Invoke-OpenSsl -Arguments @('dgst', '-sha256', '-sign', $ReleaseKey, '-passin', 'env:TV_RELEASE_KEY_PASS', '-sigopt', 'rsa_padding_mode:pkcs1', '-out', $sigPath, $sumsPath) | Out-Null
    Invoke-OpenSsl -Arguments @('rsa', '-in', $ReleaseKey, '-passin', 'env:TV_RELEASE_KEY_PASS', '-pubout', '-out', $publicPem) | Out-Null
    $verified = @(Invoke-OpenSsl -Arguments @('dgst', '-sha256', '-verify', $publicPem, '-sigopt', 'rsa_padding_mode:pkcs1', '-signature', $sigPath, $sumsPath))
    Remove-Item -Path $publicPem -ErrorAction SilentlyContinue
    if (-not ($verified -match 'Verified OK')) {
        throw 'The signature of SHA256SUMS.txt did not verify.'
    }
    Write-Output "Signed SHA256SUMS.txt with the release key: $sigPath"
}

# The table of the files with their hashes, and the product code, under the text of the release.
function Get-FilesText {
    param([string[]]$Table)
    return @('', '### SHA-256', '') + $Table + @(
        '',
        'Check a download with `Get-FileHash .\TrackVice.msi`, or step by step as in [SECURITY.md](https://github.com/Baldissera88/TrackVice/blob/main/SECURITY.md#checking-a-download). The hash of `TrackVice.exe` is the one `$Sha256` in the agent''s platform script needs.',
        '',
        '| | |',
        '|---|---|',
        ('| Product code | `{0}` |' -f $info.ProductCode),
        '| Install | `msiexec /i TrackVice.msi /qn` |',
        ('| Uninstall | `msiexec /x {0} /qn` |' -f $info.ProductCode)
    )
}

$utf8 = New-Object System.Text.UTF8Encoding -ArgumentList $false

# Publish the files that were built and tested. Nothing is built or changed here.

if ($Publish) {
    $folder = $PSScriptRoot
    if ($From) {
        if (-not (Test-Path -Path $From -PathType Container)) {
            throw "$From is not a folder."
        }
        $folder = (Resolve-Path -Path $From).ProviderPath
    }
    $exe = Join-Path -Path $folder -ChildPath 'TrackVice.exe'
    $msi = Join-Path -Path $folder -ChildPath 'TrackVice.msi'
    $sumsPath = Join-Path -Path $folder -ChildPath 'SHA256SUMS.txt'
    if (-not (Test-Path -Path $sumsPath -PathType Leaf)) {
        throw "$sumsPath was not found. Build and test the files with package.sh first."
    }
    # The scripts are the ones of this commit: the tree is clean, and their hashes must be in the list too.
    $published = @{
        'TrackVice.exe'                    = $exe
        'TrackVice.msi'                    = $msi
        'Install-TrackViceAgent.ps1'       = $agentScript
        'Install-TrackViceAgent-Links.ps1' = $linksScript
        'Install-TrackViceAgent-Share.ps1' = $shareScript
        'New-TrackViceCustomer.ps1'        = $customerScript
    }
    $list = Read-Sums -Path $sumsPath -Version $version
    Assert-Hashes -List $list -Paths $published -Where $folder

    $exeVersion = [System.Reflection.AssemblyName]::GetAssemblyName($exe).Version.ToString()
    if ($exeVersion -ne "$version.0") {
        throw "$exe is version $exeVersion, not $version."
    }
    $msiVersion = Get-MsiProperty -Path $msi -Name ProductVersion
    $msiCode = Get-MsiProperty -Path $msi -Name ProductCode
    if ($msiVersion -ne $version -or $msiCode -ne $info.ProductCode) {
        throw "$msi has version $msiVersion and product code $msiCode. TrackVice.wxs has $version and $($info.ProductCode)."
    }
    Write-Output "The files in $folder have the hashes in SHA256SUMS.txt."

    $table = @('| File | SHA-256 |', '|---|---|')
    foreach ($name in ($published.Keys | Sort-Object)) {
        $table += ('| `{0}` | `{1}` |' -f $name, $list[$name].ToUpperInvariant())
    }
    $head = $info.Notes
    if ($headText) {
        $head = $headText
    }
    $notesPath = Join-Path -Path $outDir -ChildPath 'release-notes.md'

    if ($PSCmdlet.ShouldProcess("$repoUrl/releases/tag/$tag", 'Create the GitHub release')) {
        New-Item -Path $outDir -ItemType Directory -Force | Out-Null
        [System.IO.File]::WriteAllText($notesPath, ((@($head) + (Get-FilesText -Table $table)) -join "`n") + "`n", $utf8)
        Write-SumsSignature

        # A draft first: nobody sees it until its files are downloaded again and compared.
        $ghArgs = @('release', 'create', $tag, $exe, $msi, $sumsPath, $agentScript, $linksScript, $shareScript, $customerScript, '--draft', '--title', "TrackVice $version", '--notes-file', $notesPath, '--target', $commit)
        if ($ReleaseKey) {
            # The signature of SHA256SUMS.txt. gh takes files after the options too.
            if (-not (Test-Path -Path $sigPath -PathType Leaf)) {
                throw "$sigPath was not found."
            }
            $ghArgs += $sigPath
        }
        if ($Prerelease) {
            $ghArgs += '--prerelease'
        }
        & gh @ghArgs
        if ($LASTEXITCODE -ne 0) {
            throw "gh release create failed with exit code $LASTEXITCODE."
        }

        $check = Join-Path -Path $env:TEMP -ChildPath ('trackvice-release-' + [guid]::NewGuid().ToString('N'))
        New-Item -Path $check -ItemType Directory | Out-Null
        try {
            & gh release download $tag --dir $check
            if ($LASTEXITCODE -ne 0) {
                throw "The draft release $tag was made, but its files could not be downloaded again. It is not public. Look at $repoUrl/releases."
            }
            $downloaded = @{}
            foreach ($name in $published.Keys) {
                $downloaded[$name] = Join-Path -Path $check -ChildPath $name
            }
            Assert-Hashes -List (Read-Sums -Path (Join-Path -Path $check -ChildPath 'SHA256SUMS.txt') -Version $version) -Paths $downloaded -Where 'the draft release'
            $same = @('SHA256SUMS.txt')
            $local = @{ 'SHA256SUMS.txt' = $sumsPath; 'SHA256SUMS.txt.sig' = $sigPath }
            if ($ReleaseKey) {
                $same += 'SHA256SUMS.txt.sig'
            }
            foreach ($name in $same) {
                if ((Get-FileHash -Path (Join-Path -Path $check -ChildPath $name)).Hash -ne (Get-FileHash -Path $local[$name]).Hash) {
                    throw "$name in the draft release is not the one that was uploaded. The release is not public."
                }
            }
        }
        finally {
            Remove-Item -Path $check -Recurse -Force -ErrorAction SilentlyContinue
        }
        & gh release edit $tag --draft=false
        if ($LASTEXITCODE -ne 0) {
            throw "The draft release $tag is complete and checked, but could not be made public (exit code $LASTEXITCODE). Publish it at $repoUrl/releases."
        }
        Write-Output "Created $repoUrl/releases/tag/$tag, with files that were downloaded again and compared."
    }
    Remove-Item -Path Env:\TV_RELEASE_KEY_PASS -ErrorAction SilentlyContinue
    return
}

# Prepare: build and sign.

if ($PSCmdlet.ShouldProcess('TrackVice.exe', 'Build with build.ps1')) {
    & (Join-Path -Path $PSScriptRoot -ChildPath 'build.ps1')
}

if ($script:signTool -and $PSCmdlet.ShouldProcess('TrackVice.exe', 'Sign')) {
    Invoke-Sign -Path $exe
}

if ($MsiPath) {
    if ($MsiPath -ne $msi -and $PSCmdlet.ShouldProcess($MsiPath, 'Copy to TrackVice.msi')) {
        Copy-Item -Path $MsiPath -Destination $msi -Force
    }
    Write-Warning 'The MSI was built elsewhere, so the TrackVice.exe inside it is not the one built and signed here.'
}
elseif ($PSCmdlet.ShouldProcess('TrackVice.msi', 'Build with WiX Toolset 3')) {
    # The MSI is built here rather than with build.ps1 -Msi, which would build the exe again, unsigned.
    $wixObj = Join-Path -Path $PSScriptRoot -ChildPath 'TrackVice.wixobj'
    & (Join-Path -Path $wixBin -ChildPath 'candle.exe') -nologo -arch x64 -out $wixObj TrackVice.wxs
    if ($LASTEXITCODE -ne 0) {
        throw "candle.exe failed with exit code $LASTEXITCODE."
    }
    & (Join-Path -Path $wixBin -ChildPath 'light.exe') -nologo -out $msi $wixObj
    if ($LASTEXITCODE -ne 0) {
        throw "light.exe failed with exit code $LASTEXITCODE."
    }
    Remove-Item -Path $wixObj, (Join-Path -Path $PSScriptRoot -ChildPath 'TrackVice.wixpdb') -ErrorAction SilentlyContinue
    Write-Output 'Built TrackVice.msi'
}

if ($script:signTool -and $PSCmdlet.ShouldProcess('TrackVice.msi', 'Sign')) {
    Invoke-Sign -Path $msi
}

# Hashes and release notes.

if ($PSCmdlet.ShouldProcess($outDir, 'Write SHA256SUMS.txt and release-notes.md')) {
    New-Item -Path $outDir -ItemType Directory -Force | Out-Null

    $files = @(
        @{ Name = 'TrackVice.exe'; Path = $exe },
        @{ Name = 'TrackVice.msi'; Path = $msi },
        @{ Name = 'Install-TrackViceAgent.ps1'; Path = $agentScript },
        @{ Name = 'Install-TrackViceAgent-Links.ps1'; Path = $linksScript },
        @{ Name = 'Install-TrackViceAgent-Share.ps1'; Path = $shareScript },
        @{ Name = 'New-TrackViceCustomer.ps1'; Path = $customerScript }
    )
    $sums = @()
    $table = @('| File | SHA-256 |', '|---|---|')
    foreach ($file in $files) {
        $hash = (Get-FileHash -Path $file.Path -Algorithm SHA256).Hash
        $file.Hash = $hash
        $sums += ('{0}  {1}' -f $hash.ToLowerInvariant(), $file.Name)
        $table += ('| `{0}` | `{1}` |' -f $file.Name, $hash)
    }

    $notes = @($info.Notes) + (Get-FilesText -Table $table)

    # The version, signed with the hashes when there is a release key: TrackVice installs a signed list only for the
    # version it names (src/ReleaseSignature.cs, VersionLine). sha256sum -c skips the line with a warning.
    $sums += "# TrackVice $version"
    [System.IO.File]::WriteAllText($sumsPath, (($sums -join "`n") + "`n"), $utf8)
    [System.IO.File]::WriteAllText((Join-Path -Path $outDir -ChildPath 'release-notes.md'), (($notes -join "`n") + "`n"), $utf8)

    foreach ($file in $files) {
        Write-Output ('{0}  {1}' -f $file.Hash, $file.Name)
    }

    # The files beside their list, so a later build in this folder does not replace what is tested.
    foreach ($file in $files) {
        Copy-Item -Path $file.Path -Destination (Join-Path -Path $outDir -ChildPath $file.Name) -Force
    }
    Write-SumsSignature
    Write-Output "Wrote $outDir"
}
Remove-Item -Path Env:\TV_RELEASE_KEY_PASS -ErrorAction SilentlyContinue

Write-Output "Not published. Test the files in $outDir, then run: .\release.ps1 -Publish -From .\out\release\$version"
