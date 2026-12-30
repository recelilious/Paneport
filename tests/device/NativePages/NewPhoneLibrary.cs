// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Library;

namespace Paneport.DeviceTest.NativePages;

// The added programs of a phone on which nothing was added yet: only the title that the app brings.
internal sealed class NewPhoneLibrary(ILibraryService all) : ILibraryService
{
    public async Task<IReadOnlyList<Title>> GetTitlesAsync(CancellationToken cancellationToken) =>
        [.. (await all.GetTitlesAsync(cancellationToken)).Where(title => title.IsBuiltIn)];
}
