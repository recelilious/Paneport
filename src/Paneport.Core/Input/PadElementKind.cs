// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Input;

/// <summary>The kinds of controls on the on-screen gamepad.</summary>
public enum PadElementKind
{
    /// <summary>A button that stays pressed for as long as its finger is down.</summary>
    Button,

    /// <summary>One of the four face buttons, between which a finger may slide.</summary>
    FaceButton,

    /// <summary>A trigger, which is fully down or up.</summary>
    Trigger,

    /// <summary>A stick.</summary>
    Stick,

    /// <summary>The d-pad, with eight directions.</summary>
    DPad,
}
