using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace McpAiConsole.Services;

public sealed class DirectLlmClient
{
    private readonly HttpClient _http;
    private readonly string _model;
    private readonly bool _debug;

    public DirectLlmClient(string baseUrl, string apiKey, string model, bool debug)
    {
        _http = new HttpClient
        {
            BaseAddress = new Uri(baseUrl.EndsWith("/") ? baseUrl : baseUrl + "/"),
            Timeout = TimeSpan.FromMinutes(2)
        };

        if (!string.IsNullOrWhiteSpace(apiKey))
            _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);

        _model = model;
        _debug = debug;
    }

    public async Task<BrowserCommand?> GenerateCommandAsync(string userInput, CancellationToken ct = default)
    {
        var systemPrompt = @"You are a browser automation assistant. Convert user requests into specific browser commands.

Available tools:
- page.goto - Navigate to URL (args: url, timeoutMs)
- element.click - Click element (args: selector, by='css', timeoutMs, jsFallback)  
- element.type - Type text (args: selector, text, by='css', clear=true, timeoutMs)
- element.text - Get element text (args: selector, by='css', timeoutMs)
- page.waitFor - Wait for element (args: selector, by='css', timeoutMs)
- page.screenshot - Take screenshot (no args)
- page.html - Get page HTML (no args)
- dom.outline - Get DOM structure (args: maxItems, includeHidden)

Return JSON with format:
{
  ""tool"": ""tool_name"",
  ""args"": { /* tool arguments */ },
  ""explanation"": ""what this does""
}

Examples:
User: ""открой youtube""
Response: {""tool"":""page.goto"",""args"":{""url"":""https://youtube.com""},""explanation"":""Открываю YouTube""}

User: ""нажми на кнопку поиска""
Response: {""tool"":""element.click"",""args"":{""selector"":""#search-icon-legacy""},""explanation"":""Нажимаю на кнопку поиска""}

User: ""введи текст cats""
Response: {""tool"":""element.type"",""args"":{""selector"":""input[id='search']"",""text"":""cats""},""explanation"":""Ввожу текст 'cats' в поле поиска""}

Be smart about selectors - use IDs when available, otherwise CSS selectors.";

        var request = new
        {
            model = _model,
            messages = new[]
            {
                new { role = "system", content = systemPrompt },
                new { role = "user", content = userInput }
            },
            temperature = 0.3,
            max_tokens = 500
        };

        var json = JsonSerializer.Serialize(request);

        if (_debug)
        {
            Console.ForegroundColor = ConsoleColor.DarkYellow;
            Console.WriteLine($"[LLM→] {userInput}");
            Console.ResetColor();
        }

        var response = await _http.PostAsync("chat/completions",
            new StringContent(json, Encoding.UTF8, "application/json"), ct);

        var responseText = await response.Content.ReadAsStringAsync(ct);

        if (_debug)
        {
            Console.ForegroundColor = ConsoleColor.DarkMagenta;
            Console.WriteLine($"[LLM←] {responseText}");
            Console.ResetColor();
        }

        if (!response.IsSuccessStatusCode)
        {
            throw new Exception($"LLM error: {response.StatusCode} - {responseText}");
        }

        try
        {
            using var doc = JsonDocument.Parse(responseText);
            var choices = doc.RootElement.GetProperty("choices");
            var content = choices[0].GetProperty("message").GetProperty("content").GetString();

            if (string.IsNullOrWhiteSpace(content))
                return null;

            var command = JsonSerializer.Deserialize<BrowserCommand>(content,
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

            return command;
        }
        catch (Exception ex)
        {
            if (_debug)
                Console.WriteLine($"[LLM] Parse error: {ex.Message}");
            return null;
        }
    }
}

public class BrowserCommand
{
    public string Tool { get; set; } = "";
    public JsonElement Args { get; set; }
    public string? Explanation { get; set; }
}