using System;
using System.Collections.Generic;
using System.Diagnostics;
using Avalonia;

namespace TheBubbles.Models;

internal enum RoundPhase { Ready, Playing, Finished }
internal enum ShotResult { Ignored, Started, Hit, Miss }

internal readonly record struct Target(int Id, Point Center);
internal readonly record struct ShotMark(Point Position, double ExpiresAt);
internal sealed record GameFrame(int Round, RoundPhase Phase, Target[] Targets);
internal readonly record struct ShotOutcome(ShotResult Result, bool Reloaded = false);

internal sealed class BubbleGame(GameSettings settings)
{
    public const double Radius = 40;
    public const double MiddleRadius = Radius * 0.7;
    public const double CenterRadius = MiddleRadius * 0.5;

    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly Bubble[] _bubbles = new Bubble[settings.BubbleCount];
    private readonly List<ShotMark> _marks = [];
    private double _lastTick;
    private double? _firstShot;
    private long _penalty;
    private int _round;
    private int _remaining;

    public RoundPhase Phase { get; private set; }
    public int Ammo { get; private set; } = settings.BubbleCount;
    public long Score { get; private set; }
    public double Time { get; private set; }
    public IReadOnlyList<ShotMark> Marks => _marks;
    public Rect StartArea => new((settings.Width - 300) / 2.0, (settings.Height - 100) / 2.0, 300, 100);

    public void Start()
    {
        _round++;
        Phase = RoundPhase.Playing;
        _remaining = Ammo = _bubbles.Length;
        Score = _penalty = 0;
        Time = 0;
        _firstShot = null;
        _lastTick = _clock.Elapsed.TotalSeconds;
        _marks.Clear();

        for (int i = 0; i < _bubbles.Length; i++)
        {
            _bubbles[i] = new Bubble(new Point(
                Radius + Random.Shared.NextDouble() * (settings.Width - 2 * Radius),
                Radius + Random.Shared.NextDouble() * (settings.Height - 2 * Radius)),
                new Vector(RandomVelocity(), RandomVelocity()));
        }
    }

    public void Ready()
    {
        _round++;
        Phase = RoundPhase.Ready;
        Score = 0;
        Time = 0;
        Ammo = _bubbles.Length;
        _marks.Clear();
    }

    public GameFrame Capture()
    {
        if (Phase != RoundPhase.Playing)
            return new GameFrame(_round, Phase, []);

        var targets = new Target[_remaining];
        int next = 0;
        for (int i = 0; i < _bubbles.Length; i++)
        {
            if (!_bubbles[i].Hit)
                targets[next++] = new Target(i, _bubbles[i].Center);
        }

        return new GameFrame(_round, Phase, targets);
    }

    public ShotOutcome Shoot(Point? position, GameFrame? visible)
    {
        double now = _clock.Elapsed.TotalSeconds;
        UpdateClock(now);
        if (visible is null || visible.Round != _round || visible.Phase != Phase)
            return new(ShotResult.Ignored);

        if (Phase != RoundPhase.Playing)
        {
            if (position is not { } start || !StartArea.Contains(start))
                return new(ShotResult.Ignored);
            Start();
            return new(ShotResult.Started);
        }

        _firstShot ??= now;
        int points = 0;
        if (position is { } shot && new Rect(0, 0, settings.Width, settings.Height).Contains(shot))
        {
            _marks.Add(new ShotMark(shot, now + 0.8));
            // Processing awards points for each visible, still-active bubble under the shot.
            foreach (Target target in visible.Targets)
            {
                Bubble bubble = _bubbles[target.Id];
                double distance = ((Vector)(target.Center - shot)).Length;
                if (bubble.Hit || distance >= Radius)
                    continue;

                bubble.Hit = true;
                _remaining--;
                points += distance < CenterRadius ? 10 : distance < MiddleRadius ? 8 : 5;
            }
        }

        Score += points;
        Ammo--;
        bool reloaded = Ammo == 0 && _remaining > 0;
        if (reloaded)
        {
            Ammo = _bubbles.Length;
            _penalty += settings.ReloadPenaltySeconds;
        }

        UpdateClock(now);
        if (_remaining == 0)
        {
            Phase = RoundPhase.Finished;
            Score += (long)(settings.RoundTimeSeconds - Time) * 2;
        }

        return new(points > 0 ? ShotResult.Hit : ShotResult.Miss, reloaded);
    }

    public void Tick()
    {
        double now = _clock.Elapsed.TotalSeconds;
        double step = Math.Min((now - _lastTick) * 30, 2);
        _lastTick = now;
        _marks.RemoveAll(mark => mark.ExpiresAt <= now);
        UpdateClock(now);
        if (Phase != RoundPhase.Playing)
            return;

        foreach (Bubble bubble in _bubbles)
        {
            if (!bubble.Hit)
                bubble.Center += bubble.Velocity * step;
        }

        for (int i = 0; i < _bubbles.Length; i++)
        {
            Bubble first = _bubbles[i];
            if (first.Hit)
                continue;

            for (int j = i + 1; j < _bubbles.Length; j++)
            {
                if (!_bubbles[j].Hit)
                    Bounce(first, _bubbles[j]);
            }
        }

        foreach (Bubble bubble in _bubbles)
        {
            if (!bubble.Hit)
                KeepInBounds(bubble);
        }
    }

    private void UpdateClock(double now)
    {
        if (Phase != RoundPhase.Playing || _firstShot is not { } start)
            return;

        Time = Math.Min(now - start + _penalty, settings.RoundTimeSeconds);
        if (Time >= settings.RoundTimeSeconds)
            Phase = RoundPhase.Finished;
    }

    private double RandomVelocity()
    {
        double speed = settings.SpeedMin + Random.Shared.NextDouble() * (settings.SpeedMax - settings.SpeedMin);
        return Random.Shared.Next(2) == 0 ? speed : -speed;
    }

    private static void Bounce(Bubble first, Bubble second)
    {
        Vector offset = first.Center - second.Center;
        double distance = offset.Length;
        if (distance >= 2 * Radius)
            return;

        Vector normal = distance > 0 ? offset / distance : new Vector(1, 0);
        Vector correction = normal * ((2 * Radius - distance) / 2);
        first.Center += correction;
        second.Center -= correction;

        Vector relative = first.Velocity - second.Velocity;
        double approach = relative.X * normal.X + relative.Y * normal.Y;
        if (approach < 0)
        {
            first.Velocity -= normal * approach;
            second.Velocity += normal * approach;
        }
    }

    private void KeepInBounds(Bubble bubble)
    {
        Point center = bubble.Center;
        Vector velocity = bubble.Velocity;
        double maxX = settings.Width - Radius;
        double maxY = settings.Height - Radius;

        if ((center.X <= Radius && velocity.X < 0) || (center.X >= maxX && velocity.X > 0))
            velocity = new Vector(-velocity.X, velocity.Y);
        if ((center.Y <= Radius && velocity.Y < 0) || (center.Y >= maxY && velocity.Y > 0))
            velocity = new Vector(velocity.X, -velocity.Y);

        bubble.Center = new Point(Math.Clamp(center.X, Radius, maxX), Math.Clamp(center.Y, Radius, maxY));
        bubble.Velocity = velocity;
    }

    private sealed class Bubble(Point center, Vector velocity)
    {
        public Point Center = center;
        public Vector Velocity = velocity;
        public bool Hit;
    }
}

