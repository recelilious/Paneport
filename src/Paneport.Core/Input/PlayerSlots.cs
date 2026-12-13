// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Input;

/// <summary>
/// Gives each connected controller the lowest free player slot and keeps it until the controller
/// disconnects (docs/design/input.md section 7). Used from one thread.
/// </summary>
public sealed class PlayerSlots
{
    /// <summary>The number of player slots, as many as XInput has.</summary>
    public const int Count = 4;

    private readonly object?[] _keys = new object?[Count];

    /// <summary>Gets how many slots are taken.</summary>
    public int Connected { get; private set; }

    /// <summary>Gives a controller a slot.</summary>
    /// <param name="key">An object that stands for the controller.</param>
    /// <returns>Its slot, which is the same one when it already has one; -1 when all four are taken.</returns>
    public int Connect(object key)
    {
        ArgumentNullException.ThrowIfNull(key);
        var existing = SlotOf(key);
        if (existing >= 0)
        {
            return existing;
        }

        for (var slot = 0; slot < Count; slot++)
        {
            if (_keys[slot] is null)
            {
                _keys[slot] = key;
                Connected++;
                return slot;
            }
        }

        return -1;
    }

    /// <summary>Frees a controller's slot.</summary>
    /// <param name="key">The controller.</param>
    /// <returns>The slot that was freed, or -1 when the controller had none.</returns>
    public int Disconnect(object key)
    {
        ArgumentNullException.ThrowIfNull(key);
        var slot = SlotOf(key);
        if (slot >= 0)
        {
            _keys[slot] = null;
            Connected--;
        }

        return slot;
    }

    /// <summary>Finds a controller's slot.</summary>
    /// <param name="key">The controller.</param>
    /// <returns>Its slot, or -1.</returns>
    public int SlotOf(object key)
    {
        ArgumentNullException.ThrowIfNull(key);
        for (var slot = 0; slot < Count; slot++)
        {
            if (ReferenceEquals(_keys[slot], key))
            {
                return slot;
            }
        }

        return -1;
    }

    /// <summary>Finds the controller of a slot.</summary>
    /// <param name="slot">The slot, 0 to 3.</param>
    /// <returns>The controller, or null when the slot is free.</returns>
    public object? KeyOf(int slot) => (uint)slot < Count ? _keys[slot] : null;
}
