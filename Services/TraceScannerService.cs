using System.Security;
using System.Text;
using Microsoft.Win32;
using PcChecker.Models;

namespace PcChecker.Services;

public sealed class TraceScannerService
{
    private const int MaxEntries = 4000;

    private static readonly HashSet<string> InterestingExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".exe", ".dll", ".asi", ".lua", ".cs", ".js", ".vb", ".bat", ".cmd", ".ps1", ".zip", ".rar", ".7z", ".pak"
    };

    private readonly AppLogger logger;

    public TraceScannerService(AppLogger logger) => this.logger = logger;

    public IReadOnlyList<TraceEntry> Scan()
    {
        var entries = new List<TraceEntry>();

        CollectRecycleBin(entries);
        CollectPrefetch(entries);
        CollectUserAssist(entries);
        CollectMuiCache(entries);
        CollectCompatibilityStore(entries);

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var unique = new List<TraceEntry>();

        foreach (var entry in entries)
        {
            if (seen.Add(entry.FullPath ?? entry.Target))
            {
                unique.Add(entry);
            }
        }

        logger.Info($"Анализ следов завершён, записей: {unique.Count}.");

        return unique
            .OrderByDescending(entry => entry.FileMissing)
            .ThenByDescending(entry => entry.IsSuspicious)
            .ThenByDescending(entry => entry.Timestamp ?? DateTime.MinValue)
            .ToList();
    }

    private void CollectRecycleBin(List<TraceEntry> entries)
    {
        foreach (var drive in SafeDrives())
        {
            if (entries.Count >= MaxEntries)
            {
                return;
            }

            var binPath = Path.Combine(drive, "$Recycle.Bin");

            if (!Directory.Exists(binPath))
            {
                continue;
            }

            foreach (var sidDirectory in SafeDirectories(binPath))
            {
                foreach (var infoFile in SafeFiles(sidDirectory))
                {
                    if (entries.Count >= MaxEntries)
                    {
                        return;
                    }

                    if (!Path.GetFileName(infoFile).StartsWith("$I", StringComparison.Ordinal))
                    {
                        continue;
                    }

                    var entry = ParseRecycleInfo(infoFile);

                    if (entry is not null)
                    {
                        entries.Add(entry);
                    }
                }
            }
        }
    }

    private TraceEntry? ParseRecycleInfo(string infoPath)
    {
        byte[] bytes;

        try
        {
            var info = new FileInfo(infoPath);

            if (!info.Exists || info.Length < 24 || info.Length > 64 * 1024)
            {
                return null;
            }

            bytes = File.ReadAllBytes(infoPath);
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }

        try
        {
            var version = BitConverter.ToInt64(bytes, 0);
            var size = BitConverter.ToInt64(bytes, 8);
            var fileTime = BitConverter.ToInt64(bytes, 16);
            DateTime? deletedAt = null;

            if (fileTime > 0)
            {
                deletedAt = DateTime.FromFileTimeUtc(fileTime).ToLocalTime();
            }

            string originalPath;

            if (version == 2)
            {
                if (bytes.Length < 28)
                {
                    return null;
                }

                var characters = BitConverter.ToInt32(bytes, 24);
                var available = Math.Max(0, bytes.Length - 28);
                var byteCount = Math.Min(characters * 2, available);
                originalPath = Encoding.Unicode.GetString(bytes, 28, byteCount).TrimEnd('\0');
            }
            else
            {
                originalPath = Encoding.Unicode.GetString(bytes, 24, bytes.Length - 24).TrimEnd('\0');
            }

            if (string.IsNullOrWhiteSpace(originalPath))
            {
                return null;
            }

            var fileName = Path.GetFileName(originalPath);
            var marker = SuspicionRules.FindStrongMarker(fileName) ?? SuspicionRules.FindMediumMarker(fileName);
            var interesting = InterestingExtensions.Contains(Path.GetExtension(fileName));

            return new TraceEntry
            {
                Kind = "Удалён",
                Target = fileName,
                FullPath = originalPath,
                Timestamp = deletedAt,
                SizeBytes = size,
                IsSuspicious = marker is not null || interesting,
                Marker = marker ?? (interesting ? "исполняемый или скриптовый файл" : null)
            };
        }
        catch (ArgumentOutOfRangeException)
        {
            return null;
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    private void CollectPrefetch(List<TraceEntry> entries)
    {
        var prefetch = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Prefetch");

        if (!Directory.Exists(prefetch))
        {
            return;
        }

        foreach (var file in SafeFiles(prefetch))
        {
            if (entries.Count >= MaxEntries)
            {
                return;
            }

            if (!file.EndsWith(".pf", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var raw = Path.GetFileNameWithoutExtension(file);
            var dash = raw.LastIndexOf('-');
            var executable = dash > 0 ? raw[..dash] : raw;

            if (executable.Length == 0 || !InterestingExtensions.Contains(Path.GetExtension(executable)))
            {
                continue;
            }

            DateTime? lastRun = null;

            try
            {
                lastRun = File.GetLastWriteTime(file);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }

            var marker = SuspicionRules.FindStrongMarker(executable) ?? SuspicionRules.FindMediumMarker(executable);

            entries.Add(new TraceEntry
            {
                Kind = "Запуск",
                Target = executable,
                FullPath = null,
                Timestamp = lastRun,
                IsSuspicious = marker is not null,
                Marker = marker
            });
        }
    }

    private void CollectUserAssist(List<TraceEntry> entries)
    {
        var paths = new[]
        {
            @"Software\Microsoft\Windows\CurrentVersion\Explorer\UserAssist\{CEBFF5CD-ACE2-4F4F-9178-9926F41749EA}\Count",
            @"Software\Microsoft\Windows\CurrentVersion\Explorer\UserAssist\{F4E57C4B-2036-45F0-A9AB-443BCFE33D9F}\Count"
        };

        foreach (var path in paths)
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(path);

                if (key is null)
                {
                    continue;
                }

                foreach (var valueName in key.GetValueNames())
                {
                    if (entries.Count >= MaxEntries)
                    {
                        return;
                    }

                    var target = Rot13(valueName);

                    if (!LooksLikeProgram(target))
                    {
                        continue;
                    }

                    DateTime? lastRun = null;

                    if (key.GetValue(valueName) is byte[] { Length: >= 68 } data)
                    {
                        var fileTime = BitConverter.ToInt64(data, 60);

                        if (fileTime > 0)
                        {
                            try
                            {
                                lastRun = DateTime.FromFileTimeUtc(fileTime).ToLocalTime();
                            }
                            catch (ArgumentOutOfRangeException)
                            {
                            }
                        }
                    }

                    entries.Add(CreateProgramEntry("Запуск", target, lastRun));
                }
            }
            catch (SecurityException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
            catch (IOException)
            {
            }
        }
    }

    private void CollectMuiCache(List<TraceEntry> entries)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Classes\Local Settings\Software\Microsoft\Windows\Shell\MuiCache");

            if (key is null)
            {
                return;
            }

            foreach (var valueName in key.GetValueNames())
            {
                if (entries.Count >= MaxEntries)
                {
                    return;
                }

                var target = StripCacheSuffix(valueName);

                if (!LooksLikeProgram(target) || !target.Contains('\\'))
                {
                    continue;
                }

                entries.Add(CreateProgramEntry("Известная программа", target, null));
            }
        }
        catch (SecurityException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
        catch (IOException)
        {
        }
    }

    private void CollectCompatibilityStore(List<TraceEntry> entries)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows NT\CurrentVersion\AppCompatFlags\Compatibility Assistant\Store");

            if (key is null)
            {
                return;
            }

            foreach (var valueName in key.GetValueNames())
            {
                if (entries.Count >= MaxEntries)
                {
                    return;
                }

                if (!LooksLikeProgram(valueName) || !valueName.Contains('\\'))
                {
                    continue;
                }

                entries.Add(CreateProgramEntry("Запуск", valueName, null));
            }
        }
        catch (SecurityException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
        catch (IOException)
        {
        }
    }

    private static TraceEntry CreateProgramEntry(string kind, string path, DateTime? timestamp)
    {
        var fileName = Path.GetFileName(path);
        var marker = SuspicionRules.FindStrongMarker(fileName) ?? SuspicionRules.FindMediumMarker(fileName);
        var missing = !File.Exists(path) && !Directory.Exists(path);

        return new TraceEntry
        {
            Kind = kind,
            Target = fileName.Length > 0 ? fileName : path,
            FullPath = path,
            Timestamp = timestamp,
            IsSuspicious = marker is not null || missing,
            FileMissing = missing,
            Marker = marker ?? (missing ? "файла больше нет на диске" : null)
        };
    }

    private static string StripCacheSuffix(string value)
    {
        if (value.EndsWith(".FriendlyAppName", StringComparison.OrdinalIgnoreCase))
        {
            return value[..^16];
        }

        if (value.EndsWith(".ApplicationCompany", StringComparison.OrdinalIgnoreCase))
        {
            return value[..^19];
        }

        return value;
    }

    private static string Rot13(string value)
    {
        var buffer = value.ToCharArray();

        for (var index = 0; index < buffer.Length; index++)
        {
            var symbol = buffer[index];

            if (symbol is >= 'a' and <= 'z')
            {
                buffer[index] = (char)('a' + ((symbol - 'a' + 13) % 26));
            }
            else if (symbol is >= 'A' and <= 'Z')
            {
                buffer[index] = (char)('A' + ((symbol - 'A' + 13) % 26));
            }
        }

        return new string(buffer);
    }

    private static bool LooksLikeProgram(string value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length < 4)
        {
            return false;
        }

        if (value.StartsWith("UEME_", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (value.StartsWith("Microsoft.Windows.", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var extension = Path.GetExtension(value);

        return extension.Equals(".exe", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".lnk", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".bat", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".cmd", StringComparison.OrdinalIgnoreCase);
    }

    private static IEnumerable<string> SafeDrives()
    {
        DriveInfo[] drives;

        try
        {
            drives = DriveInfo.GetDrives();
        }
        catch (IOException)
        {
            return Array.Empty<string>();
        }

        var result = new List<string>();

        foreach (var drive in drives)
        {
            try
            {
                if (drive.DriveType is DriveType.Fixed or DriveType.Removable && drive.IsReady)
                {
                    result.Add(drive.RootDirectory.FullName);
                }
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        return result;
    }

    private static IEnumerable<string> SafeDirectories(string path)
    {
        try
        {
            return Directory.GetDirectories(path);
        }
        catch (IOException)
        {
            return Array.Empty<string>();
        }
        catch (UnauthorizedAccessException)
        {
            return Array.Empty<string>();
        }
    }

    private static IEnumerable<string> SafeFiles(string path)
    {
        try
        {
            return Directory.GetFiles(path);
        }
        catch (IOException)
        {
            return Array.Empty<string>();
        }
        catch (UnauthorizedAccessException)
        {
            return Array.Empty<string>();
        }
    }
}
