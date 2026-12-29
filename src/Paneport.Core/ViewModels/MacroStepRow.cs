// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Windows.Input;
using Paneport.Core.Controls;

namespace Paneport.Core.ViewModels;

/// <summary>A step of a macro, as the list of them shows it.</summary>
/// <param name="Kind">What it does.</param>
/// <param name="Text">What it does, in words.</param>
/// <param name="IsChosen">Whether it is chosen.</param>
/// <param name="Choose">Chooses it, or takes the choice away.</param>
/// <param name="Remove">Takes it out of the macro.</param>
/// <param name="RemoveText">What a screen reader says of the button that takes it out.</param>
public sealed record MacroStepRow(
    MacroStepKind Kind, string Text, bool IsChosen, ICommand Choose, ICommand Remove, string RemoveText);
