// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System.Net;
using System.Net.Sockets;

namespace xUnitTest;

/// <summary>
/// Forwards the packets between one client and a server on the loopback address, until the network is cut with <see cref="Cut"/>.
/// </summary>
internal sealed class UdpProxy : IDisposable
{
    private readonly UdpClient clientSide = new(new IPEndPoint(IPAddress.Loopback, 0));
    private readonly UdpClient serverSide = new(new IPEndPoint(IPAddress.Loopback, 0));
    private volatile IPEndPoint? clientEndPoint;
    private volatile bool isCut;

    /// <summary>
    /// Gets the port to which the client connects.
    /// </summary>
    public int Port => ((IPEndPoint)this.clientSide.Client.LocalEndPoint!).Port;

    /// <summary>
    /// Gets or sets the action that is called before each packet is forwarded.
    /// </summary>
    public Action? OnForward { get; set; }

    public UdpProxy(int serverPort)
    {
        var serverEndPoint = new IPEndPoint(IPAddress.Loopback, serverPort);
        _ = this.Forward(this.clientSide, this.serverSide, x =>
        {
            this.clientEndPoint = x;
            return serverEndPoint;
        });
        _ = this.Forward(this.serverSide, this.clientSide, _ => this.clientEndPoint!);
    }

    /// <summary>
    /// Discards all further packets, as if the network had failed.
    /// </summary>
    public void Cut()
        => this.isCut = true;

    public void Dispose()
    {
        this.clientSide.Dispose();
        this.serverSide.Dispose();
    }

    private async Task Forward(UdpClient source, UdpClient destination, Func<IPEndPoint, IPEndPoint> getDestination)
    {
        try
        {
            while (true)
            {
                var result = await source.ReceiveAsync().ConfigureAwait(false);
                var endPoint = getDestination(result.RemoteEndPoint);
                if (!this.isCut)
                {
                    this.OnForward?.Invoke();
                    await destination.SendAsync(result.Buffer, endPoint).ConfigureAwait(false);
                }
            }
        }
        catch (Exception e) when (e is ObjectDisposedException or SocketException)
        {// Disposed
        }
    }
}
