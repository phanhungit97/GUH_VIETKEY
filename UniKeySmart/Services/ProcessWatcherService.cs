using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace UniKeySmart.Services;

public sealed class RunningAppInfo
{
    public string ProcessName { get; init; } = string.Empty; // e.g. "chrome.exe"
    public string WindowTitle { get; init; } = string.Empty;
    public string ExecutablePath { get; init; } = string.Empty;
    public ImageSource? Icon { get; init; }
}

public static class ProcessWatcherService
{
    private const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;

    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool EnumChildWindows(IntPtr hWndParent, EnumWindowsProc lpEnumFunc, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

    [DllImport("user32.dll")]
    private static extern int GetWindowTextLength(IntPtr hWnd);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint dwDesiredAccess, bool bInheritHandle, uint dwProcessId);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool QueryFullProcessImageName(IntPtr hProcess, uint dwFlags, StringBuilder lpExeName, ref uint lpdwSize);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr hObject);

    public static string NormalizeProcessName(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return string.Empty;
        string trimmed = Path.GetFileName(name.Trim()).ToLowerInvariant();
        if (!trimmed.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            trimmed += ".exe";
        }
        return trimmed;
    }

    public static (IntPtr Hwnd, string ProcessName) GetForegroundProcessInfo()
    {
        IntPtr hwnd = GetForegroundWindow();
        if (hwnd == IntPtr.Zero) return (IntPtr.Zero, string.Empty);

        var (procName, _) = GetProcessInfoForHwnd(hwnd);
        return (hwnd, procName);
    }

    private static (string ProcessName, string ExecutablePath) GetProcessInfoForHwnd(IntPtr hwnd)
    {
        GetWindowThreadProcessId(hwnd, out uint pid);
        if (pid == 0) return (string.Empty, string.Empty);

        var (name, path) = GetProcessNameAndPathByPid(pid);

        // Resolve real UWP / Microsoft Store app hosted inside ApplicationFrameHost.exe
        if (string.Equals(name, "applicationframehost.exe", StringComparison.OrdinalIgnoreCase))
        {
            uint childPid = 0;
            EnumChildWindows(hwnd, (childHwnd, _) =>
            {
                GetWindowThreadProcessId(childHwnd, out uint cPid);
                if (cPid != 0 && cPid != pid)
                {
                    childPid = cPid;
                    return false;
                }
                return true;
            }, IntPtr.Zero);

            if (childPid != 0)
            {
                var childInfo = GetProcessNameAndPathByPid(childPid);
                if (!string.IsNullOrEmpty(childInfo.ProcessName))
                {
                    return childInfo;
                }
            }
        }

        return (name, path);
    }

    private static (string ProcessName, string ExecutablePath) GetProcessNameAndPathByPid(uint pid)
    {
        string? exePath = TryGetProcessPath(pid);
        if (!string.IsNullOrEmpty(exePath))
        {
            return (Path.GetFileName(exePath).ToLowerInvariant(), exePath);
        }

        try
        {
            using var proc = Process.GetProcessById((int)pid);
            return (NormalizeProcessName(proc.ProcessName), string.Empty);
        }
        catch
        {
            return (string.Empty, string.Empty);
        }
    }

    public static List<RunningAppInfo> GetRunningWindowedApps()
    {
        var result = new List<RunningAppInfo>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int currentPid = Environment.ProcessId;

        EnumWindows((hwnd, _) =>
        {
            if (!IsWindowVisible(hwnd)) return true;

            int len = GetWindowTextLength(hwnd);
            if (len <= 0) return true;

            var titleSb = new StringBuilder(len + 1);
            GetWindowText(hwnd, titleSb, titleSb.Capacity);
            string title = titleSb.ToString().Trim();
            if (string.IsNullOrEmpty(title)) return true;

            GetWindowThreadProcessId(hwnd, out uint pid);
            if (pid == 0 || pid == (uint)currentPid) return true;

            var (exeName, exePath) = GetProcessInfoForHwnd(hwnd);
            if (string.IsNullOrEmpty(exeName) || !seen.Add(exeName))
            {
                return true;
            }

            ImageSource? icon = null;
            if (!string.IsNullOrEmpty(exePath) && File.Exists(exePath))
            {
                icon = ExtractIcon(exePath);
            }

            result.Add(new RunningAppInfo
            {
                ProcessName = exeName,
                WindowTitle = title,
                ExecutablePath = exePath,
                Icon = icon
            });

            return true;
        }, IntPtr.Zero);

        result.Sort((a, b) => string.Compare(a.ProcessName, b.ProcessName, StringComparison.OrdinalIgnoreCase));
        return result;
    }

    private static string? TryGetProcessPath(uint pid)
    {
        IntPtr hProcess = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (hProcess == IntPtr.Zero) return null;

        try
        {
            var sb = new StringBuilder(1024);
            uint size = (uint)sb.Capacity;
            if (QueryFullProcessImageName(hProcess, 0, sb, ref size))
            {
                return sb.ToString();
            }
            return null;
        }
        finally
        {
            CloseHandle(hProcess);
        }
    }

    private static ImageSource? ExtractIcon(string exePath)
    {
        try
        {
            using Icon? ico = Icon.ExtractAssociatedIcon(exePath);
            if (ico == null) return null;

            var bmpSource = Imaging.CreateBitmapSourceFromHIcon(
                ico.Handle,
                Int32Rect.Empty,
                BitmapSizeOptions.FromEmptyOptions());
            bmpSource.Freeze();
            return bmpSource;
        }
        catch
        {
            return null;
        }
    }
}
