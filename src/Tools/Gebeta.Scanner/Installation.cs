using System.Diagnostics;
using System.Runtime.Versioning;
using Microsoft.Win32;

namespace Gebeta.Scanner;

/// <summary>Puts the program in the user's own folder and starts it whenever they sign in. No administrator is needed.</summary>
internal static class Installation
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run", Name = "GebetaScan";

    private static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", Name);
    private static string Program => Path.Combine(Folder, OperatingSystem.IsWindows() ? "GebetaScan.exe" : "GebetaScan");
    private static string Autostart => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "autostart", "gebeta-scan.desktop");

    public static void Install(string site)
    {
        StopOthers();
        var from = Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory);
        if (!string.Equals(from, Folder, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
        {
            foreach (var file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
            {
                var to = Path.Combine(Folder, Path.GetRelativePath(from, file));
                Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                File.Copy(file, to, overwrite: true);
            }
        }

        new Settings([.. Settings.Load().Sites.Append(site).Distinct(StringComparer.OrdinalIgnoreCase)]).Save();
        if (OperatingSystem.IsWindows())
        {
            SetRunKey($"\"{Program}\"");
        }
        else
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Autostart)!);
            File.WriteAllText(Autostart, $"[Desktop Entry]\nType=Application\nName=Gebeta Scan\nExec=\"{Program}\"\nX-GNOME-Autostart-enabled=true\n");
        }

        using var started = Process.Start(new ProcessStartInfo(Program) { WorkingDirectory = Folder, UseShellExecute = OperatingSystem.IsWindows() });
    }

    /// <summary>Stops it, and does not start it again. The folder can then be deleted.</summary>
    public static void Uninstall()
    {
        StopOthers();
        File.Delete(Settings.File);
        if (OperatingSystem.IsWindows())
        {
            SetRunKey(null);
        }
        else
        {
            File.Delete(Autostart);
        }
    }

    [SupportedOSPlatform("windows")]
    private static void SetRunKey(string? command)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        if (command is null)
        {
            key.DeleteValue(Name, throwOnMissingValue: false);
        }
        else
        {
            key.SetValue(Name, command);
        }
    }

    /// <summary>Only the installed program, not something else that has its name.</summary>
    private static void StopOthers()
    {
        foreach (var process in Process.GetProcessesByName(Name))
        {
            using (process)
            {
                try
                {
                    if (process.Id != Environment.ProcessId && string.Equals(process.MainModule?.FileName, Program, StringComparison.OrdinalIgnoreCase))
                    {
                        process.Kill();
                        process.WaitForExit(5000);
                    }
                }
                catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception)
                {
                    // already gone, or another user's
                }
            }
        }
    }
}
