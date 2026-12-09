namespace PcChecker.Models;

public sealed class UsbDeviceEntry
{
    public required string Name { get; init; }

    public string? Serial { get; init; }

    public DateTime? ConnectedAt { get; init; }

    public DateTime? RemovedAt { get; init; }

    public bool IsSuspicious { get; init; }

    public string? Marker { get; init; }

    public string ConnectedText => ConnectedAt?.ToString("dd.MM.yyyy HH:mm") ?? "—";

    public string RemovedText => RemovedAt?.ToString("dd.MM.yyyy HH:mm") ?? "—";

    public string SerialText => string.IsNullOrWhiteSpace(Serial) ? "—" : Serial!;

    public string MarkerText => string.IsNullOrWhiteSpace(Marker) ? "—" : Marker!;

    public string StatusText => IsSuspicious ? "Проверить" : "Обычное";

    public string UsageText => ConnectedAt is null && RemovedAt is null
        ? "нет данных"
        : RemovedAt is not null && ConnectedAt is not null && RemovedAt >= ConnectedAt
            ? "извлечено"
            : RemovedAt is null
                ? "подключалось"
                : "подключалось";
}
