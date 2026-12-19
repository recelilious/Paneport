// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Runtime.InteropServices;

namespace Paneport.Core.Diagnostics;

/// <summary>
/// The .NET runtime that the app runs on, as Diagnostics and the gate summaries name it: the
/// runtime and its version, such as <c>CoreCLR 11.0.1</c>.
/// </summary>
/// <remarks>
/// The text is for display only. Microsoft's guidance for .NET for iOS on CoreCLR is to check for
/// a feature and not for the runtime, because <c>FrameworkDescription</c> reports ".NET" where
/// Mono reported "Mono"; nothing in the app branches on this text.
/// </remarks>
public static class RuntimeDescription
{
    private const string MonoPrefix = "Mono";

    /// <summary>Gets the running runtime and its version.</summary>
    /// <value>Such as <c>CoreCLR 11.0.1</c>.</value>
    public static string Current => From(RuntimeInformation.FrameworkDescription, Environment.Version);

    /// <summary>Names a runtime from the description that it gives of itself.</summary>
    /// <param name="frameworkDescription">The runtime's own description, such as <c>.NET 11.0.1</c>.</param>
    /// <param name="version">The runtime's version.</param>
    /// <returns><c>Mono</c> and the version when the description starts with "Mono", <c>CoreCLR</c> and the version otherwise.</returns>
    public static string From(string frameworkDescription, Version version)
    {
        ArgumentNullException.ThrowIfNull(frameworkDescription);
        ArgumentNullException.ThrowIfNull(version);

        var name = frameworkDescription.StartsWith(MonoPrefix, StringComparison.Ordinal) ? "Mono" : "CoreCLR";
        return $"{name} {version}";
    }

    /// <summary>
    /// Names how .NET for iOS on CoreCLR compiles an app of the given configuration, as the SDK
    /// documents it: it does not measure the build.
    /// </summary>
    /// <param name="configuration">The build configuration that the build recorded, or <see langword="null"/> when it recorded none.</param>
    /// <returns><c>Composite ReadyToRun</c> for <c>Release</c> (compared without regard to case), <c>Partial ReadyToRun</c> for any other value and for none.</returns>
    public static string CompilationFor(string? configuration) =>
        string.Equals(configuration, "Release", StringComparison.OrdinalIgnoreCase)
            ? "Composite ReadyToRun"
            : "Partial ReadyToRun";
}
