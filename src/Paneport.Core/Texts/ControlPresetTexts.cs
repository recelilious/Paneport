// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Controls;

namespace Paneport.Core.Texts;

/// <summary>
/// The texts of the control presets: the names of those that the app ships, the words that these give their controls,
/// and what stands on a control by what it sends. A name has at most 20 characters, and a given word at most 5.
/// </summary>
public static class ControlPresetTexts
{
    /// <summary>The gamepad over the whole picture.</summary>
    public static string FullScreen => UiLanguage.Pick("Full screen", "全屏");

    /// <summary>The gamepad beside a smaller picture.</summary>
    public static string BesidePicture => UiLanguage.Pick("Beside the picture", "错开");

    /// <summary>The gamepad whose buttons send the keyboard and the mouse.</summary>
    public static string ToKeyboardMouse => UiLanguage.Pick("Keyboard and mouse", "发键盘和鼠标");

    /// <summary>The mouse that goes to the finger.</summary>
    public static string Direct => UiLanguage.Pick("Tap to point", "点哪到哪");

    /// <summary>The picture as a trackpad.</summary>
    public static string Trackpad => UiLanguage.Pick("Trackpad", "触控板");

    /// <summary>The picture as a trackpad with one button on each half.</summary>
    public static string Halves => UiLanguage.Pick("Left and right half", "左右分区");

    /// <summary>The keys and mouse buttons of a shooter.</summary>
    public static string Shooter => UiLanguage.Pick("Shooter", "射击");

    /// <summary>On the control that fires.</summary>
    public static string Fire => UiLanguage.Pick("Fire", "开火");

    /// <summary>On the control that aims.</summary>
    public static string Aim => UiLanguage.Pick("Aim", "瞄准");

    /// <summary>On the control that loads a weapon again.</summary>
    public static string Reload => UiLanguage.Pick("Load", "换弹");

    /// <summary>On the control that jumps.</summary>
    public static string Jump => UiLanguage.Pick("Jump", "跳");

    /// <summary>On the control that crouches.</summary>
    public static string Crouch => UiLanguage.Pick("Duck", "蹲");

    /// <summary>On the control that uses what stands in front of the player.</summary>
    public static string Use => UiLanguage.Pick("Use", "互动");

    /// <summary>On the control that throws a grenade.</summary>
    public static string Grenade => UiLanguage.Pick("Throw", "手雷");

    /// <summary>On the control that changes to the last weapon and back, and the name of its macro.</summary>
    public static string Swap => UiLanguage.Pick("Swap", "快切");

    /// <summary>On the space bar.</summary>
    public static string Space => UiLanguage.Pick("Space", "空格");

    /// <summary>The d-pad, where another control sends it.</summary>
    public static string DPad => UiLanguage.Pick("D-pad", "方向键");

    /// <summary>On a control that sends nothing.</summary>
    public static string Nothing => UiLanguage.Pick("Off", "不发");

    /// <summary>A part of the gamepad, on a key.</summary>
    public static string OfTheGamepad(string part) => UiLanguage.Pick($"Pad {part}", $"手柄 {part}");

    /// <summary>A part of the mouse, on a control that sends it.</summary>
    public static string OfTheMouse(MousePart part) => part switch
    {
        MousePart.Left => UiLanguage.Pick("Left", "左键"),
        MousePart.Right => UiLanguage.Pick("Right", "右键"),
        MousePart.Middle => UiLanguage.Pick("Middle", "中键"),
        MousePart.Extra1 => UiLanguage.Pick("Side 1", "侧键 1"),
        MousePart.Extra2 => UiLanguage.Pick("Side 2", "侧键 2"),
        MousePart.NotchUp => UiLanguage.Pick("Wheel ↑", "滚轮 ↑"),
        MousePart.NotchDown => UiLanguage.Pick("Wheel ↓", "滚轮 ↓"),
        MousePart.Wheel => UiLanguage.Pick("Wheel", "滚轮"),
        _ => UiLanguage.Pick("Mouse", "鼠标"),
    };

    /// <summary>What a control does in the app itself.</summary>
    public static string OfTheApp(AppControl control) => control switch
    {
        AppControl.Keyboard => UiLanguage.Pick("Keyboard", "键盘"),
        AppControl.ChangePreset => UiLanguage.Pick("Preset", "换预设"),
        _ => UiLanguage.Pick("Menu", "菜单"),
    };
}
