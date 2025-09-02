namespace McpAiConsole.Models;

public sealed class BrowserState
{
    public string CurrentUrl { get; set; } = "";
    public bool PageLoaded { get; set; }

    public bool DomAnalyzed { get; set; }
    public List<DomItem> Dom { get; } = new();

    public List<string> ExecutionHistory { get; } = new();
}