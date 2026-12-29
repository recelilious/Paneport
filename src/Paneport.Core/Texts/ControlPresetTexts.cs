// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Texts;

/// <summary>
/// The texts of the control presets: the names of those that the app ships, and the words on their controls. A name has
/// at most 20 characters, and a word at most 5.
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
}
