using McpAiConsole.Infra;
using McpAiConsole.Services;

namespace McpAiConsole;

public class Program
{
    public static async Task Main()
    {
        var pipeName = Environment.GetEnvironmentVariable("MCP_PIPE") ?? "mcp_aquality";
        var baseUrl = Environment.GetEnvironmentVariable("OPENAI_BASE") ?? "http://localhost:1234/v1";
        var apiKey = Environment.GetEnvironmentVariable("OPENAI_API_KEY") ?? "lm-studio";
        var model = Environment.GetEnvironmentVariable("OPENAI_MODEL") ?? "gpt-oss-20b";
        var debug = (Environment.GetEnvironmentVariable("APP_DEBUG") ?? "0").Equals("1", StringComparison.OrdinalIgnoreCase);

        Console.WriteLine("════════════════════════════════════════════════════");
        Console.WriteLine("  Запуск браузерного ассистента...");
        Console.WriteLine("════════════════════════════════════════════════════");

        Console.WriteLine($"⚙️  Подключение к MCP серверу: {pipeName}");
        Console.WriteLine("   Убедитесь, что MCP сервер запущен!");
        Console.WriteLine();

        var llm = new DirectLlmClient(baseUrl, apiKey, model, debug);
        await using var mcp = new McpRpcClient(pipeName, debug);

        try
        {
            await mcp.ConnectAsync();
            Console.WriteLine($"✓ Успешно подключено к MCP серверу");
        }
        catch (TimeoutException)
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine("❌ Не удалось подключиться к MCP серверу!");
            Console.WriteLine($"   Запустите сервер: TestAqualitySelenium.exe --pipe {pipeName}");
            Console.ResetColor();
            return;
        }

        var executor = new CommandExecutor(llm, mcp, debug);

        Console.WriteLine();
        Console.WriteLine("════════════════════════════════════════════════════");
        Console.WriteLine("  Браузерный ассистент готов к работе");
        Console.WriteLine("════════════════════════════════════════════════════");
        Console.WriteLine("Введите команду (Ctrl+C для выхода):");

        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            Console.WriteLine("\n👋 Завершение работы...");
            Environment.Exit(0);
        };

        while (true)
        {
            Console.Write("\n> ");
            var command = Console.ReadLine();
            if (string.IsNullOrWhiteSpace(command)) continue;

            if (!mcp.IsConnected)
            {
                Console.ForegroundColor = ConsoleColor.Yellow;
                Console.WriteLine("⚠️  Соединение потеряно, переподключаюсь...");
                Console.ResetColor();

                try
                {
                    await mcp.ConnectAsync();
                    Console.WriteLine("✓ Переподключено");
                }
                catch
                {
                    Console.ForegroundColor = ConsoleColor.Red;
                    Console.WriteLine("❌ Не удалось переподключиться. Проверьте MCP сервер.");
                    Console.ResetColor();
                    continue;
                }
            }

            try
            {
                await executor.ExecuteUserCommandAsync(command);
            }
            catch (Exception ex)
            {
                Console.ForegroundColor = ConsoleColor.Red;
                Console.WriteLine($"❌ Ошибка: {ex.Message}");
                Console.ResetColor();

                if (debug)
                {
                    Console.ForegroundColor = ConsoleColor.DarkGray;
                    Console.WriteLine($"Stack: {ex.StackTrace}");
                    Console.ResetColor();
                }
            }
        }
    }
}