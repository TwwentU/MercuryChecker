namespace PcChecker.Models;

public sealed class ProcessFinding
{
    public required string Name { get; init; }

    public string Reason { get; init; } = string.Empty;

    public int ProcessId { get; init; }

    public string? ExecutablePath { get; init; }

    public string? Company { get; init; }

    public string? Description { get; init; }

    public string? StartedText { get; init; }

    public bool IsSuspicious { get; init; }

    public bool HasPath => !string.IsNullOrWhiteSpace(ExecutablePath);

    public string PathText => HasPath ? ExecutablePath! : "путь недоступен";

    public string CompanyText => string.IsNullOrWhiteSpace(Company) ? "—" : Company!;

    public string StatusText => IsSuspicious ? "Подозрительно" : "Обычный";

    public string ReasonText => string.IsNullOrWhiteSpace(Reason) ? "—" : Reason;
}
