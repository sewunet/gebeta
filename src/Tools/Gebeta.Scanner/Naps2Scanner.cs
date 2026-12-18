using System.Runtime.CompilerServices;
using NAPS2.Images;
using NAPS2.Images.Gdi;
using NAPS2.Images.Gtk;
using NAPS2.Scan;
using NAPS2.Scan.Exceptions;

namespace Gebeta.Scanner;

/// <summary>
/// The scanners of this PC and network, through NAPS2: WIA and TWAIN on Windows, SANE on Linux, and network scanners that speak eSCL (AirScan) everywhere.
/// </summary>
public sealed partial class Naps2Scanner : IScanner, IDisposable
{
    private static readonly TimeSpan ListFor = TimeSpan.FromSeconds(12);
    private readonly ScanningContext _context;
    private readonly ILogger<Naps2Scanner> _log;

    public Naps2Scanner(ILogger<Naps2Scanner> log)
    {
        _log = log;
        _context = new ScanningContext(OperatingSystem.IsWindowsVersionAtLeast(7) ? new GdiImageContext() : new GtkImageContext());
        if (OperatingSystem.IsWindows())
        {
            _context.SetUpWin32Worker(); // most TWAIN drivers are 32-bit and need a 32-bit process
        }
    }

    private static readonly Driver[] Drivers = OperatingSystem.IsWindows() ? [Driver.Wia, Driver.Twain, Driver.Escl] : HasSane() ? [Driver.Sane, Driver.Escl] : [Driver.Escl];

    /// <summary>Asking NAPS2 for SANE scanners where SANE is not installed ends the whole program later, when its half-made client is cleaned up.</summary>
    private static bool HasSane() => OperatingSystem.IsLinux() && System.Runtime.InteropServices.NativeLibrary.TryLoad("libsane.so.1", out _);

    public void Dispose() => _context.Dispose();

    public async Task<IReadOnlyList<ScannerInfo>> ListAsync(CancellationToken cancellationToken)
    {
        var found = await Task.WhenAll(Drivers.Select(d => OfAsync(d, cancellationToken))).ConfigureAwait(false);
        return [.. found.SelectMany(f => f)];
    }

    /// <summary>A driver that fails or hangs does not hide the scanners of the others.</summary>
    private async Task<IReadOnlyList<ScannerInfo>> OfAsync(Driver driver, CancellationToken cancellationToken)
    {
        try
        {
            // On another thread: some drivers block the caller.
            var devices = await Task.Run(() => new ScanController(_context).GetDeviceList(driver), cancellationToken).WaitAsync(ListFor, cancellationToken).ConfigureAwait(false);
            return [.. devices.Select(d => new ScannerInfo($"{driver}|{d.ID}", d.Name, driver.ToString().ToUpperInvariant()))];
        }
#pragma warning disable CA1031 // drivers throw anything
        catch (Exception e) when (!cancellationToken.IsCancellationRequested)
#pragma warning restore CA1031
        {
            ListFailed(_log, driver, e);
            return [];
        }
    }

    public async IAsyncEnumerable<byte[]> ScanAsync(ScanRequest request, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var parts = request.ScannerId.Split('|', 2);
        if (parts.Length != 2 || !Enum.TryParse<Driver>(parts[0], out var driver) || !Drivers.Contains(driver))
        {
            throw new ScanException("offline");
        }

        var options = new ScanOptions
        {
            Device = new ScanDevice(driver, parts[1], parts[1]),
            Driver = driver,
            PaperSource = request.Source switch { PageSource.Glass => PaperSource.Flatbed, PageSource.Feeder => PaperSource.Feeder, PageSource.BothSides => PaperSource.Duplex, _ => PaperSource.Auto },
            PageSize = PageSize.A4,
            Dpi = request.Dpi,
            BitDepth = request.Colour ? BitDepth.Color : BitDepth.Grayscale,
        };
        var pages = new ScanController(_context).Scan(options, cancellationToken).GetAsyncEnumerator(cancellationToken);
        await using (pages.ConfigureAwait(false))
        {
            while (await NextAsync(pages).ConfigureAwait(false))
            {
                using var page = pages.Current;
                using var picture = page.Render();
                using var jpeg = new MemoryStream();
                picture.Save(jpeg, ImageFileFormat.Jpeg, new ImageSaveOptions { Quality = 75 });
                yield return jpeg.ToArray();
            }
        }
    }

    private async Task<bool> NextAsync(IAsyncEnumerator<ProcessedImage> pages)
    {
        try
        {
            return await pages.MoveNextAsync().ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
#pragma warning disable CA1031 // drivers throw anything
        catch (Exception e)
#pragma warning restore CA1031
        {
            ScanFailed(_log, e);
            throw new ScanException(CodeOf(e), e);
        }
    }

    public static string CodeOf(Exception e) => e switch
    {
        DeviceFeederEmptyException => "feeder_empty",
        DevicePaperJamException => "paper_jam",
        DeviceCoverOpenException => "cover_open",
        DeviceBusyException => "busy",
        DeviceOfflineException or DeviceNotFoundException => "offline",
        NoDuplexSupportException => "no_both_sides",
        NoFeederSupportException => "no_feeder",
        _ => "failed",
    };

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not list the {Driver} scanners")]
    private static partial void ListFailed(ILogger logger, Driver driver, Exception e);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The scan failed")]
    private static partial void ScanFailed(ILogger logger, Exception e);
}
