// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Runtime.InteropServices;
using System.Text;
using Xunit;

namespace Paneport.Interop.Tests;

// The public session API: the values that mirror paneport/session.h, the refusals that come
// before any call into the host, and the host's own failure of a launch without a session.
public sealed class SessionOptionsTests
{
    [Fact]
    public void TheEnumsAndEventKindsEqualTheHeadersValues()
    {
        Assert.Equal(1, (int)HostArchitecture.X8664);
        Assert.Equal(2, (int)HostArchitecture.I686);
        Assert.Equal(1, (int)HostProcessState.Starting);
        Assert.Equal(2, (int)HostProcessState.Running);
        Assert.Equal(3, (int)HostProcessState.Exited);
        Assert.Equal(0, (int)HostProgramKind.Title);
        Assert.Equal(1, (int)HostProgramKind.DockHost);
        Assert.Equal(2, (int)HostProgramKind.Helper);
        Assert.Equal(2U, HostSession.SessionEndedEvent);
        Assert.Equal(3U, HostSession.ProcessStartedEvent);
        Assert.Equal(4U, HostSession.ProcessExitedEvent);
    }

    [Fact]
    public void TheOptionsHaveTheirDefaults()
    {
        var session = new HostSessionOptions { PrefixFolder = "/p", RuntimeFolder = "/r" };
        var process = new HostProcessOptions { Program = "a.exe" };

        Assert.Equal(HostArchitecture.X8664, session.Architecture);
        Assert.Empty(session.Environment);
        Assert.Null(session.ShaderCacheFolder);
        Assert.Null(session.InstallFolder);
        Assert.Empty(session.BlockedPrograms);
        Assert.Empty(session.HelperPrograms);
        Assert.Null(process.ProgramFolder);
        Assert.Empty(process.Arguments);
        Assert.True(process.CaptureOutput);
        Assert.Equal(HostProgramKind.Title, process.Kind);
    }

    [Fact]
    public void ALaunchWithAnEmptyArgumentIsRefusedBeforeTheCall()
    {
        Assert.Throws<ArgumentException>(() => HostSession.Launch(
            new HostProcessOptions { Program = "C:\\a.exe", Arguments = [string.Empty] }));
    }

    [Fact]
    public void ALaunchWithANulInThePathsIsRefusedBeforeTheCall()
    {
        Assert.Throws<ArgumentException>(() => HostSession.Launch(
            new HostProcessOptions { Program = "C:\\a\0.exe" }));
        Assert.Throws<ArgumentException>(() => HostSession.Launch(
            new HostProcessOptions { ProgramFolder = "/f\0", Program = "a.exe" }));
        Assert.Throws<ArgumentException>(() => HostSession.Launch(
            new HostProcessOptions { ProgramFolder = "/f", Program = "a.exe", WorkingFolder = "b\0" }));
    }

    [Fact]
    public void AStartWithAMalformedEnvironmentIsRefusedBeforeTheCall()
    {
        var options = new HostSessionOptions
        {
            PrefixFolder = "/p",
            RuntimeFolder = "/r",
            Environment = [new KeyValuePair<string, string>("lower", "v")],
        };

        Assert.Throws<ArgumentException>(() => HostSession.Start(options));
    }

    [Fact]
    public void AStartWithANulInAFolderIsRefusedBeforeTheCall()
    {
        Assert.Throws<ArgumentException>(() => HostSession.Start(
            new HostSessionOptions { PrefixFolder = "/p\0", RuntimeFolder = "/r" }));
        Assert.Throws<ArgumentException>(() => HostSession.Start(
            new HostSessionOptions { PrefixFolder = "/p", RuntimeFolder = "/r", ShaderCacheFolder = "/c\0" }));
        Assert.Throws<ArgumentException>(() => HostSession.Start(
            new HostSessionOptions { PrefixFolder = "/p", RuntimeFolder = "/r", InstallFolder = "D:\\\0" }));
    }

    // An empty path would end the host's block early, and the programs after it would be allowed.
    [Theory]
    [InlineData("")]
    [InlineData("crash.exe\0")]
    public void AStartWithAMalformedProgramPathIsRefusedBeforeTheCall(string path)
    {
        var options = new HostSessionOptions { PrefixFolder = "/p", RuntimeFolder = "/r", InstallFolder = "D:\\" };

        var blocked = Assert.Throws<ArgumentException>(
            () => HostSession.Start(options with { BlockedPrograms = ["a.exe", path, "b.exe"] }));
        Assert.Equal(nameof(HostSessionOptions.BlockedPrograms), blocked.ParamName);

        var helper = Assert.Throws<ArgumentException>(
            () => HostSession.Start(options with { HelperPrograms = ["a.exe", path] }));
        Assert.Equal(nameof(HostSessionOptions.HelperPrograms), helper.ParamName);
    }

    [Fact]
    public void NullOptionsAreRefused()
    {
        Assert.Throws<ArgumentNullException>(() => HostSession.Start(null!));
        Assert.Throws<ArgumentNullException>(() => HostSession.Launch(null!));
    }

    [Fact]
    public void AFailedLaunchWithoutAProcessCarriesNoHandle()
    {
        var exception = Assert.Throws<HostException>(() => HostSession.Launch(
            new HostProcessOptions { Program = "C:\\tests\\none.exe", Arguments = ["-x"], CaptureOutput = false }));

        Assert.Equal(HostStatus.NoSession, exception.Status);
        Assert.Equal(0UL, exception.Process);
        Assert.False(string.IsNullOrEmpty(exception.Message));
    }

    // The launched program is never a helper, which the host says before it looks for a session.
    [Fact]
    public void ALaunchOfAHelperIsRefusedByTheHost()
    {
        var exception = Assert.Throws<HostException>(() => HostSession.Launch(
            new HostProcessOptions { Program = "C:\\a.exe", Kind = HostProgramKind.Helper }));

        Assert.Equal(HostStatus.InvalidArgument, exception.Status);
        Assert.Contains("kind", exception.Message, StringComparison.Ordinal);
    }

    // The host checks the folder and the argument block before it looks for a session, so these
    // answers show that the pointers crossed.
    [Fact]
    public void ALaunchPassesItsFoldersAndArgumentsToTheHost()
    {
        var folder = Directory.CreateTempSubdirectory("paneport-launch-");
        try
        {
            var exception = Assert.Throws<HostException>(() => HostSession.Launch(
                new HostProcessOptions { ProgramFolder = folder.FullName, Program = "a.exe", Arguments = ["one", "two"] }));
            Assert.Equal(HostStatus.NoSession, exception.Status);

            exception = Assert.Throws<HostException>(() => HostSession.Launch(
                new HostProcessOptions { ProgramFolder = Path.Combine(folder.FullName, "missing"), Program = "a.exe", Arguments = ["one", "two"] }));
            Assert.Equal(HostStatus.InvalidArgument, exception.Status);

            folder.CreateSubdirectory("data");
            foreach (var working in new[] { ".", "data" })
            {
                exception = Assert.Throws<HostException>(() => HostSession.Launch(
                    new HostProcessOptions { ProgramFolder = folder.FullName, Program = "a.exe", WorkingFolder = working }));
                Assert.Equal(HostStatus.NoSession, exception.Status);
            }

            exception = Assert.Throws<HostException>(() => HostSession.Launch(
                new HostProcessOptions { ProgramFolder = folder.FullName, Program = "a.exe", WorkingFolder = "missing" }));
            Assert.Equal(HostStatus.InvalidArgument, exception.Status);
            Assert.Contains("working_folder", exception.Message, StringComparison.Ordinal);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    // What pp_session_start receives, read by a stand-in while the call runs: the shader cache
    // folder as a NUL-terminated UTF-8 copy, here with two characters outside ASCII, next to the
    // other folders, and a null pointer when there is no folder.
    [Fact]
    public void TheShaderCacheFolderCrossesAsUtf8()
    {
        var folder = "/Caches/Paneport/shaders-" + (char)0x00E9 + (char)0x6F22;
        byte[]? bytes = null;
        string? prefix = null;
        uint size = 0;

        SessionCalls.Start(
            config =>
            {
                bytes = Bytes(config.ShaderCacheFolder);
                prefix = Marshal.PtrToStringUTF8(config.PrefixFolder);
                size = config.StructSize;
                return 0;
            },
            new HostSessionOptions { PrefixFolder = "/p", RuntimeFolder = "/r", ShaderCacheFolder = folder });

        Assert.Equal(Encoding.UTF8.GetBytes(folder), bytes);
        Assert.Equal("/p", prefix);
        Assert.Equal((uint)Marshal.SizeOf<NativeSessionConfig>(), size);

        var none = nint.MaxValue;
        SessionCalls.Start(
            config =>
            {
                none = config.ShaderCacheFolder;
                return 0;
            },
            new HostSessionOptions { PrefixFolder = "/p", RuntimeFolder = "/r" });

        Assert.Equal(0, none);
    }

    // The title's folder and its two lists, each list as strings that each end with a NUL, and an
    // empty one at the end; without them, null pointers.
    [Fact]
    public void TheTitlesProgramsCrossAsBlocks()
    {
        byte[]? install = null;
        string[] blocked = [];
        string[] helpers = [];
        var crossed = SessionCrossing(
            new HostSessionOptions
            {
                PrefixFolder = "/p",
                RuntimeFolder = "/r",
                InstallFolder = "D:\\",
                BlockedPrograms = ["crash.exe", "tools/report.exe"],
                HelperPrograms = ["redist\\setup.exe"],
            },
            config =>
            {
                install = Bytes(config.InstallFolder);
                blocked = Strings(config.BlockedPrograms);
                helpers = Strings(config.HelperPrograms);
            });

        Assert.Equal((uint)HostArchitecture.X8664, crossed.Architecture);
        Assert.Equal("D:\\"u8.ToArray(), install);
        Assert.Equal(["crash.exe", "tools/report.exe"], blocked);
        Assert.Equal(["redist\\setup.exe"], helpers);

        // The runtime's own shares of the JIT pool, and the reserved member, which must be 0.
        Assert.Equal((0U, 0U, 0U), (crossed.TitleShare, crossed.ProgramShare, crossed.HelperShare));
        Assert.Equal(0U, crossed.Reserved);

        var without = SessionCrossing(new HostSessionOptions { PrefixFolder = "/p", RuntimeFolder = "/r" }, _ => { });

        Assert.Equal(0, without.InstallFolder);
        Assert.Equal(0, without.BlockedPrograms);
        Assert.Equal(0, without.HelperPrograms);
    }

    [Theory]
    [InlineData(HostProgramKind.Title)]
    [InlineData(HostProgramKind.DockHost)]
    public void TheLaunchedProgramsKindCrosses(HostProgramKind kind)
    {
        NativeProcessConfig crossed = default;
        string? program = null;

        var process = SessionCalls.Launch(
            (NativeProcessConfig config, out ulong handle) =>
            {
                crossed = config;
                program = Marshal.PtrToStringUTF8(config.Program);
                handle = 9;
                return 0;
            },
            new HostProcessOptions { Program = "C:\\a.exe", CaptureOutput = false, Kind = kind });

        Assert.Equal(9UL, process);
        Assert.Equal("C:\\a.exe", program);
        Assert.Equal((uint)Marshal.SizeOf<NativeProcessConfig>(), crossed.StructSize);
        Assert.Equal((uint)kind, crossed.Kind);
        Assert.Equal(0U, crossed.Reserved);
        Assert.Equal(0, crossed.CaptureOutput);
        Assert.Equal(0, crossed.ProgramFolder);
        Assert.Equal(0, crossed.Arguments);
    }

    // What the struct holds, read while the call runs, and then its values.
    private static NativeSessionConfig SessionCrossing(HostSessionOptions options, Action<NativeSessionConfig> read)
    {
        NativeSessionConfig crossed = default;
        SessionCalls.Start(
            config =>
            {
                read(config);
                crossed = config;
                return 0;
            },
            options);

        return crossed;
    }

    // The strings of a block, up to the empty one that ends it.
    private static string[] Strings(nint block)
    {
        Assert.NotEqual(0, block);
        var strings = new List<string>();
        var offset = 0;
        while (Marshal.PtrToStringUTF8(block + offset) is { Length: > 0 } text)
        {
            strings.Add(text);
            offset += Encoding.UTF8.GetByteCount(text) + 1;
        }

        return [.. strings];
    }

    // The bytes before the NUL at a UTF-8 copy.
    private static byte[] Bytes(nint text)
    {
        Assert.NotEqual(0, text);
        var bytes = new List<byte>();
        for (var offset = 0; Marshal.ReadByte(text, offset) is var value && value != 0; offset++)
        {
            bytes.Add(value);
        }

        return [.. bytes];
    }
}
