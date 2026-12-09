namespace PcChecker.Services;

public sealed class ContentSuspicion
{
    public static ContentSuspicion Empty { get; } = new();

    public int Score { get; init; }

    public IReadOnlyList<string> Markers { get; init; } = Array.Empty<string>();

    public bool HasMarkers => Markers.Count > 0;

    public string MarkerText => string.Join(", ", Markers);
}

public static class SuspicionRules
{
    private static readonly string[] StrongMarkers =
    {
        "aimbot", "wallhack", "triggerbot", "silentaim", "silent aim",
        "modmenu", "mod menu", "mod-menu", "cheatengine", "cheat engine", "cheat-engine",
        "antivanish", "anti vanish", "noclip", "no clip", "godmode", "god mode",
        "autofarm", "auto farm", "moneydrop", "money drop", "hwidspoofer", "hwid spoofer",
        "luaexecutor", "lua executor", "rage cheat", "ragemp cheat",
        "susano", "susanoo", "eulen", "nixware", "fatality", "primordial", "aimware",
        "neverlose", "gamesense", "onetap", "legendware",
        "choco menu", "panic menu", "nebula menu", "nightmare menu", "atlas menu", "phantom menu"
    };

    private static readonly string[] MediumMarkers =
    {
        "cheat", "hack", "inject", "bypass", "trainer", "vanish", "spoofer", "exploit", "dupe"
    };

    private static readonly string[] LegitNameTokens =
    {
        "anticheat", "anti-cheat", "nocheat", "no-cheat",
        "ragemp", "rage mp", "ragemplugin", "rageplugin",
        "majestic", "gta5rp", "gta5-rp", "citizenfx", "fivem",
        "scripthook", "script hook", "shv", "cef", "cefsharp", "libcef",
        "dotnet", "coreclr", "hostfxr", "hostpolicy", "mono", "newtonsoft",
        "bootstrap", "launcher", "updater", "patcher", "installer",
        "vcruntime", "msvcp", "d3dcompiler", "widevine"
    };

    private static readonly string[] LegitPathTokens =
    {
        "\\ragemp", "\\client_resources", "\\clientresources", "\\ragempdotnet",
        "\\majestic", "\\citizenfx", "\\fivem", "\\cef", "\\bootstrap",
        "\\dotnet", "\\runtime", "\\gamemode", "\\server-files", "\\serverfiles"
    };

    private static readonly string[] TextExtensions =
    {
        ".lua", ".cs", ".js", ".vb", ".ini", ".cfg", ".json", ".xml", ".txt",
        ".yml", ".yaml", ".sql", ".py", ".bat", ".cmd", ".ps1", ".md"
    };

    public static IReadOnlyList<string> FileNameKeywords => StrongMarkers;

    public static IReadOnlyList<string> FolderNameKeywords => StrongMarkers;

    public static IReadOnlyList<string> ContentKeywords => StrongMarkers;

    public static IReadOnlyList<string> ProcessNameKeywords => StrongMarkers;

    public static IReadOnlyList<string> BrowserKeywordList => BrowserKeywords;

    private static readonly string[] BrowserKeywords =
    {
        "aimbot", "wallhack", "triggerbot", "modmenu", "mod-menu", "cheat engine",
        "cheatengine", "spoofer", "antivanish", "noclip", "godmode",
        "moneydrop", "money drop", "lua menu", "ragemp cheat", "gta5rp cheat"
    };

    public static string? FindKeyword(string? text, IReadOnlyList<string> keywords)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        foreach (var keyword in keywords)
        {
            if (ContainsToken(text, keyword))
            {
                return keyword;
            }
        }

        return null;
    }

    public static string? FindStrongMarker(string? text) => FindKeyword(text, StrongMarkers);

    public static string? FindMediumMarker(string? text) => FindKeyword(text, MediumMarkers);

    public static bool IsKnownLegitFileName(string? fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName))
        {
            return false;
        }

        var name = Path.GetFileNameWithoutExtension(fileName);

        foreach (var token in LegitNameTokens)
        {
            if (name.Contains(token, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    public static bool IsKnownGameLayout(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        var normalized = path.Replace('/', '\\').ToLowerInvariant();

        foreach (var token in LegitPathTokens)
        {
            if (normalized.Contains(token, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    public static bool IsTextScannable(string? extension)
    {
        if (string.IsNullOrWhiteSpace(extension))
        {
            return false;
        }

        foreach (var item in TextExtensions)
        {
            if (string.Equals(item, extension, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    public static ContentSuspicion InspectText(string? text, bool allowMediumMarkers = true)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return ContentSuspicion.Empty;
        }

        var markers = new List<string>();
        var score = 0;

        foreach (var marker in StrongMarkers)
        {
            if (!ContainsToken(text, marker))
            {
                continue;
            }

            markers.Add(marker);
            score += 45;
        }

        if (allowMediumMarkers)
        {
            var mediumHits = 0;

            foreach (var marker in MediumMarkers)
            {
                if (!ContainsToken(text, marker))
                {
                    continue;
                }

                markers.Add(marker);
                mediumHits++;
                score += 14;
            }

            if (mediumHits == 1)
            {
                score -= 6;
            }
        }

        if (markers.Count == 0)
        {
            return ContentSuspicion.Empty;
        }

        return new ContentSuspicion
        {
            Score = Math.Clamp(score, 0, 100),
            Markers = markers
        };
    }

    public static string? FindFileNameKeyword(string fileName) => FindKeyword(fileName, StrongMarkers);

    public static string? FindFolderKeyword(string folderName) => FindKeyword(folderName, StrongMarkers);

    public static string? FindProcessKeyword(string processName) => FindKeyword(processName, StrongMarkers);

    public static string? FindBrowserKeyword(string? text) => FindKeyword(text, BrowserKeywords);

    private static bool ContainsToken(string text, string token)
    {
        if (string.IsNullOrEmpty(token) || text.Length < token.Length)
        {
            return false;
        }

        var index = 0;

        while (index <= text.Length - token.Length)
        {
            var found = text.IndexOf(token, index, StringComparison.OrdinalIgnoreCase);
            if (found < 0)
            {
                return false;
            }

            var beforeOk = found == 0 || !IsWordChar(text[found - 1]);
            var end = found + token.Length;
            var afterOk = end >= text.Length || !IsWordChar(text[end]) || IsPluralTail(text, end);

            if (beforeOk && afterOk)
            {
                return true;
            }

            index = found + 1;
        }

        return false;
    }

    private static bool IsWordChar(char value) => char.IsLetterOrDigit(value);

    private static bool IsPluralTail(string text, int index)
    {
        if (index >= text.Length)
        {
            return false;
        }

        var symbol = char.ToLowerInvariant(text[index]);
        if (symbol is not ('s' or 'а' or 'ы'))
        {
            return false;
        }

        var next = index + 1;
        return next >= text.Length || !IsWordChar(text[next]);
    }
}
