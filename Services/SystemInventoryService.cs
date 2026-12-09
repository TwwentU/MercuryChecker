using System.Globalization;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using PcChecker.Models;

namespace PcChecker.Services;

public sealed class SystemInventoryService
{
    private static readonly string[] DmaKeywords =
    {
        "screamer", "pcileech", "leetdma", "captaindma", "envy", "raptor", "fpga",
        "pci-to-memory", "dma accelerator"
    };

    private static readonly string[] MessengerFolders =
    {
        "Discord", "discord", "Telegram Desktop", "Slack", "ViberPC"
    };

    private readonly AppLogger logger;

    public SystemInventoryService(AppLogger logger) => this.logger = logger;

    public IReadOnlyList<SystemItem> CollectSystemItems()
    {
        var items = new List<SystemItem>();

        RunSection("Windows", items, AddOperatingSystem);
        RunSection("Железо", items, AddHardware);
        RunSection("DMA", items, AddDmaDevices);
        RunSection("USB", items, AddUsbStorage);
        RunSection("Программы", items, AddRecentPrograms);
        RunSection("Мессенджеры", items, AddMessengers);

        return items;
    }

    private void RunSection(string sectionName, List<SystemItem> items, Action<List<SystemItem>> collector)
    {
        try
        {
            collector(items);
        }
        catch (Exception exception) when (exception is UnauthorizedAccessException or System.Security.SecurityException or IOException or InvalidOperationException)
        {
            logger.Warning($"Раздел «{sectionName}» прочитан частично: {exception.Message}");
        }
    }

    public IReadOnlyList<SteamAccount> ReadSteamAccounts()
    {
        var accounts = new List<SteamAccount>();
        var steamPath = ReadRegistryString(RegistryHive.CurrentUser, RegistryView.Registry64, @"Software\Valve\Steam", "SteamPath")
            ?? ReadRegistryString(RegistryHive.LocalMachine, RegistryView.Registry32, @"SOFTWARE\Valve\Steam", "InstallPath");

        if (string.IsNullOrWhiteSpace(steamPath))
        {
            return accounts;
        }

        var loginUsersPath = Path.Combine(steamPath, "config", "loginusers.vdf");
        if (!File.Exists(loginUsersPath))
        {
            logger.Warning($"Не найден файл аккаунтов Steam: {loginUsersPath}");
            return accounts;
        }

        try
        {
            accounts.AddRange(ParseLoginUsers(loginUsersPath));
            logger.Info($"Прочитано аккаунтов Steam: {accounts.Count}.");
        }
        catch (IOException exception)
        {
            logger.Warning($"Не удалось прочитать аккаунты Steam: {exception.Message}");
        }
        catch (UnauthorizedAccessException exception)
        {
            logger.Warning($"Нет доступа к аккаунтам Steam: {exception.Message}");
        }

        return accounts;
    }

    private void AddOperatingSystem(List<SystemItem> items)
    {
        const string keyPath = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion";
        using var key = OpenKey(RegistryHive.LocalMachine, RegistryView.Registry64, keyPath);

        var product = key?.GetValue("ProductName") as string ?? "Windows";
        var displayVersion = key?.GetValue("DisplayVersion") as string ?? string.Empty;
        var build = key?.GetValue("CurrentBuild") as string ?? string.Empty;
        var installRaw = key?.GetValue("InstallDate");

        items.Add(new SystemItem
        {
            Section = "Windows",
            Name = "Версия",
            Value = $"{product} {displayVersion} (сборка {build})".Trim()
        });

        if (installRaw is int unixSeconds && unixSeconds > 0)
        {
            var installedAt = DateTimeOffset.FromUnixTimeSeconds(unixSeconds).LocalDateTime;
            items.Add(new SystemItem
            {
                Section = "Windows",
                Name = "Дата установки",
                Value = installedAt.ToString("dd.MM.yyyy HH:mm")
            });
        }

        items.Add(new SystemItem
        {
            Section = "Windows",
            Name = "Компьютер",
            Value = Environment.MachineName
        });
    }

    private void AddHardware(List<SystemItem> items)
    {
        using (var cpuKey = OpenKey(RegistryHive.LocalMachine, RegistryView.Registry64, @"HARDWARE\DESCRIPTION\System\CentralProcessor\0"))
        {
            var cpuName = cpuKey?.GetValue("ProcessorNameString") as string;
            var cpuMhz = cpuKey?.GetValue("~MHz");
            if (!string.IsNullOrWhiteSpace(cpuName))
            {
                items.Add(new SystemItem
                {
                    Section = "Железо",
                    Name = "Процессор",
                    Value = cpuMhz is null ? cpuName.Trim() : $"{cpuName.Trim()} · {cpuMhz} МГц"
                });
            }
        }

        items.Add(new SystemItem
        {
            Section = "Железо",
            Name = "Оперативная память",
            Value = $"{GetTotalRamGb():0.#} ГБ"
        });

        using (var biosKey = OpenKey(RegistryHive.LocalMachine, RegistryView.Registry64, @"HARDWARE\DESCRIPTION\System\BIOS"))
        {
            AddBiosValue(items, "Мат. плата", biosKey, "BaseBoardManufacturer", "BaseBoardProduct");
            AddBiosValue(items, "BIOS", biosKey, "BIOSVendor", "BIOSVersion");
            AddBiosValue(items, "Система", biosKey, "SystemManufacturer", "SystemProductName");
        }

        foreach (var gpu in ReadGpuNames())
        {
            items.Add(new SystemItem
            {
                Section = "Железо",
                Name = "Видеокарта",
                Value = gpu
            });
        }
    }

    private static void AddBiosValue(List<SystemItem> items, string name, RegistryKey? key, string firstValue, string secondValue)
    {
        var first = key?.GetValue(firstValue) as string;
        var second = key?.GetValue(secondValue) as string;
        var text = $"{first} {second}".Trim();

        if (!string.IsNullOrWhiteSpace(text))
        {
            items.Add(new SystemItem { Section = "Железо", Name = name, Value = text });
        }
    }

    private IEnumerable<string> ReadGpuNames()
    {
        var names = new List<string>();

        using var classKey = OpenKey(RegistryHive.LocalMachine, RegistryView.Registry64,
            @"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}");

        if (classKey is null)
        {
            return names;
        }

        foreach (var subKeyName in classKey.GetSubKeyNames())
        {
            if (subKeyName.Length != 4 || !int.TryParse(subKeyName, out _))
            {
                continue;
            }

            using var subKey = classKey.OpenSubKey(subKeyName);
            if (subKey?.GetValue("DriverDesc") is string description && !string.IsNullOrWhiteSpace(description))
            {
                names.Add(description);
            }
        }

        return names;
    }

    private void AddDmaDevices(List<SystemItem> items)
    {
        using var pciKey = OpenKey(RegistryHive.LocalMachine, RegistryView.Registry64, @"SYSTEM\CurrentControlSet\Enum\PCI");
        if (pciKey is null)
        {
            return;
        }

        foreach (var deviceId in pciKey.GetSubKeyNames())
        {
            using var deviceKey = pciKey.OpenSubKey(deviceId);
            var description = deviceKey?.GetValue("DeviceDesc") as string;
            if (string.IsNullOrWhiteSpace(description))
            {
                continue;
            }

            if (!DmaKeywords.Any(keyword => description.Contains(keyword, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            items.Add(new SystemItem
            {
                Section = "DMA-устройства",
                Name = deviceId,
                Value = description,
                IsSuspicious = true
            });
        }
    }

    private void AddUsbStorage(List<SystemItem> items)
    {
        using var usbKey = OpenKey(RegistryHive.LocalMachine, RegistryView.Registry64, @"SYSTEM\CurrentControlSet\Enum\USBSTOR");
        if (usbKey is null)
        {
            items.Add(new SystemItem
            {
                Section = "USB-накопители",
                Name = "История",
                Value = "недоступна — нужны права администратора"
            });

            return;
        }

        foreach (var deviceId in usbKey.GetSubKeyNames())
        {
            using var deviceKey = usbKey.OpenSubKey(deviceId);
            var friendlyName = deviceKey?.GetValue("FriendlyName") as string ?? deviceId;

            items.Add(new SystemItem
            {
                Section = "USB-накопители",
                Name = "Устройство",
                Value = friendlyName
            });
        }
    }

    private void AddRecentPrograms(List<SystemItem> items)
    {
        var threshold = DateTime.Today.AddDays(-120);

        foreach (var program in ReadInstalledPrograms())
        {
            if (program.InstallDate is null || program.InstallDate < threshold)
            {
                continue;
            }

            items.Add(new SystemItem
            {
                Section = "Недавно установленные программы",
                Name = program.Name,
                Value = $"установлено {program.InstallDate:dd.MM.yyyy}"
            });
        }
    }

    private void AddMessengers(List<SystemItem> items)
    {
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var roamingAppData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);

        foreach (var folder in MessengerFolders)
        {
            if (Directory.Exists(Path.Combine(localAppData, folder)) || Directory.Exists(Path.Combine(roamingAppData, folder)))
            {
                items.Add(new SystemItem
                {
                    Section = "Мессенджеры",
                    Name = folder,
                    Value = "обнаружен на компьютере"
                });
            }
        }
    }

    private static IEnumerable<(string Name, DateTime? InstallDate)> ReadInstalledPrograms()
    {
        var results = new List<(string Name, DateTime? InstallDate)>();

        var roots = new (RegistryHive Hive, RegistryView View, string Path)[]
        {
            (RegistryHive.LocalMachine, RegistryView.Registry64, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall"),
            (RegistryHive.LocalMachine, RegistryView.Registry32, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall"),
            (RegistryHive.CurrentUser, RegistryView.Registry64, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall")
        };

        foreach (var root in roots)
        {
            RegistryKey? uninstallKey;

            try
            {
                using var baseKey = RegistryKey.OpenBaseKey(root.Hive, root.View);
                uninstallKey = baseKey.OpenSubKey(root.Path);
            }
            catch (Exception exception) when (exception is UnauthorizedAccessException or System.Security.SecurityException or IOException)
            {
                continue;
            }

            if (uninstallKey is null)
            {
                continue;
            }

            using (uninstallKey)
            {
                foreach (var subKeyName in uninstallKey.GetSubKeyNames())
                {
                    using var subKey = uninstallKey.OpenSubKey(subKeyName);
                    if (subKey?.GetValue("DisplayName") is not string displayName || string.IsNullOrWhiteSpace(displayName))
                    {
                        continue;
                    }

                    DateTime? installDate = null;
                    if (subKey.GetValue("InstallDate") is string rawDate
                        && DateTime.TryParseExact(rawDate, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
                    {
                        installDate = parsed;
                    }

                    results.Add((displayName.Trim(), installDate));
                }
            }
        }

        return results;
    }

    private static IEnumerable<SteamAccount> ParseLoginUsers(string filePath)
    {
        var accounts = new List<SteamAccount>();
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        string? currentSteamId = null;

        foreach (var rawLine in File.ReadAllLines(filePath))
        {
            var line = rawLine.Trim();
            if (line.Length == 0 || line.Equals("\"users\"", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (line.StartsWith('{'))
            {
                values.Clear();
                continue;
            }

            if (line.StartsWith('}'))
            {
                if (currentSteamId is not null)
                {
                    accounts.Add(BuildSteamAccount(currentSteamId, values));
                    currentSteamId = null;
                }

                continue;
            }

            var tokens = SplitVdfLine(line);

            if (tokens.Length == 1)
            {
                currentSteamId = tokens[0];
            }
            else if (tokens.Length == 2)
            {
                values[tokens[0]] = tokens[1];
            }
        }

        return accounts;
    }

    private static string[] SplitVdfLine(string line)
    {
        var tokens = new List<string>();
        var builder = new System.Text.StringBuilder();
        var insideQuotes = false;

        foreach (var symbol in line)
        {
            if (symbol == '"')
            {
                if (insideQuotes)
                {
                    tokens.Add(builder.ToString());
                    builder.Clear();
                }

                insideQuotes = !insideQuotes;
                continue;
            }

            if (insideQuotes)
            {
                builder.Append(symbol);
            }
        }

        return tokens.ToArray();
    }

    private static SteamAccount BuildSteamAccount(string steamId, Dictionary<string, string> values)
    {
        values.TryGetValue("PersonaName", out var personaName);
        values.TryGetValue("AccountName", out var accountName);
        values.TryGetValue("Timestamp", out var timestamp);

        var lastLoginText = "—";
        if (long.TryParse(timestamp, out var unixSeconds) && unixSeconds > 0)
        {
            lastLoginText = DateTimeOffset.FromUnixTimeSeconds(unixSeconds).LocalDateTime.ToString("dd.MM.yyyy HH:mm");
        }

        return new SteamAccount
        {
            SteamId = steamId,
            PersonaName = string.IsNullOrWhiteSpace(personaName) ? steamId : personaName!,
            AccountName = accountName ?? string.Empty,
            LastLoginText = lastLoginText,
            AllowAutoLogin = values.TryGetValue("AllowAutoLogin", out var autoLogin) && autoLogin == "1",
            RememberPassword = values.TryGetValue("RememberPassword", out var remember) && remember == "1"
        };
    }

    private static double GetTotalRamGb()
    {
        var status = new MemoryStatusEx();
        return GlobalMemoryStatusEx(status)
            ? status.TotalPhys / 1024.0 / 1024.0 / 1024.0
            : 0;
    }

    private RegistryKey? OpenKey(RegistryHive hive, RegistryView view, string path)
    {
        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(hive, view);
            return baseKey.OpenSubKey(path);
        }
        catch (Exception exception) when (exception is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
            logger.Warning($"Реестр недоступен: {path} ({exception.Message})");
            return null;
        }
    }

    private static string? ReadRegistryString(RegistryHive hive, RegistryView view, string path, string valueName)
    {
        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(hive, view);
            using var key = baseKey.OpenSubKey(path);
            return key?.GetValue(valueName) as string;
        }
        catch (Exception exception) when (exception is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
            return null;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private sealed class MemoryStatusEx
    {
        public uint Length = (uint)Marshal.SizeOf(typeof(MemoryStatusEx));
        public uint MemoryLoad;
        public ulong TotalPhys;
        public ulong AvailPhys;
        public ulong TotalPageFile;
        public ulong AvailPageFile;
        public ulong TotalVirtual;
        public ulong AvailVirtual;
        public ulong AvailExtendedVirtual;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalMemoryStatusEx([In, Out] MemoryStatusEx buffer);
}
