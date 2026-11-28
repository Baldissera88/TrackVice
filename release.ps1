<#
.SYNOPSIS
    Builds, signs and hashes a TrackVice release, and with -Publish creates the GitHub release.

.DESCRIPTION
    Run it on Windows from a clean checkout of the commit to release, after bump.ps1 and the changelog.

    It stops when the working tree has changes, when TrackVice.wxs, src/AssemblyInfo.cs and the top of
    CHANGELOG.md give different versions, or when the tag v<version> already exists.

    Then it builds TrackVice.exe with build.ps1, signs it, builds TrackVice.msi with WiX Toolset 3 around the
    signed exe (or takes an MSI built with package.sh, see -MsiPath), signs the MSI and checks both signatures.
    It writes SHA256SUMS.txt and release-notes.md to out\release\<version>: the top CHANGELOG.md entry and a
    table of the files with their SHA-256. SHA256SUMS.txt has a "<hash>  <file>" line for TrackVice.msi,
    TrackVice.exe and the scripts in agent/, as package.sh writes it. TrackVice checks an update against it.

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
    the scripts in agent/. The commit must be pushed first.

.PARAMETER Prerelease
    With -Publish, mark the release as a pre-release.

.EXAMPLE
    .\release.ps1 -WhatIf

.EXAMPLE
    .\release.ps1 -Thumbprint 0123456789ABCDEF0123456789ABCDEF01234567

.EXAMPLE
    .\release.ps1 -TrustedSigningMetadata C:\Signing\metadata.json -Publish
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
else {
    Write-Warning 'No signing was asked for. The files will not be signed.'
}

$wixBin = $null
if ($MsiPath) {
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

# Build and sign.

$outDir = Join-Path -Path $PSScriptRoot -ChildPath "out\release\$version"
$exe = Join-Path -Path $PSScriptRoot -ChildPath 'TrackVice.exe'
$msi = Join-Path -Path $PSScriptRoot -ChildPath 'TrackVice.msi'
$agentScript = Join-Path -Path $PSScriptRoot -ChildPath 'agent\Install-TrackViceAgent.ps1'
$linksScript = Join-Path -Path $PSScriptRoot -ChildPath 'agent\Install-TrackViceAgent-Links.ps1'
$shareScript = Join-Path -Path $PSScriptRoot -ChildPath 'agent\Install-TrackViceAgent-Share.ps1'
$customerScript = Join-Path -Path $PSScriptRoot -ChildPath 'agent\New-TrackViceCustomer.ps1'
$sumsPath = Join-Path -Path $outDir -ChildPath 'SHA256SUMS.txt'
$sigPath = Join-Path -Path $outDir -ChildPath 'SHA256SUMS.txt.sig'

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

    $notes = @(
        $info.Notes,
        '',
        '### Files',
        ''
    ) + $table + @(
        '',
        'Check a download with `Get-FileHash .\TrackVice.msi`. The hash of `TrackVice.exe` is the one `$Sha256` in the agent''s platform script needs.',
        '',
        '| | |',
        '|---|---|',
        ('| Product code | `{0}` |' -f $info.ProductCode),
        '| Install | `msiexec /i TrackVice.msi /qn` |',
        ('| Uninstall | `msiexec /x {0} /qn` |' -f $info.ProductCode)
    )

    # The version, signed with the hashes when there is a release key: TrackVice installs a signed list only for the
    # version it names (src/ReleaseSignature.cs, VersionLine). sha256sum -c skips the line with a warning.
    $sums += "# TrackVice $version"
    $utf8 = New-Object System.Text.UTF8Encoding -ArgumentList $false
    [System.IO.File]::WriteAllText($sumsPath, (($sums -join "`n") + "`n"), $utf8)
    [System.IO.File]::WriteAllText((Join-Path -Path $outDir -ChildPath 'release-notes.md'), (($notes -join "`n") + "`n"), $utf8)

    foreach ($file in $files) {
        Write-Output ('{0}  {1}' -f $file.Hash, $file.Name)
    }

    # The signature over the exact bytes of SHA256SUMS.txt, checked with the public half before it is kept.
    Remove-Item -Path $sigPath -ErrorAction SilentlyContinue
    if ($ReleaseKey) {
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
    Write-Output "Wrote $outDir"
}
Remove-Item -Path Env:\TV_RELEASE_KEY_PASS -ErrorAction SilentlyContinue

# Publish.

if ($Publish) {
    $notesPath = Join-Path -Path $outDir -ChildPath 'release-notes.md'
    $ghArgs = @('release', 'create', $tag, $exe, $msi, $sumsPath, $agentScript, $linksScript, $shareScript, $customerScript, '--title', "TrackVice $version", '--notes-file', $notesPath, '--target', $commit)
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
    if ($PSCmdlet.ShouldProcess("$repoUrl/releases/tag/$tag", 'Create the GitHub release')) {
        # TrackVice installs an update only when SHA256SUMS.txt in the release lists the file with the same hash.
        if (-not (Test-Path -Path $sumsPath -PathType Leaf)) {
            throw "$sumsPath was not found."
        }
        & gh @ghArgs
        if ($LASTEXITCODE -ne 0) {
            throw "gh release create failed with exit code $LASTEXITCODE."
        }
        Write-Output "Created $repoUrl/releases/tag/$tag"
    }
}
else {
    Write-Output 'Not published. Check the files, then run again with -Publish.'
}
