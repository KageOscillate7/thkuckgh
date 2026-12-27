# Interactive menu around wintune.ps1, started by WinTune.bat. ASCII only (see Common.ps1).
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\lib\Common.ps1"
. "$PSScriptRoot\lib\Tweaks.ps1"
$wt = Join-Path $PSScriptRoot 'wintune.ps1'
$root = Get-RepoRoot

function Find-LocalProfile {
    foreach ($d in Get-ChildItem (Join-Path $root 'profiles') -Directory) {
        try { $p = Get-WtProfile $d.Name; Assert-ProfileMatch $p; return $p } catch { }
    }
    $null
}

function Wait-Key { Write-Host ''; [void](Read-Host 'Press Enter to return to the menu') }

function Invoke-Wt([hashtable]$Params) {
    $Params.Profile = $prof.name
    try { & $wt @Params } catch { Write-Host "Error: $($_.Exception.Message)" -ForegroundColor Red }
}

function Confirm-Action([string]$Question) { (Read-Host "$Question (y/n)") -match '^(y|yes)$' }

# Returns the chosen item, or $null when the user enters nothing or something invalid.
function Read-Pick($Items, [string]$Prompt) {
    $items = @($Items)
    $r = Read-Host "$Prompt (1-$($items.Count), Enter to cancel)"
    $n = 0
    if ([int]::TryParse($r, [ref]$n) -and $n -ge 1 -and $n -le $items.Count) { $items[$n - 1] } else { $null }
}

function Get-Applied { @(Read-Ledger (Get-LedgerPath $prof.name)) }

function Get-TweakRows {
    $applied = @(Get-Applied | ForEach-Object { $_.id })
    foreach ($t in $prof.tweaks) {
        $on = $null
        try { $on = Test-StateMatch $t (Get-TweakState $t) (Get-DesiredState $t) } catch { }
        [pscustomobject]@{ tweak = $t; on = $on; byTool = ($applied -contains $t.id) }
    }
}

function Show-Tweaks($Rows) {
    $i = 0
    Write-Host ('  {0,-3} {1,-5} {2,-32} {3,-10} {4,-7} {5}' -f '#', 'State', 'Tweak', 'Status', 'Risk', 'Needs')
    foreach ($r in $Rows) {
        $i++
        $state = if ($null -eq $r.on) { 'n/a' } elseif ($r.on) { 'ON' } else { 'off' }
        $color = if ($r.on) { 'Green' } elseif ($r.tweak.status -eq 'rejected') { 'DarkGray' } else { 'Gray' }
        $mark = if ($r.byTool) { ' *' } else { '' }
        Write-Host ('  {0,-3} {1,-5} {2,-32} {3,-10} {4,-7} {5}{6}' -f $i, $state, $r.tweak.id, $r.tweak.status, $r.tweak.risk, $r.tweak.requires, $mark) -ForegroundColor $color
    }
    Write-Host ''
    Write-Host '  * = changed by this tool, can be turned off again.  n/a = not available on this PC.'
    Write-Host '  baseline = already correct, validated = proven here, candidate = untested, rejected = no use here.'
}

function Enable-Tweak {
    $rows = @(Get-TweakRows | Where-Object { $_.on -eq $false -and $_.tweak.status -ne 'rejected' })
    if (-not $rows) { Write-Host 'Nothing to turn on: every usable tweak is already in effect.'; return }
    Show-Tweaks $rows
    $r = Read-Pick $rows 'Turn on which tweak'
    if (-not $r) { return }
    $t = $r.tweak
    Write-Host ''
    Write-Host "  $($t.id)" -ForegroundColor Cyan
    Write-Host "  $($t.rationale)"
    Write-Host "  Risk: $($t.risk).  Needs: $($t.requires).  Status: $($t.status)."
    if ($t.type -eq 'netadapter') { Write-Host '  The network connection will drop for a few seconds.' -ForegroundColor Yellow }
    if (-not (Confirm-Action 'Apply it now? The original value is saved first')) { return }
    Invoke-Wt @{ Mode = 'apply'; Only = $t.id }
    if ($t.requires -eq 'reboot') { Write-Host 'Restart Windows for this change to take effect.' -ForegroundColor Yellow }
}

function Disable-Tweak {
    $applied = Get-Applied
    if (-not $applied) { Write-Host 'This tool has not changed anything, so there is nothing to turn off.'; return }
    $i = 0
    foreach ($e in $applied) { $i++; Write-Host ('  {0,-3} {1,-32} applied {2}' -f $i, $e.id, $e.appliedAt) }
    $e = Read-Pick $applied 'Restore the original value of which tweak'
    if (-not $e) { return }
    Invoke-Wt @{ Mode = 'rollback'; Only = $e.id }
    if ($e.tweak.requires -eq 'reboot') { Write-Host 'Restart Windows for the original value to take effect.' -ForegroundColor Yellow }
}

function Undo-All {
    $applied = Get-Applied
    if (-not $applied) { Write-Host 'This tool has not changed anything, so there is nothing to undo.'; return }
    Write-Host "This restores the original value of: $(($applied | ForEach-Object { $_.id }) -join ', ')"
    if (Confirm-Action 'Undo all of them') { Invoke-Wt @{ Mode = 'rollback' } }
}

function Read-Label([string]$Default) {
    $l = (Read-Host "Name for this run (Enter = $Default)") -replace '[^\w-]', ''
    if ($l) { $l } else { $Default }
}

function Start-SystemBench {
    Write-Host 'Measures CPU, memory, background load and driver latency. Takes about 4 minutes.'
    Write-Host 'For a fair result close other programs and do not use the PC while it runs.'
    $label = Read-Label 'run'
    Invoke-Wt @{ Mode = 'bench'; Tests = @('cpu', 'mem', 'idle', 'dpc'); Label = $label }
}

function Start-GameBench {
    $pm = Get-Command PresentMon -ErrorAction SilentlyContinue
    if (-not $pm) { $pm = Get-ChildItem (Join-Path $root 'tools') -Filter 'PresentMon*.exe' -ErrorAction SilentlyContinue | Select-Object -First 1 }
    if (-not $pm) {
        Write-Host 'PresentMon is not installed.' -ForegroundColor Yellow
        Write-Host 'Download the console exe (PresentMon-x.y.z-x64.exe) from'
        Write-Host '  https://github.com/GameTechDev/PresentMon/releases'
        Write-Host "and put it in $(Join-Path $root 'tools'), then choose this option again."
        return
    }
    Write-Host 'Start the game first and stay in a scene you can repeat (same map, same spot).'
    $proc = Read-Host 'Game process name, for example cs2.exe (Enter to cancel)'
    if (-not $proc) { return }
    $secs = 0
    if (-not [int]::TryParse((Read-Host 'Seconds to record (Enter = 60)'), [ref]$secs) -or $secs -lt 10) { $secs = 60 }
    $label = Read-Label 'game'
    Write-Host "Recording $proc for $secs seconds. Switch to the game now."
    Invoke-Wt @{ Mode = 'bench'; Tests = @('frames'); Process = $proc; Seconds = $secs; Label = $label }
}

function Compare-Runs {
    $dir = Join-Path $root "out\$($prof.name)\bench"
    $runs = @(Get-ChildItem $dir -Directory -ErrorAction SilentlyContinue | Where-Object { Test-Path (Join-Path $_.FullName 'bench.json') } | Sort-Object Name -Descending | Select-Object -First 15)
    if ($runs.Count -lt 2) { Write-Host 'Two benchmark runs are needed. Run a benchmark before and after a change.'; return }
    $i = 0
    foreach ($r in $runs) { $i++; Write-Host ('  {0,-3} {1}' -f $i, $r.Name) }
    $a = Read-Pick $runs 'BEFORE run'
    if (-not $a) { return }
    $b = Read-Pick $runs 'AFTER run'
    if (-not $b) { return }
    Write-Host ''
    try { & $wt -Mode compare -A (Join-Path $a.FullName 'bench.json') -B (Join-Path $b.FullName 'bench.json') }
    catch { Write-Host "Error: $($_.Exception.Message)" -ForegroundColor Red }
    Write-Host ''
    Write-Host 'A delta smaller than the spread columns, or than two runs with no change, is noise.'
}

function Open-Results {
    $d = Join-Path $root 'out'
    if (-not (Test-Path $d)) { New-Item -ItemType Directory -Path $d | Out-Null }
    Start-Process explorer.exe $d
}

$isAdmin = Test-Admin
$prof = Find-LocalProfile
if (-not $prof) {
    Write-Host 'This PC does not match any profile in the profiles folder, so nothing can be managed here.' -ForegroundColor Red
    Wait-Key; exit 1
}

while ($true) {
    # Clear-Host throws when output is redirected.
    try { Clear-Host } catch { }
    Write-Host ''
    Write-Host '  WinTune' -ForegroundColor Cyan
    Write-Host "  $($prof.description)"
    Write-Host "  Profile: $($prof.name)    Settings changed by this tool: $(@(Get-Applied).Count)"
    if (-not $isAdmin) { Write-Host '  Not running as administrator: viewing only. Start WinTune.bat to change or measure.' -ForegroundColor Yellow }
    Write-Host ''
    Write-Host '  Tweaks'
    Write-Host '    1  Show tweaks and their state'
    Write-Host '    2  Turn a tweak ON'
    Write-Host '    3  Turn a tweak OFF (restore the original value)'
    Write-Host '    4  Undo ALL changes made by this tool'
    Write-Host '    5  Check that settings are still in place'
    Write-Host '  Measure'
    Write-Host '    6  Audit this PC (hardware, drivers, Windows settings)'
    Write-Host '    7  Benchmark the system'
    Write-Host '    8  Benchmark a game (FPS and frame times)'
    Write-Host '    9  Compare two benchmark runs'
    Write-Host '  Other'
    Write-Host '    S  Save a rollback package'
    Write-Host '    O  Open the results folder'
    Write-Host '    Q  Quit'
    Write-Host ''
    $c = Read-Host '  Choose'
    # Redirected input that has run out returns $null; stop instead of looping forever.
    if ($null -eq $c) { break }
    $c = $c.Trim().ToUpper()
    if ($c -eq 'Q') { break }
    Write-Host ''
    switch ($c) {
        '1' { Show-Tweaks @(Get-TweakRows) }
        '2' { Enable-Tweak }
        '3' { Disable-Tweak }
        '4' { Undo-All }
        '5' { Invoke-Wt @{ Mode = 'verify' } }
        '6' { Invoke-Wt @{ Mode = 'audit' } }
        '7' { Start-SystemBench }
        '8' { Start-GameBench }
        '9' { Compare-Runs }
        'S' { Invoke-Wt @{ Mode = 'export-rollback' } }
        'O' { Open-Results }
        default { Write-Host 'Unknown choice.' }
    }
    Wait-Key
}
