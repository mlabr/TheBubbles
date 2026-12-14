using System.Collections.Generic;
using System.Diagnostics;

namespace TheBubbles.Models;

// GameController synchronizes this history with the published frame.
internal sealed class RenderedFrameHistory(int latencyMs)
{
    private readonly Queue<(long Timestamp, GameFrame Frame)> _frames = new();
    private (int Round, long Timestamp)? _lastFinish;

    public void Record(GameFrame frame, long timestamp)
    {
        if (frame.Phase != RoundPhase.Playing)
        {
            // Only the first frame showing the restart prompt sets the cutoff.
            if (frame.Phase == RoundPhase.Finished && _lastFinish?.Round != frame.Round)
                _lastFinish = (frame.Round, timestamp);

            _frames.Clear();
            return;
        }

        if (_frames.TryPeek(out var oldest) && oldest.Frame.Round != frame.Round)
            _frames.Clear();

        while (_frames.TryPeek(out var oldestFrame) &&
            Stopwatch.GetElapsedTime(oldestFrame.Timestamp, timestamp).TotalMilliseconds > GameSettings.MaxHipLatencyMs)
            _frames.Dequeue();

        _frames.Enqueue((timestamp, frame));
    }

    public GameFrame? Find(GameFrame? visibleAtReceipt, long received)
    {
        // A late shot must not restart the game or count in a new round.
        if (_lastFinish is { } finish &&
            Stopwatch.GetElapsedTime(finish.Timestamp, received).TotalMilliseconds < latencyMs)
            return null;

        if (visibleAtReceipt is not { Phase: RoundPhase.Playing })
            return visibleAtReceipt;

        GameFrame? chosen = null;
        foreach (var (timestamp, frame) in _frames)
        {
            if (frame.Round != visibleAtReceipt.Round || timestamp > received)
                break;

            double ageMs = Stopwatch.GetElapsedTime(timestamp, received).TotalMilliseconds;
            if (ageMs < latencyMs)
                return chosen ?? frame; // The oldest frame is the fallback during round startup.

            chosen = frame;
        }

        return chosen ?? visibleAtReceipt;
    }
}
