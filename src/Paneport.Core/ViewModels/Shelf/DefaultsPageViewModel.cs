// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using CommunityToolkit.Mvvm.Input;
using Paneport.Core.Compat;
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
/// The values are the user's defaults (C-0008 section 1), and for the two numbers of the preset Custom the
/// app's settings. A change is written at once, one after the other, and only the member that was changed.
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
    private readonly IUserDefaultsStore _store;
    private readonly ISettingsStore _settings;
    private readonly int _refreshRate;
    private readonly PlayedPrefixNotes? _notes;

    private readonly SettingRowViewModel _resolution = new(GraphicsTexts.Resolution);
    private readonly SettingRowViewModel _limit = new(GraphicsTexts.FrameRateLimit);
    private readonly SettingRowViewModel _heat = new(TitlePageTexts.FrameRateWhenHot);
    private readonly StepperRowViewModel _coolRate;
    private readonly StepperRowViewModel _hotRate;
    private readonly SettingRowViewModel _upscaling = new(GraphicsTexts.Upscaling);
    private readonly SettingRowViewModel _shape = new(GraphicsTexts.AspectRatioHeading);
    private readonly SettingRowViewModel _touch = new(SettingsTexts.TouchHeading);
    private readonly SettingRowViewModel _locale = new(SettingsTexts.LocaleHeading);
    private readonly SettingRowViewModel _programs = new(DefaultsTexts.HowProgramsRun);
    private readonly SettingRowViewModel _memory = new(DefaultsTexts.TranslationMemory);
    private readonly SettingRowViewModel _files = new(DefaultsTexts.WindowsFiles);

    private UserDefaults _defaults = UserDefaults.Empty;
    private HeatPoints _points = HeatPoints.Default;
    private bool _read;
    private bool _failed;
    private bool _shownBefore;
    private int _round;

    internal DefaultsPageViewModel(
        IUserDefaultsStore store, ISettingsStore settings, double refreshRate, PlayedPrefixNotes? notes, ILog log)
        : base(log)
    {
        _store = store;
        _settings = settings;
        _notes = notes;
        _refreshRate = GameGraphics.RateIsKnown(refreshRate) ? (int)Math.Round(refreshRate) : 0;
        _coolRate = new(
            SettingsTexts.CoolRate, HeatPoints.Minimum, HeatPoints.Maximum, SettingsTexts.Rate,
            rate => ChangePoints(points => new HeatPoints(rate, Math.Min(points.High, rate))));
        _hotRate = new(
            SettingsTexts.HotRate, HeatPoints.Minimum, HeatPoints.Maximum, SettingsTexts.Rate,
            rate => ChangePoints(points => new HeatPoints(Math.Max(points.Normal, rate), rate)));
    }

    /// <inheritdoc/>
    public override string Header => DefaultsTexts.Header;

    // The latest save, which does not fail; tests await it.
    internal Task Saved { get; private set; } = Task.CompletedTask;

    // The reading that the latest return to the page started, which nothing else awaits; tests do.
    internal Task Reload { get; private set; } = Task.CompletedTask;

    /// <inheritdoc/>
    protected override Task OnLoadAsync(CancellationToken cancellationToken) => ReadAsync(cancellationToken);

    /// <inheritdoc/>
    protected override void OnShown()
    {
        Update();

        // The first showing is followed by the load. A later one reads what may have changed meanwhile.
        if (_shownBefore)
        {
            Reload = ReloadAsync();
        }

        _shownBefore = true;
    }

    private async Task ReloadAsync()
    {
        try
        {
            await ReadAsync(CancellationToken.None);
        }
        catch (Exception exception)
        {
            Log.Write(LogLevel.Warning, nameof(DefaultsPageViewModel), $"Reading the defaults failed with {exception.GetType().Name}.");
        }
    }

    // A read beside a save could show the files as they were before it, after the save had shown them.
    private async Task ReadAsync(CancellationToken cancellationToken)
    {
        Task saved;
        UserDefaults defaults;
        AppSettings settings;
        do
        {
            saved = Saved;
            await saved;
            defaults = await _store.LoadAsync(cancellationToken);
            settings = await _settings.LoadAsync(cancellationToken);
        }
        while (saved != Saved);

        _defaults = defaults;
        _points = settings.CustomHeatPoints;
        _read = true;
        Update();
    }

    private void ChangeDefaults(Func<UserDefaults, UserDefaults> change)
    {
        if (_read)
        {
            Save(() => _store.UpdateAsync(change, CancellationToken.None));
        }
    }

    private void ChangeFiles(PrefixMode? mode)
    {
        if (_read)
        {
            Save(async () =>
            {
                if (_notes is not null && (await _notes.NoteAsync()).Count > 0)
                {
                    throw new IOException("A played title's Windows files were not noted.");
                }

                await _store.UpdateAsync(defaults => defaults with { Prefix = mode }, CancellationToken.None);
            });
        }
    }

    // The rows show the new numbers at once, so that a second tap on a stepper counts from the first.
    private void ChangePoints(Func<HeatPoints, HeatPoints> change)
    {
        if (!_read)
        {
            return;
        }

        _points = change(_points);
        Update();
        Save(() => _settings.UpdateAsync(
            saved => saved with { CustomHeatPoints = change(saved.CustomHeatPoints) }, CancellationToken.None));
    }

    private void Save(Func<Task> write) => Saved = SaveAsync(write, Saved, ++_round);

    // One save follows another. After the newest one the page shows what is stored, also after a failure.
    private async Task SaveAsync(Func<Task> write, Task before, int round)
    {
        await before;
        try
        {
            await write();
            _failed = false;
            Log.Write(LogLevel.Information, nameof(DefaultsPageViewModel), "Saved the defaults.");
        }
        catch (Exception exception)
        {
            // Only the exception type is logged; its message can hold a local path.
            _failed = true;
            Log.Write(LogLevel.Error, nameof(DefaultsPageViewModel), $"Saving the defaults failed with {exception.GetType().Name}.");
        }

        if (round == _round)
        {
            try
            {
                _defaults = await _store.LoadAsync(CancellationToken.None);
                _points = (await _settings.LoadAsync(CancellationToken.None)).CustomHeatPoints;
            }
            catch (Exception exception)
            {
                Log.Write(LogLevel.Warning, nameof(DefaultsPageViewModel), $"Reading the defaults failed with {exception.GetType().Name}.");
            }
        }

        Update();
    }

    private void Update()
    {
        var graphics = _defaults.Graphics ?? new GraphicsSettings();
        var play = _defaults.Play ?? new PlaySettings();

        ShowResolution(graphics.RenderScale);
        ShowLimit(graphics.FrameRateCap);
        ShowHeat(graphics.HeatPreset ?? HeatPreset.Balanced);
        ShowUpscaling(graphics.MetalFx);
        ShowShape(graphics.AspectRatio);
        ShowTouch(play.Touch);
        ShowLocale(play.Locale);
        ShowPrograms(_defaults.Translator?.GetValueOrDefault(TranslatorOptions.TsoEnabled) == "0");
        ShowMemory(_defaults.JitPoolMiB);
        ShowFiles(_defaults.Prefix ?? PrefixMode.Shared);
        _coolRate.Number = _points.Normal;
        _coolRate.CanChange = _read;
        _hotRate.Number = _points.High;
        _hotRate.CanChange = _read;

        IReadOnlyList<RowViewModel> picture = graphics.HeatPreset == HeatPreset.Custom
            ? [_resolution, _limit, _heat, _coolRate, _hotRate, _upscaling, _shape]
            : [_resolution, _limit, _heat, _upscaling, _shape];

        // A limit that the session applies holds however hot the phone gets. A title can have one of its own,
        // so the preset can still be chosen.
        var held = graphics.FrameRateCap is { } cap && !GameGraphics.HoldsNothingBack(cap, _refreshRate)
            && GameGraphics.CapDivides(cap, _refreshRate) ? cap : 0;
        var heatNote = UiLanguage.Sentences(
            SettingsTexts.HeatExplained, held > 0 ? TitlePageTexts.RateIsFixed(held) : string.Empty);

        Show(
        [
            new("picture", DefaultsTexts.Picture, picture, _failed ? SettingsTexts.SaveFailed : heatNote),
            new("controls", DefaultsTexts.ControlsAndLanguage, [_touch, _locale]),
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
        var rate = _refreshRate;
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

    private void ShowHeat(HeatPreset chosen)
    {
        _heat.Value = HeatPresetOption.Find(chosen).Name;
        ShowMenu(
            _heat,
            [.. HeatPresetOption.Supported.Select(option => Entry(
                option.Name,
                option.Preset == chosen,
                () => ChangeGraphics(graphics => graphics with { HeatPreset = option.Preset }),
                option.Description))]);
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

    private void ShowTouch(TouchMouseMode? stored) => ShowAutomatic(
        _touch,
        stored is { } set ? TouchModeOption.Find(set).Name : null,
        TouchModeOption.Find(TouchMouseMode.Direct).Name,
        value => ChangePlay(play => play with { Touch = value }),
        [.. TouchModeOption.Supported.Select(option => (
            (TouchMouseMode?)option.Mode, option.Name, option.Description, stored == option.Mode))]);

    private void ShowLocale(string? stored)
    {
        // The file's rules hold the language to the ones that the app offers.
        static string textOf(string tag) => LocaleOption.Find(tag)?.DisplayName ?? tag;
        ShowAutomatic(
            _locale,
            stored is null ? null : textOf(stored),
            textOf(AppSettings.Default.Locale),
            value => ChangePlay(play => play with { Locale = value }),
            [.. LocaleOption.Supported.Select(option => ((string?)option.Tag, option.DisplayName, string.Empty, stored == option.Tag))]);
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
                    () => ChangeDefaults(defaults => defaults with { JitPoolMiB = null }),
                    DefaultsTexts.UsuallyRight),
                .. WithCurrent(CompatLists.OfferedJitPoolSizes, stored).Select(size => Entry(
                    SizeOf(size),
                    stored == size,
                    () => ChangeDefaults(defaults => defaults with { JitPoolMiB = size }))),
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

    private void ChangeGraphics(Func<GraphicsSettings, GraphicsSettings> change) => ChangeDefaults(defaults =>
    {
        var graphics = change(defaults.Graphics ?? new GraphicsSettings());
        return defaults with { Graphics = graphics == new GraphicsSettings() ? null : graphics };
    });

    private void ChangePlay(Func<PlaySettings, PlaySettings> change) => ChangeDefaults(defaults =>
    {
        var play = change(defaults.Play ?? new PlaySettings());
        return defaults with { Play = play == new PlaySettings() ? null : play };
    });

    private void ChangeTso(string? value) => ChangeDefaults(
        defaults => defaults with { Translator = TranslatorOptions.With(defaults.Translator, TranslatorOptions.TsoEnabled, value) });

    // A row whose first entry, Automatic, takes the user's value away. The others are (value, text, second
    // line, ticked).
    private void ShowAutomatic<T>(
        SettingRowViewModel row,
        string? stored,
        string appsOwn,
        Action<T?> choose,
        IReadOnlyList<(T? Value, string Text, string Detail, bool Ticked)> offered)
    {
        row.Value = stored ?? DefaultsTexts.Automatic;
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
        row.CanChange = _read;
        IReadOnlyList<IReadOnlyList<ShelfMenuItem>> menu = _read ? sections : [];
        if (!_read)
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
