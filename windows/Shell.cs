using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace MaaAutomatesDailies
{
    // The paged window: side menu on the left, the current page on the right.
    // Pages are rebuilt on every Render(); controls that hold typing or a live run
    // (text boxes, the run card) are kept as fields and moved into the new page.
    internal sealed partial class LauncherWindow
    {
        private static readonly string[][] NavPages = {
            new[] { "home", "首页" }, new[] { "daily", "日常" }, new[] { "fight", "刷图" },
            new[] { "rogue", "集成战略" }, new[] { "reclaim", "生息演算" },
            new[] { "history", "记录" }, new[] { "prefs", "设置" }
        };

        private readonly Grid shellGrid = new Grid();
        private readonly Dictionary<string, NavItem> navItems = new Dictionary<string, NavItem>();
        // Visible, not Auto: the thin bar's space is always kept, so the page does not shift sideways
        // when it gets taller than the window (e.g. the chat opens). With nothing to scroll no bar shows.
        private readonly ScrollViewer mainScroll = new ScrollViewer {
            VerticalScrollBarVisibility = ScrollBarVisibility.Visible, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Focusable = false
        };
        private readonly ContentControl pageHost = new ContentControl { Focusable = false };
        private readonly TextBlock emuNameText = Ui.Text("", 13, Ui.Ink);
        private readonly TextBlock emuStateText = Ui.Text("", 13, Ui.Acc);
        private readonly UiButton emuOpenBtn = new UiButton("打开模拟器窗口", ButtonKind.Normal, true, false, null);

        // Top of the page: "a run is going on" banner and a dismissable notice.
        private readonly Border bannerBox = new Border { CornerRadius = new CornerRadius(10), Padding = new Thickness(14, 10, 14, 10), Background = Ui.AccSoft, Visibility = Visibility.Collapsed };
        private readonly TextBlock bannerText = Ui.Text("", 14, Ui.AccInk);
        private readonly Border noticeBox = new Border { CornerRadius = new CornerRadius(10), Padding = new Thickness(14, 10, 14, 10), Visibility = Visibility.Collapsed };
        private readonly TextBlock noticeText = Ui.Text("", 14, Ui.AccInk);

        private string currentPage = "home";
        private string renderedPage;
        private string statusSignature = "";

        private void BuildShell()
        {
            shellGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(208) });
            shellGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            // Side menu
            var sideGrid = new Grid();
            sideGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            sideGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var nav = new StackPanel { Margin = new Thickness(10, 14, 10, 0) };
            foreach (var entry in NavPages)
            {
                string id = entry[0];
                var item = new NavItem(entry[1], () => Go(id)) { Margin = new Thickness(0, 0, 0, 2) };
                navItems[id] = item;
                nav.Children.Add(item);
            }
            sideGrid.Children.Add(nav);
            emuOpenBtn.Clicked = () => OpenEmulatorClick();
            emuOpenBtn.Margin = new Thickness(0, 8, 0, 0);
            emuOpenBtn.Tag = "keep-margin";
            emuOpenBtn.HorizontalAlignment = HorizontalAlignment.Left;
            var emu = new Border {
                BorderBrush = Ui.Line, BorderThickness = new Thickness(0, 1, 0, 0),
                Margin = new Thickness(10, 0, 10, 0), Padding = new Thickness(12, 14, 12, 14),
                Child = Ui.Stack(2, Ui.Lbl("模拟器"), emuNameText, emuStateText, emuOpenBtn)
            };
            Grid.SetRow(emu, 1);
            sideGrid.Children.Add(emu);
            var side = new Border { Background = Ui.Side, BorderBrush = Ui.Line, BorderThickness = new Thickness(0, 0, 1, 0), Child = sideGrid };
            shellGrid.Children.Add(side);

            // Banner and notice above the page
            var bannerRow = new DockPanel { LastChildFill = true };
            var bannerBtn = new UiButton("查看进度", ButtonKind.Normal, true, false, () => Go("home")) { Margin = new Thickness(12, 0, 0, 0) };
            DockPanel.SetDock(bannerBtn, Dock.Right);
            bannerRow.Children.Add(bannerBtn);
            bannerText.VerticalAlignment = VerticalAlignment.Center;
            bannerRow.Children.Add(bannerText);
            bannerBox.Child = bannerRow;

            var noticeRow = new DockPanel { LastChildFill = true };
            var noticeBtn = new UiButton("知道了", ButtonKind.Normal, true, false, () => ShowNotice(null, null)) { Margin = new Thickness(12, 0, 0, 0) };
            DockPanel.SetDock(noticeBtn, Dock.Right);
            noticeRow.Children.Add(noticeBtn);
            noticeText.VerticalAlignment = VerticalAlignment.Center;
            noticeRow.Children.Add(noticeText);
            noticeBox.Child = noticeRow;

            var main = Ui.Stack(0, bannerBox, noticeBox, pageHost);
            bannerBox.Margin = new Thickness(0, 0, 0, 8);
            bannerBox.Tag = "keep-margin";
            noticeBox.Margin = new Thickness(0, 0, 0, 16);
            noticeBox.Tag = "keep-margin";
            // Fill the width up to 900, left-aligned. Sizing to the content made whole pages narrower
            // whenever a row wrapped differently (e.g. a longer 「现在就刷 …」 button on 刷图).
            var column = new Grid { Margin = new Thickness(30, 26, 30, 28) };
            column.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MaxWidth = 900 });
            column.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            column.Children.Add(main);
            mainScroll.Content = column;

            // Right side: the page scrolls on top; the chat's input bar is fixed in the bottom row on
            // every page. The open chat log sits over the bottom of the page, right above the bar.
            var right = new Grid();
            right.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            right.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            right.Children.Add(mainScroll);
            chatSheetHost = new ContentControl { Focusable = false, VerticalAlignment = VerticalAlignment.Bottom };
            var sheetColumn = PageColumn(chatSheetHost);
            sheetColumn.Margin = new Thickness(30, 0, 40, 0);  // 40: clear of the page's scrollbar.
            sheetColumn.VerticalAlignment = VerticalAlignment.Bottom;
            right.Children.Add(sheetColumn);
            var dock = new Border {
                Background = Ui.Bg, BorderBrush = Ui.Line, BorderThickness = new Thickness(0, 1, 0, 0),
                Padding = new Thickness(30, 10, 40, 14), Child = PageColumn(BuildChatDock())
            };
            chatDock = dock;
            Grid.SetRow(dock, 1);
            right.Children.Add(dock);
            Grid.SetColumn(right, 1);
            shellGrid.Children.Add(right);
            RenderChat();
        }

        // Same width as the page: up to 900, left-aligned.
        private static Grid PageColumn(UIElement child)
        {
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MaxWidth = 900 });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.Children.Add(child);
            return grid;
        }

        private void Go(string page)
        {
            currentPage = page;
            Render();
            mainScroll.ScrollToTop();
        }

        // kind: "ok", "run" (neutral) or "warn". Null text hides the notice.
        private void ShowNotice(string text, string kind)
        {
            if (closing) return;
            if (String.IsNullOrEmpty(text))
            {
                noticeBox.Visibility = Visibility.Collapsed;
                return;
            }
            noticeText.Text = text;
            noticeBox.Background = kind == "warn" ? Ui.WarnBg : Ui.AccSoft;
            noticeText.Foreground = kind == "warn" ? Ui.WarnInk : Ui.AccInk;
            noticeBox.Visibility = Visibility.Visible;
        }

        private void ShowFailureNotice(string text, Brush color)
        {
            ShowNotice(text, color == Theme.Amber || color == Ui.Err || color == Ui.Warn ? "warn" : "ok");
        }

        private bool BackgroundRunning { get { return !busy && latestStatus != null && latestStatus.running; } }

        // A run the player should watch: ours with the progress view, or a scheduled one in the background.
        private bool RunVisible { get { return (busy && progressVisible) || BackgroundRunning; } }

        private static void Detach(UIElement element)
        {
            DependencyObject parent = LogicalTreeHelper.GetParent(element) ?? VisualTreeHelper.GetParent(element);
            var panel = parent as Panel;
            if (panel != null) { panel.Children.Remove(element); return; }
            var decorator = parent as Decorator;
            if (decorator != null) { decorator.Child = null; return; }
            var content = parent as ContentControl;
            if (content != null) content.Content = null;
        }

        private void RefreshHomeView() { Render(); }

        private void Render()
        {
            if (closing) return;
            setupChat.Visibility = setupChatActive ? Visibility.Visible : Visibility.Collapsed;
            shellGrid.Visibility = setupChatActive ? Visibility.Collapsed : Visibility.Visible;
            if (setupChatActive) return;
            if (!busy && ShouldOfferGuide())
            {
                Dispatcher.BeginInvoke((Action)StartGuidedSetup);
                return;
            }
            if (BackgroundRunning && latestStatus.active_run != null) ApplyProgressDict(latestStatus.active_run);

            foreach (var kv in navItems) kv.Value.Current = kv.Key == (currentPage == "advanced" ? "prefs" : currentPage);
            Device device = devicesBox.SelectedItem as Device;
            int? index = CurrentIndex() ?? chosenInstance;
            bool configured = Configured;
            bool emulatorMissing = EmulatorMissing();
            emuNameText.Text = !configured || !index.HasValue ? "还没选" : device != null && !String.IsNullOrWhiteSpace(device.name)
                ? device.name : "MuMu · 实例 " + index.Value.ToString(CultureInfo.InvariantCulture);
            emuStateText.Text = !configured ? "● 首次设置后会自动选好" : emulatorMissing ? "● 找不到了，需要重新检测" : "● 已选好";
            emuStateText.Foreground = !configured ? Ui.Ink3 : emulatorMissing ? Ui.Err : Ui.Acc;
            emuOpenBtn.Visibility = configured && !emulatorMissing ? Visibility.Visible : Visibility.Collapsed;

            UpdateBanner();
            double offset = mainScroll.VerticalOffset;
            bool samePage = renderedPage == currentPage;
            foreach (var keep in new UIElement[] { maaBox, mumuBox, devicesBox, outputBox, otherStageBox, dailyTimePicker,
                                                    runCard, loginCard })
                Detach(keep);
            pageHost.Content = BuildPage(currentPage);
            RenderChat();
            renderedPage = currentPage;
            if (samePage) Dispatcher.BeginInvoke((Action)(() => mainScroll.ScrollToVerticalOffset(offset)),
                System.Windows.Threading.DispatcherPriority.Loaded);
        }

        private bool EmulatorMissing()
        {
            if (sampleConfigured || !File.Exists(ConfigPath)) return false;
            string dir = (mumuBox.Text ?? "").Trim().Trim('"');
            return dir.Length == 0 || !Directory.Exists(Environment.ExpandEnvironmentVariables(dir));
        }

        private void UpdateBanner()
        {
            bool show = RunVisible && currentPage != "home";
            bannerBox.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            if (show) bannerText.Text = "正在运行：" + RunTitle() + (String.IsNullOrEmpty(currentProgressText) ? "" : " · " + currentProgressText);
        }

        private string RunTitle()
        {
            if (busy) return String.IsNullOrEmpty(runTitle) ? "清日常" : runTitle;
            return "清日常（自动运行）";
        }

        // Only re-render on a 5-second status poll when something the pages show has changed,
        // so the player's focus and scroll position are left alone.
        private bool StatusChanged(LauncherStatus s)
        {
            var parts = new List<string> {
                s.running.ToString(), s.schedule_enabled.ToString(), s.schedule_mode, s.schedule_time, s.wake_to_run.ToString(),
                s.fight_plan, s.use_expiring_medicine.ToString(), s.today_done.ToString(), s.today_finished_at, s.today_warning,
                s.needs_attention.ToString(), s.failure_stage, s.failure_kind, s.report
            };
            if (s.days != null) parts.AddRange(s.days.Select(d => d.day + d.status + d.finished_at + d.warning));
            string signature = String.Join("|", parts.Select(p => p ?? ""));
            if (signature == statusSignature) return false;
            statusSignature = signature;
            return true;
        }

        private UIElement BuildPage(string page)
        {
            switch (page)
            {
                case "daily": return DailyPage();
                case "fight": return FightPage();
                case "rogue": return RoguePage();
                case "reclaim": return ReclaimPage();
                case "history": return HistoryPage();
                case "prefs": return PrefsPage();
                case "advanced": return AdvancedPage();
                default: return HomePage();
            }
        }
    }
}
