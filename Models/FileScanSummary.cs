namespace PcChecker.Models;

public sealed class FileScanSummary
{
    public FileScanSummary(IReadOnlyList<FileFinding> findings, int filesScanned, TimeSpan duration)
    {
        Findings = findings;
        FilesScanned = filesScanned;
        Duration = duration;
    }

    public IReadOnlyList<FileFinding> Findings { get; }

    public int FilesScanned { get; }

    public TimeSpan Duration { get; }
}
