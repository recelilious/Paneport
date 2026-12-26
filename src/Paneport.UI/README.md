<!--
SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
SPDX-License-Identifier: MIT
-->

# Paneport.UI

The Avalonia views, styles and in-game overlay controls that the desktop and iOS heads share (C-0004 section 2).

| File | What it is |
|---|---|
| `App.axaml`, `App.axaml.cs` | The application class with the Fluent theme, the shell's styles, the style that makes the root of an embedded view transparent, and the data templates that match each page view model to its view. Each head creates its own application lifetime and its own top-level view, because the desktop head shows a window and the iOS head shows a single main view. |
| `Views/MainView.axaml` | The shell's view: the navigation bar, the Back button and heading, and the page shown. Each head hosts it as its main view. |
| `Views/LibraryPage.axaml`, `Views/TitleDetailsPage.axaml` | The Library page, which lists the titles, and the Title details page. |
| `Views/ImportPage.axaml`, `Views/GameOverlayView.axaml` | The page that imports a game, and the overlay over a running game with the on-screen gamepad, the menu button, the menu and the performance HUD, kept out of the safe area that the head sets ([session-flow.md](../../docs/design/session-flow.md) sections 2, 5 and 6). The on-screen gamepad draws the layout that the title's entry names in `touchLayout`, which the view model reads from the session's configuration ([input.md](../../docs/design/input.md) section 10). |
| `Views/SteamTitleDetailsPage.axaml`, `Views/DownloadsPage.axaml`, `Views/SignInPage.axaml` | The pages of the Steam library (M7.1): a Steam title with the actions of its state, the downloads, and the sign-in with its approval, code and QR code. The Library and Settings pages offer them only when the head gives the Steam library. [app-shell.md](../../docs/design/app-shell.md) section 5 describes them. |
| `Views/SettingsPage.axaml`, `Views/DiagnosticsPage.axaml` | The Settings page, with the choice of how touches on the game act as the mouse, the button of the Input check page and its JIT block, and the Diagnostics page, whose "Crash record" section shows the managed exception record and the host's record, each with its summary, rows and frames, over one Dismiss button. |
| `Views/LicensesPage.axaml`, `Views/LicenseTextPage.axaml` | The open-source licenses screen, which lists the components of the notices in order, and the page of one component's full text in paragraphs (S9.0.1). The About section at the end of Settings opens it (S9.0.2). |
| `DispatcherExceptionFilter.cs` | Records an exception that leaves a dispatcher operation or input of the UI thread, through the dispatcher's `UnhandledExceptionFilter`, with the entry `dispatcher` ([managed-exception-record.md](../../docs/design/managed-exception-record.md) section 3). It never sets `RequestCatch`, so the exception escapes and ends the app, as it would without it. The iOS head installs it after Avalonia starts, and the UI tests install it over a fake file system. |
| `Views/JitSetupPage.axaml` | The JIT setup page: the steps, the Enable JIT button, the state with a progress bar, the failure reason, the foreign-debugger message, the unverified-build warning and the figures of the evidence record. Settings opens it. |
| `Views/SteamGatePage.axaml` | The Steam gate page of L2 steps 16 to 28, which only the developer entries of the heads open (M2.3). |
| `Views/ConsolePage.axaml` | The console of L4, which runs a Windows test program and shows its output and a summary. `App.axaml` has no template for it, and only the device test flavor registers one (S4.0.2). |
| `Controls/QrCodeView.cs` | Draws a text as a QR code with Net.Codecrete.QrCodeGenerator, black on white inside the quiet zone, and never shows the text (plan decision D13). |
| `Controls/CopyTextButton.cs` | The "Copy summary" button of the gate pages: copies the text that it is given at the tap to the clipboard and says whether it did (S2.0.2). |
| `Controls/ShowInView.cs` | An attached property that scrolls a control into view each time it becomes visible, as the questions of the Steam pages do, which open below the buttons that asked them. |
| `Views/ScreenView.cs` | The one content of the iOS head's Avalonia view: the opaque shell with the safe area as padding, or an overlay over the game view, with no background of its own ([game-view-and-overlay.md](../../docs/design/game-view-and-overlay.md) section 2). |
| `Views/InputCheckPage.axaml`, `Input/PadDiagram.cs` | The Input check page ([input.md](../../docs/design/input.md) section 11), which Settings opens: a drawing of each connected controller, made of the on-screen gamepad's own controls, lines for the keyboard and the mouse, and a touch area. While it reads, no key reaches the app. |
| `Input/TouchPassThrough.cs` | The decision whether the overlay keeps a touch or the game view under it gets it (the same document, section 6). |
| `Input/OnScreenGamepad.cs`, `Input/PadElementView.cs`, `Input/PadPalette.cs` | The on-screen gamepad ([input.md](../../docs/design/input.md) section 8). `OnScreenGamepad` places one light control for each element of the layout from its own size and the safe area, turns pointer events into a gamepad state through `PadTouches`, captures each finger, lets go when it hides, is suspended or leaves the tree, and reports a changed state once. Each element draws itself with no image files and is drawn again only when it changed. Its hit area is the control's bounds, so a point outside every hit area is not hit and falls through to the game. `PadPalette` holds the colors and widths: `Plain`, the default, and `Colored`, with the four face letters in color. |
| `ViewTemplates.cs` | Makes the data templates of views built in code, such as the device test flavor's developer pages. Each matches an instance of its view model type and never null, which Avalonia's generic `FuncDataTemplate<T>` would match ([app-shell.md](../../docs/design/app-shell.md) section 5). |
| `AvaloniaLogForwarder.cs` | Passes what Avalonia logs at warning level or above, such as a binding that fails at run time, to the app's log, without the exception text or error message that could name a local path. A head installs it as Avalonia's log sink. |

- **Depends on:** Paneport.Core only, and the Avalonia, Avalonia.Themes.Fluent and Net.Codecrete.QrCodeGenerator packages.
- **Build:** a library with `IsAotCompatible` and an XML documentation file (C-0010 sections 2 and 5). XAML and its bindings are compiled at build time, and nothing is loaded or looked up by name at run time.
- **Tests:** [Paneport.UI.Tests](../../tests/Paneport.UI.Tests/README.md) runs the shell on Avalonia's headless platform.
- **Design:** [app-shell.md](../../docs/design/app-shell.md), and [game-view-and-overlay.md](../../docs/design/game-view-and-overlay.md) for the transparent root, `ScreenView` and `Input/`. [solution-and-build.md](../../docs/design/solution-and-build.md) records its role in the solution.
