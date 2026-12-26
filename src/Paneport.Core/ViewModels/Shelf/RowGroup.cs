// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.ViewModels.Shelf;

/// <summary>A group of rows of a page.</summary>
/// <param name="Key">Names the group within its page, also when its texts change.</param>
/// <param name="Header">What stands above it, or an empty text.</param>
/// <param name="Rows">Its rows in order. A group without rows shows only its texts.</param>
/// <param name="Footer">What stands below it, or an empty text.</param>
public sealed record RowGroup(string Key, string Header, IReadOnlyList<RowViewModel> Rows, string Footer = "")
{
    internal bool Shows(RowGroup other) => Key == other.Key && Header == other.Header && Footer == other.Footer
        && Rows.SequenceEqual(other.Rows);
}
