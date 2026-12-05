using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

namespace MaaAutomatesDailies
{
    internal enum ChamferCorner
    {
        None,
        TopRight,
        BottomRight,
        TopLeftBottomRight
    }

    internal sealed class ChamferPlate : ContentControl
    {
        public ChamferCorner Chamfer { get; set; }
        public double ChamferSize { get; set; }
        public Brush PlateBackground { get; set; }
        public Brush PlateBorderBrush { get; set; }
        public double PlateBorderThickness { get; set; }
        public Brush LeftAccentBrush { get; set; }
        public double LeftAccentWidth { get; set; }
        public bool TopHazardStripe { get; set; }
        public Brush TopAccentBrush { get; set; }
        public double TopAccentHeight { get; set; }

        public ChamferPlate()
        {
            Chamfer = ChamferCorner.TopRight;
            ChamferSize = 11.0;
            PlateBackground = Theme.ModulePlate;
            PlateBorderBrush = Theme.ModuleBorder;
            PlateBorderThickness = 1.0;
            LeftAccentWidth = 0.0;
            TopAccentHeight = 0.0;
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;
        }

        private StreamGeometry BuildGeometry(double w, double h, double inset)
        {
            double c = Math.Min(ChamferSize, Math.Min(w, h) * 0.45);
            double x0 = inset, y0 = inset, x1 = Math.Max(inset, w - inset), y1 = Math.Max(inset, h - inset);
            var g = new StreamGeometry();
            using (var ctx = g.Open())
            {
                if (Chamfer == ChamferCorner.TopRight)
                {
                    ctx.BeginFigure(new Point(x0, y0), true, true);
                    ctx.LineTo(new Point(x1 - c, y0), true, false);
                    ctx.LineTo(new Point(x1, y0 + c), true, false);
                    ctx.LineTo(new Point(x1, y1), true, false);
                    ctx.LineTo(new Point(x0, y1), true, false);
                }
                else if (Chamfer == ChamferCorner.BottomRight)
                {
                    ctx.BeginFigure(new Point(x0, y0), true, true);
                    ctx.LineTo(new Point(x1, y0), true, false);
                    ctx.LineTo(new Point(x1, y1 - c), true, false);
                    ctx.LineTo(new Point(x1 - c, y1), true, false);
                    ctx.LineTo(new Point(x0, y1), true, false);
                }
                else if (Chamfer == ChamferCorner.TopLeftBottomRight)
                {
                    ctx.BeginFigure(new Point(x0 + c, y0), true, true);
                    ctx.LineTo(new Point(x1, y0), true, false);
                    ctx.LineTo(new Point(x1, y1 - c), true, false);
                    ctx.LineTo(new Point(x1 - c, y1), true, false);
                    ctx.LineTo(new Point(x0, y1), true, false);
                    ctx.LineTo(new Point(x0, y0 + c), true, false);
                }
                else
                {
                    ctx.BeginFigure(new Point(x0, y0), true, true);
                    ctx.LineTo(new Point(x1, y0), true, false);
                    ctx.LineTo(new Point(x1, y1), true, false);
                    ctx.LineTo(new Point(x0, y1), true, false);
                }
            }
            g.Freeze();
            return g;
        }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;
            if (w <= 1 || h <= 1) return;
            var fillGeo = BuildGeometry(w, h, 0.0);
            dc.DrawGeometry(PlateBackground, null, fillGeo);

            dc.PushClip(fillGeo);
            if (TopHazardStripe)
            {
                dc.DrawRectangle(Theme.HazardBrush, null, new Rect(0, 0, w, 6.0));
            }
            if (TopAccentBrush != null && TopAccentHeight > 0)
            {
                dc.DrawRectangle(TopAccentBrush, null, new Rect(0, 0, w, TopAccentHeight));
            }
            if (LeftAccentBrush != null && LeftAccentWidth > 0)
            {
                dc.DrawRectangle(LeftAccentBrush, null, new Rect(0, 0, LeftAccentWidth, h));
            }
            dc.Pop();

            if (PlateBorderBrush != null && PlateBorderThickness > 0)
            {
                var strokeGeo = BuildGeometry(w, h, 0.5);
                var pen = new Pen(PlateBorderBrush, PlateBorderThickness);
                pen.Freeze();
                dc.DrawGeometry(null, pen, strokeGeo);
            }
        }
    }

    // Iconic Arknights bright-white chamfered action slab with offset wireframe hover animation
    internal sealed class SlabButton : Border
    {
        public event RoutedEventHandler Click;

        private readonly TextBlock titleBlock;
        private readonly TextBlock subBlock;
        private readonly TextBlock arrowBlock;
        private readonly ChamferPlate facePlate;
        private readonly ChamferPlate wireFrame;
        private readonly TranslateTransform wireShift;
        private bool isPressed;
        private Brush accentBarBrush;
        private Brush wireBaseBrush;
        private Brush wireHoverBrush;

        public string TitleText
        {
            get { return titleBlock.Text; }
            set { titleBlock.Text = value ?? ""; }
        }

        public string SubtitleText
        {
            get { return subBlock.Text; }
            set
            {
                subBlock.Text = value ?? "";
                subBlock.Visibility = String.IsNullOrEmpty(value) ? Visibility.Collapsed : Visibility.Visible;
            }
        }

        public SlabButton(string title, string subtitle, Brush accentBar = null)
        {
            accentBarBrush = accentBar ?? Theme.PrtsCyan;
            bool isAlert = (accentBar == Theme.AlertRed);
            wireBaseBrush = isAlert ? Theme.AlertRedWire : Theme.PrtsCyanWire;
            wireHoverBrush = isAlert ? Theme.AlertRed : Theme.PrtsCyan;

            Background = Brushes.Transparent;
            Cursor = Cursors.Hand;
            Padding = new Thickness(0, 0, 5, 5);
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;

            var grid = new Grid();

            // Offset (+4, +4) wireframe shadow behind the main slab
            wireShift = new TranslateTransform(4.0, 4.0);
            wireFrame = new ChamferPlate {
                Chamfer = ChamferCorner.BottomRight,
                ChamferSize = 11.0,
                PlateBackground = Brushes.Transparent,
                PlateBorderBrush = wireBaseBrush,
                PlateBorderThickness = 1.0,
                RenderTransform = wireShift,
                IsHitTestVisible = false
            };
            grid.Children.Add(wireFrame);

            // Main bright-white chamfered slab
            facePlate = new ChamferPlate {
                Chamfer = ChamferCorner.BottomRight,
                ChamferSize = 11.0,
                PlateBackground = Theme.ActionSlab,
                PlateBorderBrush = Brushes.Transparent,
                PlateBorderThickness = 0.0,
                LeftAccentBrush = accentBarBrush,
                LeftAccentWidth = 5.0
            };

            var inner = new Grid { Margin = new Thickness(15, 8, 13, 8) };
            inner.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            inner.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var textStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            titleBlock = new TextBlock {
                Text = title ?? "",
                Foreground = Theme.TextDark,
                FontFamily = Theme.UiFont,
                FontSize = 14.5,
                FontWeight = FontWeights.Bold
            };
            subBlock = new TextBlock {
                Text = subtitle ?? "",
                Foreground = Theme.TextDim,
                FontFamily = Theme.MonoFont,
                FontSize = 9.5,
                FontWeight = FontWeights.Bold,
                Margin = new Thickness(0, 1, 0, 0),
                Visibility = String.IsNullOrEmpty(subtitle) ? Visibility.Collapsed : Visibility.Visible
            };
            textStack.Children.Add(titleBlock);
            textStack.Children.Add(subBlock);
            Grid.SetColumn(textStack, 0);
            inner.Children.Add(textStack);

            arrowBlock = new TextBlock {
                Text = "▸",
                Foreground = isAlert ? Theme.AlertRed : Theme.PrtsCyanDeep,
                FontFamily = Theme.UiFont,
                FontSize = 16,
                FontWeight = FontWeights.Bold,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(10, 0, 0, 0)
            };
            Grid.SetColumn(arrowBlock, 1);
            inner.Children.Add(arrowBlock);

            facePlate.Content = inner;
            grid.Children.Add(facePlate);
            Child = grid;

            IsEnabledChanged += delegate { UpdateVisualState(); };
            MouseEnter += delegate { AnimateWire(true); UpdateVisualState(); };
            MouseLeave += delegate { isPressed = false; AnimateWire(false); UpdateVisualState(); };
            MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) {
                if (!IsEnabled) return;
                isPressed = true;
                CaptureMouse();
                UpdateVisualState();
                e.Handled = true;
            };
            MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e) {
                if (!isPressed) return;
                isPressed = false;
                ReleaseMouseCapture();
                UpdateVisualState();
                if (IsEnabled && IsMouseOver && Click != null)
                    Click(this, new RoutedEventArgs());
                e.Handled = true;
            };
        }

        public void SetAccent(Brush accentBar)
        {
            accentBarBrush = accentBar ?? Theme.PrtsCyan;
            bool isAlert = (accentBar == Theme.AlertRed);
            wireBaseBrush = isAlert ? Theme.AlertRedWire : Theme.PrtsCyanWire;
            wireHoverBrush = isAlert ? Theme.AlertRed : Theme.PrtsCyan;
            facePlate.LeftAccentBrush = accentBarBrush;
            arrowBlock.Foreground = isAlert ? Theme.AlertRed : Theme.PrtsCyanDeep;
            UpdateVisualState();
        }

        private void AnimateWire(bool hover)
        {
            double target = hover ? 1.5 : 4.0;
            var anim = new DoubleAnimation(target, TimeSpan.FromMilliseconds(120));
            wireShift.BeginAnimation(TranslateTransform.XProperty, anim);
            wireShift.BeginAnimation(TranslateTransform.YProperty, anim);
            wireFrame.PlateBorderBrush = hover ? wireHoverBrush : wireBaseBrush;
            wireFrame.InvalidateVisual();
        }

        private void UpdateVisualState()
        {
            if (!IsEnabled)
            {
                facePlate.PlateBackground = Theme.ActionSlabDisabled;
                titleBlock.Foreground = Theme.TextMuted;
                subBlock.Foreground = Theme.TextDim;
                arrowBlock.Foreground = Theme.TextMuted;
            }
            else if (isPressed)
            {
                facePlate.PlateBackground = Theme.ActionSlabPress;
                titleBlock.Foreground = Theme.TextDark;
                subBlock.Foreground = Theme.TextDim;
            }
            else if (IsMouseOver)
            {
                facePlate.PlateBackground = Theme.ActionSlabHover;
                titleBlock.Foreground = Theme.TextDark;
                subBlock.Foreground = Theme.TextDim;
            }
            else
            {
                facePlate.PlateBackground = Theme.ActionSlab;
                titleBlock.Foreground = Theme.TextDark;
                subBlock.Foreground = Theme.TextDim;
            }
            facePlate.InvalidateVisual();
        }
    }

    // Dark industrial secondary button (0px sharp or chamfered)
    internal sealed class TacticalButton : Border
    {
        public event RoutedEventHandler Click;

        private readonly ChamferPlate plate;
        private readonly TextBlock label;
        private bool isPressed;

        public string Text
        {
            get { return label.Text; }
            set { label.Text = value ?? ""; }
        }

        public TacticalButton(string text, double chamferSize = 7.0)
        {
            Background = Brushes.Transparent;
            Cursor = Cursors.Hand;
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;

            plate = new ChamferPlate {
                Chamfer = chamferSize > 0 ? ChamferCorner.BottomRight : ChamferCorner.None,
                ChamferSize = chamferSize,
                PlateBackground = Theme.ModulePlate,
                PlateBorderBrush = Theme.ModuleBorder,
                PlateBorderThickness = 1.0
            };

            label = new TextBlock {
                Text = text ?? "",
                Foreground = Theme.TextPrimary,
                FontFamily = Theme.UiFont,
                FontSize = 12.5,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(14, 7, 14, 7)
            };
            plate.Content = label;
            Child = plate;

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

        private void UpdateVisual()
        {
            if (!IsEnabled)
            {
                plate.PlateBackground = Theme.InsetBox;
                plate.PlateBorderBrush = Theme.InsetBorder;
                label.Foreground = Theme.TextDim;
            }
            else if (isPressed)
            {
                plate.PlateBackground = Theme.SelectedPlate;
                plate.PlateBorderBrush = Theme.PrtsCyan;
                label.Foreground = Theme.TextPrimary;
            }
            else if (IsMouseOver)
            {
                plate.PlateBackground = Theme.HoverPlate;
                plate.PlateBorderBrush = Theme.PrtsCyan;
                label.Foreground = Brushes.White;
            }
            else
            {
                plate.PlateBackground = Theme.ModulePlate;
                plate.PlateBorderBrush = Theme.ModuleBorder;
                label.Foreground = Theme.TextPrimary;
            }
            plate.InvalidateVisual();
        }
    }

    internal enum RhombusState
    {
        Pending,
        Active,
        Done
    }

    // 45-degree Originium diamond indicator
    internal sealed class RhombusIndicator : Grid
    {
        private readonly Rectangle diamond;
        private readonly DropShadowEffect glow;

        public RhombusIndicator(double size = 10.0)
        {
            Width = size + 6;
            Height = size + 6;
            glow = new DropShadowEffect { Color = Theme.OriginiumYellowColor, BlurRadius = 10, ShadowDepth = 0, Opacity = 0.0 };
            diamond = new Rectangle {
                Width = size,
                Height = size,
                Fill = Brushes.Transparent,
                Stroke = Theme.TextDim,
                StrokeThickness = 1.5,
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = new RotateTransform(45),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Effect = glow
            };
            Children.Add(diamond);
        }

        public void SetState(RhombusState state)
        {
            diamond.BeginAnimation(UIElement.OpacityProperty, null);
            diamond.Opacity = 1.0;
            if (state == RhombusState.Done)
            {
                diamond.Fill = Theme.PrtsCyan;
                diamond.Stroke = Theme.PrtsCyan;
                glow.Color = Theme.PrtsCyanColor;
                glow.Opacity = 0.55;
            }
            else if (state == RhombusState.Active)
            {
                diamond.Fill = Theme.OriginiumYellow;
                diamond.Stroke = Theme.OriginiumYellow;
                glow.Color = Theme.OriginiumYellowColor;
                glow.Opacity = 0.85;
                var pulse = new DoubleAnimation(1.0, 0.45, TimeSpan.FromMilliseconds(750)) {
                    AutoReverse = true,
                    RepeatBehavior = RepeatBehavior.Forever
                };
                diamond.BeginAnimation(UIElement.OpacityProperty, pulse);
            }
            else
            {
                diamond.Fill = Theme.ChassisDark;
                diamond.Stroke = Theme.TextDim;
                glow.Opacity = 0.0;
            }
        }
    }

    // Striped dark rail + cyan gradient + 3px glowing white leading edge
    internal sealed class LaserProgressBar : Border
    {
        private readonly Grid track;
        private readonly Border fillBar;
        private readonly Border sweepBar;
        private readonly TranslateTransform sweepShift;
        private bool indeterminate = true;
        private double currentPercent;

        public LaserProgressBar()
        {
            Height = 10;
            Background = Theme.TrackStripeBrush;
            BorderBrush = Theme.InsetBorder;
            BorderThickness = new Thickness(1);
            ClipToBounds = true;

            track = new Grid();
            var grad = new LinearGradientBrush(
                Color.FromRgb(0x00, 0x77, 0xCC),
                Theme.PrtsCyanColor,
                new Point(0, 0.5),
                new Point(1, 0.5));
            grad.Freeze();

            fillBar = new Border {
                HorizontalAlignment = HorizontalAlignment.Left,
                Background = grad,
                Width = 0,
                Visibility = Visibility.Collapsed
            };
            fillBar.Child = new Border {
                Width = 3,
                HorizontalAlignment = HorizontalAlignment.Right,
                Background = Brushes.White,
                Effect = new DropShadowEffect { Color = Colors.White, BlurRadius = 6, ShadowDepth = 0, Opacity = 0.9 }
            };
            track.Children.Add(fillBar);

            sweepShift = new TranslateTransform(0, 0);
            sweepBar = new Border {
                HorizontalAlignment = HorizontalAlignment.Left,
                Width = 110,
                Background = grad,
                RenderTransform = sweepShift
            };
            sweepBar.Child = new Border {
                Width = 3,
                HorizontalAlignment = HorizontalAlignment.Right,
                Background = Brushes.White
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
            if (!indeterminate && ActualWidth > 2)
            {
                fillBar.Width = Math.Max(0, (ActualWidth - 2) * currentPercent / 100.0);
            }
            else if (indeterminate)
            {
                StartSweepIfNeeded();
            }
        }

        private void StartSweepIfNeeded()
        {
            if (!indeterminate || ActualWidth <= 10) return;
            var anim = new DoubleAnimation(-110, ActualWidth + 10, TimeSpan.FromMilliseconds(1400)) {
                RepeatBehavior = RepeatBehavior.Forever
            };
            sweepShift.BeginAnimation(TranslateTransform.XProperty, anim);
        }
    }

    // Dark tactical HH:mm stepper (replaces white WinForms DateTimePicker)
    internal sealed class TacticalTimePicker : Border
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

        public TacticalTimePicker()
        {
            Background = Theme.InsetBox;
            BorderBrush = Theme.InsetBorder;
            BorderThickness = new Thickness(1);
            Padding = new Thickness(6, 2, 6, 2);
            VerticalAlignment = VerticalAlignment.Center;

            var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            hourText = MakeDigitText();
            minuteText = MakeDigitText();

            row.Children.Add(MakeStepperColumn(hourText, 1, 0));
            row.Children.Add(new TextBlock {
                Text = ":",
                Foreground = Theme.OriginiumYellow,
                FontFamily = Theme.MonoFont,
                FontSize = 15,
                FontWeight = FontWeights.Bold,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(4, -2, 4, 0)
            });
            row.Children.Add(MakeStepperColumn(minuteText, 0, 5));

            Child = row;
            RefreshDisplay();
        }

        private static TextBlock MakeDigitText()
        {
            return new TextBlock {
                Foreground = Theme.OriginiumYellow,
                FontFamily = Theme.MonoFont,
                FontSize = 15,
                FontWeight = FontWeights.Bold,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                MinWidth = 24,
                TextAlignment = TextAlignment.Center
            };
        }

        private StackPanel MakeStepperColumn(TextBlock display, int dHour, int dMin)
        {
            var col = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var btns = new StackPanel { Orientation = Orientation.Vertical, Margin = new Thickness(3, 0, 0, 0) };
            btns.Children.Add(MakeMiniStepButton("▲", delegate { Adjust(dHour, dMin); }));
            btns.Children.Add(MakeMiniStepButton("▼", delegate { Adjust(-dHour, -dMin); }));
            col.Children.Add(display);
            col.Children.Add(btns);
            display.MouseWheel += delegate(object s, MouseWheelEventArgs e) {
                if (!IsEnabled) return;
                Adjust(e.Delta > 0 ? dHour : -dHour, e.Delta > 0 ? dMin : -dMin);
                e.Handled = true;
            };
            return col;
        }

        private Border MakeMiniStepButton(string glyph, Action onClick)
        {
            var tb = new TextBlock {
                Text = glyph,
                Foreground = Theme.TextSecondary,
                FontSize = 7,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            var b = new Border {
                Width = 14,
                Height = 11,
                Background = Theme.ModulePlate,
                BorderBrush = Theme.ModuleBorder,
                BorderThickness = new Thickness(0.5),
                Cursor = Cursors.Hand,
                Child = tb
            };
            b.MouseEnter += delegate { b.BorderBrush = Theme.PrtsCyan; tb.Foreground = Theme.PrtsCyan; };
            b.MouseLeave += delegate { b.BorderBrush = Theme.ModuleBorder; tb.Foreground = Theme.TextSecondary; };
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

    // Dark PRTS Blueprint Schematic for State D-1 In-Window Login Guide (zero official art)
    internal sealed class ArknightsHomeBlueprint : Grid
    {
        public ArknightsHomeBlueprint()
        {
            RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var frame = new Border {
                Background = Theme.InsetBox,
                BorderBrush = Theme.ModuleBorder,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(8),
                MinHeight = 136
            };

            var layout = new Grid();
            layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(14) });
            layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            // Top bar icons & currencies placeholder
            var topBar = new Grid { Margin = new Thickness(0, 0, 0, 6) };
            var leftIcons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left };
            for (int i = 0; i < 4; i++)
                leftIcons.Children.Add(new Border { Width = 10, Height = 8, Background = Theme.ModuleBorder, Margin = new Thickness(0, 0, 4, 0) });
            var rightIcons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            for (int i = 0; i < 3; i++)
                rightIcons.Children.Add(new Border { Width = 24, Height = 8, Background = Theme.ModuleBorder, Margin = new Thickness(4, 0, 0, 0) });
            topBar.Children.Add(leftIcons);
            topBar.Children.Add(rightIcons);
            Grid.SetRow(topBar, 0);
            layout.Children.Add(topBar);

            // Body: Left dashed assistant operator box, Right Terminal + 2x2 menu tiles
            var body = new Grid();
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4, GridUnitType.Star) });
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6, GridUnitType.Star) });

            var opBorder = new Grid { Margin = new Thickness(0, 0, 8, 0) };
            opBorder.Children.Add(new Rectangle {
                Stroke = Theme.TextDim,
                StrokeThickness = 1,
                StrokeDashArray = new DoubleCollection { 4, 3 },
                Fill = Theme.ModulePlate
            });
            opBorder.Children.Add(new TextBlock {
                Text = "助理干员",
                Foreground = Theme.TextMuted,
                FontFamily = Theme.UiFont,
                FontSize = 10,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            });
            Grid.SetColumn(opBorder, 0);
            body.Children.Add(opBorder);

            var rightCol = new Grid();
            rightCol.RowDefinitions.Add(new RowDefinition { Height = new GridLength(42) });
            rightCol.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            // Glowing bright-white chamfered "终 端 ← 停在此页" card
            var terminal = new ChamferPlate {
                Chamfer = ChamferCorner.BottomRight,
                ChamferSize = 8,
                PlateBackground = Theme.ActionSlab,
                PlateBorderBrush = Theme.PrtsCyan,
                PlateBorderThickness = 1,
                LeftAccentBrush = Theme.PrtsCyan,
                LeftAccentWidth = 4,
                Margin = new Thickness(0, 0, 0, 6),
                Effect = new DropShadowEffect { Color = Theme.PrtsCyanColor, BlurRadius = 10, ShadowDepth = 0, Opacity = 0.45 }
            };
            var termInner = new Grid { Margin = new Thickness(10, 0, 8, 0) };
            termInner.Children.Add(new TextBlock {
                Text = "终 端",
                Foreground = Theme.TextDark,
                FontFamily = Theme.UiFont,
                FontSize = 13,
                FontWeight = FontWeights.Bold,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Left
            });
            termInner.Children.Add(new TextBlock {
                Text = "← 停在此页",
                Foreground = Theme.PrtsCyanDeep,
                FontFamily = Theme.UiFont,
                FontSize = 9.5,
                FontWeight = FontWeights.Bold,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Right
            });
            terminal.Content = termInner;
            Grid.SetRow(terminal, 0);
            rightCol.Children.Add(terminal);

            // 2x2 dark tiles: 编队 / 干员 / 采购 / 基建
            var tiles = new Grid();
            tiles.ColumnDefinitions.Add(new ColumnDefinition());
            tiles.ColumnDefinitions.Add(new ColumnDefinition());
            tiles.RowDefinitions.Add(new RowDefinition());
            tiles.RowDefinitions.Add(new RowDefinition());
            string[,] names = new string[,] { { "编队", "干员" }, { "采购", "基建" } };
            for (int r = 0; r < 2; r++)
            {
                for (int c = 0; c < 2; c++)
                {
                    var cell = new Border {
                        Background = Theme.ModulePlate,
                        BorderBrush = Theme.ModuleBorder,
                        BorderThickness = new Thickness(1),
                        Margin = new Thickness(c == 1 ? 4 : 0, r == 1 ? 4 : 0, 0, 0),
                        Child = new TextBlock {
                            Text = names[r, c],
                            Foreground = Theme.TextMuted,
                            FontFamily = Theme.UiFont,
                            FontSize = 9.5,
                            HorizontalAlignment = HorizontalAlignment.Center,
                            VerticalAlignment = VerticalAlignment.Center
                        }
                    };
                    Grid.SetRow(cell, r);
                    Grid.SetColumn(cell, c);
                    tiles.Children.Add(cell);
                }
            }
            Grid.SetRow(tiles, 1);
            rightCol.Children.Add(tiles);

            Grid.SetColumn(rightCol, 1);
            body.Children.Add(rightCol);
            Grid.SetRow(body, 1);
            layout.Children.Add(body);
            frame.Child = layout;
            Grid.SetRow(frame, 0);
            Children.Add(frame);

            // Bottom Originium-yellow daytime theme banner
            var themeHint = new Border {
                Background = Theme.WarnPlate,
                BorderBrush = Theme.WarnBorder,
                BorderThickness = new Thickness(1, 0, 1, 1),
                Padding = new Thickness(8, 5, 8, 5),
                Child = new TextBlock {
                    Text = "游戏内首页请保持默认浅色（日间）主题",
                    Foreground = Theme.OriginiumYellow,
                    FontFamily = Theme.UiFont,
                    FontSize = 10.5,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    TextWrapping = TextWrapping.Wrap
                }
            };
            Grid.SetRow(themeHint, 1);
            Children.Add(themeHint);
        }
    }
}
