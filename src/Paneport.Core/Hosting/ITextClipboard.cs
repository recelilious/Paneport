// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Hosting;

/// <summary>Takes a text for the user to paste elsewhere.</summary>
public interface ITextClipboard
{
    /// <summary>Puts a text in the clipboard.</summary>
    /// <param name="text">The text.</param>
    void Copy(string text);
}
