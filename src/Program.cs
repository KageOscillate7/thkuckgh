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
[assembly: AssemblyVersion("1.4.0.0")]

namespace PCTweaker
{
    static class Program
    {
        [DllImport("user32.dll")]
        static extern bool SetProcessDPIAware();

        [STAThread]
        static void Main(string[] args)
        {
            bool windows = Environment.OSVersion.Platform == PlatformID.Win32NT;
            if (windows) SetProcessDPIAware();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Lang.Load();
            if (windows && !Prepare(args)) return;
            Application.Run(new MainForm());
        }

        static bool Prepare(string[] args)
        {
            var identity = WindowsIdentity.GetCurrent();
            string sid = identity.User.Value;
            if (!new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator))
            {
                try
                {
                    Process.Start(new ProcessStartInfo(Application.ExecutablePath, sid)
                    { Verb = "runas", UseShellExecute = true });
                }
                catch (Win32Exception) { Fail("msg.admin"); }
                return false;
            }
            Reg.UserId = args.Length == 1 ? args[0] : sid;
            if (Reg.UserId == sid) return true;

            Reg.User = Registry.Users.OpenSubKey(Reg.UserId, true);
            if (Reg.User == null)
            {
                Fail("msg.profile");
                return false;
            }
            Lang.Load();
            return true;
        }

        static void Fail(string key)
        {
            Dialog.Show(null, s => Lang.T(key), Lang.T("btn.ok"), null, 0);
        }
    }

    class MainForm : Form
    {
        static readonly string[] Pages = { "tweaks", "games", "background", "startup", "manual" };
        const int StartupPage = 3, ManualPage = 4;

        readonly RowList[] lists = Pages.Select(p => new RowList { Visible = false }).ToArray();
        readonly NavButton[] nav = Pages.Select(p => new NavButton()).ToArray();
        readonly Label title = new Label { Text = "PC Tweaker", Font = Theme.Title, AutoSize = true };
        readonly Label hint = new Label { ForeColor = Theme.Muted, UseMnemonic = false };
        readonly FlatButton language = new FlatButton { Arrow = true };
        readonly FlatButton apply = new FlatButton { Primary = true }, undo = new FlatButton(), refresh = new FlatButton();
        readonly FlatCheck restorePoint = new FlatCheck { Checked = true };
        int page;

        public MainForm()
        {
            Text = "PC Tweaker";
            Font = Theme.Body;
            BackColor = Theme.Back;
            ForeColor = Theme.Text;
            AutoScaleMode = AutoScaleMode.None;
            DoubleBuffered = true;
            ClientSize = new Size(Theme.Px(880), Theme.Px(640));
            Size = new Size(Math.Min(Width, Screen.PrimaryScreen.WorkingArea.Width), Math.Min(Height, Screen.PrimaryScreen.WorkingArea.Height));
            MinimumSize = new Size(Math.Min(Width, Theme.Px(800)), Math.Min(Height, Theme.Px(460)));
            StartPosition = FormStartPosition.CenterScreen;

            Controls.Add(title);
            for (int i = 0; i < nav.Length; i++)
            {
                int index = i;
                nav[i].CheckedChanged += delegate { if (nav[index].Checked) ShowPage(index); };
                Controls.Add(nav[i]);
            }
            Controls.Add(language);
            Controls.Add(hint);
            Controls.AddRange(lists);
            Controls.AddRange(new Control[] { restorePoint, refresh, undo, apply });

            apply.Click += delegate { Run(true); };
            undo.Click += delegate { Run(false); };
            refresh.Click += delegate { Reload(true); };
            language.Click += delegate { ShowLanguages(); };
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Theme.DarkTitleBar(Handle);
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            nav[0].Checked = true;
            Translate();
        }

        void Translate()
        {
            for (int i = 0; i < nav.Length; i++) { nav[i].Text = Lang.T("tab." + Pages[i]); nav[i].Fit(); }
            language.Text = Lang.Name;
            apply.Text = Lang.T("btn.apply");
            undo.Text = Lang.T("btn.undo");
            refresh.Text = Lang.T("btn.refresh");
            restorePoint.Text = Lang.T("btn.restore");
            foreach (var button in new[] { language, apply, undo, refresh }) button.Fit();
            restorePoint.Fit();
            lists[ManualPage].SetRows(Manual.Steps());
            Reload(true);
            ShowPage(page);
        }

        void ShowLanguages()
        {
            var menu = new ContextMenuStrip { Renderer = new DarkMenu(), ShowImageMargin = false, Font = Theme.Body };
            foreach (var entry in Lang.All)
            {
                string code = entry.Key;
                var item = new ToolStripMenuItem(entry.Value)
                {
                    ForeColor = code == Lang.Code ? Theme.Accent : Theme.Text,
                    Padding = new Padding(0, Theme.Px(4), 0, Theme.Px(4))
                };
                item.Click += delegate { Lang.Set(code); Translate(); };
                menu.Items.Add(item);
            }
            menu.Show(language, new Point(language.Width - menu.PreferredSize.Width, language.Height + Theme.Px(4)));
        }

        void ShowPage(int index)
        {
            page = index;
            for (int i = 0; i < lists.Length; i++) lists[i].Visible = i == page;
            hint.Text = Lang.T("hint." + Pages[page]);
            apply.Visible = undo.Visible = refresh.Visible = restorePoint.Visible = page != ManualPage;
            UpdateButtons();
            PerformLayout();
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            int pad = Theme.Px(28), gap = Theme.Px(8), width = ClientSize.Width - pad * 2;
            title.Location = new Point(pad - Theme.Px(4), Theme.Px(20));
            language.Location = new Point(pad + width - language.Width, Theme.Px(20));

            int x = pad;
            foreach (var button in nav)
            {
                button.Location = new Point(x, Theme.Px(64));
                x += button.Width + Theme.Px(24);
            }
            hint.SetBounds(pad - Theme.Px(3), Theme.Px(114), width,
                Theme.Measure(hint.Text, Theme.Body, width - Theme.Px(8)).Height + Theme.Px(4));

            int footer = ClientSize.Height - Theme.Px(54), top = hint.Bottom + Theme.Px(10);
            int bottom = page == ManualPage ? ClientSize.Height - Theme.Px(20) : footer - Theme.Px(14);
            // The scrollbar gutter sits in the margin so cards line up with everything else.
            foreach (var list in lists) list.SetBounds(pad, top, width + Theme.Px(14), Math.Max(0, bottom - top));

            restorePoint.Location = new Point(pad, footer);
            x = pad + width;
            foreach (var button in new[] { apply, undo, refresh })
            {
                x -= button.Width;
                button.Location = new Point(x, footer);
                x -= gap;
            }
        }

        void Reload(bool keepTicks)
        {
            Fill(lists[0], Catalog.System(), keepTicks);
            Fill(lists[1], Catalog.InGames(), keepTicks);
            Fill(lists[2], Catalog.Background(), keepTicks);
            Fill(lists[StartupPage], Catalog.Startup(), keepTicks);
            UpdateButtons();
        }

        void Fill(RowList list, List<Tweak> tweaks, bool keepTicks)
        {
            var ticked = new HashSet<string>(list.Rows.Where(r => keepTicks && r.Checked).Select(r => ((Tweak)r.Tag).Id));
            var rows = new List<Row>();
            foreach (var tweak in tweaks)
            {
                var row = new Row
                {
                    Text = tweak.Name, Gain = tweak.Gain, Tag = tweak, Checked = ticked.Contains(tweak.Id),
                    Details = tweak.Details + (tweak.NeedsRestart ? " " + Lang.T("note.restart") : ""),
                    OneLineDetails = list == lists[StartupPage]
                };
                try
                {
                    row.Status = tweak.Status + (tweak.CanUndo ? "\n" + Lang.T("status.canundo") : "");
                    if (tweak.IsApplied) row.StatusColor = tweak.Warning == null ? Theme.Good : Theme.Warn;
                }
                catch (Exception error)
                {
                    row.Status = Lang.T("status.unavailable");
                    row.StatusColor = Theme.Warn;
                    row.Details = error.Message;
                }
                row.CheckedChanged += delegate { UpdateButtons(); };
                rows.Add(row);
            }
            list.SetRows(rows);
        }

        void UpdateButtons()
        {
            apply.Enabled = undo.Enabled = page != ManualPage && lists[page].Rows.Any(r => r.Checked);
        }

        void Run(bool applying)
        {
            var tweaks = lists[page].Rows.Where(r => r.Checked).Select(r => (Tweak)r.Tag).ToList();
            if (applying)
            {
                foreach (var risky in tweaks.Where(t => t.Warning != null))
                    if (!Ask(risky.Warning)) return;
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
                    // A mode the monitor cannot show would hide the dialog, so no answer means revert.
                    if (applying && tweak is DisplayTweak
                        && !Dialog.Show(this, s => Lang.T("msg.keephz", s), Lang.T("btn.keep"), Lang.T("btn.revert"), 15))
                    {
                        tweak.Undo();
                        continue;
                    }
                    changed++;
                    restart |= tweak.NeedsRestart;
                }
                catch (Exception error) { failed.Add(tweak.Name + ": " + error.Message); }
            }
            Reload(false);

            string message = Lang.T(applying ? "msg.applied" : "msg.undone", changed);
            if (changed == 0 && failed.Count == 0) message = Lang.T(applying ? "msg.nochange" : "msg.noundo");
            if (restart) message += "\n\n" + Lang.T("msg.restart");
            if (failed.Count > 0) message += "\n\n" + Lang.T("msg.failed") + "\n" + string.Join("\n", failed);
            Dialog.Show(this, s => message, Lang.T("btn.ok"), null, 0);
        }

        bool Ask(string question)
        {
            return Dialog.Show(this, s => question + "\n\n" + Lang.T("msg.continue"),
                Lang.T("btn.continue"), Lang.T("btn.cancel"), 0);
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
            catch (Exception error) { return Ask(Lang.T("msg.norestore", error.Message)); }
            finally { Cursor = Cursors.Default; }
        }
    }

    static class Manual
    {
        static int sticks, gigabytes, speed;
        static bool detected;
        static bool? bar, secure;
        static long? wired;
        static System.IO.DriveInfo drive;

        static void Detect()
        {
            if (detected) return;
            detected = true;
            bar = Checks.ResizableBar();
            secure = Checks.SecureBoot();
            wired = Checks.WiredSpeed();
            drive = Checks.SystemDrive();
            try
            {
                using (var search = new ManagementObjectSearcher("SELECT * FROM Win32_PhysicalMemory"))
                {
                    var modules = search.Get().Cast<ManagementBaseObject>().ToList();
                    if (modules.Count == 0) return;
                    gigabytes = (int)(modules.Sum(m => Convert.ToInt64(m["Capacity"])) >> 30);
                    sticks = modules.Count;
                    speed = modules.Min(m => Convert.ToInt32(m["ConfiguredClockSpeed"]));
                }
            }
            catch (Exception) { } // Shown as "could not detect".
        }

        public static List<Row> Steps()
        {
            Detect();
            string unknown = Lang.T("ram.unknown");
            return new List<Row>
            {
                Step("upscaling", "veryhigh"),
                Step("raytracing", "veryhigh"),
                Step("dualchannel", "high", sticks > 0 ? Lang.T("ram.modules", sticks, gigabytes) : unknown, sticks == 1),
                Step("xmp", "high", speed > 0 ? Lang.T("ram.speed", speed) : unknown),
                Step("rebar", "varies", bar == null ? unknown : Lang.T(bar.Value ? "check.on" : "check.off"), bar == false),
                Step("heat", "ifhot"),
                Step("overlays", "varies"),
                Step("gpuuv", "medium"),
                Step("cable", "ping", wired == null ? "" : Lang.T("check.mbps", wired), wired <= 100),
                Step("disk", "stutter", drive == null ? unknown : Lang.T("check.free", drive.AvailableFreeSpace >> 30, FreePercent), drive != null && FreePercent < 15),
                Step("updates", "reliable"),
                Step("reflex", "lag"),
                Step("sqm", "ping"),
                Step("dotavulkan", "varies"),
                Step("fnstutter", "stutter"),
                Step("secureboot", "tournament", secure == null ? unknown : Lang.T(secure.Value ? "check.on" : "check.off")),
                Step("cpuuv", "cooler"),
                Step("indexfolders", "stutter"),
                Step("widgets", "memory"),
                Step("uninstall", "tidier")
            }.OrderByDescending(r => r.StatusColor == Theme.Warn).ToList();
        }

        static long FreePercent { get { return drive.AvailableFreeSpace * 100 / drive.TotalSize; } }

        static Row Step(string id, string gain, string status = "", bool problem = false)
        {
            return new Row
            {
                Text = Lang.T(id + ".name"), Details = Lang.T(id + ".text"), Gain = Lang.T("gain." + gain), Status = status,
                StatusColor = problem ? Theme.Warn : Theme.Text, Selectable = false, AutoCheck = false, TabStop = false,
                AccessibleRole = AccessibleRole.StaticText
            };
        }
    }
}
