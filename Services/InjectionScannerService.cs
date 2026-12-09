using System.ComponentModel;
using System.Diagnostics;
using PcChecker.Models;

namespace PcChecker.Services;

public sealed class InjectionScannerService
{
    private static readonly string[] GameProcessNames =
    {
        "GTA5", "GTA5_Enhanced", "RageMP", "RAGEMultiplayer", "FiveM", "FiveM_GTAProcess", "PlayGTAV"
    };

    private static readonly string[] SystemPathTokens =
    {
        "\\windows\\", "\\winsxs\\", "\\system32\\", "\\syswow64\\",
        "\\program files\\windows", "\\program files (x86)\\windows",
        "\\program files\\nvidia", "\\program files (x86)\\nvidia",
        "\\program files\\amd", "\\program files (x86)\\amd",
        "\\program files\\microsoft", "\\program files (x86)\\microsoft",
        "\\program files\\dotnet", "\\program files (x86)\\dotnet"
    };

    private static readonly string[] LegitModuleTokens =
    {
        "\\ragemp", "\\client_resources", "\\ragempdotnet", "\\citizenfx", "\\fivem",
        "\\cef", "libcef", "\\dotnet", "hostfxr", "hostpolicy", "coreclr", "\\mono",
        "d3d", "dxgi", "d3dcompiler", "nvapi", "nvcuda", "amdvlk", "vulkan",
        "msvcp", "vcruntime", "ucrtbase", "xinput", "dinput", "winmm",
        "discord", "overlay", "obs", "medal", "shadowplay", "steam", "rockstar"
    };

    private static readonly string[] UserFolderTokens =
    {
        "\\users\\", "\\temp\\", "\\appdata\\local\\temp", "\\downloads\\", "\\desktop\\"
    };

    private readonly AppLogger logger;

    public InjectionScannerService(AppLogger logger) => this.logger = logger;

    public IReadOnlyList<InjectionFinding> Scan()
    {
        var findings = new List<InjectionFinding>();

        foreach (var processName in GameProcessNames)
        {
            Process[] processes;

            try
            {
                processes = Process.GetProcessesByName(processName);
            }
            catch (InvalidOperationException)
            {
                continue;
            }
            catch (Win32Exception)
            {
                continue;
            }

            foreach (var process in processes)
            {
                using (process)
                {
                    CollectModules(process, findings);
                }
            }
        }

        return findings
            .OrderByDescending(finding => finding.IsSuspicious)
            .ThenBy(finding => finding.ModuleName, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private void CollectModules(Process process, List<InjectionFinding> findings)
    {
        string processName;

        try
        {
            processName = process.ProcessName;
        }
        catch (InvalidOperationException)
        {
            return;
        }
        catch (Win32Exception)
        {
            return;
        }

        ProcessModuleCollection modules;

        try
        {
            modules = process.Modules;
        }
        catch (Win32Exception exception)
        {
            logger.Warning($"Не удалось прочитать модули процесса {processName}: {exception.Message}");
            return;
        }
        catch (InvalidOperationException exception)
        {
            logger.Warning($"Не удалось прочитать модули процесса {processName}: {exception.Message}");
            return;
        }
        catch (NotSupportedException exception)
        {
            logger.Warning($"Не удалось прочитать модули процесса {processName}: {exception.Message}");
            return;
        }

        foreach (ProcessModule module in modules)
        {
            string? path;

            try
            {
                path = module.FileName;
            }
            catch (Win32Exception)
            {
                continue;
            }
            catch (InvalidOperationException)
            {
                continue;
            }

            if (string.IsNullOrWhiteSpace(path))
            {
                continue;
            }

            var lowerPath = path.ToLowerInvariant();

            if (SystemPathTokens.Any(token => lowerPath.Contains(token, StringComparison.Ordinal)))
            {
                continue;
            }

            if (LegitModuleTokens.Any(token => lowerPath.Contains(token, StringComparison.Ordinal)))
            {
                continue;
            }

            var moduleName = module.ModuleName ?? Path.GetFileName(path);
            var signed = BinaryInspector.IsSigned(path);
            var version = BinaryInspector.TryReadVersion(path);
            var company = version?.CompanyName;
            var hasVersionInfo = !string.IsNullOrWhiteSpace(company);
            var fromUserFolder = UserFolderTokens.Any(token => lowerPath.Contains(token, StringComparison.Ordinal));
            var marker = SuspicionRules.FindStrongMarker(moduleName) ?? SuspicionRules.FindStrongMarker(path);

            var reasons = new List<string>();

            if (marker is not null)
            {
                reasons.Add($"маркер «{marker}» в имени модуля");
            }

            if (!signed && !hasVersionInfo)
            {
                reasons.Add("нет цифровой подписи и данных о версии");
            }

            if (fromUserFolder)
            {
                reasons.Add("загружен из пользовательской папки");
            }

            findings.Add(new InjectionFinding
            {
                ProcessName = processName,
                ModuleName = moduleName,
                ModulePath = path,
                Company = company,
                IsSigned = signed,
                IsSuspicious = reasons.Count > 0,
                Reason = string.Join("; ", reasons),
                SizeBytes = SafeModuleSize(module)
            });
        }
    }

    private static long SafeModuleSize(ProcessModule module)
    {
        try
        {
            return module.ModuleMemorySize;
        }
        catch (InvalidOperationException)
        {
            return 0;
        }
        catch (Win32Exception)
        {
            return 0;
        }
    }
}
