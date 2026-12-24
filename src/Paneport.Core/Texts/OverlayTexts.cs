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
    public static string Quit => UiLanguage.Pick("Quit game", "结束游戏");

    /// <summary>The button that shows the HUD.</summary>
    public static string ShowHud => UiLanguage.Pick("Show the performance HUD", "显示性能信息");

    /// <summary>The button that hides the HUD.</summary>
    public static string HideHud => UiLanguage.Pick("Hide the performance HUD", "隐藏性能信息");

    /// <summary>The button that shows the on-screen gamepad.</summary>
    public static string ShowGamepad => UiLanguage.Pick("Show the on-screen gamepad", "显示屏幕按键");

    /// <summary>The button that hides the on-screen gamepad.</summary>
    public static string HideGamepad => UiLanguage.Pick("Hide the on-screen gamepad", "隐藏屏幕按键");

    /// <summary>The button that opens the phone's keyboard.</summary>
    public static string ShowKeyboard => UiLanguage.Pick("Show the keyboard", "打开键盘");

    /// <summary>The button that closes the phone's keyboard.</summary>
    public static string HideKeyboard => UiLanguage.Pick("Hide the keyboard", "收起键盘");

    /// <summary>The button that starts a measurement.</summary>
    public static string StartMeasurement => UiLanguage.Pick("Start the 10-minute measurement", "开始 10 分钟测量");

    /// <summary>The button that stops a measurement.</summary>
    public static string StopMeasurement(string elapsed, string span) => UiLanguage.Pick(
        $"Stop the measurement ({elapsed} of {span})",
        $"停止测量（{elapsed} / {span}）");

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
