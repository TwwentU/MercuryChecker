using System.ComponentModel;
using System.Diagnostics;
using PcChecker.Models;

namespace PcChecker.Services;

public sealed class ProcessScannerService
{
    private static readonly string[] GameProcessNames =
    {
        "GTA5", "GTA5_Enhanced", "PlayGTAV", "GTAVLauncher", "FiveM", "FiveM_GTAProcess", "RAGEMultiplayer"
    };

    private readonly AppLogger logger;

    public ProcessScannerService(AppLogger logger) => this.logger = logger;

    public bool IsGameRunning()
    {
        foreach (var process in Process.GetProcesses())
        {
            using (process)
            {
                try
                {
                    var name = process.ProcessName;
                    if (GameProcessNames.Any(game => string.Equals(game, name, StringComparison.OrdinalIgnoreCase)))
                    {
                        return true;
                    }
                }
                catch (InvalidOperationException)
                {
                }
            }
        }

        return false;
    }

    public IReadOnlyList<ProcessFinding> Scan()
    {
        var findings = new List<ProcessFinding>();

        foreach (var process in Process.GetProcesses())
        {
            using (process)
            {
                var finding = InspectProcess(process);
                if (finding is not null)
                {
                    findings.Add(finding);
                }
            }
        }

        return findings
            .OrderByDescending(finding => finding.IsSuspicious)
            .ThenBy(finding => finding.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private ProcessFinding? InspectProcess(Process process)
    {
        string processName;
        int processId;

        try
        {
            processName = process.ProcessName;
            processId = process.Id;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return null;
        }

        var keyword = SuspicionRules.IsKnownLegitFileName(processName)
            ? null
            : SuspicionRules.FindStrongMarker(processName);

        var executablePath = TryGetExecutablePath(process);
        var versionInfo = TryReadVersionInfo(executablePath);

        return new ProcessFinding
        {
            Name = processName,
            ProcessId = processId,
            ExecutablePath = executablePath,
            Company = versionInfo?.CompanyName,
            Description = versionInfo?.FileDescription,
            StartedText = TryGetStartTime(process),
            IsSuspicious = keyword is not null,
            Reason = keyword is null ? string.Empty : $"Имя процесса содержит маркер «{keyword}»"
        };
    }

    private static string? TryGetExecutablePath(Process process)
    {
        try
        {
            return process.MainModule?.FileName;
        }
        catch (Win32Exception)
        {
            return null;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
        catch (NotSupportedException)
        {
            return null;
        }
    }

    private FileVersionInfo? TryReadVersionInfo(string? executablePath)
    {
        if (string.IsNullOrWhiteSpace(executablePath))
        {
            return null;
        }

        try
        {
            return FileVersionInfo.GetVersionInfo(executablePath);
        }
        catch (FileNotFoundException)
        {
            return null;
        }
        catch (IOException exception)
        {
            logger.Warning($"Не удалось прочитать сведения о файле {executablePath}: {exception.Message}");
            return null;
        }
    }

    private static string? TryGetStartTime(Process process)
    {
        try
        {
            return process.StartTime.ToString("dd.MM.yyyy HH:mm");
        }
        catch (Win32Exception)
        {
            return null;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
        catch (NotSupportedException)
        {
            return null;
        }
    }
}
