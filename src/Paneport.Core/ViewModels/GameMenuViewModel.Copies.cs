// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Paneport.Core.Controls;
using Paneport.Core.Hosting;
using Paneport.Core.ViewModels.Shelf;

namespace Paneport.Core.ViewModels;

// How a preset leaves a running game and gets into one: always as a code in the phone's clipboard, because one run of
// the app has one game, so that a copy in the app's memory would never reach the next one
// (docs/design/control-presets.md section 13).
public sealed partial class GameMenuViewModel
{
    private readonly ITextClipboard? _clipboard;

    /// <summary>
    /// Gets the preset that the player pasted, or why the text holds none, while <see cref="GameMenuPage.Pasted"/>
    /// shows it, or null.
    /// </summary>
    [ObservableProperty]
    public partial PresetImportViewModel? Pasted { get; private set; }

    /// <summary>Gets the title of that page.</summary>
    public string PastedTitle { get; } = ControlPresetTexts.PastedPreset;

    /// <summary>
    /// Gets the card of the preset that was pasted last, which the page of the presets brings into sight, or null.
    /// </summary>
    [ObservableProperty]
    public partial PresetRowViewModel? Added { get; private set; }

    /// <summary>
    /// Shows what the player pasted on the page of the presets. Nothing is kept before the player decides.
    /// </summary>
    /// <param name="text">The text, or null where the clipboard gave none.</param>
    public void Paste(string? text)
    {
        // The clipboard answers later, and the player may have left the page by then.
        if (!_overlay.IsMenuOpen || Page != GameMenuPage.Presets)
        {
            return;
        }

        // A controller works by a preset of the gamepad, so one of the keys can only be kept while it is connected.
        var pasted = new PresetImportViewModel(
            ControlPresetTexts.UseThis,
            (preset, use) =>
            {
                Page = GameMenuPage.Presets;
                _ = AddAsync(preset, use);
            },
            () => Page = GameMenuPage.Presets,
            preset => !_isForController || preset.Kind == ControlPresetKind.Gamepad);
        pasted.Paste(text ?? string.Empty);
        Pasted = pasted;
        Page = GameMenuPage.Pasted;
    }

    partial void OnPageChanged(GameMenuPage value)
    {
        if (value != GameMenuPage.Pasted)
        {
            Pasted = null;
        }
    }

    // The preset is looked up as the entry is tapped, because it may have changed since the menu was made.
    private IReadOnlyList<IReadOnlyList<ShelfMenuItem>> MenuOf(string name) => _clipboard is not { } clipboard ? [] :
    [
        [
            new(
                ControlPresetTexts.Copy,
                new RelayCommand(() =>
                {
                    if (_listed.TryGetValue(name, out var found))
                    {
                        clipboard.Copy(ControlPresetCode.Write(found.Preset));
                        ForgetWhatWasCopied();
                        _cards[name].Said = ControlPresetTexts.Copied;
                    }
                }),
                Detail: ControlPresetTexts.CopyExplained),
        ],
    ];

    private void ForgetWhatWasCopied()
    {
        foreach (var card in _cards.Values)
        {
            card.Said = string.Empty;
        }
    }

    // It gets an id and a free name of its own, as on the title's page. To use it is what a tap on its card does.
    private async Task AddAsync(ControlPreset content, bool use)
    {
        if (_kept?.Library is not { } library || _controller.Config is not { } config)
        {
            return;
        }

        if (await library.AddAsync(config.Id, content, choose: false) is not { } name)
        {
            Note = ControlPresetTexts.NotSaved;
            return;
        }

        Note = string.Empty;
        await ReadPresetsAsync();
        Added = _cards.GetValueOrDefault(name);
        if (use)
        {
            ChoosePreset(name);
        }
    }
}
