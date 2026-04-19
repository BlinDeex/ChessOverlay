using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Media;
using ChessOverlay.Assets.Core;
using ChessOverlay.Assets.Overlay;
using Wpf.Ui.Controls;

namespace ChessOverlay;

public partial class MainWindow
{
    private OverlayWindow? _overlay;
    private OverlayController? _overlayController;
    private StockfishEngine? _mainEngine;
    private ChromeConnector? _chrome;
    private ChessBoardReader? _reader;
    private BoardWatcher? _watcher;
    private AnalysisService? _analysis;
    private EvalService? _evalService;
    private bool _running;

    private const double InfiniteThreshold = 95.0;
    private const int MinMs = 50;
    private const int MaxMs = 5000;

    public record LogRow(string DisplayText, Brush Brush);
    private readonly ObservableCollection<LogRow> _logRows = [];

    public MainWindow()
    {
        InitializeComponent();
        LogList.ItemsSource = _logRows;

        LoggingService.Instance.EntryAdded += OnLogEntryAdded;
        LoggingService.Instance.Cleared += OnLogsCleared;

        Loaded += OnLoaded;
    }

    private void OnLogEntryAdded(LogEntry entry)
    {
        bool wasAtBottom = LogScroll.VerticalOffset >= LogScroll.ScrollableHeight - 2;
        _logRows.Add(new LogRow(entry.ToString(), BrushForSeverity(entry.Severity)));

        if (wasAtBottom)
        {
            LogScroll.Dispatcher.InvokeAsync(
                () => LogScroll.ScrollToEnd(),
                System.Windows.Threading.DispatcherPriority.Background);
        }
    }

    private void OnLogsCleared() => _logRows.Clear();

    private static Brush BrushForSeverity(LogSeverity s) => s switch
    {
        LogSeverity.Debug   => Brushes.Gray,
        LogSeverity.Info    => Brushes.LightGray,
        LogSeverity.Warning => Brushes.Gold,
        LogSeverity.Error   => Brushes.Tomato,
        _                   => Brushes.White
    };

    private void SeverityButton_Click(object sender, RoutedEventArgs e)
    {
        LogSeverity current = LoggingService.Instance.MinimumSeverity;
        LogSeverity next = current switch
        {
            LogSeverity.Debug   => LogSeverity.Info,
            LogSeverity.Info    => LogSeverity.Warning,
            LogSeverity.Warning => LogSeverity.Error,
            LogSeverity.Error   => LogSeverity.Debug,
            _                   => LogSeverity.Info
        };
        LoggingService.Instance.MinimumSeverity = next;
        SeverityButton.Content = $"Severity: {next}";
        LoggingService.Instance.Log(next, "UI", $"Minimum severity set to {next}");
    }

    private void CopyLogs_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            string dump = LoggingService.Instance.DumpAll();
            if (string.IsNullOrEmpty(dump))
            {
                SetHint("No log entries to copy.");
                return;
            }
            Clipboard.SetText(dump);
            SetHint($"Copied {_logRows.Count} log entries to clipboard.");
        }
        catch (Exception ex)
        {
            SetHint($"Copy failed: {ex.Message}");
        }
    }

    private void ClearLogs_Click(object sender, RoutedEventArgs e) =>
        LoggingService.Instance.Clear();

    private void AnalysisSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        double pct = e.NewValue;

        if (pct >= InfiniteThreshold)
        {
            AnalysisTimeLabel.Text = "Analysis: Continuous";
            if (_analysis != null) _analysis.Mode = AnalysisMode.ContinuousStream;
            return;
        }

        double t = pct / InfiniteThreshold;
        double curved = Math.Pow(t, 2.2);
        int ms = (int)Math.Round(MinMs + curved * (MaxMs - MinMs));

        AnalysisTimeLabel.Text = ms < 1000 ? $"Analysis: {ms}ms" : $"Analysis: {ms / 1000.0:0.0}s";

        if (_analysis != null) _analysis.Mode = AnalysisMode.FromMs(ms);
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        SetHint("Launching Chrome...");
        try
        {
            _chrome = new ChromeConnector();
            await _chrome.InitializeAsync();
            SetHint("Initializing engines...");

            _reader = new ChessBoardReader(_chrome);

            Func<StockfishEngine> mainEngineFactory = () => new StockfishEngine(EngineConfig.ForAnalysis);
            Func<StockfishEngine> evalEngineFactory = () => new StockfishEngine(EngineConfig.ForEval);
            _mainEngine = mainEngineFactory();

            _overlay = new OverlayWindow();
            _overlay.Show();

            _watcher = new BoardWatcher(_reader);
            _overlayController = new OverlayController(_overlay);
            _overlayController.AttachWatcher(_watcher);

            _analysis = new AnalysisService(_watcher, _mainEngine, mainEngineFactory);
            _analysis.StatusChanged += OnStatusChanged;
            _overlayController.AttachAnalysis(_analysis);

            _evalService = new EvalService(_watcher, evalEngineFactory);
            _overlayController.AttachEval(_evalService);

            AnalysisSlider_ValueChanged(AnalysisSlider,
                new RoutedPropertyChangedEventArgs<double>(AnalysisSlider.Value, AnalysisSlider.Value));

            StartMonitoring();
            SetHint("Go play — log into chess.com in the Chrome window that just opened.");
        }
        catch (Exception ex)
        {
            LoggingService.Instance.Error("Startup", ex.ToString());
            SetHint($"Startup failed: {ex.Message}");
        }
    }

    private void Toggle_Click(object sender, RoutedEventArgs e)
    {
        if (_running) StopMonitoring(); else StartMonitoring();
    }

    private void StartMonitoring()
    {
        if (_watcher == null || _analysis == null) return;
        _analysis.Start();
        _watcher.Start();
        _running = true;
        ToggleButton.Content = "Stop Monitoring";
        ToggleButton.Icon = new SymbolIcon(SymbolRegular.Stop24);
        ToggleButton.Appearance = ControlAppearance.Danger;
    }

    private void StopMonitoring()
    {
        if (_watcher == null || _analysis == null) return;
        _watcher.Stop();
        _analysis.Stop();
        _running = false;
        ToggleButton.Content = "Start Monitoring";
        ToggleButton.Icon = new SymbolIcon(SymbolRegular.Play24);
        ToggleButton.Appearance = ControlAppearance.Primary;
    }

    private void OnStatusChanged(AnalysisStatus status)
    {
        (string label, Brush color) = status switch
        {
            AnalysisStatus.Idle => ("Idle", Brushes.Gray),
            AnalysisStatus.Searching => ("Searching for board...", Brushes.Orange),
            AnalysisStatus.Tracking => ("Tracking game", Brushes.LimeGreen),
            AnalysisStatus.Analyzing => ("Analyzing...", Brushes.DodgerBlue),
            _ => ("Unknown", Brushes.Gray)
        };
        StatusLabel.Text = label;
        StatusDot.Fill = color;
    }

    private void SetHint(string text) => HintText.Text = text;

    protected override void OnClosed(EventArgs e)
    {
        LoggingService.Instance.EntryAdded -= OnLogEntryAdded;
        LoggingService.Instance.Cleared -= OnLogsCleared;

        _watcher?.Dispose();
        _analysis?.Dispose();
        _evalService?.Dispose();
        _mainEngine?.Dispose();
        _chrome?.Dispose();
        _overlay?.Close();
        base.OnClosed(e);
    }
}