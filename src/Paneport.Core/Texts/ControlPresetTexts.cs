// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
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

    /// <summary>The row of what a control sends.</summary>
    public static string SendsRow => UiLanguage.Pick("Sends", "发送");

    /// <summary>The title of the page of what a control sends.</summary>
    public static string SendsTitle => UiLanguage.Pick("What it sends", "发什么");

    /// <summary>The group of the parts of a gamepad.</summary>
    public static string GamepadGroup => UiLanguage.Pick("Gamepad", "手柄");

    /// <summary>The group of the main keys.</summary>
    public static string KeysGroup => UiLanguage.Pick("Keyboard", "键盘");

    /// <summary>The group of the keys of the second page.</summary>
    public static string MoreKeysGroup => UiLanguage.Pick("More keys", "更多按键");

    /// <summary>The last group of what a control sends.</summary>
    public static string MouseAndApp => UiLanguage.Pick("Mouse and app", "鼠标和应用");

    /// <summary>The last group of the controls that are added.</summary>
    public static string MouseAndMore => UiLanguage.Pick("Mouse and more", "鼠标和其他");

    /// <summary>The row of what a stick holds down as well at its edge.</summary>
    public static string Edge => UiLanguage.Pick("At the edge also", "推到底再按");

    /// <summary>A button that sends nothing yet.</summary>
    public static string EmptyButton => UiLanguage.Pick("Empty button", "空按键");

    /// <summary>The word on that button where it can be added.</summary>
    public static string Empty => UiLanguage.Pick("Empty", "空的");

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

    /// <summary>The button over a game that opens the menu of the app.</summary>
    public static string ButtonOfTheMenu => UiLanguage.Pick("Paneport menu button", "菜单按钮");

    /// <summary>The same beside a picture of it.</summary>
    public static string ButtonOfTheMenuInShort => UiLanguage.Pick("Menu button", "菜单按钮");

    /// <summary>Puts that button back where it usually stands.</summary>
    public static string PutItBack => UiLanguage.Pick("Put it back", "放回原位");

    /// <summary>What that button does by itself, and what cannot be done with it.</summary>
    public static string GivesWay => UiLanguage.Pick(
        "It makes way for the controls by itself and cannot be deleted.", "它会自己让开别的按键，不能删掉。");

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

    /// <summary>The page of the mouse by touch, and the row that opens it.</summary>
    public static string Mouse => UiLanguage.Pick("Mouse", "鼠标");

    /// <summary>A way of moving the mouse with a finger, in a few letters.</summary>
    public static string OfTheMovement(MouseMovement movement) => movement switch
    {
        MouseMovement.Direct => UiLanguage.Pick("Point", "点哪到哪"),
        MouseMovement.Trackpad => Trackpad,
        MouseMovement.Look => UiLanguage.Pick("Turn the view", "转视角"),
        _ => UiLanguage.Pick("Off", "关"),
    };

    /// <summary>What that way does.</summary>
    public static string MovementExplained(MouseMovement movement) => movement switch
    {
        MouseMovement.Direct => UiLanguage.Pick("The pointer goes to the finger.", "手指点哪，鼠标就到哪。"),
        MouseMovement.Trackpad => UiLanguage.Pick(
            "The pointer goes as far as the finger does, as on a laptop.", "像笔记本，滑多少走多少。"),
        MouseMovement.Look => UiLanguage.Pick(
            "For 3D games: sliding turns the view, also from a button that you hold.",
            "3D 游戏用，滑动就转头，按着键滑也能转。"),
        _ => UiLanguage.Pick("Touches on the picture do nothing.", "点画面没有反应。"),
    };

    /// <summary>A way of clicking with a finger, in a few words.</summary>
    public static string OfTheClicks(MouseClicks clicks) => clicks switch
    {
        MouseClicks.TapAndHold => UiLanguage.Pick("Tap and hold", "轻点和长按"),
        MouseClicks.Fingers => UiLanguage.Pick("By fingers", "按手指数"),
        MouseClicks.Halves => UiLanguage.Pick("By halves", "左右分区"),
        _ => UiLanguage.Pick("Buttons only", "只用按钮"),
    };

    /// <summary>What that way does, where a finger that stays may click the right button.</summary>
    public static string ClicksExplained(MouseClicks clicks, bool stayingClicksRight) => clicks switch
    {
        MouseClicks.TapAndHold => stayingClicksRight
            ? UiLanguage.Pick("A tap clicks left, and staying clicks right.", "点是左键，按久一点是右键。")
            : UiLanguage.Pick("A tap clicks left, and staying holds it.", "点是左键，按住就不放。"),
        MouseClicks.Fingers => UiLanguage.Pick(
            "One finger left, two right, three middle. Two that slide turn the wheel.",
            "一指左键，两指右键，三指中键，两指滑是滚轮。"),
        MouseClicks.Halves => UiLanguage.Pick(
            "Left half left, right half right, both middle. Two that slide turn the wheel.",
            "左边左键，右边右键，一起点中键，两指滑是滚轮。"),
        _ => UiLanguage.Pick("Neither sliding nor tapping clicks.", "滑动和轻点都不会点出去。"),
    };

    /// <summary>How fast the mouse goes.</summary>
    public static string MouseSpeed => UiLanguage.Pick("Speed", "速度");

    /// <summary>The switch of the right button by staying.</summary>
    public static string StayingClicksRight => UiLanguage.Pick("Staying clicks right", "长按点右键");

    /// <summary>The switch of the mouse that goes further for a fast finger.</summary>
    public static string FastGoesFurther => UiLanguage.Pick("A fast finger goes further", "滑得快走得更远");

    /// <summary>The switch of the pointer that stands above the finger.</summary>
    public static string PointerAbove => UiLanguage.Pick("Pointer above the finger", "鼠标在手指上方");

    /// <summary>The switch of the direction of the wheel.</summary>
    public static string WheelFollows => UiLanguage.Pick("The wheel follows the finger", "滚轮跟着手指");

    /// <summary>The shape of the screen, for the picture beside the controls. The other shapes are named by their sides.</summary>
    public static string ShapeOfTheScreen => UiLanguage.Pick("Screen", "屏幕");

    /// <summary>The shape of the screen, turned.</summary>
    public static string ShapeOfTheScreenTurned => UiLanguage.Pick("Upright", "竖屏幕");

    /// <summary>Puts the picture beside the controls back in the middle.</summary>
    public static string PutInTheMiddle => UiLanguage.Pick("Put it in the middle", "放回中间");

    /// <summary>Instead of the shape in a title's settings, where the preset in use has one of its own.</summary>
    public static string SetByThePreset => UiLanguage.Pick("Set by the control preset", "由操作预设决定");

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

    /// <summary>Says when another size of the picture reaches the game.</summary>
    public static string PictureNextStart =>
        UiLanguage.Pick("The game draws in the new size from its next start", "下次开始游戏时，按新的大小重新画");

    /// <summary>Says when another shape of the picture reaches the game.</summary>
    public static string ShapeNextStart =>
        UiLanguage.Pick("The game draws in this shape from its next start", "下次开始游戏时，按这个比例重新画");

    /// <summary>The title of the page of a stick.</summary>
    public static string FeelOf(string stick) => UiLanguage.Pick($"{stick} · feel", $"{stick} · 手感");

    /// <summary>The feel of a stick in a few words, by the names of its curve and dead zone.</summary>
    public static string FeelInShort(string curve, string deadZone) =>
        UiLanguage.Pick($"{curve} · dead zone {deadZone.ToLowerInvariant()}", $"{curve} · 死区{deadZone}");

    /// <summary>The switch of the double tap, by the button that it presses.</summary>
    public static string DoubleTap(string button) =>
        UiLanguage.Pick($"Double tap presses {button}", $"双击等于按下 {button}");

    /// <summary>The page of a title's control presets, the card that opens it, and the page of them in a game.</summary>
    public static string Presets => UiLanguage.Pick("Presets", "操作预设");

    /// <summary>The row of the preset in the menu of a running game.</summary>
    public static string Preset => UiLanguage.Pick("Preset", "操作预设");

    /// <summary>Beside the presets in a running game, opens the panel that adjusts the one in use.</summary>
    public static string AdjustThis => UiLanguage.Pick("Adjust this one", "调整这份");

    /// <summary>Above the kind of presets that a title is played with.</summary>
    public static string WhilePlaying => UiLanguage.Pick("While playing", "玩的时候用");

    /// <summary>The name of a kind of presets.</summary>
    public static string OfTheKind(ControlPresetKind kind) => kind == ControlPresetKind.Gamepad
        ? UiLanguage.Pick("Gamepad controls", "手柄按键")
        : UiLanguage.Pick("Keyboard and mouse controls", "键鼠按键");

    /// <summary>Below the switch of the touch mouse.</summary>
    public static string TouchMouseExplained => UiLanguage.Pick(
        "A touch on the picture does not move or click the mouse.", "点画面不会触发鼠标。");

    /// <summary>Marks the default of a kind.</summary>
    public static string Default => UiLanguage.Pick("Default", "默认");

    /// <summary>A preset that the app ships.</summary>
    public static string BuiltIn => UiLanguage.Pick("Built in", "自带");

    /// <summary>A preset of one title alone.</summary>
    public static string OnlyForThisTitle => UiLanguage.Pick("Only for this title", "只给这个游戏");

    /// <summary>A preset that all titles share.</summary>
    public static string Shared => UiLanguage.Pick("Shared", "共用");

    /// <summary>How many controls a preset has.</summary>
    public static string ControlsOf(int count) => UiLanguage.Pick(
        count == 1 ? "1 control" : $"{count} controls", $"{count} 个按键");

    /// <summary>Which places use a shared preset, or an empty text when none does.</summary>
    public static string UsedBy(int titles, bool defaults) => (titles, defaults) switch
    {
        (0, false) => string.Empty,
        (0, true) => UiLanguage.Pick("the defaults use it", "默认设定在用"),
        (1, false) => UiLanguage.Pick("1 title uses it", "1 个游戏在用"),
        (_, false) => UiLanguage.Pick($"{titles} titles use it", $"{titles} 个游戏在用"),
        (1, true) => UiLanguage.Pick("the defaults and 1 title use it", "默认设定和 1 个游戏在用"),
        _ => UiLanguage.Pick($"the defaults and {titles} titles use it", $"默认设定和 {titles} 个游戏在用"),
    };

    /// <summary>Makes a preset the default of its kind.</summary>
    public static string UseAsDefault => UiLanguage.Pick("Use as default", "设为默认");

    /// <summary>Copies a preset, so that it can be pasted in another title.</summary>
    public static string Copy => UiLanguage.Pick("Copy", "复制");

    /// <summary>Pastes the copied preset.</summary>
    public static string Paste(string name) => UiLanguage.Pick($"Paste “{name}”", $"粘贴“{name}”");

    /// <summary>Shows a preset as a text.</summary>
    public static string ExportCode => UiLanguage.Pick("Export code", "导出代码");

    /// <summary>Takes a preset from a text.</summary>
    public static string ImportCode => UiLanguage.Pick("Import a code", "导入代码");

    /// <summary>In the empty field for a code.</summary>
    public static string PasteHere => UiLanguage.Pick("Paste a code here", "把代码粘贴到这里");

    /// <summary>Makes a preset of one title a shared one.</summary>
    public static string ShareWithAll => UiLanguage.Pick("Share with all titles", "共用给所有游戏");

    /// <summary>Renames a preset.</summary>
    public static string Rename => UiLanguage.Pick("Rename", "改名");

    /// <summary>Deletes a preset.</summary>
    public static string Delete => UiLanguage.Pick("Delete", "删除");

    /// <summary>Names the button of the plus for a screen reader.</summary>
    public static string AddPreset => UiLanguage.Pick("Add a preset", "添加预设");

    /// <summary>Makes a new preset of the gamepad's kind.</summary>
    public static string NewGamepad => UiLanguage.Pick("New gamepad controls", "新的手柄按键");

    /// <summary>Makes a new preset of keys and mouse.</summary>
    public static string NewKeys => UiLanguage.Pick("New keyboard and mouse controls", "新的键鼠按键");

    /// <summary>The name of a new preset of a kind.</summary>
    public static string NewNameOf(ControlPresetKind kind) => kind == ControlPresetKind.Gamepad
        ? UiLanguage.Pick("My gamepad", "我的手柄")
        : UiLanguage.Pick("My keys", "我的键鼠");

    /// <summary>Below the presets of the gamepad.</summary>
    public static string ControllerExplained =>
        UiLanguage.Pick("A real controller works by the default one of these.", "接上真手柄时，按这里默认的那一份来。");

    /// <summary>Below the presets of keys.</summary>
    public static string PresetsExplained => UiLanguage.Pick(
        "Built-in presets do not change: a change of one becomes your own. A change of a shared one counts for every "
        + "title that uses it. Places and sizes are changed in the game, with “Adjust controls” in its menu.",
        "自带的预设不会变，改了就成为你自己的一份。改共用的预设，用它的游戏都跟着变。"
        + "按键的位置和大小，在游戏的菜单里用“调整按键”改。");

    /// <summary>Said after a preset was copied.</summary>
    public static string CopiedForPasting => UiLanguage.Pick(
        "Copied. You can paste it on the page of another title, or in a game.",
        "复制好了，可以到别的游戏的页面里粘贴，也可以在游戏里粘贴。");

    /// <summary>A change of the presets that could not be written.</summary>
    public static string NotSaved => UiLanguage.Pick("The change could not be saved.", "这个改动没能存下来。");

    /// <summary>A name that another preset has.</summary>
    public static string NameTaken => UiLanguage.Pick(
        "There is already a preset with this name.", "已经有同名的预设了。");

    /// <summary>A name that cannot be a preset's.</summary>
    public static string BadName => UiLanguage.Pick("This name cannot be used.", "这个名字不能用。");

    /// <summary>The question before a preset is deleted.</summary>
    public static string DeleteQuestion(string name) => UiLanguage.Pick($"Delete “{name}”?", $"删除“{name}”？");

    /// <summary>What the title uses after the preset in use is deleted.</summary>
    public static string ThenThisTitleUses(string name) => UiLanguage.Pick(
        $"This title then uses “{name}”.", $"删掉后，这个游戏改用“{name}”。");

    /// <summary>What titles use after a default of all titles is deleted.</summary>
    public static string ThenTitlesUse(string name) => UiLanguage.Pick(
        $"Titles without their own choice then use “{name}”.", $"删掉后，没有自己选过的游戏改用“{name}”。");

    /// <summary>A deletion that nothing else follows from.</summary>
    public static string CannotBeUndone => UiLanguage.Pick("This cannot be undone.", "删掉就找不回来了。");

    /// <summary>Which places use a shared preset, as a sentence.</summary>
    public static string SharedIsUsed(int titles, bool defaults) => UiLanguage.Pick(
        $"It is shared: {UsedBy(titles, defaults)}.", $"这是共用的预设：{UsedBy(titles, defaults)}。");

    /// <summary>The question after a shared preset was changed in a game.</summary>
    public static string ChangeForAllQuestion => UiLanguage.Pick("Change it for all?", "要一起改吗？");

    /// <summary>What that question says.</summary>
    public static string ChangeForAllExplained(string name, int titles, bool defaults) => UiLanguage.Pick(
        $"“{name}” is shared. Besides this title, {UsedBy(titles, defaults)}.",
        $"“{name}”是共用的预设，除了这个游戏，还有{UsedBy(titles, defaults)}。");

    /// <summary>The change counts for every title.</summary>
    public static string ChangeForAll => UiLanguage.Pick("Change it for all", "一起改");

    /// <summary>The change counts for this title alone.</summary>
    public static string ChangeOnlyHere => UiLanguage.Pick("Only for this title", "只改这个游戏");

    /// <summary>How long a code is and what it holds.</summary>
    public static string AboutTheCode(int characters) => UiLanguage.Pick(
        $"{characters} characters. It holds only the name, the controls, their places and numbers.",
        $"{characters} 个字符。里面只有名字、按键、按键的位置和数值。");

    /// <summary>Gives a code to the clipboard.</summary>
    public static string CopyCode => UiLanguage.Pick("Copy code", "复制代码");

    /// <summary>The code is in the clipboard.</summary>
    public static string Copied => UiLanguage.Pick("Copied", "复制好了");

    /// <summary>Takes an imported preset in and uses it.</summary>
    public static string UseFor(string title) => UiLanguage.Pick($"Use for “{title}”", $"给“{title}”用");

    /// <summary>What copying a preset in a game is for.</summary>
    public static string CopyExplained => UiLanguage.Pick(
        "Paste it in another title, or send it to somebody.", "在别的游戏里粘贴，或者发给别人。");

    /// <summary>Above what was pasted in a game.</summary>
    public static string PastedPreset => UiLanguage.Pick("Pasted preset", "粘贴的预设");

    /// <summary>Takes a pasted preset in and plays with it.</summary>
    public static string UseThis => UiLanguage.Pick("Use this one", "用这份");

    /// <summary>What VoiceOver says for the menu of a preset's card.</summary>
    public static string MoreOf(string name) => UiLanguage.Pick($"More for “{name}”", $"“{name}”的更多操作");

    /// <summary>Takes an imported preset in.</summary>
    public static string OnlyKeep => UiLanguage.Pick("Only keep it", "只存起来");

    /// <summary>Why a pasted text gives no preset, and for one that does, that it was read.</summary>
    public static string Refused(ControlPresetCodeProblem problem) => problem switch
    {
        ControlPresetCodeProblem.TooLong => UiLanguage.Pick(
            "The text is too long to be a code.", "文字太长了，不是一段代码。"),
        ControlPresetCodeProblem.NoPreset => UiLanguage.Pick(
            "There is no code of a preset in this text.", "这段文字里没有预设代码。"),
        ControlPresetCodeProblem.Newer => UiLanguage.Pick(
            "A newer version of Paneport made this code. Update the app to use it.",
            "这段代码是新版本的 Paneport 生成的，更新 App 后才能用。"),
        ControlPresetCodeProblem.Damaged => UiLanguage.Pick(
            "A part of the code is missing or changed. Copy the whole code again.",
            "代码缺了一部分，或者被改动过。请重新完整复制。"),
        ControlPresetCodeProblem.NotUnderstood => UiLanguage.Pick(
            "The code holds something that this version does not know.", "代码里有这个版本不认识的内容。"),
        _ => UiLanguage.Pick("The code was read.", "代码读出来了。"),
    };

    /// <summary>How many macros a preset has.</summary>
    public static string MacrosOf(int count) => UiLanguage.Pick(
        count == 1 ? "1 macro" : $"{count} macros", $"{count} 个宏");

    /// <summary>A preset whose touches on the picture are no mouse.</summary>
    public static string NoMouse => UiLanguage.Pick("No mouse", "不用鼠标");

    /// <summary>A finger that turns the view.</summary>
    public static string TurnsTheView => UiLanguage.Pick("Turns the view", "转视角");

    /// <summary>How often a macro runs, in brackets behind its name.</summary>
    public static string OfThePlay(MacroPlay play) => play switch
    {
        MacroPlay.WhileHeld => UiLanguage.Pick("again and again while held", "按住时一直重复"),
        MacroPlay.UntilNextTouch => UiLanguage.Pick("again and again until the next touch", "一直重复，再按一下才停"),
        _ => UiLanguage.Pick("once", "跑一次"),
    };

    /// <summary>A step of a macro that keeps a key or button down.</summary>
    public static string HoldDown(string what) => UiLanguage.Pick($"hold {what}", $"按住 {what}");

    /// <summary>A step of a macro that lets a key or button go.</summary>
    public static string LetGo(string what) => UiLanguage.Pick($"let go of {what}", $"松开 {what}");

    /// <summary>The group of the preset's macros.</summary>
    public static string Macros => UiLanguage.Pick("Macros", "宏");

    /// <summary>Makes a macro.</summary>
    public static string NewMacro => UiLanguage.Pick("New macro", "新的宏");

    /// <summary>The name that a new macro gets.</summary>
    public static string MacroNumber(int number) => UiLanguage.Pick($"Macro {number}", $"宏 {number}");

    /// <summary>Opens the page of a macro.</summary>
    public static string EditMacro => UiLanguage.Pick("Edit macro", "改宏");

    /// <summary>The row and the question of a macro's name.</summary>
    public static string MacroName => UiLanguage.Pick("Name", "名称");

    /// <summary>The row of how often a macro runs.</summary>
    public static string MacroRuns => UiLanguage.Pick("Runs", "运行方式");

    /// <summary>The row of what the chosen step does.</summary>
    public static string MacroStepRow => UiLanguage.Pick("Step", "这一步");

    /// <summary>The row of how long the chosen wait is.</summary>
    public static string MacroWait => UiLanguage.Pick("Wait", "等待");

    /// <summary>A macro that runs once.</summary>
    public static string Once => UiLanguage.Pick("Once", "一次");

    /// <summary>A macro that runs while the control is held.</summary>
    public static string WhileHeld => UiLanguage.Pick("While held", "按住重复");

    /// <summary>A macro that runs from one press to the next.</summary>
    public static string OnAndOff => UiLanguage.Pick("On and off", "点开点停");

    /// <summary>What a way of running a macro does.</summary>
    public static string PlayExplained(MacroPlay play) => play switch
    {
        MacroPlay.WhileHeld => UiLanguage.Pick("Runs again and again while you hold it.", "按住时一直重复。"),
        MacroPlay.UntilNextTouch => UiLanguage.Pick(
            "A press starts it, and the next one stops it.", "按一下开始，再按一下停。"),
        _ => UiLanguage.Pick("Runs once for each press.", "按一下跑一次。"),
    };

    /// <summary>The limits of a macro.</summary>
    public static string MacroLimits => UiLanguage.Pick(
        "At most 32 steps and 10 seconds. Opening the menu or the keyboard, or leaving the app, stops it.",
        "最多 32 步、10 秒。打开菜单、键盘或者离开应用就停。");

    /// <summary>What a player should know before using a macro.</summary>
    public static string MacroWarning => UiLanguage.Pick(
        "Some online games do not allow macros.", "有的联网游戏不允许用宏。");

    /// <summary>Records a macro anew.</summary>
    public static string Record => UiLanguage.Pick("Record", "录一遍");

    /// <summary>Adds keys to a macro.</summary>
    public static string AddKeys => UiLanguage.Pick("Add keys", "加按键");

    /// <summary>Adds a wait to a macro.</summary>
    public static string AddWait => UiLanguage.Pick("Add a wait", "加等待");

    /// <summary>Takes a macro out of the preset.</summary>
    public static string DeleteMacro => UiLanguage.Pick("Delete macro", "删掉宏");

    /// <summary>What a screen reader says of the button that takes a step away.</summary>
    public static string DeleteStep(int number) => UiLanguage.Pick($"Delete step {number}", $"删掉第 {number} 步");

    /// <summary>What to do while a macro is recorded.</summary>
    public static string PressToRecord => UiLanguage.Pick(
        "Press the keys in their order. The pauses count too.", "按顺序按键，间隔也会记下来。");

    /// <summary>What to do while keys are added.</summary>
    public static string PressToAdd => UiLanguage.Pick("Press the keys that you want to add.", "按你想加的键。");

    /// <summary>A step that presses a key and lets it go.</summary>
    public static string StepTap => UiLanguage.Pick("Tap", "点一下");

    /// <summary>A step that keeps a key down.</summary>
    public static string StepHold => UiLanguage.Pick("Hold", "按住");

    /// <summary>A step that lets a key go.</summary>
    public static string StepLetGo => UiLanguage.Pick("Let go", "松开");

    /// <summary>A macro without steps.</summary>
    public static string NoSteps => UiLanguage.Pick(
        "Nothing yet. \"Record\" takes the keys as you press them.", "还没有步骤。点“录一遍”，按顺序按键就行。");

    /// <summary>A macro takes no more.</summary>
    public static string MacroIsFull => UiLanguage.Pick("The macro is full.", "宏已经满了。");

    /// <summary>The length of a macro that did not take a change, because its time is used up.</summary>
    public static string LengthOfAFullMacro(string length) =>
        UiLanguage.Pick($"{length}. {MacroIsFull}", $"{length}。{MacroIsFull}");

    /// <summary>A time in milliseconds.</summary>
    public static string Milliseconds(int milliseconds) => UiLanguage.Pick(
        $"{milliseconds} ms", $"{milliseconds} 毫秒");

    /// <summary>How many steps a macro has, and how long they take.</summary>
    public static string MacroLength(int steps, int milliseconds)
    {
        var seconds = (milliseconds / 1000.0).ToString("0.#", CultureInfo.InvariantCulture);
        return UiLanguage.Pick(
            $"{(steps == 1 ? "1 step" : $"{steps} steps")} · {seconds} s", $"{steps} 步 · {seconds} 秒");
    }

    /// <summary>A pause of a macro.</summary>
    public static string Pause(int milliseconds) => UiLanguage.Pick(
        $"wait {milliseconds} ms", $"等 {milliseconds} 毫秒");
}
