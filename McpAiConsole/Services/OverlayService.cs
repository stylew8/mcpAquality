using McpAiConsole.Config;
using McpAiConsole.Models;

namespace McpAiConsole.Services;

public sealed class OverlayService
{
    private readonly SelectorResolver _resolver;
    private readonly ClickService _click;
    private readonly AutomationOptions _opt;

    public OverlayService(SelectorResolver resolver, ClickService click, AutomationOptions opt)
    {
        _resolver = resolver;
        _click = click;
        _opt = opt;
    }

    public async Task<bool> TryDismissAsync(BrowserState state)
    {
        if (!state.DomAnalyzed || state.Dom.Count == 0) return false;

        foreach (var kw in _opt.ConsentKeywords)
        {
            var item = _resolver.ResolveItemByText(kw, state.Dom);
            if (item == null) continue;

            string? css = !string.IsNullOrWhiteSpace(item.Selector) &&
                          SelectorResolver.LooksLikeValidSelector(item.Selector)
                ? item.Selector
                : null;

            string? xpath = string.IsNullOrWhiteSpace(item.XPath) ? null : item.XPath;
            string? text = string.IsNullOrWhiteSpace(item.Text) ? kw : item.Text;

            Console.WriteLine($"🛡️ Closing overlay: \"{kw}\" -> css={css ?? "∅"} xp={xpath ?? "∅"} text=\"{text}\"");

            var ok = await _click.ClickViaRpcAsync(css, xpath, text, preferJs: true);
            if (ok) return true;
        }

        return false;
    }

}