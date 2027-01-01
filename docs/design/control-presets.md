# Control presets

| Author | Timestamp (UTC) |
|---|---|
| Claude (Anthropic), for the Paneport project | 2026-12-29T11:18Z |

Back to the [design index](README.md).

A control preset says what stands on the screen while a title runs, what each control sends, and what touches on the picture do. This document records what a preset holds, where it is kept, which one a title uses, how it becomes a text, where its controls stand, what a touch on one sends, how they look, and how a player adjusts them. The rules are in `src/Paneport.Core/Controls/`, and `src/Paneport.iOS/Pages/` draws them (stages S8.5.11 to S8.5.20). It applies C-0008 sections 2 and 7 and C-0004 section 4. Where this document and a contract differ, the [contracts](../contracts/README.md) win.

Since S8.5.14 the controls of a title's preset lie over its game. The on-screen gamepad from before, [input.md](input.md) section 8, stays for a comparison that the developer mode offers, until the new controls have shown on the iPhone that they are no slower. What a finger does on the picture is still that document's section 9.

## 1. What a preset holds

| Type | What it holds |
|---|---|
| `ControlPreset` | The name, the kind, the picture, the button of the menu, the size and strength of all controls, the mouse, the feel of both sticks, the controls and the macros |
| `PresetPicture` | Whether the picture fills the screen or stands beside the controls, and then its size, the color around it, and the frame that the user gave it (`PictureFrame`): a shape, a size and a place (section 12) |
| `PresetMenuButton` | Where the button of the menu stands, if the user has put it somewhere, its size and its strength (section 8) |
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
| Size of all controls, of one control, of the picture beside the controls without a frame | 50 to 150, 50 to 200, 80 to 120 percent |
| Frame of the picture | One of seven shapes or the title's own; 30 to 100 percent of the largest picture of that shape; its place across and down from 0 to 1000 |
| Button of the menu | Size 70 to 150 percent, strength 30 to 100 percent, a place as that of a control |
| Strength | 0 to 100 percent. At 0 a control is not seen and still works |
| Place | -512 to 511 points across, 0 to 511 from the edge |
| Speed of the mouse | 5 to 100 |
| Curve | X from 5 to 95, at least 10 between the two points; Y from 0 to 100, never falling |
| Dead zone | Inner end 0 to 40, outer end 60 to 100, first value 0 to 40 |
| A wait in a macro | 10 to 5000 ms |
| One run of a macro | At most 10 seconds |

The rules beyond the ranges:

- **The button of the menu can always be found.** A player without a controller has no other way out of a game, so it has no smaller size and no lower strength, and it is no control that could be left out of a preset.
- **A frame has its own size,** so the size of a picture without one is 100 beside it. Else one preset would have two texts.
- **A face takes only what a finger can do on it.** A button is pressed, a stick and the d-pad are pushed in a direction, the wheel is turned, and each action fits one of these three. "Nothing" fits all.
- **Only what the title sees go down and up** can be locked or repeated, or be a step of a macro: a button or direction of the gamepad, a key, a button of the mouse, a notch. A macro starts no other macro and opens nothing of the app.
- **What a stick holds down at its edge** is for a stick that sends direction keys, such as Shift to run.
- **Ways to click.** With the pointer at the finger, the halves of the screen do not say which button is meant. While a finger turns the view, the other thumb is on the screen as well, so only a tap or the controls click. A mouse that is off clicks by the controls alone.
- **The mouse is not off in a preset that sends a gamepad alone.** There the user has the switch `touchMouse`, and two switches for one thing could say different things.
- **The time of a macro** is what it takes at most. A press may have to wait for the pause after the last one, and a key that is still down at the end stays down for its shortest press (C-0008 section 7). So a tap and a press count 100 ms, letting go counts 50 ms, and a wait its own time.
- **Words** have no white space at their ends and hold no control, format or line separator character and no half of a surrogate pair. A pasted preset shows its words as well, and nothing in them may be hidden or turn a line around. Letters and marks that show as nothing, such as the fillers of Hangul, are refused as well. Two things that show nothing by themselves are allowed: the character that joins the parts of an emoji, between two characters, and a mark that chooses the form of a character, behind one.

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
- Every preset of keys opens the app's keyboard. The menu's button stands on the screen whatever a preset holds (section 8), and a shipped preset leaves its usual place free.

## 4. The user's own presets

`ControlPresetStore` keeps them in `controls/` (C-0004 section 4):

| Whose | File |
|---|---|
| One title's | `controls/<title id>/<id>.txt` |
| Shared by all titles | `controls/shared/<id>.txt`. No title id is `shared` |

- **The id** is `own-` and a time-ordered GUID (version 7). A shipped preset has no such name, so one setting can name either. In ordinal order the ids are the presets in the order in which they were made, which is the order of a list.
- **The file** holds the text of section 7 and a line break. So there is one strict reader and one writer for files and for pasted texts, and the check sum finds a damaged file.
- **Writing.** A temporary file takes the file's place in one step. One operation runs at a time. Nothing is written that breaks a limit.
- **A file that cannot be read** counts as missing and stays where it is, because a newer version of the app may have written it. Nothing writes over it, since a new preset has a new id. One with more than the 4,000 characters of a text counts as such by its length alone, and nothing of it is read.
- **Sharing** a preset moves its file and keeps its id, so the title's setting still names it.
- **The log** says that a preset could not be read and why, never its name, its id or what is in it.
- **A change that comes from a game** (`TitlePlaySettings.KeepPresetAsync`). A shipped preset stays as it is, and so does a shared one, unless the change is for all titles (section 13). The first change makes a preset for this title alone, with the old name and the next free number, and the title's own settings name it. Every later change goes into the same file. Where the title's setting names a preset that this build cannot read, the change is one of the preset that applies in its place. Where that makes a preset for this title, the setting then names it, and the other file stays. Nothing is written for a title whose own file this build cannot read. If the preset is saved and the title's file then is not, a new preset is deleted again, and the menu says that the change holds only until the game ends.

## 5. Which preset a title uses

The merged settings (`EffectiveControlPresets`, [compat-db.md](compat-db.md) section 4) hold, for each kind, the names that the layers give, the highest layer first, and `touchMouse`. `TitleControlPresets.FindAsync` takes the first name that has a preset for this title: a shipped one, one of its own or a shared one, of the right kind. A name without one counts as not set (C-0008 section 7): its preset is missing or damaged, belongs to another title or is of the other kind. After the last name comes `full-screen` or `direct`. So there is always one of each kind, and nothing about a preset stops a launch.

`UsedControlPreset.TouchIsMouse` says whether a touch on the picture is the mouse: always, except where the preset turns the mouse off, or where it sends a gamepad alone and `touchMouse` is off. The app's keyboard and controls that are turned off bring the mouse back, and before the game's first picture it is not away yet.

**In a game.** `GameSessionController` finds both presets last of all, right before the game's screen comes, so that a launch has what was set until then (`GameSessionConfig.Presets`). `GameControlsViewModel` takes the one of the kind in use and says what a finger on the picture is:

| While the game runs | A finger on the picture |
|---|---|
| The app's keyboard is open, or the user has turned the controls off, or the game has shown no picture yet (S8.6.7) | The mouse, as the preset says (section 14), whatever `touchMouse` says (C-0008 section 7; the case of the picture waits for C-0008 1.12). A preset whose mouse is off counts as one that points, with tap and hold. One that only buttons click is clicked by tap and hold, because these buttons are away then, or send a gamepad |
| Else, the preset sends a gamepad alone, and `touchMouse` is off | Nothing. The first time that this happens to a player, a notice says where the switch is, and never again (`touchMouseExplained` in the app's settings) |
| Else | The mouse, as the preset says, which can be none for a preset that sends more than a gamepad. Where the menu offers the switch, none counts as pointing, with tap and hold |

While a real controller is connected, the preset of that table is the one that the controller works by (section 16).

The case of the picture is for a game that fails at its start and says so in a message box of Windows ([input.md](input.md) section 9, which also says where nobody can know of a picture). The notice about the switch does not come meanwhile and is not used up, and the switch in the menu and on the panel keeps showing the player's own choice.

## 6. When a title is removed

`GameImporter.RemoveAsync`, and `RemoveWithWindowsFilesAsync` as well, deletes the folder of the title's presets, also those that cannot be read, before it deletes the title's device entry. When something cannot be deleted, the title stays in the library and the removal can be repeated. The question before the removal says that they go, when there are any (`HasOwnControlPresets`), and they go with each of its answers but the no.

A Steam title's removal is not the importer's. Its presets stay and apply again when it comes back, so its question does not name them. Shared presets stay in any case.

## 7. A preset as text

`ControlPresetCode` writes and reads the text. A gamepad over the picture takes about 140 characters, the shooter's preset about 230, and the largest preset that the limits allow about 2,300.

**The form.** `PP1-` or `PP2-`, then two digits that say how many digits follow, then those digits. A digit is one of `0-9`, `A-Z` and `a-z`, in this order, with the values 0 to 61. The digits behind the first two are one number, the highest digit first. The bytes of that number, the highest first, are:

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

**The second form** (S8.5.25) has room for the button of the menu and the frame of the picture. A preset without either still has a text of the first form, to the last character the same as before, and an app from before reads it. `ControlPresetBits.FormOf` chooses, so one preset has one text. The second form differs from the first in three places:

| Where | Bits |
|---|---|
| After the name | Flag that the preset is for a phone held upright. This app has none, so a set one is said to come from a newer app |
| In place of the picture | Flag beside the controls; flag that it has a frame; then either the frame, with its shape 4, size 7, place across 10 and place down 10, or the size 7; color 3 |
| After the mouse | The button of the menu: option of its place, anchor 3, X plus 512 in 10, Y 9; size 8; strength 7 |

**Reading.** A pasted text comes from anyone.

- At most 4,000 characters are read. The first mark `PP`, a version and `-` in it counts. White space inside is skipped, because messengers break long texts into lines, and so is everything before the mark and behind the last digit.
- Another version than 1 and 2 is said to come from a newer app. A text of the second form whose preset would fit into the first one is no text of ours, because that preset has another.
- A text is taken in whole or not at all: the count of digits, the check sum, the end of the bits and all limits of section 2 have to be right. Then the preset is written again, and has to give the same text. So one preset has one text, and every part of a text is known.
- `ControlPresetCodeProblem` says why a text gives nothing.

**Changing the form.** Every new part, member of an enumeration or range that needs more bits gets another version in front, and the app goes on reading the old ones. Until a build can hand out a text, the first version may still change. `ControlPresetCodeTests` holds texts of both forms that never change, which finds a change of a form that nobody meant, and `AMemberKeepsItsNumber` a member that got another number.

## 8. Where the controls stand

`ControlPlaces` gives each control its place on a screen, in points, and says which one a finger means. At 100 percent the controls are this large:

| Face | Size |
|---|---|
| A, B, X, Y | 52, round |
| L3, R3 | 38, round |
| View, Menu | 36, round |
| LB, RB | 76 by 40 |
| LT, RT | 76 by 44 |
| D-pad | 112, round |
| Sticks | 128, round |
| Key | 46 by 46. Keys with a longer word are wider, up to 104 by 42 for Space |
| Mouse button | 54, round |
| Wheel | 42 by 104 |
| Blank | 54 by 44 |

- **The size** of all controls and that of the control multiply it.
- **No control stands outside the screen,** also when the preset comes from a larger phone. It keeps 3 points from every edge, and its middle stays above the strip of the home bar. At the sides it may leave the safe area, because there is room beside the camera.
- **Which control a finger means.** 5 points around what is drawn belong to a control as well, and at least 44 by 44 points. Where a finger is on several, the one whose middle is nearest counts, measured in the control's own size, and of two that are as near the upper one.

On the screens of the four target devices, 874 by 402 and 956 by 440 points, every control of a shipped preset stands where the preset says, no two lie over each other, and no touch on the menu's button means a control, whichever way the picture stands and also with the sides swapped. Tests hold that.

**The button of the menu** gives way to the controls, never they to it (`MenuButtonPlaces`, S8.5.25). The preset says at most where the user would like it, and each screen works out where it stands. So no preset can cover it or take it away, neither one from another phone nor somebody's code.

- **Without a place of the user's** it stands where it always did: 8 points below the upper edge in the right corner, or above a smaller picture in the middle, 2 points higher, on one line with the small controls that the shipped preset has there. Where a control lies there, it takes the first free one of these two and the left corner. That happens when the picture is changed alone, when the sides are swapped, or when a control is moved: the key 2 of `shooter` lies in the middle above a smaller picture, and RT of `beside-picture` in the right corner over the whole screen.
- **With a place of the user's** it stands there, or at the nearest place that is free: inside the safe area, 6 points from the controls and 8 from the app's keyboard. The wish stays in the preset. So when the control or the keyboard goes, the button is back.
- **Where a screen has no free place at all,** it stands where it lies least deep in the controls, above them, so that a finger still finds it. A shipped preset leaves more than enough room.
- **How it is found.** The middle of the button has to stay out of every control, made larger by half of the button and the gap. The nearest such point is the wish itself, or it lies beside or below the wish on an edge of one of these larger rectangles, or where two edges meet. Only those points are tried. A test compares the result on 120 random screens with a search over every second point.
- **Its size** goes from 70 to 150 percent of 38 points, and a finger finds at least 44 by 44.

## 9. What a touch on a control sends

`ControlTouches` takes the fingers, `ControlOutput` keeps what the title holds down, and `GameInputRouter` sends it ([input.md](input.md) section 1).

- **A finger belongs to the control on which it began,** wherever it goes, until it lifts. Only between A, B, X and Y may it slide, and beside all four it presses none. One of them that locks takes no part in that. A finger that is on no control belongs to the picture.
- **Hold, lock, repeat.** A control holds down what it sends for as long as its finger, or from one touch to the next, or presses it again and again while the finger is there, 50 ms down and 50 ms up.
- **The shortest press** (C-0008 section 7). What goes down stays down for at least 50 ms and then up for at least 50 ms. A shorter press is made longer, and a press that comes too early waits. At most one waits: a finger that taps more than ten times a second loses presses, and nothing comes long after it.
- **Two controls that send the same** hold it down until both are free, also where one of them presses it again and again. The same goes for a control and a finger on the picture, which are counted together (section 14), and for a mouse or a keyboard: the router keeps whether a device, the screen or a text that the app types holds a key or a button (`InputHolders`), so nobody takes it from another.
- **A stick** is pushed all the way when the finger is 0.38 of its width from its middle. `StickFeel.AnswerTo` says what the title gets for a push: nothing up to the inner end of the dead zone, then the first value, then the curve, and everything from the outer end on. Between its points the curve is a cubic, whose slope at a point is the harmonic mean of the slopes on both sides. So it has no corner, never falls and never leaves the range.
- **A stick whose middle is where the finger lands** is also taken up by a finger up to 120 points beside it that is on no control.
- **A double tap,** two touches within 320 ms, presses the stick's own button once, for a stick that sends one of the gamepad's.
- **Directions.** What sends the d-pad or four keys has eight directions of 45° each, from a quarter of the way on, or from the end of the dead zone if that is further out. The curve has no say there, because a key is down or up. A finger that rests between two ways, or at the first step, does not press again and again: it keeps its way for 5° more, and lets go of it only 5 percent of the way further back. What a stick holds down at its edge goes down at 97 percent of the way and up below 90, so that a finger that rests there does not press it again and again.
- **A stick that moves the mouse** does so every 8 ms by the time that has passed, 100 ms at most, so that the view does not jump when the app was held up: 900 counts a second at its edge with the speed 50, and in proportion with another speed.
- **The wheel** turns a notch for every 13 points, up away from the user, as a finger turns a real one. `WheelFollowsFinger` is for two fingers on the picture.
- **What only the app does** is asked for when the finger lifts while it is on the control (`AppAsked`).
- **A second finger** on a stick, a d-pad or the wheel does nothing. Of two that send the same stick of the gamepad, or move the mouse, the finger that came last counts. Keys and the d-pad are held until both are free.

**A title sees a gamepad only when a control sends one** (`GameInputRouter.OnScreenSendsGamepad`). With a preset of keys alone, slot 0 stays empty, so that a title does not take its player for one who holds a controller.

**Everything is let go at once,** without the rest of a shortest press, in each case of C-0008 section 7:

| When | What tells `ControlTouches` |
|---|---|
| The menu or the app's keyboard opens, the app is no longer active, the title is asked to close or ends | `GameInputRouter.Released` |
| A controller connects, the last one goes, the user turns the controls off | `GameInputRouter.OnScreenGamepadChanged` |
| Another preset, another size of the screen | `Show` |
| The adjusting of the controls opens | `LetGo`, which the page calls |

It forgets the fingers and the locks, stops every timer, sends what is down up, and brings the gamepad to rest. A finger that is still down counts again only after it was lifted. That holds as well when it happens in the middle of a finger's move, because what the finger lets go can be what opens the menu.

## 10. How the controls look

recelilious asked for controls that cover little of the picture. So a control is a **thin bright edge** with a soft dark line around it, next to nothing inside, and a white word with a shadow. The bright edge can be seen on a dark picture and the dark line on a bright one. What belongs to a gamepad or a mouse is round, a key is a square with round corners, and the bumpers, the triggers and a blank have round ends.

- **While a finger holds it,** a control is filled with light. The light goes on at once and fades in 0.12 s, so that a short tap is seen. The knob of a stick goes with the finger, and an arc on its ring shows the way. On a d-pad the arms of the directions that are sent light up, and the notches of the wheel go with the finger.
- **What stands on it** (`ControlLook`), in the language of the app:

| Control | At rest | When it sends something else |
|---|---|---|
| A button of the gamepad | Its name, or the sign of View and Menu | That below it, smaller: A with Space |
| A stick | Nothing | That in its middle: WASD |
| The d-pad | Four arrows | The digits or letters that its arms send |
| A key, a blank | The name of what it sends, as on a keyboard | |
| One direction of the d-pad on a button | An arrow, with the name of the d-pad below it, because an arrow key has the same arrow | |
| Whatever sends a button of the mouse, the app's keyboard or a macro | A sign: a mouse with that button filled, a keyboard, an arrow | |

- **The user's own word** takes the place of the name. On a key and a blank, what the control sends then stands below it, smaller, or its sign above it. A button of the gamepad says it only where that is something else than its own. On a stick the word stands alone, and a d-pad and the wheel show none. A word that is too wide for its control gets smaller.
- **The strength** of a control is its opacity. At 0 it is not seen and still works.
- **Drawn once.** `ControlPictures` draws each control for its size, once at rest and once lit, with Core Graphics, iOS's rounded font and Apple's own signs. `DrawnControl` keeps both as layers. A touch then moves a layer or changes its opacity, and nothing is drawn while the game runs. The controls take no more of the screen than they need, where the view of the old gamepad covers all of it. It is hidden while that gamepad does not show.
- **No code of ours runs while UIKit lays them out** ([game-view-and-overlay.md](game-view-and-overlay.md) section 3). So the screen of the game tells `GameControlsView` its size and safe area, and the layers have no delegate.
- **Touches.** The view is there only where `ControlTouches` finds a control (`IsOnControl`), so every other touch goes on to the game's view. A click of a mouse that is connected is no touch on a control.
- **The menu's button** has the same look, in the size and the strength that the preset says.
- **The numbers and the notices** in the middle of the upper edge stand below the menu's button where that is in the middle, and below the controls that are there, such as the keys 1 to 3 of `shooter` (`OverGamePlaces.TopOfTheTexts`). Where the upper half has no room below the controls, these do not count. The picture never pushes them away: where it stands at the top they lie on it, on a dark ground of their own, as they do on a full one. What is free beside it is for the controls, and a text further down would be more in the way. While the controls are adjusted a notice stays at the edge, because the panel needs the room below it.

## 11. Adjusting them in a game

A player adjusts the controls over the running game, where they lie (S8.5.15). `ControlsEditor` holds the preset, the chosen control, the fingers and the steps, and `ControlsEditorViewModel` what the panel shows. How it looks is in [native-pages.md](native-pages.md) section 26, and what is kept in section 4.

- **Choosing.** A finger on a control chooses it, by the rule of section 8. A finger beside all of them ends the choice.
- **The button of the menu and the picture beside the controls** are chosen, moved and sized in the same way, and can neither be copied nor deleted (S8.5.25, S8.5.26). A finger means the button first, then a control, then the picture. A button that is dragged goes around the controls under the finger, and what is kept is where it stands then. While the controls are adjusted, the button opens nothing. Above a smaller picture it stands where the panel opens, so no finger finds it there. The first page of the panel therefore has a button that chooses it too (`ControlsEditorViewModel.MenuButton`), and the panel goes aside for it.
- **Moving.** From 4 points on, the control goes with the finger, and keeps the distance to it. Its middle takes the line of another control's middle, or the middle of the screen, once it is within 5 points, so that rows come out straight.
- **Where a place counts from.** A moved control counts from the nearer side of the safe area, or from the middle where it stands within 100 points of it. In the upper 42 percent of the screen it counts from the top, and below from the bottom. So it stays under the same thumb on another phone. A preset holds whole points, and a control that comes back to where it was is written as it was.
- **The size** of one control is 50 to 200 percent of that of all. A dot at the corner of its frame sets it, two fingers do, and a slider. The dot can be taken from 22 points around it, but a finger that is nearer to the middle of a small control moves the control.
- **Lying on another one** is allowed, and the frame says so in another color. Two controls count as that when what is drawn of them meets. The faint ring of a stick counts a little less.
- **Steps.** Everything between the first finger down and the last one up is one step, and so are the changes of one slider that follow each other. A step that ends where it began is none. The last 100 can be undone and done again, until the panel closes for good.
- **A change that would break a limit** (C-0008 section 7) is not made.
- **One more control.** The faces of the gamepad can be added, up to 40 controls in all. A new one goes to the free place nearest the middle of the screen, and a copy beside its model. Keys come with the choice of what a control sends (S8.5.18).
- **For the whole preset.** All controls change sides, or everything but the name becomes that of a preset that the app ships.
- **Trying it.** The panel closes for a while, and the game gets the input with the new controls. The steps stay until the player comes back.
- **When it is kept** (section 4). When the panel closes, and also when the app is left while the panel is open, because iOS may then end it without another word (`GameControlsViewModel.KeepChange`). The panel stays open. A change of a shared preset that needs the question of section 13 is not written then, because nobody could answer it.

**The feel of a stick** belongs to the preset, once for the left stick and once for the right one. The curve and the dead zone each have four names, whose numbers are in `StickCurve` and `StickDeadZone`. With "Custom" a finger drags the two points of the curve on its chart, and three sliders set the dead zone. The chart draws `StickFeel.AnswerTo`, which is what the title gets, so the drawn curve is the real one. A stick on the page sends nothing and shows on the chart where a push lands.

## 12. The picture beside the controls

A preset says whether the game's picture fills the screen or stands beside the controls (S8.5.10). A smaller picture gives the thumbs a place of their own, where they cover nothing.

- **Where it stands.** `PictureArea.Of` gives the place in whole pixels. Without a frame of the user's, the smaller picture is as large as fits into two thirds of the screen's width and 81 percent of its height, and the preset makes that 80 to 120 percent. It stands in the middle across. Down, it stands in the middle of the lower 81 percent, so that the upper row of controls and the button of the menu have a line of their own, and a higher picture ends at the bottom. At 100 percent a picture of 16:9 is 1736x976 pixels on a screen of 2622x1206, and no control of `beside-picture` has its middle on it.
- **Its shape.** A title that takes the shape of the screen gets 16:9, because that shape is meant to fill the screen. Another shape of the title's stays.
- **A frame of the user's** (S8.5.26). With the first change of the picture it gets one (`PictureFrame`): a shape, a size in percent of the largest picture of that shape, and the parts of the free room beside it and above it. These are parts of the screen and not points, so the whole picture is in sight on every phone. The first frame shows the picture where it was.
  - **The shape** is one of seven: the screen's, 16:9, 4:3, 1:1, 3:4, 9:16, and the screen's turned. The last three are for programs that draw upright. The shape of the preset goes before the title's own (`graphics.aspectRatio`), and the title's page then says so in place of the choice (C-0008 section 7). The one that the title has by itself is not written into the preset: it stays the title's (`OfTheTitle`), so a preset that names no shape goes with the setting of every title, and choosing the title's shape gives the choice back to the title. 16:10 is a shape of titles alone. For a title that has it, the page offers it as an eighth, which gives the choice back in the same way.
  - **Only with the controls.** A start with the on-screen controls hidden leaves the preset's picture out, so the title's own shape counts, and its page lets the player choose it again.
  - **Another shape** gets the size that it usually has beside the controls, times what the user made of the one before. The screen's shape is so wide that this is 67 percent for it and 81 for the others.
  - **The place.** A dragged picture stays on the screen and stops where its middle is that of the screen. One that was moved keeps its part of the free room with another size or shape, and one that stands where it usually stands stays there.
  - **What comes back leaves nothing.** A picture that ends a step where it was at the beginning is written as it was then. So trying a size does not turn a preset without a frame into one with a frame, which an app from before could not read (section 7).
  - **Controls, the numbers and the notices may lie on the picture.** They are above it, as over a full one (section 10).
- **The border** is one of five dark colors, which everything around the picture has. The picture's corners are square, because round ones would cost another pass for each frame.
- **While a game runs** the picture is only scaled (`GameView.ShowPicture`). The game's monitor keeps the size and the shape of the start, because some games fail when their resolution changes. The panel says that the next start draws in the new size or shape. A title that began on the whole screen therefore keeps the screen's shape when it gets smaller, and is 16:9 from its next start on. The other way round, one that fills the screen by its own setting and began at 16:9 beside the controls gets the screen's shape back with its first start over the whole screen, and the panel says that too. In a frame of another shape the picture stands as large as it fits, with black beside it, and is never stretched.
- **The monitor of a small picture.** Most games need some 720 lines. So the monitor is made for at least 60 percent of the largest picture of the shape, and the layer is scaled down to a smaller one (`PictureArea.OfTheMonitor`).
- **The controls come along.** Where the controls of a gamepad still are those of `full-screen` or `beside-picture`, the other way brings its own, in the same step. Controls that the player changed stay as they are, and so do those of a preset of keys.
- **Without the controls there is no need for room.** While a controller is connected, and where the on-screen controls are turned off, the picture has the whole screen. The app's keyboard takes the controls away for a while, too, and changes nothing about the picture.

## 13. The lists, copies and codes

`ControlPresetLibrary` (S8.5.16) holds what the page of the presets ([native-pages.md](native-pages.md) section 27) and the menu in a game show and change. It works for one place at a time: a title, or the user's defaults.

- **What a place can use**: a title its own presets in the order in which they were made, then the shared ones, then the shipped ones. The defaults have no presets of their own, so theirs are the shared and the shipped ones. A shared one also says how many titles name it in their settings, and whether the defaults do. A title that only follows the defaults does not count.
- **The default of a kind** is a name in the place's settings. Where the place would have the same preset without a choice of its own, its choice goes away instead, so that it follows a default that changes one day. On the page, the kind that is played with is a choice of its own. In a game, another preset takes its kind along.
- **A copy, a preset from a code and a new one** get an id of their own and a name that no preset of the place has, with a number behind it where needed. They belong to the title, and on the page of the defaults they are shared. What was copied can be pasted on every such page until the app ends, as it was when it was copied, and its code is in the clipboard as well, for a game. It becomes no default by that; a new one does, and one from a code does when the player says so.
- **Sharing** gives a title's own preset to all titles. It keeps its id, so the title's settings still name it. A copy on a title's page is again one of the title's own.
- **Two presets of one list never have the same name,** because the row of the menu in a game shows nothing but the name. A shared one stands in the list of every title. So it gets a number as it is shared where a preset of any title has its name already, and it can be given no such name afterwards. Names that read the same are the same: what shows nothing by itself does not count, and every space counts as the usual one (`ControlPresetRules.SeenOf`). A new name of a shared one applies in every list and asks nothing (C-0008 section 7).
- **Deleting** takes a preset of the user's own away, and its name out of the settings of the page on which it was deleted. Others that name it fall back as section 5 says. The question before it says who uses a shared one, and what this place has afterwards.
- **A code** (section 7) goes out into the clipboard, to which the app only writes. It comes in as a text that is typed, or from iOS's own paste button, which hands over what was copied without a question from iOS. Before anything is kept, the player sees the preset as a picture, its kind and size, and each of its macros step by step, with how often it runs. A text without a whole code says why.
- **In a running game** the row of the preset in the menu opens a page of the sheet with a card for each preset, with its picture ([native-pages.md](native-pages.md) section 26). A tap on a card makes that preset count at once: its controls, its picture and its touch mouse. The page stays open. The switch "Disable the touch mouse" belongs to the kind, so it stays as the player left it. A control that asks for another preset changes to the title's default of the other kind, after a question that a try has held back.
- **Out of a game and into one** (S8.5.27) a preset goes as a code through the clipboard, also from one title to the next: one run of the app holds one game (C-0005 section 2), so a copy that only the app remembers would be gone before the next game starts. Each card has a menu that copies it. iOS's own paste button on the page takes what was copied there or came from somebody else, and shows it first, as the sheet for a code does. Then the player takes it as the one in use, or only into the list. With a controller connected, a preset of keys can only be kept, because a controller works by one of the gamepad (section 16). A controller that comes or goes while the page is open changes its buttons. Names, sharing and deleting stay on the page outside a game.
- **A shared preset that is changed in a game** is changed for all where nobody else uses it. Where another title or the defaults name it, the player is asked once the panel has closed: change it for all, or only for this title, which makes a copy as a shipped preset does (section 4). Until the answer the game gets no input. While the player tries the controls the question waits. A game that ends before the answer, or whose controls are gone, gets the copy.

## 14. The mouse by touch

A preset says what a finger on the picture does as the mouse (`PresetMouse`, S8.5.17). The movement comes first, and only the ways to click that fit it can be chosen; a movement that the present way does not fit brings its first one, which is marked.

| Movement | What a finger does | Ways to click |
|---|---|---|
| Point (点哪到哪) | The pointer goes to the finger, or stands 36 points above it, so that the finger does not hide it. In the lowest 72 points of the picture it comes closer to the finger, evenly, so that it gets to the lower edge | **Tap and hold**, by fingers, buttons only |
| Trackpad (触控板) | The pointer goes as far as the finger does | Tap and hold, **by fingers**, by halves, buttons only |
| Turn the view (转视角) | The mouse moves without going to a place, as a 3D game wants it | Tap and hold, **buttons only** |
| Off (关) | Nothing, except where a finger has to be the mouse (section 5). Only for a preset that sends more than a gamepad, because the switch "Disable the touch mouse" does the same for the others | |

| Way to click | What it is |
|---|---|
| Tap and hold (轻点和长按) | A tap clicks left. A finger that stays for 0.3 s holds left until it lifts, or, where the player chose that, clicks right after 0.5 s. With the pointer at the finger, a finger that moves drags at once |
| By fingers (按手指数) | A tap of one finger clicks left, of two right, of three in the middle |
| By halves (左右分区) | The left half of the screen is the left button, the right half the right one, both together the middle one, wherever a smaller picture stands. One finger rests and holds its button, and another one moves: that drags |
| Buttons only (只用按钮) | Neither sliding nor tapping clicks, except where a finger has to be the mouse (section 5) |

- **A tap** lasts 0.25 s at most and stays within 10 points; one of several fingers has 0.35 s. On the trackpad a tap and a touch within 0.3 s after it hold the left button while the touch lasts, as on a laptop. The button goes down once that finger has gone 2 points or has rested for 0.08 s: when a second one comes before, the two click or turn the wheel as they always do.
- **The wheel**: two fingers that move up or down together, one notch for each 30 points, except with "Turn the view" and "Buttons only". It follows the fingers, or goes against them, for these and for a wheel on the screen.
- **How far**: 1.5 counts for each point at a speed of 50, and as much more or less as the speed says. On the trackpad a fast finger goes further, up to 2.5 times as far, evenly between 300 and 1,800 points a second. It can be turned off.
- **From a button on the screen**: with "Turn the view" a finger that holds a button turns the view too as it moves, so that a thumb can fire and aim. It then keeps its button and does not slide over to the next one (section 9).
- **The shortest press** counts here too: a click stays down for at least 50 ms and up for as long before the next. A finger on the picture and a button on the screen that hold the same mouse button do not let go of each other's.
- A cancelled touch never clicks. After a gesture of several fingers, those that are left do nothing new until all have lifted. A second finger does not end a drag. Whatever lets everything go (section 9) ends the gesture too, and a finger that is still down counts again only after it was lifted.
- **The page of the panel** (`MousePage`) has the switch of section 5 at the top where it counts. While that is on, there is nothing else. On the left stand the movement and the way to click, each with a line that says what it does, and on the right what fits the two.
- **Where the numbers come from**: the slop, the tap, the drag and the wheel are those of the two ways before S8.5.17, and the rest are first guesses. The iPhone has to show whether the speed is right.

## 15. What a control sends

Since S8.5.18 the panel over a game can change what a control sends (`ControlChoiceViewModel`), and it adds keys from the same keyboard on which the player types ([input.md](input.md) section 7.1).

- **Adding.** Beside keys the button "Add" opens the keyboard: a tap on a key puts it on the screen. "Mouse and more" (鼠标和其他) has the buttons and the wheel of the mouse, a stick for walking and an empty button. Beside a gamepad there are the faces of section 11 and an empty button. An empty button sends nothing yet, so the page of the next point opens for it at once.
- **Changing.** The row "Sends" (发送) of a chosen control opens the page "What it sends" (发什么). A button has four groups: gamepad, keyboard, more keys, and mouse and app, where "app" is opening the keyboard, changing the preset and opening the menu. A stick and the d-pad have one list: the sticks, the d-pad, W A S D, the arrows, 1 2 3 4 and moving the mouse. A wheel sends the wheel. What fits is what `ControlPresetRules` allows.
- **What stays.** The face and the word that the player wrote stay, whatever the control sends, and the kind of the preset stays with the faces (section 1). Locking or repeating goes where the new action cannot be held.
- **At the edge** (推到底再按): a stick that sends keys holds one more while it is pushed all the way, such as Shift to run.
- **The touch mouse comes back** where a change leaves a preset that sends a gamepad alone with the mouse turned off, because the switch of section 5 takes its place there.
- Each change is one step of undo.

## 16. A real controller

Since S8.5.19 a real controller works by the title's preset of the kind `gamepad`, whatever stands on the screen (C-0008 section 7). `GameControlsViewModel` gives that preset to `GameInputRouter` (`ControllerPreset`) from the start of a game to its end, and again with every change. Without one, as in the app's input check, every controller goes through as it is. One `ControllerPlay` for each of the four slots stands between the controller and what the title gets.

- **The table.** Each part of a controller does what the first control with its face does on the screen: the same action, held, locked or repeated by the rules of section 9. A part whose control the player took off the screen does its own, and a preset without any part of a gamepad leaves the whole controller as it is.
- **What does its own** goes through in the same moment, a trigger with its whole range. A trigger that sends something else goes down at 50 percent of its way and up below 40.
- **A stick** goes through its curve and its dead zone, as the chart of its page shows it, and what it sends follows the rules of the screen too. Only a straight curve without a dead zone changes nothing at all. So with the usual feel the preset's dead zone of 10 percent comes before the game's own.
- **Two controllers** hold and lock for themselves. What one of them sends of a gamepad goes to its own slot, while keys and the mouse are shared: a key is up once nobody holds it, and of several sticks that move the mouse the last one counts.
- **A title sees no gamepad** while the preset sends none, as with the controls on the screen. A part without a control then does nothing.
- **View and Menu together** open the menu whatever they send, because the router looks for them before the preset does.
- **Everything is let go** in each case of section 9, as another controller comes or one goes, and with the controls on the screen. What was down then counts only after it was up.
- **What only the app does** happens as the button goes up. "Preset" (换预设) on a part of a controller changes nothing: a controller always works by a preset of the kind `gamepad`, so only the kind on the screen would change, and nobody would see it before the controller has gone. A notice says so, and that the menu has the other presets.
- **In the menu of a game** the row of the preset stays while a controller is connected. It names the default of the kind `gamepad`, and its page has the cards of that kind alone, with a sentence that says so. Another one counts for the controller at once and is kept for the title, and the kind on the screen stays for when the controller has gone.

## 17. Macros

A macro is a row of steps that one press plays (S8.5.20). A preset holds up to 8 of them within the limits of section 2, a code carries them along, and whoever takes a code in sees each step first (section 13).

**Playing** (`MacroPlayer`). Whatever can press a key can start one: a control on the screen, or a button of a real controller.

| It runs (`MacroPlay`) | What a press does |
|---|---|
| Once (一次) | One run. A press while it runs does nothing |
| While held (按住重复) | Run after run until the finger lifts, which ends the run at once |
| On and off (点开点停) | Run after run until the next press, which ends it at once |

- **A step** taps something, holds it down, lets go of it, or waits. What goes down or up keeps the shortest press and pause of section 9, and the steps after it wait for that, so that their order stays. A part of a gamepad goes where those of the control that started the macro go: to the gamepad of the screen, or to the slot of the controller.
- **At the end of a run** whatever it still holds goes up. Between two runs there are at least 50 ms.
- **A run never takes longer than 10 seconds.** The limits see to that, and the player measures it as well.
- **Everything that lets the controls go** (section 9) ends every macro at once, lets go of what it holds and forgets the steps that are left. Only a new press starts it again.
- **Two macros** can run at the same time. A key that both hold is up once neither holds it.
- A control stays lit for as long as its macro runs.

**Making one.** On the page of what a control sends (section 15) the group "Macros" (宏) has those of the preset and "New macro" (新的宏), which opens the page of an empty one at once. On the page of a control that sends one, "Edit macro" (改宏) opens it again.

- **The steps** stand on the left in their order. A tap chooses one, and right below it comes what can be changed: whether it taps, holds or lets go, or the length of the pause, on a slider whose low numbers have the most room. What is added goes after the chosen step, or to the end. A change for which the macro has no time is not taken: the choice or the slider goes back, and the page says that the macro is full.
- **Record** (录一遍) takes the keys as the player presses them, on the app's own keyboard or among the parts of a gamepad and a mouse, in place of all steps, which stay until the first new one is in. A pause of 30 ms and more becomes a step, and one that is longer than the 5 seconds of a step becomes several. Two keys that are down at the same time become a hold and a let go each, and so does one that is held longer than a quarter of a second.
- **When the macro is full,** the recording ends and the page says so. What is still down goes up as late as fits, so a key that is held for a minute becomes one that is held for almost ten seconds. A key that comes after a pause for which there is no time is not taken.
- **Add keys** (加按键) opens the same page and adds without pauses. The line above the keys ends with what was added last, also in the middle of a macro. **Add a wait** (加等待) adds 100 ms.
- **On the right** are also the name, the three ways to run with a line on the chosen one, and "Delete macro" (删掉宏). A control that sent a macro that is gone sends nothing.
- **What the page says of itself:** at most 32 steps and 10 seconds; what stops a macro; and that some online games do not allow macros. Paneport does not know which ones, so it asks and blocks nothing.
- One visit to the page of the keys is one step of undo, and so is every other change.

## 18. Not there yet

- With a controller connected the panel of section 11 does not open, because the controls that it shows are away. To change what a button of the controller sends, the player takes the controller away for a moment.
- What a thumb and an eye have to judge. Gunbrella on the iPhone (2026-12-31) answered for the gamepad: it can be read, both thumbs reach it, and several fingers work at once. Left are other bright and dark games, the reach beside a stick, the time of a double tap, and the speed of the mouse and the wheel.
- A title whose preset has the smaller picture draws in that size also when a controller is connected at its start, and its picture is then scaled up. Whether that can be seen, and how sharp a picture is whose size was changed while the game ran, is for the iPhone. So is a small picture that is scaled down from the least monitor of section 12, and a game on an upright monitor.
- Whether a thumb still finds the button of the menu at its smallest and faintest.
- The old gamepad stayed until the cost of the new controls was known. On 2026-12-31 they cost no more than it on the iPhone, and recelilious found them better, so it can go.
- `touchLayout` belongs to the old gamepad and goes with it. Nothing reads `play.touch` and `play.display`, whose places the mouse and the picture of a preset have taken. There is no conversion of old values.

## 19. Tests

| What | Tests |
|---|---|
| Every limit at its last value and one beyond it; faces, actions, presses and edges that fit; ways to click; words; what sends a gamepad alone | `ControlPresetRulesTests` |
| The shipped presets within the limits in both languages, their names, and what each kind falls back on | `ShippedPresetsTests` |
| Some 400 random presets, the shipped ones, the largest and one with every action, there and back; two texts that never change; every character changed, left out, doubled and swapped; random digits; whole texts with a part outside the limits; a second text for one preset; words and line breaks around a text | `ControlPresetCodeTests` |
| Own and shared presets, their order, damaged and newer files, a save that fails, sharing, deleting, the log | `ControlPresetStoreTests` |
| The names of the layers, what counts as not set, and when a touch is the mouse | `TitleControlPresetsTests` |
| Where the controls stand, how large each is, what a finger means, and the shipped presets on the screens of the target devices | `ControlPlacesTests` |
| Where the menu's button stands beside any preset: the usual places on six screens and which of them is taken for whom, a place of the user's, the nearest free one against a search over the whole screen, no room at all, and the app's keyboard at the top and at the bottom | `MenuButtonPlacesTests` |
| The curves through their points, never falling, and both ends of a dead zone | `StickFeelTests` |
| Each part of a gamepad and a mouse, keys, the shortest press and pause, locking, repeating, sliding, what another source holds as well, both kinds of sticks, directions, the edge, the wheel, what the app does | `ControlTouchesTests` |
| Each case in which everything is let go, with one of everything held, no timer left and old fingers without effect; a menu that opens in the middle of a move; 300 random presets under random fingers, after which nothing is down and no press or pause was shorter than 50 ms | `ControlLetGoTests` |
| What stands on a control: its own face, something else, a word of the user's, signs, every key, and that every shipped control says what it is in both languages | `ControlLookTests` |
| Choosing, moving, the lines, where a place counts from on two screens and back, the size by a dot and by two fingers, controls that lie on others, adding, copying, removing, changing sides, steps back and forth, the button of the menu and the picture as things to choose, move and size, a size that comes back, the shape of the next start, and a random player whose every state keeps the limits | `ControlsEditorTests` |
| The frame of the picture: that the first one shows the picture where it was, on four screens and with every size, another size and shape with and without a place of the user's, and both ends of its place | `PictureFramesTests` |
| What the panel shows on each page, what each of its rows and buttons changes, a word, the feel of a stick, and the trial | `ControlsEditorViewModelTests` |
| The controls of a running game: when they show, the panel and each way in which it closes, what is kept and what is not, the touch mouse and its notice, what a control asks of the app | `GameControlsViewModelTests` |
| The place of the smaller picture in four shapes and three sizes on both target screens, in a frame of every shape, that of a running game in another frame, the size that a start gives the monitor and MetalFX, and that no control of the shipped preset beside it stands on it | `PictureAreaTests`, `GameSessionConfigTests`, `GameSessionControllerTests`, `ShippedPresetsTests` |
| What a change leaves in the title's file and among the presets | `TitlePlaySettingsTests` |
| Each movement with each way to click that fits it, both ends of every time and distance, the speed, the shortest press, a picture at each edge and in each corner of the screen, random fingers after which nothing is down, and a button that turns the view | `TouchToMouseTests`, `ControlTouchesTests` |
| What a title and the defaults can use, who names a shared preset, what each change writes for both, free names, what a deletion leaves, a file that cannot be read, and a save that fails | `ControlPresetLibraryTests` |
| The page: its rows and their menus, copying to another title, a name that is refused, the question before a deletion, and both sheets of a code with each reason of a refusal | `PresetsPageTests` |
| Another preset in a running game, also for a controller, the control that asks for one, and the question about a shared one with each way in which it ends | `GamePresetTests` |
| A real controller by a preset: each part with its own action and with another one, parts without a control, a trigger at both ends, a stick through every feel as a finger has it, the edge, the mouse, locking and repeating, the menu's two buttons, each case in which everything is let go, random input of a controller after which nothing is down, two controllers, and a title that sees no gamepad | `ControllerPlayTests` |
| All inputs at once: fingers on the controls and on the app's keyboard, a hardware keyboard, two controllers, macros, pasted texts, the menu and another preset, at random, after which nothing is down or goes on, and nobody took a key from the hardware keyboard | `InputsTogetherTests` beside the tests of the app's keyboard |
| Macros: each way to run on a clock of its own, both ends of each time, the order of steps that have to wait, what is held at the end, every reason to stop, two at once, the ten seconds, from the screen and from a controller, random ones after which nothing is down | `MacroPlayerTests` |
| The page of a macro: recording with keys that overlap, long keys, pauses and the limits, what is held longer than a macro can be, adding after a step, changing one, a change that does not fit, undo, a new macro, and removing one of several | `MacroEditorViewModelTests` |
| Where the controls stand on the screen of the simulator, that a touch on each of them reaches them, the pages of the panel, a control that is moved, sized, named, added and deleted, the trial, the switch of the touch mouse, and a finger of the walk's own on each control, which has to hold it and let it go; pictures at rest, held, over a bright game, of keys, of each page of the panel and of the old gamepad | The walk `game-walk` and the pictures `game`, `game-*` ([native-pages.md](native-pages.md) section 8) |
| The page of the presets with its sheets, a code through iOS's paste button and the clipboard, and another and a shared preset in a game | The walks `presets-walk` and `game-walk`, and the pictures `presets`, `presets-*` |
| The field in the settings | `ControlPresetFieldTests`, and the tests that [compat-db.md](compat-db.md) names |
| The removal and its question | `GameImporterTests`, `AddedTitlePageTests`, `SteamTitlePageTests`, `TitleDetailsViewModelTests` |

Not verified on a device: nothing of this has run on an iPhone.

## 20. Sources

C-0008 sections 1, 2, 5 and 7, C-0004 section 4 and C-0001 section 6, and recelilious's request and decisions of 2026-12-28. The usages of the keys are those of [input.md](input.md). CRC-32 is written from its definition, and the constants of the row of numbers are a widely printed pair by D. E. Knuth and H. W. Lewis. The curve follows F. N. Fritsch and R. E. Carlson, "Monotone Piecewise Cubic Interpolation" (1980), and F. N. Fritsch and J. Butland, "A Method for Constructing Local Monotone Piecewise Cubic Interpolants" (1984), and is written from the formulas. The layouts, the look, the words and the form of the text are Paneport's own. No layout, code or program of another product was consulted.
