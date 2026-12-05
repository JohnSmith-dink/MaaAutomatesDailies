using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace MaaAutomatesDailies
{
    // Borderless stark cold-white hero slab (#F0F2F4) with 5 DIP left accent bar & subtle clipped watermark
    internal sealed class HeroSlabTile : Border
    {
        public event RoutedEventHandler Click;

        private readonly Border accentBar;
        private readonly TextBlock subtitleBlock;
        private readonly TextBlock titleBlock;
        private readonly TextBlock arrowBlock;
        private readonly TextBlock watermarkBlock;
        private bool isPressed;

        public string TitleText
        {
            get { return titleBlock.Text; }
            set { titleBlock.Text = value ?? ""; }
        }

        public string SubtitleText
        {
            get { return subtitleBlock.Text; }
            set
            {
                subtitleBlock.Text = value ?? "";
                subtitleBlock.Visibility = String.IsNullOrEmpty(value) ? Visibility.Collapsed : Visibility.Visible;
            }
        }

        public string WatermarkText
        {
            get { return watermarkBlock.Text; }
            set
            {
                watermarkBlock.Text = value ?? "";
                watermarkBlock.Visibility = String.IsNullOrEmpty(value) ? Visibility.Collapsed : Visibility.Visible;
            }
        }

        public HeroSlabTile(string title, string subtitle, string watermark, Brush accentBrush = null, double titleSize = 22.0)
        {
            Brush accent = accentBrush ?? Theme.RhodesBlue;

            Background = Theme.HeroSlab;
            BorderThickness = new Thickness(0);
            ClipToBounds = true;
            Cursor = Cursors.Hand;
            Effect = Theme.TileShadow();
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;

            var root = new Grid { ClipToBounds = true };

            // Clipped subtle sans-serif watermark in bottom-right (#0E000000)
            watermarkBlock = new TextBlock {
                Text = watermark ?? "",
                FontFamily = Theme.WatermarkFont,
                FontSize = 37,
                FontWeight = FontWeights.Black,
                Foreground = Theme.HeroWatermark,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, -4, -9),
                IsHitTestVisible = false,
                Visibility = String.IsNullOrEmpty(watermark) ? Visibility.Collapsed : Visibility.Visible
            };
            root.Children.Add(watermarkBlock);

            var layout = new Grid();
            layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(5) });
            layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            layout.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            accentBar = new Border { Background = accent };
            Grid.SetColumn(accentBar, 0);
            layout.Children.Add(accentBar);

            var textStack = new StackPanel {
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(16, 12, 10, 12)
            };
            subtitleBlock = new TextBlock {
                Text = subtitle ?? "",
                Foreground = Theme.HeroSecondaryText,
                FontFamily = Theme.UiFont,
                FontSize = 11.5,
                Margin = new Thickness(0, 0, 0, 3),
                Visibility = String.IsNullOrEmpty(subtitle) ? Visibility.Collapsed : Visibility.Visible
            };
            titleBlock = new TextBlock {
                Text = title ?? "",
                Foreground = Theme.HeroPrimaryText,
                FontFamily = Theme.UiFont,
                FontSize = titleSize,
                FontWeight = FontWeights.Bold
            };
            textStack.Children.Add(subtitleBlock);
            textStack.Children.Add(titleBlock);
            Grid.SetColumn(textStack, 1);
            layout.Children.Add(textStack);

            arrowBlock = new TextBlock {
                Text = "▸",
                Foreground = accent,
                FontFamily = Theme.UiFont,
                FontSize = titleSize >= 20 ? 20 : 16,
                FontWeight = FontWeights.Bold,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(4, 0, 16, 0)
            };
            Grid.SetColumn(arrowBlock, 2);
            layout.Children.Add(arrowBlock);

            root.Children.Add(layout);
            Child = root;

            IsEnabledChanged += delegate { UpdateVisual(); };
            MouseEnter += delegate { UpdateVisual(); };
            MouseLeave += delegate { isPressed = false; UpdateVisual(); };
            MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) {
                if (!IsEnabled) return;
                isPressed = true;
                CaptureMouse();
                UpdateVisual();
                e.Handled = true;
            };
            MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e) {
                if (!isPressed) return;
                isPressed = false;
                ReleaseMouseCapture();
                UpdateVisual();
                if (IsEnabled && IsMouseOver && Click != null)
                    Click(this, new RoutedEventArgs());
                e.Handled = true;
            };
        }

        public void SetAccent(Brush accentBrush)
        {
            Brush accent = accentBrush ?? Theme.RhodesBlue;
            accentBar.Background = accent;
            arrowBlock.Foreground = accent;
        }

        private void UpdateVisual()
        {
            if (!IsEnabled)
            {
                Background = Theme.HeroSlabDisabled;
                titleBlock.Foreground = Theme.TextSecondary;
                subtitleBlock.Foreground = Theme.TextMuted;
            }
            else if (isPressed)
            {
                Background = Theme.HeroSlabPress;
                titleBlock.Foreground = Theme.HeroPrimaryText;
                subtitleBlock.Foreground = Theme.HeroSecondaryText;
            }
            else if (IsMouseOver)
            {
                Background = Theme.HeroSlabHover;
                titleBlock.Foreground = Theme.HeroPrimaryText;
                subtitleBlock.Foreground = Theme.HeroSecondaryText;
            }
            else
            {
                Background = Theme.HeroSlab;
                titleBlock.Foreground = Theme.HeroPrimaryText;
                subtitleBlock.Foreground = Theme.HeroSecondaryText;
            }
        }
    }

    internal enum TileTone
    {
        Silver,
        CharcoalAux,
        CharcoalMain,
        RhodesBlue
    }

    // Borderless solid flat tile button (0px sharp, no glowing borders)
    internal sealed class SolidTileButton : Border
    {
        public event RoutedEventHandler Click;

        private readonly TextBlock label;
        private TileTone tone;
        private bool isPressed;

        public string Text
        {
            get { return label.Text; }
            set { label.Text = value ?? ""; }
        }

        public SolidTileButton(string text, TileTone tone = TileTone.CharcoalAux, bool elevated = false, HorizontalAlignment textAlign = HorizontalAlignment.Center)
        {
            this.tone = tone;
            BorderThickness = new Thickness(0);
            Cursor = Cursors.Hand;
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;
            if (elevated) Effect = Theme.TileShadow();

            label = new TextBlock {
                Text = text ?? "",
                FontFamily = Theme.UiFont,
                FontSize = 12.5,
                FontWeight = (tone == TileTone.Silver || tone == TileTone.RhodesBlue) ? FontWeights.SemiBold : FontWeights.Normal,
                HorizontalAlignment = textAlign,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(14, 9, 14, 9)
            };
            Child = label;
            UpdateVisual();

            IsEnabledChanged += delegate { UpdateVisual(); };
            MouseEnter += delegate { UpdateVisual(); };
            MouseLeave += delegate { isPressed = false; UpdateVisual(); };
            MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) {
                if (!IsEnabled) return;
                isPressed = true;
                CaptureMouse();
                UpdateVisual();
                e.Handled = true;
            };
            MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e) {
                if (!isPressed) return;
                isPressed = false;
                ReleaseMouseCapture();
                UpdateVisual();
                if (IsEnabled && IsMouseOver && Click != null)
                    Click(this, new RoutedEventArgs());
                e.Handled = true;
            };
        }

        public void SetTone(TileTone newTone)
        {
            tone = newTone;
            label.FontWeight = (tone == TileTone.Silver || tone == TileTone.RhodesBlue) ? FontWeights.SemiBold : FontWeights.Normal;
            UpdateVisual();
        }

        private void UpdateVisual()
        {
            if (!IsEnabled)
            {
                Background = Theme.CharcoalPendingStep;
                label.Foreground = Theme.TextMuted;
                return;
            }
            if (tone == TileTone.Silver)
            {
                Background = isPressed ? Theme.HeroSlabPress : (IsMouseOver ? Theme.SilverSlabHover : Theme.SilverSlab);
                label.Foreground = Theme.SilverText;
            }
            else if (tone == TileTone.RhodesBlue)
            {
                Background = IsMouseOver ? Theme.RhodesBlueHover : Theme.RhodesBlue;
                label.Foreground = Brushes.White;
            }
            else if (tone == TileTone.CharcoalMain)
            {
                Background = IsMouseOver ? Theme.CharcoalHover : Theme.CharcoalMain;
                label.Foreground = Theme.TextPrimary;
            }
            else
            {
                Background = IsMouseOver ? Theme.CharcoalHover : Theme.CharcoalAux;
                label.Foreground = IsMouseOver ? Theme.TextPrimary : Theme.TextSecondary;
            }
        }
    }

    // Clean 6 DIP flat solid progress bar (#0098DC on #282D34)
    internal sealed class FlatProgressBar : Border
    {
        private readonly Grid track;
        private readonly Border fillBar;
        private readonly Border sweepBar;
        private readonly TranslateTransform sweepShift;
        private bool indeterminate = true;
        private double currentPercent;

        public FlatProgressBar()
        {
            Height = 6;
            Background = Theme.CharcoalMain;
            BorderThickness = new Thickness(0);
            ClipToBounds = true;

            track = new Grid();
            fillBar = new Border {
                HorizontalAlignment = HorizontalAlignment.Left,
                Background = Theme.RhodesBlue,
                Width = 0,
                Visibility = Visibility.Collapsed
            };
            track.Children.Add(fillBar);

            sweepShift = new TranslateTransform(0, 0);
            sweepBar = new Border {
                HorizontalAlignment = HorizontalAlignment.Left,
                Width = 86,
                Background = Theme.RhodesBlue,
                RenderTransform = sweepShift
            };
            track.Children.Add(sweepBar);

            Child = track;
            SizeChanged += delegate { RefreshLayout(); };
            Loaded += delegate { StartSweepIfNeeded(); };
        }

        public void SetProgress(int percent)
        {
            if (percent < 0)
            {
                indeterminate = true;
                fillBar.Visibility = Visibility.Collapsed;
                sweepBar.Visibility = Visibility.Visible;
                StartSweepIfNeeded();
            }
            else
            {
                indeterminate = false;
                currentPercent = Math.Max(0, Math.Min(100, percent));
                sweepShift.BeginAnimation(TranslateTransform.XProperty, null);
                sweepBar.Visibility = Visibility.Collapsed;
                fillBar.Visibility = Visibility.Visible;
                RefreshLayout();
            }
        }

        private void RefreshLayout()
        {
            if (!indeterminate && ActualWidth > 0)
                fillBar.Width = Math.Max(0, ActualWidth * currentPercent / 100.0);
            else if (indeterminate)
                StartSweepIfNeeded();
        }

        private void StartSweepIfNeeded()
        {
            if (!indeterminate || ActualWidth <= 10) return;
            var anim = new DoubleAnimation(-86, ActualWidth + 10, TimeSpan.FromMilliseconds(1300)) {
                RepeatBehavior = RepeatBehavior.Forever
            };
            sweepShift.BeginAnimation(TranslateTransform.XProperty, anim);
        }
    }

    // Borderless compact dark HH:mm stepper
    internal sealed class CompactTimePicker : Border
    {
        public event EventHandler TimeChanged;

        private int hour = 12;
        private int minute = 30;
        private readonly TextBlock hourText;
        private readonly TextBlock minuteText;

        public string TimeString
        {
            get { return hour.ToString("00", CultureInfo.InvariantCulture) + ":" + minute.ToString("00", CultureInfo.InvariantCulture); }
            set
            {
                DateTime parsed;
                if (!String.IsNullOrWhiteSpace(value) &&
                    DateTime.TryParseExact(value.Trim(), "HH':'mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out parsed))
                {
                    hour = parsed.Hour;
                    minute = parsed.Minute;
                    RefreshDisplay();
                }
            }
        }

        public CompactTimePicker()
        {
            Background = Theme.InsetDark;
            BorderThickness = new Thickness(0);
            Padding = new Thickness(7, 3, 7, 3);
            VerticalAlignment = VerticalAlignment.Center;

            var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            hourText = MakeDigitText();
            minuteText = MakeDigitText();

            row.Children.Add(MakeStepperColumn(hourText, 1, 0));
            row.Children.Add(new TextBlock {
                Text = ":",
                Foreground = Theme.TextPrimary,
                FontFamily = Theme.MonoFont,
                FontSize = 15,
                FontWeight = FontWeights.Bold,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(3, -2, 3, 0)
            });
            row.Children.Add(MakeStepperColumn(minuteText, 0, 5));

            Child = row;
            RefreshDisplay();
        }

        private static TextBlock MakeDigitText()
        {
            return new TextBlock {
                Foreground = Theme.TextPrimary,
                FontFamily = Theme.MonoFont,
                FontSize = 15,
                FontWeight = FontWeights.Bold,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                MinWidth = 22,
                TextAlignment = TextAlignment.Center
            };
        }

        private StackPanel MakeStepperColumn(TextBlock display, int dHour, int dMin)
        {
            var col = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var btns = new StackPanel { Orientation = Orientation.Vertical, Margin = new Thickness(2, 0, 0, 0) };
            btns.Children.Add(MakeStepGlyph("▲", delegate { Adjust(dHour, dMin); }));
            btns.Children.Add(MakeStepGlyph("▼", delegate { Adjust(-dHour, -dMin); }));
            col.Children.Add(display);
            col.Children.Add(btns);
            display.MouseWheel += delegate(object s, MouseWheelEventArgs e) {
                if (!IsEnabled) return;
                Adjust(e.Delta > 0 ? dHour : -dHour, e.Delta > 0 ? dMin : -dMin);
                e.Handled = true;
            };
            return col;
        }

        private Border MakeStepGlyph(string glyph, Action onClick)
        {
            var tb = new TextBlock {
                Text = glyph,
                Foreground = Theme.TextSecondary,
                FontSize = 7,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            var b = new Border {
                Width = 14, Height = 10,
                Background = Theme.CharcoalAux,
                Cursor = Cursors.Hand,
                Child = tb
            };
            b.MouseEnter += delegate { b.Background = Theme.RhodesBlue; tb.Foreground = Brushes.White; };
            b.MouseLeave += delegate { b.Background = Theme.CharcoalAux; tb.Foreground = Theme.TextSecondary; };
            b.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) {
                if (IsEnabled) onClick();
                e.Handled = true;
            };
            return b;
        }

        private void Adjust(int dh, int dm)
        {
            hour = (hour + dh + 24) % 24;
            minute = (minute + dm + 60) % 60;
            RefreshDisplay();
            if (TimeChanged != null) TimeChanged(this, EventArgs.Empty);
        }

        private void RefreshDisplay()
        {
            hourText.Text = hour.ToString("00", CultureInfo.InvariantCulture);
            minuteText.Text = minute.ToString("00", CultureInfo.InvariantCulture);
        }
    }

    // Clean thumbnail schematic for State 4 (Wait Login) — zero official art
    internal sealed class CleanHomePreview : StackPanel
    {
        public CleanHomePreview()
        {
            var frame = new Border {
                Background = Theme.InsetDark,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(9),
                Height = 140
            };

            var body = new Grid();
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(42, GridUnitType.Star) });
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(58, GridUnitType.Star) });

            // Left dashed operator placeholder
            var opBox = new Grid();
            opBox.Children.Add(new Rectangle {
                Stroke = Theme.EmptyBar,
                StrokeThickness = 1,
                StrokeDashArray = new DoubleCollection { 4, 3 },
                Fill = Theme.CharcoalPendingStep
            });
            opBox.Children.Add(new TextBlock {
                Text = "角色立绘",
                Foreground = Theme.TextMuted,
                FontFamily = Theme.UiFont,
                FontSize = 10.5,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            });
            Grid.SetColumn(opBox, 0);
            body.Children.Add(opBox);

            // Right: #F0F2F4 Terminal block + 2x2 dark tiles
            var rightCol = new Grid();
            rightCol.RowDefinitions.Add(new RowDefinition { Height = new GridLength(46) });
            rightCol.RowDefinitions.Add(new RowDefinition { Height = new GridLength(5) });
            rightCol.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            var termTile = new Border { Background = Theme.HeroSlab };
            var termGrid = new Grid();
            termGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4) });
            termGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var tBar = new Border { Background = Theme.RhodesBlue };
            Grid.SetColumn(tBar, 0);
            termGrid.Children.Add(tBar);
            var tStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 6, 0) };
            tStack.Children.Add(new TextBlock {
                Text = "终 端",
                Foreground = Theme.HeroPrimaryText,
                FontFamily = Theme.UiFont,
                FontSize = 13,
                FontWeight = FontWeights.Bold
            });
            tStack.Children.Add(new TextBlock {
                Text = "停在此页",
                Foreground = Theme.RhodesBlue,
                FontFamily = Theme.UiFont,
                FontSize = 9.5,
                FontWeight = FontWeights.SemiBold
            });
            Grid.SetColumn(tStack, 1);
            termGrid.Children.Add(tStack);
            termTile.Child = termGrid;
            Grid.SetRow(termTile, 0);
            rightCol.Children.Add(termTile);

            var tiles = new Grid();
            tiles.ColumnDefinitions.Add(new ColumnDefinition());
            tiles.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4) });
            tiles.ColumnDefinitions.Add(new ColumnDefinition());
            tiles.RowDefinitions.Add(new RowDefinition());
            tiles.RowDefinitions.Add(new RowDefinition { Height = new GridLength(4) });
            tiles.RowDefinitions.Add(new RowDefinition());
            string[,] labels = new string[,] { { "编队", "干员" }, { "采购", "基建" } };
            for (int r = 0; r < 2; r++)
            {
                for (int c = 0; c < 2; c++)
                {
                    var cell = new Border {
                        Background = Theme.CharcoalMain,
                        Child = new TextBlock {
                            Text = labels[r, c],
                            Foreground = Theme.TextSecondary,
                            FontFamily = Theme.UiFont,
                            FontSize = 9.5,
                            HorizontalAlignment = HorizontalAlignment.Center,
                            VerticalAlignment = VerticalAlignment.Center
                        }
                    };
                    Grid.SetRow(cell, r * 2);
                    Grid.SetColumn(cell, c * 2);
                    tiles.Children.Add(cell);
                }
            }
            Grid.SetRow(tiles, 2);
            rightCol.Children.Add(tiles);

            Grid.SetColumn(rightCol, 2);
            body.Children.Add(rightCol);
            frame.Child = body;
            Children.Add(frame);

            // Warm amber daytime theme hint
            Children.Add(new TextBlock {
                Text = "请保持游戏默认的浅色首页主题",
                Foreground = Theme.Amber,
                FontFamily = Theme.UiFont,
                FontSize = 11,
                Margin = new Thickness(0, 7, 0, 0)
            });
        }
    }
}
