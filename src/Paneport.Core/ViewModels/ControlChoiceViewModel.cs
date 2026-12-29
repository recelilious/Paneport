// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Paneport.Core.Controls;
using Paneport.Core.Input;
using Paneport.Core.ViewModels.Shelf;

namespace Paneport.Core.ViewModels;

/// <summary>
/// What the panel offers to send: for the chosen control, or for one that is added to a preset of keys and mouse.
/// </summary>
/// <remarks><see cref="ControlsEditorViewModel"/> makes it and tells it what it is for.</remarks>
public sealed partial class ControlChoiceViewModel : ObservableObject
{
    private readonly Action<ControlFace, ControlAction> _choose;
    private readonly Action _changed;
    private readonly Dictionary<(ControlFace, ControlAction), RelayCommand> _commands = [];
    private IReadOnlyList<ControlChoiceGroup> _groups = [];

    // What it is for now: the preset, and the chosen control or null while one is added.
    private ControlPreset? _preset;
    private PresetControl? _control;

    // The one takes what the player chose, the other hears that another group shows.
    internal ControlChoiceViewModel(Action<ControlFace, ControlAction> choose, Action changed)
    {
        _choose = choose;
        _changed = changed;
        Group = new(ControlPresetTexts.SendsRow, [], index =>
        {
            Shown = _groups[index];
            _changed();
        });
    }

    /// <summary>Gets the names of the groups that count, one of which shows.</summary>
    public ChoiceRowViewModel Group { get; }

    /// <summary>Gets whether there is more than one group.</summary>
    [ObservableProperty]
    public partial bool HasGroups { get; private set; }

    /// <summary>Gets the group that shows.</summary>
    [ObservableProperty]
    public partial ControlChoiceGroup Shown { get; private set; }

    /// <summary>Gets the keys of the group, or none where it has none.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<BoardKey> Keys { get; private set; } = [];

    /// <summary>Gets what else the group offers, or none where it offers keys.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<ControlChoice> Choices { get; private set; } = [];

    /// <summary>Gets the key that the chosen control sends now, or null.</summary>
    [ObservableProperty]
    public partial int? ChosenUsage { get; private set; }

    /// <summary>Takes a key that the player tapped.</summary>
    /// <param name="key">The key, one of <see cref="Keys"/>.</param>
    public void Choose(BoardKey key)
    {
        ArgumentNullException.ThrowIfNull(key);
        if (Keys.Contains(key))
        {
            _choose(ControlFace.Key, ControlAction.Key(key.Usages[0]));
        }
    }

    // The page opens: the group of what the control sends shows, or the first one.
    internal void Begin(ControlPreset preset, PresetControl? control)
    {
        var groups = GroupsFor(control);
        var first = control is null || control.Action == ControlAction.None
            ? (preset.Kind == ControlPresetKind.Gamepad ? ControlChoiceGroup.Gamepad : ControlChoiceGroup.Keys)
            : control.Action.Kind switch
            {
                ControlActionKind.Pad => ControlChoiceGroup.Gamepad,
                ControlActionKind.Key when !IsOnTheMainKeys(control.Action.Value) => ControlChoiceGroup.MoreKeys,
                ControlActionKind.Key => ControlChoiceGroup.Keys,
                _ => ControlChoiceGroup.Others,
            };
        Shown = groups.Contains(first) ? first : groups[0];
    }

    // Shows what counts for the control now, or for adding one.
    internal void Show(ControlPreset preset, PresetControl? control)
    {
        (_preset, _control) = (preset, control);
        _groups = GroupsFor(control);
        if (!_groups.Contains(Shown))
        {
            Shown = _groups[0];
        }

        HasGroups = _groups.Count > 1;
        Group.Offer(HasGroups ? [.. _groups.Select(NameOf)] : []);
        Group.Chosen = HasGroups ? _groups.ToList().IndexOf(Shown) : 0;
        Keys = Shown switch
        {
            ControlChoiceGroup.Keys => KeyboardLayout.KeysToChoose(KeyboardPage.Main),
            ControlChoiceGroup.MoreKeys => KeyboardLayout.KeysToChoose(KeyboardPage.More),
            _ => [],
        };
        ChosenUsage = control?.Action is { Kind: ControlActionKind.Key } action ? action.Value : null;
        IReadOnlyList<ControlChoice> choices = [.. Offered().Select(offered => Make(offered.Face, offered.Action))];

        // The same choices keep their list, so that a view builds anew only what changed.
        if (!choices.SequenceEqual(Choices))
        {
            Choices = choices;
        }
    }

    private static bool IsOnTheMainKeys(int usage) =>
        KeyboardLayout.KeysToChoose(KeyboardPage.Main).Any(key => key.Usages[0] == usage);

    // Adding has no gamepad: a preset of a gamepad adds by its faces. A stick and the d-pad have one short list.
    private static IReadOnlyList<ControlChoiceGroup> GroupsFor(PresetControl? control) =>
        control is null ? [ControlChoiceGroup.Keys, ControlChoiceGroup.MoreKeys, ControlChoiceGroup.Others]
        : control.Face.Gesture() == ControlGesture.Press
            ? [ControlChoiceGroup.Gamepad, ControlChoiceGroup.Keys, ControlChoiceGroup.MoreKeys, ControlChoiceGroup.Others]
            : [ControlChoiceGroup.Others];

    private string NameOf(ControlChoiceGroup group) => group switch
    {
        ControlChoiceGroup.Gamepad => ControlPresetTexts.GamepadGroup,
        ControlChoiceGroup.Keys => ControlPresetTexts.KeysGroup,
        ControlChoiceGroup.MoreKeys => ControlPresetTexts.MoreKeysGroup,
        _ => _control is null ? ControlPresetTexts.MouseAndMore : ControlPresetTexts.MouseAndApp,
    };

    // Everything that there is to send, in the order of the lists; the rules say what fits a control.
    private static IEnumerable<ControlAction> Everything() =>
    [
        .. Enum.GetValues<PadPart>().OrderBy(part => part == PadPart.DPad).Select(ControlAction.Pad),
        .. Enum.GetValues<DirectionKeys>().Select(ControlAction.Directions),
        .. Enum.GetValues<MousePart>().Select(ControlAction.Mouse),
        .. Enum.GetValues<AppControl>().Select(ControlAction.App),
        ControlAction.None,
    ];

    private IEnumerable<(ControlFace Face, ControlAction Action)> Offered()
    {
        if (Keys.Count > 0)
        {
            return [];
        }

        if (_control is null)
        {
            return
            [
                .. Enum.GetValues<MousePart>()
                    .Where(part => part <= MousePart.NotchDown)
                    .Select(part => (ControlFace.MouseButton, ControlAction.Mouse(part))),
                (ControlFace.Wheel, ControlAction.Mouse(MousePart.Wheel)),
                (ControlFace.Stick, ControlAction.Directions(DirectionKeys.Wasd)),
                (ControlFace.Blank, ControlAction.None),
            ];
        }

        var gesture = _control.Face.Gesture();
        var isGamepad = Shown == ControlChoiceGroup.Gamepad;
        return Everything()
            .Where(action => action.Gesture is not { } needed || needed == gesture)
            .Where(action => gesture != ControlGesture.Press || (action.Kind == ControlActionKind.Pad) == isGamepad)
            .Select(action => (FaceFor(action, gesture), action));
    }

    // How a list shows an action: as a button of the gamepad or of the mouse, or as a stick that says what it sends.
    private static ControlFace FaceFor(ControlAction action, ControlGesture gesture) =>
        action == ControlAction.None ? ControlFace.Blank
        : gesture == ControlGesture.Direction ? ControlFace.Stick
        : action.Kind switch
        {
            ControlActionKind.Pad when action.Value <= (int)PadPart.Menu => (ControlFace)action.Value,
            ControlActionKind.Mouse => ControlFace.MouseButton,
            _ => ControlFace.Blank,
        };

    private ControlChoice Make(ControlFace face, ControlAction action)
    {
        var preset = _preset!;
        if (!_commands.TryGetValue((face, action), out var command))
        {
            _commands.Add((face, action), command = new RelayCommand(() => _choose(face, action)));
        }

        var shown = new PresetControl(face, ControlAnchor.BottomMiddle, 0, 0, action);
        var look = ControlLook.Of(shown, preset);
        var name = _control is not null ? ControlLook.Sends(shown, preset)
            : face switch
            {
                ControlFace.Stick => ControlPresetTexts.Stick,
                ControlFace.Blank => ControlPresetTexts.EmptyButton,
                _ => ControlLook.Sends(shown, preset),
            };
        return new(action, face, look.Word, look.Sign, name, action == _control?.Action, command);
    }
}
