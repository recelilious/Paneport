// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using CommunityToolkit.Mvvm.Input;
using Paneport.Core.Compat;
using Paneport.Core.Controls;
using Paneport.Core.Heat;
using Paneport.Core.Input;
using Paneport.Core.Logging;
using Paneport.Core.Sessions;
using Paneport.Core.Settings;

namespace Paneport.Core.ViewModels.Shelf;

/// <summary>
/// The page of the defaults, which every game and program starts with
/// (<c>docs/design/native-pages.md</c> section 23).
/// </summary>
/// <remarks>
/// <para>
/// The values are the user's defaults (C-0008 section 1), which <see cref="StoredDefaults"/> reads and saves. The
/// frame rate by heat has a page of its own (<see cref="HeatPageViewModel"/>), which shares them.
/// </para>
/// <para>
/// A value that the user takes away is absent from the file afterwards, so that a reviewed one applies
/// again. A row without the entry Automatic stores nothing for the app's own value.
/// </para>
/// <para>
/// The default of the Windows files is stored only once every played title has its note of the files that it
/// used (<see cref="PlayedPrefixNotes"/>), because the change would move a title without one.
/// </para>
/// </remarks>
public sealed class DefaultsPageViewModel : RowsPageViewModel
{
    private readonly StoredDefaults _stored;
    private readonly PlayedPrefixNotes? _notes;
    private readonly string _automaticLocale;

    private readonly SettingRowViewModel _resolution = new(GraphicsTexts.Resolution);
    private readonly SettingRowViewModel _limit = new(GraphicsTexts.FrameRateLimit);
    private readonly PlainRowViewModel _heat;
    private readonly SettingRowViewModel _upscaling = new(GraphicsTexts.Upscaling);
    private readonly SettingRowViewModel _shape = new(GraphicsTexts.AspectRatioHeading);
    private readonly SettingRowViewModel _controls = new(SettingsTexts.ControlsHeading);
    private readonly SettingRowViewModel _locale = new(SettingsTexts.LocaleHeading);
    private readonly SettingRowViewModel _programs = new(DefaultsTexts.HowProgramsRun);
    private readonly SettingRowViewModel _memory = new(DefaultsTexts.TranslationMemory);
    private readonly SettingRowViewModel _files = new(DefaultsTexts.WindowsFiles);

    private readonly PresetPages? _presetPages;
    private readonly PresetCardViewModel? _presets;

    private bool _shownBefore;
    private bool _presetHasShape;

    internal DefaultsPageViewModel(
        IUserDefaultsStore store,
        ISettingsStore settings,
        double refreshRate,
        PlayedPrefixNotes? notes,
        INavigator navigator,
        ILog log,
        PresetPages? presets = null,
        string? automaticLocale = null)
        : base(log)
    {
        _stored = new(store, settings, refreshRate, log);
        _notes = notes;
        _automaticLocale = automaticLocale ?? AppSettings.Default.Locale;
        _presetPages = presets;
        _presets = presets is null ? null : new(new AsyncRelayCommand(
            token => navigator.PushAsync(presets.Open(null, DefaultsTexts.Header, log), token)));
        _heat = new(TitlePageTexts.FrameRateWhenHot, RowKind.Page, new AsyncRelayCommand(
            token => navigator.PushAsync(new HeatPageViewModel(_stored, log), token)));

        // Both live as long as the page.
        _stored.Changed += (_, _) => Update();
    }

    /// <inheritdoc/>
    public override string Header => DefaultsTexts.Header;

    // The latest save, which does not fail; tests await it.
    internal Task Saved => _stored.Saved;

    // The latest reading of the preset in use, which does not fail; tests await it.
    internal Task PresetsRead { get; private set; } = Task.CompletedTask;

    // The reading that the latest return to the page started, which nothing else awaits; tests do.
    internal Task Reload { get; private set; } = Task.CompletedTask;

    /// <inheritdoc/>
    protected override Task OnLoadAsync(CancellationToken cancellationToken) =>
        Task.WhenAll(_stored.ReadAsync(cancellationToken), PresetsRead);

    /// <inheritdoc/>
    protected override void OnShown()
    {
        Update();

        // The first showing is followed by the load. A later one reads what may have changed meanwhile.
        if (_shownBefore)
        {
            Reload = ReloadAsync();
        }

        PresetsRead = ReadPresetsAsync();
        _shownBefore = true;
    }

    private async Task ReloadAsync()
    {
        try
        {
            await _stored.ReadAsync(CancellationToken.None);
        }
        catch (Exception exception)
        {
            Log.Write(LogLevel.Warning, nameof(DefaultsPageViewModel), $"Reading the defaults failed with {exception.GetType().Name}.");
        }
    }

    private async Task ReadPresetsAsync()
    {
        if (_presetPages is { } pages && _presets is { } card
            && await pages.Library.ListAsync(null, CancellationToken.None) is { } list)
        {
            var preset = list.Of(list.Kind).InForce.Preset;
            card.Show(preset);
            if (preset.Picture.HasOwnShape != _presetHasShape)
            {
                _presetHasShape = preset.Picture.HasOwnShape;
                Update();
            }
        }
    }

    private async Task NoteTheFilesOfPlayedTitlesAsync()
    {
        if (_notes is not null && (await _notes.NoteAsync()).Count > 0)
        {
            throw new IOException("A played title's Windows files were not noted.");
        }
    }

    private void Update()
    {
        var defaults = _stored.Defaults;
        var graphics = defaults.Graphics ?? new GraphicsSettings();
        var play = defaults.Play ?? new PlaySettings();

        ShowResolution(graphics.RenderScale);
        ShowLimit(graphics.FrameRateCap);
        _heat.Value = _stored.IsRead ? HeatPresetOption.Find(_stored.Preset).Name : string.Empty;
        ShowUpscaling(graphics.MetalFx);
        ShowShape(graphics.AspectRatio);
        ShowControls(TitleSettingsViewModel.OfferedAs(play.Controls));
        ShowLocale(play.Locale);
        ShowPrograms(defaults.Translator?.GetValueOrDefault(TranslatorOptions.TsoEnabled) == "0");
        ShowMemory(defaults.JitPoolMiB);
        ShowFiles(defaults.Prefix ?? PrefixMode.Shared);

        // A title can have a limit of its own, so the preset can also be chosen while the defaults have one. In the same
        // way the aspect ratio still counts for a title with another control preset.
        var notes = UiLanguage.Sentences(
            DefaultsTexts.HeatExplained,
            _stored.Limit > 0 ? TitlePageTexts.RateIsFixed(_stored.Limit) : string.Empty,
            _presetHasShape && TitlePlaySettings.ShowsOnScreenControls(play.Controls)
                ? DefaultsTexts.ShapeOfThePreset
                : string.Empty);

        Show(
        [
            new(
                "picture",
                DefaultsTexts.Picture,
                [_resolution, _limit, _heat, _upscaling, _shape],
                _stored.SaveFailed ? SettingsTexts.SaveFailed : notes),
            new("controls", DefaultsTexts.ControlsAndLanguage, [_controls, _locale]),
            .. _presets is null ? Array.Empty<RowGroup>() : [new("presets", _presets.Name, [_presets])],
            new(
                "advanced",
                DefaultsTexts.Advanced,
                [_programs, _memory, _files],
                $"{DefaultsTexts.AdvancedExplained}\n\n{DefaultsTexts.ChangeReachesAll}"),
        ]);
    }

    private void ShowResolution(double? stored)
    {
        static string textOf(double scale) => TitleSettingsViewModel.PercentOf(scale);
        ShowAutomatic(
            _resolution,
            stored is { } set ? textOf(set) : null,
            textOf(1),
            value => ChangeGraphics(graphics => graphics with { RenderScale = value }),
            [.. WithCurrent(GameGraphicsViewModel.s_scales, stored)
                .Select(scale => ((double?)scale, textOf(scale), string.Empty, stored == scale))]);
    }

    // As a value of the menu, 0 is no limit. It is stored as the refresh rate, which no game passes, because a
    // missing value would give way to a reviewed one. Without a refresh rate there is nothing to store for it.
    private void ShowLimit(int? stored)
    {
        var rate = _stored.RefreshRate;
        int? shown = stored is { } set && GameGraphics.HoldsNothingBack(set, rate) ? 0 : stored;
        string textOf(int cap) => TitleSettingsViewModel.LimitOf(cap, rate);
        var offered = GameGraphicsViewModel.OfferedFrameRates(rate).Where(cap => cap > 0 || rate > 0);
        ShowAutomatic(
            _limit,
            shown is { } value ? textOf(value) : null,
            textOf(0),
            value => ChangeGraphics(graphics => graphics with { FrameRateCap = value == 0 ? rate : value }),
            [.. WithCurrent(offered, shown).Select(cap => ((int?)cap, textOf(cap), string.Empty, shown == cap))]);
    }

    private void ShowUpscaling(MetalFxMode? stored)
    {
        static string textOf(MetalFxMode mode) =>
            mode == MetalFxMode.Spatial ? TitlePageTexts.Sharper : TitlePageTexts.Plain;
        ShowAutomatic(
            _upscaling,
            stored is { } set ? textOf(set) : null,
            textOf(MetalFxMode.Off),
            value => ChangeGraphics(graphics => graphics with { MetalFx = value }),
            [.. ((MetalFxMode[])[MetalFxMode.Off, MetalFxMode.Spatial]).Select(mode => (
                (MetalFxMode?)mode,
                textOf(mode),
                mode == MetalFxMode.Spatial ? TitlePageTexts.SharperHelps : string.Empty,
                stored == mode))]);
    }

    private void ShowShape(AspectRatio? stored) => ShowAutomatic(
        _shape,
        stored is { } set ? GameGraphicsViewModel.ShapeName(set) : null,
        GameGraphicsViewModel.ShapeName(AspectRatio.Screen),
        value => ChangeGraphics(graphics => graphics with { AspectRatio = value }),
        [.. Enum.GetValues<AspectRatio>().Select(shape => (
            (AspectRatio?)shape,
            GameGraphicsViewModel.ShapeName(shape),
            GameGraphicsViewModel.ShapeDetail(shape),
            stored == shape))]);

    private void ShowControls(ControlsMode? stored) => ShowAutomatic(
        _controls,
        stored is { } set ? TitleSettingsViewModel.ControlsName(set) : null,
        SettingsTexts.ControlsShown,
        value => ChangePlay(play => play with { Controls = value }),
        [.. TitleSettingsViewModel.s_controls.Select(controls => (
            (ControlsMode?)controls,
            TitleSettingsViewModel.ControlsName(controls),
            TitleSettingsViewModel.ControlsDetail(controls),
            stored == controls))]);

    private void ShowLocale(string? stored)
    {
        // The file's rules hold the language to the ones that the app offers.
        static string textOf(string tag) => LocaleOption.Find(tag)?.DisplayName ?? tag;
        // Which language the automatic one is depends on the phone, so the row says it.
        ShowAutomatic(
            _locale,
            stored is null ? null : textOf(stored),
            textOf(_automaticLocale),
            value => ChangePlay(play => play with { Locale = value }),
            [.. LocaleOption.Supported.Select(
                option => ((string?)option.Tag, option.DisplayName, string.Empty, stored == option.Tag))],
            DefaultsTexts.AutomaticNow(textOf(_automaticLocale)));
    }

    // Safe is the app's own way, so it stores nothing. Every other option of the translator stays.
    private void ShowPrograms(bool faster)
    {
        _programs.Value = faster ? DefaultsTexts.Faster : DefaultsTexts.Safe;
        ShowMenu(
            _programs,
            [
                Entry(DefaultsTexts.Safe, !faster, () => ChangeTso(null)),
                Entry(DefaultsTexts.Faster, faster, () => ChangeTso("0"), DefaultsTexts.FasterExplained),
            ]);
    }

    private void ShowMemory(int? stored)
    {
        _memory.Value = stored is { } set ? SizeOf(set) : DefaultsTexts.Automatic;
        ShowMenu(
            _memory,
            [
                Entry(
                    DefaultsTexts.Automatic,
                    stored is null,
                    () => _stored.Change(defaults => defaults with { JitPoolMiB = null }),
                    DefaultsTexts.UsuallyRight),
                .. WithCurrent(CompatLists.OfferedJitPoolSizes, stored).Select(size => Entry(
                    SizeOf(size),
                    stored == size,
                    () => _stored.Change(defaults => defaults with { JitPoolMiB = size }))),
            ]);
    }

    private void ShowFiles(PrefixMode chosen)
    {
        _files.Value = chosen == PrefixMode.Isolated ? DefaultsTexts.ItsOwn : DefaultsTexts.Shared;
        ShowMenu(
            _files,
            [
                Entry(
                    DefaultsTexts.Shared,
                    chosen == PrefixMode.Shared,
                    () => ChangeFiles(null)),
                Entry(
                    DefaultsTexts.ItsOwn,
                    chosen == PrefixMode.Isolated,
                    () => ChangeFiles(PrefixMode.Isolated),
                    DefaultsTexts.ItsOwnExplained),
            ]);
    }

    private void ChangeFiles(PrefixMode? mode) => _stored.ChangeAfter(
        NoteTheFilesOfPlayedTitlesAsync, defaults => defaults with { Prefix = mode });

    private void ChangeGraphics(Func<GraphicsSettings, GraphicsSettings> change) => _stored.Change(defaults =>
    {
        var graphics = change(defaults.Graphics ?? new GraphicsSettings());
        return defaults with { Graphics = graphics == new GraphicsSettings() ? null : graphics };
    });

    private void ChangePlay(Func<PlaySettings, PlaySettings> change) => _stored.Change(defaults =>
    {
        var play = change(defaults.Play ?? new PlaySettings());
        return defaults with { Play = play == new PlaySettings() ? null : play };
    });

    private void ChangeTso(string? value) => _stored.Change(
        defaults => defaults with { Translator = TranslatorOptions.With(defaults.Translator, TranslatorOptions.TsoEnabled, value) });

    // A row whose first entry, Automatic, takes the user's value away. The others are (value, text, second
    // line, ticked).
    private void ShowAutomatic<T>(
        SettingRowViewModel row,
        string? stored,
        string appsOwn,
        Action<T?> choose,
        IReadOnlyList<(T? Value, string Text, string Detail, bool Ticked)> offered,
        string? shownUnset = null)
    {
        row.Value = stored ?? shownUnset ?? DefaultsTexts.Automatic;
        ShowMenu(
            row,
            [Entry(
                DefaultsTexts.Automatic,
                stored is null,
                () => choose(default),
                DefaultsTexts.AutomaticExplained(appsOwn))],
            [.. offered.Select(entry => Entry(entry.Text, entry.Ticked, () => choose(entry.Value), entry.Detail))]);
    }

    private static ShelfMenuItem Entry(string text, bool ticked, Action choose, string detail = "") =>
        new(text, new RelayCommand(choose), ticked, detail);

    private void ShowMenu(SettingRowViewModel row, params IReadOnlyList<ShelfMenuItem>[] sections)
    {
        row.CanChange = _stored.IsRead;
        IReadOnlyList<IReadOnlyList<ShelfMenuItem>> menu = _stored.IsRead ? sections : [];
        if (!_stored.IsRead)
        {
            row.Value = string.Empty;
        }

        if (!TitleSettingsViewModel.SameEntries(row.Menu, menu))
        {
            row.Menu = menu;
        }
    }

    // A size of memory, which both languages write alike.
    internal static string SizeOf(int mebibytes) => string.Create(CultureInfo.InvariantCulture, $"{mebibytes} MB");

    // The offered values with the stored one among them, when the file holds one that the page does not offer.
    private static IEnumerable<T> WithCurrent<T>(IEnumerable<T> offered, T? stored)
        where T : struct =>
        stored is { } current && !offered.Contains(current) ? offered.Append(current) : offered;
}
