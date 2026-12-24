// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Texts;

/// <summary>The texts of the About section, of the license pages and of the request to open Paneport again.</summary>
public static class AboutTexts
{
    /// <summary>The heading of the About section.</summary>
    public static string Heading => UiLanguage.Pick("About", "关于");

    /// <summary>The app's version.</summary>
    public static string Version(string version) => UiLanguage.Pick($"Version {version}", $"版本 {version}");

    /// <summary>The button that opens Paneport's own license.</summary>
    public static string PaneportLicense => UiLanguage.Pick("Paneport license", "Paneport 的许可");

    /// <summary>The button that opens the source link.</summary>
    public static string OpenSource => UiLanguage.Pick("Open the source", "打开源代码页面");

    /// <summary>Paneport's own license.</summary>
    public static string License => UiLanguage.Pick(
        "Paneport's own code is under the MIT license. Each component that it contains keeps its own license.",
        "Paneport 自己的代码使用 MIT 许可。它包含的每个组件各用自己的许可。");

    /// <summary>The heading over the LGPL note.</summary>
    public static string LgplHeading => UiLanguage.Pick("LGPL components", "LGPL 组件");

    /// <summary>The LGPL note.</summary>
    public static string Lgpl => UiLanguage.Pick(
        "Paneport contains components under the GNU Lesser General Public License (LGPL), among them Wine, DXMT and SteamKit2. Their license texts are under Open-source licenses. You may change them and build the app with your changes.",
        "Paneport 包含使用 GNU 宽通用公共许可证（LGPL）的组件，其中有 Wine、DXMT 和 SteamKit2。它们的许可全文在“开源许可”里。你可以修改这些组件，再用改过的版本构建应用。");

    /// <summary>Where a release's source is.</summary>
    public static string ReleaseSource => UiLanguage.Pick(
        "Their source, with the source of this version of Paneport, is on this release's page:",
        "它们的源代码和这个版本 Paneport 的源代码，都在这个版本的发布页面：");

    /// <summary>Where a development build's source is.</summary>
    public static string RunSource(string commit) => UiLanguage.Pick(
        $"This is a development build. The source archives of SteamKit2 and LLVM are among the artifacts of the CI run that built it, at the link below. The source of Wine, DXMT and Paneport is in the repository{commit}, with the forks as its submodules.",
        $"这是开发版本。SteamKit2 和 LLVM 的源代码压缩包在构建它的那次 CI 运行的产物里，见下面的链接。Wine、DXMT 和 Paneport 的源代码在代码仓库里{commit}，各个分支仓库是它的子模块。");

    /// <summary>A build without offered source.</summary>
    public static string NoSource(string commit) => UiLanguage.Pick(
        $"The source of the components named above is not offered with this build. Paneport's own source{commit} is here:",
        $"这个版本不附带上面这些组件的源代码。Paneport 自己的源代码{commit}在这里：");

    /// <summary>Names the commit inside a sentence about the source.</summary>
    public static string AtCommit(string commit) => UiLanguage.Pick($"at commit {commit}", $"（提交 {commit}）");

    /// <summary>The link could not be opened.</summary>
    public static string LinkNotOpened => UiLanguage.Pick(
        "The link could not be opened. It is shown above.",
        "链接打不开。链接地址就写在上面。");

    /// <summary>Over the request to close the app.</summary>
    public static string RelaunchHeading => UiLanguage.Pick("To play again", "想再玩一次");

    /// <summary>The button that closes Paneport.</summary>
    public static string CloseApp => UiLanguage.Pick("Close Paneport", "关闭 Paneport");

    /// <summary>Why Paneport must be opened again.</summary>
    public static string Relaunch => UiLanguage.Pick(
        "Close Paneport and open it again. It needs this after every game, also when nothing went wrong. The last session can then be exported from the Library.",
        "关掉 Paneport 再打开。每次玩完都要这样，没出问题也一样。重新打开后，可以在书架里导出上次运行。");
}
