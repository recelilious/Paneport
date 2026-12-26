// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Paneport.Core.Compat;
using Paneport.Core.Logging;

namespace Paneport.Core.ViewModels.Shelf;

/// <summary>
/// The page of a title's advanced settings, its compatibility fields
/// (<c>docs/design/native-pages.md</c> section 11).
/// </summary>
/// <remarks>
/// It shares the state and the saves of the title's page. For these fields a reviewed value goes before the
/// user's default (C-0008 section 1), and a title that has been started keeps its Windows files unless the
/// user changes them after the page has said what that does to the saves (C-0008 section 5).
/// </remarks>
public sealed partial class TitleAdvancedViewModel : RowsPageViewModel
{
    private const string TsoKey = "TSOEnabled";

    private static readonly int[] s_poolSizes = [256, 512, 896];

    private readonly TitleSettingsViewModel _settings;
    private readonly GameGraphicsViewModel _title;
    private readonly SettingRowViewModel _programs = new(DefaultsTexts.HowProgramsRun);
    private readonly SettingRowViewModel _memory = new(DefaultsTexts.TranslationMemory);
    private readonly SettingRowViewModel _files = new(DefaultsTexts.WindowsFiles);

    // The Windows files that wait for the player's yes, or null.
    private PrefixMode? _asks;
    private bool _shown;
    private bool _shownBefore;

    internal TitleAdvancedViewModel(TitleSettingsViewModel settings, GameGraphicsViewModel title, ILog log)
        : base(log)
    {
        _settings = settings;
        _title = title;
    }

    /// <inheritdoc/>
    public override string Header => DefaultsTexts.AdvancedSettings;

    // The reading that the latest return to the page started, which nothing else awaits; tests do.
    internal Task Reload { get; private set; } = Task.CompletedTask;

    // Whether the title's Windows files are ones that the player chose: the device layer also notes them at a
    // title's first start, which is no choice.
    internal static bool HasOwnFiles(CompatTitle title) =>
        title.Device.Entry?.Prefix is { } noted && noted != FilesWithoutItsOwn(title);

    // Whether the title says how its programs run.
    internal static bool HasOwnWayToRun(CompatTitle title) => FasterOf(title.Device.Entry?.Translator) is not null;

    /// <inheritdoc/>
    protected override async Task OnLoadAsync(CancellationToken cancellationToken)
    {
        await _settings.LoadAsync(cancellationToken);
        if (_title.LoadError is not null)
        {
            // The model logged what failed; this page says the same as it would.
            throw new InvalidOperationException();
        }

        Update();
    }

    /// <inheritdoc/>
    protected override void OnShown()
    {
        _shown = true;
        _title.PropertyChanged += OnTitleChanged;
        Update();

        // The first showing is followed by the load. A later one reads what may have changed meanwhile.
        if (_shownBefore)
        {
            Reload = ReloadAsync();
        }

        _shownBefore = true;
    }

    /// <inheritdoc/>
    protected override void OnHidden()
    {
        _shown = false;
        _title.PropertyChanged -= OnTitleChanged;
        _asks = null;
        Update();
    }

    private async Task ReloadAsync()
    {
        try
        {
            await _settings.LoadAsync(CancellationToken.None);
        }
        catch (Exception exception)
        {
            Log.Write(LogLevel.Warning, nameof(TitleAdvancedViewModel), $"Reading the settings failed with {exception.GetType().Name}.");
        }
    }

    private void OnTitleChanged(object? sender, PropertyChangedEventArgs e) => Update();

    private static PrefixMode FilesWithoutItsOwn(CompatTitle title) =>
        title.Bundled.Entry?.Prefix ?? title.Defaults.Prefix ?? PrefixMode.Shared;

    // Whether the options ask for the faster way, or null where they say nothing of it.
    private static bool? FasterOf(IReadOnlyDictionary<string, string>? options) =>
        options is not null && options.TryGetValue(TsoKey, out var value) ? value == "0" : null;

    private void Update()
    {
        var title = _title.LoadError is null ? _title.Shown : null;
        if (title is null)
        {
            foreach (var row in (SettingRowViewModel[])[_programs, _memory, _files])
            {
                row.Value = string.Empty;
                row.Mark = SettingMark.None;
                row.CanChange = false;
                row.Menu = [];
            }
        }
        else
        {
            ShowPrograms(title);
            ShowMemory(title);
            ShowFiles(title);
        }

        var recommended = _programs.Mark == SettingMark.Recommended || _memory.Mark == SettingMark.Recommended
            || _files.Mark == SettingMark.Recommended;
        var footer = _title.Problem.Length > 0
            ? _title.Problem
            : UiLanguage.Sentences(
                DefaultsTexts.ChangeOnlyWhenItFails,
                recommended ? TitlePageTexts.RecommendedExplained : string.Empty);

        // Outside the screen no alert can stand.
        var question = !_shown || _asks is null ? null : new TitleQuestion(
            DefaultsTexts.ChangeFilesQuestion,
            DefaultsTexts.SavesStay,
            DefaultsTexts.Change,
            ChangeFilesCommand,
            CommonTexts.Cancel,
            KeepFilesCommand,
            IsDestructive: false);
        Show([new("compatibility", DefaultsTexts.Compatibility, [_programs, _memory, _files], footer)], question);
    }

    private void ShowPrograms(CompatTitle title)
    {
        static string textOf(bool faster) => faster ? DefaultsTexts.Faster : DefaultsTexts.Safe;
        var own = FasterOf(title.Device.Entry?.Translator);
        var reviewed = FasterOf(title.Bundled.Entry?.Translator);
        var fallback = FasterOf(title.Defaults.Translator) ?? false;

        void choose(string? value) => _title.ChangeEntry(
            entry => entry with { Translator = TranslatorOptions.With(entry.Translator, TsoKey, value) });
        ShowRow(
            _programs,
            textOf(own ?? reviewed ?? fallback),
            MarkOf(own is not null, reviewed is not null),
            [First(reviewed is { } set ? textOf(set) : null, textOf(fallback), own is null, () => choose(null))],
            [
                Entry(DefaultsTexts.Safe, own == false, () => choose("1")),
                Entry(DefaultsTexts.Faster, own == true, () => choose("0"), DefaultsTexts.FasterExplained),
            ]);
    }

    private void ShowMemory(CompatTitle title)
    {
        static string textOf(int? size) =>
            size is { } set ? DefaultsPageViewModel.SizeOf(set) : DefaultsTexts.Automatic;
        var own = title.Device.Entry?.JitPoolMiB;
        var reviewed = title.Bundled.Entry?.JitPoolMiB;
        var fallback = title.Defaults.JitPoolMiB;

        void choose(int? size) => _title.ChangeEntry(entry => entry with { JitPoolMiB = size });
        ShowRow(
            _memory,
            textOf(own ?? reviewed ?? fallback),
            MarkOf(own is not null, reviewed is not null),
            [First(reviewed is null ? null : textOf(reviewed), textOf(fallback), own is null, () => choose(null))],
            [
                .. (own is { } other && !s_poolSizes.Contains(other) ? s_poolSizes.Append(other) : s_poolSizes)
                    .Select(size => Entry(textOf(size), own == size, () => choose(size))),
            ]);
    }

    private void ShowFiles(CompatTitle title)
    {
        static string textOf(PrefixMode mode) =>
            mode == PrefixMode.Isolated ? DefaultsTexts.ItsOwn : DefaultsTexts.Shared;
        var noted = title.Device.Entry?.Prefix;
        var reviewed = title.Bundled.Entry?.Prefix;
        var without = FilesWithoutItsOwn(title);

        ShelfMenuItem choice(PrefixMode mode, string detail = "") => Entry(
            textOf(mode),
            noted == mode,
            () => ChooseFiles(mode),
            detail);
        IReadOnlyList<ShelfMenuItem> choices =
            [choice(PrefixMode.Shared), choice(PrefixMode.Isolated, DefaultsTexts.ItsOwnExplained)];

        // Once they are noted, there is no going back to "whatever the default says".
        ShowRow(
            _files,
            textOf(noted ?? without),
            MarkOf(HasOwnFiles(title), reviewed is not null),
            noted is null
                ? [[First(reviewed is { } set ? textOf(set) : null, textOf(without), ticked: true, () => { })], choices]
                : [choices]);
    }

    private static SettingMark MarkOf(bool own, bool recommended) =>
        own ? SettingMark.Own : recommended ? SettingMark.Recommended : SettingMark.None;

    // The entry that follows the reviewed value, or else the default.
    private static ShelfMenuItem First(string? reviewed, string fallback, bool ticked, Action choose) => Entry(
        reviewed is null ? TitlePageTexts.UseDefault(fallback) : TitlePageTexts.UseRecommended(reviewed),
        ticked,
        choose);

    private static ShelfMenuItem Entry(string text, bool ticked, Action choose, string detail = "") =>
        new(text, new RelayCommand(choose), ticked, detail);

    private void ShowRow(
        SettingRowViewModel row, string value, SettingMark mark, params IReadOnlyList<IReadOnlyList<ShelfMenuItem>> menu)
    {
        row.Value = value;
        row.Mark = mark;
        row.CanChange = _title.CanChange;
        if (!TitleSettingsViewModel.SameEntries(row.Menu, menu))
        {
            row.Menu = menu;
        }
    }

    // Saves of a title that has not been started are at once. One that has been started is asked first, because
    // its saves stay in the Windows files that it used.
    private void ChooseFiles(PrefixMode mode)
    {
        var noted = _title.Shown?.Device.Entry?.Prefix;
        if (noted is null)
        {
            // A start that noted them meanwhile keeps them: the page then asks.
            _title.ChangeEntry(entry => entry.Prefix is null ? entry with { Prefix = mode } : entry);
        }
        else if (noted != mode && _title.CanChange)
        {
            _asks = mode;
            Update();
        }
    }

    [RelayCommand]
    private void ChangeFiles()
    {
        var mode = _asks;
        _asks = null;
        if (mode is { } chosen)
        {
            _title.ChangeEntry(entry => entry with { Prefix = chosen });
        }

        Update();
    }

    [RelayCommand]
    private void KeepFiles()
    {
        _asks = null;
        Update();
    }
}
