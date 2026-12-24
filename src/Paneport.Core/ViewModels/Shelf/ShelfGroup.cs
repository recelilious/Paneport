// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.ViewModels.Shelf;

/// <summary>A group of rows of the shelf.</summary>
/// <param name="Title">The group's title.</param>
/// <param name="Rows">Its rows, in order; never empty.</param>
public sealed record ShelfGroup(string Title, IReadOnlyList<ShelfRowViewModel> Rows);
