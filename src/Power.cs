using System;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace PCTweaker
{
    /// <summary>A mains-power value in the active Windows power plan.</summary>
    public class PowerValue : Setting
    {
        readonly Guid group, setting;
        readonly uint target;

        public PowerValue(string group, string setting, uint target)
        {
            this.group = new Guid(group);
            this.setting = new Guid(setting);
            this.target = target;
        }

        protected override string BackupId { get { return "Power_" + Plan() + "_" + setting; } }

        public override bool Exists
        {
            get
            {
                try { Read(); return true; }
                catch (TypeLoadException) { return false; } // No power API under Mono.
                catch (InvalidOperationException) { return false; }
            }
        }

        public override bool IsApplied { get { return Read() == target; } }

        public override void Apply()
        {
            uint current = Read();
            if (current == target) return;
            Backup.Save(BackupId, (int)current, RegistryValueKind.DWord);
            try { Write(target); }
            catch { Backup.Delete(BackupId); throw; }
        }

        public override void Undo()
        {
            object original;
            RegistryValueKind kind;
            if (!HasBackup || !Backup.Load(BackupId, out original, out kind)) return;
            Write((uint)(int)original);
            Backup.Delete(BackupId);
        }

        static Guid Plan()
        {
            IntPtr pointer;
            Check(PowerGetActiveScheme(IntPtr.Zero, out pointer));
            try { return (Guid)Marshal.PtrToStructure(pointer, typeof(Guid)); }
            finally { LocalFree(pointer); }
        }

        uint Read()
        {
            Guid plan = Plan(), g = group, s = setting;
            uint value;
            Check(PowerReadACValueIndex(IntPtr.Zero, ref plan, ref g, ref s, out value));
            return value;
        }

        void Write(uint value)
        {
            Guid plan = Plan(), g = group, s = setting;
            Check(PowerWriteACValueIndex(IntPtr.Zero, ref plan, ref g, ref s, value));
            // Windows only picks up changed values when the plan is activated again.
            Check(PowerSetActiveScheme(IntPtr.Zero, ref plan));
        }

        static void Check(uint error)
        {
            if (error != 0) throw new InvalidOperationException(new System.ComponentModel.Win32Exception((int)error).Message);
        }

        [DllImport("powrprof.dll")]
        static extern uint PowerGetActiveScheme(IntPtr root, out IntPtr plan);

        [DllImport("powrprof.dll")]
        static extern uint PowerSetActiveScheme(IntPtr root, ref Guid plan);

        [DllImport("powrprof.dll")]
        static extern uint PowerReadACValueIndex(IntPtr root, ref Guid plan, ref Guid group, ref Guid setting, out uint value);

        [DllImport("powrprof.dll")]
        static extern uint PowerWriteACValueIndex(IntPtr root, ref Guid plan, ref Guid group, ref Guid setting, uint value);

        [DllImport("kernel32.dll")]
        static extern IntPtr LocalFree(IntPtr memory);
    }
}
