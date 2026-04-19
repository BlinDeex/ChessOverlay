using ChessOverlay.Assets.Core;

namespace ChessOverlay.Assets.Overlay;

/// <summary>
/// Owns the overlay's render state and bridges background service events to
/// the UI thread. Services publish data (moves, eval, bounds); the controller
/// holds the current state and triggers atomic repaints. This prevents race
/// conditions where one service clears while another is updating.
/// </summary>
public class OverlayController
{
    private readonly OverlayWindow _window;
    private readonly object _lock = new();

    private List<EngineMove>? _moves;
    private EvalSnapshot? _eval;
    private BoardBounds? _bounds;
    private BoardOrientation _orientation;

    public OverlayController(OverlayWindow window)
    {
        _window = window;
    }

    public void AttachWatcher(BoardWatcher watcher)
    {
        watcher.Changed += evt =>
        {
            switch (evt)
            {
                case BoardEvent.BoundsChanged b:
                    SetBounds(b.Bounds, b.Orientation);
                    break;
                case BoardEvent.Disappeared:
                    ClearAll();
                    break;
            }
        };
    }

    public void AttachAnalysis(AnalysisService analysis)
    {
        analysis.MovesUpdated += SetMoves;
        analysis.MovesCleared += ClearMoves;
    }

    public void AttachEval(EvalService eval)
    {
        eval.EvalUpdated += SetEval;
        eval.EvalCleared += ClearEval;
    }

    private void SetMoves(List<EngineMove> moves)
    {
        lock (_lock) _moves = moves;
        Repaint();
    }

    private void ClearMoves()
    {
        lock (_lock) _moves = null;
        Repaint();
    }

    private void SetEval(EvalSnapshot eval)
    {
        lock (_lock) _eval = eval;
        Repaint();
    }

    private void ClearEval()
    {
        lock (_lock) _eval = null;
        Repaint();
    }

    private void SetBounds(BoardBounds bounds, BoardOrientation orientation)
    {
        lock (_lock)
        {
            _bounds = bounds;
            _orientation = orientation;
        }
        Repaint();
    }

    private void ClearAll()
    {
        lock (_lock)
        {
            _moves = null;
            _eval = null;
            _bounds = null;
        }
        Repaint();
    }

    private void Repaint()
    {
        List<EngineMove>? moves;
        EvalSnapshot? eval;
        BoardBounds? bounds;
        BoardOrientation orientation;
        lock (_lock)
        {
            moves = _moves;
            eval = _eval;
            bounds = _bounds;
            orientation = _orientation;
        }

        _window.Dispatcher.InvokeAsync(() =>
        {
            if (bounds is null)
            {
                _window.Clear();
                return;
            }
            _window.UpdateRenderState(moves, eval, bounds, orientation);
        });
    }
}