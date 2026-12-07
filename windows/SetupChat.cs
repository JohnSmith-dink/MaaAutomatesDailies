using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace MaaAutomatesDailies
{
    // First-run guide drawn as a chat: MAD's messages appear one by one (typing dots, then a
    // bubble), status cards update in place, and choices sit in one list panel at the bottom.
    // No text input: every answer is a choice.

    internal sealed class SetupOption
    {
        internal readonly string Key;
        internal readonly string Label;
        internal readonly string Note;
        internal readonly bool Recommended;

        internal SetupOption(string key, string label, string note = null, bool recommended = false)
        {
            Key = key;
            Label = label;
            Note = note;
            Recommended = recommended;
        }
    }

    internal static class ChatColors
    {
        internal static readonly SolidColorBrush BotBubble = Freeze(0x26, 0x2C, 0x32);
        internal static readonly SolidColorBrush Card = Freeze(0x1E, 0x23, 0x28);
        internal static readonly SolidColorBrush CardHover = Freeze(0x25, 0x2A, 0x30);
        internal static readonly SolidColorBrush Line = Freeze(0x36, 0x3D, 0x44);
        internal static readonly SolidColorBrush RowLine = Freeze(0x2C, 0x32, 0x38);
        internal static readonly SolidColorBrush Busy = Freeze(0x2A, 0x7F, 0x88);
        internal static readonly SolidColorBrush Wait = Freeze(0x4A, 0x52, 0x5A);
        internal static readonly SolidColorBrush RecommendBg = Freeze(0x16, 0x3A, 0x3F);
        internal static readonly SolidColorBrush RecommendText = Freeze(0x8F, 0xE6, 0xED);

        private static SolidColorBrush Freeze(byte r, byte g, byte b)
        {
            var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
            brush.Freeze();
            return brush;
        }
    }

    internal sealed class StatusCard : Border
    {
        private sealed class Row
        {
            internal Ellipse Dot;
            internal TextBlock Note;
            internal TextBlock Percent;
            internal Grid Bar;
        }

        private readonly Dictionary<string, Row> rows = new Dictionary<string, Row>();

        internal StatusCard(params string[] keyAndName)
        {
            Background = ChatColors.Card;
            BorderBrush = ChatColors.Line;
            BorderThickness = new Thickness(1);
            CornerRadius = new CornerRadius(14);
            Padding = new Thickness(18, 4, 18, 4);
            MaxWidth = 520;
            HorizontalAlignment = HorizontalAlignment.Left;
            var list = new StackPanel();
            for (int i = 0; i + 1 < keyAndName.Length; i += 2)
            {
                var row = new Row();
                var block = new StackPanel { Margin = new Thickness(0, 12, 0, 12) };
                var line = new Grid();
                line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
                line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.Dot = new Ellipse { Width = 10, Height = 10, Fill = ChatColors.Wait, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 6, 0, 0) };
                line.Children.Add(row.Dot);
                var text = new StackPanel();
                text.Children.Add(new TextBlock { Text = keyAndName[i + 1], Foreground = Theme.TextPrimary, FontFamily = Theme.UiFont, FontSize = 14, FontWeight = FontWeights.SemiBold });
                row.Note = new TextBlock { Text = "等待中", Foreground = Theme.TextMuted, FontFamily = Theme.UiFont, FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) };
                text.Children.Add(row.Note);
                Grid.SetColumn(text, 1);
                line.Children.Add(text);
                row.Percent = new TextBlock { Foreground = Theme.TextSecondary, FontFamily = Theme.UiFont, FontSize = 12, Visibility = Visibility.Collapsed, Margin = new Thickness(12, 2, 0, 0) };
                Grid.SetColumn(row.Percent, 2);
                line.Children.Add(row.Percent);
                block.Children.Add(line);
                row.Bar = new Grid { Height = 4, Margin = new Thickness(24, 10, 0, 0), Visibility = Visibility.Collapsed };
                row.Bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0, GridUnitType.Star) });
                row.Bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(100, GridUnitType.Star) });
                var fill = new Border { Background = Theme.RhodesBlue, CornerRadius = new CornerRadius(2) };
                var rest = new Border { Background = ChatColors.RowLine, CornerRadius = new CornerRadius(2) };
                Grid.SetColumn(rest, 1);
                row.Bar.Children.Add(fill);
                row.Bar.Children.Add(rest);
                block.Children.Add(row.Bar);
                if (i > 0) list.Children.Add(new Border { Height = 1, Background = ChatColors.RowLine });
                list.Children.Add(block);
                rows[keyAndName[i]] = row;
            }
            Child = list;
        }

        internal bool Has(string key) { return rows.ContainsKey(key); }

        internal void Set(string key, string state, string note, int percent = -1)
        {
            Row row;
            if (!rows.TryGetValue(key, out row)) return;
            if (state != null)
            {
                row.Dot.Fill = state == "ok" ? Theme.RhodesBlue : state == "busy" ? ChatColors.Busy
                    : state == "user" ? Theme.Amber : state == "fail" ? Theme.AlertRed : ChatColors.Wait;
                row.Note.Foreground = state == "fail" ? Theme.AlertSoftText : state == "user" ? Theme.Amber
                    : state == "ok" ? Theme.TextSecondary : Theme.TextMuted;
                if (state != "busy") percent = -1;
            }
            if (note != null) row.Note.Text = note;
            bool show = percent >= 0;
            row.Percent.Visibility = row.Bar.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            if (show)
            {
                percent = Math.Min(100, percent);
                row.Percent.Text = percent + "%";
                row.Bar.ColumnDefinitions[0].Width = new GridLength(percent, GridUnitType.Star);
                row.Bar.ColumnDefinitions[1].Width = new GridLength(100 - percent, GridUnitType.Star);
            }
        }
    }

    internal sealed class SetupChatView : Grid
    {
        private readonly ScrollViewer scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        private readonly StackPanel log = new StackPanel { Margin = new Thickness(28, 24, 28, 12), MaxWidth = 720 };
        private readonly Border options = new Border { Margin = new Thickness(28, 8, 28, 20), MaxWidth = 720, Visibility = Visibility.Collapsed };
        private Task tail = Task.FromResult(true);
        private string lastWho = "";
        private int generation;
        private int askCount;
        private int dismissedUpTo;
        private TaskCompletionSource<SetupOption> pending;

        internal SetupChatView()
        {
            RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            scroll.Content = log;
            Children.Add(scroll);
            Grid.SetRow(options, 1);
            Children.Add(options);
        }

        internal void Reset()
        {
            generation++;
            log.Children.Clear();
            options.Child = null;
            options.Visibility = Visibility.Collapsed;
            tail = Task.FromResult(true);
            lastWho = "";
        }

        // Messages are queued so cards and choices always appear after what was said before them.
        internal Task Say(params string[] lines)
        {
            tail = SayAfter(tail, lines, generation);
            return tail;
        }

        internal Task<StatusCard> Card(params string[] keyAndName)
        {
            var card = new StatusCard(keyAndName);
            var shown = ShowAfter(tail, card, generation);
            tail = shown;
            return shown;
        }

        internal Task<string> Ask(params SetupOption[] choices)
        {
            var answer = AskAfter(tail, choices, generation, ++askCount);
            tail = answer;
            return answer;
        }

        // Withdraw any open or queued choice (e.g. "我登录好了" once the home screen is seen). The ask returns null.
        internal void Dismiss()
        {
            dismissedUpTo = askCount;
            if (pending != null) pending.TrySetResult(null);
        }

        internal void Me(string text)
        {
            Add(Bubble(text, true), "me");
        }

        private async Task SayAfter(Task previous, string[] lines, int gen)
        {
            await previous;
            foreach (string line in lines)
            {
                if (gen != generation) return;
                var typing = Typing();
                Add(typing, "bot");
                await Task.Delay(Math.Min(1600, 500 + line.Length * 16));
                if (gen != generation) return;
                log.Children.Remove(typing);
                Add(Bubble(line, false), "bot");
                await Task.Delay(260);
            }
        }

        private async Task<StatusCard> ShowAfter(Task previous, StatusCard card, int gen)
        {
            await previous;
            if (gen != generation) return card;
            await Task.Delay(380);
            Add(card, "card");
            await Task.Delay(260);
            return card;
        }

        private async Task<string> AskAfter(Task previous, SetupOption[] choices, int gen, int id)
        {
            await previous;
            if (id <= dismissedUpTo || gen != generation) return null;
            var picked = new TaskCompletionSource<SetupOption>();
            pending = picked;
            options.Child = OptionList(choices, picked);
            options.Visibility = Visibility.Visible;
            Pop(options, false);
            ScrollToEnd();
            var choice = await picked.Task;
            if (pending == picked) pending = null;
            options.Child = null;
            options.Visibility = Visibility.Collapsed;
            if (choice == null) return null;
            if (gen == generation) Me(choice.Label);
            return choice.Key;
        }

        private void Add(FrameworkElement element, string who)
        {
            // Consecutive bubbles from one side stay tight; a change of speaker gets a gap.
            double gap = log.Children.Count == 0 ? 0 : (who != lastWho || who == "card" ? 14 : 3);
            element.Margin = new Thickness(element.Margin.Left, gap, element.Margin.Right, 0);
            lastWho = who;
            log.Children.Add(element);
            Pop(element, who == "me");
            ScrollToEnd();
        }

        private void ScrollToEnd()
        {
            Dispatcher.BeginInvoke((Action)(() => scroll.ScrollToEnd()), System.Windows.Threading.DispatcherPriority.Loaded);
        }

        private static void Pop(FrameworkElement element, bool fromRight)
        {
            var scale = new ScaleTransform(0.92, 0.92);
            element.RenderTransformOrigin = new Point(fromRight ? 1 : 0, 1);
            element.RenderTransform = scale;
            element.Opacity = 0;
            var ease = new BackEase { Amplitude = 0.35, EasingMode = EasingMode.EaseOut };
            var time = TimeSpan.FromMilliseconds(260);
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1, time) { EasingFunction = ease });
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1, time) { EasingFunction = ease });
            element.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(160)));
        }

        private static Border Bubble(string text, bool mine)
        {
            return new Border {
                Background = mine ? Theme.RhodesBlue : ChatColors.BotBubble,
                CornerRadius = mine ? new CornerRadius(18, 18, 6, 18) : new CornerRadius(18, 18, 18, 6),
                Padding = new Thickness(14, 8, 14, 8),
                MaxWidth = 480,
                HorizontalAlignment = mine ? HorizontalAlignment.Right : HorizontalAlignment.Left,
                Child = new TextBlock { Text = text, Foreground = mine ? Brushes.White : Theme.TextPrimary, FontFamily = Theme.UiFont, FontSize = 14, TextWrapping = TextWrapping.Wrap, LineHeight = 21 }
            };
        }

        private static Border Typing()
        {
            var dots = new StackPanel { Orientation = Orientation.Horizontal, Height = 21, VerticalAlignment = VerticalAlignment.Center };
            for (int i = 0; i < 3; i++)
            {
                var dot = new Ellipse { Width = 7, Height = 7, Fill = Theme.TextSecondary, Margin = new Thickness(i == 0 ? 0 : 4, 7, 0, 7), Opacity = 0.35 };
                var blink = new DoubleAnimation(0.35, 1, TimeSpan.FromMilliseconds(420)) {
                    AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, BeginTime = TimeSpan.FromMilliseconds(i * 160)
                };
                dot.BeginAnimation(UIElement.OpacityProperty, blink);
                dots.Children.Add(dot);
            }
            return new Border {
                Background = ChatColors.BotBubble, CornerRadius = new CornerRadius(18, 18, 18, 6),
                Padding = new Thickness(14, 8, 14, 8), HorizontalAlignment = HorizontalAlignment.Left, Child = dots
            };
        }

        // One panel, one row per choice: name, optional "推荐" tag, a grey note; lines between rows.
        private static Border OptionList(SetupOption[] choices, TaskCompletionSource<SetupOption> picked)
        {
            var list = new StackPanel();
            KeyboardNavigation.SetDirectionalNavigation(list, KeyboardNavigationMode.Cycle);
            for (int i = 0; i < choices.Length; i++)
            {
                var choice = choices[i];
                double top = i == 0 ? 15 : 0, bottom = i == choices.Length - 1 ? 15 : 0;
                var title = new StackPanel { Orientation = Orientation.Horizontal };
                title.Children.Add(new TextBlock { Text = choice.Label, Foreground = Theme.TextPrimary, FontFamily = Theme.UiFont, FontSize = 14, FontWeight = FontWeights.SemiBold });
                if (choice.Recommended)
                    title.Children.Add(new Border {
                        Background = ChatColors.RecommendBg, CornerRadius = new CornerRadius(9), Padding = new Thickness(8, 1, 8, 1),
                        Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
                        Child = new TextBlock { Text = "推荐", Foreground = ChatColors.RecommendText, FontFamily = Theme.UiFont, FontSize = 11.5 }
                    });
                var body = new StackPanel();
                body.Children.Add(title);
                if (!String.IsNullOrEmpty(choice.Note))
                    body.Children.Add(new TextBlock { Text = choice.Note, Foreground = Theme.TextSecondary, FontFamily = Theme.UiFont, FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0) });
                var row = new Border {
                    Child = body, Padding = new Thickness(18, 12, 18, 12), Background = Brushes.Transparent, Cursor = Cursors.Hand,
                    BorderBrush = ChatColors.Line, BorderThickness = new Thickness(0, i == 0 ? 0 : 1, 0, 0), Focusable = true,
                    CornerRadius = new CornerRadius(top, top, bottom, bottom),
                    FocusVisualStyle = null
                };
                row.MouseEnter += delegate { row.Background = ChatColors.CardHover; };
                row.MouseLeave += delegate { if (!row.IsKeyboardFocused) row.Background = Brushes.Transparent; };
                row.GotKeyboardFocus += delegate { row.Background = ChatColors.CardHover; };
                row.LostKeyboardFocus += delegate { if (!row.IsMouseOver) row.Background = Brushes.Transparent; };
                row.MouseLeftButtonUp += delegate { picked.TrySetResult(choice); };
                row.KeyDown += delegate(object sender, KeyEventArgs e) {
                    if (e.Key == Key.Enter || e.Key == Key.Space) { picked.TrySetResult(choice); e.Handled = true; }
                };
                list.Children.Add(row);
            }
            return new Border {
                Background = ChatColors.Card, BorderBrush = ChatColors.Line, BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(16), ClipToBounds = true, Child = list
            };
        }
    }
}
