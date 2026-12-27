// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CommunityToolkit.Mvvm.Input;

namespace Paneport.Core.ViewModels.Shelf;

/// <summary>A page whose requests the library can refuse, with what the alert about it says.</summary>
public interface IRefusalSource
{
    /// <summary>Gets why the latest request was refused, or an empty text.</summary>
    string Refusal { get; }

    /// <summary>Gets the alert's heading, which belongs to the latest <see cref="Refusal"/>.</summary>
    string RefusalTitle { get; }

    /// <summary>Gets the alert's button, which runs <see cref="DismissRefusalCommand"/>.</summary>
    /// <remarks>
    /// The alert passes the command the sentence that it showed, so that a page can keep a newer one.
    /// </remarks>
    string RefusalButton { get; }

    /// <summary>Gets the command that forgets the refusal.</summary>
    IRelayCommand DismissRefusalCommand { get; }
}
