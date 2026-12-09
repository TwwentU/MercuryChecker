namespace PcChecker.Models;

public sealed class InjectionFinding
{
    public required string ProcessName { get; init; }

    public required string ModuleName { get; init; }

    public required string ModulePath { get; init; }

    public string? Company { get; init; }

    public bool IsSigned { get; init; }

    public bool IsSuspicious { get; init; }

    public string Reason { get; init; } = string.Empty;

    public long SizeBytes { get; init; }

    public string CompanyText => string.IsNullOrWhiteSpace(Company) ? "—" : Company!;

    public string SignatureText => IsSigned ? "подписан" : "без подписи";

    public string StatusText => IsSuspicious ? "Подозрительно" : "Обычный";

    public string ReasonText => string.IsNullOrWhiteSpace(Reason) ? "—" : Reason;

    public string SizeText => SizeBytes switch
    {
        <= 0 => "—",
        < 1024 => $"{SizeBytes} Б",
        < 1024 * 1024 => $"{SizeBytes / 1024.0:0.#} КБ",
        _ => $"{SizeBytes / (1024.0 * 1024.0):0.##} МБ"
    };
}
