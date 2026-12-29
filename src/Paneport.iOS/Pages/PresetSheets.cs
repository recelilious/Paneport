// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.ViewModels.Shelf;
using UIKit;

namespace Paneport.IOS.Pages;

// What the page of a program's presets has besides its rows: the menu of the plus, the alert for a name, and a sheet
// each for a code that goes out and one that comes in (native-pages.md section 27).
internal sealed class PresetSheets(UIViewController page, PresetsPageViewModel model) : IDisposable
{
    private readonly NameAlert _name = new(page, () => model.NameQuestion);

    private readonly ModelSheet _code = new(
        () => model.Code,
        code => new PresetCodeController((PresetCodeViewModel)code),
        () => model.Code?.Close.Run());

    private readonly ModelSheet _import = new(
        () => model.Import,
        import => new PresetImportController((PresetImportViewModel)import),
        () => model.Import?.Close.Run());

    private IReadOnlyList<IReadOnlyList<ShelfMenuItem>>? _add;

    public void Draw()
    {
        if (!ReferenceEquals(model.Add, _add))
        {
            _add = model.Add;
            page.NavigationItem.RightBarButtonItem = new UIBarButtonItem(
                UIImage.GetSystemImage("plus"), MenuActions.Sections(_add));
            page.NavigationItem.RightBarButtonItem.AccessibilityLabel = model.AddText;
        }

        Show();
    }

    // Also once the page is there, because one that is not on the screen can present nothing. The sheets come first: an
    // alert that shows over a sheet goes away with it.
    public void Show()
    {
        var root = page.ViewIfLoaded?.Window?.RootViewController;
        _code.Show(root);
        _import.Show(root);
        _name.Show();
    }

    // For the walk, which cannot tap a button of the alert.
    public void AnswerName(string name) => _name.Answer(name);

    public void Dispose()
    {
        _code.Dispose();
        _import.Dispose();
    }
}
