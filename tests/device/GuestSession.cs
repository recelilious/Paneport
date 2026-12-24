// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Hosting;
using Paneport.Core.Prefixes;
using Paneport.Core.Sessions;
using Paneport.Interop;
using Paneport.IOS;

namespace Paneport.DeviceTest;

// The console's session over Paneport.Interop: the bundle's runtime folder wine/, the shared prefix
// and the bundled test programs, whose folder the session maps to a drive of its own. The output
// and the events reach the console through the app's IRuntimeHost, which follows the host already.
internal sealed class GuestSession : IGuestSession
{
    // The exit code of a program that the tester ends, which none of the test programs returns.
    private const uint TerminatedExitCode = 258;

    // The session and process groups are in interface 1.4 (paneport/session.h).
    private static readonly HostAbiVersion s_addedIn = new(1, 4);

    private readonly string _runtimeFolder;
    private readonly string _programFolder;
    private readonly string _prefixFolder;
    private readonly string _shaderCacheFolder;
    private readonly BlockCacheSwitch _blockCache;
    private readonly GameAudioSession _audio;

    public GuestSession(
        string bundleFolder,
        string prefixFolder,
        string shaderCacheFolder,
        BlockCacheSwitch blockCache,
        Task<PrefixInstallResult> prefixInstall,
        GameAudioSession audio)
    {
        _blockCache = blockCache;
        _audio = audio;
        _runtimeFolder = Path.Combine(bundleFolder, "wine");
        _programFolder = Path.Combine(bundleFolder, "test-programs");
        _prefixFolder = prefixFolder;
        _shaderCacheFolder = shaderCacheFolder;
        PrefixInstall = prefixInstall;

        var programs = TestPrograms.Read(_programFolder);
        Programs = programs.Programs;
        Sample = programs.Sample;
        Unavailable = Directory.Exists(Path.Combine(_runtimeFolder, "aarch64-windows"))
            ? programs.Problem
            : "This build has no Windows runtime, as in the iOS simulator, so no Windows program can run here.";
    }

    public string? Unavailable { get; }

    public IReadOnlyList<GuestProgram> Programs { get; }

    public GuestProgram? Sample { get; }

    public Task<PrefixInstallResult> PrefixInstall { get; }

    public void Start()
    {
        _audio.Start();
        try
        {
            Call(() =>
            {
                // The session starts before a program is chosen. Its architecture names the first
                // program only and changes nothing for the others, so 32-bit programs run in it too
                // (docs/design/wow64.md section 7).
                HostSession.Start(new HostSessionOptions
                {
                    PrefixFolder = _prefixFolder,
                    RuntimeFolder = _runtimeFolder,
                    Environment = _blockCache.SessionVariables,
                    ShaderCacheFolder = _shaderCacheFolder,
                });
                return true;
            });
        }
        catch (NativeHostException)
        {
            _audio.Stop();
            throw;
        }
    }

    // pp_process_launch returns once the program finished its start, up to 120 s later.
    public Task<ulong> LaunchAsync(GuestProgram program) => Task.Run(() => Call(() => HostSession.Launch(new HostProcessOptions
    {
        ProgramFolder = _programFolder,
        Program = program.File,
        Arguments = program.Arguments,
    })));

    public void Terminate(ulong process) => Call(() =>
    {
        HostSession.Terminate(process, TerminatedExitCode);
        return true;
    });

    // The audio session ends only once the Windows session, which uses it, has stopped.
    public void Stop()
    {
        Call(() =>
        {
            HostSession.Stop();
            return true;
        });
        _audio.Stop();
    }

    private static T Call<T>(Func<T> call) => HostExports.Call(s_addedIn, () =>
    {
        try
        {
            return call();
        }
        catch (HostException exception)
        {
            throw new NativeHostException(exception.Status.ToString(), exception.Message, exception);
        }
    });
}
