// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Net;
using Paneport.Core.Downloads;
using Paneport.Core.Library;
using Paneport.Core.Logging;
using Paneport.Core.Steam;
using Paneport.Steam.Content;
using Paneport.Steam.Gate;
using Paneport.Steam.Library;
using Paneport.Steam.Logging;
using Paneport.Steam.Ports;
using Paneport.Steam.Session;
using Paneport.Steam.SteamKit;
using SteamKit2;

namespace Paneport.Steam;

/// <summary>
/// The Steam service and the steps of the Steam gate on SteamKit2, wired over one SteamKit2
/// client (<c>docs/design/steam-service.md</c>). An app head creates one at launch and disposes it
/// at the end.
/// </summary>
/// <remarks>
/// Creating it connects to nothing. Every HTTP client that SteamKit2 asks for is built on
/// <see cref="SocketsHttpHandler"/>, because the handler that .NET for iOS uses by default cannot
/// upgrade a connection to WebSocket (<c>avalonia_ui_layer.md</c> sections 2.3 and 3.4), and the
/// content downloads and the fetches of app information get clients of their own.
/// </remarks>
public sealed class SteamServices : IDisposable
{
    private const string LogSource = "SteamServices";

    private static readonly TimeSpan s_httpConnectTimeout = TimeSpan.FromSeconds(10);

    private readonly SteamKitConnection _connection;
    private readonly SteamKitContent _content;
    private readonly AppInfoDownload _appInfo;
    private readonly DepotContentSource _depotContent;
    private readonly Action<string, string>? _debugListener;
    private readonly RedactingLog _log;

    private SteamServices(SteamServiceOptions options)
    {
        var log = new RedactingLog(options.Log);
        _log = log;
        var machine = options.MachineIdentity is { } identity ? new InstallIdentityMachineInfo(identity) : null;
        var connector = new SteamConnector(log, options.Time);
        var configuration = SteamConfiguration.Create(builder =>
        {
            builder.WithHttpClientFactory(purpose => new HttpClient(CreateHttpHandler(purpose, connector)));
            builder.WithProtocolTypes(options.TcpOnly ? ProtocolTypes.Tcp : ProtocolTypes.Tcp | ProtocolTypes.WebSocket);
            if (machine is not null)
            {
                builder.WithMachineInfoProvider(machine);
            }
        });

        if (options.SteamKitDebugOutput)
        {
            _debugListener = (category, message) => log.Write(LogLevel.Debug, "SteamKit2", $"{category}: {message}");
            DebugLog.AddListener(_debugListener);
            DebugLog.Enabled = true;
        }

        // From the install identity, so that Steam sees one login ID per installation; random for
        // each run where there is none.
        var loginId = machine?.LoginId() ?? InstallIdentityMachineInfo.RandomLoginId();
        _connection = new SteamKitConnection(configuration, options.DeviceName, loginId, log);
        _content = new SteamKitContent(_connection.Client);
        Service = new SteamService(
            _connection,
            new SteamKitAuthenticator(_connection.Client, options.DeviceName),
            options.Tokens,
            new SystemDelays(options.Time),
            ReconnectPolicy.Default,
            options.Time,
            log);
        _appInfo = new AppInfoDownload(options.Time, log);
        var apps = new SteamKitApps(_connection.Client, _appInfo);
        Gate = new GateSteps(
            Service.Session,
            apps,
            _content,
            new TestDownloadFolder(options.DownloadsFolder),
            options.Time,
            log);
        var library = new SteamLibrarySource(Service.Session, apps, log);
        LibrarySource = library;
        KnownApp = new DockKnownAppLook(library, apps, log);
        _depotContent = new DepotContentSource(Service.Session, apps, _content, options.Time, log);
        log.Write(
            LogLevel.Information,
            LogSource,
            $"The Steam service is ready: transports {(options.TcpOnly ? "TCP" : "WebSocket and TCP")}, machine identity {(options.MachineIdentity is null ? "SteamKit2's" : "the installation's")}, SteamKit2 debug output {(options.SteamKitDebugOutput ? "on" : "off")}.");
    }

    /// <summary>Gets the Steam service.</summary>
    public SteamService Service { get; }

    internal SteamKitConnection Connection => _connection;

    /// <summary>Gets the steps of the Steam gate's page.</summary>
    public ISteamGateSteps Gate { get; }

    /// <summary>Gets the account's library as Steam knows it, over the one session of <see cref="Service"/>.</summary>
    public ISteamLibrarySource LibrarySource { get; }

    /// <summary>
    /// Gets what says whether the account holds the app that the Dock host's third round asks
    /// Valve's client about.
    /// </summary>
    public IDockKnownApp KnownApp { get; }

    /// <summary>Gets the manifests and chunks of Steam's content servers, over the one session of <see cref="Service"/>.</summary>
    public IDepotContentSource ContentSource => _depotContent;

    /// <summary>Creates the service over a new SteamKit2 client. It connects to nothing yet.</summary>
    /// <param name="options">What the head gives the service.</param>
    /// <returns>The service and the gate's steps.</returns>
    public static SteamServices Create(SteamServiceOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentException.ThrowIfNullOrWhiteSpace(options.DeviceName);
        ArgumentException.ThrowIfNullOrWhiteSpace(options.DownloadsFolder);
        return new SteamServices(options);
    }

    /// <summary>
    /// Creates the hand-off that signs the session off for a Dock session and logs on again after it
    /// (C-0007 section 4). It holds the downloads of the library, which the head creates over
    /// <see cref="Service"/>, so the head passes it in.
    /// </summary>
    /// <param name="library">The library whose downloads stop.</param>
    /// <param name="channel">The way of the saved token to the Dock host.</param>
    /// <returns>The hand-off, for the launch wiring of the Dock host.</returns>
    public IDockSteamHandoff CreateDockHandoff(ISteamLibrary library, IDockTokenChannel channel)
    {
        ArgumentNullException.ThrowIfNull(library);
        ArgumentNullException.ThrowIfNull(channel);
        return new DockSteamHandoff(library, Service, channel, _log);
    }

    /// <summary>Ends the connection and stops SteamKit2's callback thread.</summary>
    public void Dispose()
    {
        _depotContent.Dispose();
        Service.Dispose();
        _content.Dispose();
        _appInfo.Dispose();
        _connection.Dispose();
        if (_debugListener is not null)
        {
            DebugLog.RemoveListener(_debugListener);
        }
    }

    // The handler of one client of SteamKit2's. Its connections are the connector's, which logs
    // what fails on the way.
    internal static SocketsHttpHandler CreateHttpHandler(HttpClientPurpose purpose, SteamConnector connector) => new()
    {
        ConnectTimeout = s_httpConnectTimeout,
        AutomaticDecompression = DecompressionMethods.All,
        ConnectCallback = (context, cancellationToken) => connector.ConnectAsync(purpose, context.DnsEndPoint, cancellationToken),
    };
}
