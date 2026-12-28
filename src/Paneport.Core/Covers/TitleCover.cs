// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;

namespace Paneport.Core.Covers;

/// <summary>
/// The cover of one Steam title, which <see cref="CoverStore"/> makes. Two are equal when they are the same picture
/// and a page that asked for the one needs not ask for the other: a new round of tries
/// (<see cref="CoverStore.TryAgain"/>) makes them differ.
/// </summary>
public sealed record TitleCover
{
    private readonly CoverStore _store;
    private readonly int _round;

    internal TitleCover(CoverStore store, uint appId, string file, int round)
    {
        _store = store;
        _round = round;
        AppId = appId;
        File = file;
        Key = string.Create(CultureInfo.InvariantCulture, $"{appId}-{file.Replace('/', '-')}");
    }

    /// <summary>Gets the name of its file on this device, which no other cover has.</summary>
    public string Key { get; }

    internal uint AppId { get; }

    internal string File { get; }

    /// <summary>Loads the cover, unless this device has it already.</summary>
    /// <param name="cancellationToken">Says that nobody waits for it any more.</param>
    /// <returns>The path of its file, or null when there is none to show now.</returns>
    /// <exception cref="OperationCanceledException">The caller gave up.</exception>
    public Task<string?> OpenAsync(CancellationToken cancellationToken) => _store.OpenAsync(this, cancellationToken);

    /// <summary>
    /// Says that this device cannot read the file of <see cref="OpenAsync"/> as a picture. The file is deleted, and the
    /// cover counts as one that could not be loaded.
    /// </summary>
    /// <param name="cause">What was thrown, or null.</param>
    /// <returns>A task that completes when the file is gone.</returns>
    public Task DiscardAsync(Exception? cause = null) => _store.DiscardAsync(this, cause);

    /// <summary>Says nothing of the title, so that no log line can.</summary>
    /// <returns>The name of the type.</returns>
    public override string ToString() => nameof(TitleCover);
}
