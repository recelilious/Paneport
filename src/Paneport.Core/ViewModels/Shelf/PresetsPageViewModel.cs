// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Paneport.Core.Controls;
using Paneport.Core.Hosting;
using Paneport.Core.Library;
using Paneport.Core.Logging;

namespace Paneport.Core.ViewModels.Shelf;

/// <summary>
/// The page of the control presets of a title, or of the user's defaults, which every title without a choice of its
/// own uses.
/// </summary>
/// <remarks><see cref="ControlPresetLibrary"/> holds the rules on the list and its changes.</remarks>
public sealed partial class PresetsPageViewModel : RowsPageViewModel, IRefusalSource
{
    private readonly TitleId? _place;
    private readonly ControlPresetLibrary _library;
    private readonly ControlPresetDesk _desk;
    private readonly ITextClipboard? _clipboard;
    private readonly string _useText;
    private readonly ChoiceRowViewModel _kind;
    private readonly SwitchRowViewModel _noMouse;
    private readonly Dictionary<string, PresetRowViewModel> _rows = new(StringComparer.Ordinal);
    private ControlPresetList? _list;
    private TitleQuestion? _question;
    private string _note = string.Empty;

    // The name that was refused, which is asked for again once the refusal is read.
    private (string Id, string Typed)? _again;
    private bool _shownBefore;
    private int _round;

    internal PresetsPageViewModel(
        TitleId? place,
        string name,
        ControlPresetLibrary library,
        ControlPresetDesk desk,
        ITextClipboard? clipboard,
        ILog log)
        : base(log)
    {
        _place = place;
        _library = library;
        _desk = desk;
        _clipboard = clipboard;
        _useText = place is null ? ControlPresetTexts.UseAsDefault : ControlPresetTexts.UseFor(name);
        _kind = new(
            ControlPresetTexts.Presets,
            [.. Enum.GetValues<ControlPresetKind>().Select(ControlPresetTexts.OfTheKind)],
            index => Change(() => _library.UseKindAsync(_place, (ControlPresetKind)index)));
        _noMouse = new(OverlayTexts.DisableTouchMouse, DisableTouchMouse)
        {
            Detail = ControlPresetTexts.TouchMouseExplained,
        };
    }

    /// <inheritdoc/>
    public override string Header => ControlPresetTexts.Presets;

    /// <summary>Gets the menu of the plus.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<IReadOnlyList<ShelfMenuItem>> Add { get; private set; } = [];

    /// <summary>Gets what a screen reader calls the plus.</summary>
    public string AddText { get; } = ControlPresetTexts.AddPreset;

    /// <summary>Gets the name that is asked for, or null.</summary>
    [ObservableProperty]
    public partial NameQuestion? NameQuestion { get; private set; }

    /// <summary>Gets the sheet that shows a preset as a text, or null while it is closed.</summary>
    [ObservableProperty]
    public partial PresetCodeViewModel? Code { get; private set; }

    /// <summary>Gets the sheet that takes a preset from a text, or null while it is closed.</summary>
    [ObservableProperty]
    public partial PresetImportViewModel? Import { get; private set; }

    /// <inheritdoc/>
    [ObservableProperty]
    public partial string Refusal { get; private set; } = string.Empty;

    /// <inheritdoc/>
    public string RefusalTitle => FileTexts.NotDone;

    /// <inheritdoc/>
    public string RefusalButton => FileTexts.Ok;

    // The latest change and the reading after it, which do not fail; tests await it.
    internal Task Changed { get; private set; } = Task.CompletedTask;

    // The reading that the latest return to the page started, which nothing else awaits; tests do.
    internal Task Reload { get; private set; } = Task.CompletedTask;

    /// <inheritdoc/>
    protected override Task OnLoadAsync(CancellationToken cancellationToken) => ReadAsync(cancellationToken);

    /// <inheritdoc/>
    protected override void OnShown()
    {
        // The first showing is followed by the load. A later one reads what may have changed meanwhile.
        if (_shownBefore)
        {
            Reload = ReadAgainAsync();
        }

        _shownBefore = true;
    }

    /// <inheritdoc/>
    protected override void OnHidden()
    {
        // Nobody answers a question of a page that is gone.
        NameQuestion = null;
        Code = null;
        Import = null;
        Refusal = string.Empty;
        _again = null;
        Ask(null);
    }

    [RelayCommand]
    private void DismissRefusal()
    {
        Refusal = string.Empty;
        if (_again is var (id, typed))
        {
            _again = null;
            AskName(id, typed);
        }
    }

    private async Task ReadAsync(CancellationToken cancellationToken)
    {
        var round = ++_round;
        var list = await _library.ListAsync(_place, cancellationToken);
        if (round != _round)
        {
            return;
        }

        // The library has logged why.
        _list = list ?? throw new IOException("The control presets cannot be read.");
        ShowList();
    }

    // What was read last stays on the page where it cannot be read again.
    private async Task ReadAgainAsync()
    {
        try
        {
            await ReadAsync(CancellationToken.None);
        }
        catch (IOException)
        {
            ShowList();
        }
    }

    // One change follows another. After each the page shows what is stored.
    private void Change(Func<Task<bool>> change) => Changed = ChangeAsync(change, Changed);

    private async Task ChangeAsync(Func<Task<bool>> change, Task before)
    {
        await before;
        var changed = await change();
        _note = changed ? string.Empty : ControlPresetTexts.NotSaved;
        await ReadAgainAsync();
        if (!changed)
        {
            // Only the kind is chosen on a control that has moved already.
            _kind.ShowChosenAgain();
        }
    }

    private void DisableTouchMouse(bool disabled)
    {
        if (_list is { } list)
        {
            var kind = list.Kind;
            Change(() => _library.SetTouchMouseAsync(_place, kind, !disabled));
        }
    }

    private void Ask(TitleQuestion? question)
    {
        _question = question;
        Show(Groups, question);
    }

    private void ShowList()
    {
        if (_list is not { } list)
        {
            return;
        }

        _kind.Chosen = (int)list.Kind;
        var inUse = list.Of(list.Kind);
        _noMouse.IsOn = !inUse.TouchMouse;
        List<RowViewModel> use = [_kind];
        if (inUse.InForce.Preset.SendsGamepadAlone && list.AreControlsShown)
        {
            use.Add(_noMouse);
        }

        List<RowGroup> groups =
        [
            new("use", ControlPresetTexts.WhilePlaying, use),
            new(
                "gamepad",
                ControlPresetTexts.OfTheKind(ControlPresetKind.Gamepad),
                RowsOf(list.Gamepad),
                ControlPresetTexts.ControllerExplained),
            new(
                "keys",
                ControlPresetTexts.OfTheKind(ControlPresetKind.KeyboardMouse),
                RowsOf(list.KeyboardMouse),
                ControlPresetTexts.PresetsExplained),
        ];
        if (_note.Length > 0)
        {
            groups.Add(new("note", string.Empty, [], _note));
        }

        foreach (var gone in _rows.Keys.Where(name => list.Find(name) is null).ToList())
        {
            _rows.Remove(gone);
        }

        Show(groups, _question);
        ShowAdd();
    }

    private List<RowViewModel> RowsOf(ControlPresetGroup group)
    {
        var chosen = group.InForce.Name;
        List<RowViewModel> rows = [];
        foreach (var listed in group.Presets)
        {
            if (!_rows.TryGetValue(listed.Name, out var row))
            {
                var name = listed.Name;
                _rows[name] = row = new(listed.Preset, new RelayCommand(() => Choose(name)));
            }

            row.Show(listed.Preset);
            row.IsChosen = listed.Name == chosen;
            row.Detail = DetailOf(listed);
            var menu = MenuOf(listed, row.IsChosen);
            if (!TitleSettingsViewModel.SameEntries(row.Menu, menu))
            {
                row.Menu = menu;
            }

            rows.Add(row);
        }

        return rows;
    }

    private static string DetailOf(ListedControlPreset listed)
    {
        if (listed.Origin == ControlPresetOrigin.Shipped)
        {
            return ControlPresetTexts.BuiltIn;
        }

        if (listed.Origin == ControlPresetOrigin.Title)
        {
            var controls = ControlPresetTexts.ControlsOf(listed.Preset.Controls.Count);
            return $"{ControlPresetTexts.OnlyForThisTitle} · {controls}";
        }

        var used = ControlPresetTexts.UsedBy(listed.Titles, listed.IsInDefaults);
        return used.Length == 0 ? ControlPresetTexts.Shared : $"{ControlPresetTexts.Shared} · {used}";
    }

    private void Choose(string name) => Change(() => _library.ChooseAsync(_place, name));

    private List<IReadOnlyList<ShelfMenuItem>> MenuOf(ListedControlPreset listed, bool chosen)
    {
        var name = listed.Name;
        List<IReadOnlyList<ShelfMenuItem>> sections =
        [
            [new(ControlPresetTexts.UseAsDefault, new RelayCommand(() => Choose(name)), chosen)],
        ];
        List<ShelfMenuItem> items =
        [
            itemOf(ControlPresetTexts.Copy, Copy),
            itemOf(ControlPresetTexts.ExportCode, Export),
        ];

        // Only a title's page lists a title's own preset.
        if (listed.Origin == ControlPresetOrigin.Title && _place is { } title)
        {
            items.Add(itemOf(
                ControlPresetTexts.ShareWithAll, found => Change(() => _library.ShareAsync(title, found.Name))));
        }

        sections.Add(items);
        if (listed.Origin != ControlPresetOrigin.Shipped)
        {
            items.Add(itemOf(ControlPresetTexts.Rename, found => AskName(found.Name, found.Preset.Name)));
            sections.Add([itemOf(ControlPresetTexts.Delete, AskToDelete) with { IsDestructive = true }]);
        }

        return sections;

        // The preset is looked up when the entry is tapped, because it may have changed since the menu was made.
        ShelfMenuItem itemOf(string text, Action<ListedControlPreset> run) => new(text, new RelayCommand(() =>
        {
            if (_list?.Find(name) is { } found)
            {
                run(found);
            }
        }));
    }

    // The clipboard is for a game, whose menu pastes from there.
    private void Copy(ListedControlPreset listed)
    {
        _desk.Copied = listed.Preset;
        _clipboard?.Copy(ControlPresetCode.Write(listed.Preset));
        _note = ControlPresetTexts.CopiedForPasting;
        ShowList();
    }

    private void Export(ListedControlPreset listed) =>
        Code = new PresetCodeViewModel(listed.Preset, _clipboard, () => Code = null);

    private void ShowAdd()
    {
        List<ShelfMenuItem> take = [];
        if (_desk.Copied is { } copied)
        {
            take.Add(new(
                ControlPresetTexts.Paste(copied.Name),
                new RelayCommand(() => AddPreset(copied, choose: false))));
        }

        take.Add(new(ControlPresetTexts.ImportCode, new RelayCommand(OpenImport)));

        // A new list each time: another preset of the same name reads as the last one.
        Add =
        [
            take,
            [
                newOf(ControlPresetTexts.NewGamepad, ControlPresetKind.Gamepad),
                newOf(ControlPresetTexts.NewKeys, ControlPresetKind.KeyboardMouse),
            ],
        ];

        ShelfMenuItem newOf(string text, ControlPresetKind kind) => new(text, new RelayCommand(() => AddPreset(
            ShippedPresets.Find(ShippedPresets.FallbackOf(kind))! with { Name = ControlPresetTexts.NewNameOf(kind) },
            choose: true)));
    }

    private void AddPreset(ControlPreset content, bool choose) =>
        Change(async () => await _library.AddAsync(_place, content, choose) is not null);

    private void OpenImport() => Import = new PresetImportViewModel(
        _useText,
        (preset, choose) =>
        {
            Import = null;
            AddPreset(preset, choose);
        },
        () => Import = null);

    private void AskName(string id, string typed)
    {
        NameQuestion? asked = null;
        asked = new NameQuestion(
            ControlPresetTexts.Rename,
            typed,
            typed.Length,
            FileTexts.Ok,
            new RelayCommand<string>(name =>
            {
                if (ReferenceEquals(NameQuestion, asked))
                {
                    NameQuestion = null;
                    TakeName(id, name ?? string.Empty);
                }
            }),
            FileTexts.Cancel,
            new RelayCommand(() => NameQuestion = null))
        {
            MaxLength = ControlPresetRules.MaxNameLength,
        };
        NameQuestion = asked;
    }

    private void TakeName(string id, string typed)
    {
        var name = typed.Trim();
        if (_list is not { } list || list.Find(id) is not { } found || name == found.Preset.Name)
        {
            return;
        }

        var refusal = !ControlPresetLibrary.CanBeCalled(found.Preset, name) ? ControlPresetTexts.BadName
            : ControlPresetLibrary.IsTaken(list, id, name) ? ControlPresetTexts.NameTaken
            : null;
        if (refusal is not null)
        {
            _again = (id, typed);
            Refusal = refusal;
            return;
        }

        Change(() => _library.RenameAsync(_place, id, name));
    }

    private void AskToDelete(ListedControlPreset listed)
    {
        if (_list is not { } list)
        {
            return;
        }

        var group = list.Of(listed.Preset.Kind);
        var shared = listed.Uses > 0
            ? ControlPresetTexts.SharedIsUsed(listed.Titles, listed.IsInDefaults)
            : string.Empty;
        var after = string.Empty;
        if (group.InForce.Name == listed.Name)
        {
            var rest = group with { Presets = [.. group.Presets.Where(preset => preset.Name != listed.Name)] };
            var next = rest.InForce.Preset.Name;
            after = _place is null
                ? ControlPresetTexts.ThenTitlesUse(next)
                : ControlPresetTexts.ThenThisTitleUses(next);
        }

        var text = UiLanguage.Sentences(shared, after);
        var id = listed.Name;
        Ask(new TitleQuestion(
            ControlPresetTexts.DeleteQuestion(listed.Preset.Name),
            text.Length == 0 ? ControlPresetTexts.CannotBeUndone : text,
            ControlPresetTexts.Delete,
            new RelayCommand(() =>
            {
                Ask(null);
                Change(() => _library.DeleteAsync(_place, id));
            }),
            FileTexts.Cancel,
            new RelayCommand(() => Ask(null)),
            IsDestructive: true));
    }
}
