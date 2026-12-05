using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32.SafeHandles;

[assembly: AssemblyTitle("MaaAutomatesDailies")]
[assembly: AssemblyProduct("MaaAutomatesDailies")]
[assembly: AssemblyVersion("0.9.0.0")]

namespace MaaAutomatesDailies
{
    internal static class Program
    {
        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        [STAThread]
        private static void Main(string[] args)
        {
            if (args.Length > 0 && args[0] == "--resume-notification")
            {
                if (args.Length == 2) ResumeNotification(args[1]);
                return;
            }
            SetProcessDPIAware();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            string location = Path.GetFullPath(AppDomain.CurrentDomain.BaseDirectory).ToUpperInvariant();
            string name;
            using (var sha = SHA256.Create())
                name = @"Local\MaaAutomatesDailies-" + BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(location)));
            string marker = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, ".installed");
            FileStream installation = null;
            try
            {
                if (File.Exists(marker)) installation = File.Open(marker, FileMode.Open, FileAccess.Read, FileShare.Read);
            }
            catch (IOException ex)
            {
                int error = ex.HResult & 0xffff;
                if (error == 32 || error == 33)
                {
                    // The installer must be able to replace this executable immediately.
                    OpenWhenReady();
                }
                else MessageBox.Show(ex.Message, "无法打开安装目录", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            catch (UnauthorizedAccessException ex)
            {
                MessageBox.Show(ex.Message, "无法打开安装目录", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            bool first;
            using (installation)
            using (var mutex = new Mutex(true, name, out first))
            {
                if (first) Application.Run(new Launcher(installation != null));
                else if (args.Length == 1 && args[0] == "--from-notification") OpenWhenReady();
                else MessageBox.Show("这个目录的 MaaAutomatesDailies 窗口已经打开。", "MaaAutomatesDailies", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }

        private static void OpenWhenReady()
        {
            try { using (Process.Start(UpdateCommand("OpenWhenReady"))) { } }
            catch (Win32Exception launchError) { Trace.WriteLine(launchError); }
        }

        private static void ResumeNotification(string uri)
        {
            const string pattern = @"\Amaaautomatesdailies-login:resume/([0-9]{4}-[0-9]{2}-[0-9]{2})/(0|[1-9][0-9]{0,8})/([0-9a-f]{32})\z";
            Match match = Regex.Match(uri, pattern, RegexOptions.CultureInvariant);
            DateTime day;
            if (!match.Success || !DateTime.TryParseExact(match.Groups[1].Value, "yyyy-MM-dd",
                CultureInfo.InvariantCulture, DateTimeStyles.None, out day)) return;
            if (!File.Exists(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, ".installed"))) return;
            var info = UpdateCommand("ResumeLogin");
            info.Arguments += " -GameDay " + match.Groups[1].Value + " -Instance " + match.Groups[2].Value +
                " -Ticket " + match.Groups[3].Value;
            try { using (Process.Start(info)) { } }
            catch (Win32Exception ex) { Trace.WriteLine(ex.Message); }
        }

        internal static ProcessStartInfo UpdateCommand(string mode)
        {
            string script = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "app", "launcher-update.ps1");
            string ps = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
            int pid;
            using (var current = Process.GetCurrentProcess()) pid = current.Id;
            return new ProcessStartInfo(ps, "-NoProfile -NonInteractive -ExecutionPolicy Bypass -File \"" + script +
                "\" -Mode " + mode + " -ParentId " + pid.ToString(CultureInfo.InvariantCulture)) {
                WorkingDirectory = Environment.SystemDirectory, UseShellExecute = false, CreateNoWindow = true
            };
        }
    }

    internal sealed class Device
    {
        public int index { get; set; }
        public string name { get; set; }
        public override string ToString() { return index + "  ·  " + name; }
    }

    internal sealed class SetupReply
    {
        public string maa_dir { get; set; }
        public string mumu_dir { get; set; }
        public Device[] instances { get; set; }
        public string installer { get; set; }
        public string error { get; set; }
    }

    internal sealed class Configuration
    {
        public string maa_dir { get; set; }
        public string mumu_dir { get; set; }
        public int? instance { get; set; }
        public string daily_time { get; set; }
    }

    internal sealed class CommandFailed : Exception
    {
        internal readonly int ExitCode;
        internal CommandFailed(int code, string reason) : base("退出码 " + code + "。" + reason) { ExitCode = code; }
    }

    // Each command receives its own non-inheritable job handle, held only by the GUI.
    internal sealed class CommandJob : SafeHandleZeroOrMinusOneIsInvalid
    {
        private CommandJob() : base(true) { }

        [StructLayout(LayoutKind.Sequential)]
        private struct BasicLimits
        {
            public long ProcessTime, JobTime;
            public uint Flags;
            public UIntPtr MinWorkingSet, MaxWorkingSet;
            public uint ActiveProcesses;
            public UIntPtr Affinity;
            public uint Priority, Scheduling;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct ExtendedLimits
        {
            public BasicLimits Basic;
            public ulong ReadOperations, WriteOperations, OtherOperations, ReadBytes, WriteBytes, OtherBytes;
            public UIntPtr ProcessMemory, JobMemory, PeakProcessMemory, PeakJobMemory;
        }

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern CommandJob CreateJobObject(IntPtr attributes, string name);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool SetInformationJobObject(CommandJob job, int kind, ref ExtendedLimits limits, uint size);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool AssignProcessToJobObject(CommandJob job, IntPtr process);
        [DllImport("kernel32.dll")]
        private static extern bool CloseHandle(IntPtr handle);

        internal static CommandJob Create()
        {
            var job = CreateJobObject(IntPtr.Zero, null);
            if (job.IsInvalid) throw new Win32Exception(Marshal.GetLastWin32Error());
            try { job.SetKillOnClose(true); return job; }
            catch { job.Dispose(); throw; }
        }

        internal void SetKillOnClose(bool enabled)
        {
            var limits = new ExtendedLimits();
            limits.Basic.Flags = enabled ? 0x2000u : 0u;  // JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE
            if (!SetInformationJobObject(this, 9, ref limits, (uint)Marshal.SizeOf(typeof(ExtendedLimits))))
                throw new Win32Exception(Marshal.GetLastWin32Error());
        }

        internal void Assign(Process process)
        {
            if (!AssignProcessToJobObject(this, process.Handle))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "无法绑定本次操作，已取消启动。");
        }

        protected override bool ReleaseHandle() { return CloseHandle(handle); }
    }

    internal sealed class Launcher : Form, IMessageFilter
    {
        private readonly string root = AppDomain.CurrentDomain.BaseDirectory;
        private string AppFolder { get { return Path.Combine(root, "app"); } }
        private string Python { get { return Path.Combine(root, "runtime", "python.exe"); } }
        private string ConfigPath { get { return Path.Combine(AppFolder, "config.local.json"); } }

        private readonly Color ink = Color.FromArgb(30, 48, 50);
        private readonly Color accent = Color.FromArgb(27, 106, 90);
        private readonly Color mist = Color.FromArgb(245, 248, 247);
        private readonly List<Control> controlsDuringIdle = new List<Control>();
        private readonly JavaScriptSerializer json = new JavaScriptSerializer();
        private readonly TextBox maa = new TextBox();
        private readonly TextBox mumu = new TextBox();
        private readonly ComboBox devices = new ComboBox();
        private readonly DateTimePicker dailyTime = new DateTimePicker();
        private readonly TextBox output = new TextBox();
        private readonly Label status = new Label();
        private readonly LinkLabel historyLink = new LinkLabel { AutoEllipsis = true, Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft, Text = "近七天运行记录" };
        private Form historyWindow;
        private readonly TextBox historyText = new TextBox { Multiline = true, ReadOnly = true, Dock = DockStyle.Fill,
            ScrollBars = ScrollBars.Vertical, BackColor = Color.White, AccessibleName = "近七天运行记录" };
        private string historyReport = "";
        private bool readingHistory;
        private readonly Button managed;
        private readonly Button schedule;
        private readonly LinkLabel advancedToggle = new LinkLabel();
        private readonly TableLayoutPanel details = new TableLayoutPanel();
        private bool advanced, detectionStarted;
        private int? chosenInstance;
        private string chosenInstall;
        private bool fillingDevices, waitingForMumu;
        private string verifiedInstaller, installerDigest;
        private bool busy;
        private volatile bool closing;
        private CommandJob activeJob;
        private System.Windows.Forms.Timer updateTimer;
        private Process updateHelper;
        private bool updateReady;
        private DateTime lastInputUtc, nextUpdateUtc;
        private string[] savedSettings;

        private readonly bool installed;

        public Launcher(bool installed)
        {
            this.installed = installed;
            SuspendLayout();
            Font = new Font("Microsoft YaHei UI", 9F);
            ForeColor = ink;
            BackColor = Color.White;
            Text = "MaaAutomatesDailies · 明日方舟";
            StartPosition = FormStartPosition.CenterScreen;
            MinimumSize = new Size(625, 295);
            ClientSize = new Size(690, 272);

            var rows = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 7, Padding = new Padding(22, 12, 22, 12) };
            rows.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            foreach (int height in new[] { 49, 29, 52, 9, 62, 34 })
                rows.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
            rows.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            Controls.Add(rows);

            var title = Caption("MaaAutomatesDailies", 22, true);
            title.ForeColor = accent;
            rows.Controls.Add(title, 0, 0);
            rows.Controls.Add(Caption("到点更新 MAA 和游戏，跑完日常后关闭模拟器。", 9, false), 0, 1);
            var quick = new TableLayoutPanel { Dock = DockStyle.Fill, Margin = Padding.Empty, ColumnCount = 5, RowCount = 1 };
            foreach (int width in new[] { 76, 90, 120 })
                quick.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, width));
            quick.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            quick.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 136));
            quick.Controls.Add(Caption("每日时间", 10, true), 0, 0);
            dailyTime.Format = DateTimePickerFormat.Custom;
            dailyTime.CustomFormat = "HH':'mm";
            dailyTime.ShowUpDown = true;
            dailyTime.Value = DateTime.Today.AddHours(12).AddMinutes(30);
            dailyTime.Width = 80;
            dailyTime.Anchor = AnchorStyles.Left;
            dailyTime.AccessibleName = "每日运行时间（Windows 本地时间，24 小时制）";
            controlsDuringIdle.Add(dailyTime);
            quick.Controls.Add(dailyTime, 1, 0);
            schedule = ActionButton("应用每日计划", "正在更新 Windows 定时任务", Schedule);
            schedule.Dock = DockStyle.None;
            schedule.Anchor = AnchorStyles.Left;
            schedule.Width = 110;
            schedule.Visible = File.Exists(ConfigPath);
            quick.Controls.Add(schedule, 2, 0);
            managed = ActionButton("一键托管", "正在准备托管", EnableManaged);
            managed.Margin = new Padding(0, 6, 0, 6);
            managed.FlatStyle = FlatStyle.Flat;
            managed.BackColor = accent;
            managed.ForeColor = Color.White;
            managed.FlatAppearance.BorderColor = accent;
            quick.Controls.Add(managed, 4, 0);
            rows.Controls.Add(quick, 0, 2);
            status.Text = "点击“一键托管”，将自动准备组件、设置每日计划并立即运行一次。";
            status.TextAlign = ContentAlignment.MiddleLeft;
            status.BackColor = mist;
            status.Padding = new Padding(10, 0, 10, 0);
            status.Dock = DockStyle.Fill;
            status.Margin = Padding.Empty;
            rows.Controls.Add(status, 0, 4);
            advancedToggle.Text = "高级设置与日志";
            advancedToggle.AutoSize = true;
            advancedToggle.Anchor = AnchorStyles.Left;
            advancedToggle.LinkColor = accent;
            advancedToggle.LinkClicked += async delegate {
                SetAdvanced(!advanced);
                if (advanced && !busy && !detectionStarted)
                    await Execute("正在检测安装和实例", () => Detect(false));
            };
            var links = new TableLayoutPanel { Dock = DockStyle.Fill, Margin = Padding.Empty, RowCount = 1, ColumnCount = 2 };
            links.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            links.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            historyLink.LinkColor = accent;
            historyLink.LinkClicked += delegate { ShowHistory(); };
            links.Controls.Add(historyLink, 0, 0);
            links.Controls.Add(advancedToggle, 1, 0);
            rows.Controls.Add(links, 0, 5);
            details.Dock = DockStyle.Fill;
            details.Margin = Padding.Empty;
            details.ColumnCount = 1;
            details.RowCount = 3;
            details.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            details.RowStyles.Add(new RowStyle(SizeType.Absolute, 116));
            details.RowStyles.Add(new RowStyle(SizeType.Absolute, 46));
            details.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            details.Visible = false;
            rows.Controls.Add(details, 0, 6);

            var settings = new TableLayoutPanel { Dock = DockStyle.Fill, Margin = Padding.Empty, RowCount = 3, ColumnCount = 4 };
            settings.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 86));
            settings.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            settings.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 92));
            settings.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 125));
            for (int i = 0; i < 3; i++) settings.RowStyles.Add(new RowStyle(SizeType.Percent, 100F / 3));
            details.Controls.Add(settings, 0, 0);
            AddPath(settings, 0, "MAA 目录", maa, "下载 MAA…", DownloadMaa);
            AddPath(settings, 1, "MuMu 目录", mumu, "下载安装器…", DownloadMumu);
            settings.Controls.Add(Caption("MuMu 实例", 9, false), 0, 2);
            devices.Dock = DockStyle.Fill;
            devices.Margin = new Padding(1, 7, 6, 4);
            devices.DropDownStyle = ComboBoxStyle.DropDown;
            devices.AccessibleName = "MuMu 实例，可选择名称或输入数字索引";
            devices.TextChanged += delegate {
                int? index = CurrentIndex();
                if (!fillingDevices && index.HasValue) RememberInstance(index);
            };
            devices.SelectionChangeCommitted += delegate {
                var selected = devices.SelectedItem as Device;
                if (selected != null) RememberInstance(selected.index);
            };
            controlsDuringIdle.Add(devices);
            settings.Controls.Add(devices, 1, 2);
            settings.Controls.Add(ActionButton("自动检测", "正在检测安装和实例", () => Detect(true)), 2, 2);
            settings.Controls.Add(ActionButton("保存配置", "正在保存配置", () => { SaveConfig(); return Task.FromResult("配置已保存。如需更新 Windows 定时任务，请点击“应用每日计划”。"); }), 3, 2);

            var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Margin = Padding.Empty, Padding = new Padding(0, 6, 0, 0) };
            var daily = ActionButton("运行日常", "正在运行日常", () => RunDaily(false));
            daily.Dock = DockStyle.None;
            daily.Width = 116;
            actions.Controls.Add(daily);
            var check = ActionButton("检查配置与版本", "正在检查配置与版本", () => RunDaily(true));
            check.Dock = DockStyle.None;
            check.Width = 132;
            actions.Controls.Add(check);
            var open = new LinkLabel { Text = "打开日志目录", AutoSize = true, Margin = new Padding(12, 9, 0, 0), LinkColor = accent };
            open.LinkClicked += delegate { OpenLogDirectory(); };
            actions.Controls.Add(open);
            details.Controls.Add(actions, 0, 1);
            output.Multiline = true;
            output.WordWrap = false;
            output.ReadOnly = true;
            output.ScrollBars = ScrollBars.Both;
            output.Font = new Font("Consolas", 9F);
            output.BackColor = mist;
            output.ForeColor = ink;
            output.Dock = DockStyle.Fill;
            output.Margin = new Padding(0, 3, 0, 0);
            output.AccessibleName = "运行输出";
            details.Controls.Add(output, 0, 2);
            Shown += delegate
            {
                ReadConfig();
                var historyTimer = new System.Windows.Forms.Timer { Interval = 15000 };
                historyTimer.Tick += async delegate { await RefreshHistory(); };
                FormClosed += delegate { historyTimer.Dispose(); historyText.Dispose(); };
                historyTimer.Start();
                BeginInvoke((Action)(async () => await RefreshHistory()));
                if (File.Exists(ConfigPath))
                    status.Text = "已载入本机配置。改好时间后可点“应用每日计划”。点“一键托管”会立即跑一次日常。";
                bool reopened = Environment.GetEnvironmentVariable("MAA_LAUNCHER_UPDATED_REOPEN") == "1";
                Environment.SetEnvironmentVariable("MAA_LAUNCHER_UPDATED_REOPEN", null);
                if (installed)
                {
                    savedSettings = SettingsValues();
                    lastInputUtc = DateTime.UtcNow;
                    if (reopened) nextUpdateUtc = lastInputUtc.AddHours(12);
                    Application.AddMessageFilter(this);
                    updateTimer = new System.Windows.Forms.Timer { Interval = 1000 };
                    updateTimer.Tick += CheckLauncherUpdate;
                    updateTimer.Start();
                }
            };
            FormClosing += OnClosing;
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            ResumeLayout(true);
        }

        private void ShowHistory()
        {
            if (historyWindow != null) { historyWindow.Activate(); return; }
            var view = new Form { Text = "近七天运行记录 · 北京时间", StartPosition = FormStartPosition.CenterParent,
                ClientSize = new Size(670, 490), MinimumSize = new Size(420, 280), Font = Font };
            historyText.Text = historyReport;
            view.Controls.Add(historyText);
            view.FormClosing += delegate { view.Controls.Remove(historyText); };
            view.FormClosed += delegate { historyWindow = null; };
            historyWindow = view;
            view.Show(this);
            BeginInvoke((Action)(async () => await RefreshHistory()));
        }

        private async Task RefreshHistory()
        {
            if (closing || readingHistory) return;
            int? index = CurrentIndex() ?? chosenInstance;
            if (!index.HasValue)
            {
                historyLink.Text = "近七天运行记录";
                historyReport = "选择 MuMu 实例后即可查看记录。";
                if (historyWindow != null) historyText.Text = historyReport;
                return;
            }
            readingHistory = true;
            try
            {
                var info = new ProcessStartInfo(Python, "-B -X utf8 " + Quote(Path.Combine(AppFolder, "run_history.py")) +
                    " " + index.Value.ToString(CultureInfo.InvariantCulture)) { WorkingDirectory = AppFolder,
                    UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true,
                    StandardOutputEncoding = Encoding.UTF8 };
                string data = await Task.Run(() => {
                    using (var p = Process.Start(info)) {
                        string result = p.StandardOutput.ReadToEnd();
                        p.WaitForExit();
                        if (p.ExitCode != 0) throw new IOException("读取运行记录失败");
                        return result;
                    }
                });
                if (closing || IsDisposed || index != (CurrentIndex() ?? chosenInstance)) return;
                var report = json.Deserialize<Dictionary<string, string>>(data);
                historyLink.Text = "近七天记录  ·  " + report["summary"];
                historyReport = "MuMu 实例 " + index + "  ·  北京时间，每日 04:00 换游戏日\r\n\r\n" +
                    report["report"].Replace("\n", "\r\n");
            }
            catch (Exception ex)
            {
                if (closing || IsDisposed) return;
                historyLink.Text = "近七天记录  ·  暂时无法读取";
                historyReport = ex.Message;
            }
            finally { readingHistory = false; }
            if (historyWindow != null && historyText.Text != historyReport) historyText.Text = historyReport;
        }

        public bool PreFilterMessage(ref Message message)
        {
            int id = message.Msg;
            if ((id >= 0x100 && id <= 0x109) || (id >= 0x200 && id <= 0x20e) || (id >= 0xa0 && id <= 0xad))
                lastInputUtc = DateTime.UtcNow;
            return false;
        }

        private string[] SettingsValues()
        {
            int? index = CurrentIndex();
            return new[] { maa.Text, mumu.Text, index.HasValue ? index.Value.ToString(CultureInfo.InvariantCulture) : devices.Text, SelectedDailyTime() };
        }

        private void CheckLauncherUpdate(object sender, EventArgs e)
        {
            if (closing) return;
            try
            {
                if (updateHelper != null && updateHelper.HasExited)
                {
                    updateHelper.Dispose();
                    updateHelper = null;
                    updateReady = false;
                }
                if (updateHelper == null)
                {
                    if (DateTime.UtcNow < nextUpdateUtc) return;
                    nextUpdateUtc = DateTime.UtcNow.AddHours(12);
                    StartUpdateCheck();
                    return;
                }
                if (!updateReady || busy || waitingForMumu || !Enabled || (advanced && ContainsFocus) ||
                    (DateTime.UtcNow - lastInputUtc).TotalSeconds < 60 || !SettingsValues().SequenceEqual(savedSettings)) return;

                // EOF is a normal user exit. Only this idle handoff authorizes reopening.
                updateReady = false;
                byte[] reopen = Encoding.ASCII.GetBytes("REOPEN\n");
                var pipe = updateHelper.StandardInput.BaseStream;
                pipe.Write(reopen, 0, reopen.Length);
                pipe.Flush();
                Close();
            }
            catch (Exception ex) { Append("启动器更新检查暂未完成：" + ex.Message); }
        }

        private void StartUpdateCheck()
        {
            string script = Path.Combine(AppFolder, "launcher-update.ps1");
            if (!File.Exists(script)) return;
            var info = Program.UpdateCommand("Gui");
            info.RedirectStandardInput = true;
            info.RedirectStandardOutput = true;
            var helper = new Process { StartInfo = info };
            helper.OutputDataReceived += delegate(object s, DataReceivedEventArgs args)
            {
                if (args.Data != "MAA_UPDATE_READY" || closing) return;
                try { BeginInvoke((Action)delegate { if (updateHelper == helper) updateReady = true; }); }
                catch (InvalidOperationException) { }
            };
            try
            {
                helper.Start();
                helper.BeginOutputReadLine();
                updateHelper = helper;
            }
            catch
            {
                helper.Dispose();
                throw;
            }
        }

        private void SetAdvanced(bool show)
        {
            if (advanced == show) return;
            advanced = show;
            advancedToggle.Text = show ? "收起高级设置" : "高级设置与日志";
            details.Visible = show;
            schedule.Visible = show || File.Exists(ConfigPath);
            if (WindowState != FormWindowState.Normal) return;
            var area = Screen.FromControl(this).WorkingArea;
            float scale;
            using (var graphics = CreateGraphics()) scale = graphics.DpiY / 96F;
            int frame = Height - ClientSize.Height;
            Height = Math.Min(area.Height, (int)Math.Ceiling((show ? 565 : 272) * scale) + frame);
            if (Bottom > area.Bottom) Top = Math.Max(area.Top, area.Bottom - Height);
        }

        private Label Caption(string text, float size, bool bold)
        {
            return new Label { Text = text, AutoSize = false, Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft, Margin = Padding.Empty,
                Font = new Font(Font.FontFamily, size, bold ? FontStyle.Bold : FontStyle.Regular) };
        }

        private Button ActionButton(string text, string active, Func<Task<string>> action)
        {
            var button = new Button { Text = text, Dock = DockStyle.Fill, Height = 32,
                Margin = new Padding(2, 3, 3, 4), UseVisualStyleBackColor = true };
            button.Click += async delegate { await Execute(active, action); };
            controlsDuringIdle.Add(button);
            return button;
        }

        private void AddPath(TableLayoutPanel grid, int row, string label, TextBox input, string title, Func<Task<string>> download)
        {
            grid.Controls.Add(Caption(label, 9, false), 0, row);
            input.Dock = DockStyle.Fill;
            input.Margin = new Padding(1, 7, 6, 4);
            input.AccessibleName = label;
            controlsDuringIdle.Add(input);
            grid.Controls.Add(input, 1, row);
            grid.Controls.Add(ActionButton("浏览…", "选择目录", async delegate
            {
                string path = PickFolder("请选择" + label, input.Text);
                if (path == null) return "已取消选择";
                input.Text = path;
                return await Detect(true);
            }), 2, row);
            grid.Controls.Add(ActionButton(title, title, download), 3, row);
        }

        private string PickFolder(string title, string current)
        {
            using (var picker = new FolderBrowserDialog { Description = title, ShowNewFolderButton = true })
            {
                if (Directory.Exists(current)) picker.SelectedPath = current;
                return picker.ShowDialog(this) == DialogResult.OK ? picker.SelectedPath : null;
            }
        }

        private int? CurrentIndex()
        {
            var device = devices.SelectedItem as Device;
            if (device != null && devices.Text == device.ToString()) return device.index;
            int value;
            return int.TryParse(devices.Text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out value) && value >= 0
                ? (int?)value : null;
        }

        private void RememberInstance(int? index)
        {
            chosenInstance = index;
            chosenInstall = mumu.Text;
        }

        private static string InstallIdentity(string path)
        {
            if (String.IsNullOrWhiteSpace(path)) return "";
            string dir = Path.GetFullPath(Environment.ExpandEnvironmentVariables(path.Trim().Trim('"')));
            if (File.Exists(dir)) dir = Path.GetDirectoryName(dir);
            if (Directory.Exists(Path.Combine(dir, "nx_main"))) dir = Path.Combine(dir, "nx_main");
            return dir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }

        private void FillInstances(Device[] found)
        {
            fillingDevices = true;
            try
            {
                devices.Items.Clear();
                devices.Text = "";
                devices.Items.AddRange(found);
                if (chosenInstance.HasValue)
                {
                    var match = found.FirstOrDefault(d => d.index == chosenInstance);
                    if (match != null && String.Equals(InstallIdentity(chosenInstall), InstallIdentity(mumu.Text), StringComparison.OrdinalIgnoreCase))
                        devices.SelectedItem = match;
                    else
                        devices.Text = chosenInstance.Value.ToString(CultureInfo.InvariantCulture);
                }
                else if (found.Length == 1)
                    devices.SelectedIndex = 0;
            }
            finally { fillingDevices = false; }
        }

        private bool ChooseManagedInstance()
        {
            using (var dialog = new Form())
            {
                dialog.Text = "选择 MuMu 实例";
                dialog.Font = Font;
                dialog.StartPosition = FormStartPosition.CenterParent;
                dialog.FormBorderStyle = FormBorderStyle.FixedDialog;
                dialog.MaximizeBox = dialog.MinimizeBox = false;
                dialog.ShowInTaskbar = false;
                dialog.AutoScaleMode = AutoScaleMode.Font;
                dialog.ClientSize = new Size(440, 155);
                var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(14), ColumnCount = 1, RowCount = 3 };
                layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
                layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
                layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
                layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 39));
                var prompt = chosenInstance.HasValue ? "上次选的实例未匹配，请选择本次要托管的账号所在实例。" : "请选择游戏账号所在的实例。以后会自动使用这个选择。";
                layout.Controls.Add(Caption(prompt, 9, false), 0, 0);
                var choices = new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "目标 MuMu 实例" };
                choices.Items.AddRange(devices.Items.Cast<Device>().ToArray());
                layout.Controls.Add(choices, 0, 1);
                var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, WrapContents = false };
                var cancel = new Button { Text = "取消", AutoSize = true, DialogResult = DialogResult.Cancel };
                var use = new Button { Text = "继续托管", AutoSize = true, DialogResult = DialogResult.OK, Enabled = false };
                choices.SelectedIndexChanged += delegate { use.Enabled = choices.SelectedIndex >= 0; };
                buttons.Controls.Add(cancel);
                buttons.Controls.Add(use);
                layout.Controls.Add(buttons, 0, 2);
                dialog.Controls.Add(layout);
                dialog.AcceptButton = use;
                dialog.CancelButton = cancel;
                if (dialog.ShowDialog(this) != DialogResult.OK) return false;
                var selected = (Device)choices.SelectedItem;
                devices.SelectedItem = selected;
                RememberInstance(selected.index);
                return true;
            }
        }

        private void ReadConfig()
        {
            if (!File.Exists(ConfigPath)) return;
            try
            {
                var cfg = json.Deserialize<Configuration>(File.ReadAllText(ConfigPath, Encoding.UTF8));
                if (cfg == null) throw new InvalidDataException("空配置");
                maa.Text = cfg.maa_dir ?? "";
                mumu.Text = cfg.mumu_dir ?? "";
                if (cfg.instance.HasValue) devices.Text = cfg.instance.Value.ToString(CultureInfo.InvariantCulture);
                RememberInstance(cfg.instance);
                if (cfg.daily_time != null)
                {
                    DateTime parsed;
                    if (DateTime.TryParseExact(cfg.daily_time, "HH':'mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out parsed))
                        dailyTime.Value = DateTime.Today.Add(parsed.TimeOfDay);
                    else
                        Append("配置中的每日时间格式有误，已使用 12:30。");
                }
            }
            catch (Exception ex) { Append("本机配置读取失败：" + ex.Message); }
        }

        private string InstalledPath(TextBox input, string label, params string[] files)
        {
            string value = Environment.ExpandEnvironmentVariables(input.Text.Trim().Trim('"'));
            if (!Path.IsPathRooted(value) || !Directory.Exists(value))
                throw new InvalidDataException("请选择已安装的 " + label + " 目录。");
            string dir = Path.GetFullPath(value);
            if (label == "MuMu" && !File.Exists(Path.Combine(dir, "mumu-cli.exe")) && Directory.Exists(Path.Combine(dir, "nx_main")))
                dir = Path.Combine(dir, "nx_main");
            foreach (string file in files)
                if (!File.Exists(Path.Combine(dir, file))) throw new FileNotFoundException(label + " 目录中缺少 " + file + "。");
            input.Text = dir;
            return dir;
        }

        private void SaveConfig()
        {
            var cfg = new Configuration {
                maa_dir = InstalledPath(maa, "MAA", "MAA.exe", "MaaCore.dll"),
                mumu_dir = InstalledPath(mumu, "MuMu", "mumu-cli.exe", "adb.exe"),
                instance = CurrentIndex(),
                daily_time = SelectedDailyTime()
            };
            if (!cfg.instance.HasValue) throw new InvalidDataException("请选择 MuMu 实例，或填写非负整数索引。");
            string temp = Path.Combine(AppFolder, ".config-" + Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                File.WriteAllText(temp, json.Serialize(cfg) + Environment.NewLine, new UTF8Encoding(false));
                if (File.Exists(ConfigPath)) File.Replace(temp, ConfigPath, null);
                else File.Move(temp, ConfigPath);
                RememberInstance(cfg.instance);
                schedule.Visible = true;
                if (updateTimer != null) savedSettings = SettingsValues();
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }

        private async Task<string> Detect(bool useFields)
        {
            detectionStarted = true;
            var args = new List<string> { "detect" };
            if (useFields && !String.IsNullOrWhiteSpace(maa.Text)) args.AddRange(new[] { "--maa", maa.Text.Trim() });
            if (useFields && !String.IsNullOrWhiteSpace(mumu.Text)) args.AddRange(new[] { "--mumu", mumu.Text.Trim() });
            var reply = await Setup(args.ToArray());
            if (closing) throw new OperationCanceledException();
            maa.Text = reply.maa_dir ?? "";
            mumu.Text = reply.mumu_dir ?? "";
            Device[] found = reply.instances ?? new Device[0];
            FillInstances(found);
            if (String.IsNullOrWhiteSpace(maa.Text) || String.IsNullOrWhiteSpace(mumu.Text))
                return "检测完成，请浏览或下载缺少的软件";
            return found.Length == 0 ? "未查到实例，可输入 MuMu 的实例索引" : "检测到 " + found.Length + " 个 MuMu 实例";
        }

        private async Task<string> DownloadMaa()
        {
            string dest = PickFolder("选择一个新的或空的 MAA 安装目录", "");
            if (dest == null) return "已取消下载";
            var reply = await Setup("download-maa", "--dest", dest);
            if (closing) throw new OperationCanceledException();
            if (!Directory.Exists(reply.maa_dir)) throw new InvalidDataException("下载未返回有效的 MAA 目录。");
            maa.Text = reply.maa_dir;
            return "MAA 下载完成，可保存配置";
        }

        private static string FileDigest(string path)
        {
            using (var hash = SHA256.Create())
            using (var stream = File.OpenRead(path)) return Convert.ToBase64String(hash.ComputeHash(stream));
        }

        private Task<string> DownloadMumu() { return InstallMumu(true); }

        private async Task<string> InstallMumu(bool confirm)
        {
            if (!File.Exists(verifiedInstaller) || await Task.Run(() => FileDigest(verifiedInstaller)) != installerDigest)
            {
                var reply = await Setup("download-mumu");
                if (!File.Exists(reply.installer)) throw new FileNotFoundException("未找到下载的 MuMu 安装器。");
                verifiedInstaller = reply.installer;
                installerDigest = await Task.Run(() => FileDigest(verifiedInstaller));
            }
            if (closing) throw new OperationCanceledException();
            if (confirm && MessageBox.Show(this, "MuMu 官方安装器已下载。\n\n" + verifiedInstaller + "\n\n现在启动安装向导？", "安装 MuMu",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return "MuMu 安装器已保存到 " + verifiedInstaller;
            if (closing) throw new OperationCanceledException();
            await Task.Run(delegate
            {
                if (closing) throw new OperationCanceledException();
                using (Process.Start(new ProcessStartInfo(verifiedInstaller) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(verifiedInstaller) })) { }
            });
            waitingForMumu = true;
            return "已打开 MuMu 安装向导。可点击“一键托管”，安装完成后会自动继续。";
        }

        private void Step(string text)
        {
            if (closing) throw new OperationCanceledException();
            status.Text = text;
            Append(text);
        }

        private async Task<string> EnableManaged()
        {
            if (!CurrentIndex().HasValue && (chosenInstance.HasValue || !String.IsNullOrWhiteSpace(devices.Text)))
            {
                SetAdvanced(true);
                return "请先在“MuMu 实例”中选择目标实例，或输入它的数字索引。";
            }
            if (!waitingForMumu) await Detect(detectionStarted);
            if (String.IsNullOrWhiteSpace(maa.Text))
            {
                Step("正在准备 MAA，缺少时会从官方发行版下载。");
                var reply = await Setup("ensure-maa");
                if (closing) throw new OperationCanceledException();
                if (!Directory.Exists(reply.maa_dir)) throw new DirectoryNotFoundException("未能准备 MAA 安装目录。");
                maa.Text = reply.maa_dir;
            }
            if (waitingForMumu || String.IsNullOrWhiteSpace(mumu.Text))
            {
                if (!waitingForMumu)
                {
                    Step("正在打开 MuMu 官方安装向导。");
                    await InstallMumu(false);
                }
                Step("请在 MuMu 向导中完成安装并保持本窗口打开，安装就绪后会自动继续托管。");
                string preferred = String.IsNullOrWhiteSpace(mumu.Text) ? chosenInstall : mumu.Text.Trim();
                try
                {
                    var args = String.IsNullOrWhiteSpace(preferred) ? new[] { "wait-mumu" } : new[] { "wait-mumu", "--mumu", preferred };
                    var reply = await Setup(args);
                    if (closing) throw new OperationCanceledException();
                    if (!Directory.Exists(reply.mumu_dir) || reply.instances == null)
                        throw new InvalidDataException("未能读取 MuMu 安装目录或实例列表。");
                    mumu.Text = reply.mumu_dir;
                    FillInstances(reply.instances);
                    waitingForMumu = false;
                }
                catch (Exception ex)
                {
                    if (closing) throw;
                    Append(ex.Message);
                    SetAdvanced(true);
                    status.ForeColor = Color.Firebrick;
                    return "MuMu 尚未就绪。安装后可点“一键托管”重试，也可在高级设置中重新打开安装器。";
                }
            }
            if (devices.Items.Count == 0 && !chosenInstance.HasValue)
            {
                Step("MuMu 尚无实例，正在准备首个安卓实例。");
                var reply = await Setup("ensure-instance", "--mumu", mumu.Text);
                if (closing) throw new OperationCanceledException();
                FillInstances(reply.instances ?? new Device[0]);
            }
            if (!(devices.SelectedItem is Device))
            {
                if (devices.Items.Count == 0)
                {
                    SetAdvanced(true);
                    return chosenInstance.HasValue ? "原选实例未找到。请在 MuMu 中恢复或创建目标实例，再点“一键托管”。" :
                        "未检测到安卓实例。请在 MuMu 中创建实例，再点“一键托管”。";
                }
                if (!ChooseManagedInstance()) return "已取消选择实例，本次未启用托管。";
            }

            Step("正在设置每日 " + SelectedDailyTime() + " 的计划任务。");
            string plan = await Schedule();
            Step(plan + " 正在执行本次日常。");
            bool retriedLogin = false;
            while (true)
            {
                try
                {
                    await DailyCommand(false);
                    return "本次日常已完成。以后每天 " + SelectedDailyTime() + " 自动运行。";
                }
                catch (CommandFailed ex)
                {
                    if (closing) throw;
                    if (ex.ExitCode == 2) return "每日计划已生效，已有日常正在运行。";
                    if (ex.ExitCode == 3)
                    {
                        if (installed)
                            return "每日计划已生效。点击 Windows 登录通知，在 MuMu 中登录并进入游戏首页后会自动继续。也可从高级设置运行日常。";
                        if (!retriedLogin && MessageBox.Show(this, "每日计划已生效。请在 MuMu 中按游戏提示完成登录或账号验证，进入游戏首页后点“确定”继续本次日常。点“取消”可稍后从启动器运行日常。",
                            "等待游戏登录或验证", MessageBoxButtons.OKCancel, MessageBoxIcon.Information) == DialogResult.OK)
                        {
                            retriedLogin = true;
                            Step("正在继续本次日常。");
                            continue;
                        }
                        SetAdvanced(true);
                        return "每日计划已生效。进入游戏首页后，点击“运行日常”即可继续。";
                    }
                    Append(ex.Message);
                }
                catch (Exception ex)
                {
                    if (closing) throw;
                    Append(ex.Message);
                }
                status.ForeColor = Color.Firebrick;
                SetAdvanced(true);
                return "每日计划已生效，本次日常未完成。查看日志处理后，点击“运行日常”重试。";
            }
        }

        private async Task<string> RunDaily(bool check)
        {
            SaveConfig();
            await DailyCommand(check);
            return check ? "配置与版本检查已完成" : "日常执行结束，请查看运行结果";
        }

        private Task<string> DailyCommand(bool check)
        {
            return Command(Python, PythonArgs("run_daily.py", check ? new[] { "--check" } : new string[0]), false);
        }

        private string SelectedDailyTime()
        {
            return dailyTime.Value.ToString("HH':'mm", CultureInfo.InvariantCulture);
        }

        private async Task<string> Schedule()
        {
            SaveConfig();
            string time = SelectedDailyTime();
            string ps = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
            const string command = "[Console]::OutputEncoding=[Text.UTF8Encoding]::new($false); $ErrorActionPreference='Stop'; " +
                "& (Join-Path (Get-Location) 'register-task.ps1') -PythonPath $env:MAA_LAUNCHER_PYTHON -DailyTime $env:MAA_LAUNCHER_DAILY_TIME";
            await Command(ps, new[] { "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass",
                "-EncodedCommand", Convert.ToBase64String(Encoding.Unicode.GetBytes(command)) }, false, time);
            return "定时任务已设为每日 " + time + "（Windows 本地时间）。";
        }

        private string[] PythonArgs(string module, params string[] args)
        {
            return new[] { "-B", "-u", "-X", "utf8", Path.Combine(AppFolder, module) }.Concat(args).ToArray();
        }

        private async Task<SetupReply> Setup(params string[] args)
        {
            string last = await Command(Python, PythonArgs("setup_tools.py", args), true);
            var reply = json.Deserialize<SetupReply>(last);
            if (reply == null) throw new InvalidDataException("安装工具没有返回结果。");
            if (!String.IsNullOrEmpty(reply.error)) throw new InvalidDataException(reply.error);
            return reply;
        }

        private static string Quote(string arg)
        {
            // Windows argv quoting, also handles a quoted directory ending in backslash.
            var escaped = new StringBuilder("\"");
            int slashes = 0;
            foreach (char c in arg)
            {
                if (c == '\\') { slashes++; continue; }
                if (c == '"') escaped.Append('\\', 2 * slashes + 1);
                else escaped.Append('\\', slashes);
                escaped.Append(c);
                slashes = 0;
            }
            return escaped.Append('\\', 2 * slashes).Append('"').ToString();
        }

        private async Task<string> Command(string exe, string[] args, bool jsonResult, string scheduleTime = null)
        {
            if (closing) throw new OperationCanceledException();
            using (var job = CommandJob.Create())
            {
                activeJob = job;
                bool exited = false;
                try
                {
                    string result = await Task.Run(() => RunCommand(exe, args, jsonResult, job, () => exited = true, scheduleTime));
                    if (closing) throw new OperationCanceledException();
                    return result;
                }
                finally
                {
                    activeJob = null;
                    // Both a completed check and an error may leave MuMu open for user input.
                    if (!closing && exited) job.SetKillOnClose(false);
                }
            }
        }

        private string RunCommand(string exe, string[] args, bool jsonResult, CommandJob job, Action onExit, string scheduleTime)
        {
            if (!File.Exists(exe)) throw new FileNotFoundException("运行文件缺失，请完整解压程序包：" + exe);
            // The gate does no work until assigned, including when the GUI dies between
            // Process.Start and Assign. Loss of the only writer makes the gate see EOF.
            const string gate = "import subprocess,sys\nsys.exit(subprocess.call(sys.argv[1:],stdin=subprocess.DEVNULL,creationflags=subprocess.CREATE_NO_WINDOW) " +
                "if sys.stdin.buffer.read(1)==bytes([1]) else 125)";
            var gatedArgs = new[] { "-I", "-S", "-B", "-c", gate, exe }.Concat(args);
            var info = new ProcessStartInfo(Python, String.Join(" ", gatedArgs.Select(Quote))) {
                WorkingDirectory = AppFolder, UseShellExecute = false, CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
                RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true
            };
            info.EnvironmentVariables["PYTHONIOENCODING"] = "utf-8";
            info.EnvironmentVariables["MAA_LAUNCHER_PYTHON"] = Python;
            info.EnvironmentVariables["MAA_LAUNCHER_GUI"] = "1";
            if (scheduleTime != null) info.EnvironmentVariables["MAA_LAUNCHER_DAILY_TIME"] = scheduleTime;
            using (var process = new Process { StartInfo = info })
            {
                string last = "", error = "";
                var outputEnded = new TaskCompletionSource<bool>();
                var errorEnded = new TaskCompletionSource<bool>();
                process.OutputDataReceived += delegate(object sender, DataReceivedEventArgs e) {
                    if (e.Data == null) outputEnded.TrySetResult(true);
                    else if (e.Data.Length != 0) { last = e.Data; if (!jsonResult) PostLine(last); }
                };
                process.ErrorDataReceived += delegate(object sender, DataReceivedEventArgs e) {
                    if (e.Data == null) errorEnded.TrySetResult(true);
                    else if (e.Data.Length != 0) { error = e.Data; PostLine(error); }
                };
                process.Start();
                using (var input = process.StandardInput)
                {
                    job.Assign(process);
                    input.BaseStream.WriteByte(1);
                    input.BaseStream.Flush();
                }
                process.BeginOutputReadLine();
                process.BeginErrorReadLine();
                // Parameterless WaitForExit also waits for pipe EOF. A resident
                // emulator or adb server can retain a pipe after the backend exits.
                while (!process.WaitForExit(60000)) { }
                onExit();
                if (!Task.WaitAll(new Task[] { outputEnded.Task, errorEnded.Task }, 1000))
                {
                    process.CancelOutputRead();
                    process.CancelErrorRead();
                }
                if (process.ExitCode != 0)
                {
                    string reason = String.IsNullOrWhiteSpace(error) ? last : error;
                    if (jsonResult && last.StartsWith("{"))
                    {
                        var result = json.Deserialize<SetupReply>(last);
                        if (result != null && !String.IsNullOrEmpty(result.error)) reason = result.error;
                    }
                    if (args.Contains(Path.Combine(AppFolder, "run_daily.py")) && process.ExitCode == 2)
                        reason = "另一项日常任务正在运行。";
                    throw new CommandFailed(process.ExitCode, reason);
                }
                return last;
            }
        }

        private async Task<bool> Execute(string active, Func<Task<string>> action)
        {
            if (busy || closing) return false;
            busy = true;
            foreach (var control in controlsDuringIdle) control.Enabled = false;
            status.ForeColor = accent;
            status.Text = active + "…";
            Append(active);
            bool ok = false;
            try
            {
                string result = await action();
                if (closing) return false;
                status.Text = result;
                Append(status.Text);
                ok = true;
            }
            catch (Exception ex)
            {
                if (closing) return false;
                status.Text = "操作失败";
                status.ForeColor = Color.Firebrick;
                Append(ex.Message);
                SetAdvanced(true);
            }
            finally
            {
                busy = false;
                lastInputUtc = DateTime.UtcNow;
                if (!closing)
                    foreach (var control in controlsDuringIdle) control.Enabled = true;
            }
            return ok;
        }

        private void PostLine(string value)
        {
            if (closing || IsDisposed || !IsHandleCreated) return;
            try { BeginInvoke((Action)(() => Append(value))); }
            catch (InvalidOperationException) { }
        }

        private void Append(string value)
        {
            if (closing) return;
            if (output.TextLength > 90000) output.Text = output.Text.Substring(30000);
            output.AppendText(value + Environment.NewLine);
        }

        private void OpenLogDirectory()
        {
            try
            {
                string logs = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"MAA-Daily\logs");
                Directory.CreateDirectory(logs);
                Process.Start(new ProcessStartInfo(logs) { UseShellExecute = true });
            }
            catch (Exception ex) { Append(ex.Message); }
        }

        private void OnClosing(object sender, FormClosingEventArgs e)
        {
            if (busy && !closing && e.CloseReason == CloseReason.UserClosing &&
                MessageBox.Show(this, "停止本窗口启动的操作并退出？", "MaaAutomatesDailies",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
            {
                e.Cancel = true;
                return;
            }
            closing = true;
            if (activeJob != null) activeJob.Dispose();
            if (updateTimer != null)
            {
                updateTimer.Dispose();
                Application.RemoveMessageFilter(this);
            }
            if (updateHelper != null)
            {
                try { updateHelper.StandardInput.BaseStream.Close(); }
                catch (IOException) { }
                finally { updateHelper.Dispose(); }
            }
        }
    }
}
