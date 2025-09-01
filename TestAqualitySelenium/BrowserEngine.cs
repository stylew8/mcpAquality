using Aquality.Selenium.Browsers;
using Aquality.Selenium.Elements.Interfaces;
using OpenQA.Selenium;
using OpenQA.Selenium.Chrome;
using TestAqualitySelenium;

namespace McpAqualitySelenium;

public sealed class BrowserEngine : IDisposable
{
    private readonly Browser _browser;
    private readonly Logger _logger;
    private readonly IElementFactory _elementFactory;

    public BrowserEngine(Logger logger)
    {
        _logger = logger;

        _logger.Log("Starting Aquality Browser...");

        var browserFactory = Aquality.Selenium.Browsers.AqualityServices.BrowserFactory;
        _browser = browserFactory.Browser;
        _elementFactory = Aquality.Selenium.Browsers.AqualityServices.Get<IElementFactory>();

        _logger.Log($"Browser started. Ready for automation");
    }

    public async Task NavigateAsync(string url)
    {
        await Task.Run(() =>
        {
            _logger.Log($"Navigating to: {url}");
            _browser.GoTo(url);
            _browser.WaitForPageToLoad();
        });
    }

    public async Task ClickAsync(string selector)
    {
        await Task.Run(() =>
        {
            _logger.Log($"Clicking: {selector}");
            var element = _elementFactory.GetButton(By.CssSelector(selector), "Element to click");
            element.WaitAndClick();
        });
    }

    public async Task TypeAsync(string selector, string text, bool clear)
    {
        await Task.Run(() =>
        {
            _logger.Log($"Typing into {selector}: {text}");
            var element = _elementFactory.GetTextBox(By.CssSelector(selector), "Input field");
            element.State.WaitForClickable();
            if (clear) element.Clear();
            element.Type(text);
        });
    }

    public async Task<string> GetTextAsync(string selector)
    {
        return await Task.Run(() =>
        {
            var element = _elementFactory.GetLabel(By.CssSelector(selector), "Text element");
            element.State.WaitForDisplayed();
            return element.Text;
        });
    }

    public async Task<byte[]> ScreenshotAsync()
    {
        return await Task.Run(() =>
        {
            _logger.Log("Taking screenshot");
            var screenshot = _browser.Driver.GetScreenshot();
            return screenshot.AsByteArray;
        });
    }

    public async Task<string> GetHtmlAsync()
    {
        return await Task.Run(() => _browser.Driver.PageSource);
    }

    public async Task<bool> WaitForAsync(string selector, int timeoutMs)
    {
        return await Task.Run(() =>
        {
            try
            {
                var element = _elementFactory.GetLabel(By.CssSelector(selector), "Wait element");
                element.State.WaitForDisplayed(TimeSpan.FromMilliseconds(timeoutMs));
                return true;
            }
            catch
            {
                _logger.Log($"Element {selector} not found within {timeoutMs}ms");
                return false;
            }
        });
    }

    public async Task<object> GetDomOutlineAsync(int maxItems)
    {
        return await Task.Run(() =>
        {
            const string script = @"
                return (function(max) {
                    const items = [];
                    const interactive = 'a,button,input,textarea,select,[role=button],[onclick],summary,[contenteditable=true]';
                    document.querySelectorAll(interactive).forEach(el => {
                        if (items.length >= max) return;
                        const rect = el.getBoundingClientRect();
                        const style = window.getComputedStyle(el);
                        if (rect.width === 0 || rect.height === 0 || 
                            style.display === 'none' || style.visibility === 'hidden') return;
                        
                        // Better selector generation
                        let selector = '';
                        if (el.id) {
                            selector = '#' + CSS.escape(el.id);
                        } else if (el.className && typeof el.className === 'string') {
                            const classes = el.className.trim().split(/\s+/).slice(0, 2);
                            if (classes.length > 0) {
                                selector = el.tagName.toLowerCase() + '.' + classes.map(c => CSS.escape(c)).join('.');
                            }
                        }
                        if (!selector) {
                            const siblings = Array.from(el.parentNode?.children || [])
                                .filter(e => e.tagName === el.tagName);
                            const index = siblings.indexOf(el) + 1;
                            selector = el.tagName.toLowerCase() + 
                                (siblings.length > 1 ? ':nth-of-type(' + index + ')' : '');
                        }
                        
                        items.push({
                            tag: el.tagName.toLowerCase(),
                            text: (el.innerText || el.value || el.placeholder || '').trim().slice(0, 100),
                            selector: selector,
                            type: el.type || null,
                            href: el.href || null,
                            rect: { x: Math.round(rect.x), y: Math.round(rect.y), 
                                   w: Math.round(rect.width), h: Math.round(rect.height) }
                        });
                    });
                    return { 
                        url: location.href, 
                        title: document.title, 
                        items: items 
                    };
                })";

            return _browser.ExecuteScript<object>(script + $"({maxItems})");
        });
    }

    public void Dispose()
    {
        _logger.Log("Closing browser...");
        _browser?.Quit();
    }
}