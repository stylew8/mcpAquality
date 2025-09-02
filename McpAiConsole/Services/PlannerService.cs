using System.Text.Json;
using McpAiConsole.Models;

namespace McpAiConsole.Services;

public sealed class PlannerService
{
    private readonly HttpClient _http;
    private readonly string _model;
    private readonly bool _debug;

    public PlannerService(HttpClient http, string model, bool debug)
    {
        _http = http;
        _model = model;
        _debug = debug;
    }

    public async Task<AiAction?> NextAsync(string userGoal, BrowserState state)
    {
        var systemPrompt =
$@"You are a browser automation agent. Decide the NEXT SINGLE action to achieve the user's goal.

USER GOAL: {userGoal}

CURRENT STATE:
- URL: {state.CurrentUrl}
- Page loaded: {state.PageLoaded}
- History: {string.Join("\n", state.ExecutionHistory.TakeLast(3))}

AVAILABLE ACTIONS (DO NOT CALL get_dom; the executor refreshes DOM automatically before any click):
- navigate: Go to a URL (MUST include url in parameters)
- click: Click on element (prefer parameters.element_text if you don't know a robust selector)
- type: Type text (requires parameters.selector and parameters.text)
- wait: Wait for element (requires parameters.selector)
- screenshot: Take a screenshot
- complete: Task is done

RULES:
1) For navigate, ALWAYS include full URL in parameters.url.
2) Executor will refresh DOM automatically before any click.
3) Avoid repeating the same action if it just happened.
4) '{state.CurrentUrl}' and '{userGoal}' are similar, skip!
5) '{userGoal}' was only navigate to url, do it once and then complete.
š) '{userGoal}' was press something, do it once and then send complete.
6) Url should be in full correct format
7) Output MUST be a single JSON object with fields: action, reasoning, parameters. No markdown, no prose outside JSON.

EXAMPLES (one-step, obeying JSON schema):
- Example 1: Simple navigation
  Input: goal='открой ютуб', state.URL=''
  Output:
  {{
    ""action"": ""navigate"",
    ""reasoning"": ""User wants YouTube; navigate to full https URL."",
    ""parameters"": {{ ""url"": ""https://www.youtube.com"" }}
  }}

- Example 2: Consent banner (text click)
  Input: goal='нажми Accept all'
  Output:
  {{
    ""action"": ""click"",
    ""reasoning"": ""Click cookie consent button by its visible text."",
    ""parameters"": {{ ""element_text"": ""Accept all"" }}
  }}

- Example 3: Sign in (text click, language-agnostic)
  Input: goal='нажми ""Sign in""'
  Output:
  {{
    ""action"": ""click"",
    ""reasoning"": ""Open auth by clicking 'Sign in' button by text."",
    ""parameters"": {{ ""element_text"": ""Sign in"" }}
  }}

- Example 4: Navigation already done ⇒ complete
  Input: goal='open https://www.youtube.com', state.URL='https://www.youtube.com'
  Output:
  {{
    ""action"": ""complete"",
    ""reasoning"": ""Already on the requested URL; nothing else to do."",
    ""parameters"": {{}}
  }}

- Example 5: Type into a known field (when selector known from earlier context)
  Input: goal='введи cats в поиск'
  Output:
  {{
    ""action"": ""type"",
    ""reasoning"": ""Enter query into search input."",
    ""parameters"": {{ ""selector"": ""#search-input"", ""text"": ""cats"" }}
  }}

- Example 6: Wait for element before next step
  Input: goal='жди форму логина'
  Output:
  {{
    ""action"": ""wait"",
    ""reasoning"": ""Wait until login form appears."",
    ""parameters"": {{ ""selector"": ""#login-form"" }}
  }}

- Example 7: Take screenshot
  Input: goal='сделай скрин'
  Output:
  {{
    ""action"": ""screenshot"",
    ""reasoning"": ""Capture current page state."",
    ""parameters"": {{}}
  }}

- Example 8: Avoid repeating same action
  Input: goal='открой ютуб', state.History contains 'Executed: navigate … youtube.com'
  Output:
  {{
    ""action"": ""complete"",
    ""reasoning"": ""Navigation already performed; avoid repeating."",
    ""parameters"": {{}}
  }}";

        var jsonSchema = @"{
  ""type"": ""object"",
  ""properties"": {
    ""action"": { ""type"": ""string"", ""enum"": [""navigate"", ""click"", ""type"", ""wait"", ""screenshot"", ""complete""] },
    ""reasoning"": { ""type"": ""string"" },
    ""parameters"": {
      ""type"": ""object"",
      ""properties"": {
        ""url"": { ""type"": ""string"" },
        ""selector"": { ""type"": ""string"" },
        ""text"": { ""type"": ""string"" },
        ""element_text"": { ""type"": ""string"" }
      },
      ""additionalProperties"": false
    }
  },
  ""required"": [""action"", ""reasoning"", ""parameters""],
  ""additionalProperties"": false
}";

        var request = new
        {
            model = _model,
            messages = new[]
            {
                new { role = "system", content = systemPrompt },
                new { role = "user", content = "What should be the next action?" }
            },
            temperature = 0.15,
            response_format = new
            {
                type = "json_schema",
                json_schema = new { name = "browser_action", schema = JsonDocument.Parse(jsonSchema).RootElement, strict = true }
            }
        };

        var resp = await _http.PostAsync("chat/completions",
            new StringContent(JsonSerializer.Serialize(request), System.Text.Encoding.UTF8, "application/json"));

        var txt = await resp.Content.ReadAsStringAsync();
        if (_debug) Console.WriteLine($"[AI Response] {txt}");

        using var doc = JsonDocument.Parse(txt);
        var content = doc.RootElement.GetProperty("choices")[0].GetProperty("message").GetProperty("content").GetString();

        var clean = TryExtractJson(content);
        if (clean == null)
        {
            if (_debug) Console.WriteLine("[AI Error] invalid JSON content");
            return null;
        }

        var action = JsonSerializer.Deserialize<AiAction>(clean, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        if (_debug) Console.WriteLine($"[DEBUG] After deserialize - Action: {action?.Action}, Reasoning: {action?.Reasoning}");
        return action;
    }

    private static string? TryExtractJson(string? content)
    {
        if (string.IsNullOrWhiteSpace(content)) return null;
        var i = content.IndexOf('{'); var j = content.LastIndexOf('}');
        if (i >= 0 && j > i)
        {
            var slice = content.Substring(i, j - i + 1);
            try { using var _ = JsonDocument.Parse(slice); return slice; }
            catch { }
        }
        return null;
    }
}