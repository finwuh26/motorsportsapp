using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;

namespace MotorsportsApp.Services.ApiClients;

public sealed record SimTelemetryFrame(ushort Format, ulong Session, uint Frame, double SessionSeconds,
    DateTimeOffset ReceivedAt, int Speed, double Throttle, double Brake, int Gear, int Rpm)
{
    public string GearLabel => Gear switch { -1 => "R", 0 => "N", _ => Gear.ToString() };
}

public static class SimTelemetryDecoder
{
    private const int HeaderBytes = 29;

    public static SimTelemetryFrame? Read(ReadOnlySpan<byte> packet, DateTimeOffset receivedAt)
    {
        if (packet.Length is not (1352 or 1448) || packet[5] != 1 || packet[6] != 6)
            return null;

        var format = BinaryPrimitives.ReadUInt16LittleEndian(packet);
        var (length, cars, stride) = format switch
        {
            2025 => (1352, 22, 60),
            2026 => (1448, 24, 59),
            _ => (0, 0, 0)
        };
        var index = packet[27];
        if (packet.Length != length || index >= cars)
            return null;

        var session = BinaryPrimitives.ReadUInt64LittleEndian(packet[7..]);
        var seconds = BinaryPrimitives.ReadSingleLittleEndian(packet[15..]);
        var frame = BinaryPrimitives.ReadUInt32LittleEndian(packet[23..]);
        var car = packet[(HeaderBytes + index * stride)..];
        var speed = BinaryPrimitives.ReadUInt16LittleEndian(car);
        var throttle = BinaryPrimitives.ReadSingleLittleEndian(car[2..]);
        var brake = BinaryPrimitives.ReadSingleLittleEndian(car[10..]);
        var gear = unchecked((sbyte)car[15]);
        var rpm = BinaryPrimitives.ReadUInt16LittleEndian(car[16..]);
        return session != 0 && seconds is >= 0 and <= 86400 && speed <= 600 &&
            throttle is >= 0 and <= 1 && brake is >= 0 and <= 1 && gear is >= -1 and <= 8 && rpm <= 24000
            ? new(format, session, frame, seconds, receivedAt, speed, throttle, brake, gear, rpm)
            : null;
    }
}

public sealed class SimTelemetryReceiver : IDisposable
{
    private readonly Socket socket;
    private SimTelemetryFrame? latest;
    private volatile bool stopped;
    private volatile bool faulted;

    private SimTelemetryReceiver(Socket socket)
    {
        this.socket = socket;
        Port = ((IPEndPoint)socket.LocalEndPoint!).Port;
        _ = ReceiveAsync();
    }

    public int Port { get; }
    public SimTelemetryFrame? Latest => Volatile.Read(ref latest);
    public bool Faulted => faulted;

    public static SimTelemetryReceiver Start(int port)
    {
        var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
        try
        {
            socket.ExclusiveAddressUse = true;
            socket.Bind(new IPEndPoint(IPAddress.Loopback, port));
            return new(socket);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    private async Task ReceiveAsync()
    {
        var buffer = new byte[65536];
        try
        {
            while (!stopped)
            {
                var length = await socket.ReceiveAsync(buffer.AsMemory(), SocketFlags.None).ConfigureAwait(false);
                var frame = SimTelemetryDecoder.Read(buffer.AsSpan(0, length), DateTimeOffset.UtcNow);
                if (frame is null)
                    continue;
                var previous = Latest;
                if (previous is null || frame.Session != previous.Session || frame.Format != previous.Format ||
                    unchecked((int)(frame.Frame - previous.Frame)) > 0)
                    Volatile.Write(ref latest, frame);
            }
        }
        catch (ObjectDisposedException) when (stopped) { }
        catch (SocketException) { faulted = !stopped; }
    }

    public void Dispose()
    {
        stopped = true;
        socket.Dispose();
    }
}
