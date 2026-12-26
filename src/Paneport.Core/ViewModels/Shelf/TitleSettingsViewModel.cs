// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Paneport.Core.Compat;
using Paneport.Core.Heat;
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
    private readonly ISettingsStore _settings;
    private readonly ILog _log;
    private readonly SettingRowViewModel _resolution = new(GraphicsTexts.Resolution);
    private readonly SettingRowViewModel _limit = new(GraphicsTexts.FrameRateLimit);
    private readonly SettingRowViewModel _whenHot = new(TitlePageTexts.FrameRateWhenHot);
    private readonly SettingRowViewModel _upscaling = new(GraphicsTexts.Upscaling);
    private readonly SettingRowViewModel _shape = new(GraphicsTexts.AspectRatioHeading);
    private HeatPreset? _appPreset;

    internal TitleSettingsViewModel(
        TitleId id, string name, CompatDatabase compat, double refreshRate, ISettingsStore settings, ILog log)
    {
        ArgumentNullException.ThrowIfNull(settings);
        _graphics = new GameGraphicsViewModel(id, name, compat, refreshRate, log);
        _graphics.PropertyChanged += OnGraphicsChanged;
        _settings = settings;
        _log = log;
        Rows = [_resolution, _limit, _whenHot, _upscaling, _shape];
    }

    /// <summary>Gets the heading over the rows.</summary>
    public string Header { get; } = TitlePageTexts.Settings;

    /// <summary>
    /// Gets the rows: the resolution, the frame rate limit, the frame rate when hot, the upscaling and the
    /// aspect ratio.
    /// </summary>
    public IReadOnlyList<SettingRowViewModel> Rows { get; }

    /// <summary>Gets the note under the rows.</summary>
    [ObservableProperty]
    public partial string Note { get; private set; } = string.Empty;

    /// <summary>Gets whether the title has a value of its own that can be taken away.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ResetCommand))]
    public partial bool CanReset { get; private set; }

    /// <summary>Gets what the button that takes all of them away says.</summary>
    public string ResetText { get; } = TitlePageTexts.UseDefaultsForAll;

    // Reads the app's preset and the title's entries afresh.
    internal async Task LoadAsync(CancellationToken cancellationToken) =>
        await Task.WhenAll(ReadAppPresetAsync(cancellationToken), ReadEntriesAsync(cancellationToken));

    [RelayCommand(CanExecute = nameof(CanReset))]
    private async Task ResetAsync()
    {
        _graphics.Change(_ => new GraphicsSettings());
        await _graphics.Saved;
    }

    private async Task ReadAppPresetAsync(CancellationToken cancellationToken)
    {
        try
        {
            _appPreset = (await _settings.LoadAsync(cancellationToken)).HeatPreset;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _log.Write(LogLevel.Warning, nameof(TitleSettingsViewModel), $"Reading the app's settings failed with {exception.GetType().Name}.");
            _appPreset = AppSettings.Default.HeatPreset;
        }

        Show();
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
        if (_graphics.Shown is not { } title || _graphics.LoadError is not null || _appPreset is not { } appPreset)
        {
            ShowNothing();
            return;
        }

        var own = title.Device.Entry?.Graphics ?? new GraphicsSettings();
        var recommended = title.Bundled.Entry?.Graphics ?? new GraphicsSettings();
        var rate = _graphics.RefreshRate;

        ShowRow(
            _resolution,
            own.RenderScale,
            recommended.RenderScale,
            1,
            _graphics.Resolutions.Select(option => option.Value),
            PercentOf,
            (graphics, value) => graphics with { RenderScale = value });

        // As a value of the menu, 0 is no limit. The title's own "no limit" is the refresh rate, which no game
        // passes, because a missing value would give way to the reviewed one.
        int? offeredAs(int? cap) => cap is { } set && GameGraphics.HoldsNothingBack(set, rate) ? 0 : cap;
        ShowRow(
            _limit,
            offeredAs(own.FrameRateCap),
            offeredAs(recommended.FrameRateCap),
            0,
            _graphics.FrameRates.Select(option => (int)option.Value)
                .Where(cap => cap > 0 || rate > 0 || recommended.FrameRateCap is null),
            cap => LimitOf(cap, rate),
            (graphics, value) => graphics with { FrameRateCap = value == 0 ? (rate == 0 ? null : rate) : value });

        // A limit that the session applies holds however hot the phone gets.
        var fixedRate = offeredAs(own.FrameRateCap ?? recommended.FrameRateCap) is > 0 and { } held
            && GameGraphics.CapDivides(held, rate) ? held : 0;
        ShowRow(
            _whenHot,
            own.HeatPreset,
            null,
            appPreset,
            _graphics.HeatPresets.Where(choice => choice.Preset is not null).Select(choice => choice.Preset!.Value),
            preset => HeatPresetOption.Find(preset).Name,
            (graphics, value) => graphics with { HeatPreset = value },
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
            MetalFxMode.Off,
            [MetalFxMode.Off, MetalFxMode.Spatial],
            mode => mode == MetalFxMode.Spatial ? TitlePageTexts.Sharper : TitlePageTexts.Plain,
            (graphics, value) => graphics with { MetalFx = value },
            mode => mode == MetalFxMode.Spatial ? TitlePageTexts.SharperHelps : string.Empty);

        ShowRow(
            _shape,
            own.AspectRatio,
            recommended.AspectRatio,
            AspectRatio.Screen,
            Enum.GetValues<AspectRatio>(),
            GameGraphicsViewModel.ShapeName,
            (graphics, value) => graphics with { AspectRatio = value },
            GameGraphicsViewModel.ShapeDetail);

        var owned = (own.RenderScale is null ? 0 : 1) + (own.FrameRateCap is null ? 0 : 1)
            + (own.HeatPreset is null ? 0 : 1) + (own.MetalFx is null ? 0 : 1) + (own.AspectRatio is null ? 0 : 1);
        CanReset = owned > 0 && _graphics.CanChange;
        Note = _graphics.Problem.Length > 0
            ? _graphics.Problem
            : UiLanguage.Sentences(
                owned == 0 ? TitlePageTexts.AllFollow
                    : owned == Rows.Count ? TitlePageTexts.AllAreOwn
                    : TitlePageTexts.SomeAreOwn(owned),
                Rows.Any(row => row.Mark == SettingMark.Recommended) ? TitlePageTexts.RecommendedExplained : string.Empty,
                fixedRate > 0 ? TitlePageTexts.RateIsFixed(fixedRate) : string.Empty);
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

        CanReset = false;
        Note = _graphics.LoadError ?? string.Empty;
    }

    // One row: the value in force, its mark and its menu, whose first entry takes the title's own value away.
    private void ShowRow<T>(
        SettingRowViewModel row,
        T? own,
        T? recommended,
        T fallback,
        IEnumerable<T> offered,
        Func<T, string> textOf,
        Func<GraphicsSettings, T?, GraphicsSettings> set,
        Func<T, string>? detailOf = null)
        where T : struct
    {
        row.Value = textOf(own ?? recommended ?? fallback);
        row.Mark = own is not null ? SettingMark.Own : recommended is not null ? SettingMark.Recommended : SettingMark.None;
        row.CanChange = _graphics.CanChange;

        ShelfMenuItem item(string text, T? value, bool ticked, string detail = "") =>
            new(text, new RelayCommand(() => _graphics.Change(graphics => set(graphics, value))), ticked, detail);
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

    internal static bool SameEntries(
        IReadOnlyList<IReadOnlyList<ShelfMenuItem>> left, IReadOnlyList<IReadOnlyList<ShelfMenuItem>> right) =>
        left.Count == right.Count && left.Zip(right).All(sections => sections.First
            .Select(item => (item.Text, item.Detail, item.IsChecked))
            .SequenceEqual(sections.Second.Select(item => (item.Text, item.Detail, item.IsChecked))));

    private static string PercentOf(double scale) =>
        string.Create(CultureInfo.InvariantCulture, $"{Math.Round(scale * 100, 1)}%");

    private static string LimitOf(int cap, int refreshRate) =>
        cap == 0 ? GraphicsTexts.NoLimit
        : GameGraphics.CapDivides(cap, refreshRate) ? cap.ToString(CultureInfo.InvariantCulture)
        : GraphicsTexts.FrameRateNotUsed(cap);
}
