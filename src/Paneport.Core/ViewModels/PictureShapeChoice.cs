// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Windows.Input;
using Paneport.Core.Controls;

namespace Paneport.Core.ViewModels;

/// <summary>A shape that the picture beside the controls can have.</summary>
/// <param name="Shape">The shape.</param>
/// <param name="Name">Its name.</param>
/// <param name="Command">Chooses it.</param>
public sealed record PictureShapeChoice(PictureShape Shape, string Name, ICommand Command);
