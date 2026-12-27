using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Win32;

namespace PCTweaker
{
    public abstract class Tweak
    {
        public string Id, Name, Gain, Details, Warning;
        public bool NeedsRestart;

        public abstract string Status { get; }
        public abstract bool IsApplied { get; }
        public abstract bool CanUndo { get; }
        public abstract void Apply();
        public abstract void Undo();
    }

    /// <summary>Original values, kept under HKLM so only administrators can alter what Undo writes.</summary>
    public static class Backup
    {
        const string Root = @"SOFTWARE\PCTweaker\Backup";

        static string PathFor(string id) { return Root + "\\" + id.Replace('\\', '_'); }

        public static bool Exists(string id)
        {
            using (var key = Reg.Machine.OpenSubKey(PathFor(id))) return key != null;
        }

        public static void Save(string id, object value, RegistryValueKind kind)
        {
            using (var key = Reg.Machine.CreateSubKey(PathFor(id)))
            {
                key.DeleteValue("Value", false);
                if (value != null) key.SetValue("Value", value, kind);
                key.SetValue("Existed", value != null ? 1 : 0, RegistryValueKind.DWord);
            }
        }

        /// <summary>Returns false when the setting did not exist before the tweak.</summary>
        public static bool Load(string id, out object value, out RegistryValueKind kind)
        {
            value = null;
            kind = RegistryValueKind.Unknown;
            using (var key = Reg.Machine.OpenSubKey(PathFor(id)))
            {
                if (key == null) throw new InvalidOperationException(Lang.T("error.nobackup"));
                if (Convert.ToInt32(key.GetValue("Existed", 0)) == 0) return false;
                value = key.GetValue("Value", null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                if (value == null) throw new InvalidOperationException(Lang.T("error.damaged"));
                kind = key.GetValueKind("Value");
                return true;
            }
        }

        public static void Delete(string id) { Reg.Machine.DeleteSubKeyTree(PathFor(id), false); }
    }

    public static class Reg
    {
        public static readonly RegistryKey Machine =
            RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);

        // UAC may elevate to a different account; user settings must still go to whoever started the app.
        public static RegistryKey User = Registry.CurrentUser;
        public static string UserId = "";
    }

    public class RegistryTweak : Tweak
    {
        public Setting[] Values;
        public string AppliedText = Lang.T("status.applied"), NotAppliedText = Lang.T("status.notapplied");

        public override bool IsApplied { get { return Values.All(v => v.IsApplied); } }
        public override bool CanUndo { get { return Values.Any(v => v.HasBackup); } }
        public override string Status { get { return IsApplied ? AppliedText : NotAppliedText; } }
        public override void Apply() { foreach (var v in Values) v.Apply(); }
        public override void Undo() { foreach (var v in Values) v.Undo(); }
    }

    public static class Catalog
    {
        const string CurrentVersion = @"Software\Microsoft\Windows\CurrentVersion\";

        static RegValue User(string path, string name, int target)
        {
            return new RegValue { PerUser = true, Path = path, Name = name, Target = target };
        }

        static RegValue Machine(string path, string name, int target)
        {
            return new RegValue { Path = path, Name = name, Target = target };
        }

        static RegistryTweak Named(string id, string gain, params Setting[] values)
        {
            return new RegistryTweak
            {
                Id = id, Name = Lang.T(id + ".name"), Details = Lang.T(id + ".text"), Gain = Lang.T("gain." + gain),
                Values = values
            };
        }

        static RegValue UserText(string path, string name, string target)
        {
            return new RegValue { PerUser = true, Path = path, Name = name, Target = target, Kind = RegistryValueKind.String };
        }

        /// <summary>Start type 3 lets Windows start the service when something needs it; 4 never lets it start.</summary>
        static RegValue Service(string name, int start)
        {
            return new RegValue
            {
                Path = @"SYSTEM\CurrentControlSet\Services\" + name, Name = "Start", Target = start, KeyMustExist = true,
                Matches = v => v is int && (int)v >= start
            };
        }

        static RegistryTweak Restart(RegistryTweak tweak)
        {
            tweak.NeedsRestart = true;
            return tweak;
        }

        /// <summary>Power saving switches of every network card whose driver has them.</summary>
        static Setting[] NetworkPower()
        {
            const string cards = @"SYSTEM\CurrentControlSet\Control\Class\{4d36e972-e325-11ce-bfc1-08002be10318}";
            var found = new List<Setting>();
            using (var root = Reg.Machine.OpenSubKey(cards))
            {
                if (root == null) return found.ToArray();
                foreach (string card in root.GetSubKeyNames().Where(n => n.Length == 4 && n.All(char.IsDigit)))
                    using (var key = root.OpenSubKey(card))
                        foreach (string name in new[] { "*EEE", "AdvancedEEE", "EnableGreenEthernet", "PowerSavingMode" })
                            if (key.GetValue(name) is string)
                                found.Add(new RegValue { Path = cards + "\\" + card, Name = name, Target = "0", Kind = RegistryValueKind.String });
            }
            return found.ToArray();
        }

        /// <summary>Drops whatever this Windows version does not have, and what drains a laptop's battery.</summary>
        static List<Tweak> Available(IEnumerable<RegistryTweak> tweaks)
        {
            var available = new List<Tweak>();
            foreach (var tweak in tweaks)
            {
                tweak.Values = Usable(tweak.Values);
                bool wasteful = Checks.Laptop && (tweak.Id == "throttling" || tweak.Id == "devicepower");
                if (tweak.Values.Length > 0 && (!wasteful || tweak.CanUndo)) available.Add(tweak);
            }
            return available;
        }

        /// <summary>A setting that cannot even be read, such as a task while Task Scheduler is off, must not stop the app.</summary>
        public static Setting[] Usable(IEnumerable<Setting> settings)
        {
            return settings.Where(s =>
            {
                try { return s.Exists; }
                catch (Exception) { return false; }
            }).ToArray();
        }

        public static List<Tweak> System()
        {
            const string explorer = CurrentVersion + @"Explorer\Advanced";
            var tweaks = new List<RegistryTweak>();
            tweaks.Add(Named("recording", "medium",
                User(@"System\GameConfigStore", "GameDVR_Enabled", 0),
                User(CurrentVersion + "GameDVR", "AppCaptureEnabled", 0),
                User(CurrentVersion + "GameDVR", "HistoricalCaptureEnabled", 0)));
            tweaks.Add(Named("gamemode", "small", User(@"Software\Microsoft\GameBar", "AutoGameModeEnabled", 1)));
            if (Checks.WindowsBuild >= 19041) tweaks.Add(Restart(Named("hags", "small",
                Machine(@"SYSTEM\CurrentControlSet\Control\GraphicsDrivers", "HwSchMode", 2))));
            if (Checks.WindowsBuild >= Checks.Windows11)
                tweaks.Add(Named("windowed", "lag", new RegValue
                {
                    PerUser = true, Path = @"Software\Microsoft\DirectX\UserGpuPreferences", Name = "DirectXUserGlobalSettings",
                    Kind = RegistryValueKind.String,
                    // One text value also holds Auto HDR and VRR, for example "VRROptimizeEnable=0;SwapEffectUpgradeEnable=1;".
                    Matches = v => ("" + v).Split(';').Contains("SwapEffectUpgradeEnable=1"),
                    Change = v => string.Concat(("" + v).Split(';')
                        .Where(part => part != "" && !part.StartsWith("SwapEffectUpgradeEnable="))
                        .Select(part => part + ";")) + "SwapEffectUpgradeEnable=1;"
                }));
            tweaks.Add(Restart(Named("throttling", "small",
                Machine(@"SYSTEM\CurrentControlSet\Control\Power\PowerThrottling", "PowerThrottlingOff", 1))));
            tweaks.Add(Restart(Named("mouse", "aim",
                UserText(@"Control Panel\Mouse", "MouseSpeed", "0"),
                UserText(@"Control Panel\Mouse", "MouseThreshold1", "0"),
                UserText(@"Control Panel\Mouse", "MouseThreshold2", "0"))));
            tweaks.Add(Restart(Named("sticky", "interrupt", new RegValue
            {
                PerUser = true, Path = @"Control Panel\Accessibility\StickyKeys", Name = "Flags", Kind = RegistryValueKind.String,
                // Bit 4 is the "press Shift five times" shortcut; 510 is the Windows default.
                Matches = v => (Number(v, 510) & 4) == 0,
                Change = v => (Number(v, 510) & ~4).ToString()
            })));
            tweaks.Add(Named("transparency", "snappier", User(CurrentVersion + @"Themes\Personalize", "EnableTransparency", 0)));
            tweaks.Add(Restart(Named("animations", "snappier",
                UserText(@"Control Panel\Desktop\WindowMetrics", "MinAnimate", "0"),
                User(explorer, "TaskbarAnimations", 0))));
            tweaks.Add(Restart(Named("menus", "snappier", new RegValue
            {
                PerUser = true, Path = @"Control Panel\Desktop", Name = "MenuShowDelay", Kind = RegistryValueKind.String,
                Target = "100", Matches = v => Number(v, 400) <= 100
            })));

            var hvci = Restart(Named("hvci", "percent",
                Machine(@"SYSTEM\CurrentControlSet\Control\DeviceGuard\Scenarios\HypervisorEnforcedCodeIntegrity", "Enabled", 0)));
            hvci.Warning = Lang.T("hvci.warning");
            tweaks.Add(hvci);

            var all = DisplayTweak.Find();
            all.AddRange(Available(tweaks));
            return all;
        }

        static int Number(object value, int fallback)
        {
            int number;
            return int.TryParse(value as string, out number) ? number : fallback;
        }

        public static List<RegistryTweak> InGames() { return Games.Find(DisplayTweak.FastestRefreshRate(), Checks.Nvidia); }

        public static List<Tweak> Background()
        {
            const string content = CurrentVersion + "ContentDeliveryManager", policies = @"SOFTWARE\Policies\Microsoft\";
            var tweaks = new List<RegistryTweak>
            {
                Restart(Named("indexing", "stutter", Service("WSearch", 4))),
                Restart(Named("telemetry", "background",
                    Service("DiagTrack", 4),
                    new TaskOff("Customer Experience Improvement Program", "Consolidator"),
                    new TaskOff("Customer Experience Improvement Program", "UsbCeip"),
                    new TaskOff(@"Feedback\Siuf", "DmClient"),
                    new TaskOff(@"Feedback\Siuf", "DmClientOnScenarioDownload"),
                    new TaskOff("Autochk", "Proxy"))),
                Named("appraiser", "stutter",
                    new TaskOff("Application Experience", "Microsoft Compatibility Appraiser"),
                    new TaskOff("Application Experience", "Microsoft Compatibility Appraiser Exp")),
                Restart(Named("bgapps", "background", Machine(policies + @"Windows\AppPrivacy", "LetAppsRunInBackground", 2))),
                Restart(Named("edge", "memory",
                    Machine(policies + "Edge", "StartupBoostEnabled", 0),
                    Machine(policies + "Edge", "BackgroundModeEnabled", 0))),
                Restart(Named("websearch", "snappier", User(@"Software\Policies\Microsoft\Windows\Explorer", "DisableSearchBoxSuggestions", 1))),
                Restart(Named("delivery", "ping", Machine(policies + @"Windows\DeliveryOptimization", "DODownloadMode", 0))),
                Restart(Named("maps", "background", Service("MapsBroker", 4), new TaskOff("Maps", "MapsUpdateTask"))),
                Restart(Named("location", "background", Service("lfsvc", 4))),
                Restart(Named("printing", "background", Service("Spooler", 4))),
                Restart(Named("netpower", "ping", NetworkPower())),
                Named("devicepower", "reliable",
                    new PowerValue("2a737441-1930-4402-8d77-b2bebba308a3", "48e6b7a6-50f5-4782-a5d4-53bb8f07e226", 0),
                    new PowerValue("501a4d13-42af-4429-9fd1-a8218c268e20", "ee12f906-d277-404b-b6da-e5fa1a576df5", 0)),
                Named("storeupdates", "background", Machine(policies + "WindowsStore", "AutoDownload", 2)),
                Restart(Named("activity", "background",
                    Machine(policies + @"Windows\System", "PublishUserActivities", 0),
                    Machine(policies + @"Windows\System", "UploadUserActivities", 0))),
                Named("nags", "interrupt",
                    User(CurrentVersion + "UserProfileEngagement", "ScoobeSystemSettingEnabled", 0),
                    User(CurrentVersion + @"Explorer\Advanced", "ShowSyncProviderNotifications", 0),
                    User(content, "SubscribedContent-310093Enabled", 0)),
                Restart(Named("faststartup", "reliable",
                    Machine(@"SYSTEM\CurrentControlSet\Control\Session Manager\Power", "HiberbootEnabled", 0))),
                Named("drivers", "reliable", Machine(policies + @"Windows\WindowsUpdate", "ExcludeWUDriversInQualityUpdate", 1)),
                Named("suggestions", "tidier",
                    User(content, "SilentInstalledAppsEnabled", 0),
                    User(content, "SystemPaneSuggestionsEnabled", 0),
                    User(content, "SubscribedContent-338388Enabled", 0),
                    User(content, "SubscribedContent-338389Enabled", 0))
            };
            if (Checks.WindowsBuild >= Checks.Windows11)
            {
                // Manual, not off: fully disabling it is reported to make taskbar icons disappear.
                tweaks.Insert(4, Restart(Named("ai", "memory", Service("WSAIFabricSvc", 3))));
                tweaks.Insert(5, Restart(Named("preload", "memory", User(CurrentVersion + @"Explorer\Advanced", "ShouldPrelaunchFileExplorer", 0))));
            }
            return Available(tweaks);
        }

        public static List<Tweak> Startup()
        {
            var tweaks = new List<Tweak>();
            AddStartup(tweaks, true, @"Software\Microsoft\Windows\CurrentVersion\Run", "Run");
            AddStartup(tweaks, false, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", "Run");
            AddStartup(tweaks, false, @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Run", "Run32");
            return tweaks;
        }

        static void AddStartup(List<Tweak> tweaks, bool perUser, string runPath, string approvedName)
        {
            using (var run = (perUser ? Reg.User : Reg.Machine).OpenSubKey(runPath))
            {
                if (run == null) return;
                foreach (string name in run.GetValueNames())
                {
                    if (name == "" || name == "SecurityHealth") continue;
                    tweaks.Add(new RegistryTweak
                    {
                        Id = "startup:" + perUser + approvedName + name,
                        Name = name, Gain = Lang.T(perUser ? "scope.you" : "scope.all"),
                        Details = Convert.ToString(run.GetValue(name)),
                        AppliedText = Lang.T("status.off"), NotAppliedText = Lang.T("status.on"),
                        Values = new[]
                        {
                            // Same switch Task Manager uses: an odd first byte means disabled.
                            new RegValue
                            {
                                PerUser = perUser, Name = name, Kind = RegistryValueKind.Binary,
                                Path = CurrentVersion + @"Explorer\StartupApproved\" + approvedName,
                                Target = new byte[] { 3, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 },
                                Matches = v => v is byte[] && ((byte[])v).Length > 0 && (((byte[])v)[0] & 1) == 1
                            }
                        }
                    });
                }
            }
        }
    }
}
