using System.Text.Json;
using McpAiConsole.Infra;

namespace McpAiConsole.Services;

public sealed class CommandExecutor
{
    private readonly DirectLlmClient _llm;
    private readonly McpRpcClient _mcp;
    private readonly bool _debug;

    public CommandExecutor(DirectLlmClient llm, McpRpcClient mcp, bool debug)
    {
        _llm = llm;
        _mcp = mcp;
        _debug = debug;
    }

    public async Task ExecuteUserCommandAsync(string userCommand)
    {
        Console.ForegroundColor = ConsoleColor.Gray;
        Console.WriteLine("⚙️  Анализирую команду...");
        Console.ResetColor();

        var command = await _llm.GenerateCommandAsync(userCommand);

        if (command == null)
        {
            Console.WriteLine("❓ Не удалось понять команду. Попробуйте переформулировать.");
            return;
        }

        Console.ForegroundColor = ConsoleColor.Cyan;
        Console.WriteLine($"→ {command.Explanation ?? $"Выполняю {command.Tool}"}");
        Console.ResetColor();

        try
        {
            var result = await ExecuteMcpToolAsync(command.Tool, command.Args);

            Console.ForegroundColor = ConsoleColor.Green;
            Console.WriteLine($"✓ Готово!");
            Console.ResetColor();

            if (result != null)
            {
                var resultStr = result.ToString();
                if (!string.IsNullOrWhiteSpace(resultStr) && resultStr != "{}")
                {
                    if (command.Tool == "element.text" && result is JsonElement textResult)
                    {
                        if (textResult.TryGetProperty("text", out var text))
                        {
                            Console.ForegroundColor = ConsoleColor.Yellow;
                            Console.WriteLine($"📝 Текст: {text.GetString()}");
                            Console.ResetColor();
                        }
                    }
                    else if (command.Tool == "page.screenshot" && result is JsonElement screenshotResult)
                    {
                        if (screenshotResult.TryGetProperty("base64", out var base64))
                        {
                            Console.ForegroundColor = ConsoleColor.Yellow;
                            Console.WriteLine($"📸 Скриншот сохранен (base64, {base64.GetString()?.Length ?? 0} символов)");
                            Console.ResetColor();
                        }
                    }
                    else if (command.Tool == "dom.outline" && result is JsonElement domResult)
                    {
                        if (domResult.TryGetProperty("items", out var items))
                        {
                            var itemsArray = items.EnumerateArray().ToList();
                            Console.ForegroundColor = ConsoleColor.Yellow;
                            Console.WriteLine($"🌐 Найдено элементов: {itemsArray.Count}");

                            var interactive = itemsArray
                                .Take(5)
                                .Select(item =>
                                {
                                    var tag = item.GetProperty("tag").GetString();
                                    var text = item.TryGetProperty("text", out var t) ? t.GetString() : "";
                                    var selector = item.GetProperty("selector").GetString();
                                    return $"  • [{tag}] {text?.Trim().Take(50)} → {selector}";
                                })
                                .ToList();

                            if (interactive.Any())
                            {
                                Console.WriteLine("Интерактивные элементы:");
                                foreach (var interactiveElem in interactive)
                                    Console.WriteLine(interactiveElem);
                            }
                            Console.ResetColor();
                        }
                    }
                    else if (_debug)
                    {
                        Console.ForegroundColor = ConsoleColor.DarkGray;
                        Console.WriteLine($"Result: {resultStr}");
                        Console.ResetColor();
                    }
                }
            }
        }
        catch (Exception ex)
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine($"❌ Ошибка выполнения: {ex.Message}");
            Console.ResetColor();
            throw;
        }
    }

    private async Task<object?> ExecuteMcpToolAsync(string toolName, JsonElement args)
    {
        var argsDict = new Dictionary<string, object?>();

        foreach (var prop in args.EnumerateObject())
        {
            argsDict[prop.Name] = prop.Value.ValueKind switch
            {
                JsonValueKind.String => prop.Value.GetString(),
                JsonValueKind.Number => prop.Value.TryGetInt32(out var intVal) ? intVal : prop.Value.GetDecimal(),
                JsonValueKind.True => true,
                JsonValueKind.False => false,
                JsonValueKind.Null => null,
                _ => prop.Value.GetRawText()
            };
        }

        if (_debug)
        {
            Console.ForegroundColor = ConsoleColor.DarkGray;
            Console.WriteLine($"[MCP] Calling {toolName} with args: {JsonSerializer.Serialize(argsDict)}");
            Console.ResetColor();
        }

        try
        {
            var result = await _mcp.CallToolAsync<JsonElement>(toolName, argsDict);
            return result;
        }
        catch (Exception ex)
        {
            if (_debug)
            {
                Console.ForegroundColor = ConsoleColor.DarkRed;
                Console.WriteLine($"[MCP] Error calling tool: {ex.Message}");
                Console.ResetColor();
            }
            throw;
        }
    }
}