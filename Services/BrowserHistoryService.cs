using Microsoft.Data.Sqlite;
using PcChecker.Models;

namespace PcChecker.Services;

public sealed class BrowserHistoryService
{
    private const int MaxRowsPerProfile = 5000;

    private const string ChromiumQuery =
        "SELECT url, title, last_visit_time FROM urls WHERE last_visit_time > 0 ORDER BY last_visit_time DESC LIMIT $limit";

    private const string FirefoxQuery =
        "SELECT url, title, last_visit_date FROM moz_places WHERE last_visit_date IS NOT NULL ORDER BY last_visit_date DESC LIMIT $limit";

    private readonly AppLogger logger;

    public BrowserHistoryService(AppLogger logger) => this.logger = logger;

    public Task<IReadOnlyList<BrowserVisit>> ReadAsync(IReadOnlyList<BrowserProfile> profiles, CancellationToken token)
    {
        return Task.Run<IReadOnlyList<BrowserVisit>>(() =>
        {
            var visits = new List<BrowserVisit>();

            foreach (var profile in profiles)
            {
                token.ThrowIfCancellationRequested();

                if (!File.Exists(profile.HistoryPath))
                {
                    continue;
                }

                try
                {
                    var profileVisits = ReadProfile(profile, token);
                    visits.AddRange(profileVisits);
                    logger.Info($"История {profile.DisplayName} прочитана, записей: {profileVisits.Count}.");
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception exception) when (exception is SqliteException or IOException or UnauthorizedAccessException)
                {
                    logger.Warning($"Не удалось прочитать историю {profile.DisplayName}: {exception.Message}");
                }
            }

            return visits.OrderByDescending(visit => visit.VisitedAt).ToList();
        }, token);
    }

    private List<BrowserVisit> ReadProfile(BrowserProfile profile, CancellationToken token)
    {
        var tempPath = SharedFileCopier.CopyToTemp(profile.HistoryPath);

        try
        {
            using var connection = new SqliteConnection($"Data Source={tempPath};Pooling=False");
            connection.Open();

            using (var pragma = connection.CreateCommand())
            {
                pragma.CommandText = "PRAGMA busy_timeout = 5000;";
                pragma.ExecuteNonQuery();
            }

            using var command = connection.CreateCommand();
            command.CommandText = profile.Engine == BrowserEngine.Firefox ? FirefoxQuery : ChromiumQuery;
            command.CommandTimeout = 25;
            command.Parameters.AddWithValue("$limit", MaxRowsPerProfile);

            using var reader = command.ExecuteReader();
            var visits = new List<BrowserVisit>();

            while (reader.Read())
            {
                token.ThrowIfCancellationRequested();

                var url = reader.IsDBNull(0) ? string.Empty : reader.GetString(0);
                if (url.Length == 0)
                {
                    continue;
                }

                var title = reader.IsDBNull(1) ? null : reader.GetString(1);
                var timestamp = reader.IsDBNull(2) ? (long?)null : reader.GetInt64(2);

                visits.Add(new BrowserVisit
                {
                    Browser = profile.Browser,
                    Profile = profile.ProfileName,
                    Url = url,
                    Title = title,
                    VisitedAt = ConvertTimestamp(timestamp, profile.Engine),
                    MatchedKeyword = SuspicionRules.FindBrowserKeyword($"{url} {title}")
                });
            }

            return visits;
        }
        finally
        {
            SharedFileCopier.CleanUp(tempPath);
        }
    }

    private static DateTime? ConvertTimestamp(long? value, BrowserEngine engine)
    {
        if (value is null or <= 0)
        {
            return null;
        }

        try
        {
            return engine == BrowserEngine.Firefox
                ? DateTimeOffset.FromUnixTimeMilliseconds(value.Value / 1000).LocalDateTime
                : DateTime.FromFileTimeUtc(value.Value * 10).ToLocalTime();
        }
        catch (ArgumentOutOfRangeException)
        {
            return null;
        }
    }
}
