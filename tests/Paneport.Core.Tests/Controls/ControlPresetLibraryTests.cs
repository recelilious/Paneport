// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Text;
using Paneport.Core.Compat;
using Paneport.Core.Controls;
using Paneport.Core.Library;
using Paneport.Core.Storage;
using Paneport.Core.Tests.Library;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Controls;

/// <summary>The list of the control presets of a title or of the defaults, and its changes (S8.5.16).</summary>
public sealed class ControlPresetLibraryTests : IDisposable
{
    private const uint AppId = 4_100_000_800;

    private readonly ImportWorkspace _workspace = new();
    private readonly RecordingLog _log = new();
    private readonly TitleId _id = TitleId.Steam(AppId);
    private readonly TitleId _other = TitleId.Steam(AppId + 1);
    private readonly ControlPresetLibrary _library;

    public ControlPresetLibraryTests() => _library = new(_workspace.Compat, _workspace.Presets, _log);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _workspace.Dispose();

    [Fact]
    public async Task ATitleListsItsOwnThenTheSharedAndTheShippedOnes()
    {
        var second = await SaveAsync(_id, Gamepad("Kite"), "own-b");
        var first = await SaveAsync(_id, Gamepad("Lark"), "own-a");
        var shared = await SaveAsync(null, Gamepad("Plum"), "own-c");
        await SaveAsync(_other, Gamepad("Elsewhere"), "own-d");

        var list = await ListAsync(_id);

        Assert.Equal(
            [first, second, shared, "full-screen", "beside-picture", "to-keyboard-mouse"],
            list.Gamepad.Presets.Select(preset => preset.Name));
        Assert.Equal(
            [
                ControlPresetOrigin.Title, ControlPresetOrigin.Title, ControlPresetOrigin.Shared,
                ControlPresetOrigin.Shipped, ControlPresetOrigin.Shipped, ControlPresetOrigin.Shipped,
            ],
            list.Gamepad.Presets.Select(preset => preset.Origin));
        Assert.Equal(["direct", "trackpad", "halves", "shooter"], list.KeyboardMouse.Presets.Select(p => p.Name));
        Assert.Equal(
            (ControlPresetKind.Gamepad, "full-screen", "direct", false, true, true),
            (list.Kind, list.Gamepad.InForce.Name, list.KeyboardMouse.InForce.Name, list.Gamepad.TouchMouse,
                list.KeyboardMouse.TouchMouse, list.AreControlsShown));
    }

    [Fact]
    public async Task AUseIsATitleOrTheDefaultsThatNameASharedPreset()
    {
        var shared = await SaveAsync(null, Gamepad("Plum"), "own-c");
        await _library.ChooseAsync(_other, shared);
        await _library.ChooseAsync(null, shared);

        // The title gets it through the defaults, which is no use of its own.
        var found = (await ListAsync(_id)).Gamepad.InForce;

        Assert.Equal((shared, 1, true, 2), (found.Name, found.Titles, found.IsInDefaults, found.Uses));
    }

    [Fact]
    public async Task EachChangeOfATitleStoresOnlyWhatDiffersFromWhatItWouldHave()
    {
        Assert.True(await _library.ChooseAsync(_id, "halves"));
        Assert.True(await _library.UseKindAsync(_id, ControlPresetKind.KeyboardMouse));
        Assert.True(await _library.SetTouchMouseAsync(_id, ControlPresetKind.Gamepad, true));
        Assert.Equal(
            new ControlPresetSettings
            {
                Kind = ControlPresetKind.KeyboardMouse,
                Gamepad = new() { TouchMouse = true },
                KeyboardMouse = new() { Preset = "halves" },
            },
            await OwnAsync(_id));

        await _library.ChooseAsync(_id, "direct");
        await _library.UseKindAsync(_id, ControlPresetKind.Gamepad);
        await _library.SetTouchMouseAsync(_id, ControlPresetKind.Gamepad, false);
        Assert.Null(await OwnAsync(_id));
    }

    [Fact]
    public async Task EachChangeOfTheDefaultsStoresOnlyWhatDiffersFromTheAppsOwn()
    {
        Assert.True(await _library.ChooseAndUseAsync(null, "shooter"));
        Assert.True(await _library.SetTouchMouseAsync(null, ControlPresetKind.KeyboardMouse, false));
        Assert.Equal(
            new ControlPresetSettings
            {
                Kind = ControlPresetKind.KeyboardMouse,
                KeyboardMouse = new() { Preset = "shooter", TouchMouse = false },
            },
            _workspace.UserDefaults.Saved.ControlPresets);

        await _library.ChooseAndUseAsync(null, "full-screen");
        await _library.ChooseAsync(null, "direct");
        await _library.SetTouchMouseAsync(null, ControlPresetKind.KeyboardMouse, true);
        Assert.Null(_workspace.UserDefaults.Saved.ControlPresets);
    }

    [Fact]
    public async Task ANewNameIsFreeAndAFreeOneStaysAsItIs()
    {
        var first = await _library.AddAsync(_id, Gamepad("Plum"), choose: true);
        var second = await _library.AddAsync(_id, Gamepad("Plum"), choose: false);
        var inDefaults = await _library.AddAsync(null, Gamepad("Kite"), choose: false);

        var list = await ListAsync(_id);

        Assert.Equal("Plum", list.Find(first!)!.Preset.Name);
        Assert.Equal("Plum 2", list.Find(second!)!.Preset.Name);
        Assert.Equal((ControlPresetOrigin.Title, ControlPresetOrigin.Shared),
            (list.Find(second!)!.Origin, list.Find(inDefaults!)!.Origin));
        Assert.Equal(first, (await OwnAsync(_id))!.Gamepad!.Preset);
        Assert.False(await _library.RenameAsync(_id, second!, "Plum"));
        Assert.True(await _library.RenameAsync(_id, second!, "Pear"));
        Assert.Equal("Pear", (await ListAsync(_id)).Find(second!)!.Preset.Name);
    }

    // It stands in the list of every title, where two rows with one name could not be told apart.
    [Fact]
    public async Task ASharedPresetHasANameThatNoPresetOfAnyTitleHas()
    {
        var first = await _library.AddAsync(_id, Gamepad("Plum"), choose: true);
        var second = await _library.AddAsync(_other, Gamepad("Plum"), choose: false);
        await _library.AddAsync(_other, Gamepad("Kite"), choose: false);

        Assert.True(await _library.ShareAsync(_id, first!));
        Assert.True(await _library.ShareAsync(_other, second!));
        var third = await _library.AddAsync(null, Gamepad("Kite"), choose: false);

        var list = await ListAsync(null);
        Assert.Equal(["Plum 2", "Plum", "Kite 2"], new[] { first, second, third }.Select(id => list.Find(id!)!.Preset.Name));
        Assert.Equal(first, (await OwnAsync(_id))!.Gamepad!.Preset);
        Assert.False(await _library.RenameAsync(_id, first!, "Kite"));
        Assert.False(await _library.RenameAsync(null, first!, "Kite"));
        Assert.True(await _library.RenameAsync(_id, first!, "Pear"));

        // A title's own preset is listed with that title alone.
        var own = await _library.AddAsync(_id, Gamepad("Lark"), choose: false);
        Assert.True(await _library.RenameAsync(_id, own!, "Kite"));
    }

    // What shows nothing by itself, or a space of another kind, makes no other name.
    [Fact]
    public async Task ANameThatReadsLikeAnotherIsTaken()
    {
        await _library.AddAsync(_id, Gamepad("My plum"), choose: false);
        var kite = await _library.AddAsync(_id, Gamepad("Kite"), choose: false);
        string[] alike = ["My plum" + (char)0xFE0F, "My p" + (char)0x200D + "lum", "My" + (char)0x00A0 + "plum"];

        foreach (var name in alike)
        {
            Assert.True(ControlPresetLibrary.CanBeCalled(Gamepad("Kite"), name));
            Assert.False(await _library.RenameAsync(_id, kite!, name));
        }

        var added = await _library.AddAsync(_id, Gamepad(alike[0]), choose: false);
        Assert.Equal(alike[0] + " 2", (await ListAsync(_id)).Find(added!)!.Preset.Name);
    }

    [Fact]
    public async Task ADeletedPresetIsForgottenByItsPlaceAndTheNextOneApplies()
    {
        var shared = await SaveAsync(null, Gamepad("Plum"), "own-c");
        await _library.ChooseAsync(_other, shared);
        var own = await _library.AddAsync(_id, Gamepad("Kite"), choose: true);
        Assert.True(await _library.ShareAsync(_id, own!));
        Assert.Equal(ControlPresetOrigin.Shared, (await ListAsync(_other)).Find(own!)!.Origin);

        Assert.True(await _library.DeleteAsync(_id, own!));
        Assert.True(await _library.DeleteAsync(_id, shared));

        Assert.Null(await OwnAsync(_id));
        Assert.Equal(shared, (await OwnAsync(_other))!.Gamepad!.Preset);
        Assert.Equal("full-screen", (await ListAsync(_other)).Gamepad.InForce.Name);
        Assert.False(await _library.DeleteAsync(_id, "full-screen"));
    }

    [Fact]
    public async Task ATitleWhoseFileCannotBeReadIsNotWritten()
    {
        var file = Path.Combine(_workspace.Storage.PathOf(StorageLayout.Compat), $"{_id}.json");
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        var bytes = Encoding.UTF8.GetBytes("{ not an entry");
        await File.WriteAllBytesAsync(file, bytes, Token);

        Assert.False(await _library.ChooseAsync(_id, "halves"));
        Assert.False(await _library.UseKindAsync(_id, ControlPresetKind.KeyboardMouse));
        Assert.Null(await _library.AddAsync(_id, Gamepad("Plum"), choose: true));

        Assert.Equal(bytes, await File.ReadAllBytesAsync(file, Token));
        Assert.Empty(await _workspace.Presets.ListAsync(_id, Token));
    }

    [Fact]
    public async Task AFailedSaveIsSaidAndTheLogNamesNoPreset()
    {
        var files = new FailingFileSystem();
        using var store = new ControlPresetStore(
            _workspace.Storage.PathOf(StorageLayout.Controls), files, _log);
        var library = new ControlPresetLibrary(_workspace.Compat, store, _log);
        var id = await library.AddAsync(_id, Gamepad("Plum"), choose: false);
        files.BeforeWrite = _ => throw new IOException("Secret path.");
        _workspace.UserDefaults.SaveFailure = new IOException("Secret path.");

        Assert.Null(await library.AddAsync(_id, Gamepad("Kite"), choose: false));
        Assert.False(await library.RenameAsync(_id, id!, "Pear"));
        Assert.False(await library.ChooseAsync(null, "halves"));

        var messages = _log.Lines.Select(line => line.Message).ToList();
        Assert.Contains("Adding control presets failed with IOException.", messages);
        Assert.DoesNotContain(
            messages,
            message => message.Contains("Plum", StringComparison.Ordinal)
                || message.Contains("Kite", StringComparison.Ordinal)
                || message.Contains("Pear", StringComparison.Ordinal)
                || message.Contains("Secret", StringComparison.Ordinal));
    }

    private static ControlPreset Gamepad(string name) =>
        ShippedPresets.Find(ShippedPresets.FullScreen)! with { Name = name };

    private async Task<string> SaveAsync(TitleId? title, ControlPreset preset, string id)
    {
        await _workspace.Presets.SaveAsync(new OwnPreset(id, title, preset), Token);
        return id;
    }

    private async Task<ControlPresetList> ListAsync(TitleId? place) => (await _library.ListAsync(place, Token))!;

    private async Task<ControlPresetSettings?> OwnAsync(TitleId id) =>
        (await _workspace.Device.LoadAsync(id, Token)).Entry?.ControlPresets;
}
