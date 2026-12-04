// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Input;
using Paneport.Core.Library;
using Paneport.Core.Sessions;

namespace Paneport.Tests.Fakes;

// The input sink that stands in for M6.1's: what reaches the game is what was sent while nothing
// held it back.
internal sealed class FakeGameInput : IGameInput
{
    private readonly List<string> _delivered = [];

    public event EventHandler? MenuRequested;

    public IReadOnlyList<string> Delivered => _delivered;

    public bool IsBlocked { get; set; }

    public bool HasOnScreenGamepad { get; set; } = true;

    public bool ShowsOnScreenGamepad { get; set; }

    public void Send(string input)
    {
        if (!IsBlocked)
        {
            _delivered.Add(input);
        }
    }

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
