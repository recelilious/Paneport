// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Buffers;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.Json;

namespace Paneport.DeviceTest.NativePages;

// What a computer sends: a folder with its files, or a zip, which is a file alone. The time is that of the last change.
internal sealed record SampleLoad(string Name, IReadOnlyList<(string Path, byte[] Bytes)> Files, bool IsZip = false)
{
    public long Time { get; init; } = 1_000;

    public long Total => Files.Sum(file => (long)file.Bytes.Length);

    // Zeros, for a picture that shows amounts. The phone takes no folder without a program.
    public static SampleLoad Large(string name) => new(
        name, [($"{name}.exe", new SyntheticImage().Build()), ("data.pak", new byte[64_000_000])]);

    // A folder that the sheet takes, with a program in it.
    public static SampleLoad Game(string name) => new(
        name,
        [
            ($"{name}.exe", new SyntheticImage().Build()),
            ("data/level one.pak", new byte[3_000_000]),
            ("readme.txt", "Sample."u8.ToArray()),
        ]);

    // Such a folder in a zip, with so much beside its program.
    public static SampleLoad ZippedGame(string name, int megabytes = 1)
    {
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            using (var program = archive.CreateEntry($"{name}/{name}.exe").Open())
            {
                program.Write(new SyntheticImage().Build());
            }

            using var data = archive.CreateEntry($"{name}/data/level one.pak", CompressionLevel.Fastest).Open();
            var zeros = new byte[1_000_000];
            for (var written = 0; written < megabytes; written++)
            {
                data.Write(zeros);
            }
        }

        return new SampleLoad($"{name}.zip", [($"{name}.zip", stream.ToArray())], IsZip: true);
    }
}

// A computer's browser at the page that receives, played over HttpClient with the requests of that page
// (docs/design/receiving.md section 4).
internal sealed class SampleSender(string address) : IDisposable
{
    private const int MostInAPart = 8 * 1024 * 1024;

    private readonly HttpClient _client =
        new(new SocketsHttpHandler { UseProxy = false }) { Timeout = TimeSpan.FromSeconds(20) };

    private readonly CancellationTokenSource _gone = new();
    private string _secret = string.Empty;
    private SampleLoad? _load;
    private JsonElement _answer;

    public bool IsConnected => _secret.Length > 0;

    // What the phone said last: what it does, what was wrong, and which byte it waits for.
    public string Step => TextOf("step");

    public string Error => TextOf("error");

    public long At => NumberOf("at");

    public async Task TypeAsync(string code)
    {
        await PostAsync("/code", Encoding.UTF8.GetBytes($"{{\"code\":\"{code}\"}}"));
        _secret = TextOf("secret");
    }

    public async Task ListAsync(SampleLoad load)
    {
        _load = load;
        await PostAsync("/list", ListOf(load));
        if (Error.Length > 0)
        {
            throw new InvalidOperationException($"The phone refused the list: {Error}.");
        }
    }

    // Sends so many bytes more, or all that the phone waits for. It ends when the phone takes no more.
    public async Task SendAsync(long most = long.MaxValue)
    {
        while (most > 0 && Step == "receiving" && Error.Length == 0)
        {
            var at = At;
            var (bytes, start) = FileAt(at);
            var length = Math.Min(Math.Min(MostInAPart, most), Math.Min(NumberOf("until"), start + bytes.Length) - at);
            using var part = new ByteArrayContent(bytes, (int)(at - start), (int)length);
            var target = string.Create(CultureInfo.InvariantCulture, $"/data?list={NumberOf("list")}&at={at}");
            await SendAsync(HttpMethod.Post, target, part);
            most -= length;
        }
    }

    // Goes on with little, so that files still arrive however long a picture takes.
    public async Task TrickleAsync()
    {
        try
        {
            while (!_gone.IsCancellationRequested)
            {
                await SendAsync(40_000);
                await Task.Delay(1000, _gone.Token);
            }
        }
        catch (Exception exception) when (exception is OperationCanceledException or HttpRequestException)
        {
            // The picture is taken, or its page is gone.
        }
    }

    // Whether the phone answers.
    public async Task<bool> IsHeardAsync()
    {
        try
        {
            await SendAsync(HttpMethod.Get, "/state", null);
            return true;
        }
        catch (HttpRequestException)
        {
            return false;
        }
    }

    public void Dispose()
    {
        _gone.Cancel();
        _client.Dispose();
    }

    private static byte[] ListOf(SampleLoad load)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteString("kind", load.IsZip ? "zip" : "folder");
            writer.WriteString("name", load.Name);
            writer.WriteStartArray("files");
            foreach (var (path, bytes) in load.Files)
            {
                writer.WriteStartObject();
                writer.WriteString("path", path);
                writer.WriteNumber("size", bytes.Length);
                writer.WriteNumber("time", load.Time);
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        return buffer.WrittenSpan.ToArray();
    }

    // The file with this byte of the line in which all files lie end to end, and where it begins there.
    private (byte[] Bytes, long Start) FileAt(long at)
    {
        var start = 0L;
        foreach (var (_, bytes) in _load!.Files)
        {
            if (at < start + bytes.Length)
            {
                return (bytes, start);
            }

            start += bytes.Length;
        }

        throw new InvalidOperationException("The phone waits for more than there is.");
    }

    private async Task PostAsync(string target, byte[] json)
    {
        using var content = new ByteArrayContent(json);
        content.Headers.ContentType = new("application/json");
        await SendAsync(HttpMethod.Post, target, content);
    }

    private async Task SendAsync(HttpMethod method, string target, HttpContent? content)
    {
        using var request = new HttpRequestMessage(method, address + target) { Content = content };
        request.Headers.ConnectionClose = true;
        request.Headers.TryAddWithoutValidation("Paneport-Session", _secret);
        if (method == HttpMethod.Post)
        {
            request.Headers.Add("Origin", address);
        }

        using var response = await _client.SendAsync(request, _gone.Token);
        using var document = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(_gone.Token));
        _answer = document.RootElement.Clone();
    }

    private string TextOf(string name) =>
        _answer.ValueKind == JsonValueKind.Object && _answer.TryGetProperty(name, out var value)
            && value.ValueKind == JsonValueKind.String
            ? value.GetString()!
            : string.Empty;

    private long NumberOf(string name) => _answer.GetProperty(name).GetInt64();
}
