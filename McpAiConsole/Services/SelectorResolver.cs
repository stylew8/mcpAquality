using McpAiConsole.Models;
using McpAiConsole.Utils;

namespace McpAiConsole.Services;

public sealed class SelectorResolver
{
    private static readonly HashSet<string> GenericIds = new(StringComparer.OrdinalIgnoreCase)
    { "endpoint","button","link","label","container","wrapper","content","header","footer","title","subtitle","nav","menu","item","list","root","main","app","page","section","logo","yt-simple-endpoint" };

    public DomItem? ResolveItemByText(string targetText, IEnumerable<DomItem> dom)
    {
        if (string.IsNullOrWhiteSpace(targetText)) return null;
        var norm = TextNormalizer.NormalizeForMatch(targetText);

        var exact = dom.FirstOrDefault(d =>
            string.Equals(TextNormalizer.NormalizeForMatch(d.Text), norm, StringComparison.OrdinalIgnoreCase));
        if (exact != null) return exact;

        var contains = dom.Where(d => TextNormalizer.NormalizeForMatch(d.Text).Contains(norm, StringComparison.OrdinalIgnoreCase))
                          .OrderByDescending(d => Score(d))
                          .FirstOrDefault();
        return contains;
    }

    public static bool LooksLikeValidSelector(string s)
    {
        if (string.IsNullOrWhiteSpace(s)) return false;
        if (s.Contains("?") || s.Contains("...") || s.Contains("[button]")) return false;
        return s.Any(char.IsLetterOrDigit) &&
               s.ContainsAny(new[] { "#", ".", " ", "[", "]", ">", ":", "button", "a", "input", "div" }) &&
               !GenericIds.Contains(s.TrimStart('#'));
    }

    private static int Score(DomItem d)
    {
        int s = 0;
        if (!string.IsNullOrWhiteSpace(d.Selector)) s += 3;
        if (!string.IsNullOrWhiteSpace(d.XPath)) s += 2;
        if (string.Equals(d.Tag, "button", StringComparison.OrdinalIgnoreCase)) s += 2;
        if (string.Equals(d.Tag, "a", StringComparison.OrdinalIgnoreCase)) s += 1;
        if (string.Equals(d.Role, "button", StringComparison.OrdinalIgnoreCase)) s += 1;
        return s;
    }
}