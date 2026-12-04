// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using ObjCRuntime;
using Paneport.Core.Diagnostics;

namespace Paneport.IOS;

// The entry point of the managed exception record at the native boundary, and the key function that
// the recorder needs for it (managed-exception-record.md sections 3 and 4). Paneport.Core cannot see
// ObjCRuntime, so the head gives the recorder what it needs to tell the same Objective-C exception
// apart when it comes round again.
internal static class NativeBoundaryExceptions
{
    // The native handle of the NSException that an ObjCException carries. The round trip of an
    // Objective-C exception makes new ObjCException objects around the same NSException, so the
    // handle, not the object, tells them apart. Any other exception has no key. It never throws:
    // the recorder does not trust it not to, but an exception inside the record's own path is the
    // last thing that should happen.
    public static object? KeyOf(Exception exception)
    {
        try
        {
            if (exception is ObjCException { NSException: { } native })
            {
                IntPtr handle = native.Handle;
                return handle == IntPtr.Zero ? null : (nint)handle;
            }
        }
        catch (Exception)
        {
            // No key. The recorder then compares the objects themselves.
        }

        return null;
    }

    // Subscribes to the event that the runtime raises when a managed exception leaves managed code
    // into native code. The handler only records. It never touches ExceptionMode, so the build keeps
    // the default mode (C-0009 section 3) and the exception goes on into native code as before.
    public static void Install(ManagedExceptionRecorder recorder)
    {
        ArgumentNullException.ThrowIfNull(recorder);
        Runtime.MarshalManagedException += (_, args) =>
            recorder.Record(args.Exception, ManagedExceptionEntry.NativeBoundary);
    }
}
