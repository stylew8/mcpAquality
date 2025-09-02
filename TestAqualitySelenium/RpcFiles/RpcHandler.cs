using System.Text.Json;
using McpAqualitySelenium.Transport;
using TestAqualitySelenium;

namespace McpAqualitySelenium.RpcFiles;

public sealed class RpcHandler
{
    private readonly BrowserEngine _browser;
    private readonly Logger _logger;
    private readonly Dictionary<string, Func<JsonElement?, Task<object>>> _tools;

    public RpcHandler(BrowserEngine browser, Logger logger)
    {
        _browser = browser;
        _logger = logger;
        _tools = RegisterTools();
    }

    private Dictionary<string, Func<JsonElement?, Task<object>>> RegisterTools() => new()
    {
        ["page.goto"] = async args => {
            var url = args?.GetProperty("url").GetString() ?? throw new ArgumentException("url required");
            await _browser.NavigateAsync(url);
            return new { ok = true };
        },

        ["element.click"] = async args =>
        {
            var selector = args?.TryGetProperty("selector", out var s) == true ? s.GetString() : null;
            var xpath = args?.TryGetProperty("xpath", out var x) == true ? x.GetString() : null;
            var elementTxt = args?.TryGetProperty("element_text", out var t) == true ? t.GetString() : null;
            var preferJs = args?.TryGetProperty("preferJs", out var pj) == true && pj.GetBoolean();

            if (!string.IsNullOrWhiteSpace(selector))
            {
                var ok = await _browser.ClickByCssAsync(selector!, timeoutMs: 8000, preferJs: preferJs);
                if (ok) return new { ok = true };
                _logger.Log($"CSS click failed or ambiguous: {selector}");
            }

            if (!string.IsNullOrWhiteSpace(xpath))
            {
                var ok = await _browser.ClickByXPathAsync(xpath!, timeoutMs: 8000, preferJs: preferJs);
                if (ok) return new { ok = true };
                _logger.Log($"XPath click failed: {xpath}");
            }

            if (!string.IsNullOrWhiteSpace(elementTxt))
            {
                var ok = await _browser.ClickByTextAsync(elementTxt!, timeoutMs: 8000, preferJs: preferJs);
                if (ok) return new { ok = true };
                _logger.Log($"Text click failed: {elementTxt}");
            }

            throw new InvalidOperationException("element.click: no usable selector/xpath/text or all strategies failed");
        },

        ["element.type"] = async args => {
            var selector = args?.GetProperty("selector").GetString() ?? throw new ArgumentException("selector required");
            var text = args?.GetProperty("text").GetString() ?? "";
            var clear = args?.TryGetProperty("clear", out var c) == true && c.GetBoolean();
            await _browser.TypeAsync(selector, text, clear);
            return new { ok = true };
        },

        ["element.text"] = async args => {
            var selector = args?.GetProperty("selector").GetString() ?? throw new ArgumentException("selector required");
            var text = await _browser.GetTextAsync(selector);
            return new { text };
        },

        ["page.screenshot"] = async _ => {
            var bytes = await _browser.ScreenshotAsync();
            return new { base64 = Convert.ToBase64String(bytes) };
        },

        ["page.html"] = async _ => {
            var html = await _browser.GetHtmlAsync();
            return new { html };
        },

        ["dom.outline"] = async args =>
        {
            var maxItems = args?.TryGetProperty("maxItems", out var m) == true ? m.GetInt32() : 600;
            var includeHidden = args?.TryGetProperty("includeHidden", out var ih) == true && ih.GetBoolean();
            var outline = await _browser.GetDomOutlineAsync(maxItems);
            return outline;
        },

        ["page.waitFor"] = async args => {
            var selector = args?.GetProperty("selector").GetString() ?? throw new ArgumentException("selector required");
            var timeout = args?.TryGetProperty("timeoutMs", out var t) == true ? t.GetInt32() : 10000;
            var found = await _browser.WaitForAsync(selector, timeout);
            return new { ok = found };
        }
    };

    public async Task ProcessAsync(ITransport transport, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                var line = await transport.ReadLineAsync(ct);
                if (string.IsNullOrWhiteSpace(line)) continue;

                _logger.Log($"← {line}");
                var request = JsonSerializer.Deserialize<RpcRequest>(line);

                var response = request?.Method == "tools/call"
                    ? await HandleToolCallAsync(request)
                    : CreateError(request?.Id ?? 0, -32601, "Method not found");

                var json = JsonSerializer.Serialize(response);
                _logger.Log($"→ {json}");
                await transport.WriteLineAsync(json, ct);
            }
            catch (OperationCanceledException) { break; }
            catch (Exception ex)
            {
                _logger.Log($"Error: {ex.Message}");
            }
        }
    }

    private async Task<RpcResponse> HandleToolCallAsync(RpcRequest request)
    {
        try
        {
            var toolName = request.Params?.GetProperty("name").GetString();
            JsonElement? args = null;
            if (request.Params?.TryGetProperty("arguments", out var a) == true)
            {
                args = a;
            }

            if (toolName == null || !_tools.ContainsKey(toolName))
                return CreateError(request.Id, -32602, $"Unknown tool: {toolName}");

            var result = await _tools[toolName](args);
            return new RpcResponse("2.0", request.Id, Result: result);
        }
        catch (Exception ex)
        {
            return CreateError(request.Id, -32603, ex.Message);
        }
    }

    private static RpcResponse CreateError(int id, int code, string message) =>
        new("2.0", id, Error: new RpcError(code, message));
}