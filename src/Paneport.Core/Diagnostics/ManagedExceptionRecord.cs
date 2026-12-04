// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Diagnostics;

/// <summary>
/// The record of an unhandled managed exception, <c>managed-exception.json</c>
/// (docs/design/managed-exception-record.md section 6). It holds names only: no message, no
/// file name and no line number.
/// </summary>
/// <param name="Time">When the recorder wrote the record, in UTC; the file keeps milliseconds.</param>
/// <param name="Build">The build stamp's commit and version, <c>commit, version</c>.</param>
/// <param name="Entry">The entry point that saw the exception.</param>
/// <param name="OnMainThread">Whether the entry point ran on the main thread (JSON <c>thread</c>: <c>main</c> or <c>other</c>).</param>
/// <param name="Exceptions">The exception, then its inner exceptions through <c>InnerException</c>; 1 to 4.</param>
public sealed record ManagedExceptionRecord(
    DateTimeOffset Time,
    string Build,
    ManagedExceptionEntry Entry,
    bool OnMainThread,
    IReadOnlyList<ManagedExceptionInfo> Exceptions);
