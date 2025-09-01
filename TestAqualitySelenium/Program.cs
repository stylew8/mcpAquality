using System.Diagnostics;
using McpAqualitySelenium;
using McpAqualitySelenium.RpcFiles;
using McpAqualitySelenium.Transport;

namespace TestAqualitySelenium
{
    public static class Program
    {
        public static async Task Main(string[] args)
        {
            var config = Config.FromEnvironment(args);
            using var logger = new Logger(config.Debug);

            logger.Log($"Starting MCP Browser Server [PID: {Environment.ProcessId}]");

            using var browser = new BrowserEngine(logger);
            var handler = new RpcHandler(browser, logger);

            ITransport transport;
            if (config.PipeName != null)
            {
                transport = await NamedPipeTransport.CreateAsync(config.PipeName, logger);
            }
            else
            {
                transport = StdioTransport.Create(logger);
            }

            using (transport)
            {
                var cts = new CancellationTokenSource();
                Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };

                logger.Log($"Ready for commands on {transport.Name}");
                await handler.ProcessAsync(transport, cts.Token);
            }
        }
    }
}