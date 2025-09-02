using Aquality.Selenium.Browsers;
using Aquality.Selenium.Elements.Interfaces;
using OpenQA.Selenium;
using OpenQA.Selenium.Chrome;
using OpenQA.Selenium.Interactions;
using TestAqualitySelenium;

namespace McpAqualitySelenium;

public sealed class BrowserEngine : IDisposable
{
    private readonly Browser _browser;
    private readonly Logger _logger;
    private readonly IElementFactory _elements;

    public BrowserEngine(Logger logger)
    {
        _logger = logger;
        _logger.Log("Starting Aquality Browser (singleton)...");
        BrowserSession.EnsureStarted();
        _browser = BrowserSession.Browser;
        _elements = BrowserSession.Elements;
        _logger.Log("Browser started. Ready for automation");
    }

    public Task NavigateAsync(string url)
    {
        _logger.Log($"Navigate: {url}");
        _browser.GoTo(url);
        _browser.WaitForPageToLoad();

        return Task.CompletedTask;
    }

    public bool ClickAsync(string selector)
    {
        try
        {
            _logger.Log($"Click: {selector}");
            var btn = _elements.GetButton(By.CssSelector(selector), "Element to click");
            btn.Click();
            return true;
        }
        catch (Exception e)
        {
            Console.WriteLine(e);
            return false;
        }
    }

    public Task TypeAsync(string selector, string text, bool clear, int timeoutMs = 8000,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(selector)) throw new ArgumentException("selector is required", nameof(selector));
        _logger.Log($"Type: selector={selector}, clear={clear}, len={text?.Length ?? 0}");

        var tb = _elements.GetTextBox(By.CssSelector(selector), "Input field");

        var wait = Aquality.Selenium.Browsers.AqualityServices.ConditionalWait;
        if (!wait.WaitFor(() => tb.State.IsClickable, TimeSpan.FromMilliseconds(timeoutMs)))
            throw new TimeoutException($"Input is not clickable: {selector}");

        try
        {
            (_browser.Driver as IJavaScriptExecutor)?.ExecuteScript("arguments[0].scrollIntoView({block:'center'});",
                tb.GetElement());
        }
        catch
        {
        }

        tb.Click();

        if (clear) tb.Clear();
        if (!string.IsNullOrEmpty(text)) tb.Type(text);

        return Task.CompletedTask;
    }

    public Task<string> GetTextAsync(string selector, int timeoutMs = 8000, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(selector)) throw new ArgumentException("selector is required", nameof(selector));
        var lbl = _elements.GetLabel(By.CssSelector(selector), "Text element");

        var wait = Aquality.Selenium.Browsers.AqualityServices.ConditionalWait;
        if (!wait.WaitFor(() => lbl.State.IsDisplayed, TimeSpan.FromMilliseconds(timeoutMs)))
            throw new TimeoutException($"Element not displayed: {selector}");

        return Task.FromResult(lbl.Text);
    }

    public Task<byte[]> ScreenshotAsync()
    {
        _logger.Log("Screenshot");
        var taker = _browser.Driver as ITakesScreenshot
                    ?? throw new InvalidOperationException("Driver does not support screenshots");
        var shot = taker.GetScreenshot();
        return Task.FromResult(shot.AsByteArray);
    }

    public Task<string> GetHtmlAsync()
    {
        return Task.FromResult(_browser.Driver.PageSource);
    }

    public async Task<bool> WaitForAsync(string selector, int timeoutMs)
    {
        try
        {
            var element = _elements.GetLabel(By.CssSelector(selector), "Wait element");
            element.State.WaitForDisplayed(TimeSpan.FromMilliseconds(timeoutMs));
            return true;
        }
        catch
        {
            _logger.Log($"Element {selector} not found within {timeoutMs}ms");
            return false;
        }
    }

    public Task<object> GetDomOutlineAsync(int maxItems, bool includeHidden = true)
    {
        const string script = @"
                    return (function(max, includeHidden) {
                      if (typeof CSS === 'undefined' || typeof CSS.escape !== 'function') {
                        window.CSS = window.CSS || {};
                        window.CSS.escape = window.CSS.escape || function (value) {
                          return String(value).replace(/[\0-\x1F\x7F]|^-?\d|^-$|[^\w-]/g, function (ch) {
                            var hex = ch.charCodeAt(0).toString(16);
                            return '\\' + hex + ' ';
                          });
                        };
                      }

                      const GENERIC_IDS = new Set([
                        'endpoint','button','link','label','container','wrapper','content','header','footer','title','subtitle',
                        'nav','menu','item','list','root','main','app','page','section','footer','logo','yt-simple-endpoint'
                      ]);

                      function isUnique(sel) {
                        try { return document.querySelectorAll(sel).length === 1; } catch { return false; }
                      }

                      function visible(el) {
                        const rect = el.getBoundingClientRect();
                        const st = getComputedStyle(el);
                        if (includeHidden) return true;
                        if (rect.width === 0 || rect.height === 0) return false;
                        if (st.display === 'none' || st.visibility === 'hidden' || parseFloat(st.opacity||'1') === 0) return false;
                        return true;
                      }

                      function textOf(el) {
                        const t = (el.innerText||'').trim();
                        if (t) return t;
                        const v = (el.value||'').trim();
                        if (v) return v;
                        const p = (el.placeholder||'').trim();
                        if (p) return p;
                        const a = (el.getAttribute('aria-label')||'').trim();
                        if (a) return a;
                        const title = (el.getAttribute('title')||'').trim();
                        return title || '';
                      }

                      function localSelector(el) {
                        // 1) уникальный id (кроме generic)
                        if (el.id) {
                          const id = el.id.trim();
                          if (id && !GENERIC_IDS.has(id) && isUnique('#'+CSS.escape(id))) return '#'+CSS.escape(id);
                        }
                        // 2) data-testid / data-qa / aria-label / name — если уникальны
                        const testid = el.getAttribute('data-testid') || el.getAttribute('data-qa');
                        if (testid && isUnique(el.tagName.toLowerCase() + '[data-testid=""'+CSS.escape(testid)+'""]'))
                          return el.tagName.toLowerCase() + '[data-testid=""'+CSS.escape(testid)+'""]';
                        const name = el.getAttribute('name');
                        if (name && isUnique(el.tagName.toLowerCase() + '[name=""'+CSS.escape(name)+'""]'))
                          return el.tagName.toLowerCase() + '[name=""'+CSS.escape(name)+'""]';
                        const al = el.getAttribute('aria-label');
                        if (al && isUnique(el.tagName.toLowerCase() + '[aria-label=""'+CSS.escape(al)+'""]'))
                          return el.tagName.toLowerCase() + '[aria-label=""'+CSS.escape(al)+'""]';

                        // 3) классы (до 3) — без уникальности, просто как основа
                        if (el.className && typeof el.className === 'string') {
                          const classes = el.className.trim().split(/\s+/).slice(0,3);
                          if (classes.length)
                            return el.tagName.toLowerCase() + '.' + classes.map(CSS.escape).join('.');
                        }

                        // 4) fallback — nth-of-type
                        const parent = el.parentElement;
                        if (parent) {
                          const tag = el.tagName;
                          const siblings = Array.from(parent.children).filter(e => e.tagName === tag);
                          if (siblings.length > 1) {
                            const i = siblings.indexOf(el) + 1;
                            return el.tagName.toLowerCase() + ':nth-of-type(' + i + ')';
                          }
                        }
                        return el.tagName.toLowerCase();
                      }

                      function uniqueCss(el, maxDepth = 4) {
                        // попытка сделать уникальный селектор от ближайшего уникального предка
                        let sel = localSelector(el);
                        if (isUnique(sel)) return sel;
                        let cur = el;
                        for (let depth=0; depth<maxDepth && cur && cur.parentElement; depth++) {
                          cur = cur.parentElement;
                          const parentSel = localSelector(cur);
                          const candidate = parentSel + ' ' + sel;
                          if (isUnique(candidate)) return candidate;
                          sel = candidate;
                        }
                        return null; // не удалось
                      }

                      function buildXPath(el) {
                        const segs = [];
                        for (let node = el; node && node.nodeType === 1; node = node.parentElement) {
                          const tag = node.tagName.toLowerCase();
                          let i = 1, sib = node.previousElementSibling;
                          while (sib) { if (sib.tagName === node.tagName) i++; sib = sib.previousElementSibling; }
                          segs.unshift(tag + '[' + i + ']');
                        }
                        return '//' + segs.join('/');
                      }

                      const items = [];
                      const q = 'a,button,input,textarea,select,[role=""button""],[onclick],summary,[contenteditable=""true""]';
                      const nodes = document.querySelectorAll(q);
                      for (let i=0; i<nodes.length && items.length < max; i++) {
                        const el = nodes[i];
                        if (!includeHidden && !visible(el)) continue;

                        const text = textOf(el).slice(0, 200);
                        const css  = uniqueCss(el);                // может быть null
                        const xpath = buildXPath(el);

                        items.push({
                          tag: el.tagName.toLowerCase(),
                          text: text,
                          selector: css || null,
                          xpath: xpath,
                          role: el.getAttribute('role') || null,
                          ariaLabel: el.getAttribute('aria-label') || null,
                          href: el.getAttribute('href') || null
                        });
                      }

                      return { url: location.href, title: document.title, items: items };
                    })(arguments[0] || 600, !!arguments[1]);";

        var js = (IJavaScriptExecutor)_browser.Driver;
        var result = js.ExecuteScript(script, maxItems, includeHidden);
        return Task.FromResult(result);
    }

    public async Task<bool> ClickByCssAsync(string css, int timeoutMs = 8000, bool preferJs = false)
    {
        _logger.Log($"ClickByCss: {css}");
        try
        {
            var els = _browser.Driver.FindElements(By.CssSelector(css));
            var el = PickBestClickable(els);
            if (el == null) throw new NoSuchElementException($"No visible element for CSS: {css}");
            await ClickWebElementAsync(el, timeoutMs, preferJs);
            return true;
        }
        catch (Exception ex)
        {
            _logger.Log($"ClickByCss failed: {ex.Message}");
            return false;
        }
    }

    public async Task<bool> ClickByXPathAsync(string xpath, int timeoutMs = 8000, bool preferJs = false)
    {
        _logger.Log($"ClickByXPath: {xpath}");
        try
        {
            var els = _browser.Driver.FindElements(By.XPath(xpath));
            var el = PickBestClickable(els);
            if (el == null) throw new NoSuchElementException($"No visible element for XPath: {xpath}");
            await ClickWebElementAsync(el, timeoutMs, preferJs);
            return true;
        }
        catch (Exception ex)
        {
            _logger.Log($"ClickByXPath failed: {ex.Message}");
            return false;
        }
    }

    public async Task<bool> ClickByTextAsync(string text, int timeoutMs = 8000, bool preferJs = false)
    {
        _logger.Log($"ClickByText: \"{text}\"");
        string xp = @"(//button|//a|//*[@role='button']|//input[@type='button' or @type='submit']|//span|//div)
                  [normalize-space(.)=normalize-space($TXT)]";
        var js = (IJavaScriptExecutor)_browser.Driver;
        var els = _browser.Driver.FindElements(By.XPath(xp.Replace("$TXT", "\"" + text.Replace("\"", "\\\"") + "\"")));
        var el = PickBestClickable(els);
        if (el == null) return false;
        await ClickWebElementAsync(el, timeoutMs, preferJs);
        return true;
    }


    private IWebElement? PickBestClickable(System.Collections.ObjectModel.ReadOnlyCollection<IWebElement> els)
    {
        foreach (var el in els)
        {
            try
            {
                var size = el.Size; 
                if (size.Width <= 1 || size.Height <= 1) continue;

                if (!el.Displayed) continue; 
                if (!el.Enabled) continue;

                return el; 
            }
            catch
            {
            }
        }
        return null;
    }

    private async Task ClickWebElementAsync(IWebElement el, int timeoutMs, bool preferJs)
    {
        var wait = Aquality.Selenium.Browsers.AqualityServices.ConditionalWait;

        if (!wait.WaitFor(() =>
        {
            try { return el.Displayed && el.Enabled; } catch { return false; }
        }, TimeSpan.FromMilliseconds(timeoutMs)))
            throw new TimeoutException("Element not clickable (Displayed && Enabled=false)");

        try { (_browser.Driver as IJavaScriptExecutor)?.ExecuteScript("arguments[0].scrollIntoView({block:'center',inline:'center'});", el); } catch { }

        if (preferJs)
        {
            (_browser.Driver as IJavaScriptExecutor)?.ExecuteScript("arguments[0].click();", el);
            return;
        }

        try
        {
            el.Click();
        }
        catch (ElementClickInterceptedException)
        {
            var actions = new Actions(_browser.Driver);
            actions.MoveToElement(el).Click().Perform();
        }
        catch (WebDriverException)
        {
            (_browser.Driver as IJavaScriptExecutor)?.ExecuteScript("arguments[0].click();", el);
        }

        await Task.Delay(100);
    }


    public void Dispose()
    {
        _logger.Log("Closing browser...");
    }
}