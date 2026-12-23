// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Runtime.InteropServices.Marshalling;

namespace Paneport.Interop;

// The session and process groups of version 1.4 (paneport/session.h), called without pointers,
// each turning a failed status into HostException as the safe API does. HostSession is the
// public face of these calls; the pointers stay here.
internal static unsafe class SessionCalls
{
    // The call that receives the configuration: pp_session_start, or a test's stand-in, which reads
    // the configuration while the call runs.
    internal delegate int StartCall(NativeSessionConfig config);

    // pp_session_start with UTF-8 copies of the folders, which are freed once the call returns, and
    // an environment block, or none for an empty list. A null shader cache folder means no shader
    // cache. Main thread only.
    internal static void Start(
        uint architecture,
        string prefixFolder,
        string runtimeFolder,
        IReadOnlyList<KeyValuePair<string, string>>? environment = null,
        string? shaderCacheFolder = null) =>
        Start(
            static config => NativeMethods.SessionStart(&config),
            architecture,
            prefixFolder,
            runtimeFolder,
            environment,
            shaderCacheFolder);

    // The same with the call given, so that a test can see what crosses the interface.
    internal static void Start(
        StartCall call,
        uint architecture,
        string prefixFolder,
        string runtimeFolder,
        IReadOnlyList<KeyValuePair<string, string>>? environment,
        string? shaderCacheFolder)
    {
        StringBlock.RequireNoNul(prefixFolder, nameof(prefixFolder));
        StringBlock.RequireNoNul(runtimeFolder, nameof(runtimeFolder));
        if (shaderCacheFolder is not null)
        {
            StringBlock.RequireNoNul(shaderCacheFolder, nameof(shaderCacheFolder));
        }

        var block = StringBlock.Environment(environment ?? []);

        byte* prefix = null;
        byte* runtime = null;
        byte* shaderCache = null;
        try
        {
            prefix = Utf8StringMarshaller.ConvertToUnmanaged(prefixFolder);
            runtime = Utf8StringMarshaller.ConvertToUnmanaged(runtimeFolder);
            shaderCache = Utf8StringMarshaller.ConvertToUnmanaged(shaderCacheFolder);
            fixed (byte* variables = block)
            {
                var config = new NativeSessionConfig
                {
                    StructSize = (uint)sizeof(NativeSessionConfig),
                    Architecture = architecture,
                    PrefixFolder = (nint)prefix,
                    RuntimeFolder = (nint)runtime,
                    Environment = (nint)variables,
                    ShaderCacheFolder = (nint)shaderCache,
                };
                HostCalls.Check(call(config));
            }
        }
        finally
        {
            Utf8StringMarshaller.Free(prefix);
            Utf8StringMarshaller.Free(runtime);
            Utf8StringMarshaller.Free(shaderCache);
        }
    }

    // pp_session_stop. Main thread only.
    internal static void Stop() => HostCalls.Check(NativeMethods.SessionStop());

    // pp_process_launch with UTF-8 copies of the program and its folders, which are freed once the
    // call returns, and an arguments block, or none for an empty list. A null program folder means
    // that the program is a Windows path on a drive of the prefix, and a null working folder that it
    // starts in its own folder. When the host failed the launch after it had given the process a
    // handle, the exception carries the handle. Any thread.
    internal static ulong Launch(
        string? programFolder,
        string program,
        IReadOnlyList<string>? arguments,
        string? workingFolder,
        bool captureOutput)
    {
        if (programFolder is not null)
        {
            StringBlock.RequireNoNul(programFolder, nameof(programFolder));
        }

        if (workingFolder is not null)
        {
            StringBlock.RequireNoNul(workingFolder, nameof(workingFolder));
        }

        StringBlock.RequireNoNul(program, nameof(program));
        var block = StringBlock.Arguments(arguments ?? []);

        byte* folder = null;
        byte* text = null;
        byte* start = null;
        try
        {
            start = Utf8StringMarshaller.ConvertToUnmanaged(workingFolder);
            folder = Utf8StringMarshaller.ConvertToUnmanaged(programFolder);
            text = Utf8StringMarshaller.ConvertToUnmanaged(program);
            fixed (byte* list = block)
            {
                var config = new NativeProcessConfig
                {
                    StructSize = (uint)sizeof(NativeProcessConfig),
                    CaptureOutput = captureOutput ? (byte)1 : (byte)0,
                    ProgramFolder = (nint)folder,
                    Program = (nint)text,
                    Arguments = (nint)list,
                    WorkingFolder = (nint)start,
                };
                ulong process = 0;
                var status = NativeMethods.ProcessLaunch(&config, &process);
                if (status != 0)
                {
                    throw new HostException((HostStatus)status, HostCalls.Text(NativeMethods.LastError()), process);
                }

                return process;
            }
        }
        finally
        {
            Utf8StringMarshaller.Free(folder);
            Utf8StringMarshaller.Free(text);
            Utf8StringMarshaller.Free(start);
        }
    }

    // pp_process_get_state: the PP_PROCESS_ state and the exit code. Any thread.
    internal static (uint State, uint ExitCode) GetState(ulong process)
    {
        var state = new NativeProcessState { StructSize = (uint)sizeof(NativeProcessState) };
        HostCalls.Check(NativeMethods.ProcessGetState(process, &state));
        return (state.State, state.ExitCode);
    }

    // pp_process_terminate. Any thread.
    internal static void Terminate(ulong process, uint exitCode) =>
        HostCalls.Check(NativeMethods.ProcessTerminate(process, exitCode));
}
