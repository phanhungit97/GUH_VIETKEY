using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using UniKeySmart.Engine;
using UniKeySmart.Models;

namespace UniKeySmart.Services;

public sealed class KeyboardHookService : IDisposable
{
    private const int WH_KEYBOARD_LL = 13;
    private const int WM_KEYDOWN = 0x0100;
    private const int WM_KEYUP = 0x0101;
    private const int WM_SYSKEYDOWN = 0x0104;
    private const int WM_SYSKEYUP = 0x0105;

    private const uint LLKHF_INJECTED = 0x00000010;
    private const uint EVENT_SYSTEM_FOREGROUND = 0x0003;
    private const uint WINEVENT_OUTOFCONTEXT = 0x0000;

    private const int VK_BACK = 0x08;
    private const int VK_TAB = 0x09;
    private const int VK_RETURN = 0x0D;
    private const int VK_SHIFT = 0x10;
    private const int VK_CONTROL = 0x11;
    private const int VK_MENU = 0x12; // Alt
    private const int VK_CAPITAL = 0x14;
    private const int VK_ESCAPE = 0x1B;
    private const int VK_PRIOR = 0x21;
    private const int VK_NEXT = 0x22;
    private const int VK_END = 0x23;
    private const int VK_HOME = 0x24;
    private const int VK_LEFT = 0x25;
    private const int VK_UP = 0x26;
    private const int VK_RIGHT = 0x27;
    private const int VK_DOWN = 0x28;
    private const int VK_DELETE = 0x2E;
    private const int VK_LSHIFT = 0xA0;
    private const int VK_RSHIFT = 0xA1;
    private const int VK_LCONTROL = 0xA2;
    private const int VK_RCONTROL = 0xA3;
    private const int VK_LMENU = 0xA4;
    private const int VK_RMENU = 0xA5;
    private const int VK_LWIN = 0x5B;
    private const int VK_RWIN = 0x5C;
    private const int VK_Z = 0x5A;

    private const uint INPUT_KEYBOARD = 1;
    private const uint KEYEVENTF_KEYUP = 0x0002;
    private const uint KEYEVENTF_UNICODE = 0x0004;

    private static readonly IntPtr MagicExtraInfo = new(0x554B534D); // "UKSM"

    private delegate IntPtr LowLevelKeyboardProc(int nCode, IntPtr wParam, IntPtr lParam);
    private delegate void WinEventDelegate(IntPtr hWinEventHook, uint eventType, IntPtr hwnd, int idObject, int idChild, uint dwEventThread, uint dwmsEventTime);

    [StructLayout(LayoutKind.Sequential)]
    private struct KBDLLHOOKSTRUCT
    {
        public uint vkCode;
        public uint scanCode;
        public uint flags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct INPUT
    {
        public uint type;
        public InputUnion U;
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct InputUnion
    {
        [FieldOffset(0)] public MOUSEINPUT mi;
        [FieldOffset(0)] public KEYBDINPUT ki;
        [FieldOffset(0)] public HARDWAREINPUT hi;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MOUSEINPUT
    {
        public int dx;
        public int dy;
        public uint mouseData;
        public uint dwFlags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KEYBDINPUT
    {
        public ushort wVk;
        public ushort wScan;
        public uint dwFlags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct HARDWAREINPUT
    {
        public uint uMsg;
        public ushort wParamL;
        public ushort wParamH;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetWindowsHookEx(int idHook, LowLevelKeyboardProc lpfn, IntPtr hMod, uint dwThreadId);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnhookWindowsHookEx(IntPtr hhk);

    [DllImport("user32.dll")]
    private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    private static extern IntPtr GetModuleHandle(string? lpModuleName);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

    [DllImport("user32.dll")]
    private static extern short GetKeyState(int nVirtKey);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vKey);

    [DllImport("user32.dll")]
    private static extern bool GetKeyboardState(byte[] lpKeyState);

    [DllImport("user32.dll")]
    private static extern IntPtr GetKeyboardLayout(uint idThread);

    [DllImport("user32.dll")]
    private static extern int ToUnicodeEx(uint wVirtKey, uint wScanCode, byte[] lpKeyState, [Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pwszBuff, int cchBuff, uint wFlags, IntPtr dwhkl);

    [DllImport("user32.dll")]
    private static extern IntPtr SetWinEventHook(uint eventMin, uint eventMax, IntPtr hmodWinEventProc, WinEventDelegate lpfnWinEventProc, uint idProcess, uint idThread, uint dwFlags);

    [DllImport("user32.dll")]
    private static extern bool UnhookWinEvent(IntPtr hWinEventHook);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint MapVirtualKey(uint uCode, uint uMapType);

    private static readonly HashSet<string> BrowserProcesses = new(StringComparer.OrdinalIgnoreCase)
    {
        "chrome.exe", "msedge.exe", "brave.exe", "coccoc.exe",
        "opera.exe", "vivaldi.exe", "firefox.exe", "arc.exe"
    };

    private readonly VietnameseEngine _engine = new();
    private readonly LowLevelKeyboardProc _hookProc;
    private readonly WinEventDelegate _winEventProc;

    private IntPtr _hookId = IntPtr.Zero;
    private IntPtr _winEventHookId = IntPtr.Zero;

    private AppSettings _settings = new();
    private HashSet<string> _excludedSet = new(StringComparer.OrdinalIgnoreCase);

    private IntPtr _lastHwnd = IntPtr.Zero;
    private string _currentProcessName = string.Empty;
    private string _lastExternalProcessName = string.Empty;
    private bool _isPausedByExclusion;

    // Direct modifier tracking in LL hook (more reliable than GetAsyncKeyState for the current key)
    private bool _leftCtrlDown;
    private bool _rightCtrlDown;
    private bool _leftShiftDown;
    private bool _rightShiftDown;
    private bool _leftAltDown;
    private bool _rightAltDown;
    private bool _ctrlShiftChordActive;
    private bool _otherKeyPressedDuringChord;

    public event Action? StatusChanged;

    public string CurrentProcessName => _currentProcessName;
    public string LastExternalProcessName => _lastExternalProcessName;
    public bool IsPausedByExclusion => _isPausedByExclusion;

    public KeyboardHookService()
    {
        _hookProc = HookCallback;
        _winEventProc = WinEventCallback;
    }

    public void Start(AppSettings settings)
    {
        UpdateSettings(settings);

        using var curProcess = Process.GetCurrentProcess();
        using var curModule = curProcess.MainModule;
        IntPtr hMod = GetModuleHandle(curModule?.ModuleName);

        _hookId = SetWindowsHookEx(WH_KEYBOARD_LL, _hookProc, hMod, 0);
        _winEventHookId = SetWinEventHook(
            EVENT_SYSTEM_FOREGROUND,
            EVENT_SYSTEM_FOREGROUND,
            IntPtr.Zero,
            _winEventProc,
            0,
            0,
            WINEVENT_OUTOFCONTEXT);

        RefreshForegroundProcess();
    }

    public void UpdateSettings(AppSettings settings)
    {
        _settings = settings;
        _engine.InputMethod = settings.InputMethod;
        _engine.ToneStyle = settings.ToneStyle;

        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var app in settings.ExcludedApps)
        {
            string normalized = ProcessWatcherService.NormalizeProcessName(app);
            if (!string.IsNullOrEmpty(normalized))
            {
                set.Add(normalized);
            }
        }
        _excludedSet = set;

        EvaluateExclusionState();
        StatusChanged?.Invoke();
    }

    public void ResetWord()
    {
        _engine.Reset();
    }

    private void WinEventCallback(IntPtr hWinEventHook, uint eventType, IntPtr hwnd, int idObject, int idChild, uint dwEventThread, uint dwmsEventTime)
    {
        _engine.Reset();
        RefreshForegroundProcess();
    }

    private void RefreshForegroundProcess()
    {
        var (hwnd, procName) = ProcessWatcherService.GetForegroundProcessInfo();
        _lastHwnd = hwnd;
        _currentProcessName = procName;

        string selfName = ProcessWatcherService.NormalizeProcessName(Process.GetCurrentProcess().ProcessName);
        if (!string.IsNullOrEmpty(procName) && !string.Equals(procName, selfName, StringComparison.OrdinalIgnoreCase))
        {
            _lastExternalProcessName = procName;
        }

        bool prevPaused = _isPausedByExclusion;
        EvaluateExclusionState();

        if (prevPaused != _isPausedByExclusion || !string.IsNullOrEmpty(procName))
        {
            StatusChanged?.Invoke();
        }
    }

    private void EvaluateExclusionState()
    {
        _isPausedByExclusion = _settings.AppExclusionEnabled
            && !string.IsNullOrEmpty(_currentProcessName)
            && _excludedSet.Contains(_currentProcessName);
    }

    private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode < 0)
        {
            return CallNextHookEx(_hookId, nCode, wParam, lParam);
        }

        var kb = Marshal.PtrToStructure<KBDLLHOOKSTRUCT>(lParam);

        // Ignore our own injected keys
        if (kb.dwExtraInfo == MagicExtraInfo || (kb.flags & LLKHF_INJECTED) != 0)
        {
            return CallNextHookEx(_hookId, nCode, wParam, lParam);
        }

        int msg = wParam.ToInt32();
        bool isKeyDown = msg == WM_KEYDOWN || msg == WM_SYSKEYDOWN;
        bool isKeyUp = msg == WM_KEYUP || msg == WM_SYSKEYUP;
        int vk = (int)kb.vkCode;

        // Handle toggle hotkeys (Ctrl+Shift or Alt+Z)
        if (HandleToggleHotkey(vk, isKeyDown, isKeyUp))
        {
            return (IntPtr)1;
        }

        if (!isKeyDown)
        {
            return CallNextHookEx(_hookId, nCode, wParam, lParam);
        }

        // Check if foreground window changed (in case WinEventHook missed anything)
        IntPtr fg = GetForegroundWindow();
        if (fg != _lastHwnd)
        {
            _engine.Reset();
            RefreshForegroundProcess();
        }

        // If disabled or current foreground app is excluded, bypass completely
        if (!_settings.VietnameseEnabled || _isPausedByExclusion)
        {
            return CallNextHookEx(_hookId, nCode, wParam, lParam);
        }

        // Bypass if Ctrl, Alt, or Win is held down
        if (IsModifierPressed())
        {
            _engine.Reset();
            return CallNextHookEx(_hookId, nCode, wParam, lParam);
        }

        if (vk == VK_BACK)
        {
            _engine.ProcessBackspace();
            return CallNextHookEx(_hookId, nCode, wParam, lParam);
        }

        if (IsNavigationOrBreakKey(vk))
        {
            _engine.Reset();
            return CallNextHookEx(_hookId, nCode, wParam, lParam);
        }

        char? typedChar = TranslateVkToChar(kb.vkCode, kb.scanCode);
        if (!typedChar.HasValue)
        {
            return CallNextHookEx(_hookId, nCode, wParam, lParam);
        }

        var result = _engine.ProcessChar(typedChar.Value);
        if (!result.Handled)
        {
            return CallNextHookEx(_hookId, nCode, wParam, lParam);
        }

        bool isBrowser = BrowserProcesses.Contains(_currentProcessName);
        SendBackspacesAndText(result.BackspacesToSend, result.TextToInsert, isBrowser);
        return (IntPtr)1;
    }

    private bool HandleToggleHotkey(int vk, bool isKeyDown, bool isKeyUp)
    {
        switch (vk)
        {
            case VK_LCONTROL: _leftCtrlDown = isKeyDown; break;
            case VK_RCONTROL: _rightCtrlDown = isKeyDown; break;
            case VK_CONTROL: _leftCtrlDown = isKeyDown; break;
            case VK_LSHIFT: _leftShiftDown = isKeyDown; break;
            case VK_RSHIFT: _rightShiftDown = isKeyDown; break;
            case VK_SHIFT: _leftShiftDown = isKeyDown; break;
            case VK_LMENU: _leftAltDown = isKeyDown; break;
            case VK_RMENU: _rightAltDown = isKeyDown; break;
            case VK_MENU: _leftAltDown = isKeyDown; break;
        }

        bool ctrlDown = _leftCtrlDown || _rightCtrlDown;
        bool shiftDown = _leftShiftDown || _rightShiftDown;
        bool altDown = _leftAltDown || _rightAltDown;

        bool isCtrlKey = vk is VK_CONTROL or VK_LCONTROL or VK_RCONTROL;
        bool isShiftKey = vk is VK_SHIFT or VK_LSHIFT or VK_RSHIFT;

        if (_settings.ToggleHotkey == ToggleHotkey.CtrlShift)
        {
            if (isKeyDown)
            {
                if (isCtrlKey || isShiftKey)
                {
                    if (ctrlDown && shiftDown)
                    {
                        _ctrlShiftChordActive = true;
                        _otherKeyPressedDuringChord = false;
                    }
                }
                else if (_ctrlShiftChordActive)
                {
                    _otherKeyPressedDuringChord = true;
                }
            }
            else if (isKeyUp && _ctrlShiftChordActive && (isCtrlKey || isShiftKey))
            {
                _ctrlShiftChordActive = false;
                if (!_otherKeyPressedDuringChord)
                {
                    ToggleVietnameseMode();
                }
            }
            return false;
        }
        else // Alt + Z
        {
            if (isKeyDown && vk == VK_Z && altDown && !ctrlDown)
            {
                ToggleVietnameseMode();
                return true;
            }
            return false;
        }
    }

    private void ToggleVietnameseMode()
    {
        _settings.VietnameseEnabled = !_settings.VietnameseEnabled;
        _engine.Reset();
        if (_settings.PlaySoundOnToggle)
        {
            SoundService.PlayToggleSound(_settings.VietnameseEnabled);
        }
        SettingsService.Save(_settings);
        StatusChanged?.Invoke();
    }

    private static bool IsKeyDown(int vk)
    {
        return (GetAsyncKeyState(vk) & 0x8000) != 0;
    }

    private static bool IsModifierPressed()
    {
        return IsKeyDown(VK_CONTROL) || IsKeyDown(VK_MENU) || IsKeyDown(VK_LWIN) || IsKeyDown(VK_RWIN);
    }

    private static bool IsNavigationOrBreakKey(int vk)
    {
        return vk is VK_TAB or VK_RETURN or VK_ESCAPE
            or VK_PRIOR or VK_NEXT or VK_END or VK_HOME
            or VK_LEFT or VK_UP or VK_RIGHT or VK_DOWN
            or VK_DELETE;
    }

    private static char? TranslateVkToChar(uint vkCode, uint scanCode)
    {
        byte[] keyState = new byte[256];
        // Populate Shift and CapsLock accurately
        if (IsKeyDown(VK_SHIFT)) keyState[VK_SHIFT] = 0x80;
        if ((GetKeyState(VK_CAPITAL) & 0x0001) != 0) keyState[VK_CAPITAL] = 0x01;

        IntPtr fg = GetForegroundWindow();
        uint threadId = fg != IntPtr.Zero ? GetWindowThreadProcessId(fg, out _) : 0;
        IntPtr layout = GetKeyboardLayout(threadId);

        var sb = new StringBuilder(4);
        int count = ToUnicodeEx(vkCode, scanCode, keyState, sb, sb.Capacity, 0x04, layout);
        if (count == 1)
        {
            return sb[0];
        }

        return null;
    }

    private static void SendBackspacesAndText(int backspaces, string text, bool isBrowser)
    {
        // Browser omniboxes (Chrome/Edge) autocomplete inline selection after the first char;
        // sending a space + extra backspace clears the selection before deleting the typed char.
        bool useBrowserOmniboxFix = isBrowser && backspaces > 0;
        int totalBackspaces = useBrowserOmniboxFix ? backspaces + 1 : backspaces;
        int extraSpaceEvents = useBrowserOmniboxFix ? 2 : 0;
        int totalEvents = extraSpaceEvents + (totalBackspaces + text.Length) * 2;
        if (totalEvents == 0) return;

        ushort backScan = (ushort)MapVirtualKey(VK_BACK, 0);
        var inputs = new INPUT[totalEvents];
        int idx = 0;

        if (useBrowserOmniboxFix)
        {
            inputs[idx++] = new INPUT
            {
                type = INPUT_KEYBOARD,
                U = new InputUnion
                {
                    ki = new KEYBDINPUT
                    {
                        wVk = 0,
                        wScan = ' ',
                        dwFlags = KEYEVENTF_UNICODE,
                        time = 0,
                        dwExtraInfo = MagicExtraInfo
                    }
                }
            };
            inputs[idx++] = new INPUT
            {
                type = INPUT_KEYBOARD,
                U = new InputUnion
                {
                    ki = new KEYBDINPUT
                    {
                        wVk = 0,
                        wScan = ' ',
                        dwFlags = KEYEVENTF_UNICODE | KEYEVENTF_KEYUP,
                        time = 0,
                        dwExtraInfo = MagicExtraInfo
                    }
                }
            };
        }

        for (int i = 0; i < totalBackspaces; i++)
        {
            inputs[idx++] = new INPUT
            {
                type = INPUT_KEYBOARD,
                U = new InputUnion
                {
                    ki = new KEYBDINPUT
                    {
                        wVk = VK_BACK,
                        wScan = backScan,
                        dwFlags = 0,
                        time = 0,
                        dwExtraInfo = MagicExtraInfo
                    }
                }
            };
            inputs[idx++] = new INPUT
            {
                type = INPUT_KEYBOARD,
                U = new InputUnion
                {
                    ki = new KEYBDINPUT
                    {
                        wVk = VK_BACK,
                        wScan = backScan,
                        dwFlags = KEYEVENTF_KEYUP,
                        time = 0,
                        dwExtraInfo = MagicExtraInfo
                    }
                }
            };
        }

        foreach (char c in text)
        {
            inputs[idx++] = new INPUT
            {
                type = INPUT_KEYBOARD,
                U = new InputUnion
                {
                    ki = new KEYBDINPUT
                    {
                        wVk = 0,
                        wScan = c,
                        dwFlags = KEYEVENTF_UNICODE,
                        time = 0,
                        dwExtraInfo = MagicExtraInfo
                    }
                }
            };
            inputs[idx++] = new INPUT
            {
                type = INPUT_KEYBOARD,
                U = new InputUnion
                {
                    ki = new KEYBDINPUT
                    {
                        wVk = 0,
                        wScan = c,
                        dwFlags = KEYEVENTF_UNICODE | KEYEVENTF_KEYUP,
                        time = 0,
                        dwExtraInfo = MagicExtraInfo
                    }
                }
            };
        }

        SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<INPUT>());
    }

    public void Dispose()
    {
        if (_hookId != IntPtr.Zero)
        {
            UnhookWindowsHookEx(_hookId);
            _hookId = IntPtr.Zero;
        }

        if (_winEventHookId != IntPtr.Zero)
        {
            UnhookWinEvent(_winEventHookId);
            _winEventHookId = IntPtr.Zero;
        }
    }
}
