namespace PcChecker.Models;

public sealed class BrowserVisit
{
    public required string Browser { get; init; }

    public required string Profile { get; init; }

    public required string Url { get; init; }

    public string? Title { get; init; }

    public DateTime? VisitedAt { get; init; }

    public string? MatchedKeyword { get; init; }

    public bool IsSuspicious => MatchedKeyword is not null;

    public string TitleText => string.IsNullOrWhiteSpace(Title) ? "—" : Title!;

    public string VisitedText => VisitedAt?.ToString("dd.MM.yyyy HH:mm") ?? "—";

    public string KeywordText => MatchedKeyword ?? "—";

    public string HostText
    {
        get
        {
            if (Uri.TryCreate(Url, UriKind.Absolute, out var uri) && !string.IsNullOrWhiteSpace(uri.Host))
            {
                return uri.Host;
            }

            return Url;
        }
    }
}
