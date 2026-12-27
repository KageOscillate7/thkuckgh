using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Management;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("PC Tweaker")]
[assembly: AssemblyVersion("1.0.0.0")]

namespace PCTweaker
{
    static class Program
    {
        [DllImport("user32.dll")]
        static extern bool SetProcessDPIAware();

        [STAThread]
        static void Main(string[] args)
        {
            if (Environment.OSVersion.Platform == PlatformID.Win32NT)
            {
                SetProcessDPIAware();
                var identity = WindowsIdentity.GetCurrent();
                string sid = identity.User.Value;
                if (!new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator))
                {
                    try
                    {
                        Process.Start(new ProcessStartInfo(Application.ExecutablePath, sid)
                        { Verb = "runas", UseShellExecute = true });
                    }
                    catch (Win32Exception)
                    {
                        MessageBox.Show("PC Tweaker needs administrator rights to change Windows settings.", "PC Tweaker");
                    }
                    return;
                }
                Reg.UserId = args.Length == 1 ? args[0] : sid;
                if (Reg.UserId != sid)
                {
                    Reg.User = Registry.Users.OpenSubKey(Reg.UserId, true);
                    if (Reg.User == null)
                    {
                        MessageBox.Show("Could not open your user settings.", "PC Tweaker");
                        return;
                    }
                }
            }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
        }
    }

    class MainForm : Form
    {
        readonly ListView system = NewList("Tweak", "Expected gain", "Status");
        readonly ListView startup = NewList("App", "Applies to", "Status");
        readonly ListView manual = NewList("Step", "Expected gain", "Your PC");
        readonly TabControl tabs = new TabControl { Dock = DockStyle.Fill };
        readonly Label details = new Label { Dock = DockStyle.Fill, Padding = new Padding(8) };
        readonly CheckBox restorePoint = new CheckBox { Text = "Create a restore point first", Checked = true, AutoSize = true };
        readonly Button apply = NewButton("Apply ticked"), undo = NewButton("Undo ticked"), refresh = NewButton("Refresh");
        bool loading;

        public MainForm()
        {
            Text = "PC Tweaker";
            Font = new Font("Segoe UI", 9f);
            AutoScaleDimensions = new SizeF(96f, 96f);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(800, 540);
            MinimumSize = new Size(680, 440);
            StartPosition = FormStartPosition.CenterScreen;

            AddTab("Tweaks", system);
            AddTab("Startup apps", startup);
            AddTab("Do it yourself", manual);
            manual.CheckBoxes = false;

            var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(4) };
            restorePoint.Margin = new Padding(12, 9, 0, 0);
            buttons.Controls.AddRange(new Control[] { apply, undo, refresh, restorePoint });

            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3 };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 84));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
            layout.Controls.Add(tabs, 0, 0);
            layout.Controls.Add(details, 0, 1);
            layout.Controls.Add(buttons, 0, 2);
            Controls.Add(layout);

            foreach (var list in new[] { system, startup, manual })
            {
                list.SelectedIndexChanged += delegate { ShowDetails(); };
                list.ItemChecked += delegate { UpdateButtons(); };
            }
            tabs.SelectedIndexChanged += delegate { ShowDetails(); UpdateButtons(); };
            apply.Click += delegate { Run(true); };
            undo.Click += delegate { Run(false); };
            refresh.Click += delegate { Reload(); };

            foreach (var step in Manual.Steps())
                manual.Items.Add(new ListViewItem(new[] { step.Name, step.Gain, step.Status }) { Tag = step.Details });
        }

        // The tab control has no selected tab until the window exists.
        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            Reload();
        }

        static ListView NewList(string a, string b, string c)
        {
            var list = new ListView
            {
                Dock = DockStyle.Fill, View = View.Details, CheckBoxes = true, FullRowSelect = true,
                MultiSelect = false, HideSelection = false, BorderStyle = BorderStyle.None, ShowItemToolTips = true
            };
            list.Columns.Add(a, 370);
            list.Columns.Add(b, 130);
            list.Columns.Add(c, 230);
            return list;
        }

        static Button NewButton(string text)
        {
            return new Button { Text = text, Size = new Size(110, 30) };
        }

        void AddTab(string title, ListView list)
        {
            var page = new TabPage(title);
            page.Controls.Add(list);
            tabs.TabPages.Add(page);
        }

        ListView ActiveList { get { return new[] { system, startup, manual }[tabs.SelectedIndex]; } }

        List<Tweak> Ticked
        {
            get { return ActiveList.CheckedItems.Cast<ListViewItem>().Select(i => (Tweak)i.Tag).ToList(); }
        }

        void Reload()
        {
            loading = true;
            Fill(system, Catalog.System());
            Fill(startup, Catalog.Startup());
            loading = false;
            ShowDetails();
            UpdateButtons();
        }

        static void Fill(ListView list, List<Tweak> tweaks)
        {
            list.Items.Clear();
            foreach (var tweak in tweaks)
            {
                string status;
                try { status = tweak.Status + (tweak.CanUndo ? " - can undo" : ""); }
                catch (Exception error) { status = "Unavailable: " + error.Message; }
                list.Items.Add(new ListViewItem(new[] { tweak.Name, tweak.Gain, status }) { Tag = tweak });
            }
        }

        void ShowDetails()
        {
            if (ActiveList.SelectedItems.Count == 0)
            {
                details.Text = ActiveList == manual
                    ? "Windows programs cannot safely do these for you. Select one to see how."
                    : ActiveList == startup
                        ? "Tick apps you do not need at startup, then Apply. They still open normally when you launch them."
                        : "Tick the tweaks you want, then Apply. Original values are saved so Undo can restore them.";
                return;
            }
            object tag = ActiveList.SelectedItems[0].Tag;
            var tweak = tag as Tweak;
            details.Text = tweak == null ? (string)tag : tweak.Details + (tweak.NeedsRestart ? " Needs a restart." : "");
        }

        void UpdateButtons()
        {
            if (loading) return;
            bool any = ActiveList != manual && ActiveList.CheckedItems.Count > 0;
            apply.Enabled = undo.Enabled = any;
            refresh.Enabled = restorePoint.Enabled = ActiveList != manual;
        }

        void Run(bool applying)
        {
            var tweaks = Ticked;
            if (applying)
            {
                foreach (var risky in tweaks.Where(t => t.Warning != null))
                    if (!Ask(risky.Warning + "\n\nContinue?")) return;
                if (restorePoint.Checked && !CreateRestorePoint()) return;
            }

            var failed = new List<string>();
            bool restart = false;
            int changed = 0;
            foreach (var tweak in tweaks)
            {
                try
                {
                    if (applying ? tweak.IsApplied : !tweak.CanUndo) continue;
                    if (applying) tweak.Apply(); else tweak.Undo();
                    if (applying && tweak is DisplayTweak && !KeepDisplayMode())
                    {
                        tweak.Undo();
                        continue;
                    }
                    changed++;
                    restart |= tweak.NeedsRestart;
                }
                catch (Exception error) { failed.Add(tweak.Name + ": " + error.Message); }
            }
            Reload();

            string message = changed + (applying ? " applied." : " undone.");
            if (changed == 0 && failed.Count == 0)
                message = applying ? "Nothing to change." : "Nothing to undo: PC Tweaker did not change these.";
            if (restart) message += "\n\nRestart your PC to finish.";
            if (failed.Count > 0) message += "\n\nFailed:\n" + string.Join("\n", failed);
            MessageBox.Show(this, message, Text, MessageBoxButtons.OK,
                failed.Count > 0 ? MessageBoxIcon.Warning : MessageBoxIcon.Information);
        }

        bool Ask(string question)
        {
            return MessageBox.Show(this, question, Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2) == DialogResult.Yes;
        }

        bool CreateRestorePoint()
        {
            Cursor = Cursors.WaitCursor;
            try
            {
                const int modifySettings = 12, beginSystemChange = 100;
                using (var restore = new ManagementClass(@"\\.\root\default:SystemRestore"))
                {
                    int code = Convert.ToInt32(restore.InvokeMethod("CreateRestorePoint",
                        new object[] { "PC Tweaker", modifySettings, beginSystemChange }));
                    if (code != 0) throw new Win32Exception(code);
                }
                return true;
            }
            catch (Exception error)
            {
                return Ask("Could not create a restore point (System Protection may be off):\n" + error.Message
                    + "\n\nContinue without one? Undo in this app will still work.");
            }
            finally { Cursor = Cursors.Default; }
        }

        // A mode the monitor cannot show would hide the dialog, so no answer means revert.
        bool KeepDisplayMode()
        {
            int left = 15;
            using (var dialog = new Form
            {
                Text = Text, Font = Font, ClientSize = new Size(340, 110), StartPosition = FormStartPosition.CenterParent,
                FormBorderStyle = FormBorderStyle.FixedDialog, MinimizeBox = false, MaximizeBox = false
            })
            using (var timer = new Timer { Interval = 1000 })
            {
                var label = new Label { Location = new Point(16, 16), Size = new Size(310, 40) };
                var keep = new Button { Text = "Keep", DialogResult = DialogResult.OK, Location = new Point(130, 66), Size = new Size(90, 30) };
                var revert = new Button { Text = "Revert", DialogResult = DialogResult.Cancel, Location = new Point(230, 66), Size = new Size(90, 30) };
                dialog.Controls.AddRange(new Control[] { label, revert, keep });
                dialog.CancelButton = revert;
                Action show = delegate { label.Text = "Keep this refresh rate? Reverting in " + left + " seconds."; };
                show();
                timer.Tick += delegate { if (--left <= 0) dialog.DialogResult = DialogResult.Cancel; else show(); };
                timer.Start();
                return dialog.ShowDialog(this) == DialogResult.OK;
            }
        }
    }

    class ManualStep
    {
        public string Name, Gain, Status, Details;
    }

    static class Manual
    {
        public static List<ManualStep> Steps()
        {
            string sticks = "", speed = "";
            try
            {
                using (var search = new ManagementObjectSearcher("SELECT * FROM Win32_PhysicalMemory"))
                {
                    var modules = search.Get().Cast<ManagementBaseObject>().ToList();
                    if (modules.Count > 0)
                    {
                        long gb = modules.Sum(m => Convert.ToInt64(m["Capacity"])) >> 30;
                        sticks = modules.Count + " module(s), " + gb + " GB";
                        speed = "Running at " + modules.Min(m => Convert.ToInt32(m["ConfiguredClockSpeed"])) + " MT/s";
                    }
                }
            }
            catch (Exception) { sticks = speed = "Could not detect"; }

            return new List<ManualStep>
            {
                Step("Use DLSS, FSR or XeSS", "Very high", "", "In the game's video settings, set upscaling to Quality mode."),
                Step("Lower ray tracing, then shadows", "Very high", "", "In the game's video settings. Biggest effect when the graphics card is the limit."),
                Step("Run two matched RAM sticks", "High", sticks, "One stick runs in single-channel mode, which averaged 12% lower FPS in one 13-game test. Use the slots your motherboard manual recommends."),
                Step("Turn on XMP or EXPO", "High", speed, "Compare the speed shown here with the one printed on your RAM. If yours is lower, enable XMP/EXPO in the BIOS. Turn it back off if the PC becomes unstable."),
                Step("Fix overheating", "High if hot", "", "Clean out dust, check the fans, and watch temperatures in HWiNFO while gaming."),
                Step("Undervolt the graphics card", "Medium", "", "Use MSI Afterburner or AMD Adrenalin in small steps and test stability. Every card differs, so there is no safe value to apply for you."),
                Step("Turn on Resizable BAR", "Varies", "", "Enable Above 4G Decoding and Resizable BAR in the BIOS if your CPU, motherboard and graphics card support it."),
                Step("Turn on NVIDIA Reflex", "Less input lag", "", "In the video settings of games that support it."),
                Step("Turn on SQM on your router", "Steadier ping", "", "Look for SQM, CAKE or Smart Queue. Helps when other downloads make your ping spike."),
                Step("Undervolt the CPU", "Cooler", "", "Use Curve Optimizer (AMD) or the voltage offset (Intel) in the BIOS, in small steps, and test stability."),
                Step("Uninstall apps you do not use", "Tidier", "", "Settings > Apps > Installed apps. Left to you because removed apps cannot be restored with Undo.")
            };
        }

        static ManualStep Step(string name, string gain, string status, string details)
        {
            return new ManualStep { Name = name, Gain = gain, Status = status, Details = details };
        }
    }
}
