using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using UniKeySmart.Models;

namespace UniKeySmart.Services;

public sealed class TrayIconService : IDisposable
{
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    private readonly NotifyIcon _notifyIcon;
    private readonly ToolStripMenuItem _toggleLangItem;
    private readonly ToolStripMenuItem _telexItem;
    private readonly ToolStripMenuItem _vniItem;
    private readonly ToolStripMenuItem _exclusionToggleItem;
    private readonly ToolStripMenuItem _quickExcludeItem;

    private readonly Icon _iconVi;
    private readonly Icon _iconEn;
    private readonly Icon _iconPaused;
    private int _lastIconKind = -1;

    public event Action? ToggleLanguageRequested;
    public event Action<InputMethod>? InputMethodChanged;
    public event Action? ToggleExclusionRequested;
    public event Action<string>? QuickExcludeRequested;
    public event Action? OpenSettingsRequested;
    public event Action? ExitRequested;

    public TrayIconService()
    {
        _iconVi = CreateBadgeIcon("V", Color.FromArgb(239, 68, 68), Color.FromArgb(185, 28, 28), Color.FromArgb(254, 202, 202));
        _iconEn = CreateBadgeIcon("E", Color.FromArgb(14, 165, 233), Color.FromArgb(3, 105, 161), Color.FromArgb(186, 230, 253));
        _iconPaused = CreateBadgeIcon("E", Color.FromArgb(245, 158, 11), Color.FromArgb(180, 83, 9), Color.FromArgb(253, 230, 138));

        var menu = new ContextMenuStrip();

        _toggleLangItem = new ToolStripMenuItem("Bật gõ Tiếng Việt", null, (_, _) => ToggleLanguageRequested?.Invoke());
        if (_toggleLangItem.Font != null)
        {
            _toggleLangItem.Font = new Font(_toggleLangItem.Font, FontStyle.Bold);
        }

        _telexItem = new ToolStripMenuItem("Kiểu gõ: Telex", null, (_, _) => InputMethodChanged?.Invoke(InputMethod.Telex));
        _vniItem = new ToolStripMenuItem("Kiểu gõ: VNI", null, (_, _) => InputMethodChanged?.Invoke(InputMethod.Vni));

        _exclusionToggleItem = new ToolStripMenuItem("Tự động tắt ở app loại trừ", null, (_, _) => ToggleExclusionRequested?.Invoke());

        _quickExcludeItem = new ToolStripMenuItem("Thêm app vừa dùng vào danh sách tắt", null, (_, _) =>
        {
            if (_quickExcludeItem.Tag is string procName && !string.IsNullOrEmpty(procName))
            {
                QuickExcludeRequested?.Invoke(procName);
            }
        });
        _quickExcludeItem.Visible = false;

        var openItem = new ToolStripMenuItem("Bảng điều khiển...", null, (_, _) => OpenSettingsRequested?.Invoke());
        var exitItem = new ToolStripMenuItem("Thoát GUH_VIETKEY", null, (_, _) => ExitRequested?.Invoke());

        menu.Items.Add(_toggleLangItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(_telexItem);
        menu.Items.Add(_vniItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(_exclusionToggleItem);
        menu.Items.Add(_quickExcludeItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(openItem);
        menu.Items.Add(exitItem);

        _notifyIcon = new NotifyIcon
        {
            Visible = true,
            ContextMenuStrip = menu
        };

        _notifyIcon.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left)
            {
                ToggleLanguageRequested?.Invoke();
            }
        };

        _notifyIcon.DoubleClick += (_, _) => OpenSettingsRequested?.Invoke();
    }

    public void UpdateState(AppSettings settings, bool isPausedByExclusion, string currentProcess, string lastExternalProcess)
    {
        _toggleLangItem.Checked = settings.VietnameseEnabled;
        _toggleLangItem.Text = settings.VietnameseEnabled
            ? "Đang bật Tiếng Việt (Nhấn để chuyển Anh)"
            : "Đang tắt Tiếng Việt (Nhấn để bật)";

        _telexItem.Checked = settings.InputMethod == InputMethod.Telex;
        _vniItem.Checked = settings.InputMethod == InputMethod.Vni;
        _exclusionToggleItem.Checked = settings.AppExclusionEnabled;

        if (!string.IsNullOrEmpty(lastExternalProcess))
        {
            _quickExcludeItem.Visible = true;
            _quickExcludeItem.Tag = lastExternalProcess;
            _quickExcludeItem.Text = $"Không dùng Unikey cho: {lastExternalProcess}";
        }
        else
        {
            _quickExcludeItem.Visible = false;
        }

        int iconKind;
        Icon targetIcon;
        string tooltip;

        if (!settings.VietnameseEnabled)
        {
            iconKind = 1;
            targetIcon = _iconEn;
            tooltip = "GUH_VIETKEY - Tiếng Anh (E)";
        }
        else if (isPausedByExclusion)
        {
            iconKind = 2;
            targetIcon = _iconPaused;
            tooltip = $"GUH_VIETKEY - Tạm dừng ở {currentProcess}";
        }
        else
        {
            iconKind = 0;
            targetIcon = _iconVi;
            tooltip = $"GUH_VIETKEY - Tiếng Việt ({settings.InputMethod})";
        }

        // NotifyIcon.Text max length is 63 chars on older Windows
        if (tooltip.Length > 63)
        {
            tooltip = tooltip.Substring(0, 60) + "...";
        }
        _notifyIcon.Text = tooltip;

        if (_lastIconKind != iconKind)
        {
            _notifyIcon.Icon = targetIcon;
            _lastIconKind = iconKind;
        }
    }

    private static Icon CreateBadgeIcon(string letter, Color topColor, Color bottomColor, Color borderColor)
    {
        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.Clear(Color.Transparent);

            var rect = new Rectangle(0, 0, 31, 31);
            using var path = CreateRoundedRect(rect, 6);
            using var brush = new LinearGradientBrush(rect, topColor, bottomColor, 90f);
            g.FillPath(brush, path);

            using var pen = new Pen(borderColor, 1.2f);
            g.DrawPath(pen, path);

            using var font = new Font("Segoe UI", 23.5f, FontStyle.Bold, GraphicsUnit.Pixel);
            using var textBrush = new SolidBrush(Color.White);
            var sf = new StringFormat
            {
                Alignment = StringAlignment.Center,
                LineAlignment = StringAlignment.Center
            };
            g.DrawString(letter, font, textBrush, new RectangleF(0, 1f, 32, 31), sf);
        }

        IntPtr hIcon = bmp.GetHicon();
        try
        {
            return (Icon)Icon.FromHandle(hIcon).Clone();
        }
        finally
        {
            DestroyIcon(hIcon);
        }
    }

    private static GraphicsPath CreateRoundedRect(Rectangle bounds, int radius)
    {
        int d = radius * 2;
        var path = new GraphicsPath();
        path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
        path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
        path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
        path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    public void Dispose()
    {
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
        _iconVi.Dispose();
        _iconEn.Dispose();
        _iconPaused.Dispose();
    }
}
