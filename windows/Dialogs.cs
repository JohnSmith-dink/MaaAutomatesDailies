using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Shell;

namespace MaaAutomatesDailies
{
    // Modern Explorer folder picker via COM IFileOpenDialog + FOS_PICKFOLDERS (zero WinForms)
    internal static class FolderPicker
    {
        private const uint FOS_PICKFOLDERS = 0x00000020;
        private const uint FOS_FORCEFILESYSTEM = 0x00000040;
        private const uint FOS_PATHMUSTEXIST = 0x00000800;
        private const uint SIGDN_FILESYSPATH = 0x80058000;

        [ComImport, Guid("DC1C5A9C-E88A-4dde-A5A1-60F82A20AEF7")]
        private class FileOpenDialogRCW { }

        [ComImport, Guid("42f85136-db7e-439c-85f1-e4075d135fc8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IFileOpenDialog
        {
            [PreserveSig] int Show(IntPtr parent);
            void SetFileTypes(uint cFileTypes, IntPtr rgFilterSpec);
            void SetFileTypeIndex(uint iFileType);
            void GetFileTypeIndex(out uint piFileType);
            void Advise(IntPtr pfde, out uint pdwCookie);
            void Unadvise(uint dwCookie);
            void SetOptions(uint fos);
            void GetOptions(out uint pfos);
            void SetDefaultFolder(IShellItem psi);
            void SetFolder(IShellItem psi);
            void GetFolder(out IShellItem ppsi);
            void GetCurrentSelection(out IShellItem ppsi);
            void SetFileName([MarshalAs(UnmanagedType.LPWStr)] string pszName);
            void GetFileName([MarshalAs(UnmanagedType.LPWStr)] out string pszName);
            void SetTitle([MarshalAs(UnmanagedType.LPWStr)] string pszTitle);
            void SetOkButtonLabel([MarshalAs(UnmanagedType.LPWStr)] string pszText);
            void SetFileNameLabel([MarshalAs(UnmanagedType.LPWStr)] string pszLabel);
            void GetResult(out IShellItem ppsi);
        }

        [ComImport, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellItem
        {
            void BindToHandler(IntPtr pbc, [MarshalAs(UnmanagedType.LPStruct)] Guid bhid, [MarshalAs(UnmanagedType.LPStruct)] Guid riid, out IntPtr ppv);
            void GetParent(out IShellItem ppsi);
            void GetDisplayName(uint sigdnName, [MarshalAs(UnmanagedType.LPWStr)] out string ppszName);
            void GetAttributes(uint sfgaoMask, out uint psfgaoAttribs);
            void Compare(IShellItem psi, uint hint, out int piOrder);
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
        private static extern int SHCreateItemFromParsingName(
            [MarshalAs(UnmanagedType.LPWStr)] string pszPath,
            IntPtr pbc,
            [MarshalAs(UnmanagedType.LPStruct)] Guid riid,
            out IShellItem ppv);

        internal static string Pick(Window owner, string title, string initialPath)
        {
            var dialog = (IFileOpenDialog)new FileOpenDialogRCW();
            try
            {
                uint opts;
                dialog.GetOptions(out opts);
                dialog.SetOptions(opts | FOS_PICKFOLDERS | FOS_FORCEFILESYSTEM | FOS_PATHMUSTEXIST);
                if (!String.IsNullOrEmpty(title)) dialog.SetTitle(title);
                if (!String.IsNullOrEmpty(initialPath) && Directory.Exists(initialPath))
                {
                    IShellItem folder;
                    Guid iid = typeof(IShellItem).GUID;
                    if (SHCreateItemFromParsingName(initialPath, IntPtr.Zero, iid, out folder) == 0 && folder != null)
                    {
                        dialog.SetFolder(folder);
                        Marshal.ReleaseComObject(folder);
                    }
                }
                IntPtr hwnd = owner != null ? new WindowInteropHelper(owner).Handle : IntPtr.Zero;
                int hr = dialog.Show(hwnd);
                if (hr != 0) return null;
                IShellItem result;
                dialog.GetResult(out result);
                if (result == null) return null;
                try
                {
                    string path;
                    result.GetDisplayName(SIGDN_FILESYSPATH, out path);
                    return path;
                }
                finally { Marshal.ReleaseComObject(result); }
            }
            finally
            {
                Marshal.ReleaseComObject(dialog);
            }
        }
    }

    // Shared dark WindowChrome frame builder
    internal static class TacticalChrome
    {
        internal static Grid BuildFrame(Window win, string barTitle, string subTag, bool canMinimize, bool canResize, bool showWatermark)
        {
            win.WindowStyle = WindowStyle.None;
            win.Background = Theme.ChassisDark;
            win.Foreground = Theme.TextPrimary;
            win.FontFamily = Theme.UiFont;
            win.Icon = Theme.AppWindowIcon;
            win.UseLayoutRounding = true;
            win.SnapsToDevicePixels = true;
            TextOptions.SetTextFormattingMode(win, TextFormattingMode.Ideal);

            var chrome = new WindowChrome {
                CaptionHeight = 32,
                CornerRadius = new CornerRadius(0),
                GlassFrameThickness = new Thickness(0),
                ResizeBorderThickness = canResize ? new Thickness(6) : new Thickness(0),
                UseAeroCaptionButtons = false
            };
            WindowChrome.SetWindowChrome(win, chrome);

            var outerBorder = new Border {
                BorderBrush = Theme.TitleBarBorder,
                BorderThickness = new Thickness(1),
                Background = Theme.ChassisDark
            };

            var rootGrid = new Grid();
            rootGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(32) });
            rootGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            // Top custom 32 DIP title bar (#0B0B0D, bottom 1px #26272B)
            var titleBar = new Border {
                Background = Theme.TitleBarDark,
                BorderBrush = Theme.TitleBarBorder,
                BorderThickness = new Thickness(0, 0, 0, 1)
            };
            var barGrid = new Grid();
            barGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            barGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var left = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
            var diamond = new Rectangle {
                Width = 8, Height = 8,
                Fill = Theme.PrtsCyan,
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = new RotateTransform(45),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 9, 0),
                Effect = new DropShadowEffect { Color = Theme.PrtsCyanColor, BlurRadius = 6, ShadowDepth = 0, Opacity = 0.85 }
            };
            left.Children.Add(diamond);
            left.Children.Add(new TextBlock {
                Text = barTitle,
                Foreground = Theme.TextPrimary,
                FontFamily = Theme.UiFont,
                FontSize = 12,
                FontWeight = FontWeights.Bold,
                VerticalAlignment = VerticalAlignment.Center
            });
            if (!String.IsNullOrEmpty(subTag))
            {
                left.Children.Add(new TextBlock {
                    Text = subTag,
                    Foreground = Theme.TextDim,
                    FontFamily = Theme.MonoFont,
                    FontSize = 10.5,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(10, 1, 0, 0)
                });
            }
            Grid.SetColumn(left, 0);
            barGrid.Children.Add(left);

            var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Stretch };
            if (canMinimize)
            {
                right.Children.Add(MakeChromeButton("─", Theme.HoverPlate, Theme.TextPrimary, delegate { win.WindowState = WindowState.Minimized; }));
            }
            right.Children.Add(MakeChromeButton("✕", Theme.CloseHoverRed, Brushes.White, delegate { win.Close(); }));
            Grid.SetColumn(right, 1);
            barGrid.Children.Add(right);

            titleBar.Child = barGrid;
            Grid.SetRow(titleBar, 0);
            rootGrid.Children.Add(titleBar);

            // Body canvas with 24x24 tactical grid + optional PRTS watermark
            var bodyHost = new Grid {
                Background = Theme.TacticalGridBrush,
                ClipToBounds = true
            };
            if (showWatermark)
            {
                var wm = new TextBlock {
                    Text = "PRTS",
                    FontFamily = Theme.MonoFont,
                    FontSize = 84,
                    FontWeight = FontWeights.Black,
                    Foreground = Theme.WatermarkBrush,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    VerticalAlignment = VerticalAlignment.Top,
                    Margin = new Thickness(0, -14, -8, 0),
                    IsHitTestVisible = false
                };
                bodyHost.Children.Add(wm);
            }

            var contentGrid = new Grid();
            bodyHost.Children.Add(contentGrid);
            Grid.SetRow(bodyHost, 1);
            rootGrid.Children.Add(bodyHost);

            outerBorder.Child = rootGrid;
            win.Content = outerBorder;
            return contentGrid;
        }

        private static Border MakeChromeButton(string glyph, Brush hoverBg, Brush hoverFg, Action onClick)
        {
            var tb = new TextBlock {
                Text = glyph,
                Foreground = Theme.TextSecondary,
                FontFamily = Theme.UiFont,
                FontSize = 12,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            var b = new Border {
                Width = 42,
                Background = Brushes.Transparent,
                Cursor = Cursors.Hand,
                Child = tb
            };
            WindowChrome.SetIsHitTestVisibleInChrome(b, true);
            b.MouseEnter += delegate { b.Background = hoverBg; tb.Foreground = hoverFg; };
            b.MouseLeave += delegate { b.Background = Brushes.Transparent; tb.Foreground = Theme.TextSecondary; };
            b.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e) { onClick(); e.Handled = true; };
            return b;
        }
    }

    // Unified dark tactical modal dialog replacing all Windows MessageBoxes
    internal sealed class TacticalDialog : Window
    {
        public bool Accepted { get; private set; }

        public TacticalDialog(string title, string message, string badgeText, Brush badgeBrush,
                              string primaryText, string secondaryText, bool primaryIsAlert = false)
        {
            Title = title;
            Width = 460;
            SizeToContent = SizeToContent.Height;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;

            var content = TacticalChrome.BuildFrame(this, title, "PRTS // DIALOG", false, false, false);
            content.Margin = new Thickness(18, 16, 18, 16);
            content.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            content.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var card = new ChamferPlate {
                Chamfer = ChamferCorner.TopRight,
                ChamferSize = 10,
                PlateBackground = primaryIsAlert ? Theme.AlertPlate : Theme.ModulePlate,
                PlateBorderBrush = primaryIsAlert ? Theme.AlertBorder : Theme.ModuleBorder,
                LeftAccentBrush = badgeBrush ?? Theme.PrtsCyan,
                LeftAccentWidth = 4,
                TopHazardStripe = primaryIsAlert,
                Margin = new Thickness(0, 0, 0, 14)
            };
            var cardInner = new StackPanel { Margin = new Thickness(16, primaryIsAlert ? 14 : 12, 14, 14) };
            if (!String.IsNullOrEmpty(badgeText))
            {
                var badge = new Border {
                    Background = badgeBrush ?? Theme.PrtsCyan,
                    HorizontalAlignment = HorizontalAlignment.Left,
                    Padding = new Thickness(6, 1, 6, 1),
                    Margin = new Thickness(0, 0, 0, 8),
                    Child = new TextBlock {
                        Text = badgeText,
                        Foreground = Theme.TextDark,
                        FontFamily = Theme.MonoFont,
                        FontSize = 10,
                        FontWeight = FontWeights.Bold
                    }
                };
                cardInner.Children.Add(badge);
            }
            cardInner.Children.Add(new TextBlock {
                Text = message ?? "",
                Foreground = Theme.TextPrimary,
                FontFamily = Theme.UiFont,
                FontSize = 13,
                LineHeight = 20,
                TextWrapping = TextWrapping.Wrap
            });
            card.Content = cardInner;
            Grid.SetRow(card, 0);
            content.Children.Add(card);

            var btnRow = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            if (!String.IsNullOrEmpty(secondaryText))
            {
                var cancelBtn = new TacticalButton(secondaryText, 7) { Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
                cancelBtn.Click += delegate { Accepted = false; DialogResult = false; Close(); };
                btnRow.Children.Add(cancelBtn);
            }
            var okBtn = new SlabButton(primaryText ?? "确定", "CONFIRM", primaryIsAlert ? Theme.AlertRed : Theme.PrtsCyan) {
                MinWidth = 128
            };
            okBtn.Click += delegate { Accepted = true; DialogResult = true; Close(); };
            btnRow.Children.Add(okBtn);

            Grid.SetRow(btnRow, 1);
            content.Children.Add(btnRow);

            KeyDown += delegate(object s, KeyEventArgs e) {
                if (e.Key == Key.Escape) { Accepted = false; DialogResult = false; Close(); }
            };
        }

        internal static bool Confirm(Window owner, string title, string message, string okText, string cancelText, bool isAlert = false)
        {
            var dlg = new TacticalDialog(title, message, isAlert ? "ALERT" : "CONFIRM",
                isAlert ? Theme.AlertRed : Theme.OriginiumYellow, okText, cancelText, isAlert);
            if (owner != null && owner.IsVisible) dlg.Owner = owner;
            else dlg.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            return dlg.ShowDialog() == true && dlg.Accepted;
        }
    }

    // Tactical emulator picker dialog with chamfered list items + preview & refresh
    internal sealed class EmulatorPickerDialog : Window
    {
        public Device SelectedDevice { get; private set; }

        private readonly StackPanel listPanel = new StackPanel();
        private readonly TextBlock previewNote;
        private readonly TacticalButton previewBtn;
        private readonly SlabButton confirmBtn;
        private readonly Func<Device, Task<Device[]>> onPreview;
        private List<Device> devices;
        private int selectedIndex = -1;

        public EmulatorPickerDialog(Window owner, Device[] items, bool hadPrevious, Func<Device, Task<Device[]>> previewHandler)
        {
            devices = new List<Device>(items ?? new Device[0]);
            onPreview = previewHandler;

            Title = "选择模拟器";
            Width = 540;
            SizeToContent = SizeToContent.Height;
            MaxHeight = 560;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            WindowStartupLocation = owner != null && owner.IsVisible ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen;
            if (owner != null && owner.IsVisible) Owner = owner;

            var content = TacticalChrome.BuildFrame(this, "选择目标模拟器", "PRTS // DEVICE SELECT", false, false, false);
            content.Margin = new Thickness(18, 14, 18, 16);
            content.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            content.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            content.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            content.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            string prompt = hadPrevious
                ? "上次选的模拟器未找到。你的游戏在哪个模拟器里？以后会自动使用这个选择。"
                : "你的游戏在哪个模拟器里？以后会自动使用这个选择。";
            var promptBlock = new TextBlock {
                Text = prompt,
                Foreground = Theme.TextSecondary,
                FontFamily = Theme.UiFont,
                FontSize = 12.5,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 12)
            };
            Grid.SetRow(promptBlock, 0);
            content.Children.Add(promptBlock);

            var scroll = new ScrollViewer {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                MaxHeight = 250,
                Content = listPanel,
                Margin = new Thickness(0, 0, 0, 8)
            };
            Grid.SetRow(scroll, 1);
            content.Children.Add(scroll);

            previewNote = new TextBlock {
                Text = "",
                Foreground = Theme.TextMuted,
                FontFamily = Theme.UiFont,
                FontSize = 11.5,
                Margin = new Thickness(0, 0, 0, 10),
                MinHeight = 16
            };
            Grid.SetRow(previewNote, 2);
            content.Children.Add(previewNote);

            var footer = new Grid();
            footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            footer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            previewBtn = new TacticalButton("打开看看", 7) { IsEnabled = false, VerticalAlignment = VerticalAlignment.Center };
            previewBtn.Click += async delegate { await PreviewSelected(); };
            Grid.SetColumn(previewBtn, 0);
            footer.Children.Add(previewBtn);

            var rightBtns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var cancelBtn = new TacticalButton("取消", 7) { Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
            cancelBtn.Click += delegate { DialogResult = false; Close(); };
            confirmBtn = new SlabButton("确认接管此模拟器", "CONFIRM TARGET", Theme.PrtsCyan) { IsEnabled = false, MinWidth = 178 };
            confirmBtn.Click += delegate {
                if (selectedIndex >= 0 && selectedIndex < devices.Count)
                {
                    SelectedDevice = devices[selectedIndex];
                    DialogResult = true;
                    Close();
                }
            };
            rightBtns.Children.Add(cancelBtn);
            rightBtns.Children.Add(confirmBtn);
            Grid.SetColumn(rightBtns, 2);
            footer.Children.Add(rightBtns);

            Grid.SetRow(footer, 3);
            content.Children.Add(footer);

            // Default-select the first emulator that has Arknights installed
            for (int i = 0; i < devices.Count; i++)
            {
                if (devices[i].has_arknights == true) { selectedIndex = i; break; }
            }
            RenderItems();
        }

        private void RenderItems()
        {
            listPanel.Children.Clear();
            for (int i = 0; i < devices.Count; i++)
            {
                int idx = i;
                var d = devices[i];
                bool sel = (idx == selectedIndex);
                var plate = new ChamferPlate {
                    Chamfer = ChamferCorner.TopRight,
                    ChamferSize = 10,
                    PlateBackground = sel ? Theme.SelectedPlate : Theme.ModulePlate,
                    PlateBorderBrush = sel ? Theme.PrtsCyan : Theme.ModuleBorder,
                    LeftAccentBrush = sel ? Theme.PrtsCyan : Brushes.Transparent,
                    LeftAccentWidth = sel ? 4 : 0,
                    Margin = new Thickness(0, 0, 0, 8),
                    Cursor = Cursors.Hand
                };
                var row = new Grid { Margin = new Thickness(14, 10, 14, 10) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var nameStack = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                nameStack.Children.Add(new TextBlock {
                    Text = sel ? "◆ " : "◇ ",
                    Foreground = sel ? Theme.PrtsCyan : Theme.TextDim,
                    FontSize = 13,
                    VerticalAlignment = VerticalAlignment.Center
                });
                nameStack.Children.Add(new TextBlock {
                    Text = d.name ?? ("MuMu " + d.index),
                    Foreground = Theme.TextPrimary,
                    FontFamily = Theme.UiFont,
                    FontSize = 13,
                    FontWeight = sel ? FontWeights.Bold : FontWeights.Normal,
                    VerticalAlignment = VerticalAlignment.Center
                });
                Grid.SetColumn(nameStack, 0);
                row.Children.Add(nameStack);

                // Game badge
                string gameLabel;
                Brush badgeBg, badgeFg;
                if (d.has_arknights == true)
                {
                    gameLabel = "已装明日方舟";
                    badgeBg = Theme.PrtsCyan;
                    badgeFg = Theme.TextDark;
                }
                else if (d.has_arknights == false)
                {
                    gameLabel = "未装明日方舟";
                    badgeBg = Theme.InsetBox;
                    badgeFg = Theme.TextMuted;
                }
                else
                {
                    gameLabel = "未启动，暂未检测";
                    badgeBg = Theme.InsetBox;
                    badgeFg = Theme.TextMuted;
                }
                var gameBadge = new Border {
                    Background = badgeBg,
                    BorderBrush = d.has_arknights == true ? Theme.PrtsCyan : Theme.ModuleBorder,
                    BorderThickness = new Thickness(1),
                    Padding = new Thickness(7, 2, 7, 2),
                    Margin = new Thickness(8, 0, 10, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    Child = new TextBlock {
                        Text = gameLabel,
                        Foreground = badgeFg,
                        FontFamily = Theme.UiFont,
                        FontSize = 10.5,
                        FontWeight = d.has_arknights == true ? FontWeights.Bold : FontWeights.Normal
                    }
                };
                Grid.SetColumn(gameBadge, 1);
                row.Children.Add(gameBadge);

                // Online / Offline pill
                var stateBlock = new TextBlock {
                    Text = d.running ? "● ONLINE" : "● OFFLINE",
                    Foreground = d.running ? Theme.PrtsCyan : Theme.TextDim,
                    FontFamily = Theme.MonoFont,
                    FontSize = 10.5,
                    FontWeight = FontWeights.Bold,
                    VerticalAlignment = VerticalAlignment.Center,
                    MinWidth = 68,
                    TextAlignment = TextAlignment.Right
                };
                Grid.SetColumn(stateBlock, 2);
                row.Children.Add(stateBlock);

                plate.Content = row;
                plate.MouseLeftButtonUp += delegate {
                    selectedIndex = idx;
                    RenderItems();
                };
                listPanel.Children.Add(plate);
            }
            bool hasSel = (selectedIndex >= 0 && selectedIndex < devices.Count);
            previewBtn.IsEnabled = hasSel;
            confirmBtn.IsEnabled = hasSel;
        }

        private async Task PreviewSelected()
        {
            if (selectedIndex < 0 || selectedIndex >= devices.Count || onPreview == null) return;
            var target = devices[selectedIndex];
            previewBtn.IsEnabled = false;
            previewNote.Foreground = Theme.TextSecondary;
            previewNote.Text = "正在打开「" + target.name + "」并刷新状态…";
            try
            {
                var updated = await onPreview(target);
                if (updated != null && updated.Length > 0)
                {
                    int keepIndex = target.index;
                    devices = new List<Device>(updated);
                    selectedIndex = devices.FindIndex(d => d.index == keepIndex);
                    RenderItems();
                }
                previewNote.Foreground = Theme.PrtsCyan;
                previewNote.Text = "已打开「" + target.name + "」并刷新状态，确认后点右侧按钮继续。";
            }
            catch (Exception)
            {
                previewNote.Foreground = Theme.AlertRed;
                previewNote.Text = "未能自动打开该模拟器，请手动查看。";
            }
            finally
            {
                previewBtn.IsEnabled = (selectedIndex >= 0 && selectedIndex < devices.Count);
            }
        }
    }

    // Dark tactical 7-day execution log window
    internal sealed class HistoryWindow : Window
    {
        private readonly TextBox logBox;

        public HistoryWindow(Window owner, string initialText)
        {
            Title = "近七天执勤记录";
            Width = 680;
            Height = 490;
            MinWidth = 440;
            MinHeight = 300;
            WindowStartupLocation = owner != null && owner.IsVisible ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen;
            if (owner != null && owner.IsVisible) Owner = owner;

            var content = TacticalChrome.BuildFrame(this, "近七天执勤记录", "PRTS // 7-DAY LOG (UTC+8)", true, true, false);
            content.Margin = new Thickness(14);
            logBox = new TextBox {
                Text = initialText ?? "",
                IsReadOnly = true,
                TextWrapping = TextWrapping.Wrap,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Background = Theme.InsetBox,
                Foreground = Theme.TextPrimary,
                BorderBrush = Theme.InsetBorder,
                BorderThickness = new Thickness(1),
                FontFamily = Theme.MonoFont,
                FontSize = 12,
                Padding = new Thickness(10)
            };
            content.Children.Add(logBox);
        }

        public void UpdateReport(string text)
        {
            if (logBox.Text != text) logBox.Text = text ?? "";
        }
    }
}
