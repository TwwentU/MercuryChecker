namespace PcChecker.Models;

public sealed class SteamAccount
{
    public required string SteamId { get; init; }

    public required string PersonaName { get; init; }

    public string AccountName { get; init; } = string.Empty;

    public string LastLoginText { get; init; } = "—";

    public bool AllowAutoLogin { get; init; }

    public bool RememberPassword { get; init; }

    public string ProfileUrl => $"https://steamcommunity.com/profiles/{SteamId}";

    public string AutoLoginText => AllowAutoLogin ? "да" : "нет";

    public string RememberText => RememberPassword ? "да" : "нет";
}
