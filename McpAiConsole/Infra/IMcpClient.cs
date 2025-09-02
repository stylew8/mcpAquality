namespace McpAiConsole.Infra;

public interface IMcpClient
{
    Task<T> CallAsync<T>(string tool, object args, int timeoutMs);
    public static class Tools
    {
        public const string PageGoto = "page.goto";
        public const string PageWaitFor = "page.waitFor";
        public const string ElementClick = "element.click";
        public const string ElementType = "element.type";
        public const string PageScreenshot = "page.screenshot";
        public const string DomOutline = "dom.outline";
        public const string BrowserRestart = "browser.restart";
    }
}