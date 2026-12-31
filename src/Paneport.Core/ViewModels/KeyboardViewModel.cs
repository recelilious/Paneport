// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Paneport.Core.Compat;
using Paneport.Core.Input;
using Paneport.Core.Sessions;
using Paneport.Core.Settings;
using Paneport.Core.ViewModels.Shelf;

namespace Paneport.Core.ViewModels;

/// <summary>What the app's own keyboard over a running game shows (docs/design/input.md section 7.1).</summary>
/// <remarks><see cref="GameOverlayViewModel"/> makes it and tells it of everything that changes.</remarks>
public sealed partial class KeyboardViewModel : ObservableObject
{
    // How long a change rests before it is written, so that a slider that is dragged writes little.
    private static readonly TimeSpan s_rest = TimeSpan.FromMilliseconds(500);

    private readonly TitlePlaySettings? _kept;
    private IDisposable? _writing;
    private bool _wasOpen;

    internal KeyboardViewModel(GameKeyboard keys, TitlePlaySettings? kept)
    {
        Keys = keys;
        _kept = kept;
        Opacity = new(
            OverlayTexts.Opacity,
            AppSettings.MinKeyboardOpacity,
            AppSettings.MaxKeyboardOpacity,
            number => string.Create(CultureInfo.InvariantCulture, $"{number}%"),
            ChangeOpacity)
        {
            Number = AppSettings.Default.KeyboardOpacity,
            CanChange = true,
        };
        Close = new(OverlayTexts.HideTheKeys, new RelayCommand(keys.Close));
        Turn = TurnItem();
        Move = MoveItem();
    }

    /// <summary>Gets the keys that the fingers press.</summary>
    public GameKeyboard Keys { get; }

    /// <summary>Gets whether the keyboard is on the screen: it is open, and the game runs.</summary>
    [ObservableProperty]
    public partial bool IsShown { get; private set; }

    /// <summary>Gets the page that shows: the main one each time the keyboard opens.</summary>
    [ObservableProperty]
    public partial KeyboardPage Page { get; private set; }

    /// <summary>Gets the keys of <see cref="Page"/>.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<BoardKey> Layout { get; private set; } = KeyboardLayout.KeysOf(KeyboardPage.Main);

    /// <summary>Gets whether it stands at the top of the screen.</summary>
    [ObservableProperty]
    public partial bool IsAtTheTop { get; private set; }

    /// <summary>Gets how strongly its keys are drawn, in percent.</summary>
    public StepperRowViewModel Opacity { get; }

    /// <summary>Gets the button that closes it.</summary>
    public ShelfMenuItem Close { get; }

    /// <summary>Gets the button that turns to the other page, which it names.</summary>
    [ObservableProperty]
    public partial ShelfMenuItem Turn { get; private set; }

    /// <summary>Gets the button that moves it to the other place, which it names.</summary>
    [ObservableProperty]
    public partial ShelfMenuItem Move { get; private set; }

    /// <summary>Types a text that was copied.</summary>
    /// <param name="text">The text, or null where there was none.</param>
    public void Paste(string? text) => Keys.Paste(text ?? string.Empty);

    // What a launch starts with.
    internal void Take(GameSessionConfig config)
    {
        IsAtTheTop = config.IsKeyboardAtTheTop;
        Move = MoveItem();
        Opacity.Number = config.KeyboardOpacity;
        OnPropertyChanged(nameof(Opacity));
    }

    // Whether the game runs, and whether the keyboard has opened or closed meanwhile.
    internal void Follow(bool isRunning)
    {
        if (Keys.IsOpen != _wasOpen)
        {
            _wasOpen = Keys.IsOpen;
            if (_wasOpen)
            {
                Show(KeyboardPage.Main);
            }
            else
            {
                Write();
            }
        }

        IsShown = isRunning && Keys.IsOpen;
    }

    // The game's screen goes.
    internal void Leave() => Write();

    private void Show(KeyboardPage page)
    {
        Page = page;
        Layout = KeyboardLayout.KeysOf(page);
        Turn = TurnItem();
    }

    private ShelfMenuItem TurnItem() => new(
        Page == KeyboardPage.Main ? OverlayTexts.NumberPadAndCombinations : OverlayTexts.MainKeys,
        new RelayCommand(() =>
        {
            Keys.LetGoOfFingers();
            Show(Page == KeyboardPage.Main ? KeyboardPage.More : KeyboardPage.Main);
        }));

    private ShelfMenuItem MoveItem() => new(
        IsAtTheTop ? OverlayTexts.MoveDown : OverlayTexts.MoveUp,
        new RelayCommand(() =>
        {
            IsAtTheTop = !IsAtTheTop;
            Move = MoveItem();
            WriteLater();
        }));

    // It counts at once; the row does not raise the event of this model, which the view follows.
    private void ChangeOpacity(int number)
    {
        if (number != Opacity.Number)
        {
            Opacity.Number = number;
            OnPropertyChanged(nameof(Opacity));
            WriteLater();
        }
    }

    private void WriteLater()
    {
        _writing?.Dispose();
        _writing = Keys.RunLater(s_rest, Write);
    }

    // Writes what waits to be written, if anything does.
    private void Write()
    {
        if (_writing is { } waiting)
        {
            _writing = null;
            waiting.Dispose();
            _ = _kept?.KeepKeyboardAsync(IsAtTheTop, Opacity.Number);
        }
    }
}
