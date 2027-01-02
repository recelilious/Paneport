// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Library;
using Paneport.Core.Saves;

namespace Paneport.Tests.Fakes;

// An exporter that does what a test says: it returns a result, fails, or waits until the test lets
// it go or cancels it, and it keeps what each call asked for.
internal sealed class FakeSaveExporter : ISaveExporter
{
    private readonly TaskCompletionSource _release = new(TaskCreationOptions.RunContinuationsAsynchronously);

    // What the export returns: one folder of three files.
    public SaveExportResult Result { get; set; } =
        new([new ExportedSaves("shared", "shared-20261115T120000Z", 3, 1500)], 0);

    // What the export throws, after it has waited, or null.
    public Exception? Failure { get; set; }

    // The progress that the export reports before it waits.
    public IReadOnlyList<SaveExportProgress> Steps { get; set; } = [];

    // Whether the export waits for Release or for its token.
    public bool Holds { get; set; }

    // The title of each call, or null where it was for everything.
    public List<TitleId?> Asked { get; } = [];

    public int Calls => Asked.Count;

    public void Release() => _release.TrySetResult();

    public async Task<SaveExportResult> ExportAsync(
        TitleId? title, IProgress<SaveExportProgress>? progress, CancellationToken cancellationToken)
    {
        Asked.Add(title);
        foreach (var step in Steps)
        {
            progress?.Report(step);
        }

        if (Holds)
        {
            await _release.Task.WaitAsync(cancellationToken);
        }

        return Failure is { } failure ? throw failure : Result;
    }
}
