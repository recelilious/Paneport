// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Input;

/// <summary>The view that UIKit gave a touch to.</summary>
public enum TouchOwner
{
    /// <summary>The Metal game view.</summary>
    GameView,

    /// <summary>The transparent Avalonia view over it.</summary>
    Overlay,
}
