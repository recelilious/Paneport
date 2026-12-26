// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;

namespace Paneport.Core.Texts;

/// <summary>The texts of the Input check page.</summary>
public static class InputCheckTexts
{
    /// <summary>The page's heading.</summary>
    public static string Header => UiLanguage.Pick("Input check", "输入检查");

    /// <summary>What the page shows.</summary>
    public static string Introduction => UiLanguage.Pick(
        "Press buttons and keys, and move the sticks and the mouse. This page shows what a game would get. Controller buttons and keys do nothing else here, so leave with the back button at the top left.",
        "按手柄按钮和键盘按键，推推摇杆，动动鼠标。这一页显示游戏会收到什么。手柄按钮和按键在这里没有别的作用，要离开就点左上角的返回按钮。");

    /// <summary>Said without a controller.</summary>
    public static string ConnectController => UiLanguage.Pick(
        "No controller is connected. Pair one in the iPhone's Settings under Bluetooth, or attach one to the phone; it appears here by itself. If iOS lists it and this page does not, it lacks the full set of buttons and sticks that Paneport needs.",
        "没有连接手柄。在 iPhone“设置”的“蓝牙”里配对一个，或者直接接到手机上，它会自己出现在这里。如果 iOS 里能看到、这里却没有，就是它缺少 Paneport 需要的全套按钮和摇杆。");

    /// <summary>How to open the menu in a game.</summary>
    public static string OpenMenu => UiLanguage.Pick(
        "In a game, hold View and Menu, the two small buttons in the middle, together for half a second to open Paneport's menu.",
        "游戏中同时按住 View 和 Menu（中间那两个小按钮）半秒，就能打开 Paneport 菜单。");

    /// <summary>The heading of the controllers.</summary>
    public static string Controller => UiLanguage.Pick("Controller", "手柄");

    /// <summary>The heading of the keyboard.</summary>
    public static string Keyboard => UiLanguage.Pick("Keyboard", "键盘");

    /// <summary>The heading of the mouse.</summary>
    public static string Mouse => UiLanguage.Pick("Mouse", "鼠标");

    /// <summary>The heading of the touch area.</summary>
    public static string Touch => UiLanguage.Pick("Touch", "触摸");

    /// <summary>Said in the touch area.</summary>
    public static string TouchHere => UiLanguage.Pick(
        "Touch here with one or more fingers.",
        "用一根或几根手指触摸这里。");

    /// <summary>A game took the devices.</summary>
    public static string TakenByGame => UiLanguage.Pick(
        "A game took the controllers, the keyboard and the mouse. Open this page again after the game.",
        "手柄、键盘和鼠标已经交给游戏。游戏结束后再打开这一页。");

    /// <summary>The app is in the background.</summary>
    public static string InBackground => UiLanguage.Pick(
        "Paused while Paneport is in the background.",
        "Paneport 在后台时，检查会暂停。");

    /// <summary>While the devices are looked for.</summary>
    public static string Looking => UiLanguage.Pick(
        "Looking for controllers, a keyboard and a mouse.",
        "正在查找手柄、键盘和鼠标。");

    /// <summary>iOS is slow to answer.</summary>
    public static string NoAnswer => UiLanguage.Pick(
        "iOS has not answered for 5 seconds. The page starts when it does.",
        "iOS 已经 5 秒没有回应。等它回应，这一页就开始工作。");

    /// <summary>The devices cannot be read.</summary>
    public static string CannotRead => UiLanguage.Pick(
        "Paneport cannot read controllers, keyboards and mice here.",
        "Paneport 在这里读不到手柄、键盘和鼠标。");

    /// <summary>Said without a keyboard.</summary>
    public static string NoKeyboard => UiLanguage.Pick("No keyboard is connected.", "没有连接键盘。");

    /// <summary>Said without a mouse.</summary>
    public static string NoMouse => UiLanguage.Pick("No mouse is connected.", "没有连接鼠标。");

    /// <summary>Nothing is pressed.</summary>
    public static string NothingHeld => UiLanguage.Pick("none", "无");

    /// <summary>The keys that are held.</summary>
    public static string KeysHeld(string keys) => UiLanguage.Pick($"Keys held: {keys}.", $"按住的键：{keys}。");

    /// <summary>The mouse's buttons, movement and wheel.</summary>
    public static string MouseState(string buttons, string movedX, string movedY, string wheelY, string wheelX) => UiLanguage.Pick(
        $"Buttons held: {buttons}. Moved in all: {movedX}, {movedY}. Wheel in all: {wheelY}, {wheelX}.",
        $"按住的鼠标键：{buttons}。累计移动：{movedX}，{movedY}。累计滚轮：{wheelY}，{wheelX}。");

    /// <summary>A movement to the right.</summary>
    public static string ToTheRight(string amount) => UiLanguage.Pick($"{amount} right", $"向右 {amount}");

    /// <summary>A movement to the left.</summary>
    public static string ToTheLeft(string amount) => UiLanguage.Pick($"{amount} left", $"向左 {amount}");

    /// <summary>A movement down.</summary>
    public static string Downwards(string amount) => UiLanguage.Pick($"{amount} down", $"向下 {amount}");

    /// <summary>A movement up.</summary>
    public static string Upwards(string amount) => UiLanguage.Pick($"{amount} up", $"向上 {amount}");

    /// <summary>A mouse button.</summary>
    public static string LeftButton => UiLanguage.Pick("left", "左键");

    /// <summary>A mouse button.</summary>
    public static string RightButton => UiLanguage.Pick("right", "右键");

    /// <summary>A mouse button.</summary>
    public static string MiddleButton => UiLanguage.Pick("middle", "中键");

    /// <summary>A mouse's side button.</summary>
    public static string ExtraButton(int number) => UiLanguage.Pick(
        string.Create(CultureInfo.InvariantCulture, $"extra {number}"),
        string.Create(CultureInfo.InvariantCulture, $"侧键 {number}"));

    /// <summary>A mouse button without a name.</summary>
    public static string OtherButton(uint number) => UiLanguage.Pick(
        string.Create(CultureInfo.InvariantCulture, $"button {number}"),
        string.Create(CultureInfo.InvariantCulture, $"按键 {number}"));

    /// <summary>Where a finger is.</summary>
    public static string FingerPlace(double across, double down) => UiLanguage.Pick(
        string.Create(CultureInfo.InvariantCulture, $"{across}% across and {down}% down"),
        string.Create(CultureInfo.InvariantCulture, $"横向 {across}%、纵向 {down}%"));

    /// <summary>No finger touches.</summary>
    public static string NoFingers => UiLanguage.Pick("Fingers: none.", "手指：无。");

    /// <summary>The fingers that touch.</summary>
    public static string Fingers(int count, string places) => UiLanguage.Pick(
        string.Create(CultureInfo.InvariantCulture, $"Fingers: {count}. {places}."),
        string.Create(CultureInfo.InvariantCulture, $"手指：{count} 根。{places}。"));

    /// <summary>A controller without a name.</summary>
    public static string ControllerNumber(int number) => UiLanguage.Pick(
        string.Create(CultureInfo.InvariantCulture, $"Controller {number}"),
        string.Create(CultureInfo.InvariantCulture, $"手柄 {number}"));

    /// <summary>A controller with its name.</summary>
    public static string ControllerNamed(int number, string name) => UiLanguage.Pick(
        string.Create(CultureInfo.InvariantCulture, $"Controller {number}: {name}"),
        string.Create(CultureInfo.InvariantCulture, $"手柄 {number}：{name}"));

    /// <summary>A controller's state in words.</summary>
    public static string PadState(string buttons, string leftX, string leftY, string rightX, string rightY, string leftTrigger, string rightTrigger) => UiLanguage.Pick(
        $"Buttons: {buttons}. Left stick: {leftX}, {leftY}. Right stick: {rightX}, {rightY}. Triggers: {leftTrigger}, {rightTrigger}.",
        $"按钮：{buttons}。左摇杆：{leftX}，{leftY}。右摇杆：{rightX}，{rightY}。扳机：{leftTrigger}，{rightTrigger}。");

    /// <summary>The control "Left stick" of the on-screen pad.</summary>
    public static string PadLeftStick => UiLanguage.Pick("Left stick", "左摇杆");

    /// <summary>The control "Directional pad" of the on-screen pad.</summary>
    public static string PadDirectionalPad => UiLanguage.Pick("Directional pad", "方向键");

    /// <summary>The control "Right stick" of the on-screen pad.</summary>
    public static string PadRightStick => UiLanguage.Pick("Right stick", "右摇杆");

    /// <summary>The control "A button" of the on-screen pad.</summary>
    public static string PadButtonA => UiLanguage.Pick("A button", "A 键");

    /// <summary>The control "B button" of the on-screen pad.</summary>
    public static string PadButtonB => UiLanguage.Pick("B button", "B 键");

    /// <summary>The control "X button" of the on-screen pad.</summary>
    public static string PadButtonX => UiLanguage.Pick("X button", "X 键");

    /// <summary>The control "Y button" of the on-screen pad.</summary>
    public static string PadButtonY => UiLanguage.Pick("Y button", "Y 键");

    /// <summary>The control "Left trigger" of the on-screen pad.</summary>
    public static string PadLeftTrigger => UiLanguage.Pick("Left trigger", "左扳机");

    /// <summary>The control "Left bumper" of the on-screen pad.</summary>
    public static string PadLeftBumper => UiLanguage.Pick("Left bumper", "左肩键");

    /// <summary>The control "Right bumper" of the on-screen pad.</summary>
    public static string PadRightBumper => UiLanguage.Pick("Right bumper", "右肩键");

    /// <summary>The control "Right trigger" of the on-screen pad.</summary>
    public static string PadRightTrigger => UiLanguage.Pick("Right trigger", "右扳机");

    /// <summary>The control "Controller View button" of the on-screen pad.</summary>
    public static string PadViewButton => UiLanguage.Pick("Controller View button", "手柄的 View 键");

    /// <summary>The control "Controller Menu button" of the on-screen pad.</summary>
    public static string PadMenuButton => UiLanguage.Pick("Controller Menu button", "手柄的 Menu 键");

    /// <summary>The control "Left stick button" of the on-screen pad.</summary>
    public static string PadLeftStickButton => UiLanguage.Pick("Left stick button", "按下左摇杆");

    /// <summary>The control "Right stick button" of the on-screen pad.</summary>
    public static string PadRightStickButton => UiLanguage.Pick("Right stick button", "按下右摇杆");
}
