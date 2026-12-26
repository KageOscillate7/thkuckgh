# Read-only system audit. Nothing in this file changes system state.

function Get-RegVal([string]$Path, [string]$Name) {
    try { (Get-ItemProperty -Path $Path -Name $Name -ErrorAction Stop).$Name } catch { $null }
}

function Get-StartupItems {
    $approved = @{}
    foreach ($k in 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run',
        'HKLM:\Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run',
        'HKLM:\Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run32',
        'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\StartupFolder') {
        $p = Get-ItemProperty $k -ErrorAction SilentlyContinue
        if ($p) { $p.PSObject.Properties | Where-Object { $_.Value -is [byte[]] } | ForEach-Object { $approved[$_.Name] = ($_.Value[0] % 2 -eq 0) } }
    }
    $items = @()
    foreach ($k in 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run', 'HKLM:\Software\Microsoft\Windows\CurrentVersion\Run',
        'HKLM:\Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Run') {
        $p = Get-ItemProperty $k -ErrorAction SilentlyContinue
        if ($p) {
            $p.PSObject.Properties | Where-Object { $_.Name -notmatch '^PS' } | ForEach-Object {
                # First byte even (02/06) = enabled, odd (03) = disabled by the user; absent = enabled.
                $en = if ($approved.ContainsKey($_.Name)) { $approved[$_.Name] } else { $true }
                $items += [pscustomobject]@{ name = $_.Name; hive = $k.Substring(0, 4); enabled = $en }
            }
        }
    }
    $items
}

function Get-DisplayInfo {
    $names = @(Get-CimInstance -Namespace root\wmi WmiMonitorID -ErrorAction SilentlyContinue | ForEach-Object {
            (($_.UserFriendlyName | Where-Object { $_ } | ForEach-Object { [char]$_ }) -join '')
        })
    $modes = @()
    try {
        Add-Type -AssemblyName System.Windows.Forms
        if (-not ('WtDisp' -as [type])) {
            Add-Type 'using System;using System.Runtime.InteropServices;public class WtDisp{[StructLayout(LayoutKind.Sequential,CharSet=CharSet.Ansi)]public struct DM{[MarshalAs(UnmanagedType.ByValTStr,SizeConst=32)]public string n;public short sv;public short dv;public short sz;public short de;public int f;public int px;public int py;public int o;public int fo;public short c;public short d;public short y;public short tt;public short co;[MarshalAs(UnmanagedType.ByValTStr,SizeConst=32)]public string fn;public short lp;public int bpp;public int w;public int h;public int fl;public int hz;public int a;public int b;public int e;public int g;public int i;public int j;public int k;public int l;}[DllImport("user32.dll",CharSet=CharSet.Ansi)]public static extern bool EnumDisplaySettings(string dev,int mode,ref DM dm);public static string Get(string dev){DM d=new DM();d.sz=(short)Marshal.SizeOf(typeof(DM));if(!EnumDisplaySettings(dev,-1,ref d))return null;return d.w+"x"+d.h+"@"+d.hz;}}'
        }
        foreach ($s in [System.Windows.Forms.Screen]::AllScreens) {
            $modes += [pscustomobject]@{ primary = $s.Primary; mode = [WtDisp]::Get($s.DeviceName) }
        }
    } catch { }
    [pscustomobject]@{ monitorNames = $names; active = $modes }
}

function Get-GpuInfo {
    $gpus = @(Get-CimInstance Win32_VideoController | ForEach-Object { [pscustomobject]@{ name = $_.Name; driver = $_.DriverVersion; driverDate = "$($_.DriverDate)".Substring(0, [math]::Min(10, "$($_.DriverDate)".Length)) } })
    $nv = $null
    if (Get-Command nvidia-smi -ErrorAction SilentlyContinue) {
        $q = 'name,driver_version,temperature.gpu,utilization.gpu,memory.used,memory.total,power.draw,clocks.gr,clocks.mem,pcie.link.gen.current,pcie.link.gen.max,pcie.link.width.current'
        $line = (nvidia-smi --query-gpu=$q --format=csv,noheader,nounits 2>$null | Select-Object -First 1)
        if ($line) {
            $v = $line -split ',\s*'; $k = $q -split ','
            $nv = [ordered]@{}; for ($i = 0; $i -lt $k.Count; $i++) { $nv[$k[$i]] = $v[$i] }
        }
    }
    [pscustomobject]@{ adapters = $gpus; nvidia = $nv }
}

function Get-PowerInfo {
    $s = Get-ActiveSchemeGuid
    $q = [ordered]@{
        minProcessorState   = @('SUB_PROCESSOR', 'PROCTHROTTLEMIN')
        maxProcessorState   = @('SUB_PROCESSOR', 'PROCTHROTTLEMAX')
        coreParkingMinCores = @('SUB_PROCESSOR', 'CPMINCORES')
        boostMode           = @('SUB_PROCESSOR', 'PERFBOOSTMODE')
        epp                 = @('SUB_PROCESSOR', 'PERFEPP')
        heteroPolicy        = @('SUB_PROCESSOR', 'HETEROPOLICY')
        usbSelectiveSuspend = @('2a737441-1930-4402-8d77-b2bebba308a3', '48e6b7a6-50f5-4782-a5d4-53bb8f07e226')
        pcieAspm            = @('SUB_PCIEXPRESS', 'ASPM')
        diskIdleSeconds     = @('SUB_DISK', 'DISKIDLE')
    }
    $vals = [ordered]@{}
    foreach ($k in $q.Keys) { $vals[$k] = Get-PowerSetting $s $q[$k][0] $q[$k][1] }
    [pscustomobject]@{ activeScheme = $s; settings = $vals; fastStartup = (Get-RegVal 'HKLM:\SYSTEM\CurrentControlSet\Control\Session Manager\Power' 'HiberbootEnabled') }
}

function Get-NetInfo {
    @(Get-NetAdapter -Physical -ErrorAction SilentlyContinue | Where-Object Status -eq 'Up' | ForEach-Object {
            $adv = [ordered]@{}
            Get-NetAdapterAdvancedProperty -Name $_.Name -ErrorAction SilentlyContinue | Where-Object { $_.RegistryKeyword -ne 'NetworkAddress' } |
                ForEach-Object { $adv[$_.RegistryKeyword] = ($_.RegistryValue -join ',') }
            $st = Get-NetAdapterStatistics -Name $_.Name -ErrorAction SilentlyContinue
            [pscustomobject]@{ description = $_.InterfaceDescription; linkSpeed = $_.LinkSpeed; driver = $_.DriverVersion
                driverDate = $_.DriverDate; rxErrors = $st.ReceivedPacketErrors; rxDiscards = $st.ReceivedDiscardedPackets
                txErrors = $st.OutboundPacketErrors; advanced = $adv
            }
        })
}

function Get-SecurityInfo {
    $mp = Get-MpComputerStatus -ErrorAction SilentlyContinue
    $dg = Get-CimInstance -Namespace root\Microsoft\Windows\DeviceGuard Win32_DeviceGuard -ErrorAction SilentlyContinue
    $sb = try { Confirm-SecureBootUEFI -ErrorAction Stop } catch { $null }
    $tpm = try { (Get-Tpm -ErrorAction Stop).TpmReady } catch { $null }
    [pscustomobject]@{
        defenderRealtime = $mp.RealTimeProtectionEnabled; tamperProtection = $mp.IsTamperProtected
        secureBoot = $sb; tpmReady = $tpm
        vbsStatus = $dg.VirtualizationBasedSecurityStatus; vbsServicesRunning = @($dg.SecurityServicesRunning)
        memoryIntegrity = (Get-RegVal 'HKLM:\SYSTEM\CurrentControlSet\Control\DeviceGuard\Scenarios\HypervisorEnforcedCodeIntegrity' 'Enabled')
        hypervisorPresent = (Get-CimInstance Win32_ComputerSystem).HypervisorPresent
        uac = (Get-RegVal 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System' 'EnableLUA')
        systemRestoreEnabled = [bool](Get-RegVal 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\SystemRestore' 'RPSessionInterval')
    }
}

function Get-WindowsGamingInfo {
    [pscustomobject]@{
        gameMode = (Get-RegVal 'HKCU:\Software\Microsoft\GameBar' 'AutoGameModeEnabled')
        gameDvrEnabled = (Get-RegVal 'HKCU:\System\GameConfigStore' 'GameDVR_Enabled')
        appCapture = (Get-RegVal 'HKCU:\Software\Microsoft\Windows\CurrentVersion\GameDVR' 'AppCaptureEnabled')
        hagsHwSchMode = (Get-RegVal 'HKLM:\SYSTEM\CurrentControlSet\Control\GraphicsDrivers' 'HwSchMode')
        directXUserGlobal = (Get-RegVal 'HKCU:\Software\Microsoft\DirectX\UserGpuPreferences' 'DirectXUserGlobalSettings')
        mmcssSystemResponsiveness = (Get-RegVal 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile' 'SystemResponsiveness')
        mmcssNetworkThrottlingIndex = (Get-RegVal 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile' 'NetworkThrottlingIndex')
        win32PrioritySeparation = (Get-RegVal 'HKLM:\SYSTEM\CurrentControlSet\Control\PriorityControl' 'Win32PrioritySeparation')
        mouseAccel = @((Get-RegVal 'HKCU:\Control Panel\Mouse' 'MouseSpeed'), (Get-RegVal 'HKCU:\Control Panel\Mouse' 'MouseThreshold1'), (Get-RegVal 'HKCU:\Control Panel\Mouse' 'MouseThreshold2')) -join '/'
        virtualizationFeatures = @(try { (Get-WindowsOptionalFeature -Online -ErrorAction Stop | Where-Object { $_.State -eq 'Enabled' -and $_.FeatureName -match 'Hyper-V-All|VirtualMachinePlatform|Subsystem-Linux|Sandbox' }).FeatureName } catch { })
    }
}

function Get-BootTimes {
    try {
        @(Get-WinEvent -FilterHashtable @{ LogName = 'Microsoft-Windows-Diagnostics-Performance/Operational'; Id = 100 } -MaxEvents 5 -ErrorAction Stop | ForEach-Object {
                $x = [xml]$_.ToXml(); $d = @{}; $x.Event.EventData.Data | ForEach-Object { $d[$_.Name] = $_.'#text' }
                [pscustomobject]@{ date = $_.TimeCreated.ToString('yyyy-MM-dd'); bootMs = [int]$d.BootTime; mainPathMs = [int]$d.MainPathBootTime; postBootMs = [int]$d.BootPostBootTime }
            })
    } catch { @() }
}

function Invoke-Audit([string]$ProfileName, [string]$Label) {
    $cs = Get-CimInstance Win32_ComputerSystem; $os = Get-CimInstance Win32_OperatingSystem
    $bios = Get-CimInstance Win32_BIOS; $bb = Get-CimInstance Win32_BaseBoard
    $cpu = Get-CimInstance Win32_Processor | Select-Object -First 1
    $cv = 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion'
    $a = [ordered]@{
        profile  = $ProfileName
        taken    = (Get-Date).ToString('yyyy-MM-dd HH:mm')
        admin    = (Test-Admin)
        system   = [ordered]@{ manufacturer = $cs.Manufacturer; model = $cs.Model; board = $bb.Product
            bios = $bios.SMBIOSBIOSVersion; biosDate = $bios.ReleaseDate.ToString('yyyy-MM-dd')
            os = "Windows $(Get-RegVal $cv 'DisplayVersion') build $($os.BuildNumber).$(Get-RegVal $cv 'UBR') $(Get-RegVal $cv 'EditionID')"
            lastBoot = $os.LastBootUpTime.ToString('yyyy-MM-dd HH:mm')
        }
        cpu      = [ordered]@{ name = $cpu.Name.Trim(); cores = $cpu.NumberOfCores; threads = $cpu.NumberOfLogicalProcessors; maxMHz = $cpu.MaxClockSpeed }
        memory   = [ordered]@{ totalGB = [math]::Round($cs.TotalPhysicalMemory / 1GB, 1)
            dimms = @(Get-CimInstance Win32_PhysicalMemory | ForEach-Object { [pscustomobject]@{ slot = $_.DeviceLocator; part = "$($_.PartNumber)".Trim(); gb = $_.Capacity / 1GB; ratedMHz = $_.Speed; configuredMHz = $_.ConfiguredClockSpeed; mV = $_.ConfiguredVoltage } })
            pagefile = @(Get-CimInstance Win32_PageFileUsage | ForEach-Object { [pscustomobject]@{ allocatedMB = $_.AllocatedBaseSize; peakMB = $_.PeakUsage } })
        }
        storage  = [ordered]@{
            disks = @(Get-PhysicalDisk | ForEach-Object { [pscustomobject]@{ model = $_.FriendlyName; media = "$($_.MediaType)"; bus = "$($_.BusType)"; gb = [int]($_.Size / 1GB); health = "$($_.HealthStatus)"; firmware = $_.FirmwareVersion } })
            volumes = @(Get-Volume | Where-Object DriveLetter | ForEach-Object { [pscustomobject]@{ letter = "$($_.DriveLetter)"; fs = $_.FileSystem; gb = [int]($_.Size / 1GB); freeGB = [int]($_.SizeRemaining / 1GB) } })
            trimEnabled = ((fsutil behavior query DisableDeleteNotify | Out-String) -match 'NTFS DisableDeleteNotify = 0')
        }
        gpu      = Get-GpuInfo
        displays = Get-DisplayInfo
        power    = Get-PowerInfo
        network  = Get-NetInfo
        security = Get-SecurityInfo
        windows  = Get-WindowsGamingInfo
        startup  = @(Get-StartupItems)
        load     = [ordered]@{ processes = @(Get-Process).Count; servicesRunning = @(Get-Service | Where-Object Status -eq 'Running').Count
            thirdPartyServicesRunning = @(Get-CimInstance Win32_Service | Where-Object { $_.State -eq 'Running' -and $_.PathName -and $_.PathName -notmatch '(?i)\\Windows\\' } | ForEach-Object { $_.Name })
            topMemoryMB = @(Get-Process | Group-Object Name | ForEach-Object { [pscustomobject]@{ name = $_.Name; mb = [int](($_.Group | Measure-Object WS -Sum).Sum / 1MB) } } | Sort-Object mb -Descending | Select-Object -First 12)
        }
        bootTimes = @(Get-BootTimes)
        drivers  = @(Get-CimInstance Win32_PnPSignedDriver | Where-Object { $_.DeviceClass -in 'DISPLAY', 'NET', 'MEDIA', 'SCSIADAPTER', 'USB', 'HIDCLASS', 'SYSTEM', 'MOUSE', 'KEYBOARD', 'BLUETOOTH' -and $_.DriverProviderName -and $_.DriverProviderName -ne 'Microsoft' } |
                ForEach-Object { [pscustomobject]@{ class = $_.DeviceClass; device = $_.DeviceName; provider = $_.DriverProviderName; version = $_.DriverVersion; date = $_.DriverDate.ToString('yyyy-MM-dd') } } | Sort-Object class, device -Unique)
        apps     = @(Get-ItemProperty 'HKLM:\Software\Microsoft\Windows\CurrentVersion\Uninstall\*', 'HKLM:\Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\*', 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\*' -ErrorAction SilentlyContinue |
                Where-Object { $_.DisplayName -and $_.SystemComponent -ne 1 } | ForEach-Object { "$($_.DisplayName) $($_.DisplayVersion)".Trim() } | Sort-Object -Unique)
        tools    = [ordered]@{}
    }
    foreach ($t in 'xperf', 'wpr', 'winsat', 'nvidia-smi', 'PresentMon', 'winget', 'git') { $a.tools[$t] = [bool](Get-Command $t -ErrorAction SilentlyContinue) }

    $dir = New-OutDir $ProfileName 'audit' $Label
    Save-Json $a (Join-Path $dir 'audit.json')

    $L = New-Object Collections.Generic.List[string]
    $L.Add("# Audit $($a.taken) ($ProfileName)"); $L.Add('')
    $L.Add("- System: $($a.system.manufacturer) $($a.system.model), BIOS $($a.system.bios) ($($a.system.biosDate)), $($a.system.os)")
    $L.Add("- CPU: $($a.cpu.name), $($a.cpu.cores)C/$($a.cpu.threads)T")
    $L.Add("- RAM: $($a.memory.totalGB) GB; " + (($a.memory.dimms | ForEach-Object { "$($_.slot) $($_.part) $($_.gb)GB @$($_.configuredMHz) (rated $($_.ratedMHz)) $($_.mV)mV" }) -join '; '))
    $L.Add("- Storage: " + (($a.storage.disks | ForEach-Object { "$($_.model) $($_.bus) $($_.gb)GB $($_.health) fw $($_.firmware)" }) -join '; ') + "; TRIM=$($a.storage.trimEnabled); " + (($a.storage.volumes | ForEach-Object { "$($_.letter): $($_.freeGB)/$($_.gb)GB free" }) -join ', '))
    $L.Add("- GPU: " + (($a.gpu.adapters | ForEach-Object { "$($_.name) drv $($_.driver) ($($_.driverDate))" }) -join '; '))
    if ($a.gpu.nvidia) { $L.Add("- NVIDIA: " + (($a.gpu.nvidia.GetEnumerator() | ForEach-Object { "$($_.Key)=$($_.Value)" }) -join ', ')) }
    $L.Add("- Displays: " + ($a.displays.monitorNames -join ', ') + ' | active: ' + (($a.displays.active | ForEach-Object { "$($_.mode)$(if($_.primary){' (primary)'})" }) -join ', '))
    $L.Add("- Power: scheme $($a.power.activeScheme); fastStartup=$($a.power.fastStartup); " + (($a.power.settings.GetEnumerator() | ForEach-Object { "$($_.Key)=" + $(if ($_.Value) { "$($_.Value.ac)/$($_.Value.dc)" } else { 'n/a' }) }) -join ', ') + ' (AC/DC)')
    foreach ($n in $a.network) { $L.Add("- NIC: $($n.description), link $($n.linkSpeed), drv $($n.driver), rxErr=$($n.rxErrors) rxDiscard=$($n.rxDiscards); " + (($n.advanced.GetEnumerator() | ForEach-Object { "$($_.Key)=$($_.Value)" }) -join ' ')) }
    $L.Add("- Security: " + (($a.security.PSObject.Properties | ForEach-Object { "$($_.Name)=$($_.Value -join '+')" }) -join ', '))
    $L.Add("- Windows: " + (($a.windows.PSObject.Properties | ForEach-Object { "$($_.Name)=$($_.Value -join '+')" }) -join ', '))
    $L.Add("- Startup (enabled): " + ((@($a.startup | Where-Object enabled | ForEach-Object name)) -join ', ') + ' | disabled: ' + ((@($a.startup | Where-Object { -not $_.enabled } | ForEach-Object name)) -join ', '))
    $L.Add("- Load: $($a.load.processes) processes, $($a.load.servicesRunning) services; top memory: " + (($a.load.topMemoryMB | ForEach-Object { "$($_.name) $($_.mb)MB" }) -join ', '))
    $L.Add("- Third-party services running: " + ($a.load.thirdPartyServicesRunning -join ', '))
    $L.Add("- Boot times (ms total/main/post): " + (($a.bootTimes | ForEach-Object { "$($_.date) $($_.bootMs)/$($_.mainPathMs)/$($_.postBootMs)" }) -join '; '))
    $L.Add("- Tools: " + (($a.tools.GetEnumerator() | ForEach-Object { "$($_.Key)=$($_.Value)" }) -join ', '))
    $L.Add("- Third-party drivers: $(@($a.drivers).Count), apps: $(@($a.apps).Count) (see audit.json)")
    Save-Text ($L -join "`n") (Join-Path $dir 'summary.md')
    Write-Host "Audit written to $dir"
    $dir
}
