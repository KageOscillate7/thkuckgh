using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace PCTweaker
{
    /// <summary>Read-only checks for problems that no Windows setting can fix. Null means "could not tell".</summary>
    static class Checks
    {
        public const int Windows11 = 22000;

        /// <summary>Counts as the newest when unreadable, so nothing is hidden by mistake.</summary>
        public static readonly int WindowsBuild = ReadBuild();

        /// <summary>The library that NVIDIA's driver installs and Reflex needs. Also right on laptops with two graphics chips.</summary>
        public static readonly bool Nvidia = File.Exists(Path.Combine(Environment.SystemDirectory,
            Environment.Is64BitProcess ? "nvapi64.dll" : "nvapi.dll"));

        public static readonly bool Laptop = HasBattery();

        static int ReadBuild()
        {
            using (var key = Reg.Machine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
            {
                int build;
                return key != null && int.TryParse(key.GetValue("CurrentBuildNumber") as string, out build) ? build : int.MaxValue;
            }
        }

        static bool HasBattery()
        {
            if (Environment.OSVersion.Platform != PlatformID.Win32NT) return false;
            var status = SystemInformation.PowerStatus.BatteryChargeStatus;
            return status != BatteryChargeStatus.Unknown && (status & BatteryChargeStatus.NoSystemBattery) == 0;
        }

        /// <summary>NVIDIA only: without Resizable BAR the processor sees a 256 MB window of video memory.</summary>
        public static bool? ResizableBar()
        {
            string tool = Path.Combine(Environment.SystemDirectory, "nvidia-smi.exe");
            if (!File.Exists(tool)) return null;
            try
            {
                using (var process = Process.Start(new ProcessStartInfo(tool, "-q -d MEMORY")
                { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true }))
                {
                    var output = process.StandardOutput.ReadToEndAsync();
                    if (!process.WaitForExit(5000)) { process.Kill(); return null; }
                    return ParseBar(output.Result);
                }
            }
            catch (Exception) { return null; }
        }

        public static bool? ParseBar(string report)
        {
            var match = Regex.Match(report, @"BAR1 Memory Usage\s+Total\s*:\s*(\d+) MiB");
            return match.Success ? int.Parse(match.Groups[1].Value) > 256 : (bool?)null;
        }

        /// <summary>Speed in Mbps of the wired connection that leads to the router.</summary>
        public static long? WiredSpeed()
        {
            try
            {
                var wired = NetworkInterface.GetAllNetworkInterfaces().FirstOrDefault(n =>
                    n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType == NetworkInterfaceType.Ethernet
                    && n.Speed > 0 && n.GetIPProperties().GatewayAddresses.Count > 0);
                return wired == null ? (long?)null : wired.Speed / 1000000;
            }
            catch (NetworkInformationException) { return null; }
        }

        public static bool? SecureBoot()
        {
            using (var key = Reg.Machine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\SecureBoot\State"))
            {
                object on = key == null ? null : key.GetValue("UEFISecureBootEnabled");
                return on is int ? (int)on == 1 : (bool?)null;
            }
        }

        public static DriveInfo SystemDrive()
        {
            try
            {
                var drive = new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory));
                return drive.IsReady ? drive : null;
            }
            catch (Exception) { return null; }
        }
    }
}
