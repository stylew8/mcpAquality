using McpAiConsole.Infra;
using System;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading.Tasks;
using McpAiConsole.Config;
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
        var debug = (Environment.GetEnvironmentVariable("APP_DEBUG") ?? "0")
                        .Equals("1", StringComparison.OrdinalIgnoreCase);

        Console.OutputEncoding = Encoding.UTF8;

        Console.WriteLine("════════════════════════════════════════════════════");
        Console.WriteLine("  Запуск браузерного ассистента...");
        Console.WriteLine("════════════════════════════════════════════════════");
        Console.WriteLine($"⚙️  Подключение к MCP серверу: {pipeName}");
        Console.WriteLine("   Убедитесь, что MCP сервер запущен!");
        Console.WriteLine();

        var http = new HttpClient
        {
            BaseAddress = new Uri(baseUrl.EndsWith("/") ? baseUrl : baseUrl + "/"),
            Timeout = TimeSpan.FromMinutes(2)
        };
        if (!string.IsNullOrWhiteSpace(apiKey))
        {
            http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        }

        await using var rpc = new McpRpcClient(pipeName, debug);
        try
        {
            await rpc.ConnectAsync();
            Console.WriteLine("✓ Успешно подключено к MCP серверу");
        }
        catch (TimeoutException)
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine("❌ Не удалось подключиться к MCP серверу!");
            Console.WriteLine($"   Запустите сервер: TestAqualitySelenium.exe --pipe {pipeName}");
            Console.ResetColor();
            return;
        }

        var mcp = new McpClientAdapter(rpc);

        var opt = new AutomationOptions();
        var planner = new PlannerService(http, model, debug);
        var dom = new DomSnapshotService(mcp, opt);
        var resolver = new SelectorResolver();
        var click = new ClickService(mcp, opt);
        var overlay = new OverlayService(resolver, click, opt);

        var executor = new SmartAiExecutor(opt, mcp, planner, dom, resolver, click, overlay);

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

            if (!rpc.IsConnected)
            {
                Console.ForegroundColor = ConsoleColor.Yellow;
                Console.WriteLine("⚠️  Соединение с MCP потеряно, переподключаюсь...");
                Console.ResetColor();

                try
                {
                    await rpc.ConnectAsync();
                    Console.WriteLine("✓ Переподключено к MCP");
                }
                catch (Exception ex)
                {
                    Console.ForegroundColor = ConsoleColor.Red;
                    Console.WriteLine($"❌ Не удалось переподключиться к MCP: {ex.Message}");
                    Console.ResetColor();
                    continue;
                }
            }

            try
            {
                await executor.ExecuteUserRequestAsync(command);
            }
            catch (Exception ex)
            {
                Console.ForegroundColor = ConsoleColor.Red;
                Console.WriteLine($"❌ Ошибка: {ex.Message}");
                Console.ResetColor();

                if (debug)
                {
                    Console.ForegroundColor = ConsoleColor.DarkGray;
                    Console.WriteLine(ex.StackTrace);
                    Console.ResetColor();
                }
            }
        }
    }
}
