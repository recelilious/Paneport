// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Paneport.Core.Compat;
using Paneport.Core.Heat;
using Paneport.Core.Library;
using Paneport.Core.Logging;
using Paneport.Core.Sessions;
using Paneport.Core.Settings;

namespace Paneport.Core.ViewModels;

/// <summary>A resolution or a frame rate that the page offers.</summary>
/// <param name="Value">The render scale, or the frames per second, where 0 is no limit.</param>
/// <param name="Name">What the page calls it.</param>
public sealed record GraphicsOption(double Value, string Name);

/// <summary>A heat preset that the page offers for the title.</summary>
/// <param name="Preset">The preset, or null for the app's preset.</param>
/// <param name="Name">What the page calls it.</param>
/// <param name="Description">The line under the name.</param>
public sealed record HeatPresetChoice(HeatPreset? Preset, string Name, string Description);

/// <summary>A shape of the game's picture that the page offers.</summary>
/// <param name="Shape">The shape.</param>
/// <param name="Name">What the page calls it.</param>
/// <param name="Description">The line under the name, or empty for none.</param>
public sealed record AspectRatioChoice(AspectRatio Shape, string Name, string Description);

/// <summary>
/// The page of one title's graphics settings: the resolution that the game draws at, the upscaling with
/// MetalFX, the frame rate limit, the heat preset and the shape of the picture (S8.4.1, S8.4.2, S8.4.6
/// and S8.4.7; docs/design/session-flow.md section 4). It shows the settings that the next launch uses and
/// saves a change at once, as the player's own setting in the device layer (C-0008 section 1).
/// </summary>
/// <remarks>
/// Each change writes only the setting that was changed, so that the reviewed value of another one stays
/// in force when a later version of the app brings a new one.
/// </remarks>
public sealed partial class GameGraphicsViewModel : PageViewModel
{
    // The slowest limit that the page offers, in frames per second.
    private const int SlowestOffered = 24;

    // The render scales that the pages offer.
    internal static readonly double[] s_scales = [1, 0.9, 0.8, 0.7, 0.6, 0.5];

    private readonly TitleId _id;
    private readonly CompatDatabase _compat;
    private readonly int _refreshRate;
    private bool _showing;
    private string? _slug;
    private int? _reviewedCap;

    /// <summary>Creates the page.</summary>
    /// <param name="id">The title.</param>
    /// <param name="name">The title's name, which is the page's heading.</param>
    /// <param name="compat">The compatibility database, whose device layer holds the player's settings.</param>
    /// <param name="refreshRate">
    /// The highest refresh rate of the screen in Hz, whose divisors the page offers as limits, or 0 when it
    /// is not known.
    /// </param>
    /// <param name="log">The log.</param>
    public GameGraphicsViewModel(TitleId id, string name, CompatDatabase compat, double refreshRate, ILog log)
        : base(log)
    {
        ArgumentNullException.ThrowIfNull(id);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(compat);
        _id = id;
        _compat = compat;
        _refreshRate = GameGraphics.RateIsKnown(refreshRate) ? (int)Math.Round(refreshRate) : 0;
        Header = name;
    }

    /// <inheritdoc/>
    public override string Header { get; }

    /// <summary>Gets the resolutions to choose from.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<GraphicsOption> Resolutions { get; private set; } = [];

    /// <summary>Gets or sets the chosen resolution, null until the page has loaded. Setting it saves it.</summary>
    [ObservableProperty]
    public partial GraphicsOption? SelectedResolution { get; set; }

    /// <summary>Gets or sets whether MetalFX upscales the game's picture. Setting it saves it.</summary>
    [ObservableProperty]
    public partial bool Upscales { get; set; }

    /// <summary>Gets the frame rate limits to choose from.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<GraphicsOption> FrameRates { get; private set; } = [];

    /// <summary>Gets or sets the chosen limit, null until the page has loaded. Setting it saves it.</summary>
    [ObservableProperty]
    public partial GraphicsOption? SelectedFrameRate { get; set; }

    /// <summary>Gets the heat presets to choose from: the app's, and the four of the settings page.</summary>
    public IReadOnlyList<HeatPresetChoice> HeatPresets { get; } =
    [
        new(null, GraphicsTexts.UseAppSetting, GraphicsTexts.UseAppSettingExplained),
        .. HeatPresetOption.Supported.Select(option => new HeatPresetChoice(option.Preset, option.Name, option.Description)),
    ];

    /// <summary>Gets or sets the chosen heat preset, null until the page has loaded. Setting it saves it.</summary>
    [ObservableProperty]
    public partial HeatPresetChoice? SelectedHeatPreset { get; set; }

    /// <summary>Gets the shapes of the picture to choose from, the screen's first.</summary>
    public IReadOnlyList<AspectRatioChoice> AspectRatios { get; } =
    [
        .. Enum.GetValues<AspectRatio>().Select(shape => new AspectRatioChoice(shape, ShapeName(shape), ShapeDetail(shape))),
    ];

    /// <summary>Gets or sets the chosen shape, null until the page has loaded. Setting it saves it.</summary>
    [ObservableProperty]
    public partial AspectRatioChoice? SelectedAspectRatio { get; set; }

    /// <summary>Gets whether the settings can be changed: they were read, and the title's record can be written.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ResetCommand))]
    public partial bool CanChange { get; private set; }

    /// <summary>Gets whether the player has changed a setting, which the reset takes back.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ResetCommand))]
    public partial bool IsChanged { get; private set; }

    /// <summary>Gets why the settings cannot be changed or were not saved, or an empty text.</summary>
    [ObservableProperty]
    public partial string Problem { get; private set; } = string.Empty;

    /// <summary>
    /// Gets the latest save, which a caller that needs the file to be written awaits. It does not fail: a
    /// save that did shows in <see cref="Problem"/>.
    /// </summary>
    public Task Saved { get; private set; } = Task.CompletedTask;

    // What the values were last read from, for the native page of the title. It is set after every other value.
    [ObservableProperty]
    internal partial CompatTitle? Shown { get; private set; }

    internal TitleId Id => _id;

    // The screen's refresh rate in whole Hz, or 0 when it is not known.
    internal int RefreshRate => _refreshRate;

    /// <inheritdoc/>
    protected override async Task OnLoadAsync(CancellationToken cancellationToken)
    {
        CanChange = false;
        Show(await _compat.LoadAsync(_id, cancellationToken));
    }

    partial void OnSelectedResolutionChanged(GraphicsOption? value)
    {
        if (!_showing && value is not null)
        {
            Change(graphics => graphics with { RenderScale = value.Value });
        }
    }

    partial void OnUpscalesChanged(bool value)
    {
        if (!_showing)
        {
            Change(graphics => graphics with { MetalFx = value ? MetalFxMode.Spatial : MetalFxMode.Off });
        }
    }

    partial void OnSelectedFrameRateChanged(GraphicsOption? value)
    {
        if (!_showing && value is not null)
        {
            // A missing limit falls back to the reviewed one, so "no limit" over a reviewed limit is the
            // refresh rate itself, which no game can pass.
            var limit = (int)value.Value;
            int? cap = limit > 0 ? limit : _reviewedCap is null || _refreshRate == 0 ? null : _refreshRate;
            Change(graphics => graphics with { FrameRateCap = cap });
        }
    }

    partial void OnSelectedHeatPresetChanged(HeatPresetChoice? value)
    {
        if (!_showing && value is not null)
        {
            Change(graphics => graphics with { HeatPreset = value.Preset });
        }
    }

    partial void OnSelectedAspectRatioChanged(AspectRatioChoice? value)
    {
        if (!_showing && value is not null)
        {
            Change(graphics => graphics with { AspectRatio = value.Shape });
        }
    }

    [RelayCommand(CanExecute = nameof(CanReset))]
    private async Task ResetAsync()
    {
        Change(_ => new GraphicsSettings());
        await Saved;
    }

    private bool CanReset() => CanChange && IsChanged;

    private void Show(CompatTitle title)
    {
        // A device file that this build cannot read stays as it is: a save would lose what it holds
        // (compat-db.md section 6). A title that the user brought in always has one.
        var writable = title.Device.Status != TitleEntryStatus.Rejected
            && (title.Device.Entry is not null || _id.Source == TitleSource.Steam);
        _slug = title.Bundled.Entry?.Id.Slug;
        // What a title without a limit of its own falls back to.
        _reviewedCap = title.Defaults.Graphics?.FrameRateCap ?? title.Bundled.Entry?.Graphics?.FrameRateCap;
        _showing = true;
        try
        {
            var settings = title.Effective;
            Resolutions = WithCurrent([.. s_scales.Select(ResolutionOf)], ResolutionOf(settings.RenderScale));
            SelectedResolution = Resolutions.First(option => option.Value == settings.RenderScale);
            Upscales = settings.MetalFx == MetalFxMode.Spatial;

            // A limit at the refresh rate or above it holds nothing back.
            var cap = settings.FrameRateCap is { } set && (_refreshRate == 0 || set < _refreshRate) ? set : 0;
            FrameRates = WithCurrent([.. OfferedFrameRates(_refreshRate).Select(FrameRateOf)], FrameRateOf(cap));
            SelectedFrameRate = FrameRates.First(option => option.Value == cap);
            // The title's own preset: null, the app's setting, also where the user's defaults name one.
            SelectedHeatPreset = HeatPresets.First(choice => choice.Preset == title.Device.Entry?.Graphics?.HeatPreset);
            SelectedAspectRatio = AspectRatios.First(choice => choice.Shape == settings.AspectRatio);
        }
        finally
        {
            _showing = false;
        }

        IsChanged = title.Device.Entry?.Graphics is { } own && own != new GraphicsSettings();
        CanChange = writable;
        Problem = writable ? string.Empty : GraphicsTexts.RecordUnreadable;
        Shown = title;
    }

    // What a shape is called: its numbers are the same in every language.
    internal static string ShapeName(AspectRatio shape) =>
        shape == AspectRatio.Screen ? GraphicsTexts.FillScreen : CompatNames.AspectRatio.NameOf(shape);

    internal static string ShapeDetail(AspectRatio shape) =>
        shape == AspectRatio.Screen ? string.Empty : GraphicsTexts.BlackBeside;

    // The limits that divide the refresh rate, so that each frame stays for the same number of refreshes.
    internal static IEnumerable<int> OfferedFrameRates(int refreshRate)
    {
        yield return 0;
        for (var cap = refreshRate / 2; cap >= SlowestOffered; cap--)
        {
            if (GameGraphics.CapDivides(cap, refreshRate))
            {
                yield return cap;
            }
        }
    }

    // The options with the one in force among them, when the settings hold a value that the page does not
    // offer.
    private static GraphicsOption[] WithCurrent(GraphicsOption[] offered, GraphicsOption current) =>
        offered.Any(option => option.Value == current.Value) ? offered : [.. offered, current];

    private static GraphicsOption ResolutionOf(double scale) => new(
        scale,
        scale == 1 ? GraphicsTexts.FullResolution : GraphicsTexts.PartOfResolution(Math.Round(scale * 100, 1)));

    private GraphicsOption FrameRateOf(int cap) => new(
        cap,
        cap == 0
            ? GraphicsTexts.NoLimit
            : GameGraphics.CapDivides(cap, _refreshRate)
                ? GraphicsTexts.FrameRate(cap)
                : GraphicsTexts.FrameRateNotUsed(cap));

    // Saves a change of the title's own graphics settings.
    internal void Change(Func<GraphicsSettings, GraphicsSettings> change) =>
        ChangeEntry(entry => WithGraphics(entry, change));

    // The entry with its graphics settings changed, without the object where none is left.
    internal static TitleEntry WithGraphics(TitleEntry entry, Func<GraphicsSettings, GraphicsSettings> change)
    {
        var graphics = change(entry.Graphics ?? new GraphicsSettings());
        return entry with { Graphics = graphics == new GraphicsSettings() ? null : graphics };
    }

    // Saves a change of the title's own settings, where the title's record can be written.
    internal void ChangeEntry(Func<TitleEntry, TitleEntry> change)
    {
        if (CanChange)
        {
            Saved = SaveAsync(change, Saved);
        }
    }

    // One save follows another, so that the page shows the state after the newest one. The store writes
    // each into the entry as it is then, and so keeps what the classifier wrote in between.
    private async Task SaveAsync(Func<TitleEntry, TitleEntry> change, Task before)
    {
        await before;
        try
        {
            var saved = await _compat.Device.UpdateAsync(_id, entry => Changed(entry, change), CancellationToken.None);
            Show(await _compat.LoadAsync(_id, CancellationToken.None));
            if (saved is null)
            {
                Problem = GraphicsTexts.SaveFailed;
                Log.Write(LogLevel.Warning, nameof(GameGraphicsViewModel), "A title's settings were not saved: it has no entry.");
                return;
            }

            Log.Write(LogLevel.Information, nameof(GameGraphicsViewModel), "Saved a title's settings.");
        }
        catch (Exception exception)
        {
            // Only the exception type is logged; its message can hold a local path.
            Log.Write(LogLevel.Error, nameof(GameGraphicsViewModel), $"Saving a title's settings failed with {exception.GetType().Name}.");
            await ShowStoredAsync();
            Problem = GraphicsTexts.SaveFailed;
        }
    }

    // After a failed save the page goes back to what the next launch uses. When that cannot be read
    // either, the choice stays, under the message that says it was not saved.
    private async Task ShowStoredAsync()
    {
        try
        {
            Show(await _compat.LoadAsync(_id, CancellationToken.None));
        }
        catch (Exception exception)
        {
            Log.Write(LogLevel.Error, nameof(GameGraphicsViewModel), $"Reading a title's settings failed with {exception.GetType().Name}.");
        }
    }

    // A Steam title may have no entry of its own yet; one that the user brought in always has, and a
    // missing one is not made up here.
    private TitleEntry? Changed(TitleEntry? entry, Func<TitleEntry, TitleEntry> change)
    {
        if (entry is null)
        {
            if (_id is not { Source: TitleSource.Steam, SteamAppId: { } appId })
            {
                return null;
            }

            var slug = _slug ?? string.Create(CultureInfo.InvariantCulture, $"steam-{appId}");
            entry = new TitleEntry { Id = new TitleEntryId { SteamAppId = appId, Slug = slug } };
        }

        return change(entry);
    }
}
