using System;
using System.Reflection;

using Microsoft.Win32;

namespace PCTweaker
{
    /// <summary>One thing a tweak changes. The original is saved on Apply and put back on Undo.</summary>
    public abstract class Setting
    {
        protected abstract string BackupId { get; }

        /// <summary>False when this Windows version does not have the thing being changed.</summary>
        public virtual bool Exists { get { return true; } }
        public bool HasBackup { get { return Backup.Exists(BackupId); } }
        public abstract bool IsApplied { get; }
        public abstract void Apply();
        public abstract void Undo();
    }

    public class RegValue : Setting
    {
        public bool PerUser;
        public string Path, Name;
        public object Target;
        public RegistryValueKind Kind = RegistryValueKind.DWord;
        public Func<object, bool> Matches;
        /// <summary>Builds the new value from the current one, for values that hold several settings.</summary>
        public Func<object, object> Change;
        /// <summary>Set for keys Windows owns, such as services, which must never be created.</summary>
        public bool KeyMustExist;

        RegistryKey Hive { get { return PerUser ? Reg.User : Reg.Machine; } }

        protected override string BackupId
        {
            get { return (PerUser ? "User_" + Reg.UserId : "Machine") + "_" + Path + "_" + Name; }
        }

        public override bool Exists
        {
            get
            {
                if (!KeyMustExist) return true;
                using (var key = Hive.OpenSubKey(Path)) return key != null;
            }
        }

        public override bool IsApplied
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

        public override void Apply()
        {
            if (IsApplied) return;
            using (var key = Hive.CreateSubKey(Path))
            {
                object current = key.GetValue(Name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                Backup.Save(BackupId, current, current == null ? Kind : key.GetValueKind(Name));
                try { key.SetValue(Name, Change != null ? Change(current) : Target, Kind); }
                catch { Backup.Delete(BackupId); throw; }
            }
        }

        public override void Undo()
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

    /// <summary>Switches a built-in scheduled task off.</summary>
    public class TaskOff : Setting
    {
        static object scheduler;
        readonly string folder, name;

        public TaskOff(string folder, string name)
        {
            this.folder = @"\Microsoft\Windows\" + folder;
            this.name = name;
        }

        protected override string BackupId { get { return "Task_" + folder + "_" + name; } }

        public override bool Exists
        {
            get
            {
                if (Environment.OSVersion.Platform != PlatformID.Win32NT) return false;
                try { return Task != null; }
                catch (System.IO.IOException) { return false; } // Missing task or folder.
            }
        }

        public override bool IsApplied { get { return !Enabled; } }

        public override void Apply()
        {
            if (IsApplied) return;
            Backup.Save(BackupId, 1, RegistryValueKind.DWord);
            try { Enabled = false; }
            catch { Backup.Delete(BackupId); throw; }
        }

        public override void Undo()
        {
            if (!HasBackup) return;
            Enabled = true;
            Backup.Delete(BackupId);
        }

        object Task
        {
            get
            {
                if (scheduler == null)
                {
                    object service = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service", true));
                    Invoke(service, "Connect", BindingFlags.InvokeMethod, Type.Missing, Type.Missing, Type.Missing, Type.Missing);
                    scheduler = service;
                }
                return Invoke(Invoke(scheduler, "GetFolder", BindingFlags.InvokeMethod, folder), "GetTask", BindingFlags.InvokeMethod, name);
            }
        }

        bool Enabled
        {
            get { return (bool)Invoke(Task, "Enabled", BindingFlags.GetProperty); }
            set { Invoke(Task, "Enabled", BindingFlags.SetProperty, value); }
        }

        static object Invoke(object target, string member, BindingFlags kind, params object[] args)
        {
            try { return target.GetType().InvokeMember(member, kind, null, target, args); }
            catch (TargetInvocationException error)
            {
                if (error.InnerException == null) throw;
                throw error.InnerException;
            }
        }
    }
}
