// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Text;
using System.Text.Json;
using Paneport.Core.Files;
using Paneport.Core.Receiving;
using Paneport.Core.Storage;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Receiving;

// A container in a temporary folder, and what a computer's browser does with a transfer. Not a test.
internal sealed class TransferWorkspace : IDisposable
{
    public TransferWorkspace()
    {
        Container = Path.Combine(Path.GetTempPath(), "paneport-receive-" + Guid.NewGuid().ToString("N"));
        foreach (var folder in StorageLayout.Folders)
        {
            Directory.CreateDirectory(StorageLayout.PathOf(Container, folder));
        }
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public string Container { get; }

    public string Receiving => StorageLayout.PathOf(Container, StorageLayout.Receiving);

    public string New => Path.Combine(Receiving, "new");

    public string Imported => StorageLayout.PathOf(Container, StorageLayout.Import);

    public FileWorkGate Gate { get; } = new();

    public RecordingLog Log { get; } = new();

    public FakeBackupMarks Marks { get; } = new();

    public bool GameRuns { get; set; }

    public long? FreeBytes { get; set; } = long.MaxValue / 2;

    // Nothing is taken again unless a test is about that.
    public long TakenAgain { get; set; }

    // A file below new/, by its path with '/' between the names.
    public string InNew(string relative) => Path.Combine([New, .. relative.Split('/')]);

    // What the app leaves when it ends after the folder Orchard has arrived and before the move.
    public void LeaveWhole()
    {
        var list = new TransferList
        {
            Format = TransferList.CurrentFormat,
            Kind = TransferList.FolderKind,
            Name = "Orchard",
            Files = [new TransferFile("game.exe", 3, 1_000)],
        };
        Directory.CreateDirectory(Path.Combine(New, "Orchard"));
        File.WriteAllBytes(InNew("Orchard/game.exe"), [1, 2, 3]);
        File.WriteAllBytes(Path.Combine(Receiving, "whole.json"), list.ToBytes());
    }

    public Transfer Create(IFileOps? files = null) => new(
        new TransferOptions
        {
            ContainerRoot = Container,
            Storage = new StorageBootstrap(Container, new PhysicalFileSystem(), Marks, Log),
            Gate = Gate,
            GameRuns = () => GameRuns,
            FreeBytes = _ => FreeBytes,
            Log = Log,
            TakenAgain = TakenAgain,
        },
        files);

    public static Task<TransferReply> ListAsync(Transfer transfer, Sent sent) =>
        transfer.TakeListAsync(sent.Json, Token);

    // The part that the page would send next, or a piece of it.
    public static Task<TransferReply> PartAsync(
        Transfer transfer, Sent sent, long most = long.MaxValue, long stopAfter = long.MaxValue)
    {
        var status = transfer.Status;
        var length = Math.Min(most, status.Until - status.At);
        var bytes = new PartOf(sent.Line, status.At, length) { StopAfter = stopAfter };
        return transfer.TakePartAsync(status.List, status.At, length, bytes, Token);
    }

    // Sends parts of a list that is taken until nothing is awaited.
    public static async Task<TransferStatus> FinishAsync(Transfer transfer, Sent sent, long most = long.MaxValue)
    {
        for (var parts = 0; transfer.Status.Step == TransferStep.Receiving; parts++)
        {
            Assert.True(parts < 10_000, "The transfer does not come to its end.");
            var reply = await PartAsync(transfer, sent, most);
            Assert.Null(reply.Refusal);
        }

        Assert.Equal(TransferStep.Done, transfer.Status.Step);
        return transfer.Status;
    }

    // The page's whole loop, which goes by what it is told and gets over refusals by asking again. stop says that
    // the app has ended, after which the page hears nothing.
    public static async Task BrowseAsync(
        Transfer transfer, Sent sent, Func<bool>? stop = null, long most = long.MaxValue)
    {
        var reply = await ListAsync(transfer, sent);
        for (var turns = 0; stop?.Invoke() != true; turns++)
        {
            Assert.True(turns < 200, $"The page does not come to an end: {reply.Status}, {reply.Refusal}.");
            var status = transfer.Status;
            if (status.Step == TransferStep.Done)
            {
                return;
            }

            if (status.Step == TransferStep.Asking)
            {
                await transfer.AnswerAsync(sendAgain: true);
            }
            else if (status.Step == TransferStep.Receiving && status.At < status.Until)
            {
                reply = await PartAsync(transfer, sent, most);
            }
            else
            {
                reply = await ListAsync(transfer, sent);
            }
        }
    }

    // True when the Import folder has this under its name.
    public bool HasArrived(Sent sent) => Path.Exists(Path.Combine(Imported, sent.Name));

    // Exactly the files of what was sent, byte for byte, and nothing else in the Import folder.
    public void AssertArrived(Sent sent, string? name = null)
    {
        name ??= sent.Name;
        var root = Path.Combine(Imported, name);
        Assert.Equal([root], Directory.GetFileSystemEntries(Imported));
        AssertHolds(root, sent);
    }

    public static void AssertHolds(string root, Sent sent)
    {
        if (sent.IsZip)
        {
            Assert.Equal(sent.Files[0].Content, File.ReadAllBytes(root));
            return;
        }

        var there = Directory.GetFiles(root, "*", SearchOption.AllDirectories)
            .Select(path => Path.GetRelativePath(root, path).Replace('\\', '/'))
            .Order(StringComparer.Ordinal);
        Assert.Equal(sent.Files.Select(file => file.Path).Order(StringComparer.Ordinal), there);
        foreach (var file in sent.Files)
        {
            Assert.Equal(file.Content, File.ReadAllBytes(Path.Combine([root, .. file.Path.Split('/')])));
        }

        // The folders with nothing in them are those that the list names.
        var empty = Directory.GetDirectories(root, "*", SearchOption.AllDirectories)
            .Where(path => !Directory.EnumerateFileSystemEntries(path).Any())
            .Select(path => Path.GetRelativePath(root, path).Replace('\\', '/'))
            .Order(StringComparer.Ordinal);
        Assert.Equal(sent.Folders.Order(StringComparer.Ordinal), empty);
    }

    // What the app may never leave: a folder in Import that is not one of the whole ones.
    public void AssertImportWholeOrEmpty(Sent sent)
    {
        var there = Directory.GetFileSystemEntries(Imported);
        if (there.Length > 0)
        {
            AssertArrived(sent);
        }
    }

    public void AssertNothingLeft() =>
        Assert.Empty(Directory.GetFileSystemEntries(Receiving));

    public void Dispose()
    {
        Gate.Dispose();
        if (Directory.Exists(Container))
        {
            Directory.Delete(Container, recursive: true);
        }
    }
}

// One file as the computer has it.
internal sealed record SentFile(string Path, byte[] Content, long Time);

// What a computer wants to send, all with invented names.
internal sealed class Sent(string name, IReadOnlyList<SentFile> files, bool isZip = false)
{
    public string Name { get; } = name;

    public IReadOnlyList<SentFile> Files { get; } = files;

    public bool IsZip { get; } = isZip;

    // The folders that hold nothing, and the number of the player's choice. Both may be left out of a list.
    public IReadOnlyList<string> Folders { get; init; } = [];

    public string? Choice { get; init; }

    // The line of all files of the list laid end to end.
    public byte[] Line { get; } = [.. files.SelectMany(file => file.Content)];

    public byte[] Json => JsonSerializer.SerializeToUtf8Bytes(new
    {
        kind = IsZip ? "zip" : "folder",
        name = Name,
        choice = Choice,
        files = Files.Select(file => new { path = file.Path, size = (long)file.Content.Length, time = file.Time }),
        folders = Folders,
    });

    // The same files and folders as another choice of the player, or with other folders.
    public Sent As(string? choice, params string[] folders) =>
        new(Name, Files, IsZip) { Choice = choice, Folders = folders };

    // A file whose bytes tell its path and version apart from every other one.
    public static SentFile File(string path, int size, long time = 1_000, int version = 0)
    {
        var seed = Encoding.UTF8.GetBytes(path);
        var content = new byte[size];
        for (var i = 0; i < size; i++)
        {
            content[i] = (byte)(seed[i % seed.Length] + (i * 7) + (version * 101) + 1);
        }

        return new SentFile(path, content, time);
    }

    // A small folder with empty files at the start, in the middle and at the end, and a name in Chinese.
    public static Sent Orchard() => new(
        "Orchard",
        [
            File("a-empty.txt", 0),
            File("game.exe", 12),
            File("data/empty.txt", 0),
            File("data/a.bin", 9),
            File("data/deep/b.bin", 1),
            File("果园/说明.txt", 17),
            File("last.dat", 21),
            File("z/empty", 0),
        ]);
}
