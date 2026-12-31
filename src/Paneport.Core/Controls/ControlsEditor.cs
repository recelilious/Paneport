// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Compat;
using Paneport.Core.Input;
using Paneport.Core.Sessions;

namespace Paneport.Core.Controls;

/// <summary>
/// Changes the controls of a preset in a game: fingers choose a control, drag it and size it, other calls change what
/// belongs to all controls or to the chosen one, and every change can be undone. The button of the menu and the
/// title's picture beside the controls are moved and sized in the same way, but they are no controls of the list:
/// they cannot be copied or taken away.
/// </summary>
/// <remarks>
/// A change that would break a limit of a preset is not taken (C-0008 section 7). Used from one thread.
/// </remarks>
public sealed class ControlsEditor
{
    // How near its handle a finger takes the size of the chosen control, and how far around the control the lines
    // lie at whose corner that handle is.
    private const double ReachOfTheHandle = 22;
    private const double Beside = 7;

    // A finger that moves less than this only chooses.
    private const double LeastDrag = 4;

    private const double SnapWithin = 5;

    // Nearer than this is the same place: half of the point in which a preset counts.
    private const double SamePlace = 0.5;

    // Two fingers nearer than this count as this far apart, so that a small movement does not change the size much.
    private const double LeastApart = 22;

    // What counts of a control's size when it is asked whether two lie on each other. A stick's ring is faint.
    private const double Solid = 0.94;
    private const double SolidStick = 0.84;

    private const double Step = 24;
    private const int MostSteps = 100;
    private const int MinSizeOfOne = 50;
    private const int MaxSizeOfOne = 200;

    // What can be chosen besides a control, which is chosen by its place in the list.
    private const int Nothing = -1;
    private const int TheMenuButton = -2;
    private const int ThePicture = -3;

    // The screens of the target devices have so many pixels for a point, and a picture begins on a whole one.
    private const double PixelsOfAPoint = 3;

    // The handle of the picture stays so far inside the safe area, also where the picture goes on to the edge of the
    // screen, and the lines around the picture so far inside it.
    private const double InsideTheSafeArea = 8;
    private const double InsideThePicture = 1;

    private readonly List<(ControlPreset Preset, int Chosen)> _undo = [];
    private readonly List<(ControlPreset Preset, int Chosen)> _redo = [];
    private readonly List<Finger> _fingers = [];
    private ControlGuide[] _guides = [];
    private ControlScreen _screen;
    private int _chosen = Nothing;

    // The shape that the settings of the running title name, the one that its start made of it, and where its picture
    // stood then.
    private AspectRatio _title = AspectRatio.Screen;
    private AspectRatio _shape = AspectRatio.Screen;
    private PresetPicture _started = new();

    // What the latest step was made by, so that the next change of the same goes into it.
    private string? _what;

    // Whether the fingers that are down have made their step.
    private bool _hasStepped;

    // What could be redone before the latest step, which comes back when the step turns out to change nothing.
    private (ControlPreset Preset, int Chosen)[] _forgotten = [];

    // The distance of the two fingers when they began, and the size then.
    private double _apart;
    private int _sizeThen;

    /// <summary>Begins to change a preset.</summary>
    /// <param name="preset">The preset.</param>
    public ControlsEditor(ControlPreset preset)
    {
        ArgumentNullException.ThrowIfNull(preset);
        Preset = preset;
        Places = new ControlPlaces(preset, 0, 0);
        MenuButton = PlaceOf(preset.MenuButton);
    }

    private enum Role
    {
        Drag,
        Handle,
        Pinch,
    }

    /// <summary>Raised after a call that changed something here, once for each call.</summary>
    public event EventHandler? Changed;

    /// <summary>Gets the preset as it is now.</summary>
    public ControlPreset Preset { get; private set; }

    /// <summary>Gets where the controls of <see cref="Preset"/> stand on the screen of <see cref="Fit"/>.</summary>
    public ControlPlaces Places { get; private set; }

    /// <summary>Gets where a finger finds the button of the menu among them.</summary>
    public PadRect MenuButton { get; private set; }

    /// <summary>Gets the chosen control's place in the list, or -1.</summary>
    public int Chosen => Math.Max(_chosen, Nothing);

    // The same with a number for whatever else can be chosen, for who only asks whether it is still the same.
    internal int Selection => _chosen;

    /// <summary>Gets whether the button of the menu is chosen.</summary>
    public bool IsMenuButtonChosen => _chosen == TheMenuButton;

    /// <summary>Gets whether the title's picture beside the controls is chosen.</summary>
    public bool IsPictureChosen => _chosen == ThePicture;

    /// <summary>Gets the room of the picture beside the controls, or null while it fills the screen.</summary>
    public PadRect? Picture { get; private set; }

    /// <summary>
    /// Gets the shape, the size and the place of the picture beside the controls, also where the preset leaves them to
    /// the title.
    /// </summary>
    public PictureFrame Frame => PictureFrames.Of(Pixels, _shape, Preset.Picture);

    /// <summary>Gets whether the picture stands in the middle, where it usually stands.</summary>
    public bool IsPictureInItsPlace => Frame == PictureFrames.AtItsPlace(Pixels, _shape, Frame);

    // The one of the shapes of a preset that the picture beside the controls has, which is the title's own only where no
    // preset can name that.
    internal PictureShape ShapeOfThePicture => Frame.Shape == PictureShape.OfTheTitle
        ? PictureFrames.ShapeOf(_shape) ?? PictureShape.OfTheTitle
        : Frame.Shape;

    // Whether the title's own shape is one that no preset can name.
    internal bool IsTitleShapeUnnamed => PictureFrames.ShapeOf(_shape) is null;

    // The size of the monitor that the running game has, and of the one that it would get at its next start.
    internal (PictureArea Now, PictureArea Next) Monitors => (
        PictureArea.OfTheMonitor(Pixels, _shape, _started),
        PictureArea.OfTheMonitor(
            Pixels, PictureFrames.TitleBeside(_title, Preset.Picture), Preset.Picture));

    /// <summary>Gets where what is chosen stands, or null.</summary>
    public ControlPlace? ChosenPlace => _chosen switch
    {
        Nothing => null,
        TheMenuButton => new(
            MenuButton.Center.X,
            MenuButton.Center.Y,
            MenuButtonPlaces.Drawn * Preset.MenuButton.Size / 100,
            MenuButtonPlaces.Drawn * Preset.MenuButton.Size / 100,
            IsRound: true),
        ThePicture => PlaceOf(Picture!.Value),
        _ => Places.All[_chosen],
    };

    /// <summary>Gets the lines around what is chosen, or null.</summary>
    public PadRect? Outline => ChosenPlace is { } place
        ? Grown(place.Rect, IsPictureChosen ? -InsideThePicture : Beside)
        : null;

    /// <summary>Gets whether the chosen control lies on another one.</summary>
    public bool IsCrowded => Chosen >= 0 && LiesOnAnother(Places.All[Chosen], Preset.Controls[Chosen].Face, Chosen);

    /// <summary>Gets whether a finger is on what is chosen or on its handle.</summary>
    public bool IsTouched => _fingers.Count > 0;

    /// <summary>Gets the lines that what is dragged stands on, while a finger drags; else none.</summary>
    public IReadOnlyList<ControlGuide> Guides => _guides;

    /// <summary>Gets the dot that a finger drags for the size of what is chosen, or null.</summary>
    public (double X, double Y)? Handle => Outline is not { } around ? null
        : !IsPictureChosen ? (around.Right, around.Bottom)
        : (Math.Min(around.Right, _screen.Width - _screen.Right - InsideTheSafeArea),
            Math.Min(around.Bottom, _screen.Height - _screen.Bottom - InsideTheSafeArea));

    /// <summary>Gets whether there is a step to undo.</summary>
    public bool CanUndo => _undo.Count > 0;

    /// <summary>Gets whether there is an undone step to do again.</summary>
    public bool CanRedo => _redo.Count > 0;

    /// <summary>Gets whether the preset has room for another control.</summary>
    public bool CanAdd => Preset.Controls.Count < ControlPresetRules.MaxControls;

    /// <summary>Takes the screen that the controls stand on.</summary>
    /// <param name="width">The width of the screen in points.</param>
    /// <param name="height">Its height.</param>
    /// <param name="left">How far the safe area begins from the left edge.</param>
    /// <param name="top">How far it begins from the upper edge.</param>
    /// <param name="right">How far it ends from the right edge.</param>
    /// <param name="bottom">How far it ends from the lower edge.</param>
    public void Fit(double width, double height, double left, double top, double right, double bottom) => Tell(() =>
    {
        _screen = new(width, height, left, top, right, bottom);
        Place();
    });

    // Takes what a game is running with, which says where its picture is: the shape of the title's settings, and the
    // picture of the preset that it started with.
    internal void TakeGame(AspectRatio title, PresetPicture started) => Tell(() =>
    {
        (_title, _shape, _started) = (title, PictureFrames.TitleBeside(title, started), started);
        Place();
    });

    /// <summary>Begins anew with a preset: no steps, no choice, no fingers.</summary>
    /// <param name="preset">The preset.</param>
    public void Take(ControlPreset preset)
    {
        ArgumentNullException.ThrowIfNull(preset);
        Tell(() =>
        {
            ForgetFingers();
            _undo.Clear();
            _redo.Clear();
            _what = null;
            _chosen = Nothing;
            Preset = preset;
            Place();
        });
    }

    /// <summary>Takes a finger that touches the screen.</summary>
    /// <param name="finger">The finger, for as long as it is down.</param>
    /// <param name="x">Its place from the left edge, in points.</param>
    /// <param name="y">Its place from the upper edge.</param>
    public void Began(long finger, double x, double y) => Tell(() =>
    {
        if (Find(finger) is not null)
        {
            return;
        }

        _what = null;
        var down = new Finger(finger, x, y);
        if (_fingers.Count == 0 && IsOnTheHandle(x, y))
        {
            down.Role = Role.Handle;
            Grip(down);
        }
        else if (_fingers is [{ Role: Role.Drag } first])
        {
            first.Role = down.Role = Role.Pinch;
            _apart = Math.Max(LeastApart, Distance(first.X, first.Y, x, y));
            _sizeThen = SizeOfTheChosen;
            _guides = [];
        }
        else if (_fingers.Count == 0)
        {
            _chosen = ThingAt(x, y);
            if (_chosen == Nothing)
            {
                return;
            }

            Grip(down);
        }
        else
        {
            return;
        }

        _fingers.Add(down);
    });

    /// <summary>Takes a finger that moved.</summary>
    /// <param name="finger">The finger.</param>
    /// <param name="x">Its place from the left edge, in points.</param>
    /// <param name="y">Its place from the upper edge.</param>
    public void Moved(long finger, double x, double y) => Tell(() =>
    {
        if (Find(finger) is not { } moved)
        {
            return;
        }

        (moved.X, moved.Y) = (x, y);
        switch (moved.Role)
        {
            case Role.Drag:
                Drag(moved);
                break;
            case Role.Handle:
                SizeByHandle(moved);
                break;
            default:
                var apart = Distance(_fingers[0].X, _fingers[0].Y, _fingers[1].X, _fingers[1].Y);
                SizeChosen(_sizeThen * Math.Max(LeastApart, apart) / _apart);
                break;
        }
    });

    /// <summary>Takes a finger that was lifted, or that iOS took back.</summary>
    /// <param name="finger">The finger.</param>
    public void Ended(long finger) => Tell(() =>
    {
        if (Find(finger) is not { } ended)
        {
            return;
        }

        _fingers.Remove(ended);
        _guides = [];
        if (_fingers is [{ Role: Role.Pinch } left])
        {
            // It drags on from where it is, so that the control does not jump.
            (left.Role, left.StartX, left.StartY, left.IsDragging) = (Role.Drag, left.X, left.Y, true);
            Grip(left);
        }
        else if (_fingers.Count == 0)
        {
            ForgetFingers();
        }
    });

    /// <summary>Forgets all fingers.</summary>
    public void LetGo() => Tell(ForgetFingers);

    /// <summary>Chooses a control.</summary>
    /// <param name="control">Its place in the list, or -1 for none. A number outside the list is none.</param>
    public void Choose(int control) => Tell(() =>
        Select((uint)control < (uint)Preset.Controls.Count ? control : Nothing));

    /// <summary>Chooses the button of the menu.</summary>
    public void ChooseMenuButton() => Tell(() => Select(TheMenuButton));

    /// <summary>Chooses the picture beside the controls. While it fills the screen that is nothing.</summary>
    public void ChoosePicture() => Tell(() => Select(Picture is null ? Nothing : ThePicture));

    /// <summary>Gives the picture beside the controls another size. Sizes that follow each other are one step.</summary>
    /// <param name="size">The size in percent of the largest picture of its shape.</param>
    public void SizePicture(int size) => ChangeFrame(
        "picture size", frame => PictureFrames.Sized(Pixels, _shape, frame, size));

    /// <summary>
    /// Gives it another shape. The one that the title has by itself is left to the title, so that a preset does not
    /// stand in the way of the title's own setting.
    /// </summary>
    /// <param name="shape">The shape.</param>
    public void ShapePicture(PictureShape shape)
    {
        _what = null;
        ChangeFrame("picture shape", frame => PictureFrames.Shaped(
            Pixels, _shape, frame, shape == PictureFrames.ShapeOf(_shape) ? PictureShape.OfTheTitle : shape));
        _what = null;
    }

    /// <summary>Puts it back in the middle, with its shape and its size.</summary>
    public void PutPictureBack()
    {
        _what = null;
        ChangeFrame("picture back", frame => PictureFrames.AtItsPlace(Pixels, _shape, frame));
        _what = null;
    }

    /// <summary>Changes the preset. Changes of the same thing that follow each other are one step.</summary>
    /// <param name="what">What is changed.</param>
    /// <param name="change">Gives the changed preset.</param>
    public void Change(string what, Func<ControlPreset, ControlPreset> change)
    {
        ArgumentNullException.ThrowIfNull(what);
        ArgumentNullException.ThrowIfNull(change);
        Tell(() => Commit(what, change(Preset), _chosen));
    }

    /// <summary>Changes the chosen control, if there is one.</summary>
    /// <param name="what">What is changed.</param>
    /// <param name="change">Gives the changed control.</param>
    public void ChangeChosen(string what, Func<PresetControl, PresetControl> change)
    {
        ArgumentNullException.ThrowIfNull(what);
        ArgumentNullException.ThrowIfNull(change);
        if (Chosen >= 0)
        {
            Change(what, preset => With(preset, Chosen, change(preset.Controls[Chosen])));
        }
    }

    /// <summary>
    /// Adds a control with its own action and chooses it. It goes to the place nearest to the middle of the screen
    /// where it lies on no other control.
    /// </summary>
    /// <param name="face">Its face, one of the preset's kind.</param>
    public void Add(ControlFace face) => Add(face, face.OwnAction());

    // The same with something else to send, and with a change of the preset that goes into the same step.
    internal void Add(ControlFace face, ControlAction action, Func<ControlPreset, ControlPreset>? first = null) =>
        Tell(() =>
        {
            if (CanAdd && Enum.IsDefined(face) && face.BelongsTo(Preset.Kind))
            {
                var control = FreePlaceFor(new(face, ControlAnchor.BottomMiddle, 0, 0, action));
                var next = first?.Invoke(Preset) ?? Preset;
                Commit(null, next with { Controls = [.. next.Controls, control] }, next.Controls.Count);
            }
        });

    /// <summary>Copies the chosen control beside itself and chooses the copy, which lies above all others.</summary>
    public void Duplicate() => Tell(() =>
    {
        if (Chosen < 0 || !CanAdd)
        {
            return;
        }

        var place = Places.All[Chosen];
        var (x, y) = (place.X + Step, place.Y + Step);
        var kept = _screen.Keep(x, y, place.Width, place.Height);
        x = kept.X == x ? x : place.X - Step;
        y = kept.Y == y ? y : place.Y - Step;
        var copy = _screen.Put(Preset.Controls[Chosen], x, y);
        Commit(null, Preset with { Controls = [.. Preset.Controls, copy] }, Preset.Controls.Count);
    });

    /// <summary>Takes the chosen control away.</summary>
    public void Remove() => Tell(() =>
    {
        if (Chosen >= 0)
        {
            Commit(null, Preset with { Controls = [.. Preset.Controls.Where((_, at) => at != Chosen)] }, Nothing);
        }
    });

    /// <summary>Lets every control change sides, and the button of the menu too where the user has put it.</summary>
    public void Mirror() => Tell(() => Commit(
        null,
        Preset with
        {
            Controls = [.. Preset.Controls.Select(Mirrored)],
            MenuButton = Preset.MenuButton with
            {
                Spot = Preset.MenuButton.Spot is { } spot ? Mirrored(spot) : null,
            },
        },
        _chosen));

    /// <summary>Brings back the preset and the choice as they were before the latest step.</summary>
    public void Undo() => Tell(() => Travel(_undo, _redo));

    /// <summary>Does the latest undone step again.</summary>
    public void Redo() => Tell(() => Travel(_redo, _undo));

    // Ends the step of the latest change, so that the next one is a step of its own.
    internal void EndStep() => _what = null;

    // Whether two presets hold the same. The records' own comparison takes lists for different that hold the same.
    internal static bool Same(ControlPreset one, ControlPreset other) =>
        ReferenceEquals(one, other)
        || (one with { Controls = [], Macros = [] } == other with { Controls = [], Macros = [] }
            && one.Controls.SequenceEqual(other.Controls)
            && one.Macros.Count == other.Macros.Count
            && one.Macros.Zip(other.Macros).All(pair => pair.First.Name == pair.Second.Name
                && pair.First.Play == pair.Second.Play
                && pair.First.Steps.SequenceEqual(pair.Second.Steps)));

    private static ControlPreset With(ControlPreset preset, int at, PresetControl control) =>
        preset with { Controls = [.. preset.Controls.Select((one, index) => index == at ? control : one)] };

    private static PresetControl Mirrored(PresetControl control)
    {
        var spot = Mirrored(new ControlSpot(control.Anchor, control.X, control.Y));
        return control with { Anchor = spot.Anchor, X = spot.X };
    }

    private static ControlSpot Mirrored(ControlSpot spot) => spot.Anchor switch
    {
        ControlAnchor.BottomLeft => spot with { Anchor = ControlAnchor.BottomRight },
        ControlAnchor.BottomRight => spot with { Anchor = ControlAnchor.BottomLeft },
        ControlAnchor.TopLeft => spot with { Anchor = ControlAnchor.TopRight },
        ControlAnchor.TopRight => spot with { Anchor = ControlAnchor.TopLeft },
        _ => spot with { X = -spot.X },
    };

    private static double Distance(double x, double y, double toX, double toY) =>
        Math.Sqrt(((x - toX) * (x - toX)) + ((y - toY) * (y - toY)));

    private static ControlPlace PlaceOf(PadRect room) =>
        new(room.Center.X, room.Center.Y, room.Width, room.Height, IsRound: false);

    private static PadRect Grown(PadRect rect, double by) =>
        new(rect.Left - by, rect.Top - by, rect.Width + (2 * by), rect.Height + (2 * by));

    private static PadRect InPoints(PictureArea area) => new(
        area.X / PixelsOfAPoint, area.Y / PixelsOfAPoint, area.Width / PixelsOfAPoint, area.Height / PixelsOfAPoint);

    private ScreenPixels Pixels => ScreenPixels.Of(_screen.Width, _screen.Height, PixelsOfAPoint);

    private Finger? Find(long id) => _fingers.Find(finger => finger.Id == id);

    private void Place()
    {
        Places = new ControlPlaces(
            Preset, _screen.Width, _screen.Height, _screen.Left, _screen.Top, _screen.Right, _screen.Bottom);
        MenuButton = PlaceOf(Preset.MenuButton);
        Picture = Preset.Picture.IsBesideControls && Pixels.IsKnown
            ? InPoints(PictureArea.Of(Pixels, _shape, Preset.Picture, _started).Room)
            : null;
        if (IsPictureChosen && Picture is null)
        {
            _chosen = Nothing;
        }
    }

    private void ChangeFrame(string what, Func<PictureFrame, PictureFrame> change)
    {
        if (Picture is not null)
        {
            Change(what, _ => InFrame(change(Frame), goesOn: what == _what));
        }
    }

    // The preset with its picture in that frame. A picture that is back where the step found it is written as it was then:
    // without a frame it goes with the shape of every title, and an app from before can read the preset.
    private ControlPreset InFrame(PictureFrame frame, bool goesOn)
    {
        var begun = goesOn ? _undo[^1].Preset.Picture : Preset.Picture;
        return Preset with
        {
            Picture = frame == PictureFrames.Of(Pixels, _shape, begun)
                ? begun
                : Preset.Picture with { Size = 100, Frame = frame },
        };
    }

    // Where the button would stand among the controls as they are.
    private PadRect PlaceOf(PresetMenuButton button) => MenuButtonPlaces.Of(
        Places, button, areShown: true, isAbovePicture: Preset.Picture.IsBesideControls);

    private void Select(int thing)
    {
        if (thing != _chosen)
        {
            ForgetFingers();
            _what = null;
            _chosen = thing;
        }
    }

    // What a finger means. The button of the menu lies above the controls and gives way to them, so a finger on it
    // means it, and the picture lies below all of them.
    private int ThingAt(double x, double y)
    {
        if (MenuButton.Contains(x, y))
        {
            return TheMenuButton;
        }

        var control = Places.At(x, y);
        return control < 0 && Picture is { } picture && picture.Contains(x, y) ? ThePicture : control;
    }

    // Raises the event once if the call changed anything that can be seen from outside.
    private void Tell(Action call)
    {
        var (preset, chosen, screen, guides) = (Preset, _chosen, _screen, _guides);
        var (undo, redo, touched) = (CanUndo, CanRedo, IsTouched);
        call();
        if (!Same(preset, Preset) || chosen != _chosen || screen != _screen || !guides.SequenceEqual(_guides)
            || (undo, redo, touched) != (CanUndo, CanRedo, IsTouched))
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    // A change from outside the fingers. One that changes nothing or breaks a limit is none.
    private void Commit(string? what, ControlPreset next, int chosen)
    {
        ArgumentNullException.ThrowIfNull(next);
        next = WithAMouseThatFits(Preset, next);
        if (Same(Preset, next) || ControlPresetRules.BrokenBy(next) is not null)
        {
            return;
        }

        ForgetFingers();
        if (what is null || what != _what)
        {
            Remember();
        }

        _what = what;
        Preset = next;
        _chosen = chosen < next.Controls.Count ? chosen : Nothing;
        Place();
        DropEmptyStep();
    }

    // A preset that sends a gamepad alone has a switch for the mouse instead of the mouse turned off. Where a change of
    // what is sent leaves such a preset behind, the mouse goes to the finger again in the same step.
    private static ControlPreset WithAMouseThatFits(ControlPreset before, ControlPreset next) =>
        next.Mouse == before.Mouse && next.Mouse.Movement == MouseMovement.Off && next.SendsGamepadAlone
            ? next with { Mouse = next.Mouse.With(MouseMovement.Direct) }
            : next;

    private void Remember()
    {
        _forgotten = [.. _redo];
        _redo.Clear();
        _undo.Add((Preset, _chosen));
        if (_undo.Count > MostSteps)
        {
            _undo.RemoveAt(0);
        }
    }

    // A step that ended where it began is none.
    private void DropEmptyStep()
    {
        if (_undo.Count > 0 && Same(_undo[^1].Preset, Preset))
        {
            _undo.RemoveAt(_undo.Count - 1);
            _redo.AddRange(_forgotten);
            _forgotten = [];
            _what = null;
        }
    }

    private void Travel(List<(ControlPreset Preset, int Chosen)> from, List<(ControlPreset Preset, int Chosen)> to)
    {
        ForgetFingers();
        _what = null;
        if (from.Count == 0)
        {
            return;
        }

        var (preset, chosen) = from[^1];
        from.RemoveAt(from.Count - 1);
        to.Add((Preset, _chosen));
        Preset = preset;
        _chosen = chosen < preset.Controls.Count ? chosen : Nothing;
        Place();
    }

    private void ForgetFingers()
    {
        _fingers.Clear();
        _guides = [];
        if (_hasStepped)
        {
            _hasStepped = false;
            DropEmptyStep();
        }
    }

    // What the fingers change. All of it, from the first finger down to the last one up, is one step.
    private void ChangeByFinger(ControlPreset next)
    {
        if (Same(Preset, next) || ControlPresetRules.BrokenBy(next) is not null)
        {
            return;
        }

        if (!_hasStepped)
        {
            Remember();
            _hasStepped = true;
        }

        Preset = next;
        Place();
    }

    // What a finger counts from: all as it is now.
    private void Grip(Finger finger)
    {
        finger.Preset = Preset;
        finger.Place = ChosenPlace!.Value;
        finger.Size = SizeOfTheChosen;
    }

    private int SizeOfTheChosen => _chosen switch
    {
        TheMenuButton => Preset.MenuButton.Size,
        ThePicture => Frame.Size,
        _ => Preset.Controls[_chosen].Size,
    };

    private void SizeChosen(double size)
    {
        if (IsPictureChosen)
        {
            var sized = PictureFrames.Sized(
                Pixels, _shape, Frame, within(ControlPresetRules.MinFrameSize, ControlPresetRules.MaxFrameSize));
            ChangeByFinger(InFrame(sized, _hasStepped));
            return;
        }

        ChangeByFinger(IsMenuButtonChosen
            ? Preset with
            {
                MenuButton = Preset.MenuButton with
                {
                    Size = within(ControlPresetRules.MinMenuButtonSize, ControlPresetRules.MaxMenuButtonSize),
                },
            }
            : With(Preset, Chosen, Preset.Controls[Chosen] with { Size = within(MinSizeOfOne, MaxSizeOfOne) }));

        int within(int least, int most) =>
            (int)Math.Clamp(Math.Round(size, MidpointRounding.AwayFromZero), least, most);
    }

    // The handle of a small control reaches past the middle of the control. A finger that is nearer to that means the
    // control, which could not be dragged otherwise.
    private bool IsOnTheHandle(double x, double y) =>
        Handle is { } handle
        && ChosenPlace is { } place
        && Distance(x, y, handle.X, handle.Y) is var away
        && away <= ReachOfTheHandle
        && away < Distance(x, y, place.X, place.Y);

    private void SizeByHandle(Finger finger)
    {
        var place = finger.Place;
        var (across, down) = ((place.Width / 2) + Beside, (place.Height / 2) + Beside);

        // Nearer to the handle than to the middle, a finger begins at half of the way or further out.
        SizeChosen(finger.Size * reach(finger.X, finger.Y) / reach(finger.StartX, finger.StartY));

        double reach(double x, double y) => Math.Max(Math.Abs(x - place.X) / across, Math.Abs(y - place.Y) / down);
    }

    private void Drag(Finger finger)
    {
        if (!finger.IsDragging && Distance(finger.X, finger.Y, finger.StartX, finger.StartY) < LeastDrag)
        {
            return;
        }

        finger.IsDragging = true;
        if (IsPictureChosen)
        {
            DragPicture(finger);
            return;
        }

        var place = finger.Place;
        var wanted = _screen.Keep(
            place.X + finger.X - finger.StartX, place.Y + finger.Y - finger.StartY, place.Width, place.Height);
        var others = Places.All.Where((_, at) => at != _chosen).ToList();
        var lineAcross = Nearest(wanted.X, [_screen.Middle, .. others.Select(other => other.X)]);
        var lineDown = Nearest(wanted.Y, others.Select(other => other.Y));
        var (x, y) = _screen.Keep(lineAcross ?? wanted.X, lineDown ?? wanted.Y, place.Width, place.Height);
        if (IsMenuButtonChosen)
        {
            // It gives way to the controls under the finger too, and what is written is where it stands then.
            (x, y) = PlaceOf(Preset.MenuButton with { Spot = _screen.SpotAt(x, y) }).Center;
        }

        // A line that cannot be reached without leaving the screen, or without lying on a control, is none.
        List<ControlGuide> guides = [];
        if (lineAcross is { } across && Math.Abs(across - x) <= SamePlace)
        {
            guides.Add(new(true, across));
        }

        if (lineDown is { } down && Math.Abs(down - y) <= SamePlace)
        {
            guides.Add(new(false, down));
        }

        _guides = [.. guides];

        // Back where it began, it is written as it was.
        ChangeByFinger(Math.Abs(x - place.X) < SamePlace && Math.Abs(y - place.Y) < SamePlace ? finger.Preset
            : IsMenuButtonChosen
                ? Preset with { MenuButton = Preset.MenuButton with { Spot = _screen.SpotAt(x, y) } }
            : With(Preset, Chosen, _screen.Put(Preset.Controls[Chosen], x, y)));
    }

    // The picture stays on the screen, and stops where its middle is that of the screen.
    private void DragPicture(Finger finger)
    {
        var frame = PictureFrames.Of(Pixels, _shape, finger.Preset.Picture);
        var room = InPoints(PictureFrames.Place(Pixels, _shape, frame));
        var (middleX, middleY) = (_screen.Width / 2, _screen.Height / 2);
        var (x, y) = (
            room.Center.X + finger.X - finger.StartX,
            room.Center.Y + finger.Y - finger.StartY);
        var (isAcross, isDown) = (Math.Abs(x - middleX) <= SnapWithin, Math.Abs(y - middleY) <= SnapWithin);
        var moved = PictureFrames.At(
            Pixels,
            _shape,
            frame,
            ((isAcross ? middleX : x) - (room.Width / 2)) * PixelsOfAPoint,
            ((isDown ? middleY : y) - (room.Height / 2)) * PixelsOfAPoint);
        _guides =
        [
            .. isAcross ? [new ControlGuide(true, middleX)] : Array.Empty<ControlGuide>(),
            .. isDown ? [new ControlGuide(false, middleY)] : Array.Empty<ControlGuide>(),
        ];
        ChangeByFinger(InFrame(moved, _hasStepped));
    }

    private static double? Nearest(double at, IEnumerable<double> lines) => lines
        .Where(line => Math.Abs(line - at) <= SnapWithin)
        .Select(line => (double?)line)
        .MinBy(line => Math.Abs(line!.Value - at));

    private bool LiesOnAnother(ControlPlace place, ControlFace face, int self)
    {
        for (var at = 0; at < Places.All.Count; at++)
        {
            if (at != self && LieOnEachOther(place, face, Places.All[at], Preset.Controls[at].Face))
            {
                return true;
            }
        }

        return false;
    }

    private static bool LieOnEachOther(
        ControlPlace one, ControlFace oneFace, ControlPlace other, ControlFace otherFace)
    {
        var (first, second) = (oneFace.IsStick() ? SolidStick : Solid, otherFace.IsStick() ? SolidStick : Solid);
        if (one.IsRound && other.IsRound)
        {
            return Distance(one.X, one.Y, other.X, other.Y) < ((one.Width * first) + (other.Width * second)) / 2;
        }

        return Math.Abs(one.X - other.X) < ((one.Width * first) + (other.Width * second)) / 2
            && Math.Abs(one.Y - other.Y) < ((one.Height * first) + (other.Height * second)) / 2;
    }

    // Tries the places of a grid around the middle of the screen, the nearest first.
    private PresetControl FreePlaceFor(PresetControl control)
    {
        var (middleX, middleY) = (_screen.Middle, _screen.Height / 2);
        var size = _screen.Place(Preset, control);
        var (columns, rows) = ((int)(_screen.Width / Step) + 1, (int)(_screen.Height / Step) + 1);
        var grid =
            from row in Enumerable.Range(-rows, (2 * rows) + 1)
            from column in Enumerable.Range(-columns, (2 * columns) + 1)
            orderby (row * row) + (column * column), row, column
            select (X: middleX + (column * Step), Y: middleY + (row * Step));
        foreach (var (x, y) in grid)
        {
            if (_screen.Keep(x, y, size.Width, size.Height) != (x, y))
            {
                continue;
            }

            var put = _screen.Put(control, x, y);
            if (!LiesOnAnother(_screen.Place(Preset, put), put.Face, -1))
            {
                return put;
            }
        }

        return _screen.Put(control, middleX, middleY);
    }

    private sealed class Finger(long id, double x, double y)
    {
        public long Id { get; } = id;

        public Role Role { get; set; }

        public double StartX { get; set; } = x;

        public double StartY { get; set; } = y;

        public double X { get; set; } = x;

        public double Y { get; set; } = y;

        // The preset, and the place and the size of what is chosen, when the finger began to count from them.
        public ControlPreset Preset { get; set; } = null!;

        public ControlPlace Place { get; set; }

        public int Size { get; set; }

        // Whether it has moved far enough to drag.
        public bool IsDragging { get; set; }
    }
}
