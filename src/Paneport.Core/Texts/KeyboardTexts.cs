// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Texts;

/// <summary>What a screen reader calls the keys of the app's keyboard whose word says too little.</summary>
public static class KeyboardTexts
{
    /// <summary>The left Shift key.</summary>
    public static string LeftShift => UiLanguage.Pick("Left Shift", "左 Shift");

    /// <summary>The right Shift key.</summary>
    public static string RightShift => UiLanguage.Pick("Right Shift", "右 Shift");

    /// <summary>The left Ctrl key.</summary>
    public static string LeftControl => UiLanguage.Pick("Left Ctrl", "左 Ctrl");

    /// <summary>The right Ctrl key.</summary>
    public static string RightControl => UiLanguage.Pick("Right Ctrl", "右 Ctrl");

    /// <summary>The left Alt key.</summary>
    public static string LeftAlt => UiLanguage.Pick("Left Alt", "左 Alt");

    /// <summary>The right Alt key.</summary>
    public static string RightAlt => UiLanguage.Pick("Right Alt", "右 Alt");

    /// <summary>The Windows key.</summary>
    public static string Windows => UiLanguage.Pick("Windows", "Windows 键");

    /// <summary>The Escape key.</summary>
    public static string Escape => UiLanguage.Pick("Escape", "退出键");

    /// <summary>The Backspace key.</summary>
    public static string Backspace => UiLanguage.Pick("Backspace", "退格");

    /// <summary>The key that changes the case of letters.</summary>
    public static string CapsLock => UiLanguage.Pick("Caps Lock", "大写锁定");

    /// <summary>The key that takes a picture of the screen.</summary>
    public static string PrintScreen => UiLanguage.Pick("Print Screen", "截屏键");

    /// <summary>The Scroll Lock key.</summary>
    public static string ScrollLock => UiLanguage.Pick("Scroll Lock", "滚动锁定");

    /// <summary>The Insert key.</summary>
    public static string Insert => UiLanguage.Pick("Insert", "插入键");

    /// <summary>The Delete key.</summary>
    public static string Delete => UiLanguage.Pick("Delete", "删除键");

    /// <summary>The Page Up key.</summary>
    public static string PageUp => UiLanguage.Pick("Page Up", "向上翻页");

    /// <summary>The Page Down key.</summary>
    public static string PageDown => UiLanguage.Pick("Page Down", "向下翻页");

    /// <summary>The arrow to the right.</summary>
    public static string Right => UiLanguage.Pick("Right arrow", "右箭头");

    /// <summary>The arrow to the left.</summary>
    public static string Left => UiLanguage.Pick("Left arrow", "左箭头");

    /// <summary>The arrow down.</summary>
    public static string Down => UiLanguage.Pick("Down arrow", "下箭头");

    /// <summary>The arrow up.</summary>
    public static string Up => UiLanguage.Pick("Up arrow", "上箭头");

    /// <summary>The key that opens a menu of the program.</summary>
    public static string MenuKey => UiLanguage.Pick("Menu key", "菜单键");

    /// <summary>The key that ends a line.</summary>
    public static string Enter => UiLanguage.Pick("Enter", "回车");

    /// <summary>The key that makes the number pad type digits.</summary>
    public static string NumLock => UiLanguage.Pick("Num Lock", "数字锁定");

    /// <summary>What VoiceOver says of a key that stays down until it is tapped again.</summary>
    public static string Locked => UiLanguage.Pick("locked", "已锁定");

    /// <summary>A key of the number pad, by the sign on it.</summary>
    public static string NumberPad(string sign) => UiLanguage.Pick($"Number pad {sign}", $"小键盘 {sign}");

    // The word where it says enough.
    internal static string NameOfKey(int usage, string word) => usage switch
    {
        0x28 => Enter,
        0x29 => Escape,
        0x2a => Backspace,
        0x39 => CapsLock,
        0x46 => PrintScreen,
        0x47 => ScrollLock,
        0x49 => Insert,
        0x4b => PageUp,
        0x4c => Delete,
        0x4e => PageDown,
        0x4f => Right,
        0x50 => Left,
        0x51 => Down,
        0x52 => Up,
        0x53 => NumLock,
        0x58 => NumberPad(Enter),
        >= 0x54 and <= 0x63 => NumberPad(word),
        0x65 => MenuKey,
        0xe0 => LeftControl,
        0xe1 => LeftShift,
        0xe2 => LeftAlt,
        0xe3 or 0xe7 => Windows,
        0xe4 => RightControl,
        0xe5 => RightShift,
        0xe6 => RightAlt,
        _ => word,
    };
}
