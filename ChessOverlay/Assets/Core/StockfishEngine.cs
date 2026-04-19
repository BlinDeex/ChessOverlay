using System.Diagnostics;
using System.IO;

namespace ChessOverlay.Assets.Core;

public record EngineMove(
    int Rank,
    string UciMove,
    int ScoreCp,
    int? MateIn,
    int Depth,
    string[] PrincipalVariation
);

public class StockfishEngine : IDisposable
{
    private readonly Process _process;
    private readonly StreamWriter _stdin;
    private readonly StreamReader _stdout;
    private bool _disposed;

    public StockfishEngine(EngineConfig? config = null, string? stockfishPath = null)
    {
        config ??= EngineConfig.ForAnalysis;
        stockfishPath ??= Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Assets", "stockfish.exe");

        if (!File.Exists(stockfishPath))
            throw new FileNotFoundException($"Stockfish not found at: {stockfishPath}");

        _process = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = stockfishPath,
                UseShellExecute = false,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            }
        };

        _process.Start();
        _stdin = _process.StandardInput;
        _stdout = _process.StandardOutput;

        Send("uci");
        WaitFor("uciok");

        Send($"setoption name MultiPV value {config.MultiPv}");
        Send($"setoption name Threads value {config.Threads}");
        Send($"setoption name Hash value {config.HashMb}");

        Send("isready");
        WaitFor("readyok");
    }

    private static EngineMove? ParseInfoLine(string line)
    {
        try
        {
            string[] tokens = line.Split(' ');
            int rank = 1;
            int scoreCp = 0;
            int? mateIn = null;
            int depth = 0;
            List<string> pv = [];

            for (int i = 0; i < tokens.Length; i++)
            {
                switch (tokens[i])
                {
                    case "multipv":
                        rank = int.Parse(tokens[++i]);
                        break;
                    case "depth":
                        depth = int.Parse(tokens[++i]);
                        break;
                    case "score":
                        if (tokens[++i] == "cp")
                            scoreCp = int.Parse(tokens[++i]);
                        else
                            mateIn = int.Parse(tokens[++i]);
                        break;
                    case "pv":
                        for (int j = i + 1; j < tokens.Length; j++)
                            pv.Add(tokens[j]);
                        i = tokens.Length;
                        break;
                }
            }

            if (pv.Count == 0) return null;
            return new EngineMove(rank, pv[0], scoreCp, mateIn, depth, pv.ToArray());
        }
        catch
        {
            return null;
        }
    }

    private void Send(string command)
    {
        try
        {
            _stdin.WriteLine(command);
            _stdin.Flush();
        }
        catch (IOException)
        {
            throw new InvalidOperationException("Stockfish engine process is dead.");
        }
    }

    private void WaitFor(string expected)
    {
        while (true)
        {
            string? line = _stdout.ReadLine();
            if (line == null) break;
            if (line.StartsWith(expected)) break;
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        if (IsInfiniteRunning)
        {
            try { StopInfinite(); }
            catch
            {
                // ignored
            }
        }

        try
        {
            Send("quit");
            _process.WaitForExit(1000);
        }
        catch { /* ignore */ }

        if (!_process.HasExited)
            _process.Kill();

        _process.Dispose();
    }

    public List<EngineMove> AnalyzeForTime(string fen, int moveTimeMs = 300)
    {
        return RunSearch(fen, $"go movetime {moveTimeMs}");
    }

    public List<EngineMove> AnalyzeToDepth(string fen, int depth = 15)
    {
        return RunSearch(fen, $"go depth {depth}");
    }

    private List<EngineMove> RunSearch(string fen, string goCommand)
    {
        Send("isready");
        WaitFor("readyok");

        Send($"position fen {fen}");
        Send(goCommand);

        Dictionary<int, EngineMove> latestInfo = new();
        while (true)
        {
            string? line = _stdout.ReadLine();
            if (line == null) break;

            if (line.StartsWith("info"))
            {
                EngineMove? move = ParseInfoLine(line);
                if (move != null)
                    latestInfo[move.Rank] = move;
            }
            else if (line.StartsWith("bestmove"))
            {
                break;
            }
        }

        return latestInfo.Values.OrderBy(m => m.Rank).ToList();
    }

    public bool IsInfiniteRunning { get; private set; }
    private Task? _infiniteTask;

    public void StartInfinite(string fen, Action<List<EngineMove>> onUpdate)
    {
        if (IsInfiniteRunning) StopInfinite();

        Send("isready");
        WaitFor("readyok");

        Send($"position fen {fen}");
        Send("go infinite");

        IsInfiniteRunning = true;

        _infiniteTask = Task.Run(() =>
        {
            Dictionary<int, EngineMove> latestInfo = new();
            DateTime lastUpdate = DateTime.MinValue;

            while (IsInfiniteRunning)
            {
                string? line;
                try
                {
                    line = _stdout.ReadLine();
                }
                catch (Exception ex)
                {
                    LoggingService.Instance.Info("StockfishEngine", $"Stream read exception: {ex.Message}");
                    break;
                }

                if (line == null)
                {
                    LoggingService.Instance.Info("StockfishEngine", "Stockfish process died or stream closed.");
                    break;
                }

                if (line.StartsWith("info"))
                {
                    EngineMove? move = ParseInfoLine(line);
                    if (move != null)
                    {
                        latestInfo[move.Rank] = move;

                        if ((DateTime.UtcNow - lastUpdate).TotalMilliseconds > 100)
                        {
                            lastUpdate = DateTime.UtcNow;
                            try { onUpdate(latestInfo.Values.OrderBy(m => m.Rank).ToList()); }
                            catch
                            {
                                // ignored
                            }
                        }
                    }
                }
                else if (line.StartsWith("bestmove"))
                {
                    try { onUpdate(latestInfo.Values.OrderBy(m => m.Rank).ToList()); }
                    catch
                    {
                        // ignored
                    }

                    break;
                }
            }
            IsInfiniteRunning = false;
        });
    }

    public void StopInfinite()
    {
        if (!IsInfiniteRunning) return;
        Send("stop");
        _infiniteTask?.Wait(1000);
        IsInfiniteRunning = false;
    }
}