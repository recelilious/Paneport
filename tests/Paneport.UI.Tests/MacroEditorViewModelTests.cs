// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Avalonia.Headless.XUnit;
using Paneport.Core.Compat;
using Paneport.Core.Controls;
using Paneport.Core.Input;
using Paneport.Core.ViewModels;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.UI.Tests;

// The pages of a macro, over the shipped preset of keys, whose first macro taps Q, waits and taps Q.
// The view models work on one thread, as in the app, and so these tests run on that of the headless app.
public sealed class MacroEditorViewModelTests
{
    private const int Q = 0x14;
    private const int W = 0x1a;

    private static readonly ControlAction s_q = ControlAction.Key(Q);
    private static readonly ControlAction s_w = ControlAction.Key(W);

    [AvaloniaFact]
    public async Task TheMacroOfAControlHasItsPage()
    {
        using var panel = await Panel.OpenAsync();
        var editor = panel.Editor;
        panel.ChooseTheMacro();
        Assert.True(editor.HasMacro);

        editor.EditMacro.Command.Execute(null);

        var macro = editor.Macro;
        Assert.Equal((ControlsPage.Macro, "Swap", "Swap"), (editor.Page, editor.Title, macro.Name.ButtonText));
        Assert.Equal(["Q", "Wait 60 ms", "Q"], macro.Steps.Select(step => step.Text));
        Assert.Equal("3 steps · 0.2 s", macro.Length);
        Assert.Equal("Delete step 3", macro.Steps[2].RemoveText);
        editor.Back.Command.Execute(null);
        Assert.Equal(ControlsPage.One, editor.Page);
    }

    [AvaloniaFact]
    public async Task ARecordingTakesTheTapsTheOverlapsTheLongKeysAndThePauses()
    {
        using var panel = await Panel.OpenAsync();
        var macro = panel.OpenTheMacro();
        macro.Record.Command.Execute(null);
        Assert.Equal((ControlsPage.MacroKeys, true, string.Empty), (panel.Editor.Page, macro.IsRecording, macro.Recorded));

        panel.Press(1, Q, 100);
        panel.After(120);
        macro.Began(1, Key(Q));
        Assert.Equal(BoardKeyState.Down, macro.StateOf(Key(Q)));
        panel.After(40);
        panel.Press(2, W, 60);
        panel.After(40);
        macro.Ended(1);
        panel.After(500);
        panel.Press(1, W, 400);

        Assert.Equal(
            [
                MacroStep.Tap(s_q), MacroStep.Wait(170),
                MacroStep.Down(s_q), MacroStep.Wait(40), MacroStep.Tap(s_w), MacroStep.Wait(50), MacroStep.Up(s_q),
                MacroStep.Wait(500), MacroStep.Down(s_w), MacroStep.Wait(400), MacroStep.Up(s_w),
            ],
            panel.Steps);
        Assert.StartsWith("… → ", macro.Recorded, StringComparison.Ordinal);
        panel.Editor.Back.Command.Execute(null);
        Assert.Equal(ControlsPage.Macro, panel.Editor.Page);
        panel.Editor.Undo.Command.Execute(null);
        Assert.Equal(3, panel.Steps.Count);
    }

    [AvaloniaFact]
    public async Task KeysAreAddedAfterTheChosenStepWithoutPauses()
    {
        using var panel = await Panel.OpenAsync();
        var macro = panel.OpenTheMacro();
        macro.Steps[0].Choose.Execute(null);
        macro.AddKeys.Command.Execute(null);
        Assert.False(macro.IsRecording);

        panel.Press(1, W, 800);
        panel.After(900);
        panel.Editor.Choice.Group.Choose(3);
        panel.Editor.Choice.Choices[0].Command.Execute(null);
        panel.Editor.Back.Command.Execute(null);

        var left = ControlAction.Mouse(MousePart.Left);
        Assert.Equal(
            [MacroStep.Tap(s_q), MacroStep.Tap(s_w), MacroStep.Tap(left), MacroStep.Wait(60), MacroStep.Tap(s_q)],
            panel.Steps);
        Assert.Equal([false, false, true, false, false], macro.Steps.Select(step => step.IsChosen));
    }

    [AvaloniaFact]
    public async Task AKeyThatIsDownAsThePageClosesGoesUp()
    {
        using var panel = await Panel.OpenAsync();
        var macro = panel.OpenTheMacro();
        macro.Record.Command.Execute(null);
        macro.Began(1, Key(Q));
        panel.After(1000);

        panel.Editor.Back.Command.Execute(null);

        Assert.Equal([MacroStep.Down(s_q), MacroStep.Wait(1000), MacroStep.Up(s_q)], panel.Steps);
        Assert.Equal(BoardKeyState.Up, macro.StateOf(Key(Q)));
    }

    [AvaloniaFact]
    public async Task AFullMacroTakesNoMore()
    {
        using var panel = await Panel.OpenAsync();
        var macro = panel.OpenTheMacro();
        macro.Record.Command.Execute(null);

        for (var at = 0; at < 40; at++)
        {
            panel.Press(1, Q, 20);
        }

        Assert.Equal(32, panel.Steps.Count);
        Assert.EndsWith("The macro is full.", macro.Recorded, StringComparison.Ordinal);
        panel.Editor.Back.Command.Execute(null);
        Assert.False(macro.AddKeys.Command.CanExecute(null));
        Assert.False(macro.AddWait.Command.CanExecute(null));
    }

    [AvaloniaFact]
    public async Task AFullMacroKeepsNoKeyDown()
    {
        using var panel = await Panel.OpenAsync();
        var macro = panel.OpenTheMacro();
        macro.Record.Command.Execute(null);

        macro.Began(1, Key(Q));
        panel.After(4000);
        macro.Began(2, Key(W));
        panel.After(4000);
        panel.Press(3, 0x04, 20);
        panel.After(4000);
        macro.Ended(2);
        macro.Ended(1);

        var steps = panel.Steps;
        foreach (var action in new[] { s_q, s_w })
        {
            Assert.Equal(
                steps.Count(step => step == MacroStep.Down(action)), steps.Count(step => step == MacroStep.Up(action)));
        }

        Assert.EndsWith("The macro is full.", macro.Recorded, StringComparison.Ordinal);
        panel.AssertKept();
    }

    // A step of waiting takes at most five seconds.
    [AvaloniaFact]
    public async Task ALongHoldKeepsItsLength()
    {
        using var panel = await Panel.OpenAsync();
        var macro = panel.OpenTheMacro();
        macro.Record.Command.Execute(null);

        panel.Press(1, W, 8000);

        Assert.Equal(
            [MacroStep.Down(s_w), MacroStep.Wait(5000), MacroStep.Wait(3000), MacroStep.Up(s_w)], panel.Steps);
        Assert.DoesNotContain("full", macro.Recorded, StringComparison.Ordinal);
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WhatIsHeldForLongerThanAMacroGoesUpWithItsTime(bool withAnotherKey)
    {
        using var panel = await Panel.OpenAsync();
        var macro = panel.OpenTheMacro();
        macro.Record.Command.Execute(null);

        macro.Began(1, Key(W));
        if (withAnotherKey)
        {
            macro.Began(2, Key(Q));
        }

        panel.After(60_000);
        macro.Ended(1);
        macro.Ended(2);

        Assert.Equal(
            withAnotherKey
                ? [
                    MacroStep.Down(s_w), MacroStep.Down(s_q), MacroStep.Wait(5000), MacroStep.Wait(4700),
                    MacroStep.Up(s_w), MacroStep.Up(s_q),
                ]
                : [MacroStep.Down(s_w), MacroStep.Wait(5000), MacroStep.Wait(4850), MacroStep.Up(s_w)],
            panel.Steps);
        Assert.EndsWith("The macro is full.", macro.Recorded, StringComparison.Ordinal);
        panel.AssertKept();
    }

    [AvaloniaFact]
    public async Task AKeyAfterAPauseThatIsTooLongIsNotTaken()
    {
        using var panel = await Panel.OpenAsync();
        var macro = panel.OpenTheMacro();
        macro.Record.Command.Execute(null);

        panel.Press(1, Q, 100);
        panel.After(60_000);
        panel.Press(1, W, 100);

        Assert.Equal([MacroStep.Tap(s_q)], panel.Steps);
        Assert.EndsWith("The macro is full.", macro.Recorded, StringComparison.Ordinal);
    }

    // The old steps went as the first key came, and with them the only key of the preset, which wants the mouse then.
    [AvaloniaFact]
    public async Task TheStepsStayUntilARecordingHasOneOfItsOwn()
    {
        using var panel = await Panel.OpenAsync(ControlPresetKind.Gamepad);
        var macro = panel.OpenAMacro(MouseMovement.Off, MacroStep.Tap(s_q));
        macro.Record.Command.Execute(null);

        macro.Began(1, Key(W));

        Assert.Equal([MacroStep.Tap(s_q)], panel.Steps);
        Assert.Equal(string.Empty, macro.Recorded);
        macro.Ended(1);
        Assert.Equal([MacroStep.Tap(s_w)], panel.Steps);
        Assert.Equal(MouseMovement.Off, panel.Preset.Mouse.Movement);
    }

    [AvaloniaFact]
    public async Task ARecordingCanBeginWithAPartOfTheGamepadWhereTheMouseIsOff()
    {
        using var panel = await Panel.OpenAsync(ControlPresetKind.Gamepad);
        var macro = panel.OpenAMacro(MouseMovement.Off, MacroStep.Tap(s_q));
        macro.Record.Command.Execute(null);

        panel.Editor.Choice.Group.Choose(0);
        panel.Editor.Choice.Choices.First(one => one.Action == ControlAction.Pad(PadPart.A)).Command.Execute(null);
        panel.Press(1, W, 100);

        Assert.Equal([MacroStep.Tap(ControlAction.Pad(PadPart.A)), MacroStep.Tap(s_w)], panel.Steps);
        panel.AssertKept();
    }

    [AvaloniaFact]
    public async Task WhatIsAddedInTheMiddleShowsAsItIsPressed()
    {
        using var panel = await Panel.OpenAsync(ControlPresetKind.Gamepad);
        var macro = panel.OpenAMacro(
            MouseMovement.Direct,
            [.. Enumerable.Range(0x1e, 10).Select(usage => MacroStep.Tap(ControlAction.Key(usage)))]);
        macro.Steps[1].Choose.Execute(null);
        macro.AddKeys.Command.Execute(null);
        Assert.Equal("1 → 2 → …", macro.Recorded);

        panel.Press(1, W, 100);
        Assert.Equal("1 → 2 → W → …", macro.Recorded);
        for (var at = 0; at < 4; at++)
        {
            panel.Press(1, Q, 100);
        }

        Assert.Equal("… → 2 → W → Q → Q → Q → Q → …", macro.Recorded);
        Assert.Equal(MacroStep.Tap(s_w), panel.Steps[2]);
    }

    // The chooser and the slider have moved by themselves, so the view must hear of a change that was not taken too.
    [AvaloniaFact]
    public async Task AChangeThatAMacroHasNoTimeForSaysSo()
    {
        using var panel = await Panel.OpenAsync(ControlPresetKind.Gamepad);
        var macro = panel.OpenAMacro(
            MouseMovement.Direct,
            MacroStep.Down(s_q), MacroStep.Wait(5000), MacroStep.Wait(4850), MacroStep.Up(s_q));
        List<string?> told = [];
        macro.PropertyChanged += (_, e) => told.Add(e.PropertyName);
        macro.Steps[3].Choose.Execute(null);

        for (var tries = 0; tries < 2; tries++)
        {
            told.Clear();
            macro.Kind.Choose(0);
            Assert.Contains(nameof(macro.Kind), told);
        }

        Assert.Equal(2, macro.Kind.Chosen);
        Assert.EndsWith("s. The macro is full.", macro.Length, StringComparison.Ordinal);
        macro.Steps[2].Choose.Execute(null);
        Assert.DoesNotContain("full", macro.Length, StringComparison.Ordinal);
        told.Clear();
        macro.Wait.Change(500);
        Assert.Contains(nameof(macro.Wait), told);
        Assert.Equal(MacroStep.Wait(4850), panel.Steps[2]);
        macro.Wait.Change(400);
        Assert.Equal(MacroStep.Wait(4000), panel.Steps[2]);
        Assert.DoesNotContain("full", macro.Length, StringComparison.Ordinal);
    }

    [AvaloniaFact]
    public async Task TheChosenStepChangesItsKindAndItsTime()
    {
        using var panel = await Panel.OpenAsync();
        var macro = panel.OpenTheMacro();

        macro.Steps[0].Choose.Execute(null);
        Assert.Equal((true, false, 0), (macro.HasKind, macro.HasWait, macro.Kind.Chosen));
        macro.Kind.Choose(1);
        Assert.Equal("Hold Q", macro.Steps[0].Text);
        macro.Steps[1].Choose.Execute(null);
        Assert.Equal((false, true, 6), (macro.HasKind, macro.HasWait, macro.Wait.Number));
        macro.Wait.Change(7);
        macro.Wait.Change(8);
        Assert.Equal(MacroStep.Wait(80), panel.Steps[1]);
        macro.AddWait.Command.Execute(null);
        Assert.Equal(MacroStep.Wait(100), panel.Steps[2]);
        Assert.True(macro.Steps[2].IsChosen);
        macro.Steps[2].Remove.Execute(null);

        for (var undone = 0; undone < 4; undone++)
        {
            panel.Editor.Undo.Command.Execute(null);
        }

        Assert.Equal([MacroStep.Tap(s_q), MacroStep.Wait(60), MacroStep.Tap(s_q)], panel.Steps);
        Assert.False(panel.Editor.Undo.Command.CanExecute(null));
    }

    [AvaloniaFact]
    public async Task ANewMacroGetsAFreeNameAndItsPage()
    {
        using var panel = await Panel.OpenAsync();
        var editor = panel.Editor;
        var macro = panel.OpenTheMacro();
        macro.Name.Command.Execute(null);
        editor.WordQuestion!.Ok.Execute("Macro 1");
        Assert.Equal("Macro 1", panel.Preset.Macros[0].Name);
        editor.Back.Command.Execute(null);

        panel.OpenTheMacros(editor.Sends.Command);
        Assert.Equal(["Macro 1", "New macro"], editor.Choice.Choices.Select(choice => choice.Name));
        editor.Choice.Choices[^1].Command.Execute(null);

        Assert.Equal((ControlsPage.Macro, "Macro 2"), (editor.Page, editor.Title));
        Assert.Equal(ControlAction.Macro(1), panel.Preset.Controls[editor.Controls.Chosen].Action);
        Assert.Equal("Nothing yet. \"Record\" takes the keys as you press them.", macro.Length);
        editor.Undo.Command.Execute(null);
        Assert.Single(panel.Preset.Macros);
        Assert.Equal(ControlsPage.Macro, editor.Page);
    }

    [AvaloniaFact]
    public async Task ANewMacroCanComeWithANewButton()
    {
        using var panel = await Panel.OpenAsync();
        var editor = panel.Editor;
        var count = panel.Preset.Controls.Count;

        panel.OpenTheMacros(editor.Add.Command);
        editor.Choice.Choices[^1].Command.Execute(null);

        Assert.Equal((count + 1, 2), (panel.Preset.Controls.Count, panel.Preset.Macros.Count));
        Assert.Equal((ControlsPage.Macro, "Macro 1"), (editor.Page, editor.Title));
        editor.Undo.Command.Execute(null);
        Assert.Equal((count, 1), (panel.Preset.Controls.Count, panel.Preset.Macros.Count));
        Assert.Equal(ControlsPage.All, editor.Page);
    }

    [AvaloniaFact]
    public async Task ARemovedMacroLeavesTheOthersWithTheirControls()
    {
        using var panel = await Panel.OpenAsync();
        var editor = panel.Editor;
        panel.OpenTheMacros(editor.Add.Command);
        editor.Choice.Choices[^1].Command.Execute(null);
        var second = editor.Controls.Chosen;
        editor.Controls.Choose(-1);
        panel.OpenTheMacros(editor.Add.Command);
        editor.Choice.Choices[^1].Command.Execute(null);
        var third = editor.Controls.Chosen;

        editor.Controls.Choose(second);
        editor.EditMacro.Command.Execute(null);
        editor.Macro.Remove.Command.Execute(null);

        Assert.Equal((ControlsPage.One, false), (editor.Page, editor.HasMacro));
        Assert.Equal(["Swap", "Macro 2"], panel.Preset.Macros.Select(one => one.Name));
        Assert.Equal(ControlAction.None, panel.Preset.Controls[second].Action);
        Assert.Equal(ControlAction.Macro(1), panel.Preset.Controls[third].Action);
        panel.AssertKept();
    }

    [AvaloniaTheory]
    [InlineData(MouseMovement.Direct)]
    [InlineData(MouseMovement.Off)]
    public async Task WhateverIsDoneOnThePagesThePresetKeepsTheLimits(MouseMovement movement)
    {
        using var panel = await Panel.OpenAsync(
            movement == MouseMovement.Off ? ControlPresetKind.Gamepad : ControlPresetKind.KeyboardMouse);
        var editor = panel.Editor;
        var macro = editor.Macro;
        if (movement == MouseMovement.Off)
        {
            panel.OpenAMacro(movement, MacroStep.Tap(s_q));
        }

        var random = new Random(1);
        for (var step = 0; step < 3000; step++)
        {
            if (editor.Controls.Chosen < 0)
            {
                panel.ChooseTheMacro();
            }

            var number = random.Next(8);
            switch (random.Next(17))
            {
                case 0 or 1:
                    macro.Began(number % 3, Key(random.Next(2) == 0 ? Q : W));
                    break;
                case 2 or 3:
                    macro.Ended(number % 3);
                    break;
                case 4:
                    panel.After(random.Next(1, 3000));
                    break;
                case 5:
                    run(editor.EditMacro.Command);
                    break;
                case 6:
                    run(random.Next(2) == 0 ? macro.Record.Command : macro.AddKeys.Command);
                    break;
                case 7:
                    run(macro.AddWait.Command);
                    break;
                case 8 when macro.Steps.Count > 0:
                    run(macro.Steps[number % macro.Steps.Count].Choose);
                    break;
                case 9 when macro.Steps.Count > 0:
                    run(macro.Steps[number % macro.Steps.Count].Remove);
                    break;
                case 10:
                    macro.Kind.Choose(number % 3);
                    macro.Wait.Change(random.Next(1, 600));
                    break;
                case 11:
                    run(editor.Undo.Command);
                    break;
                case 12:
                    run(editor.Back.Command);
                    break;
                case 13:
                    run(editor.Sends.Command);
                    if (editor.Page == ControlsPage.Sends && editor.Choice.HasGroups)
                    {
                        editor.Choice.Group.Choose(editor.Choice.Group.Choices.Count - 1);
                        if (editor.Choice.Choices.Count > 0)
                        {
                            run(editor.Choice.Choices[number % editor.Choice.Choices.Count].Command);
                        }
                    }

                    break;
                case 15 when editor.Page == ControlsPage.MacroKeys:
                    editor.Choice.Group.Choose(0);
                    run(editor.Choice.Choices[number % editor.Choice.Choices.Count].Command);
                    break;
                case 14 when number == 0:
                    run(macro.Remove.Command);
                    break;
                default:
                    run(editor.Redo.Command);
                    break;
            }

            panel.AssertKept();
        }

        static void run(System.Windows.Input.ICommand command)
        {
            if (command.CanExecute(null))
            {
                command.Execute(null);
            }
        }
    }

    private static BoardKey Key(int usage) =>
        KeyboardLayout.KeysToChoose(KeyboardPage.Main).Single(key => key.Usages[0] == usage);

    private sealed class Panel(GameFixture game, GameOverlayViewModel overlay, FakeTimeProvider time) : IDisposable
    {
        public ControlsEditorViewModel Editor => overlay.Controls.Editor;

        public ControlPreset Preset => overlay.Controls.Preset;

        // The steps of the shipped macro.
        public IReadOnlyList<MacroStep> Steps => Preset.Macros[0].Steps;

        // The kind with keys has a shipped preset with a macro.
        public static async Task<Panel> OpenAsync(ControlPresetKind kind = ControlPresetKind.KeyboardMouse)
        {
            var token = TestContext.Current.CancellationToken;
            var game = new GameFixture();
            var id = await game.PlayableAsync();
            await game.Workspace.Device.UpdateAsync(
                id,
                entry => entry! with
                {
                    ControlPresets = new() { Kind = kind, KeyboardMouse = new() { Preset = "shooter" } },
                },
                token);
            var time = new FakeTimeProvider();
            var overlay = new GameOverlayViewModel(game.Controller, game.Monitor, game.Input, time: time);
            await game.Controller.LaunchAsync(id, token);
            overlay.Controls.Editor.Controls.Fit(874, 402, 62, 0, 62, 21);
            overlay.OpenMenuCommand.Execute(null);
            overlay.Menu.Adjust.Command.Execute(null);
            return new Panel(game, overlay, time);
        }

        public void ChooseTheMacro() => Editor.Controls.Choose(
            Preset.Controls.ToList().FindIndex(control => control.Action.Kind == ControlActionKind.Macro));

        public MacroEditorViewModel OpenTheMacro()
        {
            ChooseTheMacro();
            Editor.EditMacro.Command.Execute(null);
            return Editor.Macro;
        }

        // Makes the preset one with a part of a gamepad, whose keys are in one macro alone.
        public MacroEditorViewModel OpenAMacro(MouseMovement movement, params MacroStep[] steps)
        {
            Editor.Controls.Change("a macro alone", preset => preset with
            {
                Mouse = movement == MouseMovement.Off
                    ? preset.Mouse with { Movement = movement, Clicks = MouseClicks.ControlsOnly }
                    : preset.Mouse,
                Controls =
                [
                    new(ControlFace.A, ControlAnchor.BottomRight, 60, 60, ControlAction.Pad(PadPart.A)),
                    new(ControlFace.Blank, ControlAnchor.BottomMiddle, 0, 100, ControlAction.Macro(0)),
                ],
                Macros = [new("One", MacroPlay.Once, steps)],
            });
            Assert.Equal((movement, steps.Length), (Preset.Mouse.Movement, Steps.Count));
            return OpenTheMacro();
        }

        public void OpenTheMacros(System.Windows.Input.ICommand page)
        {
            page.Execute(null);
            Editor.Choice.Group.Choose(Editor.Choice.Group.Choices.ToList().IndexOf("Macros"));
        }

        public void After(int milliseconds) => time.Advance(TimeSpan.FromMilliseconds(milliseconds));

        // Presses a key of the board for so long, and lets a moment pass.
        public void Press(long finger, int usage, int milliseconds)
        {
            Editor.Macro.Began(finger, Key(usage));
            After(milliseconds);
            Editor.Macro.Ended(finger);
        }

        // The preset's code is read only where it keeps all limits.
        public void AssertKept() => Assert.Equal(
            ControlPresetCodeProblem.None, ControlPresetCode.Read(ControlPresetCode.Write(Preset)).Problem);

        public void Dispose()
        {
            overlay.Dispose();
            game.Dispose();
        }
    }
}
