// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Controls;
using Paneport.Core.Input;
using Paneport.Core.Library;
using Paneport.Core.Sessions;

namespace Paneport.Tests.Fakes;

// The input sink that stands in for M6.1's: what reaches the game is what was sent while nothing
// held it back.
internal sealed class FakeGameInput : IGameInput
{
    private readonly List<string> _delivered = [];
    private readonly List<PadState> _onScreenStates = [];
    private readonly List<bool> _blocks = [];
    private bool _isBlocked;
    private bool _hasOnScreenGamepad = true;
    private bool _showsOnScreenGamepad;

    public event EventHandler? MenuRequested;

    public event EventHandler? OnScreenGamepadChanged;

    public IReadOnlyList<string> Delivered => _delivered;

    public event EventHandler? TouchIgnored;

    public bool IsBlocked
    {
        get => _isBlocked;
        set
        {
            if (value != _isBlocked)
            {
                _isBlocked = value;
                _blocks.Add(value);
            }
        }
    }

    // Each change of IsBlocked, in order: a moment in which the input was free shows here.
    public IReadOnlyList<bool> Blocks => _blocks;

    // The states that the on-screen gamepad reported, in order.
    public IReadOnlyList<PadState> OnScreenStates => _onScreenStates;

    // As the router has it: a test changes what is shown by changing these two, which raises the event.
    public bool HasOnScreenGamepad
    {
        get => _hasOnScreenGamepad;
        set
        {
            _hasOnScreenGamepad = value;
            OnScreenGamepadChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public bool ShowsOnScreenGamepad
    {
        get => _showsOnScreenGamepad;
        set
        {
            _showsOnScreenGamepad = value;
            OnScreenGamepadChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public bool IsOnScreenGamepadVisible => _hasOnScreenGamepad && _showsOnScreenGamepad;

    public PresetMouse TouchMouse { get; set; } = new();

    public ControlPreset? ControllerPreset { get; set; }

    public event EventHandler<AppControlEventArgs>? ControllerAsked;

    // What the router raises when a controller's part asks for something of the app.
    public void AskFromController(AppControl control) => ControllerAsked?.Invoke(this, new AppControlEventArgs(control));

    public void UpdateOnScreen(PadState state) => _onScreenStates.Add(state);

    public void Send(string input)
    {
        if (!IsBlocked)
        {
            _delivered.Add(input);
        }
    }

    // What the input layer raises when a finger on the picture does nothing.
    public void TouchThePictureWithoutEffect() => TouchIgnored?.Invoke(this, EventArgs.Empty);

    // What the input layer raises when the controller combination was held.
    public void RequestMenu() => MenuRequested?.Invoke(this, EventArgs.Empty);
}

// A picker that gives the folder a test names, and counts the ones it took back.
internal sealed class FakeFolderPicker : IFolderPicker
{
    public string? Folder { get; set; }

    public int Released { get; private set; }

    public Task<IPickedFolder?> PickAsync() =>
        Task.FromResult<IPickedFolder?>(Folder is null ? null : new Picked(this, Folder));

    private sealed class Picked(FakeFolderPicker picker, string path) : IPickedFolder
    {
        public string Path => path;

        public void Dispose() => picker.Released++;
    }
}

internal sealed class FakeFileShare : IFileShare
{
    private readonly List<string> _shared = [];

    public IReadOnlyList<string> Shared => _shared;

    public Task ShareAsync(string path)
    {
        _shared.Add(path);
        return Task.CompletedTask;
    }
}
