using System.Security;
using Microsoft.Win32;

namespace PcChecker.Services;

public sealed class GamePathLocator
{
    private static readonly string[] KnownRelativePaths =
    {
        @"Rockstar Games\Grand Theft Auto V",
        @"Epic Games\GTAV",
        @"SteamLibrary\steamapps\common\Grand Theft Auto V",
        @"Games\Grand Theft Auto V",
        @"RAGEMP",
        @"Games\RAGEMP",
        @"RageMP",
        @"Games\RageMP",
        @"Majestic",
        @"Games\Majestic"
    };

    private readonly AppLogger logger;

    public GamePathLocator(AppLogger logger) => this.logger = logger;

    public IReadOnlyList<string> FindGameRoots()
    {
        var candidates = new List<string>();
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var roamingAppData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);

        AddCandidate(candidates, TryGetSteamGamePath());
        AddCandidate(candidates, @"C:\Program Files\Rockstar Games\Grand Theft Auto V");
        AddCandidate(candidates, @"C:\Program Files (x86)\Rockstar Games\Grand Theft Auto V");
        AddCandidate(candidates, @"C:\Program Files\Epic Games\GTAV");
        AddCandidate(candidates, @"C:\Program Files\Epic Games\GTAVEnhanced");
        AddCandidate(candidates, Path.Combine(documents, "Rockstar Games", "GTA V"));
        AddCandidate(candidates, Path.Combine(localAppData, "FiveM"));
        AddCandidate(candidates, Path.Combine(localAppData, "FiveM", "FiveM.app", "plugins"));
        AddCandidate(candidates, Path.Combine(roamingAppData, "CitizenFX"));
        AddCandidate(candidates, @"C:\RAGEMP");
        AddCandidate(candidates, Path.Combine(localAppData, "RAGEMP"));
        AddCandidate(candidates, Path.Combine(localAppData, "RageMP"));
        AddCandidate(candidates, Path.Combine(localAppData, "Majestic"));
        AddCandidate(candidates, Path.Combine(roamingAppData, "RAGEMP"));

        foreach (var drive in GetReadyFixedDrives())
        {
            foreach (var relativePath in KnownRelativePaths)
            {
                AddCandidate(candidates, Path.Combine(drive, relativePath));
            }
        }

        logger.Info($"Автопоиск папок игры завершён, найдено каталогов: {candidates.Count}.");
        return candidates;
    }

    private static void AddCandidate(List<string> candidates, string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path))
        {
            return;
        }

        if (candidates.Any(existing => string.Equals(existing, path, StringComparison.OrdinalIgnoreCase)))
        {
            return;
        }

        candidates.Add(path);
    }

    private static string? TryGetSteamGamePath()
    {
        var steamPath = ReadRegistryString(RegistryHive.CurrentUser, RegistryView.Registry64, @"Software\Valve\Steam", "SteamPath")
            ?? ReadRegistryString(RegistryHive.LocalMachine, RegistryView.Registry32, @"SOFTWARE\Valve\Steam", "InstallPath");

        return string.IsNullOrWhiteSpace(steamPath)
            ? null
            : Path.Combine(steamPath, "steamapps", "common", "Grand Theft Auto V");
    }

    private static string? ReadRegistryString(RegistryHive hive, RegistryView view, string keyPath, string valueName)
    {
        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(hive, view);
            using var key = baseKey.OpenSubKey(keyPath);
            return key?.GetValue(valueName) as string;
        }
        catch (SecurityException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
        catch (IOException)
        {
            return null;
        }
    }

    private static List<string> GetReadyFixedDrives()
    {
        var drives = new List<string>();

        try
        {
            foreach (var drive in DriveInfo.GetDrives())
            {
                try
                {
                    if (drive.DriveType == DriveType.Fixed && drive.IsReady)
                    {
                        drives.Add(drive.RootDirectory.FullName);
                    }
                }
                catch (IOException)
                {
                }
                catch (UnauthorizedAccessException)
                {
                }
            }
        }
        catch (IOException)
        {
        }

        return drives;
    }
}
