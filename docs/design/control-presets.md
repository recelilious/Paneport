# Control presets

| Author | Timestamp (UTC) |
|---|---|
| Claude (Anthropic), for the Paneport project | 2026-12-29T05:30Z |

Back to the [design index](README.md).

A control preset says what stands on the screen while a title runs, what each control sends, and what touches on the picture do. This document records what a preset holds, where it is kept, which one a title uses and how it becomes a text, as `src/Paneport.Core/Controls/` has it (stages S8.5.11 and S8.5.12). It applies C-0008 sections 2 and 7 and C-0004 section 4. Where this document and a contract differ, the [contracts](../contracts/README.md) win.

Nothing in a game reads a preset yet. Today's on-screen gamepad and touch mouse stay as [input.md](input.md) sections 8 and 9 have them until the stages from S8.5.13 on take their place.

## 1. What a preset holds

| Type | What it holds |
|---|---|
| `ControlPreset` | The name, the kind, the picture, the size and strength of all controls, the mouse, the feel of both sticks, the controls and the macros |
| `PresetPicture` | Whether the picture fills the screen or stands beside the controls, and then its size and the color around it |
| `PresetMouse` | How a finger on the picture moves the mouse, how it clicks, the speed, and four switches |
| `StickFeel` | Whether the stick's middle is where the finger lands, whether a double tap presses it, its curve and its dead zone |
| `PresetControl` | The face, the place, the action, its own size and strength, a word, how long it holds, and what a stick holds down at its edge |
| `ControlMacro` | A name, how often it runs, and its steps |

- **The kind** is that of the buttons that the user operates, whatever they send. So a control has a **face**, which says how it looks, apart from its **action**, which says what it does. The faces of a gamepad belong to the kind `gamepad`, those of keys and mouse to `keyboardMouse`, and `Blank` to both.
- **A place** counts in points from a corner of the safe area, or from the middle of its upper or lower edge, to the control's own middle. So a control stays under the same thumb on a larger phone. A later control lies above an earlier one.
- **Size and strength.** A control's own size multiplies the size of all controls. Its own strength takes the place of the strength of all controls, and without one it follows that.
- **A curve** goes from nothing to all through two points. **A dead zone** has an inner end, an outer end and the value that the title gets first. Both are numbers. A page shows the name of a curve or dead zone when the numbers are those of `StickCurve` or `StickDeadZone`. A preset never says the name, so a later change of a named one changes no preset.

An action is one of these (`ControlAction`):

| Sort | What it can be |
|---|---|
| None | Nothing |
| Gamepad (`PadPart`) | Each button, trigger and stick, the whole d-pad, and each of its four directions alone |
| Key | A key of `InputNames`, by its usage on the HID page 7 |
| Mouse (`MousePart`) | Five buttons, a notch up or down, the wheel, the motion |
| Direction keys (`DirectionKeys`) | W, A, S and D, the arrow keys, or 1 to 4 |
| App (`AppControl`) | The app's keyboard, another preset, the menu |
| Macro | One of the preset's own, by its place in the list |

## 2. Limits

`ControlPresetRules` holds the limits. Whatever makes, reads or keeps a preset goes through them, so the code that plays one meets no other. It names the first limit that is broken, in words that hold nothing of the preset.

| What | Range |
|---|---|
| Controls, macros, steps of a macro | At most 40, 8 and 32 |
| Name of a preset, word on a control, name of a macro | 1 to 20, 5 and 10 UTF-16 units |
| Size of all controls, of one control, of the picture beside the controls | 50 to 150, 50 to 200, 80 to 120 percent |
| Strength | 0 to 100 percent. At 0 a control is not seen and still works |
| Place | -512 to 511 points across, 0 to 511 from the edge |
| Speed of the mouse | 5 to 100 |
| Curve | X from 5 to 95, at least 10 between the two points; Y from 0 to 100, never falling |
| Dead zone | Inner end 0 to 40, outer end 60 to 100, first value 0 to 40 |
| A wait in a macro | 10 to 5000 ms |
| One run of a macro | At most 10 seconds |

The rules beyond the ranges:

- **A face takes only what a finger can do on it.** A button is pressed, a stick and the d-pad are pushed in a direction, the wheel is turned, and each action fits one of these three. "Nothing" fits all.
- **Only what the title sees go down and up** can be locked or repeated, or be a step of a macro: a button or direction of the gamepad, a key, a button of the mouse, a notch. A macro starts no other macro and opens nothing of the app.
- **What a stick holds down at its edge** is for a stick that sends direction keys, such as Shift to run.
- **Ways to click.** With the pointer at the finger, the halves of the screen do not say which button is meant. While a finger turns the view, the other thumb is on the screen as well, so only a tap or the controls click. A mouse that is off clicks by the controls alone.
- **The mouse is not off in a preset that sends a gamepad alone.** There the user has the switch `touchMouse`, and two switches for one thing could say different things.
- **The time of a macro** is what it takes at most. A press may have to wait for the pause after the last one, and a key that is still down at the end stays down for its shortest press (C-0008 section 7). So a tap and a press count 100 ms, letting go counts 50 ms, and a wait its own time.
- **Words** have no white space at their ends and hold no control, format or line separator character and no half of a surrogate pair. A pasted preset shows its words as well, and nothing in them may be hidden or turn a line around. Only the character that joins the parts of an emoji is allowed.

`ControlPreset.SendsGamepadAlone` says whether the title gets the gamepad and nothing else. It looks at every control, at what a stick holds down at its edge, and at the steps of the macros that a control starts. What only the app does counts for nothing.

## 3. The presets that the app ships

| Name | Kind | What it is |
|---|---|---|
| `full-screen` | `gamepad` | The gamepad over the whole picture. It is used where nothing else is set |
| `beside-picture` | `gamepad` | The gamepad beside a smaller picture |
| `to-keyboard-mouse` | `gamepad` | The same buttons, which send W, A, S and D, keys and the mouse |
| `direct` | `keyboardMouse` | The pointer goes where the finger taps; Esc, Tab, Shift, Ctrl, Space, two mouse buttons and the wheel. It is used where nothing else is set |
| `trackpad` | `keyboardMouse` | The picture is a trackpad, and the number of fingers says which button clicks |
| `halves` | `keyboardMouse` | The picture is a trackpad, and the half of the screen says which button clicks |
| `shooter` | `keyboardMouse` | A stick that walks and runs at its edge, keys and mouse buttons with words, a finger that turns the view, and one macro |

- `ShippedPresets` makes a preset when it is asked for, because its name and words follow the language of the app. When the user changes one, the words of that moment become a part of the user's own preset.
- **A name that was released stays,** because compatibility files name it. `CompatDatabaseTests.EveryFileInCompatTitlesLoads` holds the repository's own entries to these names, each for its kind.
- Every preset of keys opens the app's keyboard. The menu's button stands in the upper right corner whatever the preset holds, so that corner stays free.

## 4. The user's own presets

`ControlPresetStore` keeps them in `controls/` (C-0004 section 4):

| Whose | File |
|---|---|
| One title's | `controls/<title id>/<id>.txt` |
| Shared by all titles | `controls/shared/<id>.txt`. No title id is `shared` |

- **The id** is `own-` and a time-ordered GUID (version 7). A shipped preset has no such name, so one setting can name either. In ordinal order the ids are the presets in the order in which they were made, which is the order of a list.
- **The file** holds the text of section 7 and a line break. So there is one strict reader and one writer for files and for pasted texts, and the check sum finds a damaged file.
- **Writing.** A temporary file takes the file's place in one step. One operation runs at a time. Nothing is written that breaks a limit.
- **A file that cannot be read** counts as missing and stays where it is, because a newer version of the app may have written it. Nothing writes over it, since a new preset has a new id.
- **Sharing** a preset moves its file and keeps its id, so the title's setting still names it.
- **The log** says that a preset could not be read and why, never its name, its id or what is in it.

## 5. Which preset a title uses

The merged settings (`EffectiveControlPresets`, [compat-db.md](compat-db.md) section 4) hold, for each kind, the names that the layers give, the highest layer first, and `touchMouse`. `TitleControlPresets.FindAsync` takes the first name that has a preset for this title: a shipped one, one of its own or a shared one, of the right kind. A name without one counts as not set (C-0008 section 7): its preset is missing or damaged, belongs to another title or is of the other kind. After the last name comes `full-screen` or `direct`. So there is always one of each kind, and nothing about a preset stops a launch.

`UsedControlPreset.TouchIsMouse` says whether a touch on the picture is the mouse: always, except where the preset turns the mouse off, or where it sends a gamepad alone and `touchMouse` is off. The app's keyboard and controls that are turned off bring the mouse back. That is for the code that shows them.

## 6. When a title is removed

`GameImporter.RemoveAsync` deletes the folder of the title's presets, also those that cannot be read, before it deletes the title's device entry. When something cannot be deleted, the title stays in the library and the removal can be repeated. The question before the removal says that they go, when there are any (`HasOwnControlPresets`).

A Steam title's removal is not the importer's. Its presets stay and apply again when it comes back, so its question does not name them. Shared presets stay in any case.

## 7. A preset as text

`ControlPresetCode` writes and reads the text. A gamepad over the picture takes about 140 characters, the shooter's preset about 230, and the largest preset that the limits allow about 2,300.

**The form.** `PP1-`, then two digits that say how many digits follow, then those digits. A digit is one of `0-9`, `A-Z` and `a-z`, in this order, with the values 0 to 61. The digits behind the first two are one number, the highest digit first. The bytes of that number, the highest first, are:

1. A byte with the value 1, which keeps zeros at the beginning of the rest.
2. The bits of the preset (below), filled up with zeros to a whole byte. Each byte is changed by exclusive or with the highest byte of the next number of a row. The row starts from the check sum, and its next number is `n * 1664525 + 1013904223` modulo 2^32.
3. The CRC-32 of those bytes before they were changed, as ZIP and Ethernet have it, in four bytes.

So another preset gives another text from its beginning on, and the text is copied as one piece. It keeps nothing secret, and the app never calls it encryption.

**The bits**, the highest bit of each number first. "Flag" is one bit, and "option" a flag and, when it is set, the value.

| Part | Bits |
|---|---|
| Kind | 1 |
| Name | 6 for the length in bytes, then UTF-8 |
| Picture | Flag beside the controls; size 7; color 3 |
| Size and strength of all controls | 8 and 7 |
| Mouse | Movement 2; clicks 2; flags long press clicks right, pointer above the finger; speed 7; flags fast goes further, wheel follows the finger |
| Left stick, then right stick | Flags follows the finger, double tap presses; four numbers of the curve, 7 each; three of the dead zone, 7 each |
| Controls | Count 6. Each: face 5; flag that it sends what its face says, else an action; anchor 3; X plus 512 in 10; Y 9; option of a size other than 100, 8; option strength, 7; option word, 4 for the length in bytes, then UTF-8; press 2; option action at the edge |
| Macros | Count 4. Each: name, 5 for the length in bytes, then UTF-8; play 2; count of steps 6. Each step: kind 2; for a wait its milliseconds in 13, else an action |
| An action | Flag key and its usage in 8; else 6: 0 for nothing, 1 to 23 gamepad, 24 to 35 mouse, 36 to 43 direction keys, 44 to 51 app, 52 to 63 macros |

The numbers of an enumeration are the order of its members in the code.

**Reading.** A pasted text comes from anyone.

- At most 4,000 characters are read. The first mark `PP`, a version and `-` in it counts. White space inside is skipped, because messengers break long texts into lines, and so is everything before the mark and behind the last digit.
- Another version than 1 is said to come from a newer app.
- A text is taken in whole or not at all: the count of digits, the check sum, the end of the bits and all limits of section 2 have to be right. Then the preset is written again, and has to give the same text. So one preset has one text, and every part of a text is known.
- `ControlPresetCodeProblem` says why a text gives nothing.

**Changing the form.** Every new part, member of an enumeration or range that needs more bits gets another version in front, and the app goes on reading the old ones. Until a build can hand out a text, the first version may still change. `ControlPresetCodeTests.TheTextsOfTheFirstFormStayAsTheyAre` finds a change that nobody meant.

## 8. Not there yet

- What a touch on a control sends (S8.5.13), and everything that the user sees (S8.5.14 to S8.5.20, and S8.5.10 for the picture beside the controls).
- Nothing writes `controlPresets` yet. The stage that adds the first page for it also lets "Use the defaults for all" in `TitleSettingsViewModel` take it back, and counts it there.
- `touchLayout`, `play.display` and `play.touch` are read until the new controls replace today's. There is no conversion of old values.

## 9. Tests

| What | Tests |
|---|---|
| Every limit at its last value and one beyond it; faces, actions, presses and edges that fit; ways to click; words; what sends a gamepad alone | `ControlPresetRulesTests` |
| The shipped presets within the limits in both languages, their names, and what each kind falls back on | `ShippedPresetsTests` |
| Some 400 random presets, the shipped ones, the largest and one with every action, there and back; two texts that never change; every character changed, left out, doubled and swapped; random digits; whole texts with a part outside the limits; a second text for one preset; words and line breaks around a text | `ControlPresetCodeTests` |
| Own and shared presets, their order, damaged and newer files, a save that fails, sharing, deleting, the log | `ControlPresetStoreTests` |
| The names of the layers, what counts as not set, and when a touch is the mouse | `TitleControlPresetsTests` |
| The field in the settings | `ControlPresetFieldTests`, and the tests that [compat-db.md](compat-db.md) names |
| The removal and its question | `GameImporterTests`, `AddedTitlePageTests`, `SteamTitlePageTests`, `TitleDetailsViewModelTests` |

Not verified on a device: nothing of this has run on an iPhone. The app makes the folder and the store there, and nothing writes a preset before the pages come.

## 10. Sources

C-0008 sections 1, 2, 5 and 7, C-0004 section 4 and C-0001 section 6, and recelilious's request and decisions of 2026-12-28. The usages of the keys are those of [input.md](input.md). CRC-32 is written from its definition, and the constants of the row of numbers are a widely printed pair by D. E. Knuth and H. W. Lewis. The layouts, the look, the words and the form of the text are Paneport's own. No layout, code or program of another product was consulted.
