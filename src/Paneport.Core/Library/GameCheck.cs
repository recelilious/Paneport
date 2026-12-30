// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Library;

/// <summary>
/// The check program, a title that the app brings itself: a Windows program that shows what arrives inside Windows
/// (docs/design/session-flow.md section 2.4). It starts by the same rules as an imported title.
/// </summary>
public static class GameCheck
{
    /// <summary>The app's folder that holds the program.</summary>
    public const string FolderName = "gamecheck";

    /// <summary>The program's file in that folder.</summary>
    public const string Program = "gamecheck.exe";

    /// <summary>Gets the title's identity.</summary>
    public static TitleId Id { get; } = TitleId.Local("paneport-check");
}
