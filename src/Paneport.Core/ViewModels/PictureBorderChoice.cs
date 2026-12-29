// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Windows.Input;
using Paneport.Core.Controls;

namespace Paneport.Core.ViewModels;

/// <summary>A color that can stand around the smaller picture.</summary>
/// <param name="Border">The color.</param>
/// <param name="Name">Its name.</param>
/// <param name="Command">Chooses it.</param>
public sealed record PictureBorderChoice(PictureBorder Border, string Name, ICommand Command);
