// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core;
using Paneport.Core.Jit;
using Paneport.Core.Sessions;
using Paneport.Core.ViewModels.Shelf;
using Paneport.IOS.Pages;
using UIKit;

namespace Paneport.DeviceTest.NativePages;

// Opens what the pictures of the start and the end of a game show (docs/design/native-pages.md sections 20 to 22).
internal static class PlayPictures
{
    public const string Walk = "play-walk";

    // The exit code of a program that Windows ended for a wrong memory access.
    public const long CrashCode = 0xC0000005;

    // As long as the sheet waits for the helper app before it says that nothing came.
    public static TimeSpan WaitForTheHelper { get; } = TimeSpan.FromSeconds(10);

    public static bool Has(string name) => HasACutGame(name) || name is "prepare" or "prepare-waits"
        or "prepare-alone" or "prepare-failed" or "game-end" or "game-closed" or "sheet-trial" or "touch-trial";

    // The game before this launch was cut off.
    public static bool HasACutGame(string name) => name is Walk or "last-run" or "last-run-covers";

    public static async Task OpenAsync(
        string name, AppServices services, FrameViewModel frame, FrameController controller)
    {
        if (HasACutGame(name))
        {
            await NativePageShow.UntilAsync(() => frame.Shelf.LastRun is not null, "The line about the last run");
            return;
        }

        if (name == "touch-trial")
        {
            await TouchControlsTrial.ShowAsync(controller, NativePageShow.Append);
            return;
        }

        var phone = (SamplePhone)services.Host;
        var sheet = await StartAsync(frame);
        await OnTheScreenAsync<PageNavigation>(controller);
        if (name == "sheet-trial")
        {
            await NativePageWalk.TryTheTitlesAsync(controller.PresentedViewController!, NativePageShow.Append);
            return;
        }

        if (name == "prepare")
        {
            return;
        }

        sheet.MainButton!.Command.Run();
        await NativePageShow.UntilAsync(() => sheet.Step == PreparationStep.Waits, "The wait");
        switch (name)
        {
            case "prepare-alone":
                phone.Skip(WaitForTheHelper);
                services.Diagnostics.Memory.Sample();
                break;
            case "prepare-failed":
                phone.GoTo(JitState.Failed);
                break;
            case "game-end":
                await PlayAsync(services, frame, TimeSpan.FromMinutes(42), 0);
                await OnTheScreenAsync<GameEndController>(controller);
                break;
            case "game-closed":
                await PlayAsync(services, frame, TimeSpan.FromMinutes(3), CrashCode);
                await OnTheScreenAsync<GameEndController>(controller);
                break;
        }
    }

    // What comes over the frame waits until an alert or a sheet before it is gone.
    private static Task OnTheScreenAsync<T>(FrameController controller)
        where T : UIViewController =>
        NativePageShow.UntilAsync(
            () => controller.PresentedViewController is T { ViewIfLoaded.Window: not null } shown
                && shown.GetTransitionCoordinator() is null,
            typeof(T).Name);

    // The program that was added needs a word on its copy protection before its first start.
    private static async Task<PreparationViewModel> StartAsync(FrameViewModel frame)
    {
        var page = await TitlePictures.OpenAsync(frame, SampleTitles.AddedName);
        page.ActCommand.Run();
        await NativePageShow.UntilAsync(() => page.Question is not null, "The question");
        page.Question!.Yes.Execute(null);
        await NativePageShow.UntilAsync(() => frame.Preparation is not null, "The sheet");
        return (PreparationViewModel)frame.Preparation!.Top;
    }

    private static async Task PlayAsync(AppServices services, FrameViewModel frame, TimeSpan time, long code)
    {
        var phone = (SamplePhone)services.Host;
        phone.GoTo(JitState.Ready);
        await NativePageShow.UntilAsync(
            () => services.Games!.Controller.Phase == GameLaunchPhase.Running, "The game");
        phone.Skip(time);
        phone.EndTheGame(code);
        await NativePageShow.UntilAsync(() => frame.GameEnd is not null, "The page after the game");
    }
}
