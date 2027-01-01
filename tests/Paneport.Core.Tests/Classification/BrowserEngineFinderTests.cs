// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Classification;
using Paneport.Core.Tests.Compat;
using Xunit;

namespace Paneport.Core.Tests.Classification;

// S8.6.6: the browser engine that a program stands beside. Every file is empty, so only its name can tell.
public sealed class BrowserEngineFinderTests : IDisposable
{
    private readonly TemporaryFolder _folder = new();

    public void Dispose() => _folder.Dispose();

    [Theory]
    [InlineData("NW.js", "nw.dll")]
    [InlineData("NW.js", "NW.DLL", "nw_elf.dll")]
    [InlineData("Electron", "chrome_100_percent.pak", "resources/app.asar")]
    [InlineData("Electron", "chrome_100_percent.pak", "resources/app/package.json")]
    [InlineData("Electron", "Chrome_100_Percent.pak", "Resources/App.asar")]
    [InlineData(null)]
    [InlineData(null, "nw.exe", "nw.dll.txt")]
    [InlineData(null, "libcef.dll", "chrome_100_percent.pak", "resources/icon.png")]
    [InlineData(null, "chrome_100_percent.pak")]
    [InlineData(null, "resources/app.asar", "resources/app/package.json")]
    [InlineData(null, "chrome_100_percent.pak", "app.asar")]
    public void TheNamesBesideTheProgramTell(string? expected, params string[] files)
    {
        Write(["game.exe", .. files]);

        Assert.Equal(expected, Find("game.exe"));
    }

    [Fact]
    public void OnlyTheFolderOfTheProgramCounts()
    {
        Write("launcher.exe", "game/game.exe", "game/nw.dll");

        Assert.Equal("NW.js", Find("game/game.exe"));
        Assert.Null(Find("launcher.exe"));
    }

    [Fact]
    public void AFolderThatIsNotThereHasNone() => Assert.Null(Find("away/game.exe"));

    private string? Find(string program) => BrowserEngineFinder.Find(_folder.Path, program);

    private void Write(params string[] files)
    {
        foreach (var file in files)
        {
            var path = Path.Combine(_folder.Path, file);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, []);
        }
    }
}
