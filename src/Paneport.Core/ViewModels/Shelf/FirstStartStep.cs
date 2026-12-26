// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.ViewModels.Shelf;

/// <summary>Where a step of the first start stands.</summary>
public enum FirstStartStepState
{
    /// <summary>It is still to come.</summary>
    Open,

    /// <summary>The buttons of the page are for it.</summary>
    Current,

    /// <summary>It is done.</summary>
    Done,
}

/// <summary>One step of the first start.</summary>
/// <param name="Number">Its number, from 1.</param>
/// <param name="Name">What the step is.</param>
/// <param name="Detail">What it asks for.</param>
/// <param name="State">Where it stands.</param>
public sealed record FirstStartStep(int Number, string Name, string Detail, FirstStartStepState State);
