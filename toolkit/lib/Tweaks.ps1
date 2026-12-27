# Tweak engine: every change is described as data, its prior state is written to a ledger
# before it is touched, and rollback replays the ledger. Supported types:
#   registry   { path, name, kind (DWord|QWord|String), value }   value null = value must be absent
#   power      { sub, setting, ac, dc }                            active scheme; null side = untouched
#   netadapter { keyword, value }                                  first physical adapter that is up
#   task       { taskPath, taskName, enabled }

function Get-TweakState($t) {
    switch ($t.type) {
        'registry' {
            try {
                $k = Get-Item -Path $t.path -ErrorAction Stop
                if ($k.GetValueNames() -contains $t.name) {
                    return @{ exists = $true; value = $k.GetValue($t.name, $null, 'DoNotExpandEnvironmentNames'); kind = "$($k.GetValueKind($t.name))" }
                }
            } catch { }
            return @{ exists = $false; value = $null; kind = $null }
        }
        'power' {
            $s = Get-PowerSetting (Get-ActiveSchemeGuid) $t.sub $t.setting
            if (-not $s) { throw "Power setting $($t.sub)/$($t.setting) not available on this system." }
            return @{ ac = $s.ac; dc = $s.dc; scheme = (Get-ActiveSchemeGuid) }
        }
        'netadapter' {
            $n = Get-NetAdapter -Physical | Where-Object Status -eq 'Up' | Select-Object -First 1
            $p = Get-NetAdapterAdvancedProperty -Name $n.Name -RegistryKeyword $t.keyword -ErrorAction Stop
            return @{ value = "$($p.RegistryValue | Select-Object -First 1)"; adapter = $n.InterfaceDescription }
        }
        'task' {
            $x = Get-ScheduledTask -TaskPath $t.taskPath -TaskName $t.taskName -ErrorAction Stop
            return @{ enabled = ($x.State -ne 'Disabled') }
        }
        default { throw "Unknown tweak type '$($t.type)'" }
    }
}

function Get-DesiredState($t) {
    switch ($t.type) {
        'registry' { if ($null -eq $t.value) { @{ exists = $false; value = $null; kind = $null } } else { @{ exists = $true; value = $t.value; kind = $t.kind } } }
        'power' { @{ ac = $t.ac; dc = $t.dc } }
        'netadapter' { @{ value = "$($t.value)" } }
        'task' { @{ enabled = [bool]$t.enabled } }
    }
}

function Test-StateMatch($t, $current, $desired) {
    switch ($t.type) {
        'registry' { if (-not $desired.exists) { -not $current.exists } else { $current.exists -and "$($current.value)" -eq "$($desired.value)" } }
        'power' { ($null -eq $desired.ac -or $current.ac -eq $desired.ac) -and ($null -eq $desired.dc -or $current.dc -eq $desired.dc) }
        'netadapter' { $current.value -eq $desired.value }
        'task' { $current.enabled -eq $desired.enabled }
    }
}

function Set-TweakState($t, $state) {
    switch ($t.type) {
        'registry' {
            if (-not $state.exists) { Remove-ItemProperty -Path $t.path -Name $t.name -ErrorAction SilentlyContinue; return }
            if (-not (Test-Path $t.path)) { New-Item -Path $t.path -Force | Out-Null }
            $v = if ($state.kind -eq 'DWord') { [int]$state.value } elseif ($state.kind -eq 'QWord') { [long]$state.value } else { $state.value }
            New-ItemProperty -Path $t.path -Name $t.name -PropertyType $state.kind -Value $v -Force | Out-Null
        }
        'power' {
            $s = if ($state.scheme) { $state.scheme } else { Get-ActiveSchemeGuid }
            if ($null -ne $state.ac) { powercfg /setacvalueindex $s $t.sub $t.setting $state.ac | Out-Null }
            if ($null -ne $state.dc) { powercfg /setdcvalueindex $s $t.sub $t.setting $state.dc | Out-Null }
            # Re-activating the scheme makes the new indexes take effect immediately.
            if ($s -eq (Get-ActiveSchemeGuid)) { powercfg /setactive $s | Out-Null }
        }
        'netadapter' {
            $n = Get-NetAdapter -Physical | Where-Object Status -eq 'Up' | Select-Object -First 1
            Set-NetAdapterAdvancedProperty -Name $n.Name -RegistryKeyword $t.keyword -RegistryValue $state.value -ErrorAction Stop
        }
        'task' {
            if ($state.enabled) { Enable-ScheduledTask -TaskPath $t.taskPath -TaskName $t.taskName | Out-Null }
            else { Disable-ScheduledTask -TaskPath $t.taskPath -TaskName $t.taskName | Out-Null }
        }
    }
}

function Get-LedgerPath([string]$ProfileName) { Join-Path (Get-StateDir $ProfileName) 'ledger.json' }

function Read-Ledger([string]$Path) {
    if (Test-Path $Path) { @((Read-Json $Path).entries) } else { @() }
}

# Not passed through Protect-Text: rollback needs exact registry paths and values.
function Write-Ledger([string]$Path, $Entries, [string]$ProfileName) {
    $o = [ordered]@{ profile = $ProfileName; updated = (Get-Date).ToString('yyyy-MM-dd HH:mm:ss'); entries = @($Entries) }
    [IO.File]::WriteAllText($Path, ($o | ConvertTo-Json -Depth 8), (New-Object Text.UTF8Encoding $false))
}

function Select-Tweaks($Profile, [string[]]$Only) {
    if ($Only) {
        $sel = @($Profile.tweaks | Where-Object { $Only -contains $_.id })
        $missing = @($Only | Where-Object { $_ -notin $sel.id })
        if ($missing) { throw "Unknown tweak id(s): $($missing -join ', ')" }
        $sel
    } else { @($Profile.tweaks | Where-Object { $_.status -in 'validated', 'baseline' }) }
}

function Show-Plan($Profile) {
    foreach ($t in $Profile.tweaks) {
        $cur = try { Get-TweakState $t } catch { $null }
        $state = if (-not $cur) { 'unavailable' } elseif (Test-StateMatch $t $cur (Get-DesiredState $t)) { 'in effect' } else { 'not in effect' }
        '{0,-34} {1,-10} {2,-14} risk={3,-6} needs={4}' -f $t.id, $t.status, $state, $t.risk, $t.requires
    }
}

function Invoke-Apply($Profile, [string[]]$Only, [switch]$NoRestorePoint, [switch]$Force) {
    if (-not (Test-Admin)) { throw 'apply needs an elevated PowerShell.' }
    $sel = Select-Tweaks $Profile $Only
    $blocked = @($sel | Where-Object { $_.status -eq 'rejected' -or $_.risk -eq 'high' })
    if ($blocked -and -not $Force) { throw "Refusing rejected/high-risk tweak(s) without -Force: $($blocked.id -join ', ')" }
    if (-not $sel) { Write-Host 'Nothing to apply (no validated tweaks; use -Only <id> to test a candidate).'; return }
    if (-not $NoRestorePoint) {
        # Best effort: Windows allows one restore point per 24 h (it only warns when throttled) and it may be turned off.
        try {
            Checkpoint-Computer -Description "WinTune $($Profile.name)" -RestorePointType MODIFY_SETTINGS -ErrorAction Stop -WarningVariable rpWarn -WarningAction SilentlyContinue
            if ($rpWarn) { Write-Warning 'No new restore point: one was already created in the last 24 hours. The ledger still records every change.' } else { Write-Host 'Restore point created.' }
        }
        catch { Write-Warning "No restore point created: $($_.Exception.Message)" }
    }
    $lp = Get-LedgerPath $Profile.name
    $ledger = @(Read-Ledger $lp)
    foreach ($t in $sel) {
        try {
            $before = Get-TweakState $t; $want = Get-DesiredState $t
            if (Test-StateMatch $t $before $want) { Write-Host "= $($t.id): already in effect"; continue }
            # Keep the oldest recorded state so repeated applies never overwrite the true original.
            if (-not ($ledger | Where-Object id -eq $t.id)) {
                $ledger += [pscustomobject]@{ id = $t.id; appliedAt = (Get-Date).ToString('yyyy-MM-dd HH:mm:ss'); tweak = $t; before = $before }
                Write-Ledger $lp $ledger $Profile.name
            }
            Set-TweakState $t $want
            $after = Get-TweakState $t
            if (Test-StateMatch $t $after $want) { Write-Host "+ $($t.id): applied (requires: $($t.requires))" }
            else { Write-Warning "$($t.id): set but read-back does not match" }
        } catch { Write-Warning "$($t.id): failed - $($_.Exception.Message)" }
    }
}

function Invoke-Verify($Profile, [string[]]$Only) {
    $bad = 0
    foreach ($t in (Select-Tweaks $Profile $Only)) {
        try {
            if (Test-StateMatch $t (Get-TweakState $t) (Get-DesiredState $t)) { Write-Host "OK   $($t.id)" } else { Write-Host "DIFF $($t.id)"; $bad++ }
        } catch { Write-Host "ERR  $($t.id): $($_.Exception.Message)"; $bad++ }
    }
    $ledger = @(Read-Ledger (Get-LedgerPath $Profile.name))
    Write-Host "Ledger: $($ledger.Count) change(s) recorded for rollback$(if ($ledger) { ': ' + ($ledger.id -join ', ') })"
    $bad
}

function Invoke-Rollback([string]$ProfileName, [string[]]$Only, [string]$LedgerFile) {
    if (-not (Test-Admin)) { throw 'rollback needs an elevated PowerShell.' }
    $lp = if ($LedgerFile) { $LedgerFile } else { Get-LedgerPath $ProfileName }
    $ledger = @(Read-Ledger $lp)
    if (-not $ledger) { Write-Host "Nothing to roll back ($lp is empty or missing)."; return }
    $keep = @()
    for ($i = $ledger.Count - 1; $i -ge 0; $i--) {
        $e = $ledger[$i]
        if ($Only -and $Only -notcontains $e.id) { $keep = , $e + $keep; continue }
        try {
            Set-TweakState $e.tweak $e.before
            $now = Get-TweakState $e.tweak
            if (Test-StateMatch $e.tweak $now $e.before) { Write-Host "- $($e.id): restored" }
            else { Write-Warning "$($e.id): restore read-back differs"; $keep = , $e + $keep }
        } catch { Write-Warning "$($e.id): rollback failed - $($_.Exception.Message)"; $keep = , $e + $keep }
    }
    # An external rollback package is left untouched; the live ledger shrinks as entries are restored.
    if (-not $LedgerFile) { Write-Ledger $lp $keep $ProfileName }
}

function Export-RollbackPackage([string]$ProfileName) {
    $lp = Get-LedgerPath $ProfileName
    if (-not (Test-Path $lp)) { Write-Host 'No ledger yet; nothing to export.'; return }
    $dst = Join-Path (Get-RepoRoot) "profiles\$ProfileName\rollback\ledger-$((Get-Date).ToString('yyyyMMdd-HHmmss')).json"
    New-Item -ItemType Directory -Path (Split-Path $dst) -Force | Out-Null
    Copy-Item $lp $dst
    Write-Host "Rollback package: $dst"
}
