// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Runtime.InteropServices.Marshalling;

namespace Paneport.Interop;

// The session and process groups of version 1.4 (paneport/session.h), called without pointers,
// each turning a failed status into HostException as the safe API does. HostSession is the
// public face of these calls; the pointers stay here.
internal static unsafe class SessionCalls
{
    // The calls that receive a configuration: pp_session_start and pp_process_launch, or a test's
    // stand-in, which reads the configuration while the call runs.
    internal delegate int StartCall(NativeSessionConfig config);

    internal delegate int LaunchCall(NativeProcessConfig config, out ulong process);

    // pp_session_start with UTF-8 copies of the folders, which are freed once the call returns, and
    // blocks of the environment and of the two lists of programs, or none for an empty list. A
    // folder that is null crosses as a null pointer. The three shares of the JIT pool stay 0, the
    // runtime's own choice. Main thread only.
    internal static void Start(HostSessionOptions options) =>
        Start(static config => NativeMethods.SessionStart(&config), options);

    // The same with the call given, so that a test can see what crosses the interface.
    internal static void Start(StartCall call, HostSessionOptions options)
    {
        StringBlock.RequireNoNul(options.PrefixFolder, nameof(options.PrefixFolder));
        StringBlock.RequireNoNul(options.RuntimeFolder, nameof(options.RuntimeFolder));
        RequireNoNulUnlessNull(options.ShaderCacheFolder, nameof(options.ShaderCacheFolder));
        RequireNoNulUnlessNull(options.InstallFolder, nameof(options.InstallFolder));
        var environment = StringBlock.Environment(options.Environment);
        var blocked = StringBlock.Programs(options.BlockedPrograms, nameof(options.BlockedPrograms));
        var helpers = StringBlock.Programs(options.HelperPrograms, nameof(options.HelperPrograms));

        byte* prefix = null;
        byte* runtime = null;
        byte* shaderCache = null;
        byte* install = null;
        try
        {
            prefix = Utf8StringMarshaller.ConvertToUnmanaged(options.PrefixFolder);
            runtime = Utf8StringMarshaller.ConvertToUnmanaged(options.RuntimeFolder);
            shaderCache = Utf8StringMarshaller.ConvertToUnmanaged(options.ShaderCacheFolder);
            install = Utf8StringMarshaller.ConvertToUnmanaged(options.InstallFolder);
            fixed (byte* variables = environment, blockedPrograms = blocked, helperPrograms = helpers)
            {
                var config = new NativeSessionConfig
                {
                    StructSize = (uint)sizeof(NativeSessionConfig),
                    Architecture = (uint)options.Architecture,
                    PrefixFolder = (nint)prefix,
                    RuntimeFolder = (nint)runtime,
                    Environment = (nint)variables,
                    ShaderCacheFolder = (nint)shaderCache,
                    InstallFolder = (nint)install,
                    BlockedPrograms = (nint)blockedPrograms,
                    HelperPrograms = (nint)helperPrograms,
                };
                HostCalls.Check(call(config));
            }
        }
        finally
        {
            Utf8StringMarshaller.Free(prefix);
            Utf8StringMarshaller.Free(runtime);
            Utf8StringMarshaller.Free(shaderCache);
            Utf8StringMarshaller.Free(install);
        }
    }

    // pp_session_begin_stop. Any thread.
    internal static void BeginStop() => HostCalls.Check(NativeMethods.SessionBeginStop());

    // pp_session_stop. Main thread only.
    internal static void Stop() => HostCalls.Check(NativeMethods.SessionStop());

    // pp_process_launch with UTF-8 copies of the program and its folders, which are freed once the
    // call returns, and an arguments block, or none for an empty list. A null program folder means
    // that the program is a Windows path on a drive of the prefix, and a null working folder that it
    // starts in its own folder. When the host failed the launch after it had given the process a
    // handle, the exception carries the handle. Any thread.
    internal static ulong Launch(HostProcessOptions options) => Launch(
        static (NativeProcessConfig config, out ulong process) =>
        {
            ulong handle = 0;
            var status = NativeMethods.ProcessLaunch(&config, &handle);
            process = handle;
            return status;
        },
        options);

    // The same with the call given, so that a test can see what crosses the interface.
    internal static ulong Launch(LaunchCall call, HostProcessOptions options)
    {
        RequireNoNulUnlessNull(options.ProgramFolder, nameof(options.ProgramFolder));
        RequireNoNulUnlessNull(options.WorkingFolder, nameof(options.WorkingFolder));
        StringBlock.RequireNoNul(options.Program, nameof(options.Program));
        var block = StringBlock.Arguments(options.Arguments);

        byte* folder = null;
        byte* text = null;
        byte* start = null;
        try
        {
            start = Utf8StringMarshaller.ConvertToUnmanaged(options.WorkingFolder);
            folder = Utf8StringMarshaller.ConvertToUnmanaged(options.ProgramFolder);
            text = Utf8StringMarshaller.ConvertToUnmanaged(options.Program);
            fixed (byte* list = block)
            {
                var config = new NativeProcessConfig
                {
                    StructSize = (uint)sizeof(NativeProcessConfig),
                    CaptureOutput = options.CaptureOutput ? (byte)1 : (byte)0,
                    ProgramFolder = (nint)folder,
                    Program = (nint)text,
                    Arguments = (nint)list,
                    WorkingFolder = (nint)start,
                    Kind = (uint)options.Kind,
                };
                var status = call(config, out var process);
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

    private static void RequireNoNulUnlessNull(string? value, string parameter)
    {
        if (value is not null)
        {
            StringBlock.RequireNoNul(value, parameter);
        }
    }
}
