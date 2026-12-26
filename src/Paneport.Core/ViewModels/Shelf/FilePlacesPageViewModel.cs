// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using Paneport.Core.Files;
using Paneport.Core.Logging;
using Paneport.Core.Prefixes;

namespace Paneport.Core.ViewModels.Shelf;

/// <summary>
/// The first page of the Files tab: the places of the file manager (<c>docs/design/native-pages.md</c> section 24).
/// </summary>
public sealed class FilePlacesPageViewModel : FileRowsPageViewModel
{
    private const string SharedDrive = "drive/" + PrefixNames.Shared;

    internal FilePlacesPageViewModel(FileDesk desk, INavigator navigator, ILog log)
        : base(desk, navigator, log)
    {
    }

    /// <inheritdoc/>
    public override string Header => FileTexts.Header;

    private protected override IReadOnlyList<RowGroup> GroupsOf(IReadOnlyList<FilePlace> places)
    {
        List<RowViewModel> rows = [];
        var titles = places.Count(place => place.Kind is FilePlaceKind.SteamTitle or FilePlaceKind.AddedTitle);
        if (titles > 0)
        {
            rows.Add(RowOf(
                "titles",
                FileTexts.ProgramFolders,
                token => Navigator.PushAsync(new FileTitlesPageViewModel(Desk, Navigator, Log), token),
                value: titles.ToString(CultureInfo.InvariantCulture)));
        }

        if (places.FirstOrDefault(place => place.Id == SharedDrive) is { } drive)
        {
            rows.Add(PlaceRow(drive, FileTexts.DriveC));
        }

        rows.Add(RowOf("imported", FileTexts.Imported, OpenImportedAsync));
        if (places.FirstOrDefault(place => place.Kind == FilePlaceKind.Exported) is { } exported)
        {
            rows.Add(PlaceRow(exported, FileTexts.Exported));
        }

        List<RowViewModel> own =
        [
            .. places.Where(place => place.Kind == FilePlaceKind.DriveC && place.Id != SharedDrive)
                .Select(place => PlaceRow(place, place.Name)),
        ];

        // The footer belongs to the last group.
        return own.Count == 0
            ? [new("places", string.Empty, rows, FileTexts.NoSecretsHere)]
            :
            [
                new("places", string.Empty, rows),
                new("own", FileTexts.OwnWindowsFiles, own, FileTexts.NoSecretsHere),
            ];
    }

    private PlainRowViewModel PlaceRow(FilePlace place, string name) => RowOf(
        place.Id, name, token => OpenAsync(place, name, token));

    private Task OpenAsync(FilePlace place, string name, CancellationToken cancellationToken) => Navigator.PushAsync(
        new FolderPageViewModel(Desk, new FileLocation(place, string.Empty), name, Navigator, Log), cancellationToken);

    // Imported always shows; its folder is made when it is opened.
    private async Task OpenImportedAsync(CancellationToken cancellationToken)
    {
        try
        {
            if (await Desk.Manager.ImportedAsync(cancellationToken) is { } place)
            {
                await OpenAsync(place, FileTexts.Imported, cancellationToken);
            }
            else
            {
                Desk.Refuse(FileTexts.Refusal(FileProblem.NotThere));
            }
        }
        catch (IOException exception)
        {
            Desk.Refuse(exception.Message);
        }
    }
}
