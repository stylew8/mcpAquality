namespace McpAiConsole.Utils;

public static class StringExtensions
{
    public static bool ContainsAny(this string source, IEnumerable<string> needles)
    {
        if (string.IsNullOrEmpty(source)) return false;
        foreach (var n in needles)
        {
            if (source.IndexOf(n, StringComparison.OrdinalIgnoreCase) >= 0) return true;
        }
        return false;
    }
}