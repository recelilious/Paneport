// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Library;

/// <summary>Lets the user choose a game's folder outside the app, as the iOS document picker does.</summary>
public interface IFolderPicker
{
    /// <summary>Asks for a folder.</summary>
    /// <returns>The folder, or null when the user chose none.</returns>
    Task<IPickedFolder?> PickAsync();
}

/// <summary>A folder that the user chose. The app may read it until it is disposed.</summary>
public interface IPickedFolder : IDisposable
{
    /// <summary>Gets the folder's full path.</summary>
    string Path { get; }
}
