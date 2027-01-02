// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Receiving;

/// <summary>
/// The one transfer from a computer, as the server sees it: it takes the list and the parts, and says how far it is.
/// Any thread may call it. One call works at a time, and a second one waits for the first.
/// </summary>
internal interface ITransfer
{
    /// <summary>Gets how far the transfer is. It reads no disk.</summary>
    TransferStatus Status { get; }

    /// <summary>Gives the status with the free space asked for again. It reads nothing else of the disk.</summary>
    /// <returns>The status, which <see cref="Status"/> also gives from then on.</returns>
    TransferStatus Look();

    /// <summary>Takes the list of everything that the computer wants to send, and checks it as a whole.</summary>
    /// <param name="json">The list in UTF-8 (docs/design/receiving.md section 4). It is not kept.</param>
    /// <param name="cancellationToken">Ends the work. What is on the disk then still fits a list that is there.</param>
    /// <returns>
    /// The status, or why the list is refused. A list that would throw away what has arrived is no refusal: the step is
    /// then <see cref="TransferStep.Asking"/>, and nothing has changed.
    /// </returns>
    Task<TransferReply> TakeListAsync(ReadOnlyMemory<byte> json, CancellationToken cancellationToken);

    /// <summary>Takes the next part of the data. After the last one, the transfer is brought to its end.</summary>
    /// <param name="list">The number of the list that the part belongs to (<see cref="TransferStatus.List"/>).</param>
    /// <param name="at">Where the part begins, in the line of all files of the list laid end to end.</param>
    /// <param name="length">How many bytes it has, more than none.</param>
    /// <param name="bytes">Its bytes as they arrive. A part that is refused is not read.</param>
    /// <param name="cancellationToken">Ends the part. What was written of it counts.</param>
    /// <returns>The status, or why the part is refused. Either way it has the position that comes next.</returns>
    /// <exception cref="OperationCanceledException">The part was ended, or its connection was.</exception>
    Task<TransferReply> TakePartAsync(
        int list, long at, long length, IPartBytes bytes, CancellationToken cancellationToken);
}

/// <summary>The bytes of one part, as they come in.</summary>
internal interface IPartBytes
{
    /// <summary>Waits for the next bytes.</summary>
    /// <param name="cancellationToken">Gives the wait up.</param>
    /// <returns>At least one byte. They may be read until the next call.</returns>
    /// <exception cref="OperationCanceledException">
    /// The wait was given up, the connection ended, or nothing came for too long. All three end the part alike.
    /// </exception>
    ValueTask<ReadOnlyMemory<byte>> ReadAsync(CancellationToken cancellationToken);
}

/// <summary>Where the transfer stands.</summary>
internal enum TransferStep
{
    /// <summary>No list is taken now. An unfinished transfer may lie on the disk: then there is a name.</summary>
    None,

    /// <summary>A list would throw away what has arrived, and the player has not answered yet.</summary>
    Asking,

    /// <summary>A list is taken, and its data is awaited.</summary>
    Receiving,

    /// <summary>Everything has arrived and lies in the Import folder.</summary>
    Done,
}

/// <summary>Why a list or a part is refused.</summary>
internal enum TransferRefusal
{
    /// <summary>The list cannot be read, or its numbers cannot be true.</summary>
    BadList,

    /// <summary>Windows does not allow the name.</summary>
    BadName,

    /// <summary>Two names are one for Windows or for the phone, or a name is a file and a folder.</summary>
    SameNames,

    /// <summary>The path is longer than iOS takes.</summary>
    PathTooLong,

    /// <summary>The folder holds no .exe file.</summary>
    NoProgram,

    /// <summary>There are more files than one transfer takes.</summary>
    TooManyFiles,

    /// <summary>Another folder is not complete yet. The status has its name.</summary>
    OtherFolder,

    /// <summary>The phone has too little room. The status says how much is missing.</summary>
    NoSpace,

    /// <summary>A Windows session starts or runs.</summary>
    ProgramRuns,

    /// <summary>The part belongs to no list that is taken now.</summary>
    NoList,

    /// <summary>The part does not begin where the next byte belongs. The status has the right position.</summary>
    Position,

    /// <summary>The files could not be written or moved.</summary>
    Failed,
}

/// <summary>How far the transfer is at one moment.</summary>
internal sealed record TransferStatus
{
    /// <summary>Gets a transfer of which there is nothing.</summary>
    public static TransferStatus Nothing { get; } = new();

    /// <summary>Gets where it stands.</summary>
    public TransferStep Step { get; init; }

    /// <summary>
    /// Gets the number of the list that is asked about or taken, from 1 in each run of the app; 0 without one.
    /// </summary>
    public int List { get; init; }

    /// <summary>Gets the name of the folder or the zip, or null when there is nothing.</summary>
    public string? Name { get; init; }

    /// <summary>Gets whether it is a zip.</summary>
    public bool IsZip { get; init; }

    /// <summary>Gets where the next part begins, while it receives.</summary>
    public long At { get; init; }

    /// <summary>Gets how far parts may go from there without a byte that is there already.</summary>
    public long Until { get; init; }

    /// <summary>Gets how many bytes of the list have arrived.</summary>
    public long Have { get; init; }

    /// <summary>Gets how many bytes the list has.</summary>
    public long Total { get; init; }

    /// <summary>Gets, while it asks, how many bytes that have arrived would be thrown away.</summary>
    public long Lost { get; init; }

    /// <summary>Gets how many bytes have to be freed before it can go on, or 0.</summary>
    public long Short { get; init; }

    /// <summary>
    /// Gets whether everything has arrived and the phone is bringing it into the Import folder,
    /// while the step is still <see cref="TransferStep.Receiving"/>.
    /// </summary>
    public bool IsEnding { get; init; }

    /// <summary>Gets the full path in the Import folder once it is done, or null.</summary>
    public string? ArrivedAt { get; init; }
}

/// <summary>The answer to a list or a part.</summary>
/// <param name="Status">How far the transfer is after it.</param>
/// <param name="Refusal">Why it was refused, or null.</param>
/// <param name="File">The name that is at fault, for the refusals that are about one, or null.</param>
internal sealed record TransferReply(TransferStatus Status, TransferRefusal? Refusal = null, string? File = null);
