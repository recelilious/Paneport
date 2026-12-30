// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Controls;
using Paneport.Core.ViewModels;
using Paneport.Core.ViewModels.Shelf;
using UIKit;

namespace Paneport.IOS.Pages;

// One macro (control-presets.md section 17): on the left its steps in their order, with what changes the chosen one
// right below it, and on the right what adds to it, its name and how it runs. The steps scroll by themselves, so that
// the right side stays in sight beside a long macro.
internal sealed class MacroPage : ControlsPageView
{
    private const int WidthOfTheLeft = 316;
    private const int BetweenTheSides = 24;
    private const int BetweenTheLines = 6;

    private readonly MacroEditorViewModel _macro;
    private readonly GameMenuRow _name;
    private readonly UIScrollView _list = new() { DelaysContentTouches = false };
    private readonly UIStackView _steps = new()
    {
        Axis = UILayoutConstraintAxis.Vertical,
        Spacing = BetweenTheLines,
        TranslatesAutoresizingMaskIntoConstraints = false,
    };

    private readonly UILabel _length = GameMenuRow.SmallText();
    private readonly ChoiceView _play;
    private readonly UILabel _playDetail = GameMenuRow.SmallText();
    private readonly ChoiceView _kind;
    private readonly SliderLine _wait;
    private readonly (ShelfMenuItem Item, UIButton Button)[] _buttons;
    private readonly List<UIButton> _lines = [];
    private IReadOnlyList<MacroStepRow> _shown = [];

    public MacroPage(ControlsEditorViewModel model)
        : base(model)
    {
        _macro = model.Macro;
        _name = new GameMenuRow(_macro.Name, 44);
        _play = new ChoiceView(_macro.Play.Choices, _macro.Play.Choose);
        _kind = new ChoiceView(_macro.Kind.Choices, _macro.Kind.Choose);
        _wait = new SliderLine(_macro.Wait, byShare: true);
        ShelfMenuItem[] adding = [_macro.Record, _macro.AddKeys, _macro.AddWait];
        _buttons = [.. adding.Append(_macro.Remove).Select(item => (item, ButtonFor(item)))];
        var limits = GameMenuRow.SmallText();
        limits.Text = $"{MacroEditorViewModel.Limits}\n{MacroEditorViewModel.Warning}";

        _list.AddSubview(_steps);
        var (content, frame) = (_list.ContentLayoutGuide, _list.FrameLayoutGuide);
        var left = Column([_list, _length]);
        var right = Column(
        [
            new UIStackView([.. _buttons.Take(adding.Length).Select(one => one.Button)])
            {
                Distribution = UIStackViewDistribution.FillProportionally,
                Spacing = 8,
            },
            _name, _play, _playDetail, limits, _buttons[^1].Button,
        ]);
        AddArrangedSubview(new UIStackView([left, right]) { Spacing = BetweenTheSides });
        NSLayoutConstraint.ActivateConstraints(
        [
            left.WidthAnchor.ConstraintEqualTo(WidthOfTheLeft).Yielding(),
            _steps.TopAnchor.ConstraintEqualTo(content.TopAnchor),
            _steps.BottomAnchor.ConstraintEqualTo(content.BottomAnchor),
            _steps.LeadingAnchor.ConstraintEqualTo(content.LeadingAnchor),
            _steps.TrailingAnchor.ConstraintEqualTo(content.TrailingAnchor),
            _steps.WidthAnchor.ConstraintEqualTo(frame.WidthAnchor),
        ]);
    }

    public override double Width => 700;

    // What the walk works, because it cannot touch.
    public ChoiceView Play => _play;

    public ChoiceView Kind => _kind;

    public SliderLine Wait => _wait;

    public override void Draw()
    {
        // Before the steps, which scroll to the one of the two that shows.
        _kind.Hidden = !_macro.HasKind;
        _kind.Show(_macro.Kind.Chosen);
        _wait.Hidden = !_macro.HasWait;
        _wait.Draw();
        ShowTheSteps();

        // The sentence that stands for no steps has the place of the list.
        _list.Hidden = _shown.Count == 0;
        _length.Text = _macro.Length;
        _play.Show(_macro.Play.Chosen);
        _playDetail.Text = _macro.PlayDetail;
        foreach (var (item, button) in _buttons)
        {
            button.Enabled = item.Command.CanExecute(null);
        }
    }

    public override void Leave() => _name.Leave();

    private void ShowTheSteps()
    {
        var (before, steps) = (_shown, _macro.Steps);
        if (ReferenceEquals(before, steps))
        {
            return;
        }

        // While a finger moves the slider only a word changes, and a slider that is taken away would lose the finger.
        _shown = steps;
        if (looks(before).SequenceEqual(looks(steps)))
        {
            for (var at = 0; at < steps.Count; at++)
            {
                Name(_lines[at], steps[at]);
            }

            return;
        }

        foreach (var line in _steps.ArrangedSubviews)
        {
            line.RemoveFromSuperview();
        }

        _lines.Clear();
        UIView? chosen = null;
        for (var at = 0; at < steps.Count; at++)
        {
            _steps.AddArrangedSubview(LineFor(at));
            if (steps[at].IsChosen)
            {
                _steps.AddArrangedSubview(_kind);
                _steps.AddArrangedSubview(_wait);
                chosen = _macro.HasWait ? _wait : _kind;
            }
        }

        // A step that was added is seen, wherever it went.
        if (chosen is not null || steps.Count > before.Count)
        {
            LayoutIfNeeded();
            var seen = chosen ?? _steps.ArrangedSubviews[^1];
            _list.ScrollRectToVisible(_list.ConvertRectFromView(seen.Bounds, seen), Window is not null);
        }

        static IEnumerable<(MacroStepKind Kind, bool IsChosen)> looks(IEnumerable<MacroStepRow> rows) =>
            rows.Select(row => (row.Kind, row.IsChosen));
    }

    // The buttons must not hold this view. The commands of a place in the list stay the same with a new list.
    private UIStackView LineFor(int at)
    {
        var step = _shown[at];
        var configuration = GameMenuRow.PaleButton();
        configuration.CornerStyle = UIButtonConfigurationCornerStyle.Large;
        configuration.Image = UIImage.GetSystemImage(SignOf(step.Kind));
        configuration.PreferredSymbolConfigurationForImage =
            UIImageSymbolConfiguration.Create(UIFontTextStyle.Footnote);
        configuration.ImagePadding = 10;
        configuration.ContentInsets = new NSDirectionalEdgeInsets(8, 12, 8, 12);
        if (step.IsChosen)
        {
            var ground = configuration.Background;
            ground.StrokeColor = UIColor.White;
            ground.StrokeWidth = 2;
            configuration.Background = ground;
        }

        var choose = UIButton.GetButton(
            configuration, UIAction.Create(string.Empty, null, null, _ => step.Choose.Run()));
        choose.HorizontalAlignment = UIControlContentHorizontalAlignment.Leading;
        choose.AccessibilityTraits = step.IsChosen
            ? UIAccessibilityTrait.Button | UIAccessibilityTrait.Selected
            : UIAccessibilityTrait.Button;
        choose.SetContentHuggingPriority(1, UILayoutConstraintAxis.Horizontal);
        Name(choose, step);
        _lines.Add(choose);
        var remove = ControlsPanel.Sign(new ShelfMenuItem(step.RemoveText, step.Remove), "xmark");
        return new UIStackView([choose, remove]) { Spacing = 4 };
    }

    private static void Name(UIButton button, MacroStepRow step)
    {
        var configuration = button.Configuration!;
        if (configuration.Title != step.Text)
        {
            configuration.Title = step.Text;
            button.Configuration = configuration;
        }
    }

    private static string SignOf(MacroStepKind kind) => kind switch
    {
        MacroStepKind.Down => "arrow.down.to.line",
        MacroStepKind.Up => "arrow.up.to.line",
        MacroStepKind.Wait => "clock",
        _ => "hand.tap",
    };

    private static UIButton ButtonFor(ShelfMenuItem item)
    {
        var configuration = GameMenuRow.PaleButton();
        if (item.IsDestructive)
        {
            configuration.BaseForegroundColor = GameMenuRow.Red;
        }

        // They share the width of their column. One that kept its own would hold the whole column to it.
        var button = ControlsPanel.Words(item, configuration);
        button.SetContentHuggingPriority(1, UILayoutConstraintAxis.Horizontal);
        return button;
    }

    private static UIStackView Column(UIView[] views) =>
        new(views) { Axis = UILayoutConstraintAxis.Vertical, Spacing = 8 };
}
