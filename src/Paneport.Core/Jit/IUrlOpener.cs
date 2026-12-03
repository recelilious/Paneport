// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Jit;

/// <summary>
/// Asks the system to open a URL in another app. The iOS head implements it with UIKit, the
/// desktop head with a fake that refuses.
/// </summary>
public interface IUrlOpener
{
    /// <summary>Asks the system to open a URL. Main thread only.</summary>
    /// <param name="url">The URL's text. It can hold the app's bundle identifier, so no implementation logs it.</param>
    /// <returns>A task whose result is false when the system refused to open the URL, for example because no app handles its scheme.</returns>
    Task<bool> OpenAsync(string url);
}
