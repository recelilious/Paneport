// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Logging;

namespace Paneport.Core.ViewModels.Shelf;

/// <summary>The page of a tab that is not built yet. Only the test flavor shows such a tab.</summary>
public sealed class ComingSoonViewModel : PageViewModel
{
    private readonly Func<string> _header;

    /// <summary>Creates the page.</summary>
    /// <param name="header">Gives the page's heading in the present language.</param>
    /// <param name="log">The log.</param>
    public ComingSoonViewModel(Func<string> header, ILog log)
        : base(log)
    {
        ArgumentNullException.ThrowIfNull(header);
        _header = header;
    }

    /// <inheritdoc/>
    public override string Header => _header();

    /// <summary>Gets what the page says.</summary>
    public string Text { get; } = ShelfTexts.ComesLater;
}
