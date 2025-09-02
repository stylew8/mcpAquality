using Aquality.Selenium.Browsers;
using Aquality.Selenium.Elements.Interfaces;

namespace McpAqualitySelenium;

public static class BrowserSession
{
    private static readonly object Sync = new();
    private static volatile bool _started;

    private static Browser? _browser;
    private static IElementFactory? _elements;

    public static Browser Browser
    {
        get
        {
            EnsureStarted();
            return _browser!;
        }
    }

    public static IElementFactory Elements
    {
        get
        {
            EnsureStarted();
            return _elements!;
        }
    }

    public static void EnsureStarted()
    {
        if (_started) return;
        lock (Sync)
        {
            if (_started) return;
            _browser = AqualityServices.Browser;
            _elements = AqualityServices.Get<IElementFactory>();
            _started = true;
        }
    }
}