# Benchmarks. Each test returns a flat hashtable of numeric metrics; conditions are recorded
# alongside so runs can be compared honestly. Nothing here changes persistent system state.

function Get-WinsatMetrics([string]$Assessment, [string[]]$ExtraArgs) {
    $f = Join-Path $env:TEMP "wt-winsat-$Assessment.xml"
    Remove-Item $f -ErrorAction SilentlyContinue
    & winsat $Assessment @ExtraArgs -xml $f 2>&1 | Out-Null
    $m = @{}
    if (-not (Test-Path $f)) { return $m }
    [xml]$x = Get-Content $f
    foreach ($sec in $x.WinSAT.Metrics.ChildNodes) {
        foreach ($n in $sec.ChildNodes) {
            $v = 0.0
            if ($n.NodeType -eq 'Element' -and [double]::TryParse($n.InnerText, [Globalization.NumberStyles]::Float, $script:Inv, [ref]$v) -and $v -ne 0) {
                $kind = if ($n.Attributes['kind']) { '.' + ($n.Attributes['kind'].Value -replace '\s', '') } else { '' }
                $m["$($n.Name)$kind"] = $v
            }
        }
    }
    $m
}

function Test-Cpu { Get-WinsatMetrics 'cpuformal' }
function Test-Mem { Get-WinsatMetrics 'mem' }
function Test-Disk { Get-WinsatMetrics 'diskformal' }

# Background load while nothing is being benchmarked.
function Test-Idle([int]$Seconds = 30) {
    $cpu = @(); $dpc = @(); $isr = @(); $ctx = @(); $intr = @()
    for ($i = 0; $i -lt $Seconds; $i += 2) {
        $p = Get-CimInstance Win32_PerfFormattedData_PerfOS_Processor -Filter "Name='_Total'"
        $s = Get-CimInstance Win32_PerfFormattedData_PerfOS_System
        $cpu += [double]$p.PercentProcessorTime; $dpc += [double]$p.PercentDPCTime; $isr += [double]$p.PercentInterruptTime
        $intr += [double]$p.InterruptsPersec; $ctx += [double]$s.ContextSwitchesPersec
        Start-Sleep -Seconds 2
    }
    $os = Get-CimInstance Win32_OperatingSystem
    @{
        cpuPctAvg = ($cpu | Measure-Object -Average).Average; cpuPctMax = ($cpu | Measure-Object -Maximum).Maximum
        dpcPctAvg = ($dpc | Measure-Object -Average).Average; isrPctAvg = ($isr | Measure-Object -Average).Average
        interruptsPerSec = (Get-Median $intr); contextSwitchesPerSec = (Get-Median $ctx)
        processes = @(Get-Process).Count
        memUsedGB = [math]::Round(($os.TotalVisibleMemorySize - $os.FreePhysicalMemory) / 1MB, 2)
        commitGB = [math]::Round(($os.TotalVirtualMemorySize - $os.FreeVirtualMemory) / 1MB, 2)
    }
}

function Find-Xperf {
    $c = Get-Command xperf -ErrorAction SilentlyContinue
    if ($c) { return $c.Source }
    $p = "${env:ProgramFiles(x86)}\Windows Kits\10\Windows Performance Toolkit\xperf.exe"
    if (Test-Path $p) { $p } else { $null }
}

# Parses the text report of "xperf -a dpcisr" (bucketed histograms, so maxima are bucket upper bounds).
function ConvertFrom-DpcIsrReport([string[]]$Lines) {
    $res = @{}; $section = $null; $cur = $null; $mods = @{}
    foreach ($l in $Lines) {
        if ($l -match '^\s*(DPC|Interrupt) Info') { $section = if ($Matches[1] -eq 'DPC') { 'dpc' } else { 'isr' }; $cur = $null; continue }
        if (-not $section) { continue }
        if ($l -match '^Total = (\d+) for module (\S+)') { $cur = "$section|$($Matches[2])"; $mods[$cur] = @{ count = [int]$Matches[1]; maxUs = 0 }; continue }
        if ($l -match '^Total = (\d+)\s*$') { $cur = "$section|*"; $res["${section}Count"] = [double]$Matches[1]; $res["${section}MaxBucketUs"] = 0.0; $res["${section}Over128us"] = 0.0; $res["${section}Over1000us"] = 0.0; continue }
        if ($cur -and $l -match '^Elapsed Time, >\s*(\d+) usecs AND <=\s*(\d+) usecs,\s*(\d+),') {
            $lo = [int]$Matches[1]; $hi = [int]$Matches[2]; $n = [int]$Matches[3]
            if ($n -le 0) { continue }
            if ($cur.EndsWith('|*')) {
                if ($hi -gt $res["${section}MaxBucketUs"]) { $res["${section}MaxBucketUs"] = [double]$hi }
                if ($lo -ge 128) { $res["${section}Over128us"] += $n }
                if ($lo -ge 1000) { $res["${section}Over1000us"] += $n }
            } elseif ($hi -gt $mods[$cur].maxUs) { $mods[$cur].maxUs = $hi }
        }
    }
    $worst = @($mods.GetEnumerator() | Sort-Object { $_.Value.maxUs }, { $_.Value.count } -Descending | Select-Object -First 6 | ForEach-Object { "$($_.Key) max<=$($_.Value.maxUs)us n=$($_.Value.count)" })
    @{ metrics = $res; worstModules = $worst }
}

function Test-Dpc([int]$Seconds = 30, [string]$OutDir) {
    $xp = Find-Xperf
    if (-not $xp) { Write-Warning 'xperf not found (install Windows Performance Toolkit); skipping DPC/ISR test.'; return @{} }
    $k = Join-Path $env:TEMP 'wt-kernel.etl'; $t = Join-Path $env:TEMP 'wt-trace.etl'; $r = Join-Path $env:TEMP 'wt-dpcisr.txt'
    & $xp -on PROC_THREAD+LOADER+DPC+INTERRUPT -f $k 2>&1 | Out-Null
    if ($LASTEXITCODE -ne 0) { Write-Warning 'Could not start kernel trace (another kernel logger running?).'; return @{} }
    Start-Sleep -Seconds $Seconds
    & $xp -d $t 2>&1 | Out-Null
    & $xp -i $t -o $r -a dpcisr 2>&1 | Out-Null
    $p = ConvertFrom-DpcIsrReport (Get-Content $r)
    # The ETL holds process names and paths; keep only the parsed numbers.
    Remove-Item $k, $t, $r -ErrorAction SilentlyContinue
    $m = $p.metrics
    foreach ($s in 'dpc', 'isr') { if ($m["${s}Count"]) { $m["${s}PerSec"] = [math]::Round($m["${s}Count"] / $Seconds, 1); $m.Remove("${s}Count") } }
    if ($OutDir) { Save-Text ($p.worstModules -join "`n") (Join-Path $OutDir 'dpc-worst-modules.txt') }
    $m
}

function Get-NvidiaSample {
    if (-not (Get-Command nvidia-smi -ErrorAction SilentlyContinue)) { return $null }
    $l = nvidia-smi --query-gpu=temperature.gpu,utilization.gpu,power.draw,clocks.gr,clocks.mem,memory.used,fan.speed --format=csv,noheader,nounits 2>$null | Select-Object -First 1
    if (-not $l) { return $null }
    $v = $l -split ',\s*' | ForEach-Object { $d = 0.0; if ([double]::TryParse($_, [Globalization.NumberStyles]::Float, $script:Inv, [ref]$d)) { $d } else { $null } }
    @{ tempC = $v[0]; utilPct = $v[1]; powerW = $v[2]; clockMHz = $v[3]; memClockMHz = $v[4]; vramMB = $v[5]; fanPct = $v[6] }
}

# GPU state over a window; meaningful under load only when a game/benchmark is running meanwhile.
function Test-Gpu([int]$Seconds = 20) {
    $s = @(); for ($i = 0; $i -lt $Seconds; $i += 2) { $x = Get-NvidiaSample; if ($x) { $s += $x }; Start-Sleep -Seconds 2 }
    if (-not $s) { return @{} }
    $m = @{}
    foreach ($k in 'tempC', 'utilPct', 'powerW', 'clockMHz', 'vramMB') {
        $vals = @($s | ForEach-Object { $_[$k] } | Where-Object { $null -ne $_ })
        if ($vals) { $m["$k.avg"] = ($vals | Measure-Object -Average).Average; $m["$k.max"] = ($vals | Measure-Object -Maximum).Maximum }
    }
    $m
}

function Test-Net([int]$Count = 50) {
    $gw = (Get-NetRoute -DestinationPrefix '0.0.0.0/0' -ErrorAction SilentlyContinue | Sort-Object RouteMetric | Select-Object -First 1).NextHop
    $m = @{}
    $targets = [ordered]@{ internet = '1.1.1.1' }
    if ($gw -and $gw -ne '0.0.0.0') { $targets['gateway'] = $gw }
    $ping = New-Object Net.NetworkInformation.Ping
    foreach ($name in $targets.Keys) {
        $rt = @(); $lost = 0
        for ($i = 0; $i -lt $Count; $i++) {
            try { $r = $ping.Send($targets[$name], 1000); if ($r.Status -eq 'Success') { $rt += [double]$r.RoundtripTime } else { $lost++ } } catch { $lost++ }
            Start-Sleep -Milliseconds 100
        }
        $m["ping.$name.lossPct"] = 100.0 * $lost / $Count
        if ($rt) {
            $m["ping.$name.avgMs"] = ($rt | Measure-Object -Average).Average
            $m["ping.$name.p95Ms"] = Get-Percentile $rt 95
            $j = @(); for ($i = 1; $i -lt $rt.Count; $i++) { $j += [math]::Abs($rt[$i] - $rt[$i - 1]) }
            if ($j) { $m["ping.$name.jitterMs"] = ($j | Measure-Object -Average).Average }
        }
    }
    if ($m['ping.internet.avgMs'] -lt 1 -and $m['ping.internet.lossPct'] -eq 0) { Write-Warning 'Internet ping under 1 ms: a VPN/tunnel is answering ICMP locally, so ping figures are not valid.'; $m['ping.tunnelSuspected'] = 1.0 }
    $nic = Get-NetAdapter -Physical -ErrorAction SilentlyContinue | Where-Object Status -eq 'Up' | Select-Object -First 1
    if ($nic) { $m['nic.linkMbps'] = [double]$nic.Speed / 1e6 }
    $m
}

function Find-PresentMon([string]$Path) {
    if ($Path -and (Test-Path $Path)) { return $Path }
    $c = Get-Command PresentMon -ErrorAction SilentlyContinue
    if ($c) { return $c.Source }
    $t = Get-ChildItem (Join-Path (Get-RepoRoot) 'tools') -Filter 'PresentMon*.exe' -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($t) { $t.FullName } else { $null }
}

function ConvertFrom-PresentMonCsv([string]$Csv) {
    $rows = Import-Csv $Csv
    if (-not $rows) { return @{} }
    $cols = $rows[0].PSObject.Properties.Name
    $ftCol = @('FrameTime', 'MsBetweenPresents', 'msBetweenPresents') | Where-Object { $cols -contains $_ } | Select-Object -First 1
    if (-not $ftCol) { return @{} }
    $num = { param($c) @($rows | ForEach-Object { $d = 0.0; if ([double]::TryParse($_.$c, [Globalization.NumberStyles]::Float, $script:Inv, [ref]$d) -and $d -gt 0) { $d } }) }
    $ft = & $num $ftCol
    if ($ft.Count -lt 10) { return @{} }
    $avg = ($ft | Measure-Object -Average).Average
    $sd = [math]::Sqrt((($ft | ForEach-Object { ($_ - $avg) * ($_ - $avg) }) | Measure-Object -Average).Average)
    $m = @{ 'frames.count' = [double]$ft.Count; 'frames.avgFps' = 1000 / $avg; 'frames.p1LowFps' = 1000 / (Get-Percentile $ft 99)
        'frames.p01LowFps' = 1000 / (Get-Percentile $ft 99.9); 'frames.frameTimeStdevMs' = $sd; 'frames.frameTimeP99Ms' = (Get-Percentile $ft 99)
    }
    # Software latency estimates reported by PresentMon when the app/driver exposes them.
    foreach ($c in 'DisplayLatency', 'MsUntilDisplayed', 'MsClickToPhotonLatency', 'MsAllInputToPhotonLatency', 'MsPCLatency', 'MsGPUBusy', 'MsCPUBusy') {
        if ($cols -contains $c) { $v = & $num $c; if ($v.Count -ge 5) { $m["frames.$c.avgMs"] = ($v | Measure-Object -Average).Average } }
    }
    $m
}

# Captures a running game with PresentMon. The game must already be in a repeatable scene.
function Test-Frames([string]$Process, [int]$Seconds = 60, [string]$PresentMon, [string]$OutDir) {
    $pm = Find-PresentMon $PresentMon
    if (-not $pm) { Write-Warning 'PresentMon not found. Put PresentMon-*.exe in tools\ or pass -PresentMon.'; return @{} }
    if (-not $Process) { Write-Warning 'frames test needs -Process <game.exe>.'; return @{} }
    $csv = Join-Path $env:TEMP 'wt-presentmon.csv'
    Remove-Item $csv -ErrorAction SilentlyContinue
    $job = Start-Job { param($s) $o = @(); for ($i = 0; $i -lt $s; $i += 2) { $o += (nvidia-smi --query-gpu=temperature.gpu,utilization.gpu,power.draw,clocks.gr --format=csv,noheader,nounits 2>$null | Select-Object -First 1); Start-Sleep 2 }; $o } -ArgumentList $Seconds
    & $pm --process_name $Process --timed $Seconds --terminate_after_timed --output_file $csv --no_console_stats --stop_existing_session 2>&1 | Out-Null
    $gpu = @(Receive-Job $job -Wait -AutoRemoveJob | Where-Object { $_ })
    if (-not (Test-Path $csv)) { Write-Warning "PresentMon wrote no data for $Process."; return @{} }
    $m = ConvertFrom-PresentMonCsv $csv
    Remove-Item $csv -ErrorAction SilentlyContinue
    if ($gpu) {
        $g = $gpu | ForEach-Object { , @($_ -split ',\s*' | ForEach-Object { [double]::Parse($_, $script:Inv) }) }
        $m['load.gpuTempMaxC'] = ($g | ForEach-Object { $_[0] } | Measure-Object -Maximum).Maximum
        $m['load.gpuUtilAvgPct'] = ($g | ForEach-Object { $_[1] } | Measure-Object -Average).Average
        $m['load.gpuPowerAvgW'] = ($g | ForEach-Object { $_[2] } | Measure-Object -Average).Average
        $m['load.gpuClockAvgMHz'] = ($g | ForEach-Object { $_[3] } | Measure-Object -Average).Average
    }
    $m
}

function Invoke-Bench([string]$ProfileName, [string[]]$Tests, [int]$Runs = 3, [int]$Seconds = 30, [string]$Label, [string]$Process, [string]$PresentMon) {
    if (-not (Test-Admin)) { throw 'Benchmarks need an elevated PowerShell (winsat, xperf, PresentMon).' }
    $dir = New-OutDir $ProfileName 'bench' $Label
    $os = Get-CimInstance Win32_OperatingSystem
    $cond = [ordered]@{
        taken = (Get-Date).ToString('yyyy-MM-dd HH:mm'); label = $Label; runs = $Runs
        userIdleSecondsAtStart = (Get-UserIdleSeconds)
        uptimeHours = [math]::Round(((Get-Date) - $os.LastBootUpTime).TotalHours, 1)
        powerScheme = (Get-ActiveSchemeGuid); processes = @(Get-Process).Count
        foregroundApps = @(Get-Process | Where-Object MainWindowTitle | ForEach-Object Name | Sort-Object -Unique)
        gpuAtStart = (Get-NvidiaSample)
    }
    $metrics = [ordered]@{}; $spread = [ordered]@{}
    foreach ($t in $Tests) {
        Write-Host "[$t]"
        # Short deterministic tests are repeated; long or time-windowed ones run once.
        $n = if ($t -in 'cpu', 'mem') { $Runs } else { 1 }
        $all = @()
        for ($i = 0; $i -lt $n; $i++) {
            $all += , $(switch ($t) {
                    'cpu' { Test-Cpu } 'mem' { Test-Mem } 'disk' { Test-Disk } 'idle' { Test-Idle $Seconds }
                    'dpc' { Test-Dpc $Seconds $dir } 'gpu' { Test-Gpu $Seconds } 'net' { Test-Net }
                    'frames' { Test-Frames $Process $Seconds $PresentMon $dir }
                    default { Write-Warning "Unknown test $t"; @{} }
                })
        }
        foreach ($k in ($all | ForEach-Object { $_.Keys } | Sort-Object -Unique)) {
            $vals = @($all | ForEach-Object { $_[$k] } | Where-Object { $null -ne $_ } | ForEach-Object { [double]$_ })
            if ($vals.Count -eq 0) { continue }
            $med = Get-Median $vals
            $metrics["$t.$k"] = [math]::Round($med, 3)
            if ($vals.Count -gt 1 -and $med -ne 0) { $spread["$t.$k"] = [math]::Round(100 * (($vals | Measure-Object -Maximum).Maximum - ($vals | Measure-Object -Minimum).Minimum) / [math]::Abs($med), 2) }
        }
    }
    $cond.userIdleSecondsAtEnd = (Get-UserIdleSeconds)
    $out = [ordered]@{ profile = $ProfileName; conditions = $cond; metrics = $metrics; spreadPct = $spread }
    Save-Json $out (Join-Path $dir 'bench.json')
    $L = @("# Bench $($cond.taken) ($ProfileName) label=$Label", '',
        "Conditions: runs=$Runs, user idle $($cond.userIdleSecondsAtStart)s -> $($cond.userIdleSecondsAtEnd)s, uptime $($cond.uptimeHours)h, $($cond.processes) processes, foreground: $($cond.foregroundApps -join ', ')", '',
        '| metric | median | run spread % |', '|---|---:|---:|')
    foreach ($k in $metrics.Keys) { $L += "| $k | $(Format-Num $metrics[$k] 3) | $(if ($spread.Contains($k)) { Format-Num $spread[$k] 2 } else { '-' }) |" }
    Save-Text ($L -join "`n") (Join-Path $dir 'summary.md')
    Write-Host "Bench written to $dir"
    $dir
}

function Compare-Bench([string]$A, [string]$B) {
    # Distinct local names: PowerShell variables are case-insensitive and $A, $B are typed [string].
    $ra = Read-Json $A; $rb = Read-Json $B
    $L = @("| metric | A ($($ra.conditions.label)) | B ($($rb.conditions.label)) | delta % | A spread % | B spread % |", '|---|---:|---:|---:|---:|---:|')
    foreach ($p in $ra.metrics.PSObject.Properties) {
        $bv = $rb.metrics.($p.Name)
        if ($null -eq $bv) { continue }
        $d = if ([double]$p.Value -ne 0) { Format-Num (100 * ([double]$bv - [double]$p.Value) / [math]::Abs([double]$p.Value)) 2 } else { 'n/a' }
        $L += "| $($p.Name) | $(Format-Num $p.Value 3) | $(Format-Num $bv 3) | $d | $(Format-Num $ra.spreadPct.($p.Name) 2) | $(Format-Num $rb.spreadPct.($p.Name) 2) |"
    }
    $L -join "`n"
}
