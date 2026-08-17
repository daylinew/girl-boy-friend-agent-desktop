using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;

[assembly: AssemblyTitle("Girl Boy Friend Agent Desktop")]
[assembly: AssemblyDescription("A configurable open-source desktop companion agent for Windows")]
[assembly: AssemblyCompany("girl-boy-friend-agent-desktop contributors")]
[assembly: AssemblyProduct("Friend Agent Desktop")]
[assembly: AssemblyVersion("1.3.0.0")]
[assembly: AssemblyFileVersion("1.3.0.0")]

namespace FriendAgentDesktop
{
    internal static class PetLog
    {
        private static readonly string LogDirectory = Path.GetDirectoryName(
            Assembly.GetExecutingAssembly().Location);
        private static readonly string LogPath = Path.Combine(LogDirectory, "startup.log");

        public static void Write(string message)
        {
            try
            {
                Directory.CreateDirectory(LogDirectory);
                File.AppendAllText(LogPath,
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture) +
                    "  " + message + Environment.NewLine);
            }
            catch
            {
                // Logging must never prevent the pet from starting.
            }
        }
    }

    internal static class Program
    {
        private const string MutexName = "Local\\FriendAgentDesktop.SingleInstance";
        private const string ShowEventName = "Local\\FriendAgentDesktop.ShowWindow";

        [STAThread]
        private static void Main()
        {
            PetLog.Write("Process started: " + Assembly.GetExecutingAssembly().Location);
            bool createdNew;
            using (Mutex mutex = new Mutex(true, MutexName, out createdNew))
            {
                if (!createdNew)
                {
                    PetLog.Write("Existing instance detected; requesting window restore.");
                    try
                    {
                        using (EventWaitHandle existingEvent = EventWaitHandle.OpenExisting(ShowEventName))
                        {
                            existingEvent.Set();
                        }
                    }
                    catch (Exception ex)
                    {
                        PetLog.Write("Could not signal existing instance: " + ex);
                    }
                    return;
                }

                try
                {
                    using (EventWaitHandle showEvent = new EventWaitHandle(false,
                        EventResetMode.AutoReset, ShowEventName))
                    {
                        Application app = new Application();
                        app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
                        app.DispatcherUnhandledException += delegate(object sender,
                            DispatcherUnhandledExceptionEventArgs args)
                        {
                            PetLog.Write("Unhandled UI exception: " + args.Exception);
                            args.Handled = true;
                            MessageBox.Show("桌宠运行时出现错误：\n" + args.Exception.Message +
                                "\n\n日志文件：程序目录中的 startup.log",
                                "Friend Agent Desktop", MessageBoxButton.OK, MessageBoxImage.Error);
                            app.Shutdown();
                        };

                        PetWindow pet = new PetWindow(app);
                        app.MainWindow = pet;

                        RegisteredWaitHandle restoreWait = ThreadPool.RegisterWaitForSingleObject(
                            showEvent,
                            delegate
                            {
                                app.Dispatcher.BeginInvoke(new Action(pet.RestoreAndActivate));
                            },
                            null,
                            Timeout.Infinite,
                            false);

                        PetLog.Write("Entering WPF message loop.");
                        app.Run(pet);
                        restoreWait.Unregister(null);
                        PetLog.Write("WPF message loop ended.");
                    }
                }
                catch (Exception ex)
                {
                    PetLog.Write("Fatal startup exception: " + ex);
                    MessageBox.Show("桌宠无法启动：\n" + ex.Message +
                        "\n\n日志文件：程序目录中的 startup.log",
                        "Friend Agent Desktop", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }
    }

    internal sealed class PetWindow : Window
    {
        private const double DefaultWidth = 330.0;
        private const double MinPetWidth = 190.0;
        private const double MaxPetWidth = 620.0;
        private const double AspectRatio = 1.5;
        private const string SettingsKeyPath = @"Software\FriendAgentDesktop\v1";
        private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string RunValueName = "FriendAgentDesktop";
        private const int GwlExStyle = -20;
        private const int WsExTransparent = 0x00000020;

        private readonly Application _app;
        private readonly Grid _root;
        private readonly Image _petImage;
        private readonly ScaleTransform _breathScale;
        private readonly TranslateTransform _floatTransform;
        private readonly Border _speechBubble;
        private readonly TextBlock _speechText;
        private readonly DispatcherTimer _speechTimer;
        private readonly DispatcherTimer _bubbleRotationTimer;
        private readonly DispatcherTimer _scheduleTimer;
        private readonly DispatcherTimer _reminderTimer;
        private readonly DispatcherTimer _proactiveTimer;
        private readonly Forms.NotifyIcon _notifyIcon;
        private readonly string[] _phrases;
        private readonly Random _random;
        private readonly Dictionary<string, ImageSource> _actionImages;
        private readonly string _characterPackName;
        private readonly Border _chatPanel;
        private readonly TextBox _chatInput;
        private readonly Button _sendButton;
        private readonly List<ChatTurn> _conversation;
        private readonly List<PetReminder> _reminders;
        private readonly OpenAiCompatibleAgent _agent;

        private MenuItem _pauseMenuItem;
        private MenuItem _autoActionsMenuItem;
        private MenuItem _autoBubblesMenuItem;
        private MenuItem _chatPanelMenuItem;
        private MenuItem _proactiveMenuItem;
        private MenuItem _topmostMenuItem;
        private MenuItem _clickThroughMenuItem;
        private MenuItem _startupMenuItem;
        private bool _animationPaused;
        private bool _clickThrough;
        private bool _autoActions;
        private bool _autoBubbles;
        private bool _chatPanelVisible;
        private bool _agentBusy;
        private bool _isExiting;
        private string _currentAction;
        private string _manualAction;
        private DateTime _manualActionUntil;
        private DateTime _lastReminderAt;
        private string _lastSpokenPhrase;
        private IntPtr _windowHandle;

        [DllImport("user32.dll", SetLastError = true)]
        private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

        public PetWindow(Application app)
        {
            _app = app;
            _phrases = new[]
            {
                "今天想写点什么？",
                "我在这里陪你。",
                "先拆成小步骤吧。",
                "代码也需要呼吸一下。",
                "有问题就交给我吧。",
                "进度不错，继续！",
                "不用一次做到完美，先完成一小步。",
                "专注眼前这一件事就好。",
                "累了就停一下，我会等你。",
                "你认真工作的样子很棒。",
                "别忘了喝水，我会提醒你的。",
                "慢慢来，也是在前进。"
            };
            _random = new Random();
            _autoActions = true;
            _autoBubbles = true;
            _chatPanelVisible = false;
            _agentBusy = false;
            _manualAction = null;
            _manualActionUntil = DateTime.MinValue;
            _lastReminderAt = DateTime.MinValue;
            _lastSpokenPhrase = null;
            _actionImages = CharacterPackLoader.Load(out _characterPackName);
            AgentSettingsStore.ImportEnvironmentKeyIfMissing();
            _conversation = new List<ChatTurn>();
            _reminders = AgentSettingsStore.LoadReminders();
            _agent = new OpenAiCompatibleAgent(ScheduleReminderFromAgent);

            Title = "Friend Agent Desktop";
            Width = DefaultWidth;
            Height = DefaultWidth * AspectRatio;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = true;
            ShowActivated = true;
            Topmost = true;
            SnapsToDevicePixels = true;
            UseLayoutRounding = true;

            _root = new Grid();
            _root.Background = Brushes.Transparent;
            _root.RenderTransformOrigin = new Point(0.5, 0.62);

            TransformGroup transforms = new TransformGroup();
            _breathScale = new ScaleTransform(1.0, 1.0);
            _floatTransform = new TranslateTransform(0.0, 0.0);
            transforms.Children.Add(_breathScale);
            transforms.Children.Add(_floatTransform);
            _root.RenderTransform = transforms;

            _petImage = new Image();
            _currentAction = "idle";
            _petImage.Source = _actionImages[_currentAction];
            _petImage.Stretch = Stretch.Uniform;
            _petImage.ToolTip = "单击显示/隐藏聊天框 · 拖动移动 · 滚轮缩放 · 双击互动 · 右键菜单";
            RenderOptions.SetBitmapScalingMode(_petImage, BitmapScalingMode.HighQuality);
            _root.Children.Add(_petImage);

            _speechText = new TextBlock();
            _speechText.Foreground = new SolidColorBrush(Color.FromRgb(49, 63, 70));
            _speechText.FontSize = 14;
            _speechText.FontWeight = FontWeights.Medium;
            _speechText.TextWrapping = TextWrapping.Wrap;
            _speechText.TextAlignment = TextAlignment.Center;

            _speechBubble = new Border();
            _speechBubble.Background = new SolidColorBrush(Color.FromArgb(242, 255, 252, 244));
            _speechBubble.BorderBrush = new SolidColorBrush(Color.FromArgb(235, 125, 211, 194));
            _speechBubble.BorderThickness = new Thickness(1.4);
            _speechBubble.CornerRadius = new CornerRadius(15.0);
            _speechBubble.Padding = new Thickness(15.0, 9.0, 15.0, 9.0);
            _speechBubble.Margin = new Thickness(24.0, 10.0, 24.0, 0.0);
            _speechBubble.HorizontalAlignment = HorizontalAlignment.Center;
            _speechBubble.VerticalAlignment = VerticalAlignment.Top;
            _speechBubble.Child = _speechText;
            _speechBubble.Visibility = Visibility.Collapsed;
            _speechBubble.IsHitTestVisible = false;
            Panel.SetZIndex(_speechBubble, 10);
            _root.Children.Add(_speechBubble);

            _chatInput = new TextBox();
            _chatInput.Height = 32.0;
            _chatInput.MaxLength = 600;
            _chatInput.Padding = new Thickness(9.0, 5.0, 9.0, 5.0);
            _chatInput.VerticalContentAlignment = VerticalAlignment.Center;
            _chatInput.ToolTip = "输入消息，按 Enter 发送";
            _chatInput.KeyDown += OnChatInputKeyDown;

            _sendButton = new Button();
            _sendButton.Content = "发送";
            _sendButton.Width = 58.0;
            _sendButton.Height = 32.0;
            _sendButton.Margin = new Thickness(7.0, 0.0, 0.0, 0.0);
            _sendButton.Click += delegate { SendChatFromInput(); };

            Grid inputRow = new Grid();
            inputRow.ColumnDefinitions.Add(new ColumnDefinition());
            inputRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetColumn(_chatInput, 0);
            Grid.SetColumn(_sendButton, 1);
            inputRow.Children.Add(_chatInput);
            inputRow.Children.Add(_sendButton);

            StackPanel chatContent = new StackPanel();
            chatContent.Children.Add(inputRow);

            _chatPanel = new Border();
            _chatPanel.Background = new SolidColorBrush(Color.FromArgb(244, 255, 253, 247));
            _chatPanel.BorderBrush = new SolidColorBrush(Color.FromArgb(238, 123, 207, 190));
            _chatPanel.BorderThickness = new Thickness(1.2);
            _chatPanel.CornerRadius = new CornerRadius(15.0);
            _chatPanel.Padding = new Thickness(10.0, 8.0, 10.0, 9.0);
            _chatPanel.Margin = new Thickness(16.0, 0.0, 16.0, 13.0);
            _chatPanel.HorizontalAlignment = HorizontalAlignment.Stretch;
            _chatPanel.VerticalAlignment = VerticalAlignment.Bottom;
            _chatPanel.Child = chatContent;
            _chatPanel.Visibility = Visibility.Collapsed;
            Panel.SetZIndex(_chatPanel, 12);
            _root.Children.Add(_chatPanel);
            UpdateAgentStatus();

            Content = _root;
            ContextMenu = BuildContextMenu();

            _speechTimer = new DispatcherTimer();
            _speechTimer.Interval = TimeSpan.FromSeconds(5.8);
            _speechTimer.Tick += delegate
            {
                _speechTimer.Stop();
                DoubleAnimation fadeOut = new DoubleAnimation(1.0, 0.0,
                    new Duration(TimeSpan.FromMilliseconds(240.0)));
                fadeOut.Completed += delegate
                {
                    _speechBubble.Visibility = Visibility.Collapsed;
                    _speechBubble.Opacity = 1.0;
                };
                _speechBubble.BeginAnimation(UIElement.OpacityProperty, fadeOut);
            };

            _bubbleRotationTimer = new DispatcherTimer();
            _bubbleRotationTimer.Interval = TimeSpan.FromSeconds(9.0);
            _bubbleRotationTimer.Tick += delegate { RotateSpeechBubble(); };

            _scheduleTimer = new DispatcherTimer();
            _scheduleTimer.Interval = TimeSpan.FromSeconds(30.0);
            _scheduleTimer.Tick += delegate { EvaluateScheduledAction(false); };

            _reminderTimer = new DispatcherTimer();
            _reminderTimer.Interval = TimeSpan.FromSeconds(10.0);
            _reminderTimer.Tick += delegate { CheckDueReminders(); };

            _proactiveTimer = new DispatcherTimer();
            _proactiveTimer.Interval = TimeSpan.FromMinutes(3.0);
            _proactiveTimer.Tick += async delegate { await ProactiveTalkAsync(); };

            MouseLeftButtonDown += OnMouseLeftButtonDown;
            MouseLeftButtonUp += delegate { SaveWindowState(); };
            MouseWheel += OnMouseWheel;
            SourceInitialized += OnSourceInitialized;
            Loaded += OnLoaded;
            Closing += OnClosing;
            Closed += OnClosed;

            LoadWindowState();
            _notifyIcon = CreateNotifyIcon();
            PetLog.Write("PetWindow constructed.");
        }

        private ContextMenu BuildContextMenu()
        {
            ContextMenu menu = new ContextMenu();
            menu.Background = new SolidColorBrush(Color.FromRgb(35, 38, 46));
            menu.Foreground = Brushes.White;

            MenuItem talk = NewMenuItem("和她互动", delegate { ShowSpeech(); });
            MenuItem aiSettings = NewMenuItem("AI 设置…", delegate { OpenAiSettings(); });
            _pauseMenuItem = NewMenuItem("暂停动画", delegate { ToggleAnimation(); });
            _autoActionsMenuItem = NewMenuItem("按时间自动切换动作", delegate { ToggleAutoActions(); });
            _autoBubblesMenuItem = NewMenuItem("自动轮播聊天气泡", delegate { ToggleAutoBubbles(); });
            _chatPanelMenuItem = NewMenuItem("显示聊天输入框", delegate { ToggleChatPanel(); });
            _proactiveMenuItem = NewMenuItem("允许 AI 主动搭话", delegate { ToggleProactiveAgent(); });

            MenuItem previewActions = new MenuItem();
            previewActions.Header = "预览动作（2 分钟）";
            previewActions.Items.Add(NewMenuItem("默认待机", delegate { PreviewAction("idle"); }));
            previewActions.Items.Add(NewMenuItem("早安问候", delegate { PreviewAction("morning"); }));
            previewActions.Items.Add(NewMenuItem("加油鼓励", delegate { PreviewAction("cheer"); }));
            previewActions.Items.Add(NewMenuItem("按时吃饭", delegate { PreviewAction("lunch"); }));
            previewActions.Items.Add(NewMenuItem("喝水伸展", delegate { PreviewAction("stretch"); }));
            previewActions.Items.Add(NewMenuItem("准备下班", delegate { PreviewAction("go-home"); }));
            previewActions.Items.Add(NewMenuItem("少加班啦", delegate { PreviewAction("overtime"); }));
            previewActions.Items.Add(NewMenuItem("早点睡觉", delegate { PreviewAction("sleepy"); }));

            MenuItem scheduleInfo = NewMenuItem("查看提醒时间表", delegate { ShowScheduleInfo(); });
            _topmostMenuItem = NewMenuItem("始终置顶", delegate
            {
                Topmost = !Topmost;
                UpdateMenuStates();
                SaveWindowState();
            });
            _clickThroughMenuItem = NewMenuItem("开启鼠标穿透", delegate { ToggleClickThrough(); });
            _startupMenuItem = NewMenuItem("开机自动启动", delegate { ToggleStartup(); });
            MenuItem reset = NewMenuItem("恢复默认大小和位置", delegate { ResetPositionAndSize(); });
            MenuItem hide = NewMenuItem("暂时隐藏", delegate { Hide(); });
            MenuItem exit = NewMenuItem("退出桌宠", delegate { ExitApplication(); });

            menu.Items.Add(talk);
            menu.Items.Add(aiSettings);
            menu.Items.Add(_chatPanelMenuItem);
            menu.Items.Add(_proactiveMenuItem);
            menu.Items.Add(_pauseMenuItem);
            menu.Items.Add(_autoActionsMenuItem);
            menu.Items.Add(_autoBubblesMenuItem);
            menu.Items.Add(previewActions);
            menu.Items.Add(scheduleInfo);
            menu.Items.Add(new Separator());
            menu.Items.Add(_topmostMenuItem);
            menu.Items.Add(_clickThroughMenuItem);
            menu.Items.Add(_startupMenuItem);
            menu.Items.Add(new Separator());
            menu.Items.Add(reset);
            menu.Items.Add(hide);
            menu.Items.Add(exit);
            menu.Opened += delegate { UpdateMenuStates(); };
            return menu;
        }

        private static MenuItem NewMenuItem(string header, RoutedEventHandler handler)
        {
            MenuItem item = new MenuItem();
            item.Header = header;
            item.Padding = new Thickness(7.0, 3.0, 7.0, 3.0);
            item.Click += handler;
            return item;
        }

        private Forms.NotifyIcon CreateNotifyIcon()
        {
            Forms.NotifyIcon icon = new Forms.NotifyIcon();
            try
            {
                icon.Icon = Drawing.Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location);
            }
            catch
            {
                icon.Icon = Drawing.SystemIcons.Application;
            }

            icon.Text = "Friend Agent Desktop";
            icon.Visible = true;
            icon.DoubleClick += delegate
            {
                Dispatcher.BeginInvoke(new Action(ToggleVisibility));
            };

            Forms.ContextMenuStrip trayMenu = new Forms.ContextMenuStrip();
            Forms.ToolStripMenuItem showItem = new Forms.ToolStripMenuItem("显示 / 隐藏");
            Forms.ToolStripMenuItem chatItem = new Forms.ToolStripMenuItem("显示聊天输入框");
            Forms.ToolStripMenuItem agentSettingsItem = new Forms.ToolStripMenuItem("AI 设置…");
            Forms.ToolStripMenuItem proactiveItem = new Forms.ToolStripMenuItem("允许 AI 主动搭话");
            Forms.ToolStripMenuItem pauseItem = new Forms.ToolStripMenuItem("暂停动画");
            Forms.ToolStripMenuItem clickThroughItem = new Forms.ToolStripMenuItem("开启鼠标穿透");
            Forms.ToolStripMenuItem startupItem = new Forms.ToolStripMenuItem("开机自动启动");
            Forms.ToolStripMenuItem exitItem = new Forms.ToolStripMenuItem("退出桌宠");

            showItem.Click += delegate { Dispatcher.BeginInvoke(new Action(ToggleVisibility)); };
            chatItem.Click += delegate { Dispatcher.BeginInvoke(new Action(ToggleChatPanel)); };
            agentSettingsItem.Click += delegate { Dispatcher.BeginInvoke(new Action(OpenAiSettings)); };
            proactiveItem.Click += delegate { Dispatcher.BeginInvoke(new Action(ToggleProactiveAgent)); };
            pauseItem.Click += delegate { Dispatcher.BeginInvoke(new Action(ToggleAnimation)); };
            clickThroughItem.Click += delegate { Dispatcher.BeginInvoke(new Action(ToggleClickThrough)); };
            startupItem.Click += delegate { Dispatcher.BeginInvoke(new Action(ToggleStartup)); };
            exitItem.Click += delegate { Dispatcher.BeginInvoke(new Action(ExitApplication)); };

            trayMenu.Items.Add(showItem);
            trayMenu.Items.Add(chatItem);
            trayMenu.Items.Add(agentSettingsItem);
            trayMenu.Items.Add(proactiveItem);
            trayMenu.Items.Add(new Forms.ToolStripSeparator());
            trayMenu.Items.Add(pauseItem);
            trayMenu.Items.Add(clickThroughItem);
            trayMenu.Items.Add(startupItem);
            trayMenu.Items.Add(new Forms.ToolStripSeparator());
            trayMenu.Items.Add(exitItem);
            trayMenu.Opening += delegate
            {
                pauseItem.Text = _animationPaused ? "继续动画" : "暂停动画";
                chatItem.Text = _chatPanelVisible ? "隐藏聊天输入框" : "显示聊天输入框";
                proactiveItem.Checked = AgentSettingsStore.Load().ProactiveEnabled;
                clickThroughItem.Text = _clickThrough ? "关闭鼠标穿透" : "开启鼠标穿透";
                startupItem.Checked = IsStartupEnabled();
            };

            icon.ContextMenuStrip = trayMenu;
            return icon;
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            EnsureVisibleOnScreen();
            StartAnimation();
            _scheduleTimer.Start();
            _reminderTimer.Start();
            EvaluateScheduledAction(true);
            if (_autoBubbles)
            {
                ScheduleNextBubble();
                _bubbleRotationTimer.Start();
            }
            AgentSettings agentSettings = AgentSettingsStore.Load();
            if (agentSettings.ProactiveEnabled)
            {
                _proactiveTimer.Interval = TimeSpan.FromMinutes(3.0);
                _proactiveTimer.Start();
            }
            PetLog.Write(string.Format(CultureInfo.InvariantCulture,
                "Window loaded. Visible={0}, Left={1}, Top={2}, Width={3}, Height={4}",
                IsVisible, Left, Top, ActualWidth, ActualHeight));

            Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,
                new Action(RestoreAndActivate));
        }

        private void OnSourceInitialized(object sender, EventArgs e)
        {
            _windowHandle = new WindowInteropHelper(this).Handle;
            PetLog.Write("Window source initialized. HWND=" + _windowHandle);
        }

        public void RestoreAndActivate()
        {
            PetLog.Write("Restore requested. Visible=" + IsVisible);
            if (!IsVisible)
            {
                Show();
            }

            if (WindowState == WindowState.Minimized)
            {
                WindowState = WindowState.Normal;
            }

            EnsureVisibleOnScreen();
            Activate();

            bool keepTopmost = Topmost;
            Topmost = true;
            Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(delegate
            {
                Topmost = keepTopmost;
            }));
        }

        private void OnMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (_chatPanel != null && _chatPanel.IsMouseOver)
            {
                return;
            }

            if (e.ClickCount >= 2)
            {
                ShowSpeech();
                e.Handled = true;
                return;
            }

            double oldLeft = Left;
            double oldTop = Top;
            try
            {
                DragMove();
            }
            catch (InvalidOperationException)
            {
                // DragMove can end between mouse messages; no recovery is needed.
            }

            if (Math.Abs(Left - oldLeft) <= 3.0 && Math.Abs(Top - oldTop) <= 3.0)
            {
                ToggleChatPanel();
            }
        }

        private void OnMouseWheel(object sender, MouseWheelEventArgs e)
        {
            double oldWidth = Width;
            double factor = e.Delta > 0 ? 1.08 : 0.92;
            double newWidth = Math.Max(MinPetWidth, Math.Min(MaxPetWidth, oldWidth * factor));
            Point cursor = e.GetPosition(this);
            double ratio = newWidth / oldWidth;

            Left += cursor.X - cursor.X * ratio;
            Top += cursor.Y - cursor.Y * ratio;
            Width = newWidth;
            Height = newWidth * AspectRatio;
            EnsureVisibleOnScreen();
            SaveWindowState();
            e.Handled = true;
        }

        private void StartAnimation()
        {
            _animationPaused = false;

            DoubleAnimation scaleX = new DoubleAnimation(1.0, 1.015,
                new Duration(TimeSpan.FromSeconds(1.9)));
            scaleX.AutoReverse = true;
            scaleX.RepeatBehavior = RepeatBehavior.Forever;
            scaleX.EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut };

            DoubleAnimation scaleY = new DoubleAnimation(1.0, 1.009,
                new Duration(TimeSpan.FromSeconds(1.9)));
            scaleY.AutoReverse = true;
            scaleY.RepeatBehavior = RepeatBehavior.Forever;
            scaleY.EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut };

            DoubleAnimation bob = new DoubleAnimation(0.0, -5.0,
                new Duration(TimeSpan.FromSeconds(2.5)));
            bob.AutoReverse = true;
            bob.RepeatBehavior = RepeatBehavior.Forever;
            bob.EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut };

            _breathScale.BeginAnimation(ScaleTransform.ScaleXProperty, scaleX);
            _breathScale.BeginAnimation(ScaleTransform.ScaleYProperty, scaleY);
            _floatTransform.BeginAnimation(TranslateTransform.YProperty, bob);
            UpdateMenuStates();
        }

        private void StopAnimation()
        {
            _animationPaused = true;
            _breathScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            _breathScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            _floatTransform.BeginAnimation(TranslateTransform.YProperty, null);
            _breathScale.ScaleX = 1.0;
            _breathScale.ScaleY = 1.0;
            _floatTransform.Y = 0.0;
            UpdateMenuStates();
        }

        private void ToggleAnimation()
        {
            if (_animationPaused)
            {
                StartAnimation();
            }
            else
            {
                StopAnimation();
            }
        }

        private void ToggleAutoActions()
        {
            _autoActions = !_autoActions;
            _manualAction = null;
            _manualActionUntil = DateTime.MinValue;

            if (_autoActions)
            {
                EvaluateScheduledAction(true);
            }
            else
            {
                ShowSpeech("自动动作已暂停，可以从右键菜单手动预览。 ");
            }

            UpdateMenuStates();
        }

        private void ToggleAutoBubbles()
        {
            _autoBubbles = !_autoBubbles;
            if (_autoBubbles)
            {
                ShowSpeech("聊天气泡轮播已开启，我会继续陪你。 ");
                ScheduleNextBubble();
                _bubbleRotationTimer.Start();
            }
            else
            {
                _bubbleRotationTimer.Stop();
                _speechTimer.Stop();
                _speechBubble.Visibility = Visibility.Collapsed;
            }

            UpdateMenuStates();
            SaveWindowState();
        }

        private void RotateSpeechBubble()
        {
            if (!_autoBubbles)
            {
                return;
            }

            if (IsVisible && WindowState != WindowState.Minimized)
            {
                ShowSpeech();
            }

            ScheduleNextBubble();
        }

        private void ScheduleNextBubble()
        {
            int seconds = AgentSettingsStore.Load().BubbleIntervalSeconds;
            seconds = Math.Max(5, Math.Min(600, seconds));
            _bubbleRotationTimer.Interval = TimeSpan.FromSeconds(seconds);
        }

        private void OnChatInputKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter &&
                (Keyboard.Modifiers & ModifierKeys.Shift) != ModifierKeys.Shift)
            {
                e.Handled = true;
                SendChatFromInput();
            }
        }

        private async void SendChatFromInput()
        {
            string message = _chatInput.Text.Trim();
            if (string.IsNullOrWhiteSpace(message) || _agentBusy)
            {
                return;
            }

            AgentSettings settings = AgentSettingsStore.Load();
            if (!settings.HasApiKey)
            {
                OpenAiSettings();
                settings = AgentSettingsStore.Load();
                if (!settings.HasApiKey)
                {
                    ShowSpeech("先在 AI 设置里填写 LLM API 密钥吧。 ");
                    return;
                }
            }

            _chatInput.Clear();
            await AskAgentAsync(message, true);
        }

        private async Task<string> AskAgentAsync(string prompt, bool rememberUser)
        {
            if (_agentBusy)
            {
                return null;
            }

            _agentBusy = true;
            _chatInput.IsEnabled = false;
            _sendButton.IsEnabled = false;

            try
            {
                string reply = await _agent.ChatAsync(prompt, _conversation);
                if (rememberUser)
                {
                    _conversation.Add(new ChatTurn { Role = "user", Content = prompt });
                }
                _conversation.Add(new ChatTurn { Role = "assistant", Content = reply });
                while (_conversation.Count > 18)
                {
                    _conversation.RemoveAt(0);
                }

                _speechText.ToolTip = reply;
                ShowSpeech(reply, rememberUser ? 10.0 : 8.5);
                return reply;
            }
            catch (Exception ex)
            {
                PetLog.Write("Agent request failed: " + ex.GetType().Name);
                if (rememberUser)
                {
                    ShowSpeech("连接失败：" + FriendlyAgentError(ex), 9.0);
                }
                return null;
            }
            finally
            {
                _agentBusy = false;
                _chatInput.IsEnabled = true;
                _sendButton.IsEnabled = true;
                UpdateAgentStatus();
                if (_chatPanelVisible && IsVisible)
                {
                    _chatInput.Focus();
                }
            }
        }

        private async Task ProactiveTalkAsync()
        {
            _proactiveTimer.Stop();
            AgentSettings settings = AgentSettingsStore.Load();
            if (settings.ProactiveEnabled && settings.HasApiKey && !_agentBusy && IsVisible)
            {
                string prompt = "这是一次桌宠主动搭话，不是用户刚发来的问题。请根据当前时间、" +
                    "工作节奏和最近对话，自然地说一句关心、鼓励或轻松的小问题，避免重复提醒。";
                await AskAgentAsync(prompt, false);
            }

            ScheduleNextProactive();
        }

        private void ScheduleNextProactive()
        {
            AgentSettings settings = AgentSettingsStore.Load();
            _proactiveTimer.Stop();
            if (!settings.ProactiveEnabled)
            {
                return;
            }

            int baseMinutes = Math.Max(5, Math.Min(180, settings.ProactiveMinutes));
            int jitter = Math.Max(1, baseMinutes / 5);
            int nextMinutes = Math.Max(5,
                baseMinutes + _random.Next(-jitter, jitter + 1));
            _proactiveTimer.Interval = TimeSpan.FromMinutes(nextMinutes);
            _proactiveTimer.Start();
        }

        private void ToggleChatPanel()
        {
            _chatPanelVisible = !_chatPanelVisible;
            _chatPanel.Visibility = _chatPanelVisible
                ? Visibility.Visible
                : Visibility.Collapsed;
            UpdateMenuStates();
            if (_chatPanelVisible)
            {
                _chatInput.Focus();
            }
        }

        private void ToggleProactiveAgent()
        {
            AgentSettings settings = AgentSettingsStore.Load();
            settings.ProactiveEnabled = !settings.ProactiveEnabled;
            try
            {
                AgentSettingsStore.Save(settings, null);
                if (settings.ProactiveEnabled)
                {
                    ScheduleNextProactive();
                    ShowSpeech("好呀，我会偶尔主动来陪你聊两句。 ");
                }
                else
                {
                    _proactiveTimer.Stop();
                    ShowSpeech("主动搭话已暂停，需要我时随时叫我。 ");
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "无法保存 Agent 设置：" + ex.Message,
                    "Friend Agent Desktop", MessageBoxButton.OK, MessageBoxImage.Warning);
            }

            UpdateMenuStates();
            UpdateAgentStatus();
        }

        private void OpenAiSettings()
        {
            AiSettingsWindow dialog = new AiSettingsWindow(AgentSettingsStore.Load());
            dialog.Owner = this;
            bool? saved = dialog.ShowDialog();
            if (saved == true)
            {
                UpdateAgentStatus();
                ScheduleNextProactive();
                ShowSpeech("AI 设置已经保存，可以开始聊天啦！", 7.0);
            }
        }

        private void UpdateAgentStatus()
        {
            // The chat panel intentionally contains only the input and send button.
        }

        private string ScheduleReminderFromAgent(double minutes, string message)
        {
            string result = null;
            Action schedule = delegate
            {
                double safeMinutes = Math.Max(1.0, Math.Min(10080.0, minutes));
                string safeMessage = string.IsNullOrWhiteSpace(message)
                    ? "记得处理刚才说的事情"
                    : message.Trim();
                if (safeMessage.Length > 160)
                {
                    safeMessage = safeMessage.Substring(0, 160);
                }

                DateTime due = DateTime.Now.AddMinutes(safeMinutes);
                _reminders.Add(new PetReminder { DueAt = due, Message = safeMessage });
                AgentSettingsStore.SaveReminders(_reminders);
                result = "提醒已创建：" + due.ToString("M月d日 HH:mm") + "，内容：" + safeMessage;
            };

            if (Dispatcher.CheckAccess())
            {
                schedule();
            }
            else
            {
                Dispatcher.Invoke(schedule);
            }
            return result;
        }

        private void CheckDueReminders()
        {
            DateTime now = DateTime.Now;
            List<PetReminder> due = _reminders.Where(delegate(PetReminder reminder)
            {
                return reminder.DueAt <= now;
            }).ToList();
            if (due.Count == 0)
            {
                return;
            }

            foreach (PetReminder reminder in due)
            {
                _reminders.Remove(reminder);
            }
            AgentSettingsStore.SaveReminders(_reminders);

            string message = due.Count == 1
                ? due[0].Message
                : string.Join("；", due.Select(delegate(PetReminder reminder)
                    { return reminder.Message; }).ToArray());
            SetAction("cheer", false);
            ShowSpeech("提醒时间到啦：" + message, 12.0);
            ShowTrayTip("桌宠提醒", message);
        }

        private static string FriendlyAgentError(Exception ex)
        {
            if (ex is TaskCanceledException)
            {
                return "请求超时了，请稍后再试。";
            }

            string message = ex.Message ?? string.Empty;
            if (message.IndexOf("401", StringComparison.OrdinalIgnoreCase) >= 0 ||
                message.IndexOf("authentication", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return "API 密钥无效，请在 AI 设置里更换。";
            }
            if (message.IndexOf("402", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return "LLM 账户余额不足。";
            }
            if (message.IndexOf("model", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return "模型不可用，请检查模型名称。";
            }
            return message.Length > 150 ? message.Substring(0, 150) + "…" : message;
        }

        private void PreviewAction(string action)
        {
            _manualAction = action;
            _manualActionUntil = _autoActions
                ? DateTime.Now.AddMinutes(2.0)
                : DateTime.MaxValue;
            SetAction(action, true);
        }

        private void EvaluateScheduledAction(bool forceAnnounce)
        {
            if (!_autoActions)
            {
                return;
            }

            DateTime now = DateTime.Now;
            if (!string.IsNullOrEmpty(_manualAction) && now < _manualActionUntil)
            {
                return;
            }

            _manualAction = null;
            _manualActionUntil = DateTime.MinValue;
            string desiredAction = DetermineScheduledAction(now);

            if (!string.Equals(desiredAction, _currentAction, StringComparison.Ordinal))
            {
                SetAction(desiredAction, true);
                return;
            }

            if (forceAnnounce || now - _lastReminderAt >= GetReminderInterval(desiredAction))
            {
                ShowSpeech();
                _lastReminderAt = now;
            }
        }

        private static string DetermineScheduledAction(DateTime now)
        {
            TimeSpan time = now.TimeOfDay;
            if (time >= new TimeSpan(23, 0, 0) || time < new TimeSpan(6, 30, 0))
            {
                return "sleepy";
            }

            if (IsBetween(time, 6, 30, 9, 30))
            {
                return "morning";
            }

            if (IsBetween(time, 11, 30, 13, 0))
            {
                return "lunch";
            }

            if (IsBetween(time, 15, 0, 16, 0))
            {
                return "stretch";
            }

            if (IsBetween(time, 18, 0, 19, 0))
            {
                return "go-home";
            }

            if (IsBetween(time, 19, 0, 23, 0))
            {
                return "overtime";
            }

            if (now.Minute % 30 < 3)
            {
                return "cheer";
            }

            return "idle";
        }

        private static bool IsBetween(TimeSpan value, int startHour, int startMinute,
            int endHour, int endMinute)
        {
            TimeSpan start = new TimeSpan(startHour, startMinute, 0);
            TimeSpan end = new TimeSpan(endHour, endMinute, 0);
            return value >= start && value < end;
        }

        private static TimeSpan GetReminderInterval(string action)
        {
            if (action == "lunch") return TimeSpan.FromMinutes(25.0);
            if (action == "stretch") return TimeSpan.FromMinutes(30.0);
            if (action == "go-home") return TimeSpan.FromMinutes(25.0);
            if (action == "overtime") return TimeSpan.FromMinutes(35.0);
            if (action == "sleepy") return TimeSpan.FromMinutes(45.0);
            if (action == "morning") return TimeSpan.FromMinutes(60.0);
            if (action == "cheer") return TimeSpan.FromMinutes(15.0);
            return TimeSpan.FromMinutes(90.0);
        }

        private void SetAction(string action, bool announce)
        {
            ImageSource image;
            if (!_actionImages.TryGetValue(action, out image))
            {
                return;
            }

            bool changed = !string.Equals(action, _currentAction, StringComparison.Ordinal);
            _currentAction = action;
            _petImage.Source = image;

            if (changed)
            {
                DoubleAnimation fade = new DoubleAnimation(0.2, 1.0,
                    new Duration(TimeSpan.FromMilliseconds(320.0)));
                _petImage.BeginAnimation(UIElement.OpacityProperty, fade);
                PetLog.Write("Action changed to: " + action);
            }

            if (announce)
            {
                ShowSpeech();
                _lastReminderAt = DateTime.Now;
            }
        }

        private string[] GetCurrentPhrases()
        {
            if (_currentAction == "morning")
            {
                return new[] { "早上好，今天也要轻松一点。", "先喝口水，再开始今天的工作吧。", "新的一天，慢慢来就很好。" };
            }

            if (_currentAction == "cheer")
            {
                return new[] { "加油！你正在稳稳向前。", "再完成一小步，就很棒啦！", "别着急，我陪你一起做。", "进度不错，继续保持！" };
            }

            if (_currentAction == "lunch")
            {
                return new[] { "到饭点啦，先去好好吃饭！", "工作等得了，午饭不能省。", "按时吃饭，下午才有精神。", "先放下手里的事，去吃饭吧。" };
            }

            if (_currentAction == "stretch")
            {
                return new[] { "抬抬肩，伸个懒腰吧。", "喝口水，眼睛也休息一下。", "坐太久啦，起来活动两分钟。", "休息一下不是偷懒，是补充能量。" };
            }

            if (_currentAction == "go-home")
            {
                return new[] { "快到下班时间啦，准备收尾吧。", "保存好进度，剩下的明天再做。", "今天已经很努力，可以准备回家啦。", "把最后一件小事做完就下班吧。" };
            }

            if (_currentAction == "overtime")
            {
                return new[] { "都几点了，还不下班？我有点生气了。", "不许把加班当成日常，快收尾！", "今天已经做得够多了，明天再继续。", "再忙也要休息，快点关电脑啦。", "我是在关心你，真的该下班了。" };
            }

            if (_currentAction == "sleepy")
            {
                return new[] { "很晚了，电脑也该休息啦。", "今天先到这里，早点睡觉。", "熬夜会把明天的精力提前用掉哦。", "保存进度，然后去睡觉吧。" };
            }

            return _phrases;
        }

        private void ShowSpeech()
        {
            string[] phrases = GetCurrentPhrases();
            string selected = phrases[_random.Next(phrases.Length)];
            if (phrases.Length > 1 && string.Equals(selected, _lastSpokenPhrase,
                StringComparison.Ordinal))
            {
                int currentIndex = Array.IndexOf(phrases, selected);
                selected = phrases[(currentIndex + 1 + _random.Next(phrases.Length - 1)) % phrases.Length];
            }

            ShowSpeech(selected);
        }

        private void ShowSpeech(string message)
        {
            ShowSpeech(message, 5.8);
        }

        private void ShowSpeech(string message, double visibleSeconds)
        {
            _lastSpokenPhrase = message;
            _speechText.Text = message;
            _speechBubble.BeginAnimation(UIElement.OpacityProperty, null);
            _speechBubble.Opacity = 0.0;
            _speechBubble.Visibility = Visibility.Visible;

            DoubleAnimation fadeIn = new DoubleAnimation(0.0, 1.0,
                new Duration(TimeSpan.FromMilliseconds(220.0)));
            _speechBubble.BeginAnimation(UIElement.OpacityProperty, fadeIn);
            _speechTimer.Stop();
            _speechTimer.Interval = TimeSpan.FromSeconds(visibleSeconds);
            _speechTimer.Start();

            if (_autoBubbles)
            {
                _bubbleRotationTimer.Stop();
                ScheduleNextBubble();
                _bubbleRotationTimer.Start();
            }
        }

        private void ShowScheduleInfo()
        {
            MessageBox.Show(this,
                "06:30–09:30  早安问候\n" +
                "11:30–13:00  午餐提醒\n" +
                "15:00–16:00  喝水伸展\n" +
                "18:00–19:00  准备下班\n" +
                "19:00–23:00  少加班提醒\n" +
                "23:00–06:30  催睡提醒\n\n" +
                "其余时间保持待机，每半小时会短暂出现加油动作。",
                "Friend Agent Desktop 提醒时间表", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private void ToggleVisibility()
        {
            if (IsVisible)
            {
                Hide();
            }
            else
            {
                RestoreAndActivate();
            }
        }

        private void ToggleClickThrough()
        {
            if (_windowHandle == IntPtr.Zero)
            {
                return;
            }

            _clickThrough = !_clickThrough;
            int styles = GetWindowLong(_windowHandle, GwlExStyle);
            if (_clickThrough)
            {
                styles |= WsExTransparent;
                ShowTrayTip("鼠标穿透已开启", "可通过右下角托盘图标关闭鼠标穿透。");
            }
            else
            {
                styles &= ~WsExTransparent;
            }

            SetWindowLong(_windowHandle, GwlExStyle, styles);
            UpdateMenuStates();
        }

        private void ShowTrayTip(string title, string message)
        {
            _notifyIcon.BalloonTipTitle = title;
            _notifyIcon.BalloonTipText = message;
            _notifyIcon.BalloonTipIcon = Forms.ToolTipIcon.Info;
            _notifyIcon.ShowBalloonTip(2400);
        }

        private void UpdateMenuStates()
        {
            if (_pauseMenuItem == null)
            {
                return;
            }

            _pauseMenuItem.Header = _animationPaused ? "继续动画" : "暂停动画";
            _autoActionsMenuItem.IsChecked = _autoActions;
            _autoBubblesMenuItem.IsChecked = _autoBubbles;
            _chatPanelMenuItem.Header = _chatPanelVisible ? "隐藏聊天输入框" : "显示聊天输入框";
            _chatPanelMenuItem.IsChecked = _chatPanelVisible;
            _proactiveMenuItem.IsChecked = AgentSettingsStore.Load().ProactiveEnabled;
            _topmostMenuItem.IsChecked = Topmost;
            _clickThroughMenuItem.Header = _clickThrough ? "关闭鼠标穿透" : "开启鼠标穿透";
            _clickThroughMenuItem.IsChecked = _clickThrough;
            _startupMenuItem.IsChecked = IsStartupEnabled();
        }

        private void ToggleStartup()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKeyPath, true))
                {
                    if (key == null)
                    {
                        throw new InvalidOperationException("无法打开 Windows 启动项设置。");
                    }

                    if (IsStartupEnabled())
                    {
                        key.DeleteValue(RunValueName, false);
                        ShowTrayTip("已关闭开机启动", "Friend Agent Desktop将不会随 Windows 自动启动。");
                    }
                    else
                    {
                        string executable = Assembly.GetExecutingAssembly().Location;
                        key.SetValue(RunValueName, "\"" + executable + "\"");
                        ShowTrayTip("已开启开机启动", "请勿删除或移动当前程序文件。");
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("无法修改开机启动设置：\n" + ex.Message,
                    "Friend Agent Desktop", MessageBoxButton.OK, MessageBoxImage.Warning);
            }

            UpdateMenuStates();
        }

        private bool IsStartupEnabled()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKeyPath, false))
                {
                    if (key == null)
                    {
                        return false;
                    }

                    string value = key.GetValue(RunValueName) as string;
                    string executable = Assembly.GetExecutingAssembly().Location;
                    return !string.IsNullOrEmpty(value) &&
                        value.IndexOf(executable, StringComparison.OrdinalIgnoreCase) >= 0;
                }
            }
            catch
            {
                return false;
            }
        }

        private void ResetPositionAndSize()
        {
            Width = DefaultWidth;
            Height = DefaultWidth * AspectRatio;
            PlaceAtBottomRight();
            SaveWindowState();
        }

        private void PlaceAtBottomRight()
        {
            Left = SystemParameters.WorkArea.Right - Width - 22.0;
            Top = SystemParameters.WorkArea.Bottom - Height - 18.0;
        }

        private void EnsureVisibleOnScreen()
        {
            double leftLimit = SystemParameters.VirtualScreenLeft;
            double topLimit = SystemParameters.VirtualScreenTop;
            double rightLimit = leftLimit + SystemParameters.VirtualScreenWidth;
            double bottomLimit = topLimit + SystemParameters.VirtualScreenHeight;

            if (double.IsNaN(Left) || double.IsNaN(Top) ||
                Left > rightLimit - 60.0 || Top > bottomLimit - 60.0 ||
                Left + Width < leftLimit + 60.0 || Top + Height < topLimit + 60.0)
            {
                PlaceAtBottomRight();
            }
        }

        private void LoadWindowState()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(SettingsKeyPath, false))
                {
                    if (key == null)
                    {
                        PlaceAtBottomRight();
                        return;
                    }

                    double width = ReadDouble(key, "Width", DefaultWidth);
                    Width = Math.Max(MinPetWidth, Math.Min(MaxPetWidth, width));
                    Height = Width * AspectRatio;
                    Left = ReadDouble(key, "Left", SystemParameters.WorkArea.Right - Width - 22.0);
                    Top = ReadDouble(key, "Top", SystemParameters.WorkArea.Bottom - Height - 18.0);
                    object topmostValue = key.GetValue("Topmost");
                    if (topmostValue != null)
                    {
                        Topmost = Convert.ToInt32(topmostValue, CultureInfo.InvariantCulture) != 0;
                    }

                    object autoBubblesValue = key.GetValue("AutoBubbles");
                    if (autoBubblesValue != null)
                    {
                        _autoBubbles = Convert.ToInt32(autoBubblesValue,
                            CultureInfo.InvariantCulture) != 0;
                    }
                }
            }
            catch
            {
                Width = DefaultWidth;
                Height = DefaultWidth * AspectRatio;
                PlaceAtBottomRight();
            }
        }

        private static double ReadDouble(RegistryKey key, string name, double fallback)
        {
            object value = key.GetValue(name);
            double parsed;
            if (value != null && double.TryParse(value.ToString(), NumberStyles.Float,
                CultureInfo.InvariantCulture, out parsed))
            {
                return parsed;
            }

            return fallback;
        }

        private void SaveWindowState()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(SettingsKeyPath))
                {
                    if (key == null)
                    {
                        return;
                    }

                    key.SetValue("Width", Width.ToString(CultureInfo.InvariantCulture));
                    key.SetValue("Left", Left.ToString(CultureInfo.InvariantCulture));
                    key.SetValue("Top", Top.ToString(CultureInfo.InvariantCulture));
                    key.SetValue("Topmost", Topmost ? 1 : 0, RegistryValueKind.DWord);
                    key.SetValue("AutoBubbles", _autoBubbles ? 1 : 0, RegistryValueKind.DWord);
                }
            }
            catch
            {
                // The pet remains usable even if preferences cannot be persisted.
            }
        }

        private void OnClosing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            if (!_isExiting)
            {
                e.Cancel = true;
                Hide();
                ShowTrayTip("Friend Agent Desktop仍在运行", "双击右下角托盘图标可以重新显示。");
            }
        }

        private void ExitApplication()
        {
            if (_isExiting)
            {
                return;
            }

            _isExiting = true;
            SaveWindowState();
            Close();
        }

        private void OnClosed(object sender, EventArgs e)
        {
            PetLog.Write("Window closed.");
            _speechTimer.Stop();
            _bubbleRotationTimer.Stop();
            _scheduleTimer.Stop();
            _reminderTimer.Stop();
            _proactiveTimer.Stop();
            _notifyIcon.Visible = false;
            _notifyIcon.Dispose();
            _app.Shutdown();
        }
    }
}
