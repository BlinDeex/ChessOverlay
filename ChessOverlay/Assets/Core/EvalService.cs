namespace ChessOverlay.Assets.Core;

/// <summary>
/// Maintains a continuous, shallow evaluation of the current position for the
/// eval bar. Runs on every FEN change (not just user's turn) with a cheap
/// engine configuration. Independent of the main analysis engine.
/// </summary>
public class EvalService : IDisposable
{
    private readonly BoardWatcher _watcher;
    private readonly Func<StockfishEngine> _engineFactory;
    private StockfishEngine? _engine;

    private readonly int _depth;
    private string? _lastAnalyzedFen;
    private CancellationTokenSource? _currentAnalysis;

    public event Action<EvalSnapshot>? EvalUpdated;
    public event Action? EvalCleared;

    public EvalService(BoardWatcher watcher, Func<StockfishEngine> engineFactory, int depth = 15)
    {
        _watcher = watcher;
        _engineFactory = engineFactory;
        _engine = engineFactory();
        _depth = depth;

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
                    _lastAnalyzedFen = null;
                    _currentAnalysis?.Cancel();
                    EvalCleared?.Invoke();
                    break;

                case BoardEvent.FenChanged fen when fen.Fen != _lastAnalyzedFen:
                    await OnFenChanged(fen);
                    break;
            }
        }
        catch (Exception ex)
        {
            LoggingService.Instance.Error("EvalService", $"Event handler error: {ex}");
        }
    }

    private async Task OnFenChanged(BoardEvent.FenChanged evt)
    {
        _lastAnalyzedFen = evt.Fen;

        // Cancel any in-flight analysis — we have a fresher position
        _currentAnalysis?.Cancel();
        _currentAnalysis = new CancellationTokenSource();
        CancellationToken token = _currentAnalysis.Token;

        List<EngineMove>? moves;
        try
        {
            moves = await Task.Run(() => _engine?.AnalyzeToDepth(evt.Fen, _depth), token);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception ex)
        {
            LoggingService.Instance.Error("EvalService", $"Analysis failed: {ex.Message}");
            RecycleEngine();
            return;
        }

        if (token.IsCancellationRequested || moves is not { Count: > 0 }) return;

        EngineMove top = moves[0];

        // Stockfish reports score from side-to-move's perspective; normalize to White's
        double pawns = top.ScoreCp / 100.0;
        int? mateIn = top.MateIn;
        if (!evt.WhiteToMove)
        {
            pawns = -pawns;
            if (mateIn.HasValue) mateIn = -mateIn;
        }

        EvalUpdated?.Invoke(new EvalSnapshot(pawns, mateIn, top.Depth));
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

    public void Dispose()
    {
        _watcher.Changed -= OnBoardEvent;
        _currentAnalysis?.Cancel();
        try { _engine?.Dispose(); }
        catch
        {
            // ignored
        }
    }
}