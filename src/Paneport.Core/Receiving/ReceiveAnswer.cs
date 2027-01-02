// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Text.Json;
using System.Text.Json.Serialization;

namespace Paneport.Core.Receiving;

/// <summary>
/// The one JSON object that answers every request about a transfer, whatever its status code. The browser's page goes
/// by the object and never by the code. A property without a value is left out.
/// </summary>
internal sealed record ReceiveAnswer
{
    /// <summary>Gets where things stand: code, busy, choose, asking, receiving or done.</summary>
    public required string Step { get; init; }

    public string? Error { get; init; }

    public string? Secret { get; init; }

    /// <summary>Gets the tries of the code that are left.</summary>
    public int? Left { get; init; }

    public int? List { get; init; }

    public string? Name { get; init; }

    /// <summary>
    /// Gets true when what is named is a zip, so that the page does not speak of a folder.
    /// </summary>
    public bool? Zip { get; init; }

    public long? At { get; init; }

    public long? Until { get; init; }

    public long? Have { get; init; }

    public long? Total { get; init; }

    public long? Lost { get; init; }

    public long? Short { get; init; }

    public string? File { get; init; }

    /// <summary>Gives what the browser with the session is told of a transfer.</summary>
    internal static ReceiveAnswer Of(TransferStatus status)
    {
        var asks = status.Step == TransferStep.Asking;
        var receives = status.Step == TransferStep.Receiving;
        var named = status.Name is not null;
        return new ReceiveAnswer
        {
            Step = status.Step switch
            {
                TransferStep.None => "choose",
                TransferStep.Asking => "asking",
                TransferStep.Receiving => "receiving",
                TransferStep.Done => "done",
                _ => throw new ArgumentOutOfRangeException(nameof(status)),
            },
            List = asks || receives ? status.List : null,
            Name = status.Name,
            Zip = named && status.IsZip ? true : null,
            At = receives ? status.At : null,
            Until = receives ? status.Until : null,
            Have = named ? status.Have : null,
            Total = named ? status.Total : null,
            Lost = asks ? status.Lost : null,
            Short = status.Short > 0 ? status.Short : null,
        };
    }

    /// <summary>Gives what anyone else is told, which is nothing of the transfer.</summary>
    /// <param name="busy">Whether another browser has the session.</param>
    internal static ReceiveAnswer WithoutSession(bool busy) => new() { Step = busy ? "busy" : "code" };

    internal byte[] ToUtf8() => JsonSerializer.SerializeToUtf8Bytes(this, ReceiveJsonContext.Default.ReceiveAnswer);
}

/// <summary>A refusal as it goes out: the status code and the word of the property <c>error</c>.</summary>
internal sealed record ReceiveError(int Status, string Word)
{
    internal static ReceiveError BadRequest { get; } = new(400, "badRequest");

    internal static ReceiveError NoSession { get; } = new(401, "noSession");

    internal static ReceiveError Foreign { get; } = new(403, "foreign");

    internal static ReceiveError WrongCode { get; } = new(403, "wrongCode");

    internal static ReceiveError NoSuchPage { get; } = new(404, "noSuchPage");

    internal static ReceiveError BadMethod { get; } = new(405, "badMethod");

    internal static ReceiveError TooSlow { get; } = new(408, "tooSlow");

    internal static ReceiveError Busy { get; } = new(409, "busy");

    internal static ReceiveError LengthRequired { get; } = new(411, "badRequest");

    internal static ReceiveError TooLarge { get; } = new(413, "tooLarge");

    internal static ReceiveError HeadTooLarge { get; } = new(431, "tooLarge");

    /// <summary>Gives the refusal of a head that the connection could not take.</summary>
    internal static ReceiveError OfHead(int status) => status switch
    {
        408 => TooSlow,
        431 => HeadTooLarge,
        _ => BadRequest,
    };

    /// <summary>Gives the refusal of a list or a part that the transfer refused.</summary>
    internal static ReceiveError Of(TransferRefusal refusal) => refusal switch
    {
        TransferRefusal.BadList => new ReceiveError(400, "badList"),
        TransferRefusal.BadName => new ReceiveError(422, "badName"),
        TransferRefusal.SameNames => new ReceiveError(422, "sameNames"),
        TransferRefusal.PathTooLong => new ReceiveError(422, "pathTooLong"),
        TransferRefusal.NoProgram => new ReceiveError(422, "noProgram"),
        TransferRefusal.TooManyFiles => new ReceiveError(422, "tooManyFiles"),
        TransferRefusal.OtherFolder => new ReceiveError(409, "otherFolder"),
        TransferRefusal.NoSpace => new ReceiveError(507, "noSpace"),
        TransferRefusal.ProgramRuns => new ReceiveError(503, "programRuns"),
        TransferRefusal.NoList => new ReceiveError(409, "noList"),
        TransferRefusal.Position => new ReceiveError(409, "position"),
        TransferRefusal.Failed => new ReceiveError(500, "failed"),
        _ => throw new ArgumentOutOfRangeException(nameof(refusal)),
    };
}

/// <summary>The body of <c>POST /code</c>.</summary>
internal sealed record CodeRequest(string? Code);

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(ReceiveAnswer))]
[JsonSerializable(typeof(CodeRequest))]
internal sealed partial class ReceiveJsonContext : JsonSerializerContext;
