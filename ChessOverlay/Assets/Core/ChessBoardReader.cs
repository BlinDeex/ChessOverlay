using System.Text.Json;
using PuppeteerSharp;

namespace ChessOverlay.Assets.Core;

/// <summary>
/// A single snapshot of the chess board as read from chess.com's DOM.
/// </summary>
public record BoardSnapshot(
    bool Valid,
    string Reason,
    string Fen,                    // <-- direct from chess.com, ready for Stockfish
    BoardOrientation Orientation,
    bool WhiteToMove,
    ScreenRect BoardRect
);

public record ScreenRect(int X, int Y, int Width, int Height);

public enum BoardOrientation
{
    WhiteAtBottom,
    BlackAtBottom
}

/// <summary>
/// Reads chess.com's board state directly from the DOM via CDP.
/// </summary>
public class ChessBoardReader
{
    private readonly ChromeConnector _chrome;
    private string? _lastLoggedState;
    
    private bool _isFunctionExposed;
    private bool _isObserverInjected;

    public ScreenRect? LatestDomRect { get; private set; }

    public ChessBoardReader(ChromeConnector chrome)
    {
        _chrome = chrome;
    }

    public async Task EnsureObserverInjectedAsync()
    {
        if (_chrome.ActivePage == null) return;

        // 1. Expose the C# function
        if (!_isFunctionExposed)
        {
            try 
            {
                await _chrome.ActivePage.ExposeFunctionAsync<double, double, double, double, bool>(
                    "notifyBoundsChanged", (x, y, w, h) =>
                    {
                        LatestDomRect = new ScreenRect(
                            (int)Math.Round(x), (int)Math.Round(y), 
                            (int)Math.Round(w), (int)Math.Round(h)
                        );
                        return true;
                    });
            }
            catch (Exception ex) when (ex.Message.Contains("already exists"))
            {
                // The C# binding survived a page reload. This is totally fine!
            }
            _isFunctionExposed = true;
        }

        // 2. Try to inject the observer. If the board isn't rendered yet, this returns false so we can retry next tick.
        if (!_isObserverInjected)
        {
            const string script = @"
                (() => {
                    const board = document.querySelector('wc-chess-board, chess-board');
                    if (!board) return false; // Board not in DOM yet, tell C# to retry later

                    const dpr = window.devicePixelRatio || 1;
                    const report = () => {
                        const rect = board.getBoundingClientRect();
                        if (window.notifyBoundsChanged) {
                            window.notifyBoundsChanged(rect.left * dpr, rect.top * dpr, rect.width * dpr, rect.height * dpr);
                        }
                    };

                    const observer = new ResizeObserver(() => report());
                    observer.observe(board);
                    
                    window.addEventListener('resize', report);
                    document.addEventListener('scroll', report, { capture: true, passive: true });
                    
                    report(); // Fire immediately once attached
                    return true; // Success
                })();
            ";
            
            _isObserverInjected = await _chrome.ActivePage.EvaluateExpressionAsync<bool>(script);
        }
    }

    public async Task<BoardSnapshot?> ReadAsync()
    {
        IPage? page = _chrome.ActivePage;
        if (page == null || page.IsClosed) return null;

        try
        {
            await EnsureObserverInjectedAsync();
            JsonElement json = await page.EvaluateExpressionAsync<JsonElement>(ReadBoardScript);
            return ParseSnapshot(json);
        }
        catch (Exception ex)
        {
            LoggingService.Instance.Info("ChessBoardReader", $"error: {ex.Message}");
            
            // If the page reloaded, the DOM script died but the C# function survived.
            // ONLY reset the observer flag.
            if (ex.Message.Contains("Execution context was destroyed") || ex.Message.Contains("Target closed"))
            {
                _isObserverInjected = false;
            }
            
            return null;
        }
    }

    private BoardSnapshot ParseSnapshot(JsonElement json)
    {
        bool valid = json.GetProperty("valid").GetBoolean();
        string reason = json.GetProperty("reason").GetString() ?? "unknown";

        if (!valid)
        {
            return new BoardSnapshot(false, reason, "", BoardOrientation.WhiteAtBottom, true, new ScreenRect(0,0,0,0));
        }

        string fen = json.GetProperty("fen").GetString() ?? "";
        BoardOrientation orientation = json.GetProperty("orientation").GetString() == "black"
            ? BoardOrientation.BlackAtBottom
            : BoardOrientation.WhiteAtBottom;
        bool whiteToMove = json.GetProperty("whiteToMove").GetBoolean();

        // Restore the logging that was accidentally removed!
        string stateKey = $"{orientation}|{whiteToMove}|{fen}";
        if (stateKey != _lastLoggedState)
        {
            _lastLoggedState = stateKey;
            LoggingService.Instance.Info("State", $"Orientation: {orientation} | WhiteToMove: {whiteToMove} | FEN: {fen}");
        }

        // Pass a dummy rect here since BoardWatcher's 60fps timer assembles the real one
        return new BoardSnapshot(true, reason, fen, orientation, whiteToMove, new ScreenRect(0,0,0,0));
    }

    private const string ReadBoardScript = @"
    (() => {
        const fail = (reason) => ({ valid: false, reason, fen: '',
            orientation: 'white', whiteToMove: true, gameState: 'unknown' });

        const board = document.querySelector('wc-chess-board, chess-board');
        if (!board) return fail('no_board');
        if (!board.game || typeof board.game.getFEN !== 'function') return fail('no_game_api');

        for (const el of board.querySelectorAll('.piece')) {
            if (el.classList.contains('dragging')) return fail('dragging');
        }

        let fen;
        try { fen = board.game.getFEN(); }
        catch (e) { return fail('getFEN_threw'); }
        if (!fen || typeof fen !== 'string') return fail('empty_fen');

        const fenParts = fen.split(' ');
        const whiteToMove = fenParts.length >= 2 ? fenParts[1] === 'w' : true;

        let flipped = false;
        if (board.flipped === true) flipped = true;
        else if (board.classList.contains('flipped') || document.body.classList.contains('flipped')) flipped = true;
        const orientation = flipped ? 'black' : 'white';

        let gameState = 'playing';
        try { if (board.game.isGameOver && board.game.isGameOver()) gameState = 'over'; }
        catch (e) { /* ignore */ }

        return { valid: true, reason: 'ok', fen, orientation, whiteToMove, gameState };
    })()";
}

