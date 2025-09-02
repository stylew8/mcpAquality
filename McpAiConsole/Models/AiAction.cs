using System.Text.Json;

namespace McpAiConsole.Models;

public sealed class AiAction
{
    public string Action { get; set; } = "";
    public string Reasoning { get; set; } = "";
    public JsonElement? Parameters { get; set; }
}