// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CoreGraphics;
using Foundation;
using Paneport.Core.Compat;
using Paneport.Core.Controls;
using Paneport.Core.Library;
using Paneport.Core.Texts;
using Paneport.Core.ViewModels;
using Paneport.Core.ViewModels.Shelf;
using Paneport.IOS;
using Paneport.IOS.Pages;
using UIKit;

namespace Paneport.DeviceTest.NativePages;

// The walk through the presets of two programs (docs/design/native-pages.md section 27).
internal sealed partial class NativePageWalk
{
    private static readonly TitleId s_firstTitle = TitleId.Steam(SampleTitles.FirstAppId);

    private PresetsPageViewModel Presets => (PresetsPageViewModel)Rows();

    public async Task RunPresetsAsync()
    {
        await OpenThePresetsOfAsync(0);
        await ChooseAndSwitchAsync();
        await TakeInACodeAsync();
        await RenameAsync();
        await GiveACodeOutAsync();
        await TakeItToAnotherTitleAsync();
        await ShareAndDeleteAsync();
        if (_differences > 0)
        {
            throw Differs();
        }
    }

    // One of the first rows of the shelf, whose title is on the phone.
    private async Task OpenThePresetsOfAsync(int row)
    {
        TapRow(0, row);
        await UntilAsync(
            () => TitleDiffers() ?? PresetCardDiffers(),
            "The title with its presets");
        TapOnTheTitlePage(cell => cell is PresetCardCell);
        await UntilAsync(() => RowsDiffer(pages: 3), "The presets");
    }

    private async Task GoToTheShelfAsync()
    {
        Navigation().PopToRootViewController(true);
        await UntilAsync(() => PagesDiffer(1) ?? ShelfDiffers(), "The shelf after the presets");
    }

    // A tap makes a preset the default of its kind, the segments say which kind is played with, and the switch of the
    // touch mouse is there only where the preset sends a gamepad alone.
    private async Task ChooseAndSwitchAsync()
    {
        var beside = (PresetRowViewModel)Group("gamepad").Rows[1];
        Tap(beside);
        await UntilAsync(() => beside.IsChosen ? RowsDiffer(pages: 3) : "it is not the default", "Another default");
        await LookForItsOwnAsync(
            s_firstTitle,
            entry => entry?.ControlPresets?.Gamepad?.Preset == ShippedPresets.BesidePicture,
            "The default in the title's settings");

        foreach (var kind in (ControlPresetKind[])[ControlPresetKind.KeyboardMouse, ControlPresetKind.Gamepad])
        {
            var segments = Find<UISegmentedControl>(CellOf(Group("use").Rows[0]));
            segments.SelectedSegment = (int)kind;
            segments.SendActionForControlEvents(UIControlEvent.ValueChanged);
            var rows = kind == ControlPresetKind.Gamepad ? 2 : 1;
            await UntilAsync(
                () => Group("use").Rows.Count == rows ? RowsDiffer(pages: 3) : $"there are not {rows} rows",
                $"The kind {kind}");
        }

        var mouse = (SwitchRowViewModel)Group("use").Rows[1];
        var wanted = !mouse.IsOn;
        var control = Find<UISwitch>(CellOf(mouse));
        control.On = wanted;
        control.SendActionForControlEvents(UIControlEvent.ValueChanged);
        await UntilAsync(() => mouse.IsOn == wanted ? RowsDiffer(pages: 3) : "it did not move", "The touch mouse");
        await LookForItsOwnAsync(
            s_firstTitle,
            entry => entry?.ControlPresets?.Gamepad?.TouchMouse == !wanted,
            "The touch mouse in the title's settings");
    }

    // A text that lacks its end is refused with a reason. What iOS's paste button gives takes its place.
    private async Task TakeInACodeAsync()
    {
        var code = ControlPresetCode.Write(PresetPictures.Friends);
        var window = controller.View!.Window!;

        // On a phone that lies on its side the page below the sheet stays, and with it what the sheet shows.
        await NativePageShow.TurnAsync(window, onItsSide: true);
        var turned = await PresetPictures.OpenTheImportAsync(Presets);
        await UntilAsync(
            () => Sheet() is not { } sheet ? "no sheet shows"
                : sheet.GetTransitionCoordinator() is not null ? "the sheet still comes"
                : null,
            "The sheet for a code on a turned phone");
        await Task.Delay(1000);
        await UntilAsync(
            () => ReferenceEquals(Presets.Import, turned) ? null : "the page has forgotten its sheet",
            "The page below the sheet on a turned phone");

        // The player turns the phone back while the sheet is open.
        Find<UITextView>(Sheet()!.View!).InsertText("PP1");
        await NativePageShow.TurnAsync(window, onItsSide: false);
        await UntilAsync(
            () => !ReferenceEquals(Presets.Import, turned) ? "the page has forgotten its sheet"
                : SheetDiffers<PresetImportController>([])
                    ?? (Find<UITextView>(Sheet()!.View!).Text == "PP1" ? null : "the text has gone"),
            "The open sheet on a phone that was turned back");
        await SwipeTheSheetAwayAsync();
        await UntilAsync(
            () => SheetIsLeft() ?? (Presets.Import is null ? null : "the page still takes a code in"),
            "The page after the sheet on a turned phone");

        var import = await PresetPictures.OpenTheImportAsync(Presets);
        await UntilAsync(() => SheetDiffers<PresetImportController>([]), "The sheet for a code");
        Find<UITextView>(Sheet()!.View!).InsertText(code[..^3]);
        await UntilAsync(
            () => import.Problem.Length == 0 || import.Preset is not null ? "the damaged code is taken"
                : SheetDiffers<PresetImportController>([import.Problem]),
            "A code without its end");

        using var text = new NSString(code);
        ((PresetImportController)Sheet()!.TopViewController!).Paste([new NSItemProvider(text)]);
        await UntilAsync(
            () => import.Preset is null ? $"it says: {import.Problem}"
                : SheetDiffers<PresetImportController>([import.Name, import.About, string.Join('\n', import.Macros)]),
            "A code from the clipboard");
        Tap(ButtonsIn(Sheet()!.View!).First(button => button.Configuration?.Title == import.Use!.Text));
        await UntilAsync(
            () => SheetIsLeft() ?? (OwnRow(PresetPictures.FriendsName) is not { IsChosen: true }
                ? "it is not the default"
                : RowsDiffer(pages: 3)),
            "The preset of a code");
    }

    private async Task RenameAsync()
    {
        PresetPictures.Item(OwnRow(PresetPictures.FriendsName)!, ControlPresetTexts.Rename).Command.Run();
        await AnswerNameAsync(PresetPictures.OwnName);
        await UntilAsync(
            () => OwnRow(PresetPictures.OwnName) is null ? "it has the old name" : RowsDiffer(pages: 3),
            "The new name of a preset");
    }

    private async Task GiveACodeOutAsync()
    {
        var row = OwnRow(PresetPictures.OwnName)!;
        PresetPictures.Item(row, ControlPresetTexts.ExportCode).Command.Run();
        var code = ControlPresetCode.Write(row.Preset);
        await UntilAsync(
            () => Presets.Code is not { } shown ? "no code shows"
                : SheetDiffers<PresetCodeController>([shown.Title, shown.About])
                    ?? (Find<UITextView>(Sheet()!.View!).Text == code ? null : "another code shows"),
            "The code of a preset");
        Tap(ButtonsIn(Sheet()!.View!).First(button => button.Configuration?.Title == ControlPresetTexts.CopyCode));
        await UntilAsync(
            () => UIPasteboard.General.String != code ? "the clipboard holds something else"
                : SheetDiffers<PresetCodeController>([ControlPresetTexts.Copied]),
            "The copied code");
        await SwipeTheSheetAwayAsync();
        await UntilAsync(
            () => SheetIsLeft() ?? (Presets.Code is null ? RowsDiffer(pages: 3) : "the page still gives a code out"),
            "The presets after the code");
    }

    // The copy is a preset of the other title's own, and no default there.
    private async Task TakeItToAnotherTitleAsync()
    {
        PresetPictures.Item(OwnRow(PresetPictures.OwnName)!, ControlPresetTexts.Copy).Command.Run();
        await UntilAsync(() => RowsDiffer(pages: 3), "The presets after a copy");
        await GoToTheShelfAsync();
        await OpenThePresetsOfAsync(1);
        Presets.Add[0][0].Command.Run();
        await UntilAsync(
            () => OwnRow(PresetPictures.OwnName) is not { IsChosen: false } ? "it is not there, or the default"
                : RowsDiffer(pages: 3),
            "The copy in another title");
    }

    // A shared one is on the page of every title. The first title has one of the same name, so the shared one gets a
    // number. It goes only after a yes.
    private async Task ShareAndDeleteAsync()
    {
        var numbered = $"{PresetPictures.OwnName} 2";
        PresetPictures.Item(OwnRow(PresetPictures.OwnName)!, ControlPresetTexts.ShareWithAll).Command.Run();
        await UntilAsync(
            () => !IsShared(OwnRow(numbered)) ? "it is not shared"
                : OwnRow(PresetPictures.OwnName) is not null ? "one with the old name is there too"
                : RowsDiffer(pages: 3),
            "The shared preset");
        await GoToTheShelfAsync();
        await OpenThePresetsOfAsync(0);
        await UntilAsync(
            () => !IsShared(OwnRow(numbered)) ? "it is not on this page"
                : IsShared(OwnRow(PresetPictures.OwnName)) ? "the title's own one is shared too"
                : OwnRow(PresetPictures.OwnName) is null ? "the title's own one has gone"
                : RowsDiffer(pages: 3),
            "The shared preset at another title");
        foreach (var yes in (bool[])[false, true])
        {
            var row = PresetPictures.Rows(Presets).First(IsShared);
            PresetPictures.Item(row, ControlPresetTexts.Delete).Command.Run();
            await AnswerAsync(Rows(), yes);
            await UntilAsync(
                () => PresetPictures.Rows(Presets).Any(IsShared) == yes ? "the answer was not taken"
                    : RowsDiffer(pages: 3),
                $"The shared preset after the {(yes ? "yes" : "no")}");
        }

        await GoToTheShelfAsync();
    }

    // In a game, a card of the menu's page changes to another preset at once, with its controls and the size of the
    // picture, and the next start of the program finds the choice.
    private async Task ChangeThePresetAsync(RootViewController root, OverGameView over)
    {
        var whole = root.GameView.Bounds.Width;
        await OpenTheMenuAsync(over);
        await ChooseInTheMenuAsync(
            over,
            ShippedPresets.Find(ShippedPresets.BesidePicture)!.Name,
            () => root.GameView.PictureFrame.Width > whole * 0.7f ? "the picture is as large as before" : null);
        await LookForItsOwnAsync(
            entry => entry?.ControlPresets?.Gamepad?.Preset == ShippedPresets.BesidePicture,
            "The smaller picture in the title's settings");

        // The way back to the game leads there from the page of the presets too, and the menu opens anew after it.
        await OpenThePresetsInTheMenuAsync(over);
        PressInTheMenu(over, over.Model.Menu.Resume);
        await UntilAsync(() => GameDiffers(root, over), "The game from the page of the presets");
        await ChooseTheButtonUnderThePanelAsync(root, over);
        await OpenTheMenuAsync(over);
        await ChooseInTheMenuAsync(
            over,
            ShippedPresets.Find(ShippedPresets.Shooter)!.Name,
            () => root.GameView.PictureFrame.Width < whole ? "the picture is as small as before" : null);
        await LookForItsOwnAsync(
            entry => entry?.ControlPresets?.Kind == ControlPresetKind.KeyboardMouse,
            "The keys in the title's settings");

        // Each of the others has signs that no preset before it has.
        string[] seen = [ShippedPresets.BesidePicture, ShippedPresets.Shooter, ShippedPresets.FullScreen];
        foreach (var other in ShippedPresets.Names.Except(seen))
        {
            await ChooseInTheMenuAsync(over, ShippedPresets.Find(other)!.Name, () => null);
        }

        await ChooseInTheMenuAsync(over, ShippedPresets.Find(ShippedPresets.FullScreen)!.Name, () => null);
        await LookForItsOwnAsync(
            entry => entry is { ControlPresets: null or { Kind: null, Gamepad: null or { Preset: null } } },
            "The first preset in the title's settings");
        Tap(over.Beside);
        await UntilAsync(() => GameDiffers(root, over), "The game after the presets");
    }

    // Above the smaller picture the button of the menu stands where the panel opens, so no finger finds it there. The
    // first page chooses it too, and the panel goes to its side.
    private async Task ChooseTheButtonUnderThePanelAsync(RootViewController root, OverGameView over)
    {
        var editor = over.Model.Controls.Editor;
        await GamePictures.OpenThePanelAsync(over);
        await UntilAsync(
            () => editor.Page != ControlsPage.All ? $"the panel shows {editor.Page}"
                : !over.Panel.Frame.IntersectsWith(over.Button.Frame)
                    ? $"the panel at {over.Panel.Frame} leaves the button at {over.Button.Frame} in sight"
                : PageDiffers(over),
            "The panel over the button of the menu");
        PressOn(over, editor.MenuButton);
        await UntilAsync(
            () => over.Panel.Shown is not MenuButtonPage { Window: not null } ? $"the panel shows {editor.Page}"
                : over.Panel.Frame.IntersectsWith(over.Button.Frame)
                    ? $"the panel at {over.Panel.Frame} covers the button at {over.Button.Frame}"
                : PageDiffers(over),
            "The button of the menu that the panel had covered");
        PressOn(over, editor.Done);
        await UntilAsync(() => GameDiffers(root, over), "The game after the panel over the smaller picture");
    }

    // A preset leaves the game as a code in the clipboard. What is pasted there shows on a page of its own first, and
    // counts at once after a yes.
    private async Task CarryAPresetAsync(RootViewController root, OverGameView over)
    {
        await OpenTheMenuAsync(over);
        await OpenThePresetsInTheMenuAsync(over);
        var page = over.Menu.Presets;
        var card = page.Cards.First(found => !found.Row.IsChosen);
        card.Row.Menu[0][0].Command.Run();
        await UntilAsync(
            () => UIPasteboard.General.String != ControlPresetCode.Write(card.Row.Preset)
                    ? "the clipboard holds something else"
                : card.Row.Said.Length == 0 ? "its card says nothing of it"
                : PresetsDiffer(over),
            "The copied preset of a card");

        await PasteInTheMenuAsync(over, "No code of a preset.");
        await UntilAsync(
            () => PastedDiffers(over, [over.Model.Menu.Pasted?.Problem ?? string.Empty], buttons: 0),
            "A pasted text without a preset");
        PressInTheMenu(over, over.Model.Menu.Back);
        await UntilAsync(() => PresetsDiffer(over), "The presets after a text without one");

        await PasteInTheMenuAsync(over, ControlPresetCode.Write(PresetPictures.Friends));
        var pasted = over.Model.Menu.Pasted!;
        await UntilAsync(
            () => PastedDiffers(over, [pasted.Name, pasted.About, string.Join('\n', pasted.Macros)], buttons: 2),
            "A pasted preset");
        PressInTheMenu(over, pasted.Use!);
        await UntilAsync(
            () => page.Added is not { } added ? "it has no card"
                : over.Model.Menu.Added is not { IsChosen: true } ? "its card has no ring"
                : over.Controls.Touches.Places.Preset.Name != PresetPictures.FriendsName
                    ? "the controls are those of another one"
                : !over.Menu.Bounds.Inset(-1, -1).Contains(added.ConvertRectToView(added.Bounds, over.Menu))
                    ? "its card is out of sight"
                : PresetsDiffer(over),
            "The pasted preset in the game");
        PressInTheMenu(over, over.Model.Menu.Back);
        await UntilAsync(() => MenuDiffers(over), "The menu after a pasted preset");
        await ChooseInTheMenuAsync(over, ShippedPresets.Find(ShippedPresets.FullScreen)!.Name, () => null);
        Tap(over.Beside);
        await UntilAsync(() => GameDiffers(root, over), "The game after a pasted preset");
    }

    // As iOS's own button hands it over, which only a finger can press.
    private async Task PasteInTheMenuAsync(OverGameView over, string text)
    {
        using var pasted = new NSString(text);
        over.Menu.Presets.Paste([new NSItemProvider(pasted)]);
        await UntilAsync(
            () => over.Model.Menu.Pasted is null ? "the menu shows nothing of it" : null, "The page of a pasted text");
    }

    // The page has the words, and as many buttons for the preset beside those of its head.
    private static string? PastedDiffers(OverGameView over, string[] words, int buttons)
    {
        var (menu, model) = (over.Menu, over.Model.Menu);
        return menu.Hidden || model.Page != GameMenuPage.Pasted || menu.Pasted is not { Window: not null } page
                ? "its page does not show"
            : IsElsewhere(over) is { } elsewhere ? elsewhere
            : !NearlySame(menu.Frame.Width, WidthOfThePresets) ? $"the sheet is {menu.Frame.Width} wide"
            : !over.Texts.Hidden ? "the texts still show"
            : ButtonsIn(page).Count() != buttons + 2 ? $"it has {ButtonsIn(page).Count()} buttons"
            : TextsDiffer(menu, [model.PastedTitle, model.Resume.Text, .. words])
                ?? ButtonsDiffer(menu)
                ?? OutOfReach(over, LabelsIn(page))
                ?? TitlesAreFaint(menu, LeastContrastOnGlass);
    }

    // A change of a preset that another program uses too: once the panel has closed, the player says whom it is for.
    private async Task ChangeASharedPresetAsync(RootViewController root, OverGameView over)
    {
        var library = new ControlPresetLibrary(
            services.Games!.Compat, ((SamplePhone)services.Host).Presets!, services.Log);
        var shared = ShippedPresets.Find(ShippedPresets.FullScreen)! with { Name = PresetPictures.SharedName };
        var id = await library.AddAsync(null, shared, choose: false)
            ?? throw new InvalidOperationException("The shared preset was not kept.");
        await library.ChooseAsync(s_firstTitle, id);
        await OpenTheMenuAsync(over);
        await ChooseInTheMenuAsync(over, shared.Name, () => null);
        Tap(over.Beside);
        await UntilAsync(() => GameDiffers(root, over), "The game with the shared preset");
        await GamePictures.AdjustAsync(over, size: 130, opacity: 70);
        PressOn(over, over.Model.Controls.Editor.Done);
        await UntilAsync(
            () => root.PresentedViewController is not UIAlertController { ViewIfLoaded.Window: not null } alert
                ? "no question shows"
                : alert.GetTransitionCoordinator() is not null ? "the question still comes"
                : !Router.IsBlocked ? "the game gets the input"
                : QuestionDiffers(alert, over.Model.Menu.Question),
            "The question about a shared preset");
        root.PresentedViewController?.DismissViewController(true, () => over.Menu.Answer(yes: false));
        await UntilAsync(
            () => root.PresentedViewController is not null ? "the question still shows" : GameDiffers(root, over),
            "The game after the question");
        await LookForItsOwnAsync(
            entry => entry?.ControlPresets?.Gamepad?.Preset is { } own && own != id && ControlPresetNames.IsOwn(own),
            "The copy of the shared preset");
        await LookForItsOwnAsync(
            s_firstTitle,
            entry => entry?.ControlPresets?.Gamepad?.Preset == id,
            "The shared preset of the other title");
    }

    // Opens the page of the presets, taps a card and goes back. The presets are read anew as the menu opens, so the
    // card may come only after the page.
    private async Task ChooseInTheMenuAsync(OverGameView over, string name, Func<string?> differs)
    {
        PresetMenuCard? card() => over.Menu.Presets.Cards.FirstOrDefault(found => found.Row.Name == name);
        await OpenThePresetsInTheMenuAsync(over);
        await UntilAsync(
            () => card() is null ? "it has no card" : PresetsDiffer(over),
            $"The page of the presets before {name}");
        card()?.Button.PerformPrimaryAction();
        await UntilAsync(
            () => card() is not { Row.IsChosen: true } ? "its card has no ring"
                : over.Controls.Touches.Places.Preset.Name != name ? "the controls are those of another one"
                : differs() ?? PresetsDiffer(over),
            $"The preset {name}");
        PressInTheMenu(over, over.Model.Menu.Back);
        await UntilAsync(
            () => PresetRowOf(over).ButtonText != name ? $"the row says {PresetRowOf(over).ButtonText}"
                : MenuDiffers(over),
            $"The menu after the preset {name}");
    }

    private static bool IsShared(PresetRowViewModel? row) =>
        row is not null && row.Detail.StartsWith(ControlPresetTexts.Shared, StringComparison.Ordinal);

    private PresetRowViewModel? OwnRow(string name) =>
        PresetPictures.Rows(Presets).FirstOrDefault(row => row.Name == name);

    // The sheet that shows is the one that was asked for, and says all of this.
    private string? SheetDiffers<T>(IEnumerable<string> texts)
        where T : UIViewController =>
        Sheet() is not { TopViewController: T { ViewIfLoaded: { Window: not null } view } } sheet ? "no sheet shows"
            : sheet.GetTransitionCoordinator() is not null ? "the sheet still comes"
            : TextsDiffer(sheet.View!, texts) ?? ButtonsDiffer(view);
}
