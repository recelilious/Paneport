# App Shell

| Author | Timestamp (UTC) |
|---|---|
| Claude (Anthropic), for the Paneport project | 2026-10-30T01:49Z |

Back to the [design index](README.md).

This document records the design of Paneport's app shell: the domain model, service interfaces and view models in Paneport.Core, the views in Paneport.UI, and the desktop head with its fakes in Paneport.Desktop. Stage M0.3 wrote it (see the [L0 brief](stages/L0-foundation.md)). It completes the first design record that [solution-and-build.md](solution-and-build.md) gives these three projects. Where this document and a contract differ, the [contracts](../contracts/README.md) win.

## 1. Components and dependencies

| Component | Holds | Depends on |
|---|---|---|
| Paneport.Core | The domain model, the service interfaces, the secret value type, the Steam stub and the view models | No other project. The CommunityToolkit.Mvvm package for the view models. No platform API. |
| Paneport.UI | The application class, the main view, the four pages, the styles, the data templates, and the sink that passes Avalonia's warnings to the app's log | Paneport.Core; the Avalonia and Avalonia.Themes.Fluent packages |
| Paneport.Desktop | The composition root, the window and the fakes | Paneport.Core, Paneport.Steam (no code yet) and Paneport.UI; the Avalonia.Desktop package |

```mermaid
flowchart LR
  Desktop["Paneport.Desktop<br>composition root, fakes"] --> UI["Paneport.UI<br>views"]
  Desktop --> Core["Paneport.Core<br>model, interfaces, view models"]
  UI --> Core
  iOS["Paneport.iOS<br>composition root, device stores"] --> UI
  iOS --> Core
```

- The view models live in Paneport.Core and never reference Avalonia. Paneport.UI binds its views to them. The heads implement the interfaces and create everything in a composition root: Paneport.Desktop with fakes, and Paneport.iOS with the device's implementations since M1.3 ([ios-app-head.md](ios-app-head.md) section 3). The directions are those of C-0004 section 2, and each test project's dependency direction test checks them.
- View models reach the native host only through the runtime host interface (C-0004 section 1).
- The main view is a control, not a window. The desktop head puts it in a window, and the iOS head shows it as its single main view (`avalonia_ui_layer.md` section 2.1).

## 2. Domain model

| Type | What it holds | Basis |
|---|---|---|
| `TitleId`, `TitleSource` | A title's identity: `steam-<appid>` for a Steam title, `local-<slug>` for any other | C-0008 section 1 |
| `Title` | Identity, display name, install state and launch path | C-0007 sections 4 and 5 |
| `InstallState`, `InstallStatus` | Not installed, downloading with its progress, installed, or update pending | C-0007 section 4 |
| `LaunchPath` | Not classified yet, Direct or Dock | C-0007 section 5, C-0008 section 2 |
| `HostAbiVersion` | The host interface version, with the major version in the high 16 bits and the minor in the low 16 | C-0005 section 1 |
| `MemoryBudget` | The memory limit, the available memory and the current footprint in bytes, and whether the limit reached the Game Mode level | C-0005 section 2 |
| `AppSettings`, `LocaleOption` | The app settings (section 4) | C-0005 section 2 |
| `Secret` | A secret value whose text form is redacted | C-0010 section 2 |

Rules that the types enforce:

- **Slugs.** C-0008 section 1 allows "lowercase letters, digits and single hyphens". The shell reads this as one or more groups of lowercase ASCII letters and digits joined by single hyphens, the pattern `^[a-z0-9]+(-[a-z0-9]+)*$`: no leading, trailing or double hyphen, and no letter outside ASCII, since the slug becomes a file name. For the same reason a slug is at most 64 characters long (`TitleId.MaxSlugLength`), which keeps the compatibility file's name and its temporary file's name far below the 255 units that NTFS and APFS allow (M6.4, `compat-db.md` section 2). M6.4's title schema must use the same pattern (section 10).
- **App IDs.** An app ID is never 0 and is written without leading zeros, so that each title has exactly one identity text and one compat file name. Parsing rejects anything else, including any character other than an ASCII digit. That covers a trailing NUL character, which the .NET integer parser would otherwise skip.
- **Local titles never take the Dock path.** A title not obtained through Steam can start only directly, and the app refuses to launch one that shows a Steam marker (C-0007 section 5, C-0008 section 5). `Title` rejects a local title with the Dock path.
- **Download progress** is a fraction from 0 to 1. The shell shows it as a whole percentage, rounded down once the binary error of the product is rounded off (0.29 gives 29%, not 28%), and an unfinished download never shows 100%.
- **ABI compatibility.** Two versions are compatible when their major versions match. The .NET side refuses to start on a different major version (C-0005 section 1); M1.3 adds that check at startup.
- **Memory sizes** are in bytes. The shell shows whole MB of 1,048,576 bytes, rounded down, the unit that C-0005 and C-0009 use for the memory limit.
- **Secrets.** `Secret.ToString()`, string interpolation, composite formatting and the debugger all give `[redacted]`. Only `Reveal()` returns the value, so every use of a secret is easy to find in review.

## 3. Interfaces

| Interface | Covers now | Desktop head | Real implementation |
|---|---|---|---|
| `IRuntimeHost` | The implementation's name, the ABI version and the bindings' version, the import, the host's events and log lines, the memory budget and the JIT group of interface 1.3: `GetJitStatus`, `SetJitEnablerOpened`, `NoteJitForeground` and `RequestJitPool` | `FakeRuntimeHost` (section 6), which has no JIT | `NativeRuntimeHost`, the host adapter over Paneport.Interop ([ios-app-head.md](ios-app-head.md) section 4) |
| `ILibraryService` | Listing the titles | `SampleLibrary` (section 6) | M7.1 builds the library from Steam; M6.5 adds imported titles. The iOS head uses `EmptyLibraryService` until then. |
| `ISteamService` | The sign-in state only | `SignedOutSteamService`, from Paneport.Core | M2.3, in Paneport.Steam |
| `ISettingsStore` | Loading and saving `AppSettings` | `InMemorySettingsStore`, for one run | `FileSettingsStore`, a file in the settings folder of C-0004 section 4 (ios-app-head.md section 5) |
| `ITokenStore` | Reading, writing and deleting the Steam sign-in: the refresh token and the account name, as a `SavedSignIn` | `InMemoryTokenStore`, for one run and never on disk | `SecureTokenStore` over the keychain (C-0004 section 4, ios-app-head.md section 5); M2.3 (S2.3.3) makes the Steam service use it |
| `ILog` | Writing a log line | `ConsoleLog`, to the terminal | `FileLog`, a file below `Library/Caches/Paneport/` (ios-app-head.md section 9) |
| `IUrlOpener` | Asking the system to open a URL: `OpenAsync`, on the main thread, false when the system refused. StikDebug's request is its only user. | `DesktopUrlOpener`, which refuses every URL | `UrlOpener` in Paneport.iOS, over UIKit's `OpenUrl` with a completion handler; it never asks `canOpenURL` and never logs the URL, which holds the re-signed bundle identifier |
| `IGuestSession` | The launch's one session as the console needs it: why nothing can run, the programs, the prefix installer's run, and starting, launching, ending and stopping | None: the desktop head has no console | `GuestSession` in `tests/device`, over Paneport.Interop ([ios-app-head.md](ios-app-head.md) section 10) |
| `INavigator` | Opening a page on top of the current one | Not a head's: the shell implements it | The shell (section 5) |

- **Shape.** Each interface covers only what the shell shows now, so that later stages, which know more, can change it cheaply before the iOS head exists. The library service and the settings and token stores are asynchronous, with a cancellation token, because their real implementations wait on files, the keychain or the network. The runtime host's members are synchronous. `ImplementationName`, `AbiVersion`, `BindingsVersion`, `ImportName` and `GetMemoryBudget` are fixed values or cheap calls that any thread may make, such as `pp_abi_version` and `pp_memory_get_budget` (C-0005 section 2). `EventCount`, `LastEvent` and the `EventReceived` event belong to the UI thread, where the adapter counts and raises each event that the host event thread posted (ios-app-head.md section 4). The Steam sign-in state is a plain property until M2.3 designs sign-in. `ILog.Write` returns at once, so that logging never waits.
- **`AppServices`** collects the six services that a head provides, what the Diagnostics page reads besides the host (ios-app-head.md section 8), and the JIT flow (below), and the shell takes it. A head that gives a developer menu, as the device test flavor does, gives it to the shell beside the services. The token store has no user yet; the Steam sign-in of M2.3 is the first.
- **The JIT flow.** `JitFlow` in `Paneport.Core/Jit` is the app's side of C-0006 section 3, one object for the life of the app, which each head creates and `AppServices.Jit` holds. It takes the runtime host, the URL opener, the list of verified iOS builds (`VerifiedIosBuilds`, read from `compat/ios-builds.json`), the bundle identifier, the process identifier, a clock and the log. Everything in it runs on the UI thread. `EnableAsync` tells the host (`SetJitEnablerOpened(true)`) right before it asks the opener for `StikDebugRequest.Build(...)`, and takes it back (`SetJitEnablerOpened(false)`) when the system refuses or throws. `OpenFailed`, which the page shows as "iOS did not open StikDebug", stays false when the host refuses the call, because iOS was not asked. It is not re-entrant. The flow follows the host's state-change events (kind 1): it records the state in a timeline of at most 64 entries, reads the status, and when the status is `debugger_attached` asks for the pool, 512 MiB, once for each entry into that state, whether it saw the attach in an event or in a reading on the return to the foreground. A refused call is logged with its status name and the state is read again; a `NativeHostException` never escapes. A status that cannot be read, as on an older host or on the desktop, leaves `Status` null, and the screen says so. The log holds state and status names only, never the URL, the bundle identifier or the process identifier.
- **The host's lines and events.** `HostFeed` in `Paneport.Core/Hosting` is the queue between the host event thread and the UI thread. The host's thread adds to it and never waits; the UI thread gets at most 512 items at a time, with consecutive lines as one batch. Lines and events keep the host's order, so the lines before a process's exit are there before its event. At most 2,048 lines wait. Further lines are dropped and counted for their source, and one report stands where the gap is, before the next line of that source or the next event. Events are never dropped.
- **The Steam stub** `SignedOutSteamService` is in Paneport.Core, not in a head, because both heads use it until M2.3: the desktop head now, and the iOS head of M1.3.
- **Logging.** A log line never holds a password, token or other personal data (C-0010 section 2). Where the shell logs a failure, it writes the exception's type and not its message, because a message can hold a local path. A `Secret` written into a message shows as `[redacted]`. Avalonia's own warnings reach the log through `AvaloniaLogForwarder` in Paneport.UI, under the same rule (section 6).

## 4. Settings

| Setting | Values | Default | Used by |
|---|---|---|---|
| Locale | A BCP 47 language tag from the list below | `en-US` | The session configuration of `pp_session_start`, which takes the locale from the app settings (C-0005 section 2) |

This is every setting so far. A setting is saved as soon as the user changes it; there is no Save button. A newer change cancels a save that has not finished and saves in its place, which is not logged as a failure. The choice stays disabled until the page has loaded, because the loaded value would overwrite an earlier choice. Opening the Settings page again shows the value from the store.

The Settings page offers these locales, each with an English display name: `zh-CN`, `zh-TW`, `en-GB`, `en-US`, `fr-FR`, `de-DE`, `it-IT`, `ja-JP`, `ko-KR`, `pl-PL`, `pt-BR`, `ru-RU` and `es-ES`. The names are written out in `LocaleOption` rather than read from `CultureInfo`, because the iOS build may run in globalization-invariant mode, where most cultures are missing. A saved locale that is not on the list leaves no choice marked instead of failing.

## 5. View models, navigation and views

- **Shell.** `ShellViewModel` offers the sections Library, Settings and Diagnostics, keeps a back stack, and shows one page at a time. It starts on the Library section; the head runs its `StartCommand` once the view is shown, which loads the Library.
- **Sections.** The navigation bar's entries are buttons that run `OpenSectionCommand`, and each `NavigationEntry` tells the view whether to mark its button. Opening a section, even the one already marked, shows a new page for it and clears the back stack. Choosing Library on a title's details therefore returns to the list, as tapping the current tab does on a phone. A new page reads its data from the services, which is why a changed setting survives a visit to another page. The page's view is not always new: when the new page has the type of the one shown, as when the marked section is chosen again, the main view's content control keeps the view, because the compiled templates of `App.axaml` recycle their views, and binds it to the new page, which it shows before the page has loaded.
- **Pushed pages.** A page opens another page through `INavigator.PushAsync`, which puts the current page on the back stack. Going back returns to that page as it was, without loading it again. The Library opens Title details this way.
- **Loading.** The shell loads each page once, when it first shows it. While it loads, the main view shows a progress bar. If the load fails, the main view shows "This page could not load its data." and the failure is logged (section 3).
- **A newer section wins.** `OpenSectionCommand` stays available while a page loads, so a slow page never disables the navigation bar. A newer run of the command cancels the load of a page that an earlier run opened, through the command's token, and the shell treats that cancellation as a normal end (section 7). The first Library page loads under `StartCommand`'s token and a pushed page under its caller's, so leaving either does not cancel its load: the load runs to its end on a page that is no longer shown (section 10).
- **JIT setup.** `JitSetupViewModel` ("JIT setup") and `JitSetupPage` show the steps (install StikDebug and finish its setup once, turn LocalDevVPN on, tap Enable JIT, wait for Paneport to return, watch the state reach ready), the Enable JIT button, the state in plain words with the contract's name, such as "Not enabled (not_debugged)", one sentence for it, a progress bar while the state is `debugger_attached`, `requesting`, `waiting_detach` or `verifying`, and "2 of 4 regions" while requesting. A failure shows one sentence for its reason and the advice to close Paneport in the app switcher, open it again and enable JIT again. A debugger that is not StikDebug's, such as Xcode's, gets its own message, and the button stays available. When iOS does not open StikDebug the page says to check that it is installed. An iOS build that is not on the verified list gets a warning that names the version and build, and the user can go on (C-0006 section 6). The button works only in `not_debugged` and while no opening waits for iOS. Below, the page shows the figures of the evidence record of L3: the iOS version and build, the model, the two debugger flags, the pool asked and granted, the regions, the authorization time, the time in each state, and the timeline with UTC times to the millisecond. While shown, the page follows `JitFlow.Changed` and the memory timeline's sample, which comes once a second on the UI thread, because a mapped region and a foreign debugger raise no event. Until StikDebug was asked for, the host reads the debugger flags only when it is told to, so showing the page calls `NoteForeground`, and so does each sample while the state is `not_debugged`; in every other state a sample only reads the state. It never shows or logs the bundle identifier or the process identifier.
- **Console.** `ConsoleViewModel` and `ConsolePage` are the in-app console of L4, which only the device test flavor opens; `App.axaml` has no template for it, so the main app cannot show it. The page has the status in one sentence, what became of the prefix, "Run sample program" for `console.exe`, "Terminate" and "Stop session", the list of programs, the output and the summary.
  - **Run.** It refreshes the JIT flow first. When the state is not `ready`, or the host refuses with `JitNotReady`, no session starts and the page offers JIT setup, which it opens through `INavigator`. When the host refuses with `SessionExists`, the page says that the app must be closed and opened again, and the earlier output and summary stay. Otherwise it waits for the prefix installer, starts the session and launches the program off the UI thread. The host has no session-started event, so the console's own line "Session started." comes from the start's return. "Stop session" may block the UI thread for up to 30 seconds, as the host's main-thread rule asks.
  - **Output.** One line for each of the host's, with `host: `, `runtime: ` or `stderr: ` before a line that is not the program's standard output, and `console: ` before the console's own. A continued line is joined to the one before it, a gap shows as "[n lines dropped]", and the last 500 lines stay. Of the address map, only the last line shows.
  - **Summary.** The program, its exit code, the time from the tap to the first output line and to the exit, the peak footprint, the lowest and the highest memory limit, each thermal state with its time, the JIT pool and the dropped lines. It reads the budget and the thermal state at the tap, at the session's start, at each sample of the memory timeline and at each session event, and it is fixed once the session ended.
- **Pages.** Library lists the titles sorted by name, each with its identity, install state and launch path; choosing one opens Title details, which also shows the source and what the launch path means. Settings shows the locale, the Steam sign-in state and a JIT block with the state text and a "JIT setup" button that pushes the JIT setup page through `INavigator`; the block follows the flow only while the page is shown. Diagnostics names the host implementation, so that a fake value is never taken for a device reading, and shows the ABI version and the memory budget. Its Refresh button shows the latest sample of the memory timeline and takes none of its own (ios-app-head.md section 8).
- **Main view.** A navigation bar at the bottom, a header with a Back button and the page's heading, the progress bar and error text, and the page. The heading trims a long title name; Title details shows the whole name, wrapped. The layout works at desktop and phone widths alike. The navigation bar's cells are equal and leave little space beside the names, so that the four names of the device test flavor fit a phone in portrait, 402 points wide.
- **Titles in the Library are buttons**, not list selections, so that arrow keys never open a title and a click, a tap or Enter does.
- **View matching.** `App.axaml` holds one data template per page view model type, and the main view's content control picks the page's view through them. The match is by type and compiled; nothing looks a view up by name. Avalonia's template view locator does, through `Type.GetType`, which the trimming analyzers reject. A compiled template with a `DataType` matches only an instance of that type. A view built in code, such as a page of the device test flavor's developer menu, gets its template from `ViewTemplates.For<T>` in Paneport.UI, which matches only an instance of `T` and builds a new view each time, because a view built in code takes its view model's values when it is built.
- **No view template matches null.** A content presenter whose content is null, but whose own template does not match null, looks for another template through the logical tree and then the application's templates, and builds the first one that matches. The Settings page's locale box makes such lookups, in the main app as in the device test flavor:
  - its selection box, at the first layout while the saved settings load or when the saved locale is not one that the page offers;
  - its selection box, when a Settings page that has loaded with a locale selected is left or chosen again while it is shown; and its items, whether or not a locale is selected, when a Settings page is left after its drop-down has been open: the view that leaves loses its data context while it is still in the logical tree, and the view that stays first shows the new page before it has loaded. Choosing Settings again clears no item, because every Settings page has the same list of locales;
  - its items, during layout, whenever the drop-down recycles them: when its list scrolls, or when the window turns while it is open. The list is limited by the window's height, so with headless metrics about 15 locales make it scroll in landscape, against 13 today. Any `ItemsControl` with an `ItemTemplate` on a virtualizing panel makes the same lookup when it recycles an item;
  - its selection box, and its items once the drop-down has been open, during layout, if the main view is attached to a window again while Settings is shown, which neither head does.

  The main app is safe only because no application template matches null, so nothing is built there; hence the rule. The developer views read their view model as soon as they are built, so a view built for null throws, where a template that tolerates null would build an empty view. During layout nothing handles the exception, and the app ends, as the device test flavor did on L1's device run. Inside the shell's page binding Avalonia catches it and logs a binding warning, the next page stays blank, and a view that left stays in the logical tree. Avalonia's generic `FuncDataTemplate<T>` matches null when `T` is a reference type. So can a template whose match the caller supplies, such as the non-generic `FuncDataTemplate` or `FuncTreeDataTemplate`, and a type that implements `IDataTemplate` or an interface that extends it, such as `ITypedDataTemplate`. Neither `src/` nor `tests/device` has the generic template, a type that implements one of these interfaces, or a using alias of one, and only `ViewTemplates.cs` makes a template with the caller's match. `ViewTemplatesTests` checks the rule at every site but the last, with the drop-down's items made 34 high for its recycling, so that today's 13 locales overflow. It reads the sources for the generic template, for a template with the caller's match outside `ViewTemplates.cs`, for a type whose base list names `IDataTemplate` or an interface that extends it, and for a using alias of one of these, with the names of Avalonia's template interfaces and of its non-generic templates with the caller's match taken by reflection from the Avalonia assemblies that Paneport.UI references. It allows Avalonia's generic `FuncTreeDataTemplate<T>`, which matches only an instance of `T`, as another of its tests pins (section 8).
- **Bindings** are compiled, the default in Avalonia 12 (`avalonia_ui_layer.md` section 2.4), so a wrong path fails the build. A title's button reaches the Library's command through a typed cast of the page's data context. XAML is compiled at build time and never loaded at run time (`avalonia_ui_layer.md` section 3.4).
- **Generators.** The view models use CommunityToolkit.Mvvm's `[ObservableProperty]` on partial properties and `[RelayCommand]` (C-0010 section 2). Partial properties need C# 14's `field` keyword, which CommunityToolkit.Mvvm accepts without the preview language version from 8.4.1 on; the solution uses 8.4.2.

## 6. Desktop head and fakes

The composition root, `CompositionRoot.CreateMainWindow`, creates the log, the fakes, the shell over them, and the window titled Paneport, 1,024 by 720 and at least 400 by 400, that hosts the main view. It runs the shell's `StartCommand` when the window opens. Before any view exists, it gives Avalonia's logger Paneport.UI's `AvaloniaLogForwarder`, which passes what Avalonia logs at warning level or above, such as a binding that fails at run time, to the head's log. Without a sink, Avalonia drops those lines. The iOS head can use the same forwarder.

**What the forwarder writes.** Avalonia logs a message template with values, and a value can hold personal data: an exception's message and stack trace, or a binding error's message, which a converter's exception fills, can name a local path. Local builds are not path-mapped, so a stack trace from our own code names the clone's folder. The forwarder therefore fills a hole only with text that cannot carry such data: a property's or type's name, a number, a Boolean, an enum value, and the property and binding path of a binding error, which come from our own XAML. An exception and any other object show as their type's name, and any other text keeps its hole. A failing binding then reads, for example, `An error occurred binding Opacity to CurrentPage.Header: {Message} (TextBlock)`, with the control's type last.

**Fake host.** `FakeRuntimeHost` reports the memory limit that C-0009 section 4 cites without Game Mode, and a footprint and available memory that add up to it, as the host's estimate does (C-0005 section 2). The Diagnostics page shows:

| Field | Value |
|---|---|
| Host | Fake host (desktop head sample values, not a device reading) |
| Host ABI version | 1.1 |
| Memory limit | 6,144 MB |
| Available memory | 5,632 MB |
| Current footprint | 512 MB |
| Game Mode level | Not reached |

The fake has no JIT: `GetJitStatus` and the three calls that change the JIT state throw a `NativeHostException` with the status `Unsupported`, so the flow's status stays null and the JIT setup page says that the state cannot be read, with its button disabled. The head's `DesktopUrlOpener` refuses every URL, and its flow has no bundle identifier. The fake reports the version of the host headers, 1.1 since M1.3 added `pp_device_get_model` ([native-host.md](native-host.md) section 2). The rest of the Diagnostics page shows stand-ins that say they are not a device: no entitlements, crash record or storage folders, and a memory timeline that samples the fake once a second.

**Sample titles.** `SampleLibrary` holds these titles, in the order the Library shows them. They cover every install state and launch path, one local title and one very long name.

| Title | Identity | Install state | Launch path |
|---|---|---|---|
| Brasswing Courier | `steam-4000000010` | Installed | Direct |
| Lanternfall Expedition | `steam-4000000020` | Downloading, 42% | Dock |
| Pocket Orrery | `local-pocket-orrery` | Installed | Direct |
| Quarry of the Nine Kites | `steam-4000000030` | Update pending | Dock |
| Saltmarsh Signal Tower | `steam-4000000040` | Not installed | Not classified yet |
| The Unabridged Annals of Captain Wobblethorpe and the Seventeen Clockwork Lighthouses of the Drifting Archipelago: Definitive Edition | `steam-4000000050` | Installed | Not classified yet |

The titles were invented for Paneport and carry no game artwork or other game material (C-0008 section 5). Their app IDs lie far above any ID that Steam has assigned, so none names a real app. Nothing in the shell suggests an affiliation with Microsoft, Valve or Apple (C-0001 section 7 item 4).

**Other fakes.** The Steam service is the signed-out stub. `InMemorySettingsStore` and `InMemoryTokenStore` keep their values in memory for one run; the desktop head never writes a Steam token to disk (C-0004 section 2, C-0007 section 3). `ConsoleLog` writes each line to the terminal that runs the head, as `HH:mm:ss Level Source: message` with the time in UTC.

## 7. Threading

- The view models are created and used on the UI thread, which is the main thread on iOS (C-0004 section 1). Their properties are bound there.
- The library service and the settings and token stores are asynchronous (section 3). A view model awaits them without `ConfigureAwait(false)`, so it resumes on the UI thread through Avalonia's synchronization context, whichever thread the service finished on. The desktop fakes finish at once; the test fakes can hold a load or a save open, as a store on disk would.
- Commands that await a service are asynchronous commands from the generators. No code of ours is `async void` (C-0010 section 2), and the event handlers with code are synchronous. The desktop head's `Opened` handler only calls `AppStart.TryStart`, which takes the first memory sample, starts the timeline's `DispatcherTimer` and then starts the shell's command ([ios-app-head.md](ios-app-head.md) section 3). The Diagnostics page's handlers of the timeline's and the host's events only update its rows, and the `PropertyChanged` handler of the developer views in `tests/device` only shows a tool's new result.
- A newer run of such a command cancels the older run through its token. The shell's page loads and the Settings page's saves treat that cancellation as a normal end. Let through, it would fail the older run, and the generated command rethrows a failed run on the UI thread, where nothing handles it.
- The heads start the shell once its view is shown, so that the first load runs on the UI thread with its synchronization context in place.
- `ILog` implementations accept calls from any thread.

## 8. Tests

| Project | What it covers |
|---|---|
| Paneport.Core.Tests | Identities and slugs (C-0008 section 1), including a trailing NUL character; install states; titles, including a local title on the Dock path; ABI decoding and compatibility (C-0005 section 1); the four budget values; the secret's text forms and a log line that holds one; settings and locales; the services record; the Steam stub; each view model, including navigating to every page and back, choosing the marked section, a newer navigation while a page loads, a setting that round-trips through the store, a choice while Settings loads and a save that a newer change supersedes, exact download percentages, and Diagnostics with the Game Mode level reached and not reached |
| Paneport.Core.Tests, JIT | `JitFlowTests`: a refused foreground note logged once, Enable tells the host right before it opens the exact URL, a refusal or an exception takes the enabler back, a host that refuses the call, no re-entry, a missing bundle identifier, the pool asked once for each attach (event, foreground, a later attach, no other state), a refused request, an unreadable state, the timeline and its bound of 64, and a log with no URL, bundle identifier or process identifier. `VerifiedIosBuildsTests`: a valid list, the repository's own `compat/ios-builds.json`, a missing and a malformed file counted as empty and logged by type, and 19 lists that each break one rule (an unknown or duplicate member, a comment, a trailing comma, a missing member, a null, another schema version, an empty text). `JitSetupViewModelTests`: the text, progress flag and button of each state, one sentence for each failure, the region progress, the foreign debugger, the opening that failed, the build warning, the detail rows, and following the flow, the host's events and the memory timeline only while shown. Also the host adapter's JIT calls, `HostExports` for a function with no result, and the source check of `InteropNativeHost` for the four JIT bindings. |
| Paneport.UI.Tests, JIT | `JitSetupPageTests`: the page opened from Settings and driven through each of the seven states and each of the nine failure reasons, asserting the text, the progress bar's visibility, the button, the unverified-build warning (shown and absent), the foreign-debugger message, a refused opening, an unreadable state, one walk through the whole request, a region that only the memory timeline's sample shows, going from Settings to the page and back, and the page at 390 by 844 with nothing wider than the screen. |
| Paneport.Core.Tests, console | `HostFeedTests`: the order of lines and events, the bound and the reports of gaps. `ConsoleViewModelTests`: every branch of a run, the output and the summary. `TestProgramsTests` and `AddressMapLinesTests`: the two pure files of `tests/device` that the project compiles in. |
| Paneport.UI.Tests, console | `ConsolePageTests`: the lines keep their order, the exit code shows, a JIT state that is not ready and the host's refusal lead to the JIT setup offer, `SessionExists` to the relaunch message, the summary shows the fake's highest footprint, an unavailable session says why, and the page at 390 by 844. |
| Paneport.UI.Tests | Headless tests of the same shell that the desktop head shows: the navigation entries, the room for the four names on a phone in portrait, every title with its state and launch path, the long name wrapping on a phone-sized window, opening a title and going back, choosing Library on a title's details, a changed locale that survives a visit to another page (the twin of L0 acceptance step 8), the locale choice waiting for the load, another section opened while Settings loads, the host's values on Diagnostics, and one view per page view model. View templates that never match null, each guard with a generic `FuncDataTemplate<T>` as its negative control: the Settings page without a selected locale builds no application-level template for null, where the generic one ends the layout, as in the device test flavor on the device; leaving Settings for each other section, or choosing it again, with and without the drop-down opened first, shows the next page, logs no warning and leaves no logical parent on the view that left, where the generic one leaves the page blank; the drop-down, with its items made 34 high so that today's 13 locales overflow, recycles them, scrolled in an 812 by 375 window and turned from 390 by 844 to 844 by 390 while open, without building a template for null, where the generic one ends the layout; choosing Developer again builds a new view for the new page; no template of the application or of a page matches null; Avalonia's generic `FuncTreeDataTemplate<T>`, which the source rules allow, never matches null; and no source in `src/` or `tests/device` has a generic `FuncDataTemplate<T>`, a template with the caller's match, such as the non-generic `FuncDataTemplate` or `FuncTreeDataTemplate`, outside `ViewTemplates.cs`, a type whose base list names `IDataTemplate` or an interface that extends it, or a using alias of one of these. The names of the interfaces and of the non-generic templates with the caller's match come by reflection from the Avalonia assemblies that Paneport.UI references, and a planted source breaks each rule. Also the log forwarder, which must write neither an exception's text nor a binding error's message, tested with values that name a local path built in memory. |

- **Fakes.** The tests use hand-written fakes (C-0011 section 1) in `tests/Shared/Fakes`, which both test projects compile in, so neither depends on the other (C-0004 section 2). Their titles are made up and their app IDs, from 4,100,000,010, are as far from real ones as the samples'.
- **Twin of the desktop head.** `ShellHarness` builds the shell the way the composition root does, over the test fakes, and drives it with the mouse.
- **Binding errors.** Avalonia reports a binding that fails at run time through its logger, in the Binding area. `AvaloniaWarnings` installs a sink in that logger for the length of a test. Every headless test ends by asserting that nothing was logged at warning level or above, except the log forwarder's own tests and the negative controls in `ViewTemplatesTests`, which expect an exception or a binding warning. Two planted errors, a path through a null value and a value that cannot be converted, were each logged in the Binding area and failed the test. Because the logger is global, the UI tests run one at a time.
- **No pixels.** The tests check structure and bound values, not rendering, so fonts that differ between the Windows and Ubuntu runners do not matter.

## 9. Trimming and AOT

- Paneport.Core and Paneport.UI set `IsAotCompatible`, so the trimming and AOT analyzers check them, including the code that the MVVM generators write. The build reports no warning.
- A trimmed, self-contained publish for `win-x64` that rooted Paneport.Core and Paneport.UI with `TrimmerRootAssembly`, with `TrimmerSingleWarn` set to false so that every warning shows, reported no warning from CommunityToolkit.Mvvm, Avalonia or our code. That ran in a scratch copy of the repository before M0.2 merged. Since then, the trimmed publish of M0.2's `tests/Paneport.TrimTest`, which roots all four libraries and fails on any warning, passes with this stage's code, and the `dotnet` job runs it on every pull request.
- Views are matched by type and XAML is compiled, so no view or XAML is looked up at run time.

## 10. Open questions

- **Slug pattern.** Settled by M6.4: the title schema implements the pattern of section 2 (`compat-db.md` section 2).
- **Expected ABI version.** Settled: the .NET side expects major version 1, which Paneport.Interop names as `HostAbi.Major` ([interop.md](interop.md) section 4). The iOS head checks it before `pp_init` and shows the compatibility on Diagnostics (ios-app-head.md section 3).
- **Token store shape.** Settled by M1.3: `ITokenStore` keeps a `SavedSignIn` with the account name next to the refresh token, and the developer menu writes its test item under a key of its own (ios-app-head.md section 5). M7.1 proposes the same layout.
- **The token in managed memory.** A .NET string cannot be wiped. C-0005 section 2 makes the host zero its own copy; whether the managed side keeps the token as bytes it can clear is for M2.3 to decide.
- **A failed save.** Settled by M1.3: the Settings page shows "The settings could not be saved." until a later save works, and the log keeps the exception's type (ios-app-head.md section 5).
- **Overlapping saves and loads.** Settled by M1.3: the settings file runs one operation at a time, a cancelled save stops before it replaces the file, and a load waits for a pending save (ios-app-head.md section 5).
- **Loads of pages that are gone.** Only a newer section cancels a load (section 5). Leaving the first Library page or a pushed page lets its load run to its end, which costs nothing with today's fakes. When M7.1 makes the Library's load a Steam request, it decides whether leaving a page cancels its load, for example through a token that the shell cancels when it drops the page.
- **The locale in a session.** Whether Wine needs another form of the tag, such as `de_DE.UTF-8`, is for the session flow of M6.5, which converts it.
- **Larger libraries.** The Library realizes every title. When the library comes from Steam (M7.1), it moves to a virtualizing panel, and download progress needs change notifications, which `TitleViewModel` does not raise yet.
- **The phone.** The layout works at phone width on the headless platform. The iOS head keeps the shell out of the safe area (ios-app-head.md section 2); L1 checks it on the device, and L2 the overlay of M2.1 (game-view-and-overlay.md). No page has a text box yet, so the on-screen keyboard is for the stage that adds the first one.

## 11. Sources

Public material consulted (C-0001 section 6):

- CommunityToolkit.Mvvm, `[ObservableProperty]`: <https://learn.microsoft.com/en-us/dotnet/communitytoolkit/mvvm/generators/observableproperty>
- CommunityToolkit.Mvvm, `[RelayCommand]`: <https://learn.microsoft.com/en-us/dotnet/communitytoolkit/mvvm/generators/relaycommand>
- CommunityToolkit.Mvvm, `AsyncRelayCommand`: <https://learn.microsoft.com/en-us/dotnet/communitytoolkit/mvvm/asyncrelaycommand>
- CommunityToolkit 8.4.1 release notes, C# 14 partial properties: <https://github.com/CommunityToolkit/dotnet/releases/tag/v8.4.1>
- CommunityToolkit.Mvvm 8.4.2 on NuGet: <https://www.nuget.org/packages/CommunityToolkit.Mvvm/8.4.2>
- C# `field` keyword: <https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/keywords/field>
- Avalonia 12 breaking changes, compiled bindings by default: <https://docs.avaloniaui.net/docs/avalonia12-breaking-changes>
- Avalonia compiled bindings: <https://docs.avaloniaui.net/docs/data-binding/compiled-bindings>
- Avalonia data templates: <https://docs.avaloniaui.net/docs/data-templates/introduction-to-data-templates>
- Avalonia view locator: <https://docs.avaloniaui.net/docs/data-templates/view-locator>
- Avalonia logging of errors and warnings: <https://docs.avaloniaui.net/docs/app-development/logging-errors-and-warnings>
- Avalonia headless testing with xUnit: <https://docs.avaloniaui.net/docs/testing/headless-xunit>
- Trimming options, including `TrimmerSingleWarn` and `TrimmerRootAssembly`: <https://learn.microsoft.com/en-us/dotnet/core/deploying/trimming/trimming-options>
- Globalization-invariant mode: <https://learn.microsoft.com/en-us/dotnet/core/runtime-config/globalization>
- BCP 47 language tags (RFC 5646): <https://www.rfc-editor.org/info/rfc5646>
- Research note `avalonia_ui_layer.md`, sections 1, 2.1, 2.4 and 3.4: [avalonia_ui_layer.md](../research/avalonia_ui_layer.md)
- Roadmap, the solution layout in the section on build and signing: [roadmap-2026-10.md](../research/roadmap-2026-10.md)
