using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using UniKeySmart.Models;
using UniKeySmart.Services;

namespace UniKeySmart;

public partial class MainWindow : Window
{
    private readonly AppSettings _settings;
    private readonly KeyboardHookService _hookService;
    private readonly Action _exitCallback;
    private readonly ObservableCollection<string> _excludedApps = new();
    private bool _isInitializing;

    public MainWindow(AppSettings settings, KeyboardHookService hookService, Action exitCallback)
    {
        InitializeComponent();
        _settings = settings;
        _hookService = hookService;
        _exitCallback = exitCallback;

        ExcludedAppsListBox.ItemsSource = _excludedApps;
        RefreshFromState();
    }

    public void RefreshFromState()
    {
        _isInitializing = true;
        try
        {
            InputMethodCombo.SelectedIndex = _settings.InputMethod == Models.InputMethod.Telex ? 0 : 1;
            HotkeyCombo.SelectedIndex = _settings.ToggleHotkey == ToggleHotkey.CtrlShift ? 0 : 1;
            ModernToneCheck.IsChecked = _settings.ToneStyle == ToneStyle.Modern;
            StartMinimizedCheck.IsChecked = _settings.StartMinimized;
            StartupCheck.IsChecked = _settings.RunAtStartup;
            PlaySoundCheck.IsChecked = _settings.PlaySoundOnToggle;
            ExclusionEnabledCheck.IsChecked = _settings.AppExclusionEnabled;

            _excludedApps.Clear();
            foreach (var app in _settings.ExcludedApps.OrderBy(a => a, StringComparer.OrdinalIgnoreCase))
            {
                _excludedApps.Add(app);
            }

            UpdateStatusBanner();
            UpdateLastAppBanner();
        }
        finally
        {
            _isInitializing = false;
        }
    }

    private void UpdateLastAppBanner()
    {
        string lastApp = _hookService.LastExternalProcessName;
        if (!string.IsNullOrEmpty(lastApp) && !_settings.ExcludedApps.Contains(lastApp, StringComparer.OrdinalIgnoreCase))
        {
            LastAppText.Text = $"App vừa mở: {lastApp}";
            LastAppBanner.Visibility = Visibility.Visible;
        }
        else
        {
            LastAppBanner.Visibility = Visibility.Collapsed;
        }
    }

    private void QuickBlockLastApp_Click(object sender, RoutedEventArgs e)
    {
        string lastApp = _hookService.LastExternalProcessName;
        if (!string.IsNullOrEmpty(lastApp))
        {
            AddExcludedApps(new[] { lastApp });
        }
    }

    private void UpdateStatusBanner()
    {
        string hotkeyText = _settings.ToggleHotkey == ToggleHotkey.CtrlShift ? "Ctrl + Shift" : "Alt + Z";
        string methodText = _settings.InputMethod == Models.InputMethod.Telex ? "Telex" : "VNI";

        if (!_settings.VietnameseEnabled)
        {
            var blue = System.Windows.Media.Color.FromRgb(14, 165, 233);
            StatusBadge.Background = new SolidColorBrush(blue);
            StatusBadge.BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(125, 211, 252));
            StatusLetter.Text = "E";
            StatusTitle.Text = "CHẾ ĐỘ TIẾNG ANH";
            StatusSubtitle.Text = $"{methodText} • Phím chuyển: {hotkeyText}";
            ToggleLangText.Text = "Đổi sang Việt";
        }
        else if (_hookService.IsPausedByExclusion)
        {
            var amber = System.Windows.Media.Color.FromRgb(245, 158, 11);
            StatusBadge.Background = new SolidColorBrush(amber);
            StatusBadge.BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(252, 211, 77));
            StatusLetter.Text = "E";
            StatusTitle.Text = $"TẠM DỪNG • {_hookService.CurrentProcessName}";
            StatusSubtitle.Text = "Đang ở ứng dụng loại trừ";
            ToggleLangText.Text = "Đổi sang Anh";
        }
        else
        {
            var red = System.Windows.Media.Color.FromRgb(220, 38, 38);
            StatusBadge.Background = new SolidColorBrush(red);
            StatusBadge.BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(252, 165, 165));
            StatusLetter.Text = "V";
            StatusTitle.Text = "ĐANG BẬT TIẾNG VIỆT";
            StatusSubtitle.Text = $"{methodText} • Phím chuyển: {hotkeyText}";
            ToggleLangText.Text = "Đổi sang Anh";
        }
    }

    private void ToggleLangButton_Click(object sender, RoutedEventArgs e)
    {
        _settings.VietnameseEnabled = !_settings.VietnameseEnabled;
        _hookService.ResetWord();
        SettingsService.Save(_settings);
        _hookService.UpdateSettings(_settings);
        UpdateStatusBanner();
    }

    private void SettingsControl_Changed(object sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;

        _settings.InputMethod = InputMethodCombo.SelectedIndex == 0 ? Models.InputMethod.Telex : Models.InputMethod.Vni;
        _settings.ToggleHotkey = HotkeyCombo.SelectedIndex == 0 ? ToggleHotkey.CtrlShift : ToggleHotkey.AltZ;
        _settings.ToneStyle = ModernToneCheck.IsChecked == true ? ToneStyle.Modern : ToneStyle.Classic;
        _settings.StartMinimized = StartMinimizedCheck.IsChecked == true;
        _settings.PlaySoundOnToggle = PlaySoundCheck.IsChecked == true;
        _settings.AppExclusionEnabled = ExclusionEnabledCheck.IsChecked == true;

        SettingsService.Save(_settings);
        _hookService.UpdateSettings(_settings);
        UpdateStatusBanner();
    }

    private void StartupCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;

        bool enable = StartupCheck.IsChecked == true;
        _settings.RunAtStartup = enable;
        SettingsService.SetRunAtStartup(enable);
        SettingsService.Save(_settings);
    }

    private void PickRunningApp_Click(object sender, RoutedEventArgs e)
    {
        var picker = new AppPickerWindow { Owner = this };
        if (picker.ShowDialog() == true)
        {
            AddExcludedApps(picker.SelectedProcessNames);
        }
    }

    private void BrowseExe_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Chọn file thực thi (.exe) của game hoặc ứng dụng",
            Filter = "Ứng dụng (*.exe)|*.exe",
            Multiselect = true
        };

        if (dlg.ShowDialog(this) == true)
        {
            AddExcludedApps(dlg.FileNames.Select(Path.GetFileName)!);
        }
    }

    private void AddManualApp_Click(object sender, RoutedEventArgs e)
    {
        AddManualText();
    }

    private void ManualAppBox_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            AddManualText();
        }
    }

    private void AddManualText()
    {
        string raw = ManualAppBox.Text.Trim();
        if (string.IsNullOrEmpty(raw)) return;

        AddExcludedApps(new[] { raw });
        ManualAppBox.Clear();
    }

    private void AddExcludedApps(System.Collections.Generic.IEnumerable<string> names)
    {
        bool changed = false;
        foreach (string raw in names)
        {
            string normalized = ProcessWatcherService.NormalizeProcessName(raw);
            if (!string.IsNullOrEmpty(normalized) && !_settings.ExcludedApps.Contains(normalized, StringComparer.OrdinalIgnoreCase))
            {
                _settings.ExcludedApps.Add(normalized);
                changed = true;
            }
        }

        if (changed)
        {
            SettingsService.Save(_settings);
            _hookService.UpdateSettings(_settings);
            RefreshFromState();
        }
    }

    private void RemoveExcludedApp_Click(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button btn && btn.Tag is string procName)
        {
            _settings.ExcludedApps.RemoveAll(a => string.Equals(a, procName, StringComparison.OrdinalIgnoreCase));
            SettingsService.Save(_settings);
            _hookService.UpdateSettings(_settings);
            RefreshFromState();
        }
    }

    private void MinimizeButton_Click(object sender, RoutedEventArgs e)
    {
        WindowState = WindowState.Minimized;
    }

    private void HideButton_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private void ExitButton_Click(object sender, RoutedEventArgs e)
    {
        _exitCallback();
    }
}
