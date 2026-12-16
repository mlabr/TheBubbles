using System;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using TheBubbles.Controllers;
using TheBubbles.Models;

namespace TheBubbles.Views;

public sealed partial class MainWindow : Window, IDisposable
{
    private readonly GameController _controller;
    private readonly GameSurface _surface;
    private readonly DispatcherTimer _saveZoomTimer;
    private int _savedZoom;
    private bool _zoomTogglePressed;
    private bool _disposed;

    public MainWindow()
    {
        InitializeComponent();
        GameSettings settings = GameSettings.Load();
        _controller = new GameController(settings);
        _surface = new GameSurface(_controller);
        _controller.RedrawRequested += _surface.InvalidateVisual;
        GameHost.Child = _surface;

        _savedZoom = settings.ZoomPercent;
        ZoomSlider.Minimum = GameSettings.MinZoomPercent;
        ZoomSlider.Maximum = GameSettings.MaxZoomPercent;
        ZoomSlider.Value = _savedZoom;
        _saveZoomTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
        _saveZoomTimer.Tick += (_, _) => SaveZoom();
        ZoomSlider.ValueChanged += (_, _) =>
        {
            ApplyZoom();
            _saveZoomTimer.Stop();
            _saveZoomTimer.Start();
        };

        Width = _surface.Width + ZoomPanel.Width;
        Height = _surface.Height;
        Opened += async (_, _) =>
        {
            ApplyZoom();
            await _controller.RunAsync();
        };
        Deactivated += (_, _) => _zoomTogglePressed = false;
        Closed += (_, _) => Dispose();
    }

    private int ZoomPercent => (int)Math.Round(ZoomSlider.Value);

    private void ApplyZoom()
    {
        int percent = ZoomPercent;
        double scale = percent / 100.0;
        GameHost.LayoutTransform = new ScaleTransform(scale, scale);
        ZoomValue.Text = $"{percent} %";

        double width = _surface.Width * scale + (ZoomPanel.IsVisible ? ZoomPanel.Width : 0);
        double height = _surface.Height * scale;
        if ((Screens.ScreenFromWindow(this) ?? Screens.Primary) is { } screen)
        {
            // Leave room for the window frame on the current monitor.
            width = Math.Min(width, screen.WorkingArea.Width / screen.Scaling - 20);
            height = Math.Min(height, screen.WorkingArea.Height / screen.Scaling - 45);
        }

        Width = width;
        Height = height;
    }

    private void SaveZoom()
    {
        _saveZoomTimer.Stop();
        int percent = ZoomPercent;
        if (percent == _savedZoom)
        {
            ZoomSaveError.IsVisible = false;
            return;
        }

        bool saved = GameSettings.TrySaveZoom(percent);
        ZoomSaveError.IsVisible = !saved;
        if (saved)
            _savedZoom = percent;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key == Key.R)
            _controller.StartRound();
        else if (e.Key == Key.S)
            _controller.ShowStart();
        else if (e.Key == Key.Z)
        {
            if (!_zoomTogglePressed)
            {
                _zoomTogglePressed = true;
                ZoomPanel.IsVisible = !ZoomPanel.IsVisible;
                ApplyZoom();
            }
        }
        else
        {
            int direction = (e.Key, e.KeySymbol) switch
            {
                (_, "+") or (Key.Add, _) or (Key.OemPlus, null or "") => 1,
                (_, "-") or (Key.Subtract, _) or (Key.OemMinus, null or "") => -1,
                _ => 0
            };
            if (direction == 0)
                return;

            ZoomSlider.Value = Math.Clamp(ZoomSlider.Value + direction * ZoomSlider.SmallChange,
                ZoomSlider.Minimum, ZoomSlider.Maximum);
        }

        e.Handled = true;
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        base.OnKeyUp(e);
        if (e.Key == Key.Z)
            _zoomTogglePressed = false;
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        _controller.RedrawRequested -= _surface.InvalidateVisual;
        _controller.Dispose();
        SaveZoom();
    }
}
