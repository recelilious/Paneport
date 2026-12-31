// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using Paneport.Core.Compat;
using Paneport.Core.Controls;
using Paneport.Core.Heat;
using Paneport.Core.Hosting;
using Paneport.Core.Input;
using Paneport.Core.Launch;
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
/// <param name="Environment">
/// The session's environment, in the order of the names: the entry's variables, the translator's
/// options as the variables that FEX reads (<see cref="TranslatorOptions"/>), the frame rate cap and the
/// size to upscale to as DXMT's configuration (added after the entry's own <c>DXMT_CONFIG</c>, if
/// settings hold one), and the variables that the session sets itself.
/// </param>
/// <param name="ShaderCacheFolder">The title's shader cache folder.</param>
/// <param name="ProgramFolder">The install folder, which the process sees as <c>D:</c>.</param>
/// <param name="Program">The program, relative to the install folder.</param>
/// <param name="Arguments">The program's arguments.</param>
/// <param name="JitPoolMiB">The size to ask the JIT pool for, when JIT is not ready yet.</param>
/// <param name="MemoryEstimateMiB">The expected memory of the whole session, for the launch check.</param>
/// <param name="BlockedExecutables">
/// The programs that the session refuses to start, relative to the install folder.
/// </param>
/// <param name="HelperExecutables">
/// The programs that run beside the game and do not keep the session, relative to the install folder.
/// </param>
/// <param name="Graphics">
/// The graphics settings that the session applies: the entry's, except a frame rate cap that does not
/// divide the screen's refresh rate, or that could not be checked against it, and MetalFX on a screen
/// whose size is not known, which are dropped. The frame rate cap is in <paramref name="Environment"/> as
/// <c>DXMT_CONFIG</c>, and the host paces the presents to it too; the game screen takes the render scale
/// (<see cref="GameGraphics.HostScale"/>); MetalFX is in <paramref name="Environment"/> as the switch and
/// the size that DXMT reads.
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
    IReadOnlyList<string> HelperExecutables,
    GameGraphics Graphics,
    string TouchLayout)
{
    /// <summary>Wine's load order for every name of XInput: Wine's own, wherever the DLL lies.</summary>
    private const string BuiltinXInput = "xinput1_1,xinput1_2,xinput1_3,xinput1_4,xinput9_1_0=b";

    /// <summary>The variable that DXMT reads its options from, as lines of its configuration file apart by semicolons.</summary>
    private const string DxmtConfig = "DXMT_CONFIG";

    /// <summary>The name of DXMT's option that holds the frame rate cap, in frames per second.</summary>
    private const string DxmtCapOption = "d3d11.preferredMaxFrameRate";

    /// <summary>The variable that makes DXMT upscale the finished frames with MetalFX, when it is 1.</summary>
    private const string DxmtUpscaling = "DXMT_METALFX_SPATIAL_SWAPCHAIN";

    /// <summary>The name of the fork's option that holds the size to upscale to, as <c>2622x1206</c>.</summary>
    private const string DxmtUpscaleSizeOption = "d3d11.metalSpatialUpscaleSize";

    /// <summary>
    /// The longest path of a folder to start in, in UTF-16 units, as the host checks it: Windows holds 260
    /// for the current folder, with the drive, the final backslash and the end.
    /// </summary>
    private const int MaxWorkingFolder = 255;

    /// <summary>
    /// Gets the folder that the program starts in, relative to <see cref="ProgramFolder"/>, with <c>.</c>
    /// for that folder itself; or null for the folder that holds the program.
    /// </summary>
    public string? WorkingFolder { get; init; }

    /// <summary>
    /// Gets the title's install folder as Windows programs see it, which the paths of
    /// <see cref="BlockedExecutables"/> and <see cref="HelperExecutables"/> start from: the drive of
    /// <see cref="ProgramFolder"/>, or, on the Dock path, where that is the Dock host's folder, the title's
    /// folder on the library drive.
    /// </summary>
    public string InstallFolder { get; init; } = @"D:\";

    /// <summary>Gets what the launched program is to the session: a program of the title, or the Dock host.</summary>
    public ProgramRole Role { get; init; } = ProgramRole.Title;

    /// <summary>
    /// Gets the build of the title's files, which a session record names: the SHA-256 of a local
    /// title's program, the Steam build ID of a Steam title, or null.
    /// </summary>
    public string? GameBuild { get; init; }

    /// <summary>
    /// Gets what a finger on the picture does as the mouse when the title starts, which the game screen takes when it
    /// shows, and whose movement the session record names.
    /// </summary>
    public PresetMouse TouchMouse { get; init; } = new();

    /// <summary>Gets which controls the title starts with.</summary>
    public ControlsMode Controls { get; init; }

    /// <summary>Gets the control presets that the title uses.</summary>
    public TitleControlPresets Presets { get; init; } = TitleControlPresets.Default;

    /// <summary>Gets whether the app's keyboard stands at the top of the screen.</summary>
    public bool IsKeyboardAtTheTop { get; init; }

    /// <summary>Gets how strongly the app's keyboard is drawn, in percent.</summary>
    public int KeyboardOpacity { get; init; } = AppSettings.Default.KeyboardOpacity;

    /// <summary>Gets whether the player has already been told where the switch of the touch mouse is.</summary>
    public bool IsTouchMouseExplained { get; init; }

    /// <summary>
    /// Gets whether the developer mode is on, which adds the measurement to the menu in the game and the details
    /// to its numbers.
    /// </summary>
    public bool IsDeveloperModeOn { get; init; }

    /// <summary>
    /// Gets the heat preset of the session, which sets which frame rate cap applies in each thermal state
    /// (docs/design/memory.md section 4).
    /// </summary>
    public HeatPreset HeatPreset { get; init; } = HeatPreset.Balanced;

    /// <summary>Gets the two points of the preset Custom.</summary>
    public HeatPoints CustomHeatPoints { get; init; } = HeatPoints.Default;

    /// <summary>
    /// Gets the frame rate that an earlier session recognised the game to hold by itself, or 0 for none;
    /// 0 for a title with a limit of its own.
    /// </summary>
    public int OwnRate { get; init; }

    /// <summary>Gets what the scan of a Steam title's install folder cost, for the session record, or null.</summary>
    public SteamScanCost? ScanCost { get; init; }

    /// <summary>
    /// Gets the times of a Steam title's download, for the session record, or null when none ended in this
    /// run of the app.
    /// </summary>
    public DownloadTimes? LastDownload { get; init; }

    /// <summary>
    /// Gets whether the host captures what the program prints and logs it. A Dock session does not, because
    /// Valve's library runs in the program that it launches (docs/design/dock-host.md section 4.1).
    /// </summary>
    public bool CapturesOutput { get; init; } = true;

    /// <summary>
    /// Makes the configuration of a title that may start, or says why it cannot. The launch path is
    /// checked by the caller.
    /// </summary>
    /// <param name="settings">The title's effective settings.</param>
    /// <param name="installFolder">
    /// The full path of the title's files. It is read only for an entry that starts its program in another
    /// folder than the program's own.
    /// </param>
    /// <param name="locale">The locale of the app's settings.</param>
    /// <param name="shaderCacheRoot">The folder that holds every title's shader cache.</param>
    /// <param name="refreshRate">
    /// The highest refresh rate of the screen that the game shows on, in Hz, or 0 when it is not known. It has
    /// no default, so that a caller cannot leave it out and drop every cap without saying so. A frame rate
    /// cap that does not divide it is not applied, and none can be checked without it. A cap at it or above it
    /// holds nothing back and counts as none.
    /// </param>
    /// <param name="pixels">
    /// The size of the game screen in the screen's own pixels, or <see cref="ScreenPixels.Unknown"/>. MetalFX
    /// upscales to the picture's part of it (<see cref="PictureArea"/>) and is not applied without it. It has
    /// no default either, for the same reason.
    /// </param>
    /// <returns>The configuration, or the reason, for the user, why there is none.</returns>
    public static (GameSessionConfig? Config, string? Problem) Create(
        EffectiveTitleSettings settings,
        string installFolder,
        string locale,
        string shaderCacheRoot,
        double refreshRate,
        ScreenPixels pixels)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentException.ThrowIfNullOrWhiteSpace(installFolder);
        ArgumentException.ThrowIfNullOrWhiteSpace(locale);
        ArgumentException.ThrowIfNullOrWhiteSpace(shaderCacheRoot);

        if (settings.Executable is not { Path: { } program } executable)
        {
            return (null, LaunchTexts.NoProgram);
        }

        if (settings.Architecture is not { } architecture)
        {
            return (null, LaunchTexts.ArchitectureNotRun);
        }

        if (!TryFindWorkingFolder(executable.WorkingDirectory, program, installFolder, out var workingFolder))
        {
            return (null, LaunchTexts.StartFolderMissing);
        }

        var environment = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var (name, value) in settings.Environment)
        {
            environment[name] = value;
        }

        // A translator option reaches FEX as a variable of the session's environment, which FEX reads
        // before its configuration files (docs/design/session-flow.md section 4). The loader allows the
        // table's options and values only, so any other here came from settings that no reader made.
        foreach (var (key, value) in settings.Translator)
        {
            if (TranslatorOptions.Find(key) is not { } option || !option.Accepts(value))
            {
                return (null, LaunchTexts.UnknownTranslatorOption);
            }

            environment[option.Variable] = value;
        }

        // The cap is DXMT's own option, which DXMT reads from this variable (docs/design/graphics-dxmt.md
        // section 5). A cap that does not divide the refresh rate would make the frames uneven, so the
        // session leaves it out, as it does one that it cannot check.
        var graphics = new GameGraphics(
            settings.RenderScale, settings.MetalFx, settings.FrameRateCap, settings.AspectRatio);
        if (graphics.FrameRateCap is { } cap)
        {
            if (GameGraphics.HoldsNothingBack(cap, refreshRate))
            {
                // "No limit" over a reviewed limit is stored as such a cap (GameGraphicsViewModel).
                graphics = graphics with { FrameRateCap = null };
            }
            else if (GameGraphics.CapDivides(cap, refreshRate))
            {
                AddDxmtOption(environment, DxmtCapOption, cap.ToString(CultureInfo.InvariantCulture));
            }
            else
            {
                graphics = graphics with { FrameRateCap = null };
            }
        }

        // DXMT upscales the finished frame, whatever size the game gave it, to the pixels of the game's
        // picture, so the size is the picture's and not the monitor's that the render scale makes. Without
        // a size DXMT would double the frame, which is right for one render scale only.
        if (graphics.MetalFx == MetalFxMode.Spatial)
        {
            if (pixels.IsKnown)
            {
                environment[DxmtUpscaling] = "1";
                SetUpscaleSize(environment, PictureArea.Fit(pixels, graphics.AspectRatio));
            }
            else
            {
                graphics = graphics with { MetalFx = MetalFxMode.Off };
            }
        }

        // Wine reads the locale of the Unix environment; the tag de-DE is written de_DE.UTF-8 there.
        var unixLocale = UnixLocaleOf(locale);
        environment["LANG"] = unixLocale;
        environment["LC_ALL"] = unixLocale;

        // Wine would load a game's copy of XInput in place of its own when the file names another maker
        // than Microsoft or has no version information. Only Wine's own reads the host's gamepads.
        environment["WINEDLLOVERRIDES"] = BuiltinXInput;

        var cache = Path.Combine(shaderCacheRoot, settings.Id.ToString());
        return (new GameSessionConfig(
            settings.Id,
            architecture,
            PrefixNames.Of(settings.Id, settings.Prefix),
            [.. environment],
            cache,
            installFolder,
            program,
            executable.Arguments ?? [],
            settings.JitPoolMiB is { } pool ? (uint)pool : null,
            settings.MemoryEstimateMiB,
            settings.BlockedExecutables,
            settings.HelperExecutables,
            graphics,
            settings.TouchLayout)
        {
            WorkingFolder = workingFolder,
        }, null);
    }

    /// <summary>
    /// Gives the configuration for a start with a control preset's picture. A smaller picture changes the shape
    /// of the screen to 16:9, because that shape is meant to fill the screen, and MetalFX upscales to it. A frame
    /// with a shape of its own goes before the title's.
    /// </summary>
    /// <param name="picture">Where the preset in use wants the picture.</param>
    /// <param name="pixels">The pixels that <see cref="Create"/> got.</param>
    /// <returns>The configuration, which is this one for a full picture.</returns>
    internal GameSessionConfig WithPicture(PresetPicture picture, ScreenPixels pixels)
    {
        ArgumentNullException.ThrowIfNull(picture);
        if (!picture.IsBesideControls)
        {
            return this;
        }

        var graphics = Graphics with
        {
            AspectRatio = PictureFrames.TitleBeside(Graphics.AspectRatio, picture),
            Picture = picture,
        };
        if (graphics.MetalFx != MetalFxMode.Spatial)
        {
            return this with { Graphics = graphics };
        }

        var environment = new SortedDictionary<string, string>(Environment.ToDictionary(), StringComparer.Ordinal);
        SetUpscaleSize(environment, PictureArea.OfTheMonitor(pixels, graphics.AspectRatio, picture));
        return this with { Environment = [.. environment], Graphics = graphics };
    }

    // Writes the size that MetalFX upscales to, in place of one that is there.
    private static void SetUpscaleSize(SortedDictionary<string, string> environment, PictureArea picture)
    {
        if (environment.TryGetValue(DxmtConfig, out var configured))
        {
            environment[DxmtConfig] = string.Join(';', configured
                .Split(';')
                .Where(entry => !entry.StartsWith(DxmtUpscaleSizeOption + "=", StringComparison.Ordinal)));
        }

        AddDxmtOption(
            environment,
            DxmtUpscaleSizeOption,
            string.Create(CultureInfo.InvariantCulture, $"{picture.Width}x{picture.Height}"));
    }

    // Adds an option to DXMT_CONFIG. DXMT reads the variable as entries apart by semicolons and keeps the
    // last entry of a name (src/util/config/config.cpp of the fork), so the option goes after whatever the
    // settings already hold, and wins over an entry of its name there. The allow list of an entry's
    // environment holds no DXMT_CONFIG (CompatLists), so settings that hold one did not come from a reader
    // of this build.
    private static void AddDxmtOption(SortedDictionary<string, string> environment, string name, string value)
    {
        var option = name + "=" + value;
        environment.TryGetValue(DxmtConfig, out var configured);
        var kept = configured?.TrimEnd(';', ' ', '\t', '\r', '\n');
        environment[DxmtConfig] = string.IsNullOrEmpty(kept) ? option : kept + ";" + option;
    }

    /// <summary>
    /// Gets the folder that a program starts in, relative to the install folder: <c>.</c> for the install
    /// folder itself, which <c>""</c> means too, and the program's folder without a working directory. A
    /// trailing slash does not count, except in <c>/</c>, which is no folder of a title.
    /// </summary>
    /// <param name="program">The program, relative to the install folder.</param>
    /// <param name="workingDirectory">The entry's working directory, or null.</param>
    /// <returns>The folder, which nothing has checked.</returns>
    internal static string StartFolderOf(string program, string? workingDirectory)
    {
        if (workingDirectory is null)
        {
            var slash = program.LastIndexOf('/');
            return slash < 0 ? "." : program[..slash];
        }

        if (workingDirectory.Length == 0)
        {
            return ".";
        }

        var folder = workingDirectory.TrimEnd('/');
        return folder.Length == 0 ? "/" : folder;
    }

    // The folder that an entry's working directory names, relative to the install folder, or null for the
    // folder of the program, where the fork starts a process unless the launch names another one
    // (single-process-wine.md section 5): a missing one means that folder, and so does one that names it,
    // "." for a program in the install folder and "bin" for bin/game.exe (steam-classification.md section
    // 10). "" means ".", the install folder itself; a trailing "/" does not count. False when the folder is
    // no folder of the title. The host checks it again (session.h) and follows links; none is taken here,
    // since the files of a title hold none that the app made.
    private static bool TryFindWorkingFolder(
        string? workingDirectory, string program, string installFolder, out string? folder)
    {
        folder = null;
        var wanted = StartFolderOf(program, workingDirectory);
        if (wanted == StartFolderOf(program, null))
        {
            return true;
        }

        if (wanted != ".")
        {
            if (wanted.Length > MaxWorkingFolder || !TitleEntryRules.IsRelativePath(wanted))
            {
                return false;
            }

            var path = installFolder;
            foreach (var name in wanted.Split('/'))
            {
                path = Path.Combine(path, name);
                var found = new DirectoryInfo(path);
                if (!found.Exists || found.LinkTarget is not null)
                {
                    return false;
                }
            }
        }

        folder = wanted;
        return true;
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

/// <summary>The size of the game screen in the screen's own pixels.</summary>
/// <param name="Width">The width, or 0 when it is not known.</param>
/// <param name="Height">The height, or 0 when it is not known.</param>
public readonly record struct ScreenPixels(int Width, int Height)
{
    /// <summary>The largest width or height that the host's display and Metal's textures take.</summary>
    private const int Largest = 16384;

    /// <summary>Gets the size of a screen that cannot be asked.</summary>
    public static ScreenPixels Unknown => default;

    /// <summary>Gets whether the size is one that a picture can be made for.</summary>
    public bool IsKnown => Width is >= 1 and <= Largest && Height is >= 1 and <= Largest;

    /// <summary>Gets whether the size is wider than high.</summary>
    public bool IsLandscape => Width > Height;

    // A method, because a record's ToString prints its public properties, and one of this type would print
    // itself without an end.

    /// <summary>Gives the size of the same screen in landscape, the longer side across.</summary>
    /// <returns>The size, unchanged when it is not higher than wide.</returns>
    public ScreenPixels ToLandscape() => Height > Width ? new(Height, Width) : this;

    /// <summary>
    /// Makes the size from points and the screen's scale, rounded as the host rounds the size of the
    /// monitor (docs/design/display-driver.md section 3), so that at full render scale the two are equal
    /// and nothing is scaled.
    /// </summary>
    /// <param name="width">The width of the game view in points.</param>
    /// <param name="height">The height of the game view in points.</param>
    /// <param name="scale">The screen's scale, in pixels per point.</param>
    /// <returns>The size, or <see cref="Unknown"/> when it is out of range.</returns>
    public static ScreenPixels Of(double width, double height, double scale) =>
        ToPixels(width * scale) is { } across && ToPixels(height * scale) is { } down ? new(across, down) : Unknown;

    private static int? ToPixels(double exact) =>
        double.IsFinite(exact) && exact >= 0.5 && exact < Largest + 0.5 ? (int)(exact + 0.5) : null;
}

/// <summary>The graphics settings of a title that the session carries.</summary>
/// <param name="RenderScale">The render scale, greater than 0 and at most 1.</param>
/// <param name="MetalFx">The MetalFX mode.</param>
/// <param name="FrameRateCap">The frame rate cap, or null for none.</param>
/// <param name="AspectRatio">The shape of the game's picture and of the monitor that it sees.</param>
public sealed record GameGraphics(
    double RenderScale, MetalFxMode MetalFx, int? FrameRateCap, AspectRatio AspectRatio = AspectRatio.Screen)
{
    /// <summary>
    /// Gets the smallest scale that the host takes for the size of a display, as the host's display.c checks
    /// it (docs/design/display-driver.md section 3).
    /// </summary>
    public const double MinHostScale = 0.5;

    /// <summary>Gets the largest scale that the host takes for the size of a display.</summary>
    public const double MaxHostScale = 8;

    /// <summary>
    /// Gets where the picture stands at the start, which the monitor has the size of: over the whole screen, or
    /// smaller where the control preset of the start leaves room for its controls.
    /// </summary>
    public PresetPicture Picture { get; init; } = new();

    // The shape that the title's settings name, which a start beside the controls may have changed.
    internal AspectRatio TitleShape { get; } = AspectRatio;

    // What the record of a session calls the shape that the picture had at the start.
    internal string NameOfTheShape => Picture.HasOwnShape
        ? PictureShapes.NameOf(Picture.Frame!.Shape)
        : CompatNames.AspectRatio.NameOf(AspectRatio);

    /// <summary>Gets the settings of a game whose entry sets none: full scale, no MetalFX and no cap.</summary>
    public static GameGraphics Default { get; } = new(1, MetalFxMode.Off, null);

    /// <summary>
    /// Gets whether a refresh rate is known: a screen's, which is at least 1 Hz. A screen that cannot be
    /// asked, as when the game view is in no window, gives 0 (<see cref="IGameScreen.RefreshRate"/>).
    /// </summary>
    /// <param name="refreshRate">The refresh rate in Hz, or 0 when it is not known.</param>
    /// <returns>True when it is a number of at least 1.</returns>
    public static bool RateIsKnown(double refreshRate) => double.IsFinite(refreshRate) && refreshRate >= 1;

    /// <summary>
    /// Gets whether a frame rate cap is at the screen's refresh rate or above it, which no game can pass,
    /// so that it counts as no limit.
    /// </summary>
    /// <param name="cap">The cap, in frames per second.</param>
    /// <param name="refreshRate">The refresh rate of the screen in Hz, or 0 when it is not known.</param>
    /// <returns>True when the rate is known and the cap reaches it.</returns>
    public static bool HoldsNothingBack(int cap, double refreshRate) =>
        RateIsKnown(refreshRate) && cap >= Math.Round(refreshRate);

    /// <summary>
    /// Gets whether a frame rate cap divides a refresh rate, so that a capped game shows each frame for
    /// the same number of refreshes. The refresh rate counts in whole hertz.
    /// </summary>
    /// <param name="cap">The cap, in frames per second.</param>
    /// <param name="refreshRate">The refresh rate of the screen in Hz, or 0 when it is not known.</param>
    /// <returns>True when the cap is at least 1 and divides the refresh rate.</returns>
    public static bool CapDivides(int cap, double refreshRate) =>
        cap >= 1 && RateIsKnown(refreshRate) && refreshRate >= cap && (long)Math.Round(refreshRate) % cap == 0;

    /// <summary>
    /// Makes the scale of the display's size, in pixels per point: the screen's scale times the render
    /// scale, within the range that the host takes. The host turns the points of the game's picture into
    /// the pixels of the monitor that the game sees, and the layer then stretches that monitor's image over
    /// the picture (docs/design/display-driver.md section 3).
    /// </summary>
    /// <param name="screenScale">The screen's scale, the pixels per point of its own pixels.</param>
    /// <returns>The scale to hand to the host.</returns>
    public double HostScale(double screenScale) => Math.Clamp(screenScale * RenderScale, MinHostScale, MaxHostScale);
}
