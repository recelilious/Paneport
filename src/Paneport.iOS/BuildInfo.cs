// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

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
        var configuration = Value("Paneport.Configuration");

        // CoreCLR on iOS always has the interpreter on, for the code that ReadyToRun did not
        // precompile; no setting turns it off. Per the SDK's documentation, a Release build compiles
        // everything composite ReadyToRun and a Debug build only part of it; the SDK chooses from
        // the configuration, so this reports that choice and does not measure the build.
        var compilation = string.Equals(configuration, "Release", StringComparison.OrdinalIgnoreCase)
            ? "Composite ReadyToRun"
            : "Partial ReadyToRun";
        return new BuildStamp(
            Commit: Value("Paneport.Commit"),
            Version: $"{version.Text}, {Value("Paneport.Flavor")}",
            Configuration: configuration,
            Runtime: RuntimeDescription.Current,
            CompilationMode: compilation,
            Interpreter: "On, for code that is not precompiled",
            HostImport: $"Framework, the {Value("Paneport.HostPreset")} build");
    }

    // The version of the About section (S9.0.2), which Diagnostics shows too: the bundle's versions,
    // the commit, the tag of the release that made the build, which only the release workflow
    // records, and the page of the CI run that built it, whose artifacts hold the archives of
    // SteamKit2 and LLVM, which only the ios job records. AppVersion
    // checks the tag and the page before it links to them.
    public static AppVersion ReadVersion()
    {
        var bundle = NSBundle.MainBundle;
        return new AppVersion(
            bundle.ObjectForInfoDictionary("CFBundleShortVersionString")?.ToString() ?? "unknown",
            bundle.ObjectForInfoDictionary("CFBundleVersion")?.ToString() ?? string.Empty,
            AppContext.GetData("Paneport.Commit") as string,
            AppContext.GetData("Paneport.ReleaseTag") as string,
            AppContext.GetData("Paneport.RunUrl") as string);
    }

    private static string Value(string name) => AppContext.GetData(name) as string ?? "Not recorded";
}
