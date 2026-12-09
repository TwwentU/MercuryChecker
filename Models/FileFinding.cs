namespace PcChecker.Models;

public enum FindingSeverity
{
    Info,
    Suspicious,
    Critical
}

public sealed class FileFinding
{
    public required string FullPath { get; init; }

    public required string FileName { get; init; }

    public required string Category { get; init; }

    public required string Reason { get; init; }

    public FindingSeverity Severity { get; init; } = FindingSeverity.Suspicious;

    public int RiskScore { get; init; }

    public long SizeBytes { get; init; }

    public DateTime? LastWriteTime { get; init; }

    public string SeverityText => Severity switch
    {
        FindingSeverity.Critical => "Высокий риск",
        FindingSeverity.Suspicious => "Проверить",
        _ => "Инфо"
    };

    public string RiskText => RiskScore > 0 ? $"{RiskScore}%" : "—";

    public string SizeText => SizeBytes switch
    {
        < 1024 => $"{SizeBytes} Б",
        < 1024 * 1024 => $"{SizeBytes / 1024.0:0.#} КБ",
        _ => $"{SizeBytes / (1024.0 * 1024.0):0.##} МБ"
    };

    public string LastWriteText => LastWriteTime?.ToString("dd.MM.yyyy HH:mm") ?? "—";
}
