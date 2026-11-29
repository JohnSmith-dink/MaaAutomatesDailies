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
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32.SafeHandles;

[assembly: AssemblyTitle("MaaAutomatesDailies")]
[assembly: AssemblyProduct("MaaAutomatesDailies")]
[assembly: AssemblyVersion("0.3.0.0")]

namespace MaaAutomatesDailies
{
    internal static class Program
    {
        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        [STAThread]
        private static void Main()
        {
            SetProcessDPIAware();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            string location = Path.GetFullPath(AppDomain.CurrentDomain.BaseDirectory).ToUpperInvariant();
            string name;
            using (var sha = SHA256.Create())
                name = @"Local\MaaAutomatesDailies-" + BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(location)));
            bool first;
            using (var mutex = new Mutex(true, name, out first))
            {
                if (first) Application.Run(new Launcher());
                else MessageBox.Show("这个目录的 MaaAutomatesDailies 窗口已经打开。", "MaaAutomatesDailies", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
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

    internal sealed class Launcher : Form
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
        private readonly Button managed;
        private int? chosenInstance;
        private string chosenInstall;
        private bool fillingDevices, waitingForMumu;
        private string verifiedInstaller, installerDigest;
        private bool busy;
        private volatile bool closing;
        private CommandJob activeJob;

        public Launcher()
        {
            SuspendLayout();
            Font = new Font("Microsoft YaHei UI", 9F);
            ForeColor = ink;
            BackColor = Color.White;
            Text = "MaaAutomatesDailies · 明日方舟";
            StartPosition = FormStartPosition.CenterScreen;
            MinimumSize = new Size(650, 475);
            ClientSize = new Size(775, 590);

            var rows = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 7, Padding = new Padding(20, 12, 20, 16) };
            rows.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            foreach (int height in new[] { 55, 54, 36, 152, 50, 33 })
                rows.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
            rows.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            Controls.Add(rows);

            var title = Caption("MaaAutomatesDailies", 22, true);
            title.ForeColor = accent;
            rows.Controls.Add(title, 0, 0);
            var quick = new TableLayoutPanel { Dock = DockStyle.Fill, Margin = Padding.Empty, ColumnCount = 2, RowCount = 1 };
            quick.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 140));
            quick.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            managed = ActionButton("一键托管", "正在准备托管", EnableManaged);
            managed.Margin = new Padding(0, 5, 12, 6);
            managed.FlatStyle = FlatStyle.Flat;
            managed.BackColor = accent;
            managed.ForeColor = Color.White;
            managed.FlatAppearance.BorderColor = accent;
            quick.Controls.Add(managed, 0, 0);
            quick.Controls.Add(Caption("自动下载缺少的组件，设好计划后立即跑一次日常。\n以后每天按下方选定的时间运行。", 9, false), 1, 0);
            rows.Controls.Add(quick, 0, 1);
            rows.Controls.Add(Caption("安装目录与模拟器", 11, true), 0, 2);

            var settings = new TableLayoutPanel { Dock = DockStyle.Fill, Margin = Padding.Empty, RowCount = 4, ColumnCount = 4 };
            settings.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 86));
            settings.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            settings.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 92));
            settings.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 125));
            for (int i = 0; i < 4; i++) settings.RowStyles.Add(new RowStyle(SizeType.Percent, 25F));
            rows.Controls.Add(settings, 0, 3);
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

            settings.Controls.Add(Caption("每日时间", 9, false), 0, 3);
            var timeRow = new FlowLayoutPanel { Dock = DockStyle.Fill, Margin = Padding.Empty, WrapContents = false };
            dailyTime.Format = DateTimePickerFormat.Custom;
            dailyTime.CustomFormat = "HH':'mm";
            dailyTime.ShowUpDown = true;
            dailyTime.Value = DateTime.Today.AddHours(12).AddMinutes(30);
            dailyTime.Width = 90;
            dailyTime.Margin = new Padding(1, 7, 8, 0);
            dailyTime.AccessibleName = "每日运行时间（Windows 本地时间，24 小时制）";
            controlsDuringIdle.Add(dailyTime);
            timeRow.Controls.Add(dailyTime);
            timeRow.Controls.Add(new Label { Text = "Windows 本地时间（24 小时制）", AutoSize = true, Margin = new Padding(0, 9, 0, 0) });
            settings.Controls.Add(timeRow, 1, 3);
            settings.SetColumnSpan(timeRow, 3);

            var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Margin = Padding.Empty, Padding = new Padding(0, 6, 0, 0) };
            var daily = ActionButton("运行日常", "正在运行日常", () => RunDaily(false));
            daily.Dock = DockStyle.None;
            daily.Width = 116;
            actions.Controls.Add(daily);
            var check = ActionButton("检查配置与版本", "正在检查配置与版本", () => RunDaily(true));
            check.Dock = DockStyle.None;
            check.Width = 132;
            actions.Controls.Add(check);
            var schedule = ActionButton("应用每日计划", "正在更新 Windows 定时任务", Schedule);
            schedule.Dock = DockStyle.None;
            schedule.Width = 136;
            actions.Controls.Add(schedule);
            rows.Controls.Add(actions, 0, 4);

            var logBar = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty };
            status.Text = "就绪";
            status.AutoEllipsis = true;
            status.TextAlign = ContentAlignment.MiddleLeft;
            status.Dock = DockStyle.Fill;
            status.Font = new Font(Font, FontStyle.Bold);
            var open = new LinkLabel { Text = "打开日志目录", AutoSize = false, Width = 108,
                Dock = DockStyle.Right, TextAlign = ContentAlignment.MiddleRight, LinkColor = accent, TabStop = true };
            open.LinkClicked += delegate { OpenLogDirectory(); };
            logBar.Controls.Add(status);
            logBar.Controls.Add(open);
            rows.Controls.Add(logBar, 0, 5);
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
            rows.Controls.Add(output, 0, 6);
            Shown += async delegate
            {
                ReadConfig();
                if (await Execute("正在检测安装和实例", () => Detect(false))) return;
                Append("可手动浏览目录，安装后再点击“自动检测”。");
            };
            FormClosing += OnClosing;
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            ResumeLayout(true);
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
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }

        private async Task<string> Detect(bool useFields)
        {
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
            using (Process.Start(new ProcessStartInfo(verifiedInstaller) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(verifiedInstaller) })) { }
            if (confirm && !waitingForMumu) return "已启动安装向导，安装完成后请点击“自动检测”。";
            waitingForMumu = true;
            managed.Text = "安装完成，继续";
            return "已打开 MuMu 安装向导。安装完成后点击“安装完成，继续”；需重新打开向导时点击“下载安装器…”。";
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
                return "请先在“MuMu 实例”中选择目标实例，或输入它的数字索引。";
            await Detect(true);
            if (String.IsNullOrWhiteSpace(maa.Text))
            {
                Step("正在准备 MAA，缺少时会从官方发行版下载。");
                var reply = await Setup("ensure-maa");
                if (closing) throw new OperationCanceledException();
                if (!Directory.Exists(reply.maa_dir)) throw new DirectoryNotFoundException("未能准备 MAA 安装目录。");
                maa.Text = reply.maa_dir;
            }
            if (String.IsNullOrWhiteSpace(mumu.Text))
            {
                if (waitingForMumu)
                    return "尚未检测到 MuMu。安装完成后再点“安装完成，继续”；如需重新打开向导，点击“下载安装器…”。";
                Step("正在准备 MuMu 官方安装向导。");
                return await InstallMumu(false);
            }
            waitingForMumu = false;
            managed.Text = "一键托管";
            if (devices.Items.Count == 0 && !chosenInstance.HasValue)
            {
                Step("MuMu 尚无实例，正在准备首个安卓实例。");
                var reply = await Setup("ensure-instance", "--mumu", mumu.Text);
                if (closing) throw new OperationCanceledException();
                FillInstances(reply.instances ?? new Device[0]);
            }
            if (!(devices.SelectedItem is Device))
            {
                if (chosenInstance.HasValue)
                    return devices.Items.Count == 0 ? "原选实例未找到。请在 MuMu 中恢复或创建目标实例，点击“自动检测”后重新选择。" :
                        "原选实例未在当前 MuMu 中匹配。请重新选择目标实例，再点“一键托管”。";
                return devices.Items.Count == 0 ? "未检测到安卓实例。请在 MuMu 中创建实例，再点“一键托管”。" :
                    "检测到多个 MuMu 实例。请先选择账号所在的实例，再点“一键托管”。";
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
                        if (!retriedLogin && MessageBox.Show(this, "每日计划已生效。请在 MuMu 中完成登录并进入游戏首页，再点“确定”继续本次日常。点击“取消”可稍后自行点击“运行日常”。",
                            "等待游戏登录", MessageBoxButtons.OKCancel, MessageBoxIcon.Information) == DialogResult.OK)
                        {
                            retriedLogin = true;
                            Step("正在继续本次日常。");
                            continue;
                        }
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
            }
            finally
            {
                busy = false;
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
        }
    }
}
