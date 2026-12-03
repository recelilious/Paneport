// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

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
    // two answers show that both pointers crossed.
    [Fact]
    public void ALaunchPassesItsFolderAndArgumentsToTheHost()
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
        }
        finally
        {
            folder.Delete();
        }
    }
}
