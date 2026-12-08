using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace MaaAutomatesDailies
{
    internal static class Theme
    {
        // Window & surface colors (Arknights Home Composition D palette)
        internal static readonly Color WindowOuterBorderColor = Color.FromRgb(0x2D, 0x32, 0x3A);
        internal static readonly Color DialogDarkBgColor = Color.FromRgb(0x1C, 0x1F, 0x24);

        // Stark cold-white hero slab
        internal static readonly Color HeroSlabColor = Color.FromRgb(0xF0, 0xF2, 0xF4);
        internal static readonly Color HeroSlabHoverColor = Color.FromRgb(0xFF, 0xFF, 0xFF);
        internal static readonly Color HeroSlabPressColor = Color.FromRgb(0xDF, 0xE3, 0xE8);
        internal static readonly Color HeroSlabDisabledColor = Color.FromRgb(0x3A, 0x40, 0x4A);
        internal static readonly Color HeroPrimaryTextColor = Color.FromRgb(0x18, 0x1B, 0x1F);
        internal static readonly Color HeroSecondaryTextColor = Color.FromRgb(0x65, 0x6D, 0x78);

        // Rhodes Island blue active slab
        internal static readonly Color RhodesBlueColor = Color.FromRgb(0x00, 0x98, 0xDC);
        internal static readonly Color RhodesBlueHoverColor = Color.FromRgb(0x0A, 0xA4, 0xE8);

        // Light silver secondary slab
        internal static readonly Color SilverSlabColor = Color.FromRgb(0xE3, 0xE6, 0xEA);
        internal static readonly Color SilverSlabHoverColor = Color.FromRgb(0xEE, 0xF0, 0xF3);
        internal static readonly Color SilverTextColor = Color.FromRgb(0x1E, 0x22, 0x27);

        // Matte charcoal slabs (no glowing borders)
        internal static readonly Color CharcoalMainColor = Color.FromRgb(0x28, 0x2D, 0x34);
        internal static readonly Color CharcoalAuxColor = Color.FromRgb(0x22, 0x26, 0x2C);
        internal static readonly Color CharcoalHoverColor = Color.FromRgb(0x2C, 0x31, 0x3A);
        internal static readonly Color CharcoalDoneStepColor = Color.FromRgb(0x25, 0x2A, 0x31);
        internal static readonly Color CharcoalPendingStepColor = Color.FromRgb(0x1F, 0x23, 0x29);
        internal static readonly Color InsetDarkColor = Color.FromRgb(0x15, 0x18, 0x1C);
        internal static readonly Color EmptyBarColor = Color.FromRgb(0x3A, 0x40, 0x4A);

        // Status accents
        internal static readonly Color AmberColor = Color.FromRgb(0xE5, 0xA9, 0x3B);
        internal static readonly Color AlertRedColor = Color.FromRgb(0xD9, 0x4A, 0x4A);
        internal static readonly Color AlertSoftTextColor = Color.FromRgb(0xE0, 0x7A, 0x7A);
        internal static readonly Color AlertPanelBgColor = Color.FromRgb(0x2B, 0x23, 0x26);
        internal static readonly Color CloseHoverRedColor = Color.FromRgb(0xC9, 0x3B, 0x3B);

        // Dark-surface typography
        internal static readonly Color TextPrimaryColor = Color.FromRgb(0xF3, 0xF5, 0xF7);
        internal static readonly Color TextSecondaryColor = Color.FromRgb(0x8B, 0x93, 0x9E);
        internal static readonly Color TextMutedColor = Color.FromRgb(0x63, 0x6B, 0x78);
        internal static readonly Color TextSubtleColor = Color.FromRgb(0x5F, 0x67, 0x73);

        // Frozen brushes
        internal static readonly SolidColorBrush WindowOuterBorder = Freeze(WindowOuterBorderColor);
        internal static readonly SolidColorBrush DialogDarkBg = Freeze(DialogDarkBgColor);

        internal static readonly SolidColorBrush HeroSlab = Freeze(HeroSlabColor);
        internal static readonly SolidColorBrush HeroSlabHover = Freeze(HeroSlabHoverColor);
        internal static readonly SolidColorBrush HeroSlabPress = Freeze(HeroSlabPressColor);
        internal static readonly SolidColorBrush HeroSlabDisabled = Freeze(HeroSlabDisabledColor);
        internal static readonly SolidColorBrush HeroPrimaryText = Freeze(HeroPrimaryTextColor);
        internal static readonly SolidColorBrush HeroSecondaryText = Freeze(HeroSecondaryTextColor);
        internal static readonly SolidColorBrush HeroWatermark = Freeze(Color.FromArgb(0x0E, 0x00, 0x00, 0x00));

        internal static readonly SolidColorBrush RhodesBlue = Freeze(RhodesBlueColor);
        internal static readonly SolidColorBrush RhodesBlueHover = Freeze(RhodesBlueHoverColor);
        internal static readonly SolidColorBrush RhodesSubText = Freeze(Color.FromArgb(0xDB, 0xFF, 0xFF, 0xFF));
        internal static readonly SolidColorBrush RhodesWatermark = Freeze(Color.FromArgb(0x1F, 0xFF, 0xFF, 0xFF));

        internal static readonly SolidColorBrush SilverSlab = Freeze(SilverSlabColor);
        internal static readonly SolidColorBrush SilverSlabHover = Freeze(SilverSlabHoverColor);
        internal static readonly SolidColorBrush SilverText = Freeze(SilverTextColor);

        internal static readonly SolidColorBrush CharcoalMain = Freeze(CharcoalMainColor);
        internal static readonly SolidColorBrush CharcoalAux = Freeze(CharcoalAuxColor);
        internal static readonly SolidColorBrush CharcoalHover = Freeze(CharcoalHoverColor);
        internal static readonly SolidColorBrush CharcoalDoneStep = Freeze(CharcoalDoneStepColor);
        internal static readonly SolidColorBrush CharcoalPendingStep = Freeze(CharcoalPendingStepColor);
        internal static readonly SolidColorBrush InsetDark = Freeze(InsetDarkColor);
        internal static readonly SolidColorBrush EmptyBar = Freeze(EmptyBarColor);

        internal static readonly SolidColorBrush Amber = Freeze(AmberColor);
        internal static readonly SolidColorBrush AlertRed = Freeze(AlertRedColor);
        internal static readonly SolidColorBrush AlertSoftText = Freeze(AlertSoftTextColor);
        internal static readonly SolidColorBrush AlertPanelBg = Freeze(AlertPanelBgColor);
        internal static readonly SolidColorBrush CloseHoverRed = Freeze(CloseHoverRedColor);

        internal static readonly SolidColorBrush TextPrimary = Freeze(TextPrimaryColor);
        internal static readonly SolidColorBrush TextSecondary = Freeze(TextSecondaryColor);
        internal static readonly SolidColorBrush TextMuted = Freeze(TextMutedColor);
        internal static readonly SolidColorBrush TextSubtle = Freeze(TextSubtleColor);
        internal static readonly SolidColorBrush DiagonalShimmer = Freeze(Color.FromArgb(0x0A, 0xFF, 0xFF, 0xFF));

        internal static readonly FontFamily UiFont = new FontFamily("Microsoft YaHei UI");
        internal static readonly FontFamily MonoFont = new FontFamily("Cascadia Mono, Consolas");
        internal static readonly FontFamily WatermarkFont = new FontFamily("Segoe UI Black, Arial Black, Arial");

        internal static readonly LinearGradientBrush WindowBgGradient = CreateWindowBgGradient();
        internal static readonly LinearGradientBrush BottomVignette = CreateBottomVignette();
        internal static readonly ImageSource AppWindowIcon = CreateAppWindowIcon();

        private static SolidColorBrush Freeze(Color c)
        {
            var b = new SolidColorBrush(c);
            b.Freeze();
            return b;
        }

        private static LinearGradientBrush CreateWindowBgGradient()
        {
            // 125 deg linear gradient: #1A1D21 (0%) -> #20242A (58%) -> #1B1E23 (100%)
            var brush = new LinearGradientBrush {
                StartPoint = new Point(0.15, 0.0),
                EndPoint = new Point(0.85, 1.0)
            };
            brush.GradientStops.Add(new GradientStop(Color.FromRgb(0x1A, 0x1D, 0x21), 0.0));
            brush.GradientStops.Add(new GradientStop(Color.FromRgb(0x20, 0x24, 0x2A), 0.58));
            brush.GradientStops.Add(new GradientStop(Color.FromRgb(0x1B, 0x1E, 0x23), 1.0));
            brush.Freeze();
            return brush;
        }

        private static LinearGradientBrush CreateBottomVignette()
        {
            var brush = new LinearGradientBrush {
                StartPoint = new Point(0.5, 0.0),
                EndPoint = new Point(0.5, 1.0)
            };
            brush.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 0x00, 0x00, 0x00), 0.65));
            brush.GradientStops.Add(new GradientStop(Color.FromArgb(0x22, 0x00, 0x00, 0x00), 1.0));
            brush.Freeze();
            return brush;
        }

        internal static DropShadowEffect TileShadow()
        {
            var fx = new DropShadowEffect {
                Color = Colors.Black,
                BlurRadius = 18,
                ShadowDepth = 6,
                Direction = 270,
                Opacity = 0.26
            };
            fx.Freeze();
            return fx;
        }

        // Scheme 1 icon as WPF DrawingImage (matches windows/mad.ico 64x64 spec)
        internal static ImageSource CreateAppWindowIcon()
        {
            var group = new DrawingGroup();
            var baseRect = new RectangleGeometry(new Rect(0, 0, 64, 64), 13, 13);
            baseRect.Freeze();
            group.Children.Add(new GeometryDrawing(Freeze(Color.FromRgb(0x1C, 0x20, 0x26)), null, baseRect));

            // Left Rhodes Island blue bar x=0..4, y=14..50
            var blueBar = new RectangleGeometry(new Rect(0, 14, 4, 36));
            blueBar.Freeze();
            group.Children.Add(new GeometryDrawing(RhodesBlue, null, blueBar));

            // Centered closed sharp cold-white polygon M (flat top shoulders, flat feet, sharp center V)
            var mGeo = new StreamGeometry();
            using (var ctx = mGeo.Open())
            {
                ctx.BeginFigure(new Point(14.75, 47.25), true, true);
                ctx.LineTo(new Point(14.75, 16.75), true, false);
                ctx.LineTo(new Point(20.1, 16.75), true, false);
                ctx.LineTo(new Point(33.0, 29.65), true, false);
                ctx.LineTo(new Point(45.9, 16.75), true, false);
                ctx.LineTo(new Point(51.25, 16.75), true, false);
                ctx.LineTo(new Point(51.25, 47.25), true, false);
                ctx.LineTo(new Point(46.75, 47.25), true, false);
                ctx.LineTo(new Point(46.75, 24.45), true, false);
                ctx.LineTo(new Point(33.0, 38.2), true, false);
                ctx.LineTo(new Point(19.25, 24.45), true, false);
                ctx.LineTo(new Point(19.25, 47.25), true, false);
            }
            mGeo.Freeze();
            group.Children.Add(new GeometryDrawing(HeroSlab, null, mGeo));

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
                Background = InsetDark,
                BorderBrush = WindowOuterBorder,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(9, 6, 9, 6)
            };
        }

        internal static TextBox DarkTextBox(bool readOnly = false)
        {
            return new TextBox {
                Background = InsetDark,
                Foreground = TextPrimary,
                CaretBrush = RhodesBlue,
                SelectionBrush = RhodesBlue,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(8, 6, 8, 6),
                FontFamily = UiFont,
                FontSize = 12,
                IsReadOnly = readOnly,
                VerticalContentAlignment = VerticalAlignment.Center
            };
        }

        internal static CheckBox DarkCheckBox(string text, Brush foreground = null)
        {
            return new CheckBox {
                Content = new TextBlock {
                    Text = text,
                    Foreground = foreground ?? TextSecondary,
                    FontFamily = UiFont,
                    FontSize = 11.5,
                    TextWrapping = TextWrapping.Wrap,
                    VerticalAlignment = VerticalAlignment.Center
                },
                Foreground = foreground ?? TextSecondary,
                VerticalContentAlignment = VerticalAlignment.Center,
                Cursor = System.Windows.Input.Cursors.Hand
            };
        }
    }
    // The paged window (v0.19): night background, cyan for go/done, amber for wait, coral for errors.
    internal static class Ui
    {
        // Thin vertical scrollbars for every window: a quiet bar that brightens under the mouse, no
        // arrows, and no bar at all when there is nothing to scroll. Horizontal bars keep the default.
        private const string ThinScrollBarXaml =
            "<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' " +
            "xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='ScrollBar'>" +
            "<Style.Triggers><Trigger Property='Orientation' Value='Vertical'>" +
            "<Setter Property='Width' Value='10'/><Setter Property='MinWidth' Value='10'/>" +
            "<Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ScrollBar'>" +
            "<Grid Background='Transparent'><Track x:Name='PART_Track' IsDirectionReversed='True'>" +
            "<Track.DecreaseRepeatButton><RepeatButton Command='ScrollBar.PageUpCommand' Opacity='0' Focusable='False'/></Track.DecreaseRepeatButton>" +
            "<Track.IncreaseRepeatButton><RepeatButton Command='ScrollBar.PageDownCommand' Opacity='0' Focusable='False'/></Track.IncreaseRepeatButton>" +
            "<Track.Thumb><Thumb x:Name='Thumb'><Thumb.Template><ControlTemplate TargetType='Thumb'>" +
            "<Border x:Name='Bar' CornerRadius='3' Margin='3,2' Background='{IDLE}'/>" +
            "<ControlTemplate.Triggers>" +
            "<Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Bar' Property='Background' Value='{HOVER}'/></Trigger>" +
            "<Trigger Property='IsDragging' Value='True'><Setter TargetName='Bar' Property='Background' Value='{HOVER}'/></Trigger>" +
            "</ControlTemplate.Triggers></ControlTemplate></Thumb.Template></Thumb></Track.Thumb>" +
            "</Track></Grid>" +
            "<ControlTemplate.Triggers><Trigger Property='IsEnabled' Value='False'>" +
            "<Setter TargetName='Thumb' Property='Visibility' Value='Hidden'/></Trigger></ControlTemplate.Triggers>" +
            "</ControlTemplate></Setter.Value></Setter>" +
            "</Trigger></Style.Triggers></Style>";

        // Call once per Application, before any window opens.
        internal static void InstallThinScrollBars(Application app)
        {
            string xaml = ThinScrollBarXaml.Replace("{IDLE}", Line2.Color.ToString()).Replace("{HOVER}", Ink3.Color.ToString());
            var style = (Style)System.Windows.Markup.XamlReader.Parse(xaml);
            app.Resources[typeof(System.Windows.Controls.Primitives.ScrollBar)] = style;
        }

        internal static readonly SolidColorBrush Bg = B(0x15, 0x19, 0x1D);
        internal static readonly SolidColorBrush Side = B(0x11, 0x14, 0x17);
        internal static readonly SolidColorBrush Card = B(0x1E, 0x23, 0x28);
        internal static readonly SolidColorBrush Card2 = B(0x25, 0x2A, 0x30);
        internal static readonly SolidColorBrush CardHover = B(0x2A, 0x30, 0x36);
        internal static readonly SolidColorBrush Line = B(0x2C, 0x32, 0x38);
        internal static readonly SolidColorBrush Line2 = B(0x36, 0x3D, 0x44);
        internal static readonly SolidColorBrush LineHover = B(0x4A, 0x52, 0x5A);
        internal static readonly SolidColorBrush Ink = B(0xE8, 0xEB, 0xEE);
        internal static readonly SolidColorBrush Ink2 = B(0xA9, 0xB0, 0xB8);
        internal static readonly SolidColorBrush Ink3 = B(0x8E, 0x96, 0x9F);
        internal static readonly SolidColorBrush Acc = B(0x3C, 0xC4, 0xD0);
        internal static readonly SolidColorBrush AccHi = B(0x6A, 0xD6, 0xDF);
        internal static readonly SolidColorBrush AccSoft = B(0x16, 0x3A, 0x3F);
        internal static readonly SolidColorBrush AccInk = B(0x8F, 0xE6, 0xED);
        internal static readonly SolidColorBrush OnAcc = B(0x0B, 0x12, 0x16);
        internal static readonly SolidColorBrush Warn = B(0xE0, 0xA3, 0x3A);
        internal static readonly SolidColorBrush WarnBg = B(0x2B, 0x24, 0x16);
        internal static readonly SolidColorBrush WarnLine = B(0x6B, 0x54, 0x26);
        internal static readonly SolidColorBrush WarnInk = B(0xF0, 0xC0, 0x70);
        internal static readonly SolidColorBrush Err = B(0xE2, 0x67, 0x5C);
        internal static readonly SolidColorBrush ErrBg = B(0x2E, 0x1C, 0x1B);
        internal static readonly SolidColorBrush ErrLine = B(0x6E, 0x36, 0x31);
        internal static readonly SolidColorBrush Knob = B(0xF2, 0xF4, 0xF5);
        internal static readonly FontFamily NumFont = new FontFamily("Segoe UI, Microsoft YaHei UI");

        private static SolidColorBrush B(byte r, byte g, byte b)
        {
            var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
            brush.Freeze();
            return brush;
        }

        internal static TextBlock Text(string text, double size, Brush color, bool bold = false)
        {
            return new TextBlock {
                Text = text ?? "", FontSize = size, Foreground = color, FontFamily = Theme.UiFont,
                FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, TextWrapping = TextWrapping.Wrap
            };
        }

        internal static TextBlock H1(string text) { return Text(text, 28, Ink, true); }
        internal static TextBlock H2(string text) { return Text(text, 21, Ink, true); }
        internal static TextBlock H3(string text) { return Text(text, 16, Ink, true); }
        internal static TextBlock Sub(string text) { return Text(text, 14, Ink2); }
        internal static TextBlock Lbl(string text) { return Text(text, 13, Ink3); }

        internal static TextBlock Tag(string text, Brush color)
        {
            var t = Text(text, 13, color);
            t.FontWeight = FontWeights.Medium;
            return t;
        }

        // A card: kind is "", "warn" or "err". Children stack with 12 DIP gaps.
        internal static Border CardBox(StackPanel body, string kind = "", double padding = 20)
        {
            return new Border {
                Background = kind == "warn" ? WarnBg : kind == "err" ? ErrBg : Card,
                BorderBrush = kind == "warn" ? WarnLine : kind == "err" ? ErrLine : Line,
                BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12),
                Padding = new Thickness(padding), Child = body
            };
        }

        internal static StackPanel Stack(double gap, params UIElement[] children)
        {
            var panel = new GapStack { Gap = gap };
            foreach (var child in children) if (child != null) panel.Children.Add(child);
            return panel;
        }

        internal static WrapPanel Row(params UIElement[] children)
        {
            var row = new WrapPanel { Orientation = Orientation.Horizontal };
            foreach (var child in children)
            {
                if (child == null) continue;
                var fe = child as FrameworkElement;
                if (fe != null) fe.Margin = new Thickness(0, 0, 10, 8);
                row.Children.Add(child);
            }
            return row;
        }

        // A plain text box in the window's colors.
        internal static void StyleField(Control box)
        {
            box.Background = Side;
            box.Foreground = Ink;
            box.BorderBrush = Line2;
            box.BorderThickness = new Thickness(1);
            box.Padding = new Thickness(10, 8, 10, 8);
            box.FontFamily = Theme.UiFont;
            box.FontSize = 14;
            box.VerticalContentAlignment = VerticalAlignment.Center;
            var text = box as TextBox;
            if (text != null) { text.CaretBrush = Acc; text.SelectionBrush = Acc; }
        }
    }

    // A vertical stack with a fixed gap between visible children.
    internal sealed class GapStack : StackPanel
    {
        internal double Gap { get; set; }

        protected override Size MeasureOverride(Size constraint)
        {
            bool first = true;
            foreach (UIElement child in Children)
            {
                var fe = child as FrameworkElement;
                if (fe == null || child.Visibility == Visibility.Collapsed) continue;
                if (fe.Tag as string != "keep-margin")
                    fe.Margin = new Thickness(fe.Margin.Left, first ? 0 : Gap, fe.Margin.Right, 0);
                first = false;
            }
            return base.MeasureOverride(constraint);
        }
    }
}

