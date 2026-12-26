// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using Paneport.Core.Jit;

namespace Paneport.Core.Texts;

/// <summary>The texts of the JIT setup page, the preparation before a game.</summary>
public static class JitTexts
{
    /// <summary>The page's heading.</summary>
    public static string Header => UiLanguage.Pick("JIT setup", "开始前的准备");

    /// <summary>What the page is for.</summary>
    public static string Introduction => UiLanguage.Pick(
        "Paneport needs JIT to run Windows programs. iOS runs newly written code only from memory that a debugger has prepared, so Paneport asks StikDebug, a separate app, to attach for a moment. You do this once each time Paneport starts.",
        "运行 Windows 程序要靠 JIT。iOS 只让新生成的代码在调试器准备好的内存里运行，所以 Paneport 要请另一个应用 StikDebug 来连接一下。每次启动 Paneport 后做一次就行。");

    /// <summary>The first step.</summary>
    public static string StepInstall => UiLanguage.Pick(
        "1. Install StikDebug and finish its own setup once: import the pairing file and install LocalDevVPN.",
        "1. 安装 StikDebug，并做完它自己的一次性设置：导入配对文件，安装 LocalDevVPN。");

    /// <summary>The second step.</summary>
    public static string StepVpn => UiLanguage.Pick("2. Turn LocalDevVPN on.", "2. 打开 LocalDevVPN。");

    /// <summary>The third step.</summary>
    public static string StepEnable => UiLanguage.Pick(
        "3. Tap Enable JIT below. iOS opens StikDebug.",
        "3. 点下面的“启用 JIT”。iOS 会打开 StikDebug。");

    /// <summary>The fourth step.</summary>
    public static string StepReturn => UiLanguage.Pick(
        "4. Wait until Paneport is back, or switch back to it yourself.",
        "4. 等手机切回 Paneport，也可以自己切回来。");

    /// <summary>The fifth step.</summary>
    public static string StepReady => UiLanguage.Pick(
        "5. The state below must reach ready.",
        "5. 等下面的状态变成“就绪（ready）”。");

    /// <summary>The heading over the steps.</summary>
    public static string StepsHeading => UiLanguage.Pick("Steps", "步骤");

    /// <summary>The button that asks StikDebug to attach.</summary>
    public static string EnableJit => UiLanguage.Pick("Enable JIT", "启用 JIT");

    /// <summary>The heading over the state.</summary>
    public static string StateHeading => UiLanguage.Pick("State", "状态");

    /// <summary>The heading over the details.</summary>
    public static string Details => UiLanguage.Pick("Details", "详细信息");

    /// <summary>The heading over the timeline.</summary>
    public static string Timeline => UiLanguage.Pick("Timeline, oldest first", "时间记录（从早到晚）");

    /// <summary>The state when it cannot be read.</summary>
    public static string Unreadable => UiLanguage.Pick("Unknown (cannot be read)", "未知（读不到）");

    /// <summary>The state not_debugged.</summary>
    public static string NotEnabled(string name) => UiLanguage.Pick($"Not enabled ({name})", $"还没启用（{name}）");

    /// <summary>The state debugger_attached.</summary>
    public static string Attached(string name) => UiLanguage.Pick(
        $"StikDebug is attached ({name})",
        $"StikDebug 已连上（{name}）");

    /// <summary>The state requesting.</summary>
    public static string Requesting(string name) => UiLanguage.Pick(
        $"Getting memory ({name})",
        $"正在申请内存（{name}）");

    /// <summary>The state waiting_detach.</summary>
    public static string WaitingDetach(string name) => UiLanguage.Pick(
        $"Waiting for StikDebug to let go ({name})",
        $"正在等 StikDebug 断开（{name}）");

    /// <summary>The state verifying.</summary>
    public static string Verifying(string name) => UiLanguage.Pick(
        $"Checking the memory ({name})",
        $"正在检查内存（{name}）");

    /// <summary>The state ready.</summary>
    public static string Ready(string name) => UiLanguage.Pick($"Ready ({name})", $"就绪（{name}）");

    /// <summary>The state failed.</summary>
    public static string Failed(string name) => UiLanguage.Pick($"Failed ({name})", $"没做成（{name}）");

    /// <summary>What an unreadable state means.</summary>
    public static string CannotRead => UiLanguage.Pick(
        "Paneport cannot read the JIT state. The desktop head has no JIT, and a device host older than interface 1.3 cannot report it.",
        "Paneport 读不到 JIT 状态。桌面版没有 JIT，接口版本低于 1.3 的设备组件也报告不了这个状态。");

    /// <summary>What the state not_debugged means.</summary>
    public static string MessageNotEnabled => UiLanguage.Pick(
        "JIT is not enabled. Follow the steps above, then tap Enable JIT.",
        "JIT 还没启用。按上面的步骤做，然后点“启用 JIT”。");

    /// <summary>What the state debugger_attached means.</summary>
    public static string MessageAttached => UiLanguage.Pick(
        "StikDebug is attached. Paneport is about to ask for memory that can run code.",
        "StikDebug 已连上。Paneport 马上申请可以运行代码的内存。");

    /// <summary>What the state requesting means.</summary>
    public static string MessageRequesting => UiLanguage.Pick(
        "Paneport is asking for memory that can run code. This takes a few seconds.",
        "Paneport 正在申请可以运行代码的内存，要几秒钟。");

    /// <summary>What the state waiting_detach means.</summary>
    public static string MessageWaitingDetach => UiLanguage.Pick(
        "The memory is mapped. Waiting for StikDebug to let go of Paneport.",
        "内存映射好了，正在等 StikDebug 和 Paneport 断开。");

    /// <summary>What the state verifying means.</summary>
    public static string MessageVerifying => UiLanguage.Pick(
        "Checking that the memory runs code. This takes a moment.",
        "正在检查这块内存能不能运行代码，稍等一下。");

    /// <summary>What the state ready means.</summary>
    public static string MessageReady => UiLanguage.Pick(
        "JIT is ready until Paneport is closed.",
        "JIT 已就绪，关掉 Paneport 之前一直有效。");

    /// <summary>What the state failed means.</summary>
    public static string MessageFailed => UiLanguage.Pick("JIT could not be set up.", "JIT 没能设置好。");

    /// <summary>A state that Paneport does not know.</summary>
    public static string MessageUnknown => UiLanguage.Pick(
        "Paneport does not know this JIT state.",
        "Paneport 不认识这个 JIT 状态。");

    /// <summary>iOS allows too little memory.</summary>
    public static string MemoryLimit => UiLanguage.Pick(
        "iOS gives Paneport too little memory for the JIT pool, which needs at least 256 MiB and at most one eighth of the memory limit.",
        "iOS 给 Paneport 的内存太少，放不下 JIT 内存池。内存池至少要 256 MiB，并且最多占内存上限的八分之一。");

    /// <summary>The memory did not arrive in time.</summary>
    public static string PoolTimeout => UiLanguage.Pick(
        "StikDebug did not hand over all the memory within 60 seconds.",
        "StikDebug 在 60 秒内没有把内存全部交过来。");

    /// <summary>StikDebug stayed attached.</summary>
    public static string DetachTimeout => UiLanguage.Pick(
        "StikDebug did not let go of Paneport within 30 seconds.",
        "StikDebug 过了 30 秒还没有和 Paneport 断开。");

    /// <summary>The memory cannot be used.</summary>
    public static string RegionRefused => UiLanguage.Pick(
        "StikDebug handed over memory that Paneport cannot use.",
        "StikDebug 交过来的内存 Paneport 用不了。");

    /// <summary>The memory could not be mapped.</summary>
    public static string Mapping => UiLanguage.Pick(
        "Paneport could not map the memory that StikDebug handed over.",
        "Paneport 没能映射 StikDebug 交过来的内存。");

    /// <summary>StikDebug left too early.</summary>
    public static string DebuggerLost => UiLanguage.Pick(
        "StikDebug left before it had handed over the memory.",
        "内存还没交完，StikDebug 就断开了。");

    /// <summary>The memory did not run code.</summary>
    public static string Verification => UiLanguage.Pick(
        "The memory did not run code when Paneport tested it.",
        "Paneport 测试时，这块内存没能运行代码。");

    /// <summary>iOS refused a call.</summary>
    public static string SystemFailure => UiLanguage.Pick(
        "iOS refused a call that JIT setup needs.",
        "iOS 拒绝了设置 JIT 要用到的一个调用。");

    /// <summary>A failure without a reason.</summary>
    public static string NoReason => UiLanguage.Pick(
        "JIT setup failed, and the host gave no reason.",
        "JIT 没能设置好，内部组件也没有说原因。");

    /// <summary>What to do after a failure.</summary>
    public static string FailureAdvice => UiLanguage.Pick(
        "Close Paneport in the app switcher, open it again and tap Enable JIT again. If that does not help, close LocalDevVPN, StikDebug and Paneport, wait a moment, then turn LocalDevVPN on, open Paneport and tap Enable JIT.",
        "在应用切换器里关掉 Paneport，再打开，重新点“启用 JIT”。还不行的话，把 LocalDevVPN、StikDebug 和 Paneport 都关掉，等一会儿，先打开 LocalDevVPN，再打开 Paneport，然后点“启用 JIT”。");

    /// <summary>An iOS build on which JIT was not verified.</summary>
    public static string BuildNotVerified(string version, string build) => UiLanguage.Pick(
        $"JIT has not been verified on iOS {version} (build {build}). You can go on, but it may not work.",
        $"JIT 还没有在 iOS {version}（{build}）上验证过。可以继续，但不一定能用。");

    /// <summary>Another debugger is attached.</summary>
    public static string ForeignDebugger => UiLanguage.Pick(
        "A debugger other than StikDebug is attached, such as Xcode's. Paneport sends it nothing. Detach it, then tap Enable JIT.",
        "现在连着的是另一个调试器（比如 Xcode），不是 StikDebug。Paneport 不会给它发任何东西。先断开它，再点“启用 JIT”。");

    /// <summary>StikDebug did not open.</summary>
    public static string OpenFailed => UiLanguage.Pick(
        "iOS did not open StikDebug. Check that StikDebug is installed, then tap Enable JIT again.",
        "iOS 没有打开 StikDebug。看看 StikDebug 装好没有，再点“启用 JIT”。");

    /// <summary>A detail that is true.</summary>
    public static string Yes => UiLanguage.Pick("Yes", "是");

    /// <summary>A detail that is false.</summary>
    public static string No => UiLanguage.Pick("No", "否");

    /// <summary>A duration.</summary>
    public static string Milliseconds(ulong value) => UiLanguage.Pick(
        string.Create(CultureInfo.InvariantCulture, $"{value:N0} ms"),
        string.Create(CultureInfo.InvariantCulture, $"{value:N0} 毫秒"));

    /// <summary>How many regions of memory arrived.</summary>
    public static string RegionsProgress(uint mapped, uint planned) => UiLanguage.Pick(
        string.Create(CultureInfo.InvariantCulture, $"{mapped} of {planned} regions"),
        string.Create(CultureInfo.InvariantCulture, $"{planned} 个内存区域里的 {mapped} 个"));

    /// <summary>A detail's label.</summary>
    public static string IosVersion => UiLanguage.Pick("iOS version", "iOS 版本");

    /// <summary>A detail's label.</summary>
    public static string IosBuild => UiLanguage.Pick("iOS build", "iOS 构建版本");

    /// <summary>A detail's label.</summary>
    public static string ModelIdentifier => UiLanguage.Pick("Model identifier", "机型代号");

    /// <summary>A detail's label.</summary>
    public static string JitStateLabel => UiLanguage.Pick("JIT state", "JIT 状态");

    /// <summary>A detail that cannot be read.</summary>
    public static string CannotBeRead => UiLanguage.Pick("Cannot be read", "读不到");

    /// <summary>A detail's label.</summary>
    public static string DebuggedSinceLaunch => UiLanguage.Pick("Debugged since launch", "启动后连过调试器");

    /// <summary>A detail's label.</summary>
    public static string AttachedNow => UiLanguage.Pick("Debugger attached now", "现在连着调试器");

    /// <summary>A detail's label.</summary>
    public static string PoolAsked => UiLanguage.Pick("Pool asked", "申请的内存池");

    /// <summary>A detail's label.</summary>
    public static string PoolGranted => UiLanguage.Pick("Pool granted", "拿到的内存池");

    /// <summary>A detail's label.</summary>
    public static string Regions => UiLanguage.Pick("Regions", "内存区域");

    /// <summary>The regions that are mapped.</summary>
    public static string RegionsMapped(uint mapped, uint planned) => UiLanguage.Pick(
        string.Create(CultureInfo.InvariantCulture, $"{mapped} of {planned} mapped"),
        string.Create(CultureInfo.InvariantCulture, $"{planned} 个里映射了 {mapped} 个"));

    /// <summary>A detail's label.</summary>
    public static string AuthorizationTime => UiLanguage.Pick("Authorization time", "授权用时");

    /// <summary>A time that has not been measured.</summary>
    public static string NotYet => UiLanguage.Pick("Not yet", "还没有");

    /// <summary>A detail's label.</summary>
    public static string TimeInState => UiLanguage.Pick("Time in the current state", "当前状态持续时间");

    /// <summary>A detail's label.</summary>
    public static string TimeInAttached => UiLanguage.Pick("Time in debugger_attached", "debugger_attached 阶段用时");

    /// <summary>A detail's label.</summary>
    public static string TimeInRequesting => UiLanguage.Pick("Time in requesting", "requesting 阶段用时");

    /// <summary>A detail's label.</summary>
    public static string TimeInWaitingDetach => UiLanguage.Pick("Time in waiting_detach", "waiting_detach 阶段用时");

    /// <summary>A detail's label.</summary>
    public static string TimeInVerifying => UiLanguage.Pick("Time in verifying", "verifying 阶段用时");

    // The name that the contract gives a state, the same in every language (C-0005 section 9).
    internal static string Name(JitState state) => state switch
    {
        JitState.NotDebugged => "not_debugged",
        JitState.DebuggerAttached => "debugger_attached",
        JitState.Requesting => "requesting",
        JitState.WaitingDetach => "waiting_detach",
        JitState.Verifying => "verifying",
        JitState.Ready => "ready",
        JitState.Failed => "failed",
        _ => "unknown",
    };

    // The state in words, with its contract name.
    internal static string State(JitStatus? status) => status is not { } read
        ? Unreadable
        : read.State switch
        {
            JitState.NotDebugged => NotEnabled(Name(read.State)),
            JitState.DebuggerAttached => Attached(Name(read.State)),
            JitState.Requesting => Requesting(Name(read.State)),
            JitState.WaitingDetach => WaitingDetach(Name(read.State)),
            JitState.Verifying => Verifying(Name(read.State)),
            JitState.Ready => Ready(Name(read.State)),
            JitState.Failed => Failed(Name(read.State)),
            _ => Unreadable,
        };

    // What the state means for the player.
    internal static string Message(JitStatus? status) => status is not { } read
        ? CannotRead
        : read.State switch
        {
            JitState.NotDebugged => MessageNotEnabled,
            JitState.DebuggerAttached => MessageAttached,
            JitState.Requesting => MessageRequesting,
            JitState.WaitingDetach => MessageWaitingDetach,
            JitState.Verifying => MessageVerifying,
            JitState.Ready => MessageReady,
            JitState.Failed => MessageFailed,
            _ => MessageUnknown,
        };

    internal static string FailureReason(JitFailure failure) => failure switch
    {
        JitFailure.MemoryLimit => MemoryLimit,
        JitFailure.PoolTimeout => PoolTimeout,
        JitFailure.DetachTimeout => DetachTimeout,
        JitFailure.RegionRefused => RegionRefused,
        JitFailure.Mapping => Mapping,
        JitFailure.DebuggerLost => DebuggerLost,
        JitFailure.Verification => Verification,
        JitFailure.SystemFailure => SystemFailure,
        _ => NoReason,
    };
}
