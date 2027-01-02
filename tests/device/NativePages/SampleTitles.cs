// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Library;
using Paneport.Core.Texts;

namespace Paneport.DeviceTest.NativePages;

// Invented titles in every state of the table of native-pages.md section 4. No name is a real game's, and the
// app IDs are of the range that the tests use. The times are relative to now, so that the sentences are alike
// on every day.
internal static class SampleTitles
{
    // The first row, whose page the pictures and the walk open.
    public const uint FirstAppId = 4100000100;

    // The titles whose pages show a start without Steam (SampleSteamGames).
    public const uint TriableAppId = FirstAppId + 1;
    public const uint ProtectedAppId = FirstAppId + 2;
    public const uint OlderAppId = FirstAppId + 3;

    private const long Gigabyte = 1_000_000_000;

    // The program that was added from a file.
    public static TitleId AddedId { get; } = TitleId.Local("tin-kettle");

    // The titles whose pages the pictures show: one that can start, one that downloads, and one that could.
    public static string First => Named("Paper Lantern Bay", "纸灯笼海湾");

    public static string Triable => Named("Copper Orchard", "铜果园");

    public static string Protected => Named("Salt Wind Courier", "盐风信使");

    public static string OlderDownload => Named("The Quiet Observatory", "寂静天文台");

    public static string Downloading => Named("Glacier Postman", "冰川邮差");

    public static string NotDownloaded => Named("Nine Paper Boats", "九只纸船");

    public static string AddedName => Named("Tin Kettle Workshop", "锡壶小铺");

    // The folder that waits to be added.
    public static string WaitingFolder => Named("Kite Harbor", "风筝港");

    // The folder that a computer sends, and the one in the zip that it sends.
    public static string Received => Named("Tidewater Loom", "潮水织机");

    public static string Zipped => Named("Lamp Moth Atlas", "灯蛾图鉴");

    public static string FoundText => Named("moon", "月");

    public static string MissingText => Named("glass whale", "琉璃鲸");

    public static SteamLibraryState Steam(DateTimeOffset now)
    {
        List<SteamTitle> titles =
        [
            Installed(0, First, 3),
            Installed(1, Triable, 2),
            Installed(2, Protected, 1),
            Installed(3, OlderDownload, 4),
            Installed(4, Named("Amber Ferryman", "琥珀摆渡人"), 6),
            Updatable(5, Named("Moss and Clockwork", "苔藓与发条"), 5),
            Waiting(6, Downloading, InstallState.Downloading(0.62), 4),
            Waiting(7, Named("Moon over Tin Roofs", "铁皮屋顶的月亮"), InstallState.Queued(0.15), 7),
            Waiting(8, Named("Wicker Moon", "柳编月亮"), InstallState.Queued(0), 2),
            Waiting(9, Named("Marigold Signal", "金盏信号"), InstallState.Paused(0.4), 9),
            Waiting(10, Named("Candle Meadow", "烛光原野"), InstallState.Failed(0.3), 8),
            Waiting(11, NotDownloaded, InstallState.NotInstalled, 12),
            Waiting(12, Named("Umber Station", "赭石车站"), InstallState.NotInstalled, 5),
        ];

        // Twelve minutes are left: a little more than eleven and a half at this speed.
        const long Total = 4 * Gigabyte;
        const long Written = Total * 62 / 100;
        List<SteamDownload> downloads =
        [
            Download(titles[6], InstallStatus.Downloading, Written, Total, (Total - Written) / 690),
            Download(titles[7], InstallStatus.Queued, Total * 15 / 100, Total, 0),
            Download(titles[8], InstallStatus.Queued, 0, Total, 0),
            Download(titles[9], InstallStatus.Paused, Total * 40 / 100, Total, 0),
            Download(titles[10], InstallStatus.Failed, Total * 30 / 100, Total, 0),
        ];
        return new SteamLibraryState(titles, downloads) { SyncedAt = now, RunsInBackground = true };
    }

    public static SteamLibraryState NothingToDownload(DateTimeOffset now)
    {
        var state = Steam(now);
        return state with
        {
            Titles = [.. state.Titles.Where(title => title.Install.Status == InstallStatus.Installed)],
            Downloads = [],
        };
    }

    // The same while what runs and waits lacks this, as the queue says it. Without Wi-Fi nothing runs.
    public static SteamLibraryState Lacking(SteamLibraryState state, DownloadWait wait) =>
        wait == DownloadWait.None ? state : state with
        {
            Titles = wait == DownloadWait.Wifi ? [.. state.Titles.Select(BackInTheQueue)] : state.Titles,
            Downloads =
            [
                .. state.Downloads.Select(download =>
                    download.Status is InstallStatus.Downloading or InstallStatus.Queued
                        ? download with
                        {
                            Status = wait == DownloadWait.Wifi ? InstallStatus.Queued : download.Status,
                            WaitsFor = wait,
                            Note = DownloadTexts.WaitingFor(wait),
                            BytesPerSecond = 0,
                        }
                        : download),
            ],
        };

    private static SteamTitle BackInTheQueue(SteamTitle title) =>
        title.Install is { Status: InstallStatus.Downloading, DownloadProgress: { } part }
            ? title with { Install = InstallState.Queued(part) }
            : title;

    // The same while an update of the first title is paused.
    public static SteamLibraryState WithAPausedUpdate(SteamLibraryState state)
    {
        const double Done = 0.4;
        var first = state.Titles[0] with { Install = InstallState.Paused(Done), IsUpdatePending = true };
        var update = Download(first, InstallStatus.Paused, (long)(Gigabyte * Done), Gigabyte, 0);
        return state with
        {
            Titles = [first, .. state.Titles.Skip(1)],
            Downloads = [.. state.Downloads, update with { IsUpdate = true }],
        };
    }

    // What is left without the account's list, as after a sign-out: the games on the phone, without what only the
    // list says of them.
    public static SteamLibraryState WithoutAList(SteamLibraryState state) => new(
        [
            .. state.Titles.Where(title => title.IsInstalled)
                .Select(title => title with { IsOwned = false, Cover = null }),
        ],
        [])
    {
        RunsInBackground = state.RunsInBackground,
    };

    public static Dictionary<TitleId, LastUse> Uses(DateTimeOffset now) => new()
    {
        [TitleId.Steam(FirstAppId)] = Played(now),
        [TitleId.Steam(FirstAppId + 1)] = Played(now.AddDays(-1)),
        [TitleId.Steam(FirstAppId + 2)] = Played(now.AddDays(-4)),
        [TitleId.Steam(FirstAppId + 3)] = new LastUse(null, now.AddDays(-2)),
        [TitleId.Steam(FirstAppId + 4)] = Played(now.AddDays(-40)),
        [TitleId.Steam(FirstAppId + 5)] = Played(now.AddDays(-3)),
        [AddedId] = Played(now.AddDays(-5)),
    };

    private static LastUse Played(DateTimeOffset at) => new(at, null);

    private static string Named(string english, string chinese) => UiLanguage.IsChinese ? chinese : english;

    private static SteamTitle Installed(uint place, string name, int gigabytes) =>
        new(FirstAppId + place, name, "game", InstallState.Installed)
        {
            IsOwned = true,
            IsInstalled = true,
            Size = gigabytes * Gigabyte,
            Cover = SampleCovers.FileOf(FirstAppId + place),
        };

    private static SteamTitle Updatable(uint place, string name, int gigabytes) =>
        Installed(place, name, gigabytes) with { Install = InstallState.UpdatePending, IsUpdatePending = true };

    private static SteamTitle Waiting(uint place, string name, InstallState install, int gigabytes) =>
        new(FirstAppId + place, name, "game", install)
        {
            IsOwned = true,
            Size = gigabytes * Gigabyte,
            Cover = SampleCovers.FileOf(FirstAppId + place),
        };

    private static SteamDownload Download(
        SteamTitle title, InstallStatus status, long written, long total, long speed) =>
        new(title.AppId, title.Name, status) { WrittenBytes = written, TotalBytes = total, BytesPerSecond = speed };
}
