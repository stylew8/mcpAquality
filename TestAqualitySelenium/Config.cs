namespace TestAqualitySelenium;

public record Config(string? PipeName, bool Debug)
{
    public static Config FromEnvironment(string[] args) => new(
        args.FirstOrDefault(a => a.StartsWith("--pipe="))?.Split('=')[1]
        ?? Environment.GetEnvironmentVariable("MCP_PIPE"),
        args.Contains("--debug")
        || Environment.GetEnvironmentVariable("MCP_DEBUG") == "1"
    );
}