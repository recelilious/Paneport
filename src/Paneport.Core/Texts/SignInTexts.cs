// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Texts;

/// <summary>The texts of the sign-in page and why a sign-in did not work.</summary>
public static class SignInTexts
{
    /// <summary>The page's heading.</summary>
    public static string Header => UiLanguage.Pick("Sign in to Steam", "登录 Steam");

    /// <summary>What a download that the player asked for does after the sign-in, with what is left of it.</summary>
    public static string ThenDownloads(string name, string size) => UiLanguage.Pick(
        $"Once you are signed in, Paneport downloads {name} ({size}).",
        $"登录后会接着下载 {name}（{size}）。");

    /// <summary>What an update that the player asked for does after the sign-in, with what is left of it.</summary>
    public static string ThenUpdates(string name, string size) => UiLanguage.Pick(
        $"Once you are signed in, Paneport updates {name} ({size}).",
        $"登录后会接着更新 {name}（{size}）。");

    /// <summary>The same for a download that is in the queue already, before its size is known.</summary>
    public static string ThenDownloads(string name) => UiLanguage.Pick(
        $"Once you are signed in, Paneport downloads {name}.",
        $"登录后会接着下载 {name}。");

    /// <summary>The same for an update that is in the queue already, before its size is known.</summary>
    public static string ThenUpdates(string name) => UiLanguage.Pick(
        $"Once you are signed in, Paneport updates {name}.",
        $"登录后会接着更新 {name}。");

    /// <summary>Why the page is there, for a download whose size is not known.</summary>
    public static string ToDownload(string name) => UiLanguage.Pick(
        $"Sign in first, then you can download {name}.",
        $"先登录，再下载 {name}。");

    /// <summary>Why the page is there, for an update whose size is not known.</summary>
    public static string ToUpdate(string name) => UiLanguage.Pick(
        $"Sign in first, then you can update {name}.",
        $"先登录，再更新 {name}。");

    /// <summary>Said under the password.</summary>
    public static string PasswordNote => UiLanguage.Pick(
        "Your password goes only to Steam. Paneport does not keep it.",
        "密码只会发给 Steam，Paneport 不保存它。");

    /// <summary>Said while Steam waits for an approval.</summary>
    public static string ApprovalNote => UiLanguage.Pick(
        "Open the Steam app on this phone and approve the sign-in there. Paneport goes on by itself.",
        "打开这台手机上的 Steam 应用，在里面批准登录。之后 Paneport 会自动继续。");

    /// <summary>Said above the QR code.</summary>
    public static string QrNote => UiLanguage.Pick(
        "Open the Steam app on another device and scan this code with it. Use this only when you have a second device. The Steam app on this phone cannot scan it.",
        "在另一台设备上打开 Steam 应用，扫这个码。只有手边有第二台设备时才用得上，这台手机上的 Steam 应用没法扫它。");

    /// <summary>The box of the account name.</summary>
    public static string AccountName => UiLanguage.Pick("Account name", "账户名称");

    /// <summary>The box of the password.</summary>
    public static string Password => UiLanguage.Pick("Password", "密码");

    /// <summary>The box of the code.</summary>
    public static string Code => UiLanguage.Pick("Code", "验证码");

    /// <summary>The button that signs in.</summary>
    public static string SignIn => UiLanguage.Pick("Sign in", "登录");

    /// <summary>The button that turns to the QR code.</summary>
    public static string UseQrCode => UiLanguage.Pick("Use a QR code instead", "改用二维码");

    /// <summary>The heading while Steam waits for an approval.</summary>
    public static string ApproveInApp => UiLanguage.Pick(
        "Approve the sign-in in the Steam app",
        "在 Steam 应用里批准登录");

    /// <summary>The button that turns to the code.</summary>
    public static string EnterCodeInstead => UiLanguage.Pick("Enter a code instead", "改用验证码");

    /// <summary>The heading over the code box.</summary>
    public static string EnterCode => UiLanguage.Pick("Enter your Steam Guard code", "输入 Steam 令牌验证码");

    /// <summary>The button that sends the code.</summary>
    public static string SendCode => UiLanguage.Pick("Send the code", "提交验证码");

    /// <summary>The heading over the QR code.</summary>
    public static string ScanWithAnotherDevice => UiLanguage.Pick("Scan with another device", "用另一台设备扫码");

    /// <summary>A sign-in without name or password.</summary>
    public static string EnterNameAndPassword => UiLanguage.Pick(
        "Enter your account name and your password.",
        "输入账户名称和密码。");

    /// <summary>While connecting.</summary>
    public static string Connecting => UiLanguage.Pick("Connecting to Steam", "正在连接 Steam");

    /// <summary>While Steam is asked.</summary>
    public static string Asking => UiLanguage.Pick("Asking Steam to sign you in", "正在向 Steam 提交登录");

    /// <summary>While the logon runs.</summary>
    public static string SigningYouIn => UiLanguage.Pick("Signing you in", "正在登录");

    /// <summary>Where a code by e-mail comes from.</summary>
    public static string EmailCode => UiLanguage.Pick(
        "Enter the code that Steam sent to the e-mail address of your account. If the code is wrong, you can enter it again.",
        "输入 Steam 发到你邮箱的验证码。输错了可以重新输入。");

    /// <summary>Where the authenticator's code comes from.</summary>
    public static string AuthenticatorCode => UiLanguage.Pick(
        "Enter the code from the Steam Guard authenticator in the Steam app. If the code is wrong, you can enter it again.",
        "输入 Steam 应用里 Steam 令牌显示的验证码。输错了可以重新输入。");

    /// <summary>The code was wrong.</summary>
    public static string CodeNotAccepted => UiLanguage.Pick(
        "Steam did not accept that code. Enter it again.",
        "Steam 没有接受这个验证码。再输入一次。");

    /// <summary>A sign-in that failed without a reason.</summary>
    public static string NotSignedInCheckPassword => UiLanguage.Pick(
        "Steam did not sign you in. Check the account name and the password, then try again.",
        "没登录上。检查账户名称和密码，再试一次。");

    /// <summary>Said before the reason of a failed sign-in.</summary>
    public static string NotSignedIn => UiLanguage.Pick("Steam did not sign you in.", "没登录上。");

    /// <summary>Name or password is wrong.</summary>
    public static string WrongPassword => UiLanguage.Pick(
        "The account name or the password is wrong.",
        "账户名称或密码不对。");

    /// <summary>Steam limits the attempts.</summary>
    public static string TooManyAttempts => UiLanguage.Pick(
        "Steam refused the sign-in after too many attempts. Wait a while, then try again.",
        "尝试次数太多，Steam 拒绝了登录。过一会儿再试。");

    /// <summary>The attempt ran out of time.</summary>
    public static string Expired => UiLanguage.Pick(
        "The sign-in took too long and expired. Start it again.",
        "登录花的时间太长，已经过期。重新开始。");

    /// <summary>Steam refused the code.</summary>
    public static string CodeRefused => UiLanguage.Pick("Steam refused the code.", "Steam 拒绝了这个验证码。");

    /// <summary>The connection ended.</summary>
    public static string ConnectionEnded => UiLanguage.Pick(
        "The connection to Steam ended during the sign-in. Start it again.",
        "登录途中和 Steam 的连接断了。重新开始。");

    /// <summary>Steam gave up.</summary>
    public static string CouldNotComplete => UiLanguage.Pick(
        "Steam could not complete the sign-in. Start it again.",
        "Steam 没能完成这次登录。重新开始。");

    /// <summary>Any other refusal, with Steam's name for it.</summary>
    public static string Refused(string result) => UiLanguage.Pick(
        $"Steam refused the sign-in: {result}.",
        $"Steam 拒绝了登录：{result}。");

    /// <summary>A sign-in that ended with a fault.</summary>
    public static string FailedWithType(string type) => UiLanguage.Pick(
        $"The sign-in failed ({type}).",
        $"登录出了问题（{type}）。");

    /// <summary>The logon found no Steam.</summary>
    public static string LogOnUnreachable => UiLanguage.Pick(
        "Paneport could not reach Steam to log on.",
        "Paneport 连不上 Steam，没能登录。");

    /// <summary>The logon was cancelled.</summary>
    public static string LogOnCancelled => UiLanguage.Pick("The logon was cancelled.", "登录已取消。");

    /// <summary>Steam refused the logon.</summary>
    public static string LogOnRefused(string result) => UiLanguage.Pick(
        $"Steam refused the logon: {result}.",
        $"Steam 拒绝了登录：{result}。");

    /// <summary>Sign-in is off while a test runs.</summary>
    public static string HeldBack => UiLanguage.Pick(
        "Steam sign-in is off while a test runs. Try again when the test has ended.",
        "测试运行时不能登录 Steam。测试结束后再试。");

    /// <summary>This build has no sign-in.</summary>
    public static string NotAvailable => UiLanguage.Pick(
        "Steam sign-in is not available in this build.",
        "这个版本不能登录 Steam。");
}
