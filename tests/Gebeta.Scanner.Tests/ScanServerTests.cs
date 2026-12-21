using System.Net;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Gebeta.Scanner;
using Microsoft.AspNetCore.Builder;

namespace Gebeta.Scanner.Tests;

public sealed class ScanServerTests : IAsyncLifetime
{
    private const int Port = 18799;
    private const string Site = "https://erp.example.et";
    private readonly WebApplication _app = ScanServer.Build([Site + "/some/page"], new Fake(), Port);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => await _app.StartAsync(Ct);

    public ValueTask DisposeAsync() => _app.DisposeAsync();

    private static async Task<HttpResponseMessage> Send(HttpMethod method, string path, string? origin = Site, object? body = null, string? host = null)
    {
        using var client = new HttpClient();
        using var request = new HttpRequestMessage(method, $"http://127.0.0.1:{Port}{path}");
        if (origin is not null)
        {
            request.Headers.Add("Origin", origin);
        }

        request.Headers.Host = host;
        request.Content = body as HttpContent ?? (body is null ? null : JsonContent.Create(body));
        return await client.SendAsync(request, Ct);
    }

    private static async Task<List<JsonElement>> Lines(object body) =>
        [.. (await (await Send(HttpMethod.Post, "/scan", body: body)).Content.ReadAsStringAsync(Ct)).Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => JsonSerializer.Deserialize<JsonElement>(l))];

    [Fact]
    public async Task Answers_only_the_pages_of_this_Gebeta()
    {
        var own = await Send(HttpMethod.Get, "/status");
        Assert.Equal((HttpStatusCode.OK, Site), (own.StatusCode, own.Headers.GetValues("Access-Control-Allow-Origin").Single()));
        foreach (var other in new[] { "https://evil.example", "http://erp.example.et", "https://erp.example.et.evil.example", "https://erp.example.et:8443", "null", null })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await Send(HttpMethod.Get, "/scanners", other)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await Send(HttpMethod.Options, "/scan", other)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await Send(HttpMethod.Post, "/scan", other, new { scannerId = "a" })).StatusCode);
        }

        // a name of the attacker's that leads to this PC
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(HttpMethod.Get, "/status", host: "evil.example")).StatusCode);
        var asked = await Send(HttpMethod.Options, "/scan");
        Assert.Equal((HttpStatusCode.NoContent, "true"), (asked.StatusCode, asked.Headers.GetValues("Access-Control-Allow-Private-Network").Single()));
    }

    [Fact]
    public async Task Sends_each_page_and_then_the_end_or_what_went_wrong()
    {
        var two = await Lines(new { scannerId = "two", dpi = 300, source = "Feeder" });
        Assert.Equal(3, two.Count);
        Assert.Equal((Convert.ToBase64String([1, 2, 3]), 300), (two[0].GetProperty("jpeg").GetString(), two[0].GetProperty("dpi").GetInt32()));
        Assert.True(two[2].GetProperty("done").GetBoolean());

        var jam = await Lines(new { scannerId = "jam" });
        Assert.Equal((2, "paper_jam"), (jam.Count, jam[1].GetProperty("error").GetString())); // the page before it is kept
        Assert.Equal("feeder_empty", (await Lines(new { scannerId = "none" })).Single().GetProperty("error").GetString());
        Assert.Equal(4, (await Lines(new { scannerId = "two" })).Count + 1); // free again after a failure
    }

    [Fact]
    public async Task Refuses_what_it_does_not_understand()
    {
        object[] bodies = [new { scannerId = "" }, new { scannerId = "two", dpi = 9600 }, new { scannerId = "two", source = "Elsewhere" }, new StringContent("{\"scannerId\":\"two\"}"), new StringContent("{", null, "application/json")];
        foreach (var body in bodies)
        {
            Assert.Equal(HttpStatusCode.BadRequest, (await Send(HttpMethod.Post, "/scan", body: body)).StatusCode);
        }
    }

    [Fact]
    public void Remembers_the_addresses_it_was_installed_with()
    {
        Assert.Equal(["https://erp.example.et", "http://192.168.1.5:8080", null, null, null],
            new[] { " https://erp.example.et/letters?x=1 ", "http://192.168.1.5:8080/", "erp.example.et", "file:///etc", null }.Select(Settings.OriginOf));
        var file = Path.Combine(Path.GetTempPath(), $"gebeta-scan-{Guid.NewGuid():N}", "settings.json");
        try
        {
            Assert.Empty(Settings.Load(file).Sites);
            new Settings([Site]).Save(file);
            Assert.Equal([Site], Settings.Load(file).Sites);
            File.WriteAllText(file, "broken");
            Assert.Empty(Settings.Load(file).Sites);
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(file)!, true);
        }
    }

    private sealed class Fake : IScanner
    {
        public Task<IReadOnlyList<ScannerInfo>> ListAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<ScannerInfo>>([new ScannerInfo("two", "Two pages", "WIA")]);

        public async IAsyncEnumerable<byte[]> ScanAsync(ScanRequest request, [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            await Task.Yield();
            if (request.ScannerId == "none")
            {
                yield break;
            }

            yield return [1, 2, 3];
            if (request.ScannerId == "jam")
            {
                throw new ScanException("paper_jam");
            }

            yield return [4, 5];
        }
    }
}
