using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace MaaAutomatesDailies
{
    // The assistant at the bottom of 首页. agent/cli.py runs as one long-lived process:
    // a JSON line in per message, JSON lines out. Runs it asks for go through the same
    // one-off runs as the page buttons, so progress, stopping and history work as usual.
    internal sealed partial class LauncherWindow
    {
        private sealed class ChatMessage
        {
            internal bool Me;
            internal string Text;
            internal string ConfirmId;  // Set while the player still has to answer 确定 / 不用了.
            internal UIElement Buttons;  // Its 确定 / 不用了 row on screen, removed once answered.
        }

        private const string ChatGreeting = "想做什么直接说就行。比如“帮我清日常”“刷1-7用完理智”“领一下奖励”。";
        private readonly List<ChatMessage> chatMessages = new List<ChatMessage>();
        private readonly TextBox chatBox = new TextBox();
        private readonly TextBlock chatHint = Ui.Text("想做什么直接说，比如“刷1-7用完理智”“今天日常做完了吗”", 14, Ui.Ink3);
        private readonly Grid chatField = new Grid();
        private Process chatProcess;
        private bool chatOpen;
        private int chatUnread;         // Assistant messages that came while the chat was collapsed.
        private bool chatThinking;      // The model is being asked; shows 正在想….
        private bool chatRunPending;    // The run being started now was asked for in the chat.
        private const double ChatSheetMaxHeight = 420;
        private ContentControl chatSheetHost;  // Over the bottom of the page, just above the input bar.
        private StackPanel chatList;    // The open chat's bubbles, built by RenderChat.
        private int chatListCount;      // Messages chatList shows.
        private ScrollViewer chatLog;
        private UiButton chatReopen;    // 展开对话（…） above the input bar.
        private Border chatThinkingBubble;
        private static bool smokeTest;  // Off-screen smoke test: never start Python.

        private void InitChat()
        {
            chatMessages.Add(new ChatMessage { Text = ChatGreeting });
            Ui.StyleField(chatBox);
            chatBox.BorderThickness = new Thickness(0);
            chatBox.Background = System.Windows.Media.Brushes.Transparent;
            chatBox.VerticalContentAlignment = VerticalAlignment.Center;
            System.Windows.Automation.AutomationProperties.SetName(chatBox, "想做什么直接说");
            chatHint.IsHitTestVisible = false;
            chatHint.VerticalAlignment = VerticalAlignment.Center;
            chatHint.TextWrapping = TextWrapping.NoWrap;
            chatHint.Margin = new Thickness(10, 0, 0, 0);
            chatField.Children.Add(chatBox);
            chatField.Children.Add(chatHint);
            chatBox.TextChanged += delegate { chatHint.Visibility = chatBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed; };
            chatBox.PreviewKeyDown += (sender, e) => {
                if (e.Key == Key.Enter) { e.Handled = true; SendChat(); }
                else if (e.Key == Key.Escape && chatOpen) { e.Handled = true; CloseChat(); }
            };
            chatBox.GotKeyboardFocus += delegate { OpenChat(); };
            // A click while the box already has focus (after 收起 or Esc) gives no focus event.
            chatField.PreviewMouseLeftButtonDown += delegate { OpenChat(); };
        }

        private void OpenChat()
        {
            PrestartChat();
            if (chatOpen) return;
            chatOpen = true;
            chatUnread = 0;
            RenderChat();
            FocusChat();
        }

        // Python takes a few seconds to start, so the assistant starts when the box is opened,
        // not when the first sentence is sent. Errors show up when a sentence is sent.
        private void PrestartChat()
        {
            if (smokeTest || closing || (chatProcess != null && !chatProcess.HasExited)) return;
            Dispatcher.BeginInvoke((Action)(() => {
                if (closing || (chatProcess != null && !chatProcess.HasExited)) return;
                try { StartChat(); } catch (Exception) { }
            }), System.Windows.Threading.DispatcherPriority.Background);
        }

        private void FocusChat()
        {
            Dispatcher.BeginInvoke((Action)(() => { if (!closing) chatBox.Focus(); }),
                System.Windows.Threading.DispatcherPriority.Loaded);
        }

        private string ReopenText()
        {
            return chatUnread > 0 ? "展开对话（" + chatUnread + " 条新消息）" : "展开对话（" + chatMessages.Count + " 条）";
        }

        // The input bar fixed under every page (Shell puts it in the window's bottom row). Built once.
        private UIElement BuildChatDock()
        {
            chatReopen = new UiButton("", ButtonKind.Normal, true, false, OpenChat);
            chatReopen.HorizontalAlignment = HorizontalAlignment.Left;
            chatReopen.Margin = new Thickness(0, 0, 0, 8);
            chatReopen.Tag = "keep-margin";
            var send = new UiButton("发送", ButtonKind.Primary, false, false, SendChat);
            DockPanel.SetDock(send, Dock.Right);
            send.Margin = new Thickness(8, 0, 0, 0);
            var row = new DockPanel();
            row.Children.Add(send);
            row.Children.Add(chatField);
            return Ui.Stack(0, chatReopen, Ui.CardBox(Ui.Stack(0, row), "", 8));
        }

        // Shows the chat as it should be: the log opened upward over the page, or just the input bar.
        // Cheap when nothing changed, so Render() calls it too.
        private void RenderChat()
        {
            if (chatSheetHost == null || closing) return;
            chatReopen.Text = ReopenText();
            chatReopen.Visibility = !chatOpen && chatMessages.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            if (!chatOpen)
            {
                chatSheetHost.Content = null;
                chatList = null;
                chatLog = null;
                chatThinkingBubble = null;
                return;
            }
            if (chatList != null && chatListCount == chatMessages.Count) return;

            var header = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
            var close = new UiButton("收起", ButtonKind.Normal, true, false, CloseChat);
            DockPanel.SetDock(close, Dock.Right);
            header.Children.Add(close);
            var label = Ui.Lbl("助手 · 常用说法在本机处理，没听懂的会发到 mad.kalts.it 交给模型理解");
            label.VerticalAlignment = VerticalAlignment.Center;
            header.Children.Add(label);

            chatList = Ui.Stack(8);
            chatThinkingBubble = null;
            foreach (var m in chatMessages) AppendBubble(m);
            chatListCount = chatMessages.Count;
            if (chatThinking) ShowThinkingBubble();
            var log = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Visible,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = chatList, Focusable = false };
            log.Loaded += delegate { log.ScrollToBottom(); };
            chatLog = log;
            var body = new DockPanel();
            DockPanel.SetDock(header, Dock.Top);
            body.Children.Add(header);
            body.Children.Add(log);
            chatSheetHost.Content = new Border {
                Background = Ui.Card, BorderBrush = Ui.Line, BorderThickness = new Thickness(1, 1, 1, 0),
                CornerRadius = new CornerRadius(12, 12, 0, 0), Padding = new Thickness(16, 12, 16, 12),
                MaxHeight = ChatSheetMaxHeight, Child = body
            };
        }

        private void CloseChat()
        {
            chatOpen = false;
            RenderChat();
        }

        private static Border Bubble(string text, bool me, System.Windows.Media.Brush ink)
        {
            return new Border {
                Background = me ? Ui.Acc : Ui.Bg, CornerRadius = new CornerRadius(12),
                Padding = new Thickness(12, 8, 12, 8), MaxWidth = 560, Child = Ui.Text(text, 14, ink),
                HorizontalAlignment = me ? HorizontalAlignment.Right : HorizontalAlignment.Left
            };
        }

        private void AppendBubble(ChatMessage m)
        {
            chatList.Children.Add(Bubble(m.Text, m.Me, m.Me ? Ui.OnAcc : Ui.Ink));
            m.Buttons = null;
            if (m.ConfirmId != null)
            {
                string id = m.ConfirmId;
                var yes = new UiButton("确定", ButtonKind.Primary, true, false, () => AnswerConfirm(id, true));
                var no = new UiButton("不用了", ButtonKind.Normal, true, false, () => AnswerConfirm(id, false));
                m.Buttons = Ui.Row(yes, no);
                chatList.Children.Add(m.Buttons);
            }
        }

        // The chat on screen right now, if there is one to add to.
        private bool ChatShown
        {
            get { return chatOpen && chatList != null && !setupChatActive; }
        }

        private void ShowThinkingBubble()
        {
            if (chatThinkingBubble != null) return;
            chatThinkingBubble = Bubble("正在想…", false, Ui.Ink3);
            chatList.Children.Add(chatThinkingBubble);
        }

        private void SetThinking(bool on)
        {
            chatThinking = on;
            if (!ChatShown) return;
            if (on)
            {
                ShowThinkingBubble();
                chatLog.ScrollToBottom();
            }
            else if (chatThinkingBubble != null)
            {
                chatList.Children.Remove(chatThinkingBubble);
                chatThinkingBubble = null;
            }
        }

        // Adds one bubble in place; only the chat card changes, not the whole page.
        private void AddChat(bool me, string text, string confirmId = null)
        {
            if (closing || String.IsNullOrEmpty(text)) return;
            if (!me) SetThinking(false);
            var message = new ChatMessage { Me = me, Text = text, ConfirmId = confirmId };
            chatMessages.Add(message);
            bool trimmed = chatMessages.Count > 60;
            if (trimmed) chatMessages.RemoveRange(1, chatMessages.Count - 60);
            if (!chatOpen && !me) chatUnread++;
            if (ChatShown && !trimmed)
            {
                AppendBubble(message);
                chatListCount = chatMessages.Count;
                chatLog.ScrollToBottom();
                return;
            }
            if (trimmed) chatList = null;
            RenderChat();
        }

        private void SendChat()
        {
            string text = (chatBox.Text ?? "").Trim();
            if (text.Length == 0) return;
            chatBox.Text = "";
            if (!chatOpen)
            {
                chatOpen = true;
                chatUnread = 0;
                RenderChat();
            }
            AddChat(true, text);
            FocusChat();
            WriteChat(new Dictionary<string, object> { { "type", "user" }, { "text", text } });
        }

        private void AnswerConfirm(string id, bool accept)
        {
            foreach (var m in chatMessages)
            {
                if (m.ConfirmId != id) continue;
                m.ConfirmId = null;
                if (m.Buttons != null && chatList != null) chatList.Children.Remove(m.Buttons);
                m.Buttons = null;
            }
            AddChat(true, accept ? "确定" : "不用了");
            WriteChat(new Dictionary<string, object> { { "type", "confirm" }, { "id", id }, { "accept", accept } });
        }

        private void WriteChat(Dictionary<string, object> message)
        {
            try
            {
                if (chatProcess == null || chatProcess.HasExited) StartChat();
                byte[] line = new UTF8Encoding(false).GetBytes(json.Serialize(message) + "\n");
                chatProcess.StandardInput.BaseStream.Write(line, 0, line.Length);
                chatProcess.StandardInput.BaseStream.Flush();
            }
            catch (Exception ex)
            {
                StopChat();
                AddChat(false, "助手没能启动：" + ex.Message);
            }
        }

        private void StartChat()
        {
            StopChat();
            string script = System.IO.Path.Combine(AppFolder, "agent", "cli.py");
            if (!File.Exists(Python) || !File.Exists(script)) throw new FileNotFoundException("缺少助手程序，请重新安装。");
            var info = new ProcessStartInfo(Python, String.Join(" ", new[] { "-B", "-u", "-X", "utf8", script }.Select(Quote))) {
                WorkingDirectory = AppFolder, UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
            };
            info.EnvironmentVariables["PYTHONIOENCODING"] = "utf-8";
            var process = Process.Start(info);
            chatProcess = process;
            process.ErrorDataReceived += delegate(object sender, DataReceivedEventArgs e) {
                if (!String.IsNullOrEmpty(e.Data)) Dispatcher.BeginInvoke((Action)(() => Append("助手：" + e.Data)));
            };
            process.BeginErrorReadLine();
            Task.Run(() => {
                string line;
                try
                {
                    while ((line = process.StandardOutput.ReadLine()) != null)
                    {
                        string received = line;
                        Dispatcher.BeginInvoke((Action)(() => OnChatLine(received)));
                    }
                }
                catch (Exception) { }
                Dispatcher.BeginInvoke((Action)(() => {
                    if (chatProcess != process) return;
                    chatProcess = null;
                    if (!closing) AddChat(false, "助手意外退出了，再说一次试试。");
                }));
            });
        }

        private void StopChat()
        {
            var process = chatProcess;
            chatProcess = null;
            if (process == null) return;
            try
            {
                process.StandardInput.BaseStream.Close();
                if (!process.WaitForExit(1000)) process.Kill();
            }
            catch (Exception) { }
            finally { process.Dispose(); }
        }

        private void OnChatLine(string line)
        {
            Dictionary<string, object> message;
            try { message = json.Deserialize<Dictionary<string, object>>(line); }
            catch (Exception) { return; }
            if (message == null || closing) return;
            object type;
            message.TryGetValue("type", out type);
            switch (type as string)
            {
                case "thinking":
                    SetThinking(true);
                    break;
                case "reply":
                    AddChat(false, ChatString(message, "text"));
                    break;
                case "confirm_request":
                    AddChat(false, ChatString(message, "text"), ChatString(message, "id"));
                    break;
                case "stop":
                    SetThinking(false);
                    if (busy) StopRunNow();
                    else AddChat(false, "现在没有我能停的任务。");
                    break;
                case "run":
                    SetThinking(false);
                    object raw;
                    message.TryGetValue("args", out raw);
                    var list = raw as IEnumerable;
                    string[] args = list == null ? new string[0] : list.Cast<object>().Select(o => Convert.ToString(o)).ToArray();
                    StartChatRun(args, ChatString(message, "summary"));
                    break;
            }
        }

        private static string ChatString(Dictionary<string, object> message, string key)
        {
            object value;
            return message.TryGetValue(key, out value) && value != null ? Convert.ToString(value) : null;
        }

        private void StartChatRun(string[] args, string summary)
        {
            if (args.Length == 0 || args[0] != "run_daily.py") return;
            if (!CanStart)
            {
                AddChat(false, File.Exists(ConfigPath) ? "现在有别的事在做，等它结束再说一次。" : "还没设置好，先按引导选好模拟器。");
                return;
            }
            string[] rest = args.Skip(1).ToArray();
            chatRunPending = true;
            try
            {
                if (rest.Length == 0) { RunDailyClick(); return; }
                RememberChatChoice(rest);
                RunTask(String.IsNullOrEmpty(summary) ? "单次运行" : summary, () => RunOneOff(rest));
            }
            finally { chatRunPending = false; }
        }

        // A 集成战略 / 生息演算 run from the chat becomes the home card's "last choice" too.
        private void RememberChatChoice(string[] args)
        {
            int i = Array.IndexOf(args, "--rogue");
            int j = Array.IndexOf(args, "--reclaim");
            if (i < 0 && j < 0) return;
            int value;
            if (i >= 0 && i + 1 < args.Length)
            {
                rogue.theme = args[i + 1];
                if (Int32.TryParse(ChatArg(args, "--mode"), out value)) rogue.mode = value;
                if (Int32.TryParse(ChatArg(args, "--runs"), out value)) rogue.runs = value;
                rogue.used = true;
            }
            if (j >= 0 && j + 1 < args.Length)
            {
                if (Int32.TryParse(args[j + 1], out value)) reclaim.mode = value;
                if (Int32.TryParse(ChatArg(args, "--minutes"), out value)) reclaim.minutes = value;
            }
            SavePlayChoices();
        }

        private static string ChatArg(string[] args, string name)
        {
            int i = Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }
    }
}
