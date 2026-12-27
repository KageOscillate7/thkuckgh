using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace PCTweaker
{
    public class DisplayTweak : Tweak
    {
        const int CurrentSettings = -1, AttachedToDesktop = 1, UpdateRegistry = 1, Interlaced = 2;
        const int BitsPerPel = 0x40000, PelsWidth = 0x80000, PelsHeight = 0x100000, Frequency = 0x400000;

        string device;

        string BackupId { get { return "Display_" + device; } }

        public static List<Tweak> Find()
        {
            var found = new List<Tweak>();
            try
            {
                var info = new DisplayDevice { cb = Marshal.SizeOf(typeof(DisplayDevice)) };
                for (uint i = 0; EnumDisplayDevices(null, i, ref info, 0); i++)
                {
                    if ((info.StateFlags & AttachedToDesktop) == 0) continue;
                    found.Add(new DisplayTweak
                    {
                        device = info.DeviceName,
                        Id = "display:" + info.DeviceName,
                        Name = "Highest refresh rate: " + info.DeviceName.Replace(@"\\.\", ""),
                        Gain = "Smoother",
                        Details = "Sets this monitor to the highest refresh rate it offers at the current resolution."
                    });
                }
            }
            catch (TypeLoadException) { } // no user32 display API under Mono
            return found;
        }

        DevMode Current()
        {
            var mode = NewMode();
            if (!EnumDisplaySettings(device, CurrentSettings, ref mode))
                throw new InvalidOperationException("Could not read the monitor's current mode.");
            return mode;
        }

        int Highest(DevMode current)
        {
            int best = current.dmDisplayFrequency;
            var mode = NewMode();
            for (int i = 0; EnumDisplaySettings(device, i, ref mode); i++)
                if (mode.dmPelsWidth == current.dmPelsWidth && mode.dmPelsHeight == current.dmPelsHeight
                    && mode.dmBitsPerPel == current.dmBitsPerPel && (mode.dmDisplayFlags & Interlaced) == 0)
                    best = Math.Max(best, mode.dmDisplayFrequency);
            return best;
        }

        public override bool IsApplied
        {
            get { var now = Current(); return now.dmDisplayFrequency >= Highest(now); }
        }

        public override string Status
        {
            get
            {
                var now = Current();
                int best = Highest(now);
                return now.dmDisplayFrequency >= best
                    ? "Applied (" + best + " Hz)"
                    : now.dmDisplayFrequency + " Hz, can do " + best + " Hz";
            }
        }

        public override bool CanUndo { get { return Backup.Exists(BackupId); } }

        public override void Apply()
        {
            var now = Current();
            int best = Highest(now);
            if (now.dmDisplayFrequency >= best) return;
            Backup.Save(BackupId, now.dmDisplayFrequency, RegistryValueKind.DWord);
            try { SetFrequency(best); }
            catch { Backup.Delete(BackupId); throw; }
        }

        public override void Undo()
        {
            object original;
            RegistryValueKind kind;
            if (!CanUndo || !Backup.Load(BackupId, out original, out kind)) return;
            SetFrequency((int)original);
            Backup.Delete(BackupId);
        }

        void SetFrequency(int hz)
        {
            var mode = Current();
            mode.dmDisplayFrequency = hz;
            mode.dmFields = BitsPerPel | PelsWidth | PelsHeight | Frequency;
            int result = ChangeDisplaySettingsEx(device, ref mode, IntPtr.Zero, UpdateRegistry, IntPtr.Zero);
            if (result != 0) throw new InvalidOperationException("Windows refused " + hz + " Hz (code " + result + ").");
        }

        static DevMode NewMode()
        {
            return new DevMode { dmSize = (short)Marshal.SizeOf(typeof(DevMode)) };
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern bool EnumDisplayDevices(string device, uint index, ref DisplayDevice info, uint flags);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern bool EnumDisplaySettings(string device, int mode, ref DevMode devMode);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern int ChangeDisplaySettingsEx(string device, ref DevMode mode, IntPtr hwnd, int flags, IntPtr param);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct DisplayDevice
        {
            public int cb;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceString;
            public int StateFlags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceID;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceKey;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct DevMode
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
            public short dmSpecVersion, dmDriverVersion, dmSize, dmDriverExtra;
            public int dmFields, dmPositionX, dmPositionY, dmDisplayOrientation, dmDisplayFixedOutput;
            public short dmColor, dmDuplex, dmYResolution, dmTTOption, dmCollate;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
            public short dmLogPixels;
            public int dmBitsPerPel, dmPelsWidth, dmPelsHeight, dmDisplayFlags, dmDisplayFrequency;
            public int dmICMMethod, dmICMIntent, dmMediaType, dmDitherType, dmReserved1, dmReserved2;
            public int dmPanningWidth, dmPanningHeight;
        }
    }
}
