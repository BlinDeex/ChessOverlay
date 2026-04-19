using System.Diagnostics;
using System.IO;
using System.Net.Http;
using PuppeteerSharp;

namespace ChessOverlay.Assets.Core;

/// <summary>
/// Manages a dedicated Chrome instance with remote debugging enabled, used
/// exclusively for reading chess.com's DOM. Launches it if not running,
/// reuses it if already running.
/// </summary>
public class ChromeConnector : IDisposable
{
    private const int DebugPort = 9222;
    private const string ChessComUrl = "https://www.chess.com";

    private IBrowser? _browser;

    /// <summary>
    /// Returns the currently-active chess.com tab. Throws if no tab has chess.com open.
    /// </summary>
    public IPage? ActivePage { get; private set; }

    public async Task InitializeAsync()
{
    if (_browser is { IsConnected: true }) return;

    LoggingService.Instance.Info("Chrome", "InitializeAsync starting");

    string? wsEndpoint = await TryGetExistingDebugEndpointAsync();
    if (wsEndpoint != null)
    {
        LoggingService.Instance.Info("Chrome", "Found existing debug endpoint");
    }
    else
    {
        LoggingService.Instance.Info("Chrome", "No existing endpoint, launching Chrome...");
        LaunchChrome();
        wsEndpoint = await WaitForDebugEndpointAsync(timeoutMs: 30_000);
        if (wsEndpoint == null)
            throw new InvalidOperationException(
                "Chrome launched but debug endpoint never became available on port 9222.");
        LoggingService.Instance.Info("Chrome", $"Debug endpoint ready: {wsEndpoint}");
    }

    LoggingService.Instance.Info("Chrome", "Connecting Puppeteer...");
    _browser = await Puppeteer.ConnectAsync(new ConnectOptions
    {
        BrowserWSEndpoint = wsEndpoint,
        DefaultViewport = null
    });
    LoggingService.Instance.Info("Chrome","Puppeteer connected");

    await FindOrOpenChessTabAsync();
    LoggingService.Instance.Info("Chrome","Chess tab ready");
}

private static async Task<string?> TryGetExistingDebugEndpointAsync()
{
    try
    {
        using HttpClient http = new();
        http.Timeout = TimeSpan.FromSeconds(3);
        string response = await http.GetStringAsync($"http://localhost:{DebugPort}/json/version");
        LoggingService.Instance.Info("Chrome",$"/json/version response: {response}");

        const string key = "\"webSocketDebuggerUrl\":";
        int idx = response.IndexOf(key, StringComparison.Ordinal);
        if (idx < 0)
        {
            LoggingService.Instance.Error("Chrome","webSocketDebuggerUrl not in response");
            return null;
        }
        int start = response.IndexOf('"', idx + key.Length) + 1;
        int end = response.IndexOf('"', start);
        return response.Substring(start, end - start);
    }
    catch (Exception ex)
    {
        LoggingService.Instance.Error("Chrome",$"TryGet failed: {ex.GetType().Name}: {ex.Message}");
        return null;
    }
}

private static async Task<string?> WaitForDebugEndpointAsync(int timeoutMs)
{
    DateTime deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
    int attempt = 0;
    while (DateTime.UtcNow < deadline)
    {
        attempt++;
        string? endpoint = await TryGetExistingDebugEndpointAsync();
        if (endpoint != null)
        {
            LoggingService.Instance.Info("Chrome",$"Endpoint found on attempt {attempt}");
            return endpoint;
        }
        await Task.Delay(500);
    }
    LoggingService.Instance.Error("Chrome",$"Gave up after {attempt} attempts");
    return null;
}

    /// <summary>
    /// Finds the chess.com tab in the current browser, opening one if none exists.
    /// </summary>
    private async Task FindOrOpenChessTabAsync()
    {
        if (_browser == null) return;

        IPage[]? pages = await _browser.PagesAsync();
        IPage? chessPage = pages.FirstOrDefault(p =>
            p.Url.Contains("chess.com", StringComparison.OrdinalIgnoreCase));

        if (chessPage == null)
        {
            chessPage = await _browser.NewPageAsync();
            await chessPage.GoToAsync(ChessComUrl);
        }

        ActivePage = chessPage;
    }

    /// <summary>
    /// Launches Chrome with remote debugging and a dedicated user-data-dir
    /// (isolated profile — no interference with the user's regular Chrome).
    /// </summary>
    private void LaunchChrome()
    {
        string chromePath = FindChromeExecutable()
            ?? throw new FileNotFoundException("Could not locate Chrome executable.");

        string profileDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ChessOverlay", "ChromeProfile");
        Directory.CreateDirectory(profileDir);

        ProcessStartInfo psi = new()
        {
            FileName = chromePath,
            UseShellExecute = false,
            Arguments = string.Join(' ',
                $"--remote-debugging-port={DebugPort}",
                $"--user-data-dir=\"{profileDir}\"",
                "--no-first-run",
                "--no-default-browser-check",
                $"\"{ChessComUrl}\"")
        };

        Process.Start(psi);
    }

    /// <summary>
    /// Locates Chrome in its common install locations.
    /// </summary>
    private static string? FindChromeExecutable()
    {
        string[] candidates =
        [
            @"C:\Program Files\Google\Chrome\Application\chrome.exe",
            @"C:\Program Files (x86)\Google\Chrome\Application\chrome.exe",
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                @"Google\Chrome\Application\chrome.exe")
        ];
        return candidates.FirstOrDefault(File.Exists);
    }

    public void Dispose()
    {
        try { _browser?.Dispose(); }
        catch
        {
            // ignored
        }
        // We deliberately don't kill the Chrome process — user may want to keep browsing.
    }
}