// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Classification;
using Paneport.Core.Compat;
using Paneport.Core.Tests.Compat;
using Xunit;

namespace Paneport.Core.Tests.Classification;

// S8.6.6: the graphics API that a program names and Paneport cannot show yet, over folders of
// synthetic files (tools/Shared/SyntheticImage.cs).
public sealed class GraphicsFinderTests : IDisposable
{
    private const string Main = "game.exe";

    private readonly TemporaryFolder _folder = new();

    public void Dispose() => _folder.Dispose();

    [Theory]
    [InlineData("d3d9.dll", GraphicsApi.Direct3D9)]
    [InlineData("D3D9.DLL", GraphicsApi.Direct3D9)]
    [InlineData("d3dx9_43.dll", GraphicsApi.Direct3D9)]
    [InlineData("d3d8.dll", GraphicsApi.Direct3D8)]
    [InlineData("d3d12.dll", GraphicsApi.Direct3D12)]
    [InlineData("vulkan-1.dll", GraphicsApi.Vulkan)]
    [InlineData("d3d11.dll", null)]
    [InlineData("d3d10.dll", null)]
    [InlineData("d3d10_1.dll", null)]
    [InlineData("d3dx11_43.dll", null)]
    [InlineData("opengl32.dll", null)]
    [InlineData("ddraw.dll", null)]
    [InlineData("d3dcompiler_47.dll", null)]
    [InlineData("KERNEL32.dll", null)]
    public void TheImportOfTheProgramTells(string library, GraphicsApi? expected)
    {
        Write(Main, "KERNEL32.dll", library);

        Assert.Equal(expected, Find());
    }

    [Fact]
    public void ADelayLoadImportTellsToo()
    {
        var image = new SyntheticImage();
        image.Imports.Add("KERNEL32.dll");
        image.DelayImports.Add("d3d9.dll");
        Write(Main, image);

        Assert.Equal(GraphicsApi.Direct3D9, Find());
    }

    [Fact]
    public void AProgramThatNamesASupportedOneTooIsNotReported()
    {
        Write(Main, "d3d9.dll", "engine.dll");
        Write("engine.dll", "d3d11.dll");

        Assert.Null(Find());
    }

    [Fact]
    public void TheNewestOfSeveralIsNamed()
    {
        Write(Main, "d3d8.dll", "d3d9.dll");

        Assert.Equal(GraphicsApi.Direct3D9, Find());
    }

    [Fact]
    public void TheLibrariesBesideTheProgramAreFollowedInAnyLetterCase()
    {
        Write("bin/" + Main, "Engine.dll");
        Write("bin/ENGINE.DLL", "render");
        Write("bin/render.dll", "engine.dll", "D3D9.dll");

        Assert.Equal(GraphicsApi.Direct3D9, Find("bin/" + Main));
    }

    [Fact]
    public void ALibraryOfAnotherFolderDoesNotCount()
    {
        Write("bin/" + Main, "KERNEL32.dll", "engine.dll");
        Write("engine.dll", "d3d9.dll");
        Write("bin/plugins/engine.dll", "d3d9.dll");

        Assert.Null(Find("bin/" + Main));
    }

    [Fact]
    public void AFileThatIsNamedLikeAnApiSpeaksForItself()
    {
        // As those that hand the calls of Direct3D 9 on to Direct3D 11.
        Write(Main, "d3d9.dll");
        Write("d3d9.dll", "d3d11.dll");
        Assert.Null(Find());

        Write("d3d9.dll", "KERNEL32.dll");
        Assert.Null(Find());

        Write("d3d9.dll", "vulkan-1.dll");
        Assert.Equal(GraphicsApi.Vulkan, Find());
    }

    [Fact]
    public void WhatCannotBeReadNamesNothing()
    {
        Assert.Null(Find());

        File.WriteAllText(_folder.FileOf(Main), "no program");
        Assert.Null(Find());

        Assert.Null(GraphicsFinder.FindUnsupported(
            _folder.FileOf("missing"), Main, TestContext.Current.CancellationToken));

        Write(Main, "engine.dll", "d3d9.dll");
        File.WriteAllText(_folder.FileOf("engine.dll"), "no library");
        Assert.Equal(GraphicsApi.Direct3D9, Find());
    }

    [Fact]
    public void AFileInUseNamesNothing()
    {
        Write(Main, "d3d9.dll");
        using var held = new FileStream(_folder.FileOf(Main), FileMode.Open, FileAccess.ReadWrite, FileShare.None);

        Assert.Null(Find());
    }

    [Fact]
    public void NoMoreFilesThanTheLimitAreRead()
    {
        // A chain of libraries; the last one of it lies past the limit.
        Write(Main, "l1.dll");
        for (var index = 1; index < GraphicsFinder.MaxFiles; index++)
        {
            Write($"l{index}.dll", $"l{index + 1}.dll");
        }

        Write($"l{GraphicsFinder.MaxFiles}.dll", "d3d9.dll");
        Assert.Null(Find());

        Write($"l{GraphicsFinder.MaxFiles - 1}.dll", "d3d9.dll");
        Assert.Equal(GraphicsApi.Direct3D9, Find());
    }

    [Fact]
    public void NothingIsChanged()
    {
        Write(Main, "engine.dll");
        Write("engine.dll", "d3d9.dll");
        var before = File.ReadAllBytes(_folder.FileOf(Main));

        Find();

        Assert.Equal(before, File.ReadAllBytes(_folder.FileOf(Main)));
        Assert.Equal(2, Directory.GetFiles(_folder.Path).Length);
    }

    private GraphicsApi? Find(string program = Main) =>
        GraphicsFinder.FindUnsupported(_folder.Path, program, TestContext.Current.CancellationToken);

    private void Write(string relative, params string[] imports)
    {
        var image = new SyntheticImage();
        foreach (var library in imports)
        {
            image.Imports.Add(library);
        }

        Write(relative, image);
    }

    private void Write(string relative, SyntheticImage image)
    {
        var path = _folder.FileOf(relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, image.Build());
    }
}
