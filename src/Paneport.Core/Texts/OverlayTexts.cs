// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using Paneport.Core.Hosting;

namespace Paneport.Core.Texts;

/// <summary>The texts of the overlay over a running game: the menu, the performance HUD and the notices.</summary>
public static class OverlayTexts
{
    /// <summary>The button that opens the menu.</summary>
    public static string Menu => UiLanguage.Pick("Menu", "菜单");

    /// <summary>The button that goes back to the game.</summary>
    public static string Resume => UiLanguage.Pick("Resume", "回到游戏");

    /// <summary>The button that ends the game.</summary>
    public static string End => UiLanguage.Pick("End", "结束");

    /// <summary>What the menu asks before the game ends.</summary>
    public static string EndQuestion => UiLanguage.Pick("End the game?", "结束游戏？");

    /// <summary>What the end of the game brings.</summary>
    public static string EndExplained => UiLanguage.Pick("Progress that you have not saved is lost.", "没有存的进度会丢。");

    /// <summary>The row of the keyboard.</summary>
    public static string Keyboard => UiLanguage.Pick("Keyboard", "键盘");

    /// <summary>The button that opens the app's keyboard.</summary>
    public static string OpenKeyboard => UiLanguage.Pick("Open keyboard", "打开键盘");

    /// <summary>The button on the keyboard that closes it.</summary>
    public static string HideTheKeys => UiLanguage.Pick("Hide", "收起");

    /// <summary>The button that turns to the second page of the keys.</summary>
    public static string NumberPadAndCombinations => UiLanguage.Pick("Number pad and combinations", "小键盘和组合键");

    /// <summary>The button that turns back to the first page.</summary>
    public static string MainKeys => UiLanguage.Pick("Main keyboard", "主键盘");

    /// <summary>The button that moves the keyboard to the top of the screen.</summary>
    public static string MoveUp => UiLanguage.Pick("Move up", "放上面");

    /// <summary>The button that moves it to the bottom.</summary>
    public static string MoveDown => UiLanguage.Pick("Move down", "放下面");

    /// <summary>The button that closes the app's keyboard.</summary>
    public static string CloseKeyboard => UiLanguage.Pick("Hide keyboard", "收起键盘");

    /// <summary>The button that opens the panel of the on-screen controls' size and opacity.</summary>
    public static string AdjustControls => UiLanguage.Pick("Adjust controls", "调整按键");

    /// <summary>The panel's row of the opacity of all controls.</summary>
    public static string Opacity => UiLanguage.Pick("Opacity", "不透明度");

    /// <summary>The switch that keeps touches on the picture from being the mouse.</summary>
    public static string DisableTouchMouse => UiLanguage.Pick("Disable the touch mouse", "禁用触摸鼠标");

    /// <summary>The developer mode's switch that brings the old on-screen controls back for a comparison.</summary>
    public static string OldControls => UiLanguage.Pick("Old on-screen controls", "旧的屏幕按键");

    /// <summary>The notice of the first touch on the picture that did nothing.</summary>
    public static string TouchMouseIsOff => UiLanguage.Pick(
        "Touching the picture is not the mouse now. To use it, turn off “Disable the touch mouse” in the menu.",
        "点画面不会触发鼠标。要用的话，在菜单里关掉“禁用触摸鼠标”。");

    /// <summary>The notice where a button of a controller asks for the other kind of preset.</summary>
    public static string ControllerKeepsItsKind => UiLanguage.Pick(
        "A controller always works by a preset for the gamepad. You can choose another one in the menu.",
        "接着手柄时，用的始终是“手柄按键”这一类预设。想换一份，请打开菜单。");

    /// <summary>Why the on-screen controls do not show and cannot be turned on.</summary>
    public static string ControllerConnected => UiLanguage.Pick(
        "Away while a controller is connected", "接着手柄，先收起来了");

    /// <summary>The switch of the numbers over the game.</summary>
    public static string PerformanceNumbers => UiLanguage.Pick("Performance numbers", "流畅度数字");

    /// <summary>The row of the measurement.</summary>
    public static string Measurement => UiLanguage.Pick("Measure for 10 minutes", "记录 10 分钟性能数据");

    /// <summary>The button that starts a measurement.</summary>
    public static string StartMeasurement => UiLanguage.Pick("Start", "开始");

    /// <summary>The button that stops a measurement.</summary>
    public static string StopMeasurement => UiLanguage.Pick("Stop", "停止");

    /// <summary>How far a measurement is.</summary>
    public static string MeasuredOf(string elapsed, string span) => UiLanguage.Pick(
        $"{elapsed} of {span}",
        $"已测 {elapsed}，共 {span}");

    /// <summary>A change that the title's settings did not take.</summary>
    public static string NotKept => UiLanguage.Pick(
        "The change could not be saved. It holds until the game ends.",
        "这个改动没能存下来，只在这次有效。");

    /// <summary>The notice of memory that runs out.</summary>
    public static string MemoryNearlyFull => UiLanguage.Pick(
        "Memory is nearly full. Save your game now: iOS may close Paneport.",
        "内存快用完了。现在就存档，iOS 可能会关掉 Paneport。");

    /// <summary>The notice of a very hot phone.</summary>
    public static string PhoneVeryHot => UiLanguage.Pick(
        "The phone is very hot. Take a break, or lower the game's resolution.",
        "手机非常烫。歇一会儿，或者把游戏的分辨率调低。");

    /// <summary>The notice of a limit by heat.</summary>
    public static string PhoneHot(int limit) => UiLanguage.Pick(
        string.Create(CultureInfo.InvariantCulture, $"The phone is hot. The game is limited to {limit} frames per second until it cools down."),
        string.Create(CultureInfo.InvariantCulture, $"手机发烫了。凉下来之前，游戏最多跑 {limit} 帧。"));

    /// <summary>The notice that no picture has come yet.</summary>
    public static string NoPictureYet => UiLanguage.Pick(
        "Paneport has not seen a picture from the game yet. Some games take longer to start.",
        "还没看到游戏的画面。有些游戏启动得慢一些。");

    /// <summary>The same for a game that names a graphics API that Paneport cannot show yet.</summary>
    /// <param name="graphics">The API, by the name that players know.</param>
    /// <returns>The text.</returns>
    public static string NoPictureWith(string graphics) => UiLanguage.Pick(
        $"Paneport has not seen a picture from the game yet. It may use {graphics}, which Paneport does not support yet.",
        $"还没看到游戏的画面。它可能用的是 {graphics}，Paneport 现在还不支持。");

    /// <summary>The memory in the one line of numbers.</summary>
    public static string MemoryInUse(double used, double limit) => UiLanguage.Pick(
        string.Create(CultureInfo.InvariantCulture, $"Memory {used:0.0} of {limit:0.0} GB"),
        string.Create(CultureInfo.InvariantCulture, $"内存 {used:0.0} / {limit:0.0} GB"));

    /// <summary>The phone's heat in the one line of numbers.</summary>
    public static string Heat(ThermalState state) => state switch
    {
        ThermalState.Nominal => UiLanguage.Pick("Temperature normal", "温度正常"),
        ThermalState.Fair => UiLanguage.Pick("Phone warm", "手机微热"),
        ThermalState.Serious => UiLanguage.Pick("Phone hot", "手机发烫"),
        ThermalState.Critical => UiLanguage.Pick("Phone very hot", "手机非常烫"),
        _ => UiLanguage.Pick("Temperature unknown", "温度未知"),
    };

    /// <summary>The HUD's line of the latest frame rates.</summary>
    public static string Now(string rates) => UiLanguage.Pick($"Now: {rates}", $"现在：{rates}");

    /// <summary>The HUD's line of a running measurement.</summary>
    public static string MeasuredSoFar(string time, string rates) => UiLanguage.Pick(
        $"Measured so far {time}: {rates}",
        $"已测 {time}：{rates}");

    /// <summary>The HUD's line of a measurement that ended.</summary>
    public static string MeasuredOver(string time, string rates) => UiLanguage.Pick(
        $"Measured over {time}: {rates}",
        $"共测 {time}：{rates}");

    /// <summary>The HUD's line of a frame rate limit.</summary>
    public static string Limit(int rate) => UiLanguage.Pick(
        string.Create(CultureInfo.InvariantCulture, $"Limit: {rate} fps"),
        string.Create(CultureInfo.InvariantCulture, $"上限：{rate} 帧"));

    /// <summary>A limit that is the game's own rate.</summary>
    public static string LimitOwnRate(int rate) => UiLanguage.Pick(
        string.Create(CultureInfo.InvariantCulture, $"Limit: {rate} fps, the game's own rate"),
        string.Create(CultureInfo.InvariantCulture, $"上限：{rate} 帧，游戏自己的帧率"));

    /// <summary>A limit because of heat.</summary>
    public static string LimitHot(int rate) => UiLanguage.Pick(
        string.Create(CultureInfo.InvariantCulture, $"Limit: {rate} fps, because the phone is hot"),
        string.Create(CultureInfo.InvariantCulture, $"上限：{rate} 帧，因为手机发烫"));

    /// <summary>A limit of the heat preset for a cool phone.</summary>
    public static string LimitPreset(int rate) => UiLanguage.Pick(
        string.Create(CultureInfo.InvariantCulture, $"Limit: {rate} fps, by the heat preset"),
        string.Create(CultureInfo.InvariantCulture, $"上限：{rate} 帧，来自“发热时的帧率”"));

    /// <summary>The HUD's line of the memory.</summary>
    public static string Memory(ulong used, ulong limit) => UiLanguage.Pick(
        string.Create(CultureInfo.InvariantCulture, $"Memory: {used} of {limit} MB"),
        string.Create(CultureInfo.InvariantCulture, $"内存：{used} / {limit} MB"));

    /// <summary>The memory could not be read.</summary>
    public static string MemoryNotRead => UiLanguage.Pick("Memory: not read", "内存：没读到");

    /// <summary>No frame was reported.</summary>
    public static string NoFrames => UiLanguage.Pick("no frames reported", "没有帧数据");

    /// <summary>The median frame rate and the low one.</summary>
    public static string Rates(double median, double low) => UiLanguage.Pick(
        string.Create(CultureInfo.InvariantCulture, $"{median:0.0} fps, 1% low {low:0.0}"),
        string.Create(CultureInfo.InvariantCulture, $"{median:0.0} 帧，1% 低帧 {low:0.0}"));

    /// <summary>How often a measurement was interrupted.</summary>
    public static string Interrupted(int times) => UiLanguage.Pick(
        string.Create(CultureInfo.InvariantCulture, $"Interrupted {(times == 1 ? "once" : $"{times} times")}: the time out of Paneport does not count"),
        string.Create(CultureInfo.InvariantCulture, $"中断过 {times} 次：离开 Paneport 的时间不算"));

    /// <summary>The HUD's line of Game Mode and the phone's thermal state.</summary>
    public static string GameModeAndHeat(bool gameMode, ThermalState state)
    {
        // The English writes the state as the host's contract names it.
        var (mode, chineseMode) = gameMode ? ("on", "开") : ("off", "关");
        var chineseState = state switch
        {
            ThermalState.Nominal => "正常",
            ThermalState.Fair => "微热",
            ThermalState.Serious => "发烫",
            ThermalState.Critical => "非常烫",
            _ => "未知",
        };
        return UiLanguage.Pick(
            $"Game Mode: {mode}; thermal: {state.ToString().ToLowerInvariant()}",
            $"游戏模式：{chineseMode}；温度：{chineseState}");
    }
}
