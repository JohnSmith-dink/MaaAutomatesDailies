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
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace MaaAutomatesDailies
{
    internal sealed class LauncherWindow : Window
    {
        private static readonly string[] StepKeys = { "maa", "mumu", "game", "login", "daily" };
        private static readonly string[] StepNames = { "准备组件", "启动模拟器", "准备游戏", "登录账号", "执行日常" };
        private static readonly string[] StepPhaseTags = {
            "PHASE 01 // MAA CORE",
            "PHASE 02 // EMULATOR",
            "PHASE 03 // GAME CLIENT",
            "PHASE 04 // AUTHENTICATION",
            "PHASE 05 // DAILY OPS"
        };

        private readonly string root = AppDomain.CurrentDomain.BaseDirectory;
        private string AppFolder { get { return System.IO.Path.Combine(root, "app"); } }
        private string Python { get { return System.IO.Path.Combine(root, "runtime", "python.exe"); } }
        private string ConfigPath { get { return System.IO.Path.Combine(AppFolder, "config.local.json"); } }

        private readonly JavaScriptSerializer json = new JavaScriptSerializer();
        private readonly Dictionary<string, StageMessage> messages;
        private readonly List<UIElement> controlsDuringIdle = new List<UIElement>();
        private readonly bool installed;

        // Main layout containers
        private readonly Grid mainGrid;
        private readonly Grid homeHost = new Grid();
        private readonly Grid detailsDrawer = new Grid { Visibility = Visibility.Collapsed };
        private readonly TextBlock historyLinkText = new TextBlock();
        private readonly TextBlock advancedToggleText = new TextBlock();
        private HistoryWindow historyWindow;
        private string historyReport = "";
        private bool readingHistory;

        // State A (Unmanaged)
        private readonly Grid panelUnmanaged = new Grid();
        private readonly ChamferPlate logonCard = new ChamferPlate();
        private readonly ChamferPlate dailyCard = new ChamferPlate();
        private readonly TextBlock logonGlyph = new TextBlock();
        private readonly TextBlock dailyGlyph = new TextBlock();
        private readonly TacticalTimePicker stateATimePicker = new TacticalTimePicker();
        private readonly CheckBox wakeCheckBox;
        private readonly SlabButton startManagedButton;

        // State B (Running)
        private readonly StackPanel panelRunning = new StackPanel();
        private readonly RhombusIndicator[] stepNodes = new RhombusIndicator[5];
        private readonly TextBlock[] stepLabels = new TextBlock[5];
        private readonly Border[] stepSegments = new Border[4];
        private readonly TextBlock telemetryPhaseTag = new TextBlock();
        private readonly TextBlock telemetryDetailText = new TextBlock();
        private readonly TextBlock telemetryPercentText = new TextBlock();
        private readonly TextBlock telemetrySubReadout = new TextBlock();
        private readonly LaserProgressBar laserProgress = new LaserProgressBar();

        // State C (Managed)
        private readonly StackPanel panelManaged = new StackPanel();
        private readonly ChamferPlate managedStatusPlate = new ChamferPlate();
        private readonly TextBlock managedStatusTitle = new TextBlock();
        private readonly Border managedStatusBadge = new Border();
        private readonly TextBlock managedStatusBadgeText = new TextBlock();
        private readonly TextBlock managedStrategyText = new TextBlock();
        private readonly TextBlock managedNoticeText = new TextBlock();
        private readonly Border managedUpgradeBanner = new Border { Visibility = Visibility.Collapsed };
        private readonly Border managedEditorPanel = new Border { Visibility = Visibility.Collapsed };
        private readonly TacticalButton editLogonToggle = new TacticalButton("开机自动（12:30 兜底）", 6);
        private readonly TacticalButton editDailyToggle = new TacticalButton("每天固定时间", 6);
        private readonly TacticalTimePicker editTimePicker = new TacticalTimePicker();
        private readonly CheckBox editWakeCheck;
        private readonly Grid managedCheckin = new Grid();
        private readonly SlabButton managedRunNowButton;
        private readonly TacticalButton changeStrategyButton;

        // State D-1 (In-Window Login Wait)
        private readonly Grid panelLoginWait = new Grid();
        private readonly TextBlock loginWaitStatusText = new TextBlock();
        private readonly SlabButton loginDoneButton;
        private readonly TacticalButton loginCancelButton;

        // State D-2 (Failure Alert Card)
        private readonly StackPanel panelAttention = new StackPanel();
        private readonly TextBlock failureTitleText = new TextBlock();
        private readonly TextBlock failureAdviceText = new TextBlock();
        private readonly SlabButton failurePrimaryButton;
        private readonly TacticalButton failureRetryButton;
        private readonly TacticalButton failureExportButton;
        private readonly TextBlock failureNoticeText = new TextBlock();
        private readonly Grid attentionCheckin = new Grid();

        // Advanced Settings controls
        private readonly TextBox maaBox = Theme.DarkTextBox();
        private readonly TextBox mumuBox = Theme.DarkTextBox();
        private readonly ComboBox devicesBox = new ComboBox();
        private readonly TextBox outputBox = Theme.DarkTextBox(true);

        // Runtime state
        private LauncherStatus latestStatus;
        private string currentStep = "maa";
        private string currentProgressText = "正在初始化 PRTS 执勤终端…";
        private string currentSubReadout = "";
        private int currentProgressPercent = -1;
        private string lastErrorStage;
        private string lastErrorKind;
        private string sessionFailureStage;
        private string sessionFailureKind;
        private string failureActionMode = "retry";
        private bool editingTime;
        private bool editModeIsLogon = true;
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
            Width = 668;
            MinWidth = 620;
            SizeToContent = SizeToContent.Height;
            ResizeMode = ResizeMode.CanMinimize;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;

            mainGrid = TacticalChrome.BuildFrame(
                this,
                "MAD / 方舟日常托管终端",
                "RHODES.AUTO // " + Program.VersionTag,
                true, true, true);
            mainGrid.Margin = new Thickness(20, 14, 20, 14);
            mainGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 0: Header
            mainGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 1: Home host
            mainGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 2: Footer links
            mainGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // 3: Advanced drawer

            // Controls created before Build methods
            wakeCheckBox = Theme.DarkCheckBox("允许休眠/睡眠时唤醒电脑执行");
            editWakeCheck = Theme.DarkCheckBox("允许唤醒电脑");
            startManagedButton = new SlabButton("开始托管", "AUTO-DEPLOY", Theme.PrtsCyan);
            managedRunNowButton = new SlabButton("立即行动", "RUN NOW", Theme.PrtsCyan) { MinWidth = 148 };
            changeStrategyButton = new TacticalButton("修改策略", 7);
            loginDoneButton = new SlabButton("我已经到首页了", "PROBE HOME", Theme.PrtsCyan) { MinWidth = 166 };
            loginCancelButton = new TacticalButton("取消", 7);
            failurePrimaryButton = new SlabButton("重试", "EXECUTE", Theme.AlertRed) { MinWidth = 148 };
            failureRetryButton = new TacticalButton("重试", 7);
            failureExportButton = new TacticalButton("导出诊断包到桌面", 7);

            // Build sections
            Grid header = BuildHeader();
            Grid.SetRow(header, 0);
            mainGrid.Children.Add(header);

            BuildStateA();
            BuildStateB();
            BuildStateC();
            BuildStateD1Login();
            BuildStateD2Failure();

            homeHost.Margin = new Thickness(0, 12, 0, 10);
            homeHost.Children.Add(panelUnmanaged);
            homeHost.Children.Add(panelRunning);
            homeHost.Children.Add(panelManaged);
            homeHost.Children.Add(panelLoginWait);
            homeHost.Children.Add(panelAttention);
            Grid.SetRow(homeHost, 1);
            mainGrid.Children.Add(homeHost);

            Grid linksRow = BuildLinksRow();
            Grid.SetRow(linksRow, 2);
            mainGrid.Children.Add(linksRow);

            BuildAdvancedDrawer();
            Grid.SetRow(detailsDrawer, 3);
            mainGrid.Children.Add(detailsDrawer);

            Loaded += OnLoaded;
            Closing += OnWindowClosing;
            Closed += OnWindowClosed;
        }

        private Grid BuildHeader()
        {
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var left = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            left.Children.Add(new Image {
                Source = Theme.AppWindowIcon,
                Width = 40, Height = 40,
                Margin = new Thickness(0, 0, 12, 0),
                VerticalAlignment = VerticalAlignment.Center
            });

            var titleStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var topLine = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            topLine.Children.Add(new TextBlock {
                Text = Program.ProductDisplayName,
                Foreground = Theme.TextPrimary,
                FontFamily = Theme.UiFont,
                FontSize = 18.5,
                FontWeight = FontWeights.Bold,
                VerticalAlignment = VerticalAlignment.Center
            });
            topLine.Children.Add(new Border {
                Background = Theme.OriginiumYellow,
                Padding = new Thickness(5, 1, 5, 1),
                Margin = new Thickness(8, 2, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock {
                    Text = "CN-OFFICIAL",
                    Foreground = Theme.TextDark,
                    FontFamily = Theme.MonoFont,
                    FontSize = 9.5,
                    FontWeight = FontWeights.Bold
                }
            });
            titleStack.Children.Add(topLine);
            titleStack.Children.Add(new TextBlock {
                Text = "自动更新 · 自动清日常 · 跑完自动关模拟器",
                Foreground = Theme.TextSecondary,
                FontFamily = Theme.UiFont,
                FontSize = 11.5,
                Margin = new Thickness(0, 3, 0, 0)
            });
            left.Children.Add(titleStack);
            Grid.SetColumn(left, 0);
            grid.Children.Add(left);

            // Right security badge plate
            var secPlate = new Border {
                Background = Theme.ModulePlate,
                BorderBrush = Theme.ModuleBorder,
                BorderThickness = new Thickness(1),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(12, 0, 0, 0)
            };
            var secInner = new Grid();
            secInner.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3) });
            secInner.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var bar = new Border { Background = Theme.PrtsCyan };
            Grid.SetColumn(bar, 0);
            secInner.Children.Add(bar);
            var secText = new TextBlock {
                Text = "◆ 本地运行 · 账号绝不出本机",
                Foreground = Theme.TextSecondary,
                FontFamily = Theme.UiFont,
                FontSize = 11,
                Margin = new Thickness(9, 6, 10, 6),
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(secText, 1);
            secInner.Children.Add(secText);
            secPlate.Child = secInner;
            Grid.SetColumn(secPlate, 1);
            grid.Children.Add(secPlate);

            return grid;
        }

        private void BuildStateA()
        {
            panelUnmanaged.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(65, GridUnitType.Star) });
            panelUnmanaged.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
            panelUnmanaged.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(35, GridUnitType.Star) });

            // Left: Strategy cards
            var leftStack = new StackPanel();
            var secHeader = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            secHeader.Children.Add(new TextBlock {
                Text = "▍选择自动执勤策略",
                Foreground = Theme.TextPrimary,
                FontFamily = Theme.UiFont,
                FontSize = 12.5,
                FontWeight = FontWeights.Bold,
                HorizontalAlignment = HorizontalAlignment.Left
            });
            secHeader.Children.Add(new TextBlock {
                Text = "+ SCHEDULE PROTOCOL",
                Foreground = Theme.TextDim,
                FontFamily = Theme.MonoFont,
                FontSize = 10,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center
            });
            leftStack.Children.Add(secHeader);

            // Card 1: Logon mode
            logonCard.Chamfer = ChamferCorner.TopRight;
            logonCard.ChamferSize = 11;
            logonCard.Cursor = Cursors.Hand;
            logonCard.Margin = new Thickness(0, 0, 0, 8);
            var c1Body = new StackPanel { Margin = new Thickness(14, 10, 14, 10) };
            var c1Top = new Grid();
            var c1Left = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            logonGlyph.Text = "◆ ";
            logonGlyph.FontSize = 13;
            logonGlyph.Foreground = Theme.PrtsCyan;
            c1Left.Children.Add(logonGlyph);
            c1Left.Children.Add(new TextBlock {
                Text = "开机后自动运行",
                Foreground = Theme.TextPrimary,
                FontFamily = Theme.UiFont,
                FontSize = 13,
                FontWeight = FontWeights.Bold,
                VerticalAlignment = VerticalAlignment.Center
            });
            c1Left.Children.Add(new Border {
                Background = Theme.PrtsCyan,
                Padding = new Thickness(5, 1, 5, 1),
                Margin = new Thickness(7, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock {
                    Text = "推荐",
                    Foreground = Theme.TextDark,
                    FontFamily = Theme.UiFont,
                    FontSize = 10,
                    FontWeight = FontWeights.Bold
                }
            });
            c1Top.Children.Add(c1Left);
            c1Top.Children.Add(new TextBlock {
                Text = "LOGON +5M",
                Foreground = Theme.TextMuted,
                FontFamily = Theme.MonoFont,
                FontSize = 10,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center
            });
            c1Body.Children.Add(c1Top);
            c1Body.Children.Add(new TextBlock {
                Text = "电脑开机 5 分钟后自动清日常；长期不关机则每日 12:30 兜底",
                Foreground = Theme.TextSecondary,
                FontFamily = Theme.UiFont,
                FontSize = 11.5,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 5, 0, 0)
            });
            logonCard.Content = c1Body;
            logonCard.MouseLeftButtonUp += delegate {
                if (!IsIdleControlsEnabled()) return;
                scheduleMode = "logon";
                wakeToRun = false;
                wakeCheckBox.IsChecked = false;
                SyncStateAStrategyCards();
            };
            controlsDuringIdle.Add(logonCard);
            leftStack.Children.Add(logonCard);

            // Card 2: Daily fixed time
            dailyCard.Chamfer = ChamferCorner.TopRight;
            dailyCard.ChamferSize = 11;
            dailyCard.Cursor = Cursors.Hand;
            var c2Body = new StackPanel { Margin = new Thickness(14, 10, 14, 10) };
            var c2Top = new Grid();
            var c2Left = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            dailyGlyph.Text = "◇ ";
            dailyGlyph.FontSize = 13;
            dailyGlyph.Foreground = Theme.TextDim;
            c2Left.Children.Add(dailyGlyph);
            c2Left.Children.Add(new TextBlock {
                Text = "每天固定时间",
                Foreground = Theme.TextPrimary,
                FontFamily = Theme.UiFont,
                FontSize = 13,
                FontWeight = FontWeights.Bold,
                VerticalAlignment = VerticalAlignment.Center
            });
            c2Top.Children.Add(c2Left);
            stateATimePicker.HorizontalAlignment = HorizontalAlignment.Right;
            stateATimePicker.TimeChanged += delegate {
                scheduleMode = "daily";
                SyncStateAStrategyCards();
            };
            c2Top.Children.Add(stateATimePicker);
            c2Body.Children.Add(c2Top);
            wakeCheckBox.Margin = new Thickness(0, 8, 0, 0);
            wakeCheckBox.Visibility = Visibility.Collapsed;
            wakeCheckBox.Checked += delegate { wakeToRun = true; };
            wakeCheckBox.Unchecked += delegate { wakeToRun = false; };
            controlsDuringIdle.Add(wakeCheckBox);
            c2Body.Children.Add(wakeCheckBox);
            dailyCard.Content = c2Body;
            dailyCard.MouseLeftButtonUp += delegate {
                if (!IsIdleControlsEnabled()) return;
                scheduleMode = "daily";
                SyncStateAStrategyCards();
            };
            controlsDuringIdle.Add(dailyCard);
            leftStack.Children.Add(dailyCard);

            Grid.SetColumn(leftStack, 0);
            panelUnmanaged.Children.Add(leftStack);

            // Right: Ready module plate + big SlabButton
            var rightPlate = new ChamferPlate {
                Chamfer = ChamferCorner.TopRight,
                ChamferSize = 12,
                PlateBackground = Theme.ModulePlate,
                PlateBorderBrush = Theme.ModuleBorder,
                VerticalAlignment = VerticalAlignment.Stretch
            };
            var rightGrid = new Grid { Margin = new Thickness(14, 12, 14, 12) };
            rightGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            rightGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            rightGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var readyTag = new TextBlock {
                Text = "PRTS // READY",
                Foreground = Theme.PrtsCyan,
                FontFamily = Theme.MonoFont,
                FontSize = 10.5,
                FontWeight = FontWeights.Bold
            };
            Grid.SetRow(readyTag, 0);
            rightGrid.Children.Add(readyTag);

            var readyDesc = new TextBlock {
                Text = "首次启动会自动配置组件与游戏，全程约 30–60 分钟。",
                Foreground = Theme.TextSecondary,
                FontFamily = Theme.UiFont,
                FontSize = 11.5,
                LineHeight = 18,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 8, 0, 14),
                VerticalAlignment = VerticalAlignment.Top
            };
            Grid.SetRow(readyDesc, 1);
            rightGrid.Children.Add(readyDesc);

            startManagedButton.Click += async delegate { await Execute("正在准备托管", EnableManaged, true); };
            controlsDuringIdle.Add(startManagedButton);
            Grid.SetRow(startManagedButton, 2);
            rightGrid.Children.Add(startManagedButton);

            rightPlate.Content = rightGrid;
            Grid.SetColumn(rightPlate, 2);
            panelUnmanaged.Children.Add(rightPlate);

            SyncStateAStrategyCards();
        }

        private void SyncStateAStrategyCards()
        {
            bool isLogon = String.Equals(scheduleMode, "logon", StringComparison.OrdinalIgnoreCase);
            logonCard.PlateBackground = isLogon ? Theme.SelectedPlate : Theme.ModulePlate;
            logonCard.PlateBorderBrush = isLogon ? Theme.PrtsCyan : Theme.ModuleBorder;
            logonCard.LeftAccentBrush = isLogon ? Theme.PrtsCyan : Brushes.Transparent;
            logonCard.LeftAccentWidth = isLogon ? 4 : 0;
            logonGlyph.Text = isLogon ? "◆ " : "◇ ";
            logonGlyph.Foreground = isLogon ? Theme.PrtsCyan : Theme.TextDim;
            logonCard.InvalidateVisual();

            dailyCard.PlateBackground = !isLogon ? Theme.SelectedPlate : Theme.ModulePlate;
            dailyCard.PlateBorderBrush = !isLogon ? Theme.PrtsCyan : Theme.ModuleBorder;
            dailyCard.LeftAccentBrush = !isLogon ? Theme.PrtsCyan : Brushes.Transparent;
            dailyCard.LeftAccentWidth = !isLogon ? 4 : 0;
            dailyGlyph.Text = !isLogon ? "◆ " : "◇ ";
            dailyGlyph.Foreground = !isLogon ? Theme.PrtsCyan : Theme.TextDim;
            stateATimePicker.IsEnabled = !isLogon;
            stateATimePicker.Opacity = !isLogon ? 1.0 : 0.65;
            wakeCheckBox.Visibility = !isLogon ? Visibility.Visible : Visibility.Collapsed;
            dailyCard.InvalidateVisual();
        }

        private void BuildStateB()
        {
            var plate = new ChamferPlate {
                Chamfer = ChamferCorner.TopRight,
                ChamferSize = 12,
                PlateBackground = Theme.ModulePlate,
                PlateBorderBrush = Theme.ModuleBorder
            };
            var stack = new StackPanel { Margin = new Thickness(16, 14, 16, 16) };

            // 5-node Originium rhombus roadmap
            var roadmap = new Grid { Margin = new Thickness(0, 0, 0, 14) };
            for (int i = 0; i < 5; i++)
                roadmap.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            roadmap.RowDefinitions.Add(new RowDefinition { Height = new GridLength(24) });
            roadmap.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            // Rail segments between centers of columns i and i+1
            var railGrid = new Grid { VerticalAlignment = VerticalAlignment.Center };
            for (int i = 0; i < 10; i++)
                railGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            for (int i = 0; i < 4; i++)
            {
                stepSegments[i] = new Border { Height = 2, Background = Theme.ModuleBorder, VerticalAlignment = VerticalAlignment.Center };
                Grid.SetColumn(stepSegments[i], i * 2 + 1);
                Grid.SetColumnSpan(stepSegments[i], 2);
                railGrid.Children.Add(stepSegments[i]);
            }
            Grid.SetRow(railGrid, 0);
            Grid.SetColumnSpan(railGrid, 5);
            roadmap.Children.Add(railGrid);

            for (int i = 0; i < 5; i++)
            {
                stepNodes[i] = new RhombusIndicator(10) { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                Grid.SetRow(stepNodes[i], 0);
                Grid.SetColumn(stepNodes[i], i);
                roadmap.Children.Add(stepNodes[i]);

                stepLabels[i] = new TextBlock {
                    Text = StepNames[i],
                    Foreground = Theme.TextMuted,
                    FontFamily = Theme.UiFont,
                    FontSize = 11.5,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Margin = new Thickness(0, 4, 0, 0)
                };
                Grid.SetRow(stepLabels[i], 1);
                Grid.SetColumn(stepLabels[i], i);
                roadmap.Children.Add(stepLabels[i]);
            }
            stack.Children.Add(roadmap);

            // Middle inset telemetry box (#121316, left 3px #FFD400 vertical bar)
            var telemetry = new Border {
                Background = Theme.InsetBox,
                BorderBrush = Theme.InsetBorder,
                BorderThickness = new Thickness(1),
                Margin = new Thickness(0, 0, 0, 12)
            };
            var telOuter = new Grid();
            telOuter.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3) });
            telOuter.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var telBar = new Border { Background = Theme.OriginiumYellow };
            Grid.SetColumn(telBar, 0);
            telOuter.Children.Add(telBar);

            var telBody = new Grid { Margin = new Thickness(14, 10, 14, 10) };
            telBody.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            telBody.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var telLeft = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            telemetryPhaseTag.Text = StepPhaseTags[0];
            telemetryPhaseTag.Foreground = Theme.OriginiumYellow;
            telemetryPhaseTag.FontFamily = Theme.MonoFont;
            telemetryPhaseTag.FontSize = 10;
            telemetryPhaseTag.FontWeight = FontWeights.Bold;
            telemetryDetailText.Text = currentProgressText;
            telemetryDetailText.Foreground = Theme.TextPrimary;
            telemetryDetailText.FontFamily = Theme.UiFont;
            telemetryDetailText.FontSize = 13.5;
            telemetryDetailText.FontWeight = FontWeights.Bold;
            telemetryDetailText.TextTrimming = TextTrimming.CharacterEllipsis;
            telemetryDetailText.Margin = new Thickness(0, 4, 0, 0);
            telLeft.Children.Add(telemetryPhaseTag);
            telLeft.Children.Add(telemetryDetailText);
            Grid.SetColumn(telLeft, 0);
            telBody.Children.Add(telLeft);

            var telRight = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(12, 0, 0, 0) };
            telemetryPercentText.Text = "ACTIVE";
            telemetryPercentText.Foreground = Theme.PrtsCyan;
            telemetryPercentText.FontFamily = Theme.MonoFont;
            telemetryPercentText.FontSize = 24;
            telemetryPercentText.FontWeight = FontWeights.Bold;
            telemetryPercentText.HorizontalAlignment = HorizontalAlignment.Right;
            telemetrySubReadout.Text = "";
            telemetrySubReadout.Foreground = Theme.TextMuted;
            telemetrySubReadout.FontFamily = Theme.MonoFont;
            telemetrySubReadout.FontSize = 10.5;
            telemetrySubReadout.HorizontalAlignment = HorizontalAlignment.Right;
            telRight.Children.Add(telemetryPercentText);
            telRight.Children.Add(telemetrySubReadout);
            Grid.SetColumn(telRight, 1);
            telBody.Children.Add(telRight);

            Grid.SetColumn(telBody, 1);
            telOuter.Children.Add(telBody);
            telemetry.Child = telOuter;
            stack.Children.Add(telemetry);

            // Bottom laser progress bar
            stack.Children.Add(laserProgress);

            plate.Content = stack;
            panelRunning.Children.Add(plate);
        }

        private void BuildStateC()
        {
            // Top status bar
            managedStatusPlate.Chamfer = ChamferCorner.TopRight;
            managedStatusPlate.ChamferSize = 12;
            managedStatusPlate.PlateBackground = Theme.ModulePlate;
            managedStatusPlate.PlateBorderBrush = Theme.ModuleBorder;
            managedStatusPlate.LeftAccentBrush = Theme.PrtsCyan;
            managedStatusPlate.LeftAccentWidth = 4;

            var topGrid = new Grid { Margin = new Thickness(16, 12, 14, 12) };
            topGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            topGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var leftInfo = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var statusRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            managedStatusTitle.Foreground = Theme.TextPrimary;
            managedStatusTitle.FontFamily = Theme.UiFont;
            managedStatusTitle.FontSize = 15.5;
            managedStatusTitle.FontWeight = FontWeights.Bold;
            managedStatusTitle.VerticalAlignment = VerticalAlignment.Center;
            statusRow.Children.Add(managedStatusTitle);

            managedStatusBadge.Background = Theme.PrtsCyanSoft;
            managedStatusBadge.BorderBrush = Theme.PrtsCyan;
            managedStatusBadge.BorderThickness = new Thickness(1);
            managedStatusBadge.Padding = new Thickness(6, 1, 6, 1);
            managedStatusBadge.Margin = new Thickness(8, 0, 0, 0);
            managedStatusBadge.VerticalAlignment = VerticalAlignment.Center;
            managedStatusBadgeText.Foreground = Theme.PrtsCyan;
            managedStatusBadgeText.FontFamily = Theme.MonoFont;
            managedStatusBadgeText.FontSize = 10;
            managedStatusBadgeText.FontWeight = FontWeights.Bold;
            managedStatusBadge.Child = managedStatusBadgeText;
            statusRow.Children.Add(managedStatusBadge);
            leftInfo.Children.Add(statusRow);

            managedStrategyText.Foreground = Theme.TextSecondary;
            managedStrategyText.FontFamily = Theme.UiFont;
            managedStrategyText.FontSize = 11.5;
            managedStrategyText.Margin = new Thickness(0, 4, 0, 0);
            leftInfo.Children.Add(managedStrategyText);

            managedNoticeText.Foreground = Theme.PrtsCyan;
            managedNoticeText.FontFamily = Theme.UiFont;
            managedNoticeText.FontSize = 11.5;
            managedNoticeText.Margin = new Thickness(0, 3, 0, 0);
            managedNoticeText.Visibility = Visibility.Collapsed;
            leftInfo.Children.Add(managedNoticeText);

            Grid.SetColumn(leftInfo, 0);
            topGrid.Children.Add(leftInfo);

            var rightBtns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
            changeStrategyButton.Margin = new Thickness(0, 0, 10, 0);
            changeStrategyButton.VerticalAlignment = VerticalAlignment.Center;
            changeStrategyButton.Click += delegate { ToggleInlineStrategyEditor(); };
            controlsDuringIdle.Add(changeStrategyButton);
            rightBtns.Children.Add(changeStrategyButton);

            managedRunNowButton.Click += async delegate { await Execute("正在运行日常", () => RunDailyNow(), true); };
            controlsDuringIdle.Add(managedRunNowButton);
            rightBtns.Children.Add(managedRunNowButton);
            Grid.SetColumn(rightBtns, 1);
            topGrid.Children.Add(rightBtns);

            managedStatusPlate.Content = topGrid;
            panelManaged.Children.Add(managedStatusPlate);

            // One-time legacy upgrade prompt banner
            managedUpgradeBanner.Background = Theme.SelectedPlate;
            managedUpgradeBanner.BorderBrush = Theme.PrtsCyan;
            managedUpgradeBanner.BorderThickness = new Thickness(1);
            managedUpgradeBanner.Padding = new Thickness(12, 7, 12, 7);
            managedUpgradeBanner.Margin = new Thickness(0, 8, 0, 0);
            var upgGrid = new Grid();
            upgGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            upgGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            upgGrid.Children.Add(new TextBlock {
                Text = "◆ 新版本支持「开机后自动运行（每日 12:30 兜底）」，要切换吗？",
                Foreground = Theme.TextPrimary,
                FontFamily = Theme.UiFont,
                FontSize = 11.5,
                VerticalAlignment = VerticalAlignment.Center
            });
            var upgBtns = new StackPanel { Orientation = Orientation.Horizontal };
            var switchNow = new TacticalButton("立即切换", 5) { Margin = new Thickness(0, 0, 8, 0) };
            switchNow.Click += async delegate {
                scheduleMode = "logon";
                wakeToRun = false;
                logonPromptDismissed = true;
                legacyFixedTimeConfig = false;
                managedUpgradeBanner.Visibility = Visibility.Collapsed;
                bool ok = await Execute("正在切换为开机后自动运行", () => Schedule(), false);
                if (ok)
                {
                    ShowManagedNotice("已生效：开机后自动运行（每日 12:30 兜底）。", Theme.PrtsCyan);
                    await RefreshHistory();
                }
            };
            var dismissBtn = new TacticalButton("暂不", 5);
            dismissBtn.Click += delegate {
                logonPromptDismissed = true;
                legacyFixedTimeConfig = false;
                managedUpgradeBanner.Visibility = Visibility.Collapsed;
                try { SaveConfig(); } catch (Exception) { }
            };
            controlsDuringIdle.Add(switchNow);
            controlsDuringIdle.Add(dismissBtn);
            upgBtns.Children.Add(switchNow);
            upgBtns.Children.Add(dismissBtn);
            Grid.SetColumn(upgBtns, 1);
            upgGrid.Children.Add(upgBtns);
            managedUpgradeBanner.Child = upgGrid;
            panelManaged.Children.Add(managedUpgradeBanner);

            // Inline dark strategy editor
            managedEditorPanel.Background = Theme.InsetBox;
            managedEditorPanel.BorderBrush = Theme.PrtsCyan;
            managedEditorPanel.BorderThickness = new Thickness(1);
            managedEditorPanel.Padding = new Thickness(12, 10, 12, 10);
            managedEditorPanel.Margin = new Thickness(0, 8, 0, 0);
            var edStack = new StackPanel();
            var edRow1 = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            editLogonToggle.Margin = new Thickness(0, 0, 8, 0);
            editDailyToggle.Margin = new Thickness(0, 0, 10, 0);
            editLogonToggle.Click += delegate { editModeIsLogon = true; SyncInlineEditorControls(); };
            editDailyToggle.Click += delegate { editModeIsLogon = false; SyncInlineEditorControls(); };
            editWakeCheck.Margin = new Thickness(10, 0, 0, 0);
            edRow1.Children.Add(editLogonToggle);
            edRow1.Children.Add(editDailyToggle);
            edRow1.Children.Add(editTimePicker);
            edRow1.Children.Add(editWakeCheck);
            edStack.Children.Add(edRow1);

            var edRow2 = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 10, 0, 0) };
            var cancelEdit = new TacticalButton("取消", 6) { Margin = new Thickness(0, 0, 8, 0) };
            cancelEdit.Click += delegate { editingTime = false; managedEditorPanel.Visibility = Visibility.Collapsed; };
            var saveEdit = new SlabButton("确定并生效", "APPLY", Theme.PrtsCyan) { MinWidth = 132 };
            saveEdit.Click += async delegate {
                scheduleMode = editModeIsLogon ? "logon" : "daily";
                stateATimePicker.TimeString = editTimePicker.TimeString;
                wakeToRun = !editModeIsLogon && (editWakeCheck.IsChecked == true);
                wakeCheckBox.IsChecked = wakeToRun;
                logonPromptDismissed = true;
                legacyFixedTimeConfig = false;
                editingTime = false;
                managedEditorPanel.Visibility = Visibility.Collapsed;
                SyncStateAStrategyCards();
                bool ok = await Execute("正在保存运行方式", () => Schedule(), false);
                if (ok)
                {
                    ShowManagedNotice(
                        scheduleMode == "logon"
                            ? "已生效：开机后自动运行（每日 12:30 兜底）。"
                            : "已生效：每天 " + SelectedDailyTime() + " 自动运行" + (wakeToRun ? "（允许唤醒电脑）。" : "。"),
                        Theme.PrtsCyan);
                    await RefreshHistory();
                }
            };
            edRow2.Children.Add(cancelEdit);
            edRow2.Children.Add(saveEdit);
            edStack.Children.Add(edRow2);
            managedEditorPanel.Child = edStack;
            panelManaged.Children.Add(managedEditorPanel);

            // 7-day tactical check-in matrix
            var matrixHeader = new Grid { Margin = new Thickness(0, 12, 0, 6) };
            matrixHeader.Children.Add(new TextBlock {
                Text = "▍近七日执勤矩阵",
                Foreground = Theme.TextSecondary,
                FontFamily = Theme.UiFont,
                FontSize = 11.5,
                FontWeight = FontWeights.Bold,
                HorizontalAlignment = HorizontalAlignment.Left
            });
            matrixHeader.Children.Add(new TextBlock {
                Text = "7-DAY CHECK-IN // CLICK FOR LOG",
                Foreground = Theme.TextDim,
                FontFamily = Theme.MonoFont,
                FontSize = 9.5,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center
            });
            panelManaged.Children.Add(matrixHeader);

            SetupCheckinMatrix(managedCheckin);
            panelManaged.Children.Add(managedCheckin);
        }

        private void ToggleInlineStrategyEditor()
        {
            editingTime = !editingTime;
            if (editingTime)
            {
                editModeIsLogon = String.Equals(scheduleMode, "logon", StringComparison.OrdinalIgnoreCase);
                editTimePicker.TimeString = SelectedDailyTime();
                editWakeCheck.IsChecked = !editModeIsLogon && wakeToRun;
                SyncInlineEditorControls();
            }
            managedEditorPanel.Visibility = editingTime ? Visibility.Visible : Visibility.Collapsed;
        }

        private void SyncInlineEditorControls()
        {
            editLogonToggle.Opacity = editModeIsLogon ? 1.0 : 0.55;
            editDailyToggle.Opacity = !editModeIsLogon ? 1.0 : 0.55;
            editTimePicker.Visibility = !editModeIsLogon ? Visibility.Visible : Visibility.Collapsed;
            editWakeCheck.Visibility = !editModeIsLogon ? Visibility.Visible : Visibility.Collapsed;
            if (editModeIsLogon) editWakeCheck.IsChecked = false;
        }

        private void ShowManagedNotice(string text, Brush color)
        {
            managedNoticeText.Text = text ?? "";
            managedNoticeText.Foreground = color ?? Theme.PrtsCyan;
            managedNoticeText.Visibility = String.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
        }

        private void BuildStateD1Login()
        {
            panelLoginWait.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(42, GridUnitType.Star) });
            panelLoginWait.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
            panelLoginWait.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(58, GridUnitType.Star) });

            var blueprint = new ArknightsHomeBlueprint();
            Grid.SetColumn(blueprint, 0);
            panelLoginWait.Children.Add(blueprint);

            var rightPlate = new ChamferPlate {
                Chamfer = ChamferCorner.TopRight,
                ChamferSize = 12,
                PlateBackground = Theme.ModulePlate,
                PlateBorderBrush = Theme.ModuleBorder,
                LeftAccentBrush = Theme.OriginiumYellow,
                LeftAccentWidth = 4
            };
            var stack = new StackPanel { Margin = new Thickness(16, 12, 14, 12) };
            stack.Children.Add(new TextBlock {
                Text = "/// AUTHENTICATION REQUIRED",
                Foreground = Theme.OriginiumYellow,
                FontFamily = Theme.MonoFont,
                FontSize = 10,
                FontWeight = FontWeights.Bold
            });
            stack.Children.Add(new TextBlock {
                Text = "请在模拟器中登录明日方舟",
                Foreground = Theme.TextPrimary,
                FontFamily = Theme.UiFont,
                FontSize = 15,
                FontWeight = FontWeights.Bold,
                Margin = new Thickness(0, 4, 0, 8)
            });

            string[] steps = {
                "01  完成账号登录或安全验证",
                "02  关掉签到与公告弹窗",
                "03  停在左侧所示能看到「终端」的首页，程序将自动接管"
            };
            foreach (string s in steps)
            {
                stack.Children.Add(new TextBlock {
                    Text = s,
                    Foreground = Theme.TextSecondary,
                    FontFamily = Theme.UiFont,
                    FontSize = 11.5,
                    Margin = new Thickness(0, 0, 0, 3),
                    TextWrapping = TextWrapping.Wrap
                });
            }

            // Blinking cyan diamond + live probe status
            var probeRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 10) };
            var blink = new RhombusIndicator(7) { Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center };
            blink.SetState(RhombusState.Active);
            probeRow.Children.Add(blink);
            loginWaitStatusText.Text = "正在打开模拟器和游戏…";
            loginWaitStatusText.Foreground = Theme.PrtsCyan;
            loginWaitStatusText.FontFamily = Theme.UiFont;
            loginWaitStatusText.FontSize = 11.5;
            loginWaitStatusText.TextWrapping = TextWrapping.Wrap;
            loginWaitStatusText.VerticalAlignment = VerticalAlignment.Center;
            probeRow.Children.Add(loginWaitStatusText);
            stack.Children.Add(probeRow);

            var btnRow = new StackPanel { Orientation = Orientation.Horizontal };
            loginDoneButton.Margin = new Thickness(0, 0, 10, 0);
            loginDoneButton.Click += delegate { TriggerLoginProbe("probe"); };
            loginCancelButton.VerticalAlignment = VerticalAlignment.Center;
            loginCancelButton.Click += delegate { TriggerLoginProbe("cancel"); };
            btnRow.Children.Add(loginDoneButton);
            btnRow.Children.Add(loginCancelButton);
            stack.Children.Add(btnRow);

            rightPlate.Content = stack;
            Grid.SetColumn(rightPlate, 2);
            panelLoginWait.Children.Add(rightPlate);
        }

        private void BuildStateD2Failure()
        {
            var alertCard = new ChamferPlate {
                Chamfer = ChamferCorner.TopRight,
                ChamferSize = 12,
                PlateBackground = Theme.AlertPlate,
                PlateBorderBrush = Theme.AlertBorder,
                TopHazardStripe = true
            };
            var cardBody = new StackPanel { Margin = new Thickness(16, 16, 16, 14) };

            var headGrid = new Grid { Margin = new Thickness(0, 0, 0, 12) };
            headGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            headGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var alertBadge = new Border {
                Background = Theme.AlertRed,
                Padding = new Thickness(8, 3, 8, 3),
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 2, 12, 0),
                Child = new TextBlock {
                    Text = "ALERT",
                    Foreground = Theme.TextDark,
                    FontFamily = Theme.MonoFont,
                    FontSize = 11,
                    FontWeight = FontWeights.Black
                }
            };
            Grid.SetColumn(alertBadge, 0);
            headGrid.Children.Add(alertBadge);

            var textCol = new StackPanel();
            failureTitleText.Foreground = Theme.AlertTitle;
            failureTitleText.FontFamily = Theme.UiFont;
            failureTitleText.FontSize = 15;
            failureTitleText.FontWeight = FontWeights.Bold;
            failureTitleText.TextWrapping = TextWrapping.Wrap;
            failureAdviceText.Foreground = Theme.AlertBody;
            failureAdviceText.FontFamily = Theme.UiFont;
            failureAdviceText.FontSize = 12.5;
            failureAdviceText.LineHeight = 19;
            failureAdviceText.TextWrapping = TextWrapping.Wrap;
            failureAdviceText.Margin = new Thickness(0, 4, 0, 0);
            textCol.Children.Add(failureTitleText);
            textCol.Children.Add(failureAdviceText);
            Grid.SetColumn(textCol, 1);
            headGrid.Children.Add(textCol);
            cardBody.Children.Add(headGrid);

            var btnGrid = new Grid();
            btnGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            btnGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var leftBtns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            failurePrimaryButton.Margin = new Thickness(0, 0, 10, 0);
            failurePrimaryButton.Click += async delegate { await OnFailurePrimaryClick(); };
            controlsDuringIdle.Add(failurePrimaryButton);
            leftBtns.Children.Add(failurePrimaryButton);

            failureRetryButton.VerticalAlignment = VerticalAlignment.Center;
            failureRetryButton.Click += async delegate {
                sessionFailureStage = null;
                sessionFailureKind = null;
                bool isManaged = File.Exists(ConfigPath) && latestStatus != null && latestStatus.schedule_enabled;
                if (isManaged)
                    await Execute("正在运行日常", () => RunDailyNow(), true);
                else
                    await Execute("正在准备托管", EnableManaged, true);
            };
            controlsDuringIdle.Add(failureRetryButton);
            leftBtns.Children.Add(failureRetryButton);
            Grid.SetColumn(leftBtns, 0);
            btnGrid.Children.Add(leftBtns);

            failureExportButton.VerticalAlignment = VerticalAlignment.Center;
            failureExportButton.Click += async delegate { await ExportDiagnostics(); };
            controlsDuringIdle.Add(failureExportButton);
            Grid.SetColumn(failureExportButton, 1);
            btnGrid.Children.Add(failureExportButton);
            cardBody.Children.Add(btnGrid);

            failureNoticeText.Foreground = Theme.PrtsCyan;
            failureNoticeText.FontFamily = Theme.UiFont;
            failureNoticeText.FontSize = 11.5;
            failureNoticeText.Margin = new Thickness(0, 8, 0, 0);
            failureNoticeText.Visibility = Visibility.Collapsed;
            cardBody.Children.Add(failureNoticeText);

            alertCard.Content = cardBody;
            panelAttention.Children.Add(alertCard);

            attentionCheckin.Margin = new Thickness(0, 10, 0, 0);
            SetupCheckinMatrix(attentionCheckin);
            panelAttention.Children.Add(attentionCheckin);
        }

        private Grid BuildLinksRow()
        {
            var row = new Grid { Margin = new Thickness(0, 2, 0, 4) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            historyLinkText.Text = "近七天执勤记录";
            historyLinkText.Foreground = Theme.TextSecondary;
            historyLinkText.FontFamily = Theme.UiFont;
            historyLinkText.FontSize = 11.5;
            historyLinkText.TextTrimming = TextTrimming.CharacterEllipsis;
            historyLinkText.Cursor = Cursors.Hand;
            historyLinkText.MouseEnter += delegate { historyLinkText.Foreground = Theme.PrtsCyan; };
            historyLinkText.MouseLeave += delegate { historyLinkText.Foreground = Theme.TextSecondary; };
            historyLinkText.MouseLeftButtonUp += delegate { ShowHistory(); };
            Grid.SetColumn(historyLinkText, 0);
            row.Children.Add(historyLinkText);

            advancedToggleText.Text = "高级设置与运行日志 ▾";
            advancedToggleText.Foreground = Theme.PrtsCyan;
            advancedToggleText.FontFamily = Theme.UiFont;
            advancedToggleText.FontSize = 11.5;
            advancedToggleText.Cursor = Cursors.Hand;
            advancedToggleText.Margin = new Thickness(12, 0, 0, 0);
            advancedToggleText.MouseEnter += delegate { advancedToggleText.Foreground = Brushes.White; };
            advancedToggleText.MouseLeave += delegate { advancedToggleText.Foreground = Theme.PrtsCyan; };
            advancedToggleText.MouseLeftButtonUp += async delegate {
                SetAdvanced(!advanced);
                if (advanced && !busy && !detectionStarted)
                    await Execute("正在检测软件与模拟器", () => Detect(false), false);
            };
            Grid.SetColumn(advancedToggleText, 1);
            row.Children.Add(advancedToggleText);

            return row;
        }

        private void BuildAdvancedDrawer()
        {
            detailsDrawer.Margin = new Thickness(0, 8, 0, 0);
            detailsDrawer.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // paths + device
            detailsDrawer.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // action buttons
            detailsDrawer.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // log box

            var formPlate = new Border {
                Background = Theme.ModulePlate,
                BorderBrush = Theme.ModuleBorder,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(12, 10, 12, 10),
                Margin = new Thickness(0, 0, 0, 8)
            };
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(76) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(86) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(116) });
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
            devicesBox.Background = Theme.InsetBox;
            devicesBox.Foreground = Theme.TextPrimary;
            devicesBox.BorderBrush = Theme.ModuleBorder;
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

            var detectBtn = new TacticalButton("自动检测", 5) { Margin = new Thickness(0, 6, 6, 0) };
            detectBtn.Click += async delegate { await Execute("正在检测软件与模拟器", () => Detect(true), false); };
            controlsDuringIdle.Add(detectBtn);
            Grid.SetRow(detectBtn, 2);
            Grid.SetColumn(detectBtn, 2);
            grid.Children.Add(detectBtn);

            var saveBtn = new TacticalButton("保存配置", 5) { Margin = new Thickness(0, 6, 0, 0) };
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

            // Action row
            var actions = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
            var runBtn = new TacticalButton("运行日常", 6) { Margin = new Thickness(0, 0, 8, 0) };
            runBtn.Click += async delegate { await Execute("正在运行日常", () => RunDaily(false), true); };
            var checkBtn = new TacticalButton("检查配置与版本", 6) { Margin = new Thickness(0, 0, 8, 0) };
            checkBtn.Click += async delegate { await Execute("正在检查配置与版本", () => RunDaily(true), false); };
            var openLogsBtn = new TacticalButton("打开日志目录", 6);
            openLogsBtn.Click += delegate { OpenLogDirectory(); };
            controlsDuringIdle.Add(runBtn);
            controlsDuringIdle.Add(checkBtn);
            actions.Children.Add(runBtn);
            actions.Children.Add(checkBtn);
            actions.Children.Add(openLogsBtn);
            Grid.SetRow(actions, 1);
            detailsDrawer.Children.Add(actions);

            // Monospace dark log box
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

            var browse = new TacticalButton("浏览…", 5) { Margin = new Thickness(0, top, 6, 0) };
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

            var dl = new TacticalButton(downloadLabel, 5) { Margin = new Thickness(0, top, 0, 0) };
            dl.Click += async delegate { await Execute(downloadLabel, downloadAction, true); };
            controlsDuringIdle.Add(dl);
            Grid.SetRow(dl, row);
            Grid.SetColumn(dl, 3);
            grid.Children.Add(dl);
        }

        private void SetupCheckinMatrix(Grid strip)
        {
            strip.ColumnDefinitions.Clear();
            strip.Children.Clear();
            for (int i = 0; i < 7; i++)
            {
                strip.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                var cell = new ChamferPlate {
                    Chamfer = ChamferCorner.BottomRight,
                    ChamferSize = 8,
                    PlateBackground = Theme.ModulePlate,
                    PlateBorderBrush = Theme.ModuleBorder,
                    TopAccentBrush = Theme.ActionSlabDisabled,
                    TopAccentHeight = 3,
                    Margin = new Thickness(i == 0 ? 0 : 3, 0, i == 6 ? 0 : 3, 0),
                    Cursor = Cursors.Hand
                };
                var stack = new StackPanel { Margin = new Thickness(4, 8, 4, 7), HorizontalAlignment = HorizontalAlignment.Center };
                stack.Children.Add(new TextBlock {
                    Text = "--.--",
                    Foreground = Theme.TextMuted,
                    FontFamily = Theme.MonoFont,
                    FontSize = 10.5,
                    HorizontalAlignment = HorizontalAlignment.Center
                });
                stack.Children.Add(new TextBlock {
                    Text = "─ 轮休",
                    Foreground = Theme.TextDim,
                    FontFamily = Theme.UiFont,
                    FontSize = 11,
                    FontWeight = FontWeights.Bold,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Margin = new Thickness(0, 4, 0, 0)
                });
                cell.Content = stack;
                cell.MouseLeftButtonUp += delegate { ShowHistory(); };
                Grid.SetColumn(cell, i);
                strip.Children.Add(cell);
            }
        }

        private void UpdateCheckinMatrix(Grid strip, DayEntry[] days)
        {
            if (days == null || days.Length != 7) return;
            for (int i = 0; i < 7; i++)
            {
                var cell = strip.Children[i] as ChamferPlate;
                if (cell == null) continue;
                var stack = cell.Content as StackPanel;
                if (stack == null || stack.Children.Count < 2) continue;
                var dateBlock = (TextBlock)stack.Children[0];
                var statusBlock = (TextBlock)stack.Children[1];
                var d = days[i];
                bool isToday = (i == 6);

                string shortDate = isToday ? "今天" : ((d.day != null && d.day.Length >= 10) ? d.day.Substring(5).Replace('-', '.') : "--.--");
                dateBlock.Text = shortDate;
                dateBlock.Foreground = isToday ? Theme.TextPrimary : Theme.TextMuted;
                dateBlock.FontWeight = isToday ? FontWeights.Bold : FontWeights.Normal;

                if (d.status == "done")
                {
                    cell.TopAccentBrush = isToday ? Brushes.White : Theme.PrtsCyan;
                    cell.PlateBackground = Theme.ModulePlate;
                    cell.PlateBorderBrush = isToday ? Theme.PrtsCyan : Theme.ModuleBorder;
                    statusBlock.Text = "◆ 完成";
                    statusBlock.Foreground = Theme.PrtsCyan;
                }
                else if (d.status == "done_partial")
                {
                    cell.TopAccentBrush = isToday ? Brushes.White : Theme.OriginiumYellow;
                    cell.PlateBackground = Theme.WarnPlate;
                    cell.PlateBorderBrush = isToday ? Theme.PrtsCyan : Theme.WarnBorder;
                    statusBlock.Text = "▲ 跳战";
                    statusBlock.Foreground = Theme.OriginiumYellow;
                }
                else if (d.status == "failed" || d.status == "login")
                {
                    cell.TopAccentBrush = isToday ? Brushes.White : Theme.AlertRed;
                    cell.PlateBackground = Theme.AlertPlate;
                    cell.PlateBorderBrush = isToday ? Theme.PrtsCyan : Theme.AlertBorder;
                    statusBlock.Text = "! 未完";
                    statusBlock.Foreground = Theme.AlertRed;
                }
                else
                {
                    cell.TopAccentBrush = isToday ? Brushes.White : Theme.ActionSlabDisabled;
                    cell.PlateBackground = Theme.ModulePlate;
                    cell.PlateBorderBrush = isToday ? Theme.PrtsCyan : Theme.ModuleBorder;
                    statusBlock.Text = "─ 轮休";
                    statusBlock.Foreground = Theme.TextDim;
                }
                cell.ToolTip = Theme.DarkToolTip(String.IsNullOrEmpty(d.label) ? shortDate : d.label);
                cell.InvalidateVisual();
            }
        }

        private void SetAdvanced(bool expanded)
        {
            advanced = expanded;
            detailsDrawer.Visibility = expanded ? Visibility.Visible : Visibility.Collapsed;
            advancedToggleText.Text = expanded ? "收起高级设置 ▴" : "高级设置与运行日志 ▾";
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

        private bool IsIdleControlsEnabled()
        {
            return !busy && !closing;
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
            panelUnmanaged.Visibility = (target == panelUnmanaged) ? Visibility.Visible : Visibility.Collapsed;
            panelRunning.Visibility = (target == panelRunning) ? Visibility.Visible : Visibility.Collapsed;
            panelManaged.Visibility = (target == panelManaged) ? Visibility.Visible : Visibility.Collapsed;
            panelLoginWait.Visibility = (target == panelLoginWait) ? Visibility.Visible : Visibility.Collapsed;
            panelAttention.Visibility = (target == panelAttention) ? Visibility.Visible : Visibility.Collapsed;
        }

        private void RefreshHomeView()
        {
            if (closing) return;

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

            // State D-2: Failure Alert Card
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
                if (failureActionMode == "open_emulator")
                {
                    failurePrimaryButton.TitleText = "打开模拟器";
                    failurePrimaryButton.SubtitleText = "OPEN EMULATOR";
                    failurePrimaryButton.SetAccent(Theme.AlertRed);
                    failureRetryButton.Visibility = String.Equals(activeFailureStage, "Shutdown", StringComparison.OrdinalIgnoreCase)
                        ? Visibility.Collapsed : Visibility.Visible;
                }
                else if (failureActionMode == "login")
                {
                    failurePrimaryButton.TitleText = "去登录";
                    failurePrimaryButton.SubtitleText = "AUTHENTICATE";
                    failurePrimaryButton.SetAccent(Theme.PrtsCyan);
                    failureRetryButton.Visibility = Visibility.Collapsed;
                }
                else if (failureActionMode == "fix_resolution")
                {
                    failurePrimaryButton.TitleText = "帮我改回来";
                    failurePrimaryButton.SubtitleText = "FIX 1920x1080";
                    failurePrimaryButton.SetAccent(Theme.PrtsCyan);
                    failureRetryButton.Visibility = Visibility.Collapsed;
                }
                else
                {
                    failurePrimaryButton.TitleText = "重试";
                    failurePrimaryButton.SubtitleText = "RETRY OPS";
                    failurePrimaryButton.SetAccent(Theme.AlertRed);
                    failureRetryButton.Visibility = Visibility.Collapsed;
                }

                if (latestStatus != null && latestStatus.days != null && File.Exists(ConfigPath))
                {
                    attentionCheckin.Visibility = Visibility.Visible;
                    UpdateCheckinMatrix(attentionCheckin, latestStatus.days);
                }
                else
                {
                    attentionCheckin.Visibility = Visibility.Collapsed;
                }
                ShowOnlyPanel(panelAttention);
                return;
            }

            // State C: Managed
            bool isManaged = File.Exists(ConfigPath) && latestStatus != null && latestStatus.schedule_enabled;
            if (isManaged)
            {
                bool isLogonMode = String.Equals(latestStatus.schedule_mode, "logon", StringComparison.OrdinalIgnoreCase);
                string stratDesc = isLogonMode
                    ? "执勤策略：开机 5 分钟后自动运行（每日 12:30 兜底）"
                    : "执勤策略：每天 " + (String.IsNullOrEmpty(latestStatus.schedule_time) ? SelectedDailyTime() : latestStatus.schedule_time) +
                      " 自动运行" + (latestStatus.wake_to_run ? " · 允许唤醒电脑" : "");
                managedStrategyText.Text = stratDesc;

                if (latestStatus.today_done)
                {
                    string hhmm = String.IsNullOrEmpty(latestStatus.today_finished_at) ? "" : latestStatus.today_finished_at;
                    if (!String.IsNullOrEmpty(latestStatus.today_warning))
                    {
                        managedStatusPlate.LeftAccentBrush = Theme.OriginiumYellow;
                        managedStatusTitle.Text = "今日日常已完成（作战已跳过）";
                        managedStatusBadge.Background = Theme.WarnPlate;
                        managedStatusBadge.BorderBrush = Theme.OriginiumYellow;
                        managedStatusBadgeText.Foreground = Theme.OriginiumYellow;
                        managedStatusBadgeText.Text = String.IsNullOrEmpty(hhmm) ? "PARTIAL" : (hhmm + " PARTIAL");
                        managedStatusBadge.Visibility = Visibility.Visible;
                        if (managedNoticeText.Visibility != Visibility.Visible)
                            ShowManagedNotice("⚠ " + latestStatus.today_warning, Theme.OriginiumYellow);
                    }
                    else
                    {
                        managedStatusPlate.LeftAccentBrush = Theme.PrtsCyan;
                        managedStatusTitle.Text = "今日日常已清剿完成";
                        managedStatusBadge.Background = Theme.PrtsCyanSoft;
                        managedStatusBadge.BorderBrush = Theme.PrtsCyan;
                        managedStatusBadgeText.Foreground = Theme.PrtsCyan;
                        managedStatusBadgeText.Text = String.IsNullOrEmpty(hhmm) ? "DONE" : (hhmm + " DONE");
                        managedStatusBadge.Visibility = Visibility.Visible;
                    }
                }
                else
                {
                    managedStatusPlate.LeftAccentBrush = Theme.PrtsCyan;
                    if (isLogonMode)
                    {
                        managedStatusTitle.Text = "待命执勤 · 开机后自动运行";
                        managedStatusBadgeText.Text = "STANDBY";
                    }
                    else
                    {
                        string schedTime = String.IsNullOrEmpty(latestStatus.schedule_time) ? SelectedDailyTime() : latestStatus.schedule_time;
                        managedStatusTitle.Text = latestStatus.schedule_due == "overdue"
                            ? "今日计划 " + schedTime + " 尚未执行"
                            : "待命执勤 · 今日 " + schedTime + " 运行";
                        managedStatusBadgeText.Text = latestStatus.schedule_due == "overdue" ? "PENDING" : "SCHEDULED";
                    }
                    managedStatusBadge.Background = Theme.PrtsCyanSoft;
                    managedStatusBadge.BorderBrush = Theme.PrtsCyan;
                    managedStatusBadgeText.Foreground = Theme.PrtsCyan;
                    managedStatusBadge.Visibility = Visibility.Visible;
                }
                managedStatusPlate.InvalidateVisual();

                bool showUpgrade = !logonPromptDismissed && legacyFixedTimeConfig && !isLogonMode;
                managedUpgradeBanner.Visibility = showUpgrade ? Visibility.Visible : Visibility.Collapsed;
                if (latestStatus.days != null) UpdateCheckinMatrix(managedCheckin, latestStatus.days);
                if (!editingTime) managedEditorPanel.Visibility = Visibility.Collapsed;
                ShowOnlyPanel(panelManaged);
                return;
            }

            // State A: Unmanaged
            SyncStateAStrategyCards();
            ShowOnlyPanel(panelUnmanaged);
        }

        private void RenderStepBar()
        {
            int activeIdx = Array.IndexOf(StepKeys, currentStep);
            if (activeIdx < 0) activeIdx = 0;
            for (int i = 0; i < 5; i++)
            {
                if (i < activeIdx)
                {
                    stepNodes[i].SetState(RhombusState.Done);
                    stepLabels[i].Foreground = Theme.PrtsCyan;
                    stepLabels[i].FontWeight = FontWeights.Normal;
                }
                else if (i == activeIdx)
                {
                    stepNodes[i].SetState(RhombusState.Active);
                    stepLabels[i].Foreground = Theme.OriginiumYellow;
                    stepLabels[i].FontWeight = FontWeights.Bold;
                }
                else
                {
                    stepNodes[i].SetState(RhombusState.Pending);
                    stepLabels[i].Foreground = Theme.TextMuted;
                    stepLabels[i].FontWeight = FontWeights.Normal;
                }
            }
            for (int i = 0; i < 4; i++)
            {
                stepSegments[i].Background = (i < activeIdx) ? Theme.PrtsCyan : Theme.ModuleBorder;
            }
            telemetryPhaseTag.Text = StepPhaseTags[activeIdx];
            telemetryDetailText.Text = currentProgressText;
            telemetrySubReadout.Text = currentSubReadout;
            if (currentProgressPercent >= 0)
            {
                telemetryPercentText.Text = currentProgressPercent.ToString(CultureInfo.InvariantCulture) + "%";
                laserProgress.SetProgress(currentProgressPercent);
            }
            else
            {
                telemetryPercentText.Text = "ACTIVE";
                laserProgress.SetProgress(-1);
            }
        }

        private void SetProgress(string step, string label, int percent = -1, string subReadout = "")
        {
            if (Array.IndexOf(StepKeys, step) >= 0) currentStep = step;
            currentProgressText = label ?? "";
            currentProgressPercent = percent;
            currentSubReadout = subReadout ?? "";
            if (!closing) RenderStepBar();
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
                        loginWaitStatusText.Foreground = Theme.TextSecondary;
                        loginWaitStatusText.Text = "正在打开模拟器和游戏…";
                    }
                    else if (phase == "waiting")
                    {
                        loginWaitStatusText.Foreground = Theme.PrtsCyan;
                        loginWaitStatusText.Text = "正在自动检测游戏首页，检测到后会自动继续…";
                        loginDoneButton.IsEnabled = true;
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
                        loginWaitStatusText.Foreground = Theme.PrtsCyan;
                        loginWaitStatusText.Text = "已检测到游戏首页，正在二次确认…";
                    }
                    else if (manual)
                    {
                        loginWaitStatusText.Foreground = Theme.AlertRed;
                        loginWaitStatusText.Text = "还没有识别到游戏首页，请确认已关掉公告且为日间主题。";
                        loginDoneButton.IsEnabled = true;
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
                    sub = "TASK " + idx + " / " + cnt;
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
                    loginDoneButton.IsEnabled = false;
                    loginWaitStatusText.Foreground = Theme.TextSecondary;
                    loginWaitStatusText.Text = "正在立即检测游戏首页…";
                }
                else
                {
                    loginDoneButton.IsEnabled = false;
                    loginCancelButton.IsEnabled = false;
                    loginWaitStatusText.Foreground = Theme.TextSecondary;
                    loginWaitStatusText.Text = "正在取消等待…";
                }
            }
            catch (Exception ex) { Append("发送检测指令失败：" + ex.Message); }
        }

        private void ShowFailureNotice(string text, Brush color)
        {
            failureNoticeText.Text = text ?? "";
            failureNoticeText.Foreground = color ?? Theme.PrtsCyan;
            failureNoticeText.Visibility = String.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
        }

        private async Task OnFailurePrimaryClick()
        {
            ShowFailureNotice("", Theme.PrtsCyan);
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
                    ShowFailureNotice("未找到已选模拟器，请先在高级设置确认。", Theme.OriginiumYellow);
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
                ShowFailureNotice("已尝试打开模拟器窗口。", Theme.PrtsCyan);
            }
            catch (Exception ex)
            {
                Append("打开模拟器失败：" + ex.Message);
                ShowFailureNotice("未能自动打开模拟器，请手动启动。", Theme.AlertRed);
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
                ShowFailureNotice("诊断包已保存到桌面。", Theme.PrtsCyan);
                try { Process.Start(new ProcessStartInfo("explorer.exe", "/select," + Quote(reply.path)) { UseShellExecute = true }); }
                catch (Exception) { }
            }
            catch (Exception ex)
            {
                Append("导出诊断包失败：" + ex.Message);
                ShowFailureNotice("诊断包导出失败，请稍后重试。", Theme.AlertRed);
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
                if (parsed.today_done)
                {
                    sessionFailureStage = null;
                    sessionFailureKind = null;
                }
                if (!index.HasValue || String.IsNullOrEmpty(parsed.summary))
                {
                    historyLinkText.Text = "近七天执勤记录";
                    historyReport = "完成托管配置后即可查看近七天记录。";
                }
                else
                {
                    historyLinkText.Text = "近七天记录  ·  " + parsed.summary;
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
                wakeCheckBox.IsChecked = wakeToRun;
                SyncStateAStrategyCards();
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
                logon_prompt_dismissed = logonPromptDismissed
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
            loginDoneButton.IsEnabled = false;
            loginCancelButton.IsEnabled = true;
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
                : "定时任务已设为每日 " + time + (wakeArg ? "（允许唤醒电脑）。" : "。");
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
            ShowFailureNotice("", Theme.PrtsCyan);
            ShowManagedNotice("", Theme.PrtsCyan);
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

        // Off-screen layout & RenderTargetBitmap smoke test for all WPF states & dialogs
        internal static int RunOffscreenSmokeTest()
        {
            var win = new LauncherWindow(false);
            var sampleDays = new[] {
                new DayEntry { day = "2026-11-29", status = "empty", label = "无记录" },
                new DayEntry { day = "2026-11-30", status = "done", finished_at = "12:35", label = "已完成" },
                new DayEntry { day = "2026-12-01", status = "done", finished_at = "12:38", label = "已完成" },
                new DayEntry { day = "2026-12-02", status = "done_partial", finished_at = "12:40", warning = "1-7 尚未解锁或还不能代理指挥，今天跳过了作战", label = "跳战" },
                new DayEntry { day = "2026-12-03", status = "failed", label = "未完成" },
                new DayEntry { day = "2026-12-04", status = "done", finished_at = "12:41", label = "已完成" },
                new DayEntry { day = "2026-12-05", status = "done", finished_at = "12:42", label = "今天已完成" }
            };

            Action<string> renderState = delegate(string tag) {
                var rootEl = (FrameworkElement)win.Content;
                rootEl.Measure(new Size(668, 800));
                double h = Math.Max(200, rootEl.DesiredSize.Height);
                rootEl.Arrange(new Rect(0, 0, 668, h));
                rootEl.UpdateLayout();
                var bmp = new RenderTargetBitmap(668, (int)Math.Ceiling(h), 96, 96, PixelFormats.Pbgra32);
                bmp.Render(rootEl);
                if (bmp.PixelWidth <= 0 || bmp.PixelHeight <= 0)
                    throw new InvalidOperationException("Zero bitmap for " + tag);
            };

            // State A
            win.ShowOnlyPanel(win.panelUnmanaged);
            renderState("StateA");

            // State B
            win.SetProgress("game", "正在下载游戏客户端", 63, "1134 / 1800 MB");
            win.ShowOnlyPanel(win.panelRunning);
            renderState("StateB-Determinate");
            win.SetProgress("daily", "正在执行日常：基建", -1, "");
            renderState("StateB-Indeterminate");

            // State C
            win.UpdateCheckinMatrix(win.managedCheckin, sampleDays);
            win.managedStatusTitle.Text = "今日日常已清剿完成";
            win.managedStatusBadgeText.Text = "12:42 DONE";
            win.managedStrategyText.Text = "执勤策略：开机 5 分钟后自动运行（每日 12:30 兜底）";
            win.ShowOnlyPanel(win.panelManaged);
            renderState("StateC");

            // State D-1
            win.ShowOnlyPanel(win.panelLoginWait);
            renderState("StateD1-Login");

            // State D-2
            win.failureTitleText.Text = "无法启动或连接模拟器";
            win.failureAdviceText.Text = "模拟器未能正常开机或连接。请先打开模拟器确认能正常启动，再重试。";
            win.ShowOnlyPanel(win.panelAttention);
            renderState("StateD2-Failure");

            // Advanced Drawer Expanded
            win.detailsDrawer.Visibility = Visibility.Visible;
            renderState("AdvancedExpanded");
            win.detailsDrawer.Visibility = Visibility.Collapsed;

            // Dialogs offscreen construction & layout
            var dlg = new TacticalDialog("测试确认", "是否调整模拟器分辨率？", "CONFIRM", Theme.OriginiumYellow, "现在修改", "取消");
            var dlgEl = (FrameworkElement)dlg.Content;
            dlgEl.Measure(new Size(460, 400));
            dlgEl.Arrange(new Rect(0, 0, 460, Math.Max(150, dlgEl.DesiredSize.Height)));
            dlgEl.UpdateLayout();

            var picker = new EmulatorPickerDialog(null, new[] {
                new Device { index = 0, name = "MuMu 12 主力", running = true, has_arknights = true },
                new Device { index = 1, name = "小号模拟器", running = false, has_arknights = null }
            }, false, null);
            var pickEl = (FrameworkElement)picker.Content;
            pickEl.Measure(new Size(540, 500));
            pickEl.Arrange(new Rect(0, 0, 540, Math.Max(220, pickEl.DesiredSize.Height)));
            pickEl.UpdateLayout();

            var hist = new HistoryWindow(null, "2026-12-05  12:42:00 已完成日常");
            var histEl = (FrameworkElement)hist.Content;
            histEl.Measure(new Size(680, 490));
            histEl.Arrange(new Rect(0, 0, 680, 490));
            histEl.UpdateLayout();

            return 0;
        }
    }
}
