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
[assembly: AssemblyVersion("0.14.1.0")]

namespace MaaAutomatesDailies
{
    internal static class Program
    {
        internal const string ProductDisplayName = "MAD方舟日常托管";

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
                else MessageBox.Show("无法打开程序所在目录，请稍后重试。", "无法打开程序", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            catch (UnauthorizedAccessException)
            {
                MessageBox.Show("没有访问程序目录的权限，请检查后重试。", "无法打开程序", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            bool first;
            using (installation)
            using (var mutex = new Mutex(true, name, out first))
            {
                if (first) Application.Run(new Launcher(installation != null));
                else if (args.Length == 1 && args[0] == "--from-notification") OpenWhenReady();
                else MessageBox.Show("启动器窗口已经打开了。", ProductDisplayName, MessageBoxButtons.OK, MessageBoxIcon.Information);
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
        public bool running { get; set; }
        public bool? has_arknights { get; set; }
        public override string ToString() { return index + "  ·  " + name; }
        public string PickerLabel()
        {
            string gameText = has_arknights.HasValue
                ? (has_arknights.Value ? "已装明日方舟" : "未装明日方舟")
                : "未启动，暂未检测";
            string stateText = running ? "运行中" : "未运行";
            return name + "（" + gameText + " · " + stateText + "）";
        }
    }

    internal sealed class PickerItem
    {
        internal readonly Device Device;
        internal PickerItem(Device device) { Device = device; }
        public override string ToString() { return Device.PickerLabel(); }
    }

    internal sealed class SetupReply
    {
        public string maa_dir { get; set; }
        public string mumu_dir { get; set; }
        public Device[] instances { get; set; }
        public string installer { get; set; }
        public string error { get; set; }
        public bool ok { get; set; }
        public int width { get; set; }
        public int height { get; set; }
        public string mode { get; set; }
        public bool restarted { get; set; }
    }

    internal sealed class Configuration
    {
        public string maa_dir { get; set; }
        public string mumu_dir { get; set; }
        public int? instance { get; set; }
        public string daily_time { get; set; }
        public string schedule_mode { get; set; }
        public bool wake_to_run { get; set; }
        public bool logon_prompt_dismissed { get; set; }
    }

    internal sealed class StageMessage
    {
        public string title { get; set; }
        public string advice { get; set; }
        public string action { get; set; }
        public string notify_title { get; set; }
    }

    internal sealed class DayEntry
    {
        public string day { get; set; }
        public string status { get; set; }
        public string finished_at { get; set; }
        public string label { get; set; }
        public string warning { get; set; }
        public string failure_stage { get; set; }
        public string failure_kind { get; set; }
    }

    internal sealed class LauncherStatus
    {
        public bool running { get; set; }
        public Dictionary<string, object> active_run { get; set; }
        public bool scheduled { get; set; }
        public bool schedule_enabled { get; set; }
        public string schedule_mode { get; set; }
        public string schedule_time { get; set; }
        public string schedule_due { get; set; }
        public bool wake_to_run { get; set; }
        public bool today_done { get; set; }
        public string today_finished_at { get; set; }
        public string today_warning { get; set; }
        public bool needs_attention { get; set; }
        public string failure_stage { get; set; }
        public string failure_kind { get; set; }
        public DayEntry[] days { get; set; }
        public string summary { get; set; }
        public string report { get; set; }
    }

    internal sealed class DiagnosticsReply
    {
        public string path { get; set; }
        public string error { get; set; }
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
        private static readonly string[] StepKeys = { "maa", "mumu", "game", "login", "daily" };
        private static readonly string[] StepNames = { "准备 MAA", "准备模拟器", "准备游戏", "登录游戏", "执行日常" };

        private readonly string root = AppDomain.CurrentDomain.BaseDirectory;
        private string AppFolder { get { return Path.Combine(root, "app"); } }
        private string Python { get { return Path.Combine(root, "runtime", "python.exe"); } }
        private string ConfigPath { get { return Path.Combine(AppFolder, "config.local.json"); } }

        private readonly Color ink = Color.FromArgb(30, 48, 50);
        private readonly Color muted = Color.FromArgb(105, 120, 122);
        private readonly Color accent = Color.FromArgb(27, 106, 90);
        private readonly Color mist = Color.FromArgb(245, 248, 247);
        private readonly Color cardErrorBg = Color.FromArgb(253, 244, 244);
        private readonly Color cardErrorBorder = Color.FromArgb(228, 178, 178);
        private readonly Color danger = Color.FromArgb(178, 34, 34);
        private readonly Color warn = Color.FromArgb(166, 98, 0);

        private readonly List<Control> controlsDuringIdle = new List<Control>();
        private readonly JavaScriptSerializer json = new JavaScriptSerializer();
        private readonly ToolTip tips = new ToolTip();
        private readonly Dictionary<string, StageMessage> messages;

        // Advanced settings controls
        private readonly TextBox maa = new TextBox();
        private readonly TextBox mumu = new TextBox();
        private readonly ComboBox devices = new ComboBox();
        private readonly DateTimePicker dailyTime = new DateTimePicker();
        private readonly TextBox output = new TextBox();
        private readonly LinkLabel historyLink = new LinkLabel { AutoEllipsis = true, Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft, Text = "近七天运行记录" };
        private Form historyWindow;
        private readonly TextBox historyText = new TextBox { Multiline = true, ReadOnly = true, Dock = DockStyle.Fill,
            ScrollBars = ScrollBars.Vertical, BackColor = Color.White, AccessibleName = "近七天运行记录" };
        private string historyReport = "";
        private bool readingHistory;
        private readonly LinkLabel advancedToggle = new LinkLabel();
        private readonly TableLayoutPanel details = new TableLayoutPanel();

        // Home 4-state panels
        private readonly Panel homeHost = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty };
        // State A: Unmanaged
        private readonly TableLayoutPanel panelUnmanaged = new TableLayoutPanel();
        private readonly RadioButton modeLogonRadio = new RadioButton();
        private readonly RadioButton modeDailyRadio = new RadioButton();
        private readonly CheckBox wakeCheckBox = new CheckBox();
        private readonly Label modeLogonHint = new Label();
        private readonly Button startManagedButton;
        // State B: Running
        private readonly TableLayoutPanel panelRunning = new TableLayoutPanel();
        private readonly Label[] stepLabels = new Label[5];
        private readonly Label progressDetail = new Label();
        private readonly ProgressBar progressBar = new ProgressBar();
        // State C: Managed
        private readonly TableLayoutPanel panelManaged = new TableLayoutPanel();
        private readonly Label managedStatusLabel = new Label();
        private readonly Label managedNoticeLabel = new Label();
        private readonly FlowLayoutPanel managedUpgradeBar = new FlowLayoutPanel();
        private readonly TableLayoutPanel managedCheckin = new TableLayoutPanel();
        private readonly Panel managedTimeEditor = new Panel();
        private readonly RadioButton editLogonRadio = new RadioButton();
        private readonly RadioButton editDailyRadio = new RadioButton();
        private readonly DateTimePicker managedTimePicker = new DateTimePicker();
        private readonly CheckBox editWakeCheck = new CheckBox();
        private readonly Button managedRunNowButton;
        private readonly LinkLabel changeTimeLink = new LinkLabel();
        // State D: Needs attention (failure card)
        private readonly TableLayoutPanel panelAttention = new TableLayoutPanel();
        private readonly Label failureTitleLabel = new Label();
        private readonly Label failureAdviceLabel = new Label();
        private readonly Button failurePrimaryButton = new Button();
        private readonly Button failureRunNowButton = new Button();
        private readonly Button failureExportButton = new Button();
        private readonly Label failureNoticeLabel = new Label();
        private readonly TableLayoutPanel attentionCheckin = new TableLayoutPanel();
        // State D sub-state: Waiting for in-window login
        private readonly TableLayoutPanel panelLoginWait = new TableLayoutPanel();
        private readonly Panel loginSchematicPanel = new Panel();
        private readonly Label loginWaitStatusLabel = new Label();
        private readonly Button loginDoneButton = new Button();
        private readonly Button loginCancelButton = new Button();

        // Runtime state
        private LauncherStatus latestStatus;
        private string currentStep = "maa";
        private string currentProgressText = "正在准备…";
        private int currentProgressPercent = -1;
        private string lastErrorStage;
        private string lastErrorKind;
        private string sessionFailureStage;
        private string sessionFailureKind;
        private string failureActionMode = "retry";
        private bool editingTime;
        private bool waitingForLogin;
        private string loginProbeFile;
        private string scheduleMode = "logon";
        private bool wakeToRun;
        private bool logonPromptDismissed;
        private bool legacyFixedTimeConfig;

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
            messages = LoadMessages();
            SuspendLayout();
            Font = new Font("Microsoft YaHei UI", 9F);
            ForeColor = ink;
            BackColor = Color.White;
            Text = Program.ProductDisplayName;
            StartPosition = FormStartPosition.CenterScreen;
            MinimumSize = new Size(640, 355);
            ClientSize = new Size(700, 340);

            var rows = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5, Padding = new Padding(22, 12, 22, 12) };
            rows.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            rows.RowStyles.Add(new RowStyle(SizeType.Absolute, 46));   // 0: Title
            rows.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));   // 1: Subtitle
            rows.RowStyles.Add(new RowStyle(SizeType.Absolute, 198));  // 2: Home state card
            rows.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));   // 3: Links row
            rows.RowStyles.Add(new RowStyle(SizeType.Percent, 100));   // 4: Advanced details
            Controls.Add(rows);

            var title = Caption(Program.ProductDisplayName, 21, true);
            title.ForeColor = accent;
            rows.Controls.Add(title, 0, 0);
            var subtitle = Caption("每天自动帮你清完明日方舟日常，账号只在你自己的电脑上。", 9, false);
            subtitle.ForeColor = muted;
            rows.Controls.Add(subtitle, 0, 1);

            // Configure dailyTime picker (used in State A and config)
            dailyTime.Format = DateTimePickerFormat.Custom;
            dailyTime.CustomFormat = "HH':'mm";
            dailyTime.ShowUpDown = true;
            dailyTime.Value = DateTime.Today.AddHours(12).AddMinutes(30);
            dailyTime.Width = 84;
            dailyTime.Anchor = AnchorStyles.Left;
            dailyTime.AccessibleName = "每日运行时间（Windows 本地时间，24 小时制）";
            controlsDuringIdle.Add(dailyTime);

            // Build 4 home panels
            startManagedButton = PrimaryButton("开始托管", "正在准备托管", EnableManaged);
            managedRunNowButton = PrimaryButton("立即运行一次", "正在运行日常", () => RunDailyNow());
            BuildStateA();
            BuildStateB();
            BuildStateC();
            BuildStateD();
            BuildLoginWaitPanel();

            homeHost.Controls.Add(panelUnmanaged);
            homeHost.Controls.Add(panelRunning);
            homeHost.Controls.Add(panelManaged);
            homeHost.Controls.Add(panelAttention);
            homeHost.Controls.Add(panelLoginWait);
            rows.Controls.Add(homeHost, 0, 2);

            // Links row
            advancedToggle.Text = "高级设置与日志";
            advancedToggle.AutoSize = true;
            advancedToggle.Anchor = AnchorStyles.Right;
            advancedToggle.LinkColor = accent;
            advancedToggle.LinkClicked += async delegate {
                SetAdvanced(!advanced);
                if (advanced && !busy && !detectionStarted)
                    await Execute("正在检测软件与模拟器", () => Detect(false), false);
            };
            var links = new TableLayoutPanel { Dock = DockStyle.Fill, Margin = Padding.Empty, RowCount = 1, ColumnCount = 2 };
            links.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            links.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            historyLink.LinkColor = accent;
            historyLink.LinkClicked += delegate { ShowHistory(); };
            links.Controls.Add(historyLink, 0, 0);
            links.Controls.Add(advancedToggle, 1, 0);
            rows.Controls.Add(links, 0, 3);

            // Advanced settings & logs
            details.Dock = DockStyle.Fill;
            details.Margin = Padding.Empty;
            details.ColumnCount = 1;
            details.RowCount = 3;
            details.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            details.RowStyles.Add(new RowStyle(SizeType.Absolute, 116));
            details.RowStyles.Add(new RowStyle(SizeType.Absolute, 46));
            details.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            details.Visible = false;
            rows.Controls.Add(details, 0, 4);

            var settings = new TableLayoutPanel { Dock = DockStyle.Fill, Margin = Padding.Empty, RowCount = 3, ColumnCount = 4 };
            settings.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 86));
            settings.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            settings.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 92));
            settings.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 125));
            for (int i = 0; i < 3; i++) settings.RowStyles.Add(new RowStyle(SizeType.Percent, 100F / 3));
            details.Controls.Add(settings, 0, 0);
            AddPath(settings, 0, "MAA 目录", maa, "下载 MAA…", DownloadMaa);
            AddPath(settings, 1, "MuMu 目录", mumu, "下载安装器…", DownloadMumu);
            settings.Controls.Add(Caption("模拟器", 9, false), 0, 2);
            devices.Dock = DockStyle.Fill;
            devices.Margin = new Padding(1, 7, 6, 4);
            devices.DropDownStyle = ComboBoxStyle.DropDown;
            devices.AccessibleName = "模拟器，可选择名称或输入数字索引";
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
            settings.Controls.Add(ActionButton("自动检测", "正在检测软件与模拟器", () => Detect(true), false), 2, 2);
            settings.Controls.Add(ActionButton("保存配置", "正在保存配置", () => {
                SaveConfig();
                return Task.FromResult("配置已保存。");
            }, false), 3, 2);

            var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Margin = Padding.Empty, Padding = new Padding(0, 6, 0, 0) };
            var daily = ActionButton("运行日常", "正在运行日常", () => RunDaily(false), true);
            daily.Dock = DockStyle.None;
            daily.Width = 116;
            actions.Controls.Add(daily);
            var check = ActionButton("检查配置与版本", "正在检查配置与版本", () => RunDaily(true), false);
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
                RefreshHomeView();
                var historyTimer = new System.Windows.Forms.Timer { Interval = 5000 };
                historyTimer.Tick += async delegate { await RefreshHistory(); };
                FormClosed += delegate { historyTimer.Dispose(); historyText.Dispose(); tips.Dispose(); };
                historyTimer.Start();
                BeginInvoke((Action)(async () => await RefreshHistory()));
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

        private void BuildStateA()
        {
            panelUnmanaged.Dock = DockStyle.Fill;
            panelUnmanaged.BackColor = mist;
            panelUnmanaged.Padding = new Padding(16, 12, 16, 10);
            panelUnmanaged.ColumnCount = 1;
            panelUnmanaged.RowCount = 3;
            panelUnmanaged.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            panelUnmanaged.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
            panelUnmanaged.RowStyles.Add(new RowStyle(SizeType.Absolute, 76));
            panelUnmanaged.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            var heading = Caption("选择自动运行方式", 10.5F, true);
            panelUnmanaged.Controls.Add(heading, 0, 0);

            var actionRow = new TableLayoutPanel { Dock = DockStyle.Fill, Margin = Padding.Empty, ColumnCount = 2, RowCount = 1 };
            actionRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            actionRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 148));

            var modeStack = new TableLayoutPanel { Dock = DockStyle.Fill, Margin = Padding.Empty, ColumnCount = 1, RowCount = 2 };
            modeStack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            modeStack.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
            modeStack.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            var radioRow = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Margin = Padding.Empty };
            modeLogonRadio.Text = "开机后自动运行（推荐）";
            modeLogonRadio.AutoSize = true;
            modeLogonRadio.Checked = true;
            modeLogonRadio.Margin = new Padding(0, 7, 14, 0);
            modeDailyRadio.Text = "每天固定时间";
            modeDailyRadio.AutoSize = true;
            modeDailyRadio.Margin = new Padding(0, 7, 6, 0);
            dailyTime.Margin = new Padding(0, 4, 0, 0);
            dailyTime.Enabled = false;
            controlsDuringIdle.Add(modeLogonRadio);
            controlsDuringIdle.Add(modeDailyRadio);
            radioRow.Controls.Add(modeLogonRadio);
            radioRow.Controls.Add(modeDailyRadio);
            radioRow.Controls.Add(dailyTime);
            modeStack.Controls.Add(radioRow, 0, 0);

            var subRow = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty };
            modeLogonHint.Dock = DockStyle.Fill;
            modeLogonHint.ForeColor = muted;
            modeLogonHint.TextAlign = ContentAlignment.MiddleLeft;
            modeLogonHint.Text = "开机 5 分钟后自动执行；长期不关机则每天 12:30 兜底运行。";
            wakeCheckBox.Text = "允许唤醒电脑执行（休眠/睡眠时按时唤醒）";
            wakeCheckBox.AutoSize = true;
            wakeCheckBox.Location = new Point(2, 6);
            wakeCheckBox.Visible = false;
            controlsDuringIdle.Add(wakeCheckBox);
            subRow.Controls.Add(modeLogonHint);
            subRow.Controls.Add(wakeCheckBox);
            modeStack.Controls.Add(subRow, 0, 1);

            EventHandler syncModeA = delegate {
                scheduleMode = modeLogonRadio.Checked ? "logon" : "daily";
                dailyTime.Enabled = modeDailyRadio.Checked;
                modeLogonHint.Visible = modeLogonRadio.Checked;
                wakeCheckBox.Visible = modeDailyRadio.Checked;
                if (modeLogonRadio.Checked) wakeCheckBox.Checked = false;
            };
            modeLogonRadio.CheckedChanged += syncModeA;
            modeDailyRadio.CheckedChanged += syncModeA;
            wakeCheckBox.CheckedChanged += delegate { wakeToRun = wakeCheckBox.Checked; };

            actionRow.Controls.Add(modeStack, 0, 0);
            startManagedButton.Height = 42;
            startManagedButton.Margin = new Padding(8, 12, 0, 12);
            actionRow.Controls.Add(startManagedButton, 1, 0);
            panelUnmanaged.Controls.Add(actionRow, 0, 1);

            var hint = Caption("首次托管会自动准备所需组件并安装游戏，第一次约需 30–60 分钟。", 9, false);
            hint.ForeColor = muted;
            panelUnmanaged.Controls.Add(hint, 0, 2);
        }

        private void BuildStateB()
        {
            panelRunning.Dock = DockStyle.Fill;
            panelRunning.BackColor = mist;
            panelRunning.Padding = new Padding(16, 14, 16, 14);
            panelRunning.ColumnCount = 1;
            panelRunning.RowCount = 4;
            panelRunning.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            panelRunning.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
            panelRunning.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
            panelRunning.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
            panelRunning.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            var heading = Caption("正在运行中…", 11, true);
            heading.ForeColor = accent;
            panelRunning.Controls.Add(heading, 0, 0);

            var stepsBar = new TableLayoutPanel { Dock = DockStyle.Fill, Margin = new Padding(0, 2, 0, 4), ColumnCount = 5, RowCount = 1 };
            for (int i = 0; i < 5; i++)
            {
                stepsBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 20));
                var lbl = new Label {
                    Text = "○ " + StepNames[i],
                    Dock = DockStyle.Fill,
                    TextAlign = ContentAlignment.MiddleLeft,
                    ForeColor = muted,
                    Margin = Padding.Empty
                };
                stepLabels[i] = lbl;
                stepsBar.Controls.Add(lbl, i, 0);
            }
            panelRunning.Controls.Add(stepsBar, 0, 1);

            progressDetail.Text = "正在准备…";
            progressDetail.Dock = DockStyle.Fill;
            progressDetail.TextAlign = ContentAlignment.MiddleLeft;
            progressDetail.Font = new Font(Font.FontFamily, 9.5F, FontStyle.Regular);
            panelRunning.Controls.Add(progressDetail, 0, 2);

            var barHost = new Panel { Dock = DockStyle.Fill, Padding = new Padding(0, 6, 0, 10) };
            progressBar.Dock = DockStyle.Top;
            progressBar.Height = 18;
            progressBar.Minimum = 0;
            progressBar.Maximum = 100;
            progressBar.Style = ProgressBarStyle.Marquee;
            progressBar.MarqueeAnimationSpeed = 30;
            barHost.Controls.Add(progressBar);
            panelRunning.Controls.Add(barHost, 0, 3);
        }

        private void BuildStateC()
        {
            panelManaged.Dock = DockStyle.Fill;
            panelManaged.BackColor = mist;
            panelManaged.Padding = new Padding(16, 12, 16, 10);
            panelManaged.ColumnCount = 1;
            panelManaged.RowCount = 4;
            panelManaged.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            panelManaged.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
            panelManaged.RowStyles.Add(new RowStyle(SizeType.Absolute, 22));
            panelManaged.RowStyles.Add(new RowStyle(SizeType.Absolute, 58));
            panelManaged.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            managedStatusLabel.Dock = DockStyle.Fill;
            managedStatusLabel.TextAlign = ContentAlignment.MiddleLeft;
            managedStatusLabel.Font = new Font(Font.FontFamily, 11.5F, FontStyle.Bold);
            managedStatusLabel.ForeColor = ink;
            panelManaged.Controls.Add(managedStatusLabel, 0, 0);

            var noticeHost = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty };
            managedNoticeLabel.Dock = DockStyle.Fill;
            managedNoticeLabel.TextAlign = ContentAlignment.MiddleLeft;
            managedNoticeLabel.ForeColor = accent;
            managedNoticeLabel.Text = "";
            noticeHost.Controls.Add(managedNoticeLabel);

            managedUpgradeBar.Dock = DockStyle.Fill;
            managedUpgradeBar.BackColor = mist;
            managedUpgradeBar.WrapContents = false;
            managedUpgradeBar.Visible = false;
            managedUpgradeBar.Margin = Padding.Empty;
            var upgLbl = new Label { Text = "新版本支持开机后自动运行，要切换吗？", AutoSize = true, ForeColor = ink, Margin = new Padding(0, 3, 8, 0) };
            var upgSwitch = new LinkLabel { Text = "立即切换", AutoSize = true, LinkColor = accent, Margin = new Padding(0, 3, 10, 0) };
            var upgDismiss = new LinkLabel { Text = "暂不", AutoSize = true, LinkColor = muted, Margin = new Padding(0, 3, 0, 0) };
            upgSwitch.LinkClicked += async delegate {
                scheduleMode = "logon";
                wakeToRun = false;
                logonPromptDismissed = true;
                legacyFixedTimeConfig = false;
                managedUpgradeBar.Visible = false;
                bool ok = await Execute("正在切换为开机后自动运行", () => Schedule(), false);
                if (ok)
                {
                    managedNoticeLabel.ForeColor = accent;
                    managedNoticeLabel.Text = "已生效：开机后自动运行（每日 12:30 兜底）。";
                    await RefreshHistory();
                }
            };
            upgDismiss.LinkClicked += delegate {
                logonPromptDismissed = true;
                legacyFixedTimeConfig = false;
                managedUpgradeBar.Visible = false;
                try { SaveConfig(); } catch (Exception) { }
            };
            controlsDuringIdle.Add(upgSwitch);
            controlsDuringIdle.Add(upgDismiss);
            managedUpgradeBar.Controls.Add(upgLbl);
            managedUpgradeBar.Controls.Add(upgSwitch);
            managedUpgradeBar.Controls.Add(upgDismiss);
            noticeHost.Controls.Add(managedUpgradeBar);
            panelManaged.Controls.Add(noticeHost, 0, 1);

            SetupCheckinStrip(managedCheckin);
            panelManaged.Controls.Add(managedCheckin, 0, 2);

            var bottom = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0, 6, 0, 0) };
            var normalBar = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Margin = Padding.Empty };
            managedRunNowButton.Dock = DockStyle.None;
            managedRunNowButton.Width = 132;
            managedRunNowButton.Height = 34;
            managedRunNowButton.Margin = new Padding(0, 4, 14, 0);
            normalBar.Controls.Add(managedRunNowButton);

            changeTimeLink.Text = "修改运行时间 ›";
            changeTimeLink.AutoSize = true;
            changeTimeLink.LinkColor = accent;
            changeTimeLink.Margin = new Padding(4, 12, 0, 0);
            changeTimeLink.LinkClicked += delegate {
                bool isLogon = String.Equals(scheduleMode, "logon", StringComparison.OrdinalIgnoreCase);
                editLogonRadio.Checked = isLogon;
                editDailyRadio.Checked = !isLogon;
                managedTimePicker.Value = dailyTime.Value;
                managedTimePicker.Enabled = !isLogon;
                editWakeCheck.Checked = !isLogon && wakeToRun;
                editWakeCheck.Visible = !isLogon;
                editingTime = true;
                managedTimeEditor.Visible = true;
                managedTimeEditor.BringToFront();
            };
            controlsDuringIdle.Add(changeTimeLink);
            normalBar.Controls.Add(changeTimeLink);
            bottom.Controls.Add(normalBar);

            // Inline schedule editor overlay
            managedTimeEditor.Dock = DockStyle.Fill;
            managedTimeEditor.BackColor = mist;
            managedTimeEditor.Visible = false;
            var editorFlow = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Margin = Padding.Empty };
            editLogonRadio.Text = "开机自动";
            editLogonRadio.AutoSize = true;
            editLogonRadio.Margin = new Padding(0, 10, 8, 0);
            editDailyRadio.Text = "固定时间";
            editDailyRadio.AutoSize = true;
            editDailyRadio.Margin = new Padding(0, 10, 4, 0);
            managedTimePicker.Format = DateTimePickerFormat.Custom;
            managedTimePicker.CustomFormat = "HH':'mm";
            managedTimePicker.ShowUpDown = true;
            managedTimePicker.Width = 68;
            managedTimePicker.Margin = new Padding(0, 7, 6, 0);
            editWakeCheck.Text = "唤醒电脑";
            editWakeCheck.AutoSize = true;
            editWakeCheck.Margin = new Padding(0, 10, 8, 0);
            EventHandler syncEditMode = delegate {
                managedTimePicker.Enabled = editDailyRadio.Checked;
                editWakeCheck.Visible = editDailyRadio.Checked;
                if (editLogonRadio.Checked) editWakeCheck.Checked = false;
            };
            editLogonRadio.CheckedChanged += syncEditMode;
            editDailyRadio.CheckedChanged += syncEditMode;

            var saveTimeBtn = new Button {
                Text = "确定并生效", Width = 92, Height = 30, Margin = new Padding(0, 5, 6, 0),
                FlatStyle = FlatStyle.Flat, BackColor = accent, ForeColor = Color.White
            };
            saveTimeBtn.FlatAppearance.BorderColor = accent;
            saveTimeBtn.Click += async delegate {
                scheduleMode = editLogonRadio.Checked ? "logon" : "daily";
                dailyTime.Value = managedTimePicker.Value;
                wakeToRun = editDailyRadio.Checked && editWakeCheck.Checked;
                logonPromptDismissed = true;
                legacyFixedTimeConfig = false;
                editingTime = false;
                managedTimeEditor.Visible = false;
                bool ok = await Execute("正在保存运行方式", () => Schedule(), false);
                if (ok)
                {
                    managedNoticeLabel.ForeColor = accent;
                    managedNoticeLabel.Text = scheduleMode == "logon"
                        ? "已生效：开机后自动运行（每日 12:30 兜底）。"
                        : "已生效：每天 " + SelectedDailyTime() + " 自动运行" + (wakeToRun ? "（允许唤醒电脑）。" : "。");
                    await RefreshHistory();
                }
            };
            var cancelTimeBtn = new Button { Text = "取消", Width = 58, Height = 30, Margin = new Padding(0, 5, 0, 0), UseVisualStyleBackColor = true };
            cancelTimeBtn.Click += delegate {
                editingTime = false;
                managedTimeEditor.Visible = false;
            };
            editorFlow.Controls.Add(editLogonRadio);
            editorFlow.Controls.Add(editDailyRadio);
            editorFlow.Controls.Add(managedTimePicker);
            editorFlow.Controls.Add(editWakeCheck);
            editorFlow.Controls.Add(saveTimeBtn);
            editorFlow.Controls.Add(cancelTimeBtn);
            managedTimeEditor.Controls.Add(editorFlow);
            bottom.Controls.Add(managedTimeEditor);

            panelManaged.Controls.Add(bottom, 0, 3);
        }

        private void BuildStateD()
        {
            panelAttention.Dock = DockStyle.Fill;
            panelAttention.BackColor = cardErrorBg;
            panelAttention.Padding = new Padding(16, 10, 16, 8);
            panelAttention.ColumnCount = 1;
            panelAttention.RowCount = 4;
            panelAttention.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            panelAttention.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
            panelAttention.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
            panelAttention.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
            panelAttention.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            panelAttention.Paint += delegate(object s, PaintEventArgs e) {
                using (var pen = new Pen(cardErrorBorder))
                    e.Graphics.DrawRectangle(pen, 0, 0, panelAttention.Width - 1, panelAttention.Height - 1);
            };

            failureTitleLabel.Dock = DockStyle.Fill;
            failureTitleLabel.TextAlign = ContentAlignment.MiddleLeft;
            failureTitleLabel.Font = new Font(Font.FontFamily, 11F, FontStyle.Bold);
            failureTitleLabel.ForeColor = danger;
            panelAttention.Controls.Add(failureTitleLabel, 0, 0);

            failureAdviceLabel.Dock = DockStyle.Fill;
            failureAdviceLabel.TextAlign = ContentAlignment.MiddleLeft;
            failureAdviceLabel.ForeColor = ink;
            panelAttention.Controls.Add(failureAdviceLabel, 0, 1);

            var btnRow = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Margin = Padding.Empty };
            failurePrimaryButton.Width = 112;
            failurePrimaryButton.Height = 32;
            failurePrimaryButton.Margin = new Padding(0, 4, 8, 0);
            failurePrimaryButton.FlatStyle = FlatStyle.Flat;
            failurePrimaryButton.BackColor = accent;
            failurePrimaryButton.ForeColor = Color.White;
            failurePrimaryButton.FlatAppearance.BorderColor = accent;
            failurePrimaryButton.Click += async delegate { await OnFailurePrimaryClick(); };
            controlsDuringIdle.Add(failurePrimaryButton);
            btnRow.Controls.Add(failurePrimaryButton);

            failureRunNowButton.Text = "重试";
            failureRunNowButton.Width = 96;
            failureRunNowButton.Height = 32;
            failureRunNowButton.Margin = new Padding(0, 4, 8, 0);
            failureRunNowButton.UseVisualStyleBackColor = true;
            failureRunNowButton.Click += async delegate {
                sessionFailureStage = null;
                sessionFailureKind = null;
                bool isManaged = File.Exists(ConfigPath) && latestStatus != null && latestStatus.schedule_enabled;
                if (isManaged)
                    await Execute("正在运行日常", () => RunDailyNow(), true);
                else
                    await Execute("正在准备托管", EnableManaged, true);
            };
            controlsDuringIdle.Add(failureRunNowButton);
            btnRow.Controls.Add(failureRunNowButton);

            failureExportButton.Text = "导出诊断包";
            failureExportButton.Width = 104;
            failureExportButton.Height = 32;
            failureExportButton.Margin = new Padding(0, 4, 8, 0);
            failureExportButton.UseVisualStyleBackColor = true;
            failureExportButton.Click += async delegate { await ExportDiagnostics(); };
            controlsDuringIdle.Add(failureExportButton);
            btnRow.Controls.Add(failureExportButton);

            failureNoticeLabel.AutoSize = true;
            failureNoticeLabel.ForeColor = accent;
            failureNoticeLabel.Margin = new Padding(4, 11, 0, 0);
            btnRow.Controls.Add(failureNoticeLabel);
            panelAttention.Controls.Add(btnRow, 0, 2);

            SetupCheckinStrip(attentionCheckin);
            panelAttention.Controls.Add(attentionCheckin, 0, 3);
        }

        private void BuildLoginWaitPanel()
        {
            panelLoginWait.Dock = DockStyle.Fill;
            panelLoginWait.BackColor = mist;
            panelLoginWait.Padding = new Padding(12, 10, 12, 8);
            panelLoginWait.ColumnCount = 2;
            panelLoginWait.RowCount = 1;
            panelLoginWait.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 266));
            panelLoginWait.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            panelLoginWait.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            panelLoginWait.Paint += delegate(object s, PaintEventArgs e) {
                using (var pen = new Pen(Color.FromArgb(196, 218, 212)))
                    e.Graphics.DrawRectangle(pen, 0, 0, panelLoginWait.Width - 1, panelLoginWait.Height - 1);
            };

            // Left: simplified wireframe schematic + daytime theme hint underneath
            var left = new TableLayoutPanel { Dock = DockStyle.Fill, Margin = Padding.Empty, ColumnCount = 1, RowCount = 2 };
            left.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            left.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            left.RowStyles.Add(new RowStyle(SizeType.Absolute, 22));

            loginSchematicPanel.Dock = DockStyle.Fill;
            loginSchematicPanel.Margin = new Padding(0, 0, 0, 2);
            loginSchematicPanel.BackColor = Color.FromArgb(236, 241, 243);
            loginSchematicPanel.Paint += PaintHomeSchematic;
            left.Controls.Add(loginSchematicPanel, 0, 0);

            var themeHint = new Label {
                Dock = DockStyle.Fill,
                Text = "如果游戏是夜间主题，请切到日间主题",
                Font = new Font(Font.FontFamily, 8F, FontStyle.Regular),
                ForeColor = muted,
                TextAlign = ContentAlignment.MiddleCenter,
                Margin = Padding.Empty
            };
            left.Controls.Add(themeHint, 0, 1);
            panelLoginWait.Controls.Add(left, 0, 0);

            // Right: instructions, live probe status, buttons
            var right = new TableLayoutPanel { Dock = DockStyle.Fill, Margin = Padding.Empty, Padding = new Padding(12, 2, 0, 0), ColumnCount = 1, RowCount = 4 };
            right.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            right.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
            right.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
            right.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            right.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));

            var titleLbl = new Label {
                Dock = DockStyle.Fill,
                Text = "请登录游戏账号",
                Font = new Font(Font.FontFamily, 11F, FontStyle.Bold),
                ForeColor = accent,
                TextAlign = ContentAlignment.MiddleLeft,
                Margin = Padding.Empty
            };
            right.Controls.Add(titleLbl, 0, 0);

            var guideLbl = new Label {
                Dock = DockStyle.Fill,
                Text = "在模拟器里登录游戏，关掉公告，停在这个画面就行",
                Font = new Font(Font.FontFamily, 9.5F, FontStyle.Regular),
                ForeColor = ink,
                TextAlign = ContentAlignment.MiddleLeft,
                Margin = Padding.Empty
            };
            right.Controls.Add(guideLbl, 0, 1);

            loginWaitStatusLabel.Dock = DockStyle.Fill;
            loginWaitStatusLabel.Font = new Font(Font.FontFamily, 8.5F, FontStyle.Regular);
            loginWaitStatusLabel.ForeColor = muted;
            loginWaitStatusLabel.TextAlign = ContentAlignment.MiddleLeft;
            loginWaitStatusLabel.Text = "正在打开模拟器和游戏…";
            loginWaitStatusLabel.Margin = Padding.Empty;
            right.Controls.Add(loginWaitStatusLabel, 0, 2);

            var btnRow = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Margin = Padding.Empty };
            loginDoneButton.Text = "我已经到首页了";
            loginDoneButton.Width = 136;
            loginDoneButton.Height = 32;
            loginDoneButton.Margin = new Padding(0, 4, 8, 0);
            loginDoneButton.FlatStyle = FlatStyle.Flat;
            loginDoneButton.BackColor = accent;
            loginDoneButton.ForeColor = Color.White;
            loginDoneButton.FlatAppearance.BorderColor = accent;
            loginDoneButton.Click += delegate { TriggerLoginProbe("probe"); };
            btnRow.Controls.Add(loginDoneButton);

            loginCancelButton.Text = "取消";
            loginCancelButton.Width = 72;
            loginCancelButton.Height = 32;
            loginCancelButton.Margin = new Padding(0, 4, 0, 0);
            loginCancelButton.UseVisualStyleBackColor = true;
            loginCancelButton.Click += delegate { TriggerLoginProbe("cancel"); };
            btnRow.Controls.Add(loginCancelButton);

            right.Controls.Add(btnRow, 0, 3);
            panelLoginWait.Controls.Add(right, 1, 0);
        }

        private void PaintHomeSchematic(object sender, PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            int w = loginSchematicPanel.ClientSize.Width;
            int h = loginSchematicPanel.ClientSize.Height;
            if (w < 60 || h < 40) return;

            // Background frame (simplified daytime home screen wireframe)
            using (var bg = new SolidBrush(Color.FromArgb(242, 245, 247)))
            using (var border = new Pen(Color.FromArgb(180, 194, 198)))
            {
                g.FillRectangle(bg, 0, 0, w - 1, h - 1);
                g.DrawRectangle(border, 0, 0, w - 1, h - 1);
            }

            // Top bar icons (settings / notice / mail) & currency placeholders
            using (var topFill = new SolidBrush(Color.FromArgb(222, 229, 233)))
            using (var topBorder = new Pen(Color.FromArgb(188, 198, 203)))
            {
                for (int i = 0; i < 4; i++)
                {
                    var r = new Rectangle(8 + i * 16, 7, 12, 10);
                    g.FillRectangle(topFill, r);
                    g.DrawRectangle(topBorder, r);
                }
                for (int i = 0; i < 3; i++)
                {
                    var r = new Rectangle(w - 118 + i * 37, 7, 32, 10);
                    g.FillRectangle(topFill, r);
                    g.DrawRectangle(topBorder, r);
                }
            }

            // Left-side operator silhouette box + level badge
            var opBox = new Rectangle(12, 26, (int)(w * 0.38), h - 38);
            using (var opFill = new SolidBrush(Color.FromArgb(230, 236, 239)))
            using (var opPen = new Pen(Color.FromArgb(192, 204, 208)))
            using (var textBrush = new SolidBrush(Color.FromArgb(128, 142, 146)))
            using (var smallFont = new Font(Font.FontFamily, 7.5F, FontStyle.Regular))
            using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            {
                opPen.DashStyle = System.Drawing.Drawing2D.DashStyle.Dash;
                g.FillRectangle(opFill, opBox);
                g.DrawRectangle(opPen, opBox);
                g.DrawString("干员立绘区", smallFont, textBrush, opBox, sf);
            }

            // Right-side menu wireframe
            int rx = (int)(w * 0.46);
            int rw = w - rx - 10;

            // Highlighted "终端" card (primary visual anchor for home screen)
            var terminalRect = new Rectangle(rx, 26, rw, 44);
            using (var termFill = new SolidBrush(Color.FromArgb(223, 243, 237)))
            using (var termPen = new Pen(accent, 2F))
            using (var termTitleBrush = new SolidBrush(accent))
            using (var termSubBrush = new SolidBrush(ink))
            using (var termFont = new Font(Font.FontFamily, 10.5F, FontStyle.Bold))
            using (var badgeFont = new Font(Font.FontFamily, 7.5F, FontStyle.Regular))
            using (var sfLeft = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center })
            using (var sfRight = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center })
            {
                g.FillRectangle(termFill, terminalRect);
                g.DrawRectangle(termPen, terminalRect);
                g.DrawString("终 端", termFont, termTitleBrush, new Rectangle(rx + 10, 26, rw - 20, 44), sfLeft);
                g.DrawString("← 看到这里即可", badgeFont, termSubBrush, new Rectangle(rx + 10, 26, rw - 8, 44), sfRight);
            }

            // Lower wireframe tiles: 编队 / 干员 / 采购中心 / 基建
            int tileY1 = 76;
            int tileH = Math.Max(22, (h - tileY1 - 14) / 2);
            int halfW = (rw - 6) / 2;
            string[,] labels = new string[,] { { "编队", "干员" }, { "采购中心", "基建" } };
            using (var tileFill = new SolidBrush(Color.FromArgb(228, 234, 237)))
            using (var tilePen = new Pen(Color.FromArgb(184, 196, 201)))
            using (var tileText = new SolidBrush(Color.FromArgb(100, 114, 118)))
            using (var tileFont = new Font(Font.FontFamily, 7.5F, FontStyle.Regular))
            using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            {
                for (int row = 0; row < 2; row++)
                {
                    for (int col = 0; col < 2; col++)
                    {
                        var r = new Rectangle(rx + col * (halfW + 6), tileY1 + row * (tileH + 5), halfW, tileH);
                        g.FillRectangle(tileFill, r);
                        g.DrawRectangle(tilePen, r);
                        g.DrawString(labels[row, col], tileFont, tileText, r, sf);
                    }
                }
            }
        }

        private void TriggerLoginProbe(string command)
        {
            if (String.IsNullOrEmpty(loginProbeFile)) return;
            try
            {
                File.WriteAllText(loginProbeFile, command, new UTF8Encoding(false));
                if (command == "probe")
                {
                    loginDoneButton.Enabled = false;
                    loginWaitStatusLabel.ForeColor = muted;
                    loginWaitStatusLabel.Text = "正在立即检测游戏首页…";
                }
                else
                {
                    loginDoneButton.Enabled = false;
                    loginCancelButton.Enabled = false;
                    loginWaitStatusLabel.ForeColor = muted;
                    loginWaitStatusLabel.Text = "正在取消等待…";
                }
            }
            catch (Exception ex)
            {
                Append("发送检测指令失败：" + ex.Message);
            }
        }

        private void SetupCheckinStrip(TableLayoutPanel strip)
        {
            strip.Dock = DockStyle.Fill;
            strip.Margin = new Padding(0, 2, 0, 2);
            strip.ColumnCount = 7;
            strip.RowCount = 1;
            strip.ColumnStyles.Clear();
            strip.RowStyles.Clear();
            strip.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            for (int i = 0; i < 7; i++)
            {
                strip.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F / 7));
                var cell = new Label {
                    Dock = DockStyle.Fill,
                    TextAlign = ContentAlignment.MiddleCenter,
                    BackColor = Color.White,
                    ForeColor = muted,
                    Margin = new Padding(2, 3, 2, 3),
                    BorderStyle = BorderStyle.FixedSingle,
                    Cursor = Cursors.Hand,
                    Text = "·"
                };
                cell.Click += delegate { ShowHistory(); };
                strip.Controls.Add(cell, i, 0);
            }
        }

        private void UpdateCheckinStrip(TableLayoutPanel strip, DayEntry[] days)
        {
            if (days == null || days.Length != 7) return;
            for (int i = 0; i < 7; i++)
            {
                var cell = strip.Controls[i] as Label;
                if (cell == null) continue;
                var d = days[i];
                string shortDate = (d.day != null && d.day.Length >= 10) ? d.day.Substring(5) : "";
                string mark = "·";
                Color fg = muted;
                Color bg = Color.White;
                if (d.status == "done")
                {
                    mark = "✔";
                    fg = accent;
                    bg = Color.FromArgb(236, 248, 244);
                }
                else if (d.status == "done_partial")
                {
                    mark = "⚠";
                    fg = warn;
                    bg = Color.FromArgb(255, 248, 232);
                }
                else if (d.status == "failed" || d.status == "login")
                {
                    mark = "!";
                    fg = danger;
                    bg = Color.FromArgb(253, 238, 238);
                }
                cell.Text = shortDate + "\r\n" + mark;
                cell.ForeColor = fg;
                cell.BackColor = bg;
                tips.SetToolTip(cell, String.IsNullOrEmpty(d.label) ? shortDate : d.label);
            }
        }

        private Dictionary<string, StageMessage> LoadMessages()
        {
            var result = new Dictionary<string, StageMessage>(StringComparer.OrdinalIgnoreCase);
            try
            {
                string path = Path.Combine(AppFolder, "messages.json");
                if (File.Exists(path))
                {
                    var loaded = json.Deserialize<Dictionary<string, StageMessage>>(File.ReadAllText(path, Encoding.UTF8));
                    if (loaded != null)
                        foreach (var kv in loaded) result[kv.Key] = kv.Value;
                }
            }
            catch (Exception ex)
            {
                Trace.WriteLine(ex.Message);
            }
            if (!result.ContainsKey("Unknown"))
            {
                result["Unknown"] = new StageMessage {
                    title = "本次运行未能完成",
                    advice = "遇到了意外问题。请先点重试；如果反复出现，请导出诊断包用于排查。",
                    action = "retry"
                };
            }
            return result;
        }

        private StageMessage MessageForStage(string stage)
        {
            StageMessage msg;
            if (!String.IsNullOrEmpty(stage) && messages.TryGetValue(stage, out msg) && msg != null)
                return msg;
            return messages["Unknown"];
        }

        private void RefreshHomeView()
        {
            if (closing || IsDisposed) return;

            if (waitingForLogin)
            {
                ShowOnlyPanel(panelLoginWait);
                return;
            }

            bool backgroundRunning = !busy && latestStatus != null && latestStatus.running;
            bool isRunning = busy || backgroundRunning;

            if (isRunning)
            {
                if (backgroundRunning && latestStatus.active_run != null)
                    ApplyProgressDict(latestStatus.active_run);
                RenderStepBar();
                ShowOnlyPanel(panelRunning);
                return;
            }

            // Determine State D (Needs attention)
            string activeFailureStage = sessionFailureStage;
            string activeFailureKind = sessionFailureKind;
            if (String.IsNullOrEmpty(activeFailureStage) && latestStatus != null && latestStatus.needs_attention)
            {
                activeFailureStage = latestStatus.failure_stage;
                activeFailureKind = latestStatus.failure_kind;
            }
            if (!String.IsNullOrEmpty(activeFailureStage))
            {
                var msg = MessageForStage(activeFailureStage);
                failureTitleLabel.Text = msg.title;
                failureAdviceLabel.Text = msg.advice;
                failureActionMode = String.IsNullOrEmpty(msg.action) ? "retry" : msg.action;
                if (failureActionMode == "open_emulator")
                {
                    failurePrimaryButton.Text = "打开模拟器";
                    failureRunNowButton.Text = "重试";
                    failureRunNowButton.Visible = !String.Equals(activeFailureStage, "Shutdown", StringComparison.OrdinalIgnoreCase);
                }
                else if (failureActionMode == "login")
                {
                    failurePrimaryButton.Text = "去登录";
                    failureRunNowButton.Visible = false;
                }
                else if (failureActionMode == "fix_resolution")
                {
                    failurePrimaryButton.Text = "帮我改回来";
                    failureRunNowButton.Visible = false;
                }
                else
                {
                    failurePrimaryButton.Text = "重试";
                    failureRunNowButton.Visible = false;
                }
                if (latestStatus != null && latestStatus.days != null)
                {
                    attentionCheckin.Visible = File.Exists(ConfigPath);
                    UpdateCheckinStrip(attentionCheckin, latestStatus.days);
                }
                else
                {
                    attentionCheckin.Visible = false;
                }
                ShowOnlyPanel(panelAttention);
                return;
            }

            // Determine State C vs State A
            bool isManaged = File.Exists(ConfigPath) && latestStatus != null && latestStatus.schedule_enabled;
            if (isManaged)
            {
                if (latestStatus.today_done)
                {
                    string when = String.IsNullOrEmpty(latestStatus.today_finished_at) ? "" : "（" + latestStatus.today_finished_at + "）";
                    if (!String.IsNullOrEmpty(latestStatus.today_warning))
                    {
                        managedStatusLabel.Text = "⚠ 今天的日常已完成（作战已跳过）" + when;
                        managedStatusLabel.ForeColor = warn;
                        if (String.IsNullOrEmpty(managedNoticeLabel.Text))
                        {
                            managedNoticeLabel.ForeColor = warn;
                            managedNoticeLabel.Text = latestStatus.today_warning;
                        }
                    }
                    else
                    {
                        managedStatusLabel.Text = "✅ 今天的日常已完成" + when;
                        managedStatusLabel.ForeColor = accent;
                    }
                }
                else
                {
                    if (String.Equals(latestStatus.schedule_mode, "logon", StringComparison.OrdinalIgnoreCase))
                    {
                        managedStatusLabel.Text = "⏳ 开机后自动运行（每日 12:30 兜底）";
                    }
                    else
                    {
                        string schedTime = String.IsNullOrEmpty(latestStatus.schedule_time) ? SelectedDailyTime() : latestStatus.schedule_time;
                        if (latestStatus.schedule_due == "overdue")
                            managedStatusLabel.Text = "⏳ 今天计划 " + schedTime + " 运行，尚未执行";
                        else
                            managedStatusLabel.Text = "⏳ 今天将在 " + schedTime + " 运行";
                    }
                    managedStatusLabel.ForeColor = ink;
                }
                bool showUpgradePrompt = !logonPromptDismissed && legacyFixedTimeConfig &&
                    !String.Equals(latestStatus.schedule_mode, "logon", StringComparison.OrdinalIgnoreCase) &&
                    String.IsNullOrEmpty(managedNoticeLabel.Text);
                managedUpgradeBar.Visible = showUpgradePrompt;
                if (showUpgradePrompt) managedUpgradeBar.BringToFront();
                if (latestStatus.days != null) UpdateCheckinStrip(managedCheckin, latestStatus.days);
                if (!editingTime) managedTimeEditor.Visible = false;
                ShowOnlyPanel(panelManaged);
                return;
            }

            // Default: State A (Unmanaged)
            ShowOnlyPanel(panelUnmanaged);
        }

        private void ShowOnlyPanel(Control target)
        {
            panelUnmanaged.Visible = (target == panelUnmanaged);
            panelRunning.Visible = (target == panelRunning);
            panelManaged.Visible = (target == panelManaged);
            panelAttention.Visible = (target == panelAttention);
            panelLoginWait.Visible = (target == panelLoginWait);
        }

        private void RenderStepBar()
        {
            int activeIdx = Array.IndexOf(StepKeys, currentStep);
            if (activeIdx < 0) activeIdx = 0;
            for (int i = 0; i < StepKeys.Length; i++)
            {
                if (i < activeIdx)
                {
                    stepLabels[i].Text = "✔ " + StepNames[i];
                    stepLabels[i].ForeColor = accent;
                    stepLabels[i].Font = new Font(Font.FontFamily, 9F, FontStyle.Regular);
                }
                else if (i == activeIdx)
                {
                    stepLabels[i].Text = "● " + StepNames[i];
                    stepLabels[i].ForeColor = accent;
                    stepLabels[i].Font = new Font(Font.FontFamily, 9F, FontStyle.Bold);
                }
                else
                {
                    stepLabels[i].Text = "○ " + StepNames[i];
                    stepLabels[i].ForeColor = muted;
                    stepLabels[i].Font = new Font(Font.FontFamily, 9F, FontStyle.Regular);
                }
            }
            progressDetail.Text = currentProgressText;
            if (currentProgressPercent >= 0)
            {
                if (progressBar.Style != ProgressBarStyle.Continuous)
                    progressBar.Style = ProgressBarStyle.Continuous;
                progressBar.Value = Math.Max(0, Math.Min(100, currentProgressPercent));
            }
            else
            {
                if (progressBar.Style != ProgressBarStyle.Marquee)
                    progressBar.Style = ProgressBarStyle.Marquee;
            }
        }

        private void SetProgress(string step, string label, int percent = -1)
        {
            if (Array.IndexOf(StepKeys, step) >= 0) currentStep = step;
            currentProgressText = label;
            currentProgressPercent = percent;
            if (!closing && !IsDisposed) RenderStepBar();
        }

        private void ApplyProgressDict(Dictionary<string, object> data)
        {
            if (data == null) return;
            object evObj;
            if (data.TryGetValue("event", out evObj))
            {
                string ev = Convert.ToString(evObj, CultureInfo.InvariantCulture);
                if (String.Equals(ev, "error", StringComparison.OrdinalIgnoreCase))
                {
                    object stObj, kdObj;
                    if (data.TryGetValue("stage", out stObj)) lastErrorStage = Convert.ToString(stObj, CultureInfo.InvariantCulture);
                    if (data.TryGetValue("kind", out kdObj)) lastErrorKind = Convert.ToString(kdObj, CultureInfo.InvariantCulture);
                    return;
                }
                if (String.Equals(ev, "login_wait", StringComparison.OrdinalIgnoreCase))
                {
                    object phObj;
                    string phase = data.TryGetValue("phase", out phObj) ? Convert.ToString(phObj, CultureInfo.InvariantCulture) : "";
                    if (phase == "opening")
                    {
                        loginWaitStatusLabel.ForeColor = muted;
                        loginWaitStatusLabel.Text = "正在打开模拟器和游戏…";
                    }
                    else if (phase == "waiting")
                    {
                        loginWaitStatusLabel.ForeColor = muted;
                        loginWaitStatusLabel.Text = "正在自动检测游戏首页，检测到后会自动继续…";
                        loginDoneButton.Enabled = true;
                    }
                    return;
                }
                if (String.Equals(ev, "login_probe", StringComparison.OrdinalIgnoreCase))
                {
                    object matchedObj, manualObj;
                    bool matched = data.TryGetValue("matched", out matchedObj) && Convert.ToBoolean(matchedObj, CultureInfo.InvariantCulture);
                    bool manual = data.TryGetValue("manual", out manualObj) && Convert.ToBoolean(manualObj, CultureInfo.InvariantCulture);
                    if (matched)
                    {
                        loginWaitStatusLabel.ForeColor = accent;
                        loginWaitStatusLabel.Text = "已检测到游戏首页，正在二次确认…";
                    }
                    else if (manual)
                    {
                        loginWaitStatusLabel.ForeColor = danger;
                        loginWaitStatusLabel.Text = "还没有识别到游戏首页，请确认已关掉公告且为日间主题。";
                        loginDoneButton.Enabled = true;
                    }
                    return;
                }
                if (String.Equals(ev, "login_confirmed", StringComparison.OrdinalIgnoreCase))
                {
                    waitingForLogin = false;
                    SetProgress("daily", "已识别到游戏首页，正在继续执行日常…");
                    RefreshHomeView();
                    return;
                }
            }

            object stepObj, labelObj;
            string step = data.TryGetValue("step", out stepObj) ? Convert.ToString(stepObj, CultureInfo.InvariantCulture) : currentStep;
            string label = data.TryGetValue("label", out labelObj) ? Convert.ToString(labelObj, CultureInfo.InvariantCulture) : currentProgressText;

            int percent = -1;
            object doneObj, totalObj, unitObj, idxObj, cntObj;
            if (data.TryGetValue("done", out doneObj))
            {
                double done = Convert.ToDouble(doneObj, CultureInfo.InvariantCulture);
                string unit = data.TryGetValue("unit", out unitObj) ? Convert.ToString(unitObj, CultureInfo.InvariantCulture) : "MB";
                if (data.TryGetValue("total", out totalObj) && totalObj != null)
                {
                    double total = Convert.ToDouble(totalObj, CultureInfo.InvariantCulture);
                    if (total > 0)
                    {
                        label = label + "（已下载 " + Math.Round(done).ToString(CultureInfo.InvariantCulture) + " / " +
                            Math.Round(total).ToString(CultureInfo.InvariantCulture) + " " + unit + "）";
                        percent = (int)Math.Min(100, Math.Round(done * 100.0 / total));
                    }
                    else
                    {
                        label = label + "（已下载 " + Math.Round(done).ToString(CultureInfo.InvariantCulture) + " " + unit + "）";
                    }
                }
                else
                {
                    label = label + "（已下载 " + Math.Round(done).ToString(CultureInfo.InvariantCulture) + " " + unit + "）";
                }
            }
            else if (data.TryGetValue("index", out idxObj) && data.TryGetValue("count", out cntObj))
            {
                int idx = Convert.ToInt32(idxObj, CultureInfo.InvariantCulture);
                int cnt = Convert.ToInt32(cntObj, CultureInfo.InvariantCulture);
                if (cnt > 0)
                {
                    label = label + "（第 " + idx + " / " + cnt + " 项）";
                    percent = (int)Math.Min(100, Math.Round(idx * 100.0 / cnt));
                }
            }
            SetProgress(step, label, percent);
        }

        private void PostProgress(string jsonLine)
        {
            if (closing || IsDisposed || !IsHandleCreated) return;
            try
            {
                var parsed = json.Deserialize<Dictionary<string, object>>(jsonLine);
                if (parsed == null) return;
                BeginInvoke((Action)(() => ApplyProgressDict(parsed)));
            }
            catch (Exception) { }
        }

        private async Task OnFailurePrimaryClick()
        {
            failureNoticeLabel.Text = "";
            if (failureActionMode == "open_emulator")
            {
                await OpenEmulatorWindow();
                return;
            }
            sessionFailureStage = null;
            sessionFailureKind = null;
            if (failureActionMode == "login")
            {
                await Execute("正在等待登录", () => WaitForLoginAndResume(), true);
                return;
            }
            if (failureActionMode == "fix_resolution")
            {
                await Execute("正在修复模拟器分辨率", () => FixResolutionAndRun(), true);
                return;
            }
            bool isManaged = File.Exists(ConfigPath) && latestStatus != null && latestStatus.schedule_enabled;
            if (isManaged)
                await Execute("正在运行日常", () => RunDailyNow(), true);
            else
                await Execute("正在准备托管", EnableManaged, true);
        }

        private async Task OpenEmulatorWindow()
        {
            try
            {
                string dir = InstalledPath(mumu, "MuMu", "mumu-cli.exe", "adb.exe");
                int? idx = CurrentIndex() ?? chosenInstance;
                if (!idx.HasValue)
                {
                    failureNoticeLabel.Text = "未找到已选模拟器，请先在高级设置确认。";
                    return;
                }
                string cli = Path.Combine(dir, "mumu-cli.exe");
                string inst = idx.Value.ToString(CultureInfo.InvariantCulture);
                failureNoticeLabel.Text = "正在打开模拟器…";
                await Task.Run(() => {
                    using (var p = Process.Start(new ProcessStartInfo(cli, "control -v " + inst + " launch") {
                        UseShellExecute = false, CreateNoWindow = true
                    })) { if (p != null) p.WaitForExit(15000); }
                    using (var p = Process.Start(new ProcessStartInfo(cli, "control -v " + inst + " show_window") {
                        UseShellExecute = false, CreateNoWindow = true
                    })) { if (p != null) p.WaitForExit(10000); }
                });
                failureNoticeLabel.Text = "已尝试打开模拟器窗口。";
            }
            catch (Exception ex)
            {
                Append("打开模拟器失败：" + ex.Message);
                failureNoticeLabel.Text = "未能自动打开模拟器，请手动启动。";
            }
        }

        private async Task ExportDiagnostics()
        {
            failureNoticeLabel.Text = "正在打包诊断信息…";
            try
            {
                string version = Assembly.GetExecutingAssembly().GetName().Version.ToString(3);
                string desktopDir = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                var info = new ProcessStartInfo(Python, "-B -X utf8 " + Quote(Path.Combine(AppFolder, "diagnostics.py")) +
                    " --version " + Quote(version) + " --output-dir " + Quote(desktopDir)) {
                    WorkingDirectory = AppFolder,
                    UseShellExecute = false, CreateNoWindow = true,
                    RedirectStandardOutput = true, RedirectStandardError = true,
                    StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
                };
                string stdout = await Task.Run(() => {
                    using (var p = Process.Start(info)) {
                        string res = p.StandardOutput.ReadToEnd();
                        p.WaitForExit();
                        if (p.ExitCode != 0) throw new IOException("导出诊断包失败");
                        return res;
                    }
                });
                var reply = json.Deserialize<DiagnosticsReply>(stdout);
                if (reply == null || !String.IsNullOrEmpty(reply.error) || String.IsNullOrEmpty(reply.path))
                    throw new IOException("导出诊断包失败");
                failureNoticeLabel.Text = "诊断包已保存到桌面。";
                try
                {
                    Process.Start(new ProcessStartInfo("explorer.exe", "/select," + Quote(reply.path)) { UseShellExecute = true });
                }
                catch (Exception) { }
            }
            catch (Exception ex)
            {
                Append("导出诊断包失败：" + ex.Message);
                failureNoticeLabel.Text = "诊断包导出失败，请稍后重试。";
            }
        }

        private string ClassifyFailure(Exception ex)
        {
            if (!String.IsNullOrEmpty(lastErrorStage)) return lastErrorStage;
            string msg = ex != null ? (ex.Message ?? "") : "";
            string lower = msg.ToLowerInvariant();
            if (ex is FileNotFoundException || ex is DirectoryNotFoundException || ex is InvalidDataException ||
                msg.Contains("目录") || msg.Contains("配置") || msg.Contains("实例"))
                return "Config";
            if (lower.Contains("urlerror") || lower.Contains("httperror") || lower.Contains("timed out") ||
                lower.Contains("timeout") || lower.Contains("getaddrinfo") || lower.Contains("connection") ||
                lower.Contains("curl") || lower.Contains("ssl") || lower.Contains("rate limit") ||
                msg.Contains("网络") || msg.Contains("限流") || msg.Contains("下载不完整"))
                return "Network";
            if (waitingForMumu) return "MumuInstall";
            if (currentStep == "maa") return "Maa";
            if (currentStep == "mumu") return "Emulator";
            if (currentStep == "game") return "Game";
            if (currentStep == "login") return "Login";
            return "Unknown";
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
            readingHistory = true;
            try
            {
                string instArg = index.HasValue ? (" " + index.Value.ToString(CultureInfo.InvariantCulture)) : "";
                var info = new ProcessStartInfo(Python, "-B -X utf8 " + Quote(Path.Combine(AppFolder, "run_history.py")) +
                    " --status" + instArg) { WorkingDirectory = AppFolder,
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
                if (closing || IsDisposed) return;
                var parsed = json.Deserialize<LauncherStatus>(data);
                if (parsed == null) return;
                latestStatus = parsed;
                if (parsed.today_done)
                {
                    sessionFailureStage = null;
                    sessionFailureKind = null;
                }
                if (!index.HasValue || String.IsNullOrEmpty(parsed.summary))
                {
                    historyLink.Text = "近七天运行记录";
                    historyReport = "完成托管配置后即可查看近七天记录。";
                }
                else
                {
                    historyLink.Text = "近七天记录  ·  " + parsed.summary;
                    var matchedDev = devices.Items.Cast<Device>().FirstOrDefault(d => d.index == index.Value);
                    string emuHeader = (matchedDev != null && !String.IsNullOrWhiteSpace(matchedDev.name))
                        ? matchedDev.name
                        : "当前模拟器";
                    historyReport = emuHeader + "  ·  北京时间，每日 04:00 换游戏日\r\n\r\n" +
                        (parsed.report ?? "").Replace("\n", "\r\n");
                }
                RefreshHomeView();
            }
            catch (Exception ex)
            {
                if (closing || IsDisposed) return;
                Append("刷新状态失败：" + ex.Message);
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
            return new[] {
                maa.Text, mumu.Text,
                index.HasValue ? index.Value.ToString(CultureInfo.InvariantCulture) : devices.Text,
                SelectedDailyTime(),
                scheduleMode ?? "daily",
                wakeToRun ? "1" : "0"
            };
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
                if (!updateReady || busy || waitingForMumu || waitingForLogin || editingTime || !Enabled ||
                    (advanced && ContainsFocus) ||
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
            if (WindowState != FormWindowState.Normal) return;
            var area = Screen.FromControl(this).WorkingArea;
            float scale;
            using (var graphics = CreateGraphics()) scale = graphics.DpiY / 96F;
            int frame = Height - ClientSize.Height;
            Height = Math.Min(area.Height, (int)Math.Ceiling((show ? 635 : 340) * scale) + frame);
            if (Bottom > area.Bottom) Top = Math.Max(area.Top, area.Bottom - Height);
        }

        private Label Caption(string text, float size, bool bold)
        {
            return new Label { Text = text, AutoSize = false, Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft, Margin = Padding.Empty,
                Font = new Font(Font.FontFamily, size, bold ? FontStyle.Bold : FontStyle.Regular) };
        }

        private Button PrimaryButton(string text, string active, Func<Task<string>> action)
        {
            var button = ActionButton(text, active, action, true);
            button.FlatStyle = FlatStyle.Flat;
            button.BackColor = accent;
            button.ForeColor = Color.White;
            button.FlatAppearance.BorderColor = accent;
            return button;
        }

        private Button ActionButton(string text, string active, Func<Task<string>> action, bool showProgressView)
        {
            var button = new Button { Text = text, Dock = DockStyle.Fill, Height = 32,
                Margin = new Padding(2, 3, 3, 4), UseVisualStyleBackColor = true };
            button.Click += async delegate { await Execute(active, action, showProgressView); };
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
            }, false), 2, row);
            grid.Controls.Add(ActionButton(title, title, download, true), 3, row);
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
            var all = devices.Items.Cast<Device>().ToArray();
            var withGame = all.Where(d => d.has_arknights == true).ToArray();
            if (withGame.Length == 1)
            {
                devices.SelectedItem = withGame[0];
                RememberInstance(withGame[0].index);
                return true;
            }

            using (var dialog = new Form())
            {
                dialog.Text = "选择模拟器";
                dialog.Font = Font;
                dialog.StartPosition = FormStartPosition.CenterParent;
                dialog.FormBorderStyle = FormBorderStyle.FixedDialog;
                dialog.MaximizeBox = dialog.MinimizeBox = false;
                dialog.ShowInTaskbar = false;
                dialog.AutoScaleMode = AutoScaleMode.Font;
                dialog.ClientSize = new Size(480, 240);
                var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(14), ColumnCount = 1, RowCount = 4 };
                layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
                layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
                layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
                layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 22));
                layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));

                var prompt = chosenInstance.HasValue
                    ? "上次选的模拟器未找到。你的游戏在哪个模拟器里？以后会自动使用这个选择。"
                    : "你的游戏在哪个模拟器里？以后会自动使用这个选择。";
                layout.Controls.Add(Caption(prompt, 9, false), 0, 0);

                var choices = new ListBox {
                    Dock = DockStyle.Fill, IntegralHeight = false, ItemHeight = 26,
                    AccessibleName = "目标模拟器"
                };
                foreach (var d in all) choices.Items.Add(new PickerItem(d));
                layout.Controls.Add(choices, 0, 1);

                var previewNote = new Label {
                    Dock = DockStyle.Fill, ForeColor = muted, TextAlign = ContentAlignment.MiddleLeft, Text = ""
                };
                layout.Controls.Add(previewNote, 0, 2);

                var buttons = new TableLayoutPanel { Dock = DockStyle.Fill, Margin = Padding.Empty, ColumnCount = 2, RowCount = 1 };
                buttons.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
                buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
                buttons.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

                var previewBtn = new Button { Text = "打开看看", Width = 96, Height = 30, UseVisualStyleBackColor = true, Enabled = false };
                var rightBtns = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, WrapContents = false, Margin = Padding.Empty };
                var cancel = new Button { Text = "取消", Width = 76, Height = 30, DialogResult = DialogResult.Cancel, UseVisualStyleBackColor = true };
                var use = new Button {
                    Text = "继续托管", Width = 96, Height = 30, DialogResult = DialogResult.OK, Enabled = false,
                    FlatStyle = FlatStyle.Flat, BackColor = accent, ForeColor = Color.White
                };
                use.FlatAppearance.BorderColor = accent;

                choices.SelectedIndexChanged += delegate {
                    bool hasSel = choices.SelectedIndex >= 0;
                    use.Enabled = hasSel;
                    previewBtn.Enabled = hasSel;
                };

                previewBtn.Click += async delegate {
                    var item = choices.SelectedItem as PickerItem;
                    if (item == null) return;
                    previewBtn.Enabled = false;
                    previewNote.ForeColor = muted;
                    previewNote.Text = "正在打开选中的模拟器窗口…";
                    try
                    {
                        string dir = InstalledPath(mumu, "MuMu", "mumu-cli.exe", "adb.exe");
                        string cli = Path.Combine(dir, "mumu-cli.exe");
                        string inst = item.Device.index.ToString(CultureInfo.InvariantCulture);
                        await Task.Run(() => {
                            using (var p = Process.Start(new ProcessStartInfo(cli, "control -v " + inst + " launch") {
                                UseShellExecute = false, CreateNoWindow = true
                            })) { if (p != null) p.WaitForExit(15000); }
                            using (var p = Process.Start(new ProcessStartInfo(cli, "control -v " + inst + " show_window") {
                                UseShellExecute = false, CreateNoWindow = true
                            })) { if (p != null) p.WaitForExit(10000); }
                            Thread.Sleep(2000);
                        });
                        // Refresh running & Arknights installation status after launching the emulator
                        if (!dialog.IsDisposed)
                        {
                            try
                            {
                                var refreshed = await Setup("detect", "--mumu", dir);
                                if (!dialog.IsDisposed && refreshed != null && refreshed.instances != null && refreshed.instances.Length > 0)
                                {
                                    int keepIndex = item.Device.index;
                                    FillInstances(refreshed.instances);
                                    choices.Items.Clear();
                                    int newSel = -1;
                                    for (int i = 0; i < refreshed.instances.Length; i++)
                                    {
                                        choices.Items.Add(new PickerItem(refreshed.instances[i]));
                                        if (refreshed.instances[i].index == keepIndex) newSel = i;
                                    }
                                    if (newSel >= 0) choices.SelectedIndex = newSel;
                                }
                            }
                            catch (Exception) { }
                        }
                        if (!dialog.IsDisposed)
                        {
                            previewNote.ForeColor = accent;
                            previewNote.Text = "已尝试打开「" + item.Device.name + "」并刷新状态，确认后点继续托管。";
                        }
                    }
                    catch (Exception ex)
                    {
                        Append("打开模拟器预览失败：" + ex.Message);
                        if (!dialog.IsDisposed)
                        {
                            previewNote.ForeColor = danger;
                            previewNote.Text = "未能自动打开该模拟器，请手动查看。";
                        }
                    }
                    finally
                    {
                        if (!dialog.IsDisposed) previewBtn.Enabled = choices.SelectedIndex >= 0;
                    }
                };

                // Default-select the first emulator that has Arknights installed
                if (withGame.Length > 0)
                {
                    int idx = Array.IndexOf(all, withGame[0]);
                    if (idx >= 0) choices.SelectedIndex = idx;
                }

                rightBtns.Controls.Add(cancel);
                rightBtns.Controls.Add(use);
                buttons.Controls.Add(previewBtn, 0, 0);
                buttons.Controls.Add(rightBtns, 1, 0);
                layout.Controls.Add(buttons, 0, 3);
                dialog.Controls.Add(layout);
                dialog.AcceptButton = use;
                dialog.CancelButton = cancel;
                if (dialog.ShowDialog(this) != DialogResult.OK) return false;
                var selected = ((PickerItem)choices.SelectedItem).Device;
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
                if (String.IsNullOrWhiteSpace(cfg.schedule_mode))
                {
                    // Existing user upgrading from v0.13 or earlier: keep fixed-time mode and offer one-time switch.
                    scheduleMode = "daily";
                    legacyFixedTimeConfig = !cfg.logon_prompt_dismissed;
                }
                else
                {
                    scheduleMode = String.Equals(cfg.schedule_mode.Trim(), "logon", StringComparison.OrdinalIgnoreCase) ? "logon" : "daily";
                    legacyFixedTimeConfig = false;
                }
                wakeToRun = cfg.wake_to_run;
                logonPromptDismissed = cfg.logon_prompt_dismissed;
                modeLogonRadio.Checked = (scheduleMode == "logon");
                modeDailyRadio.Checked = (scheduleMode != "logon");
                wakeCheckBox.Checked = wakeToRun;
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
                daily_time = SelectedDailyTime(),
                schedule_mode = scheduleMode,
                wake_to_run = (scheduleMode == "daily" && wakeToRun),
                logon_prompt_dismissed = logonPromptDismissed
            };
            if (!cfg.instance.HasValue) throw new InvalidDataException("请选择模拟器。");
            string temp = Path.Combine(AppFolder, ".config-" + Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                File.WriteAllText(temp, json.Serialize(cfg) + Environment.NewLine, new UTF8Encoding(false));
                if (File.Exists(ConfigPath)) File.Replace(temp, ConfigPath, null);
                else File.Move(temp, ConfigPath);
                RememberInstance(cfg.instance);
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
                return "检测完成，部分组件尚未安装。";
            return found.Length == 0 ? "未查到模拟器。" : "检测到 " + found.Length + " 个模拟器。";
        }

        private async Task<string> DownloadMaa()
        {
            string dest = PickFolder("选择一个新的或空的 MAA 安装目录", "");
            if (dest == null) return "已取消下载";
            SetProgress("maa", "正在下载 MAA…");
            var reply = await Setup("download-maa", "--dest", dest);
            if (closing) throw new OperationCanceledException();
            if (!Directory.Exists(reply.maa_dir)) throw new InvalidDataException("下载未返回有效的 MAA 目录。");
            maa.Text = reply.maa_dir;
            return "MAA 下载完成。";
        }

        private static string FileDigest(string path)
        {
            using (var hash = SHA256.Create())
            using (var stream = File.OpenRead(path)) return Convert.ToBase64String(hash.ComputeHash(stream));
        }

        private Task<string> DownloadMumu() { return InstallMumu(true); }

        private async Task<string> InstallMumu(bool confirm)
        {
            SetProgress("mumu", "正在下载模拟器安装包…");
            if (!File.Exists(verifiedInstaller) || await Task.Run(() => FileDigest(verifiedInstaller)) != installerDigest)
            {
                var reply = await Setup("download-mumu");
                if (!File.Exists(reply.installer)) throw new FileNotFoundException("未找到下载的模拟器安装程序。");
                verifiedInstaller = reply.installer;
                installerDigest = await Task.Run(() => FileDigest(verifiedInstaller));
            }
            if (closing) throw new OperationCanceledException();
            if (confirm && MessageBox.Show(this, "模拟器官方安装程序已下载完成，现在启动安装向导吗？", "安装模拟器",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return "已取消安装模拟器。";
            if (closing) throw new OperationCanceledException();
            await Task.Run(delegate
            {
                if (closing) throw new OperationCanceledException();
                using (Process.Start(new ProcessStartInfo(verifiedInstaller) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(verifiedInstaller) })) { }
            });
            waitingForMumu = true;
            return "已打开模拟器安装向导。";
        }

        private void Step(string stepKey, string text)
        {
            if (closing) throw new OperationCanceledException();
            SetProgress(stepKey, text);
            Append(text);
        }

        private async Task<string> EnableManaged()
        {
            if (!CurrentIndex().HasValue && (chosenInstance.HasValue || !String.IsNullOrWhiteSpace(devices.Text)))
            {
                lastErrorStage = "Config";
                throw new InvalidDataException("请先在高级设置中选择目标模拟器。");
            }
            SetProgress("maa", "正在检测已安装的组件…");
            if (!waitingForMumu) await Detect(detectionStarted);
            if (String.IsNullOrWhiteSpace(maa.Text))
            {
                Step("maa", "正在准备 MAA…");
                var reply = await Setup("ensure-maa");
                if (closing) throw new OperationCanceledException();
                if (!Directory.Exists(reply.maa_dir)) throw new DirectoryNotFoundException("未能准备 MAA 安装目录。");
                maa.Text = reply.maa_dir;
            }
            if (waitingForMumu || String.IsNullOrWhiteSpace(mumu.Text))
            {
                if (!waitingForMumu)
                {
                    Step("mumu", "正在准备模拟器安装向导…");
                    await InstallMumu(false);
                }
                Step("mumu", "请在弹出的向导中完成模拟器安装，安装后会自动继续…");
                string preferred = String.IsNullOrWhiteSpace(mumu.Text) ? chosenInstall : mumu.Text.Trim();
                try
                {
                    var args = String.IsNullOrWhiteSpace(preferred) ? new[] { "wait-mumu" } : new[] { "wait-mumu", "--mumu", preferred };
                    var reply = await Setup(args);
                    if (closing) throw new OperationCanceledException();
                    if (!Directory.Exists(reply.mumu_dir) || reply.instances == null)
                        throw new InvalidDataException("未能读取模拟器安装目录。");
                    mumu.Text = reply.mumu_dir;
                    FillInstances(reply.instances);
                    waitingForMumu = false;
                }
                catch (Exception ex)
                {
                    if (closing) throw;
                    Append(ex.Message);
                    lastErrorStage = "MumuInstall";
                    throw;
                }
            }
            if (devices.Items.Count == 0 && !chosenInstance.HasValue)
            {
                Step("mumu", "正在创建模拟器…");
                var reply = await Setup("ensure-instance", "--mumu", mumu.Text);
                if (closing) throw new OperationCanceledException();
                FillInstances(reply.instances ?? new Device[0]);
            }
            if (!(devices.SelectedItem is Device))
            {
                if (devices.Items.Count == 0)
                {
                    lastErrorStage = "Emulator";
                    throw new InvalidDataException("未检测到模拟器。");
                }
                if (!ChooseManagedInstance()) return "已取消选择模拟器。";
            }

            await EnsureEmulatorResolution(true);
            Step("mumu", scheduleMode == "logon"
                ? "正在设置开机后自动运行（每日 12:30 兜底）…"
                : "正在设置每日 " + SelectedDailyTime() + " 自动运行…");
            await Schedule();
            return await ExecuteDailyLoop();
        }

        private async Task EnsureEmulatorResolution(bool promptUser)
        {
            string dir = InstalledPath(mumu, "MuMu", "mumu-cli.exe", "adb.exe");
            int? idx = CurrentIndex() ?? chosenInstance;
            if (!idx.HasValue) return;
            string inst = idx.Value.ToString(CultureInfo.InvariantCulture);
            Step("mumu", "正在检查模拟器分辨率…");
            var check = await Setup("check-resolution", "--mumu", dir, "--instance", inst);
            if (closing) throw new OperationCanceledException();
            if (check.ok) return;
            if (promptUser)
            {
                var answer = MessageBox.Show(this,
                    "需要把这个模拟器的分辨率改成 1920×1080 才能识别游戏画面，不影响游戏数据。要现在帮你改吗？",
                    "调整模拟器分辨率", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                if (answer != DialogResult.Yes)
                {
                    lastErrorStage = "Resolution";
                    lastErrorKind = "failure";
                    throw new InvalidOperationException("未修改模拟器分辨率，无法识别游戏画面。");
                }
            }
            Step("mumu", "正在将模拟器分辨率调整为 1920×1080…");
            var fixedRes = await Setup("fix-resolution", "--mumu", dir, "--instance", inst);
            if (closing) throw new OperationCanceledException();
            if (!fixedRes.ok)
            {
                lastErrorStage = "Resolution";
                lastErrorKind = "failure";
                throw new InvalidOperationException("未能将模拟器分辨率修改为 1920×1080。");
            }
        }

        private async Task<string> FixResolutionAndRun()
        {
            await EnsureEmulatorResolution(false);
            if (latestStatus == null || !latestStatus.schedule_enabled)
                await Schedule();
            else
                SaveConfig();
            return await ExecuteDailyLoop();
        }

        private async Task<string> RunDailyNow()
        {
            SaveConfig();
            await EnsureEmulatorResolution(true);
            return await ExecuteDailyLoop();
        }

        private async Task<string> WaitForLoginAndResume()
        {
            SaveConfig();
            waitingForLogin = true;
            loginProbeFile = Path.Combine(Path.GetTempPath(), "mad-login-" + Guid.NewGuid().ToString("N") + ".sig");
            loginWaitStatusLabel.ForeColor = muted;
            loginWaitStatusLabel.Text = "正在打开模拟器和游戏…";
            loginDoneButton.Enabled = false;
            loginCancelButton.Enabled = true;
            RefreshHomeView();
            try
            {
                await Command(Python, PythonArgs("run_daily.py", "--wait-login", "--probe-file", loginProbeFile), false);
                sessionFailureStage = null;
                sessionFailureKind = null;
                return "今天的日常已完成。";
            }
            catch (CommandFailed ex)
            {
                if (closing) throw;
                if (ex.ExitCode == 2) return "已有日常正在运行。";
                if (ex.ExitCode == 3)
                {
                    lastErrorStage = "Login";
                    lastErrorKind = "login";
                }
                throw;
            }
            finally
            {
                waitingForLogin = false;
                string tmp = loginProbeFile;
                loginProbeFile = null;
                if (!String.IsNullOrEmpty(tmp))
                {
                    try { if (File.Exists(tmp)) File.Delete(tmp); }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                }
            }
        }

        private async Task<string> ExecuteDailyLoop()
        {
            Step("maa", "正在检查 MAA 更新…");
            bool needsLogin = false;
            try
            {
                await DailyCommand(false);
                sessionFailureStage = null;
                sessionFailureKind = null;
                return "今天的日常已完成。";
            }
            catch (CommandFailed ex)
            {
                if (closing) throw;
                if (ex.ExitCode == 2) return "已有日常正在运行。";
                if (ex.ExitCode == 3)
                {
                    needsLogin = true;
                }
                else
                {
                    throw;
                }
            }
            if (needsLogin)
            {
                return await WaitForLoginAndResume();
            }
            return "今天的日常已完成。";
        }

        private async Task<string> RunDaily(bool check)
        {
            SaveConfig();
            if (!check) return await ExecuteDailyLoop();
            await DailyCommand(true);
            return "配置与版本检查已完成。";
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
            string modeArg = String.Equals(scheduleMode, "logon", StringComparison.OrdinalIgnoreCase) ? "Logon" : "Daily";
            bool wakeArg = (modeArg == "Daily" && wakeToRun);
            string ps = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
            const string command = "[Console]::OutputEncoding=[Text.UTF8Encoding]::new($false); $ErrorActionPreference='Stop'; " +
                "$wake = ($env:MAA_LAUNCHER_WAKE_TO_RUN -eq '1'); " +
                "& (Join-Path (Get-Location) 'register-task.ps1') -PythonPath $env:MAA_LAUNCHER_PYTHON -DailyTime $env:MAA_LAUNCHER_DAILY_TIME -ScheduleMode $env:MAA_LAUNCHER_SCHEDULE_MODE -WakeToRun:$wake";
            await Command(ps, new[] { "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass",
                "-EncodedCommand", Convert.ToBase64String(Encoding.Unicode.GetBytes(command)) }, false, time, modeArg, wakeArg);
            return modeArg == "Logon"
                ? "定时任务已设为开机后自动运行（每日 12:30 兜底）。"
                : "定时任务已设为每日 " + time + (wakeArg ? "（允许唤醒电脑）。" : "。");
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

        private async Task<string> Command(string exe, string[] args, bool jsonResult, string scheduleTime = null, string schedMode = null, bool wake = false)
        {
            if (closing) throw new OperationCanceledException();
            using (var job = CommandJob.Create())
            {
                activeJob = job;
                bool exited = false;
                try
                {
                    string result = await Task.Run(() => RunCommand(exe, args, jsonResult, job, () => exited = true, scheduleTime, schedMode, wake));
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

        private string RunCommand(string exe, string[] args, bool jsonResult, CommandJob job, Action onExit, string scheduleTime, string schedMode, bool wake)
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
            if (schedMode != null) info.EnvironmentVariables["MAA_LAUNCHER_SCHEDULE_MODE"] = schedMode;
            info.EnvironmentVariables["MAA_LAUNCHER_WAKE_TO_RUN"] = wake ? "1" : "0";
            using (var process = new Process { StartInfo = info })
            {
                string last = "", error = "";
                var outputEnded = new TaskCompletionSource<bool>();
                var errorEnded = new TaskCompletionSource<bool>();
                process.OutputDataReceived += delegate(object sender, DataReceivedEventArgs e) {
                    if (e.Data == null) outputEnded.TrySetResult(true);
                    else if (e.Data.Length != 0)
                    {
                        if (e.Data.StartsWith("@@MAD ", StringComparison.Ordinal))
                        {
                            PostProgress(e.Data.Substring(6));
                            return;
                        }
                        last = e.Data;
                        if (!jsonResult) PostLine(last);
                    }
                };
                process.ErrorDataReceived += delegate(object sender, DataReceivedEventArgs e) {
                    if (e.Data == null) errorEnded.TrySetResult(true);
                    else if (e.Data.Length != 0)
                    {
                        if (e.Data.StartsWith("@@MAD ", StringComparison.Ordinal))
                        {
                            PostProgress(e.Data.Substring(6));
                            return;
                        }
                        error = e.Data;
                        PostLine(error);
                    }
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

        private async Task<bool> Execute(string active, Func<Task<string>> action, bool showProgressView)
        {
            if (busy || closing) return false;
            busy = true;
            lastErrorStage = null;
            lastErrorKind = null;
            failureNoticeLabel.Text = "";
            managedNoticeLabel.Text = "";
            foreach (var control in controlsDuringIdle) control.Enabled = false;
            if (showProgressView)
            {
                SetProgress("maa", active + "…");
                RefreshHomeView();
            }
            Append(active);
            bool ok = false;
            try
            {
                string result = await action();
                if (closing) return false;
                sessionFailureStage = null;
                sessionFailureKind = null;
                Append(result);
                ok = true;
            }
            catch (Exception ex)
            {
                if (closing) return false;
                Append(ex.Message);
                sessionFailureStage = ClassifyFailure(ex);
                sessionFailureKind = String.IsNullOrEmpty(lastErrorKind) ? "failure" : lastErrorKind;
            }
            finally
            {
                busy = false;
                lastInputUtc = DateTime.UtcNow;
                if (!closing)
                {
                    foreach (var control in controlsDuringIdle) control.Enabled = true;
                    RefreshHomeView();
                }
            }
            if (!closing) await RefreshHistory();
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

        private bool ConfirmCloseWhileBusy()
        {
            using (var dialog = new Form())
            {
                dialog.Text = "确认关闭";
                dialog.Font = Font;
                dialog.StartPosition = FormStartPosition.CenterParent;
                dialog.FormBorderStyle = FormBorderStyle.FixedDialog;
                dialog.MaximizeBox = dialog.MinimizeBox = false;
                dialog.ShowInTaskbar = false;
                dialog.ClientSize = new Size(370, 128);

                var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(16), ColumnCount = 1, RowCount = 2 };
                layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
                layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
                layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));

                layout.Controls.Add(Caption("日常还在进行中，关闭会中断本次运行。", 9.5F, false), 0, 0);

                var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, WrapContents = false };
                var abortBtn = new Button { Text = "中断并关闭", Width = 104, Height = 30, DialogResult = DialogResult.Yes, UseVisualStyleBackColor = true };
                var keepBtn = new Button {
                    Text = "继续运行", Width = 96, Height = 30, DialogResult = DialogResult.Cancel,
                    FlatStyle = FlatStyle.Flat, BackColor = accent, ForeColor = Color.White
                };
                keepBtn.FlatAppearance.BorderColor = accent;
                buttons.Controls.Add(abortBtn);
                buttons.Controls.Add(keepBtn);
                layout.Controls.Add(buttons, 0, 1);

                dialog.Controls.Add(layout);
                dialog.AcceptButton = keepBtn;
                dialog.CancelButton = keepBtn;
                return dialog.ShowDialog(this) == DialogResult.Yes;
            }
        }

        private void OnClosing(object sender, FormClosingEventArgs e)
        {
            if (busy && !closing && e.CloseReason == CloseReason.UserClosing && !ConfirmCloseWhileBusy())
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
