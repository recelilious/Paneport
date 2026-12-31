// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Classification;
using Paneport.Core.Compat;
using Paneport.Core.Logging;

namespace Paneport.Core.Library;

// The check program, which the app brings and nobody imports. Its files stay in the app.
public sealed partial class GameImporter
{
    private readonly string? _gameCheckFolder;

    /// <summary>
    /// Makes the device entry of the check program, or renews it where the app holds another build. The app does this
    /// once at each start, before the library is listed. A failure is logged, and leaves out that one title.
    /// </summary>
    /// <returns>Whether the library has the title.</returns>
    public Task<bool> PlaceGameCheckAsync() => GameCheckPlaced = PlaceAsync();

    // The library waits for this, and for no other work of the importer.
    internal Task<bool> GameCheckPlaced { get; private set; } = Task.FromResult(false);

    internal bool IsGameCheck(TitleId id) => _gameCheckFolder is not null && id == GameCheck.Id;

    private async Task<bool> PlaceAsync()
    {
        if (_gameCheckFolder is not { } folder)
        {
            return false;
        }

        try
        {
            return await RunAsync(() => PlaceCoreAsync(folder), CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            _log.Write(LogLevel.Warning, LogSource, $"Placing the check program failed with {exception.GetType().Name}.");
            return false;
        }
    }

    private async Task<bool> PlaceCoreAsync(string folder)
    {
        var file = Path.Combine(folder, GameCheck.Program);
        if (!File.Exists(file))
        {
            _log.Write(LogLevel.Information, LogSource, "This build of the app holds no check program.");
            return false;
        }

        var hash = await HashAsync(file, CancellationToken.None).ConfigureAwait(false);
        var old = await _compat.Device.LoadAsync(GameCheck.Id, CancellationToken.None).ConfigureAwait(false);
        if (old.Entry is
            {
                Executable.Path: GameCheck.Program, Id.ExeSha256: [var known], Prefix: PrefixMode.Shared,
            } && known == hash)
        {
            return true;
        }

        // Nothing else brings this title back, so a file that this build cannot read does not stay, unlike any other
        // title's (docs/design/compat-db.md section 7).
        if (old.Status == TitleEntryStatus.Rejected)
        {
            _log.Write(
                LogLevel.Warning, LogSource, "The check program's device entry is rejected, and a new one replaces it.");
        }

        var classified = FolderClassifier.Classify(folder, GameCheck.Program, CancellationToken.None);

        // What the user set for the title stays, but it always uses the shared Windows files: nothing in the app
        // removes this title, so nothing would remove files of its own. This layer goes before the user's default
        // (C-0008 section 1). It has no name here, because the app has one in each language.
        await _compat.Device.UpdateAsync(
            GameCheck.Id,
            entry =>
            {
                var id = new TitleEntryId { Slug = GameCheck.Id.Slug!, ExeSha256 = [hash] };
                return (entry ?? new TitleEntry { Id = id }) with
                {
                    Id = id,
                    Executable = new ExecutableSpec { Path = GameCheck.Program },
                    Architecture = ArchitectureOf(classified.Machine),
                    Drm = DrmOfAdded(classified),
                    Prefix = PrefixMode.Shared,
                };
            },
            CancellationToken.None).ConfigureAwait(false);
        Report(classified);
        return true;
    }

    private void CheckImported(TitleId id)
    {
        CheckLocal(id);
        if (IsGameCheck(id))
        {
            throw new ArgumentException("The check program belongs to the app.", nameof(id));
        }
    }
}
