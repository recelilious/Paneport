// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Foundation;
using Paneport.Core.Texts;
using Paneport.Core.ViewModels;
using Paneport.Core.ViewModels.Shelf;
using Paneport.IOS.Pages;
using UIKit;

namespace Paneport.DeviceTest.NativePages;

// The walk's part on the settings, the defaults and the developer mode (docs/design/native-pages.md sections 14, 15
// and 23).
internal sealed partial class NativePageWalk
{
    private const int TapsOnTheVersion = 7;

    private async Task WorkOnTheSettingsAsync()
    {
        TapTab(FrameTabKind.Settings);
        await UntilAsync(() => TabDiffers(FrameTabKind.Settings, strip: false) ?? RowsDiffer(pages: 1), "The settings");
        await WorkOnTheDefaultsAsync();
        await ReadTwoLicensesAsync();
        await AskToSignOutAsync();
        await TurnTheDeveloperModeOnAsync();
        await LookAtATitleAsync();
        await TurnTheDeveloperModeOffAsync();
        TapTab(FrameTabKind.Library);
        await UntilAsync(
            () => TabDiffers(FrameTabKind.Library, strip: true) ?? ShelfDiffers(), "The shelf after the settings");
    }

    // A default that is chosen shows on the page of a title that follows it, and the title's own settings are taken
    // back there.
    private async Task WorkOnTheDefaultsAsync()
    {
        Tap(Group("programs").Rows[0]);
        await UntilAsync(() => RowsDiffer(pages: 2) ?? MenusDiffer(), "The defaults");
        await ChooseTheHeatAsync();

        var resolution = (SettingRowViewModel)Group("picture").Rows[0];
        var chosen = resolution.Menu[1][^2];
        chosen.Command.Run();
        await UntilAsync(
            () => resolution.Value == chosen.Text ? RowsDiffer(pages: 2) : $"the resolution is {resolution.Value}",
            "The defaults with a resolution");
        await LookAtATitleThatFollowsAsync(chosen.Text);

        TapTab(FrameTabKind.Settings);
        await UntilAsync(
            () => TabDiffers(FrameTabKind.Settings, strip: false) ?? RowsDiffer(pages: 2), "The defaults once more");
        var automatic = resolution.Menu[0][0];
        automatic.Command.Run();
        await UntilAsync(
            () => resolution.Value == automatic.Text ? RowsDiffer(pages: 2) : $"the resolution is {resolution.Value}",
            "The defaults without the resolution");
        Navigation().PopViewController(true);
        await UntilAsync(() => RowsDiffer(pages: 1), "The settings after the defaults");
    }

    private async Task LookAtATitleThatFollowsAsync(string resolution)
    {
        TapTab(FrameTabKind.Library);
        await UntilAsync(
            () => TabDiffers(FrameTabKind.Library, strip: true) ?? ShelfDiffers(), "The shelf before a default");
        TapRow(0, 0);
        await UntilAsync(
            () => TitleDiffers() ?? (TitlePage().Settings!.Rows[0] is var row && row.Value == resolution
                && row.Menu[0][0].Text == TitlePageTexts.UseDefault(resolution)
                ? null
                : "the title does not follow the default"),
            "The title that follows the default");
        await WorkOnTheAdvancedSettingsAsync();

        // The page reads again what the advanced page saved.
        await UntilAsync(
            () => TitlePage().Settings!.CanReset ? TitleDiffers() : "no value is the title's own",
            "The title after its advanced settings");
        TapTheReset();
        await UntilAsync(
            () => TitlePage().Settings!.CanReset ? "a value is still the title's own" : TitleDiffers(),
            "The title after the reset of both pages");
        Navigation().PopViewController(true);
        await UntilAsync(() => PagesDiffer(1) ?? ShelfDiffers(), "The shelf after a default");
    }

    // A title that has been started changes its Windows files only after a yes.
    private async Task WorkOnTheAdvancedSettingsAsync()
    {
        // The row stands after those of the settings, in their section.
        const int Section = 1;
        var rows = TitlePage().Settings!.Rows.Count;
        var list = ScrollTheListTo(Section, rows);
        list.Delegate!.ItemSelected(list, NSIndexPath.FromRowSection(rows, Section));
        await UntilAsync(() => RowsDiffer(pages: 3) ?? MenusDiffer(), "The advanced settings");

        var programs = (SettingRowViewModel)Group("compatibility").Rows[0];
        programs.Menu[1][^1].Command.Run();
        await UntilAsync(
            () => programs.Mark == SettingMark.Own ? RowsDiffer(pages: 3) : "the row has no mark",
            "The advanced settings with a choice");

        var files = (SettingRowViewModel)Group("compatibility").Rows[2];
        var before = files.Value;
        foreach (var yes in (bool[])[false, true])
        {
            files.Menu[0][^1].Command.Run();
            await AnswerAsync(Rows(), yes);
            await UntilAsync(
                () => (files.Value != before) == yes ? RowsDiffer(pages: 3) : $"the row says {files.Value}",
                $"The Windows files after the {(yes ? "yes" : "no")}");
        }

        Navigation().PopViewController(true);
        await UntilAsync(TitleDiffers, "The title after the way back");
    }

    // The last preset brings two rows with steppers, and a step on one of them is saved.
    private async Task ChooseTheHeatAsync()
    {
        var heat = (SettingRowViewModel)Group("picture").Rows[2];
        var count = Group("picture").Rows.Count;
        heat.Menu[0][^1].Command.Run();
        await UntilAsync(
            () => Group("picture").Rows.Count == count + 2 ? RowsDiffer(pages: 2) : "the two rows are not there",
            "The defaults with the own frame rates");
        var row = Group("picture").Rows.OfType<StepperRowViewModel>().First();
        var before = row.Number;
        var stepper = Find<UIStepper>(CellOf(row));
        stepper.Value = before - 1;
        stepper.SendActionForControlEvents(UIControlEvent.ValueChanged);
        await UntilAsync(
            () => row.Number == before - 1 ? RowsDiffer(pages: 2) : $"the number is {row.Number}",
            "The defaults after a step");
        heat.Menu[0][1].Command.Run();
        await UntilAsync(
            () => Group("picture").Rows.Count == count ? RowsDiffer(pages: 2) : "the two rows are still there",
            "The defaults without the own frame rates");
    }

    // UIKit leaves a page out while another one still moves, or takes it late by itself. The first text is asked for
    // while the list comes, and the second one while the first goes away. Both have to go away again.
    private async Task ReadTwoLicensesAsync()
    {
        Tap(Group("about").Rows.OfType<PlainRowViewModel>().First(row => row.Kind == RowKind.Page));
        await UntilAsync(() => RowsDiffer(pages: 2), "The licenses");
        var list = ListOf(Page()!.View!)!;
        var rows = Group("licenses").Rows;
        Tap(rows[0]);
        await UntilAsync(() => LicenseDiffers(rows[0].Name), "The text of a license");
        await NativePageShow.UntilAsync(
            () => Navigation().GetTransitionCoordinator() is null, "The end of the text's way in");
        Navigation().PopViewController(true);
        list.Delegate!.ItemSelected(list, NSIndexPath.FromRowSection(1, 0));
        await UntilAsync(() => LicenseDiffers(rows[1].Name), "The text of the next license");
        Navigation().PopViewController(true);
        await UntilAsync(() => RowsDiffer(pages: 2), "The licenses after the texts");
        Navigation().PopViewController(true);
        await UntilAsync(() => RowsDiffer(pages: 1), "The settings after the licenses");
    }

    private string? LicenseDiffers(string name) =>
        PagesDiffer(3) ?? (frame.SelectedPages.Top is LicenseTextViewModel { Paragraphs: [var first, ..] }
            && Page() is LicenseTextController { View: { } view } page
            && page.NavigationItem.Title == name
            && Find<UITextView>(view).Text!.Contains(first, StringComparison.Ordinal)
                ? null
                : $"the text of \"{name}\" does not show");

    private async Task AskToSignOutAsync()
    {
        Tap(Group("account").Rows[^1]);
        await AnswerAsync(Rows(), yes: false);
        await UntilAsync(() => RowsDiffer(pages: 1), "The settings after no sign-out");
    }

    // The taps before the seventh say how many are left, for three seconds. The seventh asks. A no leaves everything as
    // it is, and the row that a yes brings is on the screen.
    private async Task TurnTheDeveloperModeOnAsync()
    {
        var count = Rows().Groups.Count;
        var version = (PlainRowViewModel)Group("about").Rows[0];
        TapOnTheVersion(TapsOnTheVersion - 1);
        await UntilAsync(() => RowsDiffer(pages: 1), "The number of taps that are left");
        await UntilAsync(
            () => version.Detail.Length == 0 ? RowsDiffer(pages: 1) : "the number is still there",
            "The version without the number");
        foreach (var yes in (bool[])[false, true])
        {
            TapOnTheVersion(TapsOnTheVersion);
            await AnswerAsync(Rows(), yes);
            await UntilAsync(
                () => Rows().Groups.Count != (yes ? count + 1 : count) ? $"there are {Rows().Groups.Count} groups"
                    : yes && !IsOnTheScreen(Rows().Groups.Count - 1) ? "the new row is not on the screen"
                    : null,
                $"The settings after the {(yes ? "yes" : "no")}");
        }

        await UntilAsync(() => RowsDiffer(pages: 1), "The settings with the developer mode");
    }

    // Without a wait between two taps, because a slow Mac would take longer than the three seconds.
    private void TapOnTheVersion(int times)
    {
        for (var tap = 0; tap < times; tap++)
        {
            Tap(Group("about").Rows[0]);
        }
    }

    // While the mode is on, the page of a title says more.
    private async Task LookAtATitleAsync()
    {
        TapTab(FrameTabKind.Library);
        await UntilAsync(
            () => TabDiffers(FrameTabKind.Library, strip: true) ?? ShelfDiffers(), "The shelf before the title");
        TapRow(0, 0);
        await UntilAsync(
            () => TitleDiffers() ?? (TitlePage().Facts.Count > 0 ? null : "the page says nothing more"),
            "The page of a title in the developer mode");
        Navigation().PopViewController(true);
        await UntilAsync(() => PagesDiffer(1) ?? ShelfDiffers(), "The shelf in the developer mode");
        TapTab(FrameTabKind.Settings);
        await UntilAsync(() => RowsDiffer(pages: 1), "The settings after the title");
    }

    // The pages behind its rows are drawn, and its switch turns it off after a question.
    private async Task TurnTheDeveloperModeOffAsync()
    {
        var count = Rows().Groups.Count;
        Tap(Rows().Groups[^1].Rows[0]);
        await UntilAsync(() => RowsDiffer(pages: 2), "The developer mode");
        foreach (var row in Group("state").Rows)
        {
            Tap(row);
            await UntilAsync(
                () => PagesDiffer(3) ?? DrawnPageDiffers(frame.SelectedPages.Top), $"The page of \"{row.Name}\"");
            Navigation().PopViewController(true);
            await UntilAsync(() => RowsDiffer(pages: 2), $"The developer mode after \"{row.Name}\"");
        }

        var mode = (SwitchRowViewModel)Group("mode").Rows[0];
        foreach (var yes in (bool[])[false, true])
        {
            var control = Find<UISwitch>(CellOf(mode));
            control.SetState(false, false);
            control.SendActionForControlEvents(UIControlEvent.ValueChanged);
            await AnswerAsync(Rows(), yes);
            await UntilAsync(
                () => yes ? RowsDiffer(pages: 1) : control.On ? RowsDiffer(pages: 2) : "the switch is off",
                $"The mode after the {(yes ? "yes" : "no")}");
        }

        await UntilAsync(
            () => Rows().Groups.Count == count - 1 ? RowsDiffer(pages: 1) : "the row is still there",
            "The settings without the developer mode");
    }

    private RowsPageViewModel Rows() =>
        frame.SelectedPages.Top as RowsPageViewModel ?? throw new InvalidOperationException("No page with rows shows.");

    private RowGroup Group(string key) =>
        Rows().Groups.FirstOrDefault(group => group.Key == key)
        ?? throw new InvalidOperationException($"There is no group \"{key}\".");

    private NSIndexPath PathOf(RowViewModel row)
    {
        var groups = Rows().Groups;
        var section = groups.ToList().FindIndex(group => group.Rows.Contains(row));
        return NSIndexPath.FromRowSection(groups[section].Rows.ToList().IndexOf(row), section);
    }

    private UICollectionViewCell CellOf(RowViewModel row)
    {
        var path = PathOf(row);
        return ScrollTheListTo(path.Section, path.Row).CellForItem(path)
            ?? throw new InvalidOperationException($"\"{row.Name}\" has no cell.");
    }

    private void Tap(RowViewModel row)
    {
        var path = PathOf(row);
        var list = ScrollTheListTo(path.Section, path.Row);
        if (!list.Delegate!.ShouldHighlightItem(list, path))
        {
            throw new InvalidOperationException($"\"{row.Name}\" cannot be tapped.");
        }

        list.Delegate.ItemSelected(list, path);
    }

    private bool IsOnTheScreen(int section)
    {
        var list = ListOf(Page()!.View!)!;
        return list.IndexPathsForVisibleItems.Any(path => path.Section == section
            && list.CellForItem(path) is { } cell && list.Bounds.Contains(cell.Frame));
    }

    private static T Find<T>(UIView view)
        where T : UIView =>
        Search<T>(view) ?? throw new InvalidOperationException($"There is no {typeof(T).Name}.");

    private static T? Search<T>(UIView view)
        where T : UIView =>
        view as T ?? view.Subviews.Select(Search<T>).FirstOrDefault(found => found is not null);

    private string? RowsDiffer(int pages)
    {
        if (PagesDiffer(pages) is { } difference)
        {
            return difference;
        }

        if (Page() is not RowsPageController { View: { } view })
        {
            return "another page shows";
        }

        var groups = Rows().Groups;
        return PlacesDiffer(view, [.. groups.Select(group => group.Rows.Select(row => row.Name).ToList())])
            ?? TextsDiffer(view, groups.SelectMany(TextsOf))
            ?? ButtonsDiffer(view);
    }

    // The menus of the rows come once the page has read what is saved.
    private string? MenusDiffer() =>
        Rows().Groups.SelectMany(group => group.Rows).OfType<SettingRowViewModel>().Any(row => row.Menu.Count == 0)
            ? "a row has no menu yet"
            : null;

    private static IEnumerable<string> TextsOf(RowGroup group) =>
        [group.Header, group.Footer, .. group.Rows.SelectMany(TextsOf)];

    private static string[] TextsOf(RowViewModel row) => row switch
    {
        PlainRowViewModel plain => [plain.Name, plain.Value, plain.Detail],
        SettingRowViewModel setting => [setting.Name, setting.Value, setting.MarkText],
        StepperRowViewModel stepper => [stepper.Name, stepper.Value],
        _ => [row.Name],
    };

    // Each cell on the screen says the name of the row that belongs at its place.
    private static string? PlacesDiffer(UIView view, IReadOnlyList<List<string>> names)
    {
        var list = ListOf(view)!;
        if (list.NumberOfSections() != names.Count)
        {
            return $"{list.NumberOfSections()} groups show and not {names.Count}";
        }

        for (var section = 0; section < names.Count; section++)
        {
            if (list.NumberOfItemsInSection(section) != names[section].Count)
            {
                return $"group {section} has another number of rows than {names[section].Count}";
            }
        }

        return list.IndexPathsForVisibleItems
            .Where(path => list.CellForItem(path) is { } cell
                && !LabelsIn(cell).Any(label => label.Text == names[(int)path.Section][(int)path.Row]))
            .Select(path => $"the cell of \"{names[(int)path.Section][(int)path.Row]}\" says something else")
            .FirstOrDefault();
    }
}
