using System.Text.Json;

namespace Gebeta.Scanner;

/// <summary>The Gebeta addresses this PC scans for, such as https://erp.example.et.</summary>
public sealed record Settings(IReadOnlyList<string> Sites)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    public static string File => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "GebetaScan", "settings.json");

    /// <summary>The address as a browser names the page it belongs to: scheme, host and port, nothing after. Null when it is not a web address.</summary>
    public static string? OriginOf(string? address) =>
        Uri.TryCreate(address?.Trim(), UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https" && uri.Host.Length > 0 ? uri.GetLeftPart(UriPartial.Authority) : null;

    public static Settings Load(string? file = null)
    {
        try
        {
            return JsonSerializer.Deserialize<Settings>(System.IO.File.ReadAllText(file ?? File), Json) is { Sites: not null } s ? s : new Settings([]);
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            return new Settings([]);
        }
    }

    public void Save(string? file = null)
    {
        var path = file ?? File;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        System.IO.File.WriteAllText(path, JsonSerializer.Serialize(this, Json));
    }
}
