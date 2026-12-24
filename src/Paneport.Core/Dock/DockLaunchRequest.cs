// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using Paneport.Core.Compat;
using Paneport.Core.Hosting;
using Paneport.Core.Launch;
using Paneport.Core.Library;
using Paneport.Core.Sessions;

namespace Paneport.Core.Dock;

/// <summary>
/// Turns a Dock launch decision into the session's configuration: the title's settings with
/// <c>dockhost.exe</c> as the program (<c>docs/design/dock-host.md</c> sections 4.1 and 7.1). It only
/// reads. It sets no Steam variable and no <c>steam_appid.txt</c> (C-0007 section 5).
/// </summary>
public static class DockLaunchRequest
{
    /// <summary>The Dock host's file name.</summary>
    public const string Program = "dockhost.exe";

    /// <summary>The Windows path of Valve's client, the folder that section 1.2 of the design names.</summary>
    public const string ClientFolder = @"C:\Program Files (x86)\Steam";

    /// <summary>The Windows path of the folder that holds the title's folder, on the library drive (section 4.2).</summary>
    public const string TitlesFolder = @"L:\steamapps\common\";

    /// <summary>
    /// What the memory check adds to the title's estimate for the Dock host with Valve's library. A
    /// guess until the first device run measures it.
    /// </summary>
    public const int MemoryAllowanceMiB = 512;

    /// <summary>Makes the configuration, or says why there is none.</summary>
    /// <param name="title">The title as the compatibility database merges it.</param>
    /// <param name="install">The title's installation.</param>
    /// <param name="hostFolder">The app's folder that holds <see cref="Program"/>.</param>
    /// <param name="locale">The locale of the app's settings.</param>
    /// <param name="shaderCacheRoot">The folder that holds every title's shader cache.</param>
    /// <param name="refreshRate">The screen's highest refresh rate, or 0 (<see cref="GameSessionConfig.Create"/>).</param>
    /// <param name="pixels">The size of the game screen in the screen's own pixels, or <see cref="ScreenPixels.Unknown"/>.</param>
    /// <returns>The configuration, or the reason for the player.</returns>
    /// <exception cref="ArgumentException">The installation belongs to another title.</exception>
    public static (GameSessionConfig? Config, string? Problem) Create(
        CompatTitle title,
        SteamInstall install,
        string hostFolder,
        string locale,
        string shaderCacheRoot,
        double refreshRate,
        ScreenPixels pixels)
    {
        ArgumentNullException.ThrowIfNull(title);
        ArgumentNullException.ThrowIfNull(install);
        ArgumentException.ThrowIfNullOrWhiteSpace(hostFolder);
        var settings = title.Effective;
        if (settings.Id.Source != TitleSource.Steam || settings.Id.SteamAppId != install.AppId)
        {
            throw new ArgumentException("The installation does not belong to this Steam title.", nameof(install));
        }

        if (!Directory.Exists(install.InstallFolder))
        {
            return (null, "The game's folder is missing.");
        }

        if (!File.Exists(Path.Combine(hostFolder, Program)))
        {
            return (null, DockTexts.Fault);
        }

        // Without an estimate the check has nothing to add to, and starts the title as it does any other.
        var (config, problem) = GameSessionConfig.Create(
            settings with
            {
                Executable = new ExecutableSpec { Path = Program, Arguments = ArgumentsFor(install.AppId, settings.Drm?.Ceg) },
                Architecture = TitleArchitecture.X64,
                MemoryEstimateMiB = settings.MemoryEstimateMiB + MemoryAllowanceMiB,
            },
            hostFolder,
            locale,
            shaderCacheRoot,
            refreshRate,
            pixels);
        if (config is null)
        {
            return (null, problem);
        }

        if (config.Environment.Any(pair => DirectLaunchRequest.IsSteamVariable(pair.Key)))
        {
            return (null, "This game's settings name a Steam variable, which Paneport never sets.");
        }

        return (config with
        {
            GameBuild = install.BuildId?.ToString(CultureInfo.InvariantCulture),

            // Whatever Valve's library prints stays out of the app's log.
            CapturesOutput = false,

            // The program folder is the Dock host's. The library drive shows the title under its own name.
            InstallFolder = TitlesFolder + Path.GetFileName(Path.TrimEndingDirectorySeparator(install.InstallFolder)),
            Role = ProgramRole.DockHost,
        }, null);
    }

    /// <summary>The Dock host's arguments. None of them is secret or personal.</summary>
    /// <param name="appId">The title's app ID.</param>
    /// <param name="ceg">The title's CEG status; only <see cref="CegStatus.Yes"/> asks for a preparation (C-0007 section 5).</param>
    /// <returns>The arguments.</returns>
    public static IReadOnlyList<string> ArgumentsFor(uint appId, CegStatus? ceg)
    {
        List<string> arguments = ["--app", appId.ToString(CultureInfo.InvariantCulture), "--client", ClientFolder];
        if (ceg == CegStatus.Yes)
        {
            arguments.Add("--prepare");
        }

        return arguments;
    }
}
