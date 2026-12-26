// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Files;
using Paneport.Core.Logging;

namespace Paneport.Core.ViewModels.Shelf;

/// <summary>The folders of the titles, one row each.</summary>
public sealed class FileTitlesPageViewModel : FileRowsPageViewModel
{
    // A name, which every language writes the same.
    private const string Steam = "Steam";

    internal FileTitlesPageViewModel(FileDesk desk, INavigator navigator, ILog log)
        : base(desk, navigator, log)
    {
    }

    /// <inheritdoc/>
    public override string Header => FileTexts.ProgramFolders;

    private protected override IReadOnlyList<RowGroup> GroupsOf(IReadOnlyList<FilePlace> places)
    {
        List<RowViewModel> rows =
        [
            .. places.Where(place => place.Kind is FilePlaceKind.SteamTitle or FilePlaceKind.AddedTitle)
                .Select(place => RowOf(
                    place.Id,
                    place.Name,
                    token => Navigator.PushAsync(
                        new FolderPageViewModel(
                            Desk, new FileLocation(place, string.Empty), place.Name, Navigator, Log),
                        token),
                    detail: place.Kind == FilePlaceKind.SteamTitle ? Steam : FileTexts.FromAFile)),
        ];
        return [new("titles", string.Empty, rows)];
    }
}
