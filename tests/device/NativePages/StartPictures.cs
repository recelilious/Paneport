// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core;
using Paneport.Core.Input;
using Paneport.Core.Settings;
using Paneport.Core.Steam;
using Paneport.Core.Texts;
using Paneport.Core.ViewModels;
using Paneport.Core.ViewModels.Shelf;
using Paneport.IOS.Pages;

namespace Paneport.DeviceTest.NativePages;

// Opens what the pictures of the first start, the sign-in, the input check and the help show
// (docs/design/native-pages.md sections 16 to 19).
internal static class StartPictures
{
    public const string Walk = "first-start-walk";

    public static bool Has(string name) => IsOnANewPhone(name) || name is "input-check" or "help";

    // The pages over a phone on which nothing was set up yet.
    public static bool IsOnANewPhone(string name) => name is "first-start" or "first-start-helpers"
        or "first-start-ready" or Walk or "sign-in" or "sign-in-approval" or "sign-in-code" or "sign-in-qr";

    // The later steps are those of a player who signed in and left to install the helper apps.
    public static bool IsSignedIn(string name) => name is "first-start-helpers" or "first-start-ready";

    public static FirstStartProgress ProgressOf(string name) =>
        IsSignedIn(name) ? FirstStartProgress.Begun
        : IsOnANewPhone(name) ? FirstStartProgress.NotBegun
        : FirstStartProgress.Done;

    public static async Task OpenAsync(
        string name, AppServices services, FrameViewModel frame, FrameController controller)
    {
        if (!IsOnANewPhone(name))
        {
            await OpenFromTheSettingsAsync(name, services, frame, controller);
            return;
        }

        await NativePageShow.UntilAsync(
            () => controller.PresentedViewController?.ViewIfLoaded?.Window is not null, "The first start");
        var pages = frame.FirstStart!;
        var start = (FirstStartViewModel)pages.Top;
        if (name == "first-start-ready")
        {
            start.MainButton.Command.Run();
        }

        if (!name.StartsWith("sign-in", StringComparison.Ordinal))
        {
            return;
        }

        start.MainButton.Command.Run();
        await NativePageShow.UntilAsync(() => pages.Top is SignInViewModel, "The sign-in");
        var signIn = (SignInViewModel)pages.Top;
        if (name == "sign-in-qr")
        {
            signIn.UseQrCodeCommand.Run();
        }
        else if (name != "sign-in")
        {
            signIn.AccountName = "sample";
            signIn.Password = "sample";
            signIn.SignInCommand.Run();
            var attempt = ((SampleSteamService)services.Steam).SignIn!;
            attempt.Go(new SignInProgress(SignInStage.WaitingForApproval));
            if (name == "sign-in-code")
            {
                attempt.UseCodeInstead();
            }
        }
    }

    // What a player holds at once: some buttons, a stick, a trigger, two keys and two fingers.
    public static void Hold(SampleInputCheck input, InputCheckViewModel page)
    {
        input.Send(
            InputEvent.Gamepad(0, new PadState(
                PadButtons.A | PadButtons.DPadUp | PadButtons.DPadLeft | PadButtons.LeftShoulder,
                RightTrigger: 150,
                LeftX: 21000,
                LeftY: 14000)),
            InputEvent.Key(26, down: true),
            InputEvent.Key(4, down: true),
            InputEvent.MouseMove(120, -40));
        page.Touch(1, TouchPhase.Began, 0.3, 0.6);
        page.Touch(2, TouchPhase.Began, 0.7, 0.4);
    }

    private static async Task OpenFromTheSettingsAsync(
        string name, AppServices services, FrameViewModel frame, FrameController controller)
    {
        await frame.SelectAsync(FrameTabKind.Settings);
        var settings = (SettingsPageViewModel)frame.SelectedPages.Top;
        var text = name == "help" ? HelpTexts.Header : SettingsTexts.CheckInput;
        await NativePageShow.UntilAsync(() => RowOf(settings, text) is not null, "The settings");
        RowOf(settings, text)!.Command!.Run();
        await NativePageShow.UntilAsync(() => frame.SelectedPages.Pages.Count == 2, $"The page of {text}");
        await SettingsPictures.ListAsync(controller);
        if (frame.SelectedPages.Top is InputCheckViewModel page)
        {
            Hold((SampleInputCheck)services.InputCheck!, page);
        }
    }

    public static PlainRowViewModel? RowOf(SettingsPageViewModel settings, string name) => settings.Groups
        .SelectMany(group => group.Rows).OfType<PlainRowViewModel>().FirstOrDefault(row => row.Name == name);
}
