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

    public class RegValue
    {
        public bool PerUser;
        public string Path, Name;
        public object Target;
        public RegistryValueKind Kind = RegistryValueKind.DWord;
        public Func<object, bool> Matches;

        RegistryKey Hive { get { return PerUser ? Reg.User : Reg.Machine; } }

        string BackupId
        {
            get { return (PerUser ? "User_" + Reg.UserId : "Machine") + "_" + Path + "_" + Name; }
        }

        public bool HasBackup { get { return Backup.Exists(BackupId); } }

        public bool IsApplied
        {
            get
            {
                using (var key = Hive.OpenSubKey(Path))
                {
                    object current = key == null ? null : key.GetValue(Name);
                    return Matches != null ? Matches(current) : Equals(current, Target);
                }
            }
        }

        public void Apply()
        {
            if (IsApplied) return;
            using (var key = Hive.CreateSubKey(Path))
            {
                object current = key.GetValue(Name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                Backup.Save(BackupId, current, current == null ? Kind : key.GetValueKind(Name));
                key.SetValue(Name, Target, Kind);
            }
        }

        public void Undo()
        {
            if (!HasBackup) return;
            object original;
            RegistryValueKind kind;
            bool existed = Backup.Load(BackupId, out original, out kind);
            using (var key = Hive.CreateSubKey(Path))
            {
                if (existed) key.SetValue(Name, original, kind);
                else key.DeleteValue(Name, false);
            }
            Backup.Delete(BackupId);
        }
    }

    public class RegistryTweak : Tweak
    {
        public RegValue[] Values;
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

        static RegistryTweak Named(string id, string gain, params RegValue[] values)
        {
            return new RegistryTweak
            {
                Id = id, Name = Lang.T(id + ".name"), Details = Lang.T(id + ".text"), Gain = Lang.T("gain." + gain),
                Values = values
            };
        }

        public static List<Tweak> System()
        {
            const string content = CurrentVersion + "ContentDeliveryManager";
            var tweaks = new List<Tweak>();
            tweaks.AddRange(DisplayTweak.Find());
            tweaks.Add(Named("recording", "medium",
                User(@"System\GameConfigStore", "GameDVR_Enabled", 0),
                User(CurrentVersion + "GameDVR", "AppCaptureEnabled", 0),
                User(CurrentVersion + "GameDVR", "HistoricalCaptureEnabled", 0)));
            tweaks.Add(Named("gamemode", "small", User(@"Software\Microsoft\GameBar", "AutoGameModeEnabled", 1)));

            var hags = Named("hags", "small", Machine(@"SYSTEM\CurrentControlSet\Control\GraphicsDrivers", "HwSchMode", 2));
            hags.NeedsRestart = true;
            tweaks.Add(hags);

            tweaks.Add(Named("suggestions", "tidier",
                User(content, "SilentInstalledAppsEnabled", 0),
                User(content, "SystemPaneSuggestionsEnabled", 0),
                User(content, "SubscribedContent-338388Enabled", 0),
                User(content, "SubscribedContent-338389Enabled", 0)));

            var hvci = Named("hvci", "percent",
                Machine(@"SYSTEM\CurrentControlSet\Control\DeviceGuard\Scenarios\HypervisorEnforcedCodeIntegrity", "Enabled", 0));
            hvci.NeedsRestart = true;
            hvci.Warning = Lang.T("hvci.warning");
            tweaks.Add(hvci);
            return tweaks;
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
