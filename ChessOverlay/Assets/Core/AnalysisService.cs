namespace ChessOverlay.Assets.Core;

public enum AnalysisStatus
{
    Idle,
    Searching,
    Tracking,
    Analyzing
}

/// <summary>
/// Subscribes to BoardWatcher and drives the main analysis engine, producing
/// the arrow suggestions shown on the overlay. Only acts on user-turn FEN
/// changes; ignores opponent moves and board resizes (though the overlay
/// itself reacts to bounds changes via the OverlayController).
/// </summary>
public class AnalysisService : IDisposable
{
    private readonly BoardWatcher _watcher;
    private readonly Func<StockfishEngine> _engineFactory;
    private StockfishEngine? _engine;

    private string? _lastAnalyzedFen;
    private AnalysisMode _mode = AnalysisMode.FromMs(500);

    public event Action<AnalysisStatus>? StatusChanged;
    public event Action<List<EngineMove>>? MovesUpdated;
    public event Action? MovesCleared;

    private AnalysisStatus _status = AnalysisStatus.Idle;

    public AnalysisMode Mode
    {
        get => _mode;
        set
        {
            bool wasContinuous = _mode.Continuous;
            int previousMs = _mode.MoveTimeMs;
            _mode = value;

            // Stop any streaming search when leaving continuous mode
            if (wasContinuous && !value.Continuous && _engine is { IsInfiniteRunning: true })
            {
                _engine.StopInfinite();
                _lastAnalyzedFen = null;
            }
            // Invalidate cache on movetime change so the slider re-triggers analysis immediately
            else if (!wasContinuous && !value.Continuous && previousMs != value.MoveTimeMs)
            {
                _lastAnalyzedFen = null;
            }
        }
    }

    public AnalysisService(BoardWatcher watcher, StockfishEngine engine, Func<StockfishEngine> engineFactory)
    {
        _watcher = watcher;
        _engine = engine;
        _engineFactory = engineFactory;

        _watcher.Changed += OnBoardEvent;
    }

    // ReSharper disable once AsyncVoidMethod
    private async void OnBoardEvent(BoardEvent evt)
    {
        try
        {
            switch (evt)
            {
                case BoardEvent.Disappeared:
                    StopStream();
                    _lastAnalyzedFen = null;
                    MovesCleared?.Invoke();
                    SetStatus(AnalysisStatus.Searching);
                    break;

                case BoardEvent.FenChanged fen:
                    await OnFenChanged(fen);
                    break;

                // Bounds changes are handled by OverlayController directly — analysis
                // service doesn't care about geometry, only about positions.
            }
        }
        catch (Exception ex)
        {
            LoggingService.Instance.Error("AnalysisService", $"Event handler error: {ex}");
        }
    }

    private async Task OnFenChanged(BoardEvent.FenChanged evt)
    {
        bool userIsWhite = evt.Orientation == BoardOrientation.WhiteAtBottom;
        bool isUserTurn = evt.WhiteToMove == userIsWhite;

        if (!isUserTurn)
        {
            StopStream();
            MovesCleared?.Invoke();
            SetStatus(AnalysisStatus.Tracking);
            return;
        }

        if (evt.Fen == _lastAnalyzedFen) return; // already handled

        StopStream();
        SetStatus(AnalysisStatus.Analyzing);
        _lastAnalyzedFen = evt.Fen;

        LoggingService.Instance.Info("AnalysisService",
            $"Sending FEN to Stockfish: {evt.Fen} (movetime: {(_mode.Continuous ? "continuous" : _mode.MoveTimeMs + "ms")})");

        if (_mode.Continuous)
        {
            StartContinuous(evt.Fen);
        }
        else
        {
            await RunFixedTime(evt.Fen, _mode.MoveTimeMs);
        }
    }

    private void StartContinuous(string fen)
    {
        _engine?.StartInfinite(fen, moves =>
        {
            // onUpdate runs on a background thread; MovesUpdated subscribers (WPF overlay)
            // need to marshal to the UI thread themselves via Dispatcher.
            if (_lastAnalyzedFen == fen)
                MovesUpdated?.Invoke(moves);
        });
    }

    private async Task RunFixedTime(string fen, int moveTimeMs)
    {
        List<EngineMove>? moves;
        try
        {
            int ms = moveTimeMs; // capture for lambda
            moves = await Task.Run(() => _engine?.AnalyzeForTime(fen, moveTimeMs: ms));
        }
        catch (Exception ex)
        {
            LoggingService.Instance.Error("AnalysisService", $"Analysis failed: {ex.Message}");
            RecycleEngine();
            return;
        }

        if (moves is { Count: > 0 })
            MovesUpdated?.Invoke(moves);
        else
            MovesCleared?.Invoke();

        SetStatus(AnalysisStatus.Tracking);
    }

    private void StopStream()
    {
        if (_engine is { IsInfiniteRunning: true }) _engine.StopInfinite();
    }

    private void RecycleEngine()
    {
        try { _engine?.Dispose(); }
        catch
        {
            // ignored
        }
        _engine = _engineFactory();
    }

    public void Start()
    {
        SetStatus(AnalysisStatus.Searching);
    }

    public void Stop()
    {
        StopStream();
        _lastAnalyzedFen = null;
        MovesCleared?.Invoke();
        SetStatus(AnalysisStatus.Idle);
    }

    private void SetStatus(AnalysisStatus status)
    {
        if (status == _status) return;
        _status = status;
        StatusChanged?.Invoke(status);
    }

    public void Dispose()
    {
        _watcher.Changed -= OnBoardEvent;
        StopStream();
        try { _engine?.Dispose(); }
        catch
        {
            // ignored
        }
    }
}