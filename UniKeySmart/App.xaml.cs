using System;
using System.Linq;
using System.Threading;
using System.Windows;
using UniKeySmart.Models;
using UniKeySmart.Services;

namespace UniKeySmart;

public partial class App : System.Windows.Application
{
    private Mutex? _singleInstanceMutex;
    private EventWaitHandle? _showWindowEvent;
    private CancellationTokenSource? _eventCts;
    private AppSettings _settings = new();
    private KeyboardHookService? _hookService;
    private TrayIconService? _trayService;
    private MainWindow? _mainWindow;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _singleInstanceMutex = new Mutex(true, "GUH_VIETKEY_SingleInstance_Mutex", out bool isNewInstance);
        if (!isNewInstance)
        {
            try
            {
                using var existingEvent = EventWaitHandle.OpenExisting("GUH_VIETKEY_ShowWindow_Event");
                existingEvent.Set();
            }
            catch
            {
                // Ignore if event is not available
            }
            Shutdown();
            return;
        }

        _showWindowEvent = new EventWaitHandle(false, EventResetMode.AutoReset, "GUH_VIETKEY_ShowWindow_Event");
        _eventCts = new CancellationTokenSource();
        var token = _eventCts.Token;
        System.Threading.Tasks.Task.Run(() =>
        {
            while (!token.IsCancellationRequested)
            {
                if (_showWindowEvent.WaitOne(500) && !token.IsCancellationRequested)
                {
                    Dispatcher.BeginInvoke(ShowMainWindow);
                }
            }
        }, token);

        _settings = SettingsService.Load();

        _hookService = new KeyboardHookService();
        _trayService = new TrayIconService();

        _hookService.StatusChanged += () => Dispatcher.BeginInvoke(RefreshAllUI);

        _trayService.ToggleLanguageRequested += () =>
        {
            _settings.VietnameseEnabled = !_settings.VietnameseEnabled;
            _hookService.ResetWord();
            SettingsService.Save(_settings);
            RefreshAllUI();
        };

        _trayService.InputMethodChanged += method =>
        {
            _settings.InputMethod = method;
            SettingsService.Save(_settings);
            _hookService.UpdateSettings(_settings);
            RefreshAllUI();
        };

        _trayService.ToggleExclusionRequested += () =>
        {
            _settings.AppExclusionEnabled = !_settings.AppExclusionEnabled;
            SettingsService.Save(_settings);
            _hookService.UpdateSettings(_settings);
            RefreshAllUI();
        };

        _trayService.QuickExcludeRequested += procName =>
        {
            if (!_settings.ExcludedApps.Contains(procName, StringComparer.OrdinalIgnoreCase))
            {
                _settings.ExcludedApps.Add(procName);
                SettingsService.Save(_settings);
                _hookService.UpdateSettings(_settings);
                RefreshAllUI();
            }
        };

        _trayService.OpenSettingsRequested += ShowMainWindow;
        _trayService.ExitRequested += ExitApplication;

        _hookService.Start(_settings);
        RefreshAllUI();

        bool startMinimized = _settings.StartMinimized || e.Args.Contains("--minimized", StringComparer.OrdinalIgnoreCase);
        if (!startMinimized)
        {
            ShowMainWindow();
        }
        else
        {
            MemoryOptimizer.TrimMemory();
        }
    }

    private void ShowMainWindow()
    {
        if (_hookService == null) return;

        if (_mainWindow == null)
        {
            _mainWindow = new MainWindow(_settings, _hookService, () => ExitApplication());
            _mainWindow.Closed += (_, _) =>
            {
                _mainWindow = null;
                MemoryOptimizer.TrimMemory();
            };
        }

        if (!_mainWindow.IsVisible)
        {
            _mainWindow.Show();
        }

        if (_mainWindow.WindowState == WindowState.Minimized)
        {
            _mainWindow.WindowState = WindowState.Normal;
        }

        _mainWindow.RefreshFromState();
        _mainWindow.Activate();
    }

    private void RefreshAllUI()
    {
        if (_hookService == null || _trayService == null) return;

        _trayService.UpdateState(
            _settings,
            _hookService.IsPausedByExclusion,
            _hookService.CurrentProcessName,
            _hookService.LastExternalProcessName);

        _mainWindow?.RefreshFromState();
    }

    private void ExitApplication()
    {
        _eventCts?.Cancel();
        _showWindowEvent?.Set();
        _showWindowEvent?.Dispose();
        _trayService?.Dispose();
        _hookService?.Dispose();
        _singleInstanceMutex?.ReleaseMutex();
        _singleInstanceMutex?.Dispose();
        Shutdown();
    }
}
