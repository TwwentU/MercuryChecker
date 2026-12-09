namespace PcChecker.Models;

public sealed class ScanProgress
{
    public string Stage { get; init; } = string.Empty;

    public string CurrentItem { get; init; } = string.Empty;

    public int FilesScanned { get; init; }

    public int Findings { get; init; }
}
