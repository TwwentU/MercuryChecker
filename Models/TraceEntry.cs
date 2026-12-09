namespace PcChecker.Models;

public sealed class TraceEntry
{
    public required string Kind { get; init; }

    public required string Target { get; init; }

    public string? FullPath { get; init; }

    public DateTime? Timestamp { get; init; }

    public long SizeBytes { get; init; }

    public bool IsSuspicious { get; init; }

    public bool FileMissing { get; init; }

    public string? Marker { get; init; }

    public string TimestampText => Timestamp?.ToString("dd.MM.yyyy HH:mm:ss") ?? "—";

    public string ExistsText => FileMissing ? "удалена" : "есть";

    public string StatusText => FileMissing ? "Удалена" : IsSuspicious ? "Проверить" : "Обычный";

    public string MarkerText => string.IsNullOrWhiteSpace(Marker) ? "—" : Marker!;

    public string PathText => string.IsNullOrWhiteSpace(FullPath) ? Target : FullPath!;

    public string SizeText => SizeBytes <= 0
        ? "—"
        : SizeBytes < 1024
            ? $"{SizeBytes} Б"
            : SizeBytes < 1024 * 1024
                ? $"{SizeBytes / 1024.0:0.#} КБ"
                : $"{SizeBytes / (1024.0 * 1024.0):0.##} МБ";
}
