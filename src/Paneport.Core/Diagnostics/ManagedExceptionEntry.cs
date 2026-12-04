// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Diagnostics;

/// <summary>The entry point that saw an unhandled managed exception (docs/design/managed-exception-record.md section 3).</summary>
public enum ManagedExceptionEntry
{
    /// <summary>The dispatcher's exception filter; the JSON value is <c>dispatcher</c>.</summary>
    Dispatcher,

    /// <summary>The native boundary of the iOS head; the JSON value is <c>native-boundary</c>.</summary>
    NativeBoundary,

    /// <summary>The unhandled-exception event of the app domain; the JSON value is <c>thread</c>.</summary>
    Thread,
}
