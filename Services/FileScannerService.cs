using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using PcChecker.Models;

namespace PcChecker.Services;

public sealed class FileScannerService
{
    private const int MaxDepth = 14;
    private const int ProgressInterval = 250;
    private const long MaxContentScanSize = 2L * 1024 * 1024;
    private const long MaxHashSize = 64L * 1024 * 1024;
    private const int FlagThreshold = 30;
    private const int CriticalThreshold = 80;

    private static readonly HashSet<string> HashExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".exe", ".dll", ".asi", ".lua", ".cs", ".js", ".vb", ".bat", ".cmd", ".ps1", ".zip", ".rar", ".7z"
    };

    private static readonly HashSet<string> ScriptExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".lua", ".cs", ".js", ".vb", ".asi"
    };

    private static readonly HashSet<string> BinaryExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".exe", ".dll", ".asi", ".ocx", ".sys"
    };

    private static readonly HashSet<string> SkippedDirectories = new(StringComparer.OrdinalIgnoreCase)
    {
        "cache", "caches", "temp", "logs", ".git", "node_modules", "$recycle.bin", "system volume information"
    };

    private readonly AppLogger logger;
    private readonly Dictionary<string, string> knownHashes;

    public FileScannerService(AppLogger logger)
    {
        this.logger = logger;
        knownHashes = LoadKnownHashes();
    }

    public Task<FileScanSummary> ScanAsync(
        IReadOnlyList<string> roots,
        IProgress<ScanProgress>? progress,
        IProgress<FileFinding>? findingSink,
        CancellationToken token)
    {
        return Task.Run(() => Scan(roots, progress, findingSink, token), token);
    }

    private FileScanSummary Scan(
        IReadOnlyList<string> roots,
        IProgress<ScanProgress>? progress,
        IProgress<FileFinding>? findingSink,
        CancellationToken token)
    {
        var findings = new List<FileFinding>();
        var filesScanned = 0;
        var stopwatch = Stopwatch.StartNew();

        foreach (var root in roots)
        {
            token.ThrowIfCancellationRequested();

            if (!Directory.Exists(root))
            {
                logger.Warning($"Папка для проверки не найдена: {root}");
                continue;
            }

            logger.Info($"Начата проверка папки: {root}");

            foreach (var filePath in EnumerateFilesSafe(root, token))
            {
                token.ThrowIfCancellationRequested();
                filesScanned++;

                var finding = InspectFile(filePath);
                if (finding is not null)
                {
                    findings.Add(finding);
                    findingSink?.Report(finding);
                }

                if (filesScanned % ProgressInterval == 0)
                {
                    progress?.Report(new ScanProgress
                    {
                        Stage = "Поиск подозрительных файлов",
                        CurrentItem = filePath,
                        FilesScanned = filesScanned,
                        Findings = findings.Count
                    });
                }
            }
        }

        stopwatch.Stop();
        logger.Info($"Проверка файлов завершена: просмотрено {filesScanned}, найдено {findings.Count}, время {stopwatch.Elapsed.TotalSeconds:0.0} с.");

        progress?.Report(new ScanProgress
        {
            Stage = "Проверка файлов завершена",
            CurrentItem = string.Empty,
            FilesScanned = filesScanned,
            Findings = findings.Count
        });

        return new FileScanSummary(findings, filesScanned, stopwatch.Elapsed);
    }

    private static IEnumerable<string> EnumerateFilesSafe(string root, CancellationToken token)
    {
        var pendingDirectories = new Stack<(string Path, int Depth)>();
        pendingDirectories.Push((root, 0));

        while (pendingDirectories.Count > 0)
        {
            token.ThrowIfCancellationRequested();
            var (currentDirectory, depth) = pendingDirectories.Pop();

            string[] files;
            try
            {
                files = Directory.GetFiles(currentDirectory);
            }
            catch (UnauthorizedAccessException)
            {
                continue;
            }
            catch (IOException)
            {
                continue;
            }

            foreach (var file in files)
            {
                yield return file;
            }

            if (depth >= MaxDepth)
            {
                continue;
            }

            string[] subdirectories;
            try
            {
                subdirectories = Directory.GetDirectories(currentDirectory);
            }
            catch (UnauthorizedAccessException)
            {
                continue;
            }
            catch (IOException)
            {
                continue;
            }

            foreach (var subdirectory in subdirectories)
            {
                var name = Path.GetFileName(subdirectory);
                if (SkippedDirectories.Contains(name) || IsReparsePoint(subdirectory))
                {
                    continue;
                }

                pendingDirectories.Push((subdirectory, depth + 1));
            }
        }
    }

    private static bool IsReparsePoint(string directoryPath)
    {
        try
        {
            return (File.GetAttributes(directoryPath) & FileAttributes.ReparsePoint) != 0;
        }
        catch (IOException)
        {
            return true;
        }
        catch (UnauthorizedAccessException)
        {
            return true;
        }
    }

    private FileFinding? InspectFile(string filePath)
    {
        FileInfo info;
        try
        {
            info = new FileInfo(filePath);
            if (!info.Exists)
            {
                return null;
            }
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }

        var bareName = Path.GetFileNameWithoutExtension(info.Name);
        var strongName = SuspicionRules.FindStrongMarker(bareName);

        if (strongName is null && SuspicionRules.IsKnownLegitFileName(info.Name))
        {
            return null;
        }

        var evidence = new List<string>();
        var score = 0;
        var knownLayout = SuspicionRules.IsKnownGameLayout(info.FullName);

        if (strongName is not null)
        {
            score += 62;
            evidence.Add($"в названии файла есть маркер «{strongName}»");
        }
        else
        {
            var mediumName = SuspicionRules.FindMediumMarker(bareName);
            if (mediumName is not null)
            {
                score += knownLayout
                    ? 12
                    : ScriptExtensions.Contains(info.Extension) ? 42 : 30;

                evidence.Add($"в названии файла есть слово «{mediumName}»");
            }
        }

        var directoryName = info.Directory?.Name ?? string.Empty;
        var strongFolder = SuspicionRules.FindStrongMarker(directoryName);
        if (strongFolder is not null)
        {
            score += 46;
            evidence.Add($"файл лежит в папке «{directoryName}» с маркером «{strongFolder}»");
        }

        var hashMatch = MatchKnownHash(info);
        if (hashMatch is not null)
        {
            score = 100;
            evidence.Insert(0, $"SHA-256 совпал с базой известных читов: {hashMatch}");
        }

        if (score < 100
            && SuspicionRules.IsTextScannable(info.Extension)
            && info.Length is > 0 and <= MaxContentScanSize)
        {
            var text = ReadTextHead(info.FullName);
            if (text is not null)
            {
                var suspicion = SuspicionRules.InspectText(text, allowMediumMarkers: !knownLayout);
                if (suspicion.HasMarkers)
                {
                    score += suspicion.Score;
                    evidence.Add($"в содержимом найдены признаки: {suspicion.MarkerText}");
                }
            }
        }

        if (score < 100 && BinaryExtensions.Contains(info.Extension) && info.Length is > 0)
        {
            var signed = BinaryInspector.IsSigned(info.FullName);
            var version = BinaryInspector.TryReadVersion(info.FullName);
            var hasCompany = !string.IsNullOrWhiteSpace(version?.CompanyName);

            if (!signed)
            {
                var strings = BinaryInspector.InspectStrings(info.FullName);
                if (strings.HasMarkers)
                {
                    score += strings.Score;
                    evidence.Add($"внутри файла найдены строки: {strings.MarkerText}");
                }
            }

            if (score < FlagThreshold && !signed && !hasCompany)
            {
                score += 30;
                evidence.Add("нет цифровой подписи и данных о версии");
            }
        }

        if (score < FlagThreshold)
        {
            return null;
        }

        var severity = score >= CriticalThreshold ? FindingSeverity.Critical : FindingSeverity.Suspicious;
        var category = hashMatch is not null
            ? "Хеш"
            : strongName is not null || strongFolder is not null
                ? "Маркер"
                : "Эвристика";

        return BuildFinding(info, category, string.Join("; ", evidence), severity, Math.Min(score, 100));
    }
    private string? MatchKnownHash(FileInfo info)
    {
        if (knownHashes.Count == 0 || info.Length <= 0 || info.Length > MaxHashSize)
        {
            return null;
        }

        if (!HashExtensions.Contains(info.Extension))
        {
            return null;
        }

        var hash = ComputeSha256(info.FullName);
        return hash is not null && knownHashes.TryGetValue(hash, out var description) ? description : null;
    }

    private static string? ReadTextHead(string filePath)
    {
        try
        {
            using var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);

            var buffer = new char[96 * 1024];
            var read = reader.Read(buffer, 0, buffer.Length);

            return read <= 0 ? null : new string(buffer, 0, read);
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static string? ComputeSha256(string filePath)
    {
        try
        {
            using var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var algorithm = SHA256.Create();
            return Convert.ToHexString(algorithm.ComputeHash(stream)).ToLowerInvariant();
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }

    private Dictionary<string, string> LoadKnownHashes()
    {
        var hashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var databasePath = Path.Combine(AppContext.BaseDirectory, "hashdb.txt");

        if (!File.Exists(databasePath))
        {
            return hashes;
        }

        try
        {
            foreach (var line in File.ReadLines(databasePath))
            {
                var trimmed = line.Trim();
                if (trimmed.Length == 0 || trimmed.StartsWith('#'))
                {
                    continue;
                }

                var parts = trimmed.Split(new[] { ' ', '\t' }, 2, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length == 0 || parts[0].Length != 64)
                {
                    continue;
                }

                hashes[parts[0]] = parts.Length > 1 ? parts[1] : "совпадение с локальной базой хешей";
            }

            logger.Info($"Загружена локальная база хешей, записей: {hashes.Count}.");
        }
        catch (IOException exception)
        {
            logger.Warning($"Не удалось прочитать hashdb.txt: {exception.Message}");
        }

        return hashes;
    }

    private static FileFinding BuildFinding(FileInfo info, string category, string reason, FindingSeverity severity, int riskScore)
    {
        return new FileFinding
        {
            FullPath = info.FullName,
            FileName = info.Name,
            Category = category,
            Reason = reason,
            Severity = severity,
            RiskScore = riskScore,
            SizeBytes = SafeLength(info),
            LastWriteTime = SafeLastWriteTime(info)
        };
    }

    private static long SafeLength(FileInfo info)
    {
        try
        {
            return info.Length;
        }
        catch (IOException)
        {
            return 0;
        }
    }

    private static DateTime? SafeLastWriteTime(FileInfo info)
    {
        try
        {
            return info.LastWriteTime;
        }
        catch (IOException)
        {
            return null;
        }
    }
}

