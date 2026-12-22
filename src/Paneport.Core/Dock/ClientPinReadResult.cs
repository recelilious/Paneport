// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Dock;

/// <summary>What reading the pin table gave: the table, or the reason that the whole table is refused.</summary>
public sealed class ClientPinReadResult
{
    private ClientPinReadResult(ClientPinTable? table, string? problem)
    {
        Table = table;
        Problem = problem;
    }

    /// <summary>Gets the table, or null when the read was refused.</summary>
    public ClientPinTable? Table { get; }

    /// <summary>Gets the plain reason that the table was refused, or null when it was read.</summary>
    public string? Problem { get; }

    /// <summary>Gets a value that says whether the table was read.</summary>
    public bool IsLoaded => Table is not null;

    /// <summary>Gets the table for use, which is <see cref="ClientPinTable.Empty"/> when the read was refused.</summary>
    public ClientPinTable TableOrEmpty => Table ?? ClientPinTable.Empty;

    internal static ClientPinReadResult Loaded(ClientPinTable table) => new(table, null);

    internal static ClientPinReadResult Refused(string problem) => new(null, problem);
}
