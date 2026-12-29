// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;

namespace Paneport.Core.Texts;

/// <summary>The texts of the Settings page, with the names of the choices that it offers.</summary>
public static class SettingsTexts
{
    /// <summary>The page's heading.</summary>
    public static string Header => UiLanguage.Pick("Settings", "设置");

    /// <summary>The heading over the locale.</summary>
    public static string LocaleHeading => UiLanguage.Pick("Program language", "程序语言");

    /// <summary>What the locale is for.</summary>
    public static string LocaleExplained => UiLanguage.Pick(
        "The language and region that Windows programs see in a game session.",
        "Windows 程序看到的语言和地区。");

    /// <summary>The locale zh-CN.</summary>
    public static string ChineseChina => UiLanguage.Pick("Chinese (Simplified, China)", "中文（简体，中国）");

    /// <summary>The locale zh-TW.</summary>
    public static string ChineseTaiwan => UiLanguage.Pick("Chinese (Traditional, Taiwan)", "中文（繁体，台湾）");

    /// <summary>The locale en-GB.</summary>
    public static string EnglishUnitedKingdom => UiLanguage.Pick("English (United Kingdom)", "英语（英国）");

    /// <summary>The locale en-US.</summary>
    public static string EnglishUnitedStates => UiLanguage.Pick("English (United States)", "英语（美国）");

    /// <summary>The locale fr-FR.</summary>
    public static string FrenchFrance => UiLanguage.Pick("French (France)", "法语（法国）");

    /// <summary>The locale de-DE.</summary>
    public static string GermanGermany => UiLanguage.Pick("German (Germany)", "德语（德国）");

    /// <summary>The locale it-IT.</summary>
    public static string ItalianItaly => UiLanguage.Pick("Italian (Italy)", "意大利语（意大利）");

    /// <summary>The locale ja-JP.</summary>
    public static string JapaneseJapan => UiLanguage.Pick("Japanese (Japan)", "日语（日本）");

    /// <summary>The locale ko-KR.</summary>
    public static string KoreanKorea => UiLanguage.Pick("Korean (Korea)", "韩语（韩国）");

    /// <summary>The locale pl-PL.</summary>
    public static string PolishPoland => UiLanguage.Pick("Polish (Poland)", "波兰语（波兰）");

    /// <summary>The locale pt-BR.</summary>
    public static string PortugueseBrazil => UiLanguage.Pick("Portuguese (Brazil)", "葡萄牙语（巴西）");

    /// <summary>The locale ru-RU.</summary>
    public static string RussianRussia => UiLanguage.Pick("Russian (Russia)", "俄语（俄罗斯）");

    /// <summary>The locale es-ES.</summary>
    public static string SpanishSpain => UiLanguage.Pick("Spanish (Spain)", "西班牙语（西班牙）");

    /// <summary>A setting that was not saved.</summary>
    public static string SaveFailed => UiLanguage.Pick("The settings could not be saved.", "设置没能保存。");

    /// <summary>The heading of whether the on-screen controls show.</summary>
    public static string ControlsHeading => UiLanguage.Pick("On-screen controls", "屏幕按键");

    /// <summary>The on-screen controls show.</summary>
    public static string ControlsShown => UiLanguage.Pick("Shown", "显示");

    /// <summary>What a connected controller does to them.</summary>
    public static string ControlsShownExplained => UiLanguage.Pick(
        "Away while a controller is connected", "接上手柄会自动收起来");

    /// <summary>The on-screen controls do not show.</summary>
    public static string ControlsHidden => UiLanguage.Pick("Hidden", "不显示");

    /// <summary>What is left to play with.</summary>
    public static string ControlsHiddenExplained => UiLanguage.Pick(
        "Play with touches, a controller or a keyboard", "用触摸、手柄或者键盘玩");

    /// <summary>The heading over the touch modes.</summary>
    public static string TouchHeading => UiLanguage.Pick("Touches on the game", "手指点画面");

    /// <summary>What the touch mode is for.</summary>
    public static string TouchExplained => UiLanguage.Pick(
        "What a finger on the game does where no on-screen control is. It acts as the mouse.",
        "手指点在游戏画面上、又不在屏幕按键上时，当鼠标用。");

    /// <summary>The touch mode that moves the pointer to the finger.</summary>
    public static string TouchDirect => UiLanguage.Pick("Direct", "点哪到哪");

    /// <summary>What the direct mode does.</summary>
    public static string TouchDirectExplained => UiLanguage.Pick(
        "The pointer jumps to the finger",
        "鼠标直接跳到手指点的地方");

    /// <summary>The touch mode of a trackpad.</summary>
    public static string TouchTrackpad => UiLanguage.Pick("Trackpad", "触控板");

    /// <summary>What the trackpad mode does.</summary>
    public static string TouchTrackpadExplained => UiLanguage.Pick("The finger moves the pointer", "滑动手指来移动鼠标");

    /// <summary>The touch mode that ignores touches.</summary>
    public static string TouchOff => UiLanguage.Pick("Off", "关");

    /// <summary>What the off mode does.</summary>
    public static string TouchOffExplained => UiLanguage.Pick("Touches on the game do nothing", "点游戏画面没有反应");

    /// <summary>What a way of the touches that is a mouse means beside the on-screen gamepad.</summary>
    public static string TouchBesideGamepad => UiLanguage.Pick(
        "While the on-screen gamepad shows, touches are no mouse until you allow that in the game's menu.",
        "屏幕上有手柄时，点画面默认不触发鼠标，可以在游戏的菜单里改。");

    /// <summary>The heading over the input check.</summary>
    public static string InputHeading => UiLanguage.Pick("Controllers, keyboard and mouse", "手柄、键盘和鼠标");

    /// <summary>What the input check is for.</summary>
    public static string InputExplained => UiLanguage.Pick(
        "See what a game gets from them, without starting one.",
        "不用开游戏，就能看到游戏会收到什么。");

    /// <summary>The heading over the Steam account.</summary>
    public static string SteamHeading => UiLanguage.Pick("Steam account", "Steam 账号");

    /// <summary>The user is signed in to Steam.</summary>
    public static string SignedIn => UiLanguage.Pick("Signed in", "已登录");

    /// <summary>The user is not signed in to Steam.</summary>
    public static string SignedOut => UiLanguage.Pick("Signed out", "未登录");

    /// <summary>The button that asks to sign out.</summary>
    public static string SignOutOfSteam => UiLanguage.Pick("Sign out of Steam", "退出 Steam 登录");

    /// <summary>What signing out does, asked before it.</summary>
    public static string SignOutQuestion => UiLanguage.Pick(
        "Downloads stop. Installed games stay. You need to sign in again to install or update games.",
        "下载会停下，装好的游戏还在。以后要安装或更新游戏，得重新登录。");

    /// <summary>The button that signs out.</summary>
    public static string SignOut => UiLanguage.Pick("Sign out", "退出登录");

    /// <summary>The button that keeps the sign-in.</summary>
    public static string StaySignedIn => UiLanguage.Pick("Stay signed in", "保持登录");

    /// <summary>A sign-out that did not work.</summary>
    public static string SignOutFailed => UiLanguage.Pick(
        "Signing out did not work. Try again.",
        "没能退出登录。再试一次。");

    /// <summary>The heading over the JIT state.</summary>
    public static string JitHeading => UiLanguage.Pick("JIT", "开始前的准备");

    /// <summary>The button that opens the JIT setup page.</summary>
    public static string OpenJitSetup => UiLanguage.Pick("JIT setup", "打开准备页面");

    /// <summary>The heading over the heat presets.</summary>
    public static string HeatHeading => UiLanguage.Pick("Frame rate when hot", "发热时的帧率");

    /// <summary>What the heat preset is for, on the Settings page.</summary>
    public static string HeatExplained => UiLanguage.Pick(
        "How high the frame rate may go as the phone gets warm. A game with a limit of its own keeps that limit.",
        "手机变热时，帧率最多到多少。单独设了帧率上限的游戏，按它自己的上限来。");

    /// <summary>The preset that saves power.</summary>
    public static string HeatSaving => UiLanguage.Pick("Power saving", "节能");

    /// <summary>The numbers of Power saving.</summary>
    public static string HeatSavingExplained => UiLanguage.Pick(
        "60 fps when cool, 30 when hot",
        "不热时 60 帧，发烫时 30 帧");

    /// <summary>The balanced preset.</summary>
    public static string HeatBalanced => UiLanguage.Pick("Balanced", "均衡");

    /// <summary>The numbers of Balanced.</summary>
    public static string HeatBalancedExplained => UiLanguage.Pick(
        "80 fps when cool, 40 when hot",
        "不热时 80 帧，发烫时 40 帧");

    /// <summary>The preset for performance.</summary>
    public static string HeatPerformance => UiLanguage.Pick("Performance", "性能");

    /// <summary>The numbers of Performance.</summary>
    public static string HeatPerformanceExplained => UiLanguage.Pick(
        "120 fps when cool, 60 when hot",
        "不热时 120 帧，发烫时 60 帧");

    /// <summary>The preset of the user's own numbers.</summary>
    public static string HeatCustom => UiLanguage.Pick("Custom", "自定义");

    /// <summary>What Custom is.</summary>
    public static string HeatCustomExplained => UiLanguage.Pick("Your own two numbers", "两个数字自己定");

    /// <summary>The heading over the Steam account on the native page.</summary>
    public static string Account => UiLanguage.Pick("Account", "账号");

    /// <summary>The name of the frame rate of Custom while the phone is cool.</summary>
    public static string CoolRate => UiLanguage.Pick("When cool", "不热时");

    /// <summary>The name of the frame rate of Custom while the phone is hot.</summary>
    public static string HotRate => UiLanguage.Pick("When hot", "发烫时");

    /// <summary>A frame rate with its unit.</summary>
    public static string Rate(int rate) => UiLanguage.Pick(
        string.Create(CultureInfo.InvariantCulture, $"{rate} fps"),
        string.Create(CultureInfo.InvariantCulture, $"{rate} 帧"));

    /// <summary>The row that opens the input check.</summary>
    public static string CheckInput => UiLanguage.Pick("Check controller and touch", "检查手柄和触摸");

    /// <summary>The heading of the question before the sign-out.</summary>
    public static string SignOutHeading => UiLanguage.Pick("Sign out of Steam?", "退出 Steam 登录？");

    /// <summary>The name of the row that shows the version.</summary>
    public static string Version => UiLanguage.Pick("Version", "版本");

    /// <summary>The frame rate of Custom while the phone is cool.</summary>
    public static string WhenCool(int rate) => UiLanguage.Pick(
        string.Create(CultureInfo.InvariantCulture, $"When cool: {rate} fps"),
        string.Create(CultureInfo.InvariantCulture, $"不热时：{rate} 帧"));

    /// <summary>The frame rate of Custom while the phone is hot.</summary>
    public static string WhenHot(int rate) => UiLanguage.Pick(
        string.Create(CultureInfo.InvariantCulture, $"When hot: {rate} fps"),
        string.Create(CultureInfo.InvariantCulture, $"发烫时：{rate} 帧"));
}
