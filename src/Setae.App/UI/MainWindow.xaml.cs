using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Setae.App.Audio;
using Setae.App.Infrastructure;
using Setae.App.Monitoring;
using MediaBrush = System.Windows.Media.Brush;

namespace Setae.App.UI;

public partial class MainWindow : Window
{
    private const double UiRefreshMilliseconds = 34;
    private const string MinimumDurationHelp = "How long the level must remain above the threshold before an alert is triggered. This avoids false alerts from brief peaks.";
    private const string CooldownHelp = "Time between alerts to avoid repeated notifications. Set to 0 to disable the wait.";

    private readonly SettingsStore _settingsStore;
    private readonly AudioDeviceService _deviceService;
    private readonly AudioMonitor _monitor;
    private readonly BeepPlayer _beepPlayer;
    private readonly DispatcherTimer _uiTimer;
    private readonly DispatcherTimer _restoreNoticeTimer;

    private readonly MediaBrush _normalFillBrush;
    private readonly MediaBrush _warningFillBrush;
    private readonly MediaBrush _dangerFillBrush;
    private readonly MediaBrush _inactiveFillBrush;
    private readonly MediaBrush _dangerBrush;
    private readonly MediaBrush _mutedBrush;

    private AppSettings _settings;
    private string? _deviceNotice;
    private string? _settingsNotice;
    private bool _loadingUi;
    private bool _exitRequested;
    private bool _disposed;
    private bool _syncingSettingsButton;
    private (string Label, string AccessibleName)? _pendingMonitorAction;
    private int _lastMeterPercent = -1;
    private string? _lastMeterDescription;
    private int _monitorOperationVersion;

    public MainWindow(
        SettingsStore settingsStore,
        AudioDeviceService deviceService,
        AppSettings settings,
        string? settingsWarning)
    {
        InitializeComponent();

        _settingsStore = settingsStore;
        _deviceService = deviceService;
        _settings = settings;
        _settingsNotice = settingsWarning;

        _monitor = new AudioMonitor(deviceService);
        _monitor.AlertTriggered += Monitor_OnAlertTriggered;
        _beepPlayer = new BeepPlayer();

        _normalFillBrush = (MediaBrush)FindResource("NormalFillBrush");
        _warningFillBrush = (MediaBrush)FindResource("WarningFillBrush");
        _dangerFillBrush = (MediaBrush)FindResource("DangerFillBrush");
        _inactiveFillBrush = (MediaBrush)FindResource("InactiveFillBrush");
        _dangerBrush = (MediaBrush)FindResource("DangerBrush");
        _mutedBrush = (MediaBrush)FindResource("MutedTextBrush");

        _uiTimer = new DispatcherTimer(DispatcherPriority.Background, Dispatcher)
        {
            Interval = TimeSpan.FromMilliseconds(UiRefreshMilliseconds)
        };
        _uiTimer.Tick += UiTimer_OnTick;

        _restoreNoticeTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(3)
        };
        _restoreNoticeTimer.Tick += RestoreNoticeTimer_OnTick;

        ConfigureControls();
        ThresholdSlider.ValueChanged += ThresholdSlider_OnValueChanged;

        Topmost = settings.Topmost;
        ApplySavedWindowLayout(settings);
        MaxHeight = Math.Max(320, SystemParameters.WorkArea.Height - 24);
        SourceInitialized += Window_OnSourceInitialized;
        Loaded += Window_OnLoaded;
        SizeChanged += Window_OnSizeChanged;
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    private void Window_OnSourceInitialized(object? sender, EventArgs e)
    {
        var handle = new System.Windows.Interop.WindowInteropHelper(this).Handle;
        if (handle == IntPtr.Zero)
        {
            return;
        }

        var dark = 1;
        _ = DwmSetWindowAttribute(handle, 20, ref dark, sizeof(int));
        _ = DwmSetWindowAttribute(handle, 19, ref dark, sizeof(int));

        var caption = ToColorRef(GetResourceColor("CanvasBrush"));
        _ = DwmSetWindowAttribute(handle, 35, ref caption, sizeof(int));

        var text = ToColorRef(GetResourceColor("TextBrush"));
        _ = DwmSetWindowAttribute(handle, 36, ref text, sizeof(int));

        var border = ToColorRef(GetResourceColor("PanelBorderBrush"));
        _ = DwmSetWindowAttribute(handle, 34, ref border, sizeof(int));
    }

    private Color GetResourceColor(string key)
    {
        return FindResource(key) is SolidColorBrush brush
            ? brush.Color
            : Colors.Transparent;
    }

    private static int ToColorRef(Color color)
    {
        return color.R | color.G << 8 | color.B << 16;
    }

    public void DisposeForApplicationExit()
    {
        if (_disposed)
        {
            return;
        }

        if (!_exitRequested)
        {
            _exitRequested = true;
            PersistSettings();
        }

        _uiTimer.Stop();
        _restoreNoticeTimer.Stop();
        RestoreNoticeText.BeginAnimation(OpacityProperty, null);
        SettingsPanel.BeginAnimation(MaxHeightProperty, null);
        SettingsPanel.BeginAnimation(OpacityProperty, null);
        SettingsPanelTranslate.BeginAnimation(TranslateTransform.YProperty, null);
        Task.Run(() => _monitor.Dispose()).GetAwaiter().GetResult();
        _beepPlayer.Dispose();
        _disposed = true;
    }

    private void ConfigureControls()
    {
        var minimumThreshold = MonitoringPreferencesValidator.MinimumThreshold;
        var maximumThreshold = MonitoringPreferencesValidator.MaximumThreshold;
        var threshold = MonitoringPreferencesFormat.NormalizeThreshold(_settings.Monitoring.Threshold);
        var thresholdHelp =
            $"Level above which the input is considered too loud. Scale from {MonitoringPreferencesFormat.FormatThreshold(minimumThreshold)} to {MonitoringPreferencesFormat.FormatThreshold(maximumThreshold)}.";

        ThresholdSlider.Minimum = minimumThreshold;
        ThresholdSlider.Maximum = maximumThreshold;
        ThresholdSlider.Value = threshold;
        ThresholdValueText.Text = MonitoringPreferencesFormat.FormatThreshold(threshold);
        ThresholdInfo.ToolTip = thresholdHelp;
        MinimumDurationInfo.ToolTip = MinimumDurationHelp;
        CooldownInfo.ToolTip = CooldownHelp;
        AutomationProperties.SetHelpText(ThresholdSlider, thresholdHelp);
        AutomationProperties.SetHelpText(HysteresisTextBox, MinimumDurationHelp);
        AutomationProperties.SetHelpText(CooldownTextBox, CooldownHelp);
    }

    private void Window_OnLoaded(object sender, RoutedEventArgs e)
    {
        LoadPreferencesIntoUi();
        RefreshDevices();
        UpdateUi();
        Dispatcher.BeginInvoke(DispatcherPriority.Render, new Action(UpdateUi));
        AnimateContentIn();
    }

    private void AnimateContentIn()
    {
        if (UiMotion.IsReducedMotion)
        {
            ContentRoot.BeginAnimation(OpacityProperty, null);
            ContentRoot.Opacity = 1;
            ContentTranslate.BeginAnimation(TranslateTransform.YProperty, null);
            ContentTranslate.Y = 0;
            return;
        }

        ContentRoot.Opacity = 1;
        ContentTranslate.Y = 0;
        var ease = new QuadraticEase { EasingMode = EasingMode.EaseOut };
        ContentRoot.BeginAnimation(
            OpacityProperty,
            new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180)) { EasingFunction = ease });
        ContentTranslate.BeginAnimation(
            TranslateTransform.YProperty,
            new DoubleAnimation(4, 0, TimeSpan.FromMilliseconds(220))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            });
    }

    private void Window_OnSizeChanged(object sender, SizeChangedEventArgs e)
    {
        KeepWindowWithinWorkArea();
        UpdateUi();
    }

    private void KeepWindowWithinWorkArea()
    {
        if (!IsLoaded)
        {
            return;
        }

        var workArea = SystemParameters.WorkArea;
        MaxHeight = Math.Max(320, workArea.Height - 24);
        var windowRight = Left + ActualWidth;
        var windowBottom = Top + ActualHeight;

        if (windowRight <= workArea.Left
            || Left >= workArea.Right
            || windowBottom <= workArea.Top
            || Top >= workArea.Bottom)
        {
            return;
        }

        if (windowBottom > workArea.Bottom)
        {
            Top = Math.Max(workArea.Top, workArea.Bottom - ActualHeight);
        }

        if (windowRight > workArea.Right)
        {
            Left = Math.Max(workArea.Left, workArea.Right - ActualWidth);
        }
    }

    private void UiTimer_OnTick(object? sender, EventArgs e)
    {
        UpdateUi();
    }

    private void RestoreNoticeTimer_OnTick(object? sender, EventArgs e)
    {
        _restoreNoticeTimer.Stop();

        if (UiMotion.IsReducedMotion)
        {
            RestoreNoticeText.BeginAnimation(OpacityProperty, null);
            RestoreNoticeText.Opacity = 0;
            RestoreNoticeText.Visibility = Visibility.Collapsed;
            return;
        }

        var fadeOut = new DoubleAnimation(
            RestoreNoticeText.Opacity,
            0,
            TimeSpan.FromMilliseconds(180))
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn }
        };
        fadeOut.Completed += (_, _) =>
        {
            if (!_restoreNoticeTimer.IsEnabled)
            {
                RestoreNoticeText.BeginAnimation(OpacityProperty, null);
                RestoreNoticeText.Opacity = 0;
                RestoreNoticeText.Visibility = Visibility.Collapsed;
            }
        };
        RestoreNoticeText.BeginAnimation(OpacityProperty, fadeOut);
    }

    private void SettingsButton_OnChecked(object sender, RoutedEventArgs e)
    {
        if (!_syncingSettingsButton)
        {
            SetSettingsExpanded(true);
        }
    }

    private void SettingsButton_OnUnchecked(object sender, RoutedEventArgs e)
    {
        if (!_syncingSettingsButton)
        {
            SetSettingsExpanded(false);
        }
    }

    private void Window_OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape
            && SettingsButton.IsChecked == true
            && !MicrophoneComboBox.IsDropDownOpen)
        {
            SetSettingsExpanded(false);
            SettingsButton.Focus();
            e.Handled = true;
        }
    }

    private void SetSettingsExpanded(bool expand)
    {
        if (SettingsButton.IsChecked != expand)
        {
            _syncingSettingsButton = true;
            SettingsButton.IsChecked = expand;
            _syncingSettingsButton = false;
        }

        if (expand)
        {
            if (!_monitor.Snapshot.IsRunning)
            {
                RefreshDevices();
            }

            ShowSettingsPanel();
        }
        else
        {
            PersistSettings();
            ApplyPreferencesToControls(_settings.Monitoring);
            HideSettingsPanel();
        }

        UpdateUi();
    }

    private void ShowSettingsPanel()
    {
        var wasVisible = SettingsPanel.Visibility == Visibility.Visible;
        var startHeight = wasVisible ? SettingsPanel.ActualHeight : 0;
        var startOpacity = wasVisible ? SettingsPanel.Opacity : 0;
        var startOffset = wasVisible ? SettingsPanelTranslate.Y : -6;

        SettingsPanel.BeginAnimation(MaxHeightProperty, null);
        SettingsPanel.BeginAnimation(OpacityProperty, null);
        SettingsPanelTranslate.BeginAnimation(TranslateTransform.YProperty, null);
        SettingsPanel.Visibility = Visibility.Visible;
        SettingsPanel.IsEnabled = _pendingMonitorAction is null;

        if (UiMotion.IsReducedMotion)
        {
            SettingsPanel.MaxHeight = double.PositiveInfinity;
            SettingsPanel.Opacity = 1;
            SettingsPanelTranslate.Y = 0;
            return;
        }

        SettingsPanel.MaxHeight = startHeight;
        SettingsPanel.Opacity = startOpacity;
        SettingsPanelTranslate.Y = startOffset;

        var targetHeight = MeasureSettingsPanelHeight();
        if (targetHeight <= 0)
        {
            SettingsPanel.MaxHeight = double.PositiveInfinity;
            SettingsPanel.Opacity = 1;
            SettingsPanelTranslate.Y = 0;
            return;
        }

        var heightAnimation = new DoubleAnimation(
            startHeight,
            targetHeight,
            TimeSpan.FromMilliseconds(230))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        heightAnimation.Completed += (_, _) =>
        {
            if (SettingsButton.IsChecked == true)
            {
                SettingsPanel.BeginAnimation(MaxHeightProperty, null);
                SettingsPanel.MaxHeight = double.PositiveInfinity;
            }
        };
        SettingsPanel.BeginAnimation(MaxHeightProperty, heightAnimation);
        SettingsPanel.BeginAnimation(
            OpacityProperty,
            new DoubleAnimation(startOpacity, 1, TimeSpan.FromMilliseconds(180))
            {
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
            });
        SettingsPanelTranslate.BeginAnimation(
            TranslateTransform.YProperty,
            new DoubleAnimation(startOffset, 0, TimeSpan.FromMilliseconds(230))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            });
    }

    private void HideSettingsPanel()
    {
        if (SettingsPanel.Visibility != Visibility.Visible)
        {
            return;
        }

        var startHeight = SettingsPanel.ActualHeight;
        var startOpacity = SettingsPanel.Opacity;
        var startOffset = SettingsPanelTranslate.Y;

        SettingsPanel.BeginAnimation(MaxHeightProperty, null);
        SettingsPanel.BeginAnimation(OpacityProperty, null);
        SettingsPanelTranslate.BeginAnimation(TranslateTransform.YProperty, null);

        if (UiMotion.IsReducedMotion)
        {
            SettingsPanel.Visibility = Visibility.Collapsed;
            SettingsPanel.MaxHeight = 0;
            SettingsPanel.Opacity = 0;
            SettingsPanelTranslate.Y = -6;
            return;
        }

        SettingsPanel.MaxHeight = startHeight;
        SettingsPanel.Opacity = startOpacity;
        SettingsPanelTranslate.Y = startOffset;

        var heightAnimation = new DoubleAnimation(
            startHeight,
            0,
            TimeSpan.FromMilliseconds(170))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn }
        };
        heightAnimation.Completed += (_, _) =>
        {
            if (SettingsButton.IsChecked != true)
            {
                SettingsPanel.BeginAnimation(MaxHeightProperty, null);
                SettingsPanel.BeginAnimation(OpacityProperty, null);
                SettingsPanelTranslate.BeginAnimation(TranslateTransform.YProperty, null);
                SettingsPanel.Visibility = Visibility.Collapsed;
                SettingsPanel.MaxHeight = 0;
                SettingsPanel.Opacity = 0;
                SettingsPanelTranslate.Y = -6;
            }
        };
        SettingsPanel.BeginAnimation(MaxHeightProperty, heightAnimation);
        SettingsPanel.BeginAnimation(
            OpacityProperty,
            new DoubleAnimation(startOpacity, 0, TimeSpan.FromMilliseconds(140))
            {
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn }
            });
        SettingsPanelTranslate.BeginAnimation(
            TranslateTransform.YProperty,
            new DoubleAnimation(startOffset, -4, TimeSpan.FromMilliseconds(170))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            });
    }

    private double MeasureSettingsPanelHeight()
    {
        if (SettingsPanel.Child is not FrameworkElement content)
        {
            return 0;
        }

        var availableWidth = ContentRoot.ActualWidth > 0
            ? ContentRoot.ActualWidth
            : Math.Max(1, Width - 40);
        content.Measure(new Size(availableWidth, double.PositiveInfinity));
        return content.DesiredSize.Height;
    }

    private void MicrophoneComboBox_OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        ApplySettingsIfReady();
    }

    private void ThresholdSlider_OnValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        ThresholdValueText.Text = MonitoringPreferencesFormat.FormatThreshold((float)ThresholdSlider.Value);
        ApplySettingsIfReady();
    }

    private void HysteresisTextBox_OnTextChanged(object sender, TextChangedEventArgs e)
    {
        ApplySettingsIfReady();
    }

    private void HysteresisTextBox_OnLostFocus(object sender, RoutedEventArgs e)
    {
        CommitMinimumDurationField();
    }

    private void CommitMinimumDurationField()
    {
        if (MonitoringPreferencesFormat.TryParseMinimumDuration(HysteresisTextBox.Text, out var duration))
        {
            HysteresisTextBox.Text = MonitoringPreferencesFormat.FormatMinimumDuration(duration);
            ClearFieldErrorIfVisible(HysteresisErrorText, HysteresisTextBox, MinimumDurationHelp);
            return;
        }

        ShowFieldError(
            HysteresisErrorText,
            HysteresisTextBox,
            MonitoringPreferencesFormat.MinimumDurationErrorMessage);
    }

    private void CooldownTextBox_OnTextChanged(object sender, TextChangedEventArgs e)
    {
        ApplySettingsIfReady();
    }

    private void CooldownTextBox_OnLostFocus(object sender, RoutedEventArgs e)
    {
        CommitCooldownField();
    }

    private void CommitCooldownField()
    {
        if (MonitoringPreferencesFormat.TryParseCooldown(CooldownTextBox.Text, out var cooldown))
        {
            CooldownTextBox.Text = MonitoringPreferencesFormat.FormatCooldown(cooldown);
            ClearFieldErrorIfVisible(CooldownErrorText, CooldownTextBox, CooldownHelp);
            return;
        }

        ShowFieldError(
            CooldownErrorText,
            CooldownTextBox,
            MonitoringPreferencesFormat.CooldownErrorMessage);
    }

    private void SettingsTextBox_OnKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter)
        {
            return;
        }

        if (ReferenceEquals(sender, HysteresisTextBox))
        {
            CommitMinimumDurationField();
        }
        else if (ReferenceEquals(sender, CooldownTextBox))
        {
            CommitCooldownField();
        }

        e.Handled = true;
    }

    private void BeepCheckBox_OnToggled(object sender, RoutedEventArgs e)
    {
        ApplySettingsIfReady();
    }

    private void TopmostCheckBox_OnToggled(object sender, RoutedEventArgs e)
    {
        ApplySettingsIfReady();
    }

    private void RestoreDefaultsButton_OnClick(object sender, RoutedEventArgs e)
    {
        ApplyPreferencesToControls(MonitoringPreferences.Defaults);
        _loadingUi = true;
        TopmostCheckBox.IsChecked = AppSettings.Defaults.Topmost;
        _loadingUi = false;
        ApplySettingsFromUi();
        ShowRestoreNotice();
    }

    private void ShowRestoreNotice()
    {
        RestoreNoticeText.Visibility = Visibility.Visible;
        RestoreNoticeText.Announce();
        RestoreNoticeText.BeginAnimation(OpacityProperty, null);
        RestoreNoticeText.Opacity = 1;

        if (!UiMotion.IsReducedMotion)
        {
            RestoreNoticeText.BeginAnimation(
                OpacityProperty,
                new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(150))
                {
                    EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
                });
        }

        _restoreNoticeTimer.Stop();
        _restoreNoticeTimer.Start();
    }

    private void ApplySettingsIfReady()
    {
        if (!_loadingUi && IsLoaded)
        {
            ApplySettingsFromUi();
        }
    }

    private void LoadPreferencesIntoUi()
    {
        ApplyPreferencesToControls(_settings.Monitoring);

        _loadingUi = true;
        TopmostCheckBox.IsChecked = _settings.Topmost;
        _loadingUi = false;
    }

    private void ApplyPreferencesToControls(MonitoringPreferences preferences)
    {
        _loadingUi = true;
        var threshold = MonitoringPreferencesFormat.NormalizeThreshold(preferences.Threshold);
        ThresholdSlider.Value = threshold;
        ThresholdValueText.Text = MonitoringPreferencesFormat.FormatThreshold(threshold);
        HysteresisTextBox.Text = MonitoringPreferencesFormat.FormatMinimumDuration(preferences.MinimumAlertDuration);
        CooldownTextBox.Text = MonitoringPreferencesFormat.FormatCooldown(preferences.Cooldown);
        BeepCheckBox.IsChecked = preferences.BeepEnabled;
        _loadingUi = false;

        ClearFieldErrorIfVisible(HysteresisErrorText, HysteresisTextBox, MinimumDurationHelp);
        ClearFieldErrorIfVisible(CooldownErrorText, CooldownTextBox, CooldownHelp);
    }

    private string? SelectedDeviceId => MicrophoneComboBox.SelectedValue as string;

    private MonitoringPreferences BuildPreferencesFromUi()
    {
        var minimumDuration = MonitoringPreferencesFormat.TryParseMinimumDuration(
            HysteresisTextBox.Text,
            out var parsedDuration)
            ? parsedDuration
            : _settings.Monitoring.MinimumAlertDuration;
        var cooldown = MonitoringPreferencesFormat.TryParseCooldown(
            CooldownTextBox.Text,
            out var parsedCooldown)
            ? parsedCooldown
            : _settings.Monitoring.Cooldown;

        return new MonitoringPreferences
        {
            MicrophoneId = SelectedDeviceId,
            Threshold = MonitoringPreferencesFormat.NormalizeThreshold((float)ThresholdSlider.Value),
            MinimumAlertDuration = minimumDuration,
            Cooldown = cooldown,
            BeepEnabled = BeepCheckBox.IsChecked == true
        };
    }

    private void ApplySettingsFromUi()
    {
        var preferences = BuildPreferencesFromUi();
        var previousMonitoring = _settings.Monitoring;
        var microphoneChanged = preferences.MicrophoneId != previousMonitoring.MicrophoneId;
        var detectionChanged = preferences.Threshold != previousMonitoring.Threshold
            || preferences.MinimumAlertDuration != previousMonitoring.MinimumAlertDuration
            || preferences.Cooldown != previousMonitoring.Cooldown;

        _settings = _settings with
        {
            Monitoring = preferences,
            Topmost = TopmostCheckBox.IsChecked == true
        };
        Topmost = _settings.Topmost;

        if (MonitoringPreferencesFormat.TryParseMinimumDuration(HysteresisTextBox.Text, out _))
        {
            ClearFieldErrorIfVisible(HysteresisErrorText, HysteresisTextBox, MinimumDurationHelp);
        }

        if (MonitoringPreferencesFormat.TryParseCooldown(CooldownTextBox.Text, out _))
        {
            ClearFieldErrorIfVisible(CooldownErrorText, CooldownTextBox, CooldownHelp);
        }

        if (_monitor.Snapshot.IsRunning)
        {
            if (microphoneChanged)
            {
                if (SelectedDeviceId is not null)
                {
                    _ = RestartMonitoringAsync();
                }
                else
                {
                    _ = StopMonitoringAsync();
                }
            }
            else if (detectionChanged)
            {
                try
                {
                    _monitor.UpdatePreferences(preferences);
                }
                catch (Exception exception)
                {
                    _settingsNotice = $"The settings could not be applied: {exception.Message}";
                }
            }
        }

        if (microphoneChanged)
        {
            RefreshDevices();
        }
        else
        {
            UpdateUi();
        }
    }

    private void RefreshDevices()
    {
        try
        {
            var devices = _deviceService.EnumerateCaptureDevices();
            var defaultDeviceId = _deviceService.GetDefaultCaptureDeviceId();
            var previousId = SelectedDeviceId ?? _settings.Monitoring.MicrophoneId;
            var selection = AudioDeviceSelection.SelectDeviceId(devices, previousId, defaultDeviceId);

            _loadingUi = true;
            MicrophoneComboBox.ItemsSource = devices;
            MicrophoneComboBox.SelectedValue = selection;
            _loadingUi = false;

            _deviceNotice = devices.Count == 0
                ? "No active input microphones were found. Connect one or check Windows permissions."
                : selection is null
                    ? "The saved microphone is unavailable. Select another device."
                    : null;

            if (selection is null && _monitor.Snapshot.IsRunning)
            {
                _ = StopMonitoringAsync();
            }
        }
        catch (Exception exception)
        {
            _settingsNotice = $"Microphones could not be enumerated: {exception.Message}";
        }

        UpdateUi();
    }

    private async void StartStopButton_OnClick(object sender, RoutedEventArgs e)
    {
        if (_monitor.Snapshot.IsRunning)
        {
            await StopMonitoringAsync();
        }
        else
        {
            RefreshDevices();
            await StartMonitoringAsync();
        }
    }

    private Task StartMonitoringAsync()
    {
        return ChangeMonitoringStateAsync(restart: false);
    }

    private Task RestartMonitoringAsync()
    {
        return ChangeMonitoringStateAsync(restart: true);
    }

    private async Task ChangeMonitoringStateAsync(bool restart)
    {
        var deviceId = SelectedDeviceId;
        if (deviceId is null)
        {
            _deviceNotice = "Select an input microphone before starting.";
            UpdateUi();
            return;
        }

        var preferences = _settings.Monitoring with { MicrophoneId = deviceId };
        _settings = _settings with { Monitoring = preferences };
        var operationVersion = ++_monitorOperationVersion;
        _pendingMonitorAction = restart
            ? ("Applying…", "Applying settings…")
            : ("Starting…", "Starting monitoring…");
        UpdateUi();

        try
        {
            await (restart ? _monitor.RestartAsync(preferences) : _monitor.StartAsync(preferences));
        }
        catch (Exception exception)
        {
            if (operationVersion != _monitorOperationVersion)
            {
                return;
            }

            _pendingMonitorAction = null;
            _settingsNotice = $"The settings could not be applied: {exception.Message}";
            UpdateUi();
            return;
        }

        if (operationVersion != _monitorOperationVersion)
        {
            return;
        }

        _deviceNotice = null;
        _settingsNotice = null;
        _pendingMonitorAction = null;

        try
        {
            if (!Equals(_settings.Monitoring, preferences))
            {
                _monitor.UpdatePreferences(_settings.Monitoring);
            }
        }
        catch (Exception exception)
        {
            _settingsNotice = $"The settings could not be applied: {exception.Message}";
        }

        _uiTimer.Start();
        UpdateUi();
    }

    private async Task StopMonitoringAsync()
    {
        var operationVersion = ++_monitorOperationVersion;
        _pendingMonitorAction = ("Stopping…", "Stopping monitoring…");
        UpdateUi();

        try
        {
            await _monitor.StopAsync();
        }
        catch (Exception exception)
        {
            if (operationVersion != _monitorOperationVersion)
            {
                return;
            }

            _pendingMonitorAction = null;
            _settingsNotice = $"The settings could not be applied: {exception.Message}";
            UpdateUi();
            return;
        }

        if (operationVersion != _monitorOperationVersion)
        {
            return;
        }

        _pendingMonitorAction = null;
        UpdateUi();
    }

    private void Monitor_OnAlertTriggered(object? sender, EventArgs e)
    {
        if (_disposed || Dispatcher.HasShutdownStarted)
        {
            return;
        }

        Dispatcher.BeginInvoke(new Action(PlayAlertIfEnabled));
    }

    private void PlayAlertIfEnabled()
    {
        if (_disposed || !_settings.Monitoring.BeepEnabled)
        {
            return;
        }

        _beepPlayer.Play();
    }

    private void UpdateUi()
    {
        var snapshot = _monitor.Snapshot;

        if (!snapshot.IsRunning)
        {
            _uiTimer.Stop();
        }

        var minimumLevel = AudioLevel.MinimumRelativeLevel;
        var maximumLevel = AudioLevel.MaximumRelativeLevel;
        var level = Math.Clamp(snapshot.Level, minimumLevel, maximumLevel);
        var threshold = _settings.Monitoring.Threshold;
        var thresholdText = MonitoringPreferencesFormat.FormatThreshold(threshold);

        var levelBrush = ResolveLevelBrush(snapshot, level, threshold);
        var statusBrush = snapshot.ErrorMessage is not null
            ? _dangerBrush
            : snapshot.IsRunning
                ? levelBrush
                : _mutedBrush;
        LevelFill.Fill = levelBrush;
        StatusText.Foreground = statusBrush;

        var statusText = GetStatusText(snapshot, level, threshold);
        if (!string.Equals(StatusText.Text, statusText, StringComparison.Ordinal))
        {
            var hadStatus = !string.IsNullOrEmpty(StatusText.Text);
            StatusText.Text = statusText;
            StatusText.Announce();
            var shouldPulse = snapshot.ErrorMessage is not null
                || (snapshot.IsRunning
                    && snapshot.AlertState != AlertState.Pending
                    && level >= threshold);

            if (hadStatus && !_disposed && shouldPulse)
            {
                PulseStatusText();
            }
        }

        var noticeText = BuildNoticeText(snapshot);
        var noticeChanged = !string.Equals(NoticeText.Text, noticeText, StringComparison.Ordinal);
        SetTextIfChanged(NoticeText, noticeText);
        NoticeText.Visibility = string.IsNullOrWhiteSpace(NoticeText.Text)
            ? Visibility.Collapsed
            : Visibility.Visible;
        NoticeText.Foreground = snapshot.ErrorMessage is not null || _settingsNotice is not null
            ? _dangerBrush
            : _mutedBrush;
        if (noticeChanged && !string.IsNullOrWhiteSpace(NoticeText.Text))
        {
            NoticeText.Announce();
        }

        var meterWidth = Math.Max(0, MeterBar.ActualWidth);
        var markerWidth = Math.Max(1d, double.IsNaN(ThresholdMarker.Width) ? ThresholdMarker.ActualWidth : ThresholdMarker.Width);
        var innerWidth = Math.Max(0d, meterWidth - 2d);
        var markerCenterX = Math.Clamp(1d + innerWidth * threshold / maximumLevel, 1d, Math.Max(1d, meterWidth - 1d));
        var markerX = markerCenterX - markerWidth / 2d;
        LevelFill.Width = innerWidth * level / maximumLevel;
        ThresholdMarker.Margin = new Thickness(markerX, -3, 0, -3);
        ThresholdMarker.ToolTip = $"Threshold {thresholdText}";

        var roundedLevel = (int)Math.Round(level);
        var meterDescription = $"Relative microphone level {roundedLevel} of 100. Threshold {thresholdText}.";
        if (roundedLevel != _lastMeterPercent || !string.Equals(_lastMeterDescription, meterDescription, StringComparison.Ordinal))
        {
            _lastMeterPercent = roundedLevel;
            _lastMeterDescription = meterDescription;
            AutomationProperties.SetName(MeterBar, $"Microphone level {roundedLevel} of 100");
            AutomationProperties.SetHelpText(MeterBar, meterDescription);
        }

        var pendingAction = _pendingMonitorAction;
        var actionLabel = pendingAction?.Label ?? (snapshot.IsRunning ? "Stop" : "Start");
        var actionName = pendingAction?.AccessibleName
            ?? (snapshot.IsRunning ? "Stop monitoring" : "Start monitoring");
        SetTextIfChanged(StartStopLabel, actionLabel);
        StartIcon.Visibility = pendingAction is null && !snapshot.IsRunning
            ? Visibility.Visible
            : Visibility.Collapsed;
        StopIcon.Visibility = pendingAction is null && snapshot.IsRunning
            ? Visibility.Visible
            : Visibility.Collapsed;
        if (!string.Equals(AutomationProperties.GetName(StartStopButton), actionName, StringComparison.Ordinal))
        {
            AutomationProperties.SetName(StartStopButton, actionName);
        }

        StartStopButton.IsEnabled = pendingAction is null
            && (snapshot.IsRunning || SelectedDeviceId is not null);
        SettingsPanel.IsEnabled = pendingAction is null;
    }

    private static void SetTextIfChanged(TextBlock textBlock, string text)
    {
        if (!string.Equals(textBlock.Text, text, StringComparison.Ordinal))
        {
            textBlock.Text = text;
        }
    }

    private void PulseStatusText()
    {
        if (UiMotion.IsReducedMotion)
        {
            return;
        }

        var ease = new QuadraticEase { EasingMode = EasingMode.EaseOut };
        var scaleX = new DoubleAnimation(1, 1.04, TimeSpan.FromMilliseconds(140))
        {
            AutoReverse = true,
            EasingFunction = ease
        };
        var scaleY = new DoubleAnimation(1, 1.04, TimeSpan.FromMilliseconds(140))
        {
            AutoReverse = true,
            EasingFunction = ease
        };
        StatusTextScale.BeginAnimation(ScaleTransform.ScaleXProperty, scaleX);
        StatusTextScale.BeginAnimation(ScaleTransform.ScaleYProperty, scaleY);
    }

    private MediaBrush ResolveLevelBrush(MonitorSnapshot snapshot, float level, float threshold)
    {
        if (!snapshot.IsRunning || snapshot.ErrorMessage is not null)
        {
            return _inactiveFillBrush;
        }

        if (level >= threshold)
        {
            return _dangerFillBrush;
        }

        return level >= MathF.Max(AudioLevel.MinimumRelativeLevel, threshold - 10f)
            ? _warningFillBrush
            : _normalFillBrush;
    }

    private static string GetStatusText(MonitorSnapshot snapshot, float level, float threshold)
    {
        if (snapshot.ErrorMessage is not null)
        {
            return "Error";
        }

        if (!snapshot.IsRunning)
        {
            return "Stopped";
        }

        if (snapshot.AlertState == AlertState.Pending)
        {
            return "Above threshold…";
        }

        return level >= threshold ? "Too loud" : "Monitoring";
    }

    private void ShowFieldError(AccessibleTextBlock errorText, TextBox textBox, string message)
    {
        errorText.Text = message;
        errorText.Visibility = Visibility.Visible;
        errorText.Announce();
        textBox.BorderBrush = _dangerBrush;
        AutomationProperties.SetHelpText(textBox, message);
    }

    private void ClearFieldErrorIfVisible(AccessibleTextBlock errorText, TextBox textBox, string helpText)
    {
        if (errorText.Visibility != Visibility.Visible)
        {
            return;
        }

        errorText.Text = string.Empty;
        errorText.Visibility = Visibility.Collapsed;
        textBox.ClearValue(Control.BorderBrushProperty);
        AutomationProperties.SetHelpText(textBox, helpText);
    }

    private string BuildNoticeText(MonitorSnapshot snapshot)
    {
        if (string.IsNullOrWhiteSpace(snapshot.ErrorMessage)
            && string.IsNullOrWhiteSpace(_deviceNotice)
            && string.IsNullOrWhiteSpace(_settingsNotice))
        {
            return string.Empty;
        }

        var notices = new List<string>(capacity: 3);

        if (!string.IsNullOrWhiteSpace(snapshot.ErrorMessage))
        {
            notices.Add(snapshot.ErrorMessage!);
        }

        if (!string.IsNullOrWhiteSpace(_deviceNotice))
        {
            notices.Add(_deviceNotice!);
        }

        if (!string.IsNullOrWhiteSpace(_settingsNotice))
        {
            notices.Add(_settingsNotice!);
        }

        return string.Join(Environment.NewLine, notices);
    }

    private void Window_OnClosing(object? sender, CancelEventArgs e)
    {
        if (_exitRequested)
        {
            return;
        }

        _exitRequested = true;
        PersistSettings();
        System.Windows.Application.Current.Shutdown();
    }

    private void PersistSettings()
    {
        if (_disposed)
        {
            return;
        }

        var updatedSettings = _settings with
        {
            WindowLeft = double.IsFinite(Left) ? Left : _settings.WindowLeft,
            WindowTop = double.IsFinite(Top) ? Top : _settings.WindowTop,
            Topmost = Topmost
        };

        try
        {
            _settingsStore.Save(updatedSettings);
            _settings = updatedSettings;
            _settingsNotice = null;
        }
        catch (Exception exception)
        {
            _settingsNotice = $"The settings could not be saved: {exception.Message}";
        }
    }

    private void ApplySavedWindowLayout(AppSettings settings)
    {
        if (settings.WindowLeft is double left
            && settings.WindowTop is double top
            && IsOnVisibleScreen(left, top))
        {
            Left = left;
            Top = top;
            WindowStartupLocation = WindowStartupLocation.Manual;
        }
        else
        {
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
        }
    }

    private static bool IsOnVisibleScreen(double left, double top)
    {
        return left >= SystemParameters.VirtualScreenLeft
            && left < SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth
            && top >= SystemParameters.VirtualScreenTop
            && top < SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight;
    }
}
