// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Compat;
using Paneport.Core.Library;
using Paneport.Core.Sessions;

namespace Paneport.Core.Launch;

/// <summary>
/// Turns a Direct launch decision for a Steam title into the configuration of M6.5's session
/// (docs/design/steam-classification.md section 9). It reads the file system and never creates,
/// writes, moves or deletes anything: no <c>steam_appid.txt</c> and no Steam variable (C-0007
/// section 5; C-0008 section 5).
/// </summary>
public static class DirectLaunchRequest
{
    /// <summary>
    /// Makes the configuration of a Steam title that may start directly, or says why it cannot.
    /// </summary>
    /// <param name="decision">The launch decision; only a Direct one can start.</param>
    /// <param name="title">The title as the compatibility database merges it.</param>
    /// <param name="install">The title's installation.</param>
    /// <param name="locale">The locale of the app's settings.</param>
    /// <param name="shaderCacheRoot">The folder that holds every title's shader cache.</param>
    /// <param name="refreshRate">
    /// The highest refresh rate of the screen, in Hz, or 0 when it is not known
    /// (<see cref="GameSessionConfig.Create"/>).
    /// </param>
    /// <param name="pixels">The size of the game screen in the screen's own pixels, for <see cref="GameSessionConfig.Create"/>.</param>
    /// <returns>The configuration, or the reason, for the user, why there is none.</returns>
    /// <exception cref="ArgumentException">
    /// The title is not a Steam title, or the installation belongs to another app ID.
    /// </exception>
    public static (GameSessionConfig? Config, string? Problem) Create(
        SteamLaunchDecision decision,
        CompatTitle title,
        SteamInstall install,
        string locale,
        string shaderCacheRoot,
        double refreshRate,
        ScreenPixels pixels)
    {
        ArgumentNullException.ThrowIfNull(decision);
        ArgumentNullException.ThrowIfNull(title);
        ArgumentNullException.ThrowIfNull(install);

        var id = title.Effective.Id;
        if (id.Source != TitleSource.Steam || id.SteamAppId != install.AppId)
        {
            throw new ArgumentException("The installation does not belong to this Steam title.", nameof(install));
        }

        if (!decision.CanLaunch)
        {
            return (null, LaunchTexts.NotDirect);
        }

        if (!Directory.Exists(install.InstallFolder))
        {
            return (null, LaunchTexts.FolderMissing);
        }

        if (title.Effective.Executable is not { Path: { } program })
        {
            return (null, LaunchTexts.NoProgram);
        }

        if (!File.Exists(Path.Combine(install.InstallFolder, program)))
        {
            return (null, LaunchTexts.ProgramMissing);
        }

        if (title.Device.Entry?.Executable is { } device && !MayStart(device, title.Bundled.Entry?.Executable, program))
        {
            return (null, LaunchTexts.ArgumentsNotReviewed);
        }

        var (config, problem) = GameSessionConfig.Create(
            title.Effective, install.InstallFolder, locale, shaderCacheRoot, refreshRate, pixels);
        if (config is null)
        {
            return (null, problem);
        }

        if (config.Environment.Any(pair => IsSteamVariable(pair.Key)))
        {
            return (null, LaunchTexts.SteamVariable);
        }

        // A Steam title's build is its Steam build ID, as a report names it (C-0008 section 4), not the
        // hash of a program.
        return (config with
        {
            GameBuild = install.BuildId?.ToString(System.Globalization.CultureInfo.InvariantCulture),
        }, null);
    }

    /// <summary>
    /// Gets whether a name is a Steam variable: one that starts with <c>Steam</c> in any letter case,
    /// such as <c>SteamAppId</c> or <c>SteamGameId</c>. The environment allow-list of C-0008
    /// section 5 holds none, and the session never sets one.
    /// </summary>
    /// <param name="name">The name of an environment variable.</param>
    /// <returns>True when the name is a Steam variable.</returns>
    public static bool IsSteamVariable(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return name.StartsWith("steam", StringComparison.OrdinalIgnoreCase);
    }

    // The reviewed program starts only as it was reviewed. One that the user chose is a path alone: no
    // arguments, and it starts in its own folder. Where that is the reviewed one, the merge has put the
    // reviewed arguments and folder in its place.
    private static bool MayStart(ExecutableSpec device, ExecutableSpec? reviewed, string program) =>
        device is { Arguments: null, WorkingDirectory: null }
        || (reviewed is not null && string.Equals(device.Path, reviewed.Path, StringComparison.Ordinal)
            ? (device.Arguments ?? []).SequenceEqual(reviewed.Arguments ?? [], StringComparer.Ordinal)
                && GameSessionConfig.StartFolderOf(program, device.WorkingDirectory)
                    == GameSessionConfig.StartFolderOf(program, reviewed.WorkingDirectory)
            : device is { Arguments.Count: 0, WorkingDirectory: null });
}
