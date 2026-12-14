using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using TheBubbles.Controllers;
using TheBubbles.Models;

namespace TheBubbles.Views;

internal sealed class GameSurface : Control
{
    private const int MarginSize = 20;
    private const double FooterHeight = 68;
    private static readonly IBrush FrameBrush = Brush.Parse("#141922");
    private static readonly IBrush FieldBrush = Brush.Parse("#C8C8C8");
    private static readonly IBrush PanelBrush = Brush.Parse("#263244");
    private static readonly IBrush SecondaryBrush = Brush.Parse("#BECADB");
    private static readonly IBrush MarkBrush = Brush.Parse("#ED334F");

    private readonly GameController _controller;
    private readonly Rect _field;

    public GameSurface(GameController controller)
    {
        _controller = controller;
        GameSettings settings = controller.Settings;
        _field = new Rect(MarginSize, MarginSize, settings.Width, settings.Height);
        Width = settings.Width + 2 * MarginSize;
        Height = settings.Height + 2 * MarginSize + FooterHeight;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        Point point = e.GetPosition(this);
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed && _field.Contains(point))
        {
            _controller.ShootAt(new Point(point.X - _field.X, point.Y - _field.Y));
            e.Handled = true;
        }
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        GameFrame frame = _controller.CaptureFrame();
        context.FillRectangle(FrameBrush, new Rect(Bounds.Size));
        using (context.PushClip(_field))
        {
            context.FillRectangle(FieldBrush, _field);
            foreach (Target target in frame.Targets)
            {
                Point center = ToSurface(target.Center);
                context.DrawEllipse(Brushes.Black, null, center, BubbleGame.Radius, BubbleGame.Radius);
                context.DrawEllipse(FieldBrush, null, center, BubbleGame.MiddleRadius, BubbleGame.MiddleRadius);
                context.DrawEllipse(Brushes.Black, null, center, BubbleGame.CenterRadius, BubbleGame.CenterRadius);
            }

            if (frame.Phase != RoundPhase.Playing)
            {
                Rect start = _controller.StartArea;
                Point origin = ToSurface(start.TopLeft);
                context.FillRectangle(PanelBrush, new Rect(origin, start.Size), 8);
                DrawText(context, frame.Phase == RoundPhase.Ready ? "HIT HERE TO START" : "HIT HERE TO RESTART",
                    23, Brushes.White, new Point(origin.X + start.Width / 2, origin.Y + 33), centered: true);
            }

            foreach (ShotMark mark in _controller.Marks)
                context.DrawEllipse(MarkBrush, null, ToSurface(mark.Position), 5, 5);
        }

        double footer = _field.Bottom + 12;
        double columnWidth = _field.Width / 3;
        DrawStat(context, "SCORE", _controller.Score.ToString(CultureInfo.InvariantCulture), _field.X, footer);
        DrawStat(context, "TIME", _controller.RemainingTime.ToString("00.0", CultureInfo.InvariantCulture),
            _field.X + columnWidth, footer);
        DrawStat(context, "AMMO", $"{_controller.Ammo} / {_controller.Settings.BubbleCount}",
            _field.X + 2 * columnWidth, footer);
        if (_controller.HipError is { } error)
            DrawText(context, error, 12, SecondaryBrush, new Point(_field.X, 2));

        _controller.FrameRendered(frame);
    }

    private Point ToSurface(Point point) => new(point.X + _field.X, point.Y + _field.Y);

    private static void DrawStat(DrawingContext context, string label, string value, double x, double y)
    {
        DrawText(context, label, 24, SecondaryBrush, new Point(x, y));
        DrawText(context, value, 33, Brushes.White, new Point(x, y + 29));
    }

    private static void DrawText(DrawingContext context, string text, double size, IBrush color, Point origin,
        bool centered = false)
    {
        var formatted = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            Typeface.Default, size, color);
        if (centered)
            origin = new Point(origin.X - formatted.Width / 2, origin.Y);
        context.DrawText(formatted, origin);
    }
}
