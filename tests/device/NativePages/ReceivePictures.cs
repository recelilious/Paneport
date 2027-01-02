// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core;
using Paneport.Core.ViewModels;
using Paneport.Core.ViewModels.Shelf;
using Paneport.IOS.Pages;
using UIKit;

namespace Paneport.DeviceTest.NativePages;

// Opens what the pictures of the pages that receive a game from a computer and unpack a zip show, over the sheet that
// adds a program (docs/design/native-pages.md section 12). A sample computer sends over the Mac's own loopback.
internal static class ReceivePictures
{
    public const string Walk = "receive-walk";

    // What a phone at home shows. The sample phone listens on the loopback, and its code is another one each time.
    private const string Code = "482915";

    private static readonly string s_address = $"http://{string.Join('.', 192, 168, 1, 23)}:8080";

    // None is longer.
    private static readonly string s_longest = $"http://{string.Join('.', 192, 168, 100, 123)}:8080";

    private static SampleSender? s_computer;

    public static bool Has(string name) => name is Walk or "add-unfinished" or "receive" or "receive-unfinished"
        or "receive-connected" or "receive-files" or "receive-leave" or "receive-changed" or "receive-no-room"
        or "receive-no-wifi" or "unzip" or "unzip-working" or "unzip-no-room";

    public static async Task OpenAsync(
        string name, AppServices services, FrameViewModel frame, FrameController controller)
    {
        s_computer?.Dispose();
        s_computer = null;
        var phone = (SamplePhone)services.Host;
        if (name.StartsWith("unzip", StringComparison.Ordinal))
        {
            var zip = SampleLoad.ZippedGame(SampleTitles.Zipped, megabytes: 240).Files[0];
            File.WriteAllBytes(Path.Combine(services.Games!.Importer.ImportFolder, zip.Path), zip.Bytes);
        }

        await TitlePictures.OpenTheSheetAsync(frame);
        var adding = frame.Shelf.Adding!;
        switch (name)
        {
            case "unzip":
                await UnzipAsync(adding, UnzipStep.Ready);
                return;
            case "unzip-no-room":
                phone.FreeBytes = 90_000_000;
                await UnzipAsync(adding, UnzipStep.NoRoom);
                return;
            case "unzip-working":
                await UnzipAsync(adding, UnzipStep.Ready);
                phone.PartsUntilTheWorkWaits = 700;
                adding.Unzipping!.Button!.Command.Run();
                await NativePageShow.UntilAsync(() => adding.Unzipping.Progress > 0, "The first part");
                return;
            case "receive-no-wifi":
                phone.Address = null;
                await ReceiveAsync(adding, ReceiveStep.NoNetwork);
                return;
        }

        await ReceiveAsync(adding, ReceiveStep.Waiting);
        if (name == "receive")
        {
            await ShowTheAddressAsync(controller, s_address);
            return;
        }

        var computer = s_computer = new SampleSender(adding.Receiving!.Address);
        await computer.TypeAsync(adding.Receiving.Code);
        if (name == "receive-connected")
        {
            await UntilAsync(adding, ReceiveStep.Connected);
            return;
        }

        var load = SampleLoad.Large(SampleTitles.Received);
        await computer.ListAsync(load);
        await computer.SendAsync(24_000_000);
        switch (name)
        {
            case "receive-changed":
                await computer.ListAsync(load with { Time = 2_000 });
                await UntilAsync(adding, ReceiveStep.FolderChanged);
                break;
            case "receive-no-room":
                phone.FreeBytes = 0;
                await computer.SendAsync();
                await UntilAsync(adding, ReceiveStep.NoRoom);
                break;
            case "receive-files" or "receive-leave":
                _ = computer.TrickleAsync();
                await NativePageShow.UntilAsync(
                    () => adding.Receiving is { Step: ReceiveStep.Receiving, AsksToLeave: true }, "The files");
                if (name == "receive-leave")
                {
                    adding.Receiving.LeaveCommand.Run();
                }

                break;
            default:
                adding.CloseReceivingCommand.Run();
                await NativePageShow.UntilAsync(() => adding.UnfinishedText.Length > 0, "The unfinished folder");
                if (name == "receive-unfinished")
                {
                    await Task.Delay(700);
                    await ReceiveAsync(adding, ReceiveStep.Waiting);
                    await ShowTheAddressAsync(controller, s_longest);
                }

                break;
        }
    }

    private static async Task UnzipAsync(ImportViewModel adding, UnzipStep step)
    {
        await Task.Delay(700);
        adding.UnzipCommand.Execute(adding.Zips.First(zip => zip.Name != SampleFiles.Archive));
        await NativePageShow.UntilAsync(() => adding.Unzipping?.Step == step, $"The zip at {step}");
    }

    private static async Task ReceiveAsync(ImportViewModel adding, ReceiveStep step)
    {
        await Task.Delay(700);
        adding.ReceiveCommand.Run();
        await UntilAsync(adding, step);
    }

    private static Task UntilAsync(ImportViewModel adding, ReceiveStep step) =>
        NativePageShow.UntilAsync(() => adding.Receiving?.Step == step, $"The page at {step}");

    private static async Task ShowTheAddressAsync(FrameController controller, string address)
    {
        AddressCard? card = null;
        await NativePageShow.UntilAsync(
            () => (card = CardIn(Presenting.Topmost(controller).View!)) is { Window: not null }, "The address");
        await Task.Delay(700);
        card!.Show(address, Code, Styles.AreLargest(card.TraitCollection));
    }

    private static AddressCard? CardIn(UIView view) =>
        view as AddressCard ?? view.Subviews.Select(CardIn).FirstOrDefault(found => found is not null);
}
