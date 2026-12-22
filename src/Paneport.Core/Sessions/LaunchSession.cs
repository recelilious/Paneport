// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Sessions;

/// <summary>
/// Who has the one Windows session that a process can run (C-0004 section 1). Everything that starts a
/// session shares one object: it takes the session before it prepares anything, and gives it back when it
/// ends without having started one. A session that started stays taken until the app closes.
/// </summary>
/// <remarks>Everything runs on the UI thread.</remarks>
public sealed class LaunchSession
{
    /// <summary>Occurs when <see cref="Holder"/> or <see cref="IsUsed"/> changed.</summary>
    public event EventHandler? Changed;

    /// <summary>Gets who prepares, runs or ran the session, or null while nobody does.</summary>
    public SessionUser? Holder { get; private set; }

    /// <summary>Gets whether this launch of the app has used its session.</summary>
    public bool IsUsed { get; private set; }

    /// <summary>Tells whether somebody else has the session.</summary>
    /// <param name="user">Who asks.</param>
    /// <returns>True when another user prepares, runs or ran it.</returns>
    public bool IsTakenFor(SessionUser user) => Holder is { } holder && holder != user;

    /// <summary>Takes the session, before anything is downloaded or prepared for it.</summary>
    /// <param name="user">Who takes it.</param>
    /// <returns>False when somebody else has it.</returns>
    public bool TryHold(SessionUser user)
    {
        if (IsTakenFor(user))
        {
            return false;
        }

        Set(user, IsUsed);
        return true;
    }

    /// <summary>Gives the session back. Nothing happens when it was used, or when somebody else has it.</summary>
    /// <param name="user">Who gives it back.</param>
    public void Release(SessionUser user)
    {
        if (!IsUsed && Holder == user)
        {
            Set(null, used: false);
        }
    }

    /// <summary>Notes that the session started, or that the host has none left to start.</summary>
    /// <param name="user">Who started it.</param>
    public void MarkUsed(SessionUser user) => Set(IsUsed ? Holder : user, used: true);

    private void Set(SessionUser? holder, bool used)
    {
        if (Holder == holder && IsUsed == used)
        {
            return;
        }

        Holder = holder;
        IsUsed = used;
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
