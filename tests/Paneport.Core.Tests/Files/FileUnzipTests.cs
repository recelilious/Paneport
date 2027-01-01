// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using Paneport.Core.Files;
using Xunit;
using static Paneport.Core.Tests.Files.FileWorkspace;

namespace Paneport.Core.Tests.Files;

// S8.5.9: unpacking a zip archive (docs/design/file-manager.md). The archives are made here; a fault
// that the writer cannot make is put into their headers by hand.
public sealed class FileUnzipTests
{
    private const FilePlaceKind Imported = FilePlaceKind.Imported;

    // Invented names in Chinese, written as characters.
    private static readonly string s_folder = new([(char)0x6E38, (char)0x620F]);
    private static readonly string s_file = new([(char)0x8BF4, (char)0x660E]);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static byte[] Zip(Encoding? names, params (string Name, string Content)[] entries)
    {
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true, names))
        {
            foreach (var (name, content) in entries)
            {
                var entry = archive.CreateEntry(name);
                if (content.Length > 0)
                {
                    using var writer = new StreamWriter(entry.Open());
                    writer.Write(content);
                }
            }
        }

        return stream.ToArray();
    }

    private static byte[] Zip(params (string Name, string Content)[] entries) => Zip(null, entries);

    // Writes a number into the header of the only entry, in the local header and in the directory.
    private static byte[] Patch(byte[] zip, int local, int directory, int value, int length)
    {
        var at = zip.AsSpan().IndexOf("PK\u0001\u0002"u8);
        foreach (var offset in new[] { local, at + directory })
        {
            var bytes = new byte[4];
            BinaryPrimitives.WriteInt32LittleEndian(bytes, value);
            bytes.AsSpan(0, length).CopyTo(zip.AsSpan(offset));
        }

        return zip;
    }

    private static async Task<(FilePlan Plan, FileResult Result)> UnzipAsync(
        FileWorkspace workspace,
        byte[] zip,
        string? language = null,
        string name = "pack.zip",
        FilePlaceKind kind = Imported,
        string folder = "",
        FileManager? manager = null)
    {
        var root = kind == Imported ? workspace.Imported : kind == FilePlaceKind.DriveC ? workspace.Drive : workspace.Game;
        var path = At(root, folder.Length == 0 ? name : folder + "/" + name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, zip);
        manager ??= workspace.Manager();
        var location = await LocationAsync(manager, kind, folder.Length == 0 ? name : folder + "/" + name);
        var plan = await manager.PlanUnzipAsync(location, language, Token);
        return (plan, await manager.RunAsync(plan, FileAnswer.None, null, Token));
    }

    [Fact]
    public async Task TheResultIsOneNewFolderNamedAfterTheArchive()
    {
        using var workspace = new FileWorkspace();
        Write(workspace.Imported, "pack/old");

        var (plan, result) = await UnzipAsync(workspace, Zip(("a.txt", "a"), ("sub/b.txt", "bb"), ("empty/", "")));

        Assert.Null(result.Refusal);
        Assert.Equal((2, 3L), (plan.Files, plan.Bytes));
        Assert.Equal("a", File.ReadAllText(At(workspace.Imported, "pack 2/a.txt")));
        Assert.Equal("bb", File.ReadAllText(At(workspace.Imported, "pack 2/sub/b.txt")));
        Assert.True(Directory.Exists(At(workspace.Imported, "pack 2/empty")));
        Assert.True(File.Exists(At(workspace.Imported, "pack/old")));
        Assert.Empty(workspace.StagingEntries());
    }

    [Fact]
    public async Task AnArchiveWithOneTopFolderGivesThatFolder()
    {
        using var workspace = new FileWorkspace();

        var (_, result) = await UnzipAsync(workspace, Zip(("Top/a.txt", "a"), ("Top\\b.txt", "b")));

        Assert.Null(result.Refusal);
        Assert.True(File.Exists(At(workspace.Imported, "Top/a.txt")));
        Assert.True(File.Exists(At(workspace.Imported, "Top/b.txt")));
        Assert.False(Directory.Exists(At(workspace.Imported, "pack")));
    }

    [Theory]
    [InlineData("zh-CN", 936, false)]
    [InlineData("zh-CN", 65001, false)]
    [InlineData("en-US", 65001, false)]
    [InlineData(null, 65001, true)]
    public async Task NamesAreUtf8WhenTheyAreThatAndElseOfTheCodePage(string? language, int codePage, bool marked)
    {
        using var workspace = new FileWorkspace();
        var name = s_folder + "/" + s_file + ".txt";
        var latin = Encoding.Latin1;
        var zip = marked ? Zip((name, "x"))
            : codePage == 936 ? Zip(CodePagesEncodingProvider.Instance.GetEncoding(936), (name, "x"))
            : Zip(latin, (latin.GetString(Encoding.UTF8.GetBytes(name)), "x"));

        var (_, result) = await UnzipAsync(workspace, zip, language);

        Assert.Null(result.Refusal);
        Assert.True(File.Exists(At(workspace.Imported, name)));
    }

    // The user's programs run in English until the user chooses another language, also on a Chinese phone.
    [Theory]
    [InlineData(null, "zh-Hans", 936, 0x6E38, 0x620F)]
    [InlineData("en-US", "zh-Hans-AU", 936, 0x6E38, 0x620F)]
    [InlineData("en-US", "zh-CN", 936, 0x6E38, 0x620F)]
    [InlineData("en-US", "zh-Hant-TW", 950, 0x904A, 0x6232)]
    [InlineData("en-US", "zh-HK", 950, 0x904A, 0x6232)]
    [InlineData("en-US", "yue-Hant-HK", 950, 0x904A, 0x6232)]
    [InlineData("en-US", "zh-Hans-HK", 936, 0x6E38, 0x620F)]
    [InlineData("en-US", "ja-JP", 932, 0x30BB, 0x30FC)]
    [InlineData("en-US", "ko-KR", 949, 0xC800, 0xC7A5)]
    [InlineData("en-US", "de-DE", 437, 0x00E4, 0x00F6)]
    [InlineData("en-US", null, 437, 0x00E4, 0x00F6)]
    [InlineData("ja-JP", "zh-Hans", 932, 0x30BB, 0x30FC)]
    [InlineData("zh-TW", "en-US", 950, 0x904A, 0x6232)]
    [InlineData(null, "zh-Hans-CN", 936, 0x6E38, 0x620F)]
    public async Task WhereTheProgramsLanguageTellsNoCodePageThePhonesDoes(string? programs, string? phone, int codePage, int first, int second)
    {
        using var workspace = new FileWorkspace { PhoneLanguage = phone };
        var name = new string([(char)first, (char)second]) + ".txt";
        var zip = Zip(CodePagesEncodingProvider.Instance.GetEncoding(codePage), ("Top/" + name, "x"));

        var (_, result) = await UnzipAsync(workspace, zip, programs);

        Assert.Null(result.Refusal);
        Assert.True(File.Exists(At(workspace.Imported, "Top/" + name)));
    }

    public static TheoryData<string, FileProblem> BadEntries() => new()
    {
        { "/a", FileProblem.ArchivePath },
        { "\\a", FileProblem.ArchivePath },
        { "C:/a", FileProblem.ArchivePath },
        { "C:a", FileProblem.ArchivePath },
        { "../a", FileProblem.ArchivePath },
        { "b/../../a", FileProblem.ArchivePath },
        { "b\\..\\a", FileProblem.ArchivePath },
        { "a?b", FileProblem.BadName },
        { "b/CON", FileProblem.BadName },
        { "b./a", FileProblem.BadName },
        { "a ", FileProblem.BadName },
    };

    [Theory]
    [MemberData(nameof(BadEntries))]
    public async Task AnEntryThatLeavesTheFolderOrHasABadNameRefusesTheWholeArchive(string name, FileProblem problem)
    {
        using var workspace = new FileWorkspace();

        var (plan, result) = await UnzipAsync(workspace, Zip(("fine.txt", "x"), (name, "x")));

        Assert.Equal(problem, plan.Refusal?.Problem);
        Assert.Equal(problem, result.Refusal?.Problem);
        Assert.Equal(["pack.zip"], Directory.EnumerateFileSystemEntries(workspace.Imported).Select(Path.GetFileName));
        Assert.Empty(workspace.StagingEntries());
        Assert.False(File.Exists(Path.Combine(workspace.Container, "Documents", "a")));
    }

    [Theory]
    [InlineData("a.txt", "A.TXT", FileProblem.SameNames)]
    [InlineData("Dir/a", "dir/b", FileProblem.SameNames)]
    [InlineData("a", "a", FileProblem.SameNames)]
    [InlineData("a", "a/b", FileProblem.FileAndFolder)]
    [InlineData("a/b", "a", FileProblem.FileAndFolder)]
    public async Task TwoEntriesThatWouldBeOneRefuseTheArchive(string first, string second, FileProblem problem)
    {
        using var workspace = new FileWorkspace();

        var (plan, _) = await UnzipAsync(workspace, Zip((first, "1"), (second, "2")));

        Assert.Equal(problem, plan.Refusal?.Problem);
    }

    [Fact]
    public async Task ALinkRefusesTheArchive()
    {
        using var workspace = new FileWorkspace();
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            var entry = archive.CreateEntry("link");
            entry.ExternalAttributes = unchecked((int)0xA1FF0000);
            using var writer = new StreamWriter(entry.Open());
            writer.Write("../../outside");
        }

        var (plan, _) = await UnzipAsync(workspace, stream.ToArray());

        Assert.Equal(FileProblem.ArchiveLink, plan.Refusal?.Problem);
    }

    // The offsets of the flags, the method and the size in the two headers.
    [Theory]
    [InlineData(6, 8, 1, 2, FileProblem.ArchivePassword)]
    [InlineData(8, 10, 99, 2, FileProblem.ArchiveMethod)]
    [InlineData(22, 24, 3, 4, FileProblem.ArchiveDamaged)]
    [InlineData(22, 24, 3000, 4, FileProblem.ArchiveDamaged)]
    public async Task AFaultInTheHeadersRefusesTheArchive(int local, int directory, int value, int length, FileProblem problem)
    {
        using var workspace = new FileWorkspace();
        var zip = Patch(Zip(("a.txt", new string('x', 1000))), local, directory, value, length);

        var (_, result) = await UnzipAsync(workspace, zip);

        Assert.Equal(problem, result.Refusal?.Problem);
        Assert.Equal(["pack.zip"], Directory.EnumerateFileSystemEntries(workspace.Imported).Select(Path.GetFileName));
        Assert.Empty(workspace.StagingEntries());
    }

    [Fact]
    public async Task AFileThatIsNoArchiveIsRefused()
    {
        using var workspace = new FileWorkspace();

        var (plan, _) = await UnzipAsync(workspace, Encoding.ASCII.GetBytes("not an archive"));

        Assert.Equal(FileProblem.NotArchive, plan.Refusal?.Problem);
    }

    [Fact]
    public async Task MoreEntriesThanTheMostRefuseTheArchive()
    {
        using var workspace = new FileWorkspace();
        var zip = Zip([.. Enumerable.Range(0, ZipContents.MaxEntries + 1).Select(number => ($"d/{number}/", string.Empty))]);

        var (plan, _) = await UnzipAsync(workspace, zip);

        Assert.Equal(FileProblem.ArchiveTooMany, plan.Refusal?.Problem);
    }

    [Fact]
    public async Task AnArchiveNeedsTheBytesThatItStatesAndTheMargin()
    {
        using var workspace = new FileWorkspace();
        workspace.FreeBytes = FileManager.SpaceMargin + 999;

        var (_, result) = await UnzipAsync(workspace, Zip(("a.txt", new string('x', 1000))));

        Assert.Equal(FileProblem.NoSpace, result.Refusal?.Problem);
        Assert.False(Directory.Exists(At(workspace.Imported, "pack")));
    }

    [Theory]
    [InlineData("ProgramData", "Steam/a", FileProblem.Reserved)]
    [InlineData("users/paneport/AppData", "Local/Steam/a", FileProblem.Reserved)]
    public async Task NothingIsUnpackedIntoValvesFolders(string folder, string entry, FileProblem problem)
    {
        using var workspace = new FileWorkspace();
        Directory.CreateDirectory(At(workspace.Drive, folder));
        var name = folder == "ProgramData" ? "pack.zip" : "Local.zip";
        var manager = workspace.Manager();

        // Unpacked beside itself, the archive would make ProgramData/Steam, or AppData/Local with Steam in it.
        var (plan, _) = await UnzipAsync(
            workspace, Zip((entry, "x")), name: name, kind: FilePlaceKind.DriveC, folder: folder, manager: manager);

        Assert.Equal(problem, plan.Refusal?.Problem);
        Assert.Equal([name], Directory.EnumerateFileSystemEntries(At(workspace.Drive, folder)).Select(Path.GetFileName));
    }

    [Fact]
    public async Task NothingIsUnpackedToWhereATitleWantsAProgramFile()
    {
        using var workspace = new FileWorkspace();
        workspace.AddSteamTitle();
        Directory.Delete(At(workspace.Game, "bin"), recursive: true);

        var (plan, _) = await UnzipAsync(
            workspace, Zip(("bin/x64/core.dll", "mine")), kind: FilePlaceKind.SteamTitle);

        Assert.Equal(FileProblem.SteamProgram, plan.Refusal?.Problem);
        Assert.False(Directory.Exists(At(workspace.Game, "bin")));
    }

    [Fact]
    public async Task NothingIsUnpackedWhileAGameRuns()
    {
        using var workspace = new FileWorkspace();
        workspace.GameRuns = true;

        var (plan, _) = await UnzipAsync(workspace, Zip(("a", "x")));

        Assert.Equal(FileProblem.GameRuns, plan.Refusal?.Problem);
    }
}
