// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Compat;
using Paneport.Core.Library;
using Paneport.Core.Prefixes;
using Paneport.Core.Settings;

namespace Paneport.Core.Sessions;

/// <summary>
/// What a game's session and process start with, taken from the title's effective settings and the
/// app's settings (C-0005 section 2; docs/design/session-flow.md section 4).
/// </summary>
/// <param name="Id">The title.</param>
/// <param name="Architecture">The architecture of its program.</param>
/// <param name="PrefixName">The prefix's folder name below the prefixes folder.</param>
/// <param name="Environment">The session's environment, in the order of the names.</param>
/// <param name="ShaderCacheFolder">The title's shader cache folder.</param>
/// <param name="ProgramFolder">The install folder, which the process sees as <c>D:</c>.</param>
/// <param name="Program">The program, relative to the install folder.</param>
/// <param name="Arguments">The program's arguments.</param>
/// <param name="JitPoolMiB">The size to ask the JIT pool for, when JIT is not ready yet.</param>
/// <param name="MemoryEstimateMiB">The expected memory of the game, for the launch check.</param>
/// <param name="BlockedExecutables">
/// The programs that the session should refuse to start. The host takes none yet (M8.1).
/// </param>
/// <param name="Graphics">
/// The graphics settings of the entry. Only the frame rate cap and scaling that a later stage passes
/// on (M6.6).
/// </param>
/// <param name="TouchLayout">
/// The name of the on-screen gamepad's layout, <c>standard</c> unless the entry names another. The
/// overlay of the game screen finds the layout by it (docs/design/input.md section 10).
/// </param>
public sealed record GameSessionConfig(
    TitleId Id,
    TitleArchitecture Architecture,
    string PrefixName,
    IReadOnlyList<KeyValuePair<string, string>> Environment,
    string ShaderCacheFolder,
    string ProgramFolder,
    string Program,
    IReadOnlyList<string> Arguments,
    uint? JitPoolMiB,
    int? MemoryEstimateMiB,
    IReadOnlyList<string> BlockedExecutables,
    GameGraphics Graphics,
    string TouchLayout)
{
    /// <summary>Wine's load order for every name of XInput: Wine's own, wherever the DLL lies.</summary>
    private const string BuiltinXInput = "xinput1_1,xinput1_2,xinput1_3,xinput1_4,xinput9_1_0=b";

    /// <summary>
    /// Gets the build of the title's files, which a session record names: the SHA-256 of a local
    /// title's program, the Steam build ID of a Steam title, or null.
    /// </summary>
    public string? GameBuild { get; init; }

    /// <summary>
    /// Makes the configuration of a title that may start, or says why it cannot. The launch path is
    /// checked by the caller.
    /// </summary>
    /// <param name="settings">The title's effective settings.</param>
    /// <param name="installFolder">The full path of the title's files.</param>
    /// <param name="locale">The locale of the app's settings.</param>
    /// <param name="shaderCacheRoot">The folder that holds every title's shader cache.</param>
    /// <returns>The configuration, or the reason, for the user, why there is none.</returns>
    public static (GameSessionConfig? Config, string? Problem) Create(
        EffectiveTitleSettings settings, string installFolder, string locale, string shaderCacheRoot)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentException.ThrowIfNullOrWhiteSpace(installFolder);
        ArgumentException.ThrowIfNullOrWhiteSpace(locale);
        ArgumentException.ThrowIfNullOrWhiteSpace(shaderCacheRoot);

        if (settings.Executable is not { Path: { } program } executable)
        {
            return (null, "No program is chosen for this game.");
        }

        if (settings.Architecture is not { } architecture)
        {
            return (null, "The program's architecture is not one that Paneport runs.");
        }

        if (architecture != TitleArchitecture.X64)
        {
            return (null, "This is a 32-bit program, which Paneport does not run yet.");
        }

        // The fork starts a process in the program's folder (single-process-wine.md section 5), and
        // the host takes no other working directory yet. A missing one means that folder, and so does
        // one that names it: "." for a program in the install folder, "bin" for bin/game.exe
        // (steam-classification.md section 10).
        if (!IsProgramFolder(executable.WorkingDirectory, program))
        {
            return (null, "This game's settings ask to start it in another folder than the one that holds its program. "
                + "Paneport can start a program only in its own folder, so the setting must be left out or name that folder.");
        }

        var environment = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var (name, value) in settings.Environment)
        {
            environment[name] = value;
        }

        // Wine reads the locale of the Unix environment; the tag de-DE is written de_DE.UTF-8 there.
        var unixLocale = UnixLocaleOf(locale);
        environment["LANG"] = unixLocale;
        environment["LC_ALL"] = unixLocale;

        // A game can bring Microsoft's XInput in its own folder, which Wine would load first and which
        // looks for a driver that does not exist here. Only Wine's own reads the host's gamepads.
        environment["WINEDLLOVERRIDES"] = BuiltinXInput;

        var cache = Path.Combine(shaderCacheRoot, settings.Id.ToString());
        return (new GameSessionConfig(
            settings.Id,
            architecture,
            settings.Prefix == PrefixMode.Isolated ? settings.Id.ToString() : PrefixNames.Shared,
            [.. environment],
            cache,
            installFolder,
            program,
            executable.Arguments ?? [],
            settings.JitPoolMiB is { } pool ? (uint)pool : null,
            settings.MemoryEstimateMiB,
            settings.BlockedExecutables,
            new GameGraphics(settings.RenderScale, settings.MetalFx, settings.FrameRateCap),
            settings.TouchLayout), null);
    }

    // Whether a working directory of an entry is the folder of the program, both relative to the
    // install folder. Missing means the program's folder; "" means ".", the install folder itself; a
    // trailing "/" does not count.
    private static bool IsProgramFolder(string? workingDirectory, string program)
    {
        if (workingDirectory is null)
        {
            return true;
        }

        var wanted = workingDirectory.TrimEnd('/');
        if (wanted.Length == 0)
        {
            wanted = ".";
        }

        var slash = program.LastIndexOf('/');
        var folder = slash < 0 ? "." : program[..slash];
        return string.Equals(wanted, folder, StringComparison.Ordinal);
    }

    /// <summary>Writes a locale tag of the settings as a Unix locale name.</summary>
    /// <param name="locale">A tag such as <c>de-DE</c>.</param>
    /// <returns>A name such as <c>de_DE.UTF-8</c>; an unknown tag gives <c>en_US.UTF-8</c>.</returns>
    public static string UnixLocaleOf(string locale)
    {
        var known = LocaleOption.Find(locale)?.Tag ?? AppSettings.Default.Locale;
        return known.Replace('-', '_') + ".UTF-8";
    }
}

/// <summary>The graphics settings of a title that the session carries.</summary>
/// <param name="RenderScale">The render scale, greater than 0 and at most 1.</param>
/// <param name="MetalFx">The MetalFX mode.</param>
/// <param name="FrameRateCap">The frame rate cap, or null for none.</param>
public sealed record GameGraphics(double RenderScale, MetalFxMode MetalFx, int? FrameRateCap);
