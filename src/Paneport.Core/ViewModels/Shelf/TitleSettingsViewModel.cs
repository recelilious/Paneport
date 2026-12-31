// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Paneport.Core.Compat;
using Paneport.Core.Controls;
using Paneport.Core.Heat;
using Paneport.Core.Input;
using Paneport.Core.Library;
using Paneport.Core.Logging;
using Paneport.Core.Sessions;
using Paneport.Core.Settings;

namespace Paneport.Core.ViewModels.Shelf;

/// <summary>
/// The rows of a title's settings (<c>docs/design/native-pages.md</c> section 11): the value of each that the
/// next start uses, where it comes from, and what else can be chosen.
/// </summary>
/// <remarks><see cref="GameGraphicsViewModel"/> keeps the rules on reading, saving and what is offered.</remarks>
public sealed partial class TitleSettingsViewModel : ObservableObject
{
    private readonly GameGraphicsViewModel _graphics;
    private readonly TitleId _id;
    private readonly PresetPages? _presetPages;
    private int _presetsRound;
    private bool _presetHasShape;
    private readonly string _automaticLocale;
    private readonly SettingRowViewModel _resolution = new(GraphicsTexts.Resolution);
    private readonly SettingRowViewModel _limit = new(GraphicsTexts.FrameRateLimit);
    private readonly SettingRowViewModel _whenHot = new(TitlePageTexts.FrameRateWhenHot);
    private readonly SettingRowViewModel _upscaling = new(GraphicsTexts.Upscaling);
    private readonly SettingRowViewModel _shape = new(GraphicsTexts.AspectRatioHeading);
    private readonly SettingRowViewModel _controls = new(SettingsTexts.ControlsHeading);
    private readonly SettingRowViewModel _locale = new(SettingsTexts.LocaleHeading);

    internal TitleSettingsViewModel(
        TitleId id,
        string name,
        CompatDatabase compat,
        double refreshRate,
        PlayedPrefixNotes? notes,
        INavigator navigator,
        ILog log,
        PresetPages? presets = null,
        bool isBuiltIn = false)
    {
        _graphics = new GameGraphicsViewModel(id, name, compat, refreshRate, log);
        _graphics.PropertyChanged += OnGraphicsChanged;
        _id = id;
        _automaticLocale = compat.AutomaticLocale;
        _presetPages = presets;
        IsBuiltIn = isBuiltIn;
        Presets = presets is null ? null : new(new AsyncRelayCommand(
            token => navigator.PushAsync(presets.Open(id, name, log), token)));
        Rows = [_resolution, _limit, _whenHot, _upscaling, _shape, _controls, _locale];
        Advanced = new(DefaultsTexts.AdvancedSettings, RowKind.Page, new AsyncRelayCommand(
            token => navigator.PushAsync(new TitleAdvancedViewModel(this, _graphics, notes, log), token)));
    }

    // Whether the title is the check program that the app brings.
    internal bool IsBuiltIn { get; }

    /// <summary>Gets the heading over the rows.</summary>
    public string Header { get; } = TitlePageTexts.Settings;

    /// <summary>
    /// Gets the rows: the resolution, the frame rate limit, the frame rate when hot, the upscaling, the
    /// aspect ratio, the on-screen controls and the program's language.
    /// </summary>
    public IReadOnlyList<SettingRowViewModel> Rows { get; }

    /// <summary>
    /// Gets the card of the preset in use, which stands on its own below the rows and opens the page of the control
    /// presets, or null where no presets are kept.
    /// </summary>
    public PresetCardViewModel? Presets { get; }

    // The latest reading of the preset in use, which does not fail; tests await it.
    internal Task PresetsRead { get; private set; } = Task.CompletedTask;

    /// <summary>Gets the row below the others, which opens the page of the advanced settings.</summary>
    public PlainRowViewModel Advanced { get; }

    /// <summary>Gets the note under the rows.</summary>
    [ObservableProperty]
    public partial string Note { get; private set; } = string.Empty;

    /// <summary>Gets whether the title has a value, or a choice of control presets, that can be taken away.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ResetCommand))]
    public partial bool CanReset { get; private set; }

    /// <summary>Gets what the button that takes all of them away says.</summary>
    public string ResetText { get; } = TitlePageTexts.UseDefaultsForAll;

    // The state and the saves, which the advanced page shares.
    internal GameGraphicsViewModel Graphics => _graphics;

    // Reads the title's entries and the user's defaults afresh.
    internal Task LoadAsync(CancellationToken cancellationToken) => ReadEntriesAsync(cancellationToken);

    [RelayCommand(CanExecute = nameof(CanReset))]
    private async Task ResetAsync()
    {
        // Not the Windows files, which the title's saves lie in, and no other option of the
        // translator. Not the choice to start without Steam either, which is no setting of how the
        // title runs.
        _graphics.ChangeEntry(entry => entry with
        {
            Graphics = null,
            Play = null,
            ControlPresets = null,
            JitPoolMiB = null,
            Translator = TranslatorOptions.With(entry.Translator, TranslatorOptions.TsoEnabled, null),
        });
        await _graphics.Saved;
    }

    // A read beside a save could show the file as it was before the save, after the save had shown it.
    private async Task ReadEntriesAsync(CancellationToken cancellationToken)
    {
        Task saved;
        do
        {
            saved = _graphics.Saved;
            await saved;
        }
        while (saved != _graphics.Saved);

        await _graphics.LoadAsync(cancellationToken);
        Show();
        await PresetsRead;
    }

    private void OnGraphicsChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(GameGraphicsViewModel.Shown) or nameof(GameGraphicsViewModel.Problem)
            or nameof(GameGraphicsViewModel.CanChange))
        {
            Show();
        }
    }

    private void Show()
    {
        if (_graphics.Shown is not { } title || _graphics.LoadError is not null)
        {
            ShowNothing();
            return;
        }

        var own = title.Device.Entry?.Graphics ?? new GraphicsSettings();
        var user = title.Defaults.Graphics ?? new GraphicsSettings();
        var reviewed = title.Bundled.Entry?.Graphics ?? new GraphicsSettings();

        // The user's default wins over the reviewed value, which is then not recommended any more.
        var recommended = new GraphicsSettings
        {
            RenderScale = user.RenderScale is null ? reviewed.RenderScale : null,
            MetalFx = user.MetalFx is null ? reviewed.MetalFx : null,
            FrameRateCap = user.FrameRateCap is null ? reviewed.FrameRateCap : null,
            AspectRatio = user.AspectRatio is null ? reviewed.AspectRatio : null,
        };
        var rate = _graphics.RefreshRate;

        ShowRow(
            _resolution,
            own.RenderScale,
            recommended.RenderScale,
            user.RenderScale ?? 1,
            _graphics.Resolutions.Select(option => option.Value),
            PercentOf,
            OfGraphics<double?>((graphics, value) => graphics with { RenderScale = value }));

        // As a value of the menu, 0 is no limit. The title's own "no limit" is the refresh rate, which no game
        // passes, because a missing value would give way to the reviewed one.
        int? offeredAs(int? cap) => cap is { } set && GameGraphics.HoldsNothingBack(set, rate) ? 0 : cap;
        ShowRow(
            _limit,
            offeredAs(own.FrameRateCap),
            offeredAs(recommended.FrameRateCap),
            offeredAs(user.FrameRateCap) ?? 0,
            _graphics.FrameRates.Select(option => (int)option.Value)
                .Where(cap => cap > 0 || rate > 0 || (user.FrameRateCap ?? reviewed.FrameRateCap) is null),
            cap => LimitOf(cap, rate),
            OfGraphics<int?>((graphics, value) => graphics with { FrameRateCap = value == 0 ? (rate == 0 ? null : rate) : value }));

        // A limit that the session applies holds however hot the phone gets.
        var fixedRate = offeredAs(own.FrameRateCap ?? user.FrameRateCap ?? reviewed.FrameRateCap) is > 0 and { } held
            && GameGraphics.CapDivides(held, rate) ? held : 0;
        ShowRow(
            _whenHot,
            own.HeatPreset,
            null,
            user.HeatPreset ?? HeatPreset.Balanced,
            _graphics.HeatPresets.Where(choice => choice.Preset is not null).Select(choice => choice.Preset!.Value),
            preset => HeatPresetOption.Find(preset).Name,
            OfGraphics<HeatPreset?>((graphics, value) => graphics with { HeatPreset = value }),
            preset => HeatPresetOption.Find(preset).Description);
        if (fixedRate > 0)
        {
            _whenHot.Value = TitlePageTexts.NotUsed;
            _whenHot.Mark = SettingMark.None;
            _whenHot.CanChange = false;
        }

        ShowRow(
            _upscaling,
            own.MetalFx,
            recommended.MetalFx,
            user.MetalFx ?? MetalFxMode.Off,
            [MetalFxMode.Off, MetalFxMode.Spatial],
            mode => mode == MetalFxMode.Spatial ? TitlePageTexts.Sharper : TitlePageTexts.Plain,
            OfGraphics<MetalFxMode?>((graphics, value) => graphics with { MetalFx = value }),
            mode => mode == MetalFxMode.Spatial ? TitlePageTexts.SharperHelps : string.Empty);

        ShowTheShape(own, recommended, user, title.Effective.Play.Controls);

        // The controls and the language are preferences, so the user's default goes before the reviewed value.
        var ownPlay = title.Device.Entry?.Play ?? new PlaySettings();
        var userPlay = title.Defaults.Play ?? new PlaySettings();
        var reviewedPlay = title.Bundled.Entry?.Play ?? new PlaySettings();
        ShowRow(
            _controls,
            OfferedAs(ownPlay.Controls),
            userPlay.Controls is null ? OfferedAs(reviewedPlay.Controls) : null,
            OfferedAs(userPlay.Controls) ?? ControlsMode.Auto,
            s_controls,
            ControlsName,
            (entry, value) => OwnEntry.WithPlay(entry, play => play with { Controls = value }),
            ControlsDetail);
        ShowRow(
            _locale,
            LanguageOf(ownPlay.Locale),
            userPlay.Locale is null ? LanguageOf(reviewedPlay.Locale) : null,
            new Language(userPlay.Locale ?? _automaticLocale),
            LocaleOption.Supported.Select(option => new Language(option.Tag)),
            language => LocaleOption.Find(language.Tag)?.DisplayName ?? language.Tag,
            (entry, value) => OwnEntry.WithPlay(entry, play => play with { Locale = value?.Tag }));

        var owned = (own.RenderScale is null ? 0 : 1) + (own.FrameRateCap is null ? 0 : 1)
            + (own.HeatPreset is null ? 0 : 1) + (own.MetalFx is null ? 0 : 1) + (own.AspectRatio is null ? 0 : 1)
            + (ownPlay.Controls is null ? 0 : 1) + (ownPlay.Locale is null ? 0 : 1)
            + (title.Device.Entry?.JitPoolMiB is null ? 0 : 1) + (TitleAdvancedViewModel.HasOwnWayToRun(title) ? 1 : 0);

        // The Windows files are counted, and the reset leaves them.
        // The choice of control presets is no setting of the count, and the reset takes it away too.
        var adjusted = title.Device.Entry?.ControlPresets is not null;
        CanReset = (owned > 0 || adjusted) && _graphics.CanChange;
        PresetsRead = ReadPresetsAsync();
        owned += !IsBuiltIn && TitleAdvancedViewModel.HasOwnFiles(title) ? 1 : 0;
        Note = _graphics.Problem.Length > 0
            ? _graphics.Problem
            : UiLanguage.Sentences(
                owned == 0 ? TitlePageTexts.AllFollow
                    : owned == Rows.Count + TitleAdvancedViewModel.RowsOf(IsBuiltIn) ? TitlePageTexts.AllAreOwn
                    : TitlePageTexts.SomeAreOwn(owned),
                adjusted ? TitlePageTexts.ControlsAdjustedToo : string.Empty,
                Rows.Any(row => row.Mark == SettingMark.Recommended) ? TitlePageTexts.RecommendedExplained : string.Empty,
                fixedRate > 0 ? TitlePageTexts.RateIsFixed(fixedRate) : string.Empty);
    }

    // A preset that gives the picture a shape of its own goes before the title's, so there is nothing to choose here. With
    // the controls hidden a start leaves the preset's picture out, and the title's shape counts.
    private void ShowTheShape(
        GraphicsSettings own, GraphicsSettings recommended, GraphicsSettings user, ControlsMode? controls)
    {
        ShowRow(
            _shape,
            own.AspectRatio,
            recommended.AspectRatio,
            user.AspectRatio ?? AspectRatio.Screen,
            Enum.GetValues<AspectRatio>(),
            GameGraphicsViewModel.ShapeName,
            OfGraphics<AspectRatio?>((graphics, value) => graphics with { AspectRatio = value }),
            GameGraphicsViewModel.ShapeDetail);
        if (_presetHasShape && TitlePlaySettings.ShowsOnScreenControls(controls))
        {
            _shape.Value = ControlPresetTexts.SetByThePreset;
            _shape.Mark = SettingMark.None;
            _shape.CanChange = false;
        }
    }

    private void ShowNothing()
    {
        foreach (var row in Rows)
        {
            row.Value = string.Empty;
            row.Mark = SettingMark.None;
            row.CanChange = false;
            row.Menu = [];
        }

        _presetsRound++;
        Presets?.Show(null);
        CanReset = false;
        Note = _graphics.LoadError ?? string.Empty;
    }

    // The newest reading is the one that shows.
    private async Task ReadPresetsAsync()
    {
        var round = ++_presetsRound;
        if (_presetPages is { } pages && Presets is { } card
            && await pages.Library.ListAsync(_id, CancellationToken.None) is { } list
            && round == _presetsRound)
        {
            var preset = list.Of(list.Kind).InForce.Preset;
            card.Show(preset);
            if (preset.Picture.HasOwnShape != _presetHasShape)
            {
                _presetHasShape = preset.Picture.HasOwnShape;
                Show();
            }
        }
    }

    // One row: the value in force, its mark and its menu, whose first entry takes the title's own value away.
    private void ShowRow<T>(
        SettingRowViewModel row,
        T? own,
        T? recommended,
        T fallback,
        IEnumerable<T> offered,
        Func<T, string> textOf,
        Func<TitleEntry, T?, TitleEntry> set,
        Func<T, string>? detailOf = null)
        where T : struct
    {
        row.Value = textOf(own ?? recommended ?? fallback);
        row.Mark = own is not null ? SettingMark.Own : recommended is not null ? SettingMark.Recommended : SettingMark.None;
        row.CanChange = _graphics.CanChange;

        ShelfMenuItem item(string text, T? value, bool ticked, string detail = "") =>
            new(text, new RelayCommand(() => _graphics.ChangeEntry(entry => set(entry, value))), ticked, detail);
        var first = recommended is { } reviewed
            ? TitlePageTexts.UseRecommended(textOf(reviewed))
            : TitlePageTexts.UseDefault(textOf(fallback));
        IReadOnlyList<IReadOnlyList<ShelfMenuItem>> menu =
        [
            [item(first, null, own is null)],
            [.. offered.Select(value => item(
                textOf(value),
                value,
                EqualityComparer<T?>.Default.Equals(own, value),
                detailOf?.Invoke(value) ?? string.Empty))],
        ];
        if (!SameEntries(row.Menu, menu))
        {
            row.Menu = menu;
        }
    }

    private static Func<TitleEntry, T, TitleEntry> OfGraphics<T>(Func<GraphicsSettings, T, GraphicsSettings> set) =>
        (entry, value) => GameGraphicsViewModel.WithGraphics(entry, graphics => set(graphics, value));

    // The pages offer two of the four values, shown and hidden, which every value comes down to for now.
    internal static readonly ControlsMode[] s_controls = [ControlsMode.Auto, ControlsMode.TouchOnly];

    internal static ControlsMode? OfferedAs(ControlsMode? controls) => controls is null ? null
        : TitlePlaySettings.ShowsOnScreenControls(controls) ? ControlsMode.Auto
        : ControlsMode.TouchOnly;

    internal static string ControlsName(ControlsMode controls) => TitlePlaySettings.ShowsOnScreenControls(controls)
        ? SettingsTexts.ControlsShown
        : SettingsTexts.ControlsHidden;

    internal static string ControlsDetail(ControlsMode controls) => TitlePlaySettings.ShowsOnScreenControls(controls)
        ? SettingsTexts.ControlsShownExplained
        : SettingsTexts.ControlsHiddenExplained;

    private static Language? LanguageOf(string? tag) => tag is null ? null : new Language(tag);

    internal static bool SameEntries(
        IReadOnlyList<IReadOnlyList<ShelfMenuItem>> left, IReadOnlyList<IReadOnlyList<ShelfMenuItem>> right) =>
        left.Count == right.Count && left.Zip(right).All(sections => sections.First
            .Select(item => (item.Text, item.Detail, item.IsChecked))
            .SequenceEqual(sections.Second.Select(item => (item.Text, item.Detail, item.IsChecked))));

    internal static string PercentOf(double scale) =>
        string.Create(CultureInfo.InvariantCulture, $"{Math.Round(scale * 100, 1)}%");

    internal static string LimitOf(int cap, int refreshRate) =>
        cap == 0 ? GraphicsTexts.NoLimit
        : GameGraphics.CapDivides(cap, refreshRate) ? cap.ToString(CultureInfo.InvariantCulture)
        : GraphicsTexts.FrameRateNotUsed(cap);

    // A language's tag as a value of a row.
    private readonly record struct Language(string Tag);
}
