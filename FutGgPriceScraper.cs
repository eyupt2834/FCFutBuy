using Microsoft.Playwright;

namespace MyProject;

public sealed class FutGgPriceScraper : IAsyncDisposable
{
    private readonly bool _headless;
    private IPlaywright? _playwright;
    private IBrowser? _browser;

    public FutGgPriceScraper(bool headless = true)
    {
        _headless = headless;
    }

    public async Task<string> GetLowestBinAsync(string playerUrl, FutGgPlatform platform, CancellationToken cancellationToken = default)
    {
        await EnsureBrowserAsync();

        var context = await _browser!.NewContextAsync(new BrowserNewContextOptions
        {
            UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36",
            Locale = "en-US",
            ViewportSize = new ViewportSize { Width = 1440, Height = 900 }
        });

        await using var _ = context;
        var page = await context.NewPageAsync();

        await page.GotoAsync(playerUrl, new PageGotoOptions
        {
            WaitUntil = WaitUntilState.DOMContentLoaded,
            Timeout = 60_000
        });

        await DismissCookieBannerAsync(page);
        await page.WaitForSelectorAsync("#prices-overview", new PageWaitForSelectorOptions { Timeout = 30_000 });

        var platformLabel = platform == FutGgPlatform.Pc ? "PC" : "Console";
        await SelectPlatformAsync(page, platformLabel);

        return await ReadLowestBinAsync(page);
    }

    private async Task EnsureBrowserAsync()
    {
        if (_browser is not null)
        {
            return;
        }

        _playwright = await Playwright.CreateAsync();
        _browser = await _playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions
        {
            Headless = _headless
        });
    }

    private static async Task DismissCookieBannerAsync(IPage page)
    {
        var acceptAll = page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Accept All" });
        if (await acceptAll.CountAsync() > 0)
        {
            await acceptAll.First.ClickAsync(new LocatorClickOptions { Timeout = 5_000 });
        }
    }

    private static async Task SelectPlatformAsync(IPage page, string platformLabel)
    {
        var switchButton = page.Locator("#prices-overview button[title='Switch platform']");
        await switchButton.ClickAsync();

        var option = page.GetByRole(AriaRole.Menuitem, new PageGetByRoleOptions { Name = platformLabel, Exact = true });
        await option.ClickAsync();

        await page.WaitForLoadStateAsync(LoadState.NetworkIdle, new PageWaitForLoadStateOptions { Timeout = 15_000 });
    }

    private static async Task<string> ReadLowestBinAsync(IPage page)
    {
        var priceLocator = page.Locator("#prices-overview .font-bold.text-2xl span.tabular-nums").First;
        await priceLocator.WaitForAsync(new LocatorWaitForOptions
        {
            State = WaitForSelectorState.Visible,
            Timeout = 20_000
        });

        var price = (await priceLocator.InnerTextAsync()).Trim();
        if (string.IsNullOrWhiteSpace(price))
        {
            throw new InvalidOperationException("Lowest BIN fiyatı okunamadı.");
        }

        return price;
    }

    public async ValueTask DisposeAsync()
    {
        if (_browser is not null)
        {
            await _browser.DisposeAsync();
        }

        _playwright?.Dispose();
    }
}
