<#
.SYNOPSIS
    Sets a new TrackVice version.

.DESCRIPTION
    Writes the version to TrackVice.wxs with a new product code (the upgrade code stays the same),
    src/AssemblyInfo.cs and tests/Stubs.cs, and adds an empty dated section for it at the top of CHANGELOG.md, or dates the section that is there with "Not released yet.".
    It refuses a version that is not higher than the one in TrackVice.wxs.

.PARAMETER Version
    The new version, as major.minor.patch.

.EXAMPLE
    .\bump.ps1 -Version 1.2.0
#>
[CmdletBinding(SupportsShouldProcess = $true)]
param(
    [Parameter(Mandatory = $true, Position = 0)]
    [ValidatePattern('^(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)$')]
    [string]$Version
)

$ErrorActionPreference = 'Stop'
Set-Location -Path $PSScriptRoot

$utf8 = New-Object System.Text.UTF8Encoding -ArgumentList $false

function Update-TextFile {
    param(
        [string]$Path,
        [string[]]$Pattern,
        [string[]]$Replacement
    )
    $full = Join-Path -Path $PSScriptRoot -ChildPath $Path
    $text = [System.IO.File]::ReadAllText($full)
    for ($i = 0; $i -lt $Pattern.Count; $i++) {
        $regex = New-Object System.Text.RegularExpressions.Regex -ArgumentList $Pattern[$i], 'Multiline'
        if (-not $regex.IsMatch($text)) {
            throw "$Path has no match for $($Pattern[$i]). Check it by hand."
        }
        $text = $regex.Replace($text, $Replacement[$i], 1)
    }
    [System.IO.File]::WriteAllText($full, $text, $script:utf8)
}

$wxsText = [System.IO.File]::ReadAllText((Join-Path -Path $PSScriptRoot -ChildPath 'TrackVice.wxs'))
if ($wxsText -notmatch '(?m)^[ \t]*Version="([^"]+)"') {
    throw 'No Version was found in TrackVice.wxs.'
}
$current = $Matches[1]
if ([version]$Version -le [version]$current) {
    throw "$Version is not higher than the current version $current."
}
$changelog = [System.IO.File]::ReadAllText((Join-Path -Path $PSScriptRoot -ChildPath 'CHANGELOG.md'))
# A section written before the version is set has "Not released yet." as its date line: it gets the date instead of a
# new section. Any other section for the version is refused.
$premade = $false
if ($changelog -match ('(?m)^## TrackVice ' + [regex]::Escape($Version) + '\s*$')) {
    if ($changelog -match ('(?m)^## TrackVice ' + [regex]::Escape($Version) + '\r?\n\r?\nNot released yet\.\r?$')) {
        $premade = $true
    }
    else {
        throw "CHANGELOG.md already has a section for $Version."
    }
}

$guid = [guid]::NewGuid().ToString().ToUpperInvariant()
$date = (Get-Date).ToString('d MMMM yyyy', [System.Globalization.CultureInfo]::InvariantCulture)

if ($PSCmdlet.ShouldProcess('TrackVice.wxs, src/AssemblyInfo.cs, tests/Stubs.cs, CHANGELOG.md', "Set version $Version")) {
    Update-TextFile -Path 'TrackVice.wxs' `
        -Pattern '<Product Id="[^"]*"', '^([ \t]*)Version="[^"]*"', 'DefaultVersion="[^"]*"' `
        -Replacement "<Product Id=`"$guid`"", "`${1}Version=`"$Version`"", "DefaultVersion=`"$Version.0`""
    Update-TextFile -Path 'src/AssemblyInfo.cs' `
        -Pattern 'AssemblyVersion\("[^"]*"\)', 'AssemblyFileVersion\("[^"]*"\)', 'AssemblyInformationalVersion\("[^"]*"\)' `
        -Replacement "AssemblyVersion(`"$Version.0`")", "AssemblyFileVersion(`"$Version.0`")", "AssemblyInformationalVersion(`"$Version`")"
    Update-TextFile -Path 'tests/Stubs.cs' `
        -Pattern '(string Version \{ get \{ return ")[^"]*"' `
        -Replacement "`${1}$Version`""
    Update-TextFile -Path 'live/contract/contract.json' `
        -Pattern '("pageVersion": ")[^"]*"' `
        -Replacement "`${1}$Version`""

    # The version badge of README.md, the latest version in ROADMAP.md and the example version in the bug form, as bump.sh does.
    Update-TextFile -Path 'README.md' `
        -Pattern 'alt="Version [0-9.]*"', 'badge/version-[0-9.]*-' `
        -Replacement "alt=`"Version $Version`"", "badge/version-$Version-"
    Update-TextFile -Path 'ROADMAP.md' `
        -Pattern '\(latest: TrackVice [0-9.]*\)' `
        -Replacement "(latest: TrackVice $Version)"
    Update-TextFile -Path '.github/ISSUE_TEMPLATE/bug_report.yml' `
        -Pattern '^([ ]*placeholder: )"[0-9][0-9.]*"' `
        -Replacement "`${1}`"$Version`""

    $newline = "`n"
    if ($changelog.Contains("`r`n")) {
        $newline = "`r`n"
    }
    if ($premade) {
        Update-TextFile -Path 'CHANGELOG.md' -Pattern ('^(## TrackVice ' + [regex]::Escape($Version) + '\r?\n\r?\n)Not released yet\.') -Replacement ('${1}' + $date + '.')
    }
    else {
        $section = "## TrackVice $Version$newline$newline$date.$newline$newline"
        Update-TextFile -Path 'CHANGELOG.md' -Pattern '^## ' -Replacement ($section.Replace('$', '$$') + '## ')
    }

    Write-Output "TrackVice $current -> $Version, product code {$guid}"
    Write-Output 'Changed TrackVice.wxs, src/AssemblyInfo.cs, tests/Stubs.cs, live/contract/contract.json, the README badge, ROADMAP.md, the bug form and CHANGELOG.md.'
    Write-Output 'Run node live/build.mjs to build live/TrackVice.live.html with the new page version.'
    Write-Output 'Write the changes in CHANGELOG.md, then build, test and commit.'
}
