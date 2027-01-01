// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CoreGraphics;
using Foundation;
using Paneport.Core.Input;
using Paneport.Core.Settings;
using Paneport.Core.Steam;
using Paneport.Core.Texts;
using Paneport.Core.ViewModels;
using Paneport.Core.ViewModels.Shelf;
using Paneport.IOS.Pages;
using UIKit;

namespace Paneport.DeviceTest.NativePages;

// A phone on which nothing was set up yet: the first start, with the sign-in and the help on it, and then the input
// check from the settings (docs/design/native-pages.md sections 16 to 19).
internal sealed partial class NativePageWalk
{
    public async Task RunFirstStartAsync()
    {
        await BeginTheFirstStartAsync();
        await AddOverTheFirstStartAsync();
        await SignInAsync();
        await ReadTheHelpAsync();
        await EndTheFirstStartAsync();
        await AskForACoverTooEarlyAsync();
        await CheckTheInputAsync();
        if (_differences > 0)
        {
            throw Differs();
        }
    }

    // It comes once it is known that no sign-in is saved, and waits for a sheet that the player has opened by then.
    private async Task BeginTheFirstStartAsync()
    {
        frame.Shelf.AddFromFileCommand.Execute(null);
        await UntilAsync(
            () => frame.FirstStart is null ? AddingDiffers() : "the first start did not wait for the service",
            "The sheet before the first start");
        Session.Say(SampleSteamService.SignedOut);

        // Long enough for the frame to look twice, so that a first start over the sheet would be there.
        await Task.Delay(1200);
        await UntilAsync(
            () => frame.FirstStart is null ? "there is no first start" : AddingDiffers(),
            "The first start that waits for the sheet");
        frame.Shelf.CloseAddingCommand.Execute(null);
        await UntilAsync(() => StepDiffers(1), "The first start");
        await LookForInTheSettingsAsync(FirstStartProgress.Begun);
    }

    // The sheet for adding is the shelf's, which stays below, and it comes over the first start.
    private async Task AddOverTheFirstStartAsync()
    {
        var cover = Cover();
        Press(ShelfTexts.AddFromFile);
        await UntilAsync(AddingDiffers, "The sheet over the first start");
        frame.Shelf.CloseAddingCommand.Execute(null);
        await UntilAsync(
            () => ReferenceEquals(Sheet(), cover) ? StepDiffers(1) : "the sheet still shows",
            "The first start after the sheet");
    }

    // Each way of a sign-in: the approval, a code in its place, a QR code, a failure, and at last the account.
    private async Task SignInAsync()
    {
        string[] form = [SignInTexts.SignIn, SignInTexts.UseQrCode];
        Press(LibraryTexts.SignInToSteam);
        await UntilAsync(() => SignInDiffers([SignInTexts.PasswordNote], form), "The sign-in");
        var left = Cover().TopViewController!.View!;
        Write(Fields()[1], "sample");
        Cover().PopViewController(true);
        await UntilAsync(
            () => HoldsAPassword(left) ? "the password is still in its field" : StepDiffers(1),
            "The first start after a password that was not sent");
        Press(LibraryTexts.SignInToSteam);
        await UntilAsync(() => SignInDiffers([SignInTexts.PasswordNote], form), "The sign-in again");
        var attempt = EnterTheAccount();
        await UntilAsync(
            () => SignInDiffers([SignInTexts.Connecting], CommonTexts.Cancel), "The sign-in while it connects");
        attempt.Go(new SignInProgress(SignInStage.WaitingForApproval));
        await UntilAsync(
            () => SignInDiffers([SignInTexts.ApproveInApp], SignInTexts.EnterCodeInstead, CommonTexts.Cancel),
            "The wait for the approval");
        await EnlargeAsync(Cover().TopViewController!, "The wait for the approval");
        Press(SignInTexts.EnterCodeInstead);
        await UntilAsync(
            () => SignInDiffers([SignInTexts.AuthenticatorCode], SignInTexts.SendCode, CommonTexts.Cancel)
                ?? (Fields() is [{ IsFirstResponder: true }] ? null : "the field for the code is not in use"),
            "The field for a code");
        Write(Fields()[0], "SAMPLE");
        Press(SignInTexts.SendCode);
        attempt.Go(attempt.Progress with { CodeWasWrong = true });
        await UntilAsync(
            () => attempt.Code != "SAMPLE" ? $"the code that arrived is {attempt.Code}"
                : SignInDiffers([SignInTexts.CodeNotAccepted], SignInTexts.SendCode, CommonTexts.Cancel),
            "The field after a wrong code");
        Press(CommonTexts.Cancel);
        await UntilAsync(() => SignInDiffers([SignInTexts.PasswordNote], form), "The sign-in after the code");

        Press(SignInTexts.UseQrCode);
        await UntilAsync(
            () => SignInDiffers([SignInTexts.QrNote], CommonTexts.Cancel)
                ?? (QrPicture() is null ? "there is no QR code" : null),
            "The QR code");
        var picture = QrPicture();
        Attempt().Go(new SignInProgress(SignInStage.ShowingQrCode, QrChallenge: "https://example.com/next"));
        await UntilAsync(
            () => QrPicture() is { } next && !next.Equals(picture) ? null : "the old one still shows",
            "The next QR code");
        Press(CommonTexts.Cancel);
        await UntilAsync(() => SignInDiffers([SignInTexts.PasswordNote], form), "The sign-in after the QR code");

        EnterTheAccount().End(SignInOutcome.Failed, "Made up.");
        await UntilAsync(
            () => SignInPage().ErrorText is not { Length: > 0 } error ? "there is no error"
                : SignInDiffers([error], form),
            "The sign-in after a failure");
        EnterTheAccount().End(SignInOutcome.LoggedOn);
        await UntilAsync(() => StepDiffers(2), "The first start with an account");
    }

    private async Task ReadTheHelpAsync()
    {
        Press(FirstStartTexts.WhyHelpers);
        await UntilAsync(
            () => CoverPage<RowsPageController>(frame.FirstStart, 2) is { } page
                ? TextsDiffer(page.View!, ((RowsPageViewModel)frame.FirstStart!.Top).Groups.SelectMany(TextsOf))
                : "the help does not show",
            "The help");
        Cover().PopViewController(true);
        await UntilAsync(() => StepDiffers(2), "The first start after the help");
    }

    private async Task EndTheFirstStartAsync()
    {
        Press(FirstStartTexts.HelpersReady);
        await UntilAsync(() => StepDiffers(3), "The last step");
        Press(FirstStartTexts.ToShelf);
        await UntilAsync(
            () => controller.PresentedViewController is not null || frame.FirstStart is not null
                ? "the first start still shows"
                : TabDiffers(FrameTabKind.Library, strip: false) ?? EmptyShelfDiffers(),
            "The shelf after the first start");
        await EnlargeAsync(Page()!, "The shelf after the first start", () => List().EmptyPage());
        await LookForInTheSettingsAsync(FirstStartProgress.Done);
    }

    // At the start of the app the first start can be wanted while the frame itself still comes. iOS holds back what is
    // asked for then and shows it later, so it is not there yet when the frame says that it has appeared. It has to go
    // all the same once it is not wanted any more.
    private async Task AskForACoverTooEarlyAsync()
    {
        object? wanted = new();
        var cover = new FrameCover<object>(() => wanted, _ => FullCover.Of(new UIViewController()));
        var below = new ComingController(itself => cover.Show(itself, isBack: true));
        controller.PresentViewController(below, true, null);
        await UntilAsync(
            () => below is { IsBeingPresented: true, ViewIfLoaded.Window: not null } ? null : "it does not come",
            "A controller that comes");
        cover.Show(below);
        await UntilAsync(
            () => below.PresentedViewController is { IsBeingPresented: false } ? null : "it does not show",
            "The cover that was asked for too early");
        wanted = null;
        cover.Show(below);
        await UntilAsync(
            () => below.PresentedViewController is null ? null : "it still shows", "The controller without that cover");
        controller.DismissViewController(true, null);
        await UntilAsync(
            () => controller.PresentedViewController is null ? null : "it still shows",
            "The frame without that controller");
    }

    // Lies over the frame, and says when it has appeared, as the frame does.
    private sealed class ComingController : UIViewController
    {
        private readonly Action<UIViewController> _appeared;

        public ComingController(Action<UIViewController> appeared)
        {
            _appeared = appeared;
            ModalPresentationStyle = UIModalPresentationStyle.OverFullScreen;
        }

        public override void ViewDidAppear(bool animated)
        {
            base.ViewDidAppear(animated);
            _appeared(this);
        }
    }

    private async Task CheckTheInputAsync()
    {
        var input = (SampleInputCheck)services.InputCheck!;
        TapTab(FrameTabKind.Settings);
        await UntilAsync(
            () => TabDiffers(FrameTabKind.Settings, strip: false) ?? RowsDiffer(pages: 1),
            "The settings after the first start");
        Tap(StartPictures.RowOf((SettingsPageViewModel)Rows(), SettingsTexts.CheckInput)!);
        await UntilAsync(InputDiffers, "The input check");
        StartPictures.Hold(input, InputPage());
        await UntilAsync(
            () => InputPage().Pads.All(pad => pad.State.Buttons == PadButtons.None)
                ? "nothing is held"
                : InputDiffers(),
            "The input check with much held");
        await OpenTheGameCheckAsync();
        input.Send(InputEvent.GamepadGone(0));
        await UntilAsync(
            () => InputPage().LacksController ? InputDiffers() : "the controller is still there",
            "The input check without a controller");
        input.Give(InputCheckAccess.Game);
        await UntilAsync(
            () => Page() is InputCheckController page && InputPage().Status.Length > 0
                ? TextsDiffer(page.View!, [InputCheckTexts.TakenByGame])
                : "the page still reads",
            "The input check during a game");
        await EnlargeAsync(Page()!, "The input check during a game");
        Navigation().PopViewController(true);
        await UntilAsync(() => RowsDiffer(pages: 1), "The settings after the input check");
    }

    // The last row of the page opens the page of the check program, and the way back leads to the input check.
    private async Task OpenTheGameCheckAsync()
    {
        var last = ListOf(Page()!.View!)!.NumberOfSections() - 1;
        var list = ScrollTheListTo(last, 0);
        list.Delegate!.ItemSelected(list, NSIndexPath.FromRowSection(0, last));
        await UntilAsync(GameCheckDiffers, "The page of the check program");
        Navigation().PopViewController(true);
        await UntilAsync(InputDiffers, "The input check after the check program");
    }

    // iOS's page for missing content, or another part of a page, in the largest text that iOS offers, which can need
    // more than the screen: nothing of it may be cut off, and all of it lies on the screen or in what scrolls. Then the
    // text has its own size again.
    private async Task EnlargeAsync(UIViewController page, string what, Func<UIView?>? part = null)
    {
        var view = page.View!;
        var (size, height) = (page.TraitCollection.PreferredContentSizeCategory, lineHeights());
        page.TraitOverrides.PreferredContentSizeCategory =
            UIContentSizeCategory.AccessibilityExtraExtraExtraLarge.GetConstant()!;
        await UntilAsync(
            () => lineHeights() <= height ? "the text did not grow" : OutOfReach(view, labels()),
            $"{what}, in large text");
        page.TraitOverrides.PreferredContentSizeCategory = size;
        await UntilAsync(
            () => lineHeights() > height ? "the text is still large" : null, $"{what}, in the text's own size");

        IEnumerable<UILabel> labels() => part is null
            ? LabelsIn(AllIn<UIContentUnavailableView>(view).First()).Union(ButtonsIn(view).SelectMany(LabelsIn))
            : part() is { } shown ? LabelsIn(shown) : [];
        double lineHeights() => labels().Sum(label => (double)label.Font.LineHeight);
    }

    private async Task LookForInTheSettingsAsync(FirstStartProgress wanted)
    {
        var saved = (await services.Settings.LoadAsync(CancellationToken.None)).FirstStart;
        await UntilAsync(() => saved == wanted ? null : $"they say {saved}", $"The settings file with \"{wanted}\"");
    }

    private SampleSignIn EnterTheAccount()
    {
        Write(Fields()[0], "sample");
        Write(Fields()[1], "sample");
        Press(SignInTexts.SignIn);
        return Attempt();
    }

    private SampleSteamService Session => (SampleSteamService)services.Steam;

    private SampleSignIn Attempt() => Session.SignIn ?? throw new InvalidOperationException("No sign-in runs.");

    // As a player types: the field has the text, and then says so.
    private static void Write(UITextField field, string text)
    {
        field.Text = text;
        field.SendActionForControlEvents(UIControlEvent.EditingChanged);
    }

    private void Press(string title)
    {
        var button = ButtonsIn(Cover().TopViewController!.View!)
            .FirstOrDefault(button => button.Configuration?.Title == title);
        (button ?? throw new InvalidOperationException($"There is no button \"{title}\".")).PerformPrimaryAction();
    }

    private PageNavigation Cover() =>
        controller.PresentedViewController as PageNavigation
        ?? throw new InvalidOperationException("Nothing lies over the frame.");

    // The page on top of what lies over the frame, when it is one of these and the pages below it are as many as they
    // should be. UIKit takes no change of the pages while one moves, so a page that still comes in does not count yet.
    private T? CoverPage<T>(PageStack? stack, int pages)
        where T : UIViewController =>
        stack?.Pages.Count == pages
            && controller.PresentedViewController is PageNavigation { IsBeingDismissed: false } cover
            && cover.ViewControllers?.Length == pages
            && cover.GetTransitionCoordinator() is null
            && cover.TopViewController is T { ViewIfLoaded.Window: not null } page
                ? page
                : null;

    private string? AddingDiffers() =>
        Sheet() is { TopViewController: AddProgramController { ViewIfLoaded.Window: not null } }
            ? null
            : "the sheet does not show";

    private List<UITextField> Fields() => [.. AllIn<UITextField>(Cover().TopViewController!.View!)];

    private UIImage? QrPicture() =>
        AllIn<QrCode>(Cover().TopViewController!.View!).SelectMany(AllIn<UIImageView>).FirstOrDefault()?.Image;

    // The row of the check program is there from the start, and what an empty shelf says stands below it.
    private string? EmptyShelfDiffers() =>
        ShelfDiffers() is { } wrong ? wrong
        : frame.Shelf.Empty is not { } empty ? "the shelf is not empty"
        : RowCount() != 1 ? $"there are {RowCount()} rows"
        : List().EmptyPage() is not { } page ? "the page of the empty shelf does not show"
        : page.Frame.Top < List().VisibleCells.Max(cell => (double)cell.Frame.Bottom) ? "the page covers the row"
        : TextsDiffer(Page()!.View!, [GameCheckTexts.Name, GameCheckTexts.ComesWithPaneport, empty.Title, empty.Detail])
            ?? empty.Buttons.Select(button => ControlDiffers(Page()!.View!, button.Text))
                .FirstOrDefault(difference => difference is not null);

    // The buttons of iOS's page for missing content are its own, so each is found by its text.
    private static string? ControlDiffers(UIView view, string title)
    {
        UIView? control = LabelsIn(view).FirstOrDefault(label => label.Text == title);
        while (control is not (null or UIControl))
        {
            control = control.Superview;
        }

        return control is null ? $"there is no button \"{title}\""
            : control.Bounds.Width < Smallest || control.Bounds.Height < Smallest
                ? $"the button \"{title}\" is {control.Bounds.Width} by {control.Bounds.Height}"
            : null;
    }

    private static string? OutOfReach(UIView view, IEnumerable<UILabel> labels)
    {
        view.LayoutIfNeeded();
        foreach (var label in labels)
        {
            var needed = label.SizeThatFits(new CGSize(label.Bounds.Width, nfloat.MaxValue)).Height;
            if (label.Bounds.Height < needed - 1)
            {
                return $"\"{label.Text}\" is {label.Bounds.Height} high and needs {needed}";
            }

            var scroll = ScrollAround(label, view);
            var place = label.ConvertRectToView(label.Bounds, scroll ?? view);
            var room = scroll is null
                ? view.SafeAreaLayoutGuide.LayoutFrame
                : new CGRect(CGPoint.Empty, scroll.ContentSize);
            if (!room.Inset(-1, -1).Contains(place))
            {
                return $"\"{label.Text}\" lies from {place.Top} to {place.Bottom}, and there is room from "
                    + $"{room.Top} to {room.Bottom}";
            }
        }

        return null;
    }

    private static UIScrollView? ScrollAround(UIView? part, UIView end) =>
        part is null || part.Equals(end) ? null
        : part is UIScrollView { ScrollEnabled: true } scroll ? scroll
        : ScrollAround(part.Superview, end);

    private SignInViewModel SignInPage() => (SignInViewModel)frame.FirstStart!.Top;

    private InputCheckViewModel InputPage() => (InputCheckViewModel)frame.SelectedPages.Top;

    private static IEnumerable<T> AllIn<T>(UIView view)
        where T : UIView =>
        view.Hidden ? [] : view is T found ? [found] : view.Subviews.SelectMany(AllIn<T>);

    private string? StepDiffers(int number)
    {
        if (CoverPage<FirstStartController>(frame.FirstStart, 1) is not { View: { } view } page)
        {
            return "the first start does not show";
        }

        var model = (FirstStartViewModel)frame.FirstStart!.Top;
        string[] buttons = model.SecondButton is { } other
            ? [model.MainButton.Text, other.Text]
            : [model.MainButton.Text];
        var current = model.Steps.Single(step => step.State == FirstStartStepState.Current).Number;
        return current != number ? $"it is at step {current}"
            : Page() is null ? "the shelf is not in the window any more"
            : page.NavigationItem.RightBarButtonItem?.Title != FirstStartTexts.Later ? "there is no way out"
            : !AllIn<FirstStartStepView>(view).Select(step => step.AccessibilityValue)
                .SequenceEqual(model.Steps.Select(step => step.SpokenDetail)) ? "VoiceOver hears something else"
            : TextsDiffer(view, [model.Header, model.Introduction, .. model.Steps.SelectMany(TextsOf)])
                ?? TitlesDiffer(view, buttons)
                ?? ButtonsDiffer(view)
                ?? TitlesAreFaint(view);
    }

    private static string[] TextsOf(FirstStartStep step) => [step.Name, step.Detail];

    private string? SignInDiffers(string[] texts, params string[] buttons) =>
        CoverPage<SignInController>(frame.FirstStart, 2) is not { View: { } view } ? "the sign-in does not show"
        : TitlesDiffer(view, buttons) ?? TextsDiffer(view, texts) ?? ButtonsDiffer(view) ?? TitlesAreFaint(view)
            ?? (SignInPage().Password.Length > 0 || HoldsAPassword(view) ? "the password is still there" : null);

    // Also in a part of the page that is hidden.
    private static bool HoldsAPassword(UIView view) =>
        view is UITextField { SecureTextEntry: true, Text.Length: > 0 } || view.Subviews.Any(HoldsAPassword);

    // The buttons that show, from the top down, and no others.
    private static string? TitlesDiffer(UIView view, string[] wanted)
    {
        var shown = ButtonsIn(view)
            .OrderBy(button => button.ConvertPointToView(CGPoint.Empty, view).Y)
            .Select(button => button.Configuration?.Title ?? string.Empty)
            .ToList();
        return shown.SequenceEqual(wanted) ? null : $"the buttons are \"{string.Join("\", \"", shown)}\"";
    }

    // It says where the program comes from and what it is for. The app keeps it, so its page has no menu.
    private string? GameCheckDiffers()
    {
        if (PagesDiffer(3) is { } difference)
        {
            return difference;
        }

        if (Page() is not TitlePageController { View: { } view } page)
        {
            return "another page shows";
        }

        var model = TitlePage();
        return model.Rating is not null || model.HasSection ? "it has more than its settings"
            : page.NavigationItem.RightBarButtonItem is not null ? "it has a menu"
            : TextsDiffer(
                view,
                [
                    GameCheckTexts.Name, GameCheckTexts.ComesWithPaneport, GameCheckTexts.Explained, ShelfTexts.Start,
                    model.Settings!.Header,
                ])
                ?? ButtonsDiffer(view);
    }

    private string? InputDiffers()
    {
        if (PagesDiffer(2) is { } difference)
        {
            return difference;
        }

        if (Page() is not InputCheckController { View: { } view })
        {
            return "another page shows";
        }

        var page = InputPage();
        var pads = page.LacksController
            ? [InputCheckViewModel.ConnectText]
            : page.Pads.SelectMany(pad => (string[])[pad.Title, pad.StateText]);
        return page.IsReading && Page() is { IsFirstResponder: false } ? "a key would go past the page"
            : AllIn<PadSymbol>(new PadView()).Any(symbol => symbol.LacksPicture) ? "iOS lacks a button's symbol"
            : TextsDiffer(
                view,
                [
                    InputCheckViewModel.Introduction, .. pads, InputCheckViewModel.MenuText,
                    page.KeyboardText, page.MouseText, page.TouchText, page.GameCheckRow?.Name ?? "Made up.",
                    InputCheckViewModel.GameCheckNote,
                ]);
    }
}
