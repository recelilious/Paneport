// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Paneport.Core.Compat;
using Paneport.Core.Controls;
using Paneport.Core.Input;
using Paneport.Core.ViewModels.Shelf;

namespace Paneport.Core.ViewModels;

/// <summary>What the panel that adjusts the on-screen controls shows.</summary>
/// <remarks><see cref="GameControlsViewModel"/> makes it and opens and closes it with the panel.</remarks>
public sealed partial class ControlsEditorViewModel : ObservableObject
{
    // The names of the curves and dead zones, in the order of their rows, whose last choice is "Custom".
    // Two monitors whose sides differ by less, as width by height, have the same shape. Whole pixels make that much.
    private const double SameShape = 0.02;

    private static readonly StickCurve[] s_curves =
        [StickCurve.Line, StickCurve.Soft, StickCurve.Fine, StickCurve.Fast];

    private static readonly StickDeadZone[] s_deadZones =
        [StickDeadZone.None, StickDeadZone.Small, StickDeadZone.Normal, StickDeadZone.Large];

    private static readonly PressMode[] s_presses = [PressMode.Hold, PressMode.Lock, PressMode.Repeat];

    private readonly GameControlsViewModel _owner;
    private readonly List<RelayCommand> _commands = [];
    private readonly List<(ControlFace Face, RelayCommand Command)> _additions = [];
    private readonly Dictionary<string, RelayCommand> _restores = [];
    private readonly Dictionary<ControlAction, RelayCommand> _edges = [];
    private bool _isOpen;

    // What was chosen when the pages were shown last, by the editor's own number for it.
    private int _chosen = -1;

    // The stick whose curve and dead zone the player changes by hand, and which of the two.
    private int _ownStick = -1;
    private bool _isCurveOpened;
    private bool _isDeadZoneOpened;

    internal ControlsEditorViewModel(GameControlsViewModel owner, ControlPreset preset, TimeProvider time)
    {
        _owner = owner;
        Macro = new(this, time);
        EditMacro = new(ControlPresetTexts.EditMacro, command(() => Turn(ControlsPage.Macro), () => HasMacro));
        Controls = new(preset);
        Undo = new(ControlPresetTexts.Undo, command(Controls.Undo, () => Controls.CanUndo));
        Redo = new(ControlPresetTexts.Redo, command(Controls.Redo, () => Controls.CanRedo));
        Try = new(ControlPresetTexts.Try, command(owner.Try, () => true));
        Done = new(FileTexts.Done, command(owner.EndAdjusting, () => true));
        Back = new(CommonTexts.Back, command(
            GoBack,
            () => Page is ControlsPage.Stick or ControlsPage.Add or ControlsPage.Picture or ControlsPage.Mouse
                or ControlsPage.Sends or ControlsPage.Macro or ControlsPage.MacroKeys));
        Picture = new(ControlPresetTexts.Picture, command(OpenThePicture, () => true));
        Mouse = new(ControlPresetTexts.Mouse, command(() => Turn(ControlsPage.Mouse), () => true));
        MenuButton = new(ControlPresetTexts.ButtonOfTheMenuInShort, command(Controls.ChooseMenuButton, () => true));
        NoMouse = new(OverlayTexts.DisableTouchMouse, DisableTouchMouse);
        Movement = new(
            ControlPresetTexts.Mouse,
            [],
            index => ChangeMouseOnce("movement", mouse => mouse.With((MouseMovement)index)));
        Clicks = new(ControlPresetTexts.Mouse, [], ChooseClicks);
        MouseSpeed = new(
            ControlPresetTexts.MouseSpeed,
            ControlPresetRules.MinSpeed,
            ControlPresetRules.MaxSpeed,
            number => number.ToString(CultureInfo.InvariantCulture),
            speed => Controls.Change("mouse speed", now => now with { Mouse = now.Mouse with { Speed = speed } }));
        LongPressRight = new(
            ControlPresetTexts.StayingClicksRight,
            on => ChangeMouseOnce("staying", mouse => mouse with { LongPressClicksRight = on }));
        FastGoesFurther = new(
            ControlPresetTexts.FastGoesFurther,
            on => ChangeMouseOnce("fast", mouse => mouse with { FastGoesFurther = on }));
        PointerAbove = new(
            ControlPresetTexts.PointerAbove,
            on => ChangeMouseOnce("above", mouse => mouse with { PointerAboveFinger = on }));
        WheelFollows = new(
            ControlPresetTexts.WheelFollows,
            on => ChangeMouseOnce("wheel", mouse => mouse with { WheelFollowsFinger = on }));
        PictureWay = new(
            ControlPresetTexts.Picture,
            [ControlPresetTexts.FullScreen, ControlPresetTexts.BesidePicture],
            index => ChoosePictureWay(beside: index == 1));
        PictureSize = new(
            TitleTexts.Size,
            ControlPresetRules.MinFrameSize,
            ControlPresetRules.MaxFrameSize,
            Percent,
            Controls.SizePicture);
        Shapes =
        [
            .. PictureShapes.All.Select(shape => new PictureShapeChoice(
                shape,
                NameOf(shape),
                command(() => ChooseShape(shape), () => IsPictureSmaller))),
        ];
        TitleShape = new(
            PictureShape.OfTheTitle,
            GameGraphicsViewModel.ShapeName(AspectRatio.Ratio16x10),
            command(() => ChooseShape(PictureShape.OfTheTitle), () => IsPictureSmaller && HasTitleShape));
        PutPictureBack = new(
            ControlPresetTexts.PutInTheMiddle,
            command(Controls.PutPictureBack, () => IsPictureSmaller && !Controls.IsPictureInItsPlace));
        Borders =
        [
            .. Enum.GetValues<PictureBorder>().Select(border => new PictureBorderChoice(
                border,
                ControlPresetTexts.OfTheBorder(border),
                command(() => ChooseBorder(border), () => true))),
        ];
        Size = new(
            TitleTexts.Size,
            ControlPresetRules.MinSize,
            ControlPresetRules.MaxSize,
            Percent,
            size => Controls.Change("size", now => now with { Size = size }));
        Opacity = new(
            OverlayTexts.Opacity,
            ControlPresetRules.MinStrength,
            ControlPresetRules.MaxStrength,
            Percent,
            strength => Controls.Change("opacity", now => now with { Strength = strength }));
        Add = new(ControlPresetTexts.AddControl, command(
            () => Turn(ControlsPage.Add), () => Controls.CanAdd));
        Sends = new(ControlPresetTexts.SendsRow, command(() => Turn(ControlsPage.Sends), () => CanSendOther));
        Edge = new(ControlPresetTexts.Edge);
        Choice = new(ChooseSending, Show);
        Mirror = new(ControlPresetTexts.Mirror, command(Controls.Mirror, () => true));
        OwnSize = new(
            TitleTexts.Size,
            50,
            200,
            Percent,
            size => Controls.ChangeChosen("own size", control => control with { Size = size }));
        OwnOpacity = new(
            OverlayTexts.Opacity,
            ControlPresetRules.MinStrength,
            ControlPresetRules.MaxStrength,
            Percent,
            strength => Controls.ChangeChosen("own opacity", control => control with { Strength = strength }));
        FollowOpacity = new(ControlPresetTexts.FollowAll, command(
            () => ChangeOnce("follow", control => control with { Strength = null }), () => HasOwnOpacity));
        MenuButtonSize = new(
            TitleTexts.Size,
            ControlPresetRules.MinMenuButtonSize,
            ControlPresetRules.MaxMenuButtonSize,
            Percent,
            size => ChangeMenuButton("menu button size", button => button with { Size = size }));
        MenuButtonOpacity = new(
            OverlayTexts.Opacity,
            ControlPresetRules.MinMenuButtonStrength,
            ControlPresetRules.MaxStrength,
            Percent,
            strength => ChangeMenuButton("menu button opacity", button => button with { Strength = strength }));
        PutMenuButtonBack = new(ControlPresetTexts.PutItBack, command(
            () =>
            {
                Controls.EndStep();
                ChangeMenuButton("menu button back", button => button with { Spot = null });
                Controls.EndStep();
            },
            () => Controls.Preset.MenuButton.Spot is not null));
        Press = new(
            ControlPresetTexts.OnPress,
            [ControlPresetTexts.Hold, ControlPresetTexts.Lock, ControlPresetTexts.Repeat],
            index => ChangeOnce("press", control => control with { Press = s_presses[index] }));
        Word = new(ControlPresetTexts.Word, command(AskForWord, () => HasWord));
        Feel = new(ControlPresetTexts.Feel, command(() => Turn(ControlsPage.Stick), () => IsStick));
        Middle = new(
            ControlPresetTexts.Middle,
            [ControlPresetTexts.Fixed, ControlPresetTexts.UnderTheFinger],
            index => ChangeFeelOnce("middle", feel => feel with { FollowsFinger = index == 1 }));
        Duplicate = new(
            ControlPresetTexts.Duplicate, command(Controls.Duplicate, () => Controls.Chosen >= 0 && Controls.CanAdd));
        Remove = new(
            FileTexts.Delete,
            command(
                () =>
                {
                    _ownStick = -1;
                    Controls.Remove();
                },
                () => Controls.Chosen >= 0),
            IsDestructive: true);
        Curve = new(
            ControlPresetTexts.Curve,
            [
                ControlPresetTexts.Linear, ControlPresetTexts.Soft, ControlPresetTexts.Fine, ControlPresetTexts.Fast,
                ControlPresetTexts.Custom,
            ],
            ChooseCurve);
        DeadZone = new(
            ControlPresetTexts.DeadZone,
            [
                ControlPresetTexts.NoDeadZone, ControlPresetTexts.Small, ControlPresetTexts.Normal,
                ControlPresetTexts.Large, ControlPresetTexts.Custom,
            ],
            ChooseDeadZone);
        Inner = DeadZoneRow(ControlPresetTexts.Inner, 0, 40, "inner", (zone, value) => zone with { Inner = value });
        Outer = DeadZoneRow(ControlPresetTexts.Outer, 60, 100, "outer", (zone, value) => zone with { Outer = value });
        Start = DeadZoneRow(ControlPresetTexts.Start, 0, 40, "start", (zone, value) => zone with { Start = value });
        DoubleTap = new(
            ControlPresetTexts.DoubleTap("L3"),
            on => ChangeFeelOnce("double tap", feel => feel with { DoubleTapPresses = on }));
        ControlFace[] faces = [.. Enum.GetValues<ControlFace>().Where(face => face.IsPad()), ControlFace.Blank];
        foreach (var added in faces)
        {
            _additions.Add((added, command(() => AddControl(added, added.OwnAction()), () => Controls.CanAdd)));
        }

        Controls.Changed += (_, _) =>
        {
            _owner.Follow();
            Show();
        };
        Show();

        RelayCommand command(Action execute, Func<bool> can)
        {
            // Nothing is changed while the panel is closed.
            var made = new RelayCommand(execute, () => _isOpen && can());
            _commands.Add(made);
            return made;
        }
    }

    /// <summary>Gets what changes the preset, which the view gives the fingers and the screen.</summary>
    public ControlsEditor Controls { get; }

    /// <summary>Gets the page that shows.</summary>
    [ObservableProperty]
    public partial ControlsPage Page { get; private set; }

    /// <summary>Gets the preset's name, the control's name, or what the page is about.</summary>
    [ObservableProperty]
    public partial string Title { get; private set; } = string.Empty;

    /// <summary>Gets a smaller line below the title, or an empty text.</summary>
    [ObservableProperty]
    public partial string Detail { get; private set; } = string.Empty;

    /// <summary>Gets the button that takes the latest step back.</summary>
    public ShelfMenuItem Undo { get; }

    /// <summary>Gets the button that does it again.</summary>
    public ShelfMenuItem Redo { get; }

    /// <summary>Gets the button that closes the panel for a while, so that the change can be tried.</summary>
    public ShelfMenuItem Try { get; }

    /// <summary>Gets the button that closes the panel and keeps the change.</summary>
    public ShelfMenuItem Done { get; }

    /// <summary>Gets the button that leaves a page that another one opened.</summary>
    public ShelfMenuItem Back { get; }

    /// <summary>Gets the button that opens the page of the picture, which says where it stands now.</summary>
    public ButtonRowViewModel Picture { get; }

    /// <summary>Gets whether the picture fills the screen or stands beside the controls.</summary>
    public ChoiceRowViewModel PictureWay { get; }

    /// <summary>Gets whether the rest of the page shows, which belongs to the picture beside the controls.</summary>
    [ObservableProperty]
    public partial bool IsPictureSmaller { get; private set; }

    /// <summary>Gets the shapes that this picture can have.</summary>
    public IReadOnlyList<PictureShapeChoice> Shapes { get; }

    /// <summary>
    /// Gets the title's own shape as one more choice, for a title whose shape is none of <see cref="Shapes"/>. That is
    /// 16:10 alone.
    /// </summary>
    public PictureShapeChoice TitleShape { get; }

    /// <summary>Gets whether <see cref="TitleShape"/> shows.</summary>
    [ObservableProperty]
    public partial bool HasTitleShape { get; private set; }

    /// <summary>
    /// Gets the shape that it has: one of <see cref="Shapes"/>, also where the preset leaves it to the title, or else
    /// that of <see cref="TitleShape"/>.
    /// </summary>
    [ObservableProperty]
    public partial PictureShape Shape { get; private set; }

    /// <summary>Gets its size, in percent of the largest one of its shape.</summary>
    public StepperRowViewModel PictureSize { get; }

    /// <summary>Gets the button that puts it back in the middle.</summary>
    public ShelfMenuItem PutPictureBack { get; }

    /// <summary>Gets the colors that can stand around the smaller picture.</summary>
    public IReadOnlyList<PictureBorderChoice> Borders { get; }

    /// <summary>Gets the color that is chosen.</summary>
    [ObservableProperty]
    public partial PictureBorder Border { get; private set; }

    /// <summary>Gets the heading of <see cref="Borders"/>.</summary>
    public static string BorderText => ControlPresetTexts.Border;

    /// <summary>Gets what says that the game takes a change at its next start, or an empty text.</summary>
    [ObservableProperty]
    public partial string PictureNote { get; private set; } = string.Empty;

    /// <summary>
    /// Gets the button that opens the page of the mouse by touch, which says how a finger moves the mouse now.
    /// </summary>
    public ButtonRowViewModel Mouse { get; }

    /// <summary>
    /// Gets the switch "Disable the touch mouse", which is the same as that of the menu. It changes no preset and is
    /// no step.
    /// </summary>
    public SwitchRowViewModel NoMouse { get; }

    /// <summary>Gets whether <see cref="NoMouse"/> shows: the preset sends a gamepad alone.</summary>
    [ObservableProperty]
    public partial bool HasNoMouse { get; private set; }

    /// <summary>Gets whether the page shows more than <see cref="NoMouse"/>: that switch is not on.</summary>
    [ObservableProperty]
    public partial bool HasMouse { get; private set; }

    /// <summary>Gets how a finger moves the mouse, in the order of <see cref="MouseMovement"/>.</summary>
    public ChoiceRowViewModel Movement { get; }

    /// <summary>Gets what says what the chosen movement does.</summary>
    [ObservableProperty]
    public partial string MovementDetail { get; private set; } = string.Empty;

    /// <summary>Gets how a finger clicks: the ways that fit the movement.</summary>
    public ChoiceRowViewModel Clicks { get; }

    /// <summary>Gets what says what the chosen way does.</summary>
    [ObservableProperty]
    public partial string ClicksDetail { get; private set; } = string.Empty;

    /// <summary>Gets whether <see cref="Clicks"/> shows.</summary>
    [ObservableProperty]
    public partial bool HasClicks { get; private set; }

    /// <summary>Gets how far the mouse goes for the same way of the finger.</summary>
    public StepperRowViewModel MouseSpeed { get; }

    /// <summary>Gets whether <see cref="MouseSpeed"/> shows.</summary>
    [ObservableProperty]
    public partial bool HasMouseSpeed { get; private set; }

    /// <summary>Gets whether a finger that stays clicks the right button.</summary>
    public SwitchRowViewModel LongPressRight { get; }

    /// <summary>Gets whether <see cref="LongPressRight"/> shows.</summary>
    [ObservableProperty]
    public partial bool HasLongPressRight { get; private set; }

    /// <summary>Gets whether a fast finger goes further.</summary>
    public SwitchRowViewModel FastGoesFurther { get; }

    /// <summary>Gets whether <see cref="FastGoesFurther"/> shows.</summary>
    [ObservableProperty]
    public partial bool HasFastGoesFurther { get; private set; }

    /// <summary>Gets whether the pointer stands above the finger.</summary>
    public SwitchRowViewModel PointerAbove { get; }

    /// <summary>Gets whether <see cref="PointerAbove"/> shows.</summary>
    [ObservableProperty]
    public partial bool HasPointerAbove { get; private set; }

    /// <summary>Gets whether the wheel follows the finger.</summary>
    public SwitchRowViewModel WheelFollows { get; }

    /// <summary>Gets whether <see cref="WheelFollows"/> shows: two fingers or a control turn the wheel.</summary>
    [ObservableProperty]
    public partial bool HasWheelFollows { get; private set; }

    /// <summary>Gets the size of all controls, in percent.</summary>
    public StepperRowViewModel Size { get; }

    /// <summary>Gets how strongly all controls are drawn, in percent.</summary>
    public StepperRowViewModel Opacity { get; }

    /// <summary>Gets the button that opens the page of the additions.</summary>
    public ShelfMenuItem Add { get; }

    /// <summary>Gets the button that lets every control change sides.</summary>
    public ShelfMenuItem Mirror { get; }

    /// <summary>Gets an entry for each shipped preset of the kind, which takes its all but the name.</summary>
    public IReadOnlyList<ShelfMenuItem> Restore
    {
        get
        {
            List<ShelfMenuItem> entries = [];
            foreach (var name in ShippedPresets.Names)
            {
                if (ShippedPresets.Find(name) is not { } shipped || shipped.Kind != Controls.Preset.Kind)
                {
                    continue;
                }

                if (!_restores.TryGetValue(name, out var restore))
                {
                    restore = new RelayCommand(() => RestoreTo(name), () => _isOpen);
                    _restores.Add(name, restore);
                }

                entries.Add(new(shipped.Name, restore));
            }

            return entries;
        }
    }

    /// <summary>Gets the heading of <see cref="Restore"/>.</summary>
    public static string RestoreText => ControlPresetTexts.Restore;

    /// <summary>Gets the chosen control's own size, in percent.</summary>
    public StepperRowViewModel OwnSize { get; }

    /// <summary>Gets how strongly the chosen control is drawn: its own strength, or that of all.</summary>
    public StepperRowViewModel OwnOpacity { get; }

    /// <summary>Gets whether the chosen control has a strength of its own.</summary>
    [ObservableProperty]
    public partial bool HasOwnOpacity { get; private set; }

    /// <summary>Gets the button that takes the own strength away.</summary>
    public ShelfMenuItem FollowOpacity { get; }

    /// <summary>
    /// Gets the button that chooses the button of the menu, which the panel itself may cover, so that a finger does not
    /// find it.
    /// </summary>
    public ShelfMenuItem MenuButton { get; }

    /// <summary>Gets the size of the button of the menu, in percent.</summary>
    public StepperRowViewModel MenuButtonSize { get; }

    /// <summary>Gets how strongly that button is drawn, in percent.</summary>
    public StepperRowViewModel MenuButtonOpacity { get; }

    /// <summary>Gets the button that puts it back where it usually stands.</summary>
    public ShelfMenuItem PutMenuButtonBack { get; }

    /// <summary>Gets what says that it makes way by itself and cannot be deleted.</summary>
    public static string MenuButtonText => ControlPresetTexts.GivesWay;

    /// <summary>Gets how long the chosen control holds down what it sends.</summary>
    public ChoiceRowViewModel Press { get; }

    /// <summary>Gets whether <see cref="Press"/> shows.</summary>
    [ObservableProperty]
    public partial bool HasPress { get; private set; }

    /// <summary>Gets what the pages of adding a key and of what a control sends offer.</summary>
    public ControlChoiceViewModel Choice { get; }

    /// <summary>Gets the pages of the macro that the chosen control sends.</summary>
    public MacroEditorViewModel Macro { get; }

    /// <summary>Gets the button that opens the page of that macro.</summary>
    public ShelfMenuItem EditMacro { get; }

    /// <summary>Gets whether <see cref="EditMacro"/> shows: the chosen control sends a macro.</summary>
    [ObservableProperty]
    public partial bool HasMacro { get; private set; }

    /// <summary>Gets the button that says what the chosen control sends and opens its page.</summary>
    public ButtonRowViewModel Sends { get; }

    /// <summary>Gets whether <see cref="Sends"/> shows: something else fits the control.</summary>
    [ObservableProperty]
    public partial bool HasSends { get; private set; }

    /// <summary>Gets what the chosen stick holds down as well at its edge.</summary>
    public SettingRowViewModel Edge { get; }

    /// <summary>Gets whether <see cref="Edge"/> shows: the stick sends direction keys.</summary>
    [ObservableProperty]
    public partial bool HasEdge { get; private set; }

    /// <summary>Gets the word on the chosen control, and asks for it.</summary>
    public ButtonRowViewModel Word { get; }

    /// <summary>Gets whether <see cref="Word"/> shows.</summary>
    [ObservableProperty]
    public partial bool HasWord { get; private set; }

    /// <summary>Gets the question for the word, or null.</summary>
    [ObservableProperty]
    public partial NameQuestion? WordQuestion { get; private set; }

    /// <summary>Gets the button that opens the page of the chosen stick.</summary>
    public ButtonRowViewModel Feel { get; }

    /// <summary>Gets where the middle of the chosen stick is.</summary>
    public ChoiceRowViewModel Middle { get; }

    /// <summary>Gets whether the chosen control is a stick.</summary>
    [ObservableProperty]
    public partial bool IsStick { get; private set; }

    /// <summary>Gets the button that copies the chosen control.</summary>
    public ShelfMenuItem Duplicate { get; }

    /// <summary>Gets the button that takes the chosen control away.</summary>
    public ShelfMenuItem Remove { get; }

    /// <summary>Gets the feel of the chosen stick, for the drawn curve.</summary>
    [ObservableProperty]
    public partial StickFeel StickFeel { get; private set; } = new();

    /// <summary>Gets the curve of the chosen stick by its name.</summary>
    public ChoiceRowViewModel Curve { get; }

    /// <summary>Gets the dead zone of the chosen stick by its name.</summary>
    public ChoiceRowViewModel DeadZone { get; }

    /// <summary>Gets whether the two points of the curve can be moved.</summary>
    [ObservableProperty]
    public partial bool HasOwnCurve { get; private set; }

    /// <summary>Gets whether <see cref="Inner"/>, <see cref="Outer"/> and <see cref="Start"/> show.</summary>
    [ObservableProperty]
    public partial bool HasOwnDeadZone { get; private set; }

    /// <summary>Gets up to where a push does not count.</summary>
    public StepperRowViewModel Inner { get; }

    /// <summary>Gets from where a push counts as all the way.</summary>
    public StepperRowViewModel Outer { get; }

    /// <summary>Gets what the title gets as soon as a push counts.</summary>
    public StepperRowViewModel Start { get; }

    /// <summary>Gets whether a double tap presses the stick.</summary>
    public SwitchRowViewModel DoubleTap { get; }

    /// <summary>Gets whether <see cref="DoubleTap"/> shows.</summary>
    [ObservableProperty]
    public partial bool HasDoubleTap { get; private set; }

    /// <summary>Gets what stands below the chart.</summary>
    public static string PushText => ControlPresetTexts.HowFarPushed;

    /// <summary>Gets what says that the two points can be dragged.</summary>
    public static string PointsText => ControlPresetTexts.DragThePoints;

    /// <summary>Gets what stands beside the stick that only tries the feel.</summary>
    public static string TestText => ControlPresetTexts.TryTheStick;

    /// <summary>Gets the controls that can be added.</summary>
    public IReadOnlyList<ControlAddition> Faces => Controls.Preset.Kind != ControlPresetKind.Gamepad ? [] :
    [
        .. _additions.Select(addition =>
        {
            var control = new PresetControl(
                addition.Face, ControlAnchor.BottomMiddle, 0, 0, addition.Face.OwnAction());
            return new ControlAddition(addition.Face, control, NameOf(control, Controls.Preset), addition.Command);
        }),
    ];

    /// <summary>Moves a point of the curve, while it can be moved. One drag is one step.</summary>
    /// <param name="point">The point, 0 or 1.</param>
    /// <param name="across">Where to on the drawn chart, from 0 to 1.</param>
    /// <param name="up">The same upwards.</param>
    public void MovePoint(int point, double across, double up)
    {
        if (!_isOpen || !HasOwnCurve || point is not (0 or 1))
        {
            return;
        }

        // The points stay even where they come to stand as a curve with a name.
        _isCurveOpened = true;
        ChangeFeel("point", feel => feel with { Curve = feel.WithPointAt(point, across, up) });
    }

    /// <summary>Ends the drag of a point, so that the next one is a step of its own.</summary>
    public void EndMove() => Controls.EndStep();

    // The panel opens: anew from the menu, or as it was left for a try.
    internal void Open(bool anew)
    {
        _isOpen = true;
        if (anew)
        {
            Page = ControlsPage.All;
        }

        Show();
    }

    internal bool IsOpen => _isOpen;

    internal void TurnTo(ControlsPage page) => Turn(page);

    internal void Ask(NameQuestion? question) => WordQuestion = question;

    internal void Close()
    {
        if (Page == ControlsPage.MacroKeys)
        {
            Macro.LeaveKeys();
            Controls.EndStep();
        }

        _isOpen = false;
        _ownStick = -1;
        _isCurveOpened = _isDeadZoneOpened = false;
        WordQuestion = null;
        Show();
    }

    private static string Percent(int number) => string.Create(CultureInfo.InvariantCulture, $"{number}%");

    // What the panel calls a control: the user's word, words for those that show a sign or nothing, or what stands
    // on it at rest.
    private static string NameOf(PresetControl control, ControlPreset preset)
    {
        if (control.Label is { } label)
        {
            return label;
        }

        var named = control.Face switch
        {
            ControlFace.View => ControlPresetTexts.ViewButton,
            ControlFace.Menu => ControlPresetTexts.MenuButton,
            ControlFace.LeftStick => ControlPresetTexts.LeftStick,
            ControlFace.RightStick => ControlPresetTexts.RightStick,
            ControlFace.Stick => ControlPresetTexts.Stick,
            ControlFace.DPad => ControlPresetTexts.DPad,
            ControlFace.Wheel => ControlPresetTexts.OfTheMouse(MousePart.Wheel),
            ControlFace.Blank when control.Action == ControlAction.None => ControlPresetTexts.EmptyButton,
            _ => ControlLook.Of(control, preset).Word,
        };
        return named.Length > 0 ? named : ControlLook.Sends(control, preset);
    }

    private static string NameOf(PictureShape shape) => shape switch
    {
        PictureShape.Screen => ControlPresetTexts.ShapeOfTheScreen,
        PictureShape.ScreenTurned => ControlPresetTexts.ShapeOfTheScreenTurned,
        _ => PictureShapes.NameOf(shape),
    };

    private static StickFeel FeelOf(ControlPreset preset, ControlFace face) =>
        face == ControlFace.RightStick ? preset.RightStick : preset.LeftStick;

    // Controls that still are those of the shipped gamepad of the other way come along; moved ones stay.
    private static ControlPreset WithPictureWay(ControlPreset preset, bool beside)
    {
        var next = preset with { Picture = preset.Picture with { IsBesideControls = beside } };
        var (from, to) = beside
            ? (ShippedPresets.FullScreen, ShippedPresets.BesidePicture)
            : (ShippedPresets.BesidePicture, ShippedPresets.FullScreen);
        return preset.Kind == ControlPresetKind.Gamepad
            && preset.Controls.SequenceEqual(ShippedPresets.Find(from)!.Controls)
                ? next with { Controls = ShippedPresets.Find(to)!.Controls }
                : next;
    }

    private void ChoosePictureWay(bool beside)
    {
        ChangePresetOnce("picture way", preset => WithPictureWay(preset, beside));
        if (Page == ControlsPage.Picture)
        {
            Controls.ChoosePicture();
        }
    }

    private void ChooseShape(PictureShape shape)
    {
        if (_isOpen)
        {
            Controls.ShapePicture(shape);
        }
    }

    // On its page the picture is chosen, so that the fingers find it.
    private void OpenThePicture()
    {
        Controls.ChoosePicture();
        Turn(ControlsPage.Picture);
    }

    private void GoBack()
    {
        if (Controls.IsPictureChosen)
        {
            Controls.Choose(-1);
        }

        Turn(Page == ControlsPage.MacroKeys ? ControlsPage.Macro
            : Controls.Chosen < 0 ? ControlsPage.All
            : ControlsPage.One);
    }

    // What waits for the next start of the game. Its place and its border count at once.
    private string NoteOfThePicture()
    {
        var (now, next) = Controls.Monitors;
        return Math.Abs(((double)now.Width / now.Height) - ((double)next.Width / next.Height)) > SameShape
                ? ControlPresetTexts.ShapeNextStart
            : now.Width != next.Width || now.Height != next.Height ? ControlPresetTexts.PictureNextStart
            : string.Empty;
    }

    private void ChooseBorder(PictureBorder border) => ChangePresetOnce(
        "border", preset => preset with { Picture = preset.Picture with { Border = border } });

    private void ChangePresetOnce(string what, Func<ControlPreset, ControlPreset> change)
    {
        if (_isOpen)
        {
            Controls.EndStep();
            Controls.Change(what, change);
            Controls.EndStep();
        }
    }

    private void ChangeMouseOnce(string what, Func<PresetMouse, PresetMouse> change) =>
        ChangePresetOnce(what, preset => preset with { Mouse = change(preset.Mouse) });

    private void ChooseClicks(int index) => ChangeMouseOnce(
        "clicks", mouse => mouse with { Clicks = PresetMouse.ClicksFor(mouse.Movement)[index] });

    private void ChangeMenuButton(string what, Func<PresetMenuButton, PresetMenuButton> change) =>
        Controls.Change(what, preset => preset with { MenuButton = change(preset.MenuButton) });

    private void DisableTouchMouse(bool disabled)
    {
        if (_isOpen)
        {
            _ = _owner.SayIfNotKept(_owner.DisableTouchMouse(disabled));
            Show();
        }
    }

    private void ShowMouse(ControlPreset preset)
    {
        var mouse = preset.Mouse;
        HasNoMouse = _owner.HasTouchMouseSwitch;
        NoMouse.IsOn = _owner.IsTouchMouseDisabled;
        var isOff = HasNoMouse && _owner.IsTouchMouseDisabled;
        HasMouse = !isOff;
        Mouse.ButtonText = ControlPresetTexts.OfTheMovement(isOff ? MouseMovement.Off : mouse.Movement);

        // "Off" is the last movement. A preset of a gamepad alone has the switch in its place.
        Movement.Offer(
        [
            .. Enum.GetValues<MouseMovement>()
                .Where(movement => movement != MouseMovement.Off || !preset.SendsGamepadAlone)
                .Select(ControlPresetTexts.OfTheMovement),
        ]);
        Movement.Chosen = (int)mouse.Movement;
        MovementDetail = ControlPresetTexts.MovementExplained(mouse.Movement);
        var ways = PresetMouse.ClicksFor(mouse.Movement);
        Clicks.Offer([.. ways.Select(ControlPresetTexts.OfTheClicks)]);
        Clicks.Chosen = ways.ToList().IndexOf(mouse.Clicks);
        ClicksDetail = ControlPresetTexts.ClicksExplained(mouse.Clicks, mouse.LongPressClicksRight);
        var moves = HasMouse && mouse.Movement != MouseMovement.Off;
        HasClicks = moves;
        HasMouseSpeed = moves && mouse.Movement != MouseMovement.Direct;
        MouseSpeed.Number = mouse.Speed;
        HasLongPressRight = moves && mouse.Clicks == MouseClicks.TapAndHold;
        LongPressRight.IsOn = mouse.LongPressClicksRight;
        HasFastGoesFurther = moves && mouse.Movement == MouseMovement.Trackpad;
        FastGoesFurther.IsOn = mouse.FastGoesFurther;
        HasPointerAbove = moves && mouse.Movement == MouseMovement.Direct;
        PointerAbove.IsOn = mouse.PointerAboveFinger;
        HasWheelFollows = HasMouse
            && (mouse.TurnsWheelWithTwo
                || preset.Controls.Any(control => control.Face.Gesture() == ControlGesture.Turn));
        WheelFollows.IsOn = mouse.WheelFollowsFinger;
    }

    private PresetControl? ChosenControl() => Controls.Chosen < 0 ? null : Controls.Preset.Controls[Controls.Chosen];

    private void Turn(ControlsPage page)
    {
        // The keys that are down are let go while their page still shows, and its visit is one step.
        if (Page == ControlsPage.MacroKeys || page == ControlsPage.MacroKeys)
        {
            Macro.LeaveKeys();
            Controls.EndStep();
        }

        Page = page;
        if (page is ControlsPage.Add or ControlsPage.Sends)
        {
            Choice.Begin(Controls.Preset, page == ControlsPage.Sends ? ChosenControl() : null);
        }
        else if (page == ControlsPage.MacroKeys)
        {
            Choice.Begin(Controls.Preset, null, forSteps: true);
        }

        Show();
    }

    // A change by a button or a choice is a step of its own.
    private void ChangeOnce(string what, Func<PresetControl, PresetControl> change)
    {
        if (_isOpen)
        {
            Controls.EndStep();
            Controls.ChangeChosen(what, change);
            Controls.EndStep();
        }
    }

    private void ChangeFeel(string what, Func<StickFeel, StickFeel> change)
    {
        if (ChosenControl() is { } control && control.Face.IsStick())
        {
            Controls.Change(what, preset => control.Face == ControlFace.RightStick
                ? preset with { RightStick = change(preset.RightStick) }
                : preset with { LeftStick = change(preset.LeftStick) });
        }
    }

    private void ChangeFeelOnce(string what, Func<StickFeel, StickFeel> change)
    {
        if (_isOpen)
        {
            Controls.EndStep();
            ChangeFeel(what, change);
            Controls.EndStep();
        }
    }

    // "Custom" changes no number and only opens the points or the rows.
    private void ChooseCurve(int index)
    {
        if (!_isOpen)
        {
            return;
        }

        _isCurveOpened = index == s_curves.Length;
        if (index < s_curves.Length)
        {
            ChangeFeelOnce("curve", feel => feel with { Curve = s_curves[index] });
        }

        Show();
    }

    private void ChooseDeadZone(int index)
    {
        if (!_isOpen)
        {
            return;
        }

        _isDeadZoneOpened = index == s_deadZones.Length;
        if (index < s_deadZones.Length)
        {
            ChangeFeelOnce("dead zone", feel => feel with { DeadZone = s_deadZones[index] });
        }

        Show();
    }

    private StepperRowViewModel DeadZoneRow(
        string name, int minimum, int maximum, string what, Func<StickDeadZone, int, StickDeadZone> change) =>
        new(name, minimum, maximum, Percent, value =>
        {
            _isDeadZoneOpened = true;
            ChangeFeel(what, feel => feel with { DeadZone = change(feel.DeadZone, value) });
        });

    private void RestoreTo(string name)
    {
        if (ShippedPresets.Find(name) is { } shipped)
        {
            Controls.EndStep();
            Controls.Change("restore", now => shipped with { Name = now.Name });
            Controls.EndStep();
        }
    }

    private void AskForWord()
    {
        var text = ChosenControl()?.Label ?? string.Empty;
        var asked = Controls.Chosen;
        WordQuestion = new NameQuestion(
            ControlPresetTexts.Word,
            text,
            text.Length,
            FileTexts.Ok,
            new RelayCommand<string>(typed =>
            {
                WordQuestion = null;
                if (Controls.Chosen == asked)
                {
                    var word = ControlPresetRules.WordOf(typed ?? string.Empty);
                    ChangeOnce("word", control => control with { Label = word });
                }
            }),
            FileTexts.Cancel,
            new RelayCommand(() => WordQuestion = null));
    }

    // Nothing else fits a strip that turns like the wheel of a mouse.
    private bool CanSendOther => ChosenControl() is { } control && control.Face.Gesture() != ControlGesture.Turn;

    private void AddControl(ControlFace face, ControlAction action)
    {
        var count = Controls.Preset.Controls.Count;
        Controls.Add(face, action);

        // A button that sends nothing yet is asked at once what it shall send.
        if (action == ControlAction.None && face == ControlFace.Blank && Controls.Preset.Controls.Count > count)
        {
            Turn(ControlsPage.Sends);
        }
    }

    // What the player chose on the page of a key to add, or of what a control sends.
    private void ChooseSending(ControlFace face, ControlAction action)
    {
        if (!_isOpen)
        {
            return;
        }

        var isNewMacro = action.Kind == ControlActionKind.Macro && action.Value == Controls.Preset.Macros.Count;
        if (Page == ControlsPage.MacroKeys)
        {
            Macro.Tap(action);
        }
        else if (Page == ControlsPage.Add && isNewMacro)
        {
            var count = Controls.Preset.Controls.Count;
            Controls.Add(face, action, WithANewMacro);
            if (Controls.Preset.Controls.Count > count)
            {
                Turn(ControlsPage.Macro);
            }
        }
        else if (Page == ControlsPage.Add)
        {
            AddControl(face, action);
        }
        else if (Page == ControlsPage.Sends && ChosenControl() is { } control)
        {
            if (isNewMacro)
            {
                var chosen = Controls.Chosen;
                Controls.EndStep();
                Controls.Change("new macro", preset => WithANewMacro(preset) with
                {
                    Controls =
                    [
                        .. preset.Controls.Select((one, at) => at != chosen ? one
                            : one with { Action = action, Press = PressMode.Hold, EdgeAction = ControlAction.None }),
                    ],
                });
                Controls.EndStep();
                Turn(ControlsPage.Macro);
                return;
            }

            if (action != control.Action)
            {
                ChangeOnce("sends", now => now with
                {
                    Action = action,
                    Press = action.CanBeHeld ? now.Press : PressMode.Hold,
                    EdgeAction = action.Kind == ControlActionKind.DirectionKeys && now.Face.IsStick()
                        ? now.EdgeAction
                        : ControlAction.None,
                });
            }

            Turn(ControlsPage.One);
        }
    }

    // An empty macro at the end of the list, with the first number whose name is free.
    private static ControlPreset WithANewMacro(ControlPreset preset)
    {
        var number = 1;
        while (preset.Macros.Any(macro => macro.Name == ControlPresetTexts.MacroNumber(number)))
        {
            number++;
        }

        return preset with
        {
            Macros = [.. preset.Macros, new(ControlPresetTexts.MacroNumber(number), MacroPlay.Once, [])],
        };
    }

    private void ShowEdge(ControlPreset preset, PresetControl control)
    {
        List<ControlAction> offered =
        [
            ControlAction.None, ControlAction.Key(UsKeyboard.LeftShift), ControlAction.Key(0xe0),
            ControlAction.Key(0xe2), ControlAction.Key(0x2c), ControlAction.Pad(PadPart.LeftThumb),
        ];
        if (!offered.Contains(control.EdgeAction))
        {
            offered.Add(control.EdgeAction);
        }

        List<ShelfMenuItem> menu = [];
        foreach (var action in offered)
        {
            if (!_edges.TryGetValue(action, out var choose))
            {
                var edge = action;
                _edges.Add(action, choose = new RelayCommand(
                    () => ChangeOnce("edge", now => now with { EdgeAction = edge }), () => _isOpen));
            }

            menu.Add(new(ControlLook.Sends(action, preset), choose, action == control.EdgeAction));
        }

        Edge.Value = ControlLook.Sends(control.EdgeAction, preset);
        Edge.CanChange = _isOpen;
        if (Edge.Menu is not [var shown] || !shown.SequenceEqual(menu))
        {
            Edge.Menu = [menu];
        }
    }

    // Shows what the editor holds now.
    private void Show()
    {
        var preset = Controls.Preset;
        var chosen = Controls.Selection;
        var control = ChosenControl();
        var isNothing = control is null && !Controls.IsMenuButtonChosen && !Controls.IsPictureChosen;
        var isStick = control?.Face.IsStick() == true;
        var macro = control?.Action is { Kind: ControlActionKind.Macro } sent && sent.Value < preset.Macros.Count
            ? sent.Value
            : -1;

        // Another control was chosen while keys are down on the page of the keys: they are let go first, which shows
        // all anew.
        if (Page == ControlsPage.MacroKeys && (macro < 0 || chosen != _chosen) && Macro.LeaveKeys())
        {
            return;
        }

        if (chosen != _chosen)
        {
            WordQuestion = null;
        }

        // The other pages stay until something else is chosen; that of a stick also goes with its stick, and that of the
        // picture with the picture where a finger can choose it.
        var stays = Page switch
        {
            ControlsPage.All or ControlsPage.One => false,
            ControlsPage.Stick => isStick && chosen == _chosen,
            ControlsPage.Sends => control is not null && chosen == _chosen,
            ControlsPage.Macro or ControlsPage.MacroKeys => macro >= 0 && chosen == _chosen,
            ControlsPage.MenuButton => Controls.IsMenuButtonChosen,
            ControlsPage.Picture => Controls.IsPictureChosen
                || (isNothing && (chosen == _chosen || Controls.Picture is null)),
            _ => chosen == _chosen || isNothing,
        };
        if (!stays)
        {
            Page = control is not null ? ControlsPage.One
                : Controls.IsMenuButtonChosen ? ControlsPage.MenuButton
                : Controls.IsPictureChosen ? ControlsPage.Picture
                : ControlsPage.All;
        }

        _chosen = chosen;
        if (isStick && chosen != _ownStick)
        {
            _ownStick = chosen;
            _isCurveOpened = _isDeadZoneOpened = false;
        }

        Size.Number = preset.Size;
        Opacity.Number = preset.Strength;
        var picture = preset.Picture;
        Picture.ButtonText = PictureWay.Choices[picture.IsBesideControls ? 1 : 0];
        PictureWay.Chosen = picture.IsBesideControls ? 1 : 0;
        IsPictureSmaller = picture.IsBesideControls;
        PictureSize.Number = Controls.Frame.Size;
        HasTitleShape = Controls.IsTitleShapeUnnamed;
        Shape = Controls.ShapeOfThePicture;
        Border = picture.Border;
        PictureNote = NoteOfThePicture();
        ShowMouse(preset);
        MenuButtonSize.Number = preset.MenuButton.Size;
        MenuButtonOpacity.Number = preset.MenuButton.Strength;
        StepperRowViewModel[] rows =
        [
            Size, Opacity, PictureSize, MouseSpeed, OwnSize, OwnOpacity, MenuButtonSize, MenuButtonOpacity, Inner, Outer,
            Start,
        ];
        foreach (var row in rows)
        {
            row.CanChange = _isOpen;
        }

        DoubleTap.CanChange = _isOpen;
        HasOwnOpacity = control?.Strength is not null;
        HasPress = control is not null && control.Face.Gesture() == ControlGesture.Press && control.Action.CanBeHeld;
        HasWord = control is not null && control.Face.Gesture() == ControlGesture.Press;
        HasSends = CanSendOther;
        HasMacro = macro >= 0;
        Sends.ButtonText = control is null ? string.Empty : ControlLook.Sends(control, preset);
        HasEdge = isStick && control!.Action.Kind == ControlActionKind.DirectionKeys;
        if (HasEdge)
        {
            ShowEdge(preset, control!);
        }

        if (Page == ControlsPage.Sends || (Page == ControlsPage.Add && preset.Kind == ControlPresetKind.KeyboardMouse))
        {
            Choice.Show(preset, Page == ControlsPage.Sends ? control : null);
        }
        else if (Page == ControlsPage.MacroKeys)
        {
            Choice.Show(preset, null, forSteps: true);
        }

        Macro.Show(macro, Page == ControlsPage.MacroKeys);

        IsStick = isStick;
        HasDoubleTap = isStick && (control!.Action == ControlAction.Pad(PadPart.LeftStick)
            || control.Action == ControlAction.Pad(PadPart.RightStick));
        if (control is not null)
        {
            OwnSize.Number = control.Size;
            OwnOpacity.Number = control.Strength ?? preset.Strength;
            Press.Chosen = Array.IndexOf(s_presses, control.Press);
            Word.ButtonText = control.Label ?? ControlPresetTexts.Automatic;
        }

        if (isStick)
        {
            ShowFeel(control!);
        }
        else
        {
            HasOwnCurve = HasOwnDeadZone = false;
        }

        Title = Page switch
        {
            ControlsPage.All => preset.Name,
            ControlsPage.One => NameOf(control!, preset),
            ControlsPage.Stick => ControlPresetTexts.FeelOf(NameOf(control!, preset)),
            ControlsPage.Picture => ControlPresetTexts.Picture,
            ControlsPage.Mouse => ControlPresetTexts.Mouse,
            ControlsPage.Sends => ControlPresetTexts.SendsTitle,
            ControlsPage.Macro => preset.Macros[macro].Name,
            ControlsPage.MacroKeys => Macro.IsRecording ? ControlPresetTexts.Record : ControlPresetTexts.AddKeys,
            ControlsPage.MenuButton => ControlPresetTexts.ButtonOfTheMenu,
            _ => ControlPresetTexts.AddControl,
        };
        Detail = Page switch
        {
            ControlsPage.All => ControlPresetTexts.HowToChoose,
            ControlsPage.One => ControlPresetTexts.Sends(ControlLook.Sends(control!, preset)),
            ControlsPage.MacroKeys => Macro.IsRecording
                ? ControlPresetTexts.PressToRecord
                : ControlPresetTexts.PressToAdd,
            _ => string.Empty,
        };
        OnPropertyChanged(nameof(Choice));
        foreach (var command in _commands.Concat(_restores.Values))
        {
            command.NotifyCanExecuteChanged();
        }
    }

    private void ShowFeel(PresetControl control)
    {
        var feel = FeelOf(Controls.Preset, control.Face);
        StickFeel = feel;
        Middle.Chosen = feel.FollowsFinger ? 1 : 0;
        var curve = Array.IndexOf(s_curves, feel.Curve);
        var deadZone = Array.IndexOf(s_deadZones, feel.DeadZone);
        HasOwnCurve = _isCurveOpened || curve < 0;
        HasOwnDeadZone = _isDeadZoneOpened || deadZone < 0;
        Curve.Chosen = HasOwnCurve ? s_curves.Length : curve;
        DeadZone.Chosen = HasOwnDeadZone ? s_deadZones.Length : deadZone;
        Inner.Number = feel.DeadZone.Inner;
        Outer.Number = feel.DeadZone.Outer;
        Start.Number = feel.DeadZone.Start;
        DoubleTap.IsOn = feel.DoubleTapPresses;
        DoubleTap.Rename(ControlPresetTexts.DoubleTap(
            control.Action == ControlAction.Pad(PadPart.RightStick) ? "R3" : "L3"));
        Feel.ButtonText = ControlPresetTexts.FeelInShort(
            Curve.Choices[Curve.Chosen], DeadZone.Choices[DeadZone.Chosen]);
    }
}
