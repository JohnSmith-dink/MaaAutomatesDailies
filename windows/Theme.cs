using System;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MaaAutomatesDailies
{
    internal static class Theme
    {
        // Color tokens (Arknights PRTS Industrial Tactical Palette)
        internal static readonly Color TitleBarDarkColor = Color.FromRgb(0x0B, 0x0B, 0x0D);
        internal static readonly Color TitleBarBorderColor = Color.FromRgb(0x26, 0x27, 0x2B);
        internal static readonly Color ChassisDarkColor = Color.FromRgb(0x14, 0x14, 0x16);
        internal static readonly Color ModulePlateColor = Color.FromRgb(0x1B, 0x1C, 0x20);
        internal static readonly Color ModuleBorderColor = Color.FromRgb(0x2E, 0x30, 0x36);
        internal static readonly Color SelectedPlateColor = Color.FromRgb(0x20, 0x23, 0x29);
        internal static readonly Color InsetBoxColor = Color.FromRgb(0x12, 0x13, 0x16);
        internal static readonly Color InsetBorderColor = Color.FromRgb(0x28, 0x2A, 0x30);

        internal static readonly Color ActionSlabColor = Color.FromRgb(0xF2, 0xF2, 0xF3);
        internal static readonly Color ActionSlabHoverColor = Color.FromRgb(0xFF, 0xFF, 0xFF);
        internal static readonly Color ActionSlabPressColor = Color.FromRgb(0xDC, 0xDC, 0xE0);
        internal static readonly Color ActionSlabDisabledColor = Color.FromRgb(0x3F, 0x3F, 0x46);

        internal static readonly Color PrtsCyanColor = Color.FromRgb(0x00, 0xB2, 0xFF);
        internal static readonly Color PrtsCyanDeepColor = Color.FromRgb(0x00, 0x88, 0xCC);
        internal static readonly Color OriginiumYellowColor = Color.FromRgb(0xFF, 0xD4, 0x00);
        internal static readonly Color AlertRedColor = Color.FromRgb(0xFF, 0x3B, 0x30);
        internal static readonly Color CloseHoverRedColor = Color.FromRgb(0xDC, 0x26, 0x26);

        internal static readonly Color AlertPlateColor = Color.FromRgb(0x1D, 0x15, 0x17);
        internal static readonly Color AlertBorderColor = Color.FromRgb(0x52, 0x25, 0x29);
        internal static readonly Color WarnPlateColor = Color.FromRgb(0x1F, 0x1B, 0x12);
        internal static readonly Color WarnBorderColor = Color.FromRgb(0x5A, 0x48, 0x16);

        internal static readonly Color TextPrimaryColor = Color.FromRgb(0xF4, 0xF4, 0xF5);
        internal static readonly Color TextSecondaryColor = Color.FromRgb(0xA1, 0xA1, 0xAA);
        internal static readonly Color TextMutedColor = Color.FromRgb(0x71, 0x71, 0x7A);
        internal static readonly Color TextDimColor = Color.FromRgb(0x52, 0x52, 0x5B);
        internal static readonly Color TextDarkColor = Color.FromRgb(0x11, 0x11, 0x13);
        internal static readonly Color AlertTitleColor = Color.FromRgb(0xFE, 0xCA, 0xCA);
        internal static readonly Color AlertBodyColor = Color.FromRgb(0xD4, 0xD4, 0xD8);

        // Frozen SolidColorBrushes
        internal static readonly SolidColorBrush TitleBarDark = Freeze(TitleBarDarkColor);
        internal static readonly SolidColorBrush TitleBarBorder = Freeze(TitleBarBorderColor);
        internal static readonly SolidColorBrush ChassisDark = Freeze(ChassisDarkColor);
        internal static readonly SolidColorBrush ModulePlate = Freeze(ModulePlateColor);
        internal static readonly SolidColorBrush ModuleBorder = Freeze(ModuleBorderColor);
        internal static readonly SolidColorBrush SelectedPlate = Freeze(SelectedPlateColor);
        internal static readonly SolidColorBrush InsetBox = Freeze(InsetBoxColor);
        internal static readonly SolidColorBrush InsetBorder = Freeze(InsetBorderColor);

        internal static readonly SolidColorBrush ActionSlab = Freeze(ActionSlabColor);
        internal static readonly SolidColorBrush ActionSlabHover = Freeze(ActionSlabHoverColor);
        internal static readonly SolidColorBrush ActionSlabPress = Freeze(ActionSlabPressColor);
        internal static readonly SolidColorBrush ActionSlabDisabled = Freeze(ActionSlabDisabledColor);

        internal static readonly SolidColorBrush PrtsCyan = Freeze(PrtsCyanColor);
        internal static readonly SolidColorBrush PrtsCyanDeep = Freeze(PrtsCyanDeepColor);
        internal static readonly SolidColorBrush PrtsCyanSoft = Freeze(Color.FromArgb(0x22, 0x00, 0xB2, 0xFF));
        internal static readonly SolidColorBrush PrtsCyanWire = Freeze(Color.FromArgb(0x73, 0x00, 0xB2, 0xFF));
        internal static readonly SolidColorBrush OriginiumYellow = Freeze(OriginiumYellowColor);
        internal static readonly SolidColorBrush AlertRed = Freeze(AlertRedColor);
        internal static readonly SolidColorBrush AlertRedWire = Freeze(Color.FromArgb(0x73, 0xFF, 0x3B, 0x30));
        internal static readonly SolidColorBrush CloseHoverRed = Freeze(CloseHoverRedColor);

        internal static readonly SolidColorBrush AlertPlate = Freeze(AlertPlateColor);
        internal static readonly SolidColorBrush AlertBorder = Freeze(AlertBorderColor);
        internal static readonly SolidColorBrush WarnPlate = Freeze(WarnPlateColor);
        internal static readonly SolidColorBrush WarnBorder = Freeze(WarnBorderColor);

        internal static readonly SolidColorBrush TextPrimary = Freeze(TextPrimaryColor);
        internal static readonly SolidColorBrush TextSecondary = Freeze(TextSecondaryColor);
        internal static readonly SolidColorBrush TextMuted = Freeze(TextMutedColor);
        internal static readonly SolidColorBrush TextDim = Freeze(TextDimColor);
        internal static readonly SolidColorBrush TextDark = Freeze(TextDarkColor);
        internal static readonly SolidColorBrush AlertTitle = Freeze(AlertTitleColor);
        internal static readonly SolidColorBrush AlertBody = Freeze(AlertBodyColor);
        internal static readonly SolidColorBrush WatermarkBrush = Freeze(Color.FromArgb(0x07, 0xFF, 0xFF, 0xFF));
        internal static readonly SolidColorBrush HoverPlate = Freeze(Color.FromRgb(0x25, 0x27, 0x2E));

        internal static readonly FontFamily UiFont = new FontFamily("Microsoft YaHei UI");
        internal static readonly FontFamily MonoFont = new FontFamily("Cascadia Mono, Consolas");

        internal static readonly DrawingBrush TacticalGridBrush = CreateTacticalGridBrush();
        internal static readonly DrawingBrush HazardBrush = CreateHazardBrush();
        internal static readonly DrawingBrush TrackStripeBrush = CreateTrackStripeBrush();
        internal static readonly ImageSource AppWindowIcon = CreateAppWindowIcon();

        private static SolidColorBrush Freeze(Color c)
        {
            var b = new SolidColorBrush(c);
            b.Freeze();
            return b;
        }

        private static DrawingBrush CreateTacticalGridBrush()
        {
            var group = new DrawingGroup();
            group.Children.Add(new GeometryDrawing(ChassisDark, null, new RectangleGeometry(new Rect(0, 0, 24, 24))));
            var pen = new Pen(Freeze(Color.FromArgb(0x08, 0xFF, 0xFF, 0xFF)), 1.0);
            pen.Freeze();
            var lines = new GeometryGroup();
            lines.Children.Add(new LineGeometry(new Point(0, 23.5), new Point(24, 23.5)));
            lines.Children.Add(new LineGeometry(new Point(23.5, 0), new Point(23.5, 24)));
            group.Children.Add(new GeometryDrawing(null, pen, lines));
            var brush = new DrawingBrush(group) {
                TileMode = TileMode.Tile,
                Viewport = new Rect(0, 0, 24, 24),
                ViewportUnits = BrushMappingMode.Absolute
            };
            brush.Freeze();
            return brush;
        }

        private static DrawingBrush CreateHazardBrush()
        {
            var group = new DrawingGroup();
            var darkBg = Freeze(Color.FromRgb(0x1F, 0x14, 0x16));
            group.Children.Add(new GeometryDrawing(darkBg, null, new RectangleGeometry(new Rect(0, 0, 12, 12))));
            var stripe = new StreamGeometry();
            using (var ctx = stripe.Open())
            {
                ctx.BeginFigure(new Point(0, 12), true, true);
                ctx.LineTo(new Point(6, 12), true, false);
                ctx.LineTo(new Point(12, 6), true, false);
                ctx.LineTo(new Point(12, 0), true, false);
                ctx.BeginFigure(new Point(0, 0), true, true);
                ctx.LineTo(new Point(6, 0), true, false);
                ctx.LineTo(new Point(0, 6), true, false);
            }
            stripe.Freeze();
            group.Children.Add(new GeometryDrawing(AlertRed, null, stripe));
            var brush = new DrawingBrush(group) {
                TileMode = TileMode.Tile,
                Viewport = new Rect(0, 0, 12, 12),
                ViewportUnits = BrushMappingMode.Absolute
            };
            brush.Freeze();
            return brush;
        }

        private static DrawingBrush CreateTrackStripeBrush()
        {
            var group = new DrawingGroup();
            var bg = Freeze(Color.FromRgb(0x18, 0x1A, 0x1E));
            var fg = Freeze(Color.FromRgb(0x1E, 0x20, 0x24));
            group.Children.Add(new GeometryDrawing(bg, null, new RectangleGeometry(new Rect(0, 0, 10, 10))));
            var stripe = new StreamGeometry();
            using (var ctx = stripe.Open())
            {
                ctx.BeginFigure(new Point(0, 10), true, true);
                ctx.LineTo(new Point(5, 10), true, false);
                ctx.LineTo(new Point(10, 5), true, false);
                ctx.LineTo(new Point(10, 0), true, false);
                ctx.BeginFigure(new Point(0, 0), true, true);
                ctx.LineTo(new Point(5, 0), true, false);
                ctx.LineTo(new Point(0, 5), true, false);
            }
            stripe.Freeze();
            group.Children.Add(new GeometryDrawing(fg, null, stripe));
            var brush = new DrawingBrush(group) {
                TileMode = TileMode.Tile,
                Viewport = new Rect(0, 0, 10, 10),
                ViewportUnits = BrushMappingMode.Absolute
            };
            brush.Freeze();
            return brush;
        }

        internal static ImageSource CreateAppWindowIcon()
        {
            // Render crisp vector Originium Rhombus Armor Plate as WPF DrawingImage (matches mad.ico)
            var group = new DrawingGroup();
            // Outer octagonal chamfer plate (0..64)
            var plate = new StreamGeometry();
            using (var ctx = plate.Open())
            {
                ctx.BeginFigure(new Point(15, 3), true, true);
                ctx.LineTo(new Point(61, 3), true, false);
                ctx.LineTo(new Point(61, 49), true, false);
                ctx.LineTo(new Point(49, 61), true, false);
                ctx.LineTo(new Point(3, 61), true, false);
                ctx.LineTo(new Point(3, 15), true, false);
            }
            plate.Freeze();
            var steelPen = new Pen(Freeze(Color.FromRgb(0x36, 0x39, 0x42)), 2.0);
            steelPen.Freeze();
            group.Children.Add(new GeometryDrawing(Freeze(Color.FromRgb(0x14, 0x15, 0x18)), steelPen, plate));

            // Top-left cyan corner guard
            var guard = new StreamGeometry();
            using (var ctx = guard.Open())
            {
                ctx.BeginFigure(new Point(3, 25), false, false);
                ctx.LineTo(new Point(3, 15), true, false);
                ctx.LineTo(new Point(15, 3), true, false);
                ctx.LineTo(new Point(25, 3), true, false);
            }
            guard.Freeze();
            var guardPen = new Pen(PrtsCyan, 3.0);
            guardPen.Freeze();
            group.Children.Add(new GeometryDrawing(null, guardPen, guard));

            // Center 45-deg rhombus wireframe + 10% cyan fill
            var rh = new StreamGeometry();
            using (var ctx = rh.Open())
            {
                ctx.BeginFigure(new Point(32, 11), true, true);
                ctx.LineTo(new Point(53, 32), true, false);
                ctx.LineTo(new Point(32, 53), true, false);
                ctx.LineTo(new Point(11, 32), true, false);
            }
            rh.Freeze();
            var rhPen = new Pen(PrtsCyan, 2.2);
            rhPen.Freeze();
            group.Children.Add(new GeometryDrawing(Freeze(Color.FromArgb(0x1A, 0x00, 0xB2, 0xFF)), rhPen, rh));

            // Crisp pure white checkmark
            var ck = new StreamGeometry();
            using (var ctx = ck.Open())
            {
                ctx.BeginFigure(new Point(19, 33), false, false);
                ctx.LineTo(new Point(29, 43), true, false);
                ctx.LineTo(new Point(48, 21), true, false);
            }
            ck.Freeze();
            var ckPen = new Pen(Brushes.White, 4.2) { StartLineCap = PenLineCap.Square, EndLineCap = PenLineCap.Square };
            ckPen.Freeze();
            group.Children.Add(new GeometryDrawing(null, ckPen, ck));

            // Bottom-right yellow anchor square
            group.Children.Add(new GeometryDrawing(OriginiumYellow, null, new RectangleGeometry(new Rect(45, 45, 8, 8))));

            var img = new DrawingImage(group);
            img.Freeze();
            return img;
        }

        internal static ToolTip DarkToolTip(string text)
        {
            return new ToolTip {
                Content = new TextBlock {
                    Text = text,
                    Foreground = TextPrimary,
                    FontFamily = UiFont,
                    FontSize = 12,
                    TextWrapping = TextWrapping.Wrap,
                    MaxWidth = 280
                },
                Background = InsetBox,
                BorderBrush = PrtsCyan,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(8, 5, 8, 5)
            };
        }

        internal static TextBox DarkTextBox(bool readOnly = false)
        {
            return new TextBox {
                Background = InsetBox,
                Foreground = TextPrimary,
                CaretBrush = PrtsCyan,
                SelectionBrush = PrtsCyanDeep,
                BorderBrush = ModuleBorder,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(7, 5, 7, 5),
                FontFamily = UiFont,
                FontSize = 12,
                IsReadOnly = readOnly,
                VerticalContentAlignment = VerticalAlignment.Center
            };
        }

        internal static CheckBox DarkCheckBox(string text)
        {
            var cb = new CheckBox {
                Content = new TextBlock {
                    Text = text,
                    Foreground = TextSecondary,
                    FontFamily = UiFont,
                    FontSize = 12,
                    VerticalAlignment = VerticalAlignment.Center
                },
                Foreground = TextSecondary,
                VerticalContentAlignment = VerticalAlignment.Center,
                Cursor = System.Windows.Input.Cursors.Hand
            };
            return cb;
        }
    }
}
