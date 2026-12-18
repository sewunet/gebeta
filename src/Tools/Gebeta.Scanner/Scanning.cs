using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;

namespace Gebeta.Scanner;

public sealed record ScannerInfo(string Id, string Name, string Driver);

[JsonConverter(typeof(JsonStringEnumConverter<PageSource>))]
public enum PageSource
{
    Auto,
    Glass,
    Feeder,
    BothSides,
}

public sealed record ScanRequest(string ScannerId, PageSource Source = PageSource.Auto, int Dpi = 200, bool Colour = true)
{
    public bool IsValid => !string.IsNullOrWhiteSpace(ScannerId) && Enum.IsDefined(Source) && Dpi is 150 or 200 or 300 or 400;
}

/// <summary>One line of the answer to a scan: a page as soon as it is scanned, then either the end or what went wrong.</summary>
public sealed record ScanLine(string? Jpeg = null, int? Dpi = null, bool? Done = null, string? Error = null);

/// <summary>What went wrong, as a code the web app has words for, in the reader's language.</summary>
public sealed class ScanException(string code, Exception? inner = null) : Exception(code, inner)
{
    public string Code { get; } = code;
}

public interface IScanner
{
    Task<IReadOnlyList<ScannerInfo>> ListAsync(CancellationToken cancellationToken);

    /// <summary>The pages as JPEG, one by one. Throws <see cref="ScanException"/>.</summary>
    IAsyncEnumerable<byte[]> ScanAsync(ScanRequest request, CancellationToken cancellationToken);
}

/// <summary>A scanner made of two pictures (run with --demo): to try the screens or show someone without a device.</summary>
public sealed class DemoScanner : IScanner
{
    public Task<IReadOnlyList<ScannerInfo>> ListAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<ScannerInfo>>([new ScannerInfo("demo", "Demo scanner", "Demo")]);

    public async IAsyncEnumerable<byte[]> ScanAsync(ScanRequest request, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.ScannerId != "demo")
        {
            throw new ScanException("offline");
        }

        var pages = request.Source is PageSource.Feeder or PageSource.BothSides ? 2 : 1;
        for (var i = 1; i <= pages; i++)
        {
            await Task.Delay(300, cancellationToken).ConfigureAwait(false);
            using var stream = typeof(DemoScanner).Assembly.GetManifestResourceStream($"page-{i}")!;
            using var copy = new MemoryStream();
            await stream.CopyToAsync(copy, cancellationToken).ConfigureAwait(false);
            yield return copy.ToArray();
        }
    }
}
