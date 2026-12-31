# Dock Host

| Author | Timestamp (UTC) |
|---|---|
| Claude (Anthropic), for the Paneport project | 2026-12-23T07:52Z |

Back to the [design index](README.md).

This document is the design of M8.2's Dock host (see the [L8 brief](stages/L8-dock-alpha.md#m82-dock-host)), the headless host that lets games which need a running Steam client start while Valve's own code performs every ownership and DRM check (C-0007 sections 3, 5 and 6). Where this document and a contract differ, the [contracts](../contracts/README.md) win.

It grows with the stages of M8.2. S8.2.5 wrote section 1, on Valve's cached state, S8.2.2 wrote section 2, on the client packages and their pins, and S8.2.1 wrote sections 3 to 10 and the facts of section 2.4. S8.0.1 built the app's side of sections 4 and 6 and corrected them where the code showed it. S8.0.2 added section 1.8. The interface record, [dock-interfaces.md](dock-interfaces.md), holds **only candidates that no device run has confirmed yet** (section 9), so no build of Valve's client is supported and the Dock path refuses every start.

## 1. Valve's cached state

C-0007 section 3 says that Valve's client may cache its own login state in its folder inside the prefix, and that Paneport deletes it at every app launch before any session starts, when a Dock session ends, and when the user signs out. That cache is a sign-in token outside the keychain, the bounded exception that C-0001 section 7 item 3 records. This section lists what is deleted and how.

### 1.1 The rule for the table

**The table holds login state only.** A file enters it only if a public source says that the file can hold a credential, a token or a secret derived from one, and each entry names its source. A file that is merely written by Valve's client, such as a log or a cache of web pages, does not enter. The files that Valve's client writes into the prefix in total are a different list, which the L8 device run records (L8 brief, step 8 of the acceptance steps); it is not the table.

**The whole list is unconfirmed until the L8 device run.** The sources are public articles about the client on Windows, and none was checked against the client that runs under Wine on the device. The device run confirms the list or changes it. The deletion code and the list of section 1.8 read the table from one place, `ValveCacheTable.Entries` in `Paneport.Core`, and a test compares it with section 1.2, so that a change is one change here and one there.

### 1.2 The table

The client folder is the folder of Valve's client inside the prefix. S8.2.1 and S8.2.3 choose it. Until then the placeholder is `drive_c/Program Files (x86)/Steam`, a parameter of `ValveClientCache` with that default. A Wine user folder is `drive_c/users/<name>/`, whatever the name.

| Entry | Root | What it may hold | Source |
|---|---|---|---|
| `ssfn*`: the files directly in the client folder whose names start with `ssfn`, not in a folder below it | Client folder | Steam Guard files, with which a logon skips Steam Guard | fumik0, "Predator The Thief: In-depth analysis (v2.3.5)", malware.news, 2018-10-15, <https://malware.news/t/predator-the-thief-in-depth-analysis-v2-3-5/23582>. Check Point Research, "Infostealer riding the AI Train", 2026-10-23, <https://research.checkpoint.com/2026/infostealer-riding-the-ai-train/>. Xavier Mertens, "Python Infostealer Targeting Gamers", SANS Internet Storm Center, 2023-03-01, <https://isc.sans.edu/diary/Python+Infostealer+Targeting+Gamers/29596> |
| `config/config.vdf` | Client folder | May hold a `ConnectCache` field, with which the account logs on without an authentication prompt | fumik0 2018 (above). Check Point Research 2026 (above) lists it as login-related |
| `config/loginusers.vdf` | Client folder | The remembered accounts, with the `RememberPassword` and `AllowAutoLogin` keys that offline-mode logon uses | k1nd0ne (ForensicXlab), "Video Games Forensics - Steam", 2023-07-05, <https://www.forensicxlab.com/blog/steam>. fumik0 2018. Check Point Research 2026 |
| `local.vdf` | Client folder | `ConnectCache` under `MachineUserConfigStore`: encrypted session data (DPAPI) | Steezus (Reverse Engineering Range), "Video Game Hacks as Malware: Reverse Engineering a Roblox Executor", 2026-06-21, <https://rerange.org/video-game-hacks-as-malware-reverse-engineering-a-roblox-executor/>. McKay Development forum (node-steam-user), topic "Is it possible to extract session data from local.vdf (ConnectCache), to use it on another machine?", 2024-01-02, <https://dev.doctormckay.com/topic/4668-is-it-possible-to-extract-session-data-from-localvdf-connectcache-to-use-it-on-another-machine/> |
| `AppData/Local/Steam/local.vdf` | Each Wine user folder | The same as the line above | The same sources |

**The Windows location of `local.vdf` is unconfirmed.** The sources agree on the file and its content, but they do not agree on its folder: the forensic article names it only in the data folder of the macOS client. So both places are in the table, and the device run says which one exists.

**Never deleted:** anything under `userdata/` or `steamapps/` (saves and game files), and any file that the table does not name, such as `config/DialogConfig.vdf`. A client folder that names `userdata` or `steamapps` is refused when the cleaner is created.

### 1.3 Open items

These stay out of the table, because no source says that they hold login state. The device run may move one into it.

- The registry values under `HKCU\Software\Valve\Steam` (`AutoLoginUser`, `RememberPassword`, `SteamPath`). No source says that any of them holds a credential or a token. So no registry value is deleted and no registry edit happens.
- `htmlcache/` under `AppData/Local/Steam/` holds web cookies and session storage, according to the forensic article of 2023. The Steam web helper writes it, and the Dock host never runs the web helper (C-0007 section 6), so it is not expected to exist.
- `config/remoteclients.vdf` (host names and public IP addresses, according to the same article), `appcache/` and `logs/`.

### 1.4 The three triggers

All three call the same `IValveClientCacheCleaner`, which `Paneport.Core` declares and `ValveClientCache` implements, so that Core never depends on Steam (C-0004 section 2). `NoValveClientCacheCleaner` stands in where a build has no prefixes. `AppServices.ValveCache` carries the cleaner for the head.

1. **App launch**, before any session can start. `AppStart.TryStart` cleans every prefix first, before it starts the memory timer and the shell, and nothing starts a session before the shell has loaded. The cleanup runs on the UI thread and is small: it lists a few folders for each prefix. This also covers a crash or an end of the app by the system, which leaves the state of an earlier session behind. A failure is logged by type and never stops the launch.
2. **End of a session.** `GameSessionController` cleans the prefix that the session used, after the host's stop call has returned and before the launch flow's phase becomes Ended. It runs after every session, also a Direct one, where Valve's client never ran and the cleanup finds nothing. It never runs while the session runs: if the stop call failed, the session may still run, and the next app launch cleans the prefix. A failure never changes how the session ends. Only that session's prefix is cleaned.
3. **Sign-out.** `ValveClientCache.RegisterSignOutStep` registers a step with `ISteamLibrary.AddSignOutStep`. The library runs it after the downloads have stopped and before it deletes the token ([library-and-downloads.md](library-and-downloads.md) section 15), and the step cleans every prefix. The iOS head registers it where it creates the library.

The desktop head has no prefixes and registers none.

### 1.5 Link safety and the log

The deleter walks from a prefix's folder down, one name at a time, and at every step it asks for the name's attributes before it enters or deletes it. A symbolic link, a junction or any other reparse point is skipped and left alone, never entered and never deleted through: a linked folder anywhere on the way, including the prefix folder itself, and a linked file. A name that is a folder is never deleted. Only a regular file is deleted. It follows the rule of the save export ([save-export.md](save-export.md)), which follows no link, and it applies that rule at every step, since this walk deletes.

Names match without regard to case, because Wine keeps the case that a program wrote. The prefixes under the prefixes folder are those whose names consist of letters, digits and hyphens, which leaves out a staging folder of a prefix install that is running or was cut short. A file that cannot be deleted is counted and logged by the exception's type, and the others go on. A cleanup returns three counts: deleted, skipped (a link or a folder where a file was listed) and failed.

The log holds counts and exception types only, never a path or a file name, because a Wine user folder's name can be a person's name (C-0010).

`CleanPrefix` trusts its argument no further than the listing of the prefixes folder: the folder's parent must be the prefixes folder and its name must be a prefix's, or it is counted as skipped, logged without a path, and left alone. An entry that vanishes between the listing of a folder and the read of its attributes counts as failed for itself, and the walk of the folder goes on.

**The sign-out trigger can overlap a running session.** S8.2.6 lets the user sign out during a Dock lease, and the sign-out step does not wait for the session. A file that Valve's client holds open then fails to delete and counts as failed, and the step skips nothing for it. The cleanups at the end of the session and at the next launch cover the gap. Between the check of a name and its deletion, Valve's client could also put a link in place in a prefix that it is running in; the cleanups after the session do not have that gap, and the sign-out one accepts it.

### 1.6 Why `src/native/host` is not touched

The brief for S8.2.5 names `src/native/host` next to `src/Paneport.Steam`. The coordinator agreed on 2026-12-21 that the deletion runs from .NET instead: the session-ended event already reaches the .NET launch flow, which holds the prefix's folder, and the app's start and the sign-out are .NET code. So no host ABI, bridge member or fork number is taken, and no contract changes. The decisive cases are the same either way: the end of a session and the next launch after a crash both reach the cleaner.

Nothing in this section comes from the code of any other product; the sources are public articles about the client's files (C-0001 section 6).

### 1.7 What is not verified

The tests run on fake prefixes of synthetic files. Whether Valve's client under Wine writes these files, in these places, whether it writes others that hold login state, and whether the cleanup leaves a state from which Valve's client signs in without the token are checked only on the device (L8 brief, step 8 of the acceptance steps).

### 1.8 The list of a prefix's files

Step 8 of the L8 brief needs to know which files lie in the prefix while a Dock session runs, and which stay after the cleanup. The page "Prefix files" of the device test flavor takes both lists (S8.0.2). The shipped app has no such page.

**When the lists are taken.** No page can be opened while a game runs, because the game's screen covers the shell and its menu leads to no page, nor after it, because the relaunch prompt covers the shell until the app ends. So the page is armed before the game: a button chooses 30, 60, 120 or 300 seconds. The first list is taken that long after the session began, and the second when the launch flow's phase is Ended, which is after the cleanup of section 1.4. The first text is written at once, so that a crash of the game does not lose it, and the text with both lists replaces it. A relaunch shows it, with a button that copies the text and one that shares its file. If the session ends before the time, while it stops at that time, or while the first list is taken, the text says so. It also says what became of the cleanup: that it ran, with the numbers of files deleted, skipped and failed; that it failed with an exception; or that none ran, because the session could not be stopped. `GameSessionController.Cleanup` holds this for every kind of session. The page also lists a prefix by hand, for the lists before the first session and after the sign-out. It keeps the last five texts in `prefix-files/evidence/` of the caches folder.

**What a list holds.** For each file its path relative to the prefix, its size and the time of its last write in UTC. Of the files only `paneport-template-files.json` is opened, Paneport's own list of what the prefix template put there ([runtime-ios.md](runtime-ios.md) section 7), for the mask. A link is listed as a link and never followed, and its target is not shown; so is a name that ends in `?`, the form in which Wine keeps a link that a Windows program made. The text says how many entries could not be read, because they were locked or went away during the walk, and whether the walk stopped at its limit of 50,000 entries. A prefix that is missing, one that cannot be read and one that is a link are told apart.

**What it says of the login state.** The files that section 1.2 names are marked, and for each entry of that table the text says how many files it had in each list. It says "Gone" only when the list after the session is whole and neither a link nor a folder stands at the file's place, nor a link above it; otherwise it gives no verdict. A file with one of these names in another place is marked too and counted, because the cleanup does not know it. Such a file is what the run is meant to find.

**What is masked.** What could tell a person, an account or a machine becomes a kind and a number, such as `<id 1>`. The numbers are given out in the order of the text and hold for the two lists of a session, so two files stay two files and a file has one name in both. No hash is shown, because an account's number is short enough to find it by trying.

| Mask | What it stands for |
|---|---|
| `<digits N>` | Each run of digits in a name that contains `ssfn`, wherever the file is |
| `<id N>` | Each folder name below `userdata`; each run of six or more digits anywhere, whatever stands beside it, which covers a Steam ID of 17 digits and an account's number; and a shorter number, from two digits, that is also the name of a folder directly below `userdata` |
| `<user N>` | The folder of a user below `users`, `home` or `Documents and Settings`, and each word of its name wherever else it stands. The words of the saved Steam account's name are masked in the same way. `Public`, `Default`, `Default User`, `All Users` and the session's fixed user `paneport` stay |
| `<name N>` | A longer word that contains a user's or the account's name, and a name that holds all its words joined in another way. A name of one or two letters is found inside a word only where a capital letter or a digit bounds it, or in a script that writes without spaces. Below a user's folder, every name that is not on a short list of Windows's own, except in the folder `Steam` of `AppData`, whose names the client gives. Every file below `userdata/<id>/` except `localconfig.vdf`. A known ending such as `.sav` stays |
| `<key N>` | A run of eight or more hexadecimal digits with a letter and a digit among them, also inside a word, and a word of 16 or more characters that mixes letters and digits, except for `32` or `64` at its end |
| `<redacted N>` | A name in which the redactor of C-0012 section 4 finds a value, and one that holds an e-mail address in any script, an IP address, a UUID, a Steam ID such as `STEAM_0.1.N`, or the device's name, whole or cut to 15 characters as Windows does. A name with `%XX` in it that holds anything of this table once it is decoded |

**When the rules clash.** The name of a file of the login state wins over all others, in any place: `config.vdf` stays readable also when a user is called Config, and of `ssfn<digits 1>` only the digits are masked. Then a person's name is masked. Then a name stays readable. A name that the prefix template puts into its place stays readable there, because a masked one tells the user's name by its known neighbors: for a user called Ole Kern, a masked `kernel32.dll` beside `ntdll.dll` and `user32.dll` is easy to guess. If the template's list is missing or damaged, such a name is masked, and the text says so. A date with a time in a name is not taken for an IP address.

**The saved account's name.** The page reads it from the token store each time that it makes a text, gives it to the mask and keeps it nowhere. `SecureTokenStore.ReadAccountNameAsync` gives the name alone. The keychain item holds the token too, so its bytes pass through memory and are zeroed, but the token never becomes a string. The read does not count as a secret of a sign-in, so it does not block the first try (section 10). The text says at its top whether the name is masked, whether no sign-in is saved, or whether the name could not be read.

**What the mask cannot know.** An app ID of fewer than six digits stays readable, and a longer one is masked, because it cannot be told from an account's number. So an account's number of fewer than six digits is masked only where `userdata` names it. A name that a person typed outside a user's folder and that is neither a user's nor the account's name is not recognized, and neither is a nickname, a friend's name or another spelling. After the sign-out the account's name is not known any more. A masked name among known ones can be guessed. So the text begins with "Read this before you send it." and says this. The first try (section 10) uses the same walk and the same mask, without the account's and the device's names.

The code is `PrefixFileLister`, `PrefixNameMask` and `PrefixFileReport` in `src/Paneport.Core/Prefixes`, and the page is `PrefixFilesViewModel` in `tests/device`.

## 2. Client packages and pins

S8.2.2 wrote this section. The Dock host runs Valve's own client code, which the app never ships (C-0007 section 6): the packages are downloaded on the device from Valve's client update server, and each build that the app supports is pinned by size and SHA-256. The launch flow and the title page call it since S8.0.1, and no build is pinned yet, so nothing is downloaded.

### 2.1 The file

`src/guest/dockhost/client-pins.json` ships in the app as an embedded resource of `Paneport.Core` with the fixed name `Paneport.ClientPins.json` (the project file links it from its place under `src/guest/`). So the file needs no bundle file and no rule in `eng/release/bundle-components.json`, and the app never downloads pins. A JSON file cannot hold a comment, so the license metadata comes from `REUSE.toml`, which covers every `*.json` file.

```json
{
  "schema": 1,
  "updateServer": "https://client-update.steamstatic.com/",
  "builds": [
    {
      "id": "<text>",
      "packages": [ { "file": "<served file name>", "size": 123, "sha256": "<64 lowercase hex>" } ],
      "library": { "file": "steamclient64.dll", "size": 123, "sha256": "<64 lowercase hex>" },
      "unpackedListSha256": "<64 lowercase hex>"
    }
  ]
}
```

The pins in `packages` cover each file exactly as the server sends it, which is the plain zip (section 2.4). The pin in `library` covers one unpacked file, the library that the Dock host loads, and `unpackedListSha256` covers the list of every unpacked file with its size and hash (section 2.5).

### 2.2 Fail closed

`ClientPinReader` reads the file strictly and without reflection. Any one of these refuses the whole table, with a plain reason, and the app then behaves as if no build were supported:

- a schema number that is missing or not 1;
- an `updateServer` that is not an absolute https address, that does not end in a slash, or that carries a query, a fragment or user information;
- a build id or file name that is empty, longer than 128 characters, made only of dots, ends in `.partial` in any case (it could collide with the partial file of another package), or holds a character outside `[A-Za-z0-9._-]`;
- a build id that appears twice, or a file name that appears twice in one build, compared without regard to case (a case-insensitive file system would map both to one path);
- a size below 1 or above 1 GiB (the cap is `ClientPinReader.MaxPackageSize`);
- a `sha256` that is not exactly 64 lowercase hex digits;
- a build without a `library`, or one whose `file` is not exactly `steamclient64.dll`; its size and hash follow the rules above;
- a build without an `unpackedListSha256`, or one that is not exactly 64 lowercase hex digits;
- a property that the format does not define, one that appears twice, one that is missing, or one of the wrong type;
- a comment, a trailing comma, a byte order mark, or text after the JSON object.

`ClientPackageVerifier` accepts a package only when the build is pinned, the file is pinned in that build, and both its size and its SHA-256 match. A refusal is one of: no supported build (the table holds none), unknown build, unknown file, size mismatch or hash mismatch. A sixth outcome, that a package could not be fetched or stored, is a refusal too, because nothing was verified. An unknown build and an unknown file are refused before any request is made. Both names must have passed the reader's rules to be pinned at all, so a name such as `../x` never reaches a path or an address.

### 2.3 Where packages go and how they are fetched

Packages go to `runtime/steam-client/<build id>/<file>` under the app container (`Library/Application Support/Paneport/runtime/`, C-0004 section 4). That folder is excluded from backups, and the storage bootstrap already marks it; nothing below it needs a mark of its own.

`ClientPackageDownloader` does this for each package of a pinned build, one after the other, and stops at the first refusal:

1. A final file that exists and verifies is skipped, with no request. One that exists and does not verify is deleted and fetched again.
2. The address is `updateServer` plus the validated file name, and https only. `HttpClientPackageSource` also refuses a response whose final address is not https. That check runs after the request was sent, so the head's `HttpClient` must not follow a redirect from https to http; the stock `SocketsHttpHandler` already refuses one. There is no timeout for a body that stalls: the caller's cancellation bounds the transfer.
3. The bytes stream into `<file>.partial`, and the SHA-256 is computed as they arrive. The download stops as soon as more bytes arrive than the pinned size.
4. At the end the size and the hash are compared. On a match the partial file is renamed to the final name in one step. On a mismatch, a failure or a cancellation the partial file is deleted, and the refusal says why.

There is no resume: a package that failed is fetched again whole. A package is small enough for that, and a half-verified file would be one more state that the rules would have to cover.

**The player's download** (S8.0.1). `DockClientDownload` runs the downloader for the title page: one download for the app, started by a tap only, with its progress, a cancel, and the reason when it ends without the packages. It goes on when the page is left, and any launch that reaches the preparation of the prefix stops it, since a game needs the memory. `FindMissing` tells which packages have no final file, without reading them; the unpacking checks the pins again (section 7.2). When it refuses a package, the launch flow has every package that does not match deleted, so that the page offers it again. An answer of 404 or 410 is a refusal of its own, `NotServed`.

The logs carry the build id, the file name, sizes and reasons, never a local path. The ports are `IClientPackageSource` (the network) and `IClientPackageFiles` (stream files, which `IFileSystem` does not offer); `HttpClientPackageSource` and `PhysicalClientPackageFiles` implement them in `Paneport.Core`. An `HttpClient` is plain .NET and not a platform API (C-0004 section 2), but the iOS default handler cannot be used, so the head passes in a client that it built over `SocketsHttpHandler`, as it does for Steam's content.

### 2.4 What is known and what is not

On 2026-12-22 at 06:33 UTC Valve's public manifest of the 64-bit Windows client was read once, in memory, with one request that named a generic client and nothing else. The coordinator decided this under recelilious's delegation of 2026-12-22. No copy was kept, no hash value was written down, and no package was requested.

| Fact | Source | Status |
|---|---|---|
| The host `client-update.steamstatic.com` serves the Windows manifest over https, without a redirect, as host root plus `steam_client_win64` | The manifest, 2026-12-22 | Confirmed for the manifest on 2026-12-22, and for the six packages of the candidate on 2026-12-31, when an iPhone had them from there (section 10) |
| The manifest is text in Valve's key-value form: a root `win64` with `version`, `ostype` and one block per package, then `kvsign2` and `kvsignatures` | The manifest | Confirmed. Nothing in the app reads a manifest, because the app never follows one (C-0007 section 6) |
| Each package has `file`, `size` and `sha2`, for a plain zip named `<package>.zip.<40 hex digits>`. Most also have `zipvz` and `sha2vz`, for `<package>.zip.vz.<40 hex digits>_<bytes>` | The manifest; the meaning of the fields from an account of the Linux client (MOONGATE, "Steam Does Nothing When You Click It: Tracing Two Layered Faults", 2026-11-01) | Names and fields confirmed. Both hashes have the length of a SHA-256 value, which the account says they are |
| `version` is the time of the build in Unix seconds | Search summaries of a downgrade guide; the value read lies about 20 minutes before the manifest's `Last-Modified` time | Supported |
| Three packages have no `.vz` form, so the server must serve a plain zip at least for those | The manifest | Follows from the fields, not tried |
| Whether the server also serves the plain zip of a package that has a `.vz` form | The first try on the iPhone, 2026-12-31 | Yes, for the six packages of the candidate: each matched the size and the SHA-256 that the manifest gives for the plain zip |
| The `.vz` compression format | None | Unknown, and not needed if the plain zip is served |
| Which packages hold `steamclient64.dll` and the libraries that it loads | None | Unknown. By its name `bins_win64` is the likely one (72,768,052 bytes as a zip) |
| Whether the files of an older build stay served | None | Unknown. The manifest lists one build only, and every file name carries a hash, so a new release brings new names (section 2.6) |

The other packages of the 64-bit client, by name and zip size in bytes: `bins_misc_win64` 15,951,521; `bins_codecs_win64` 13,244,990; `bins_hardware_win64` 8,537,645; `bins_webhelpers_win64` 4,383,696; `bins_cef_win64` 148,409,163; `steam_win64` 3,416,767; `bins_hardware_all` 386,511; and the packages of texts, pictures and the client's own interface. The Dock host never runs the web helper or `steam.exe`, so `bins_webhelpers_win64`, `bins_cef_win64` and `steam_win64` are not in the pins that ship. The candidate of the first round (section 10) does hold `steam_win64`, because a library that the client needs may lie in it beside `steam.exe`. It stays out of the shipped pins until that round has shown what is needed. The unpacker leaves `steam.exe` out (section 7.2), and nothing starts it.

**Pins name the plain zip.** A pin takes `file`, `size` and `sha2` of a package, never the `.vz` form, so that the app can unpack it with .NET's own zip reader (section 7.2). If Valve's server does not serve the plain zip, this has to be decided again.

**A passage of the research note is not a source.** Line 49 of `docs/research/steam_launch_single_process.md` came from the source code of a reference-only product. The facts of this section come from Valve's manifest and the public accounts that the table names; section 9.4 lists where they agree with that line.

### 2.5 The library and the list of files are pinned too

The pins of section 2.1 cover the packages as downloaded. The file that the Dock host loads is `steamclient64.dll`, which lies inside one of them, and its interface depends on that one file. So a build also pins the library by size and SHA-256, and the Dock host checks it again just before it loads it (section 7.1). S8.2.3 added the member `library` to the format (section 2.1). It is required, and `ClientBuildPin.Library` holds it. The name is fixed, because the Dock host loads exactly that file from the top of the client folder; it is stated in the file all the same, so that a pin says what it covers. The unpacker refuses a build whose unpacked library does not match (section 7.2).

The check before each session compares the unpacked programs with a list that the unpacker keeps on storage (section 7.2). A Windows program can reach that list through Wine's Unix paths, so its content needs an anchor inside the app. A build therefore also pins the SHA-256 of the list, as `unpackedListSha256`. The same packages always give the same list, because its form is fixed. It is UTF-8 text without a byte order mark, one space stands between two fields, and every line ends in one line feed:

```text
paneport-unpacked-files 1
build <build id>
package <SHA-256> <file name>
file <SHA-256> <size in bytes> <program|data> <package file name> <path in the client folder>
```

There is one `package` line for each package, in the order of the pins, and then one `file` line for each file that is unpacked, sorted by the UTF-16 code units of the path (`StringComparer.Ordinal`). A file is a `program` when it starts with the letters `MZ`. Folders and the entries that are left out have no line. The path comes last, because only it can hold a space, and `/` stands between its names. A form of our own and not JSON, so that no change in how a JSON writer escapes a character ever changes a pinned value.

**How the values of a pin are made.** The packages' names, sizes and hashes come from Valve's manifest (section 2.4). The size and the hash of the library and the hash of the list come from an unpacking of exactly these packages: the result of `InstallAsync` states them (`Observed`), and a candidate build (section 7.2) lets it run before they are known. `ClientPinMaker` in the tests makes the whole entry of a build from its packages without the app's code, and the tests compare the two.

No build was listed when these members came, so the schema number stays 1.

### 2.6 Risks

- **Old packages may vanish.** If Valve stops serving the files of a pinned build, a device that has not fetched them cannot fetch them any more, and the Dock path waits for new pins: there is no fallback (C-0007 section 6), and the player reads that this version of Paneport must be updated (section 6). A device that has the verified packages keeps them and goes on, as long as Valve accepts a sign-in from that build, which is not known either. So a build that an evidence record covers is pinned soon after its release, and an app update removes the packages of a build only when it pins another one.
- **The host may change.** `updateServer` is confirmed for the manifest only. A wrong host makes every request fail, which fails closed.
- **A refused download costs the whole package.** There is no resume (section 2.3).

### 2.7 The table starts empty

The shipped table lists no build. A real pin enters only with S8.2.1's interface record and an evidence record of a Dock launch on that build (C-0007 section 6, C-0012). The record so far, [dock-interfaces.md](dock-interfaces.md), is tied to no build and holds only candidates, which wait for their confirmation on the device (section 9) in the rounds of section 10. Adding a build is a reviewed change to `client-pins.json`. Until then every download is refused as having no supported build, before any request, and the tests show this against the shipped file.

### 2.8 What is not verified

Everything runs on fake packages of random bytes over fake sources and files. A real download from Valve's servers, and a real pin, are not verified; both wait for the device run, which also has to confirm the interface record.

## 3. Which process does what

S8.2.1 wrote sections 3 to 10. The model is M8.1's ([pseudo-processes.md](pseudo-processes.md) section 2): one iOS process, one Wine session, and any number of Windows processes in it as groups of threads.

| Part | Where it runs | What it does in a Dock session | What it never does |
|---|---|---|---|
| The app | .NET | Checks the title, the packages and the sign-in, signs its own Steam service off, hands the token to the host, starts the session, turns results into messages, cleans up | Writes the token to a file, reads or changes a game's file |
| Native host | The app's process | Keeps the token in memory until it is taken once, starts the session and the Dock host, reports process events | Logs the token |
| `dockhost.exe` | The session's first Windows process, x86-64, built from C17 source of ours (C-0004 section 2) | Takes the token, checks and loads Valve's library, asks it to sign in, to check the license, to prepare a CEG title and to launch | Answers any of these questions itself, starts the game's program itself, loads `steam.exe` or the web helper (C-0007 section 6) |
| Valve's `steamclient64.dll` | Inside `dockhost.exe` | Everything that decides: sign-in, ownership, CEG, launch | |
| The game | A process of its own that Valve's library creates, so it needs M8.1 | Runs as on a PC. Its own `steam_api` finds the running client | |

`dockhost.exe` stays for the whole session, because the game's Steam API talks to the client library inside it. It does not keep the session alive: the session begins to end when the last process ends that is neither a helper nor the Dock host, once such a process has run, or when the player quits (C-0005 section 2, pseudo-processes.md section 7.4). The Dock host is told then and has 5 seconds to sign Valve's client off from Steam (section 4.4). The session has ended once the Dock host has ended too. If no process of the title ever ran, the session ends with the Dock host.

**What the game needs from the client** beyond a loaded library is how its Steam API finds it. Valve's public documentation says that a running Steam client is required, under the same user, with a known app ID and a license, and that the calls go through a pipe between the processes. How the client makes itself known, and which part of that `steamclient64.dll` does without `steam.exe`, is part of the interface record (section 9.2, item 7).

**The bound of that.** The Dock host announces only what is true: a client that is loaded and signed in. It sets no `SteamAppId`, `SteamGameId` or other launch variable itself, writes no `steam_appid.txt`, does not pose as `steam.exe`, and answers no request of a game or of a DRM wrapper; Valve's library does that or nobody does (C-0007 section 5). If a title turns out to need more, it does not start.

## 4. A Dock session from start to end

### 4.1 Before the session

`GameSessionController` runs these steps in this order (S8.0.1). The page of the title makes the checks of steps 2 to 4 too, through the same `DockReadinessCheck`, so the two never disagree. Any refusal before step 8 leaves the app's one session unused, so the player can try again without a relaunch.

1. **The title.** The classification and the launch decision run as for every Steam title ([steam-classification.md](steam-classification.md) section 8). A verdict of Dock takes this path.
2. **The game's architecture.** It is the `architecture` of the merged entry, which the classifier reads from the main program's header where it knows the main program. Known 32-bit x86 is refused, with a message of its own when the title uses the Steam API, which C-0007 section 6 does not support yet. A 32-bit title of the Direct path or an import starts without the Dock host ([wow64.md](wow64.md)). Many titles have no known main program, and Valve's default launch option may start another one, so an unknown architecture goes on. If the program that Valve's library then starts is one that the session cannot run, its start fails and reads as a failed launch (section 6).
3. **The build and the sign-in.** The build that this app version supports is the last one of the pin table. No build means a refusal. It comes before the sign-in, so that nobody is asked to sign in for a game that cannot start then either. Without a saved sign-in the launch is refused.
4. **The packages.** Packages that are missing are offered as a download, with their total size, and nothing is fetched without the player's tap. Nothing is written into the prefix yet.
5. **JIT and memory,** as for every launch. The Dock session holds the Dock host with Valve's library beside the game, and the title's `memoryEstimateMiB` covers them all (C-0008 section 2), so the launch adds nothing to it. An estimate for a Dock title therefore has to come from a Dock session. A title whose entry has no estimate gets no check, as on the Direct path.
6. **The prefix, the client and the library drive.** First the prefix is made or brought up to date: a folder that exists without the installer's marker is taken as somebody else's and left alone for good, so nothing may be put there before. Only then are the client's files checked against their list and unpacked if needed (section 7.2), Valve's cached state is deleted (section 1), and the library drive is set (section 4.2).
7. **Sign-off and token.** `IDockSteamHandoff` pauses the downloads and signs Paneport's Steam service off ([steam-service.md](steam-service.md) section 4). Then the saved token goes to the host (section 5). From here on every way out clears the host's token and ends the lease, which signs the service on again, also when the session never starts.
8. **Session and Dock host.** The host starts the session and launches `dockhost.exe` with the arguments of section 7.1, without captured output, so that nothing that Valve's library prints reaches the app's log. Wine's own lines on descriptor 2 are still captured, as in every session, the sign-in included: they go into the session's record and its redacted export ([session-flow.md](session-flow.md) section 8). Such a line can hold what a program passed to a Windows function, a path for example, so section 10 checks a record.

### 4.2 Where things are inside Windows

| Windows path | What it is | How it gets there |
|---|---|---|
| `C:\Program Files (x86)\Steam` | Valve's client, the folder where its installer puts it on a PC. It is the client folder of section 1.2 | Unpacked by the app |
| `D:\` | The app's `dockhost/` folder with `dockhost.exe` | The program folder of the launch, as for every program ([single-process-wine.md](single-process-wine.md) section 9) |
| `L:\` | The session's own library folder, with the layout of a Steam library and this title only | A link `l:` that the app makes in the prefix's `dosdevices`. The session's start publishes every letter that it finds there, so no interface changes |

**The session's library folder** is `runtime/steam-library/` in the app container. The app makes it anew before each Dock session: `steamapps/appmanifest_<app id>.acf`, a copy of the title's app manifest, and `steamapps/common/<installdir>`, a link to the title's install folder. It holds nothing else, so neither the game nor Valve's client is shown other titles, imported games, their manifests or `.paneport/` ([steam-classification.md](steam-classification.md) section 10). What Valve's client writes into the manifest, which may include the account's ID, stays in the copy and goes with it.

**The link `l:`** is made for a Dock session only. The app removes it at every app launch and before every session, a Direct one included, and after a Dock session, so that a killed app leaves none behind. It is made again each time also because the app's container can move with an update. The app creates `dosdevices/` when the prefix has none. **A link that cannot be removed** stops every launch in that prefix, a Direct one too, before a session starts and with a message, because the game would be shown another title's files; the player can try again, and the next app launch tries first. A file named `l:` is removed. A real folder of that name is not the app's, so it stays and counts as a link that cannot be removed. A `dosdevices` or prefix that is a link itself is neither entered nor changed, and no game starts there. The library folder alone shows nothing without the link, so one that stays only costs a line in the log before a Direct game; a Dock session does not start with it. This decides what is shown and is no barrier: Wine can reach any file of the app through its Unix paths. The save export never follows the link, since it reads only the user folder and follows no link.

**No update by Valve's client.** C-0007 section 4 says that the Dock host never downloads game content. Paneport refuses a title with a pending update before this path, and the copied manifest says that the title is fully installed. Whether Valve's client still tries to update, check or remove the title, and how it is told not to, must be known before a record ships (section 9.2, item 6).

Whether Valve's client needs a file that tells it of this library folder, and that file's name and place, are open until the device or a permitted source shows them (item 6). An earlier version of this design named `libraryfolders.vdf`. That name has no basis of its own (section 9.4), so nothing is built on it.

**The helper policy** compares a program with the paths that the title's `helperPolicy` has below the install folder ([pseudo-processes.md](pseudo-processes.md) section 10.2). On the Direct path the session maps that folder as `D:`, and on the Dock path it lies under `L:\steamapps\common\`. So the session's configuration names it: `DockLaunchRequest` sets `GameSessionConfig.InstallFolder` to that path with the folder's name, and the host hands it to the fork as `install_folder` (`pp_session_config_t`).

### 4.3 In the session

`dockhost.exe` goes through fixed steps and never back. A failure of a step has its own exit code, and so has the end of a limit (section 6).

| Step | What happens | Limit |
|---|---|---|
| 1. Arguments | Reads and checks its arguments | None: no call that can wait |
| 2. Token | Takes the token from the host. This comes before the Dock host loads any foreign code and before any other process exists | None: one call that never waits |
| 3. Library | Checks `steamclient64.dll` against its own record table and loads it (section 7.1) | 60 s |
| 4. Sign-in | Gives the token to Valve's library and waits for its answer. The Dock host's own copy of the token is overwritten as soon as the library has taken it, whatever the answer | 90 s |
| 5. License | Asks the library whether the account may run the title, and waits until the library knows | 90 s |
| 6. CEG | Only for a title whose `ceg` is `yes`: asks the library to prepare the user's executables (section 8) | 10 min |
| 7. Launch | Asks the library to launch the title's default option and waits until a process of the title runs | 180 s |
| 8. Running | Serves the library's callbacks until the session ends | None |

The limits are first values of ours. Translated code is slower at its first run than on a PC, so the device run sets them. A watchdog thread keeps them, because a call into the library may hang: at a limit it overwrites the token buffer and ends the process with `TerminateProcess`, since `ExitProcess` can wait for a lock that the hanging call holds.

The session can end during any of these steps: the title quit, or the player stopped. The Dock host learns of it from an event that it asks the Wine fork for once, between steps 1 and 2. From the moment the event is set, the token's buffer is overwritten and no further step starts, above all not the launch. If the library took the sign-in, the Dock host signs off and closes the client object; if there is only the object, it closes that; otherwise it just ends. All of this together has 4 s, because the fork ends the process after 5 s. Section 7.4 has the details.

There is no progress report from inside the session. The app shows one text, "Steam is preparing the game", until a process of the title runs. The menu of the game screen can stop the session from the first moment, with Quit.

**A title whose `ceg` is unknown** does not get step 6, because C-0007 section 5 has the Dock host ask only for CEG titles. The value stays `unknown` where no reviewed entry sets it and Steam's facts do not give it ([compat-db.md](compat-db.md) section 4). Such a title goes to step 7, and if it has CEG after all, Valve's code refuses it there or its program does not run. The player reads that the launch failed, and the title's entry then gets `ceg: yes` by the usual review. Asking for unknown titles too would need a change of the contract, which a record that shows the library's answer for a title without CEG could justify.

### 4.4 After the session

**When it ends.** The launched program is the Dock host, so its end says nothing of the game, and the app waits for the end of the session. C-0005 section 2 tells two moments apart: a session begins to end, and it has ended when all its processes have. The session-ended event, and with it everything that follows below, comes at the second one.

- **The title quit.** Its last process that is no helper has ended, so the session begins to end. A helper that still runs is ended at once. The Dock host is told, and has 5 seconds to sign Valve's client off from Steam and to end by itself.
- **The player quit.** The menu's Quit begins the end of the session. The title's processes are ended at once, and the Dock host has the same 5 seconds.
- **The Dock host ended first,** by a crash or otherwise, while the title runs. The game goes on, so that the player can save. It has lost its client, as when Steam closes on a PC, and the app says so when the session ends.
- **The Dock host ended before any process of the title ran.** That ends the session, and the exit code says why.
- **The session failed.** Then the Dock host gets no time. A session fails only at its start, when nothing runs yet, or when the launched program fails a check as it starts, and that program is the Dock host itself.

**The time to sign off** is 5 seconds. C-0005 section 2 asks for a short, bounded time and leaves its length to this section, and `WINE_PANEPORT_SIGN_OFF_MS` in the Wine fork's `include/wine/paneport.h` is the one place that holds it. It is a first value of ours, like the limits of section 4.3. A Dock host asks for the time with Wine's own call for a process that runs only as long as others do: `NtSetInformationProcess` with `ProcessWineMakeProcessSystem` gives it an event, which is set when the session begins to end. One that has not asked is ended with the other processes. The wait is over as soon as the Dock host has ended, and stopping the session again does not shorten it. A Dock host that still runs after it is ended as `TerminateProcess` does, so the connection of Valve's library just closes. Whether 5 seconds are enough, and whether Valve's servers count the account as playing for a while after a connection that just closed, and refuse the next start with "in use", shows on the device.

`dockhost.exe` asks for the event before it takes the token, and has a limit of its own of 4 seconds for the sign-off and the shutdown of the client together (section 7.4). The modes `--try` and `--second-round` of the device test build do not ask, so they are ended with the other processes. The mode `--third-round`, which signs in, asks as the program itself does, before it takes the token.

**What follows** is the same in every case, once the session has ended:

1. The host overwrites a token that nobody took.
2. The app deletes Valve's cached state in the session's prefix (section 1.4), and removes the link `l:` and the session's library folder. It removes the link in that folder, never what the link points to. A Dock host that was left behind (C-0005 section 2) may write such state again after that, which the deletion at the next app launch removes.
3. The lease ends: Paneport's Steam service signs on again, and the lease's hold on the downloads ends. They still wait until the app closes, because `GameDownloadHold` holds them from the preparation of any launch on ([library-and-downloads.md](library-and-downloads.md) section 12). A launch that is refused before its session lets them go on.
4. The app shows how it ended (section 6) and asks for the relaunch, as after every session ([session-flow.md](session-flow.md) section 3.3).

If the host's stop call fails, the session may still run with Valve's client signed in. Then steps 2 and 3 do not happen: the lease stays until the app closes, and the app asks the player to close it. The token goes all the same.

**Quit** in the menu begins the end of the session. Unlike on the Direct path, it ends no process by itself first: the launched program is the Dock host, and the title would lose its client before it ends. The UI thread does not wait for the Dock host's sign-off. `GameSessionController.QuitDock` calls `IGameSession.BeginStop` (`pp_session_begin_stop`), which returns at once, and the phase is Stopping from then on. When the session-ended event comes, the app calls `pp_session_stop`, which then only joins what the session leaves. After 10 seconds without the event (`GameSessionController.QuitBound`) it makes that call all the same, and the call waits for the rest of the end.

**Which processes are the title's** is one function, `DockServices.IsTitleProcess`, which gets the host's event of a started process. The event names the process that started it and what it is to the session (C-0005 section 2, [interop.md](interop.md) section 4), and the function answers yes for one that another process started and that is no helper.

**A launch that never reaches its session** goes the same way back: the token, the link with the library folder, then the lease. The flow takes no other launch before the lease has ended, because a second lease is refused while one is active. The next app launch deletes the cached state, the link and the folder before anything else and signs on as usual, which also covers an app that iOS ended in between.

## 5. The token's path

The refresh token is the only secret that Paneport keeps (C-0007 section 3). The account's name goes with it on this way, and the two are handled as one secret, which this section calls the token. This is its whole way:

```mermaid
flowchart LR
  K["Keychain"] --> S["Paneport.Steam<br>token store"]
  S -->|"pinned buffer,<br>zeroed after the call"| H["Native host<br>one copy in memory"]
  H -->|"bridge, once,<br>then zeroed"| N["Wine fork<br>Unix call of ntdll"]
  N -->|"the caller's buffer"| D["dockhost.exe<br>zeroed after use"]
  D --> V["Valve's library"]
```

- **Its form.** Two lengths of 32 bits come first, little-endian: that of the name, then that of the refresh token, in bytes. The name in UTF-8 follows, a zero byte, the refresh token, and a zero byte. The whole is 10 bytes longer than the two texts. Only `DockSteamHandoff` of `Paneport.Steam` builds it, and only `payload.c` of the Dock host takes it apart. The native host, the bridge and the fork carry opaque bytes, so neither interface changed. Both sides test the same bytes, from `tests/win32/dockhost/payload_vectors.h`.
- **What is refused.** An empty text, a length that does not fit the whole or overflows, a zero inside a text, a missing zero after one, more than 16,384 bytes together, and a name of more than 256 bytes: a Steam account name has at most 64 characters, as is generally known, and a character of UTF-8 at most 4 bytes. The app never builds such a payload and reports a failure before a session starts. It also refuses a text that cannot be written as valid UTF-8; the Dock host does not look at that, since the app alone builds the payload. The Dock host ends with code 77 before it loads any library, because both sides are Paneport's and a damaged payload can only be a fault of Paneport.
- **No copy.** The Dock host uses both texts where they lie in its one buffer, so overwriting that buffer overwrites both. Neither text, nor a length, is ever in a log, an argument, a file or a line of output.
- **One take.** The bridge gives the token once, and the host's copy is zero afterwards. Any process of the session could make the call, so the order protects the token: the Dock host is the session's first process and takes the token before it loads Valve's library or lets anything else start. A game that calls later finds nothing.
- **No leftover.** A start can fail after the token was set and before a session exists. So the host also overwrites the token when `pp_session_start` fails and at the session's end, and the app clears it on every way out (section 4.1, step 7). A Direct game of the same run never finds one.
- **What runs before the take.** Wine's own modules and the C runtime load before the first line of the Dock host. They come from the app's bundle and from the prefix, and an earlier game of the same prefix could have changed a file in the prefix. What Wine does with a changed system library was not checked; this is a risk that every program in a shared prefix has.
- **No other place.** The token is never an argument, an environment variable, a registry value, a file or a log line (C-0005 section 2). Copies that the managed runtime makes of a string cannot be cleared, which steam-service.md section 5 explains.
- **After that** the token is in the hands of Valve's library, in the memory of the same iOS process. What it writes to disk is section 1.
- **Is it accepted?** Paneport asks for a token of the platform type that Valve's client uses. Whether Valve's library accepts one that another client obtained shows only on the device.

S8.2.4 builds the path and describes its functions in [native-host.md](native-host.md) and [interop.md](interop.md).

## 6. How it can end, and what the player reads

The `dockhost.exe` that ships reports its result by its exit code and by nothing else. It writes no text, so neither an account name nor a path can leak through it, and the code names the step for the app's log. Only the device test build also writes the report of section 7.5. The app maps the code to a message.

**Which code counts.** Once a process of the title has run, the message comes from the exit of the title's last process, as on the Direct path, and the Dock host's own code, which the fork sets when it ends it, means nothing. Before that the Dock host's code counts, unless the player stopped the session. A Dock host that ends because the session does ends with 0, which the player never reads: the session only ends under it when the title has quit or the app has stopped it, for the player or after a fault that it reports itself. The codes are values of our own from 64 on. A crash leaves a Windows status code, which no value of the table can equal.

| Code | Name | When | What the player reads |
|---|---|---|---|
| 64 | `DOCK_EXIT_ARGUMENTS` | An argument is missing or malformed | "Paneport could not start Steam's part of this game. This is a fault in Paneport." |
| 65 | `DOCK_EXIT_NO_TOKEN` | The host had no token, although the app had checked the sign-in | As for 64 |
| 66 | `DOCK_EXIT_CLIENT_MISSING` | `steamclient64.dll` is not there or cannot be read | "Steam's files are damaged. Paneport will restore them when you start the game again." |
| 67 | `DOCK_EXIT_CLIENT_UNKNOWN` | The library matches no record | "This version of Paneport does not support the Steam files on this iPhone. An update of Paneport may be needed." |
| 68 | `DOCK_EXIT_CLIENT_LOAD` | Windows' loader refused it | "Steam's files could not be loaded." |
| 69 | `DOCK_EXIT_CLIENT_INTERFACE` | The library lacks something that its record names. With the three modes of the device test build also: it gave no client object, or the guard found that an object is not what the record takes it for, and none of its functions was called. The report says which (sections 7.5 to 7.7) | As for 67 |
| 70 | `DOCK_EXIT_SIGN_IN` | Valve refused the sign-in. With `--third-round` also: the connection ended after it (section 7.7) | "Steam did not accept the saved sign-in. Sign out and sign in again. If this happens again, this game cannot start yet." |
| 71 | `DOCK_EXIT_SIGN_IN_TIMEOUT` | No answer in time | "Steam did not answer. Check your connection." |
| 72 | `DOCK_EXIT_NO_LICENSE` | Valve says that the account may not run the title | "Steam says that this account cannot play this game." |
| 73 | `DOCK_EXIT_IN_USE` | Valve says that the account plays elsewhere | "Steam says that this account is playing somewhere else. Close that game first, or wait a few minutes." |
| 74 | `DOCK_EXIT_PREPARE` | The CEG preparation failed | "Steam could not prepare this game for this device." |
| 75 | `DOCK_EXIT_LAUNCH` | Valve's library refused the launch | "Steam could not start this game." |
| 76 | `DOCK_EXIT_LAUNCH_TIMEOUT` | No process of the title appeared | As for 75 |
| 77 | `DOCK_EXIT_INTERNAL` | Anything else, among it a damaged payload (section 5) and a record whose port lacks a function (section 7.1) | As for 64 |
| 78 | `DOCK_EXIT_CLIENT_LOAD_TIMEOUT` | Loading did not end in time | As for 68 |
| 79 | `DOCK_EXIT_LICENSE_TIMEOUT` | The library did not learn the account's licenses in time | As for 71 |
| 80 | `DOCK_EXIT_PREPARE_TIMEOUT` | The preparation did not end in time | As for 74 |
| 81 | `DOCK_EXIT_TRY_DONE` | Device test build only: the first round went through, whatever the client answered (section 7.5), or the second or the third one with every answer that the record names (sections 7.6 and 7.7) | Nothing: no build for players has the mode |
| 82 | `DOCK_EXIT_TRY_TIMEOUT` | Device test build only: a call of a round, the wait of the first one, or the calls of T4 as a whole did not end in time, or a step of the third round had no time left for its next call (section 7.7) | As for 81 |
| 83 | `DOCK_EXIT_TRY_ANSWER` | Device test build only: an answer that is not the one of the interface record ended the second or the third round (sections 7.6 and 7.7) | As for 81 |
| 0, or any other | | A crash, or an end that should not happen before a title ran, unless the player stopped the session | "Steam's part of this game stopped unexpectedly", with the code |

Every message of this table comes after the app's one session, so the app adds its usual request to close Paneport and open it again before the next try (session-flow.md section 3.3).

| While the title runs | What the player reads |
|---|---|
| The Dock host ended before the title did | After the game: "Steam's part of this game stopped while you played. Achievements and online features may be missing from this session." |
| Valve ends the sign-in, for example because the account signs in elsewhere | Nothing from Paneport: Valve's library tells the game, as on a PC. Whether it shows anything without its own interface is seen on the device |

The refusals that come before the session (section 4.1) have messages of their own on the title page:

| Refusal | What the player reads |
|---|---|
| A 32-bit title that uses the Steam API | "This is a 32-bit game that needs Steam. Paneport cannot run these yet." |
| Another 32-bit title | "Paneport cannot start 32-bit games through Steam yet." |
| Not signed in | "Sign in to Steam to play this game." |
| No build is pinned | "This game needs Steam's own software to run, and this version of Paneport does not support it yet." |
| The packages are missing | "This game needs Steam's own software. Download it (size)?" |
| A package fails its check | "The Steam files that were downloaded are not the ones this version of Paneport supports. Nothing was installed." |
| The server no longer has the build | "Steam no longer offers the files that this version of Paneport supports. An update of Paneport may be needed." |
| The download fails for another reason | "Steam's software could not be downloaded. Check your connection and the free space, then try again." |
| The sign-in or the packages cannot be read | "Paneport could not check what this game needs. Try again." |
| A package is gone when the client is unpacked (section 7.2) | "A part of Steam's software is not on this iPhone any more. Download it again." |
| The pinned packages hold something that this version cannot use: a name, an entry, the library or the list | "This version of Paneport cannot use Steam's files. An update of Paneport may be needed." |
| The client cannot be unpacked or checked for another reason (section 7.2) | "Steam's files could not be prepared." |
| The library folder or the link `l:` cannot be made | "The game's folder could not be made ready for Steam." |
| An old link `l:` cannot be removed (section 4.2) | "What an earlier Steam game left in the Windows files could not be removed, so no game starts. Close Paneport, open it again and try once more." |
| Paneport's Steam service cannot sign off | "Paneport could not make room for Steam's own sign-in. Try again." |
| The host does not take the token | "The saved sign-in could not be handed to Steam's part of this game. Try again." |
| The build has no `dockhost.exe` | As for code 64 |

While no build is pinned, the title page says more than the line of that refusal: why the title does not start, or the offer to start it without Steam ([steam-classification.md](steam-classification.md) section 11).

A launch call that fails for `dockhost.exe` itself reads as code 64 too. If the stop call fails, "The Windows session could not be stopped. Close Paneport now." follows the message.

There is no way around any of them, by design: on an unknown build the Dock host refuses, and there is no fallback (C-0007 section 6).

## 7. The parts

### 7.1 `dockhost.exe`

A console program in C17 for x86-64, built with llvm-mingw, in `src/guest/dockhost/`. It uses the C runtime, `kernel32` and the fork's `ntdll` export for the token, and has no interface of its own.

**Its base address.** It is linked at a base other than `0x140000000` and can be relocated. The linker's default is the base that many games need, and the Dock host starts before the game, so it would take it (pseudo-processes.md section 5.2). A check of the built file makes sure of that.

**Arguments:** `--app <id>`, a decimal app ID above 0; `--client <folder>`, an absolute Windows path with a drive letter, of at most 200 characters and without `.` or `..` as a part; and `--prepare` for step 6. Anything else, or a repeated one, is refused. None of them is secret or personal. Only the device test build also takes `--try`, for the first round of section 10, together with `--client` and `--library <size>:<hash>`, the library's size in bytes and its SHA-256 as 64 lowercase hexadecimal digits. Without either, with a malformed value, or with `--app` or `--prepare` beside it, the arguments are wrong. The same build takes `--second-round` for the second round, with the same two and `--build` (section 7.6), and `--third-round` with a step for the third (section 7.7). In the program that ships all three modes are unknown arguments like any other, and a check of the built file makes sure that none is in it.

**The record table.** A record describes one build of `steamclient64.dll`: its size and SHA-256, and the functions through which the Dock host talks to it. The table is compiled into the program, because the way to call the library depends on exactly that file. The pin file names the same size and hash (section 2.5), and a test compares the two. The program that ships holds **no record**, so it refuses every library with code 67 until the device has confirmed what a start needs. The modes `--try`, `--second-round` and `--third-round` alone do not use the table: nobody knows the library's hash before the phone has unpacked the verified packages, so the app gives it from the verified package in `--library`, and the program checks the file against that value exactly as against a record. It then uses the candidate port of section 7.5, which is tied to no hash. The normal way of every build keeps the table with its sizes and hashes.

**Checking and loading.** The Dock host opens the file without letting others write or delete it, checks size and SHA-256, keeps the file open, and loads it by its full path. For the whole process the search order holds only the library's own folder and `system32`, also for what the library loads later: `system32` from the start, and the library's folder from the moment the check has passed. So the file that was checked is the file that is loaded, and no library of the game's folder or the current folder can take the place of one that Valve's library needs. The library's own folder is kept clean by section 7.2.

**The client port.** The steps of section 4.3 call the library only through a small table of functions of ours: open, which gets a client object after the load, sign in, answer of the sign-in, license, prepare, launch, running, pump callbacks, sign off, and close, which shuts the client object down as the last call. Sign-off runs when the Dock host leaves by itself after a sign-in; section 4.4 says when it cannot. A confirmed interface record will supply one implementation for its build. Before `dock_run` opens a library it looks at every record of the table: a port that lacks a function ends the run with 77, so the candidate port could serve no session even if somebody put it into the table. The test build supplies another, over a stub DLL that we write, which exports test entry points with names of our own and copies nothing of Valve's interface. The shipped program is built without the test implementation, and a check in CI makes sure that it holds none.

**The token in it.** It lies in the one static buffer of the program, one byte longer than the longest token, so that a zero always follows it. The buffer is overwritten right after the sign-in call, on every other way out of the steps before the library is called again, and when a time limit ends the program. If the library itself ends the process during the sign-in call, by a fault or through `ExitProcess`, callbacks of the program overwrite it as a best effort; section 7.4 names the ends that they do not catch.

**How it ends.** Once the steps may have loaded a library, the program ends only through `TerminateProcess`, with the code that was decided. It never returns to the C runtime then and never ends a thread, because either would run the library's code for the detach, which could block without a limit or replace the code.

### 7.2 Unpacking the client

`ClientInstaller` in `Paneport.Core` unpacks the verified packages of the pinned build into the client folder of a prefix, with .NET's zip reader. It has three calls: `GetStateAsync` says whether a build is ready and changes nothing, `InstallAsync` unpacks a build that is not ready, with progress and a cancel, and `CheckAsync` is due before each Dock session. Each gives a value with a reason, never an exception for a refusal. One call runs at a time. `DockClientPreparer` calls it for the launch flow, in step 6 of section 4.1: after the prefix was made or updated, and while no Windows program runs. It calls `InstallAsync`, which does nothing when the build is ready, and then `CheckAsync`. A package that is missing, one that does not match or cannot be read, and pinned packages whose content this version cannot use each give a message of their own, and any other refusal the message that Steam's files could not be prepared (section 6).

**The prefix must exist and be managed.** The folder must lie directly under the prefixes folder, and it must hold a valid marker of the prefix installer. The prefix installer leaves a folder without its marker alone for good, so unpacking first would keep the shared prefix from ever being made. Without the marker the call is refused with a reason of its own, and nothing is created. So the caller, S8.0.1, makes or updates the prefix first (section 4.1, step 6).

**The packages.** Each package is opened once, checked against its pin, and then unpacked from the same open file, so the bytes that were checked are the bytes that are unpacked. All packages are opened and all their entries checked before the first file is written. The check goes on after an entry that refuses the build, because each try on an iPhone costs somebody time: one run names everything that is in the way and can be known before an entry is unpacked. The result has details for that, a line for each such entry with the reason, the package and the name (at most 20 of them, and then how many more), and one line that counts the entries, those with a backslash in their name, those in a folder that came in another spelling before, and files that came again. The record of the first tries shows them (section 10), and the log does not. One of these refuses the build:

| What | Rule |
|---|---|
| A name | More than 32 names in the path; absolute, or with an empty, `.` or `..` part, a drive letter, a colon, a control character or one of `<>"|?*`; a part that ends in a dot or a space, or that Windows reserves (`CON`, `NUL`, `COM1` and the like, with any extension); a part above 255 bytes or a path above 1,024 characters; the name of the marker. A backslash separates names as `/` does: the zip format asks for `/`, but some zip writers on Windows leave a backslash, no name on Windows can hold one, and the parts on both of its sides are checked by the same rules |
| Two entries | Two files of another size or CRC-32 at the same path, or at two paths that differ only in case, in one package or in two of the same build; a path that is a file in one entry and a folder in another. A folder may come as often as wanted. It keeps the spelling in which it came first, because Windows takes two spellings for one folder and the device's file system does not. A file that comes again with the same size and CRC-32 is unpacked once |
| A kind | A link, a device or another special file, by the Unix file type or the DOS reparse attribute in the entry's external attributes; an encrypted entry, or one that is packed by a method that .NET's zip reader cannot read, known from the zip's directory before anything is read. A folder is an entry whose name ends in a separator, or that has the DOS attribute of a folder |
| The data | Another size or CRC-32 than the header states. This shows only while an entry is unpacked, so the details name the first one. .NET 10's zip reader cuts an entry that is larger than its header says without a word, so the unpacker computes the checksum itself |
| The limits | More than 20,000 entries, or more than 1 GiB unpacked, in all packages of the build together. The number that the zip's end record states counts, and then the headers that are there, both before .NET's zip reader makes an object for each of them. The stated sizes count before anything of the package is written |
| The list | A kept list above 16 MiB. This is known before the client folder changes |

Entries that are left out, and only counted: `steam.exe` and `steamwebhelper.exe`, wherever they lie and in any case, and everything under `userdata/` and `steamapps/`, which are the client's own. Judging by the names, the two programs are not expected in the packages that ship, but `steam.exe` is in `steam_win64` of the first round's candidate; which package holds what is not known (section 2.4).

**The library.** The unpacked `steamclient64.dll`, at the top of the client folder, must match the pin of section 2.5, or the build is refused. When the packages have none there, the build is refused before anything is written. The Dock host loads the library from there and from nowhere else, so a file of its name in another folder changes nothing. The details name each one.

**What is kept.** `runtime/steam-client/<build>/~unpacked-files.txt` is the list of section 2.5: every unpacked file with its size, its SHA-256, its package and whether it is a program. It lies outside the prefix, and no pinned package can have its name. A list that does not match the build's pin is not used, and a build whose packages give another list is refused before the client folder changes. The marker, `paneport-client.json` in the client folder, names the build and the SHA-256 of that list. A build is ready only when the marker, the list and the pins of the packages, of the library and of the list all agree.

**A candidate build.** Nobody can know the hashes of the library and of the list before the packages of a build were unpacked once, and the first unpacking is to happen on the iPhone. `ClientBuildPin.CreateCandidate` makes a build whose packages are pinned and whose two other values are missing. Only code can make one, `ClientPinReader` never does, and nothing in the shipped app calls it. For a candidate `InstallAsync` skips the comparison with the two missing values. An entry that refuses a pinned build by the table above is only left out of a candidate, and the details name it, as long as the library is there: nobody knows Valve's packages before the first try, and a try that ends at a name shows nothing of the library. The rules must take every entry that the client needs before a build is pinned. `InstallAsync` takes the `steamclient64.dll` at the top of the client folder like any other build, and states what it saw: the two values, the library's package and the path of every file that it put into the client folder. `CheckAsync` compares with what an unpacking by the same `ClientInstaller` saw, and refuses when there was none.

**How a build gets into its place.** The client folder is never replaced or deleted as a whole, because it also holds what the client wrote. Everything that can refuse is looked at first. Then, in this order:

1. The new list is written, so that from here on no file lies in the client folder that no list names.
2. The marker is removed.
3. What has to go is deleted: every link, as a link; the files that the old lists name, and the folders of these files that are empty then; and what lies in the way of the new build, a folder with its content where a file belongs, or a file where a folder belongs. The marker that would say which build was there may be gone after a run that was cut short, so the kept lists of all builds count.
4. Each file is moved from the staging folder, `Steam.paneport-staging` beside the client folder, into its place, one by one.
5. The marker is written.

Every other file stays, and nothing under `userdata/` and `steamapps/` is read, written or deleted at any step. These two are left alone also when they are links. A file that a package brings replaces one of the same name.

The list of a build that this version of the app no longer pins has no pin to match, and neither has that of a candidate of an earlier run. Such a list still says which files the old build left, and it is used for nothing but deleting them in step 3. A program that changed it could delete files of the client folder that are outside the two folders above, which it can do without the list as well.

**An interruption** needs no repair step of its own, because the next call of `InstallAsync` starts again from the packages:

| The app ends | What it leaves | What the next call does |
|---|---|---|
| While a package is checked or unpacked | The old build, whole and ready, and a staging folder | Deletes the staging folder unread and unpacks again |
| Between steps 1 and 2 | The old build, whole and ready, and the new list | The same, then goes through the five steps |
| Between steps 2 and 5 | No marker, so no build is ready and no session starts. The client's own files are untouched | The same. Files of either build are found by the lists, also when the next call unpacks a third one |
| After step 5 | The new build, ready, and perhaps an empty staging folder | Deletes the staging folder |

A cancel is taken up to step 1 and leaves the client folder as it was. From there on the run goes to its end, because only moves are left. The old lists must outlive the packages of their build: a later cleanup that removes old packages keeps `~unpacked-files.txt`, or the files of that build would pass for the client's own.

**The check before each session.** `CheckAsync` reads the whole client folder except `userdata/` and `steamapps/`, where games may lie and where nothing looks for the client's libraries:

- Every listed file that is a program by the list, whose name ends in `.dll` or `.exe`, or that starts with the letters `MZ` now is compared with the list. One that differs or is missing is unpacked again from its package, which is checked against its pin first.
- A file that the list does not name and that starts with `MZ` is deleted, whatever its name. The library's own folder comes first in the order in which Windows looks for a library, and Windows loads a library under any name, so such a file could run inside the Dock host while it holds the token. A file with a program's name that does not start with `MZ` cannot be loaded and stays.
- Any link in the folder refuses the session, whatever its name, because what is behind it is not checked: a link to a folder gives every program in that folder a path here.
- A folder in the place of a program, or a file on the way to one, refuses the session.

In the last two cases the check deletes nothing of what it found. It removes the marker, so that the build is not ready any more, and the next `InstallAsync` clears the place by step 3 above and unpacks the build again. Without this a planted folder would block the Dock path for good.

A session may start only when the result says so (`MayStart`). When the answer is that the build is not unpacked, the caller calls `InstallAsync` and checks again, once and never in a loop; when a package is missing, it offers the download. Listed data files are not compared, since the client may change them.

**Links.** The rule is that of section 1.5: every existing folder on the way is looked at before it is entered, from the prefix down to the target, the client folder and the staging folder included, and so are the folders of the packages. A symbolic link, a junction or another reparse point there, or in the place of a package or of the kept list, refuses the call. In the client folder links are removed by `InstallAsync` and refuse a session. None is followed, and nothing is deleted through one. The look and the use are two steps, so the caller makes these calls only while no Windows program runs.

Wine keeps the links that Windows programs make in a form of its own: a file or an empty folder whose name is that of the link with a question mark at its end. The device's file system shows an ordinary file, and a Windows program finds the link. So every name that ends in `?` counts as a link, in the client folder and on the way to it. No other name in a prefix ends so, because Windows allows none.

**Drive `C:`.** Windows programs find the client folder through `dosdevices/c:` of the prefix. When it exists, it must be a link to `../drive_c`, or every call is refused: a check of one folder says nothing when the session sees another. A prefix without it is fine, because the session's start makes it ([single-process-wine.md](single-process-wine.md) section 9).

**Names in another case.** The device's file system tells names apart that differ in case, and Windows programs do not. A folder on the way to the client folder is found in any case, and when two entries match, the call is refused, because Wine might take the one that was not checked. In the client folder a name is found exactly first and then in any case, so that no second folder comes beside the first. A second program whose name differs from a listed one only in case is not on the list and is deleted.

**What these checks do not do.** A Windows program reaches every file of the app's container through Wine's Unix paths, not only its prefix, and it runs in the app's own process ([pseudo-processes.md](pseudo-processes.md) section 2). So a hostile program could change more than the client folder, or the app's memory. The checks narrow the risk that a file that some program left behind is loaded into the Dock host while it holds the token. They do not end it.

The log holds the build's id, counts and reasons, never a path. After a change the prefixes and runtime folders are marked as excluded from backup again.

**What is not verified:** no package of Valve's was unpacked yet; everything ran on zip files of our own. On 2026-12-31 an iPhone read Valve's packages for the first time. All six of the candidate matched their pins, and then the rule for names refused an entry before anything was written. The build of that day did not say which entry, or what was wrong with its name. It refused any backslash, so a backslash between names is the likely reason; that is not confirmed. The rules above are of the same day, and the next try names whatever is still refused. Whether the client writes programs of its own into its folder, which the check would delete, is for the device run; the record of its build would then name them, and the check would need a way to know them.

### 7.3 What each stage builds

| Stage | What | Needs |
|---|---|---|
| S8.2.4 | The token's path (section 5) | Nothing |
| S8.2.3, first part | `dockhost.exe` with its steps, checks, codes and the client port, tested over the stub; the unpacking; the pin of the library | S8.2.2, S8.2.4 |
| S8.2.7, first part | Step 6 and its request through the port, tested over the stub | S8.2.3, first part |
| S8.0.1, first part | Sections 4.1, 4.2 and 4.4 and the messages of section 6 in the app, in `src/Paneport.Core/Dock` and the launch flow. The unpacking of section 7.2 is behind `IDockClientPreparer` | The above |
| S8.0.1, page for the first tries | The page of section 10 in the device test flavor | The above, the test build of `dockhost.exe`, a candidate |
| S8.0.1, the third round | The mode `--third-round` (section 7.7), tested over the stub. Its reader and its part of the page (section 10), which offers nothing before a package names a step | The second round's program. The run needs recelilious's yes |
| S8.2.3 and S8.2.7, second part | A record for one build of Valve's client | The confirmation of the candidates in [dock-interfaces.md](dock-interfaces.md) on the device (sections 9 and 10) |
| S8.0.1, second part | A real launch, in which Valve's library creates the game's process | M8.1's S8.1.4 and S8.1.5, a record, a pin |

**What this design asked of M8.1** is there: the parent's handle and the role in process events and a short bounded wait before the Dock host is ended (section 4.4, S8.1.4), and the install folder's Windows path for the helper policy (section 4.2, S8.1.6).

### 7.4 What the first part does and how it is tested

**What is there.** The whole program of section 7.1: arguments, token, library, sign-in, license, preparation, launch and serving, each through the client port, with the exit codes in `exit_codes.h`. Its record table is empty, so in the app it refuses every library. The source files are listed in [src/guest/dockhost/README.md](../../src/guest/dockhost/README.md).

**The time limits.** A second thread, the watch, holds the limit of the step that runs. When a limit is over it overwrites the token's buffer and ends the process with `TerminateProcess` and the step's code, so a call that never returns, the library's own load among them, cannot hold the session. Nothing signs off then. The main thread ends the process in the same way after the last step, under the watch's lock, so only one of the two threads decides the code and reports it. The library is never unloaded and gets no call for the end of a thread or of the process: one that would block there, or end the process with another code, does not get to run. Getting a client object falls under the 60 s of the library. Sign-off and close after any other end have 4 s together, a limit that this stage added, and the code that was already decided stands if it runs out. A new thread needs the loader's lock before its first line, and a library that blocks while it is loaded holds that lock; the program therefore waits until the watch runs before it goes on. The limits come from a structure that only the test build can shorten, and no argument changes them.

**When the session ends.** `dock_run` asks for the event once, after the watch runs and before it takes the token, with `NtSetInformationProcess` and the class `ProcessWineMakeProcessSystem` (1000) of Wine's ntdll (`session_end.c`). The modes `--try` and `--second-round` do not ask, and `--third-round` does, right after its arguments. When the call fails or gives no event, nothing tells the program of the session's end, and it runs as it would without this. Only `--third-round` then ends before the sign-in, since a tap on Stop would end the process with the account signed in (section 7.7).

- **The watch waits for the event** beside the limit of the step. When it is set, the watch overwrites the token at once, also while the main thread is inside a call of the library, the sign-in call included, and sets the limit of 4 s. No step can move or remove that limit any more.
- **The main thread** waits on the event wherever it pauses between two questions, and looks at it before each step, after each request and after the library's load. A main thread that does not come back from a call is ended by the watch at the limit, without a sign-off.
- **A gap remains** between the last look and the call of the launch. A session that has begun to end starts no program, so the launch fails there, and the main thread looks again right after the call. In the same gap before the sign-in call, the library gets an empty name and token.
- **The code** is 0 (section 6), also when a step fails while the session ends. A code that was decided before the event stands, and so does the limit of the sign-off that began with it, since it ends earlier.

**It needs the Wine of M8.1**, which this repository pins. Upstream's Wine has the same call with another meaning: the event is set once only system processes are left, and the call makes its caller one. In a session of the Dock host alone it would be set at once, and the program would end with 0 before it takes the token. The case `dockhost_end_by_harness` shows the fork's own event: the harness launches the test build as the Dock host, stops the session while the title runs, and the program signs off, closes the client and ends with 0 in the time that it has. Every other case of a session's end takes the event of the test build.

**What the program does not do.** It writes no text to any stream, sets no environment variable, writes no file, starts no process itself and opens no file of the title. It hashes with a SHA-256 of its own, so that no further system library runs between the taking of the token and the check. It is linked at the base `0x200000000`, with relocations, so that the game keeps `0x140000000`.

**The first round.** With `--try --client <folder> --library <size>:<hash>` the device test build makes the first round, which section 7.5 describes with its report. It never calls the export for the token. What proves that is a missing line: the test build prints one whenever the token is asked for, and no output of this mode has it. The line that the token is gone at the end says nothing here, because the buffer was never filled. With `--second-round` the same build makes the second round (section 7.6), which asks for no token either, and with `--third-round` the third (section 7.7), which does. The first two report why Windows refused the library, and the faults of the process (section 7.5). The third sets no handler for faults up: the token is in the process there, and nothing new may run between a fault and the overwriting of the token. The device test flavor bundles this variant as `dockhost/dockhost.exe` in place of the program that ships, the main app bundles the program that ships, and `tools/CheckBundle.cs` fails an app that holds the other one's.

**Three builds of one source.** `eng/mac/build-dockhost.sh` compiles every file once and only `main.c` three times; the mode, its report and the candidate port are linked into the second and the third alone. `dockhost.exe` has the port to ntdll's export and the empty table. The device test build has the same two, and beside them the modes `--try`, `--second-round` and `--third-round` with the candidate port, the names of the record and the tables of the second and the third round. `dockhost_test.exe` has a token of its own, a record for the stub client `dock_stub.dll`, and lines that name each step. The stub's exports have names of our own. The script checks the program that ships: a TLS directory, without which Windows would never call the callback that overwrites the token; no marker of the test implementation, none of the three modes and no text of the third, no name of the record and no mark of a report, a base outside the game's range with relocations, imports of `kernel32` and the C runtime only, none that writes text, sets a variable or starts a process, and no local path; and that none of its own objects uses the C runtime's output, which the imports cannot show, because the start-up code of the mingw-w64 runtime imports it too. It then runs the same checks on the device test build and the test programs, where they must fail. The device test build may import `WriteFile`, which its report alone uses.

**The cases.** The `runtime` job runs 316 cases, `tests/runtime/cases/dockhost_*.json`: the whole way with and without `--prepare`, with the order of the calls; each refusal and each time limit; a library that blocks at its detach or ends the process there with another code, which changes nothing; a library that calls `ExitProcess` during the sign-in call, on the calling thread and on another; a library with one changed byte, a longer one and a missing one, where nothing of the library runs; the mode `--try` with each of its ends, where the test build would print a line if it asked for the token: a missing export, no object, an object that cannot be read, a table outside the library, a table whose entry 0, 24 or 49 leads elsewhere, or whose entry 24 or 49 leads to the library's own data, an answer of 0 and of 1, and calls that block; the mode `--second-round` with each verdict, each wrong answer, tables that the guard refuses, and calls that block, one of them against the limit of the whole round; the mode `--third-round` in whole runs of each of its steps, with a token that the test build makes, with faults of the token, wrong answers of T4, and the faults of the sign-in, the licenses and the sign-off that the stub client plays (section 7.7), and that the program that ships refuses it; the end of the session at each step, before the event is asked for, in the gap before the launch, during the sign-off, twice and with a library that blocks, with an event of the test build that the stub sets; a damaged payload; a record with the candidate port; a library whose start code faults and one that refuses its own load, in the modes `--try` and `--second-round`, and the first of them in `--third-round` too, whose report gets neither line of section 7.5 for it; and `dockhost_unit.exe`, which checks the arguments, that no step moves the limit of the session's end, the hash, the record table, the payloads that the app's tests build too, that nobody can write or delete a file that the Dock host has opened but not loaded, and, in a case of its own, the ID in a token and the arguments of the third round. Four cases run the program as the session's Dock host (`dock_host`) and take the token's real way, from the native host through ntdll's export: `dockhost_product_token`, in which the program that ships gets past the token and ends with 66 for want of a library; `dockhost_product_no_token`, in which the host has none and it ends with 65; `dockhost_session_token`, in which the test build carries the host's token through the whole way; and `dockhost_third_round_session_token`, in which the third round ends with 77, since the host's token holds no ID. In two more the harness ends the session: `dockhost_end_by_harness` while a title runs, and `dockhost_third_round_end_by_harness` while the third round waits for the answer to its sign-in. `dotnet run tools/RunDockHostCases.cs` runs all but these six on Windows without Wine, and adds that no output holds the token, its parts or its ID, that the program that ships is silent, that the device test build refuses an unknown library without asking for the token, that a fault of the library during the sign-in call, on the calling thread and on another, overwrites the token and keeps its status as the exit code, that the lines of the report are there when a call of the second or the third round crashes, that a fault of the first two rounds is reported as section 7.5 says, among them a call through a null pointer, a jump that leaves the program's address on the stack, a stack overflow, and ten faults that the library handles itself, of which the report takes eight, that an output which nobody reads does not keep the process alive, and that the loader's last call overwrites the token too. The harness cannot play these: its exit codes end at 255, it always reads the output, and Wine does not make that last call. The runner also checks each line of every report against the expression of section 7.5, 7.6 or 7.7.

**What stays unproven.**

- Everything about Valve's library: whether its interface fits the functions of the port, whether it loads under these search rules, and how it ends. The test of section 7.1 that compares the pins with the records comes with the first record.
- The token when the library ends the process during the sign-in call. An exception filter overwrites the buffer when nobody handles a fault, and passes the fault on. A value in fiber-local storage, whose callback runs in the thread that calls `ExitProcess`, and a TLS callback of the program at the process's detach overwrite it when the library calls `ExitProcess`. Our Wine needs the storage: as its loader's source shows, it calls a program's TLS callbacks for new threads but not at the end of the process. Not caught are a fail-fast, a `TerminateProcess` by the library, and a library that sets an exception filter of its own. The library's own copy of the token is out of reach in every case. The end of a Windows process does not end the app, so such memory may stay readable inside it until the player closes Paneport, which the app asks for after every session (section 6).
- The same callbacks under Wine and FEX for a fault. Only Windows has shown them.
- An end that the library makes itself. When it calls `ExitProcess` and its own code for the detach then blocks, nothing in the program ends the process, in a normal run and in both rounds alike: Windows has ended every other thread by then, both watches among them. A run on Windows showed it. The program does not call `TerminateProcess` from its callback in such an end, because that would replace the library's exit code. Stopping the session ends the process.
- How long the steps take in translated code on the iPhone.

### 7.5 The first round and its report

The mode `--try` of the device test build makes the first round of the interface record ([dock-interfaces.md](dock-interfaces.md) sections 6 and 14.2). X1 to X3, N1 and C1 are that record's IDs. The candidate port, `candidate.c`, is linked into this build alone. It holds bind, open and close and nothing else, and `dock_run` refuses a record whose port lacks a function before it touches a library, so no normal start can reach it. The names of the round lie in `candidate_names.c`; the test program links names of our own instead, which our stub exports.

| Step | What happens | Limit | Refusal |
|---|---|---|---|
| `arguments` | The arguments are read | 60 s, then 78 | 64 |
| `library` | The threads are counted; the size and hash are checked, and the library is loaded | 60 s, then 78 | 66, 67, 68 |
| `exports` | X1, X2 and X3 are looked up. X2 and X3 are never called | the same 60 s | 69 if one is missing |
| `object` | The failure code is set to 0, and X1 is called with N1 | 60 s, then 82 | 69 if there is no object |
| `close` | The guard, then C1 once, with 0 as the three arguments after the object | 60 s, then 82 | 69 if the guard refuses |
| `wait` | 5 seconds pass, to see whether the process lives on | 65 s, then 82 | |

After that, and also after a refusal of step `exports`, `object` or `close`, or by Windows' loader (68), the threads are counted again and the loaded modules are listed. These two have 10 s and cannot change the code. The process then ends through `TerminateProcess`. The whole round is code 81, whatever C1 answered. Nothing unloads the library, opens a pipe or makes a user, and no token is asked for.

**An output that nobody reads.** A line can hang when the output is full, and the library may be what fills it. The end does not depend on the report: when the end begins, the program waits for at most a second until a line that is being written is through, and drops the last lines if it is not. A second watch, which writes nothing, ends the process 3 s after the end began, also when a write hangs. Threads and modules are asked for between the decision and the end and have 10 s, so the process is gone at most 13 s after the code was decided. The token's buffer is overwritten before the report's last lines. Only Windows has shown this end; Wine and the iPhone have not.

**What the watches do not reach.** If the library itself calls `ExitProcess` and then blocks in its code for the detach, both watches are gone and nothing in the program ends the process (section 7.4). Stopping the session does.

**A watch that does not start.** Both start before the first line. If the second watch, the one that writes nothing, does not start, the program writes nothing at all and ends with 77. If only the watch of the steps does not start, the report holds its first line, every fact as `unknown` and `exit 77`.

**The guard.** Before C1 the program checks that the object is what the record takes it for: its first 8 bytes must be the address of a table inside the loaded library, and the entries 0 to 49 of that table must be addresses in a section of the library that holds code. The library's bounds and its sections come from the header of its image, where a section with `IMAGE_SCN_MEM_EXECUTE` holds code. The guard does not ask `VirtualQuery` for that, because Wine may answer it differently for code that it translates, and the guard would then refuse a right library. Before the object, the table, that header or its list of sections is read, `VirtualQuery` has to say that the memory is readable, so a wrong object ends the step and does not crash it. The guard compares addresses and reads no code. So it refuses a table that is too short when anything but the address of code follows it. **What it cannot tell** are two tables that touch: when another table follows directly, its entries are addresses of code too, and an entry behind the end of the right table is then a function of another one. Nor does it see that a function is not the one that the record means. If it refuses, C1 is not called and the code is 69.

**The report.** The device test build writes what it finds out to its standard output, one `WriteFile` for each line, so that a crash or a time limit leaves the lines before it. Valve's library may print on the same output, and it could end a line without a line feed. The app therefore takes only whole lines of exactly the forms below, and nothing else. The program that ships writes nothing: `eng/mac/build-dockhost.sh` checks that it holds neither the report's mark nor a name of the record nor an import that writes, and that none of its objects uses one.

- A line is ASCII, begins with `dock-try: ` and ends with one line feed (0x0A) without a carriage return. With both it has at most **128 bytes**. A report has at most **160 lines**.
- Between the words of a line stands exactly one space. Numbers are decimal and without a sign or a leading zero.
- The first line is `dock-try: version 1`. Another number is another grammar, and the app then takes nothing.
- The last line is `dock-try: exit <code>`. It is missing when the library ended the process, or when nobody took the last lines: then the exit code of the process says how, and the facts that are missing were not reported.
- Each fact stands at most once, and exactly once in a report that has its last line: what the run did not learn is `unknown` there. The order of the facts is not fixed.

| After `dock-try: ` | Values | Meaning |
|---|---|---|
| `version 1` | | The first line |
| `step <name>` | `arguments`, `library`, `exports`, `object`, `close`, `wait` | The step begins. The last one that a report names is the one in which it ended |
| `library-size <n>` | 64 bits, or `unknown` | The size of the file in bytes, also of one that is refused |
| `library-sha256 <hash>` | 64 lowercase hexadecimal digits, or `unknown` | The SHA-256 of the file, also of one that is refused |
| `export-x1 <w>`, `export-x2 <w>`, `export-x3 <w>` | `found`, `missing`, `unknown` | Whether the library exports the name |
| `object <w>` | `given`, `none`, `unknown` | What X1 answered |
| `failure-code <n>` | 32 bits without a sign, or `unknown` | The failure code after X1, which was 0 before. It means something only when there was no object |
| `guard <w>` | `passed`, `object`, `table`, `entry-<0 to 49>`, `unknown` | What the guard refused: an object that cannot be read, a table that is not in the library, or the first entry that does not lead to its code |
| `close-byte <n>` | 0 to 255, or `unknown` | The lowest byte of C1's answer |
| `time-library <n>`, `time-exports <n>`, `time-object <n>`, `time-close <n>`, `time-wait <n>` | 64 bits, or `unknown` | How long the step took, in milliseconds |
| `threads-before <n>`, `threads-after <n>` | 64 bits, or `unknown` | The threads of the process before the check of the library, and after the last step |
| `modules <n>` | 64 bits, or `unknown` | How many modules are loaded after the last step |
| `module <name>` | 1 to 64 of the characters `A-Z a-z 0-9 . _ + -` | The base name of one of them, for the first 100 at most. A name of another form is `unknown` |
| `loader-error <n>` | 32 bits without a sign | The last error that Windows left when it refused the library (68). At most once |
| `fault <code> <access> <module> <offset>` | The code of an exception, 32 bits without a sign; `read`, `write`, `run`, `read-low`, `write-low`, `run-low` or `other`; a name as for `module`, `none` or `unknown`; 32 bits without a sign | A fault of the process, at most 8 in a report, written at once. One that happens again at its place takes no second line. `read`, `write` and `run` say what the instruction wanted with an address that it could not have, in an access violation or an error to read a page in, with `-low` when that address is below 65536, as a null pointer gives. `other` is every other code, and also an access violation that a program raised without saying what was wanted. The name is that of the image that holds the instruction and the number how far behind its start the instruction lies; `none` and 0 outside every image. For `run` and `run-low` the two are those of the return address on the top of the stack, since the instruction itself lies nowhere: the place that made the call |
| `exit <code>` | 0 to 255 | The last line |

**What a refused load and a fault leave behind.** The lines `loader-error` and `fault` are no facts: no complete report needs them, and the end writes no `unknown` for them. `loader-error` is what `GetLastError` said right after `AddDllDirectory` or `LoadLibraryExW` had failed, and it alone need not say why. When the library's own start code faults, in `DllMain`, in a static constructor or in a TLS callback, Windows' loader catches the fault and only says that the load failed: Windows 11 gives 1114 for a write to address 0 in `DllMain`, the same as for a `DllMain` that answers no. So before the library is opened the program puts a vectored exception handler in front (`faults.c`), which hears of an exception before any frame of the loader or of the library can catch it, writes the line and lets the exception go on unchanged. A fault is every code whose top four bits are 0xC, a breakpoint (0x80000003), and 0x80000100, with which Wine answers a call of a function that it does not have. A C++ exception, the name of a thread and debug output are none. When lines follow a `fault`, somebody handled it and the program went on. A `fault` at the end is how the program ended only if the exit code is that of the fault and the report has fewer than 8 of them, because a later one may be missing: a library that probes memory can fill the 8 places, one line of another thread can hold the report's lock for longer than the handler waits, a fail-fast reaches no handler, and a handler that the library puts in front of this one can take a fault before it is seen.

**Why the module is found without the loader.** The handler runs on the thread that faults, perhaps inside `DllMain` with the loader's lock held by this thread or another one, and perhaps with little stack left. It therefore takes no lock but the report's, and that one for a second at most, and asks the loader nothing: `VirtualQuery` says whether an address lies in an image and where that image begins, and the name is the one that the image gives itself in its export directory, read from memory that `VirtualQuery` calls readable and only inside the image's size. That need not be the name of the file: the stub of the tests, loaded as `steamclient64.dll`, calls itself `dock_stub.dll`. The program has no exports, so for its own image the handler has the name of its file, read beforehand. While the handler is at work a further fault is not reported, so that one of its own cannot call it again without end.

As one regular expression for each line, without its line feed:

```text
^dock-try: (version 1|step (arguments|library|exports|object|close|wait)|library-size ([0-9]{1,20}|unknown)|library-sha256 ([0-9a-f]{64}|unknown)|export-x[123] (found|missing|unknown)|object (given|none|unknown)|failure-code ([0-9]{1,10}|unknown)|guard (passed|object|table|entry-[0-9]{1,2}|unknown)|close-byte ([0-9]{1,3}|unknown)|time-(library|exports|object|close|wait) ([0-9]{1,20}|unknown)|threads-(before|after) ([0-9]{1,20}|unknown)|modules ([0-9]{1,20}|unknown)|module [A-Za-z0-9._+-]{1,64}|loader-error [0-9]{1,10}|fault [0-9]{1,10} (read|write|run|read-low|write-low|run-low|other) [A-Za-z0-9._+-]{1,64} [0-9]{1,10}|exit [0-9]{1,3})$
```

No line holds a path, an address, a name of the record or a name of a person.

**Who records what.** Section 14.1 of the record names what each step of a round writes down.

| What | Who records it |
|---|---|
| The client's build, the new files in the prefix, the memory before, at its peak and after | The app |
| The exit code and the time of the whole run | The app; the report has the code and the time of each step too |
| The size and hash of the library, the threads, the loaded libraries | The report |
| Why Windows refused the library, and where the process faulted | The report. The app adds what Wine's loader says on its standard error |
| New registry values and open connections | **Nobody.** The program does not look at them, and the app cannot. The evidence of the first round says so |

The page of section 10 reads the report and shows it. `DockTryReportReader` in `src/Paneport.Core/Dock` holds the grammar in the app, and a test compares it with the expression above in both directions and reads the expected outputs of the cases of `--try` with it. The reader also keeps the ranges of the table. So a change of the grammar is a change here, in `report.h` and in the reader.

### 7.6 The second round and its report

The mode `--second-round` of the device test build makes step T4 of the interface record ([dock-interfaces.md](dock-interfaces.md) section 14.3): a session of Valve's client without an account. Nobody signs in, no token is asked for, and none is in the process. The mode is built ahead, so that one sitting can hold both rounds. It runs only after the first round has passed. **Valve's client may contact Valve's servers in it** by itself. The mode is as absent from the program that ships as `--try` is, and `--try` does not change.

**Arguments:** `--second-round --client <folder> --library <size>:<hash>` as for `--try`, and `--build <number>`, the version of the client's build as Valve's manifest names it (section 2.4), a decimal number above 0 of at most 64 bits. The program needs it to judge the answer of H5. All four are required, in any order, and anything else is wrong.

**The order** is that of T4. What a step calls stands in the order of the calls:

| Step | Calls | What it needs to go on |
|---|---|---|
| `arguments`, `library`, `exports`, `object` | As in the first round, with X1. The guard then checks the client object | As in the first round |
| `session` | C2, C10, C11 with 1, C1 with the pipe open | Two numbers that are not 0; yes; a short text that names the public universe; no |
| `interfaces` | C3, C4, C5, C6, C7, and after each the guard for what it gave | An object that the guard passes |
| `events` | Five rounds of C9, and then X2 until it says no, with X3 after each message; 15 ms between two rounds | Messages of the form of B1, and events of section 7.3 of the record with their sizes |
| `answers` | H4, H5, U3, U4, U5, U15, U16, U20, U21, U22, A2, and A3 with folder 0 | See the table of the answers |
| `shutdown` | C12, C13, C1 | Yes from C13, then yes from C1 |

**The first answer that is not the one of the record ends the round,** but for a 2 of U4 (the table of the answers). The entry is reported, and nothing is called after it but the shutdown C12, C13 and C1. That one runs only when this run had the answers that support its entries: C11 supports the positions 0 to 11, so C12 and C13, and the no of C1 with the pipe open supports C1. It does not confirm it, since a neighbor that says no would look the same; the yes of C1 after C13 does. So an answer that ends the round in step `session` ends the process without another call. A yes of C1 with the pipe open does too, because the client may be gone then. If C13 says no in the shutdown, C1 is not called.

**The table of positions.** `round_entries.h` lists every function that the round calls, by its ID, its interface and its position, and the round has no other way to a function of an object. A test compares it with the record in both directions: each position is the one of its entry, and none is a position of section 14.5.

**The guard** is that of section 7.5 for every object, by address alone: the object can be read, its table lies in the library, and the entries from 0 to the highest position that the round uses lead to its code. That is 49 for the client object, 33 for the utilities, 173 for the user and 76 for the app manager. The round calls nothing of the app information (C5) and the cloud saves (C6), so of these it checks the object and the place of the table.

**What goes in and what comes out.** Each function of an object gets 0 for the arguments that it does not take, up to the third after the object. A text that the library gives is read only as far as `VirtualQuery` calls the memory readable, and it has to end in a zero within a limit: 64 bytes for C11, 1,024 for a path. The name that U21 sets is a fixed text of ours. The report holds verdicts and small numbers, and never a text of the library.

**Time.** Each call has 60 s, and everything from the step `session` on has 5 minutes together. When a limit is over, the process ends with 82 and nothing else is called. If the round had ended at an answer before, a shutdown that hangs keeps the code of that end. The end of the process is that of section 7.5: the threads and modules, the second watch, and `TerminateProcess`. The 5 seconds after the last call belong to the first round alone.

**Exit codes:** 81 when the whole round went through; **83** (`DOCK_EXIT_TRY_ANSWER`) when an answer ended it; 69 for a missing export, no client object or an object that the guard refuses; 82 for a limit; 64, 66, 67, 68, 77 and 78 as in the first round.

**The report, version 2.** The rules of section 7.5 for its lines hold here too, with these differences: the first line is `dock-try: version 2`, and a report has at most **240 lines**. Every fact stands exactly once in a report that has its last line, and is `unknown` when the round did not get there. The lines `loader-error` and `fault` of section 7.5 are written in this round too, with the same meaning.

| After `dock-try: ` | Values | Meaning |
|---|---|---|
| `version 2` | | The first line |
| `step <name>` | `arguments`, `library`, `exports`, `object`, `session`, `interfaces`, `events`, `answers`, `shutdown` | The step begins |
| `call <id>` | An ID of the record in lowercase | The function is called now. The last one in a report without an end may be the one that did not come back. In `events` the line comes once in each round for C9, X2 and X3, so after one of X2 or X3 the last call is either of the two |
| `library-size`, `library-sha256`, `export-x1`, `export-x2`, `export-x3`, `object`, `failure-code`, `threads-before`, `threads-after`, `modules`, `module`, `exit` | As in version 1 | As in version 1 |
| `guard-x1 <w>`, `guard-c3 <w>` to `guard-c7 <w>` | `passed`, `object`, `table`, `entry-<0 to 173>`, `unknown` | What the guard says of the object that this call gave |
| `answer-<id> <verdict>` | See below | The verdict on an answer |
| `value-h5 <n>` | 32 bits without a sign, `other-build`, `other`, `unknown` | What H5 gave. The number is written only when it is the one of `--build`. `other-build` is another one from 1,000,000,000 to 2,000,000,000, which looks like the version of a build; `other` is anything else, also a number of more than 32 bits. So no number that is not Paneport's own gets into the report, since it could be a part of an address |
| `value-u4 <n>`, `value-u16 <n>`, `value-a2 <n>` | 0 to 255, `other`, `unknown` | The state of the sign-in, the number of running titles, the number of library folders |
| `value-u5 <w>` | `yes`, `no`, `unknown` | Whether the client says that it is connected to Steam. The record names no answer for it, so there is no verdict |
| `length-a3 <w>` | `text`, `text-and-zero`, `other`, `unknown` | Whether the length that A3 gave counts the text, or the text with its zero |
| `events <n>`, `events-known <n>`, `events-own-user <n>` | 0 to 5,000, `unknown` | How many messages came; how many of them have a number of section 7.3 of the record; how many name the user of this session |
| `events-e1 <n>`, `events-e2 <n>`, `events-e3 <n>` | As above | How often the client said that it is connected, that connecting failed, and that the connection ended. Their data is not read |
| `size-event <w>` | `none`, `e1` to `e14`, `unknown` | The event whose size was another one |
| `ended-at <w>` | `none`, `guard-<id>`, `<id>` as after `answer-`, `unknown` | What ended the round. `none` when it went through; `unknown` when a limit ended it or no answer was judged |
| `shutdown <w>` | `whole`, `part`, `left-out`, `unknown` | C12, C13 and C1 were called; C13 said no and C1 was not called; nothing was called |
| `time-library`, `time-exports`, `time-object`, `time-session`, `time-interfaces`, `time-events`, `time-answers`, `time-shutdown` | As in version 1 | How long the step took, in milliseconds |

**The verdicts.** `passed`: the answer that the record knows came. `refuted`: another one came, so the entry is refuted. `expected`: the answer came that the record only expects. `unexpected`: another one came; that ends the round too, but it does not refute the entry by itself, since the expectation may be what is wrong. The one exception is `u4`: its `unexpected` is reported and the round goes on. `open`: the answer settles nothing, and the round goes on.

| `answer-` | Verdicts | The answer that lets the round go on |
|---|---|---|
| `c2` | `passed`, `refuted` | Neither number is 0 |
| `c10` | `expected`, `unexpected` | Yes. The record names no answer; that a user belongs to the pipe that it came with is this section's inference |
| `c11` | `passed`, `refuted` | Printable ASCII of at most 63 characters that holds "public", in any case of its letters |
| `c1-open` | `expected`, `unexpected` | No |
| `c3`, `c4`, `c5`, `c6`, `c7` | `passed`, `refuted` | An address that is not 0 |
| `x2` | `expected`, `unexpected` | A no after at most 1,000 messages in each round |
| `b1` | `passed`, `refuted`, `open` | The library writes no more than 24 bytes, and the data can be read in its whole size. `open` when no message came |
| `sizes` | `passed`, `refuted`, `open` | Every event of the record's table has its size. `open` when none came |
| `h4` | `passed`, `refuted` | The client folder |
| `h5` | `expected`, `unexpected` | The number of `--build` |
| `u3`, `u15` | `passed`, `refuted` | No |
| `u4` | `passed`, `refuted`, `unexpected` | 0 or 1. Also 2, connected, which is `unexpected`: the client may connect by itself without anybody signing in, and `u3` has just said no. Anything above 2 is `refuted` and ends the round |
| `u16` | `passed`, `refuted` | 0 |
| `u20` | `expected`, `unexpected`, `open` | A folder below the client folder. An empty text is `open` |
| `u22` | `passed`, `refuted` | The name that U21 set |
| `a2` | `open`, `unexpected` | A number up to 255, about which the record says nothing. With 0 there is no folder 0, and A3 is not called |
| `a3` | `expected`, `unexpected` | The client folder |
| `c13` | `expected`, `unexpected` | Yes |
| `c1-closed` | `expected`, `unexpected` | Yes |

Two paths are the same when they agree after `/` is read as `\`, without one `\` at the end, and without regard to the case of the letters. A path of the library is read as UTF-8. A folder below another one has no part `..`.

**Where the record leaves a choice,** this section takes the careful one. The record gives no text for C11, so any short text with "public" passes. It has no answer for U5 and A2, so U5 has no verdict, and A2 ends the round only with a number that no set of folders can have. It names no answer of C10, and no other one of C13 than yes or no, so both are inferences like the ones that the record marks "expected". Its "few rounds" of the loop are five. A3 with the number that A4 gives is step T5 and not called.

As one regular expression for each line, without its line feed:

```text
^dock-try: (version 2|step (arguments|library|exports|object|session|interfaces|events|answers|shutdown)|call (x[123]|c([1-7]|9|1[0-3])|h[45]|u([345]|15|16|2[0-2])|a[23])|library-size ([0-9]{1,20}|unknown)|library-sha256 ([0-9a-f]{64}|unknown)|export-x[123] (found|missing|unknown)|object (given|none|unknown)|failure-code ([0-9]{1,10}|unknown)|guard-(x1|c[3-7]) (passed|object|table|entry-[0-9]{1,3}|unknown)|answer-(c2|c10|c11|c1-open|c[3-7]|x2|b1|sizes|h[45]|u3|u4|u15|u16|u20|u22|a[23]|c13|c1-closed) (passed|refuted|expected|unexpected|open|unknown)|value-h5 ([0-9]{1,10}|other-build|other|unknown)|value-(u4|u16|a2) ([0-9]{1,3}|other|unknown)|value-u5 (yes|no|unknown)|length-a3 (text|text-and-zero|other|unknown)|events(-known|-own-user|-e[123])? ([0-9]{1,4}|unknown)|size-event (none|e([1-9]|1[0-4])|unknown)|ended-at (none|guard-(x1|c[3-7])|c2|c10|c11|c1-open|c[3-7]|x2|b1|sizes|h[45]|u3|u4|u15|u16|u20|u22|a[23]|c13|c1-closed|unknown)|shutdown (whole|part|left-out|unknown)|time-(library|exports|object|session|interfaces|events|answers|shutdown) ([0-9]{1,20}|unknown)|threads-(before|after) ([0-9]{1,20}|unknown)|modules ([0-9]{1,20}|unknown)|module [A-Za-z0-9._+-]{1,64}|loader-error [0-9]{1,10}|fault [0-9]{1,10} (read|write|run|read-low|write-low|run-low|other) [A-Za-z0-9._+-]{1,64} [0-9]{1,10}|exit [0-9]{1,3})$
```

No line holds a path, an address, a text of the library or a name of a person. The IDs are those of the record and no names of Valve.

**Who records what** is as in section 7.5: the app the files, the memory and the build, the report the rest, and nobody open connections. Of the registry the app looks for one value only, before the session and after it: whether `SteamPID` of section 12 of the record is there (section 10). The prefix of this round is made for it and deleted afterwards by the app, because the client leaves settings in it.

**How the app reads it.** `DockSecondRoundReportReader` in `src/Paneport.Core/Dock` holds this grammar beside the reader of version 1, and neither takes the other's version. It keeps the ranges and the table of verdicts too. A test compares it with the expression and the table in both directions, and reads the expected output of every case of `--second-round` with it. It is stricter than the reader of version 1: a line that begins with `dock-try: ` and has none of the forms refuses the whole report. These are **no result**, and the page says so with the reason:

- a report that is not valid as a whole: another version, such a line, a fact twice, steps out of their order, a line after the last one, too many lines or modules;
- a report that has its last line and lacks a fact;
- a report whose exit code is not that of the process;
- a report with 81 that does not have what a whole round finds: the three exports `found`, the object `given`, all six guards `passed`, and a verdict on every answer. Only `a3` may be `unknown`, and only with `value-a2 0`;
- a report that contradicts itself about the end. `ended-at none` goes with 81, a `shutdown whole` and no refused answer, where an `unexpected` of `u4` is none and goes with `value-u4 2` alone; an ID goes with 83 and the verdict `refuted` or `unexpected` on that answer; `guard-<id>` with 69 and that guard; `unknown` with any other code, and also with 69 when a name or the object is missing. After another end, only `c13` and `c1-closed` can have such a verdict too, and `u4` its `unexpected`;
- no report at all, and a last line that is missing although the process ended with a code of the program.

A crash or a tap on Stop leaves a report without its last line. That is not "no result": the page says how the program ended and names the last step and the last call. It says that this call may not have come back, because the report does not show it: after a call that did, the program can also end in another thread.

**Damaged lines.** Valve's library can write without a line feed, and a line of the report then stands behind its text. Such a line is not taken. A line that holds the report's mark and is not taken counts as damaged, in both versions, however long it is and in however many pieces it comes. When there is one, or when the host dropped lines, the page says that the last step and the last call are uncertain. A whole round needs every fact, so it cannot pass with a fact that was lost there.

**What has run.** The round ran against the stub client alone, natively on Windows. No case shows whether Valve's client keeps to the record. When one answer of the real client ends the round, the entries behind it stay candidates, and nobody tries the positions next to it (section 14.1 of the record).

### 7.7 The third round and its report

The mode `--third-round` of the device test build makes the steps T6 and T7 of the interface record ([dock-interfaces.md](dock-interfaces.md) section 14.4): it signs the player's own account in through Valve's library, asks a few questions and signs off. It is the only part of the test build that has a token. The program is built ahead. **It runs only after recelilious's explicit yes, once for T6 and once for T7,** and only after the second round has passed on the same phone. The mode is as absent from the program that ships as the two others are, and neither of these changes.

**Arguments:** `--third-round sign-in` for T6 or `--third-round licenses` for T7, with `--client`, `--library` and `--build` as in section 7.6. `licenses` needs `--wipe after-u1` or `--wipe after-answer` too, and `sign-in` refuses it. All that a mode needs is required, in any order, and anything else is wrong. No argument is secret.

**The order** stands in one place, `third_round.c`:

| Step | Calls | What it needs to go on |
|---|---|---|
| `arguments` | None. Then the program asks for the event of the session's end (section 7.4), which the two other modes do not | As in the first round |
| `token` | None of the library, which is not loaded yet. The token is taken once, and the payload and the ID in the token are read | A whole payload whose token holds an ID, and an event of the session's end |
| `library` to `answers` | All of T4 again, as in section 7.6 | Every answer as there, in this process |
| `sign-in` | C9, X2 and X3 until no message is left. Then U1 and U2. Then turns of C9, X2 and X3 with 15 ms between two of them, and U6 once after the first | X2 says no; U2 gives 1; a complete E5 |
| `signed-in` | U3 and U4, again after each turn. Then U5, U7 and A13 | U3 says yes and U4 gives 4 |
| `licenses` | Only in the mode of that name: turns with I2, then U10 twice, U11 twice, U10 three times, A1 | See the table of the answers |
| `sign-off` | U3 and U4, again after each turn while they leave open whether somebody is signed in, and once more after a plain no. Then U19 and turns with U3 and U4 | For U19 a yes and 4. After it a no and 0, 1 or 2 |
| `shutdown` | C12, C13, C1 | As in section 7.6 |

**What guards the account:**

- **Before U1** every answer of T4 was right in this process. The name that U22 gives back supports the positions 0 to 171 of the user, and H5 names exactly the build of `--build`. An answer that is wrong ends the round, and U1 and U2 are not called.
- **Right before U1 the messages are fetched until none is left.** The client may have tried to connect by itself, and an E2 or E3 of that attempt would read as Steam's refusal. Those are dropped and counted. Only a message that is fetched after U2 is an answer.
- **The session's end** is looked at before each step of T4, right before U1, between U1 and U2, in each turn, and between the calls of `signed-in` and `licenses`. After it no sign-in starts.
- **U19 is called only right after U3 said yes and U4 gave 4,** and T4 had U3 say no, so the answer changed with the sign-in. The two are asked anew right before U19 each time. If either is missing, U19 is left out.
- **Once U2 was called, every way out goes through `sign-off`,** whatever U2 answered: after a complete sign-in, a refusal, no answer in 90 s, a wrong answer or message, a step without time, and the session's end. There a yes of U3 with 4 says that somebody is signed in, and a no with 0, 1 or 2 that nobody is. Anything else leaves it open: Steam's answer can still be on its way, and the account would be signed in right after the program left the client. So the turns go on, and the two are asked again after each, until they are plain or the time for it is over (the table of the waits). A plain no ends that wait when it still stands after one more turn. That turn fetches what made the two say so, a refusal or the end of the connection, whose number would be lost otherwise. More turns would only let the client begin a sign-in.
- **Only entries of the two tables can be called:** `round_entries.h` and `account_entries.h`. An index beyond them, or an object that the guard did not pass, ends the process with 77 before a call. A test compares both tables with the record.
- **What stays open.** U2 and U19 lie on both sides of position 2, which makes a saved sign-in worthless. U22 shows how many functions lie below it and not their order. If the record had two neighbors the wrong way round, nothing before the call would show it. For U2 the risk is smaller, since the source of the record makes that call itself, and it never calls U19.

**The token.** The payload is taken apart as in section 5, where it lies. The ID is the `sub` of the token's middle part (record section 8). `token_id.c` reads it in a stream without a copy of the text, accepts only an individual account of the public universe, and the number is read out right before U1 and overwritten after U2. The buffer is overwritten once the sign-in is decided (`after-answer`), or right after U1 with `--wipe after-u1`, and always before U19 and C12. T6 has only the first way, which works whether or not the library copies the texts. T7 can try both. When the session ends, the watch overwrites it at once.

**Time.** Each call has 60 s. The calls of T4 have 5 minutes together, so a late one can get less, but nobody is signed in then. From `sign-in` on every call has its whole 60 s, whatever the ones before it took: at a limit the watch ends the process, and U19 would never come. A loop looks at its own limit between two calls, so its end is an orderly one. `signed-in` and `licenses` have the time of their wait and 60 s more as a whole, and before each call after the wait they look at it and at the session's end. When that time is over, the round ends with 82 and `ended-at time`, by way of `sign-off` and `shutdown`. So from there on, while the session goes on, only a call that does not come back within its 60 s makes the watch end the process. The waits:

| Wait | Limit | Then |
|---|---|---|
| For a complete E5 after U2 | 90 s | 71, by way of `sign-off` and `shutdown` |
| For U3 and U4 after E5 | 10 s | The two are judged as they stand |
| For I2 to have something and for E6 to rest for 2 s | 30 s | The answers are judged as they stand |
| For U3 and U4 before U19, while they leave open whether somebody is signed in | 10 s | U19 is called after a yes and 4, and left out otherwise |
| For U3 and U4 after U19 | 30 s, so that the round can tell how long it really takes | The two are judged as they stand |
| Everything after the session's end | 4 s: at most 1 s for the wait before U19, at most 2 s more for U19 and the wait after it, and the rest for `shutdown` | The watch ends the process with 0 |

**The end of the connection.** An E3 after a complete E5 and before U19 ends the round with 70, and `later-end` has its number, also when something else ended the round before. An E2 there only says that the client connects again and is not judged. An E2 or E3 that comes when the sign-in is decided already, after a refusal, after the 90 s or after the session's end, ends nothing, and `later-end` has the number of the first one: after 84 and 87 the page offers no try for a day (section 10). Messages of another user are not judged either.

**The size decides before the data is read.** Only the data of E2, E3 and E5 is read, and another size of one of these ends the round. So does a message of any event whose data cannot be read. Such a message is given back with X3 like any other, the rest of its turn is still read, and it does not cut the wait after U19 short. Only when the library wrote past the block does the program never call X2 again, since the next message could be longer still. Another size of any other event is named in `size-event-in` and ends nothing. Of E6 only its coming counts.

**Exit codes:** 81 when the whole round went through; 83 when an answer ended it; 70 when Steam refused or ended the sign-in; 71 when it did not answer; 65 and 77 for no token and a damaged one, 77 also when the program gets no event of the session's end; 82 when the time of a step was over between two calls; 0 when the session ended; and 64, 66 to 69, 78 and 82 as in section 7.6. A code that was decided before the session ended stands, unless the 4 s run out first.

**The report, version 3.** The rules of section 7.5 for its lines hold here too, with these differences: the first line is `dock-try: version 3`, and a report has at most **320 lines**. Every fact stands exactly once in a report that has its last line, and is `unknown` when the round did not get there. It has every line of version 2 with the same meaning, and these:

| After `dock-try: ` | Values | Meaning |
|---|---|---|
| `version 3` | | The first line |
| `step <name>` | Also `token`, after `arguments`, and `sign-in`, `signed-in`, `licenses`, `sign-off`, between `answers` and `shutdown` | The step begins |
| `call <id>` | Also `u1`, `u2`, `u6`, `u7`, `u10`, `u11`, `u19`, `a1`, `a13`, `i2` | As in version 2 up to `answers`. From `sign-in` on a function has its line only at its first call in a step, X2 and X3 too. So when the report has no end, the call that did not come back is any of its last step |
| `mode <w>` | `sign-in`, `licenses`, `unknown` | What the argument says |
| `token <w>` | `taken`, `none`, `failed`, `damaged`, `no-id`, `unknown` | Whether the token came whole. `damaged` is a payload of another form, `no-id` a token without an ID of an individual account |
| `token-wiped <w>` | `before-u1`, `after-u1`, `after-answer`, `session-end`, `unknown` | When its buffer was overwritten first. It stays `unknown` when no token came |
| `events-dropped <n>` | 0 to 5,000, `unknown` | How many E2 and E3 were dropped right before U1. The `events` numbers of version 2 end with the step `events`, so that no number hints at the size of a library |
| `size-event-in <w>` | As `size-event` | The same for the messages after T4 |
| `value-u2 <n>` | 0 to 255, `other`, `unknown` | The result number of U2 |
| `refusal <w>` | `none`, `u2`, `e2`, `e3`, `unknown` | What refused the sign-in |
| `refusal-result <n>` | 0 to 255, `other`, `none`, `unknown` | Its result number (section 7.5 of the record), also that of U2 |
| `refusal-retries <w>` | `yes`, `no`, `none`, `unknown` | Whether E2 says that the client keeps trying. `none` for anything but an E2 |
| `e5-seen <w>` | `none`, `other-user`, `part`, `servers`, `complete`, `unknown` | The most that an E5 said until the wait was over: none came; one came for another user only; one came without the byte for the servers; the servers are there and the app information is missing; both are there |
| `value-u4-in <n>`, `value-u4-off <n>` | 0 to 255, `other`, `unknown` | The state that `u4-in` judges, and the last one after U19. With `ended-at u3-off` and `sign-off left-out` the second is the state for which U19 was left out |
| `value-u5-in <w>`, `value-u6 <w>`, `value-u7 <w>` | `yes`, `no`, `unknown` | Whether the client is connected, whether it still tried to sign in, and whether terms have to be accepted |
| `value-a13 <w>` | `yes`, `no`, `not-asked`, `unknown` | Whether downloads are on. `not-asked` when A3 was not asked, which supports it |
| `later-end <n>` | 0 to 255, `other`, `none`, `unknown` | The result number of an E3 after a complete E5, or of an E2 or E3 that came when the sign-in was decided already. Both before U19, in `sign-off` too. `unknown` only when U2 was not called or the watch ended the process |
| `licenses-rest <w>` | `yes`, `no`, `unknown` | Whether no E6 had come for 2 s when U10 was asked |
| `layout-a1 <w>` | `place-12`, `place-16`, `both`, `neither`, `unknown` | Where in the block of A1 the upper half of an account's ID stands |
| `sign-off <w>` | `whole`, `part`, `left-out`, `unknown` | U19 was called, and then nobody was signed in; it was called, and that did not show; it was not called, in the step `sign-off` or because U2 was not |
| `ended-at <w>` | Also `session-end`, `e3`, `time`, and the IDs of the table below that can end the round | `session-end`: the session of the app ended first. `e3`: the connection ended after the sign-in. `time`: the time of `signed-in` or `licenses` was over between two calls |
| `time-token`, `time-sign-in`, `time-signed-in`, `time-licenses`, `time-sign-off` | As in version 1 | How long the step took, in milliseconds |

**The verdicts** are those of section 7.6. `-in` stands for the time after T4, and `-off` for that after U19:

| `answer-` | Verdicts | The answer that lets the round go on |
|---|---|---|
| `x2-in` | `expected`, `unexpected` | A no after at most 1,000 messages right before U1. Later a turn takes 1,000 and leaves the rest to the next |
| `b1-in` | `passed`, `refuted`, `open` | As `b1` |
| `sizes-in` | `passed`, `refuted`, `unexpected`, `open` | E2, E3 and E5 have their sizes. `unexpected` when another event of the record had another one, which ends nothing |
| `u2` | `passed`, `unexpected` | 1. Another number ends the round with 70 |
| `e5` | `passed`, `unexpected`, `open` | Both bytes are set in one message. `unexpected` when an E2 or E3 came first, which ends the round with 70, and `open` when the limit was over, which ends it with 71. None of them refutes U1 or U2 by itself (section 14.4 of the record) |
| `u3-in` | `passed`, `refuted`, `open` | Yes. Judged at the end of the wait in `signed-in`, and `refuted` only there. When the round ended before that, also at `u2`, it is what U3 said last before U19 was called or left out: `passed` for a yes, and `open` for a no, which settles nothing then |
| `u4-in` | `passed`, `refuted`, `open` | 4. Judged as `u3-in`, with `open` for any other state |
| `i2` | `expected`, `unexpected`, `open` | The name of app 7 is `Steam Client`. No verdict ends the round. `open` when the client knew nothing about the app |
| `u10-known` | `expected`, `unexpected` | The account has app 7. No verdict ends the round |
| `u10-other` | `passed`, `refuted` | The account does not have 2147483000, which is no app |
| `u11` | `passed`, `refuted`, `unexpected` | The count is above 0 and the same without a list and with one. `unexpected`, which ends the round too, for more than the 65,536 that the list holds |
| `u11-known` | `expected`, `unexpected` | App 7 is in the list. No verdict ends the round |
| `u10-list` | `passed`, `refuted` | The account has the first, the middle and the last app of the list |
| `a1` | `expected`, `unexpected`, `open` | The block of app 7 has the flag for a license. No verdict ends the round. `open` when A3 was not asked |
| `u3-off` | `passed`, `refuted`, `unexpected` | No. `unexpected`, with `sign-off left-out`, when everything before went through, but U3 and U4 did not say any more before U19 that somebody is signed in |
| `u4-off` | `passed`, `refuted`, `unexpected` | 0. Also 1 and 2, which are `unexpected` and end nothing: the client may stay connected without an account, as T4 allows |

**App 7 is a guess of this section:** that it is Steam's own entry and that every account holds it. The record has neither. So what the client says of it is only written down, and the page compares it with Paneport's own Steam service. What judges U10 and U11 needs no guess about the account.

**A whole round** has 81, `ended-at none`, everything that a whole second round has, `token taken`, `x2-in expected`, `u2`, `e5`, `u3-in`, `u4-in` and `u3-off` `passed`, `u4-off` `passed` or `unexpected`, `b1-in` `passed`, `sizes-in` `passed` or `unexpected`, `refusal none`, `e5-seen complete`, `later-end none`, `sign-off whole` and `shutdown whole`. With `mode sign-in` the token went `after-answer` and the facts of `licenses` are `unknown`. With `mode licenses` it went `after-u1` or `after-answer`, and `u10-other`, `u11` and `u10-list` are `passed` too.

**Which end goes with which:** `ended-at u2` and `e5` with 70, `e5` also with 71, `e3` with 70, `time` with 82, `session-end` with 0, and every other ID of the table with 83. When a call did not come back, the watch ended the process: with 0 after the session's end, otherwise with the code of the end that the report already has, or with 82 and `ended-at unknown`. `ended-at u3-off` with `sign-off left-out` says that the sign-in was gone before U19. The step `sign-off` is there whenever U2 came back, unless the watch ended the process before it. A round that ended before U2 has `sign-off left-out`, or `unknown` when it did not get past the step `library`, and its `value-u4-in`, `u3-in`, `u4-in`, `later-end`, `value-u4-off`, `u3-off` and `u4-off` are `unknown`. After the end of a round the way out goes on, so `b1-in`, `sizes-in`, `later-end`, `u3-in`, `u4-in`, `sign-off`, `u3-off`, `u4-off`, `c13` and `c1-closed` can still have a word that is none of a whole round, and `sign-off whole` can stand beside any end after U2. What came in the same turn as a wrong message or the session's end is still in `e5-seen`, `refusal` and `e5`. An answer that is wrong in the moment in which the session ends keeps its verdict and ends nothing, so any verdict can stand beside `session-end`.

As one regular expression for each line, without its line feed:

```text
^dock-try: (version 3|step (arguments|token|library|exports|object|session|interfaces|events|answers|sign-in|signed-in|licenses|sign-off|shutdown)|call (x[123]|c([1-7]|9|1[0-3])|h[45]|u([1-7]|1[01569]|2[0-2])|a([123]|13)|i2)|mode (sign-in|licenses|unknown)|token (taken|none|failed|damaged|no-id|unknown)|token-wiped (before-u1|after-u1|after-answer|session-end|unknown)|library-size ([0-9]{1,20}|unknown)|library-sha256 ([0-9a-f]{64}|unknown)|export-x[123] (found|missing|unknown)|object (given|none|unknown)|failure-code ([0-9]{1,10}|unknown)|guard-(x1|c[3-7]) (passed|object|table|entry-[0-9]{1,3}|unknown)|answer-(c2|c10|c11|c1-open|c[3-7]|x2|b1|sizes|h[45]|u3|u4|u15|u16|u20|u22|a[23]|c13|c1-closed|(x2|b1|sizes)-in|u2|e5|u[34]-in|i2|u10-(known|other|list)|u11(-known)?|a1|u[34]-off) (passed|refuted|expected|unexpected|open|unknown)|value-h5 ([0-9]{1,10}|other-build|other|unknown)|value-(u4|u16|a2|u2|u4-in|u4-off) ([0-9]{1,3}|other|unknown)|value-(u5|u5-in|u6|u7) (yes|no|unknown)|value-a13 (yes|no|not-asked|unknown)|length-a3 (text|text-and-zero|other|unknown)|events(-known|-own-user|-e[123]|-dropped)? ([0-9]{1,4}|unknown)|size-event(-in)? (none|e([1-9]|1[0-4])|unknown)|refusal (none|u2|e2|e3|unknown)|refusal-result ([0-9]{1,3}|other|none|unknown)|refusal-retries (yes|no|none|unknown)|e5-seen (none|other-user|part|servers|complete|unknown)|later-end ([0-9]{1,3}|other|none|unknown)|licenses-rest (yes|no|unknown)|layout-a1 (place-12|place-16|both|neither|unknown)|sign-off (whole|part|left-out|unknown)|ended-at (none|session-end|guard-(x1|c[3-7])|c2|c10|c11|c1-open|c[3-7]|x2|b1|sizes|h[45]|u3|u4|u15|u16|u20|u22|a[23]|c13|c1-closed|(x2|b1|sizes)-in|u2|e5|e3|time|u[34]-in|u10-(other|list)|u11|u[34]-off|unknown)|shutdown (whole|part|left-out|unknown)|time-(token|library|exports|object|session|interfaces|events|answers|sign-in|signed-in|licenses|sign-off|shutdown) ([0-9]{1,20}|unknown)|threads-(before|after) ([0-9]{1,20}|unknown)|modules ([0-9]{1,20}|unknown)|module [A-Za-z0-9._+-]{1,64}|exit [0-9]{1,3})$
```

No line holds a name, a token, an ID of an account, an app of the account, how many apps it has, a path, an address or a text of the library. A number of the library that is above 255 is `other`.

**What has run.** The program ran against the stub client alone, natively on Windows. There the cases of this round pass, but for the two that need a session of the native host, which have not run; their expected outputs come from runs that play the same without one. None has run under Wine. The cases hold, among others: that neither U1 nor U2 is called after a wrong answer of T4; that a fault of the token ends the round before the library is loaded; that U19 is called after a yes and 4, also when the sign-in comes late, the connection ended, an answer or a message was wrong, or the session ended, and is left out otherwise; and that a call which hangs or crashes leaves the lines before it. The page, its gate and the reader of this version stand in section 10. Whether Valve accepts the token, whether its library copies the texts of U1, and whether the limits fit shows only on the phone.

## 8. CEG

CEG is Valve's scheme in which a title's program is built for one user and one computer. C-0007 section 5 allows exactly one way to handle it: Valve's own client prepares the files, as on a PC.

- The Dock host makes the request through the client port and waits. It never reads, writes or compares the title's files, before or after.
- Whether a title has CEG cannot be told from its files. It is a value of the title's compatibility entry, set by hand (C-0007 section 5), and only `yes` asks for a preparation (section 4.3).
- Valve's client will write into the title's install folder. That is Valve's code acting as on a PC. A prepared file no longer has the hash that the depot's manifest names. Paneport has no check of installed files today, and one that is added has to know of these files. An update replaces a prepared file only when its content changed in the depot (library-and-downloads.md section 11); otherwise it stays as prepared, and step 6 asks again before each launch, so Valve's client decides what is out of date.
- What the preparation takes from "the computer" under Wine on an iPhone, and whether Valve's servers accept it, shows only on the device.

## 9. Interface records

**None is confirmed.** [dock-interfaces.md](dock-interfaces.md) holds the candidates, and it is tied to no build yet. C-0007 section 6 asks this document to record, for each client build, every interface slot and signature and how it was established, from permitted sources only. This section says what a record must hold, what the permitted sources can give, and where the rest comes from.

**Decided on 2026-12-22.** recelilious chose where the missing facts come from, and C-0007 1.5, with C-0001 1.2 and C-0003 1.14, says so (section 6 of C-0007). One separate session, the reader, may open source files of OpenSteamClient/OpenSteamworks, for facts only, in the folders `OpenSteamworks` and `OpenSteamworks.Data` only, at one commit: `d0abbe85f4b8314607836e1c588bb48813f642a4`. It wrote [dock-interfaces.md](dock-interfaces.md), a file of its own, and it writes neither the Dock host nor this document. Whoever writes one of these works from that record and never opens the project.

That record is a list of candidates. A fact counts as established only when a test build on the iPhone has confirmed it on the pinned client. Section 10 names the rounds in which that happens. Nobody signs in for the first one, and no token is in the process. A test that needs the account waits for recelilious's yes.

### 9.1 What a record holds

For one `steamclient64.dll`, named by build, size and SHA-256: every exported function that the Dock host calls, with its signature; every interface it asks for, with the name it asks by; every method it calls, with its position and signature; every callback it reads, with its number and layout; the order of the calls; the program files that the client writes itself; and for each of these its source and the date on which it was read. A record also names who wrote it and carries the statement of section 9.4.

### 9.2 What has to be known

1. How a program gets a client object from the library: exports and interface names.
2. How a user session is made without `steam.exe`.
3. How a refresh token is given to it, whether the account's name or ID must go with it, and how the answer arrives.
4. How to ask whether the account may run an app, and when the answer is final.
5. How to ask for the preparation of CEG files, and how its progress and result arrive.
6. How the library is told of a library folder that is not its own, and whether that takes a file, with which name and in which place; what the library expects in an app manifest, and how it is kept from updating, checking or removing a title there (C-0007 section 4).
7. How to launch an app's default option, how a running title is recognized, and what the client itself announces so that the title's Steam API finds it, within the bound of section 3.
8. How to sign off and shut down.

### 9.3 What the permitted sources give

| Kind of source | Allowed by | What it can give | What it cannot |
|---|---|---|---|
| Valve's public web documentation of Steamworks, without an account | C-0007 section 6, "public documentation" | How a game sees a running client; that a client must run and own the title; the public interfaces by name, and the public results and callbacks in words | Items 2 to 6 and 8, and the launch of item 7: the interfaces that Valve's own client programs use are not in it |
| The Steamworks SDK's headers | Forbidden (C-0003 section 5) | | |
| The READMEs and public documents of the reference-only projects | C-0007 section 6 | That this way works at all, the order of the steps, and some names | Positions, signatures and layouts. Names from there are hints, not a basis |
| Those projects' source, and SteamRE/open-steamworks with its forks | Forbidden (C-0007 section 6) | | |
| OpenSteamClient/OpenSteamworks, in its folders `OpenSteamworks` and `OpenSteamworks.Data` | C-0007 section 6, for the reader only | Candidates for items 1 to 8: names, positions, parameters, results and numbers | Anything certain. Its facts are of about April 2025 and probably from the client of another platform, so none counts without the device's confirmation |
| SteamKit2, which the app uses already | C-0003 section 6 | The network protocol between a client and Steam: the kinds of tokens, results and messages | Nothing about the library's functions |
| The Steam helper of Valve's Proton | Forbidden (C-0007 section 6) | | |
| Articles by people who watched the client run | C-0007 section 6 does not name them; read as public documentation | Files, registry values, and the order in which things start | Interfaces, as a rule. Many repeat what a forbidden project found, so each would need its own check |
| The library's own export table, read by a program of ours on the player's device | In part by the first round of C-0007 section 6: loading the library and asking it for an exported name that the reader's record gives. Reading the whole list of names stays open: no contract names it, and it touches the reverse-engineering risk of C-0007 section 8 | Item 1 in part: whether a name is exported | Signatures, and everything behind an object |
| Calling the library on the device and watching what it does | The first round of C-0007 section 6 for its three calls; the second round, without an account, after it (section 10); one that needs the account waits for recelilious's yes | Whether a candidate holds, and with it items 1 and 8 in part | Positions and signatures from nothing: it can confirm a candidate, not find one |

**The gap.** Apart from the reader's source, the permitted sources give the outer shape and no position or signature of the client's own interfaces. A wrong position in a table of functions calls some other function of Valve's client, and later with a signed-in account, so this document does not guess. The reader's record closes it with candidates, and the device has to confirm each of them (the start of section 9). Until it has done so for the facts that a start needs, the Dock path refuses every start, and everything around the record can be built and tested.

### 9.4 The reading statement

C-0007 section 6 says that nobody who writes the Dock host or this document reads the source code of madeira-dock, Madeira or their forks, SteamRE/open-steamworks or its forks, OpenSteamClient/OpenSteamworks, the Steam helper of Valve's Proton, or the headers of the Steamworks SDK.

**What was read.** The Claude session that wrote sections 1 to 10 opened none of them. On 2026-12-22 it did read lines 108 to 132 of this project's own research note `docs/research/steam_integration.md`, which summarize `steam_helper/steam.cpp` of Valve's Proton. No contract named that project then: the lines were read before the contract closed that source. The name `libraryfolders.vdf` in earlier versions of sections 4.2 and 9 came from there and from nowhere else. The session also read lines 40 to 58 of this project's own research note `docs/research/steam_launch_single_process.md`, on 2026-12-21 and again on 2026-12-22, and the session that reviewed this design read them too. Those lines summarize Madeira's documents, madeira-dock's repository page, and also source files of these products, which goes further than C-0007 section 6 meant. Between them they name an update server, package names, the unpack folder, a pin of the unpacked library, registry values, functions of Valve's client, one position in an interface, waiting times, the size of a JIT pool, a refusal while the account plays elsewhere, Valve's Windows service, and the search order for loading the library. Three other notes hold more lines of this kind: `process_and_memory_model.md`, `avalonia_ui_layer.md` and `wine_on_ios.md`. This session opened none of the three.

**What agrees.** These parts of the design agree with something in those lines. Each has the basis named here, or has none yet and says so:

| Part of the design | Basis of its own |
|---|---|
| The client folder `C:\Program Files (x86)\Steam` (section 4.2) | The well-known default folder of Valve's installer on a PC, a matter of general knowledge |
| The pin of the unpacked library (section 2.5) | C-0007 section 6 pins every supported build by hash and size, and the interface depends on that one file |
| The guess that `bins_win64` holds the library (section 2.4) | The package's name in Valve's own manifest. It stays a guess until the first download |
| Pins that name the plain zip (section 2.4) | The fields of Valve's manifest, and .NET's zip reader, which reads no `.vz` |
| A search order of the library's folder and `system32` (section 7.1) | Microsoft's public guidance on loading libraries safely. In the note it comes from the repository page, not from a source file |
| The limits of 90 s for the license and 180 s for the launch (section 4.3) | None: guesses, which the device run replaces with measured values |
| Code 73 and its message, that the account plays elsewhere (section 6) | General knowledge of how Steam behaves on a PC. How the library reports it has to come from an interface record |
| The question whether the library expects Valve's Windows service (section 10) | General knowledge that Steam installs a service on a PC. It is a question, and only the device answers it |

Sections 3 to 8 name no function of Valve's client. Section 7.5 states one position, that of C1, and refers to the entries of [dock-interfaces.md](dock-interfaces.md) by their IDs.

**The session that wrote the first round,** section 7.5 and the candidate port, worked from sections 1, 3.3, 6, 14.1 and 14.2 of the interface record alone. It opened neither the project that the record was made from nor any other source that C-0007 section 6 closes, and no line marked `[product source]`.

**The session that wrote the third round's program,** section 7.7 with `round.c`, `third_round.c`, `token_id.c` and `account_entries.h`, worked from the interface record, this document and the code of the second round. It opened none of the sources that C-0007 section 6 closes, neither the project that the record was made from nor another, and no file under `docs/research/`.

**From now on.** The lines of the research notes that summarize source files of existing products are marked `[product source]` since 2026-12-22 ([#212](https://github.com/recelilious/Paneport/pull/212)). Whoever writes the Dock host, its design or a record skips every marked line. They are not a source. Whoever writes a record states what they read, as here, and the reader's record names for each fact the file that it comes from.

**The unpacker of section 7.2** was written by another session, which opened no file under `docs/research/` and none of the projects above.

This document contains no disassembly and no decompiled code.

### 9.5 Sources of sections 3 to 8

- Valve, "Steamworks API Overview", <https://partner.steamgames.com/doc/sdk/api>, and "Steam DRM", <https://partner.steamgames.com/doc/features/drm>, as quoted in [steam_integration.md](../research/steam_integration.md) (section 3).
- `libraryfolders.vdf` has no source here. Whether the client needs such a file, its name and its place are open (section 4.2).
- How Wine keeps a link that a Windows program makes: Wine's `server/fd.c` and `dlls/ntdll/unix/file.c`, from the review of 2026-12-22 (section 7.2).
- Microsoft, "Dynamic-link library security" and "SetDefaultDllDirectories function", <https://learn.microsoft.com/en-us/windows/win32/dlls/dynamic-link-library-security> (section 7.1). Known from general knowledge and not read again for this document.
- What CEG is: C-0007 section 5 and general knowledge of Valve's announcements. No page was read for it, and the design rests only on the contract.
- Everything else is this project's own design and the contracts.

## 10. What only the iPhone shows

The rounds below need a candidate build and a page of the device test flavor. Everything in the list at the end of this section needs a confirmed interface record, a pin and M8.1 as well. It is confirmed in the phase 4 run of the [L8 brief](stages/L8-dock-alpha.md) and recorded in the L8 evidence.

**The first pin.** A pin that ships needs a record and the evidence of a Dock launch on that build (section 2.7), and that launch needs the pin. So a candidate pin with its candidate record goes into a build that only the owner's test device gets, from a branch that is not merged. The run gives the evidence, and the same pin and record are then merged with it. The rounds come before that and need neither: the device test flavor holds the candidate build in a file of its own, and the test build of the Dock host has the candidate port and takes the library's size and hash from the app. So the download, the load and the harmless calls can be tried before there is a confirmed record, while the program that ships refuses every library.

**The three rounds.** The candidates of the record are tried on the phone from the harmless to the risky, in a test build only, and a round runs only when the one before it did what the record says. The second round's place was decided under the delegation of 2026-12-22.

| Round | What it does ([dock-interfaces.md](dock-interfaces.md) section 14) | When it may run | State |
|---|---|---|---|
| 1. The harmless calls | Loads the library, gets a client object, makes the one call that should end the client, and ends the process, whatever that call answered. No pipe, no user, no token | Once the page below has a candidate build | Built (section 7.5). Its first try on 2026-12-31 ended at the unpacking (section 7.2): no session ran, and the library was not loaded |
| 2. A session without an account | The calls that need a session and no sign-in. Nobody signs in and no token is in the process, but Valve's client may contact Valve's servers by itself | After round 1 has passed. recelilious decides about that contact by running the round | Built (section 7.6), not run |
| 3. With the account | The sign-in, and after it the license, the launch and the preparation of a CEG title | After round 2 has passed, and only after recelilious's explicit yes, once for T6 and once for T7. T8 and T9 need a yes of their own | T6 and T7: the program is built (section 7.7) and so is the page (below); neither has run on the iPhone. T8 and T9: not built |

In the first two rounds no token is in the process, and the third needs one. C-0007 section 6 asks for that in the first round; for the second it is a rule of this design. It is taken literally: Wine and the app share one process, so Paneport's own Steam service must not have one either. The try runs only in a run of the app that never had a token in memory, and the test build of the Dock host stops before it would ask for one. Its mode `--try` (section 7.5) makes round 1 and nothing else, and its mode `--second-round` (section 7.6) round 2. The page below starts both, each with a tap of its own and in a launch of the app of its own. The prefix of round 2 is one that the app makes for it and deletes afterwards. A wrong position in the record then calls some function of a client that knows no account. Round 1 also gives the first numbers for memory and the JIT pool. It is the first round of C-0007 section 6. The rounds confirm the candidates of the reader's record, and a fact counts as established only then (section 9). That the call of round 1 returns does not show yet that it was the right one: a harmless neighbor would return too.

**The page for the first tries.** The developer menu of the device test flavor has the page "Dock first try" (S8.0.1). It makes round 1, after that has passed round 2, and in a package that is built for it a step of round 3 (all below). The shipped app has neither the page nor an argument of any round. The candidate, a version and its plain zips with name, size and SHA-256, stands in `tests/device/DockTryBuild.cs` and never in `client-pins.json`. Its version has to be a plain decimal number above 0 within 64 bits, as `--build` takes it; any other is refused there, before the first round. While it is empty, the page says that no candidate is set and offers nothing else. Otherwise it names each package of the candidate with its size, and the total, right above the first button, and says that `steam.exe` is left out and never started when the set holds `steam_win64` (section 2.4). Names, sizes and total come from the candidate. Then one tap, on a button that names the size of the download, downloads the zips, checks each against the candidate, unpacks them into the prefix `dock-try`, which no title uses, and runs `dockhost.exe --try --client <folder> --library <size>:<SHA-256>` as the one session of this launch of the app. The screen stays on from the tap to the end, because a phone that locks itself would put the app aside with its session. The size and SHA-256 are those of `steamclient64.dll` as it was unpacked. A zip that does not match stops the try before anything is unpacked. For rounds 1 and 2 the page starts nothing, not even the download, unless this run of the app never had a secret of a Steam sign-in: no sign-in is saved, none was read, saved or begun since the app was opened, and no password was typed, not even one that was never sent. Signing out is not enough, because the strings of a token stay in memory until the process ends, so the page then asks for a relaunch. `SecureTokenStore` keeps that one flag, because every token and every start of a sign-in passes it, and nothing clears it. The page looks again right before the session starts, and until the session has stopped no sign-in can begin: the password boxes are off and say so. A session whose stop failed keeps them off. The page needs JIT. The try, the Console page and the games share one `LaunchSession`: each takes the launch's one session before it downloads or prepares anything, gives it back when it started none, and offers nothing while another has it. It only clears the token channel, makes no drive `L:`, and deletes the cached state of section 1 after the session. Then it shows lines to copy for the evidence record: the version, what the check said of each zip, the package that held the library, the size and SHA-256 of the library, the SHA-256 of the list of unpacked files, the exit code with one sentence, the times, the memory limit, the footprint before, at its peak and after, and the granted size of the JIT pool, because the host does not report how much of the pool is used. The peak comes from four readings a second, so a shorter spike can be missed. The lines also name the files in the client folder that were not unpacked, taken before the cleanup and relative to that folder, with the names masked as section 1.8 says and with the same known values as on the page "Prefix files", the device's names among them. Once a session has started, another try needs a relaunch; the downloaded packages stay.

**Round 2 on the page** (S8.2.3). It has a button of its own, which is there only after round 1 has passed with exactly the candidate that is set. Passed means: the process ended with 81, the report of version 1 is valid, whole and says 81 too, the session stopped, and the report knows what the round looked for: the library's size and hash, the three exports `found`, the object `given`, the failure code, the guard `passed` and the byte of C1. Only the times, the threads and the modules may be `unknown`. Right above the button stands what the tap allows: nobody signs in, no account and no token are used, Valve's client may contact Valve's servers by itself, and starting the round is the decision to allow that. Nothing else starts the round, and nothing starts it after round 1. The preconditions are those of round 1: no secret of a sign-in in this run of the app and none saved, the launch's one session free, JIT ready, all of it looked at again right before the session, and no sign-in can begin until the session has stopped.

**The note between the rounds.** A launch of the app has one session, so a relaunch lies between the two rounds. The app keeps the pass in a small file of its own, `Library/Application Support/Paneport/runtime/dock-try/first-round.txt`, which is not backed up. It holds the candidate's version, a SHA-256 over the names, sizes and hashes of its packages, the SHA-256 of the library and of the list of unpacked files, the code 81 and the version of the report, and nothing personal. The page compares the version and the packages when it opens and at the tap, and the other two values once the packages are unpacked, before the session. A note that is missing, that differs in one character from the form that the app writes, or that belongs to another candidate means "round 1 first". When round 1 runs again, the note goes as soon as its session has started, and comes back only if it passes again. Round 2 keeps a note of its own beside it, `second-round.txt`, so that a later round 3 can be offered without running round 2 again, and the page shows and offers nothing for it: it has `second` in its first line and version 2 of the report, it is written and forgotten by the same rules once the session has stopped after a report that is valid and whole (section 7.6) and knows the library's size and hash and the failure code, and both notes go when the unpacked files are not those of round 1.

**Who can write the note.** Every Windows program can, because Wine shows it the app's folder through its Unix paths: a game, and Valve's library in round 1 itself. So the note proves nothing and guards nothing. A program that forges it makes the page offer a button too early, and one that deletes it costs another round 1. It cannot start the round, since only the tap does, and it cannot choose what the round loads: the candidate stands in the app itself, the packages are checked against it in each round, and the size and hash that the program gets come from the unpacking of that round. The preconditions do not read the note. What a forged note could still do is make a person run round 2 before round 1 has shown that the library loads. That person has read the text above the button, no account is in the process, and the program checks each object before it calls a function of it. A note that cannot be forged would need a key that a Windows program in the same process cannot reach, and Paneport has no such place.

**The prefix of round 2** is `dock-second-round`, which no title and nothing else uses. It is made anew for the round and deleted afterwards with its shader cache, whatever happened: after the round, after a tap on Stop, and after a failure of the unpacking, the start or the program. The deletion follows no link. It is also deleted right before a round makes it, and each time the device test flavor opens, so that what a crash of the app left goes at the next launch, whether or not anybody opens the page. If the session did not stop, a program may still run in the prefix. Then nothing is listed or deleted, the page asks to close Paneport, and the next launch deletes it. The downloaded packages stay. A round uses them again without a download when they still match, and fetches only one that does not.

**What the page says of round 2.** The result in one sentence, which also says when the client was connected without a sign-in (`answer-u4 unexpected`), then where the round ended and at which entry, the last call, whether the client said that it is connected (`value-u5`, `events-e1` to `events-e3`), the exit code beside that of the report, the times, the memory before, at its peak and after, each fact of the report with each verdict, and that nothing of the report is an address, a path or a text of the library. Before the deletion it lists the files in the client folder that were not unpacked, masked and bounded as in round 1. It does not list the rest of the prefix. The app's log has the exit code alone.

**The value `SteamPID`.** Section 12 of the record asks whether the client writes it. The end of a session saves the registry ([single-process-wine.md](single-process-wine.md)), so after a session that stopped, and before the deletion, the app reads `system.reg` of the prefix, as it did before the last look at the preconditions, and says "present" or "absent" for before and after, or "not known" when the file cannot be read. It never reads the value out. Two things it cannot see: a value that the client removed again before its end, and one in a key that is not saved.

**What the page does with the program's output.** The page reads the report of section 7.5 and shows it with the lines to copy, in a fixed order: how many lines it had, the steps, the error of Windows' loader and the faults where the report has them, each fact by its name, and the modules. A fact that never came is "not reported", which is not the program's own `unknown`. The report's exit code stands under that of the process, and the page says whether the two are the same. If the last line is missing, the page names the last step and says whether the program was ended or only the line was lost. A report that breaks a rule as a whole, such as one with another version or with a fact twice, is "not valid": the page gives the number of its lines and shows none of them. Version 2 of round 2 is shown in the same way, with its last call, and section 7.6 says what is no result there.

Valve's library writes to the same output, and what it writes can hold anything. So a line that is not of the grammar, or a piece of one, is counted and kept nowhere, and the page shows the number alone. No line of the program, not even one of the report, reaches the app's log, the Console page or a file: `IRuntimeHost.TakeProgramLines` gives the lines to the reader before all of these, from before the start until the app ends, because a program that could not be stopped can still write. Two limits remain. The native host takes a carriage return before a line feed away and hands out an unfinished last line like a whole one, so the reader cannot refuse either. And a line of the library that has exactly a form of the report is taken for one. A Dock session of a title does not capture the output at all.

**What Wine's loader says.** The report knows that Windows refused the library, and seldom why. So rounds 1 and 2 run with `WINEDEBUG=warn+module,trace+loaddll`: Wine's loader then says which library it did not find and which one needs it, which one failed to load or to start and with which status, which function is not there, and what it loaded. It says so on the app's standard error, not in the program's output. `DockLoaderLines` picks these lines out of what the host hands to the app's log, and once the program was started the record has them under "What Wine's loader said": each once, at most 40, and the library that was loaded last. A file stands there without its folder, and a name with anything but letters, digits and `._+-` is `unknown`. The app's log keeps the whole lines, with folders of the prefix, as it keeps every line of Wine's. The other Windows processes of the session write to the same place, so a line need not be about the Dock host, and a line that the host had to drop is not counted. Round 3 sets no such variable and has no such part, because there the lines of the runtime go to the report's reader and are only counted (below).

**What the record says of the packages.** Before its result it has the lines of section 7.2 about their entries: how the names are written, each entry that refused the build, and each other file that has the library's name. They name files of Valve's packages and hold no path of the iPhone.

**Round 3 on the page** (S8.0.1). One constant in `tests/device/DockTryBuild.cs` names the step of round 3 that the package is built for: `sign-in` (T6), `licenses` (T7) or `none`. The repository holds `none`, and with it the page shows and does what it does for rounds 1 and 2 and nothing more; a branch that builds a test package sets the word. With a step, the page shows a part of its own below the button of round 2: the order of the rounds in one line, what round 2 gave for U20 (a folder, or an empty text, which supports the position of U1 less), the text that the person agrees to, a switch and the button. The text is the one part of the page in the app's language. It says that the person's own account signs in, in Valve's client, and off again; that Steam has to be closed on every other device; that the phone must stay unlocked with Paneport in front; what stays open about the call that hands the sign-in over, whose worst result is a new sign-in in Paneport; and what to do if the try hangs. The switch is off again after each try.

**When a step is offered.** The notes of rounds 1 and 2 are there for exactly the candidate that is set, and for `licenses` the note of `sign-in` as well. Without them the page says which round comes first and has no button. It further asks for a saved sign-in, Paneport signed on with it, no limit from the tries below, no other try in this launch, the launch's one session free and JIT ready. All of it is looked at when the page opens, again at the tap, and a third time after the unpacking, right before Paneport signs off; at the tap and after the unpacking the saved sign-in is asked of the store itself, and the account name is read there for the redaction alone. Rounds 1 and 2 ask for the opposite of a sign-in, so the order for the person is: rounds 1 and 2 signed out, each in a launch of its own, then sign in, relaunch, `sign-in`, relaunch, `licenses`.

**What one tap does.** It downloads what is missing and unpacks the packages into `dock-third-round`, a prefix that is made for the try and deleted afterwards like that of round 2, also at each start of the device test flavor. Files that differ from those of the earlier rounds forget all their notes and stop the try. Before `licenses`, while Paneport is still signed on, the page asks its own service whether the licenses hold app 7 and what that app's name is. Then the try is noted, Paneport clears the token channel, signs off (the same sign-off as for a session of a title, section 4), hands the token over through the channel and runs `dockhost.exe --third-round <step>` as the launch's one session. Whatever happens, the channel is cleared, the prefix is deleted, the sign-off ends, and the page waits up to 60 seconds for Paneport to be signed on again. It says that it is, that it is not, or that Paneport removed the saved sign-in because Steam no longer takes it, with the service's own words and result number: whether the call used up the saved token shows only here. A session whose stop failed keeps the prefix and the sign-off, and the page asks to close Paneport. While the try runs, the page shows the step of the report and the seconds since the tap. Stop tells the session to end first (`BeginStop`), so that the program's watcher signs the client off, and stops it only after the program ended or after 10 seconds.

**The tries and their limits.** `runtime/dock-try/sign-in-tries.txt` holds up to 20 lines, each with the time in UTC, `sign-in`, `licenses-u1` or `licenses-answer`, the exit code (or `begun`, or `none` where the program was never started), the result number (or `none`, or `unknown`) and the candidate's version. Nothing of the account is in it. A line is written with `begun` before Paneport signs off, so that a crash counts as a try, and settled afterwards. The limits are Paneport's own, since Steam publishes none:

- One try in a launch of the app, 10 minutes between two, and 3 in 24 hours.
- 60 minutes after Steam said no, also when its answer came beside a wrong message or after the wait for it. A lost or busy connection and a session held elsewhere (the result groups of record section 7.5) wait 10 minutes.
- 60 minutes after a try that did not end as planned (`begun`, 82, a refusal without a number, such as an E2 or E3 of another size than the record's before a complete E5, a code that the program never gives), with the line that somebody has to look at the record first.
- 24 hours after result 84 or 87, whatever ended the round and whatever came after it.
- After two refusals in a row for the account, the token or too many tries, this candidate offers nothing more. A whole `sign-in` or `licenses` ends the row. A try that ended for another reason neither counts nor ends it: a Stop, a time limit of ours and a lost connection are no refusal by Steam. A `licenses-u1` that failed does not count once `sign-in` has passed with the candidate.
- A file that cannot be read, a link and a folder count as one try just now.

The next `licenses` overwrites the token after the answer instead of right after U1 (`--wipe after-answer`) once a `licenses-u1` of the candidate ended with 70 or 71. A library that only keeps the addresses of the texts fails the first way every time.

**The note of `sign-in`.** A pass is kept in `sign-in.txt`, in the form of the other notes with `sign-in` in its first line and version 3 of the report, and goes when `sign-in` runs again. `licenses` keeps none. Beside the note of round 2 stands `second-round-u20.txt` with the one word `expected` or `open`. It is written with that note, also by a package whose step is `none`, and only its text on the page follows from it. A Windows program can write to all of these files, as to the other notes; the guard is that the program checks T4 again in the same process before U1, and that only the tap starts a try.

**What of the account gets out.** Nothing of it is meant to be written anywhere. The report of section 7.7 has no name, no number or title of an app, no count, no ID and no token. In round 3 the lines of the runtime go to the reader like the program's own, and are only counted (`TakeProgramLines` with `withRuntime`), because a Wine message can name a file, and Valve's folder `userdata/` has the account's number in its name. The list of left files names a folder that the packages did not bring and nothing of what is in it. The same holds for `appcache`, `userdata`, `steamapps`, `config`, `logs` and `depotcache`, also when a package brought a file there. The free texts of the record and the status go through `PersonalDataRedactor` with the account name, and a last pass takes the name out of the whole record. The comparison with the own service appears as two lines, the license and the name, each `fits`, `differs` or `not compared`; `differs` is only said where the service confirmed it.

The logic is `DockTry` in `src/Paneport.Core/Dock`, with `DockRoundPass` for the notes, `DockSignInTries` for the tries, `DockRoundPrefix` for the prefixes of rounds 2 and 3 and `DockRegistryLook` for the registry, and `DockKnownAppLook` in `src/Paneport.Steam` for app 7; the view is `DockTryView` in `tests/device`. `DockTryUnpacker` unpacks and checks the candidate with one `ClientInstaller` (section 7.2), which also states the values of the library and of the list.

- That Valve's server gives the pinned packages to the app, as plain zips (section 2.4).
- That the library loads and runs under FEX and Wine on iOS, how much memory it takes, and how much of the JIT pool.
- That Valve's servers accept the token (section 5) and the build.
- That Valve's library recognizes the installed title in the session's library folder, through the link to its install folder and with the app manifest that the library manager writes, and leaves its files alone.
- That a SteamStub title and a CEG title start with Valve's code doing every check.
- How soon after a game's end Steam accepts the next sign-in (section 4.4).
- Whether both clients could stay signed in at the same time (C-0007 section 4). The app pauses and signs off until a test and a change of the contract say otherwise.
- The list of files that Valve's client writes, and that those of section 1 are gone after the session and after sign-out. The page of section 1.8 takes the lists.
- That the record of a Dock session with a sign-in, as it is on the device and as it is exported, holds no token, and that its export holds no account name and no other personal data (section 4.1, step 8).
- Whether Valve's library expects its Windows service, and what happens without it. Today no service runs in a session, and the planned helper policy refuses `services.exe` (pseudo-processes.md section 10.2).
