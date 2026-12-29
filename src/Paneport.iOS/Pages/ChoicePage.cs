// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CoreGraphics;
using Paneport.Core.Controls;
using Paneport.Core.Input;
using Paneport.Core.Texts;
using Paneport.Core.ViewModels;
using UIKit;

namespace Paneport.IOS.Pages;

// What a control can send: the keys on the app's own keyboard, the parts of a gamepad, the mouse and what the app does
// itself (control-presets.md section 15). It changes what the chosen control sends, and it adds a control for a key.
internal class ChoicePage : ControlsPageView
{
    private const int WidthOfTheBoard = 644;
    private const int HeightOfAKey = 37;
    private const int BesideThePage = 32;
    private const int InALine = 6;
    private const int InAShortLine = 4;
    private const int HeightOfOne = 60;

    private readonly ControlChoiceViewModel _choice;
    private readonly BoardView _board;
    private readonly UIStackView _choices = new()
    {
        Axis = UILayoutConstraintAxis.Vertical,
        Spacing = 8,
    };

    private ChoiceView? _groups;
    private IReadOnlyList<string>? _names;
    private IReadOnlyList<ControlChoice>? _shown;
    private (long Finger, BoardKey Key)? _pressed;

    public ChoicePage(ControlsEditorViewModel model)
        : base(model)
    {
        _choice = model.Choice;
        Spacing = 10;
        _board = new BoardView(
            (finger, key) =>
            {
                Press(finger, key);
                _board!.Light();
            },
            (finger, isCancelled) =>
            {
                Lift(finger, isCancelled);
                _board!.Light();
            },
            StateOf);
        AddArrangedSubview(_choices);
    }

    public override double Width => _choice.HasGroups ? WidthOfTheBoard + BesideThePage : 480;

    // What the walk works, because it cannot touch.
    public BoardView Board => _board;

    public ChoiceView? Groups => _groups;

    public override void Draw()
    {
        ShowTheGroups();
        var keys = _choice.Keys;
        if (keys.Count > 0)
        {
            _board.Show(keys, WidthOfTheBoard / KeyboardLayout.Columns, HeightOfAKey);
            _board.Light();
            if (_board.Superview is null)
            {
                InsertArrangedSubview(_board, (nuint)(ArrangedSubviews.Length - 1));
            }
        }
        else
        {
            // Hidden it would still ask for its own width, which other choices do not have.
            _board.RemoveFromSuperview();
        }

        _choices.Hidden = _choice.Choices.Count == 0;
        if (ReferenceEquals(_choice.Choices, _shown))
        {
            return;
        }

        _shown = _choice.Choices;
        foreach (var line in _choices.ArrangedSubviews)
        {
            line.RemoveFromSuperview();
        }

        foreach (var line in _shown.Chunk(_choice.HasGroups ? InALine : InAShortLine))
        {
            // A line that is not full has room at its end, so that every button is as wide as the others.
            var missing = (_choice.HasGroups ? InALine : InAShortLine) - line.Length;
            _choices.AddArrangedSubview(new UIStackView(
                [.. line.Select(ButtonFor), .. Enumerable.Range(0, missing).Select(_ => new UIView())])
            {
                Distribution = UIStackViewDistribution.FillEqually,
                Spacing = 8,
            });
        }
    }

    // The groups are other ones for adding and for changing, and a stick has none.
    private void ShowTheGroups()
    {
        if (!ReferenceEquals(_choice.Group.Choices, _names))
        {
            _groups?.RemoveFromSuperview();
            _names = _choice.Group.Choices;
            _groups = new ChoiceView(_names, _choice.Group.Choose);
            InsertArrangedSubview(_groups, 0);
        }

        _groups!.Hidden = !_choice.HasGroups;
        if (_choice.HasGroups)
        {
            _groups.Show(_choice.Group.Chosen);
        }
    }

    // A key is chosen as the finger lifts, as every button is.
    protected virtual void Press(long finger, BoardKey key) => _pressed ??= (finger, key);

    protected virtual void Lift(long finger, bool isCancelled)
    {
        if (_pressed is not { } pressed || pressed.Finger != finger)
        {
            return;
        }

        _pressed = null;
        if (!isCancelled)
        {
            _choice.Choose(pressed.Key);
        }
    }

    protected virtual BoardKeyState StateOf(BoardKey key) =>
        key.Usages[0] == _choice.ChosenUsage ? BoardKeyState.Locked
        : key == _pressed?.Key ? BoardKeyState.Down
        : BoardKeyState.Up;

    // Each as it will look on the screen, with a ring around the one that is chosen.
    private UIView ButtonFor(ControlChoice choice)
    {
        var configuration = GameMenuRow.PaleButton();
        configuration.CornerStyle = UIButtonConfigurationCornerStyle.Large;
        var control = new PresetControl(choice.Face, ControlAnchor.BottomMiddle, 0, 0, choice.Action)
        {
            Label = choice.Action.Kind == ControlActionKind.Macro ? choice.Word
                : Model.Page == ControlsPage.Add && choice.Action == ControlAction.None ? ControlPresetTexts.Empty
                : null,
        };
        configuration.Image = ControlPictures.Small(control, Model.Controls.Preset, 72, 48);
        configuration.ContentInsets = new NSDirectionalEdgeInsets(6, 4, 6, 4);
        if (choice.IsChosen)
        {
            var ground = configuration.Background;
            ground.StrokeColor = UIColor.White;
            ground.StrokeWidth = 2;
            configuration.Background = ground;
        }

        var button = UIButton.GetButton(
            configuration, UIAction.Create(string.Empty, null, null, _ => choice.Command.Run()));
        button.AccessibilityLabel = choice.Name;
        button.AccessibilityTraits = choice.IsChosen
            ? UIAccessibilityTrait.Button | UIAccessibilityTrait.Selected
            : UIAccessibilityTrait.Button;
        button.HeightAnchor.ConstraintEqualTo(HeightOfOne).Active = true;
        return button;
    }
}
