// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CoreGraphics;
using Paneport.Core.Logging;
using Paneport.Core.Receiving;
using Paneport.Core.Texts;
using Paneport.Core.ViewModels;
using Paneport.Core.ViewModels.Shelf;
using Paneport.IOS;
using Paneport.IOS.Pages;
using UIKit;

namespace Paneport.DeviceTest.NativePages;

// The pages that receive a game from a computer and unpack a zip (docs/design/receiving.md section 8), worked by the
// player on the phone and by a computer's browser. The address is the Mac's own loopback.
internal sealed partial class NativePageWalk
{
    public async Task RunReceivingAsync()
    {
        var folder = SampleLoad.Game(SampleTitles.Received);
        await TitlePictures.OpenTheSheetAsync(frame);
        await UntilAsync(() => WaysDiffer(), "The sheet with the row that receives");
        await ReceiveHalfAndLeaveAsync(folder);
        await ReceiveTheRestAsync(folder);
        frame.Shelf.CloseAddingCommand.Execute(null);
        await UntilAsync(() => SheetIsLeft() ?? ShelfDiffers(), "The shelf between two games");
        await TitlePictures.OpenTheSheetAsync(frame);
        await UntilAsync(() => WaysDiffer(folder.Name), "The sheet with the folder that arrived");
        await ReceiveAZipAsync(SampleLoad.ZippedGame(SampleTitles.Zipped));
        frame.Shelf.CloseAddingCommand.Execute(null);
        await UntilAsync(() => SheetIsLeft() ?? ShelfDiffers(), "The shelf after both games");
        await LookForAnAddressAsync();
        if (_differences > 0)
        {
            throw Differs();
        }
    }

    // The way back asks while files arrive. What is there stays, and the row in the sheet says how much that is.
    private async Task ReceiveHalfAndLeaveAsync(SampleLoad folder)
    {
        TapInTheSheet(ReceiveTexts.Header);
        await UntilAsync(() => ReceivingDiffers(ReceiveStep.Waiting), "The address and the code");
        using var computer = new SampleSender(Receiving().Address);
        await computer.TypeAsync(Receiving().Code == "000000" ? "000001" : "000000");
        await UntilAsync(
            () => computer.IsConnected ? "a wrong code is taken" : ReceivingDiffers(ReceiveStep.Waiting),
            "A wrong code");
        await computer.TypeAsync(Receiving().Code);
        await UntilAsync(() => ReceivingDiffers(ReceiveStep.Connected), "The computer that is connected");

        await computer.ListAsync(folder);
        await computer.SendAsync(folder.Total / 2);
        await UntilAsync(
            () => ReceivingDiffers(ReceiveStep.Receiving)
                ?? (!UIApplication.SharedApplication.IdleTimerDisabled ? "the screen may go dark" : null),
            "The files that arrive");
        var page = OverTheList<ReceiveController>()!;
        GoBackFrom(page);
        await AnswerAsync(Receiving(), asking => asking.Answer(yes: false), "to go on receiving", page);
        await UntilAsync(
            () => OverTheList<ReceiveController>() != page ? "the page is gone" : HoldDiffers(held: true),
            "The page that stayed");
        GoBackFrom(page);
        await AnswerAsync(Receiving(), asking => asking.Answer(yes: true), "to stop", page);
        await UntilAsync(
            () => Adding().Receiving is not null ? "the phone still receives"
                : Adding().UnfinishedText.Length == 0 ? "no line says it"
                : WaysDiffer(Adding().UnfinishedText) ?? HoldDiffers(held: false),
            "The sheet with the line about what is there");
        await HearAsync(computer, expected: false, "The closed page");
    }

    // With another code the computer goes on where it was, and the sheet goes on with the folder.
    private async Task ReceiveTheRestAsync(SampleLoad folder)
    {
        TapInTheSheet(ReceiveTexts.Header);
        await UntilAsync(
            () => Receiving().UnfinishedText.Length == 0
                ? "nothing is unfinished"
                : ReceivingDiffers(ReceiveStep.Waiting),
            "The page with an unfinished folder");
        var page = OverTheList<ReceiveController>()!;
        await EnlargeAsync(page, "The address, the code and the unfinished folder", () => page.View);
        using var computer = new SampleSender(Receiving().Address);
        await computer.TypeAsync(Receiving().Code);
        await computer.ListAsync(folder);
        var before = computer.At;
        await computer.SendAsync();
        await UntilAsync(
            () => before < folder.Total / 2 ? $"it began again at {before}" : ProgramDiffers(folder.Name),
            "The program of the folder that arrived");
    }

    // The app goes to the background and comes back, and the computer finds it again with the same code.
    private async Task ReceiveAZipAsync(SampleLoad zip)
    {
        TapInTheSheet(ReceiveTexts.Header);
        await UntilAsync(() => ReceivingDiffers(ReceiveStep.Waiting), "The page for the zip");
        using var computer = new SampleSender(Receiving().Address);
        await computer.TypeAsync(Receiving().Code);
        Phone.Lifecycle.NotifyDeactivated();
        Phone.Lifecycle.NotifyEnteredBackground();
        await HearAsync(computer, expected: false, "The app in the background");
        Phone.Lifecycle.NotifyEnteredForeground();
        Phone.Lifecycle.NotifyActivated();
        await HearAsync(computer, expected: true, "The app that is back");
        await UntilAsync(() => ReceivingDiffers(ReceiveStep.Connected), "The computer that is still connected");

        await computer.ListAsync(zip);
        await computer.SendAsync();
        await UntilAsync(() => UnzippingDiffers(), "The zip that arrived");
        var file = Path.Combine(services.Games!.Importer.ImportFolder, zip.Name);
        var there = File.Exists(file);
        ButtonsIn(OverTheList<UnzipController>()!.View!)
            .First(button => button.Configuration?.Title == UnzipTexts.UnzipAndGoOn).PerformPrimaryAction();
        await UntilAsync(
            () => !there ? "the zip was not there" : File.Exists(file) ? "the zip is still there"
                : ProgramDiffers(SampleTitles.Zipped),
            "The program of the zip that is gone");
    }

    // The app's own look at the addresses, which no sample takes the place of. What the Mac has is not this walk's.
    private async Task LookForAnAddressAsync()
    {
        var log = new Warnings();
        var source = new PhoneAddressSource(log);
        using var watch = new WifiWatch(source, log);
        for (var tries = 0; tries < 20 && source.Current is null; tries++)
        {
            await Task.Delay(100);
        }

        say($"seen: The phone's own address: {(source.Current is null ? "none" : "one")}");
        await UntilAsync(() => log.Last, "The look at the addresses");
    }

    private ImportViewModel Adding() =>
        frame.Shelf.Adding ?? throw new InvalidOperationException("No sheet is open.");

    private ReceiveViewModel Receiving() =>
        Adding().Receiving ?? throw new InvalidOperationException("Nothing is received.");

    // The page over the list of the sheet, once it has come to rest.
    private T? OverTheList<T>()
        where T : StepPageController =>
        Sheet() is { TopViewController: T { ViewIfLoaded.Window: not null } page } sheet
            && sheet.GetTransitionCoordinator() is null
            ? page
            : null;

    private void TapInTheSheet(string text)
    {
        var list = ListOf(Sheet()!.TopViewController!.View!)!;
        var path = list.IndexPathsForVisibleItems.FirstOrDefault(
            path => LabelsIn(list.CellForItem(path)!).Any(label => label.Text == text))
            ?? throw new InvalidOperationException($"No row says \"{text}\".");
        if (!list.Delegate!.ShouldHighlightItem(list, path))
        {
            throw new InvalidOperationException($"The row \"{text}\" takes no tap.");
        }

        list.Delegate.ItemSelected(list, path);
    }

    // As a tap on the button of the bar does it.
    private static void GoBackFrom(StepPageController page) => page.NavigationItem.BackAction!.Target(null, null);

    private string? WaysDiffer(params string[] more) =>
        Sheet() is not { TopViewController: AddProgramController { ViewIfLoaded.Window: not null } page } sheet
            || sheet.GetTransitionCoordinator() is not null
            ? "the list of the sheet does not show"
            : TextsDiffer(page.View!, [ReceiveTexts.Header, SampleTitles.WaitingFolder, SampleFiles.Archive, .. more]);

    private string? ProgramDiffers(string name) =>
        Adding() is not { HasCandidate: true, IsBusy: false, Receiving: null, Unzipping: null } adding
            ? "the sheet has no program"
        : adding.Name != name ? $"it has \"{adding.Name}\""
        : Sheet()?.TopViewController is not AddProgramController ? "another page shows"
        : SheetDiffers() ?? HoldDiffers(held: false);

    private string? ReceivingDiffers(ReceiveStep step)
    {
        var model = Receiving();
        if (model.Step != step)
        {
            return $"the phone is at {model.Step}";
        }

        var code = model.Code.Length == 6 ? $"{model.Code[..3]} {model.Code[3..]}" : model.Code;
        string[] wanted =
        [
            model.Text, model.Note, model.Address, code, model.Help, model.UnfinishedText, model.Name,
            model.ProgressText,
        ];
        return OverTheList<ReceiveController>() is not { View: { } view } ? "the page is not there"
            : TextsDiffer(view, wanted) ?? AddressIsHidden(view)
                ?? OffersDiffer(view, model.MainButton, model.SecondButton) ?? HoldDiffers(model.AsksToLeave);
    }

    // The player types the address and the code on the computer, so both are there without scrolling.
    private static string? AddressIsHidden(UIView view)
    {
        if (AllIn<AddressCard>(view).FirstOrDefault() is not { } card || ScrollAround(card, view) is not { } scroll)
        {
            return null;
        }

        view.LayoutIfNeeded();
        var place = card.ConvertRectToView(card.Bounds, scroll);
        var shown = scroll.AdjustedContentInset.InsetRect(scroll.Bounds);
        return shown.Inset(-1, -1).Contains(place) ? null
            : $"the address and the code lie from {place.Top} to {place.Bottom}, and the page shows "
                + $"{shown.Top} to {shown.Bottom}";
    }

    private string? UnzippingDiffers() =>
        Adding().Unzipping is not { Step: UnzipStep.Ready } model ? "the phone does not ask about a zip"
        : OverTheList<UnzipController>() is not { View: { } view } ? "the page of the zip is not there"
        : TextsDiffer(view, [model.Name, model.Text, model.Note])
            ?? OffersDiffer(view, model.Button, null) ?? TitlesAreFaint(view) ?? HoldDiffers(held: false);

    private static string? OffersDiffer(UIView view, ShelfMenuItem? main, ShelfMenuItem? second)
    {
        var wanted = new[] { main, second }.OfType<ShelfMenuItem>().Select(item => item.Text);
        var shown = ButtonsIn(view).Select(button => button.Configuration?.Title).OfType<string>()
            .Where(title => title.Length > 0).ToList();
        return shown.SequenceEqual(wanted) ? ButtonsDiffer(view) : $"the buttons are {string.Join(", ", shown)}";
    }

    // While the way back asks, no swipe takes the page or the sheet away.
    private string? HoldDiffers(bool held) =>
        Sheet() is not { } sheet ? "no sheet shows"
        : sheet.ModalInPresentation != held ? "a swipe down does not do what it should"
        : sheet.InteractivePopGestureRecognizer?.Enabled == held
            || sheet.InteractiveContentPopGestureRecognizer?.Enabled == held
            ? "a swipe to the side does not do what it should"
        : null;

    private async Task HearAsync(SampleSender computer, bool expected, string what)
    {
        var heard = !expected;
        for (var tries = 0; tries < 40 && heard != expected; tries++)
        {
            await Task.Delay(100);
            heard = await computer.IsHeardAsync();
        }

        var difference = heard ? "the computer still reaches the phone" : "the computer reaches nobody";
        await UntilAsync(() => heard == expected ? null : difference, what);
    }

    private sealed class Warnings : ILog
    {
        public string? Last { get; private set; }

        public void Write(LogLevel level, string source, string message)
        {
            if (level >= LogLevel.Warning)
            {
                Last = message;
            }
        }
    }
}
