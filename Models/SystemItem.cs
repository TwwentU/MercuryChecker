namespace PcChecker.Models;

public sealed class SystemItem
{
    public required string Section { get; init; }

    public required string Name { get; init; }

    public required string Value { get; init; }

    public bool IsSuspicious { get; init; }

    public string StatusText => IsSuspicious ? "Внимание" : string.Empty;
}
