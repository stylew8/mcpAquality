using System.Text.Json;
using McpAiConsole.Config;
using McpAiConsole.Infra;
using McpAiConsole.Models;

namespace McpAiConsole.Services;

public sealed class SmartAiExecutor
{
    private readonly AutomationOptions _opt;
    private readonly IMcpClient _mcp;
    private readonly PlannerService _planner;
    private readonly DomSnapshotService _dom;
    private readonly SelectorResolver _resolver;
    private readonly ClickService _click;
    private readonly OverlayService _overlay;

    private readonly BrowserState _state = new();
    private DateTime _lastNavigateAtUtc = DateTime.MinValue;
    private string? _lastNavigateUrl;

    public SmartAiExecutor(
        AutomationOptions opt,
        IMcpClient mcp,
        PlannerService planner,
        DomSnapshotService dom,
        SelectorResolver resolver,
        ClickService click,
        OverlayService overlay)
    {
        _opt = opt;
        _mcp = mcp;
        _planner = planner;
        _dom = dom;
        _resolver = resolver;
        _click = click;
        _overlay = overlay;
    }

    public async Task ExecuteUserRequestAsync(string userRequest)
    {
        Console.WriteLine("🤖 AI анализирует запрос...");

        for (var step = 1; step <= _opt.MaxSteps; step++)
        {
            var next = await _planner.NextAsync(userRequest, _state);
            Console.WriteLine($"[DEBUG] nextAction is null? {next == null}");
            if (next != null)
            {
                Console.WriteLine($"[DEBUG] Action: {next.Action}");
                Console.WriteLine($"[DEBUG] Parameters null? {next.Parameters == null}");
            }

            if (next == null)
            {
                Console.ForegroundColor = ConsoleColor.Red;
                Console.WriteLine("❌ Не удалось получить валидное действие от AI.");
                Console.ResetColor();
                break;
            }

            if (next.Action == "complete")
            {
                Console.ForegroundColor = ConsoleColor.Green;
                Console.WriteLine("✓ Задача выполнена!");
                Console.ResetColor();
                break;
            }

            Console.ForegroundColor = ConsoleColor.Cyan;
            Console.WriteLine($"→ {next.Reasoning}");
            Console.ResetColor();

            var ok = await ExecuteActionAsync(next);
            _state.ExecutionHistory.Add($"Executed: {next.Action} - {next.Reasoning}");
            if (!ok)
            {
                Console.ForegroundColor = ConsoleColor.Yellow;
                Console.WriteLine("⚠️ Действие не удалось, прерываю сценарий.");
                Console.ResetColor();
                break;
            }
        }
    }

    private async Task<bool> ExecuteActionAsync(AiAction act)
    {
        switch (act.Action)
        {
            case "navigate":
                {
                    var url = act.Parameters?.TryGetProperty("url", out var u) == true ? u.GetString() ?? "" : "";
                    if (string.IsNullOrWhiteSpace(url))
                    {
                        Console.WriteLine("⚠️ AI не указал URL для навигации");
                        _state.ExecutionHistory.Add("Failed: navigate - no url");
                        return false;
                    }

                    if (!CanNavigateNow(url))
                    {
                        _state.ExecutionHistory.Add("Skip: duplicate navigate throttled");
                        return true;
                    }

                    Console.WriteLine($"🌐 Переход на {url}");
                    await _mcp.CallAsync<JsonElement>(IMcpClient.Tools.PageGoto, new { url }, _opt.DefaultToolTimeoutMs);

                    _state.CurrentUrl = url;
                    _state.PageLoaded = true;
                    _state.DomAnalyzed = false;
                    _state.Dom.Clear();

                    await Task.Delay(1200);
                    Console.WriteLine("✓ Страница загружена");
                    return true;
                }

            case "click":
                {
                    await RefreshDomAsync();
                    if (await _overlay.TryDismissAsync(_state))
                        await RefreshDomAsync();

                    string? css = act.Parameters?.TryGetProperty("selector", out var s) == true ? s.GetString() : null;
                    string? xpath = act.Parameters?.TryGetProperty("xpath", out var x) == true ? x.GetString() : null;
                    string? text = act.Parameters?.TryGetProperty("element_text", out var et) == true ? et.GetString() : null;

                    if (string.IsNullOrWhiteSpace(text))
                    {
                        var r = System.Text.RegularExpressions.Regex.Match(act.Reasoning ?? "", "\"([^\"]+)\"");
                        if (r.Success) text = r.Groups[1].Value;
                    }
                    if (!string.IsNullOrWhiteSpace(css) && !SelectorResolver.LooksLikeValidSelector(css))
                        css = null;

                    DomItem? target = null;
                    if (css == null && string.IsNullOrWhiteSpace(xpath))
                    {
                        if (!string.IsNullOrWhiteSpace(text))
                        {
                            target = _resolver.ResolveItemByText(text!, _state.Dom);
                            if (target == null)
                            {
                                Console.WriteLine($"⚠️ По тексту \"{text}\" ничего не нашли в DOM.");
                                return false;
                            }
                            css = !string.IsNullOrWhiteSpace(target.Selector) && SelectorResolver.LooksLikeValidSelector(target.Selector)
                                        ? target.Selector
                                        : null;
                            xpath = string.IsNullOrWhiteSpace(target.XPath) ? null : target.XPath;
                            Console.WriteLine($"✓ Кандидат: [{target.Tag}] \"{target.Text}\" -> css={css ?? "∅"} xpath={(xpath ?? "∅")}");
                        }
                        else
                        {
                            Console.WriteLine("⚠️ Нет selector/xpath и не указан element_text для резолва.");
                            return false;
                        }
                    }

                    if (css == null && string.IsNullOrWhiteSpace(xpath))
                    {
                        Console.WriteLine("⚠️ Не удалось получить ни валидный CSS, ни XPath.");
                        return false;
                    }

                    Console.WriteLine($"🖱️ Кликаю (rpc): css={css ?? "∅"} xpath={(xpath ?? "∅")} text={(text ?? "∅")}");
                    var ok = await _click.ClickViaRpcAsync(css, xpath, text, preferJs: true);
                    _state.DomAnalyzed = false;
                    if (!ok && target == null && !string.IsNullOrWhiteSpace(text))
                    {
                        Console.WriteLine("🔁 Повторная попытка: обновляю DOM и переопределяю цель…");
                        await RefreshDomAsync();
                        target = _resolver.ResolveItemByText(text!, _state.Dom);
                        if (target != null)
                        {
                            css = !string.IsNullOrWhiteSpace(target.Selector) && SelectorResolver.LooksLikeValidSelector(target.Selector) ? target.Selector : null;
                            xpath = string.IsNullOrWhiteSpace(target.XPath) ? null : target.XPath;
                            Console.WriteLine($"🖱️ Повторный клик: css={css ?? "∅"} xpath={(xpath ?? "∅")}");
                            ok = await _click.ClickViaRpcAsync(css, xpath, text, preferJs: true);
                        }
                    }
                    return ok;
                }

            case "type":
                {
                    var sel = act.Parameters?.GetProperty("selector").GetString();
                    var txt = act.Parameters?.GetProperty("text").GetString();

                    if (string.IsNullOrWhiteSpace(sel) || string.IsNullOrWhiteSpace(txt))
                    {
                        Console.WriteLine("⚠️ Для type нужен selector и text.");
                        return false;
                    }

                    await _mcp.CallAsync<JsonElement>(IMcpClient.Tools.ElementType,
                        new { selector = sel, text = txt, clear = true }, _opt.DefaultToolTimeoutMs);
                    return true;
                }

            case "wait":
                {
                    var sel = act.Parameters?.GetProperty("selector").GetString();
                    if (string.IsNullOrWhiteSpace(sel))
                    {
                        Console.WriteLine("⚠️ Для wait нужен selector.");
                        return false;
                    }
                    await _mcp.CallAsync<JsonElement>(IMcpClient.Tools.PageWaitFor,
                        new { selector = sel, timeoutMs = _opt.WaitForVisibleMs }, _opt.DefaultToolTimeoutMs);
                    return true;
                }

            case "screenshot":
                {
                    await _mcp.CallAsync<JsonElement>(IMcpClient.Tools.PageScreenshot, new { }, _opt.DefaultToolTimeoutMs);
                    Console.WriteLine("📸 Скриншот сделан");
                    return true;
                }
        }

        return false;
    }

    private async Task RefreshDomAsync()
    {
        var items = await _dom.SnapshotAsync();
        _state.DomAnalyzed = true;
        _state.Dom.Clear();
        _state.Dom.AddRange(items);

        Console.ForegroundColor = ConsoleColor.DarkGray;
        Console.WriteLine($"📋 Найдено элементов: {_state.Dom.Count}");
        Console.ResetColor();

        foreach (var row in _state.Dom.Take(12))
            Console.WriteLine($"  • [{row.Tag}] \"{row.Text}\" -> css:{(string.IsNullOrWhiteSpace(row.Selector) ? "∅" : row.Selector)} | xp:{(string.IsNullOrWhiteSpace(row.XPath) ? "∅" : row.XPath)}");
    }

    private bool CanNavigateNow(string url)
    {
        var now = DateTime.UtcNow;
        if (string.Equals(_lastNavigateUrl, url, StringComparison.OrdinalIgnoreCase) &&
            (now - _lastNavigateAtUtc).TotalMilliseconds < _opt.MinNavigateIntervalMs)
        {
            Console.WriteLine("⏭️ Skip duplicate navigate (same URL too soon).");
            return false;
        }
        _lastNavigateUrl = url;
        _lastNavigateAtUtc = now;
        return true;
    }
}
