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
        Assert.Null(process.ProgramFolder);
        Assert.Empty(process.Arguments);
        Assert.True(process.CaptureOutput);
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
            1,
            "/p",
            "/r",
            null,
            folder);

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
            1,
            "/p",
            "/r",
            null,
            null);

        Assert.Equal(0, none);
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
