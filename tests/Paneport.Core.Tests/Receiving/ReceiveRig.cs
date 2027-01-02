// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Net;
using System.Text;
using Paneport.Core.Receiving;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Receiving;

// A server on the loopback address with a fake transfer behind it, and the requests as the browser's page sends
// them.
internal sealed class ReceiveRig : IAsyncDisposable
{
    public static readonly LocalAddress Own = new(IPAddress.Loopback, 8);

    private ReceiveRig(Func<string, PageFile?>? page, IReadOnlyList<int>? ports)
    {
        Time = new ArmedTime(new FakeTimeProvider());
        Server = new ReceiveServer(Transfer, page ?? Page, Time, Log, ports ?? [0]);
    }

    public ArmedTime Time { get; }

    public FakeTransfer Transfer { get; } = new();

    public RecordingLog Log { get; } = new();

    public ReceiveServer Server { get; }

    // The address with its port, as the last opening showed it.
    public string Host { get; private set; } = string.Empty;

    public int Port { get; private set; }

    public static async Task<ReceiveRig> OpenAsync(Func<string, PageFile?>? page = null, LocalAddress? own = null)
    {
        var rig = new ReceiveRig(page, null);
        Assert.Equal(OpenResult.New, await rig.Server.OpenAsync(own ?? Own));
        rig.Look();
        return rig;
    }

    public static PageFile? Page(string path) => path switch
    {
        "/" => new PageFile("<p></p>"u8.ToArray(), "text/html; charset=utf-8"),
        "/page.css" => new PageFile("p{}"u8.ToArray(), "text/css; charset=utf-8"),
        "/page.js" => new PageFile("\"use strict\";"u8.ToArray(), "text/javascript; charset=utf-8"),
        "/texts" => new PageFile("{}"u8.ToArray(), "application/json; charset=utf-8"),
        _ => null,
    };

    // Notes where the server listens now.
    public void Look()
    {
        var address = new Uri(Server.Status.Address!);
        Host = address.Authority;
        Port = address.Port;
    }

    public Task<RawClient> ConnectAsync() => RawClient.ConnectAsync(Port);

    // Reads to the end of a connection that made room for another one, and waits until the server is done with it. With
    // eight such ones left the server refuses the next newcomer, and a test can connect faster than they end.
    public async Task<byte[]> MadeRoomAsync(RawClient client)
    {
        var rest = await client.ReadToEndAsync();
        await Wait.UntilAsync(() => Server.Served <= 8, "the end of the dropped connections");
        return rest;
    }

    // A request's head. The session header is left out only for null.
    public string Head(
        string method, string target, long? length = null, string? session = "", params string[] lines)
    {
        var head = new StringBuilder($"{method} {target} HTTP/1.1\r\nHost: {Host}\r\n");
        if (session is not null)
        {
            _ = head.Append("Paneport-Session:").Append(session.Length > 0 ? " " : null).Append(session)
                .Append("\r\n");
        }

        if (length is not null)
        {
            _ = head.Append("Content-Length: ").Append(length).Append("\r\n");
        }

        foreach (var line in lines)
        {
            _ = head.Append(line).Append("\r\n");
        }

        return head.Append("\r\n").ToString();
    }

    // One request on a connection of its own.
    public async Task<RawAnswer> SendAsync(
        string method, string target, string? body = null, string? session = "", params string[] lines)
    {
        using var client = await ConnectAsync();
        var bytes = Encoding.UTF8.GetBytes(body ?? string.Empty);
        await client.SendAsync(Head(method, target, body is null ? null : bytes.Length, session, lines));
        await client.SendAsync(bytes);
        var answer = await client.ReadAnswerAsync();
        Assert.NotNull(answer);
        return answer;
    }

    public Task<RawAnswer> TypeAsync(string code) => SendAsync("POST", "/code", $"{{\"code\":\"{code}\"}}");

    // Types the code that the phone shows, and gives the session's secret.
    public async Task<string> SignInAsync()
    {
        var answer = await TypeAsync(Server.Status.Code);
        Assert.Equal(200, answer.Status);
        return answer.Text("secret")!;
    }

    // A code that is not the one the phone shows.
    public string WrongCode() => Server.Status.Code == "000000" ? "000001" : "000000";

    public async ValueTask DisposeAsync() => await Server.DisposeAsync();
}
