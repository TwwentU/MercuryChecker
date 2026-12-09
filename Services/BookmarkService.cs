using System.Text.Json;
using Microsoft.Data.Sqlite;
using PcChecker.Models;

namespace PcChecker.Services;

public sealed class BookmarkService
{
    private const string FirefoxQuery =
        "SELECT b.title, p.url, b.dateAdded FROM moz_bookmarks b JOIN moz_places p ON p.id = b.fk WHERE b.type = 1 AND p.url IS NOT NULL";

    private readonly AppLogger logger;

    public BookmarkService(AppLogger logger) => this.logger = logger;

    public Task<IReadOnlyList<BookmarkEntry>> ReadAsync(IReadOnlyList<BrowserProfile> profiles, CancellationToken token)
    {
        return Task.Run<IReadOnlyList<BookmarkEntry>>(() =>
        {
            var entries = new List<BookmarkEntry>();

            foreach (var profile in profiles)
            {
                token.ThrowIfCancellationRequested();

                if (string.IsNullOrWhiteSpace(profile.BookmarksPath) || !File.Exists(profile.BookmarksPath))
                {
                    continue;
                }

                try
                {
                    entries.AddRange(profile.Engine == BrowserEngine.Firefox
                        ? ReadFirefoxBookmarks(profile, token)
                        : ReadChromiumBookmarks(profile, token));

                    logger.Info($"Закладки {profile.DisplayName} прочитаны.");
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception exception) when (exception is JsonException or SqliteException or IOException or UnauthorizedAccessException)
                {
                    logger.Warning($"Не удалось прочитать закладки {profile.DisplayName}: {exception.Message}");
                }
            }

            return entries;
        }, token);
    }

    private List<BookmarkEntry> ReadChromiumBookmarks(BrowserProfile profile, CancellationToken token)
    {
        var entries = new List<BookmarkEntry>();
        var tempPath = SharedFileCopier.CopyToTemp(profile.BookmarksPath!);

        try
        {
            using var stream = new FileStream(tempPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var document = JsonDocument.Parse(stream);

            if (!document.RootElement.TryGetProperty("roots", out var roots))
            {
                return entries;
            }

            foreach (var root in roots.EnumerateObject())
            {
                CollectChromiumNodes(root.Value, root.Name, profile, entries, token);
            }
        }
        finally
        {
            SharedFileCopier.CleanUp(tempPath);
        }

        return entries;
    }

    private void CollectChromiumNodes(
        JsonElement node,
        string folderName,
        BrowserProfile profile,
        List<BookmarkEntry> entries,
        CancellationToken token)
    {
        token.ThrowIfCancellationRequested();

        if (node.ValueKind != JsonValueKind.Object)
        {
            return;
        }

        var type = node.TryGetProperty("type", out var typeElement) ? typeElement.GetString() : null;
        var name = node.TryGetProperty("name", out var nameElement) ? nameElement.GetString() : null;

        if (type == "url" && node.TryGetProperty("url", out var urlElement))
        {
            var url = urlElement.GetString() ?? string.Empty;

            entries.Add(new BookmarkEntry
            {
                Browser = profile.Browser,
                Profile = profile.ProfileName,
                Title = name,
                Url = url,
                Folder = folderName,
                AddedAt = ConvertChromiumDate(node),
                MatchedKeyword = SuspicionRules.FindBrowserKeyword($"{name} {url}")
            });

            return;
        }

        if (!node.TryGetProperty("children", out var children) || children.ValueKind != JsonValueKind.Array)
        {
            return;
        }

        var childFolder = type == "folder" && !string.IsNullOrWhiteSpace(name) ? name! : folderName;

        foreach (var child in children.EnumerateArray())
        {
            CollectChromiumNodes(child, childFolder, profile, entries, token);
        }
    }

    private static DateTime? ConvertChromiumDate(JsonElement node)
    {
        if (!node.TryGetProperty("date_added", out var element))
        {
            return null;
        }

        var raw = element.ValueKind == JsonValueKind.String ? element.GetString() : element.ToString();
        if (!long.TryParse(raw, out var microseconds) || microseconds <= 0)
        {
            return null;
        }

        try
        {
            return DateTime.FromFileTimeUtc(microseconds * 10).ToLocalTime();
        }
        catch (ArgumentOutOfRangeException)
        {
            return null;
        }
    }

    private List<BookmarkEntry> ReadFirefoxBookmarks(BrowserProfile profile, CancellationToken token)
    {
        var entries = new List<BookmarkEntry>();
        var tempPath = SharedFileCopier.CopyToTemp(profile.BookmarksPath!);

        try
        {
            using var connection = new SqliteConnection($"Data Source={tempPath};Pooling=False");
            connection.Open();

            using var command = connection.CreateCommand();
            command.CommandText = FirefoxQuery;

            using var reader = command.ExecuteReader();

            while (reader.Read())
            {
                token.ThrowIfCancellationRequested();

                var title = reader.IsDBNull(0) ? null : reader.GetString(0);
                var url = reader.IsDBNull(1) ? string.Empty : reader.GetString(1);
                if (url.Length == 0)
                {
                    continue;
                }

                var addedAt = reader.IsDBNull(2) ? (long?)null : reader.GetInt64(2);

                entries.Add(new BookmarkEntry
                {
                    Browser = profile.Browser,
                    Profile = profile.ProfileName,
                    Title = title,
                    Url = url,
                    Folder = "Firefox",
                    AddedAt = ConvertFirefoxDate(addedAt),
                    MatchedKeyword = SuspicionRules.FindBrowserKeyword($"{title} {url}")
                });
            }
        }
        finally
        {
            SharedFileCopier.CleanUp(tempPath);
        }

        return entries;
    }

    private static DateTime? ConvertFirefoxDate(long? microseconds)
    {
        if (microseconds is null or <= 0)
        {
            return null;
        }

        try
        {
            return DateTimeOffset.FromUnixTimeMilliseconds(microseconds.Value / 1000).LocalDateTime;
        }
        catch (ArgumentOutOfRangeException)
        {
            return null;
        }
    }
}
