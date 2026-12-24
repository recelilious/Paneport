// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;

namespace Paneport.Core.Texts;

/// <summary>The page that shows when Paneport cannot start.</summary>
public static class StartTexts
{
    /// <summary>A start that failed without a known cause.</summary>
    public static string CannotStart => UiLanguage.Pick("Paneport cannot start.", "Paneport 启动不了。");

    /// <summary>A start that ended with a fault.</summary>
    public static string CouldNotStart(string type) => UiLanguage.Pick(
        $"Paneport could not start ({type}).",
        $"Paneport 没能启动（{type}）。");

    /// <summary>The native part could not be loaded.</summary>
    public static string HostNotLoaded => UiLanguage.Pick(
        "Paneport cannot start: the native host could not be loaded. Install the app again.",
        "Paneport 启动不了：内部组件没能加载。重新安装应用。");

    /// <summary>The native part is of another version.</summary>
    public static string HostVersionMismatch(string version, int needed) => UiLanguage.Pick(
        string.Create(CultureInfo.InvariantCulture, $"Paneport cannot start: the native host implements interface version {version}, but this build of the app needs version {needed}.x. Install a matching build."),
        string.Create(CultureInfo.InvariantCulture, $"Paneport 启动不了：内部组件的接口版本是 {version}，而这个版本的应用需要 {needed}.x。安装配套的版本。"));

    /// <summary>The native part did not start.</summary>
    public static string HostNotStarted => UiLanguage.Pick(
        "Paneport cannot start: the native host did not start.",
        "Paneport 启动不了：内部组件没有启动起来。");

    /// <summary>The native part refused the app.</summary>
    public static string HostRefusedHandlers => UiLanguage.Pick(
        "Paneport cannot start: the native host did not accept its handlers.",
        "Paneport 启动不了：内部组件没有接受应用的回调。");
}
