namespace McpAiConsole.Models;

public sealed class DomItem
{
    public string Tag { get; init; } = "node";
    public string Text { get; init; } = "";
    public string Selector { get; init; } = "";  
    public string XPath { get; init; } = "";
    public string FramePath { get; init; } = "";

    public string Role { get; init; } = "";
    public string Type { get; init; } = "";
}