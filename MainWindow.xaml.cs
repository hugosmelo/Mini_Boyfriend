using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Friend
{
    public partial class MainWindow : Window
    {
        private const double ExitEdgeTolerance = 6.0;
        private const double GroundOffset = 12.0;
        private const double IdleWalkDistance = 96.0;
        private const double IdleWalkStep = 6.0;
        private static readonly string[] WalkingLeftFrames =
        {
            "walking1.png", "walking2.png"
        };
        private static readonly string[] WalkingRightFrames =
        {
            "walking3.png", "walking4.png"
        };

        private readonly List<string> _messages;
        private readonly Random _random = new Random();
        private readonly Dictionary<string, BitmapImage> _imageCache = new Dictionary<string, BitmapImage>();
        private readonly DispatcherTimer _messageTimer;
        private readonly DispatcherTimer _bubbleTimer;
        private readonly DispatcherTimer _mediaTimer;
        private readonly DispatcherTimer _walkTimer;
        private readonly DispatcherTimer _idleWalkTimer;
        private readonly DispatcherTimer _fartTimer;
        private readonly ScaleTransform _bubbleScale = new ScaleTransform(0.9, 0.9);
        private readonly TranslateTransform _bubbleLift = new TranslateTransform(0.0, 5.0);

        private string _currentMessage = String.Empty;
        private string _currentPose = String.Empty;
        private bool _bubbleVisible;
        private bool _manualMovieMode;
        private bool _automaticMovieDetectionEnabled = true;
        private bool _automaticMovieMode;
        private bool _isDragging;
        private bool _isPickupMode;
        private bool _isIdleWalking;
        private bool _isDropping;
        private bool _isFarting;
        private bool _idleWalkRight;
        private bool _walkingRight;
        private bool _roamTowardLeft = true;
        private bool _hasPendingMessage;
        private int _walkingFrameIndex;
        private int _idleWalkStepsRemaining;
        private string _pendingMessage = String.Empty;
        private double _idleWalkDestination;
        private double _dragPointerOffsetX;
        private double _dragPointerOffsetY;
        private double _homeLeft;
        private double _homeTop;

        public MainWindow()
        {
            InitializeComponent();

            TransformGroup bubbleTransform = new TransformGroup();
            bubbleTransform.Children.Add(_bubbleScale);
            bubbleTransform.Children.Add(_bubbleLift);
            BubbleContainer.RenderTransform = bubbleTransform;
            BubbleContainer.RenderTransformOrigin = new Point(0.5, 1.0);

            _messages = LoadMessages();

            _messageTimer = new DispatcherTimer();
            _messageTimer.Interval = TimeSpan.FromSeconds(30);
            _messageTimer.Tick += OnMessageTimerTick;

            _bubbleTimer = new DispatcherTimer();
            _bubbleTimer.Interval = TimeSpan.FromSeconds(5);
            _bubbleTimer.Tick += OnBubbleTimerTick;

            _mediaTimer = new DispatcherTimer();
            _mediaTimer.Interval = TimeSpan.FromSeconds(2);
            _mediaTimer.Tick += OnMediaTimerTick;

            _walkTimer = new DispatcherTimer();
            _walkTimer.Interval = TimeSpan.FromMilliseconds(180);
            _walkTimer.Tick += OnWalkTimerTick;

            _idleWalkTimer = new DispatcherTimer();
            _idleWalkTimer.Interval = TimeSpan.FromSeconds(12);
            _idleWalkTimer.Tick += OnIdleWalkTimerTick;

            _fartTimer = new DispatcherTimer();
            _fartTimer.Interval = TimeSpan.FromMilliseconds(1000);
            _fartTimer.Tick += OnFartTimerTick;

            PositionNearTaskbar();
            AvatarImage.MouseLeftButtonDown += OnAvatarMouseLeftButtonDown;
            AvatarImage.MouseMove += OnAvatarMouseMove;
            AvatarImage.MouseLeftButtonUp += OnAvatarMouseLeftButtonUp;
            AvatarImage.ContextMenu = CreateContextMenu();
            BubbleBorder.ContextMenu = CreateContextMenu();
            BubbleContainer.ContextMenu = CreateContextMenu();
            Loaded += OnWindowLoaded;
            Closed += OnWindowClosed;
        }

        private void OnWindowLoaded(object sender, RoutedEventArgs e)
        {
            ClampAvatarToWorkArea();
            ShowMessage(_messages.Count > 0 ? _messages[0] : "Add messages to lines.txt");

            _messageTimer.Start();
            _mediaTimer.Start();
            _idleWalkTimer.Start();
        }

        private void OnWindowClosed(object sender, EventArgs e)
        {
            _messageTimer.Stop();
            _bubbleTimer.Stop();
            _mediaTimer.Stop();
            _walkTimer.Stop();
            _idleWalkTimer.Stop();
            _fartTimer.Stop();
        }

        private static List<string> LoadMessages()
        {
            string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "lines.txt");
            List<string> messages = new List<string>();

            if (!File.Exists(path))
            {
                return messages;
            }

            string[] lines = File.ReadAllLines(path, Encoding.UTF8);
            foreach (string line in lines)
            {
                string message = line.Trim();
                if (message.Length > 0)
                {
                    messages.Add(message);
                }
            }

            return messages;
        }

        private void PositionNearTaskbar()
        {
            Rect workArea = SystemParameters.WorkArea;
            _homeLeft = Math.Max(workArea.Left + (workArea.Width / 2.0), workArea.Right - Width - 8.0);
            // Start the avatar 12 pixels below the taskbar edge.
            _homeTop = workArea.Bottom - Height + 4.0 + GroundOffset;
            Left = _homeLeft;
            Top = _homeTop;
        }

        private void ClampAvatarToWorkArea()
        {
            double minLeft;
            double maxLeft;
            double minTop;
            double maxTop;
            GetAvatarWindowLimits(out minLeft, out maxLeft, out minTop, out maxTop);

            Left = Math.Max(minLeft, Math.Min(Left, maxLeft));
            Top = Math.Max(minTop, Math.Min(Top, maxTop));

            Rect workArea = SystemParameters.WorkArea;
            Point avatarOffset = AvatarImage.TranslatePoint(new Point(0.0, 0.0), this);
            double avatarRight = Left + avatarOffset.X + AvatarImage.ActualWidth;
            if (avatarRight >= workArea.Right - ExitEdgeTolerance)
            {
                Left = Math.Max(minLeft, Left - 16.0);
            }

            _homeLeft = Left;
            _homeTop = Top;
        }

        private void GetAvatarWindowLimits(
            out double minLeft,
            out double maxLeft,
            out double minTop,
            out double maxTop)
        {
            Rect workArea = SystemParameters.WorkArea;
            Point avatarOffset = AvatarImage.TranslatePoint(new Point(0.0, 0.0), this);

            minLeft = workArea.Left - avatarOffset.X;
            maxLeft = workArea.Right - avatarOffset.X - AvatarImage.ActualWidth;
            minTop = workArea.Top - avatarOffset.Y;
            maxTop = workArea.Bottom + GroundOffset - avatarOffset.Y - AvatarImage.ActualHeight;
        }

        private double GetAvatarGroundTop()
        {
            Rect workArea = SystemParameters.WorkArea;
            Point avatarOffset = AvatarImage.TranslatePoint(new Point(0.0, 0.0), this);
            return workArea.Bottom + GroundOffset - avatarOffset.Y - AvatarImage.ActualHeight;
        }

        private void OnMessageTimerTick(object sender, EventArgs e)
        {
            if (_messages.Count == 0)
            {
                ShowMessage("Add messages to lines.txt");
                return;
            }

            if (_messages.Count == 1)
            {
                ShowMessage(_messages[0]);
                return;
            }

            List<string> choices = new List<string>();
            for (int i = 1; i < _messages.Count; i++)
            {
                if (!String.Equals(_messages[i], _currentMessage, StringComparison.Ordinal))
                {
                    choices.Add(_messages[i]);
                }
            }

            if (choices.Count == 0)
            {
                for (int i = 1; i < _messages.Count; i++)
                {
                    choices.Add(_messages[i]);
                }
            }

            ShowMessage(choices[_random.Next(choices.Count)]);
        }

        private void ShowMessage(string message)
        {
            if (_isPickupMode || _isIdleWalking || _isFarting || _walkTimer.IsEnabled)
            {
                _pendingMessage = message;
                _hasPendingMessage = true;
                return;
            }

            _currentMessage = message;
            _bubbleVisible = true;
            BubbleText.Text = message;
            BubbleContainer.BeginAnimation(UIElement.OpacityProperty, null);
            BubbleContainer.Opacity = 0;
            BubbleContainer.Visibility = Visibility.Visible;

            _bubbleScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            _bubbleScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            _bubbleLift.BeginAnimation(TranslateTransform.YProperty, null);
            _bubbleScale.ScaleX = 0.9;
            _bubbleScale.ScaleY = 0.9;
            _bubbleLift.Y = 5.0;

            BubbleContainer.BeginAnimation(
                UIElement.OpacityProperty,
                new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(180))
                {
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                });
            _bubbleScale.BeginAnimation(
                ScaleTransform.ScaleXProperty,
                new DoubleAnimation(0.9, 1.0, TimeSpan.FromMilliseconds(260))
                {
                    EasingFunction = new BackEase { Amplitude = 0.12, EasingMode = EasingMode.EaseOut }
                });
            _bubbleScale.BeginAnimation(
                ScaleTransform.ScaleYProperty,
                new DoubleAnimation(0.9, 1.0, TimeSpan.FromMilliseconds(260))
                {
                    EasingFunction = new BackEase { Amplitude = 0.12, EasingMode = EasingMode.EaseOut }
                });
            _bubbleLift.BeginAnimation(
                TranslateTransform.YProperty,
                new DoubleAnimation(5.0, 0.0, TimeSpan.FromMilliseconds(220))
                {
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                });

            _bubbleTimer.Stop();
            _bubbleTimer.Start();
            RefreshPose();
        }

        private void OnBubbleTimerTick(object sender, EventArgs e)
        {
            _bubbleTimer.Stop();
            _bubbleVisible = false;
            RefreshPose();

            DoubleAnimation fadeOut = new DoubleAnimation(0.0, TimeSpan.FromMilliseconds(140));
            fadeOut.Completed += delegate
            {
                BubbleContainer.Visibility = Visibility.Collapsed;
            };
            BubbleContainer.BeginAnimation(UIElement.OpacityProperty, fadeOut);
        }

        private void OnMediaTimerTick(object sender, EventArgs e)
        {
            bool movieMode = _automaticMovieDetectionEnabled && IsLikelyMediaWindowForeground();
            if (movieMode != _automaticMovieMode)
            {
                _automaticMovieMode = movieMode;
                RefreshPose();
            }
        }

        private void RefreshPose()
        {
            if (_isPickupMode)
            {
                StopWalkingAnimation();
                SetPose("pickup.png");
                return;
            }

            if (_isFarting)
            {
                StopWalkingAnimation();
                SetPose("farting.png");
                return;
            }

            if (_isIdleWalking)
            {
                StartWalkingAnimation(_idleWalkRight);
                return;
            }

            StopWalkingAnimation();

            if (_hasPendingMessage)
            {
                string message = _pendingMessage;
                _pendingMessage = String.Empty;
                _hasPendingMessage = false;
                ShowMessage(message);
                return;
            }

            string pose;

            if (_bubbleVisible && _currentMessage.IndexOf("<3", StringComparison.Ordinal) >= 0)
            {
                pose = "loving.png";
            }
            else if (_bubbleVisible && IsCompliment(_currentMessage))
            {
                pose = "smiling.png";
            }
            else if (_bubbleVisible)
            {
                pose = "talking.png";
            }
            else if (_manualMovieMode || _automaticMovieMode)
            {
                pose = "movie.png";
            }
            else
            {
                pose = "standing.png";
            }

            SetPose(pose);
        }

        private void StartWalkingAnimation(bool movingRight)
        {
            if (_walkTimer.IsEnabled && _walkingRight == movingRight)
            {
                return;
            }

            _walkTimer.Stop();

            HideBubbleForMovement();

            _walkingRight = movingRight;
            _walkingFrameIndex = 0;
            SetPose(GetWalkingFrames()[_walkingFrameIndex]);
            _walkTimer.Start();
        }

        private void StopWalkingAnimation()
        {
            _walkTimer.Stop();
        }

        private void HideBubbleForMovement()
        {
            if (_bubbleVisible)
            {
                _pendingMessage = _currentMessage;
                _hasPendingMessage = true;
            }

            _bubbleVisible = false;
            _bubbleTimer.Stop();
            BubbleContainer.BeginAnimation(UIElement.OpacityProperty, null);
            BubbleContainer.Opacity = 0;
            BubbleContainer.Visibility = Visibility.Collapsed;
        }

        private void OnWalkTimerTick(object sender, EventArgs e)
        {
            string[] frames = GetWalkingFrames();
            _walkingFrameIndex = (_walkingFrameIndex + 1) % frames.Length;
            SetPose(frames[_walkingFrameIndex]);

            if (!_isIdleWalking)
            {
                return;
            }

            Left = _idleWalkRight
                ? Math.Min(_idleWalkDestination, Left + IdleWalkStep)
                : Math.Max(_idleWalkDestination, Left - IdleWalkStep);
            _idleWalkStepsRemaining--;

            if (_idleWalkStepsRemaining <= 0)
            {
                Left = _idleWalkDestination;
                _isIdleWalking = false;
                StopWalkingAnimation();
                RefreshPose();
            }
        }

        private string[] GetWalkingFrames()
        {
            return _walkingRight ? WalkingRightFrames : WalkingLeftFrames;
        }

        private void OnIdleWalkTimerTick(object sender, EventArgs e)
        {
            if (_isDragging || _isPickupMode || _isIdleWalking || _isDropping || _isFarting ||
                _bubbleVisible || _hasPendingMessage)
            {
                return;
            }

            double minLeft;
            double maxLeft;
            double minTop;
            double maxTop;
            GetAvatarWindowLimits(out minLeft, out maxLeft, out minTop, out maxTop);

            double destination = _roamTowardLeft
                ? Math.Max(minLeft, _homeLeft - IdleWalkDistance)
                : Math.Min(maxLeft, _homeLeft);
            Top = Math.Max(minTop, Math.Min(_homeTop, maxTop));
            _roamTowardLeft = !_roamTowardLeft;
            _isIdleWalking = true;
            _idleWalkRight = destination > Left;
            _idleWalkDestination = destination;
            _idleWalkStepsRemaining = (int)Math.Ceiling(
                Math.Abs(_idleWalkDestination - Left) / IdleWalkStep);
            StartWalkingAnimation(_idleWalkRight);
        }

        private void OnFartTimerTick(object sender, EventArgs e)
        {
            _fartTimer.Stop();
            if (!_isFarting)
            {
                return;
            }

            _isFarting = false;
            RefreshPose();
        }

        private static bool IsCompliment(string message)
        {
            string lower = message.ToLowerInvariant();
            return lower.Contains("bonita") || lower.Contains("cabelo") || lower.Contains("anel") ||
                   lower.Contains("colar") || lower.Contains("tese") || lower.Contains("beautiful");
        }

        private void SetPose(string fileName)
        {
            if (String.Equals(_currentPose, fileName, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            BitmapImage bitmap = GetImage(fileName);
            if (bitmap == null)
            {
                return;
            }

            _currentPose = fileName;
            AvatarImage.BeginAnimation(UIElement.OpacityProperty, null);
            AvatarImage.Opacity = 1.0;
            AvatarImage.Source = bitmap;
        }

        private BitmapImage GetImage(string fileName)
        {
            BitmapImage cached;
            if (_imageCache.TryGetValue(fileName, out cached))
            {
                return cached;
            }

            string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "img", fileName);
            if (!File.Exists(path))
            {
                return null;
            }

            BitmapImage bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.DecodePixelHeight = 146;
            bitmap.UriSource = new Uri(path, UriKind.Absolute);
            bitmap.EndInit();
            bitmap.Freeze();
            _imageCache[fileName] = bitmap;
            return bitmap;
        }

        private ContextMenu CreateContextMenu()
        {
            ContextMenu menu = new ContextMenu();

            MenuItem startupItem = new MenuItem
            {
                Header = "Start with Windows",
                IsCheckable = true,
                IsChecked = StartupRegistration.IsEnabled()
            };
            startupItem.Click += delegate
            {
                try
                {
                    StartupRegistration.SetEnabled(startupItem.IsChecked);
                }
                catch (Exception ex)
                {
                    startupItem.IsChecked = !startupItem.IsChecked;
                    MessageBox.Show(this, ex.Message, "Friend Avatar", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            };

            MenuItem movieItem = new MenuItem
            {
                Header = "Detect Stremio / Chrome video",
                IsCheckable = true,
                IsChecked = _automaticMovieDetectionEnabled
            };
            movieItem.Click += delegate
            {
                _automaticMovieDetectionEnabled = movieItem.IsChecked;
                if (!_automaticMovieDetectionEnabled)
                {
                    _automaticMovieMode = false;
                }

                RefreshPose();
            };

            MenuItem manualMovieItem = new MenuItem
            {
                Header = "Watching a video (manual)",
                IsCheckable = true,
                IsChecked = _manualMovieMode
            };
            manualMovieItem.Click += delegate
            {
                _manualMovieMode = manualMovieItem.IsChecked;
                RefreshPose();
            };

            menu.Items.Add(startupItem);
            menu.Items.Add(movieItem);
            menu.Items.Add(manualMovieItem);
            menu.Items.Add(new Separator());

            MenuItem dismissItem = new MenuItem { Header = "Dismiss until next sign-in" };
            dismissItem.Click += delegate { Close(); };
            menu.Items.Add(dismissItem);

            menu.Opened += delegate
            {
                startupItem.IsChecked = StartupRegistration.IsEnabled();
                movieItem.IsChecked = _automaticMovieDetectionEnabled;
                manualMovieItem.IsChecked = _manualMovieMode;
            };

            return menu;
        }

        private void OnAvatarMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (_isFarting)
            {
                _fartTimer.Stop();
                _isFarting = false;
            }

            if (_isDropping)
            {
                double currentTop = Top;
                BeginAnimation(Window.TopProperty, null);
                Top = currentTop;
                _isDropping = false;
            }

            if (_isIdleWalking)
            {
                _isIdleWalking = false;
                _idleWalkStepsRemaining = 0;
                StopWalkingAnimation();
            }

            Point grabPoint = e.GetPosition(AvatarImage);
            _dragPointerOffsetX = grabPoint.X;
            _dragPointerOffsetY = grabPoint.Y;
            _isDragging = true;
            _isPickupMode = true;
            StopWalkingAnimation();
            HideBubbleForMovement();
            SetPose("pickup.png");
            AvatarImage.CaptureMouse();
            e.Handled = true;
        }

        private void OnAvatarMouseMove(object sender, MouseEventArgs e)
        {
            if (!_isDragging || e.LeftButton != MouseButtonState.Pressed)
            {
                return;
            }

            Point cursorInWindow = e.GetPosition(RootGrid);
            double minLeft;
            double maxLeft;
            double minTop;
            double maxTop;
            GetAvatarWindowLimits(out minLeft, out maxLeft, out minTop, out maxTop);
            Point avatarOffset = AvatarImage.TranslatePoint(new Point(0.0, 0.0), this);

            double cursorScreenX = Left + cursorInWindow.X;
            double cursorScreenY = Top + cursorInWindow.Y;
            double desiredLeft = cursorScreenX - avatarOffset.X - _dragPointerOffsetX;
            double desiredTop = cursorScreenY - avatarOffset.Y - _dragPointerOffsetY;
            Left = Math.Max(minLeft, Math.Min(desiredLeft, maxLeft));
            Top = Math.Max(minTop, Math.Min(desiredTop, maxTop));
        }

        private void OnAvatarMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (!_isDragging)
            {
                return;
            }

            _isDragging = false;
            AvatarImage.ReleaseMouseCapture();
            e.Handled = true;

            if (IsAtExitEdge())
            {
                _isPickupMode = false;
                Close();
                return;
            }

            DropToGround();
        }

        private void DropToGround()
        {
            double groundTop = GetAvatarGroundTop();

            double fallDistance = Math.Max(0.0, groundTop - Top);
            if (fallDistance <= 0.5)
            {
                FinishDrop(groundTop);
                return;
            }

            _isDropping = true;
            double durationMilliseconds = Math.Max(120.0, Math.Min(800.0, fallDistance * 1.5));
            DoubleAnimation fall = new DoubleAnimation(
                Top,
                groundTop,
                TimeSpan.FromMilliseconds(durationMilliseconds))
            {
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn }
            };
            fall.Completed += delegate { FinishDrop(groundTop); };
            BeginAnimation(Window.TopProperty, fall);
        }

        private void FinishDrop(double groundTop)
        {
            BeginAnimation(Window.TopProperty, null);
            Top = groundTop;
            _isDropping = false;
            _isPickupMode = false;
            _homeLeft = Left;
            _homeTop = Top;
            _roamTowardLeft = true;
            _isFarting = true;
            SetPose("farting.png");
            _fartTimer.Stop();
            _fartTimer.Start();
        }

        private bool IsAtExitEdge()
        {
            Rect workArea = SystemParameters.WorkArea;
            Point avatarOffset = AvatarImage.TranslatePoint(new Point(0.0, 0.0), this);
            double avatarLeft = Left + avatarOffset.X;
            double avatarTop = Top + avatarOffset.Y;
            double avatarRight = avatarLeft + AvatarImage.ActualWidth;

            return avatarLeft <= workArea.Left + ExitEdgeTolerance ||
                   avatarTop <= workArea.Top + ExitEdgeTolerance ||
                   avatarRight >= workArea.Right - ExitEdgeTolerance;
        }

        private static bool IsLikelyMediaWindowForeground()
        {
            IntPtr window = GetForegroundWindow();
            if (window == IntPtr.Zero)
            {
                return false;
            }

            uint processId;
            GetWindowThreadProcessId(window, out processId);
            if (processId == 0)
            {
                return false;
            }

            try
            {
                using (Process process = Process.GetProcessById((int)processId))
                {
                    string processName = process.ProcessName.ToLowerInvariant();
                    string title = GetWindowTitle(window).ToLowerInvariant();

                    // Stremio is treated as a video app while its window is in the foreground.
                    if (processName.Contains("stremio"))
                    {
                        return true;
                    }

                    // Chrome exposes the active tab title. These common video services are a best-effort hint.
                    if (processName == "chrome")
                    {
                        string[] videoTitleHints =
                        {
                            "youtube", "netflix", "prime video", "disney+", "twitch",
                            "vimeo", "crunchyroll", "hulu", "max", "rtp play", "hdtodayz"
                        };

                        foreach (string hint in videoTitleHints)
                        {
                            if (title.Contains(hint))
                            {
                                return true;
                            }
                        }
                    }
                }
            }
            catch
            {
                // The foreground window may close while its process information is being read.
            }

            return false;
        }

        private static string GetWindowTitle(IntPtr window)
        {
            StringBuilder title = new StringBuilder(512);
            GetWindowText(window, title, title.Capacity);
            return title.ToString();
        }

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetWindowText(IntPtr window, StringBuilder title, int maxCount);

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);
    }

    internal static class StartupRegistration
    {
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string SettingsKey = @"Software\FriendAvatar";
        private const string StartupValueName = "FriendAvatar";
        private const string ConfiguredValueName = "StartupConfigured";

        public static bool IsEnabled()
        {
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKey, false))
            {
                return key != null && key.GetValue(StartupValueName) != null;
            }
        }

        public static void SetEnabled(bool enabled)
        {
            using (RegistryKey run = Registry.CurrentUser.CreateSubKey(RunKey))
            {
                if (run == null)
                {
                    throw new InvalidOperationException("Windows could not update the current user's startup settings.");
                }

                if (enabled)
                {
                    string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                    string launcherPath = Path.Combine(desktop, "FriendLauncher.exe");
                    if (!File.Exists(launcherPath))
                    {
                        throw new FileNotFoundException("FriendLauncher.exe must be on the Desktop to enable sign-in startup.", launcherPath);
                    }

                    run.SetValue(StartupValueName, "\"" + launcherPath + "\" --startup");
                }
                else
                {
                    run.DeleteValue(StartupValueName, false);
                }
            }

            using (RegistryKey settings = Registry.CurrentUser.CreateSubKey(SettingsKey))
            {
                if (settings != null)
                {
                    settings.SetValue(ConfiguredValueName, 1, RegistryValueKind.DWord);
                }
            }
        }
    }
}
