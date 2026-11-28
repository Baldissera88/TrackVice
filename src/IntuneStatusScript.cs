namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;

    // The detection script of the remediation "TrackVice status". Intune runs it as SYSTEM every hour; its one line of
    // output is what TrackVice reads back through Microsoft Graph. No storage and no secret: the script holds no value
    // of a customer at all, so the same text is right for every tenant.
    public static class StatusScript
    {
        public const string Name = "TrackVice status";
        public const string FileName = "Get-TrackViceStatus.ps1";
        public const string Publisher = "TrackVice";
        public const int Version = 1;
        public const string Description = "Writes one line that says how far the device is with its deployment: the parts of the Enrollment Status Page, and which apps and platform scripts are done, running, waiting or failed. TrackVice reads the line back from Intune. The script only reads the registry. It changes nothing, sends nothing and never reports an issue, so no remediation runs.";
        // Intune takes a script of at most 200 KB.
        public const int MaxBytes = 200 * 1024;
        // The bounds of one run: subkeys read per list, characters read per value, and seconds in all.
        public const int MaxKeys = 5000, MaxValue = 8192, Seconds = 60;

        // The script. It has no double quote and no character outside ASCII, so it reads the same in every code page,
        // and the two numbers it is filled with are numbers of this program, not text from anyone.
        public static string Text
        {
            get
            {
                return Body.Replace("\r\n", "\n").Replace("\n", "\r\n")
                    .Replace("@VERSION@", Version.ToString(CultureInfo.InvariantCulture))
                    .Replace("@BUDGET@", StatusFormat.Budget.ToString(CultureInfo.InvariantCulture))
                    .Replace("@MAXKEYS@", MaxKeys.ToString(CultureInfo.InvariantCulture))
                    .Replace("@MAXVALUE@", MaxValue.ToString(CultureInfo.InvariantCulture))
                    .Replace("@SECONDS@", Seconds.ToString(CultureInfo.InvariantCulture));
            }
        }

        // A script as Intune returns it: base64 of UTF-8, perhaps with a byte order mark. Empty when it is not one.
        public static string Decode(string b64)
        {
            if (string.IsNullOrEmpty(b64) || b64.Length > MaxBytes * 2) return "";
            try { return new System.Text.UTF8Encoding(false).GetString(Convert.FromBase64String(b64)).TrimStart('\uFEFF'); }
            catch (FormatException) { return ""; }
        }

        // True when the text is a script of TrackVice: this version's, whatever the line ends. A later version adds the
        // texts of the versions before it here, so a remediation that was not replaced yet is still read.
        public static bool IsKnown(string script)
        {
            if (string.IsNullOrEmpty(script)) return false;
            return script.Replace("\r\n", "\n").TrimEnd() == Text.Replace("\r\n", "\n").TrimEnd();
        }

        // What a script may not hold, checked by the tests and before the script is sent to Intune: anything that
        // writes, runs or fetches something. Null when the text is fine.
        public static string Problem(string script)
        {
            if (string.IsNullOrEmpty(script)) return "The script is empty.";
            if (System.Text.Encoding.UTF8.GetByteCount(script) > MaxBytes) return "The script is larger than Intune takes.";
            foreach (char c in script)
                if (c > 126 || (c < ' ' && c != '\r' && c != '\n')) return "The script has a character outside plain ASCII.";
            if (script.IndexOf('"') >= 0) return "The script has a double quote.";
            if (script.IndexOf('`') >= 0) return "The script has a backtick.";
            string low = script.ToLowerInvariant();
            foreach (string word in Forbidden)
                if (low.IndexOf(word, StringComparison.Ordinal) >= 0) return "The script uses " + word.Trim() + ".";
            if (!low.TrimEnd().EndsWith("exit 0", StringComparison.Ordinal)) return "The script does not end with exit 0.";
            // Intune runs it with Windows PowerShell 5.1: nothing that only PowerShell 7 knows.
            foreach (string word in Ps7Only)
                if (low.IndexOf(word, StringComparison.Ordinal) >= 0) return "The script uses " + word.Trim() + ", which Windows PowerShell 5.1 does not know.";
            if (System.Text.RegularExpressions.Regex.IsMatch(script, @"\s\?\s")) return "The script uses the ? : operator, which Windows PowerShell 5.1 does not know.";
            return null;
        }

        static readonly string[] Ps7Only =
        {
            "??", "?.", "?[", "&&", "||", "-parallel", "-ashashtable", "-asbytestream", "-skiperror", "get-error", "join-string", "test-json",
            "$psstyle", "clean {", "[semver]", "convertto-json -enumsasstrings", "-throttlelimit",
        };

        static readonly string[] Forbidden =
        {
            "invoke-webrequest", "invoke-restmethod", "net.webclient", "httpclient", "start-bitstransfer", "downloadstring", "downloadfile",
            "invoke-expression", "iex ", "start-process", "add-type", "new-item", "set-item", "remove-item", "set-content", "add-content",
            "out-file", "new-itemproperty", "set-itemproperty", "remove-itemproperty", "copy-item", "move-item", "reg.exe", "reg add",
            "invoke-command", "start-job", "scheduledtask", "new-service", "set-executionpolicy", "encodedcommand", "frombase64string",
            "get-wmiobject", "get-ciminstance", "$env:username", "whoami", "exit 1",
        };

        const string Body = @"# TrackVice status, version @VERSION@.
# The detection script of an Intune remediation. It writes one line that says how far this device is with its
# deployment, and TrackVice reads that line back from Intune. The script reads the registry and nothing else:
# it changes nothing, downloads nothing, sends nothing, and always ends with 0, so Intune never reports an issue.
# The line holds IDs of apps and scripts, states and error codes. No names, no user, no serial number.
$ErrorActionPreference = 'SilentlyContinue'
$Version = @VERSION@
$Budget = @BUDGET@
$Inv = [Globalization.CultureInfo]::InvariantCulture
$Esp = 'HKLM:\SOFTWARE\Microsoft\Windows\Autopilot\EnrollmentStatusTracking'
$Ime = 'HKLM:\SOFTWARE\Microsoft\IntuneManagementExtension'
$Guid = '[0-9A-Fa-f]{8}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{12}'
$OwnerKey = '^(?:' + $Guid + '|S-1-\d+(?:-\d+)+)$'
$Order = @{ F = 0; R = 1; P = 2; S = 3 }
$head = 'TV1 t=' + [DateTime]::UtcNow.ToString('yyyyMMddHHmm', $Inv) + ' v=' + $Version
# Bounds, so a device with an odd or huge registry still answers quickly: keys read per list, characters read per
# value, and seconds in all. What is cut short is said with k=1.
$MaxKeys = @MAXKEYS@
$MaxValue = @MAXVALUE@
$Seconds = @SECONDS@
$Clock = [Diagnostics.Stopwatch]::StartNew()
$script:Cut = 0

function Late {
    if ($Clock.Elapsed.TotalSeconds -gt $Seconds) { $script:Cut = 1; return $true }
    return $false
}

# The subkeys of a key, at most MaxKeys of them.
function Keys([string]$path, [switch]$Recurse) {
    $all = @(Get-ChildItem -Path $path -Recurse:$Recurse | Select-Object -First ($MaxKeys + 1))
    if ($all.Count -gt $MaxKeys) { $script:Cut = 1; return @($all[0..($MaxKeys - 1)]) }
    return $all
}

# A value as text, at most MaxValue characters of it.
function Text($value) {
    $s = [string]$value
    if ($s.Length -gt $MaxValue) { return $s.Substring(0, $MaxValue) }
    return $s
}

# The 16 bytes of an ID as 22 characters.
function Id22([string]$id) {
    try { return [Convert]::ToBase64String(([guid]$id).ToByteArray()).Substring(0, 22).Replace('+', '-').Replace('/', '_') }
    catch { return $null }
}

# A number in a JSON text, without reading the JSON as a whole.
function Field([string]$json, [string]$name) {
    if ($json -match ('\x22' + $name + '\x22\s*:\s*\x22?(-?\d{1,18})')) { return [long]$Matches[1] }
    return $null
}

function Hex($code) {
    if ($null -eq $code -or $code -eq 0) { return '' }
    return ('{0:X}' -f ([long]$code -band 4294967295))
}

# The state of one part of the Enrollment Status Page.
function Part([string]$name) {
    $raw = Text (Get-ItemProperty -Path 'HKLM:\SOFTWARE\Microsoft\Provisioning\AutopilotSettings' -Name $name).$name
    if ($raw -match '\x22categoryState\x22\s*:\s*\x22(\w+)\x22') {
        $state = $Matches[1].ToLowerInvariant()
        if ($state -eq 'succeeded') { return 'S' }
        if ($state -eq 'inprogress') { return 'R' }
        if ($state -eq 'failed') { return 'F' }
        if ($state -eq 'notstarted') { return 'N' }
    }
    return 'X'
}

# Keeps the most serious state of an item that is there more than once.
function Keep($table, [string]$id, [string]$state, $code) {
    if (-not $table.ContainsKey($id) -or $Order[$state] -lt $Order[$table[$id].State]) { $table[$id] = @{ State = $state; Code = $code } }
}

# A state message of the Intune Management Extension: a value in a subkey of the same name, or on the key itself.
function Message($key, [string]$name) {
    $value = (Get-ItemProperty -Path ($key.PSPath + '\' + $name) -Name $name).$name
    if (-not $value) { $value = $key.GetValue($name) }
    return Text $value
}

function Counts($table) {
    $n = @{ S = 0; R = 0; P = 0; F = 0 }
    foreach ($item in $table.Values) { $n[$item.State]++ }
    return ('{0}.{1}.{2}.{3}' -f [Math]::Min(9999, $n.S), [Math]::Min(9999, $n.R), [Math]::Min(9999, $n.P), [Math]::Min(9999, $n.F))
}

try {
    # Win32 apps as the Intune Management Extension keeps them: the newest revision of every app.
    $apps = @{}
    foreach ($owner in (Keys ($Ime + '\Win32Apps'))) {
        if (Late) { break }
        if ($owner.PSChildName -notmatch $OwnerKey) { continue }
        $newest = @{}
        foreach ($key in (Keys $owner.PSPath)) {
            if ($key.PSChildName -notmatch ('^(' + $Guid + ')_(\d{1,6})$')) { continue }
            $id = $Matches[1].ToLowerInvariant()
            $revision = [int]$Matches[2]
            if (-not $newest.ContainsKey($id) -or $newest[$id].Revision -lt $revision) { $newest[$id] = @{ Revision = $revision; Key = $key } }
        }
        foreach ($id in @($newest.Keys)) {
            if (Late) { break }
            $enforcement = Message $newest[$id].Key 'EnforcementStateMessage'
            $compliance = Message $newest[$id].Key 'ComplianceStateMessage'
            $applicable = Field $compliance 'Applicability'
            if ($null -ne $applicable -and $applicable -ne 0) { continue }
            if ((Field $compliance 'DesiredState') -eq 1) { continue }
            $complianceState = Field $compliance 'ComplianceState'
            $enforcementState = Field $enforcement 'EnforcementState'
            if ($enforcementState -eq 3000) { continue }
            $code = Field $enforcement 'ErrorCode'
            if (-not $code) { $code = Field $compliance 'ErrorCode' }
            $state = 'P'
            if ($complianceState -eq 1) { $state = 'S' }
            elseif ($enforcementState -ge 5000 -and $enforcementState -lt 6000) { $state = 'F' }
            elseif ($enforcementState -ge 2000 -and $enforcementState -lt 3000) { $state = 'R' }
            elseif ($complianceState -eq 4) { $state = 'F' }
            Keep $apps $id $state $code
        }
    }

    # Apps the Enrollment Status Page waits for: InstallationState 1 waiting, 2 running, 3 done, 4 failed.
    $deviceApps = @{}
    $userApps = @{}
    $tracked = @{}
    $roots = @(, @(($Esp + '\Device'), $deviceApps))
    foreach ($key in (Keys $Esp)) {
        if ($key.PSChildName -match '^S-1-\d+(?:-\d+)+$') { $roots += , @($key.PSPath, $userApps) }
    }
    foreach ($root in $roots) {
        if (Late) { break }
        foreach ($key in (Keys $root[0] -Recurse)) {
            if ($key.PSChildName -notmatch ('^(?:Win32App|MSI|ModernApp|Store\w*)_\{?(' + $Guid + ')\}?(?:_\d+)?$')) { continue }
            $id = $Matches[1].ToLowerInvariant()
            $raw = Text $key.GetValue('InstallationState')
            if ($raw -eq '') { continue }
            $state = 'P'
            if ($raw -eq '2') { $state = 'R' } elseif ($raw -eq '3') { $state = 'S' } elseif ($raw -eq '4') { $state = 'F' }
            $code = $null
            if ($state -eq 'F' -and $apps.ContainsKey($id)) { $code = $apps[$id].Code }
            $tracked[$id] = 1
            Keep $root[1] $id $state $code
        }
    }
    $otherApps = @{}
    foreach ($id in @($apps.Keys)) {
        if (-not $tracked.ContainsKey($id)) { $otherApps[$id] = $apps[$id] }
    }

    # Platform scripts.
    $scripts = @{}
    foreach ($owner in (Keys ($Ime + '\Policies'))) {
        if (Late) { break }
        if ($owner.PSChildName -notmatch $OwnerKey) { continue }
        foreach ($key in (Keys $owner.PSPath)) {
            if ($key.PSChildName -notmatch ('^(' + $Guid + ')(?:_\d+)?$')) { continue }
            $id = $Matches[1].ToLowerInvariant()
            $result = Text $key.GetValue('Result')
            $state = 'P'
            if ($result -eq 'Success' -or $result -eq 'Succeeded') { $state = 'S' } elseif ($result -match 'fail|error') { $state = 'F' }
            $code = $null
            $rawCode = Text $key.GetValue('ErrorCode')
            if ($rawCode -match '^-?\d{1,18}$') { $code = [long]$rawCode }
            Keep $scripts $id $state $code
        }
    }

    $parts = (Part 'DevicePreparationCategory.Status') + (Part 'DeviceSetupCategory.Status') + (Part 'AccountSetupCategory.Status')
    $completed = 0
    if ((Get-ItemProperty -Path ($Esp + '\Device\Setup') -Name 'HasProvisioningCompleted').HasProvisioningCompleted) { $completed = 1 }
    $head += ' c=' + $parts + ' h=' + $completed

    # The counts always fit. The lists are filled, the most serious states first, until the line is full.
    $tables = @(@('d', $deviceApps), @('u', $userApps), @('o', $otherApps), @('s', $scripts))
    $reserved = 12
    foreach ($table in $tables) { $reserved += 4 + (Counts $table[1]).Length }
    $body = ''
    $omitted = 0
    foreach ($table in $tables) {
        $counts = ' ' + $table[0] + 'n=' + (Counts $table[1])
        $body += $counts
        $reserved -= $counts.Length
        $first = $true
        foreach ($rank in 'F', 'R', 'P', 'S') {
            foreach ($id in @($table[1].Keys | Sort-Object)) {
                $item = $table[1][$id]
                if ($item.State -ne $rank) { continue }
                $short = Id22 $id
                if (-not $short) { continue }
                $text = $short + $rank
                if ($rank -eq 'F') { $text += (Hex $item.Code) }
                $need = $text.Length + 1
                if ($first) { $need += 2 }
                if ($head.Length + $body.Length + $need + $reserved -gt $Budget) { $omitted++; continue }
                if ($first) { $body += ' ' + $table[0] + '=' + $text } else { $body += ',' + $text }
                $first = $false
            }
        }
    }
    $tail = ''
    if ($script:Cut -eq 1) { $tail = ' k=1' }
    Write-Output ($head + $body + $tail + ' x=' + [Math]::Min(9999, $omitted))
}
catch {
    # Something on this device is not as expected. The line still says when the script ran.
    Write-Output ('TV1 t=' + [DateTime]::UtcNow.ToString('yyyyMMddHHmm', $Inv) + ' v=' + $Version + ' c=XXX h=0 x=0')
}
exit 0
";
    }
}
