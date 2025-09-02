using McpAiConsole.Config;
using McpAiConsole.Infra;
using McpAiConsole.Models;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace McpAiConsole.Services;

public sealed class DomSnapshotService
{
    private readonly IMcpClient _mcp;
    private readonly AutomationOptions _opt;

    public DomSnapshotService(IMcpClient mcp, AutomationOptions opt)
    {
        _mcp = mcp;
        _opt = opt;
    }

    public async Task<IReadOnlyList<DomItem>> SnapshotAsync()
    {
        var dom = await _mcp.CallAsync<JsonElement>(IMcpClient.Tools.DomOutline,
            new { maxItems = _opt.DomMaxItems, includeHidden = _opt.DomIncludeHidden },
            _opt.DefaultToolTimeoutMs);

        var list = new List<DomItem>();
        if (!dom.TryGetProperty("items", out var items) || items.ValueKind != JsonValueKind.Array) return list;

        foreach (var it in items.EnumerateArray())
        {
            string text = it.TryGetProperty("text", out var tEl) ? (tEl.GetString() ?? "") : "";
            string selector = it.TryGetProperty("selector", out var sEl) ? (sEl.GetString() ?? "") : "";
            string xpath = it.TryGetProperty("xpath", out var xEl) ? (xEl.GetString() ?? "") : "";
            string tag = it.TryGetProperty("tag", out var tagEl) ? (tagEl.GetString() ?? "node") : "node";
            string role = it.TryGetProperty("role", out var rEl) ? (rEl.GetString() ?? "") : "";
            string type = it.TryGetProperty("type", out var tyEl) ? (tyEl.GetString() ?? "") : "";
            string frame = it.TryGetProperty("framePath", out var fpEl) ? (fpEl.GetString() ?? "") : "";

            text = System.Text.RegularExpressions.Regex.Replace(text, @"\s+", " ").Trim();
            if (string.IsNullOrWhiteSpace(text) && string.IsNullOrWhiteSpace(selector) && string.IsNullOrWhiteSpace(xpath))
                continue;

            list.Add(new DomItem { Tag = tag, Text = text, Selector = selector, XPath = xpath, FramePath = frame, Role = role, Type = type });
        }

        return list;
    }
}