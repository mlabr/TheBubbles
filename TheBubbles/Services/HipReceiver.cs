using System;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;
using Avalonia;
using TheBubbles.Models;

namespace TheBubbles.Services;

internal sealed class HipReceiver(GameSettings settings) : IDisposable
{
    private UdpClient? _client;
    private volatile bool _disposed;

    public async Task ListenAsync(Action<Point?, long> onShot)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        using var client = new UdpClient(new IPEndPoint(settings.Address, settings.Port));
        _client = client;
        try
        {
            while (!_disposed)
            {
                UdpReceiveResult packet = await client.ReceiveAsync().ConfigureAwait(false);
                long received = Stopwatch.GetTimestamp();
                if (HipPacket.TryParse(packet.Buffer, settings, out Point? position))
                    onShot(position, received);
            }
        }
        catch (ObjectDisposedException) when (_disposed) { }
        catch (SocketException) when (_disposed) { }
    }

    public void Dispose()
    {
        _disposed = true;
        _client?.Dispose();
    }
}
