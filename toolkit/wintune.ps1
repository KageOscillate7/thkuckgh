<#
.SYNOPSIS
  WinTune: audit, benchmark, apply, verify and roll back per-system Windows tuning profiles.
.EXAMPLE
  .\wintune.ps1 -Mode audit   -Profile system-b-desktop
  .\wintune.ps1 -Mode bench   -Profile system-b-desktop -Tests cpu,mem,idle,dpc,net -Label baseline
  .\wintune.ps1 -Mode bench   -Profile system-b-desktop -Tests frames -Process cs2.exe -Seconds 60 -Label cs2-baseline
  .\wintune.ps1 -Mode compare -A out\...\bench.json -B out\...\bench.json
  .\wintune.ps1 -Mode plan    -Profile system-b-desktop
  .\wintune.ps1 -Mode apply   -Profile system-b-desktop [-Only id1,id2]
  .\wintune.ps1 -Mode verify  -Profile system-b-desktop
  .\wintune.ps1 -Mode rollback -Profile system-b-desktop [-Only id1] [-LedgerFile path]
  .\wintune.ps1 -Mode export-rollback -Profile system-b-desktop
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidateSet('audit', 'bench', 'compare', 'plan', 'apply', 'verify', 'rollback', 'export-rollback')][string]$Mode,
    [string]$Profile,
    [string[]]$Tests = @('cpu', 'mem', 'idle', 'dpc', 'gpu', 'net'),
    [int]$Runs = 3,
    [int]$Seconds = 30,
    [string]$Label,
    [string]$Process,
    [string]$PresentMon,
    [string[]]$Only,
    [string]$LedgerFile,
    [string]$A,
    [string]$B,
    [switch]$NoRestorePoint,
    [switch]$Force
)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\lib\Common.ps1"
. "$PSScriptRoot\lib\Audit.ps1"
. "$PSScriptRoot\lib\Bench.ps1"
. "$PSScriptRoot\lib\Tweaks.ps1"

if ($Mode -eq 'compare') { Compare-Bench $A $B; return }
if (-not $Profile) { throw '-Profile is required (system-a-loq or system-b-desktop).' }
$p = Get-WtProfile $Profile
Assert-ProfileMatch $p -Force:$Force

switch ($Mode) {
    'audit' { Invoke-Audit $p.name $Label | Out-Null }
    'bench' { Invoke-Bench $p.name $Tests $Runs $Seconds $Label $Process $PresentMon | Out-Null }
    'plan' { Show-Plan $p }
    'apply' { Invoke-Apply $p $Only -NoRestorePoint:$NoRestorePoint -Force:$Force }
    'verify' { $bad = Invoke-Verify $p $Only; if ($bad) { exit 1 } }
    'rollback' { Invoke-Rollback $p.name $Only $LedgerFile }
    'export-rollback' { Export-RollbackPackage $p.name }
}
