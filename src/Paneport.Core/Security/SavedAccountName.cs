// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Security;

/// <summary>
/// The account name of the saved sign-in, without its token, for taking the name out of a text. It is
/// personal data (C-0012 section 4): read it when the text is made, and keep it nowhere.
/// </summary>
public sealed class SavedAccountName
{
    private SavedAccountName(SavedAccountNameState state, string? name)
    {
        State = state;
        Name = name;
    }

    /// <summary>Gets the result for a store without a sign-in.</summary>
    public static SavedAccountName NothingSaved { get; } = new(SavedAccountNameState.NothingSaved, null);

    /// <summary>Gets the result for a sign-in whose name could not be read.</summary>
    public static SavedAccountName Unreadable { get; } = new(SavedAccountNameState.Unreadable, null);

    /// <summary>Gets what the read found.</summary>
    public SavedAccountNameState State { get; }

    /// <summary>Gets the name, or null when there is none to give.</summary>
    public string? Name { get; }

    /// <summary>Makes the result for a name.</summary>
    /// <param name="name">The name.</param>
    /// <returns>The result.</returns>
    public static SavedAccountName Of(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        return new SavedAccountName(SavedAccountNameState.Known, name);
    }

    /// <summary>Says what was found, never the name.</summary>
    /// <returns>The state's name.</returns>
    public override string ToString() => State.ToString();
}
