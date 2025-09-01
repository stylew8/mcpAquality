namespace McpAiConsole.Domain;

public sealed class DomOutlineItem
{
    public string tag { get; set; } = "";
    public string? role { get; set; }
    public string? placeholder { get; set; }
    public string? ariaLabel { get; set; }
    public string? text { get; set; }
    public string? href { get; set; }
    public string selector { get; set; } = "";
}
public sealed class DomOutlineRes
{
    public string url { get; set; } = "";
    public string title { get; set; } = "";
    public List<DomOutlineItem> items { get; set; } = new();
}