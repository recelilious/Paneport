// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.ViewModels;
using Paneport.Core.ViewModels.Shelf;
using UIKit;

namespace Paneport.IOS.Pages;

// How a finger on the picture is the mouse (control-presets.md section 14): on the left how it moves and how it clicks,
// on the right what fits these two. No control has to be seen beside it.
internal sealed class MousePage : ControlsPageView
{
    // The four ways to click in English fit into the left side.
    private const int WidthOfTheLeft = 356;
    private const int BetweenTheSides = 24;

    private readonly GameMenuRow _noMouse;
    private readonly Way _movement;
    private readonly Way _clicks;
    private readonly SliderLine _speed;
    private readonly (GameMenuRow View, Func<bool> Has)[] _switches;
    private readonly UIView _sides;

    public MousePage(ControlsEditorViewModel model)
        : base(model)
    {
        _noMouse = Row(model.NoMouse);
        (_movement, _clicks) = (new Way(model.Movement), new Way(model.Clicks));
        _speed = new SliderLine(model.MouseSpeed);
        _switches =
        [
            (new GameMenuRow(model.LongPressRight), () => model.HasLongPressRight),
            (new GameMenuRow(model.FastGoesFurther), () => model.HasFastGoesFurther),
            (new GameMenuRow(model.PointerAbove), () => model.HasPointerAbove),
            (new GameMenuRow(model.WheelFollows), () => model.HasWheelFollows),
        ];
        var left = new UIStackView([_movement, _clicks])
        {
            Axis = UILayoutConstraintAxis.Vertical,
            Spacing = 12,
        };
        var right = new UIStackView([_speed, .. _switches.Select(one => one.View)])
        {
            Axis = UILayoutConstraintAxis.Vertical,
        };
        _sides = new UIStackView([left, right])
        {
            Alignment = UIStackViewAlignment.Top,
            Spacing = BetweenTheSides,
        };
        left.WidthAnchor.ConstraintEqualTo(WidthOfTheLeft).Yielding().Active = true;
        AddArrangedSubview(_sides);
    }

    // The switch alone needs no more than a page beside the controls.
    public override double Width => Model.HasMouse ? 700 : base.Width;

    // What the walk works, because it cannot touch.
    public ChoiceView Movement => _movement.Segments;

    public ChoiceView Clicks => _clicks.Segments;

    public UISlider Speed => _speed.Slider;

    public override void Draw()
    {
        _noMouse.Hidden = !Model.HasNoMouse;
        _sides.Hidden = !Model.HasMouse;
        _movement.Draw(Model.MovementDetail);
        _clicks.Hidden = !Model.HasClicks;
        _clicks.Draw(Model.ClicksDetail);
        _speed.Hidden = !Model.HasMouseSpeed;
        _speed.Draw();
        foreach (var (view, has) in _switches)
        {
            view.Hidden = !has();
        }
    }

    public override void Leave()
    {
        _noMouse.Leave();
        foreach (var (view, _) in _switches)
        {
            view.Leave();
        }
    }

    // A choice on iOS's segments with a line that says what it means. What can be chosen depends on the choice above it
    // and on the controls of the preset.
    private sealed class Way : UIStackView
    {
        private readonly ChoiceRowViewModel _row;
        private readonly UILabel _detail = GameMenuRow.SmallText();
        private IReadOnlyList<string>? _choices;

        public Way(ChoiceRowViewModel row)
        {
            _row = row;
            Axis = UILayoutConstraintAxis.Vertical;
            Spacing = 6;
            Segments = SegmentsNow();
            AddArrangedSubview(Segments);
            AddArrangedSubview(_detail);
        }

        public ChoiceView Segments { get; private set; }

        public void Draw(string detail)
        {
            if (!ReferenceEquals(_row.Choices, _choices))
            {
                Segments.RemoveFromSuperview();
                Segments = SegmentsNow();
                InsertArrangedSubview(Segments, 0);
            }

            Segments.Show(_row.Chosen);
            _detail.Text = detail;
        }

        private ChoiceView SegmentsNow() => new(_choices = _row.Choices, _row.Choose);
    }
}
