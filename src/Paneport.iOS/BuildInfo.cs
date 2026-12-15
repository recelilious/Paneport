// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Runtime.CompilerServices;
using Foundation;
using Paneport.Core.About;
using Paneport.Core.Diagnostics;

namespace Paneport.IOS;

// The build stamp of Diagnostics (ios-app-head.md section 6): the values that AppHead.props
// records in the runtime's configuration, the versions of the bundle's Info.plist, and the
// compilation mode as the runtime reports it.
internal static class BuildInfo
{
    public static BuildStamp Read()
    {
        var version = ReadVersion();
        var interpreter = string.Equals(Value("Paneport.Interpreter"), "true", StringComparison.OrdinalIgnoreCase) ? "On" : "Off";

        // Under full ahead-of-time compilation the runtime can run no code that it did not compile
        // in advance; the interpreter would make it able to.
        var compilation = RuntimeFeature.IsDynamicCodeSupported
            ? "Ahead-of-time, with the interpreter for dynamic code"
            : "Full ahead-of-time";
        return new BuildStamp(
            Commit: Value("Paneport.Commit"),
            Version: $"{version.Text}, {Value("Paneport.Flavor")}",
            Configuration: Value("Paneport.Configuration"),
            Runtime: "Mono",
            CompilationMode: compilation,
            Interpreter: interpreter,
            HostImport: $"Framework, the {Value("Paneport.HostPreset")} build");
    }

    // The version of the About section (S9.0.2), which Diagnostics shows too: the bundle's versions,
    // the commit, and the tag of the release that made the build, which only the release workflow
    // records.
    public static AppVersion ReadVersion()
    {
        var bundle = NSBundle.MainBundle;
        var tag = AppContext.GetData("Paneport.ReleaseTag") as string;
        return new AppVersion(
            bundle.ObjectForInfoDictionary("CFBundleShortVersionString")?.ToString() ?? "unknown",
            bundle.ObjectForInfoDictionary("CFBundleVersion")?.ToString() ?? "unknown",
            AppContext.GetData("Paneport.Commit") as string,
            string.IsNullOrEmpty(tag) ? null : tag);
    }

    private static string Value(string name) => AppContext.GetData(name) as string ?? "Not recorded";
}
