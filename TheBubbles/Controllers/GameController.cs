using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Threading;
using TheBubbles.Models;
using TheBubbles.Services;

namespace TheBubbles.Controllers;

internal sealed class GameController : IDisposable
{
    private readonly BubbleGame _game;
    private readonly GameAudio _audio;
    private readonly HipReceiver? _receiver;
    private readonly DispatcherTimer _timer;
    private readonly Lock _frameLock = new();
    private readonly RenderedFrameHistory? _frameHistory;
    private GameFrame? _rendered;
    private bool _disposed;

    public GameController(GameSettings settings)
    {
        Settings = settings;
        _game = new BubbleGame(settings);
        _audio = new GameAudio(settings);
        if (settings.HipEnabled)
        {
            _receiver = new HipReceiver(settings);
            if (settings.HipLatencyMs > 0)
                _frameHistory = new RenderedFrameHistory(settings.HipLatencyMs);
        }

        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.0 / 60) };
        _timer.Tick += (_, _) =>
        {
            _game.Tick();
            RedrawRequested?.Invoke();
        };
    }

    public event Action? RedrawRequested;
    public GameSettings Settings { get; }
    public string? HipError { get; private set; }
    public Rect StartArea => _game.StartArea;
    public IReadOnlyList<ShotMark> Marks => _game.Marks;
    public long Score => _game.Score;
    public double RemainingTime => Settings.RoundTimeSeconds - _game.Time;
    public int Ammo => _game.Ammo;

    public async Task RunAsync()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_timer.IsEnabled)
            return;

        _timer.Start();
        if (_receiver is null)
            return;

        try
        {
            await _receiver.ListenAsync(OnHipShot);
        }
        catch (SocketException error)
        {
            if (_disposed)
                return;

            HipError = $"Hit Analyzer: UDP {Settings.Port} ({error.SocketErrorCode})";
            Trace.TraceWarning("{0}", error);
            RedrawRequested?.Invoke();
        }
    }

    public void StartRound()
    {
        _game.Start();
        RedrawRequested?.Invoke();
    }

    public void ShowStart()
    {
        _game.Ready();
        RedrawRequested?.Invoke();
    }

    public GameFrame CaptureFrame() => _game.Capture();

    public void FrameRendered(GameFrame frame)
    {
        lock (_frameLock)
        {
            _frameHistory?.Record(frame, Stopwatch.GetTimestamp());
            _rendered = frame;
        }
    }

    public void ShootAt(Point position) => Shoot(position, _rendered);

    private void OnHipShot(Point? position, long received)
    {
        // Select on the receiver thread before UI dispatch can delay the shot.
        GameFrame? visible;
        lock (_frameLock)
        {
            visible = _frameHistory is null ? _rendered : _frameHistory.Find(_rendered, received);
        }

        if (visible is not null)
            Dispatcher.UIThread.Post(() => Shoot(position, visible));
    }

    private void Shoot(Point? position, GameFrame? visible)
    {
        if (_disposed)
            return;

        _audio.Play(_game.Shoot(position, visible));
        RedrawRequested?.Invoke();
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        _timer.Stop();
        _receiver?.Dispose();
        _audio.Dispose();
    }
}
