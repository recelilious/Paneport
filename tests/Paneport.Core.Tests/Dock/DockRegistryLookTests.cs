// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Text;
using Paneport.Core.Dock;
using Paneport.Core.Tests.Compat;
using Paneport.Core.Tests.Downloads;
using Xunit;

namespace Paneport.Core.Tests.Dock;

// Whether a prefix's registry file holds the value of the running client (docs/design/dock-interfaces.md
// section 12). The files are made up in the form that Wine writes.
public sealed class DockRegistryLookTests : IDisposable
{
    private const string Head = "WINE REGISTRY Version 2\n;; All keys relative to REGISTRY\\\\Machine\n\n";
    private const string Key = "[Software\\\\Wow6432Node\\\\Valve\\\\Steam] 1734900000\n#time=1db5555\n";

    private readonly TemporaryFolder _folder = new();

    public void Dispose() => _folder.Dispose();

    [Theory]
    [InlineData(true, Head + Key + "\"SteamPID\"=dword:00000020\n")]
    [InlineData(true, Head + "[Software\\\\Other] 1\n\"A\"=\"b\"\n\n" + Key + "\"InstallPath\"=\"C:\\\\x\"\n\"steampid\"=hex:00\n\n[Zz] 1\n")]
    [InlineData(true, Head + "[SOFTWARE\\\\WOW6432NODE\\\\VALVE\\\\STEAM]\n\"SteamPID\"=dword:0\n")]
    [InlineData(false, Head)]
    [InlineData(false, Head + Key + "\"InstallPath\"=\"SteamPID\"\n")]
    [InlineData(false, Head + Key + "\n[Software\\\\Wow6432Node\\\\Valve\\\\Steam\\\\Apps] 1\n\"SteamPID\"=dword:20\n")]
    [InlineData(false, Head + "[Software\\\\Valve\\\\Steam] 1\n\"SteamPID\"=dword:20\n")]
    [InlineData(null, "")]
    [InlineData(null, "WINE REGISTRY Version 3\n" + Key + "\"SteamPID\"=dword:20\n")]
    public void TheValueIsFoundInItsOwnKeyAlone(bool? holds, string text)
    {
        File.WriteAllText(_folder.FileOf("system.reg"), text, new UTF8Encoding(false));

        Assert.Equal(holds, DockRegistryLook.HoldsSteamPid(_folder.Path));
    }

    [Fact]
    public void WithoutTheFileNothingIsKnown()
    {
        Assert.Null(DockRegistryLook.HoldsSteamPid(_folder.Path));
        Directory.CreateDirectory(_folder.FileOf("system.reg"));
        Assert.Null(DockRegistryLook.HoldsSteamPid(_folder.Path));
    }

    [Fact]
    public void APrefixBehindALinkIsNotRead()
    {
        var real = _folder.FileOf("real");
        Directory.CreateDirectory(real);
        File.WriteAllText(Path.Combine(real, "system.reg"), Head);
        Assert.True(LinkSupport.TryCreateFolderLink(_folder.FileOf("prefix"), real));

        Assert.False(DockRegistryLook.HoldsSteamPid(real));
        Assert.Null(DockRegistryLook.HoldsSteamPid(_folder.FileOf("prefix")));
    }
}
