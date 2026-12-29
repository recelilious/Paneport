// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Windows.Input;
using Paneport.Core.Controls;

namespace Paneport.Core.ViewModels;

/// <summary>A control that can be added.</summary>
/// <param name="Face">Its face.</param>
/// <param name="Control">The control as it would be added, to draw it. Its place says nothing.</param>
/// <param name="Name">Its name.</param>
/// <param name="Command">Adds it.</param>
public sealed record ControlAddition(ControlFace Face, PresetControl Control, string Name, ICommand Command);
