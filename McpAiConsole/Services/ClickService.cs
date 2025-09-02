using McpAiConsole.Config;
using McpAiConsole.Infra;
using System.Text.Json;

namespace McpAiConsole.Services;

public sealed class ClickService
{
    private readonly IMcpClient _mcp;
    private readonly AutomationOptions _opt;

    public ClickService(IMcpClient mcp, AutomationOptions opt)
    {
        _mcp = mcp;
        _opt = opt;
    }

    public async Task<bool> WaitAndClickAsync(string selector)
    {
        try
        {
            await _mcp.CallAsync<JsonElement>(IMcpClient.Tools.ElementClick,
                new { selector }, _opt.ClickTimeoutMs);

            return true;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"⏪ Click failed: {ex.Message} — refreshing DOM and retrying once…");
            try
            {
                await _mcp.CallAsync<JsonElement>(IMcpClient.Tools.PageWaitFor,
                    new { selector, timeoutMs = Math.Min(4000, _opt.WaitForVisibleMs) }, _opt.DefaultToolTimeoutMs);

                await _mcp.CallAsync<JsonElement>(IMcpClient.Tools.ElementClick,
                    new { selector }, _opt.ClickTimeoutMs);

                return true;
            }
            catch (Exception ex2)
            {
                Console.WriteLine($"❌ Click retry failed: {ex2.Message}");
                return false;
            }
        }
    }

    public async Task<bool> ClickViaRpcAsync(string? css, string? xpath, string? text, bool preferJs)
    {
        try
        {
            var args = new Dictionary<string, object>();
            if (!string.IsNullOrWhiteSpace(css)) args["selector"] = css!;
            if (!string.IsNullOrWhiteSpace(xpath)) args["xpath"] = xpath!;
            if (!string.IsNullOrWhiteSpace(text)) args["element_text"] = text!;
            args["preferJs"] = preferJs;

            await _mcp.CallAsync<JsonElement>(IMcpClient.Tools.ElementClick, args, _opt.ClickTimeoutMs);
            return true;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"❌ element.click failed: {ex.Message}");
            return false;
        }
    }
}