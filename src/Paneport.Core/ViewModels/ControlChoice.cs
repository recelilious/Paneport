// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Windows.Input;
using Paneport.Core.Controls;

namespace Paneport.Core.ViewModels;

/// <summary>One thing that a control can send, or a control that can be added, as a list of them shows it.</summary>
/// <param name="Action">What it sends.</param>
/// <param name="Face">The face that shows it.</param>
/// <param name="Word">The word on that face, or an empty text.</param>
/// <param name="Sign">The sign on it.</param>
/// <param name="Name">Its name, for a screen reader too.</param>
/// <param name="IsChosen">Whether the chosen control sends it now.</param>
/// <param name="Command">Chooses it.</param>
public sealed record ControlChoice(
    ControlAction Action,
    ControlFace Face,
    string Word,
    ControlSign Sign,
    string Name,
    bool IsChosen,
    ICommand Command);
