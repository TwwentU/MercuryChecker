namespace PcChecker.Models;

public sealed class BrowserProfile
{
    public required string Browser { get; init; }

    public required string ProfileName { get; init; }

    public required string HistoryPath { get; init; }

    public string? BookmarksPath { get; init; }

    public BrowserEngine Engine { get; init; }

    public string DisplayName => $"{Browser} — {ProfileName}";
}
