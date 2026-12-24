// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Library;

namespace Paneport.DeviceTest.NativePages;

// The added programs, as given.
internal sealed class SampleLibraryService(IReadOnlyList<Title> titles) : ILibraryService
{
    public Task<IReadOnlyList<Title>> GetTitlesAsync(CancellationToken cancellationToken) => Task.FromResult(titles);
}
