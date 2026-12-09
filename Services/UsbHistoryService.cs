using System.Security;
using Microsoft.Win32;
using PcChecker.Models;

namespace PcChecker.Services;

public sealed class UsbHistoryService
{
    private const string UsbStorPath = @"SYSTEM\CurrentControlSet\Enum\USBSTOR";
    private const string PropertiesPath = @"Properties\{83da6326-97a6-4088-9453-a1923f573b29}";
    private const string InstallDateId = "0064";
    private const string LastArrivalId = "0066";
    private const string LastRemovalId = "0067";

    private readonly AppLogger logger;

    public UsbHistoryService(AppLogger logger) => this.logger = logger;

    public IReadOnlyList<UsbDeviceEntry> Scan()
    {
        var entries = new List<UsbDeviceEntry>();

        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
            using var usbStor = baseKey.OpenSubKey(UsbStorPath);

            if (usbStor is null)
            {
                logger.Warning("Раздел реестра USBSTOR недоступен.");
                return entries;
            }

            foreach (var typeName in usbStor.GetSubKeyNames())
            {
                using var typeKey = usbStor.OpenSubKey(typeName);

                if (typeKey is null)
                {
                    continue;
                }

                foreach (var instanceName in typeKey.GetSubKeyNames())
                {
                    using var instanceKey = typeKey.OpenSubKey(instanceName);

                    if (instanceKey is null)
                    {
                        continue;
                    }

                    var friendlyName = instanceKey.GetValue("FriendlyName") as string;
                    var name = string.IsNullOrWhiteSpace(friendlyName) ? Humanize(typeName) : friendlyName!;
                    var connected = ReadDate(instanceKey, LastArrivalId) ?? ReadDate(instanceKey, InstallDateId);
                    var removed = ReadDate(instanceKey, LastRemovalId);
                    var marker = SuspicionRules.FindStrongMarker(name) ?? SuspicionRules.FindStrongMarker(instanceName);

                    entries.Add(new UsbDeviceEntry
                    {
                        Name = name,
                        Serial = instanceName,
                        ConnectedAt = connected,
                        RemovedAt = removed,
                        IsSuspicious = marker is not null,
                        Marker = marker
                    });
                }
            }
        }
        catch (SecurityException exception)
        {
            logger.Warning($"Нет доступа к истории USB: {exception.Message}");
        }
        catch (UnauthorizedAccessException exception)
        {
            logger.Warning($"Нет доступа к истории USB: {exception.Message}");
        }
        catch (IOException exception)
        {
            logger.Warning($"Не удалось прочитать историю USB: {exception.Message}");
        }

        return entries
            .OrderByDescending(entry => entry.ConnectedAt ?? DateTime.MinValue)
            .ToList();
    }

    private static DateTime? ReadDate(RegistryKey instanceKey, string propertyId)
    {
        try
        {
            using var key = instanceKey.OpenSubKey(PropertiesPath + "\\" + propertyId);

            if (key?.GetValue(null) is byte[] { Length: >= 8 } raw)
            {
                var fileTime = BitConverter.ToInt64(raw, 0);

                if (fileTime > 0)
                {
                    return DateTime.FromFileTimeUtc(fileTime).ToLocalTime();
                }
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
        catch (ArgumentOutOfRangeException)
        {
        }

        return null;
    }

    private static string Humanize(string deviceTypeName)
    {
        var parts = deviceTypeName.Split('&');
        var vendor = parts.FirstOrDefault(part => part.StartsWith("Ven_", StringComparison.OrdinalIgnoreCase))?[4..];
        var product = parts.FirstOrDefault(part => part.StartsWith("Prod_", StringComparison.OrdinalIgnoreCase))?[5..];
        var text = string.Join(" ", new[] { vendor, product }.Where(value => !string.IsNullOrWhiteSpace(value)));

        return string.IsNullOrWhiteSpace(text)
            ? deviceTypeName.Replace('_', ' ')
            : text!.Replace('_', ' ');
    }
}
