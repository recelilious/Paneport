// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.ViewModels.Shelf;

/// <summary>What the shelf shows in the place of an empty list, as iOS's page for missing content does.</summary>
/// <param name="Title">The heading.</param>
/// <param name="Detail">The sentence under it, which may be empty.</param>
/// <param name="Buttons">The buttons, the main one first.</param>
public sealed record ShelfEmptyState(string Title, string Detail, IReadOnlyList<ShelfMenuItem> Buttons);
