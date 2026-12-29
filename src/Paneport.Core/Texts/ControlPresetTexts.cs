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

    /// <summary>Takes the latest step back.</summary>
    public static string Undo => UiLanguage.Pick("Undo", "撤销");

    /// <summary>Does the step that was taken back again.</summary>
    public static string Redo => UiLanguage.Pick("Redo", "重做");

    /// <summary>Closes the panel for a while.</summary>
    public static string Try => UiLanguage.Pick("Try it", "试一下");

    /// <summary>Opens the panel again.</summary>
    public static string Continue => UiLanguage.Pick("Continue adjusting", "继续调整");

    /// <summary>Below the preset's name.</summary>
    public static string HowToChoose => UiLanguage.Pick("Tap a control to change it alone, or drag it", "点一个按键单独调，按住可以拖走");

    /// <summary>Adds a control.</summary>
    public static string AddControl => UiLanguage.Pick("Add a control", "加按键");

    /// <summary>Lets every control change sides.</summary>
    public static string Mirror => UiLanguage.Pick("Swap sides", "左右对调");

    /// <summary>Above the shipped presets.</summary>
    public static string Restore => UiLanguage.Pick("Restore", "恢复成");

    /// <summary>Takes a control's own strength away.</summary>
    public static string FollowAll => UiLanguage.Pick("Same as all", "跟随总的");

    /// <summary>How long a control holds down.</summary>
    public static string OnPress => UiLanguage.Pick("On press", "按下时");

    /// <summary>While the finger is on it.</summary>
    public static string Hold => UiLanguage.Pick("Hold", "按住");

    /// <summary>From one touch to the next.</summary>
    public static string Lock => UiLanguage.Pick("Lock", "锁住");

    /// <summary>Again and again.</summary>
    public static string Repeat => UiLanguage.Pick("Repeat", "连发");

    /// <summary>The user's own word.</summary>
    public static string Word => UiLanguage.Pick("Word on the control", "显示的字");

    /// <summary>No own word.</summary>
    public static string Automatic => UiLanguage.Pick("Automatic", "自动");

    /// <summary>How a stick answers.</summary>
    public static string Feel => UiLanguage.Pick("Feel", "手感");

    /// <summary>Where a stick's middle is.</summary>
    public static string Middle => UiLanguage.Pick("Middle", "中心");

    /// <summary>Always at the same place.</summary>
    public static string Fixed => UiLanguage.Pick("Fixed", "固定");

    /// <summary>Where the finger lands.</summary>
    public static string UnderTheFinger => UiLanguage.Pick("Under the finger", "跟着手指");

    /// <summary>Copies a control.</summary>
    public static string Duplicate => UiLanguage.Pick("Duplicate", "复制");

    /// <summary>The curve of a stick.</summary>
    public static string Curve => UiLanguage.Pick("Curve", "曲线");

    /// <summary>What is pushed.</summary>
    public static string Linear => UiLanguage.Pick("Linear", "直线");

    /// <summary>Finer in the middle.</summary>
    public static string Soft => UiLanguage.Pick("Soft", "柔和");

    /// <summary>Very fine in the middle.</summary>
    public static string Fine => UiLanguage.Pick("Fine", "精准");

    /// <summary>Much for a small push.</summary>
    public static string Fast => UiLanguage.Pick("Fast", "灵敏");

    /// <summary>Numbers of the user's own.</summary>
    public static string Custom => UiLanguage.Pick("Custom", "自定义");

    /// <summary>Which part of the way counts.</summary>
    public static string DeadZone => UiLanguage.Pick("Dead zone", "死区");

    /// <summary>No dead zone.</summary>
    public static string NoDeadZone => UiLanguage.Pick("None", "无");

    /// <summary>A small dead zone.</summary>
    public static string Small => UiLanguage.Pick("Small", "小");

    /// <summary>The usual dead zone.</summary>
    public static string Normal => UiLanguage.Pick("Normal", "标准");

    /// <summary>A large dead zone.</summary>
    public static string Large => UiLanguage.Pick("Large", "大");

    /// <summary>The inner end of the dead zone.</summary>
    public static string Inner => UiLanguage.Pick("Ignored in the middle", "中间不算的");

    /// <summary>The outer end.</summary>
    public static string Outer => UiLanguage.Pick("Full from here", "推到这里算满");

    /// <summary>The first value.</summary>
    public static string Start => UiLanguage.Pick("Given at once", "一动就先给");

    /// <summary>Below the chart.</summary>
    public static string HowFarPushed => UiLanguage.Pick("How far it is pushed", "推多远");

    /// <summary>Says that the points move.</summary>
    public static string DragThePoints => UiLanguage.Pick("Drag the two points", "拖图上的两个点");

    /// <summary>Beside a stick to try.</summary>
    public static string TryTheStick => UiLanguage.Pick("Push it and see where it lands", "推一推，看它落在哪");

    /// <summary>The View button.</summary>
    public static string ViewButton => UiLanguage.Pick("View button", "View 键");

    /// <summary>The Menu button.</summary>
    public static string MenuButton => UiLanguage.Pick("Menu button", "Menu 键");

    /// <summary>The left stick.</summary>
    public static string LeftStick => UiLanguage.Pick("Left stick", "左摇杆");

    /// <summary>The right stick.</summary>
    public static string RightStick => UiLanguage.Pick("Right stick", "右摇杆");

    /// <summary>A stick beside keys.</summary>
    public static string Stick => UiLanguage.Pick("Stick", "摇杆");

    /// <summary>What a control sends, below its name.</summary>
    public static string Sends(string what) => UiLanguage.Pick($"Sends {what}", $"发 {what}");

    /// <summary>Where the title's picture stands.</summary>
    public static string Picture => UiLanguage.Pick("Picture", "画面");

    /// <summary>How large the smaller picture is.</summary>
    public static string PictureSize => UiLanguage.Pick("Size of the picture", "画面大小");

    /// <summary>Above the colors around the smaller picture.</summary>
    public static string Border => UiLanguage.Pick("Border", "边框");

    /// <summary>A color around the smaller picture.</summary>
    public static string OfTheBorder(PictureBorder border) => border switch
    {
        PictureBorder.Black => UiLanguage.Pick("Black", "黑色"),
        PictureBorder.Graphite => UiLanguage.Pick("Graphite", "石墨"),
        PictureBorder.Red => UiLanguage.Pick("Tomato", "番茄"),
        PictureBorder.Blue => UiLanguage.Pick("Sea blue", "海盐"),
        _ => UiLanguage.Pick("Matcha", "抹茶"),
    };

    /// <summary>Says when a change of the picture reaches the game.</summary>
    public static string PictureNextStart =>
        UiLanguage.Pick("The game draws in the new size from its next start", "下次开始游戏时，按新的大小重新画");

    /// <summary>The title of the page of a stick.</summary>
    public static string FeelOf(string stick) => UiLanguage.Pick($"{stick} · feel", $"{stick} · 手感");

    /// <summary>The feel of a stick in a few words, by the names of its curve and dead zone.</summary>
    public static string FeelInShort(string curve, string deadZone) =>
        UiLanguage.Pick($"{curve} · dead zone {deadZone.ToLowerInvariant()}", $"{curve} · 死区{deadZone}");

    /// <summary>The switch of the double tap, by the button that it presses.</summary>
    public static string DoubleTap(string button) =>
        UiLanguage.Pick($"Double tap presses {button}", $"双击等于按下 {button}");
}
