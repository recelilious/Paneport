// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;

namespace Paneport.Core.Texts;

/// <summary>The texts of the page of one game's graphics settings.</summary>
public static class GraphicsTexts
{
    /// <summary>What the page is for.</summary>
    public static string Introduction => UiLanguage.Pick(
        "Lower settings make a game faster and keep the phone cooler. A change counts from the next start of the game.",
        "调低一些，游戏更流畅，手机也没那么热。改动从下次启动游戏开始生效。");

    /// <summary>The heading over the resolutions.</summary>
    public static string Resolution => UiLanguage.Pick("Resolution", "分辨率");

    /// <summary>The screen's whole resolution.</summary>
    public static string FullResolution => UiLanguage.Pick("Full resolution", "完整分辨率");

    /// <summary>A part of the screen's resolution.</summary>
    public static string PartOfResolution(double percent) => UiLanguage.Pick(
        string.Create(CultureInfo.InvariantCulture, $"{percent}% of the resolution"),
        string.Create(CultureInfo.InvariantCulture, $"{percent}% 分辨率"));

    /// <summary>The heading of the upscaling, and the name of its switch.</summary>
    public static string Upscaling => UiLanguage.Pick("Upscaling", "放大画面");

    /// <summary>What the upscaling does.</summary>
    public static string UpscalingExplained => UiLanguage.Pick(
        "Sharpens a game that runs below the screen's resolution. It has no effect on a game that draws at the screen's own resolution.",
        "游戏的分辨率比屏幕低时，让画面更清楚。跟屏幕一样时没有作用。");

    /// <summary>The heading over the frame rate limits.</summary>
    public static string FrameRateLimit => UiLanguage.Pick("Frame rate limit", "帧率上限");

    /// <summary>No frame rate limit.</summary>
    public static string NoLimit => UiLanguage.Pick("No limit", "不限");

    /// <summary>A frame rate limit.</summary>
    public static string FrameRate(int rate) => UiLanguage.Pick(
        string.Create(CultureInfo.InvariantCulture, $"{rate} frames per second"),
        string.Create(CultureInfo.InvariantCulture, $"{rate} 帧"));

    /// <summary>A limit that does not divide the screen's refresh rate.</summary>
    public static string FrameRateNotUsed(int rate) => UiLanguage.Pick(
        string.Create(CultureInfo.InvariantCulture, $"{rate} frames per second (does not fit this screen, not used)"),
        string.Create(CultureInfo.InvariantCulture, $"{rate} 帧（和屏幕刷新率对不上，不起作用）"));

    /// <summary>What the heat preset is for, for one game.</summary>
    public static string HeatExplained => UiLanguage.Pick(
        "Which frame rate cap applies in each thermal state of the phone while this game runs. With a frame rate limit above, the game keeps that limit.",
        "玩这个游戏时，手机变热后帧率最多到多少。上面设了帧率上限的话，就按那个上限来。");

    /// <summary>The choice that follows the app's preset.</summary>
    public static string UseAppSetting => UiLanguage.Pick("Use the app's setting", "跟随默认");

    /// <summary>Which preset that is.</summary>
    public static string UseAppSettingExplained => UiLanguage.Pick(
        "The preset chosen in Settings",
        "用“设置”里选的那一档");

    /// <summary>The heading over the shapes of the picture.</summary>
    public static string AspectRatioHeading => UiLanguage.Pick("Aspect ratio", "画面比例");

    /// <summary>When another shape than the screen's helps.</summary>
    public static string AspectRatioExplained => UiLanguage.Pick(
        "For a game that looks stretched sideways. The game gets a screen of this shape, with black beside it.",
        "适合画面被横向拉宽的游戏。游戏会得到这个比例的屏幕，两侧留黑边。");

    /// <summary>The shape of the screen.</summary>
    public static string FillScreen => UiLanguage.Pick("Fill the screen", "铺满屏幕");

    /// <summary>What a shape that is not the screen's leaves beside the picture.</summary>
    public static string BlackBeside => UiLanguage.Pick("Black beside the picture", "两侧留黑边");

    /// <summary>The button that takes the player's changes back.</summary>
    public static string Reset => UiLanguage.Pick("Use the recommended settings", "改回推荐设定");

    /// <summary>A change that was not saved.</summary>
    public static string SaveFailed => UiLanguage.Pick("The change could not be saved.", "改动没能保存。");

    /// <summary>A record that cannot be read, so that nothing can be changed.</summary>
    public static string RecordUnreadable => UiLanguage.Pick(
        "The settings of this game cannot be changed, because its record on this device cannot be read.",
        "这个游戏的设定改不了，因为它在这台设备上的记录读不出来。");
}
