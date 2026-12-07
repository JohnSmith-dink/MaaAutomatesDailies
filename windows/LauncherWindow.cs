using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace MaaAutomatesDailies
{
    internal sealed partial class LauncherWindow : Window
    {
        private static readonly string[] StepKeys = { "maa", "mumu", "game", "login", "daily" };
        private static readonly string[] StepNames = { "准备组件", "启动模拟器", "准备游戏", "登录账号", "执行日常" };

        private readonly string root = AppDomain.CurrentDomain.BaseDirectory;
        private string AppFolder { get { return System.IO.Path.Combine(root, "app"); } }
        private string Python { get { return System.IO.Path.Combine(root, "runtime", "python.exe"); } }
        private string ConfigPath { get { return System.IO.Path.Combine(AppFolder, "config.local.json"); } }

        private readonly JavaScriptSerializer json = new JavaScriptSerializer();
        private readonly Dictionary<string, StageMessage> messages;
        private readonly List<UIElement> controlsDuringIdle = new List<UIElement>();
        private readonly List<SolidTileButton> advancedToggleButtons = new List<SolidTileButton>();
        private readonly bool installed;

        // Main layout
        private readonly Grid mainGrid;
        private readonly Grid stageHost = new Grid { MinHeight = 300 };
        private readonly Grid detailsDrawer = new Grid { Visibility = Visibility.Collapsed };
        private HistoryWindow historyWindow;
        private string historyReport = "";
        private bool readingHistory;

        // State 1: Managed (Composition D, Left 5 : Right 7)
        private readonly Grid panelManaged = new Grid();
        private readonly Border managedDash = new Border();
        private readonly TextBlock managedStampText = new TextBlock();
        private readonly TextBlock managedHeroTitle = new TextBlock();
        private readonly TextBlock managedWarnText = new TextBlock();
        private readonly TextBlock managedNextLine1 = new TextBlock();
        private readonly TextBlock managedNextLine2 = new TextBlock();
        private readonly TextBlock managedFightSummary = new TextBlock();
        private readonly TextBlock managedNoticeText = new TextBlock();
        private readonly Border managedUpgradeBlock = new Border { Visibility = Visibility.Collapsed };
        private readonly Grid managedRightNormal = new Grid();
        private readonly Border managedRightEditor = new Border { Visibility = Visibility.Collapsed };
        private readonly HeroSlabTile managedRunNowTile;
        private readonly Grid managedCheckinGrid = new Grid();
        private readonly SolidTileButton managedEditBtn;
        private readonly SolidTileButton managedAdvBtn;
        private readonly SolidTileButton editLogonBtn;
        private readonly SolidTileButton editDailyBtn;
        private readonly CompactTimePicker editTimePicker = new CompactTimePicker();
        private readonly CheckBox editWakeCheck;
        private readonly SolidTileButton editFightLastBtn;
        private readonly SolidTileButton editFightResourceBtn;
        private readonly SolidTileButton editFight17Btn;
        private readonly TextBlock editFightHint = new TextBlock();
        private readonly CheckBox editExpiringCheck;

        // State 2: Unmanaged (Left 5 : Right 7)
        private readonly Grid panelUnmanaged = new Grid();
        private readonly HeroSlabTile startManagedTile;
        private readonly Border modeLogonTile = new Border();
        private readonly Border modeDailyTile = new Border();
        private readonly TextBlock modeLogonWatermark = new TextBlock();
        private readonly TextBlock modeLogonTitle = new TextBlock();
        private readonly TextBlock modeLogonBadge = new TextBlock();
        private readonly TextBlock modeLogonSub = new TextBlock();
        private readonly TextBlock modeDailyTitle = new TextBlock();
        private readonly CompactTimePicker stateATimePicker = new CompactTimePicker();
        private readonly CheckBox wakeCheckBox;
        private readonly SolidTileButton unmanagedAdvBtn;

        // State 3: Running (Left 6 : Right 6)
        private readonly Grid panelRunning = new Grid();
        private readonly TextBlock runningPercentNum = new TextBlock();
        private readonly TextBlock runningPercentSign = new TextBlock();
        private readonly TextBlock runningFallbackTitle = new TextBlock();
        private readonly TextBlock runningDetailText = new TextBlock();
        private readonly TextBlock runningSubReadout = new TextBlock();
        private readonly TextBlock runningLogToggle = new TextBlock();
        private readonly FlatProgressBar runningProgress = new FlatProgressBar();
        private readonly Border[] stepTiles = new Border[5];
        private readonly Border[] stepBars = new Border[5];
        private readonly TextBlock[] stepIdxTexts = new TextBlock[5];
        private readonly TextBlock[] stepNameTexts = new TextBlock[5];
        private readonly TextBlock[] stepStateTexts = new TextBlock[5];

        // State 4: Wait Login (Left 5 : Right 7)
        private readonly Grid panelLoginWait = new Grid();
        private readonly TextBlock loginWaitStatusText = new TextBlock();
        private readonly HeroSlabTile loginDoneTile;
        private readonly SolidTileButton loginCancelBtn;

        // State 5: Attention / Failure (Left 5 : Right 7)
        private readonly Grid panelAttention = new Grid();
        private readonly TextBlock failureTitleText = new TextBlock();
        private readonly TextBlock failureNoticeText = new TextBlock();
        private readonly TextBlock failureAdviceText = new TextBlock();
        private readonly HeroSlabTile failurePrimaryTile;
        private readonly SolidTileButton failureRetryBtn;
        private readonly SolidTileButton failureAdvBtn;
        private readonly SolidTileButton failureExportBtn;

        // Advanced Settings controls
        private readonly TextBox maaBox = Theme.DarkTextBox();
        private readonly TextBox mumuBox = Theme.DarkTextBox();
        private readonly ComboBox devicesBox = new ComboBox();
        private readonly TextBox outputBox = Theme.DarkTextBox(true);

        // Runtime state
        private LauncherStatus latestStatus;
        private string currentStep = "maa";
        private string currentProgressText = "正在准备组件…";
        private string currentSubReadout = "";
        private int currentProgressPercent = -1;
        private string lastErrorStage;
        private string lastErrorKind;
        private string sessionFailureStage;
        private string sessionFailureKind;
        private string failureActionMode = "retry";
        private bool editingTime;
        private bool editModeIsLogon = true;
        private string editFightPlan = "last";
        private bool waitingForLogin;
        private string loginProbeFile;
        private string scheduleMode = "logon";
        private bool wakeToRun;
        private bool logonPromptDismissed;
        private bool legacyFixedTimeConfig;
        private string fightPlan = "last";
        private bool useExpiringMedicine;

        private bool advanced, detectionStarted;
        private int? chosenInstance;
        private string chosenInstall;
        private bool fillingDevices, waitingForMumu;
        private string verifiedInstaller, installerDigest;
        private bool busy;
        private volatile bool closing;
        private CommandJob activeJob;
        private DispatcherTimer historyTimer;
        private DispatcherTimer updateTimer;
        private Process updateHelper;
        private bool updateReady;
        private DateTime lastInputUtc, nextUpdateUtc;
        private string[] savedSettings;

        public LauncherWindow(bool installed)
        {
            this.installed = installed;
            messages = LoadMessages();

            Title = Program.ProductDisplayName;
            Width = 660;
            MinWidth = 620;
            SizeToContent = SizeToContent.Height;
            ResizeMode = ResizeMode.CanMinimize;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;

            mainGrid = CleanChrome.BuildFrame(this, true, null, true, true);
            mainGrid.Margin = new Thickness(24, 4, 24, 20);
            mainGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 0: Main stage
            mainGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // 1: Advanced drawer

            // Instantiate interactive tiles
            managedRunNowTile = new HeroSlabTile("立即运行", "手动触发一轮日常", "TERMINAL", Theme.RhodesBlue, 22.0);
            managedEditBtn = new SolidTileButton("运行与刷图 ›", TileTone.Silver, true);
            managedAdvBtn = new SolidTileButton("高级设置与日志 ▾", TileTone.CharcoalAux, true);
            editLogonBtn = new SolidTileButton("开机后自动运行", TileTone.RhodesBlue);
            editDailyBtn = new SolidTileButton("每天固定时间", TileTone.CharcoalMain);
            editWakeCheck = Theme.DarkCheckBox("睡眠时唤醒电脑执行", Theme.TextPrimary);
            editFightLastBtn = new SolidTileButton("上次作战", TileTone.RhodesBlue);
            editFightResourceBtn = new SolidTileButton("龙门币/经验", TileTone.CharcoalAux);
            editFight17Btn = new SolidTileButton("固定 1-7", TileTone.CharcoalAux);
            editExpiringCheck = Theme.DarkCheckBox("自动吃掉 48 小时内快过期的理智药（绝不动普通理智药与源石）", Theme.TextPrimary);
            fightPlan = DetectDefaultFightPlan();

            startManagedTile = new HeroSlabTile("开始托管", "配置每日计划并立即清一次日常", "START", Theme.RhodesBlue, 22.0);
            wakeCheckBox = Theme.DarkCheckBox("睡眠唤醒", Brushes.White);
            unmanagedAdvBtn = new SolidTileButton("高级设置与日志 ▾", TileTone.CharcoalAux, true);

            loginDoneTile = new HeroSlabTile("我已经到首页了", "点击立即检测一次", null, Theme.RhodesBlue, 18.0);
            loginCancelBtn = new SolidTileButton("取消等待", TileTone.CharcoalAux, true);

            failurePrimaryTile = new HeroSlabTile("重试", null, null, Theme.AlertRed, 19.0);
            failureRetryBtn = new SolidTileButton("重试", TileTone.Silver, true);
            failureAdvBtn = new SolidTileButton("高级设置与日志 ▾", TileTone.CharcoalAux, true);
            failureExportBtn = new SolidTileButton("导出诊断包", TileTone.CharcoalAux, true);

            advancedToggleButtons.Add(managedAdvBtn);
            advancedToggleButtons.Add(unmanagedAdvBtn);
            advancedToggleButtons.Add(failureAdvBtn);

            BuildState1Managed();
            BuildState2Unmanaged();
            BuildState3Running();
            BuildState4LoginWait();
            BuildState5Attention();

            stageHost.Children.Add(panelManaged);
            stageHost.Children.Add(panelUnmanaged);
            stageHost.Children.Add(panelRunning);
            stageHost.Children.Add(panelLoginWait);
            stageHost.Children.Add(panelAttention);
            stageHost.Children.Add(setupChat);
            Grid.SetRow(stageHost, 0);
            mainGrid.Children.Add(stageHost);

            BuildAdvancedDrawer();
            Grid.SetRow(detailsDrawer, 1);
            mainGrid.Children.Add(detailsDrawer);

            Loaded += OnLoaded;
            Closing += OnWindowClosing;
            Closed += OnWindowClosed;
        }

        private static void SetupSplitColumns(Grid g, double leftStar, double rightStar)
        {
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(leftStar, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(rightStar, GridUnitType.Star) });
        }

        // ==================== STATE 1: MANAGED (Left 5 : Right 7) ====================
        private void BuildState1Managed()
        {
            SetupSplitColumns(panelManaged, 5, 7);

            // Left 5: generous negative space + bottom-left editorial anchor
            var leftGrid = new Grid { Margin = new Thickness(0, 6, 0, 2) };
            leftGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            leftGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            leftGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var topLeft = new StackPanel();
            managedDash.Width = 20;
            managedDash.Height = 2;
            managedDash.Background = Theme.RhodesBlue;
            managedDash.HorizontalAlignment = HorizontalAlignment.Left;
            topLeft.Children.Add(managedDash);

            managedStampText.Text = "";
            managedStampText.Foreground = Theme.TextSecondary;
            managedStampText.FontFamily = Theme.MonoFont;
            managedStampText.FontSize = 11;
            managedStampText.Margin = new Thickness(0, 8, 0, 0);
            topLeft.Children.Add(managedStampText);
            Grid.SetRow(topLeft, 0);
            leftGrid.Children.Add(topLeft);

            var bottomLeft = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom };
            managedHeroTitle.Text = "今日完成";
            managedHeroTitle.Foreground = Theme.TextPrimary;
            managedHeroTitle.FontFamily = Theme.UiFont;
            managedHeroTitle.FontSize = 38;
            managedHeroTitle.FontWeight = FontWeights.Bold;
            bottomLeft.Children.Add(managedHeroTitle);

            managedWarnText.Foreground = Theme.Amber;
            managedWarnText.FontFamily = Theme.UiFont;
            managedWarnText.FontSize = 11.5;
            managedWarnText.TextWrapping = TextWrapping.Wrap;
            managedWarnText.Margin = new Thickness(0, 4, 0, 0);
            managedWarnText.Visibility = Visibility.Collapsed;
            bottomLeft.Children.Add(managedWarnText);

            managedNextLine1.Foreground = Theme.TextSecondary;
            managedNextLine1.FontFamily = Theme.UiFont;
            managedNextLine1.FontSize = 12;
            managedNextLine1.Margin = new Thickness(0, 10, 0, 0);
            managedNextLine1.TextWrapping = TextWrapping.Wrap;
            bottomLeft.Children.Add(managedNextLine1);

            managedNextLine2.Foreground = Theme.TextMuted;
            managedNextLine2.FontFamily = Theme.UiFont;
            managedNextLine2.FontSize = 11.5;
            managedNextLine2.Margin = new Thickness(0, 3, 0, 0);
            managedNextLine2.TextWrapping = TextWrapping.Wrap;
            bottomLeft.Children.Add(managedNextLine2);

            managedFightSummary.Foreground = Theme.TextMuted;
            managedFightSummary.FontFamily = Theme.UiFont;
            managedFightSummary.FontSize = 11.5;
            managedFightSummary.Margin = new Thickness(0, 3, 0, 0);
            managedFightSummary.TextWrapping = TextWrapping.Wrap;
            bottomLeft.Children.Add(managedFightSummary);

            managedNoticeText.Foreground = Theme.RhodesBlue;
            managedNoticeText.FontFamily = Theme.UiFont;
            managedNoticeText.FontSize = 11.5;
            managedNoticeText.Margin = new Thickness(0, 8, 0, 0);
            managedNoticeText.TextWrapping = TextWrapping.Wrap;
            managedNoticeText.Visibility = Visibility.Collapsed;
            bottomLeft.Children.Add(managedNoticeText);

            // Legacy user one-time upgrade suggestion block (borderless subtle dark tile)
            managedUpgradeBlock.Background = Theme.CharcoalAux;
            managedUpgradeBlock.Padding = new Thickness(10, 8, 10, 8);
            managedUpgradeBlock.Margin = new Thickness(0, 10, 0, 0);
            var upgStack = new StackPanel();
            upgStack.Children.Add(new TextBlock {
                Text = "新版支持开机后自动运行，要切换吗？",
                Foreground = Theme.TextPrimary,
                FontFamily = Theme.UiFont,
                FontSize = 11,
                TextWrapping = TextWrapping.Wrap
            });
            var upgBtns = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
            var swBtn = new SolidTileButton("切换", TileTone.RhodesBlue) { Margin = new Thickness(0, 0, 6, 0) };
            swBtn.Click += async delegate {
                scheduleMode = "logon";
                wakeToRun = false;
                logonPromptDismissed = true;
                legacyFixedTimeConfig = false;
                managedUpgradeBlock.Visibility = Visibility.Collapsed;
                bool ok = await Execute("正在切换为开机后自动运行", () => Schedule(), false);
                if (ok)
                {
                    ShowManagedNotice("已切换为开机后自动运行（每日 12:30 兜底）。");
                    await RefreshHistory();
                }
            };
            var disBtn = new SolidTileButton("暂不", TileTone.CharcoalMain);
            disBtn.Click += delegate {
                logonPromptDismissed = true;
                legacyFixedTimeConfig = false;
                managedUpgradeBlock.Visibility = Visibility.Collapsed;
                try { SaveConfig(); } catch (Exception) { }
            };
            controlsDuringIdle.Add(swBtn);
            controlsDuringIdle.Add(disBtn);
            upgBtns.Children.Add(swBtn);
            upgBtns.Children.Add(disBtn);
            upgStack.Children.Add(upgBtns);
            managedUpgradeBlock.Child = upgStack;
            bottomLeft.Children.Add(managedUpgradeBlock);

            Grid.SetRow(bottomLeft, 2);
            leftGrid.Children.Add(bottomLeft);
            Grid.SetColumn(leftGrid, 0);
            panelManaged.Children.Add(leftGrid);

            // Right 7: host holding normal 3-tier tiles OR inline strategy editor
            var rightHost = new Grid();

            // Normal 3-tier tiles (43% / 36% / 21% with 6 DIP gaps)
            managedRightNormal.RowDefinitions.Add(new RowDefinition { Height = new GridLength(43, GridUnitType.Star) });
            managedRightNormal.RowDefinitions.Add(new RowDefinition { Height = new GridLength(6) });
            managedRightNormal.RowDefinitions.Add(new RowDefinition { Height = new GridLength(36, GridUnitType.Star) });
            managedRightNormal.RowDefinitions.Add(new RowDefinition { Height = new GridLength(6) });
            managedRightNormal.RowDefinitions.Add(new RowDefinition { Height = new GridLength(21, GridUnitType.Star) });

            managedRunNowTile.Click += async delegate { await Execute("正在运行日常", () => RunDailyNow(), true); };
            controlsDuringIdle.Add(managedRunNowTile);
            Grid.SetRow(managedRunNowTile, 0);
            managedRightNormal.Children.Add(managedRunNowTile);

            // Middle: #282D34 7-day history solid tile
            var historyTile = new Border {
                Background = Theme.CharcoalMain,
                Padding = new Thickness(14, 12, 14, 12),
                Cursor = Cursors.Hand,
                Effect = Theme.TileShadow()
            };
            historyTile.MouseEnter += delegate { historyTile.Background = Theme.CharcoalHover; };
            historyTile.MouseLeave += delegate { historyTile.Background = Theme.CharcoalMain; };
            historyTile.MouseLeftButtonUp += delegate { ShowHistory(); };

            var hLayout = new Grid();
            hLayout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            hLayout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            var hTop = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            hTop.Children.Add(new TextBlock {
                Text = "近七天记录",
                Foreground = Theme.TextPrimary,
                FontFamily = Theme.UiFont,
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                HorizontalAlignment = HorizontalAlignment.Left
            });
            hTop.Children.Add(new TextBlock {
                Text = "点击查看明细 ›",
                Foreground = Theme.TextSecondary,
                FontFamily = Theme.UiFont,
                FontSize = 11,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center
            });
            Grid.SetRow(hTop, 0);
            hLayout.Children.Add(hTop);

            SetupCheckinStrip(managedCheckinGrid);
            managedCheckinGrid.VerticalAlignment = VerticalAlignment.Bottom;
            Grid.SetRow(managedCheckinGrid, 1);
            hLayout.Children.Add(managedCheckinGrid);
            historyTile.Child = hLayout;
            Grid.SetRow(historyTile, 2);
            managedRightNormal.Children.Add(historyTile);

            // Bottom: 6:6 side-by-side (Silver "更改运行方式 ›" + Charcoal "高级设置与日志 ▾")
            var bottomRow = new Grid();
            bottomRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            bottomRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            bottomRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            managedEditBtn.Click += delegate { OpenInlineEditor(); };
            controlsDuringIdle.Add(managedEditBtn);
            Grid.SetColumn(managedEditBtn, 0);
            bottomRow.Children.Add(managedEditBtn);

            managedAdvBtn.Click += async delegate { await ToggleAdvancedDrawer(); };
            Grid.SetColumn(managedAdvBtn, 2);
            bottomRow.Children.Add(managedAdvBtn);

            Grid.SetRow(bottomRow, 4);
            managedRightNormal.Children.Add(bottomRow);
            rightHost.Children.Add(managedRightNormal);

            // Inline editor replacing right column smoothly when editing
            managedRightEditor.Background = Theme.CharcoalMain;
            managedRightEditor.Padding = new Thickness(14, 12, 14, 12);
            managedRightEditor.Effect = Theme.TileShadow();
            var edGrid = new Grid();
            edGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 0: title
            edGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 1: schedule section
            edGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 2: fight section
            edGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // 3: spacer
            edGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 4: actions

            var edTitle = new TextBlock {
                Text = "运行与刷图设置",
                Foreground = Theme.TextPrimary,
                FontFamily = Theme.UiFont,
                FontSize = 14.5,
                FontWeight = FontWeights.Bold,
                Margin = new Thickness(0, 0, 0, 8)
            };
            Grid.SetRow(edTitle, 0);
            edGrid.Children.Add(edTitle);

            // Group 1: Auto run schedule
            var schedGroup = new StackPanel();
            schedGroup.Children.Add(new TextBlock {
                Text = "自动运行时间",
                Foreground = Theme.TextSecondary,
                FontFamily = Theme.UiFont,
                FontSize = 11,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 0, 0, 5)
            });

            var modeBtns = new Grid { Margin = new Thickness(0, 0, 0, 6) };
            modeBtns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            modeBtns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            modeBtns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            editLogonBtn.Click += delegate { editModeIsLogon = true; SyncInlineEditor(); };
            editDailyBtn.Click += delegate { editModeIsLogon = false; SyncInlineEditor(); };
            Grid.SetColumn(editLogonBtn, 0);
            Grid.SetColumn(editDailyBtn, 2);
            modeBtns.Children.Add(editLogonBtn);
            modeBtns.Children.Add(editDailyBtn);
            schedGroup.Children.Add(modeBtns);

            var edDetail = new StackPanel { VerticalAlignment = VerticalAlignment.Top };
            var timeRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            timeRow.Children.Add(new TextBlock {
                Text = "每日运行时间",
                Foreground = Theme.TextSecondary,
                FontFamily = Theme.UiFont,
                FontSize = 11.5,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 8, 0)
            });
            timeRow.Children.Add(editTimePicker);
            edDetail.Children.Add(timeRow);
            editWakeCheck.Margin = new Thickness(0, 6, 0, 0);
            edDetail.Children.Add(editWakeCheck);
            var logonNote = new TextBlock {
                Text = "开机 5 分钟后自动运行；不关机则每日 12:30 兜底。",
                Foreground = Theme.TextSecondary,
                FontFamily = Theme.UiFont,
                FontSize = 11,
                LineHeight = 16,
                TextWrapping = TextWrapping.Wrap
            };
            edDetail.Children.Add(logonNote);
            edDetail.Tag = new UIElement[] { timeRow, editWakeCheck, logonNote };
            schedGroup.Children.Add(edDetail);
            managedRightEditor.Tag = edDetail;
            Grid.SetRow(schedGroup, 1);
            edGrid.Children.Add(schedGroup);

            // Group 2: Fight target & expiring medicine
            var fightGroup = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
            fightGroup.Children.Add(new TextBlock {
                Text = "理智作战目标",
                Foreground = Theme.TextSecondary,
                FontFamily = Theme.UiFont,
                FontSize = 11,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 0, 0, 5)
            });

            var fightBtns = new Grid();
            fightBtns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            fightBtns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            fightBtns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            fightBtns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            fightBtns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            editFightLastBtn.Click += delegate { editFightPlan = "last"; SyncInlineEditor(); };
            editFightResourceBtn.Click += delegate { editFightPlan = "resource"; SyncInlineEditor(); };
            editFight17Btn.Click += delegate { editFightPlan = "1-7"; SyncInlineEditor(); };
            Grid.SetColumn(editFightLastBtn, 0);
            Grid.SetColumn(editFightResourceBtn, 2);
            Grid.SetColumn(editFight17Btn, 4);
            fightBtns.Children.Add(editFightLastBtn);
            fightBtns.Children.Add(editFightResourceBtn);
            fightBtns.Children.Add(editFight17Btn);
            fightGroup.Children.Add(fightBtns);

            editFightHint.Foreground = Theme.TextSecondary;
            editFightHint.FontFamily = Theme.UiFont;
            editFightHint.FontSize = 11;
            editFightHint.LineHeight = 16;
            editFightHint.TextWrapping = TextWrapping.Wrap;
            editFightHint.Margin = new Thickness(0, 6, 0, 0);
            fightGroup.Children.Add(editFightHint);

            editExpiringCheck.Margin = new Thickness(0, 7, 0, 0);
            fightGroup.Children.Add(editExpiringCheck);
            Grid.SetRow(fightGroup, 2);
            edGrid.Children.Add(fightGroup);

            var edActions = new Grid { Margin = new Thickness(0, 10, 0, 0) };
            edActions.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            edActions.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            edActions.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var edCancel = new SolidTileButton("取消", TileTone.CharcoalAux);
            edCancel.Click += delegate { CloseInlineEditor(); };
            var edSave = new HeroSlabTile("保存并生效", null, null, Theme.RhodesBlue, 13.5);
            edSave.Click += async delegate {
                scheduleMode = editModeIsLogon ? "logon" : "daily";
                stateATimePicker.TimeString = editTimePicker.TimeString;
                wakeToRun = !editModeIsLogon && (editWakeCheck.IsChecked == true);
                wakeCheckBox.IsChecked = wakeToRun;
                fightPlan = NormalizeFightPlan(editFightPlan);
                useExpiringMedicine = (fightPlan != "custom") && (editExpiringCheck.IsChecked == true);
                logonPromptDismissed = true;
                legacyFixedTimeConfig = false;
                CloseInlineEditor();
                SyncUnmanagedModeTiles();
                UpdateManagedFightSummary();
                bool ok = await Execute("正在保存运行与刷图设置", () => Schedule(), false);
                if (ok)
                {
                    ShowManagedNotice(scheduleMode == "logon"
                        ? "已生效：开机后自动运行（每日 12:30 兜底）。"
                        : "已生效：每天 " + SelectedDailyTime() + " 自动运行" + (wakeToRun ? "（允许睡眠唤醒）。" : "。"));
                    await RefreshHistory();
                }
            };
            Grid.SetColumn(edCancel, 0);
            Grid.SetColumn(edSave, 2);
            edActions.Children.Add(edCancel);
            edActions.Children.Add(edSave);
            Grid.SetRow(edActions, 4);
            edGrid.Children.Add(edActions);

            managedRightEditor.Child = edGrid;
            rightHost.Children.Add(managedRightEditor);

            Grid.SetColumn(rightHost, 2);
            panelManaged.Children.Add(rightHost);
        }

        private void OpenInlineEditor()
        {
            editingTime = true;
            editModeIsLogon = String.Equals(scheduleMode, "logon", StringComparison.OrdinalIgnoreCase);
            editTimePicker.TimeString = SelectedDailyTime();
            editWakeCheck.IsChecked = !editModeIsLogon && wakeToRun;
            editFightPlan = NormalizeFightPlan(fightPlan);
            editExpiringCheck.IsChecked = (editFightPlan != "custom") && useExpiringMedicine;
            SyncInlineEditor();
            managedRightNormal.Visibility = Visibility.Collapsed;
            managedRightEditor.Visibility = Visibility.Visible;
        }

        private void CloseInlineEditor()
        {
            editingTime = false;
            managedRightEditor.Visibility = Visibility.Collapsed;
            managedRightNormal.Visibility = Visibility.Visible;
        }

        private void SyncInlineEditor()
        {
            editLogonBtn.SetTone(editModeIsLogon ? TileTone.RhodesBlue : TileTone.CharcoalAux);
            editDailyBtn.SetTone(!editModeIsLogon ? TileTone.RhodesBlue : TileTone.CharcoalAux);
            var edDetail = managedRightEditor.Tag as StackPanel;
            if (edDetail != null && edDetail.Tag is UIElement[])
            {
                var els = (UIElement[])edDetail.Tag;
                els[0].Visibility = !editModeIsLogon ? Visibility.Visible : Visibility.Collapsed;
                els[1].Visibility = !editModeIsLogon ? Visibility.Visible : Visibility.Collapsed;
                els[2].Visibility = editModeIsLogon ? Visibility.Visible : Visibility.Collapsed;
            }
            if (editModeIsLogon) editWakeCheck.IsChecked = false;

            string plan = NormalizeFightPlan(editFightPlan);
            editFightLastBtn.SetTone(plan == "last" ? TileTone.RhodesBlue : TileTone.CharcoalAux);
            editFightResourceBtn.SetTone(plan == "resource" ? TileTone.RhodesBlue : TileTone.CharcoalAux);
            editFight17Btn.SetTone(plan == "1-7" ? TileTone.RhodesBlue : TileTone.CharcoalAux);
            if (plan == "last")
                editFightHint.Text = "默认接着刷游戏里最近打过的关卡（含活动关）；不可用时自动改刷 1-7。";
            else if (plan == "resource")
                editFightHint.Text = "周二/四/六/日自动刷龙门币 CE-6，周一/三/五自动刷作战记录 LS-6。";
            else if (plan == "1-7")
                editFightHint.Text = "消耗当前理智重复刷主线 1-7（单轮耗时较长，适合攒固源岩）。";
            else
                editFightHint.Text = "当前使用 daily_tasks.json 自定义配置；点选上方任一方案可切换。";

            bool allowExpiring = (plan != "custom");
            editExpiringCheck.IsEnabled = allowExpiring;
            editExpiringCheck.Opacity = allowExpiring ? 1.0 : 0.55;
            if (!allowExpiring) editExpiringCheck.IsChecked = false;
        }

        private static string NormalizeFightPlan(string plan)
        {
            if (String.IsNullOrWhiteSpace(plan)) return "last";
            string p = plan.Trim().ToLowerInvariant();
            if (p == "last" || p == "resource" || p == "1-7" || p == "custom") return p;
            return "last";
        }

        private string DetectDefaultFightPlan()
        {
            try
            {
                string tasksPath = System.IO.Path.Combine(AppFolder, "daily_tasks.json");
                if (!File.Exists(tasksPath)) return "last";
                var tasks = json.Deserialize<Dictionary<string, object>>(File.ReadAllText(tasksPath, Encoding.UTF8));
                if (tasks == null || !tasks.ContainsKey("Fight")) return "custom";
                var fight = tasks["Fight"] as Dictionary<string, object>;
                if (fight == null) return "custom";
                object stageObj, stoneObj, medObj, expObj;
                string stage = fight.TryGetValue("stage", out stageObj) ? Convert.ToString(stageObj, CultureInfo.InvariantCulture) : "";
                int stone = fight.TryGetValue("stone", out stoneObj) ? Convert.ToInt32(stoneObj, CultureInfo.InvariantCulture) : 0;
                int med = fight.TryGetValue("medicine", out medObj) ? Convert.ToInt32(medObj, CultureInfo.InvariantCulture) : 0;
                int exp = fight.TryGetValue("medicine_expire_days", out expObj) ? Convert.ToInt32(expObj, CultureInfo.InvariantCulture) : 0;
                return (stage == "1-7" && stone == 0 && med == 0 && exp == 0) ? "last" : "custom";
            }
            catch (Exception)
            {
                return "last";
            }
        }

        private void UpdateManagedFightSummary()
        {
            string plan = NormalizeFightPlan(fightPlan);
            string suffix = (plan != "custom" && useExpiringMedicine) ? " · 吃临期药" : "";
            if (plan == "last")
                managedFightSummary.Text = "刷取目标：上次作战（不可用回退 1-7）" + suffix;
            else if (plan == "resource")
                managedFightSummary.Text = "刷取目标：龙门币 / 作战记录" + suffix;
            else if (plan == "1-7")
                managedFightSummary.Text = "刷取目标：固定 1-7" + suffix;
            else
                managedFightSummary.Text = "刷取目标：自定义（daily_tasks.json）";
        }

        private void ShowManagedNotice(string text)
        {
            managedNoticeText.Text = text ?? "";
            managedNoticeText.Visibility = String.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
        }

        // ==================== STATE 2: UNMANAGED (Left 5 : Right 7) ====================
        private void BuildState2Unmanaged()
        {
            SetupSplitColumns(panelUnmanaged, 5, 7);

            // Left 5
            var leftGrid = new Grid { Margin = new Thickness(0, 6, 0, 2) };
            leftGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            leftGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            leftGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var dash = new Border { Width = 20, Height = 2, Background = Theme.RhodesBlue, HorizontalAlignment = HorizontalAlignment.Left };
            Grid.SetRow(dash, 0);
            leftGrid.Children.Add(dash);

            var bottomLeft = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom };
            bottomLeft.Children.Add(new TextBlock {
                Text = "尚未开启",
                Foreground = Theme.TextPrimary,
                FontFamily = Theme.UiFont,
                FontSize = 38,
                FontWeight = FontWeights.Bold
            });
            bottomLeft.Children.Add(new TextBlock {
                Text = "首次会自动配置模拟器与官服游戏\n全程约需 30–60 分钟",
                Foreground = Theme.TextSecondary,
                FontFamily = Theme.UiFont,
                FontSize = 12,
                LineHeight = 19,
                Margin = new Thickness(0, 10, 0, 0),
                TextWrapping = TextWrapping.Wrap
            });
            Grid.SetRow(bottomLeft, 2);
            leftGrid.Children.Add(bottomLeft);
            Grid.SetColumn(leftGrid, 0);
            panelUnmanaged.Children.Add(leftGrid);

            // Right 7 (44% / 35% / 21% with 6 DIP gaps)
            var rightGrid = new Grid();
            rightGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(44, GridUnitType.Star) });
            rightGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(6) });
            rightGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(35, GridUnitType.Star) });
            rightGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(6) });
            rightGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(21, GridUnitType.Star) });

            startManagedTile.Click += async delegate { await Execute("正在准备托管", EnableManaged, true); };
            controlsDuringIdle.Add(startManagedTile);
            Grid.SetRow(startManagedTile, 0);
            rightGrid.Children.Add(startManagedTile);

            // Middle: 7:5 asymmetric mode tiles
            var modeRow = new Grid();
            modeRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(7, GridUnitType.Star) });
            modeRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            modeRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(5, GridUnitType.Star) });

            // Left tile: Logon mode
            modeLogonTile.ClipToBounds = true;
            modeLogonTile.Cursor = Cursors.Hand;
            modeLogonTile.Effect = Theme.TileShadow();
            var lRoot = new Grid { ClipToBounds = true };
            modeLogonWatermark.Text = "AUTO";
            modeLogonWatermark.FontFamily = Theme.WatermarkFont;
            modeLogonWatermark.FontSize = 32;
            modeLogonWatermark.FontWeight = FontWeights.Black;
            modeLogonWatermark.Foreground = Theme.RhodesWatermark;
            modeLogonWatermark.HorizontalAlignment = HorizontalAlignment.Right;
            modeLogonWatermark.VerticalAlignment = VerticalAlignment.Bottom;
            modeLogonWatermark.Margin = new Thickness(0, 0, -4, -8);
            modeLogonWatermark.IsHitTestVisible = false;
            lRoot.Children.Add(modeLogonWatermark);

            var lBody = new Grid { Margin = new Thickness(12, 11, 12, 11) };
            lBody.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            lBody.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            lBody.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var lTop = new Grid();
            modeLogonTitle.Text = "开机后自动运行";
            modeLogonTitle.FontFamily = Theme.UiFont;
            modeLogonTitle.FontSize = 13.5;
            modeLogonTitle.FontWeight = FontWeights.Bold;
            modeLogonTitle.HorizontalAlignment = HorizontalAlignment.Left;
            modeLogonBadge.Text = "推荐";
            modeLogonBadge.FontFamily = Theme.UiFont;
            modeLogonBadge.FontSize = 10.5;
            modeLogonBadge.FontWeight = FontWeights.SemiBold;
            modeLogonBadge.HorizontalAlignment = HorizontalAlignment.Right;
            modeLogonBadge.VerticalAlignment = VerticalAlignment.Center;
            lTop.Children.Add(modeLogonTitle);
            lTop.Children.Add(modeLogonBadge);
            Grid.SetRow(lTop, 0);
            lBody.Children.Add(lTop);

            modeLogonSub.Text = "开机 5 分钟后 · 12:30 兜底";
            modeLogonSub.FontFamily = Theme.UiFont;
            modeLogonSub.FontSize = 11;
            modeLogonSub.TextWrapping = TextWrapping.Wrap;
            Grid.SetRow(modeLogonSub, 2);
            lBody.Children.Add(modeLogonSub);
            lRoot.Children.Add(lBody);
            modeLogonTile.Child = lRoot;
            modeLogonTile.MouseLeftButtonUp += delegate {
                if (busy || closing) return;
                scheduleMode = "logon";
                wakeToRun = false;
                wakeCheckBox.IsChecked = false;
                SyncUnmanagedModeTiles();
            };
            controlsDuringIdle.Add(modeLogonTile);
            Grid.SetColumn(modeLogonTile, 0);
            modeRow.Children.Add(modeLogonTile);

            // Right tile: Daily fixed time
            modeDailyTile.ClipToBounds = true;
            modeDailyTile.Cursor = Cursors.Hand;
            modeDailyTile.Effect = Theme.TileShadow();
            var dBody = new StackPanel { Margin = new Thickness(12, 10, 12, 10), VerticalAlignment = VerticalAlignment.Center };
            modeDailyTitle.Text = "每天固定时间";
            modeDailyTitle.FontFamily = Theme.UiFont;
            modeDailyTitle.FontSize = 12.5;
            modeDailyTitle.FontWeight = FontWeights.Bold;
            modeDailyTitle.Margin = new Thickness(0, 0, 0, 6);
            dBody.Children.Add(modeDailyTitle);
            stateATimePicker.HorizontalAlignment = HorizontalAlignment.Left;
            stateATimePicker.TimeChanged += delegate {
                scheduleMode = "daily";
                SyncUnmanagedModeTiles();
            };
            dBody.Children.Add(stateATimePicker);
            wakeCheckBox.Margin = new Thickness(0, 6, 0, 0);
            wakeCheckBox.Visibility = Visibility.Collapsed;
            wakeCheckBox.Checked += delegate { wakeToRun = true; };
            wakeCheckBox.Unchecked += delegate { wakeToRun = false; };
            controlsDuringIdle.Add(wakeCheckBox);
            dBody.Children.Add(wakeCheckBox);
            modeDailyTile.Child = dBody;
            modeDailyTile.MouseLeftButtonUp += delegate {
                if (busy || closing) return;
                scheduleMode = "daily";
                SyncUnmanagedModeTiles();
            };
            controlsDuringIdle.Add(modeDailyTile);
            Grid.SetColumn(modeDailyTile, 2);
            modeRow.Children.Add(modeDailyTile);

            Grid.SetRow(modeRow, 2);
            rightGrid.Children.Add(modeRow);

            // Bottom: 6:6 side-by-side (近七天记录 + 高级设置与日志 ▾)
            var bottomRow = new Grid();
            bottomRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            bottomRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            bottomRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var histBtn = new SolidTileButton("近七天记录", TileTone.CharcoalAux, true);
            histBtn.Click += delegate { ShowHistory(); };
            Grid.SetColumn(histBtn, 0);
            bottomRow.Children.Add(histBtn);

            unmanagedAdvBtn.Click += async delegate { await ToggleAdvancedDrawer(); };
            Grid.SetColumn(unmanagedAdvBtn, 2);
            bottomRow.Children.Add(unmanagedAdvBtn);

            Grid.SetRow(bottomRow, 4);
            rightGrid.Children.Add(bottomRow);

            Grid.SetColumn(rightGrid, 2);
            panelUnmanaged.Children.Add(rightGrid);

            SyncUnmanagedModeTiles();
        }

        private void SyncUnmanagedModeTiles()
        {
            bool isLogon = String.Equals(scheduleMode, "logon", StringComparison.OrdinalIgnoreCase);

            modeLogonTile.Background = isLogon ? Theme.RhodesBlue : Theme.CharcoalMain;
            modeLogonTitle.Foreground = isLogon ? Brushes.White : Theme.TextPrimary;
            modeLogonBadge.Foreground = isLogon ? Brushes.White : Theme.RhodesBlue;
            modeLogonSub.Foreground = isLogon ? Theme.RhodesSubText : Theme.TextSecondary;
            modeLogonWatermark.Visibility = isLogon ? Visibility.Visible : Visibility.Collapsed;

            modeDailyTile.Background = !isLogon ? Theme.RhodesBlue : Theme.CharcoalMain;
            modeDailyTitle.Foreground = !isLogon ? Brushes.White : Theme.TextPrimary;
            stateATimePicker.IsEnabled = !isLogon;
            stateATimePicker.Opacity = !isLogon ? 1.0 : 0.72;
            wakeCheckBox.Visibility = !isLogon ? Visibility.Visible : Visibility.Collapsed;
        }

        // ==================== STATE 3: RUNNING (Left 6 : Right 6) ====================
        private void BuildState3Running()
        {
            SetupSplitColumns(panelRunning, 6, 6);

            // Left 6: pulsing blue square + huge monospace percentage + progress bar
            var leftGrid = new Grid { Margin = new Thickness(0, 6, 0, 2) };
            leftGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            leftGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            leftGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var topBar = new Grid();
            var statusRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var pulseDot = new Rectangle { Width = 7, Height = 7, Fill = Theme.RhodesBlue, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
            pulseDot.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1.0, 0.25, TimeSpan.FromMilliseconds(750)) {
                AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever
            });
            statusRow.Children.Add(pulseDot);
            statusRow.Children.Add(new TextBlock {
                Text = "正在自动运行",
                Foreground = Theme.TextSecondary,
                FontFamily = Theme.UiFont,
                FontSize = 12
            });
            topBar.Children.Add(statusRow);

            runningLogToggle.Text = "运行日志 ▾";
            runningLogToggle.Foreground = Theme.TextMuted;
            runningLogToggle.FontFamily = Theme.UiFont;
            runningLogToggle.FontSize = 11;
            runningLogToggle.HorizontalAlignment = HorizontalAlignment.Right;
            runningLogToggle.VerticalAlignment = VerticalAlignment.Center;
            runningLogToggle.Cursor = Cursors.Hand;
            runningLogToggle.MouseEnter += delegate { runningLogToggle.Foreground = Theme.TextPrimary; };
            runningLogToggle.MouseLeave += delegate { runningLogToggle.Foreground = Theme.TextMuted; };
            runningLogToggle.MouseLeftButtonUp += async delegate { await ToggleAdvancedDrawer(); };
            topBar.Children.Add(runningLogToggle);
            Grid.SetRow(topBar, 0);
            leftGrid.Children.Add(topBar);

            var bottomLeft = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom };
            var pctRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Bottom };
            runningPercentNum.Text = "0";
            runningPercentNum.Foreground = Theme.TextPrimary;
            runningPercentNum.FontFamily = Theme.MonoFont;
            runningPercentNum.FontSize = 64;
            runningPercentNum.FontWeight = FontWeights.Bold;
            runningPercentNum.LineHeight = 64;
            runningPercentSign.Text = "%";
            runningPercentSign.Foreground = Theme.TextSecondary;
            runningPercentSign.FontFamily = Theme.MonoFont;
            runningPercentSign.FontSize = 24;
            runningPercentSign.FontWeight = FontWeights.Bold;
            runningPercentSign.VerticalAlignment = VerticalAlignment.Bottom;
            runningPercentSign.Margin = new Thickness(3, 0, 0, 8);
            pctRow.Children.Add(runningPercentNum);
            pctRow.Children.Add(runningPercentSign);
            bottomLeft.Children.Add(pctRow);

            runningFallbackTitle.Text = "准备组件";
            runningFallbackTitle.Foreground = Theme.TextPrimary;
            runningFallbackTitle.FontFamily = Theme.UiFont;
            runningFallbackTitle.FontSize = 32;
            runningFallbackTitle.FontWeight = FontWeights.Bold;
            runningFallbackTitle.Visibility = Visibility.Collapsed;
            bottomLeft.Children.Add(runningFallbackTitle);

            runningDetailText.Text = currentProgressText;
            runningDetailText.Foreground = Theme.TextPrimary;
            runningDetailText.FontFamily = Theme.UiFont;
            runningDetailText.FontSize = 13;
            runningDetailText.TextTrimming = TextTrimming.CharacterEllipsis;
            runningDetailText.Margin = new Thickness(0, 8, 0, 0);
            bottomLeft.Children.Add(runningDetailText);

            runningSubReadout.Text = "";
            runningSubReadout.Foreground = Theme.TextSecondary;
            runningSubReadout.FontFamily = Theme.MonoFont;
            runningSubReadout.FontSize = 11;
            runningSubReadout.Margin = new Thickness(0, 3, 0, 12);
            bottomLeft.Children.Add(runningSubReadout);

            bottomLeft.Children.Add(runningProgress);
            Grid.SetRow(bottomLeft, 2);
            leftGrid.Children.Add(bottomLeft);
            Grid.SetColumn(leftGrid, 0);
            panelRunning.Children.Add(leftGrid);

            // Right 6: 5 stacked interlocked step tiles (active tile protrudes 12 DIP left)
            var stepStack = new Grid();
            for (int i = 0; i < 5; i++)
            {
                stepStack.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
                if (i < 4) stepStack.RowDefinitions.Add(new RowDefinition { Height = new GridLength(5) });

                var tile = new Border {
                    Background = Theme.CharcoalPendingStep,
                    Effect = Theme.TileShadow()
                };
                var row = new Grid();
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var bar = new Border { Width = 0, Background = Theme.RhodesBlue };
                Grid.SetColumn(bar, 0);
                row.Children.Add(bar);

                var labelStack = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 8, 0) };
                var idxTxt = new TextBlock {
                    Text = "0" + (i + 1),
                    FontFamily = Theme.MonoFont,
                    FontSize = 11,
                    Foreground = Theme.TextMuted,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, 0, 10, 0)
                };
                var nameTxt = new TextBlock {
                    Text = StepNames[i],
                    FontFamily = Theme.UiFont,
                    FontSize = 13,
                    Foreground = Theme.TextMuted,
                    VerticalAlignment = VerticalAlignment.Center
                };
                labelStack.Children.Add(idxTxt);
                labelStack.Children.Add(nameTxt);
                Grid.SetColumn(labelStack, 1);
                row.Children.Add(labelStack);

                var stateTxt = new TextBlock {
                    Text = "",
                    FontFamily = Theme.UiFont,
                    FontSize = 11.5,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = Theme.RhodesBlue,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, 0, 14, 0)
                };
                Grid.SetColumn(stateTxt, 2);
                row.Children.Add(stateTxt);

                tile.Child = row;
                Grid.SetRow(tile, i * 2);
                stepStack.Children.Add(tile);

                stepTiles[i] = tile;
                stepBars[i] = bar;
                stepIdxTexts[i] = idxTxt;
                stepNameTexts[i] = nameTxt;
                stepStateTexts[i] = stateTxt;
            }
            Grid.SetColumn(stepStack, 2);
            panelRunning.Children.Add(stepStack);
        }

        // ==================== STATE 4: WAIT LOGIN (Left 5 : Right 7) ====================
        private void BuildState4LoginWait()
        {
            SetupSplitColumns(panelLoginWait, 5, 7);

            // Left 5: clean home preview + pulsing dot & live probe status
            var leftGrid = new Grid { Margin = new Thickness(0, 4, 0, 2) };
            leftGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            leftGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            leftGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var preview = new CleanHomePreview();
            Grid.SetRow(preview, 0);
            leftGrid.Children.Add(preview);

            var statusRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Bottom };
            var dot = new Rectangle { Width = 7, Height = 7, Fill = Theme.RhodesBlue, Margin = new Thickness(0, 4, 8, 0), VerticalAlignment = VerticalAlignment.Top };
            dot.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1.0, 0.25, TimeSpan.FromMilliseconds(750)) {
                AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever
            });
            statusRow.Children.Add(dot);
            loginWaitStatusText.Text = "正在打开模拟器和游戏…";
            loginWaitStatusText.Foreground = Theme.TextSecondary;
            loginWaitStatusText.FontFamily = Theme.UiFont;
            loginWaitStatusText.FontSize = 11.5;
            loginWaitStatusText.TextWrapping = TextWrapping.Wrap;
            loginWaitStatusText.MaxWidth = 210;
            statusRow.Children.Add(loginWaitStatusText);
            Grid.SetRow(statusRow, 2);
            leftGrid.Children.Add(statusRow);
            Grid.SetColumn(leftGrid, 0);
            panelLoginWait.Children.Add(leftGrid);

            // Right 7: instruction block + HeroSlabTile + Cancel
            var rightGrid = new Grid();
            rightGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(46, GridUnitType.Star) });
            rightGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(6) });
            rightGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(33, GridUnitType.Star) });
            rightGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(6) });
            rightGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(21, GridUnitType.Star) });

            var guideBlock = new Border {
                Background = Theme.CharcoalMain,
                Padding = new Thickness(16, 14, 16, 14),
                Effect = Theme.TileShadow()
            };
            var gStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            gStack.Children.Add(new TextBlock {
                Text = "请在模拟器中登录明日方舟",
                Foreground = Theme.TextPrimary,
                FontFamily = Theme.UiFont,
                FontSize = 15.5,
                FontWeight = FontWeights.Bold
            });
            gStack.Children.Add(new TextBlock {
                Text = "在模拟器里完成登录、关掉签到与公告弹窗，停在左侧所示能看到「终端」的游戏首页即可，程序会自动检测并继续运行日常。",
                Foreground = Theme.TextSecondary,
                FontFamily = Theme.UiFont,
                FontSize = 12,
                LineHeight = 19,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 8, 0, 0)
            });
            guideBlock.Child = gStack;
            Grid.SetRow(guideBlock, 0);
            rightGrid.Children.Add(guideBlock);

            loginDoneTile.Click += delegate { TriggerLoginProbe("probe"); };
            Grid.SetRow(loginDoneTile, 2);
            rightGrid.Children.Add(loginDoneTile);

            loginCancelBtn.Click += delegate { TriggerLoginProbe("cancel"); };
            Grid.SetRow(loginCancelBtn, 4);
            rightGrid.Children.Add(loginCancelBtn);

            Grid.SetColumn(rightGrid, 2);
            panelLoginWait.Children.Add(rightGrid);
        }

        // ==================== STATE 5: ATTENTION / FAILURE (Left 5 : Right 7) ====================
        private void BuildState5Attention()
        {
            SetupSplitColumns(panelAttention, 5, 7);

            // Left 5: red dash + "需要处理" + #E07A7A failure title
            var leftGrid = new Grid { Margin = new Thickness(0, 6, 0, 2) };
            leftGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            leftGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            leftGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var redDash = new Border { Width = 24, Height = 2, Background = Theme.AlertRed, HorizontalAlignment = HorizontalAlignment.Left };
            Grid.SetRow(redDash, 0);
            leftGrid.Children.Add(redDash);

            var bottomLeft = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom };
            bottomLeft.Children.Add(new TextBlock {
                Text = "需要处理",
                Foreground = Theme.TextPrimary,
                FontFamily = Theme.UiFont,
                FontSize = 32,
                FontWeight = FontWeights.Bold
            });
            failureTitleText.Foreground = Theme.AlertSoftText;
            failureTitleText.FontFamily = Theme.UiFont;
            failureTitleText.FontSize = 13.5;
            failureTitleText.FontWeight = FontWeights.SemiBold;
            failureTitleText.TextWrapping = TextWrapping.Wrap;
            failureTitleText.Margin = new Thickness(0, 8, 0, 0);
            bottomLeft.Children.Add(failureTitleText);

            failureNoticeText.Foreground = Theme.RhodesBlue;
            failureNoticeText.FontFamily = Theme.UiFont;
            failureNoticeText.FontSize = 11.5;
            failureNoticeText.TextWrapping = TextWrapping.Wrap;
            failureNoticeText.Margin = new Thickness(0, 10, 0, 0);
            failureNoticeText.Visibility = Visibility.Collapsed;
            bottomLeft.Children.Add(failureNoticeText);

            var fbLink = new TextBlock {
                Text = "问题反馈 ›",
                Foreground = Theme.TextSecondary,
                FontFamily = Theme.UiFont,
                FontSize = 11.5,
                Margin = new Thickness(0, 12, 0, 0),
                HorizontalAlignment = HorizontalAlignment.Left,
                Cursor = Cursors.Hand
            };
            fbLink.MouseEnter += delegate { fbLink.Foreground = Theme.RhodesBlue; };
            fbLink.MouseLeave += delegate { fbLink.Foreground = Theme.TextSecondary; };
            fbLink.MouseLeftButtonUp += delegate { OpenFeedbackPage(); };
            bottomLeft.Children.Add(fbLink);

            Grid.SetRow(bottomLeft, 2);
            leftGrid.Children.Add(bottomLeft);
            Grid.SetColumn(leftGrid, 0);
            panelAttention.Children.Add(leftGrid);

            // Right 7: Advice block (#2B2326) + Hero primary action + 6:6 bottom buttons
            var rightGrid = new Grid();
            rightGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(44, GridUnitType.Star) });
            rightGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(6) });
            rightGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(35, GridUnitType.Star) });
            rightGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(6) });
            rightGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(21, GridUnitType.Star) });

            var adviceBlock = new Border { Background = Theme.AlertPanelBg, Effect = Theme.TileShadow() };
            var advGrid = new Grid();
            advGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4) });
            advGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var rBar = new Border { Background = Theme.AlertRed };
            Grid.SetColumn(rBar, 0);
            advGrid.Children.Add(rBar);

            var advStack = new StackPanel { Margin = new Thickness(14, 12, 14, 12), VerticalAlignment = VerticalAlignment.Center };
            advStack.Children.Add(new TextBlock {
                Text = "处理建议",
                Foreground = Theme.AlertSoftText,
                FontFamily = Theme.UiFont,
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold
            });
            failureAdviceText.Foreground = Theme.TextPrimary;
            failureAdviceText.FontFamily = Theme.UiFont;
            failureAdviceText.FontSize = 12.5;
            failureAdviceText.LineHeight = 19;
            failureAdviceText.TextWrapping = TextWrapping.Wrap;
            failureAdviceText.Margin = new Thickness(0, 5, 0, 0);
            advStack.Children.Add(failureAdviceText);
            Grid.SetColumn(advStack, 1);
            advGrid.Children.Add(advStack);
            adviceBlock.Child = advGrid;
            Grid.SetRow(adviceBlock, 0);
            rightGrid.Children.Add(adviceBlock);

            failurePrimaryTile.Click += async delegate { await OnFailurePrimaryClick(); };
            controlsDuringIdle.Add(failurePrimaryTile);
            Grid.SetRow(failurePrimaryTile, 2);
            rightGrid.Children.Add(failurePrimaryTile);

            var bottomRow = new Grid();
            bottomRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            bottomRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            bottomRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            // Left slot holds either Silver "重试" (open_emulator != Shutdown) or Charcoal "高级设置与日志 ▾"
            var leftSlot = new Grid();
            failureRetryBtn.Click += async delegate {
                sessionFailureStage = null;
                sessionFailureKind = null;
                bool isManaged = File.Exists(ConfigPath) && latestStatus != null && latestStatus.schedule_enabled;
                if (isManaged)
                    await Execute("正在运行日常", () => RunDailyNow(), true);
                else
                    await Execute("正在准备托管", EnableManaged, true);
            };
            controlsDuringIdle.Add(failureRetryBtn);
            failureAdvBtn.Click += async delegate { await ToggleAdvancedDrawer(); };
            leftSlot.Children.Add(failureRetryBtn);
            leftSlot.Children.Add(failureAdvBtn);
            Grid.SetColumn(leftSlot, 0);
            bottomRow.Children.Add(leftSlot);

            failureExportBtn.Click += async delegate { await ExportDiagnostics(); };
            controlsDuringIdle.Add(failureExportBtn);
            Grid.SetColumn(failureExportBtn, 2);
            bottomRow.Children.Add(failureExportBtn);

            Grid.SetRow(bottomRow, 4);
            rightGrid.Children.Add(bottomRow);

            Grid.SetColumn(rightGrid, 2);
            panelAttention.Children.Add(rightGrid);
        }

        // ==================== 7-DAY CHECK-IN STRIP ====================
        private void SetupCheckinStrip(Grid strip)
        {
            strip.ColumnDefinitions.Clear();
            strip.Children.Clear();
            for (int i = 0; i < 7; i++)
            {
                strip.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                var col = new StackPanel { Margin = new Thickness(i == 0 ? 0 : 3, 0, i == 6 ? 0 : 3, 0) };
                col.Children.Add(new Border { Height = 6, Background = Theme.EmptyBar });
                col.Children.Add(new TextBlock {
                    Text = "--",
                    Foreground = Theme.TextMuted,
                    FontFamily = Theme.MonoFont,
                    FontSize = 11,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Margin = new Thickness(0, 6, 0, 0)
                });
                Grid.SetColumn(col, i);
                strip.Children.Add(col);
            }
        }

        private void UpdateCheckinStrip(Grid strip, DayEntry[] days)
        {
            if (days == null || days.Length != 7) return;
            for (int i = 0; i < 7; i++)
            {
                var col = strip.Children[i] as StackPanel;
                if (col == null || col.Children.Count < 2) continue;
                var bar = (Border)col.Children[0];
                var lbl = (TextBlock)col.Children[1];
                var d = days[i];
                bool isToday = (i == 6);

                string shortDay = isToday ? "今" : ((d.day != null && d.day.Length >= 10) ? d.day.Substring(8, 2) : "--");
                lbl.Text = shortDay;
                lbl.Foreground = isToday ? Theme.TextPrimary : Theme.TextMuted;
                lbl.FontWeight = isToday ? FontWeights.Bold : FontWeights.Normal;

                if (d.status == "done")
                    bar.Background = isToday ? Theme.HeroSlab : Theme.RhodesBlue;
                else if (d.status == "done_partial")
                    bar.Background = Theme.Amber;
                else if (d.status == "failed" || d.status == "login")
                    bar.Background = Theme.AlertRed;
                else
                    bar.Background = Theme.EmptyBar;

                col.ToolTip = Theme.DarkToolTip(String.IsNullOrEmpty(d.label) ? shortDay : d.label);
            }
        }

        // ==================== ADVANCED DRAWER ====================
        private void BuildAdvancedDrawer()
        {
            detailsDrawer.Margin = new Thickness(0, 14, 0, 0);
            detailsDrawer.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            detailsDrawer.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            detailsDrawer.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            var formPlate = new Border {
                Background = Theme.CharcoalMain,
                Padding = new Thickness(12, 10, 12, 10),
                Margin = new Thickness(0, 0, 0, 6)
            };
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(74) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(82) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(112) });
            for (int r = 0; r < 3; r++) grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            AddPathRow(grid, 0, "MAA 目录", maaBox, "下载 MAA…", DownloadMaa);
            AddPathRow(grid, 1, "MuMu 目录", mumuBox, "下载安装器…", DownloadMumu);

            var devLbl = new TextBlock {
                Text = "模拟器",
                Foreground = Theme.TextSecondary,
                FontSize = 12,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 6, 0, 0)
            };
            Grid.SetRow(devLbl, 2);
            Grid.SetColumn(devLbl, 0);
            grid.Children.Add(devLbl);

            devicesBox.IsEditable = true;
            devicesBox.Background = Theme.InsetDark;
            devicesBox.Foreground = Theme.TextPrimary;
            devicesBox.BorderThickness = new Thickness(0);
            devicesBox.Margin = new Thickness(0, 6, 6, 0);
            devicesBox.Height = 28;
            devicesBox.SelectionChanged += delegate {
                var sel = devicesBox.SelectedItem as Device;
                if (!fillingDevices && sel != null) RememberInstance(sel.index);
            };
            controlsDuringIdle.Add(devicesBox);
            Grid.SetRow(devicesBox, 2);
            Grid.SetColumn(devicesBox, 1);
            grid.Children.Add(devicesBox);

            var detectBtn = new SolidTileButton("自动检测", TileTone.CharcoalAux) { Margin = new Thickness(0, 6, 6, 0) };
            detectBtn.Click += async delegate { await Execute("正在检测软件与模拟器", () => Detect(true), false); };
            controlsDuringIdle.Add(detectBtn);
            Grid.SetRow(detectBtn, 2);
            Grid.SetColumn(detectBtn, 2);
            grid.Children.Add(detectBtn);

            var saveBtn = new SolidTileButton("保存配置", TileTone.CharcoalAux) { Margin = new Thickness(0, 6, 0, 0) };
            saveBtn.Click += async delegate {
                await Execute("正在保存配置", () => { SaveConfig(); return Task.FromResult("配置已保存。"); }, false);
            };
            controlsDuringIdle.Add(saveBtn);
            Grid.SetRow(saveBtn, 2);
            Grid.SetColumn(saveBtn, 3);
            grid.Children.Add(saveBtn);

            formPlate.Child = grid;
            Grid.SetRow(formPlate, 0);
            detailsDrawer.Children.Add(formPlate);

            var actions = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
            var runBtn = new SolidTileButton("运行日常", TileTone.CharcoalAux) { Margin = new Thickness(0, 0, 6, 0) };
            runBtn.Click += async delegate { await Execute("正在运行日常", () => RunDaily(false), true); };
            var checkBtn = new SolidTileButton("检查配置与版本", TileTone.CharcoalAux) { Margin = new Thickness(0, 0, 6, 0) };
            checkBtn.Click += async delegate { await Execute("正在检查配置与版本", () => RunDaily(true), false); };
            var openLogsBtn = new SolidTileButton("打开日志目录", TileTone.CharcoalAux) { Margin = new Thickness(0, 0, 6, 0) };
            openLogsBtn.Click += delegate { OpenLogDirectory(); };
            var feedbackBtn = new SolidTileButton("问题反馈 ›", TileTone.CharcoalAux);
            feedbackBtn.Click += delegate { OpenFeedbackPage(); };
            controlsDuringIdle.Add(runBtn);
            controlsDuringIdle.Add(checkBtn);
            actions.Children.Add(runBtn);
            actions.Children.Add(checkBtn);
            actions.Children.Add(openLogsBtn);
            actions.Children.Add(feedbackBtn);
            Grid.SetRow(actions, 1);
            detailsDrawer.Children.Add(actions);

            outputBox.FontFamily = Theme.MonoFont;
            outputBox.FontSize = 11.5;
            outputBox.AcceptsReturn = true;
            outputBox.TextWrapping = TextWrapping.NoWrap;
            outputBox.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            outputBox.HorizontalScrollBarVisibility = ScrollBarVisibility.Auto;
            outputBox.VerticalContentAlignment = VerticalAlignment.Top;
            outputBox.MinHeight = 140;
            Grid.SetRow(outputBox, 2);
            detailsDrawer.Children.Add(outputBox);
        }

        private void AddPathRow(Grid grid, int row, string label, TextBox box, string downloadLabel, Func<Task<string>> downloadAction)
        {
            double top = row == 0 ? 0 : 6;
            var lbl = new TextBlock {
                Text = label,
                Foreground = Theme.TextSecondary,
                FontSize = 12,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, top, 0, 0)
            };
            Grid.SetRow(lbl, row);
            Grid.SetColumn(lbl, 0);
            grid.Children.Add(lbl);

            box.Margin = new Thickness(0, top, 6, 0);
            controlsDuringIdle.Add(box);
            Grid.SetRow(box, row);
            Grid.SetColumn(box, 1);
            grid.Children.Add(box);

            var browse = new SolidTileButton("浏览…", TileTone.CharcoalAux) { Margin = new Thickness(0, top, 6, 0) };
            browse.Click += async delegate {
                await Execute("选择目录", async delegate {
                    string picked = FolderPicker.Pick(this, "请选择" + label, box.Text);
                    if (picked == null) return "已取消选择";
                    box.Text = picked;
                    return await Detect(true);
                }, false);
            };
            controlsDuringIdle.Add(browse);
            Grid.SetRow(browse, row);
            Grid.SetColumn(browse, 2);
            grid.Children.Add(browse);

            var dl = new SolidTileButton(downloadLabel, TileTone.CharcoalAux) { Margin = new Thickness(0, top, 0, 0) };
            dl.Click += async delegate { await Execute(downloadLabel, downloadAction, true); };
            controlsDuringIdle.Add(dl);
            Grid.SetRow(dl, row);
            Grid.SetColumn(dl, 3);
            grid.Children.Add(dl);
        }

        private async Task ToggleAdvancedDrawer()
        {
            SetAdvanced(!advanced);
            if (advanced && !busy && !detectionStarted)
                await Execute("正在检测软件与模拟器", () => Detect(false), false);
        }

        private void SetAdvanced(bool expanded)
        {
            advanced = expanded;
            detailsDrawer.Visibility = expanded ? Visibility.Visible : Visibility.Collapsed;
            string btnLabel = expanded ? "收起高级设置 ▴" : "高级设置与日志 ▾";
            foreach (var b in advancedToggleButtons) b.Text = btnLabel;
            runningLogToggle.Text = expanded ? "收起日志 ▴" : "运行日志 ▾";
            if (expanded)
            {
                SizeToContent = SizeToContent.Manual;
                ResizeMode = ResizeMode.CanResize;
                double maxH = SystemParameters.WorkArea.Height - 40;
                Height = Math.Min(650, Math.Max(520, maxH));
            }
            else
            {
                ResizeMode = ResizeMode.CanMinimize;
                SizeToContent = SizeToContent.Height;
            }
        }

        // ==================== LIFECYCLE & STATE REFRESH ====================
        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            ReadConfig();
            RefreshHomeView();

            historyTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
            historyTimer.Tick += async delegate { await RefreshHistory(); };
            historyTimer.Start();
            Dispatcher.BeginInvoke((Action)(async () => await RefreshHistory()));

            bool reopened = Environment.GetEnvironmentVariable("MAA_LAUNCHER_UPDATED_REOPEN") == "1";
            Environment.SetEnvironmentVariable("MAA_LAUNCHER_UPDATED_REOPEN", null);
            if (installed)
            {
                savedSettings = SettingsValues();
                lastInputUtc = DateTime.UtcNow;
                if (reopened) nextUpdateUtc = lastInputUtc.AddHours(12);
                InputManager.Current.PreProcessInput += OnPreProcessInput;
                updateTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
                updateTimer.Tick += CheckLauncherUpdate;
                updateTimer.Start();
            }
        }

        private void OnPreProcessInput(object sender, PreProcessInputEventArgs e)
        {
            if (e.StagingItem != null && e.StagingItem.Input != null)
            {
                var input = e.StagingItem.Input;
                if (input is KeyboardEventArgs || input is MouseButtonEventArgs || input is MouseWheelEventArgs)
                    lastInputUtc = DateTime.UtcNow;
            }
        }

        private Dictionary<string, StageMessage> LoadMessages()
        {
            var result = new Dictionary<string, StageMessage>(StringComparer.OrdinalIgnoreCase);
            try
            {
                string path = System.IO.Path.Combine(AppFolder, "messages.json");
                if (File.Exists(path))
                {
                    var loaded = json.Deserialize<Dictionary<string, StageMessage>>(File.ReadAllText(path, Encoding.UTF8));
                    if (loaded != null)
                        foreach (var kv in loaded) result[kv.Key] = kv.Value;
                }
            }
            catch (Exception ex) { Trace.WriteLine(ex.Message); }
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

        private void ShowOnlyPanel(UIElement target)
        {
            panelManaged.Visibility = (target == panelManaged) ? Visibility.Visible : Visibility.Collapsed;
            panelUnmanaged.Visibility = (target == panelUnmanaged) ? Visibility.Visible : Visibility.Collapsed;
            panelRunning.Visibility = (target == panelRunning) ? Visibility.Visible : Visibility.Collapsed;
            panelLoginWait.Visibility = (target == panelLoginWait) ? Visibility.Visible : Visibility.Collapsed;
            panelAttention.Visibility = (target == panelAttention) ? Visibility.Visible : Visibility.Collapsed;
            setupChat.Visibility = (target == setupChat) ? Visibility.Visible : Visibility.Collapsed;
        }

        private void RefreshHomeView()
        {
            if (closing) return;

            if (setupChatActive)
            {
                ShowOnlyPanel(setupChat);
                return;
            }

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
                RenderStepList();
                ShowOnlyPanel(panelRunning);
                return;
            }

            // State 5: Attention / Failure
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
                failureTitleText.Text = msg.title;
                failureAdviceText.Text = msg.advice;
                failureActionMode = String.IsNullOrEmpty(msg.action) ? "retry" : msg.action;

                bool showSecondaryRetry = false;
                if (failureActionMode == "open_emulator")
                {
                    failurePrimaryTile.TitleText = "打开模拟器";
                    failurePrimaryTile.SetAccent(Theme.AlertRed);
                    showSecondaryRetry = !String.Equals(activeFailureStage, "Shutdown", StringComparison.OrdinalIgnoreCase);
                }
                else if (failureActionMode == "login")
                {
                    failurePrimaryTile.TitleText = "去登录";
                    failurePrimaryTile.SetAccent(Theme.RhodesBlue);
                }
                else if (failureActionMode == "fix_resolution")
                {
                    failurePrimaryTile.TitleText = "帮我改回来";
                    failurePrimaryTile.SetAccent(Theme.RhodesBlue);
                }
                else
                {
                    failurePrimaryTile.TitleText = "重试";
                    failurePrimaryTile.SetAccent(Theme.AlertRed);
                }

                failureRetryBtn.Visibility = showSecondaryRetry ? Visibility.Visible : Visibility.Collapsed;
                failureAdvBtn.Visibility = showSecondaryRetry ? Visibility.Collapsed : Visibility.Visible;
                ShowOnlyPanel(panelAttention);
                return;
            }

            // State 1: Managed
            bool isManaged = File.Exists(ConfigPath) && latestStatus != null && latestStatus.schedule_enabled;
            if (isManaged)
            {
                bool isLogonMode = String.Equals(latestStatus.schedule_mode, "logon", StringComparison.OrdinalIgnoreCase);
                string schedTime = String.IsNullOrEmpty(latestStatus.schedule_time) ? SelectedDailyTime() : latestStatus.schedule_time;
                string todayShort = (latestStatus.days != null && latestStatus.days.Length == 7 && latestStatus.days[6].day != null && latestStatus.days[6].day.Length >= 10)
                    ? latestStatus.days[6].day.Substring(5).Replace('-', '/')
                    : DateTime.Now.ToString("MM/dd", CultureInfo.InvariantCulture);

                if (latestStatus.today_done)
                {
                    string hhmm = String.IsNullOrEmpty(latestStatus.today_finished_at) ? "" : latestStatus.today_finished_at;
                    managedHeroTitle.Text = "今日完成";
                    if (!String.IsNullOrEmpty(latestStatus.today_warning))
                    {
                        managedDash.Background = Theme.Amber;
                        managedStampText.Text = String.IsNullOrEmpty(hhmm) ? (todayShort + " · 跳过作战") : (todayShort + " · " + hhmm + " 跳过作战");
                        managedWarnText.Text = latestStatus.today_warning;
                        managedWarnText.Visibility = Visibility.Visible;
                    }
                    else
                    {
                        managedDash.Background = Theme.RhodesBlue;
                        managedStampText.Text = String.IsNullOrEmpty(hhmm) ? (todayShort + " · 已完成") : (todayShort + " · " + hhmm + " 收尾关机");
                        managedWarnText.Visibility = Visibility.Collapsed;
                    }
                }
                else
                {
                    managedDash.Background = Theme.TextMuted;
                    managedHeroTitle.Text = "等待运行";
                    managedStampText.Text = todayShort + " · 今日尚未运行";
                    managedWarnText.Visibility = Visibility.Collapsed;
                }

                if (isLogonMode)
                {
                    managedNextLine1.Text = "下次运行：开机 5 分钟后";
                    managedNextLine2.Text = "不关机则每日 12:30 兜底";
                }
                else
                {
                    managedNextLine1.Text = "下次运行：每天 " + schedTime;
                    managedNextLine2.Text = latestStatus.wake_to_run ? "已开启睡眠时唤醒电脑" : "需保持电脑开机与用户登录";
                }
                UpdateManagedFightSummary();

                bool showUpgrade = !logonPromptDismissed && legacyFixedTimeConfig && !isLogonMode;
                managedUpgradeBlock.Visibility = showUpgrade ? Visibility.Visible : Visibility.Collapsed;
                if (latestStatus.days != null) UpdateCheckinStrip(managedCheckinGrid, latestStatus.days);
                if (!editingTime)
                {
                    managedRightEditor.Visibility = Visibility.Collapsed;
                    managedRightNormal.Visibility = Visibility.Visible;
                }
                ShowOnlyPanel(panelManaged);
                return;
            }

            // State 2: Unmanaged. The first time (or a guide left halfway) opens the chat guide.
            if (ShouldOfferGuide())
            {
                Dispatcher.BeginInvoke((Action)StartGuidedSetup);
            }
            SyncUnmanagedModeTiles();
            ShowOnlyPanel(panelUnmanaged);
        }

        private void RenderStepList()
        {
            int activeIdx = Array.IndexOf(StepKeys, currentStep);
            if (activeIdx < 0) activeIdx = 0;

            for (int i = 0; i < 5; i++)
            {
                if (i < activeIdx)
                {
                    stepTiles[i].Background = Theme.CharcoalDoneStep;
                    stepTiles[i].Margin = new Thickness(0);
                    stepBars[i].Width = 3;
                    stepIdxTexts[i].Foreground = Theme.TextSecondary;
                    stepNameTexts[i].Foreground = Theme.TextPrimary;
                    stepNameTexts[i].FontWeight = FontWeights.Normal;
                    stepStateTexts[i].Text = "✓";
                    stepStateTexts[i].Foreground = Theme.RhodesBlue;
                }
                else if (i == activeIdx)
                {
                    stepTiles[i].Background = Theme.HeroSlab;
                    stepTiles[i].Margin = new Thickness(-12, 0, 0, 0);
                    stepBars[i].Width = 4;
                    stepIdxTexts[i].Foreground = Theme.HeroSecondaryText;
                    stepNameTexts[i].Foreground = Theme.HeroPrimaryText;
                    stepNameTexts[i].FontWeight = FontWeights.Bold;
                    stepStateTexts[i].Text = "进行中";
                    stepStateTexts[i].Foreground = Theme.RhodesBlue;
                }
                else
                {
                    stepTiles[i].Background = Theme.CharcoalPendingStep;
                    stepTiles[i].Margin = new Thickness(0);
                    stepBars[i].Width = 0;
                    stepIdxTexts[i].Foreground = Theme.TextMuted;
                    stepNameTexts[i].Foreground = Theme.TextMuted;
                    stepNameTexts[i].FontWeight = FontWeights.Normal;
                    stepStateTexts[i].Text = "";
                }
            }

            runningDetailText.Text = currentProgressText;
            runningSubReadout.Text = currentSubReadout;
            if (currentProgressPercent >= 0)
            {
                runningPercentNum.Text = currentProgressPercent.ToString(CultureInfo.InvariantCulture);
                ((FrameworkElement)runningPercentNum.Parent).Visibility = Visibility.Visible;
                runningFallbackTitle.Visibility = Visibility.Collapsed;
                runningProgress.SetProgress(currentProgressPercent);
            }
            else
            {
                ((FrameworkElement)runningPercentNum.Parent).Visibility = Visibility.Collapsed;
                runningFallbackTitle.Text = StepNames[activeIdx];
                runningFallbackTitle.Visibility = Visibility.Visible;
                runningProgress.SetProgress(-1);
            }
        }

        private void SetProgress(string step, string label, int percent = -1, string subReadout = "")
        {
            if (Array.IndexOf(StepKeys, step) >= 0) currentStep = step;
            currentProgressText = label ?? "";
            currentProgressPercent = percent;
            currentSubReadout = subReadout ?? "";
            if (!closing) RenderStepList();
        }

        private void ApplyProgressDict(Dictionary<string, object> data)
        {
            if (data == null) return;
            if (HandleSetupEvent(data)) return;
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
                        loginWaitStatusText.Foreground = Theme.TextSecondary;
                        loginWaitStatusText.Text = "正在打开模拟器和游戏…";
                    }
                    else if (phase == "waiting")
                    {
                        loginWaitStatusText.Foreground = Theme.RhodesBlue;
                        loginWaitStatusText.Text = "正在自动检测游戏首页，进入后会自动继续…";
                        loginDoneTile.IsEnabled = true;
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
                        loginWaitStatusText.Foreground = Theme.RhodesBlue;
                        loginWaitStatusText.Text = "已检测到游戏首页，正在二次确认…";
                    }
                    else if (manual)
                    {
                        loginWaitStatusText.Foreground = Theme.AlertSoftText;
                        loginWaitStatusText.Text = "还没有识别到游戏首页，请确认已关掉公告且为浅色首页主题。";
                        loginDoneTile.IsEnabled = true;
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
            string sub = "";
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
                        sub = Math.Round(done).ToString(CultureInfo.InvariantCulture) + " / " +
                              Math.Round(total).ToString(CultureInfo.InvariantCulture) + " " + unit;
                        percent = (int)Math.Min(100, Math.Round(done * 100.0 / total));
                    }
                    else
                    {
                        sub = "已下载 " + Math.Round(done).ToString(CultureInfo.InvariantCulture) + " " + unit;
                    }
                }
                else
                {
                    sub = "已下载 " + Math.Round(done).ToString(CultureInfo.InvariantCulture) + " " + unit;
                }
            }
            else if (data.TryGetValue("index", out idxObj) && data.TryGetValue("count", out cntObj))
            {
                int idx = Convert.ToInt32(idxObj, CultureInfo.InvariantCulture);
                int cnt = Convert.ToInt32(cntObj, CultureInfo.InvariantCulture);
                if (cnt > 0)
                {
                    sub = "第 " + idx + " / " + cnt + " 项";
                    percent = (int)Math.Min(100, Math.Round(idx * 100.0 / cnt));
                }
            }
            SetProgress(step, label, percent, sub);
        }

        private void PostProgress(string jsonLine)
        {
            if (closing) return;
            try
            {
                var parsed = json.Deserialize<Dictionary<string, object>>(jsonLine);
                if (parsed == null) return;
                Dispatcher.BeginInvoke((Action)(() => ApplyProgressDict(parsed)));
            }
            catch (Exception) { }
        }

        private void TriggerLoginProbe(string command)
        {
            if (String.IsNullOrEmpty(loginProbeFile)) return;
            try
            {
                File.WriteAllText(loginProbeFile, command, new UTF8Encoding(false));
                if (command == "probe")
                {
                    loginDoneTile.IsEnabled = false;
                    loginWaitStatusText.Foreground = Theme.TextSecondary;
                    loginWaitStatusText.Text = "正在立即检测游戏首页…";
                }
                else
                {
                    loginDoneTile.IsEnabled = false;
                    loginCancelBtn.IsEnabled = false;
                    loginWaitStatusText.Foreground = Theme.TextSecondary;
                    loginWaitStatusText.Text = "正在取消等待…";
                }
            }
            catch (Exception ex) { Append("发送检测指令失败：" + ex.Message); }
        }

        private void ShowFailureNotice(string text, Brush color)
        {
            failureNoticeText.Text = text ?? "";
            failureNoticeText.Foreground = color ?? Theme.RhodesBlue;
            failureNoticeText.Visibility = String.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
        }

        private async Task OnFailurePrimaryClick()
        {
            ShowFailureNotice("", Theme.RhodesBlue);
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
                string dir = InstalledPath(mumuBox, "MuMu", "mumu-cli.exe", "adb.exe");
                int? idx = CurrentIndex() ?? chosenInstance;
                if (!idx.HasValue)
                {
                    ShowFailureNotice("未找到已选模拟器，请先在高级设置确认。", Theme.Amber);
                    return;
                }
                string cli = System.IO.Path.Combine(dir, "mumu-cli.exe");
                string inst = idx.Value.ToString(CultureInfo.InvariantCulture);
                ShowFailureNotice("正在打开模拟器…", Theme.TextSecondary);
                await Task.Run(() => {
                    using (var p = Process.Start(new ProcessStartInfo(cli, "control -v " + inst + " launch") {
                        UseShellExecute = false, CreateNoWindow = true
                    })) { if (p != null) p.WaitForExit(15000); }
                    using (var p = Process.Start(new ProcessStartInfo(cli, "control -v " + inst + " show_window") {
                        UseShellExecute = false, CreateNoWindow = true
                    })) { if (p != null) p.WaitForExit(10000); }
                });
                ShowFailureNotice("已尝试打开模拟器窗口。", Theme.RhodesBlue);
            }
            catch (Exception ex)
            {
                Append("打开模拟器失败：" + ex.Message);
                ShowFailureNotice("未能自动打开模拟器，请手动启动。", Theme.AlertSoftText);
            }
        }

        private async Task ExportDiagnostics()
        {
            ShowFailureNotice("正在打包诊断信息…", Theme.TextSecondary);
            try
            {
                string version = Assembly.GetExecutingAssembly().GetName().Version.ToString(3);
                string desktopDir = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                var info = new ProcessStartInfo(Python, "-B -X utf8 " + Quote(System.IO.Path.Combine(AppFolder, "diagnostics.py")) +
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
                ShowFailureNotice("诊断包已保存到桌面。", Theme.RhodesBlue);
                try { Process.Start(new ProcessStartInfo("explorer.exe", "/select," + Quote(reply.path)) { UseShellExecute = true }); }
                catch (Exception) { }
            }
            catch (Exception ex)
            {
                Append("导出诊断包失败：" + ex.Message);
                ShowFailureNotice("诊断包导出失败，请稍后重试。", Theme.AlertSoftText);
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
            var view = new HistoryWindow(this, historyReport);
            view.Closed += delegate { historyWindow = null; };
            historyWindow = view;
            view.Show();
            Dispatcher.BeginInvoke((Action)(async () => await RefreshHistory()));
        }

        private async Task RefreshHistory()
        {
            if (closing || readingHistory) return;
            int? index = CurrentIndex() ?? chosenInstance;
            readingHistory = true;
            try
            {
                string instArg = index.HasValue ? (" " + index.Value.ToString(CultureInfo.InvariantCulture)) : "";
                var info = new ProcessStartInfo(Python, "-B -X utf8 " + Quote(System.IO.Path.Combine(AppFolder, "run_history.py")) +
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
                if (closing) return;
                var parsed = json.Deserialize<LauncherStatus>(data);
                if (parsed == null) return;
                latestStatus = parsed;
                if (!editingTime && !String.IsNullOrWhiteSpace(parsed.fight_plan))
                {
                    fightPlan = NormalizeFightPlan(parsed.fight_plan);
                    useExpiringMedicine = parsed.use_expiring_medicine;
                }
                if (parsed.today_done)
                {
                    sessionFailureStage = null;
                    sessionFailureKind = null;
                }
                if (!index.HasValue || String.IsNullOrEmpty(parsed.summary))
                {
                    historyReport = "完成托管配置后即可查看近七天记录。";
                }
                else
                {
                    var matchedDev = devicesBox.Items.Cast<Device>().FirstOrDefault(d => d.index == index.Value);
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
                if (!closing) Append("刷新状态失败：" + ex.Message);
            }
            finally { readingHistory = false; }
            if (historyWindow != null) historyWindow.UpdateReport(historyReport);
        }

        private string[] SettingsValues()
        {
            int? index = CurrentIndex();
            return new[] {
                maaBox.Text, mumuBox.Text,
                index.HasValue ? index.Value.ToString(CultureInfo.InvariantCulture) : devicesBox.Text,
                SelectedDailyTime(),
                scheduleMode ?? "daily",
                wakeToRun ? "1" : "0",
                NormalizeFightPlan(fightPlan),
                useExpiringMedicine ? "1" : "0"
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
                if (!updateReady || busy || waitingForMumu || waitingForLogin || editingTime || !IsEnabled ||
                    (advanced && IsKeyboardFocusWithin) ||
                    (DateTime.UtcNow - lastInputUtc).TotalSeconds < 60 || !SettingsValues().SequenceEqual(savedSettings)) return;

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
            string script = System.IO.Path.Combine(AppFolder, "launcher-update.ps1");
            if (!File.Exists(script)) return;
            var info = Program.UpdateCommand("Gui");
            info.RedirectStandardInput = true;
            info.RedirectStandardOutput = true;
            var helper = new Process { StartInfo = info };
            helper.OutputDataReceived += delegate(object s, DataReceivedEventArgs args) {
                if (args.Data != "MAA_UPDATE_READY" || closing) return;
                try { Dispatcher.BeginInvoke((Action)delegate { if (updateHelper == helper) updateReady = true; }); }
                catch (InvalidOperationException) { }
            };
            try
            {
                helper.Start();
                helper.BeginOutputReadLine();
                updateHelper = helper;
            }
            catch (Win32Exception ex)
            {
                helper.Dispose();
                Append("启动器更新检查未能启动：" + ex.Message);
            }
        }

        private int? CurrentIndex()
        {
            var device = devicesBox.SelectedItem as Device;
            if (device != null && devicesBox.Text == device.ToString()) return device.index;
            int value;
            return int.TryParse((devicesBox.Text ?? "").Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out value) && value >= 0
                ? (int?)value : null;
        }

        private void RememberInstance(int? index)
        {
            chosenInstance = index;
            chosenInstall = mumuBox.Text;
        }

        private static string InstallIdentity(string path)
        {
            if (String.IsNullOrWhiteSpace(path)) return "";
            string dir = System.IO.Path.GetFullPath(Environment.ExpandEnvironmentVariables(path.Trim().Trim('"')));
            if (File.Exists(dir)) dir = System.IO.Path.GetDirectoryName(dir);
            if (Directory.Exists(System.IO.Path.Combine(dir, "nx_main"))) dir = System.IO.Path.Combine(dir, "nx_main");
            return dir.TrimEnd(System.IO.Path.DirectorySeparatorChar, System.IO.Path.AltDirectorySeparatorChar);
        }

        private void FillInstances(Device[] found)
        {
            fillingDevices = true;
            try
            {
                devicesBox.Items.Clear();
                devicesBox.Text = "";
                foreach (var d in found) devicesBox.Items.Add(d);
                if (chosenInstance.HasValue)
                {
                    var match = found.FirstOrDefault(d => d.index == chosenInstance);
                    if (match != null && String.Equals(InstallIdentity(chosenInstall), InstallIdentity(mumuBox.Text), StringComparison.OrdinalIgnoreCase))
                        devicesBox.SelectedItem = match;
                    else
                        devicesBox.Text = chosenInstance.Value.ToString(CultureInfo.InvariantCulture);
                }
                else if (found.Length == 1)
                {
                    devicesBox.SelectedIndex = 0;
                }
            }
            finally { fillingDevices = false; }
        }

        private bool ChooseManagedInstance()
        {
            var all = devicesBox.Items.Cast<Device>().ToArray();
            var withGame = all.Where(d => d.has_arknights == true).ToArray();
            if (withGame.Length == 1)
            {
                devicesBox.SelectedItem = withGame[0];
                RememberInstance(withGame[0].index);
                return true;
            }

            var dlg = new EmulatorPickerDialog(this, all, chosenInstance.HasValue, async delegate(Device target) {
                string dir = InstalledPath(mumuBox, "MuMu", "mumu-cli.exe", "adb.exe");
                string cli = System.IO.Path.Combine(dir, "mumu-cli.exe");
                string inst = target.index.ToString(CultureInfo.InvariantCulture);
                await Task.Run(() => {
                    using (var p = Process.Start(new ProcessStartInfo(cli, "control -v " + inst + " launch") {
                        UseShellExecute = false, CreateNoWindow = true
                    })) { if (p != null) p.WaitForExit(15000); }
                    using (var p = Process.Start(new ProcessStartInfo(cli, "control -v " + inst + " show_window") {
                        UseShellExecute = false, CreateNoWindow = true
                    })) { if (p != null) p.WaitForExit(10000); }
                    Thread.Sleep(2000);
                });
                var refreshed = await Setup("detect", "--mumu", dir);
                if (refreshed != null && refreshed.instances != null && refreshed.instances.Length > 0)
                {
                    FillInstances(refreshed.instances);
                    return refreshed.instances;
                }
                return null;
            });

            if (dlg.ShowDialog() != true || dlg.SelectedDevice == null) return false;
            var match = devicesBox.Items.Cast<Device>().FirstOrDefault(d => d.index == dlg.SelectedDevice.index);
            if (match != null) devicesBox.SelectedItem = match;
            else devicesBox.Text = dlg.SelectedDevice.index.ToString(CultureInfo.InvariantCulture);
            RememberInstance(dlg.SelectedDevice.index);
            return true;
        }

        private void ReadConfig()
        {
            if (!File.Exists(ConfigPath)) return;
            try
            {
                var cfg = json.Deserialize<Configuration>(File.ReadAllText(ConfigPath, Encoding.UTF8));
                if (cfg == null) throw new InvalidDataException("空配置");
                maaBox.Text = cfg.maa_dir ?? "";
                mumuBox.Text = cfg.mumu_dir ?? "";
                if (cfg.instance.HasValue) devicesBox.Text = cfg.instance.Value.ToString(CultureInfo.InvariantCulture);
                RememberInstance(cfg.instance);
                if (!String.IsNullOrWhiteSpace(cfg.daily_time))
                    stateATimePicker.TimeString = cfg.daily_time;
                if (String.IsNullOrWhiteSpace(cfg.schedule_mode))
                {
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
                fightPlan = String.IsNullOrWhiteSpace(cfg.fight_plan) ? DetectDefaultFightPlan() : NormalizeFightPlan(cfg.fight_plan);
                useExpiringMedicine = cfg.use_expiring_medicine;
                wakeCheckBox.IsChecked = wakeToRun;
                SyncUnmanagedModeTiles();
                UpdateManagedFightSummary();
            }
            catch (Exception ex) { Append("本机配置读取失败：" + ex.Message); }
        }

        private string InstalledPath(TextBox input, string label, params string[] files)
        {
            string value = Environment.ExpandEnvironmentVariables((input.Text ?? "").Trim().Trim('"'));
            if (!System.IO.Path.IsPathRooted(value) || !Directory.Exists(value))
                throw new InvalidDataException("请选择已安装的 " + label + " 目录。");
            string dir = System.IO.Path.GetFullPath(value);
            if (label == "MuMu" && !File.Exists(System.IO.Path.Combine(dir, "mumu-cli.exe")) &&
                Directory.Exists(System.IO.Path.Combine(dir, "nx_main")))
                dir = System.IO.Path.Combine(dir, "nx_main");
            foreach (string file in files)
                if (!File.Exists(System.IO.Path.Combine(dir, file))) throw new FileNotFoundException(label + " 目录中缺少 " + file + "。");
            input.Text = dir;
            return dir;
        }

        private void SaveConfig()
        {
            var cfg = new Configuration {
                maa_dir = InstalledPath(maaBox, "MAA", "MAA.exe", "MaaCore.dll"),
                mumu_dir = InstalledPath(mumuBox, "MuMu", "mumu-cli.exe", "adb.exe"),
                instance = CurrentIndex(),
                daily_time = SelectedDailyTime(),
                schedule_mode = scheduleMode,
                wake_to_run = (scheduleMode == "daily" && wakeToRun),
                logon_prompt_dismissed = logonPromptDismissed,
                fight_plan = NormalizeFightPlan(fightPlan),
                use_expiring_medicine = (NormalizeFightPlan(fightPlan) != "custom" && useExpiringMedicine)
            };
            if (!cfg.instance.HasValue) throw new InvalidDataException("请选择模拟器。");
            string temp = System.IO.Path.Combine(AppFolder, ".config-" + Guid.NewGuid().ToString("N") + ".tmp");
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
            if (useFields && !String.IsNullOrWhiteSpace(maaBox.Text)) args.AddRange(new[] { "--maa", maaBox.Text.Trim() });
            if (useFields && !String.IsNullOrWhiteSpace(mumuBox.Text)) args.AddRange(new[] { "--mumu", mumuBox.Text.Trim() });
            var reply = await Setup(args.ToArray());
            if (closing) throw new OperationCanceledException();
            maaBox.Text = reply.maa_dir ?? "";
            mumuBox.Text = reply.mumu_dir ?? "";
            Device[] found = reply.instances ?? new Device[0];
            FillInstances(found);
            if (String.IsNullOrWhiteSpace(maaBox.Text) || String.IsNullOrWhiteSpace(mumuBox.Text))
                return "检测完成，部分组件尚未安装。";
            return found.Length == 0 ? "未查到模拟器。" : "检测到 " + found.Length + " 个模拟器。";
        }

        private async Task<string> DownloadMaa()
        {
            string dest = FolderPicker.Pick(this, "选择一个新的或空的 MAA 安装目录", "");
            if (dest == null) return "已取消下载";
            SetProgress("maa", "正在下载 MAA…");
            var reply = await Setup("download-maa", "--dest", dest);
            if (closing) throw new OperationCanceledException();
            if (!Directory.Exists(reply.maa_dir)) throw new InvalidDataException("下载未返回有效的 MAA 目录。");
            maaBox.Text = reply.maa_dir;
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
            if (confirm && !TacticalDialog.Confirm(this, "安装模拟器",
                "模拟器官方安装程序已下载完成，现在启动安装向导吗？", "启动向导", "取消"))
                return "已取消安装模拟器。";
            if (closing) throw new OperationCanceledException();
            await Task.Run(delegate {
                if (closing) throw new OperationCanceledException();
                using (Process.Start(new ProcessStartInfo(verifiedInstaller) { UseShellExecute = true, WorkingDirectory = System.IO.Path.GetDirectoryName(verifiedInstaller) })) { }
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
            if (!CurrentIndex().HasValue && (chosenInstance.HasValue || !String.IsNullOrWhiteSpace(devicesBox.Text)))
            {
                lastErrorStage = "Config";
                throw new InvalidDataException("请先在高级设置中选择目标模拟器。");
            }
            SetProgress("maa", "正在检测已安装的组件…");
            if (!waitingForMumu) await Detect(detectionStarted);
            if (String.IsNullOrWhiteSpace(maaBox.Text))
            {
                Step("maa", "正在准备 MAA…");
                var reply = await Setup("ensure-maa");
                if (closing) throw new OperationCanceledException();
                if (!Directory.Exists(reply.maa_dir)) throw new DirectoryNotFoundException("未能准备 MAA 安装目录。");
                maaBox.Text = reply.maa_dir;
            }
            if (waitingForMumu || String.IsNullOrWhiteSpace(mumuBox.Text))
            {
                if (!waitingForMumu)
                {
                    Step("mumu", "正在准备模拟器安装向导…");
                    await InstallMumu(false);
                }
                Step("mumu", "请在弹出的向导中完成模拟器安装，安装后会自动继续…");
                string preferred = String.IsNullOrWhiteSpace(mumuBox.Text) ? chosenInstall : mumuBox.Text.Trim();
                try
                {
                    var args = String.IsNullOrWhiteSpace(preferred) ? new[] { "wait-mumu" } : new[] { "wait-mumu", "--mumu", preferred };
                    var reply = await Setup(args);
                    if (closing) throw new OperationCanceledException();
                    if (!Directory.Exists(reply.mumu_dir) || reply.instances == null)
                        throw new InvalidDataException("未能读取模拟器安装目录。");
                    mumuBox.Text = reply.mumu_dir;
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
            if (devicesBox.Items.Count == 0 && !chosenInstance.HasValue)
            {
                Step("mumu", "正在创建模拟器…");
                var reply = await Setup("ensure-instance", "--mumu", mumuBox.Text);
                if (closing) throw new OperationCanceledException();
                FillInstances(reply.instances ?? new Device[0]);
            }
            if (!(devicesBox.SelectedItem is Device))
            {
                if (devicesBox.Items.Count == 0)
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
            string dir = InstalledPath(mumuBox, "MuMu", "mumu-cli.exe", "adb.exe");
            int? idx = CurrentIndex() ?? chosenInstance;
            if (!idx.HasValue) return;
            string inst = idx.Value.ToString(CultureInfo.InvariantCulture);
            Step("mumu", "正在检查模拟器分辨率…");
            var check = await Setup("check-resolution", "--mumu", dir, "--instance", inst);
            if (closing) throw new OperationCanceledException();
            if (check.ok) return;
            if (promptUser)
            {
                bool ok = TacticalDialog.Confirm(this, "调整模拟器分辨率",
                    "需要把这个模拟器的分辨率改成 1920×1080 才能识别游戏画面，不影响游戏数据。要现在帮你改吗？",
                    "现在修改", "暂不修改");
                if (!ok)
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
            loginProbeFile = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "mad-login-" + Guid.NewGuid().ToString("N") + ".sig");
            loginWaitStatusText.Foreground = Theme.TextSecondary;
            loginWaitStatusText.Text = "正在打开模拟器和游戏…";
            loginDoneTile.IsEnabled = false;
            loginCancelBtn.IsEnabled = true;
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
                if (ex.ExitCode == 3) needsLogin = true;
                else throw;
            }
            if (needsLogin) return await WaitForLoginAndResume();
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
            return stateATimePicker.TimeString;
        }

        private async Task<string> Schedule()
        {
            SaveConfig();
            string time = SelectedDailyTime();
            string modeArg = String.Equals(scheduleMode, "logon", StringComparison.OrdinalIgnoreCase) ? "Logon" : "Daily";
            bool wakeArg = (modeArg == "Daily" && wakeToRun);
            string ps = System.IO.Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
            const string command = "[Console]::OutputEncoding=[Text.UTF8Encoding]::new($false); $ErrorActionPreference='Stop'; " +
                "$wake = ($env:MAA_LAUNCHER_WAKE_TO_RUN -eq '1'); " +
                "& (Join-Path (Get-Location) 'register-task.ps1') -PythonPath $env:MAA_LAUNCHER_PYTHON -DailyTime $env:MAA_LAUNCHER_DAILY_TIME -ScheduleMode $env:MAA_LAUNCHER_SCHEDULE_MODE -WakeToRun:$wake";
            await Command(ps, new[] { "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass",
                "-EncodedCommand", Convert.ToBase64String(Encoding.Unicode.GetBytes(command)) }, false, time, modeArg, wakeArg);
            return modeArg == "Logon"
                ? "定时任务已设为开机后自动运行（每日 12:30 兜底）。"
                : "定时任务已设为每日 " + time + (wakeArg ? "（允许睡眠唤醒）。" : "。");
        }

        private string[] PythonArgs(string module, params string[] args)
        {
            return new[] { "-B", "-u", "-X", "utf8", System.IO.Path.Combine(AppFolder, module) }.Concat(args).ToArray();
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
                    if (!closing && exited) job.SetKillOnClose(false);
                }
            }
        }

        private string RunCommand(string exe, string[] args, bool jsonResult, CommandJob job, Action onExit, string scheduleTime, string schedMode, bool wake)
        {
            if (!File.Exists(exe)) throw new FileNotFoundException("运行文件缺失，请完整解压程序包：" + exe);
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
                    if (args.Contains(System.IO.Path.Combine(AppFolder, "run_daily.py")) && process.ExitCode == 2)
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
            ShowFailureNotice("", Theme.RhodesBlue);
            ShowManagedNotice("");
            foreach (var control in controlsDuringIdle) control.IsEnabled = false;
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
                    foreach (var control in controlsDuringIdle) control.IsEnabled = true;
                    RefreshHomeView();
                }
            }
            if (!closing) await RefreshHistory();
            return ok;
        }

        private void PostLine(string value)
        {
            if (closing) return;
            try { Dispatcher.BeginInvoke((Action)(() => Append(value))); }
            catch (InvalidOperationException) { }
        }

        private void Append(string value)
        {
            if (closing) return;
            if (outputBox.Text.Length > 90000) outputBox.Text = outputBox.Text.Substring(30000);
            outputBox.AppendText(value + Environment.NewLine);
            outputBox.ScrollToEnd();
        }

        private void OpenLogDirectory()
        {
            try
            {
                string logs = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"MAA-Daily\logs");
                Directory.CreateDirectory(logs);
                Process.Start(new ProcessStartInfo(logs) { UseShellExecute = true });
            }
            catch (Exception ex) { Append(ex.Message); }
        }

        private void OpenFeedbackPage()
        {
            try
            {
                Process.Start(new ProcessStartInfo("https://mad.kalts.it/#feedback") { UseShellExecute = true });
            }
            catch (Exception ex) { Append("打开反馈页面失败：" + ex.Message); }
        }

        private void OnWindowClosing(object sender, CancelEventArgs e)
        {
            if (busy && !closing)
            {
                bool abort = TacticalDialog.Confirm(this, "确认关闭",
                    "日常还在进行中，关闭会中断本次运行。", "中断并关闭", "继续运行", true);
                if (!abort)
                {
                    e.Cancel = true;
                    return;
                }
            }
            closing = true;
        }

        private void OnWindowClosed(object sender, EventArgs e)
        {
            closing = true;
            if (historyTimer != null) historyTimer.Stop();
            if (activeJob != null) activeJob.Dispose();
            if (updateTimer != null)
            {
                updateTimer.Stop();
                InputManager.Current.PreProcessInput -= OnPreProcessInput;
            }
            if (updateHelper != null)
            {
                try { updateHelper.StandardInput.BaseStream.Close(); }
                catch (IOException) { }
                finally { updateHelper.Dispose(); }
            }
        }

        // Off-screen layout (Measure with PositiveInfinity for SizeToContent=Height) & RenderTargetBitmap smoke test
        internal static int RunOffscreenSmokeTest()
        {
            var win = new LauncherWindow(false);
            var sampleDays = new[] {
                new DayEntry { day = "2026-11-29", status = "empty", label = "未运行" },
                new DayEntry { day = "2026-11-30", status = "done", finished_at = "12:35", label = "已完成" },
                new DayEntry { day = "2026-12-01", status = "done", finished_at = "12:38", label = "已完成" },
                new DayEntry { day = "2026-12-02", status = "done_partial", finished_at = "12:40", warning = "1-7 尚未解锁或还不能代理指挥，今天跳过了作战", label = "跳过作战" },
                new DayEntry { day = "2026-12-03", status = "failed", label = "未完成" },
                new DayEntry { day = "2026-12-04", status = "done", finished_at = "12:41", label = "已完成" },
                new DayEntry { day = "2026-12-05", status = "done", finished_at = "12:42", label = "今日完成" }
            };

            Action<string> renderState = delegate(string tag) {
                var rootEl = (FrameworkElement)win.Content;
                rootEl.Measure(new Size(660, double.PositiveInfinity));
                double h = rootEl.DesiredSize.Height;
                if (double.IsNaN(h) || double.IsInfinity(h) || h < 200)
                    throw new InvalidOperationException("Invalid measured height " + h + " for " + tag);
                rootEl.Arrange(new Rect(0, 0, 660, h));
                rootEl.UpdateLayout();
                var bmp = new RenderTargetBitmap(660, (int)Math.Ceiling(h), 96, 96, PixelFormats.Pbgra32);
                bmp.Render(rootEl);
                if (bmp.PixelWidth <= 0 || bmp.PixelHeight <= 0)
                    throw new InvalidOperationException("Zero bitmap for " + tag);
            };

            // State 1: Managed (normal & inline editor in both logon and daily modes)
            win.UpdateCheckinStrip(win.managedCheckinGrid, sampleDays);
            win.managedHeroTitle.Text = "今日完成";
            win.managedStampText.Text = "12/05 · 12:42 收尾关机";
            win.managedNextLine1.Text = "下次运行：开机 5 分钟后";
            win.managedNextLine2.Text = "不关机则每日 12:30 兜底";
            win.fightPlan = "last";
            win.useExpiringMedicine = false;
            win.UpdateManagedFightSummary();
            win.ShowOnlyPanel(win.panelManaged);
            renderState("State1-Managed");
            win.scheduleMode = "logon";
            win.OpenInlineEditor();
            renderState("State1-ManagedEditorLogon");
            win.editModeIsLogon = false;
            win.editFightPlan = "resource";
            win.SyncInlineEditor();
            renderState("State1-ManagedEditorDaily");
            win.CloseInlineEditor();

            // State 2: Unmanaged (logon & daily)
            win.scheduleMode = "logon";
            win.SyncUnmanagedModeTiles();
            win.ShowOnlyPanel(win.panelUnmanaged);
            renderState("State2-UnmanagedLogon");
            win.scheduleMode = "daily";
            win.SyncUnmanagedModeTiles();
            renderState("State2-UnmanagedDaily");

            // State 3: Running (determinate & indeterminate)
            win.SetProgress("game", "正在下载游戏客户端", 63, "1134 / 1800 MB");
            win.ShowOnlyPanel(win.panelRunning);
            renderState("State3-RunningDeterminate");
            win.SetProgress("daily", "正在执行日常：基建", -1, "");
            renderState("State3-RunningIndeterminate");

            // State 4: Wait Login
            win.ShowOnlyPanel(win.panelLoginWait);
            renderState("State4-WaitLogin");

            // State 5: Attention
            win.failureTitleText.Text = "无法启动或连接模拟器";
            win.failureAdviceText.Text = "模拟器未能正常开机或连接。请先打开模拟器确认能正常启动，再重试。";
            win.ShowOnlyPanel(win.panelAttention);
            renderState("State5-Attention");

            // Advanced Drawer Expanded
            win.detailsDrawer.Visibility = Visibility.Visible;
            renderState("AdvancedExpanded");
            win.detailsDrawer.Visibility = Visibility.Collapsed;

            // Dialogs offscreen construction & PositiveInfinity layout
            var dlg = new TacticalDialog("调整模拟器分辨率", "是否将模拟器分辨率调整为 1920×1080？", false, "现在修改", "取消");
            var dlgEl = (FrameworkElement)dlg.Content;
            dlgEl.Measure(new Size(440, double.PositiveInfinity));
            dlgEl.Arrange(new Rect(0, 0, 440, Math.Max(140, dlgEl.DesiredSize.Height)));
            dlgEl.UpdateLayout();

            var picker = new EmulatorPickerDialog(null, new[] {
                new Device { index = 0, name = "MuMu 12 主力", running = true, has_arknights = true },
                new Device { index = 1, name = "小号模拟器", running = false, has_arknights = null }
            }, false, null);
            var pickEl = (FrameworkElement)picker.Content;
            pickEl.Measure(new Size(520, double.PositiveInfinity));
            pickEl.Arrange(new Rect(0, 0, 520, Math.Max(220, pickEl.DesiredSize.Height)));
            pickEl.UpdateLayout();

            var hist = new HistoryWindow(null, "2026-12-05  12:42:00 已完成日常");
            var histEl = (FrameworkElement)hist.Content;
            histEl.Measure(new Size(660, 480));
            histEl.Arrange(new Rect(0, 0, 660, 480));
            histEl.UpdateLayout();

            return 0;
        }

        internal static int ExportReadmeScreenshot(string outputPath)
        {
            var win = new LauncherWindow(false);
            var sampleDays = new[] {
                new DayEntry { day = "2026-11-30", status = "done", finished_at = "12:35", label = "已完成" },
                new DayEntry { day = "2026-12-01", status = "done", finished_at = "12:38", label = "已完成" },
                new DayEntry { day = "2026-12-02", status = "done", finished_at = "12:34", label = "已完成" },
                new DayEntry { day = "2026-12-03", status = "done_partial", finished_at = "12:40", warning = "上次作战及 1-7 尚未解锁或还不能代理指挥，今天跳过了作战", label = "跳过作战" },
                new DayEntry { day = "2026-12-04", status = "done", finished_at = "12:39", label = "已完成" },
                new DayEntry { day = "2026-12-05", status = "done", finished_at = "12:41", label = "已完成" },
                new DayEntry { day = "2026-12-06", status = "done", finished_at = "12:42", label = "今日完成" }
            };
            win.UpdateCheckinStrip(win.managedCheckinGrid, sampleDays);
            win.managedDash.Background = Theme.RhodesBlue;
            win.managedHeroTitle.Text = "今日完成";
            win.managedStampText.Text = "12/06 · 12:42 收尾关机";
            win.managedWarnText.Visibility = Visibility.Collapsed;
            win.managedNextLine1.Text = "下次运行：开机 5 分钟后";
            win.managedNextLine2.Text = "不关机则每日 12:30 兜底";
            win.fightPlan = "last";
            win.useExpiringMedicine = false;
            win.UpdateManagedFightSummary();
            win.ShowOnlyPanel(win.panelManaged);

            var rootEl = (FrameworkElement)win.Content;
            rootEl.Measure(new Size(660, double.PositiveInfinity));
            double h = Math.Ceiling(rootEl.DesiredSize.Height);
            rootEl.Arrange(new Rect(0, 0, 660, h));
            rootEl.UpdateLayout();

            const double dpi = 144.0;
            int pxW = (int)Math.Ceiling(660.0 * dpi / 96.0);
            int pxH = (int)Math.Ceiling(h * dpi / 96.0);
            var bmp = new RenderTargetBitmap(pxW, pxH, dpi, dpi, PixelFormats.Pbgra32);
            bmp.Render(rootEl);

            string fullOut = System.IO.Path.GetFullPath(outputPath);
            string dir = System.IO.Path.GetDirectoryName(fullOut);
            if (!String.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bmp));
            using (var stream = File.Create(fullOut)) encoder.Save(stream);
            return 0;
        }
    }
}
