// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Library;
using Paneport.Core.Saves;

namespace Paneport.DeviceTest.NativePages;

// An export that touches no file, so that no picture and no walk copies what the phone really holds. It takes
// long enough for the page to show it under way, and says what it would have made.
internal sealed class SampleSaveExporter : ISaveExporter
{
    private const long Bytes = 3_400_000;

    public async Task<SaveExportResult> ExportAsync(
        TitleId? title, IProgress<SaveExportProgress>? progress, CancellationToken cancellationToken)
    {
        progress?.Report(new SaveExportProgress(0, Bytes));
        progress?.Report(new SaveExportProgress(Bytes / 2, Bytes));
        await Task.Delay(500, cancellationToken);
        var name = SampleTitles.First;
        var export = new ExportedSaves(name, $"{name}-20270102T152030Z", 12, Bytes) { IsTitleFolder = true };
        return new SaveExportResult([export], 0);
    }
}
