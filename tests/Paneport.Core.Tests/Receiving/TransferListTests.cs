// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Text;
using System.Text.Json;
using Paneport.Core.Receiving;
using Xunit;

namespace Paneport.Core.Tests.Receiving;

// The rules by which a list is refused as a whole (docs/design/receiving.md section 4), each with the name that
// is told to be at fault.
public sealed class TransferListTests
{
    private const string NewFolder = "/phone/receiving/new";

    [Theory]
    [InlineData("")]
    [InlineData("{")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("""{"name":"O","files":[{"path":"a.exe","size":1,"time":1}]}""")]
    [InlineData("""{"kind":"dir","name":"O","files":[{"path":"a.exe","size":1,"time":1}]}""")]
    [InlineData("""{"kind":"folder","files":[{"path":"a.exe","size":1,"time":1}]}""")]
    [InlineData("""{"kind":"folder","name":null,"files":[{"path":"a.exe","size":1,"time":1}]}""")]
    [InlineData("""{"kind":"folder","name":"O"}""")]
    [InlineData("""{"kind":"folder","name":"O","files":null}""")]
    [InlineData("""{"kind":"folder","name":"O","files":[null]}""")]
    [InlineData("""{"kind":"folder","name":"O","files":[{"size":1,"time":1}]}""")]
    [InlineData("""{"kind":"folder","name":"O","files":[{"path":null,"size":1,"time":1}]}""")]
    [InlineData("""{"kind":"folder","name":"O","files":[{"path":"a.exe","time":1}]}""")]
    [InlineData("""{"kind":"folder","name":"O","files":[{"path":"a.exe","size":1}]}""")]
    [InlineData("""{"kind":"folder","name":"O","files":[{"path":"a.exe","size":"1","time":1}]}""")]
    [InlineData("""{"kind":"folder","name":"O","files":[{"path":"a.exe","size":1.5,"time":1}]}""")]
    [InlineData("""{"kind":"folder","name":"O","files":[{"path":"a.exe","size":-1,"time":1}]}""")]
    [InlineData("""{"kind":"folder","name":"\ud800","files":[{"path":"a.exe","size":1,"time":1}]}""")]
    [InlineData("""{"kind":"folder","name":"O","files":[{"path":"a\udc00.exe","size":1,"time":1}]}""")]
    public void WhatCannotBeReadOrBeTrueIsABadList(string json) =>
        Assert.Equal((TransferRefusal.BadList, (string?)null), Refused(Encoding.UTF8.GetBytes(json)));

    [Fact]
    public void BytesThatAreNoUtf8AreABadList()
    {
        var json = Encoding.UTF8.GetBytes(
            """{"kind":"folder","name":"O?","files":[{"path":"a.exe","size":1,"time":1}]}""");
        json[Array.IndexOf(json, (byte)'?')] = 0xFF;

        Assert.Equal((TransferRefusal.BadList, (string?)null), Refused(json));
    }

    [Fact]
    public void SizesWhoseSumPasses64BitsAreABadList() =>
        Assert.Equal(
            TransferRefusal.BadList,
            Refused(Folder(new TransferFile("a.exe", long.MaxValue, 1), new TransferFile("b", 1, 1))).Refusal);

    [Fact]
    public void TheLargestSumThatFitsIsAList() =>
        Assert.NotNull(Read(Folder(new TransferFile("a.exe", long.MaxValue - 1, 1), new TransferFile("b", 1, 1))));

    [Fact]
    public void NoFileAtAllHasNoProgramAndTooManyAreTooMany()
    {
        Assert.Equal((TransferRefusal.NoProgram, (string?)null), Refused(Folder()));

        var most = Enumerable.Range(0, TransferList.MaxFiles).Select(i => new TransferFile($"{i}.exe", 0, 1));
        Assert.NotNull(Read(Folder([.. most])));
        var more = Enumerable.Range(0, TransferList.MaxFiles + 1).Select(i => new TransferFile($"{i}.exe", 0, 1));
        Assert.Equal((TransferRefusal.TooManyFiles, (string?)null), Refused(Folder([.. more])));
    }

    [Theory]
    [InlineData("")]
    [InlineData(".")]
    [InlineData("..")]
    [InlineData("a/b")]
    [InlineData(@"a\b")]
    [InlineData("CON")]
    [InlineData("com1.game")]
    [InlineData("Orchard.")]
    [InlineData("Orchard ")]
    [InlineData("Or:chard")]
    [InlineData("Or\tchard")]
    public void ATopFolderThatWindowsDoesNotAllowIsABadName(string name) =>
        Assert.Equal(
            (TransferRefusal.BadName, name),
            Refused(Json("folder", name, new TransferFile("a.exe", 1, 1))));

    [Fact]
    public void ATopFolderOfMoreThan240BytesIsABadName()
    {
        var fits = new string('果', 80);
        Assert.NotNull(Read(Json("folder", fits, new TransferFile("a.exe", 1, 1))));
        Assert.Equal(
            (TransferRefusal.BadName, fits + "a"),
            Refused(Json("folder", fits + "a", new TransferFile("a.exe", 1, 1))));
    }

    [Theory]
    [InlineData("")]
    [InlineData(@"data\a.bin")]
    [InlineData("..")]
    [InlineData("data/../../a.bin")]
    [InlineData("/a.bin")]
    [InlineData("data//a.bin")]
    [InlineData("data/")]
    [InlineData("C:/a.bin")]
    [InlineData("data/NUL.txt")]
    [InlineData("data/a.")]
    [InlineData("data /a")]
    [InlineData("data/a\u0001")]
    [InlineData("data/a?.txt")]
    public void APathThatWindowsDoesNotAllowIsABadName(string path) =>
        Assert.Equal(
            (TransferRefusal.BadName, path),
            Refused(Folder(new TransferFile("game.exe", 1, 1), new TransferFile(path, 1, 1))));

    // The last name is told, as the page sent it.
    [Theory]
    [InlineData("data/a.bin", "data/a.bin")]
    [InlineData("data/a.bin", "data/A.BIN")]
    [InlineData("data/a.bin", "Data/b.bin")]
    [InlineData("data/caf\u00e9", "data/cafe\u0301")]
    [InlineData("caf\u00e9/a", "cafe\u0301/b")]
    [InlineData("data", "data/a.bin")]
    [InlineData("data/a.bin", "data")]
    [InlineData("data/a.bin", "DATA")]
    public void TwoNamesThatAreOneForWindowsOrForThePhoneAreTheSameNames(string first, string second) =>
        Assert.Equal(
            (TransferRefusal.SameNames, second),
            Refused(Folder(
                new TransferFile("game.exe", 1, 1), new TransferFile(first, 1, 1), new TransferFile(second, 1, 1))));

    // The phone's own path to new/, the top folder and the path make 950 bytes at most.
    [Theory]
    [InlineData("folder", 7)]
    [InlineData("zip", 0)]
    public void APathOfMoreThan950BytesOnThePhoneIsTooLong(string kind, int top)
    {
        var isZip = kind == "zip";
        var name = isZip ? new string('z', 200) + ".zip" : "Orchard";
        var path = isZip ? name : new string('a', 200) + ".exe";
        var json = Json(kind, name, new TransferFile(path, 1, 1));

        // What is left of the 950 bytes for the folder new/ itself.
        var room = TransferList.MaxPathBytes - path.Length - 1 - (isZip ? 0 : top + 1);
        Assert.NotNull(TransferList.Read(json, new string('p', room), out _, out _));
        Assert.Null(TransferList.Read(json, new string('p', room + 1), out var refusal, out var file));
        Assert.Equal((TransferRefusal.PathTooLong, path), (refusal, file));
    }

    [Fact]
    public void APathThatIsLongerThanAnyIsTooLongAndNotBad()
    {
        var path = string.Join('/', Enumerable.Repeat("abcdefghi", 110)) + ".exe";

        Assert.Equal((TransferRefusal.PathTooLong, path), Refused(Folder(new TransferFile(path, 1, 1))));
    }

    [Theory]
    [InlineData("readme.txt")]
    [InlineData("game.exe.txt")]
    [InlineData("game.exe/data")]
    public void AFolderWithoutAProgramHasNone(string path) =>
        Assert.Equal((TransferRefusal.NoProgram, (string?)null), Refused(Folder(new TransferFile(path, 1, 1))));

    [Fact]
    public void ChineseNamesAndAProgramBelowTheTopFolderAreGood()
    {
        var list = Read(Json(
            "folder",
            "果园",
            new TransferFile("说明.txt", 5, -1),
            new TransferFile("程序/果园.EXE", 0, 1_767_225_600_000)));

        Assert.NotNull(list);
        Assert.Equal((false, "果园", 2), (list.IsZip, list.Name, list.Files.Count));
        Assert.Equal("果园/程序/果园.EXE", list.PathInNew(list.Files[1]));
    }

    [Fact]
    public void AZipIsOneFileUnderItsOwnName()
    {
        var list = Read(Json("zip", "Orchard.ZIP", new TransferFile("Orchard.ZIP", 7, 1)));

        Assert.NotNull(list);
        Assert.True(list.IsZip);
        Assert.Equal("Orchard.ZIP", list.PathInNew(list.Files[0]));
    }

    [Theory]
    [InlineData("Orchard.zip", "other.zip", null)]
    [InlineData("Orchard.7z", "Orchard.7z", null)]
    [InlineData("Orchard.zip", "Orchard.zip", "more.bin")]
    public void AZipThatIsNotThatIsABadList(string name, string path, string? second)
    {
        var files = new List<TransferFile> { new(path, 1, 1) };
        if (second is not null)
        {
            files.Add(new TransferFile(second, 1, 1));
        }

        Assert.Equal(TransferRefusal.BadList, Refused(Json("zip", name, [.. files])).Refusal);
    }

    [Fact]
    public void ThePhonesOwnFileSaysTheSameWhenItIsReadAgain()
    {
        var list = Read(Folder(new TransferFile("果园/game.exe", 3, -5), new TransferFile("empty", 0, 9)))!;

        var own = TransferList.ReadOwn(list.ToBytes());

        Assert.NotNull(own);
        Assert.True(own.IsSame(list));
        var written = Encoding.UTF8.GetString(list.ToBytes());
        Assert.StartsWith("{\"format\":1,\"kind\":\"folder\",", written, StringComparison.Ordinal);
    }

    // The order is the order of the line of bytes, so another one is another list.
    [Fact]
    public void AnotherTimeSizeOrOrderIsNotTheSameList()
    {
        var a = new TransferFile("a.exe", 1, 1);
        var b = new TransferFile("b", 1, 1);
        var list = Read(Folder(a, b))!;

        Assert.False(list.IsSame(Read(Folder(b, a))!));
        Assert.False(list.IsSame(Read(Folder(a with { Time = 2 }, b))!));
        Assert.False(list.IsSame(Read(Folder(a with { Size = 2 }, b))!));
        Assert.True(list.IsSame(Read(Folder(a, b))!));
    }

    [Theory]
    [InlineData("""{"kind":"folder","name":"O","files":[{"path":"a.exe","size":1,"time":1}]}""")]
    [InlineData("""{"format":2,"kind":"folder","name":"O","files":[{"path":"a.exe","size":1,"time":1}]}""")]
    [InlineData("""{"format":1,"kind":"folder","name":"..","files":[{"path":"a.exe","size":1,"time":1}]}""")]
    [InlineData("""{"format":1,"kind":"folder","name":"O","files":[{"path":"../a.exe","size":1,"time":1}]}""")]
    [InlineData("""{"format":1,"kind":"folder","name":"O","files":[{"path":"a.exe","size":-1,"time":1}]}""")]
    [InlineData("""{"format":1,"kind":"zip","name":"O.zip","files":[{"path":"a.exe","size":1,"time":1}]}""")]
    [InlineData("""{"format":1,"kind":"folder","name":"O","files":[]}""")]
    public void AnOwnFileThatCouldReachElsewhereOrIsNotWholeIsNotRead(string json) =>
        Assert.Null(TransferList.ReadOwn(Encoding.UTF8.GetBytes(json)));

    [Fact]
    public void EmptyFoldersFollowTheRulesOfTheFiles()
    {
        var list = Read(WithFolders("saves", "data/slots", "data/Other", "果园/空"))!;

        Assert.Equal(["saves", "data/slots", "data/Other", "果园/空"], list.Folders);
        Assert.Equal("Orchard/data/slots", list.PathInNew(list.Folders[1]));
    }

    [Theory]
    [InlineData("")]
    [InlineData("../saves")]
    [InlineData("/saves")]
    [InlineData("saves/")]
    [InlineData(@"saves\one")]
    [InlineData("CON")]
    [InlineData("saves.")]
    public void AnEmptyFolderWithABadNameIsRefused(string folder) =>
        Assert.Equal((TransferRefusal.BadName, folder), Refused(WithFolders(folder)));

    [Fact]
    public void AnEmptyFolderOfMoreThan950BytesOnThePhoneIsTooLong()
    {
        var folder = new string('a', 200);
        var json = WithFolders(folder);

        // What is left of the 950 bytes for the folder new/ itself.
        var room = TransferList.MaxPathBytes - folder.Length - "/Orchard/".Length;
        Assert.NotNull(TransferList.Read(json, new string('p', room), out _, out _));
        Assert.Null(TransferList.Read(json, new string('p', room + 1), out var refusal, out var file));
        Assert.Equal((TransferRefusal.PathTooLong, folder), (refusal, file));
    }

    // "data/one.bin" is a file of the list beside "a.exe".
    [Theory]
    [InlineData("saves", "saves")]
    [InlineData("saves", "Saves")]
    [InlineData("data/one.bin", null)]
    [InlineData("data/ONE.bin", null)]
    [InlineData("data/one.bin/below", null)]
    [InlineData("Data/saves", null)]
    [InlineData("DATA", null)]
    [InlineData("é", "é")]
    public void AnEmptyFolderThatIsAnotherNameOfSomethingIsRefused(string first, string? second)
    {
        var (refusal, file) = Refused(WithFolders(second is null ? [first] : [first, second]));

        Assert.Equal((TransferRefusal.SameNames, second ?? first), (refusal, file));
    }

    [Fact]
    public void AZipHasNoFolders()
    {
        var zip = new
        {
            kind = "zip",
            name = "Orchard.zip",
            files = new[] { new { path = "Orchard.zip", size = 1, time = 1 } },
            folders = new[] { "saves" },
        };

        Assert.Equal(TransferRefusal.BadList, Refused(JsonSerializer.SerializeToUtf8Bytes(zip)).Refusal);
    }

    [Fact]
    public void EmptyFoldersCountWithTheFilesAndAreNoProgram()
    {
        var folders = Enumerable.Range(0, TransferList.MaxFiles - 1).Select(i => $"e{i}").ToArray();
        var program = new TransferFile("a.exe", 1, 1);

        Assert.NotNull(Read(Json("folder", "Orchard", [program], folders)));
        Assert.Equal(
            TransferRefusal.TooManyFiles, Refused(Json("folder", "Orchard", [program], [.. folders, "f"])).Refusal);
        Assert.Equal(TransferRefusal.NoProgram, Refused(Json("folder", "Orchard", [], ["saves"])).Refusal);
    }

    [Theory]
    [InlineData("""{"kind":"folder","name":"O","files":[{"path":"a.exe","size":1,"time":1}],"folders":null}""")]
    [InlineData("""{"kind":"folder","name":"O","files":[{"path":"a.exe","size":1,"time":1}],"folders":[null]}""")]
    [InlineData("""{"kind":"folder","name":"O","files":[{"path":"a.exe","size":1,"time":1}],"folders":[1]}""")]
    [InlineData("""{"kind":"folder","name":"O","files":[{"path":"a.exe","size":1,"time":1}],"choice":1}""")]
    [InlineData("""{"kind":"folder","name":"O","files":[{"path":"a.exe","size":1,"time":1}],"choice":""}""")]
    [InlineData("""{"kind":"folder","name":"O","files":[{"path":"a.exe","size":1,"time":1}],"choice":"0123"}""")]
    [InlineData(
        """{"kind":"folder","name":"O","files":[{"path":"a.exe","size":1,"time":1}],"choice":"0123456789abcdeg"}""")]
    public void FoldersAndAChoiceThatCannotBeReadAreABadList(string json) =>
        Assert.Equal((TransferRefusal.BadList, (string?)null), Refused(Encoding.UTF8.GetBytes(json)));

    // A list of format 1 that was written before there were folders and choices.
    [Fact]
    public void AnOwnFileWithoutFoldersStillReads()
    {
        var own = TransferList.ReadOwn(
            """{"format":1,"kind":"folder","name":"O","files":[{"path":"a.exe","size":1,"time":1}]}"""u8);

        Assert.NotNull(own);
        Assert.Empty(own.Folders);
        Assert.Null(own.Choice);
        Assert.True(own.IsSame(Read(Json("folder", "O", new TransferFile("a.exe", 1, 1)))!));
    }

    [Fact]
    public void OtherEmptyFoldersMakeAnotherListAndAnotherChoiceDoesNot()
    {
        var list = Read(WithFolders("saves", "logs"))!;

        Assert.True(TransferList.ReadOwn(list.ToBytes())!.IsSame(list));
        Assert.False(list.IsSame(Read(WithFolders("saves"))!));
        Assert.False(list.IsSame(Read(WithFolders("saves", "dumps"))!));
        var chosen = Read(WithFolders("saves", "logs"))!;
        chosen.Choice = "0123456789ABCDEF";
        Assert.True(list.IsSame(chosen));
    }

    private static byte[] Json(string kind, string name, TransferFile[] files, string[] folders) =>
        JsonSerializer.SerializeToUtf8Bytes(new
        {
            kind,
            name,
            files = files.Select(file => new { path = file.Path, size = file.Size, time = file.Time }),
            folders,
        });

    private static byte[] WithFolders(params string[] folders) =>
        Json("folder", "Orchard", [new TransferFile("a.exe", 1, 1), new TransferFile("data/one.bin", 1, 1)], folders);

    private static byte[] Json(string kind, string name, params TransferFile[] files) =>
        JsonSerializer.SerializeToUtf8Bytes(new
        {
            kind,
            name,
            files = files.Select(file => new { path = file.Path, size = file.Size, time = file.Time }),
        });

    private static byte[] Folder(params TransferFile[] files) => Json("folder", "Orchard", files);

    private static TransferList? Read(byte[] json) => TransferList.Read(json, NewFolder, out _, out _);

    private static (TransferRefusal Refusal, string? File) Refused(byte[] json)
    {
        Assert.Null(TransferList.Read(json, NewFolder, out var refusal, out var file));
        return (refusal, file);
    }
}
