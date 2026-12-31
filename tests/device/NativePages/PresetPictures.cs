// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Windows.Input;
using Paneport.Core;
using Paneport.Core.Controls;
using Paneport.Core.Texts;
using Paneport.Core.ViewModels.Shelf;
using Paneport.IOS.Pages;

namespace Paneport.DeviceTest.NativePages;

// Opens what the pictures of a program's presets show (docs/design/native-pages.md section 27).
internal static class PresetPictures
{
    public const string Walk = "presets-walk";

    // Beside the shipped ones, as a player would have made or got them.
    public static string OwnName => Named("Big buttons", "大按键");

    public static string SharedName => Named("Sides swapped", "左右换边");

    public static string FriendsName => Named("Kai's shooter", "小凯的射击");

    public static bool Has(string name) => name is Walk or "presets" or "presets-end" or "presets-menu"
        or "presets-code" or "presets-import" or "presets-wrong" or "presets-question" or "presets-defaults";

    public static async Task OpenAsync(string name, FrameViewModel frame, FrameController controller)
    {
        if (name == "presets-defaults")
        {
            await FillAsync(await OpenTheDefaultsAsync(frame));
            return;
        }

        var page = await OpenAsync(frame, SampleTitles.First);
        await FillAsync(page);
        switch (name)
        {
            case "presets-end":
                await SettingsPictures.ScrollToTheEndAsync(controller);
                break;
            case "presets-menu":
                await TitlePictures.OpenAMenuAsync(await SettingsPictures.ListAsync(controller));
                break;
            case "presets-code":
                await Task.Delay(700);
                Item(Row(page, FriendsName), ControlPresetTexts.ExportCode).Command.Run();
                break;
            case "presets-import" or "presets-wrong":
                await Task.Delay(700);
                var code = ControlPresetCode.Write(Friends);
                var import = await OpenTheImportAsync(page);
                import.Text = name == "presets-wrong"
                    ? code[..^3]
                    : $"{Named("This is mine, try it:", "这是我的，你试试：")}\n{code}";
                break;
            case "presets-question":
                await Task.Delay(700);
                Item(Row(page, OwnName), ControlPresetTexts.Delete).Command.Run();
                await NativePageShow.UntilAsync(() => page.Question is not null, "The question");
                break;
        }
    }

    // The page of a title's presets, over the title's own page.
    public static async Task<PresetsPageViewModel> OpenAsync(FrameViewModel frame, string title)
    {
        var page = await TitlePictures.OpenAsync(frame, title);
        await NativePageShow.UntilAsync(() => page.Settings?.Presets is not null, "The card of the presets");
        return await OpenAsync(frame, page.Settings!.Presets!.Open);
    }

    public static PresetRowViewModel Row(PresetsPageViewModel page, string name) =>
        Rows(page).First(row => row.Name == name);

    public static IEnumerable<PresetRowViewModel> Rows(PresetsPageViewModel page) =>
        page.Groups.SelectMany(group => group.Rows).OfType<PresetRowViewModel>();

    public static ShelfMenuItem Item(PresetRowViewModel row, string text) =>
        row.Menu.SelectMany(section => section).First(item => item.Text == text);

    public static async Task<PresetImportViewModel> OpenTheImportAsync(PresetsPageViewModel page)
    {
        page.Add.SelectMany(section => section).First(item => item.Text == ControlPresetTexts.ImportCode).Command.Run();
        await NativePageShow.UntilAsync(() => page.Import is not null, "The sheet for a code");
        return page.Import!;
    }

    // What a friend sent: more keys than the shipped one has, and a macro.
    public static ControlPreset Friends
    {
        get
        {
            var shooter = ShippedPresets.Find(ShippedPresets.Shooter)!;
            return shooter with
            {
                Name = FriendsName,
                Controls =
                [
                    .. shooter.Controls,
                    new PresetControl(ControlFace.Blank, ControlAnchor.BottomRight, 40, 300, ControlAction.Macro(0)),
                ],
                Macros =
                [
                    new ControlMacro(
                        Named("Swap twice", "连切"),
                        MacroPlay.Once,
                        [
                            MacroStep.Tap(ControlAction.Key(KeyQ)),
                            MacroStep.Wait(60),
                            MacroStep.Tap(ControlAction.Key(KeyQ)),
                        ]),
                ],
            };
        }
    }

    // The number of the key Q in USB's list of keys.
    private const int KeyQ = 0x14;

    public static ControlPreset Own =>
        ShippedPresets.Find(ShippedPresets.FullScreen)! with { Name = OwnName, Size = 120 };

    public static ControlPreset Shared
    {
        get
        {
            var editor = new ControlsEditor(ShippedPresets.Find(ShippedPresets.BesidePicture)!);
            editor.Mirror();
            return editor.Preset with { Name = SharedName };
        }
    }

    private static async Task<PresetsPageViewModel> OpenTheDefaultsAsync(FrameViewModel frame)
    {
        await frame.SelectAsync(FrameTabKind.Settings);
        var settings = (SettingsPageViewModel)frame.SelectedPages.Top;
        await NativePageShow.UntilAsync(() => !settings.IsLoading && settings.Groups.Count > 0, "The settings");
        ((PlainRowViewModel)settings.Groups.First(group => group.Key == "programs").Rows[0]).Command!.Run();
        await NativePageShow.UntilAsync(
            () => frame.SelectedPages.Top is DefaultsPageViewModel { IsLoading: false }, "The defaults");
        var card = ((DefaultsPageViewModel)frame.SelectedPages.Top).Groups.SelectMany(group => group.Rows)
            .OfType<PresetCardViewModel>().Single();
        return await OpenAsync(frame, card.Open);
    }

    private static async Task<PresetsPageViewModel> OpenAsync(FrameViewModel frame, ICommand open)
    {
        await Task.Delay(700);
        open.Run();
        await NativePageShow.UntilAsync(
            () => frame.SelectedPages.Top is PresetsPageViewModel { IsLoading: false, Groups.Count: > 0 },
            "The presets");
        return (PresetsPageViewModel)frame.SelectedPages.Top;
    }

    // Each comes in as a code. The one of the player's own becomes the default, and one is shared.
    private static async Task FillAsync(PresetsPageViewModel page)
    {
        await Task.Delay(700);
        await TakeInAsync(page, Own, use: true);
        await TakeInAsync(page, Shared, use: false);
        await TakeInAsync(page, Friends, use: false);
        if (Row(page, SharedName).Menu.SelectMany(section => section)
            .FirstOrDefault(item => item.Text == ControlPresetTexts.ShareWithAll) is { } share)
        {
            share.Command.Run();
            await NativePageShow.UntilAsync(
                () => Row(page, SharedName).Menu.SelectMany(section => section)
                    .All(item => item.Text != ControlPresetTexts.ShareWithAll),
                "The shared preset");
        }

        await Task.Delay(700);
    }

    private static async Task TakeInAsync(PresetsPageViewModel page, ControlPreset preset, bool use)
    {
        var import = await OpenTheImportAsync(page);
        import.Text = ControlPresetCode.Write(preset);
        await NativePageShow.UntilAsync(() => import.Preset is not null, $"The code of {preset.Name}");
        (use ? import.Use : import.Keep)!.Command.Run();
        await NativePageShow.UntilAsync(
            () => page.Import is null && Rows(page).Any(row => row.Name == preset.Name), preset.Name);
    }

    private static string Named(string english, string chinese) => UiLanguage.IsChinese ? chinese : english;
}
