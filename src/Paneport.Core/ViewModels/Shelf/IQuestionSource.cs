// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.ViewModels.Shelf;

/// <summary>A page that asks before it goes on.</summary>
public interface IQuestionSource
{
    /// <summary>
    /// Gets what the page asks in an alert, or null. An alert on the screen cannot change, so a question stays
    /// the same object until it is answered or no longer fits.
    /// </summary>
    TitleQuestion? Question { get; }
}
