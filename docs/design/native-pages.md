# Native Pages

| Author | Timestamp (UTC) |
|---|---|
| Claude (Anthropic), for the Paneport project | 2026-12-29T11:18Z |

Back to the [design index](README.md).

This document describes the pages that the player sees on the iPhone, made of Apple's own controls (stage M8.5, see the [L8 brief](stages/L8-dock-alpha.md)). Sections 3 to 8 are what stage S8.5.2 builds: the frame with its tabs, the shelf, the search and the download strip. Sections 11 and 12 are what S8.5.3 adds: the page of a title, and the sheet that adds a program. Sections 13 to 15 are what S8.5.4 adds: the downloads, the settings and the developer mode. Sections 16 to 22 are what S8.5.5 adds: the sign-in, the check of controller and touch, the first start, the help, and the way into a game and out of it. What S8.5.6 adds is the page of the defaults, in section 23, and two more rows and the advanced settings of a title, in section 11. What S8.5.9 adds is the file manager, in section 24. Section 9 says where every other function goes, and later stages describe their pages here when they build them. The texts in two languages are in [app-shell.md](app-shell.md) section 5.1, and the head around the pages is in [ios-app-head.md](ios-app-head.md).

## 1. What is decided

recelilious decided these points between 2026-12-22 and 2026-12-24, approved a mock-up of all pages on 2026-12-23, and found the look of the real controls right on 2026-12-24, in pictures from the iOS simulator.

- A quiet shelf is the main page. It holds Steam games and added programs together, opens as a list, and shows covers instead when the player chooses so.
- The pages use Apple's own controls and follow iOS (C-0001 section 4). Nothing is drawn by hand where iOS has a control.
- Every title has the same page. It offers only what Paneport itself can set, and nothing of a game's own options or saves.
- All settings have one set of defaults for the whole app, and a title can have its own.
- No tool for testing is lost. They all move into a developer mode, which stays hidden until the player opens it.
- The app gets a file manager, because Windows programs need one.
- The picture fills the screen by default. A second display mode puts the controls beside a smaller picture.

## 2. Parts

| Part | Place | Holds |
|---|---|---|
| Rules | `src/Paneport.Core/ViewModels/`, `src/Paneport.Core/Library/` | Everything that Windows can test: the tabs and their stacks of pages, the shelf's groups, order, lines and buttons, the search, the strip, the page of a title with its button and its settings, the sheet that adds a program, the groups of the downloads, the rows of the settings and of the defaults, the advanced settings of a title, the developer mode, the steps of the first start, the way from a start to the game and what is said after it, the menu in a game with what it keeps for the title, and when each title was last used |
| Texts | `src/Paneport.Core/Texts/`: `ShelfTexts.cs`, `TitlePageTexts.cs`, `DownloadTexts.cs`, `SettingsTexts.cs`, `DefaultsTexts.cs`, `DeveloperTexts.cs`, `FirstStartTexts.cs`, `HelpTexts.cs`, `SignInTexts.cs`, `InputCheckTexts.cs`, `PreparationTexts.cs`, `GameEndTexts.cs`, `LastRunTexts.cs`, `FileTexts.cs`, `OverlayTexts.cs`, `GameCheckTexts.cs` | The sentences of these pages, in both languages |
| Pages | `src/Paneport.iOS/Pages/` | UIKit controllers and views in C#, which show the view models and run their commands (C-0004 section 2) |
| Pages that Avalonia draws | `src/Paneport.UI/Views/HostedPage.axaml`, `HostedPageController.cs` in `src/Paneport.iOS/Pages/` | The pages of the developer mode, each in a controller of the native frame (section 15) |
| Samples and the walk | `tests/device/NativePages/`, `eng/mac/walk-pages.sh`, `eng/mac/take-native-pictures.sh` | Invented titles for the pictures, and the walk |

Since stage S8.5.5 these are the pages of the app, in both flavors. The Avalonia pages of the player are left in the desktop head, which shows the view models without an iPhone.

## 3. The frame

- **Over the game's screen.** The frame lies over the screen of a game, which stays in the window under it (`FrameOverGame`, [ios-app-head.md](ios-app-head.md) section 2). When a game shows, the frame goes with everything on it, and no page works until it is back. After the game the same frame comes back, with the page after a game over it.
- **Tabs.** Library (书架), Downloads (下载), Settings (设置) and the search tab, whose place in the bar is iOS's choice. The tab Files (文件), the file manager (section 24), comes between Downloads and Settings.
- **One stack for each tab.** `PageStack` holds the pages of a tab and is the `INavigator` that its pages get. UIKit owns the animation and the swipe back, and tells the stack what went away. While another page still moves, or an alert or a sheet comes or goes, UIKit leaves a change of the pages out, or makes it late by itself. So `PageNavigation` notes which pages UIKit has, and makes a change again that is still missing afterwards. A tap in that time is not lost, and a page that came late goes away as any other does.
- **Who follows what.** Only the page that is on the screen follows its sources: the top page of the selected tab. A page that is covered, or whose tab is left, stops, and starts again when it returns. The first page of a tab loads when the tab is first shown. A controller follows its view model only while it is on the screen, and draws once for all the changes of one turn of the main loop.
- **The download strip** sits above the tab bar while the shelf shows, as the tab bar's bottom accessory. Another tab, or a page over the shelf, hides it. It shows one download: the one that runs, or else the first that waits, or else the first that is paused, or else the first that failed. It holds the cover, the name, one line and the percentage. The line is the time left, or "Downloading" or "Updating" while there is none, "Checking the files", "Queued", "Paused", "Download failed" or "Update failed", or what a download that waits for the session lacks (section 4). A tap opens the Downloads tab. Without a download there is no strip.
- **The time left** is the bytes that are missing over the present speed. It is shown in whole minutes, rounded up, and in hours and minutes from one hour on. Below one minute it says so, and without a speed there is no time.

## 4. The shelf

**Groups.** "On this iPhone" (手机里的) holds every title whose files are on the device, also while it is updated. "Not downloaded yet" (还没下载好的) holds the others, those that download now included. A group without a title is not shown.

**Order.**

- On this iPhone: what was used last comes first. A title counts as used when a session of it starts, and when it came onto the phone. Titles without either time follow by name. The check program ([session-flow.md](session-flow.md) section 2.4) stands after all of them, also after it was used, and only while every source is chosen.
- Not downloaded yet: downloads first, in the order of the queue, then the others by name.

**Rows.** Each row has the cover, the name, one grey line and at most one button. A tap on the row opens the title's page.

| State | Line | At the end of the row |
|---|---|---|
| On the phone | When it was played last, or "Not played yet" | Start (开始) |
| On the phone, update known | "Update available" | Update (更新) |
| Update in progress | "Updating" | The percentage; a tap opens Downloads |
| Not downloaded | The size, or nothing while it is not known | Download (下载) |
| Downloading | "Downloading" | The percentage; a tap opens Downloads |
| Files are being checked | "Checking the files" | Nothing |
| Queued | "Queued" | The percentage once something is written; a tap opens Downloads |
| Queued or downloading, and waits for the connection, which is on its way | "Connecting to Steam" (正在连接 Steam) | As before |
| The same, and nothing connects any more | "Not connected to Steam" (没连上 Steam) | Try again (重试) |
| The same, and no sign-in is kept any more | "Sign in to Steam again" (要重新登录 Steam) | Sign in (登录) |
| Queued, and waits for Wi-Fi | "Waiting for Wi-Fi" (正在等 Wi-Fi) | As for "Queued" |
| Paused | "Paused, 40%" | Resume (继续) |
| Failed | "Download failed" or "Update failed" | Try again (重试) |
| Cannot be downloaded | The reason that the library gives | Nothing |
| A tap on Download, Update, Resume or Try again waits for the connection (section 11) | "Connecting to Steam" (正在连接 Steam) | Nothing |
| An added program whose folder is gone; it stays in the first group | "Its files are missing" (文件不见了) | Nothing |
| The check program, which the app brings | "Comes with Paneport" (Paneport 自带) | Start |

- With the largest text sizes, what stands at the end of a row stands below the name and the line instead.
- An added program's line starts with "From a file" (从文件添加), then a middle dot and the rest.
- **When it was played last** is said by the calendar of the phone: "Played today", "Played yesterday", "Played on Sunday" up to six days back, then the day and the month, with the year when it is another one.
- The row never says that a title cannot start. Its page says it, with the reason, and so does the start itself.
- Start opens the title's page, which starts the title by itself (section 11).
- Download, Update, Resume and Try again ask the library at once. When it refuses, its sentence is shown in an alert, headed "Not downloaded" (没能下载) or "Not updated" (没能更新), and the row stays as it is. Where only Steam is missing, the tap brings it (section 11). Sign in does the same for a download that waits in the queue.

**Covers.** The view of covers has the same groups and headers as the list, as a grid of tiles without a card: the cover (2:3), the name and the line, one line each and without "From a file", for which a tile has no room, in as many columns as fit at 104 pt or more, and in fewer with the accessibility text sizes. A download shows a thin white bar at the foot of its cover, on a dark band, because a title's own cover can be as bright. A tap opens the title's page, and a context menu offers the row's action where there is one; for a percentage its entry is what a screen reader says for it.

**The head of the page.** A large title, and under it one line on the preparation that a game needs (C-0006): "Ready to play" (已准备好，可以直接玩), "The first start takes a few seconds to prepare" (第一次开始时会准备几秒), or, after a failure that only a new launch cures, "Close and reopen Paneport to play" (要重新打开 Paneport 才能玩). A head without this state shows no line, and neither does a shelf without any row, which has nothing to start. So the line comes together with the first rows. The row of the check program is one, and can be started: with it alone the line shows, although the shelf counts as empty (below). A blank one keeps its place, because iOS puts the title too high, beside the buttons, when a line comes after the first layout, and leaves it there until the list is scrolled.

- **＋** holds "Get from Steam" (从 Steam 下载), which opens the search with the scope of titles that are not downloaded, or the sign-in for a player who is not signed in, and "Add a program from a file" (从文件添加程序).
- **⋯** holds the view, list or covers; the source, all, Steam or from a file; and "Show tools and soundtracks too", which is off at first.
- The view, the source and that switch are kept in the app's settings.

**Trouble with Steam.** The shelf works without a connection, so trouble stands below the second group, or below the first when there is no second one: "Paneport cannot reach Steam. The list may be out of date." The same place says when Steam gave no information for some apps. Pulling the page down reads the library again, or connects again with the kept sign-in. It does so too after Steam refused the logon, after another client took the session, and after the player opened a new sign-in and left it (S8.6.6), where nothing connects by itself before the next start of the app. A sign-in that a sign-out could not delete stays unused.

**Added programs that cannot be read** hide no Steam game. The place for trouble says so, or the empty shelf does, and pulling down reads them again.

**The empty shelf** uses iOS's own page for missing content: "Nothing here yet", one sentence, and the button "Sign in to Steam", with "Add a program from a file" below it. While the first list is read, the same page says that Paneport is reading it. Where nothing connects any more with a kept sign-in, it says that Paneport cannot reach Steam, or "Not connected to Steam" where no attempt failed, and pulling it down connects. A shelf that is empty only because of the chosen source says that, with a button that shows everything. With Steam alone chosen it also says what is wrong with Steam, or offers the sign-in. The page scrolls, which iOS leaves off for a view of the app's own: with large text, or on a phone that is held sideways, it can be taller than its place. The check program is no title of the player's, so with it alone the shelf is empty all the same: the page then stands below its row and scrolls with it (`EmptyShelfView`). On a phone that is held sideways there is little room below the row, and iOS's page would have its button outside the screen. The same words and buttons stand beside each other there.

**Changes in place.** The list can hold thousands of titles. A row keeps its object while its title stays in its group, progress changes one row and no more, and the controls animate what moves.

## 5. The search

- The field stands where iOS puts it: in iOS 27 under the title of the page, with the scopes All (全部), On this iPhone (手机里) and Not downloaded (还没下载) below it.
- The results are the shelf's rows, in one list, by name. Without a text it lists everything in the scope.
- Every word of the text has to be in the name, in any order. Capitals, accents, punctuation and marks such as ™ make no difference: "glass tides harbor" finds "GLASS TIDES™ Harbor", and "half light" and "half-light" find each other. A title that Steam gives no name is found by its number.
- Without a result iOS's own page for an empty search is shown, with the text that was looked for.
- The search leaves the choice of the source on the shelf alone, and follows the switch for tools and soundtracks.

## 6. Look

- The interface is black, white and grey. Colour comes from the covers. Glass is only on bars, buttons, menus and sheets, never on the list.
- All colours are iOS's own, so that they follow the light and the dark look: `systemGroupedBackground` behind, `secondarySystemGroupedBackground` for groups, `label` and `secondaryLabel` for texts. Red is only for deleting and ending.
- All texts use the system's text styles and grow with the size that the player chose in iOS: `headline` for a row's name, `subheadline` for its line. Whatever can be touched is at least 44 pt high.
- Symbols are SF Symbols, whose license binds them to Apple's platforms, so no file of the repository holds one.

Trials in the simulator on 2026-12-24 and 2026-12-25 taught six things about these controls, and those of 2027-01-01 two more:

1. The main button of a page is a filled button. Prominent glass in black or white draws its title too faint to read, or not at all in the dark look.
2. iOS fixes the height of the strip, so the text in it stops growing at `extraExtraLarge`.
3. A mark beside a value needs a holder as high as the value's button, or it stands too high.
4. The percentage at the end of a row ends where the buttons end.
5. The first section of a page without a header needs a smaller inset at the top.
6. iOS holds an alert back while a sheet or the search field comes or goes, and shows it about a second later. So an alert that a page asked for counts as there until it was shown and is gone. An alert over a sheet goes away with the sheet. So the shelf closes its sheet before it asks for an alert, and asks again once the sheet is gone. While the search is open, the frame presents a page's alerts and the page does not know of them, so whoever looks for the topmost controller starts at the window's root. What covers the whole frame is held back in the same way, also when it is asked for while the frame itself still comes. So `FrameCover` counts a cover as there until iOS has shown it and it is gone. Before that was so (run 52049707940), a first start that came back at the next launch could stay for good, with buttons that did nothing.
7. A list measures a cell again by itself when something changes in it, but iOS misses some of that and never catches up. The row of a download kept its height when its bar went, with a gap in it, in all of 16 trials (run 53084572137). The head of a title's page kept its height when its line came while the page still came in, in 12 of 40 openings on a busy Mac: the line did not show, and the button was pressed flat. A cell that asks for a new measure (`InvalidateIntrinsicContentSize`) helped the row and not the head, which still missed 9 of 40. Once the list laid itself out again, none of 88 was wrong. So a cell that builds its own parts compares the height that they need with the one that the list measured, and tells the list (`FollowingCell.Refit`).
8. iOS can also miss that the words of a button in a row need another width. A download that waits in the queue has no button. When Wi-Fi came back, its "Pause" stayed 24 points wide, which is the width without a word, and the word was cut off on both sides. Asked for its size, the button named the right one, and neither a new layout nor a new drawing brought it there (run 53130032556). With a call of `InvalidateIntrinsicContentSize` after the new words none of 8 trials was wrong, and without it all of 8 were (run 53132045621). So every button in a list whose words can change gets them in one way, which makes that call (`Styles.Configure`).

**Covers.** A title without a cover gets a plain one: the first letter or digit of its name in a pale tone on a dark one. The pair of colours comes from a fixed list, chosen by the title's identity, so that it never changes. A Steam title shows its own cover, which fades in over the plain one once it was loaded ([library-and-downloads.md](library-and-downloads.md) section 17). Steam's covers are half as high again as they are wide (2:3). The tiles, the page of a title and the page after a game show them whole and give the plain ones the same shape, so that a grid stands level. The small ones in the rows and in the strip are cut at the top and at the bottom.

## 7. What the app remembers

`last-used.json` lies beside the app's settings, in the settings folder of C-0004 section 4, as the games' own rates do. For each title it holds its identity, when a session of it last started, and when it came onto the phone, or, for an added program that was removed, the Windows files in which it ran, and nothing else.

- The start of a session writes the first time. The end of an install or of an import writes the second; an update writes none. A title that was on the phone before the file existed has neither until it is started.
- `LastUsedRecorder` writes them for as long as the app runs, whichever page is shown. It counts a Steam title as arrived when the library showed it as not installed and now shows it as installed. The library begins empty and then reads the disk, so its first list is no arrival.
- Removing an added program removes its times. Where it was started, its entry keeps the Windows files in which it ran (`prefix`, with the names of a title's file), because its saves stay in them. The same program gets them again when it comes back ([compat-db.md](compat-db.md) section 4), and the entry then holds its times alone. An added program that was removed with its Windows files (section 11) leaves nothing: no time and no such note. A Steam game that is removed keeps its entry, so that the line on its last play is still right when it comes back. Signing out of Steam, or a logon of another account, forgets the Steam games that are not on the phone, as the library forgets its list.
- The file is written in one step, as the settings are. A file that cannot be read counts as empty, and the store says so to those who need to know what was played.
- The times never go into a log, a record or an export.

The shelf's view, its source, the switch for tools, whether downloads keep to Wi-Fi, the developer mode, whether a preparation has worked once, how far the first start is and whether the titles from before have the notes of their Windows files are app settings, in `settings.json`. The pages of all tabs live side by side, so a page writes only its own fields over the saved settings, and never a whole copy that it holds. While the file cannot be read, nothing is written. A file whose content is not valid counts as the defaults, as it does at a load, and is replaced.

## 8. Checks

- **Unit tests** cover every rule of sections 3 to 5, 7, 11 to 15 and 18 to 27 on Windows, with the fakes of `tests/Shared` and a clock that the test moves.
- **The pictures** (C-0011 sections 1 and 4). After a walk that passed, `eng/mac/take-native-pictures.sh` takes a picture of each page in the simulated iPhone that the walk left up for it, so that no second one has to boot. With `--native-page <page>,<page>` the test flavor shows these pages over invented titles in place of the app's own, one after the other. Once a page is on the screen, it writes the page, the language and the look to `native-page.txt` in its caches folder, or what failed. It counts as a failure when the head of a title's page or the row of a download has another height than its parts need, or a button in it is narrower than its words, which the walks look at too (`CellSizes`). The script takes the picture only when that line names what it asked for. Then it removes the file, and the app shows the next page. A page that reports an error fails the job, and so does an app that ends early, also after its last page. An app that takes more than 1500 MB is ended and fails too, and the log says what its main thread was at: one in a loop without an end would take the whole Mac with it, and the log of the job. A page that does not come while nothing says why gets a second try in a new launch.
  - Many pictures share a launch, because a launch takes 15 to 60 s on the runner, and a page after another one a few seconds.
  - **A simulator that stops answering.** A simulated iPhone takes all of GitHub's Mac, which has three cores and 7 GB. In about one job of four it stops answering, or the whole Mac does, and that says nothing of a page. So on GitHub's runner the script does its work in a child process, whose time it keeps itself. When that ends without a verdict on the pages, the script ends the simulator, and a second child takes only the pictures that are missing, in a new simulated iPhone. A page that failed is final and gets no try in another simulated iPhone. When the second child ends without a verdict too, the job fails. Its last line then names the pages that had failed, or the page that stopped both.
  - Which pictures, each in light with Chinese texts and in dark with English ones:
    - The shelf as a list, scrolled down, as covers, at the covers of what downloads, with a row that waits for the connection to Steam, and empty but for the check program, and the search with and without a result. The test app draws the covers of its titles itself; two titles have none.
    - The page of a game that can start, of one that is not downloaded, also while its button waits for the connection to Steam, of one that downloads, of an added program, and of the check program. The first one also scrolled to the card of its presets, with the menu of a setting open, with the question before a removal, after the export from that question, with what the developer mode adds, and its advanced settings.
    - The page of a game that may be tried without Steam with the choice off at its top, with the question before it turns on, and with the choice on at its end, and the pages of a game that copy protection may keep closed and of one that an older Paneport downloaded, whose program nobody knows, the latter also with the menu of its button open. The page of the first of them also for a player who is not signed in, and without a connection.
    - The sheet that adds a program, before and after a folder was chosen.
    - The downloads from their top and at their end, without any, and with the question before a cancel. What waits in the queue while the app connects, cannot reach Steam, and needs a sign-in: among the downloads, on the page of a title, and for the sign-in on the shelf. What waits for Wi-Fi, among the downloads.
    - The settings from their top and at their end, and with the question before the developer mode. The defaults from their top and at their end, and with an open menu. The frame rate by heat with "Balanced", and with "Custom" and points of its own. The list of the licenses, the text of one, the developer mode, and one of its pages that Avalonia draws.
    - The first start at each of its steps, the sign-in with its form, also as a tap on Resume opens it, the wait for the approval, the field for a code and a QR code, the input check with much held at once, and the help.
    - The sheet that gets the phone ready as it asks, waits, finds nothing connected and has failed, the page after a game that ended, after one that closed by itself, after one that may need Steam and after one on a browser engine, and the line about the last run in the list and over the covers.
    - The pages over the sheet that adds a program: the one that receives from a computer while it waits, with an unfinished folder, with a computer that is connected, with files that arrive, with the question on the way back, with a folder that changed, without room and without Wi-Fi, the one of a zip as it asks, while it unpacks and without room, and the sheet with the line about an unfinished folder.
    - The places of the file manager, a folder, empty, with two entries ticked, with something to put into it, with the menu of an entry open, with the question before a deletion, and with the one about a name that is there already, and the folder of a title whose update is not finished.
    - The presets of a program from their top, and with the menu of one open, the sheet of a code that goes out and of one that comes in, with its macro, and the presets of the defaults.
    - A running game on the app's own screen of a game, with an invented harbour in the place of its picture, and always on a phone that lies on its side: while it starts, with the on-screen gamepad over a dark and over a bright picture, with three of its controls held, with the keys of a shooter and those for pointing, with the panel that adjusts the controls, for a new key and for what a button sends too, with the button of the menu chosen and moved, with the smaller picture chosen and in another shape, beside a game that draws upright, with the app's own keyboard, its second page and the keyboard at the top, with the old gamepad, with the notice over the check program, with the notice of a very hot phone, with the question before its end, and with the menu over a dark and over a bright picture, with a controller, with the developer mode, above the app's keyboard, and on its page of the presets, with a preset of the title's own and a shared one among them. In English the notice, the menu, the menu with a controller and the one with the developer mode, the keys of a shooter, four pages of the panel, the keyboard and the menu's page of the presets.
  - The shelf, full and empty, its covers, the first game's page, the page of a game with the choice to start without Steam on, the page of one whose program nobody knows, the page of a game without a connection to Steam and of one whose download needs a sign-in, the sheet with a chosen folder and with the line about an unfinished one, the page that receives with an unfinished folder, with files that arrive and with a folder that changed, the one of a zip, the downloads, also while they wait for a sign-in, the settings, the defaults, the frame rate by heat, the first start, the sign-in, also as a tap on Resume opens it, the input check, the sheet that gets the phone ready, the page after a game, the line about the last run, the places of the file manager, a folder, also the one of a title whose update is not finished, the menu in a game with its page of the presets and the notice over it also with a very large text size.
  - The shelf, full and empty, the first game's page, the downloads, the settings, the defaults, the frame rate by heat, the first start, the sign-in, the sheet that gets the phone ready, the page after a game, a folder and the page that receives with an unfinished folder also on a phone that lies on its side.
  - `--pages <names>` takes only the pictures of the named pages, for a change that touches no other. A name that no page has fails.
  - **The walk of the native pages** is the page `walk`, a launch of its own. The test flavor (`NativePageWalk.cs`) taps rows, buttons and tabs through UIKit, changes the view, looks at the covers before and after a sign-out, types into the search, lets downloads run, have their files checked and end, refuses requests, and covers the page and comes back. It also opens the pages of titles, chooses a limit and resets it, answers questions with no and with yes once the alert holds the texts and the buttons of its question, one of them while iOS still brings the alert, answers the question before a removal with "Export saves first" and waits for the result on the page (over an exporter of samples, which touches no file), follows a download on its page, adds a program through the sheet, finds that its page offers to start it at once, and removes it. It takes the sheet away as iOS can, and waits for it to come back, and it has requests refused while the sheet comes and goes. On the downloads it compares the covers of the rows, taps each kind of button, asks the list for the menus of a long press, moves and cancels downloads, and empties the list. From the defaults it opens the frame rate by heat, where it chooses presets, steps a number of "Custom" and moves the hot point past the cool one and back; what a finger does there it asks of the point itself. In the defaults it chooses a resolution, which a title's page that follows the default then shows, and takes it away again. On that title it opens the advanced settings, chooses the faster way to run, changes the Windows files of a title that has been started after a no and a yes, and takes the title's own settings back. In the settings it turns "Download on Wi-Fi only" off and on, of which the library has to hear each time, reads a license, taps the version seven times, answers with no and with yes, opens every page of the developer mode, and turns the mode off. A page that Avalonia draws has to show its own view, and the keyboard has to go when such a page is left. It opens and leaves one ten times and compares the memory after the third and the last time. After each step the list has to hold the rows that the view models hold, each in its own cell, with buttons of at least 44 pt, and a title's page and the sheet have to show the texts of their view models. The value of a setting has to end where its row ends and to take no more room than it needs. A switch or a stepper has to stand inside its row and over none of its texts. The title of the shelf has to stand below the buttons of the bar once the line under it is there. A step that differs is named and fails the job. What only a finger can show stays with the iPhone: swipes, pulling down, opening the menus, and tapping the buttons of an alert, because the walk answers without a tap. The walk of every page (`PageWalk.cs`, C-0011 section 4) goes over the app's own services and has neither a game nor an account ([ios-app-head.md](ios-app-head.md) section 10).
  - **The walk of the first start** is the page `first-start-walk`, a launch of its own with a phone on which nothing was set up. It opens the shelf's sheet before it is known whether a sign-in is saved, and once more over the first start. It leaves the sign-in with a password in its field, which has to be empty then. The wait for the approval, the empty shelf and the input check while a game runs are also shown in the largest text that iOS offers, where no part may be cut off or out of reach. It signs in by the approval, by a code after a wrong one, and by a QR code that changes, with a cancel after each, then with a failure and at last with an account. The sample session goes where the walk sends it and asks nobody. Then it reads the help, goes through the last steps to the shelf, where only the check program has a row and the page of an empty shelf stands below it, and looks into the settings file at the beginning and at the end. In the settings it opens the input check, with everything held at once, without a controller, and while a game has the input, and from its last row the page of the check program and back. The check has to be the first to get a key, and every button of a controller has to have a symbol in iOS.
  - **The walk of a start and an end** is the page `play-walk`, a launch of its own, in which the last game was cut off. A phone of the samples (`SamplePhone.cs`) says how the helper app, the preparation and the game go, and puts the clock forward. The walk reads the line about the last run in both views, sends the report and closes the line. Then it starts the added program from the shelf, which asks nothing, and leaves the sheet with "Not now". It goes on without the helper app, reads the help on the sheet, tries again, waits until nothing has connected, and swipes the sheet away while the preparation works, after which no game may start by itself. It starts once more after a preparation has worked, when the sheet may not ask, and lets it fail. At last the phone gets ready, the game starts by itself, runs for 42 minutes and ends, and the page after it closes the app. At each step the sheet has to be as tall as its page, and the line, the sheet and the page after the game are also shown in the largest text that iOS offers. The line has to be level with the rows, and the page after the game has to stand in the middle of the free screen. This walk and that of the first start also look at a picture of each filled button, whose title needs a contrast of 10 to 1: a view does not know that iOS changed the color of a text.
  - **The walk of the file manager** is the page `files-walk`, a launch of its own, over an invented tree in the folder of the sample games (`SampleFiles.cs`). It opens folders, makes one and renames it, copies a picture into it and answers once with keep both and once with replace, moves one of the two back, deletes it after a no and then with a yes, unpacks an archive, and ticks two entries, with which the tab bar has to go and come back. Then an update of a title is paused while its folder shows: the reason and its button have to come below the rows, the button has to lead to the title's page on the same tab, and the way back to the folder, from which both are gone with the update. After each step the list has to hold the entries of the view model, each in its own cell. The check program may be no place.
  - **The walk of receiving** is the page `receive-walk`, a launch of its own. The sample phone is reached at the Mac's loopback address, and a sender of our own (`SampleSender.cs`) plays the browser on a computer with the requests of [receiving.md](receiving.md) section 4. The walk opens the sheet and taps its row, and the page has to show the address and the code. The computer types a wrong code and the right one, and sends half a folder. The back button has to ask, and no swipe may take the page away. After a no the page stays, and after a yes the sheet has the gray line and the phone is not reached any more. With a new code the computer goes on where it was, and the sheet has to show the program of the folder. Then the app goes to the background and comes back while a computer is connected, which has to be heard again with the same code. It sends a zip, whose page unpacks it with one button, and the sheet has to show the program in it, without the zip. At last the app's own look at the phone's addresses runs once, which may fail nowhere; what it finds on the Mac does not count.
  - **The walk of the presets** is the page `presets-walk`, a launch of its own, over the presets of two titles. It makes another preset the default, changes the kind that is played with and the switch of the touch mouse, and looks for each in the title's own settings. It types a code without its end, which has to be refused with a reason, gives the whole one as iOS's paste button does, and uses the preset. It renames it, takes its code out and compares the clipboard, copies the preset to the other title, shares it there, where it gets a number because the first title has one of that name, finds both at the first title, and deletes the shared one after a no and a yes.
  - **The walk of a start without Steam** is the page `without-steam-walk`, a launch of its own, over invented Steam titles (`SampleSteamGames.cs`). It taps Start on the shelf for a game that may be tried, which opens its page with the question, and cancels it, then taps Start on the page and cancels once more. It turns the switch on through its question, once with no and once with yes, sees it on, and turns it off, which may ask nothing. After each step the page has to offer Start, the switch has to show what the view model says and carry its own words for VoiceOver, no launch may have begun, and the page has to show the texts of its view model. Then it taps Start on the shelf for a game whose program nobody knows. That only opens its page, whose button has to hold the menu of the programs. The first of them is chosen there, and the game may then be tried. At last nobody is signed in. The button of the first game's page opens the sign-in, and its end has to lead back to the same page, which waits for the list and then offers Start. When Steam is out of reach, the button has to connect again and ask for no sign-in. Then nobody is signed in once more, and the walk taps Resume among the downloads: the sign-in has to come over them with its note and to lead back there, and the library has to be asked a second time without another tap. Without a connection, a tap on Download on the shelf has to leave the row waiting until Steam is there. The page of the same title has to wait in the same way, four times over, each time with a tap while it still comes in. At last downloads wait in the queue. Without Wi-Fi the one that ran has to stand among the next ones, below which the page says when they go on. Among the downloads each has to say what it lacks while the app connects, cannot reach Steam and needs a sign-in, and to offer what brings it: Try again has to connect once more, and Sign in has to open the sign-in, which a tap on the shelf and on the title's page has to do as well. Each end has to lead back to the page of the tap, and the library has to be asked again.
  - **The walk of the menu in a game** is the page `game-walk`, a launch of its own. The added program starts on the app's own screen of a game (`RootViewController`, `DeviceGameScreen`), and the app turns the phone for it. The router's events go nowhere, and what is plugged into the Mac does not reach it, so that it changes no picture. The text of the start has to show. Then the pages have to be gone, the button has to stand at its place, a touch in the middle has to go through to the game, the on-screen controls have to be there in a picture of the screen, and a touch on each of them has to reach them. A finger of the walk's own then goes through the view of the controls on each one: it has to hold it, a stick has to follow it, and the control has to be free once the finger has lifted or iOS has cancelled it. The walk opens the menu, shows the numbers, which have to stand beside it, turns the touch mouse on and hides the on-screen controls. Each change has to reach the input at once and to be in the title's own settings. It closes the menu by a touch beside it, shows the controls again, opens the panel and moves both sliders, which the controls have to follow. Then it works the panel as a finger would, through the same object: it moves a control, makes it larger and takes both back, puts it where the panel stands, which has to move away, changes the feel of a stick, adds a control and deletes it, writes a word on one in iOS's alert, and tries the controls and comes back. It makes the picture smaller, square, smaller again, drags it and puts it back, where the picture may never be stretched and has to stay inside its room. It moves a control onto the button of the menu, which has to give way and come back, and it sizes, fades, drags and puts back that button too. On each page every text has to be readable and in reach. The title then has a preset of its own. On the menu's page of the presets it changes to the preset beside a smaller picture, to one of keys and back. For each, one card alone has to have the ring and to be selected for VoiceOver, every card has to have its picture, the texts beside the menu have to be hidden, the sheet has to lie on the screen at 680 points, and nothing on it may be cut off or lie on something else. After each, the way back has to show the main page with the new name in its row, and once Resume on that page has to lead to the game. There it also copies a preset by the menu of its card and compares the clipboard, pastes a text without a preset, which has to be refused with a reason, and then a whole code, whose picture, macros and two buttons have to show, and uses that preset: its card has to be in sight and to have the ring, and its controls have to be on the screen. It also changes a shared one that another title uses, and answers the question about it with "Only for this title", which has to leave the other title as it was. It opens and closes the menu with the two buttons of a controller, while the switch of the controls cannot be moved, and ends the game after a no and a yes, with the app's keyboard open at first, where the menu's button has to say that it hides it. Then the page after the game has to be there. Each picture of a game ends its game by itself, also under the open menu and under the question, and the pages have to come back.
  - The `pages` job keeps them for 14 days as the artifact `native-page-pictures-<commit>-<attempt>`.
- **On the iPhone** (iOS 27.4) the menu in a game, the controls and their presets have been in use since 2026-12-31; what is still to be seen there stands in the [stage log](stages/L8-dock-alpha.md). The runner's simulators have iOS 27.0. So nobody has seen these pages on iOS 26, the oldest version that the app supports.

## 9. Where today's functions go

| Function | Place | Stage |
|---|---|---|
| Library, search, filter | Library, search | S8.5.2 |
| Refresh the library | By itself, and by pulling down | S8.5.2 |
| Install, update, resume | The row's button, and the title's page | S8.5.2, S8.5.3 |
| Pause, remove, add a program | The title's page, the sheet of ＋ | S8.5.3 |
| Why a title cannot start | One line under the main button | S8.5.3 |
| Resolution, frame rate cap, frame rate when hot, sharper upscaling, aspect ratio | The title's page | S8.5.3, the aspect ratio S8.4.7 |
| Cancel a download, download it next, updates | Downloads | S8.5.4 |
| Account, sign-out, saves, licenses, version | Settings. The licenses stay reachable without the developer mode | S8.5.4 |
| Input check | Settings | S8.5.5 |
| Diagnostics, console, gates, probes, measurements | The developer mode, opened by seven taps on the version | S8.5.4 |
| How a title starts, the technical reasons, the notes of its report | The title's page, while the developer mode is on | S8.5.4 |
| Sign-in | The first start, and Settings when signed out | S8.5.5 |
| What to do when something goes wrong | Help, in the settings and on the first start | S8.5.5 |
| JIT setup | Its details in the developer mode; the preparation before a game | S8.5.4, S8.5.5 |
| The notice after a crash or a session that was cut off, and its export | One line on top of the shelf | S8.5.5 |
| The prompt to relaunch after a game | The page after a game | S8.5.5 |
| Defaults, own settings, frame rate by heat | Settings, the page of the defaults and that of the frame rate by heat, and the title's page | S8.5.6, S8.5.7 |
| Program language | The page of the defaults, and the title's page | S8.5.6 |
| Touches on the game | The mouse of the control preset, in the panel over the game (section 26) | S8.5.17 |
| How programs run, translation memory, Windows files | The page of the defaults, and a title's advanced settings | S8.5.6 |
| The menu in a game, keyboard, performance numbers | The game | S8.5.8 |
| The measurement of ten minutes | The menu in a game, while the developer mode is on | S8.5.8 |
| On-screen controls shown or hidden | The menu in a game, the title's page, and the page of the defaults | S8.5.8 |
| Opening, copying, moving, renaming, deleting, unpacking, importing and sharing files | Files | S8.5.9 |

## 10. Open points

- **English names.** The mock-up is Chinese. "Library" stays the English name of the shelf, as in the app today.

## 11. The page of a title

One page for every title, a Steam game or an added program. It offers what Paneport itself can set, and nothing of a game's own options or saves, because nobody can fit it to each game.

**Where its rules come from.** `TitlePageViewModel` in `src/Paneport.Core/ViewModels/Shelf` says what the page shows. It holds one of the two view models of the Avalonia pages, `SteamTitleDetailsViewModel` or `TitleDetailsViewModel`, which keep the rules on downloading, checking, starting and removing, with their tests. `TitleSettingsViewModel` holds `GameGraphicsViewModel` in the same way. So no rule exists twice.

| Part | Holds |
|---|---|
| Head | The cover, the name and one grey line: "From a file" (从文件添加), or "Steam" and, behind a middle dot, the size once it is known. Below it the rating, as a shape and words |
| Main button | One filled button over the whole width, which says what a tap does now |
| The line under it | Why the title cannot start, what the latest request answered, or how the last session ended. Above that, the export of this title's saves, while it runs with a bar, or its result. Without such a thing there is no line |
| Settings | Resolution, frame rate limit, frame rate when hot, upscaling, aspect ratio and program language, one row each. While the on-screen controls show and the preset in force gives the picture beside them a shape of its own, the row of the aspect ratio says "Set by the control preset" (由操作预设决定) and has no menu ([control-presets.md](control-presets.md) section 12). Only for a title that is on the phone |
| Presets | A section of its own with a card: the picture of the preset in use with the words on its controls, its name and its kind. A tap opens the page of section 27. Only for a title that is on the phone, and where presets are kept |
| Advanced settings | A row in a section of its own, which opens them. Only for a title that is on the phone |
| How it starts | For an added program whose folder holds more than one: which file starts. For a Steam game: the switch "Start it without Steam" and a note under it where the game may be tried without Steam, and the row of the program when none is known, when the player chose one, or when a game that may be tried has more than one |
| ⋯ | What is needed rarely: pause or cancel a download, and remove the title. Without an entry there is no button |

**The check program** has the grey line "Comes with Paneport", its settings and its presets, and no rating, no row for the program and no ⋯. Under the button stands what it is for: "Shows what arrives inside Windows: gamepad, keys, mouse and touch, the picture and the sound. To play a game afterwards, close Paneport and open it again." Why it does not start, or what became of a start, takes the place of these words.

The rating shows only when a report counts for what this phone runs. "Untested" shows nothing, and neither does the rating of another build or another program. A green circle stands for "Perfect", an amber square for "Playable" and a red diamond for the three below, always with the words.

**The main button.** The first row that fits counts:

| State | Button | The line under it |
|---|---|---|
| Neither on the phone nor in the player's list, and no sign-in is kept, as after a sign-out | Sign in to Steam | That the games can be downloaded after it |
| The same, and Steam is out of reach | Try again, which connects to Steam once more | That Paneport cannot reach Steam, and to look at the connection |
| The same, and the list is on its way | Download, grey, with the waiting sign | What it waits for |
| The same, and the list is there | None | That it is not in the library any more |
| A tap on the button waits for the connection | The button as it was, grey, with the waiting sign | "Connecting to Steam" |
| A download in the queue or under way, for which no sign-in is kept any more | Sign in to Steam, with the bar | That it goes on after the sign-in |
| The same, with a kept sign-in and nothing that connects any more | Try again, with the bar. It connects once more | That it is not connected to Steam, and to look at the connection |
| Downloads, updates, or waits for it | The percentage with a bar. A tap opens Downloads | "Downloading", "Updating" or "Queued", or what it waits for |
| The files of a download are checked | "Checking the files", grey, with iOS's waiting sign | None |
| Paused | Resume | "Paused, 40%" |
| The download failed | Try again | What went wrong |
| Not on the phone | Download, with the size. Grey when Steam's list does not offer it | None, or why it is grey |
| Has an update | Update. Grey while a session of it runs | That it has to be updated first |
| Starts now, or its files are being checked | Start, grey, with the waiting sign | What happens now |
| Needs Steam's own software, which is not there | Download, with the size, and then the percentage | What it is for |
| Needs Steam's own software, and nobody is signed in | Sign in to Steam | Says so |
| The check of its files came to nothing | Check again | Why |
| Nobody knows its program, and its folder holds one | Choose a program. A tap opens the menu of the program's row, which stands at the end of the page | That Paneport does not know which one, and that it can be changed later |
| Starts only while the player's list has it, and no sign-in is kept | Sign in to Steam | That it can be tried once the game is found in the list |
| The same, and the list cannot be read | Try again, which connects to Steam once more | That Paneport cannot read the list, and to look at the connection |
| Can start | Start | None, how the last start ended, or that the game will most likely not open |
| Cannot start | Start, grey, with the waiting sign while the player's list is on its way | Why |

- The answer to the latest request, such as a download for which there is no space, takes the place of the line until the next request.
- **Where Steam is missing for a download.** Download, Update, Resume and Try again need the player's sign-in. A tap on them does the same on this page, on the shelf, in the search and among the downloads (`DownloadRequests`), by what the library says is missing ([library-and-downloads.md](library-and-downloads.md) section 12).
  - **No sign-in is kept:** the sign-in opens over the page of the tap, and its end leads back there. At its top it says what comes next (section 16). The download then goes on without another tap, but only where its size is known, which the sign-in says, because the phone may be on a mobile connection. The size of an update is known only once it has begun, so a new update takes one more tap. A player who leaves the sign-in takes the tap back with it.
  - **A sign-in is kept, and there is no connection:** nobody is asked for a new one. The row or the button waits while the kept one connects, and the library is asked once more. If Steam is still out of reach, the alert or the line says so, and the button is back for the next try. A resume has nothing to ask Steam first, so it goes into the queue at once and waits there.
  - **What waits in the queue says what it lacks,** because the player asked for it already and no tap may follow: the connection that is on its way, Wi-Fi, a connection that nothing tries any more, or a sign-in ([library-and-downloads.md](library-and-downloads.md) section 12). The first two come by themselves. For the last two the button of its row and of this page brings it: Try again connects, and Sign in opens the sign-in as above. After that the download goes on whether its size is known or not. A connection is never called a missing sign-in, and the other way round.
  - **During the wait,** which can take about a minute, the player can go on. Once the page of the tap is left, the alert of the lists says a refusal (section 4). Where the try shows that no sign-in is kept after all, the sign-in opens in the tab of the tap, and only once when several titles wait there. A sign-out ends the wait, and nothing is asked.
- When the files of a Steam game were never checked, the page has them checked, once each time it is opened. "Check again" shows only after that.
- Before the page says or offers anything of a Steam game's protection, its program or a 32-bit program, it has the files checked once, if this run of the app has not done so, because an old stored result can be wrong ([steam-classification.md](steam-classification.md) section 11).
- **In plain words.** The page never names a marker or a field of the compatibility database. An added program with a file of Steam's in its folder gets one sentence: Paneport cannot tell whether it is the original, and the game starts when it is downloaded from the player's Steam library. The technical reasons, the way a title starts and the notes of a report show while the developer mode is on (section 15).
- **An added program's start** (C-0007 section 5, C-0008 section 5). Nothing is asked before it. When the program carries Steam's copy protection, the line under Start says that it will most likely not open, and Start stays. The line stands below what the page says of itself, such as a change of the program. The first start from the shelf waits on the page for a tap, so that the player can read it; once the program was started on this iPhone, the shelf starts it as any other. The files of a title whose record an older version wrote are checked once when its page is opened; meanwhile the button waits, with "Checking the game's files.", and so does a start from the shelf ([session-flow.md](session-flow.md) section 3.1).
- **A start without Steam** (C-0007 section 5). A Steam game that this version cannot start through Steam's software may be tried without Steam: one with only Steam's files, and also one with copy protection, or for which it cannot be ruled out, with a line and a sentence in the question that say so. Which button, line and section the page shows then is the table of [start-without-steam.md](start-without-steam.md) section 6, with its texts.
  - A tap on Start or on the switch asks before the choice turns on. "Try it" saves it and starts the game, "Turn on" only saves it, and a cancel changes nothing. Turning it off asks nothing.
  - A choice that cannot be saved, because the file cannot be written or comes from a newer Paneport, says that the settings could not be saved, and nothing starts.
  - While the switch is shown, the sentences that the game needs Steam's own software do not show, neither under the button nor among the reasons. The developer mode shows "Without Steam" as the way of starting once the choice is on.
  - The section also shows while the choice is on and the game is not in the player's list any more, so that the choice can be taken back.
  - The page only offers and asks. Whether a start may go ahead is checked at the start itself (start-without-steam.md section 5).
- **A tap on Start on the shelf** opens this page too, and the page starts the title by itself: a question, a refusal and what goes on have their place here. When the files have to be checked first, it waits for that, and it starts nothing when the player has left the page by then, nor an added program with copy protection the first time (above).
- When the preparation is missing (C-0006), a sheet comes over the page and gets the phone ready (section 20).

**Settings.**

- Each row shows the value that the next start uses, on a pop-up button. A value that the player set for this title carries the mark "Changed" (已改), and one that comes from the title's reviewed entry carries "Recommended" (推荐). The value stands at the end of the row, and a long one, such as the name of a file, wraps before the name of the row does. With the largest text sizes it stands below that name.
- The first entry of a row's menu takes the title's own value away, and names what this gives: "Use the default (100%)", or "Use the recommended one (75%)" where the reviewed entry has a value. A value that the user's defaults set wins over the reviewed one (C-0008 section 1), so the row then shows it, without the mark, and the entry reads "Use the default". The other entries are the values that the Avalonia page offers. The entry in force is ticked. Choosing the value that the default gives makes it the title's own all the same, so that it stays when the default changes one day. The menu in a game does otherwise (section 26).
- A frame rate limit in force holds the frame rate however hot the phone gets. The row "Frame rate when hot" then says "Not used", cannot be opened, and the note under the rows says why.
- **On-screen controls and program language** read and write `play.controls` and `play.locale` of the title's device entry. Both are preferences: the title's own value, then the user's default, then the reviewed value, then the app's own (`auto`, and for the language the phone's first one where the app offers it, else `en-US`, [compat-db.md](compat-db.md) section 4). The row of the language shows the one in force. Of the four values of `play.controls` the row offers two, Shown (显示) and Hidden (不显示), and shows `onScreen` and `controller` as what they come down to ([input.md](input.md) section 8).
- The card shows the default of the kind that is played with. Its picture is drawn anew only when the preset reads otherwise than before, and it is at most 400 points wide, because on a phone that lies on its side it would fill the screen. Its chevron stands beside the name, not at the end of the row, where it would take width from the picture. Its place is there before the preset is read.
- The note under the rows counts the settings of this page and of the advanced settings. It says how many of them are the title's own, or that all follow the defaults, and "all of them are this title's own" only when every one of them is. When a change could not be saved, it says that instead, and the row goes back.
- "Use the defaults for all" (全部改回默认) stands below the advanced settings while there is something for it to take away. It takes the title's own `graphics`, `play`, `controlPresets`, `jitPoolMiB` and the translator's key `TSOEnabled`, and nothing else: not another option of the translator, not the program that starts, and not `prefix`, because the title's saves lie in those Windows files. So the note can still count them when the button has gone. The presets themselves stay in their files, and the list of section 27 offers them. The note also says when there is a choice of control presets to take away, but does not count it.
- A change is saved at once and counts from the next start.

**The advanced settings** (高级设定). `TitleAdvancedViewModel` shows one group, "Compatibility" (兼容), and shares the state and the saves of the title's page. Each row has the marks and the first entry of the other rows, by the order of the compatibility fields (C-0008 section 1): the title's own value, then the reviewed value, which keeps "Recommended", then the user's default, then the app's own.

| Row | Field | Entries |
|---|---|---|
| How programs run (运行方式) | `translator.TSOEnabled` | "Safe" is the title's own `1`, "Faster" its `0`. The first entry removes the key |
| Translation memory (翻译内存) | `jitPoolMiB` | 256, 512 and 896 MB, and the title's own size when it is another one |
| Windows files (系统环境) | `prefix` | "Shared" and "Its own" |

- **Noted Windows files.** A title's first start notes `prefix` in the device layer (C-0008 section 5), so an entry there is not always a choice. The mark "Changed" shows only where it differs from what the reviewed value, the default or the app's own gives, and only then does the note count it.
- The check program has no row for the Windows files, because it always uses the shared ones ([session-flow.md](session-flow.md) section 2.4).
- While nothing is noted, the menu has the first entry and both choices, and a choice is saved at once.
- Once something is noted, there is no first entry, and the other choice asks first, in an alert: the saves stay in the old Windows files, and the program does not see them until it is changed back. A no changes nothing.
- The footer says to change these only when the program does not open or fails, and explains the mark "Recommended" where a row has it. The problem of a failed save stands there instead of both.
- While the title's record cannot be written, no row can be opened.

**Asking first.** Removing a title and cancelling a download that has written something ask first, in an alert, as iOS asks before it deletes an app. For an added program with control presets of its own the question adds that they are deleted too ([control-presets.md](control-presets.md) section 6). The page of a removed program closes by itself. The page of a removed Steam game stays and offers the download.

**The export before a removal** (S8.5.30, [save-export.md](save-export.md) section 9.4). The question has one button more, above the others: "Export saves first" (先导出存档). It closes the question, removes nothing and exports this title. The page shows the line and the bar, and then the result. While an export runs, of anything, "Remove from this iPhone" asks nothing and says that files are being copied or exported.

**Windows files of its own.** A title can have Windows files that no other title uses, about 700 MB with its saves in them. The question before its removal then says so and has three buttons, as iOS has two ways to remove an app: "Remove only the game" (只删游戏), which keeps them, stands first; "Remove its Windows files too" (连系统环境一起删除), which is red, deletes them; and Cancel. The button of the export stands above them as a fourth, and the text then also says that saves in other places of these Windows files are not exported. The shared Windows files are never deleted.

- The Windows files go first ([runtime-ios.md](runtime-ios.md) section 7), and the title only when they have left their place. Where they cannot, nothing is removed, and the page says that the removal could not begin.
- Nothing is deleted while a Windows session is there. No title is removed, with or without Windows files of its own, while files are copied or saves exported ([file-manager.md](file-manager.md) section 3), which the page then says. The title does not start while it is removed this way. Its page is busy, says that the game's files are being deleted, and offers no action, also where the player went back and opened it again.
- Where the Windows files have gone and the title then stays, for example because the phone refuses to delete a file, the page says exactly that.
- A Steam game keeps its entry and its times in both cases. Before its files go, the entry notes that it ran in Windows files of its own (`prefix`), where it says nothing yet, so that nothing later moves it to the shared ones.

**The strip.** The page covers the shelf, so the download strip is not shown above it. It belongs to the shelf alone (section 3).

## 12. Adding a program

"Add a program from a file" opens a sheet over the shelf. Its rules are those of `ImportViewModel`, which `ShelfViewModel` holds as long as the sheet is open.

1. **The folder.** One row opens iOS's own picker for a folder. The next one, "Receive from a computer" (从电脑接收), opens the page that receives a game over the local network, and says in gray what of an unfinished transfer is there. Folders and zips that wait in the app's Import folder stand below. A tap chooses a folder, and opens for a zip the page that unpacks it.
2. **The program.** The name, which can be changed. The programs in the folder, when there is more than one, with a tick at the chosen one. Its size, the space that is free, and whether the files are copied or moved. The likely program is chosen beforehand and marked "Probably this one" (多半是这个): the one of a reviewed record, or else one in the uppermost folder that is no helper, such as an uninstaller, a setup, a crash reporter or a redistributable, and among those one that is named like the folder. When the folder holds only such helpers, one of them is chosen in the same way. The player can change it here and later on the program's page.
3. **The tick** in the bar adds it. While the files are copied, a bar shows how far it is, with "Cancel the copy" below it, and neither a swipe nor the cross closes the sheet, because nothing else would show that the copy goes on.
4. At the end the sheet closes, the shelf reads its programs again, and the new program's page opens.

**The two pages over the list**, the one that receives and the one that unpacks a zip, are pages of the same sheet with a back button, and [receiving.md](receiving.md) section 8 says what they show. There is at most one of them. What arrived, or what a zip became, goes on at point 2. While files arrive, the back button and a swipe down ask first. While a zip is unpacked, nothing leaves the page.

What went wrong stands in the sheet, and the player can choose another folder. When iOS takes the sheet away by itself, as two quick taps in its picker can make it do, the sheet comes back with what was chosen.

## 13. The downloads

The first page of the Downloads tab. `DownloadsPageViewModel` groups the downloads by what they do.

| Group | Holds | Line | At the end of the row |
|---|---|---|---|
| Without a heading | The download that runs. Below it a bar, how much of how much is written, and the percentage | The time left and the speed. Without a speed "Downloading" or "Updating", and before and after the bytes "Reading the list of files" and "Checking the files" | Pause, or what brings Steam |
| Next (接下来) | The queue in its order | "Queued" with the size, or with the percentage once something is written | Nothing, or what brings Steam |
| Stopped (停下来的) | Paused and failed ones | "Paused, 40%", or what went wrong | Resume, or Try again |
| Updates (可以更新) | Titles on the phone with a known update that is in no other group | "Update available" | Update |

- A group without a row is not shown. A row that goes to another group stays the same row, so that UIKit moves it.
- With the largest text sizes the button of a row stands below the name and the line.
- **Below the running download** one sentence says whether it goes on when the player leaves the app, or that iOS did not allow that. While neither is known there is none, and neither is there one while the download needs a sign-in or a new try to connect.
- **While downloads wait for Wi-Fi,** the one that ran stands among the next ones. It has no bar there, so its line says how far it is: "Waiting for Wi-Fi · 40%" (正在等 Wi-Fi · 40%). Below the group stands that they go on with Wi-Fi and an open Paneport, and that the switch in the settings lets them use cellular data.
- **While something holds all downloads,** such as a game that runs, the line of each one that waits says so.
- **While the session is missing,** the line of each one that waits for it says what it lacks, and the button is Sign in or Try again where only the player can bring that (sections 4 and 11). A running one that has such a button has Pause behind the long press.
- **What is needed rarely** is behind a long press, and once more behind a swipe to the left: "Download next" and "Pause" for one that waits, and the cancel. A long swipe alone runs nothing. A known update has no such menu.
- **Cancelling asks first** once something is written, and the question names the game, because the list holds several. Its other answer says "Keep downloading" for a download that runs or waits, and "Keep it" for a stopped one, with which nothing goes on.
- A refused request shows in an alert, as on the shelf. A tap that needs Steam brings it, as on the title's page (section 11). Meanwhile the row says "Connecting to Steam" and has no button.
- A tap on a row opens the title's page on this tab. The percentage on that page then leads back to the list.
- Pulling down reads the library again, or connects again as on the shelf (section 4). An empty page can be pulled down too.
- **Without a row** iOS's page for missing content says so. Its button leads to the search among the titles that are not on the phone, or to the sign-in while no sign-in is kept. A player whose connection is on its way or lost is not asked to sign in again, as on the shelf.

## 14. The settings

A list in groups. `SettingsViewModel` keeps the rules on reading, saving, signing out and exporting that the Avalonia page has, and `SettingsPageViewModel` says which rows show. A change is saved at once.

| Group | Rows |
|---|---|
| Account (账号) | Whether Steam is signed in, or that a kept sign-in connects to Steam or cannot reach it. "Sign in to Steam" while nobody is signed in and no kept sign-in is on its way. "Sign out of Steam", which asks first, while there is a sign-in to remove. Below them what went wrong with the last sign-out |
| Without a heading | The switch "Download on Wi-Fi only" (只在 Wi-Fi 下载), in an app with a Steam library ([library-and-downloads.md](library-and-downloads.md) section 12). Below it what it does, or that the change could not be saved |
| Without a heading | "Defaults" (默认设定) opens the page of the defaults (section 23). Its second line says what is there, and the text below the group that new games and programs start with these |
| Without a heading | "Check controller and touch" (检查手柄和触摸) opens its page |
| Saves | The export of everything, with its progress and a cancel while an export runs, also that of one title from its page. Its result stands here only after an export of everything. Below the group that saves are not backed up, and what the export copies |
| Without a heading | "Help" (遇到问题) opens its page (section 19) |
| About | The version, the licenses, Paneport's own license and the source |
| Without a heading | The developer mode, only while it is on |

- **One list for every page of this kind.** `RowsPageViewModel` holds groups of rows, and `RowsPageController` shows them: a fact, a way to a page, a button, a menu, a stepper or a switch, each with iOS's own control. The licenses and the developer mode are such pages too.
- An entry of a menu that needs an explanation has it in its second line.
- A value stands at the end of its row, or below the name where there is no room. A name of a file that wraps is cut at any letter, so that iOS adds no hyphen to it, which would look like a part of the name.
- **The licenses** are a list of the components, and a tap opens the text, which can be selected. The notice that LGPL 2.1 section 6 asks for stands below the group "About", so that it shows without a tap.
- The state of JIT is no setting. It moved to the developer mode, and a title's page leads to the preparation when it is missing.
- The sign-in and the check of controller and touch have pages of their own (sections 16 and 17).

## 15. The developer mode

- **Opening.** Seven taps on the version, each within three seconds of the last one. From the third tap on, the row says how many are left. Then an alert says what the mode is and asks. A yes adds the row at the end of the settings and brings it onto the screen, and a no changes nothing. A tap on the version while the mode is on says that it is on.
- **Its page** has the switch that turns it off, the diagnostics, and the details of the preparation. A group with the test programs shows where the app's head has them, which is the device test flavor.
- **Closing.** The switch asks first. Then the row goes, and the player is back in the settings. No record is deleted.
- **On a title's page** a group "Developer" (开发者) shows while the mode is on: the app ID or the file that starts, the launch path, the reasons in the words of the compatibility database, and the notes of its latest report.
- Whether it is on is the app setting `developerMode`.

**The pages inside** stay Avalonia pages (C-0001 section 4). `HostedPageController` puts one onto the stack of its tab, with iOS's bar and the swipe back, in an `AvaloniaView` of its own beside the one over the game. A trial in the simulator on 2026-12-26 (iOS 27.0) showed how such a view behaves:

- It is laid out and drawn, also while the app's other view stays behind the frame.
- It makes no room for the keyboard. So its lower edge follows iOS's guide for the keyboard, and a page with a text field ends above it.
- iOS 26 and later also go back on a drag to the right anywhere in the content. On the check of controller and touch, where a finger drags for the page's own sake, the touch area refuses that gesture itself (`TouchArea` in `InputCheckCells.cs`). The sign-in has iOS's own behavior, and nobody has tried a drag along typed text on a device. Neither is verified on device.
- Only its disposal ends the top level that belongs to it. The controller does that when its page has left the stack. The app keeps its one frame for its life.

## 16. The sign-in

`SignInViewModel` keeps the rules that it has had since M7.1: what it asks Steam for, what it does with the password, and what each end of an attempt says. `SignInController` shows its states. The page lies on the stack that asked for it, the first start's or a tab's, and goes back by itself once the account is there.

| State | What shows |
|---|---|
| Form | The name and the password, that the password goes only to Steam, "Sign in", and "Use a QR code". Above the buttons what went wrong with the last attempt. Above the fields what comes after the sign-in, where a tap on a download led here (section 11) |
| Steam is asked | iOS's sign for a wait and one line in the middle, and Cancel at the end of the screen |
| The Steam app is asked | "Approve the sign-in in the Steam app" and what to do there in the middle, "Enter a code instead" and Cancel at the end of the screen. The page goes on by itself, so no button says that the player has approved |
| A code is asked for | Where the code comes from, a field that is in use at once, "Send the code", and Cancel. A code that Steam did not take is said below the field |
| A QR code | The code on white, also in the dark look, for the Steam app of another device, and Cancel. Steam replaces it every few seconds |
| No sign-in may start, because a test needs a process without a secret ([steam-service.md](steam-service.md)) | iOS's page for missing content says so |

- **What comes after it.** "Once you are signed in, Paneport downloads Paper Boats (2.4 GB)." (登录后会接着下载…) tells the player that the download goes on by itself, with what is left of it. Where the size is not known, the line only says why the page is there: "Sign in first, then you can update Paper Boats." (先登录，再更新…).
- The fields tell iOS what they are for, so that it can offer a saved password, or a code that has just arrived. iOS corrects nothing in them. The password goes from the field to the view model with each letter. The field is empty as soon as the view model is, and when the page is left, because UIKit keeps a page for a while.
- The fields lie on a card with a line between them, as a list has its rows. A touch anywhere in the row reaches the field.
- The buttons of a wait are the page's own and not those of iOS's page for missing content, because iOS sets two plain ones there only 36 points apart, and a finger needs 44. A filled one and a plain one, as on an empty shelf, stand 50 points apart.
- The button that leads back to the first start shows no name. "Welcome to Paneport" is so long that it pushed the title out of the middle.
- The keyboard goes when the form does. The page scrolls above it.
- VoiceOver goes to what went wrong when it appears, in the form and below the field for a code.

## 17. The input check

`InputCheckViewModel` keeps the rules of [input.md](input.md) section 11: when it reads, and that nothing is kept or logged. `InputCheckController` has the title of the row that opens it, "Check controller and touch", and shows a list in groups as the settings do: what the page is for, each controller, the keyboard, the mouse, and an area for the fingers.

- **A controller** is drawn with iOS's own symbols for its buttons, filled while they are held. A dot shows where each stick is, and a bar how far each trigger is pulled. The same stands below in words, which VoiceOver reads. Without a controller the group says how to connect one.
- **Values that change many times a second** are drawn once for each turn of the main loop. A line of text keeps the most lines that it had, so that the page below it does not jump.
- **The area for the fingers** takes every finger that begins in it. No gesture of the page takes one away, neither the scrolling nor the swipe back. The pointer of a mouse is no finger there, because the mouse has a line of its own. VoiceOver leaves the fingers in it to the area.
- **Keys.** While the page reads, it is iOS's first responder and keeps every key that iOS gives to the app, and every button that comes as one, so that none does anything else. What a controller or a keyboard does on an iPhone beyond that has not been seen yet.
- **The last row**, "Game check" (游戏自检), opens the page of the check program, with the note "See whether the same arrives inside Windows." It starts nothing by itself. Where the library does not have the program, there is no such row.
- While the page reads nothing, because it asks iOS for the devices, a game has them, or the app was in the background, iOS's page for a wait or for missing content says so.

## 18. The first start

A phone on which nothing was set up yet shows a page over the whole frame, with three steps on a card and the buttons of the step that comes now.

| Step | Done when | Buttons |
|---|---|---|
| 1. Bring your games in (接入你的游戏) | An account is signed in or its sign-in is kept, or a title is on the phone or was added | "Sign in to Steam", "Add a program from a file" |
| 2. Set up the helper apps (装好助手应用) | The player says so, because iOS tells no app which others are installed | "The helper apps are set up", "Why are they needed?", which opens the help |
| 3. Choose a game (选一个游戏) | | "Go to the library" |

- **Who sees it.** After the shelf has loaded for the first time, the frame decides once. The page shows where nobody is signed in, no sign-in is saved, and nothing is on the phone or was added; the check program does not count. While it is not known yet whether a sign-in is saved, the frame waits. A player may have gone on meanwhile: then the shelf comes back, and a sheet or an alert that is open stays until it is closed. Added programs that cannot be listed bring no first start, because the phone may be set up. Settings that cannot be read count as new, and "Not now" ends the first start.
- **Leaving and coming back.** The app setting `firstStart` says `begun` once the page has shown, and `done` once it has ended. A player leaves Paneport to install the helper apps, and iOS may end it meanwhile. So a first start that has begun comes back at the next launch, whatever is on the phone by then.
- **The way out.** "Not now" (以后再说) stands in the bar on every step and ends the first start for good.
- **Above the shelf.** `FrameViewModel.FirstStart` is a stack of pages of its own, for the sign-in and the help. `FrameCover` presents it over the frame, and the shelf below stays in the window and goes on following the library. So the sheet that adds a program is the shelf's own and comes over the first start. The first start ends at the shelf, also when a program was added meanwhile.
- When an account is signed out, the page goes back to step 1. A kept sign-in that only connects, or cannot, keeps step 1 done.

## 19. The help

A list of four questions with their answers: why the helper apps are needed, what to do when the preparation keeps failing, why a game may have closed by itself, and whether saved games can get lost. The settings open it, and so does the second step of the first start. Its last row sends a problem report, by the rules of section 22. The answer on the preparation asks for a relaunch of Paneport and of nothing else: the runs on the iPhone of 2026-12-26 have shown that this is enough (see [jit.md](jit.md)). It adds the one thing that the player can look at when StikDebug cannot connect, which is the VPN that lets StikDebug reach the iPhone. The help, the sheet and the JIT page name two apps for it: Clash Mi, the only one in StikDebug's own guide on 2026-12-31, and LocalDevVPN, which all our runs on the iPhone have used. The first start names neither and sends the player to that guide. Nobody has tried Paneport with Clash Mi yet.

## 20. Getting ready for a game

A game can start only after the helper app has prepared the phone, once in each run of Paneport (C-0006). The launch checks the title first, so a game that cannot start says so before the helper app opens. When the preparation is all that is missing, a sheet comes over the page on which the player tapped, and the game starts by itself once the phone is ready.

| Step | When | Heading | Buttons, besides "Not now" (以后再说) |
|---|---|---|---|
| Asks | The helper app was not asked for yet | "Get ready to play" (准备开玩) | "Continue" |
| Waits | It was asked for, and nothing has connected | the same | |
| Works | From the connection until the phone is ready | "Getting ready" (正在准备) | |
| Not opened | iOS did not open StikDebug | "StikDebug did not open" (没能打开 StikDebug) | "Try again", "More help" |
| Not connected | Paneport has been in front for ten seconds since then, and nothing has connected | "Not connected yet" (还没有连上) | "Try again", "More help" |
| Failed | The host gave up, which only a new launch cures (C-0006 section 5) | "It did not work this time" (这次没准备好) | "Close Paneport", "More help" |

- **It asks only until a preparation has worked once.** The app setting `preparationWorked` says so. From then on a start opens the helper app at once, or when the player is back if Paneport is not in front, and the sheet shows how it goes on. Recelilious chose this on 2026-12-26.
- **The start goes on by itself.** When the phone is ready and the player is back in Paneport, the sheet asks for the launch of its title again, one time. It goes when the game's screen comes, or when the launch says something that the page below shows.
- **"Not now", or a swipe down, forgets the title.** A preparation that is under way goes on in the host, and no game starts by itself afterwards. The next start finds the preparation where it is by then.
- **The ten seconds** count only while the app is active, and begin anew when the player comes back to it: iOS stops the app while StikDebug is in front. Once they have run out, the step stays until the next try or a connection, also when the player leaves to turn the VPN on, as the step asks, so that "Try again" is there on the return. A connection that comes later still counts.
- **The help** opens on the sheet itself, as a page over the first one.
- **How tall it is.** As tall as its page, so that nothing on it has to be scrolled, and as tall as the screen for the help. With large text it grows and then scrolls. On a phone that is held sideways it stands at the lower edge, 430 pt wide. That takes a form sheet and a size with both numbers: in the simulator (iOS 27.0, 2026-12-26) a page sheet was 750 pt wide on a phone of 874 pt, whatever size its page asked for, and a form sheet with a width alone 540 pt. While it waits, a sign of waiting stands in the place of the main button, so that nothing moves.
- **Black on white.** The sheet is iOS's glass, on which the colors of iOS's own palette become vibrant by themselves. The title of a filled button is therefore plain black or white, on every page (`Styles.OnTheColorOfTexts`).
- **Above the pages.** `FrameViewModel.Preparation` is a stack of pages of its own, as the first start is, and `FrameCover` presents it. It waits until an alert that still goes away is gone, such as the question about a start without Steam.

## 21. The page after a game

One run of Paneport can hold one session (C-0005 section 2), so after a game there is no way back to the shelf, and the downloads wait. A page over the whole frame says how the game ended, and its one button closes the app.

| How it ended | Heading | Text |
|---|---|---|
| It ended, or the player quit it | "{Name} has ended" ({名字}已结束) | How long it was played, or that Paneport saw no picture from it |
| It crashed, or was stopped by something else | "{Name} closed by itself" ({名字}突然关了) | The cause, as far as it is known |
| It stopped before a picture came | "{Name} could not start" ({名字}没能启动) | The cause, as far as it is known |

- After that the text says what to do now: close Paneport and open it again.
- **Without a picture** Paneport cannot tell a game that showed nothing from one that draws in a way that it does not see (session-flow.md section 3.3). So it says that a game could not start only when it stopped within a minute with a code that is not 0. A game that ran longer did start, and one that ended soon and well only gets the sentence that no picture was seen.
- **How long it was played** is the time from the start of the game's own program to its end, without the time that the player spent outside the app, in whole minutes. The minutes in which Steam prepares a game do not count.
- A cause that is known at the end stands in the place of how long it was played, also for a game that counts as ended: a .NET program that is missing its runtime ends with a code from 1 to 255. A game that the player quit names no cause.
- A cause can be found after the end (session-flow.md section 8). The text then changes on the page.
- A game that was started without Steam and ended soon, without the player quitting it, may need Steam. What is soon is in session-flow.md section 3.3. Where no cause is known but a crash, the text says so behind what is known of the end ([start-without-steam.md](start-without-steam.md) section 7).
- An added program whose start failed, or that ended soon without the player quitting it and not with a code of 0 after a picture, gets a guess behind what is known of the end, where no exact cause is known: that its copy protection may have stopped it, or else that a file may be missing, by name where the log says one. Where its folder holds more than one program, the text adds that another can be chosen on its page (session-flow.md section 3.3).
- A game of which nothing was seen, and whose program names a graphics API that Paneport cannot show yet, such as DirectX 9, gets that as a guess, also after the player's own quit. A game from Steam that started directly with a program that the player chose, and failed or ended soon, gets the hint that it may be the wrong one (the same section).
- A game on a browser engine, NW.js or Electron, that failed, ended soon or showed nothing gets one guess in the place of all these: that it runs in a web browser of its own, which Paneport most likely cannot run yet (the same section).
- The cover stands above the text, and beside it on a phone that is held sideways, as it is after most games.

## 22. The line about the last run

When Paneport crashed the last time, or when iOS ended it during a game, a card above the first group of the shelf says so, in the list and over the covers. It scrolls with the rows. An empty shelf has no such line: the shelf looks for what the last run left only once it has a row, so nothing is lost until then.

- The rules are those of the old library page, in one place that both use: a crash of Paneport comes first, and a session counts as cut off when its record stops while the app was in front. Each is told once.
- "Most likely the memory ran out" (多半是内存不够) stands there only when the last reading was at 90 % of the limit or more.
- "Send a problem report" (发一份问题报告) offers the record of the last session as the share sheet does, and the line then says what became of it. The cross takes the line away.
- The line comes a moment after the rows, and goes with its cross. A shelf whose first row still has something above it on the screen is at its top afterwards, with the whole title. By itself UIKit keeps the rows in their place when something comes above them, and the title stood 40 pt too high, beside the buttons of the bar. When the line goes, UIKit moves the rows by its height in an animation, which began only after the app had put the list in its place, and the title could end above the screen. So the line comes and goes without an animation.
- The other view of the shelf keeps the place too. Only a list whose head has left the screen begins with the row that was its first one, because that row at the top would push the line and the title out.
- The help has the same report as its last row, for later and for other troubles.
- While the saved account name, which a report leaves out, cannot be read, no report is written or shared, and the line or the row says to try again later.

## 23. The page of the defaults

The settings that every game and program starts with, and that each of them can change on its own page. `StoredDefaults` reads and writes the user's defaults (C-0008 section 1) for `DefaultsPageViewModel` and for the page of the frame rate by heat (section 25), and the two numbers of the preset Custom in the app's settings.

- A change shows at once and is written at once, one after the other, and only the member that was changed. A change of the Windows files shows only once it is stored. The page never reads beside a save, and reads afresh each time it is shown again.
- When a save fails, the text below the first group says so, and the rows show what is stored.
- A row that is not set shows "Automatic" (自动), or for a row without that entry the app's own value.

| Group | Row | First entry | The other entries |
|---|---|---|---|
| Picture (画面) | Resolution | Automatic | 100% to 50%, as on a title's page |
| | Frame rate limit | Automatic | As on a title's page, by the refresh rate of the screen. "No limit" is stored as the refresh rate. Without a refresh rate it is not offered |
| | Frame rate when hot | None | No menu: the row names the preset and opens the page of section 25 |
| | Upscaling | Automatic | Plain, Sharper |
| | Aspect ratio | Automatic | The four shapes |
| Controls and language (操作和语言) | On-screen controls | Automatic | Shown (显示), Hidden (不显示) |
| | Program language | Automatic, with the language that this is on the phone, such as "Automatic: Japanese (Japan)" (自动：日语（日本）) | The 13 languages |
| Presets (操作预设) | A card, not a row | None | No menu: the card shows the picture, the name and the kind of the default of the kind in use, as on a title's page (section 11), and opens the page of section 27. The group is there only where presets are kept |
| Advanced (高级) | How programs run (运行方式) | None | Safe (稳妥), Faster (更快) |
| | Translation memory (翻译内存) | None | Automatic (自动), 256, 512 and 896 MB |
| | Windows files (系统环境) | None | Shared (共用), Its own (单独一份) |

- **Automatic takes the user's value away**, so that it is absent from the file. Its second line says what that means: the recommended value for tested games, and the app's own, by name, for the others. A value that is chosen is stored also where it equals the app's own, because a default that was never touched gives way to a reviewed value and a chosen one does not.
- **A row without that entry** has no reviewed value that a default could stand in the way of: no reviewed entry states a heat preset, and for the compatibility fields the reviewed value wins anyway. So the app's own value stores nothing there: "Safe" removes `TSOEnabled` from `translator`, "Automatic" removes `jitPoolMiB`, and "Shared" removes `prefix`. "Balanced" is stored like the other presets. "Faster" is `TSOEnabled` `0`, every other option of the translator stays, and a file that holds `1` shows as "Safe".
- A value in the file that no entry offers, such as a memory of 300 MB, is shown and ticked as one more entry.
- **Titles that were played before their Windows files were noted** get the note first: the files in which they ran, never the default ([compat-db.md](compat-db.md) section 4). The app's start writes it, the first time for every title that has an entry, because nobody knows which of those were played. A change of the default of the Windows files, in either direction, is stored only once no note is missing; while one cannot be written, the change is not stored and the page says that the save failed. A title's advanced settings show their rows only after the notes, so that such a title asks before its Windows files change, and while its own note cannot be written, that row cannot be opened and the footer says that the change could not be saved.
- **Below the picture** stands what the heat preset is for, and, while a limit of the defaults holds the frame rate, that it holds however hot the phone gets. The heat row stays usable, because a title can have a limit of its own. While the default control preset gives the picture a shape of its own and the defaults show the on-screen controls, it also says that the games with that preset do not take the aspect ratio from here (S8.5.26). That row stays usable too, because a title can have another preset.
- **Below "Advanced"** stands that the recommended values of tested games come first, that a program that has been started stays with its Windows files, and that a change here counts for every program without a setting of its own, from its next start.

## 24. The files

The tab Files (文件, the symbol `folder.fill`), between Downloads and Settings. A head without a file manager has no such tab. What may be done with a file is decided by the rules of [file-manager.md](file-manager.md) alone: a page asks an entry what it allows, and a work's plan what it would do and why it is refused.

**Places.** The first page lists "Program folders" (程序文件夹) with their number, "Drive C" (C 盘), "Imported" (导入的) and "Exported" (导出的), and in a second group "Own Windows files" (单独的系统环境) the drive of each title with a prefix of its own. A place that is not there has no row, except Imported, whose folder is made when it is opened. Below the last group stands that the Steam sign-in is not here. "Program folders" opens a page with one row for each title, with "Steam" or "From a file" (从文件添加).

**A folder.** Folders come first, then files, each by name without case and with numbers by their value. Each row has a symbol by its kind, the name and one grey line: the number of items, or the size. A folder that the app cannot look into says "Cannot be read" (读不到) there. The page that is shown, a folder or a page of places, is read again when it is shown again, after every work, when the app comes back to the front, and when a game or a download of a title begins or ends; not while a work is under way. Ticks and an open question stay. An empty folder says so, and a folder that is gone says that it is.

| What | How |
|---|---|
| A tap | Opens a folder as the next page, and a file in iOS's preview (`QLPreviewController`) |
| The menu, on the ⋯ button and by a long press | "Unzip here" (解压到这里) for a `.zip` archive, then Copy (拷贝), Move (移动), Rename (改名) and Share (共享), then Delete (删除) in red. What the entry does not allow is left out, and an entry without anything has no button |
| ＋ | New folder (新建文件夹) and "Import from the Files app" (从“文件”应用导入). Not there while nothing can be changed, and the reason stands below the list |
| "Open its page" (打开它的页面) | A grey button below that reason, where the reason is a download of the folder's Steam title that is not finished. It opens the title's page on this tab, where the download goes on or is cancelled, and the way back reads the folder again |
| Select (选择) | The list is edited, with iOS's ticks, and the tab bar is hidden. A bar at the bottom offers Copy, Move, Share and Delete, each only when every ticked entry allows it. While a work shows itself, its bar stands in their place |

**The preview offers no way to hand a file on.** A file that Steam installed may be opened and is not offered for sharing (C-0004 section 4). QuickLook puts its share button into a bar of its own, so the page shows QuickLook's view as a child of a page without a navigation controller, under one button, "Done" (完成).

**Copy and Move** put the entries on the desk, and a bar of glass at the bottom of every folder says what they are, with Cancel (取消) and "Put here" (放到这里). The pages of the places show the bar without "Put here". After a copy the entries stay, so that they can go into a second folder. They leave after a move, after Cancel, and when they are no longer where they were.

**One work at a time.** `FileDesk`, one for the frame, holds what is copied or moved, the running work and the refusal. From its plan to its end a work is the only one, so a second tap starts nothing. A work that takes half a second or longer, its planning included, shows in the bar, with Cancel, and another tap then says to wait. The bar says "Working" (正在处理) until the run begins, because the player may still be asked, and then what the work does and how far it is. While the player is asked something nothing shows, and the half second counts anew afterwards. Cancel ends the plan or the run without a word; the Cancel of the held entries does so too while a work is under way. Once a run takes no cancel, because it renames into place, the bar has none. A work goes on when the player leaves the page or the tab, but a share that ends then presents no sheet.

**Asking first.**

| Before | The alert |
|---|---|
| A deletion | The name, or the number of items; how many files and bytes, and that it cannot be undone. Delete and Cancel |
| Names that are there, for a copy, a move or an import | "Keep both" (两个都留), Replace (替换) and Cancel. A button whose refusal the plan names is left out, and the sentence of the refusal stands below. For folders, how many files Replace replaces |
| A move or a new name of something of Windows' or Steam's | Says that the files change, with Move or Rename and Cancel; for a move that meets a name that is there, in that alert |
| A share of folders that hold files which Steam installed | How many files stay out, with Share (共享) and Cancel. Nothing is asked where none does |

Files of Windows or of a title that Steam installed are named in the alert. A page that is left with a question open counts it as cancelled. A new name and the name of a new folder are asked for in an alert with a text field, with the part before the extension selected. A name that is not allowed is refused, and the alert comes again with what was typed. A refusal of any work shows as an alert; one that comes while an alert is up shows after it.

**iOS's own pages** come through `IFilePages`: the document picker for files and folders, several at once, whose security scope is held until the import is done; the share sheet, without the activity that saves to Photos; and the preview. What was picked is first read through a file coordinator, so that its keeper brings what is only in the cloud: the bar says "Importing" meanwhile, and its Cancel ends that too. The page goes on when the share sheet has gone, and the copies of the share stay until the chosen activity says that it is done, or until the app's next start.

## 25. The frame rate by heat

How high the frame rate may go as the phone gets warm, as a curve that the player reads and, with "Custom", moves. recelilious settled the curve and the presets on 2026-12-24; which cap follows from them is in [memory.md](memory.md) section 4. The row "Frame rate when hot" (发热时的帧率) of the defaults opens the page. The page of a title keeps its menu of the presets, because the two numbers of "Custom" exist once for the whole app.

- **From the top to the bottom:** the four presets as iOS's segments, the chart of the chosen one, with "Custom" (自定义) two rows with steppers, and a note on when the frame rate goes down and comes up again. While a limit of the defaults holds the frame rate, the note says that too. After a failed save it says only that.
- **The chart** (`HeatChart`, `HeatChartView`). Heat goes to the right and the frame rate up. iOS tells an app four states of heat and no degrees, so the chart has no scale for heat: the names Cool (不热) and Hot (发烫) stand below the two points, and it ends at the critical state. The lines stand for 24, 60 and 120 frames, and the top one for "No limit" (不限). Up to 120 the height grows evenly. The band above it holds every higher rate.
- **The curve** (`HeatCurve.RateAt`) goes through both points. From the cool point on, its frame time is linear, and the caps are its values at the four states, taken to the nearest step. To the left of that point, where no state lies, it begins without a limit and bends into the rest without a corner. It never goes below 24. The steps are a rule inside and are not drawn.
- **Only the chosen curve is drawn.** In a trial the lines of the other presets ran through the numbers of the points, and with names they stood on top of each other. Instead the curve glides to its new place when another preset is chosen, unless the player asked iOS for less motion.
- **The points of "Custom"** have a ring, and a finger drags them up and down, by whole frames from 24 to 120. The drag counts from where the finger came down, and the finger belongs to the point alone, so that the page neither scrolls nor goes back. The number rises above the finger, and the phone lets it feel each step of the caps. A point that would pass the other one takes it along, and the other one comes back with the finger. The numbers are saved once, when the finger leaves.
- **The steppers** change the same two numbers by one. They are also the way for VoiceOver, to which the chart is one picture that says both numbers. It says "about" before each, because a cap is the nearest step, and a point of "Custom" may lie between two.
- **One state for two pages.** This page and that of the defaults share what is read and saved, so the row names the chosen preset as soon as the player is back, also while the save still runs. After a failed save both show what is stored.
- **Sizes.** The chart is 250 pt high. On a phone that lies on its side it is 176 pt high and at most 560 pt wide, so that it fits on the screen with the presets. Its texts stop growing at `extraExtraLarge`, and the names on iOS's segments do not grow at all. So with the largest texts a menu takes the place of the segments, and the same sentence stands below the chart.

## 26. The menu in a game

While a game runs, UIKit draws what lies over it: the on-screen controls ([control-presets.md](control-presets.md) section 10), the button of the menu, the menu, the panel that adjusts the controls, the numbers, the notices, and a text while the game starts or ends (`OverGameView`, S8.5.8, S8.5.14, S8.5.15 and S8.5.10). All of it is dark, whatever the look of the phone, because a game lies behind it.

- **The button** is one of the on-screen controls by its look: an ellipsis in a thin bright ring, at the top right, where it covers none of them, or in the middle of the upper edge above a smaller picture (S8.5.10). The player can move it, size it and make it fainter in the panel below, and it gives way to the controls by itself ([control-presets.md](control-presets.md) section 8). It is no glass. Glass samples what is behind it, which over a game is a new picture for every frame, and what that costs has to be measured on the iPhone first.
- **The menu** hangs from the upper right corner, where its button usually stands, and grows out of that corner, or out of its left one where the button is nearer to that, in 0.3 s; where the player asked iOS for less motion, it only fades in. It ends a little beyond that place, at the edge of the safe area, so that it covers the on-screen controls behind it up to their edge. It is one sheet of Apple's glass, 384 pt wide where the screen has that much, with iOS's own buttons, switches and segments. The glass is tinted dark, so that its white texts can be read over a bright picture too. The red title of End needs more than that: it is a lighter red than iOS's, on a ground darker than the glass, where the other buttons are paler than it. Where the largest texts leave it too little height, its rows scroll. Its page of the presets is wider (below).
- **It closes** with Resume, with a touch beside it, with the two buttons of a controller that open it ([session-flow.md](session-flow.md) section 5), with VoiceOver's gesture for the way back, and when the game ends. On the page of the presets that gesture goes back to the main page first. The menu always opens with the main page.

| Row | What it does | For how long |
|---|---|---|
| Resume (回到游戏) | Closes the menu | |
| End (结束) | Asks "End the game?" (结束游戏？), because progress that was not saved is lost, and ends it after a yes | |
| Adjust controls (调整按键) | Closes the menu and opens the panel below. Only while the on-screen controls show | |
| Open keyboard (打开键盘), Hide keyboard (收起键盘) | Opens the app's own keyboard, or hides it ([input.md](input.md) section 7.1). It stands beside the other one above the rows, so that it is in reach above an open one | Until the game ends |
| Preset (操作预设) | Its button names the preset in use, with a chevron, and turns the sheet to the page of the presets. It can be pressed once the list is read. Another one counts at once ([control-presets.md](control-presets.md) section 13). Only while the on-screen controls show or a controller is connected, which has the presets of the gamepad alone ([control-presets.md](control-presets.md) section 16) | Kept for this title |
| On-screen controls (屏幕按键) | Shows or hides them. While a controller is connected there are none, and the switch cannot be moved and says so | Kept for this title |
| Disable the touch mouse (禁用触摸鼠标) | While it is on and the app's keyboard is closed, a finger on the picture does nothing from the game's first picture on; before it a finger is the mouse, and the switch still shows the player's choice ([control-presets.md](control-presets.md) section 5). recelilious wanted it to be there only where the controls send a gamepad and nothing else, and to be on at first for the kind gamepad. It goes with the controls, too | Kept for this title and this kind of controls |
| Performance numbers (流畅度数字) | Shows or hides the numbers at the top ([session-flow.md](session-flow.md) section 6) | Until the game ends |
| Measure for 10 minutes (记录 10 分钟性能数据) | Starts or stops the measurement ([session-flow.md](session-flow.md) section 7). Only while the developer mode is on | |
| Old on-screen controls (旧的屏幕按键) | Shows the gamepad from before S8.5.14, to compare the two on the iPhone. Only while the developer mode is on, for a preset that sends a gamepad | Until the game ends |

- **The page of the presets** (`PresetsMenuPage`) is a second page of the same sheet, 680 points wide, and the page changes with a short fade. At the top stand the way back, the title "Presets" (操作预设), iOS's paste button, "Adjust this one" (调整这份), which opens the panel below and is there only while the on-screen controls show, and Resume. Below, one group for each kind holds cards (`PresetMenuCard`), four in a line: the picture of the preset, its name, and "Built in", "Only for this title" or "Shared". A white ring marks the one in use, which VoiceOver hears as selected. A tap counts at once and the page stays, so that the player can compare them; a tap on the one in use changes nothing. A preset that stays keeps its card, and so its picture is not drawn again. With the largest texts the buttons stand below the title and a line holds two cards, whose larger pictures have the words on their controls. The texts beside the menu are hidden, because the sheet leaves them no room. While a controller is connected the page has the gamepad's group alone, with the sentence that a controller works by these. A controller that connects meanwhile leaves the page open and takes the other group away. When the row of the preset goes, the sheet turns to its main page.
- **Copying and pasting in a game** (S8.5.27). The three dots in the lower right corner of a card open its menu, which has "Copy" (复制) with a line on what that is for: the code of the preset goes into the clipboard, for another title or for somebody else, and the card says "Copied" (复制好了) in the place of whose it is, until another one is copied or the menu closes. The paste button turns the sheet to a third page (`PastedPresetPage`), "Pasted preset" (粘贴的预设): the picture, the name, the kind and the number of the controls, each macro step by step, "Use this one" (用这份) and "Only keep it" (只存起来), or why the text holds no preset. Both lead back to the cards, where the new one is brought into sight, and has the ring if it is used. The texts beside the menu are hidden here too. One that cannot be stored says so below the cards ([control-presets.md](control-presets.md) section 13).
- **The panel** (`ControlsPanel`) is a sheet of the same glass at the top, between the bumpers. The controls stay in sight and change as the finger moves, on the panel or on them ([control-presets.md](control-presets.md) section 11). The game goes on and gets no input meanwhile, not even for a moment between the menu and the panel. Closing it keeps the change: with Done, with the two buttons of a controller, when a controller connects, and when the game ends. Leaving the app keeps it too, and the panel stays open ([control-presets.md](control-presets.md) section 11). The preset that the app ships stays as it is, and the title gets one of its own ([control-presets.md](control-presets.md) section 4).

| Page of the panel | What it holds |
|---|---|
| All controls | The preset's name, and beside it Menu button (菜单按钮) with the picture of that button, which chooses it where the panel covers it (S8.5.25); the size of all, 50 to 150 percent, and their opacity, 0 to 100, on iOS's sliders; Picture (画面) and Mouse (鼠标), each a button that says what is set and opens its page; Add a control (加按键), Swap sides (左右对调), and Restore (恢复成), a menu with the presets that the app ships |
| The chosen control | Its picture, its name and what it sends, with buttons that copy and delete it; the button that says what it sends and opens its page; its own size; its opacity, which is that of all, and fainter, until it has one of its own; how long a press holds; the word on it, which iOS's alert asks for. For a stick, where its middle is, its feel, and what it holds down as well at its edge |
| The button of the menu (S8.5.25) | Its picture and its name, without buttons that copy or delete; its size, 70 to 150 percent, and its opacity, 30 to 100; Put it back (放回原位), once it has a place of the player's; and the sentence that it makes way by itself and cannot be deleted |
| The feel of a stick | On the left the chart of its curve, 196 points wide, and on the right the names of the curves and dead zones, on iOS's segments, the numbers of the player's own, the switch of the double tap and a stick to try |
| Add a control | Beside a gamepad its faces as they look on the screen, and an empty button. Beside keys the app's own keyboard, on which a tap adds a key; and on iOS's segments its second page, and the mouse with the rest (S8.5.18) |
| What it sends (S8.5.18) | The same keyboard, with the key of the control lit, and on iOS's segments the parts of a gamepad, the second page of the keys, and the mouse with what the app does ([control-presets.md](control-presets.md) section 15) |
| A macro (S8.5.20) | On the left its steps, which scroll by themselves, each with a button that takes it out; below the chosen one what it does, or how long it waits. On the right Record (录一遍), Add keys (加按键) and Add a wait (加等待), the name, how it runs, its limits, and Delete macro (删掉宏) ([control-presets.md](control-presets.md) section 17) |
| The keys of a macro (S8.5.20) | The page of what a control sends, without macros and without what only the app does, and with the last steps above the keys |
| Picture (S8.5.10, S8.5.26) | Full screen or beside the picture, on iOS's segments; for the smaller picture its shape, seven outlines with their names, of which the chosen one is black on white, and an eighth for a title at 16:10, which no preset can name; its size, 30 to 100 percent of the largest, on a slider; the five colors of its border; Put it in the middle (放回中间), once it was moved; and a line which says that the game draws in the new shape or size from its next start. A tap on the smaller picture opens this page, and while it is open the picture is chosen |
| Mouse (S8.5.17) | The switch of the touch mouse where it counts; how a finger moves the mouse and how it clicks, each on iOS's segments with a line that explains it; and beside them the speed and the switches that fit ([control-presets.md](control-presets.md) section 14) |

- **Undo, redo and Try it** (试一下) stand at the top of the first two pages, beside Done. While the player tries, the panel is gone, the game has the input, and a button with the sign of the controls, which VoiceOver calls "Continue adjusting" (继续调整), stands exactly in the place of the menu's button.
- **What shows the chosen control** (`AdjustingView`) is a yellow frame with a dot at its lower right corner, which a finger drags for the size. The button of the menu and the smaller picture have the same frame. That of the picture lies on its edge, and its dot stays inside the safe area, away from the strip of the home bar. The frame is orange while the control lies on another one. A line shows where a dragged control stands in line, and the phone lets the finger feel it. Each line has a dark one under it, so that it can be seen on a bright game too. This view takes every touch beside the panel while the panel is open.
- **Where the panel stands** (`OverGamePlaces.MiddleOfThePanel`). In the middle, and where it would cover the chosen control on the left or the right, whichever covers it least. It moves once the finger has let go, and only for that. The page of the button of the menu is a little narrower than the others: above a smaller picture the button stands in the middle, and on a phone 874 points wide only a sheet of 326 leaves it free with the frame around it. The page of the picture goes to a side in the same way, and stays there while its slider changes the size. The wide pages stand in the middle, because they need nothing on the screen. The numbers are hidden while the panel is open, and a notice stands above it.
- **A control that a finger drags draws nothing.** Its pictures move with it, and only a control whose size, face or words change gets new ones. While a finger changes the size, the pictures are stretched, and drawn anew once the size has rested for 0.15 s: to draw all of them took 75 ms in the simulator (run [52473232150](https://github.com/recelilious/Paneport/actions/runs/52473232150)). While the panel is open every control is at least 20 percent strong, so that one that the game does not show can be found.
- **Kept for this title** means that a change counts at once in the running game and is written to the title's own settings (`TitlePlaySettings`, C-0008 section 5). Its next start has it too, and its page shows it as "Changed". A value that the title would have without one of its own takes its own away, so a switch that was turned off and on again leaves nothing behind, not even the same value where it was chosen on the title's page. When a change cannot be written, the menu says that it holds until the game ends. A file of the title that this build cannot read is never written ([compat-db.md](compat-db.md) section 6).
- **The texts** stand at the top in the middle: the notices above the numbers. While the menu is open on its main page they stand in the middle of what it leaves free, and their ground lets almost nothing through, because the lines of the developer mode reach down to the left shoulder buttons there. VoiceOver says a notice as soon as it comes. The check program starts with one, for about ten seconds: "What arrives in Windows lights up. End it from the menu." The texts over the game stop growing at the first of iOS's accessibility sizes, because larger ones would cover the game; the menu grows with every size.
- **The question** is iOS's alert over the game, before the end and about a change of a shared preset, which can come while the menu is closed ([control-presets.md](control-presets.md) section 13). It closes the app's keyboard first. When the game ends meanwhile, the alert goes with the menu, and the pages come back.
- **The app's own keyboard** (`GameKeyboardView`, S8.5.18) is a bar with iOS's own buttons, slider and paste button over the keys, which are one picture ([input.md](input.md) section 7.1). It is no glass: a dark ground, the keys and their words fade together as the slider says, and the bar stays as it is, so that the way back can always be seen. The menu's button stays, and stands below it while the keyboard is at the top. The panel shows the same keys (`BoardView`), at full strength.
- **Nothing here runs code of ours while UIKit lays it out**; why, and what that rules out, is in [game-view-and-overlay.md](game-view-and-overlay.md) section 3.
- **Not yet seen on an iPhone**: what the glass of the open menu costs beside a running game, the page of the presets there with iOS's paste button on it, and what [control-presets.md](control-presets.md) section 18 lists for the controls.

## 27. The presets of a program

What a player can have on the screen of a game, for one title or for the defaults. The card of the preset in use (section 11) opens it, on the page of a title above the advanced settings and on the page of the defaults. It shows the default of the kind that is played with. `PresetsPageViewModel` says what the page shows. What a change means, and what is stored, is in [control-presets.md](control-presets.md) section 13.

- **While playing** (玩的时候用): iOS's segments with "Gamepad controls" (手柄按键) and "Keyboard and mouse controls" (键鼠按键), and the switch "Disable the touch mouse" where the default of that kind sends a gamepad and nothing else, as in the menu of a game.
- **One group for each kind.** A row holds a small picture of the preset (`PresetSketch`), its name, and whose it is: "Built in" (自带), "Only for this title" (只给这个游戏) with the number of its controls, or "Shared" (共用) with who uses it. "Default" (默认) marks the default of each kind, and a tap on a row makes it the default. The picture has the places, the sizes and the words of the preset, over a sea and a sky that stand for any game, and with the border of a smaller picture. A word shows only where it can be read.
- **The menu of a row** is behind its button ⋯ and a long press: "Use as default", "Copy", "Export code", "Share with all titles" for one of the title's own, "Rename" and, in red, "Delete". A preset that the app ships has only the first three.
- **The plus** pastes the copied preset, takes in a code, or makes a new preset of one of the two kinds, which starts as the first one that the app ships.
- **Changing places and sizes** is done in the game, over its picture. The text under the lists says so.
- **Export code** (导出代码) is a sheet with the preset's picture, its text and a button that copies it and then says so. The line under the text says what a code holds, and that this is nothing about the player.
- **Import a code** (导入代码) is a sheet with a field and iOS's own paste button. Once the text holds a whole code, the preset's picture, its kind, the number of its controls and each macro, with how often it runs, take the place of the reason why not, and two buttons keep it: for this title as the default, or only in the list.
- **A name** is asked for in iOS's alert and has at most 20 characters. One that is taken, or that a preset cannot have, says so and is asked for again.
- **When a change cannot be stored**, a line under the lists says so, and the page shows what is stored.

## 28. Sources

- Apple's documentation of UIKit: `UITabBarController`, `UITab`, `UISearchTab`, `UITabAccessory`, `UISearchController`, `UICollectionView` with list layouts, `UIContentUnavailableConfiguration`, `UIButton.Configuration`, `UIMenu`, `UIRefreshControl`, `UITextContentType`, `UIView.gestureRecognizerShouldBegin(_:)`, and of Core Image: `CIQRCodeGenerator`, and the Human Interface Guidelines on tab bars, lists, searching, buttons and Liquid Glass.
- The bindings of .NET for iOS (dotnet/macios, MIT), for the names of these types in C#.
- Contracts C-0001 section 4, C-0004 sections 1, 2 and 4, C-0007 section 4, C-0008 section 5, C-0010 section 1 and C-0011 sections 1 and 4.
