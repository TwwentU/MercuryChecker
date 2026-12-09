namespace PcChecker.Models;

public sealed class ScanReport
{
    public DateTime GeneratedAt { get; init; }

    public string MachineName { get; init; } = string.Empty;

    public string UserName { get; init; } = string.Empty;

    public string ApplicationVersion { get; init; } = string.Empty;

    public IReadOnlyList<string> ScannedRoots { get; init; } = Array.Empty<string>();

    public IReadOnlyList<FileFinding> Files { get; init; } = Array.Empty<FileFinding>();

    public IReadOnlyList<ProcessFinding> Processes { get; init; } = Array.Empty<ProcessFinding>();

    public IReadOnlyList<BrowserVisit> HistoryMatches { get; init; } = Array.Empty<BrowserVisit>();

    public IReadOnlyList<BookmarkEntry> BookmarkMatches { get; init; } = Array.Empty<BookmarkEntry>();

    public IReadOnlyList<InjectionFinding> Injections { get; init; } = Array.Empty<InjectionFinding>();

    public IReadOnlyList<TraceEntry> Traces { get; init; } = Array.Empty<TraceEntry>();

    public IReadOnlyList<UsbDeviceEntry> UsbDevices { get; init; } = Array.Empty<UsbDeviceEntry>();
}
