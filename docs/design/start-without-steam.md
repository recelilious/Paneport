# Starting a game from Steam without Steam

| Author | Timestamp (UTC) |
|---|---|
| Claude (Anthropic), for the Paneport project | 2026-12-31T09:48Z |

The design of stage M8.6 ([brief](stages/L8-dock-alpha.md)). On 2026-12-31 recelilious chose "手机上直接试" ("try it directly on the phone") for a game from Steam that has the Steam API in its files, read the Chinese text of every changed rule, and accepted C-0007 1.8 and C-0008 1.9.

The brief says which of the stages are built. What is not built yet is written here as it is planned. What is said of the code before this stage was read at `a1ac0e42`, and section 11 names the places. What is only assumed stands in section 12.

## 1. What it is

A game that was downloaded from Steam and has the Steam API in its files cannot start today. It waits for the Dock path, which can start no game yet, because no build of Valve's client is supported. With this stage its page offers one more choice: start it without Steam.

- Paneport starts the program as Steam installed it, changes no file of the game, and puts nothing in Steam's place.
- The game finds no Steam, as on a PC on which Steam was never installed. That is not the same as a PC on which Steam is closed: there a game can start Steam by itself and go on. Whether it goes on is its own decision.
- No check is skipped, answered or removed. A check that the game makes still runs, and it finds no Steam.
- A game that needs Steam is not helped by it. It waits for the Dock path.

**The choice alone would open no game.** Without a reviewed entry the app knows neither which program starts a game nor whether the game has the protection CEG, so such a game cannot start, whether it has a Steam file or not. The phone therefore takes both facts from what Steam says about the game (section 3). This also opens the games that have no Steam file at all, and those need no choice. recelilious agreed to that as well, knowing that nobody has looked at such a game, and that one with a protection starts too where a mark is missed.

## 2. The rule

First, as today: not installed, an update is pending, the folder could not be read, or it was not checked yet. Then the first row that fits counts:

| What the phone finds | What comes out |
|---|---|
| SteamStub was found or could not be ruled out (`steamStub` true) | It does not start without Steam |
| CEG was found or could not be ruled out (`ceg` `yes` or `unknown`) | It does not start without Steam |
| No program is known | It does not start without Steam |
| No Steam API (`steamApi` false) | It starts directly, without a question |
| The Steam API, and the player has not chosen | The page offers the choice, and Start asks |
| The Steam API, and the player has chosen | It starts on the Direct path, after the checks of section 5 |

`launch` keeps its meaning: it is `direct` only in the fourth row. The last row changes no value and declares nothing about the game. It is a use of the Direct path and no third path, so what the contracts say of that path holds for it, such as the refusal of `steam.exe` and the missing cloud saves. The app calls it "Without Steam", never "Direct".

**Where each value comes from**

| Value | A reviewed entry states it | It does not, or there is no entry |
|---|---|---|
| `steamApi`, `steamStub` | The entry's value | The scan of the game's folder, as today. New: the section `.bind`, SteamStub's mark, counts in every program file of a Steam title, not only in the main one, because the main one may be a launcher |
| `ceg` | The entry's value, `unknown` included. Only the flag of a file in an installed manifest gives `yes` whatever the entry says, because the entry may come from an older build | Steam's marks (section 3), and `unknown` without them |
| The program | The entry's | With an entry that names none: none. Without an entry: the one that Steam names (section 3) |
| The player's choice | Never | The device entry. It is off until the player turns it on |

- A reviewed `steamStub` of false does not open a start without Steam by itself: the scan of the phone has to have found no sign either, and to have no doubt about the main program (C-0007 section 5). An entry may come from an older build, and an update can bring a wrapper.
- A program file that cannot be opened, or that is a Windows program whose sections cannot be read, counts as one in which SteamStub could not be ruled out, because its section names are not known.
- A reviewed `steamApi` of true does not close the choice. It says that the file is there, and that is what the choice is about.
- An added program (`local-`) stays refused as soon as it shows a Steam file. Valve's library and a replaced one have the same name, and for such a program there is no manifest to compare with, no sign that the player owns it, and nothing that Steam says.

## 3. What the phone takes from Steam

**CEG.** Steam marks it in two places that the app receives already and drops: the file flag `CustomExecutable` (128) in a depot manifest, and the keys `cegpublickey`, `checkguid` and `checkguids` in the `config` section of the app information. A key counts by its whole name, in any letter case.

| `ceg` | When |
|---|---|
| `yes` | A file of any installed depot has the flag, or one of the keys is there, also one that an earlier build left behind |
| `no` | Both hold. The manifest of every installed depot was read, and no file has the flag. The app information of the title, and of every other app from which an installed depot comes, was read whole for this download and has none of the keys |
| `unknown` | Any gap: a manifest that was not read, app information that Steam marks as incomplete (`MissingToken`), or no `config` section in it |

Valve documents none of these marks, so one may be missing. The mark of SteamStub is the name of one section from one public report, so a wrapper may be missed as well. Such a game then starts unchanged, with its protection in it, and most likely does not open.

**The program**, only for a title without a bundled entry:

1. Steam's launch options count that are for Windows or name no system, and are of the type `default` or `none` or name no type. Those for a beta or a DLC are left out. Equal ones count once.
2. An option among them with another condition, one that Paneport does not know, leaves the title without a program.
3. Where one is marked as 64-bit, those marked as 32-bit do not count.
4. If exactly one has the type `default`, it is that one. Otherwise it is the only one left. Otherwise the title has no program.
5. The option must have no arguments and must name an `.exe` by a plain relative path that fits exactly one file of the installed manifests, letter case ignored. The app notes the spelling of the file, because iOS tells letter case apart.
6. It starts in the option's working folder, checked in the same way. Without one it starts in the program's own folder.

The app never picks a program by itself and never leaves out a launcher that Steam names. It passes no arguments, because it cannot judge whether one skips a check (C-0008 section 5). How many games drop out by these rules is not known. S8.6.1 counts them on the iPhone before anything rests on it.

## 4. What is kept, where, and until when

| What | Where | Written | Forgotten |
|---|---|---|---|
| What Steam says: the flag for each depot, the keys (found, not found, not read), and its launch options | `download.json`, as optional members | With the request for the download, and when a manifest arrives | With the download |
| The same, with the spelling of each program on the disk and the names of the manifests that it belongs to | `library/.paneport/steam-<appid>/facts.json`, beside the installed manifests | At the end of an install or an update | It counts only while exactly these manifests lie beside it. An update writes it anew, a removal deletes it |
| The player's choice | `withoutSteam`, `true`, in the title's device entry | When the player says yes | When the player turns it off. An update, a removal and "Use the defaults for all" leave it |

- **Not in the library's list:** iOS may empty its folder, and a sign-out deletes it. A game without a Steam file must start offline and signed out, as games on the Direct path do today.
- **Not in the device entry:** its rules allow a Steam title no `ceg` but `unknown`, and a program there counts as another one than the reviewed one.
- **The manifests keep their format.** One yes or no for each depot is enough, and older builds of the app can go on reading them.
- **`facts.json` holds what Steam said, not what the app made of it.** `ceg` and the program are worked out when it is read. So a better rule, or a list of options to choose from, later needs no new download. Nothing in it is about the account.
- An older build of the app rejects a whole device entry that has the new member. So only `true` is written, and turning the choice off takes the member away.

## 5. Before every start without Steam

The decision is made anew from the current scan, as for every Steam title. All of these must hold as well:

1. **No update is pending**, as today.
2. **The game is in the player's Steam library.** The latest list of owned apps has it. Offline, the last list counts. After signing out there is none.
3. **The program files are Steam's.** Every program file in the folder, and a `steam_appid.txt` if there is one, is named by an installed manifest and has its length and content (SHA-1 of each chunk). Every `.exe`, `.dll` and `.sys` that a manifest names is there. A link, or a file that cannot be read, refuses the start. A program file is what the scan takes for one: `.exe`, `.dll`, and any file with a Windows program in it.
4. **Nothing of Paneport's stands for Steam:** no variable whose name starts with `steam`, no library override but the one for XInput, no file, no registry value.
5. **One start.** The app does not start the game again by itself in another way.

Why all program files and not only `steam_api`: the file manager protects the program files that Steam named, but the player can add another library, and Windows loads some of them by name from the game's folder. One of those could answer in Steam's place. The price is that a game with an added or changed program file, such as a mod, does not start this way.

The comparison needs no connection and nothing new on the disk, because the installed manifests hold the hash of every chunk. It runs at the start only, never for the page. One log line says that the game was started without Steam and what the comparison cost: files, bytes and milliseconds.

**Not covered:** the Windows files, which are drive C and the registry. What another program put there, or the player with the app's own file manager, is not looked at. Valve's own client cannot be there while no build of it is supported.

## 6. The page

It works like the switch "It has no Steam copy protection" of an added program: a section with one switch, in the same place, and a question before it turns on. A tap on Start on the shelf opens the page, which then asks or starts.

| The first that fits | Button | The line under it | The section |
|---|---|---|---|
| Not on the phone, a download, an update, a check, a start that runs | As today | As today | Hidden |
| No Steam file and nothing in the way | Start | As today | Hidden |
| CEG was found, or the scan of this run found SteamStub | Start, grey | T1 | Hidden |
| An older Paneport downloaded the game, and `ceg` or the program is not known because of that | Start, grey | T2 | Hidden |
| No program is known | Start, grey | T3 | Hidden |
| SteamStub or CEG could not be ruled out | Start, grey | T1 | Hidden |
| Only the Steam file is in the way, and the game is not in the player's list | Start, grey | T4 | Only while the choice is on, so that it can be taken back |
| Only the Steam file is in the way, and the choice is off | Start, which asks | T5 | Shown, off |
| The same, and the choice is on | Start | None, or how the last start ended. T6 when the files differed | Shown, on |

Before T1, T2 or T3 shows, the page has the files checked once, if this run of the app has not done so. An old stored result would otherwise keep a wrong line, for example when iOS ended the app between an update and its scan.

| | English | 中文 |
|---|---|---|
| Heading | Steam | Steam |
| Switch | Start it without Steam | 不通过 Steam 启动 |
| Note while it is off | Paneport cannot run Steam's own software yet. Some games may run without it. | Paneport 现在还运行不了 Steam 自己的软件，不过有些游戏没有它也许也能玩。 |
| Note while it is on | Achievements, cloud saves and online play through Steam do not work this way. | 这样启动，成就、云存档和 Steam 联机都用不了。 |
| T1 | This game has Steam's copy protection, or Paneport could not rule that out. Paneport starts such a game only together with Steam's own software, which it cannot run yet. | 这个游戏带 Steam 的防拷贝保护，或者没法排除这一点。这样的游戏，Paneport 只会和 Steam 自己的软件一起启动，现在还做不到。 |
| T2 | An older Paneport downloaded this game and did not keep something that the start needs. Update the game, or remove it and download it again. Paneport can then see whether it can start. | 这个游戏是旧版 Paneport 下载的，少了一点启动要用的资料。更新一次，或者删掉重新下载，Paneport 才能看出它能不能启动。 |
| T3 | Paneport does not know which program starts this game, so it cannot start it yet. | Paneport 还不知道该启动这个游戏的哪个程序，所以启动不了它。 |
| T4 | Paneport does not find this game in your Steam library, so it cannot start now. Sign in to Steam, go online, and open this page again. | 在你的 Steam 里没找到这个游戏，所以现在不能启动。先登录 Steam、连上网，再打开这一页看看。 |
| T5 | This game may need Steam. You can try it without. | 这个游戏可能要靠 Steam，不过可以直接试试。 |
| T6, after "The game did not start." (游戏没有启动。) | The game's folder is not as Steam sent it (“{file}”). Remove what was added, or remove the game and download it again. | 游戏文件夹和 Steam 下载来的不一样（“{file}”）。把加进去的文件删掉，或者把游戏删了重新下载。 |

**What the app says before the first try.** The question comes before the switch turns on, whether the player tapped Start or the switch:

| | English | 中文 |
|---|---|---|
| Title | Try it without Steam? | 不通过 Steam，直接试试？ |
| Text | The game will look for Steam for Windows, which this iPhone does not have. The Steam app on your phone does not help. Paneport changes no file of the game. Whether it runs is up to the game: it may close at once, stop at a message, or miss some parts. Achievements, cloud saves and online play through Steam do not work. Play for a short while first, save, quit, and check that your save is still there. | 游戏要找的是电脑版 Steam，这台 iPhone 上没有；手机上的 Steam 应用帮不上忙。Paneport 也不会改动游戏的文件。能不能玩要看游戏自己：它可能马上关掉，可能停在一条提示上，也可能少一些内容。成就、云存档和 Steam 联机都用不了。先玩一小会儿，存个档，退出再进一次，看看存档还在不在。 |
| Yes, after a tap on Start | Try it | 试试 |
| Yes, after a tap on the switch | Turn on | 打开 |
| No | Cancel | 取消 |

- "Try it" saves the choice and starts the game. "Turn on" only saves it. Later starts ask nothing.
- **Taking it back:** the player turns the switch off. Nothing is asked, and it counts from the next start. While the game starts or runs, the switch cannot be touched.
- The old line "This game needs Steam's own software to run" no longer shows for a game that may be tried, because nobody knows whether it is true.
- The developer mode shows "Without Steam" (不通过 Steam) as the way of starting, and the technical reasons as today.

## 7. When the game ends

When a game that was started without Steam ends within a minute, the page after it adds one sentence:

| | English | 中文 |
|---|---|---|
| T7 | It was started without Steam, and may need it. | 这次没有通过 Steam 启动。这个游戏可能离不开 Steam。 |

- Only when the player did not quit it, and only when no other cause is known, such as a missing runtime. A known cause stands alone. A crash is no such cause: the sentence stands behind the words about the crash.
- It is a guess and says so. A crash, a missing part and a game that wants Steam look alike from outside. So the app concludes nothing from it: it turns no switch off, tries nothing else and marks no game.
- A game that shows a message and waits longer than a minute does not get the sentence. The player reads the game's own message and quits from the menu.
- A test report on a game that was started this way says so in its `notes`.

## 8. Edge cases

| Case | What happens |
|---|---|
| Downloaded by an older Paneport, or a download that an older one began | T2. An update brings the facts as well, because it fetches every manifest again. Such a game has never started here, so removing it costs no save. A game with a reviewed entry is not affected |
| Offline | The last list and the facts on the phone are enough. If iOS emptied the list, T4 until the app was online once |
| Signed out | T4. Games without a Steam file start as today |
| Another account signs in | Its list counts |
| A refund, or a free weekend that is over | After the next look at Steam the game is not in the list, so T4. A game without a Steam file still starts, as today |
| Steam did not answer for everything at the last look | A game whose information did not come stays in the list, as today. A game whose package Steam did not describe is missing from it, so T4 until the next look |
| An update changes the files | The pending update blocks the start. Then come new facts and a new scan, and the choice stays. If the new build has a protection, T1, and the choice does nothing |
| Several launch options | The only `default`, or the only one left. Otherwise T3 |
| No launch option, or one with arguments, a script or a web address | T3 |
| A reviewed entry with `ceg` `yes` or `unknown` | T1. This is also the way to correct a wrong key, in both directions. The flag of a file cannot be corrected |
| A reviewed entry with `steamApi` `false` | It starts directly, without a question, as today |
| A new version of the app brings an entry | The entry takes over at once. The choice stays |
| The Steam API could only not be ruled out | The choice is offered. A link or an unreadable file is caught by check 3 |
| A mod, an added library, or a game that changes its own program | T6 names the file |
| A 32-bit game | Like the others. No way through Steam is planned for it |
| A game that needs what Steam sets up at a first start, such as Microsoft's runtimes | Nothing sets it up, as on the Direct path today. The game may close at once, which looks like a game that wants Steam |
| The device entry comes from a newer Paneport, or cannot be written | The page says that the settings could not be saved, and nothing starts |

## 9. Later, with the Dock path

- Once this version can start a game through Steam, Start does that, and the switch stays as the second way. While it is on, the game starts without Steam. For a 32-bit game nothing changes.
- A `ceg` of `yes` from Steam's marks then also asks Valve's client to prepare the program. What the client answers for a key that an earlier build left behind has to be seen in the Dock path's own test.
- The stage that pins a client build has to settle two things first: a start without Steam in Windows files that a Dock session has used, where Valve's folder and registry values may lie, and saves on the phone that meet cloud saves. The player has to be asked before one replaces the other.

## 10. Left out, and why

- **Asking at every start.** A game that works would ask each time, and the Dock path has to know later which way the player wants.
- **A list of Steam's launch options to choose from.** The count of S8.6.1 shows first whether it is needed. The options are kept, so it could come later without a new download.
- **Passing Steam's arguments.** The app cannot judge a switch.
- **Fetching the marks for games that are installed already.** No version was released yet, and a new download does the same.
- **Asking Steam for the license at each start.** The list is renewed at every sign-in and when licenses change.
- **A look at the Windows files.** The app can read the registry (`DockRegistryLook`), but which values a game's Steam library follows is not established, so a clean answer would prove little.
- **Turning the choice off, or changing to the Dock path, after an early end.** The app cannot tell why a game ended.
- **The old pages of the desktop app.** They start no game.

## 11. Where the statements about the code before this stage were read

Paths without a prefix are under `src/Paneport.Core/`.

| Claim | Place |
|---|---|
| No client build is supported | `src/guest/dockhost/client-pins.json` (`"builds": []`), `Dock/DockReadinessCheck.cs:56-59` |
| Direct needs `steamApi` and `steamStub` false and `ceg` `no`; a title without a program takes the Dock path | `Compat/LaunchRule.cs:33-44`, `:52-54`, `Compat/CompatPrecedence.cs:92` |
| Only Direct can launch today, and the Dock branch looks at the verdict Dock | `Launch/SteamLaunchDecision.cs:19`, `:58-61`, `Sessions/GameSessionController.cs:557-580` |
| The scan writes `ceg` `unknown`, and `steamStub` true without a main program | `Launch/SteamTitleClassifier.cs:276`, `Classification/FolderClassifier.cs:214-217` |
| SteamStub is looked for in the main program only, by the section `.bind` and the shape of the file | `Classification/FolderClassifier.cs:104`, `:222-225`, `:288-320` |
| Links, unreadable files, and what counts as a program file | `Classification/FolderClassifier.cs:151-157`, `:180-202`, `:325-346` |
| A device program that is not the reviewed one drops the reviewed values, and a device `ceg` of `no` is refused for a Steam title | `Compat/CompatPrecedence.cs:144-149`, `:226-231`, `Compat/TitleEntryRules.cs:423-431` |
| The adapter keeps three meanings of the file flags, drops the token mark, and keeps only `installdir` of `config` | `src/Paneport.Steam/SteamKit/SteamKitContent.cs:177-184`, `src/Paneport.Steam/SteamKit/SteamKitApps.cs:98-107`, `src/Paneport.Steam/Apps/AppInfoReader.cs:133-166` |
| Every download asks Steam for the app anew; the same depots answer "already installed" | `Library/SteamLibrary.Requests.cs:76`, `:103-108`, `:129-139` |
| An update fetches all manifests into its own folder, and they replace the installed ones | `Downloads/RunManifests.cs:27-28`, `Downloads/RunCommit.cs:76-99`, `Downloads/InstallCommit.cs:96-120` |
| An unknown member of `download.json` does not harm an older build | `Downloads/DownloadRecord.cs:32-33`, `Downloads/DownloadRecordJsonContext.cs:9-12` |
| A removal deletes the folder of the installed manifests, and not the device entry | `Library/LibraryFolders.cs:58`, `Library/SteamLibrary.Removal.cs:243-263` |
| `SteamTitle.IsOwned` says whether the list has the title; nothing reads it today | `Library/LibraryStateBuilder.cs:75`, `Library/SteamTitle.cs:17` (a search of `src` found no reader) |
| The list is cleared at a sign-out and for another account; an app that could not be fetched stays; an app of a package that Steam did not describe is missing; the cache is read at the start | `Library/SteamLibrary.Removal.cs:131-170`, `Library/OwnedApps.cs:96-102`, `src/Paneport.Steam/Library/SteamLibrarySource.cs:150-178`, `Library/SteamLibrary.cs:118-122` |
| The file manager protects named `.exe`, `.dll` and `.sys` files and refuses three new names, but no other library | `Files/PlaceRules.cs:59-66`, `:134-141`, `:150-153` |
| After a change of files the title is scanned again | `Files/FileManager.Run.cs:494-503`, `src/Paneport.iOS/CompositionRoot.cs:297` |
| The check of a chunk by length and SHA-1, and a plan that resolves several manifests | `Downloads/ChunkVerifier.cs:23-34`, `Downloads/InstallPlan.cs:93-118` |
| No variable that starts with `steam`; the one library override | `Launch/DirectLaunchRequest.cs:94-97`, `:114-118`, `Sessions/GameSessionConfig.cs:284-286` |
| The page's order, the switch, its question, and the start from the shelf | `ViewModels/Shelf/SteamTitleSide.cs:95-177`, `ViewModels/Shelf/AddedTitleSide.cs:95-134`, `:220-246`, `ViewModels/Shelf/TitlePageViewModel.cs:203-233`, `src/Paneport.iOS/Pages/TitlePageContents.cs:107-122`, `:157-165` |
| How an end is judged, and the paragraphs of the page after a game | `Sessions/GameSessionController.End.cs:9`, `:36-63`, `ViewModels/Shelf/GameEndViewModel.cs:70-77` |
| "Use the defaults for all" names what it takes away | `ViewModels/Shelf/TitleSettingsViewModel.cs:103-116` |
| An unknown member rejects a device entry | `Compat/StrictJsonScan.cs:163-167` |
| Shared runtimes are not downloaded, and Microsoft's are not provided yet | `docs/design/library-and-downloads.md:87`, `docs/design/development-plan.md:419` |
| A title whose `ceg` is `yes` has its program prepared by Valve's client on the Dock path | `Dock/DockLaunchRequest.cs:72` |
| No session runs `steam.exe`, and the Windows files know no address of Steam's | Paneport-wine at `7c99e191`: `dlls/ntdll/unix/unix_process.c:605-608`, `:931-932`; `loader/wine.inf.in` (no line names Steam or Valve) |

## 12. Assumed, not seen

- **The names and words in Steam's app information:** the three keys, the parts of a launch option, the type words `default` and `none`, and the words for 64-bit and 32-bit. Neither SteamKit nor Valve's public pages describe them, and the repository has no sample.
- **That CEG always leaves a mark.** One publicly known CEG game is reported to have none of the keys, and nobody has seen whether its program has the flag. To try it, a free demo of such a game is needed.
- **That `.bind` marks SteamStub.** It rests on one community report.
- **That Steam starts the option of the type `default`** when there are several. Valve's pages name the types and do not say what the client picks.
- **That Steam uses the program's own folder** when an option names none. Valve's pages do not say.
- **What Steam leaves out** of the app information when it marks a missing token.
- **What Valve's library in a game does on a system that never had Steam.** Valve's page on the Steamworks API says that `SteamAPI_Init` fails without a running client. It does not say what the library does where no client was ever installed.
- **That the comparison takes well under a second** for a usual game. Nothing was measured.
- **How many of the games with a Steam file can be played this way.** Nobody knows.

## 13. Sources

- C-0001 section 7, C-0007 sections 1, 5 and 8, and C-0008 sections 1, 2 and 5.
- **The file flag:** `EDepotFileFlag` in SteamKit2's list of Steam's numbers, <https://github.com/SteamRE/SteamKit/blob/4.0.0-Beta.2/Resources/SteamLanguage/enums.steamd>. It has a name and no comment.
- **The three keys:** a talk page of PCGamingWiki, on which an editor named the first of them in 2014 as the way to tell CEG from Steam's ordinary protection, `www.pcgamingwiki.com/wiki/Talk:The_big_list_of_DRM-free_games_on_Steam`. Only the fact was taken. The address is no link here, because the site turns the link check of CI away (403).
- **The section `.bind`:** [pe-classifier.md](pe-classifier.md) section 3, which calls it unverified.
- **What Valve says:** the pages on the Steamworks API, on Steam's DRM and on uploading a game, <https://partner.steamgames.com/doc/sdk/api>, <https://partner.steamgames.com/doc/api/steam_api>, <https://partner.steamgames.com/doc/features/drm> and <https://partner.steamgames.com/doc/sdk/uploading>.
- **The Steam Subscriber Agreement,** sections 2.A and 4.B, read on 2026-12-31: <https://store.steampowered.com/subscriber_agreement/>.

No tool that removes a protection, no emulator of the Steam API and no header of the Steamworks SDK was opened.
