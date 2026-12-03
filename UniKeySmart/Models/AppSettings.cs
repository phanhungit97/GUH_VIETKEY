using System.Collections.Generic;

namespace UniKeySmart.Models;

public enum InputMethod
{
    Telex = 0,
    Vni = 1
}

public enum ToneStyle
{
    Modern = 0,  // oà, oé, uý
    Classic = 1  // òa, óe, úy
}

public enum ToggleHotkey
{
    CtrlShift = 0,
    AltZ = 1
}

public class AppSettings
{
    public bool VietnameseEnabled { get; set; } = true;
    public InputMethod InputMethod { get; set; } = InputMethod.Telex;
    public ToneStyle ToneStyle { get; set; } = ToneStyle.Modern;
    public ToggleHotkey ToggleHotkey { get; set; } = ToggleHotkey.CtrlShift;
    public bool AppExclusionEnabled { get; set; } = true;
    public bool RunAtStartup { get; set; } = false;
    public bool StartMinimized { get; set; } = false;
    public bool PlaySoundOnToggle { get; set; } = true;
    public List<string> ExcludedApps { get; set; } = new();
}
