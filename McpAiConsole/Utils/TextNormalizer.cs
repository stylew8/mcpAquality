using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace McpAiConsole.Utils;

public static class TextNormalizer
{
    public static string NormalizeForMatch(string s)
    {
        if (string.IsNullOrWhiteSpace(s)) return string.Empty;
        var formD = s.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(formD.Length);
        foreach (var ch in formD)
        {
            var cat = CharUnicodeInfo.GetUnicodeCategory(ch);
            if (cat != UnicodeCategory.NonSpacingMark) sb.Append(ch);
        }
        var res = sb.ToString().Normalize(NormalizationForm.FormC);
        res = Regex.Replace(res, @"\s+", " ").Trim();
        return res;
    }
}