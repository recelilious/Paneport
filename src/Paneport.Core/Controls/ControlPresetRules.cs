// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Buffers;
using System.Globalization;
using System.Text;

namespace Paneport.Core.Controls;

// The limits of a preset (C-0008 section 7). Whatever reads or keeps one checks them, so that the code that plays a
// preset meets no other.
internal static class ControlPresetRules
{
    public const int MaxControls = 40;
    public const int MaxMacros = 8;
    public const int MaxSteps = 32;
    public const int MaxNameLength = 20;
    public const int MaxLabelLength = 5;
    public const int MaxMacroNameLength = 10;
    public const int MinSize = 50;
    public const int MaxSize = 150;
    public const int MinPictureSize = 80;
    public const int MaxPictureSize = 120;
    public const int MinStrength = 0;
    public const int MaxStrength = 100;
    public const int MinSpeed = 5;
    public const int MaxSpeed = 100;
    public const int MaxRunMilliseconds = 10_000;

    // A key stays down and up for at least this long, so that a game that looks 24 times a second sees it.
    public const int ShortestPressMilliseconds = 50;

    private const int EmojiJoiner = 0x200D;

    // The first limit that the preset breaks, in words that hold none of its own, or null.
    public static string? BrokenBy(ControlPreset preset) => Limits(preset).FirstOrDefault(limit => !limit.Holds).What;

    private static IEnumerable<(bool Holds, string What)> Limits(ControlPreset preset)
    {
        yield return (Enum.IsDefined(preset.Kind), "the kind");
        yield return (AreWords(preset.Name, MaxNameLength), "the name");
        yield return (preset.Picture.Size is >= MinPictureSize and <= MaxPictureSize, "the size of the picture");
        yield return (Enum.IsDefined(preset.Picture.Border), "the border of the picture");
        yield return (preset.Size is >= MinSize and <= MaxSize, "the size of all controls");
        yield return (preset.Strength is >= MinStrength and <= MaxStrength, "the strength of all controls");
        yield return (preset.Mouse.ClicksFit, "the clicks of the mouse");
        yield return (preset.Mouse.Speed is >= MinSpeed and <= MaxSpeed, "the speed of the mouse");

        // There the user has a switch for it, and two that say the same could say different things.
        yield return (
            preset.Mouse.Movement != MouseMovement.Off || !preset.SendsGamepadAlone,
            "the mouse turned off beside a gamepad alone");

        foreach (var stick in new[] { preset.LeftStick, preset.RightStick })
        {
            yield return (IsCurve(stick.Curve), "the curve of a stick");
            yield return (
                stick.DeadZone is { Inner: >= 0 and <= 40, Outer: >= 60 and <= 100, Start: >= 0 and <= 40 },
                "the dead zone of a stick");
        }

        yield return (preset.Controls.Count <= MaxControls, "the number of controls");
        foreach (var control in preset.Controls)
        {
            yield return (
                Enum.IsDefined(control.Face) && control.Face.BelongsTo(preset.Kind), "the face of a control");
            yield return (
                Enum.IsDefined(control.Anchor) && control.X is >= -512 and <= 511 && control.Y is >= 0 and <= 511,
                "the place of a control");
            yield return (control.Size is >= 50 and <= 200, "the size of a control");
            yield return (control.Strength is null or (>= 0 and <= 100), "the strength of a control");
            yield return (control.Label is null || AreWords(control.Label, MaxLabelLength), "the word on a control");
            yield return (Fits(control, preset), "the action of a control");
            yield return (
                Enum.IsDefined(control.Press) && (control.Press == PressMode.Hold || control.Action.CanBeHeld),
                "the press of a control");
            yield return (
                control.EdgeAction == ControlAction.None
                    || (control.Action.Kind == ControlActionKind.DirectionKeys && control.Face.IsStick()
                        && control.EdgeAction is { IsKnown: true, CanBeHeld: true }),
                "the action at the edge of a stick");
        }

        yield return (preset.Macros.Count <= MaxMacros, "the number of macros");
        foreach (var macro in preset.Macros)
        {
            yield return (AreWords(macro.Name, MaxMacroNameLength), "the name of a macro");
            yield return (Enum.IsDefined(macro.Play), "how often a macro runs");
            yield return (macro.Steps.Count <= MaxSteps, "the number of steps of a macro");
            yield return (macro.Steps.All(IsStep), "a step of a macro");
            yield return (macro.Steps.Sum(LongestTimeOf) <= MaxRunMilliseconds, "the time of a macro");
        }
    }

    private static bool Fits(PresetControl control, ControlPreset preset) =>
        control.Action.IsKnown
        && (control.Action.Gesture is not { } gesture || gesture == control.Face.Gesture())
        && (control.Action.Kind != ControlActionKind.Macro || control.Action.Value < preset.Macros.Count);

    // The points keep apart, and the curve never falls.
    private static bool IsCurve(StickCurve curve) =>
        curve.X1 >= 5 && curve.X2 >= curve.X1 + 10 && curve.X2 <= 95
        && curve.Y1 >= 0 && curve.Y2 >= curve.Y1 && curve.Y2 <= 100;

    private static bool IsStep(MacroStep step) => step.Kind switch
    {
        MacroStepKind.Wait => step.Action == ControlAction.None && step.Milliseconds is >= 10 and <= 5000,
        MacroStepKind.Tap or MacroStepKind.Down or MacroStepKind.Up =>
            step.Action is { IsKnown: true, CanBeHeld: true } && step.Milliseconds == 0,
        _ => false,
    };

    // The time that a step takes at most: a press may wait for the pause after the last one of the same key, and what
    // is down at the end of a run stays down for its shortest press.
    private static int LongestTimeOf(MacroStep step) => step.Kind switch
    {
        MacroStepKind.Wait => step.Milliseconds,
        MacroStepKind.Up => ShortestPressMilliseconds,
        _ => 2 * ShortestPressMilliseconds,
    };

    // What a typed word gives: what of it may stand on a control, cut to what fits without tearing a character that
    // is made of several, or null where nothing is left.
    public static string? WordOf(string typed, int maxLength = MaxLabelLength)
    {
        var seen = new StringBuilder();
        foreach (var rune in typed.Trim().EnumerateRunes())
        {
            // Half of a character comes out as the sign for an unknown one.
            if (rune != Rune.ReplacementChar && IsSeen(rune))
            {
                seen.Append(rune.ToString());
            }
        }

        var word = new StringBuilder();
        var parts = StringInfo.GetTextElementEnumerator(seen.ToString());
        while (parts.MoveNext() && word.Length + parts.GetTextElement().Length <= maxLength)
        {
            word.Append(parts.GetTextElement());
        }

        var fits = word.ToString().Trim();
        return fits.Length == 0 ? null : fits;
    }

    // Words that the user chose. A pasted preset shows its own as well, so nothing that a reader cannot see may stand
    // in them or turn the line around. Only what joins the parts of an emoji may.
    private static bool AreWords(string text, int maxLength)
    {
        if (text.Length == 0 || text.Length > maxLength || char.IsWhiteSpace(text[0]) || char.IsWhiteSpace(text[^1]))
        {
            return false;
        }

        for (var at = 0; at < text.Length;)
        {
            if (Rune.DecodeFromUtf16(text.AsSpan(at), out var rune, out var length) != OperationStatus.Done
                || !IsSeen(rune))
            {
                return false;
            }

            at += length;
        }

        return true;
    }

    private static bool IsSeen(Rune rune) => rune.Value == EmojiJoiner || Rune.GetUnicodeCategory(rune) is not
        (UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.LineSeparator
            or UnicodeCategory.ParagraphSeparator);
}
