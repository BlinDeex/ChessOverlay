using System.Windows.Media;
using System.Windows.Threading;

namespace ChessOverlay.Assets.Core;

public class BoardWatcher : IDisposable
{
    private readonly ChessBoardReader _reader;
    private readonly DispatcherTimer _stateTimer; // Still needed for the 200ms FEN loop
    private bool _busy;

    private string? _lastFen;
    private BoardBounds? _lastBounds;
    private BoardOrientation _lastOrientation;
    private bool _boardPresent;

    public event Action<BoardEvent>? Changed;

    public BoardWatcher(ChessBoardReader reader, TimeSpan? pollInterval = null)
    {
        _reader = reader;
        
        // Keep the 5 FPS timer strictly for Game State (FEN & Turns)
        _stateTimer = new DispatcherTimer { Interval = pollInterval ?? TimeSpan.FromMilliseconds(200) };
        _stateTimer.Tick += OnStateTick;
    }

    public void Start() 
    {
        _stateTimer.Start();
        
        // Hook into WPF's monitor-synced render loop
        CompositionTarget.Rendering += OnGeometryTick;
    }

    public void Stop()
    {
        _stateTimer.Stop();
        
        // Unhook from the render loop
        CompositionTarget.Rendering -= OnGeometryTick;
        
        _lastFen = null;
        _lastBounds = null;
        _boardPresent = false;
    }

    private void OnGeometryTick(object? sender, EventArgs e)
    {
        // This now fires exactly at your monitor's refresh rate (e.g., 120 times a second)
        if (!_boardPresent || _reader.LatestDomRect == null) return;

        (int viewPhysX, int viewPhysY) = BrowserWindowLocator.GetViewportTopLeftPhysical();
        
        var domRect = _reader.LatestDomRect;
        BoardBounds bounds = new(
            viewPhysX + domRect.X, 
            viewPhysY + domRect.Y, 
            domRect.Width
        );

        bool boundsChanged = _lastBounds is null
                             || _lastBounds.X != bounds.X
                             || _lastBounds.Y != bounds.Y
                             || _lastBounds.Size != bounds.Size;

        if (boundsChanged)
        {
            _lastBounds = bounds;
            Changed?.Invoke(new BoardEvent.BoundsChanged(bounds, _lastOrientation));
        }
    }

    private async void OnStateTick(object? sender, EventArgs e)
    {
        if (_busy) return;
        _busy = true;
        try
        {
            await PollOnce();
        }
        catch (Exception ex)
        {
            LoggingService.Instance.Error("BoardWatcher", $"Poll error: {ex.Message}");
        }
        finally
        {
            _busy = false;
        }
    }

    private async Task PollOnce()
    {
        BoardSnapshot? snapshot = await _reader.ReadAsync();

        if (snapshot is not { Valid: true })
        {
            string reason = snapshot?.Reason ?? "null";
            if ((reason is "no_board" or "no_pieces" or "null") && _boardPresent)
            {
                _boardPresent = false;
                _lastFen = null;
                _lastBounds = null;
                Changed?.Invoke(new BoardEvent.Disappeared(reason));
            }
            return;
        }

        if (!snapshot.Fen.Contains('K') || !snapshot.Fen.Contains('k'))
        {
            if (_boardPresent)
            {
                _boardPresent = false;
                Changed?.Invoke(new BoardEvent.Disappeared("missing_king"));
            }
            return;
        }

        if (!_boardPresent)
        {
            _boardPresent = true;
            Changed?.Invoke(new BoardEvent.Appeared());
        }

        _lastOrientation = snapshot.Orientation;

        if (snapshot.Fen != _lastFen)
        {
            _lastFen = snapshot.Fen;
            // Note: Bounds are now handled entirely by the 60FPS geometry timer,
            // so we just pass the _lastBounds to the Fen event to keep it whole.
            if (_lastBounds != null)
            {
                Changed?.Invoke(new BoardEvent.FenChanged(
                    snapshot.Fen, snapshot.WhiteToMove, snapshot.Orientation, _lastBounds));
            }
        }
    }

    public void Dispose()
    {
        _stateTimer.Stop();
        _stateTimer.Tick -= OnStateTick;
    }
}