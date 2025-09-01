namespace TestAqualitySelenium;

public sealed class Logger : IDisposable
{
    private readonly bool _enabled;
    private readonly StreamWriter? _file;

    public Logger(bool enabled)
    {
        _enabled = enabled;
        if (_enabled)
        {
            var path = Path.Combine("logs", $"mcp_{DateTime.UtcNow:yyyyMMdd_HHmmss}.log");
            Directory.CreateDirectory("logs");
            _file = new StreamWriter(path, append: true) { AutoFlush = true };
        }
    }

    public void Log(string msg)
    {
        if (!_enabled) return;
        var line = $"[{DateTime.UtcNow:HH:mm:ss.fff}] {msg}";
        Console.Error.WriteLine(line);
        _file?.WriteLine(line);
    }

    public void Dispose() => _file?.Dispose();
}