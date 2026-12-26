# Shared helpers. ASCII only: Windows PowerShell 5.1 reads BOM-less files as ANSI.
$script:Inv = [Globalization.CultureInfo]::InvariantCulture

function Test-Admin {
    $p = [Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()
    $p.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
}

function Get-RepoRoot { Split-Path -Parent (Split-Path -Parent $PSScriptRoot) }

function Get-WtProfile([string]$Name) {
    $f = Join-Path (Get-RepoRoot) "profiles\$Name\profile.json"
    if (-not (Test-Path $f)) { throw "Profile not found: $f" }
    Get-Content $f -Raw -Encoding UTF8 | ConvertFrom-Json
}

# Refuse to run a profile on hardware it was not written for.
function Assert-ProfileMatch($Profile, [switch]$Force) {
    $cs = Get-CimInstance Win32_ComputerSystem
    $cpu = (Get-CimInstance Win32_Processor | Select-Object -First 1).Name
    $id = "$($cs.Manufacturer) $($cs.Model) | $cpu"
    if ($id -notmatch $Profile.match.systemRegex -or $id -notmatch $Profile.match.cpuRegex) {
        if ($Force) { Write-Warning "Hardware '$id' does not match profile '$($Profile.name)' (forced)." }
        else { throw "Hardware '$id' does not match profile '$($Profile.name)'. Use -Force to override." }
    }
}

function Get-StateDir([string]$ProfileName) {
    $d = Join-Path $env:ProgramData "WinTune\$ProfileName"
    if (-not (Test-Path $d)) { New-Item -ItemType Directory -Path $d -Force | Out-Null }
    $d
}

function New-OutDir([string]$ProfileName, [string]$Kind, [string]$Label) {
    $stamp = (Get-Date).ToString('yyyyMMdd-HHmmss')
    $name = if ($Label) { "$stamp-$Label" } else { $stamp }
    $d = Join-Path (Get-RepoRoot) "out\$ProfileName\$Kind\$name"
    New-Item -ItemType Directory -Path $d -Force | Out-Null
    $d
}

# The repository may be public: strip identifiers before anything is written to disk.
function Protect-Text([string]$Text) {
    if (-not $Text) { return $Text }
    $t = $Text
    foreach ($s in @($env:USERNAME, $env:COMPUTERNAME)) {
        if ($s -and $s.Length -ge 3) { $t = $t -ireplace [regex]::Escape($s), '<redacted>' }
    }
    $t = $t -replace 'S-1-5-21-[\d-]+', 'S-1-5-21-<redacted>'
    $t = $t -replace '\b([0-9A-Fa-f]{2}[:-]){5}[0-9A-Fa-f]{2}\b', '<mac>'
    $t
}

function Save-Json($Object, [string]$Path) {
    $json = $Object | ConvertTo-Json -Depth 12
    [IO.File]::WriteAllText($Path, (Protect-Text $json), (New-Object Text.UTF8Encoding $false))
}

function Save-Text([string]$Text, [string]$Path) {
    [IO.File]::WriteAllText($Path, (Protect-Text $Text), (New-Object Text.UTF8Encoding $false))
}

function Read-Json([string]$Path) { Get-Content $Path -Raw -Encoding UTF8 | ConvertFrom-Json }

function Get-Median([double[]]$v) {
    if (-not $v -or $v.Count -eq 0) { return $null }
    $s = @($v | Sort-Object)
    $n = $s.Count
    if ($n % 2) { [double]$s[($n - 1) / 2] } else { ([double]$s[$n / 2 - 1] + [double]$s[$n / 2]) / 2 }
}

function Get-Percentile([double[]]$v, [double]$p) {
    $s = @($v | Sort-Object)
    if ($s.Count -eq 0) { return $null }
    $i = [math]::Min($s.Count - 1, [math]::Max(0, [int][math]::Ceiling($p / 100 * $s.Count) - 1))
    [double]$s[$i]
}

function Format-Num($n, [int]$digits = 2) {
    if ($null -eq $n) { return 'n/a' }
    ([double]$n).ToString("F$digits", $script:Inv)
}

# Seconds since last keyboard/mouse input; benchmarks record it as a test condition.
function Get-UserIdleSeconds {
    try {
        if (-not ('WtIdle' -as [type])) {
            Add-Type 'using System;using System.Runtime.InteropServices;public class WtIdle{[StructLayout(LayoutKind.Sequential)]public struct L{public uint cb;public uint t;}[DllImport("user32.dll")]public static extern bool GetLastInputInfo(ref L l);public static uint Get(){L l=new L();l.cb=8;GetLastInputInfo(ref l);return ((uint)Environment.TickCount-l.t)/1000;}}'
        }
        [int][WtIdle]::Get()
    } catch { $null }
}

function Get-ActiveSchemeGuid {
    ([regex]::Match((powercfg /getactivescheme | Out-String), '[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}')).Value
}

# Returns @{ac=..;dc=..}; parses hex indexes only because powercfg text is localized.
function Get-PowerSetting([string]$Scheme, [string]$Sub, [string]$Setting) {
    $out = powercfg /qh $Scheme $Sub $Setting 2>$null
    $hex = @($out | ForEach-Object { if ($_ -match '(0x[0-9a-fA-F]{8})\s*$') { $Matches[1] } })
    if ($hex.Count -lt 2) { return $null }
    @{ ac = [Convert]::ToInt64($hex[-2], 16); dc = [Convert]::ToInt64($hex[-1], 16) }
}
