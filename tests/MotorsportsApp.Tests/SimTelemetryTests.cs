using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Text;
using MotorsportsApp.Services.Analysis;
using MotorsportsApp.Services.ApiClients;

namespace MotorsportsApp.Tests;

public sealed class SimTelemetryTests
{
    [Theory]
    [InlineData(2025, 21)]
    [InlineData(2026, 23)]
    public void ReadsThePlayerSlotInEachDocumentedFormat(int format, int index)
    {
        var sample = SimTelemetryDecoder.Read(Packet(format, index, 15), DateTimeOffset.UnixEpoch);
        Assert.NotNull(sample);
        Assert.Equal((ushort)format, sample.Format);
        Assert.Equal((305, 0.75, 0.125, 7, 12100), (sample.Speed, sample.Throttle, sample.Brake, sample.Gear, sample.Rpm));
        Assert.Equal(12.5, sample.SessionSeconds);
        Assert.Contains("LOCAL GAMEPLAY · UDP", Encoding.UTF8.GetString(Export.SimTelemetryCsv([sample])));
    }

    [Fact]
    public void RejectsWrongSizeVersionIndexAndMalformedTelemetry()
    {
        var packet = Packet(2026, 0, 2);
        Assert.Null(SimTelemetryDecoder.Read(packet.AsSpan(0, 900), DateTimeOffset.UnixEpoch));
        packet[5] = 2;
        Assert.Null(SimTelemetryDecoder.Read(packet, DateTimeOffset.UnixEpoch));
        packet[5] = 1;
        packet[27] = 24;
        Assert.Null(SimTelemetryDecoder.Read(packet, DateTimeOffset.UnixEpoch));
        packet[27] = 0;
        BinaryPrimitives.WriteSingleLittleEndian(packet.AsSpan(31), float.NaN);
        Assert.Null(SimTelemetryDecoder.Read(packet, DateTimeOffset.UnixEpoch));
    }

    [Fact]
    public async Task ReceivesActualLoopbackDatagramsAndIgnoresOutOfOrderFrames()
    {
        using var receiver = SimTelemetryReceiver.Start(0);
        using var sender = new UdpClient(AddressFamily.InterNetwork);
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var target = new IPEndPoint(IPAddress.Loopback, receiver.Port);
        await sender.SendAsync(Packet(2025, 0, 9), target, deadline.Token);
        await WaitForFrame(receiver, 9, deadline.Token);
        await sender.SendAsync(Packet(2025, 0, 8), target, deadline.Token);
        await sender.SendAsync(Packet(2025, 0, 10), target, deadline.Token);
        await WaitForFrame(receiver, 10, deadline.Token);
        await sender.SendAsync(Packet(2025, 0, 7), target, deadline.Token);
        await Task.Delay(75, deadline.Token);
        Assert.Equal(10u, receiver.Latest!.Frame);
    }

    private static async Task WaitForFrame(SimTelemetryReceiver receiver, uint frame, CancellationToken token)
    {
        while (receiver.Latest?.Frame != frame)
            await Task.Delay(10, token);
    }

    private static byte[] Packet(int format, int index, uint frame)
    {
        var bytes = new byte[format == 2025 ? 1352 : 1448];
        BinaryPrimitives.WriteUInt16LittleEndian(bytes, (ushort)format);
        bytes[5] = 1;
        bytes[6] = 6;
        BinaryPrimitives.WriteUInt64LittleEndian(bytes.AsSpan(7), 7781);
        BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(15), 12.5f);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(23), frame);
        bytes[27] = (byte)index;
        var player = bytes.AsSpan(29 + index * (format == 2025 ? 60 : 59));
        BinaryPrimitives.WriteUInt16LittleEndian(player, 305);
        BinaryPrimitives.WriteSingleLittleEndian(player[2..], 0.75f);
        BinaryPrimitives.WriteSingleLittleEndian(player[10..], 0.125f);
        player[15] = 7;
        BinaryPrimitives.WriteUInt16LittleEndian(player[16..], 12100);
        return bytes;
    }
}
