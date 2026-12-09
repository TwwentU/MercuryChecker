using System.Text.Json;
using PcChecker.Models;

namespace PcChecker.Services;

public sealed class BrowserProfileLocator
{
    private static readonly string[] IgnoredDirectories =
    {
        "Crashpad", "ShaderCache", "GrShaderCache", "GraphiteDawnCache", "BrowserMetrics",
        "SwReporter", "Installer", "Temp", "SetupMetrics", "Safe Browsing", "component_crx_cache",
        "Extensions", "FileTypePolicies", "MEIPreload", "OptimizationHints", "OriginTrials",
        "SSLErrorAssistant", "SafetyTips", "Subresource Filter", "WidevineCdm", "ZxcvbnData",
        "hyphen-data", "pnacl", "Snapshots", "Network", "Service Worker", "GPUCache",
        "DawnGraphiteCache", "DawnWebGPUCache", "segmentation_platform", "optimization_guide_model_store"
    };

    private readonly AppLogger logger;

    public BrowserProfileLocator(AppLogger logger) => this.logger = logger;

    public IReadOnlyList<BrowserProfile> FindProfiles()
    {
        var profiles = new List<BrowserProfile>();
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);

        AddChromiumProfiles(profiles, "Google Chrome", Path.Combine(local, "Google", "Chrome", "User Data"));
        AddChromiumProfiles(profiles, "Google Chrome Beta", Path.Combine(local, "Google", "Chrome Beta", "User Data"));
        AddChromiumProfiles(profiles, "Google Chrome Dev", Path.Combine(local, "Google", "Chrome Dev", "User Data"));
        AddChromiumProfiles(profiles, "Microsoft Edge", Path.Combine(local, "Microsoft", "Edge", "User Data"));
        AddChromiumProfiles(profiles, "Microsoft Edge Beta", Path.Combine(local, "Microsoft", "Edge Beta", "User Data"));
        AddChromiumProfiles(profiles, "Brave", Path.Combine(local, "BraveSoftware", "Brave-Browser", "User Data"));
        AddChromiumProfiles(profiles, "Vivaldi", Path.Combine(local, "Vivaldi", "User Data"));
        AddChromiumProfiles(profiles, "Yandex Browser", Path.Combine(local, "Yandex", "YandexBrowser", "User Data"));
        AddChromiumProfiles(profiles, "Chromium", Path.Combine(local, "Chromium", "User Data"));
        AddChromiumProfiles(profiles, "Opera", Path.Combine(roaming, "Opera Software", "Opera Stable"));
        AddChromiumProfiles(profiles, "Opera", Path.Combine(local, "Opera Software", "Opera Stable"));
        AddChromiumProfiles(profiles, "Opera GX", Path.Combine(roaming, "Opera Software", "Opera GX Stable"));
        AddChromiumProfiles(profiles, "Opera GX", Path.Combine(local, "Opera Software", "Opera GX Stable"));

        AddFirefoxProfiles(profiles, Path.Combine(roaming, "Mozilla", "Firefox", "Profiles"));
        AddFirefoxProfiles(profiles, Path.Combine(local, "Mozilla", "Firefox", "Profiles"));

        var result = profiles
            .GroupBy(profile => profile.HistoryPath, StringComparer.OrdinalIgnoreCase)
            .Select(group => group.First())
            .ToList();

        logger.Info($"Найдено профилей браузеров: {result.Count}.");
        return result;
    }

    private void AddChromiumProfiles(List<BrowserProfile> profiles, string browserName, string userDataDirectory)
    {
        if (!Directory.Exists(userDataDirectory))
        {
            return;
        }

        var candidates = new List<string> { userDataDirectory };

        foreach (var directory in SafeGetDirectories(userDataDirectory))
        {
            if (!IsIgnored(Path.GetFileName(directory)))
            {
                candidates.Add(directory);
            }
        }

        foreach (var candidate in candidates)
        {
            var historyPath = Path.Combine(candidate, "History");
            var bookmarksPath = Path.Combine(candidate, "Bookmarks");
            var hasHistory = File.Exists(historyPath);
            var hasBookmarks = File.Exists(bookmarksPath);

            if (!hasHistory && !hasBookmarks)
            {
                continue;
            }

            var profileName = candidate == userDataDirectory
                ? "Основной профиль"
                : ReadChromiumProfileName(candidate) ?? HumanizeProfileFolder(Path.GetFileName(candidate));

            profiles.Add(new BrowserProfile
            {
                Browser = browserName,
                ProfileName = profileName,
                HistoryPath = hasHistory ? historyPath : string.Empty,
                BookmarksPath = hasBookmarks ? bookmarksPath : null,
                Engine = BrowserEngine.Chromium
            });
        }
    }

    private static bool IsIgnored(string directoryName)
        => IgnoredDirectories.Any(name => string.Equals(name, directoryName, StringComparison.OrdinalIgnoreCase));

    private static string HumanizeProfileFolder(string folderName)
    {
        if (string.Equals(folderName, "Default", StringComparison.OrdinalIgnoreCase))
        {
            return "Основной профиль";
        }

        if (folderName.StartsWith("Profile ", StringComparison.OrdinalIgnoreCase))
        {
            return "Профиль " + folderName["Profile ".Length..].Trim();
        }

        return folderName;
    }

    private string? ReadChromiumProfileName(string profileDirectory)
    {
        try
        {
            var preferencesPath = Path.Combine(profileDirectory, "Preferences");
            if (!File.Exists(preferencesPath))
            {
                return null;
            }

            using var stream = new FileStream(
                preferencesPath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete);
            using var document = JsonDocument.Parse(stream);

            if (!document.RootElement.TryGetProperty("profile", out var profile))
            {
                return null;
            }

            if (!profile.TryGetProperty("name", out var nameElement))
            {
                return null;
            }

            var name = nameElement.GetString();
            return string.IsNullOrWhiteSpace(name) ? null : name.Trim();
        }
        catch (Exception exception) when (exception is JsonException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private void AddFirefoxProfiles(List<BrowserProfile> profiles, string profilesDirectory)
    {
        if (!Directory.Exists(profilesDirectory))
        {
            return;
        }

        foreach (var directory in SafeGetDirectories(profilesDirectory))
        {
            var placesPath = Path.Combine(directory, "places.sqlite");
            if (!File.Exists(placesPath))
            {
                continue;
            }

            profiles.Add(new BrowserProfile
            {
                Browser = "Mozilla Firefox",
                ProfileName = HumanizeFirefoxFolder(Path.GetFileName(directory)),
                HistoryPath = placesPath,
                BookmarksPath = placesPath,
                Engine = BrowserEngine.Firefox
            });
        }
    }

    private static string HumanizeFirefoxFolder(string folderName)
    {
        var separator = folderName.IndexOf('.');
        return separator > 0 ? folderName[(separator + 1)..] : folderName;
    }

    private IEnumerable<string> SafeGetDirectories(string directoryPath)
    {
        try
        {
            return Directory.GetDirectories(directoryPath);
        }
        catch (UnauthorizedAccessException exception)
        {
            logger.Warning($"Нет доступа к каталогу {directoryPath}: {exception.Message}");
            return Array.Empty<string>();
        }
        catch (IOException exception)
        {
            logger.Warning($"Не удалось прочитать каталог {directoryPath}: {exception.Message}");
            return Array.Empty<string>();
        }
    }
}
