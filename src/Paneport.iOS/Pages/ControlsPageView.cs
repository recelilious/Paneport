// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CoreGraphics;
using Foundation;
using Paneport.Core.Controls;
using Paneport.Core.Texts;
using Paneport.Core.ViewModels;
using Paneport.Core.ViewModels.Shelf;
using UIKit;

namespace Paneport.IOS.Pages;

// A page of the panel that adjusts the on-screen controls. The panel draws the one that shows with every change.
internal abstract class ControlsPageView : UIStackView
{
    // A little lower than in the menu, so that all of a button's page is in sight on a phone 402 points high.
    private const int HeightOfARow = 44;

    protected ControlsPageView(ControlsEditorViewModel model)
    {
        Model = model;
        Axis = UILayoutConstraintAxis.Vertical;
    }

    public virtual double Width => 344;

    protected ControlsEditorViewModel Model { get; }

    public abstract void Draw();

    public virtual void Leave()
    {
    }

    protected GameMenuRow Row(RowViewModel row)
    {
        var view = new GameMenuRow(row, HeightOfARow);
        AddArrangedSubview(view);
        return view;
    }

    protected SliderLine Slider(StepperRowViewModel row)
    {
        var view = new SliderLine(row);
        AddArrangedSubview(view);
        return view;
    }

    // The names of the sliders are as wide as the widest, so that the sliders begin at the same place. They have to
    // stand in one view already, or iOS throws.
    protected static void Align(params SliderLine[] sliders)
    {
        foreach (var slider in sliders[1..])
        {
            slider.Name.WidthAnchor.ConstraintEqualTo(sliders[0].Name.WidthAnchor).Active = true;
        }
    }
}

// The size and the opacity of all controls, and what changes the whole preset.
internal sealed class AllControlsPage : ControlsPageView
{
    private readonly SliderLine _size;
    private readonly SliderLine _opacity;
    private readonly GameMenuRow _picture;
    private readonly GameMenuRow _mouse;
    private readonly UIButton _add;
    private readonly UIButton _restore;
    private ControlPresetKind? _kind;

    public AllControlsPage(ControlsEditorViewModel model)
        : base(model)
    {
        (_size, _opacity) = (Slider(model.Size), Slider(model.Opacity));
        Align(_size, _opacity);
        _picture = Row(model.Picture);
        _mouse = Row(model.Mouse);
        _add = ControlsPanel.Words(model.Add, GameMenuRow.PaleButton());
        var restoring = GameMenuRow.PaleButton();
        restoring.Title = ControlsEditorViewModel.RestoreText;
        _restore = UIButton.GetButton(restoring, null);
        _restore.ShowsMenuAsPrimaryAction = true;
        _restore.HeightAnchor.ConstraintGreaterThanOrEqualTo(44).Active = true;
        var tools = new UIStackView([_add, ControlsPanel.Words(model.Mirror, GameMenuRow.PaleButton()), _restore])
        {
            Distribution = UIStackViewDistribution.FillProportionally,
            Spacing = 8,
        };
        SetCustomSpacing(6, _mouse);
        AddArrangedSubview(tools);
    }

    // Wide enough for the three buttons in English. No control has to be seen beside it.
    public override double Width => 380;

    public UISlider Size => _size.Slider;

    public UISlider Opacity => _opacity.Slider;

    public override void Draw()
    {
        _size.Draw();
        _opacity.Draw();
        _add.Enabled = Model.Add.Command.CanExecute(null);

        // The view may be there before the game's own preset is.
        if (Model.Controls.Preset.Kind != _kind)
        {
            _kind = Model.Controls.Preset.Kind;
            _restore.Menu = UIMenu.Create([.. Model.Restore.Select(MenuActions.For)]);
        }
    }

    public override void Leave()
    {
        _picture.Leave();
        _mouse.Leave();
    }
}

// What belongs to the chosen control alone.
internal sealed class OneControlPage : ControlsPageView
{
    private readonly SliderLine _size;
    private readonly SliderLine _opacity;
    private readonly UIView _follow;
    private readonly GameMenuRow _sends;
    private readonly UIView _macro;
    private readonly GameMenuRow _edge;
    private readonly GameMenuRow _press;
    private readonly GameMenuRow _middle;
    private readonly GameMenuRow _feel;
    private readonly GameMenuRow _word;

    public OneControlPage(ControlsEditorViewModel model)
        : base(model)
    {
        (_size, _opacity) = (Slider(model.OwnSize), Slider(model.OwnOpacity));
        Align(_size, _opacity);

        // It comes while the finger is on the slider above, which stays where it is.
        _follow = new UIStackView([Gap(), ControlsPanel.Words(model.FollowOpacity, GameMenuRow.PaleButton())]);
        AddArrangedSubview(_follow);
        _sends = Row(model.Sends);
        _macro = new UIStackView([Gap(), ControlsPanel.Words(model.EditMacro, GameMenuRow.PaleButton())]);
        AddArrangedSubview(_macro);
        (_edge, _press) = (Row(model.Edge), Row(model.Press));
        (_middle, _feel, _word) = (Row(model.Middle), Row(model.Feel), Row(model.Word));
    }

    public UISlider Size => _size.Slider;

    public UISlider Opacity => _opacity.Slider;

    public override void Draw()
    {
        _size.Draw();
        _opacity.Draw(isFaint: !Model.HasOwnOpacity);
        _follow.Hidden = !Model.HasOwnOpacity;
        _sends.Hidden = !Model.HasSends;
        _macro.Hidden = !Model.HasMacro;
        _edge.Hidden = !Model.HasEdge;
        _press.Hidden = !Model.HasPress;
        _middle.Hidden = _feel.Hidden = !Model.IsStick;
        _word.Hidden = !Model.HasWord;
    }

    public override void Leave()
    {
        foreach (var row in (GameMenuRow[])[_sends, _edge, _press, _middle, _feel, _word])
        {
            row.Leave();
        }
    }

    private static UIView Gap()
    {
        var gap = new UIView();
        gap.SetContentHuggingPriority(1, UILayoutConstraintAxis.Horizontal);
        return gap;
    }
}

// What belongs to the button of the menu, which is chosen like a control but cannot be copied or deleted.
internal sealed class MenuButtonPage : ControlsPageView
{
    private readonly SliderLine _size;
    private readonly SliderLine _opacity;
    private readonly UIButton _back;

    public MenuButtonPage(ControlsEditorViewModel model)
        : base(model)
    {
        (_size, _opacity) = (Slider(model.MenuButtonSize), Slider(model.MenuButtonOpacity));
        Align(_size, _opacity);
        SetCustomSpacing(6, _opacity);
        _back = ControlsPanel.Words(model.PutMenuButtonBack, GameMenuRow.PaleButton());
        AddArrangedSubview(_back);
        var words = GameMenuRow.SmallText();
        words.Text = ControlsEditorViewModel.MenuButtonText;
        words.TextAlignment = UITextAlignment.Center;
        SetCustomSpacing(6, _back);
        AddArrangedSubview(words);
        SetCustomSpacing(6, words);
    }

    // Above a smaller picture the button stands in the middle. On a phone 874 points wide a wider panel would lie over
    // the frame around it from either side.
    public override double Width => 326;

    public UISlider Size => _size.Slider;

    public UISlider Opacity => _opacity.Slider;

    public UIButton PutBack => _back;

    public override void Draw()
    {
        _size.Draw();
        _opacity.Draw();
        _back.Enabled = Model.PutMenuButtonBack.Command.CanExecute(null);
    }
}

// How the chosen stick answers: its curve, which part of its way counts, and a stick to try it.
internal sealed class StickPage : ControlsPageView
{
    private readonly StickFeelView _chart;
    private readonly TestStick _test;
    private readonly GameMenuRow[] _rows;
    private readonly SliderLine[] _own;
    private readonly UIView _doubleTap;
    private readonly UIView _trial;
    private readonly UILabel _hint = GameMenuRow.SmallText();

    public StickPage(ControlsEditorViewModel model)
        : base(model)
    {
        _chart = new StickFeelView(model);
        _test = new TestStick(_chart.ShowPush);
        _rows = [new GameMenuRow(model.Curve), new GameMenuRow(model.DeadZone), new GameMenuRow(model.DoubleTap)];
        _own = [new SliderLine(model.Inner), new SliderLine(model.Outer), new SliderLine(model.Start)];
        _doubleTap = _rows[2];
        var words = GameMenuRow.SmallText();
        words.Text = ControlsEditorViewModel.TestText;
        _trial = new UIStackView([_test, words]) { Alignment = UIStackViewAlignment.Center, Spacing = 14 };
        var across = GameMenuRow.SmallText();
        across.Text = ControlsEditorViewModel.PushText;
        across.TextAlignment = UITextAlignment.Center;
        var left = new UIStackView([_chart, across, _hint])
        {
            Axis = UILayoutConstraintAxis.Vertical,
            Spacing = 4,
        };
        var right = new UIStackView([_rows[0], _rows[1], .. _own, _doubleTap, _trial])
        {
            Axis = UILayoutConstraintAxis.Vertical,
        };
        Align(_own);
        right.SetCustomSpacing(6, _doubleTap);
        AddArrangedSubview(new UIStackView([left, right]) { Alignment = UIStackViewAlignment.Top, Spacing = 20 });
        _hint.Text = ControlsEditorViewModel.PointsText;
        _hint.TextAlignment = UITextAlignment.Center;
    }

    public override double Width => 676;

    public override void Draw()
    {
        _chart.Draw();
        _hint.Hidden = !Model.HasOwnCurve;
        foreach (var slider in _own)
        {
            slider.Hidden = !Model.HasOwnDeadZone;
            slider.Draw();
        }

        _doubleTap.Hidden = !Model.HasDoubleTap;

        // The three rows need its place.
        _trial.Hidden = Model.HasOwnDeadZone;
    }

    public override void Leave()
    {
        _test.Leave();
        foreach (var row in _rows)
        {
            row.Leave();
        }
    }
}

// The controls that can be added, each as it looks on the screen.
internal sealed class AddControlsPage : ControlsPageView
{
    private const int InALine = 5;
    private const int HeightOfOne = 64;

    private static readonly ControlPreset s_plain = new(string.Empty, ControlPresetKind.Gamepad);

    public AddControlsPage(ControlsEditorViewModel model)
        : base(model) => Spacing = 8;

    public override double Width => 500;

    // The faces are those of the kind of the preset, which stays while the panel is there.
    public override void Draw()
    {
        if (ArrangedSubviews.Length > 0)
        {
            return;
        }

        foreach (var line in Model.Faces.Chunk(InALine))
        {
            var room = Enumerable.Range(0, InALine - line.Length).Select(_ => new UIView());
            AddArrangedSubview(new UIStackView([.. line.Select(ButtonFor), .. room])
            {
                Distribution = UIStackViewDistribution.FillEqually,
                Spacing = 8,
            });
        }
    }

    private static UIView ButtonFor(ControlAddition addition)
    {
        var configuration = GameMenuRow.PaleButton();
        configuration.CornerStyle = UIButtonConfigurationCornerStyle.Large;
        var control = addition.Face != ControlFace.Blank ? addition.Control
            : addition.Control with { Label = ControlPresetTexts.Empty };
        configuration.Image = ControlPictures.Small(control, s_plain, 72, 52);
        configuration.ContentInsets = new NSDirectionalEdgeInsets(6, 4, 6, 4);
        var button = UIButton.GetButton(
            configuration, UIAction.Create(string.Empty, null, null, _ => addition.Command.Run()));
        button.AccessibilityLabel = addition.Name;
        button.HeightAnchor.ConstraintEqualTo(HeightOfOne).Active = true;
        return button;
    }
}

// Where the game's picture stands: over the whole screen, or smaller with the controls beside it, in a shape and a size
// of the player's choice.
internal sealed class PicturePage : ControlsPageView
{
    private const int SideOfAButton = 44;
    private const int SideOfADisc = 28;
    private const int HeightOfAShape = 52;

    // The names of the shapes stand so near to each other that they grow with the text size a little only: the longest
    // one, "Upright", would be cut at 13.
    private const int SizeOfAName = 11;
    private const int LargestName = 12;

    private readonly ChoiceView _way;
    private readonly UIStackView _shapes;
    private readonly (PictureShape Shape, UIButton Button)[] _choices;
    private readonly SliderLine _size;
    private readonly UIView _colors;
    private readonly (PictureBorder Border, UIButton Button)[] _borders;
    private readonly UIButton _back;
    private readonly UILabel _note = GameMenuRow.SmallText();
    private PictureBorder? _shown;
    private PictureShape? _shownShape;

    public PicturePage(ControlsEditorViewModel model)
        : base(model)
    {
        _way = new ChoiceView(model.PictureWay.Choices, model.PictureWay.Choose);
        AddArrangedSubview(_way);
        SetCustomSpacing(6, _way);
        _choices = [.. model.Shapes.Append(model.TitleShape).Select(choice => (choice.Shape, ButtonFor(choice)))];
        _shapes = new UIStackView([.. _choices.Select(one => one.Button)])
        {
            Distribution = UIStackViewDistribution.FillEqually,
        };
        AddArrangedSubview(_shapes);
        _size = Slider(model.PictureSize);
        _borders = [.. model.Borders.Select(choice => (choice.Border, ButtonFor(choice)))];
        var name = Styles.Text(UIFontTextStyle.Body, UIColor.White);
        name.Text = ControlsEditorViewModel.BorderText;
        name.SetContentHuggingPriority(1, UILayoutConstraintAxis.Horizontal);
        _colors = new UIStackView([name, .. _borders.Select(one => one.Button)])
        {
            Alignment = UIStackViewAlignment.Center,
        };
        AddArrangedSubview(_colors);
        _back = ControlsPanel.Words(model.PutPictureBack, GameMenuRow.PaleButton());
        AddArrangedSubview(_back);
        SetCustomSpacing(6, _colors);
        _note.TextAlignment = UITextAlignment.Center;
        AddArrangedSubview(_note);
        SetCustomSpacing(6, _back);
    }

    // Wide enough for a finger to find each of eight shapes too.
    public override double Width => Model.HasTitleShape ? 384 : base.Width;

    public UISlider Size => _size.Slider;

    public UIButton PutBack => _back;

    public UIButton ButtonOf(PictureShape shape) => _choices.Single(one => one.Shape == shape).Button;

    public override void Draw()
    {
        _way.Show(Model.PictureWay.Chosen);
        _shapes.Hidden = _size.Hidden = _colors.Hidden = _back.Hidden = !Model.IsPictureSmaller;
        _size.Draw();
        _back.Enabled = Model.PutPictureBack.Command.CanExecute(null);
        DrawTheShapes();
        _note.Text = Model.PictureNote;
        _note.Hidden = Model.PictureNote.Length == 0;
        if (Model.Border == _shown)
        {
            return;
        }

        _shown = Model.Border;
        foreach (var (border, button) in _borders)
        {
            var isChosen = border == _shown;
            var configuration = button.Configuration!;
            configuration.Image = Disc(BorderColors.Of(border), isChosen);
            button.Configuration = configuration;
            button.AccessibilityTraits = isChosen
                ? UIAccessibilityTrait.Button | UIAccessibilityTrait.Selected
                : UIAccessibilityTrait.Button;
        }
    }

    private void DrawTheShapes()
    {
        ButtonOf(PictureShape.OfTheTitle).Hidden = !Model.HasTitleShape;
        if (_shownShape == Model.Shape)
        {
            return;
        }

        _shownShape = Model.Shape;
        foreach (var (shape, button) in _choices)
        {
            var isChosen = shape == _shownShape;
            var configuration = button.Configuration!;
            configuration.BaseForegroundColor = isChosen ? UIColor.Black : UIColor.White;
            var ground = configuration.Background;
            ground.BackgroundColor = isChosen ? UIColor.White : UIColor.Clear;
            configuration.Background = ground;
            button.Configuration = configuration;
            button.AccessibilityTraits = isChosen
                ? UIAccessibilityTrait.Button | UIAccessibilityTrait.Selected
                : UIAccessibilityTrait.Button;
        }
    }

    // The shape as an outline above its name.
    private static UIButton ButtonFor(PictureShapeChoice choice)
    {
        var configuration = UIButtonConfiguration.PlainButtonConfiguration;
        configuration.Image = Outline(choice.Shape);
        configuration.ImagePlacement = NSDirectionalRectEdge.Top;
        configuration.ImagePadding = 3;
        configuration.ContentInsets = NSDirectionalEdgeInsets.Zero;
        configuration.CornerStyle = UIButtonConfigurationCornerStyle.Medium;
        var font = UIFontMetrics.DefaultMetrics.GetScaledFont(
            UIFont.SystemFontOfSize(SizeOfAName, UIFontWeight.Medium)!, LargestName);
        configuration.AttributedTitle = new NSAttributedString(choice.Name, new UIStringAttributes { Font = font });
        configuration.TitleLineBreakMode = UILineBreakMode.Clip;
        var button = UIButton.GetButton(
            configuration, UIAction.Create(string.Empty, null, null, _ => choice.Command.Run()));
        button.AccessibilityLabel = choice.Name;
        button.HeightAnchor.ConstraintEqualTo(HeightOfAShape).Active = true;
        return button;
    }

    private static UIImage Outline(PictureShape shape)
    {
        var (width, height, corner) = shape switch
        {
            PictureShape.Screen => (26, 12, 5),
            PictureShape.Ratio16x9 => (25, 14, 2),
            PictureShape.Ratio4x3 => (22, 16, 2),
            PictureShape.Square => (18, 18, 2),
            PictureShape.Ratio3x4 => (16, 21, 2),
            PictureShape.Ratio9x16 => (14, 24, 2),
            PictureShape.OfTheTitle => (24, 15, 2),
            _ => (12, 26, 5),
        };
        const int Width = 28, Height = 28;
        using var renderer = new UIGraphicsImageRenderer(new CGSize(Width, Height));
        return renderer.CreateImage(drawn =>
        {
            using var path = CGPath.FromRoundedRect(
                new CGRect((Width - width) / 2.0, (Height - height) / 2.0, width, height), corner, corner);
            drawn.CGContext.AddPath(path);
            drawn.CGContext.SetLineWidth(1.6f);
            UIColor.Black.SetStroke();
            drawn.CGContext.StrokePath();
        }).ImageWithRenderingMode(UIImageRenderingMode.AlwaysTemplate);
    }

    private static UIButton ButtonFor(PictureBorderChoice choice)
    {
        // iOS's own room beside the picture would be more than the button is wide.
        var configuration = UIButtonConfiguration.PlainButtonConfiguration;
        configuration.ContentInsets = NSDirectionalEdgeInsets.Zero;
        var button = UIButton.GetButton(
            configuration, UIAction.Create(string.Empty, null, null, _ => choice.Command.Run()));
        button.AccessibilityLabel = choice.Name;
        button.WidthAnchor.ConstraintEqualTo(SideOfAButton).Active = true;
        button.HeightAnchor.ConstraintEqualTo(SideOfAButton).Active = true;
        return button;
    }

    // A white ring around the chosen color, and a faint one around the others, which are dark on the dark glass.
    private static UIImage Disc(UIColor color, bool isChosen)
    {
        using var renderer = new UIGraphicsImageRenderer(new CGSize(SideOfADisc, SideOfADisc));
        return renderer.CreateImage(drawn =>
        {
            var place = new CGRect(0, 0, SideOfADisc, SideOfADisc).Inset(2, 2);
            color.SetFill();
            drawn.CGContext.FillEllipseInRect(place);
            UIColor.White.ColorWithAlpha(isChosen ? 1 : 0.35f).SetStroke();
            drawn.CGContext.SetLineWidth(isChosen ? 2.5f : 1);
            drawn.CGContext.StrokeEllipseInRect(place);
        }).ImageWithRenderingMode(UIImageRenderingMode.AlwaysOriginal);
    }
}
